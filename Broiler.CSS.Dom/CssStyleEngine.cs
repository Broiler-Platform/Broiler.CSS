using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using Broiler.CSS.Cssom;
using Broiler.Dom;

namespace Broiler.CSS.Dom;

/// <summary>
/// Shared cascade and computed-style authority over the canonical
/// <see cref="Broiler.Dom"/> tree. Stylesheets are added with an explicit
/// <see cref="CssOrigin"/>; <see cref="GetComputedStyle"/> resolves the cascade
/// (origin, importance, layers, specificity, scope proximity, source order), inheritance,
/// custom properties, shorthands, and initial values into an immutable
/// <see cref="CssComputedStyle"/>.
/// </summary>
/// <remarks>
/// This engine owns CSS semantics only. Layout used-value resolution, painting,
/// resource loading, and JavaScript CSSOM wrappers remain with the consuming
/// renderer and bridge. Environment-dependent inputs (viewport) arrive through
/// <see cref="CssEnvironment"/>; dynamic form-control state arrives through
/// <see cref="ICssSelectorStateProvider"/>.
/// </remarks>
public sealed partial class CssStyleEngine(ICssSelectorStateProvider? stateProvider = null)
{
    private readonly CssSelectorMatcher _matcher = new(stateProvider);
    // Guards the fields that are read-modify-written as a unit — _sheets, _observedDocuments,
    // _registrations, _cacheGeneration, _hasMemoizedResults, _sheetGeneration, and the rule index. The engine is
    // re-entered concurrently: the HtmlBridge's GetComputedProps routes through this engine's
    // sparse projection, and JS continuations dispatched on ThreadPool threads run that
    // computed-style/geometry work concurrently with the main-thread layout pass — a plain
    // Dictionary/List corrupts under that race and aborts the process ("non-concurrent collections
    // must have exclusive access", WPT #1445; the sibling bridge memo maps were made concurrent for
    // the same reason in #1143). Critical sections are kept tight and NEVER span the cascade
    // computation, which calls back into the host (selector matching → DOM bridge → re-sync of this
    // engine's stylesheets); holding the lock across that re-entrant callback is unnecessary
    // (Monitor is reentrant per-thread) and would widen the critical section for no benefit.
    // Stylesheet snapshots + the cache-store generation guard make the lock-free compute window
    // self-consistent.
    //
    // The four memo caches below are NOT under this lock any more (multithreading item #12,
    // "shard the caches"). They were, and that made every cache probe on the cascade's hot path a
    // Monitor acquire — tolerable when one thread cascades, and the whole cost of the exercise once
    // N threads do, because a probe is the shortest possible critical section and therefore the one
    // with the worst work-to-synchronisation ratio. ConcurrentDictionary is the sharding the
    // roadmap asks for: per-bucket locks on write, lock-free reads. What did NOT change is the
    // generation-guard protocol — a cascade still captures _cacheGeneration up front and the store
    // still happens under _sync so that "is this result still current" and "publish it" cannot be
    // split by a concurrent InvalidateAll. That guard is what makes the lock-free compute window
    // correct, so it survives the change deliberately rather than by omission.
    private readonly Lock _sync = new();
    private readonly List<StyleSheetEntry> _sheets = [];
    // The per-thread inputs a cached result depends on. CssDocumentMode.QuirksMode (which
    // declarations are valid) and CssPagedMedia (the media type, and the page area the width/height
    // features read) are [ThreadStatic] render levers, while every memo and rule index here is shared
    // by all threads — so each result is keyed by the mode it was computed under. Keying rather than
    // invalidating on a mode change is the point: two threads styling in different modes at once
    // would otherwise keep reading each other's results between invalidations.
    // A visited link's visited style is a cascade of its own (CssVisitedLinkMatching), keyed apart like
    // the others; the rule index does not depend on it, so it is built without it.
    private readonly record struct RenderMode(bool QuirksMode, int PageWidth, int PageHeight, bool VisitedLinks)
    {
        public static RenderMode Current => CssPagedMedia.Active
            ? new RenderMode(CssDocumentMode.QuirksMode, CssPagedMedia.Width, CssPagedMedia.Height, CssVisitedLinkMatching.Active)
            : new RenderMode(CssDocumentMode.QuirksMode, 0, 0, CssVisitedLinkMatching.Active);
    }

    private readonly ConcurrentDictionary<(DomElement Element, string? Pseudo, RenderMode Mode), CssComputedStyle> _cache = new();
    // Sparse computed-style memo: the specified + sparse-inheritance projection (no
    // initial-value backfill) that the HtmlBridge's GetComputedProps consumes. Keyed by
    // element (principal box; pseudo-elements are not on this recursion). Cleared with
    // _cache in InvalidateAll, so it shares the exact same correctness lifecycle.
    private readonly ConcurrentDictionary<(DomElement Element, string? Pseudo, RenderMode Mode), CssComputedStyle> _sparseCache = new();
    // Memoizes the declared cascade winners (stylesheets + optional inline) per
    // (element, pseudo, includeInline). The declared cascade is the hot inner step
    // shared by every GetComputedStyle/GetCascadedStyle/GetCascadedDeclaredValues
    // query — for a single box projection it is re-derived many times over — and,
    // unlike the computed-style _cache, was previously recomputed from scratch each
    // time (linear selector scan of every UA + author rule). Cleared alongside
    // _cache in InvalidateAll, so it shares the exact same correctness lifecycle.
    private readonly ConcurrentDictionary<(DomElement Element, string? Pseudo, bool IncludeInline, RenderMode Mode), CascadedDeclarations> _declaredCascadeCache = [];
    // Memoizes the renderer-facing cascade projection — GetCascadedStyle's whole result, not just
    // the declared winners _declaredCascadeCache holds. Everything between the two (custom-property
    // and var() resolution, CSS-wide keywords, shorthand expansion, attr() substitution, relative
    // font-weight) was recomputed on every call, and one render calls it once per box, so within a
    // single render this memo saves nothing by itself. It exists as the *store* item #12's warm pass
    // writes into: the renderer resolves every element's cascade on N threads before the box walk,
    // and the box walk then reads results instead of computing them. Same lifecycle and same
    // generation guard as the sibling caches. The returned map is shared and read-only to callers.
    private readonly ConcurrentDictionary<(DomElement Element, string? Pseudo, bool IncludeInline, RenderMode Mode), IReadOnlyDictionary<string, string>> _cascadedStyleCache = [];
    // Each element's resolved custom properties (GetResolvedCustomProperties): its parent's map and its
    // own cascade, finalized. Every descendant's map starts from it, so without the memo each element's
    // styles rebuilt the maps of all its ancestors. Same lifecycle and generation guard as the others.
    private readonly ConcurrentDictionary<(DomElement Element, RenderMode Mode), IReadOnlyDictionary<string, string>> _customPropertyCache = new();
    // The color of the text of the elements that one inside them has asked for (DeclaredTextColor). Without
    // the memo each would look for it up to the nearest ancestor that declares one. Same lifecycle and
    // generation guard as the others.
    private readonly ConcurrentDictionary<(DomElement Element, RenderMode Mode), string?> _textColorCache = new();
    // Whether their color scheme is a dark one (IsDark), for the same reason.
    private readonly ConcurrentDictionary<(DomElement Element, RenderMode Mode), bool> _darkSchemeCache = new();
    // And their font size in the renderer (RendererFontSizeOf), for the same reason.
    private readonly ConcurrentDictionary<(DomElement Element, RenderMode Mode), CssFontSize> _fontSizeCache = new();
    // The flow that elements pass down to their children (FlowOf), by render mode. Most documents declare
    // none, and without the memo each element with a flow-relative property and each size container would
    // mean a walk up to the root. Same lifecycle and generation guard as the others, but not sharded, and
    // guarded by _sync: a cascade or a container asks once at most, so that to fill and to clear a
    // ConcurrentDictionary would cost more than the lock does.
    private readonly Dictionary<(DomElement Element, RenderMode Mode), CssFlow> _flows = [];

    // Under _sync, track only keys beyond the usual principal box in continuous standards mode.
    // Targeted invalidation can remove the usual keys directly and look up the rest by element.
    private readonly Dictionary<DomElement, HashSet<(string? Pseudo, RenderMode Mode)>> _cacheVariants = [];
    // Bumped by InvalidateAll; a declared-cascade computation captures it up front and
    // only memoizes its result if it is unchanged at the end, so a mid-cascade
    // stylesheet re-sync (host callback during selector matching, see the _sheets
    // snapshot note in GetCascadedDeclarationMap) can never store a stale entry.
    private int _cacheGeneration;
    // Whether a memo has held a result since InvalidateAll last cleared them. It runs for every DOM change,
    // and a run of changes finds nothing to clear after the first. Asking the memos themselves is slow:
    // ConcurrentDictionary.IsEmpty takes every lock of an empty dictionary, and one that has held a
    // document's styles keeps hundreds of them.
    private bool _hasMemoizedResults;
    // Bumped only when the *stylesheets* or the environment change — never by a DOM mutation.
    // The rule index is a function of the sheets alone, and _cacheGeneration is bumped on every
    // mutation that could affect a style, so keying the index on that would rebuild it constantly for
    // no reason.
    private int _sheetGeneration;
    // Rule indexes are immutable after construction and shared under _sync. Screen and
    // dimension-independent print indexes have one entry per document mode. Only the exact
    // print-size entries need eviction.
    private readonly record struct RuleIndexMode(bool QuirksMode, bool Print, int Width, int Height);
    private const int PrintRuleIndexCapacity = 8;
    private readonly Dictionary<RuleIndexMode, CssCascadeRuleIndex> _ruleIndexes = [];
    private Queue<RuleIndexMode>? _printRuleIndexOrder;
    private int _ruleIndexGeneration = -1;
    // The document's @custom-media definitions for _sheetGeneration (Media Queries 5 §3).
    // Collected from every registered sheet rather than resolved in place, because a custom
    // media query is document-global: a definition below the @media rule that references it
    // still applies to it. Shares the sheet generation, so it is rebuilt exactly when the
    // rule index is and is never stale against the sheets it was collected from.
    private CustomMediaRegistry _customMedia = CustomMediaRegistry.Empty;
    private int _customMediaGeneration = -1;
    private readonly HashSet<DomDocument> _observedDocuments = [];
    private CssEnvironment _environment = CssEnvironment.Headless;
    // Host-supplied override for an element's inline declaration block. The HtmlBridge
    // sets this to its live ElementRuntimeState inline map (the authoritative inline the
    // JS `el.style.X=` setters and the anchor resolver mutate, which never reaches the DOM
    // `style` attribute). Null = read the `style` attribute as usual.
    private Func<DomElement, string?>? _inlineStyleProvider;

    /// <summary>
    /// Overrides the source of each element's inline declaration block. When set, the
    /// cascade reads inline style from <paramref name="provider"/> (returning the inline
    /// CSS text, or <c>null</c> for none) instead of the element's <c>style</c> attribute.
    /// The HtmlBridge uses this to feed its live ElementRuntimeState inline map — the
    /// authoritative inline source its JS setters and anchor resolver mutate but which
    /// never reaches the DOM <c>style</c> attribute. Invalidates cached results, since the
    /// inline source feeding the cascade has changed.
    /// </summary>
    public void SetInlineStyleSource(Func<DomElement, string?>? provider)
    {
        _inlineStyleProvider = provider;
        InvalidateAll();
    }

    /// <summary>Registers a parsed stylesheet under the given cascade origin.</summary>
    /// <remarks>
    /// For a page without shadow trees, and for a sheet of the user agent or the user, which applies in every
    /// tree. A sheet of a page that has some needs <see cref="AddStyleSheet(CssStyleSheet, DomNode)"/>: without
    /// its tree its rules apply to every element they match, its <c>:host</c> to any element inside a shadow
    /// tree and not to the host, and its <c>::slotted()</c> to none.
    /// </remarks>
    public void AddStyleSheet(CssStyleSheet sheet, CssOrigin origin = CssOrigin.Author)
    {
        ArgumentNullException.ThrowIfNull(sheet);
        Register(new StyleSheetEntry(sheet, origin));
    }

    /// <summary>
    /// Registers a parsed stylesheet that belongs to a tree, as that of a <c>&lt;style&gt;</c> in it does.
    /// </summary>
    /// <param name="sheet">The sheet, which counts as the author's.</param>
    /// <param name="tree">
    /// The root of the tree: the document, or a shadow root. It is what <c>GetRootNode()</c> gives for the
    /// <c>&lt;style&gt;</c>.
    /// </param>
    /// <remarks>
    /// <para>
    /// Its rules are for the elements of that tree. From a shadow tree they are with <c>:host</c> for the
    /// element that hosts it, and with <c>::slotted()</c> for the elements in its slots (CSS Scoping 1 §3.2).
    /// Those two are elements of the page, or of the component around this one, whose own rules win over these
    /// whatever their specificity, and lose where both are <c>!important</c>.
    /// </para>
    /// <para>
    /// Once a sheet has come with its tree, every element inherits in the flat tree (§3.4): what is in a slot
    /// from the slot, and what is at the top of a shadow tree from the host.
    /// </para>
    /// <para>
    /// A sheet that comes from an element should come with that too, by
    /// <see cref="AddStyleSheet(CssStyleSheet, DomElement, DomNode)"/>.
    /// </para>
    /// </remarks>
    public void AddStyleSheet(CssStyleSheet sheet, DomNode tree)
    {
        ArgumentNullException.ThrowIfNull(sheet);
        ArgumentNullException.ThrowIfNull(tree);
        Register(new StyleSheetEntry(sheet, CssOrigin.Author, tree));
    }

    /// <summary>Registers the parsed stylesheet of a <c>&lt;style&gt;</c> or <c>&lt;link&gt;</c>.</summary>
    /// <param name="sheet">The sheet, which counts as the author's.</param>
    /// <param name="owner">
    /// That element. Its parent is the root of an <c>@scope</c> that does not say where it starts (CSS Cascade 6
    /// §"scope-limits"). In a sheet that comes without its owner, the rules of such an <c>@scope</c> apply to
    /// nothing in a page, and to the host and its whole tree in a shadow tree. The element may move, as its
    /// place is looked up when a style is asked for.
    /// </param>
    /// <param name="tree">
    /// The root of the tree it is in, for which see <see cref="AddStyleSheet(CssStyleSheet, DomNode)"/>, or null
    /// to have the rules apply to every element they match, as for a page without shadow trees.
    /// </param>
    public void AddStyleSheet(CssStyleSheet sheet, DomElement owner, DomNode? tree)
    {
        ArgumentNullException.ThrowIfNull(sheet);
        ArgumentNullException.ThrowIfNull(owner);
        Register(new StyleSheetEntry(sheet, CssOrigin.Author, tree, owner));
    }

    // Whether a sheet has come with its tree. A host that gives none, such as a renderer that draws no shadow
    // trees, has its elements inherit from their parents.
    private volatile bool _followsFlatTree;

    /// <summary>The element around <paramref name="element"/>, which it inherits from and where its containers are.</summary>
    private DomElement? ParentOf(DomElement element) =>
        _followsFlatTree ? CssTreeContexts.ParentInFlatTree(element) : element.ParentElement;

    private void Register(StyleSheetEntry entry)
    {
        lock (_sync)
        {
            _sheets.Add(entry);
            _followsFlatTree |= entry.Tree is not null;
            _sheetGeneration++;
            ForgetWhatRulesSee();
            InvalidateAll();
        }
    }

    /// <summary>
    /// Registers a parsed stylesheet under the given cascade origin, resolving any leading
    /// <c>@import</c> rules using the provided <paramref name="loader"/>.
    /// </summary>
    public void AddStyleSheet(
        CssStyleSheet sheet,
        ICssStyleSheetLoader loader,
        CssOrigin origin = CssOrigin.Author,
        string? baseUrl = null)
    {
        ArgumentNullException.ThrowIfNull(sheet);
        ArgumentNullException.ThrowIfNull(loader);
        var resolved = CssImportResolver.ResolveImports(sheet, loader, baseUrl);
        AddStyleSheet(resolved, origin);
    }

    /// <summary>Removes all registered stylesheets.</summary>
    public void ClearStyleSheets()
    {
        lock (_sync)
        {
            if (_sheets.Count == 0)
                return;
            _sheets.Clear();
            _followsFlatTree = false;
            _sheetGeneration++;
            ForgetWhatRulesSee();
            InvalidateAll();
        }
    }

    /// <summary>
    /// Updates the environment (viewport) used for media-query and
    /// viewport-relative length resolution, clearing cached results.
    /// </summary>
    public void UpdateEnvironment(CssEnvironment environment)
    {
        if (_environment.Equals(environment))
            return;
        _environment = environment;
        lock (_sync)
            _sheetGeneration++;
        InvalidateAll();
    }

    /// <summary>
    /// Evaluates a media-query list against the supplied CSS environment using the
    /// same evaluator that filters stylesheet rules in this engine.
    /// </summary>
    public static bool MatchesMediaQuery(string query, CssEnvironment environment) =>
        EvaluateMediaQuery(query, environment.ViewportWidth, environment.ViewportHeight);

    /// <summary>
    /// Reports whether an <c>@supports</c> prelude is a grammatically valid
    /// <c>&lt;supports-condition&gt;</c>. A malformed condition (for example a
    /// declaration missing its parentheses) is invalid and its rules do not apply.
    /// Note this is grammatical validity only — whether the rule's contents
    /// participate in the cascade additionally requires the condition to evaluate
    /// to true (an unsupported feature query is valid syntax but false).
    /// </summary>
    public static bool IsValidSupportsCondition(string condition) =>
        SupportsConditionSyntax.IsValidCondition(condition);

    /// <summary>
    /// Computes the immutable computed style for <paramref name="element"/>,
    /// optionally for a <paramref name="pseudoElement"/> such as
    /// <c>"::before"</c>. Results are cached until a relevant DOM mutation or a
    /// stylesheet/environment change invalidates them. As in browsers, a flow-relative
    /// longhand such as <c>margin-inline-start</c> always has the value of the physical one
    /// that it stands for on the element, which is up to its writing mode and direction.
    /// </summary>
    public CssComputedStyle GetComputedStyle(
        DomElement element,
        CssEnvironment? environment = null,
        string? pseudoElement = null)
    {
        if (element is null)
            return CssComputedStyle.Empty;

        if (environment is { } env && !env.Equals(_environment))
            UpdateEnvironment(env);

        ObserveDocument(element);

        var normalizedPseudo = NormalizePseudoElement(pseudoElement);
        var key = (element, normalizedPseudo, RenderMode.Current);
        if (_cache.TryGetValue(key, out var cached))
            return cached;

        // Computed outside any lock: ComputeStyle re-enters the host (selector matching → DOM
        // bridge) which may mutate this engine's stylesheets, and it recurses into the ancestor
        // chain. Two threads computing the same key for the same generation store equal snapshots
        // (last writer wins). A computation that raced an invalidation is returned but not stored:
        // stored, it would outlive the InvalidateAll that should have discarded it.
        var generation = CaptureCacheGeneration();
        var snapshot = ComputeStyle(element, normalizedPseudo, []);
        StoreIfCurrent(_cache, key, snapshot, generation);
        return snapshot;
    }

    /// <summary>
    /// Returns the full computed-style pipeline for <paramref name="element"/> —
    /// cascade winners (stylesheets + inline), custom-property/<c>var()</c> resolution,
    /// shorthand expansion, CSS-wide keyword handling, <c>attr()</c> length substitution,
    /// relative font-weight resolution, inheritance backfill, form-control size synthesis
    /// and logical-size aliases — but <em>without</em> the initial-value backfill that
    /// <see cref="GetComputedStyle"/> applies. An undeclared, non-inherited property is
    /// therefore <em>absent</em> from the returned map (reads back as <c>null</c>) instead
    /// of resolving to its initial value.
    /// </summary>
    /// <remarks>
    /// This is the "specified + inherited, no initials" view that layout-adjacent bridge
    /// consumers (anchor positioning, sticky, position-area, hit-testing) depend on: their
    /// branch logic keys on a property being undeclared (<c>null</c>) rather than sitting at
    /// its initial value, so the full-initials <see cref="GetComputedStyle"/> map would flip
    /// those branches. It differs from <see cref="GetCascadedStyle"/> by performing the
    /// inheritance backfill, form-control sizing, and logical-size aliasing that computed
    /// style needs; it differs from <see cref="GetComputedStyle"/> only by skipping the
    /// initial-value backfill, and with it that an <c>overflow</c> of <c>visible</c> becomes <c>auto</c>
    /// beside an axis that scrolls. The result is a fresh, caller-owned map (not cached and not
    /// shared) — callers that need memoization cache it on their side. Of the inherited
    /// properties, the common ones such as <c>color</c> and those of the font are always there,
    /// and any other only if the element or an ancestor declares it.
    /// <param name="sparseInheritance">When <c>true</c>, inherited properties are backfilled
    /// from the parent's <em>sparse</em> projection (a nowhere-declared inherited property stays
    /// absent) rather than the parent's full computed style. This is the "specified + sparse
    /// inheritance" view the HtmlBridge's layout/anchor consumers depend on; the default
    /// (<c>false</c>) keeps the full-inheritance behaviour. Where <c>pointer-events</c> is absent, the
    /// hit test of HtmlBridge looks for the inherited value by itself, so it is there only where that is
    /// certain, like most inherited properties: not for an <c>inherit</c> or an <c>unset</c> with nothing
    /// declared further up, and not on an SVG element that does not declare it, where an attribute can
    /// set it.</param>
    /// </remarks>
    public IReadOnlyDictionary<string, string> GetSparseComputedStyle(
        DomElement element,
        string? pseudoElement = null,
        bool sparseInheritance = false)
    {
        // Fresh even when empty: the shared EmptyReadOnlyMap is a Dictionary a caller that owns its
        // result could fill, and every later null query here and in GetCascadedStyle would see it.
        if (element is null)
            return new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        ObserveDocument(element);

        // Principal-box sparse inheritance goes through the cached recursion so the ancestor
        // chain is materialised once per invalidation generation (bridge callers query many
        // elements of the same subtree). Pseudo-elements are off this recursion. The cached map is
        // also every descendant's inheritance source, so the caller gets a copy: handing out the
        // cached instance let a caller that owns its result, as documented, edit later answers.
        if (sparseInheritance && pseudoElement is null)
            return ResolveColors(GetSparseComputedStyleInternal(element, []));

        return ResolveColors(ComputeStyle(
            element,
            NormalizePseudoElement(pseudoElement),
            [],
            backfillInitials: false,
            sparseInheritance: sparseInheritance));
    }

    /// <summary>
    /// A new map with what is in that of <paramref name="style"/>, but for each color that is <c>currentcolor</c> the
    /// value that it reads as.
    /// </summary>
    private static Dictionary<string, string> ResolveColors(CssComputedStyle style)
    {
        var properties = style.AsMap();
        var map = properties is ComputedStyleMap shared
            ? shared.Copy()
            : new Dictionary<string, string>(properties, StringComparer.OrdinalIgnoreCase);
        foreach (var (property, value) in SnapshotWhere(map, static (_, value) => IsKeyword(value, "currentcolor")))
            map[property] = CssComputedStyle.Resolve(map, property, value);
        return map;
    }

    /// <summary>
    /// Returns the cascade-winning <em>declared</em> values for
    /// <paramref name="element"/> from the registered stylesheets only: the raw
    /// author values after origin/importance/specificity/source-order resolution
    /// and value validation, but <em>without</em> inline styles, inheritance,
    /// shorthand expansion, custom-property resolution, or initial-value backfill.
    /// This is the specified-value view consumers such as anchor positioning need,
    /// where an undeclared property must be reported as absent rather than as its
    /// initial value (which <see cref="GetComputedStyle"/> would supply). A flow-relative
    /// longhand such as <c>margin-inline-start</c> is there by its own name and by that of the
    /// physical one it stands for on this element, both with the value that wins. A shorthand with a
    /// <c>var()</c> is there by its own name only, and a longhand that it has won is absent: what it gets
    /// shows when that is substituted, and not before. Where <c>all</c> wins, a property has the value of
    /// that, which is the same for each, but one that nothing else declares is absent. A value has white
    /// space between any two of its parts, also where the sheet leaves it out.
    /// </summary>
    public IReadOnlyDictionary<string, string> GetCascadedDeclaredValues(
        DomElement element,
        string? pseudoElement = null)
    {
        if (element is null)
            return new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        ObserveDocument(element);
        var declared = GetCascadedDeclarationMap(element, NormalizePseudoElement(pseudoElement), includeInlineStyle: false);
        // A copy, as the memoized map is shared, without the longhands of a shorthand with a var(). Only the
        // shorthand itself has a value while it is pending: its text.
        var values = new Dictionary<string, string>(declared.Values, StringComparer.OrdinalIgnoreCase);
        foreach (var longhand in declared.Pending?.Keys ?? [])
        {
            if (values[longhand].Length == 0)
                values.Remove(longhand);
        }

        AddLogicalNames(values, declared.Logical);
        return values;
    }

    /// <summary>
    /// Returns the cascade-resolved values for <paramref name="element"/> intended for
    /// the HTML renderer's box projection: cascade winners from all registered
    /// stylesheets (origin/importance/specificity/source order), with custom-property
    /// and <c>var()</c> resolution, shorthand expansion, CSS-wide keyword handling,
    /// <c>attr()</c> length substitution, and relative font-weight resolution — but
    /// <em>without</em> inheritance backfill, initial-value backfill, or the
    /// form-control/logical-size synthesis that <see cref="GetComputedStyle"/> performs.
    /// </summary>
    /// <remarks>
    /// This mirrors what the legacy renderer cascade assigns from matched rules: only
    /// explicitly-cascaded longhands, so the renderer keeps its own per-box defaults and
    /// its own inheritance pass for everything not declared here. The <c>inherit</c>
    /// keyword is folded to the parent element's computed value (its used meaning), since
    /// the renderer projects concrete values rather than CSS-wide keywords. Inline
    /// <c>style=</c> participates in the same cascade when <paramref name="includeInlineStyle"/>
    /// is set; the default remains stylesheet-only for declared-style consumers.
    /// <para>
    /// The keyword stays for a font size that only the renderer can know, such as that of a parent with
    /// <c>calc(1em + 4px)</c>. A pseudo-element, whose box has inherited it by then, has no font size here.
    /// </para>
    /// <para>
    /// A flow-relative longhand and the physical one that it stands for on this element are one property, and
    /// what wins in the cascade is there by the physical name. Only in vertical text a size that is declared by
    /// its flow-relative name alone keeps that, by which the renderer knows the axis.
    /// </para>
    /// <para>
    /// Next to the radius of a corner, a <c>border-radius</c> says what has won for each of them, and not what is
    /// declared. So it does not matter which of the two comes first.
    /// </para>
    /// <para>
    /// A line height in em is in px here, and so are the other lengths that are inherited, as the renderer lets an
    /// element inherit what is written, and that would be of its own font size.
    /// </para>
    /// <para>
    /// A font size that goes back to a keyword, as it does where nobody declares one, is smaller in the generic
    /// <c>monospace</c> family. The renderer does that for a keyword, and not for <c>1.5em</c> of one. So an element that
    /// has this family where its parent has another, or the other way round, has its font size in px here. It has that
    /// even if it declares none, where the renderer would let it inherit a length.
    /// </para>
    /// <para>
    /// An <c>overflow</c> of <c>overlay</c> is <c>auto</c> here, which is the word for it that the renderer knows.
    /// </para>
    /// <para>
    /// A <c>list-style</c> is here without its longhands, as the renderer takes it apart. Where another declaration
    /// has won for one of these they are here instead of it, because the renderer would undo that one.
    /// </para>
    /// <para>
    /// A border that is declared without a color is <c>currentcolor</c>, and so can a background be. The renderer
    /// does not know that keyword in these two, so they have the color of the text here. Where no declaration has
    /// one the keyword stays: the color can come from an attribute, which is not in the cascade.
    /// </para>
    /// <para>
    /// In the color of the text itself, such as <c>color-mix(in oklab, currentcolor 50%, transparent)</c>, the keyword is
    /// the inherited color, which is here in its place.
    /// </para>
    /// <para>
    /// A <c>border-spacing</c> that is inherited is left out, as the renderer inherits by itself and knows the
    /// <c>cellspacing</c> of a table around. It is here on an element with such an attribute of its own, which the
    /// renderer would let count over it.
    /// </para>
    /// </remarks>
    public IReadOnlyDictionary<string, string> GetCascadedStyle(
        DomElement element,
        string? pseudoElement = null,
        bool includeInlineStyle = false)
    {
        if (element is null)
            return EmptyReadOnlyMap;

        ObserveDocument(element);

        var key = (element, NormalizePseudoElement(pseudoElement), includeInlineStyle, RenderMode.Current);
        if (_cascadedStyleCache.TryGetValue(key, out var cached))
            return cached;

        var generation = CaptureCacheGeneration();
        var computed = ComputeCascadedStyle(key.element, key.Item2, [], key.includeInlineStyle);

        // A visited link, and what is inside it, take their colours from the visited style.
        if (!CssVisitedLinkMatching.Active && IsInsideVisitedLink(element))
        {
            Dictionary<string, string> visited;
            using (CssVisitedLinkMatching.Enter())
                visited = ComputeCascadedStyle(key.element, key.Item2, [], key.includeInlineStyle);

            TakeVisitedColors(computed, visited);
        }

        // Same guard as GetCascadedDeclarationMap, and for the same reason: selector matching can
        // call back into the host mid-cascade and re-sync the stylesheets, so a result derived from
        // the pre-re-sync sheets must not be published.
        StoreIfCurrent(_cascadedStyleCache, key, computed, generation);
        return computed;
    }

    // ───────────────── :visited ─────────────────
    //
    // Chromium styles a visited link twice. Its style -- the one getComputedStyle, querySelector and
    // every other query answer from -- is computed as if no link were visited. A visited link and
    // everything inside it also get a visited style, computed with :visited matching that link and
    // :link not (CssVisitedLinkMatching), and only its colours are painted: a page cannot make a
    // visited link bigger, bolder or a different shape, so it cannot find out which links are visited
    // by measuring them. Only GetCascadedStyle, the renderer's cascade, does this, and only for a link a
    // renderer's provider reports visited (CssElementState.Visited).

    /// <summary>The properties a visited link takes from its visited style: Chromium's visited-dependent colours.</summary>
    private static readonly string[] VisitedDependentProperties =
    [
        "color", "background-color",
        "border-top-color", "border-right-color", "border-bottom-color", "border-left-color",
        "outline-color", "column-rule-color", "text-decoration-color", "text-emphasis-color", "caret-color",
        "fill", "stroke", "-webkit-text-fill-color", "-webkit-text-stroke-color",
    ];

    /// <summary>
    /// Whether <paramref name="element"/> is a visited link or inside one: whether the nearest link that
    /// is it or one of its ancestors is one the provider reports visited.
    /// </summary>
    private bool IsInsideVisitedLink(DomElement element)
    {
        if (stateProvider is null)
            return false;

        for (var current = element; current is not null; current = ParentOf(current))
        {
            if (CssSelectorMatcher.IsLink(current))
                return (stateProvider.GetElementState(current) & CssElementState.Visited) != 0;
        }

        return false;
    }

    /// <summary>
    /// Replaces the colours of <paramref name="unvisited"/>, a visited link's style, with those of its
    /// visited style, as Chromium paints them.
    /// </summary>
    /// <remarks>
    /// <para>
    /// A colour the visited style leaves undeclared is undeclared here too, so it is inherited or
    /// initial as in the visited style: a page that styles only <c>a:link</c> leaves its visited links
    /// the colour the user agent's <c>:visited</c> rule gives them, or their parent's.
    /// </para>
    /// <para>
    /// A visited colour keeps the alpha of the unvisited one, so <c>:visited</c> cannot show what the
    /// link's own style hides: <c>a:visited { background-color: yellow }</c> paints nothing over a link
    /// whose background is transparent. And a visited background left transparent, or not declared,
    /// is the unvisited one -- Chromium's own exception, so that the rule above does not paint every
    /// visited link with a background black.
    /// </para>
    /// </remarks>
    private static void TakeVisitedColors(Dictionary<string, string> unvisited, Dictionary<string, string> visited)
    {
        foreach (var property in VisitedDependentProperties)
        {
            unvisited.TryGetValue(property, out var unvisitedValue);
            var isBackground = property == "background-color";

            if (!visited.TryGetValue(property, out var visitedValue))
            {
                if (!isBackground)
                    unvisited.Remove(property);
                continue;
            }

            if (isBackground && CssValueParser.TryParseColor(visitedValue, out var background) && background == default)
                continue;

            unvisited[property] = WithAlphaOf(visitedValue, unvisitedValue, isBackground);
        }
    }

    /// <summary>
    /// <paramref name="visitedValue"/> with the alpha of <paramref name="unvisitedValue"/>: of an
    /// undeclared background, which is transparent, or else opaque when it is not a colour this can
    /// read (<c>currentcolor</c>, an inherited colour).
    /// </summary>
    private static string WithAlphaOf(string visitedValue, string? unvisitedValue, bool isBackground)
    {
        if (!CssValueParser.TryParseColor(visitedValue, out var visitedColor))
            return visitedValue;

        var alpha = unvisitedValue is null
            ? (isBackground ? (byte)0 : (byte)255)
            : CssValueParser.TryParseColor(unvisitedValue, out var unvisitedColor) ? unvisitedColor.Alpha : (byte)255;

        if (alpha == visitedColor.Alpha)
            return visitedValue;

        return alpha == 255
            ? FormattableString.Invariant($"rgb({visitedColor.Red}, {visitedColor.Green}, {visitedColor.Blue})")
            : FormattableString.Invariant($"rgba({visitedColor.Red}, {visitedColor.Green}, {visitedColor.Blue}, {Math.Round(alpha / 255.0, 3)})");
    }

    private static readonly IReadOnlyDictionary<string, string> EmptyReadOnlyMap =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

    private Dictionary<string, string> ComputeCascadedStyle(
        DomElement element,
        string? pseudoElement,
        HashSet<DomElement> ancestorsInProgress,
        bool includeInlineStyle)
    {
        // Parent computed style — used only to resolve the CSS-wide keywords and a relative
        // font-weight, never to backfill inherited properties (the renderer's own InheritStyle
        // does that). Few elements declare either, so it is computed when first asked for.
        var parentProps = new Lazy<IReadOnlyDictionary<string, string>?>(
            () => GetInheritedStyle(InheritanceParent(element, pseudoElement), ancestorsInProgress)?.AsMap(),
            LazyThreadSafetyMode.None);

        // 1. Cascade declarations from all registered stylesheets and, when requested,
        // the inline declaration block at author origin with inline specificity.
        // 2. Custom properties: inheritance, registered defaults, var().
        var computed = CreateStyleMap(element, pseudoElement, includeInlineStyle, hasInitials: true, shareCustomProperties: false, out _);

        // 3. Shorthand expansion, for a shorthand with a vendor prefix. The cascade has set the longhands of
        // the others. It fills in every longhand that is missing, so it comes before step 4, which removes
        // those that a keyword resets to nothing. Then `all`, for the properties that nothing else sets.
        ExpandPhysicalShorthands(computed);
        SettleInheritedSpacing(computed, element, pseudoElement, parentProps);
        ExpandAll(computed, pseudoElement, parentProps);

        // 4. attr() length substitution, and CSS-wide keywords (initial/unset/revert resolved; inherit
        // preserved here).
        ResolveLengthAttrFunctions(computed, element, _attributesReadByAttr);
        var declaredFontSize = TakeDeclaredFontSize(computed);
        ResolveCssWideKeywordProperties(computed, parentProps, forRenderer: true);

        // 5. Relative font-weight keywords need the inherited numeric weight.
        ResolveFontWeightKeywords(computed, parentProps);

        // 5b. The renderer compares writing modes and overflows with the current keywords.
        ResolveWritingMode(computed);
        ResolveOverlayKeyword(computed);

        // 6. Fold any remaining `inherit` to the parent's computed (used) value so the
        // renderer projects a concrete value. Drop it if the parent has none.
        FoldInheritKeyword(computed, parentProps, forRenderer: true);
        ResolveInheritedColor(computed, element, parentProps);
        // The renderer takes a keyword that is left (see InheritedValue) for what is written at the element of a
        // pseudo-element. The box of that has the right font size already.
        if (pseudoElement is not null && IsKeyword(computed.GetValueOrDefault("font-size"), "inherit"))
            computed.Remove("font-size");
        GiveListStyleOnce(computed);

        // 7. Last, as what a size inherits is that of the same physical name.
        var cascade = GetCascadedDeclarationMap(element, pseudoElement, includeInlineStyle);
        NameForRenderer(computed, cascade);
        ResolveCurrentColorForRenderer(computed, element, pseudoElement);
        FitFontSizeToFamily(computed, declaredFontSize, element, pseudoElement);
        if (MayHaveFontRelativeLengths(computed, cascade) &&
            FontSizeInRenderer(computed, declaredFontSize, element, pseudoElement) is { } fontSize)
        {
            ResolveFontRelativeLengths(computed, fontSize);
        }

        return computed;
    }

    /// <summary>
    /// Leaves in <paramref name="computed"/>, a style for the renderer, either <c>list-style</c>, which that takes
    /// apart by itself, or its longhands, if another declaration has won for one of them. The renderer would undo that
    /// one if it came to <c>list-style</c> after it.
    /// </summary>
    private static void GiveListStyleOnce(Dictionary<string, string> computed)
    {
        if (!computed.TryGetValue(ListStyle, out var value))
            return;

        var longhands = ShorthandLonghands(ListStyle, value);
        if (Array.TrueForAll(longhands, longhand => computed.GetValueOrDefault(longhand.Name) == longhand.Value))
        {
            foreach (var longhand in longhands)
                computed.Remove(longhand.Name);
        }
        else
        {
            computed.Remove(ListStyle);
        }
    }

    /// <summary>
    /// The element a style inherits from: a pseudo-element's is its originating element, and a
    /// principal box's its parent element.
    /// </summary>
    private DomElement? InheritanceParent(DomElement element, string? pseudoElement) =>
        pseudoElement is null ? ParentOf(element) : element;

    /// <summary>
    /// The computed style of <paramref name="parent"/>, or its sparse projection, as a style inherits
    /// it. Null without a parent, and for one whose own style is in progress: a cycle in a malformed
    /// tree.
    /// </summary>
    private CssComputedStyle? GetInheritedStyle(
        DomElement? parent,
        HashSet<DomElement> ancestorsInProgress,
        bool sparse = false)
    {
        if (parent is null || !ancestorsInProgress.Add(parent))
            return null;

        try
        {
            return sparse
                ? GetSparseComputedStyleInternal(parent, ancestorsInProgress)
                : GetComputedStyleInternal(parent, ancestorsInProgress);
        }
        finally
        {
            ancestorsInProgress.Remove(parent);
        }
    }

    /// <summary>
    /// Replaces each <c>inherit</c> in <paramref name="computed"/> by the value of the parent. Returns the properties that the
    /// parent does not have, which are gone then, or null if there are none.
    /// </summary>
    private static List<string>? FoldInheritKeyword(
        Dictionary<string, string> computed,
        Lazy<IReadOnlyDictionary<string, string>?> parentProps,
        bool forRenderer)
    {
        List<string>? missing = null;
        foreach (var (key, _) in SnapshotWhere(computed, static (key, value) =>
            !IsCustomProperty(key) && IsKeyword(value, "inherit")))
        {
            // The parent may have the initial value here only because another one comes from an attribute, such as the
            // type of a list. The renderer knows that, and inherits these properties by itself.
            if (parentProps.Value is { } parent && parent.TryGetValue(key, out var inherited) && !string.IsNullOrWhiteSpace(inherited) &&
                !(forRenderer && RareInitialValues.GetValueOrDefault(key) == inherited))
            {
                computed[key] = InheritedValue(key, inherited, forRenderer);
            }
            else
            {
                computed.Remove(key);
                (missing ??= []).Add(key);
            }
        }

        return missing;
    }

    /// <summary>
    /// What an element gets for a <paramref name="property"/> that it inherits by a keyword: <paramref name="value"/>, which
    /// is the one in the computed style of its parent.
    /// </summary>
    /// <remarks>
    /// A font size that the engine cannot compute, such as <c>calc(1em + 4px)</c>, or <c>2em</c> inside of that, is in the
    /// style as it is written, and would come to 4px more for this element, or to twice as much. Only the renderer can know
    /// it, so it gets the keyword, and takes the size of the parent's box. The others are keywords or in px.
    /// </remarks>
    private static string InheritedValue(string property, string value, bool forRenderer) =>
        forRenderer && property == "font-size" && !KeywordFontSizes.ContainsKey(value.Trim()) &&
        !(CssValueParser.TryParseNumeric(value, out var size) && size.Unit == CssUnit.Px) ? "inherit" : value;

    // ---- Computed font size ------------------------------------------------
    //
    // CSS Fonts 4 §2.5: font-size computes to an absolute length. The engine resolves every value
    // whose length depends on where the element sits -- em, percentages, larger/smaller, math, rem
    // and the viewport units -- and converts absolute units to px. The absolute-size
    // keywords (small, medium, ...) are left as written: they mean the same thing wherever they are
    // inherited, and the renderer sizes a keyword by the family it reaches (13px rather than 16px
    // for monospace), which a px value would lose. ex, ch, calc() and the like need font metrics or
    // arithmetic the engine does not have, and also stay as written.
    //
    // A size in px can go back to a keyword as well: the initial one, and what is relative to a keyword.
    // That is another size for a child whose family is of the other kind, so a style has a CssFontSize
    // next to the text, and its children have theirs from that.

    // The sizes that Chromium gives CSS Fonts 4 §2.5's absolute-size keywords, in px: in most fonts, where the
    // generic monospace is the only family, and there in quirks mode. For monospace, not all of them are 13/16 of
    // the usual size, as medium is. The renderer has the same table (KeywordFontSizePoints in Broiler.Layout's
    // CssBoxProperties), and a size that changes here has to change there.
    private static readonly Dictionary<string, (double Px, double MonospacePx, double QuirksMonospacePx)> KeywordFontSizes =
        new(StringComparer.OrdinalIgnoreCase)
        {
            ["xx-small"] = (9, 9, 9),
            ["x-small"] = (10, 10, 9),
            ["small"] = (13, 12, 10),
            ["medium"] = (CssMetrics.DefaultFontSizePx, 13, 13),
            ["large"] = (18, 16, 16),
            ["x-large"] = (24, 20, 20),
            ["xx-large"] = (32, 26, 26),
            ["xxx-large"] = (48, 39, 40),
            ["-webkit-xxx-large"] = (48, 39, 40), // The older name of xxx-large.
        };

    // What is relative to a keyword has a size for each kind of font, too. The one for monospace is 13/16 of the other,
    // whatever it is for the keyword itself.
    private const double MonospaceSizeRatio = 13.0 / 16.0;

    // CSS Fonts 4 §2.5: larger/smaller scale the parent's size by this ratio.
    private const double RelativeSizeRatio = 1.2;

    /// <summary>
    /// What <paramref name="style"/> declares for the font size, as it is written, or null. The style has the result of a
    /// calculation after this, and what a CSS-wide keyword stands for soon, and neither says what it goes back to.
    /// </summary>
    private static string? TakeDeclaredFontSize(Dictionary<string, string> style)
    {
        if (style.TryGetValue("font-size", out var declared))
            style["font-size"] = Calculate("font-size", declared);
        return declared;
    }

    /// <summary>
    /// The font size of an element that has <paramref name="declared"/> one and whose parent has the
    /// <paramref name="inherited"/> one. Its style, <paramref name="computed"/>, gets it in px, unless it is a keyword or the
    /// engine does not know it.
    /// </summary>
    private CssFontSize ResolveComputedFontSize(
        Dictionary<string, string> computed,
        string? declared,
        CssFontSize inherited,
        DomElement? parentElement,
        HashSet<DomElement> ancestorsInProgress)
    {
        var family = computed.GetValueOrDefault("font-family");
        if (declared is null && family is null)
            return inherited; // Like most elements.

        var fontSize = FontSizeWith(declared, family, inherited, () => RootFontSizePx(parentElement, ancestorsInProgress));
        if (fontSize.Px is not { } px)
            return fontSize;

        // One that is inherited without a change comes with the other inherited properties.
        if (fontSize.Form != CssFontSizeForm.Keyword && (computed.ContainsKey("font-size") || px != inherited.Px))
            computed["font-size"] = FormatFontSizePx(px);

        // What is relative to it goes by the size that can be read.
        return fontSize with
        {
            UsualPx = RoundFontSizePx(fontSize.UsualPx!.Value),
            MonospacePx = RoundFontSizePx(fontSize.MonospacePx!.Value),
        };
    }

    /// <summary>
    /// The font size of an element that declares <paramref name="size"/> and <paramref name="family"/>, each null if it does
    /// not, and whose parent has the <paramref name="inherited"/> one.
    /// </summary>
    /// <param name="size">The size as it is written, so that a CSS-wide keyword or a calculation can be told from a length.</param>
    /// <param name="rootPx">Gives the font size of the root in px, or null if that is not known.</param>
    private CssFontSize FontSizeWith(string? size, string? family, CssFontSize inherited, Func<double?> rootPx)
    {
        var isMonospace = family is null || (IsCssWideKeyword(family) && !IsKeyword(family, "initial"))
            ? inherited.IsMonospace
            : IsKeyword(family, "monospace");
        if (size is null)
            return isMonospace == inherited.IsMonospace ? inherited : inherited with { IsMonospace = isMonospace };

        if (IsCssWideKeyword(size))
        {
            // The style has what the keyword stands for, and the initial size is in px there.
            var source = IsKeyword(size, "initial") ? CssFontSize.Initial : inherited;
            var form = source.Form == CssFontSizeForm.Keyword ? CssFontSizeForm.Keyword : CssFontSizeForm.Length;
            return source with { IsMonospace = isMonospace, Form = form };
        }

        size = size.Trim();
        if (KeywordFontSizes.TryGetValue(size, out var keyword))
        {
            var monospacePx = CssDocumentMode.QuirksMode ? keyword.QuirksMonospacePx : keyword.MonospacePx;
            return new(keyword.Px, monospacePx, FollowsFamily: true, isMonospace, CssFontSizeForm.Keyword);
        }

        var value = Calculate("font-size", size);
        if (TryResolveFontSizePx(value, parentPx: null, rootPx, out var px))
            return new(px, px, FollowsFamily: false, isMonospace, CssFontSizeForm.Length);

        // Any other is relative to the size of the parent, or one that the engine does not know.
        if (!TryResolveFontSizePx(value, inherited.Px, rootPx, out px))
            return new(null, null, FollowsFamily: false, isMonospace, CssFontSizeForm.Length);

        // It follows the family if that of the parent does. Chromium has an exception: an em that is calculated, as in
        // `calc(1em * 1.2)`, makes a length of it. A percentage does not.
        var isCalculatedEm = value != size && value.EndsWith("em", StringComparison.OrdinalIgnoreCase);
        if (!inherited.FollowsFamily || isCalculatedEm)
            return new(px, px, FollowsFamily: false, isMonospace, CssFontSizeForm.Length);

        return inherited.IsMonospace
            ? new(px / MonospaceSizeRatio, px, FollowsFamily: true, isMonospace, CssFontSizeForm.Length)
            : new(px, px * MonospaceSizeRatio, FollowsFamily: true, isMonospace, CssFontSizeForm.Length);
    }

    private bool TryResolveFontSizePx(string value, double? parentPx, Func<double?> rootPx, out double px)
    {
        px = 0;
        var lower = value.ToLowerInvariant();
        switch (lower)
        {
            case "larger":
                if (parentPx is not { } larger)
                    return false;
                px = larger * RelativeSizeRatio;
                return true;
            case "smaller":
                if (parentPx is not { } smaller)
                    return false;
                px = smaller / RelativeSizeRatio;
                return true;
            case "math":
                // No math-depth is modelled, so the scaling factor is 1 (see Broiler.Layout).
                if (parentPx is not { } math)
                    return false;
                px = math;
                return true;
        }

        if (!CssValueParser.TryParseNumeric(lower, out var numeric) || numeric.Number < 0)
            return false;

        var n = numeric.Number;
        double? resolved = numeric.Unit switch
        {
            CssUnit.Px => n,
            CssUnit.None when n == 0 => 0,
            CssUnit.Pt => n * CssMetrics.PtToPx,
            CssUnit.Pc => n * CssMetrics.PxPerPica,
            CssUnit.In => n * CssMetrics.PxPerInch,
            CssUnit.Cm => n * CssMetrics.PxPerCm,
            CssUnit.Mm => n * CssMetrics.PxPerMm,
            CssUnit.Q => n * CssMetrics.PxPerQ,
            CssUnit.Em => n * parentPx,
            CssUnit.Percent => n / 100.0 * parentPx,
            CssUnit.Rem => n * rootPx(),
            CssUnit.Vw => ViewportPercent(n, _environment.ViewportWidth),
            CssUnit.Vh => ViewportPercent(n, _environment.ViewportHeight),
            CssUnit.Vmin => ViewportPercent(n, Math.Min(_environment.ViewportWidth, _environment.ViewportHeight)),
            CssUnit.Vmax => ViewportPercent(n, Math.Max(_environment.ViewportWidth, _environment.ViewportHeight)),
            _ => null,
        };

        if (resolved is not { } result || double.IsNaN(result) || double.IsInfinity(result))
            return false;

        px = result;
        return true;

        static double? ViewportPercent(double n, double extent) => extent > 0 ? n / 100.0 * extent : null;
    }

    /// <summary>
    /// The root element's computed font size, which <c>rem</c> is relative to, found from the
    /// element a style inherits from; for the root itself, which has none, the initial font size.
    /// </summary>
    private double? RootFontSizePx(DomElement? inheritanceParent, HashSet<DomElement> ancestorsInProgress)
    {
        if (inheritanceParent is null)
            return CssFontSize.Initial.Px;

        var root = inheritanceParent;
        while (ParentOf(root) is { } parent)
            root = parent;

        if (!ancestorsInProgress.Add(root))
            return null;

        try
        {
            return GetComputedStyleInternal(root, ancestorsInProgress).FontSize.Px;
        }
        finally
        {
            ancestorsInProgress.Remove(root);
        }
    }

    private static string FormatFontSizePx(double px) =>
        $"{RoundFontSizePx(px).ToString("0.####", CultureInfo.InvariantCulture)}px";

    private static double RoundFontSizePx(double px) => Math.Round(px, 4);

    private CssComputedStyle GetComputedStyleInternal(DomElement element, HashSet<DomElement> ancestorsInProgress)
    {
        var key = (element, (string?)null, RenderMode.Current);
        if (_cache.TryGetValue(key, out var cached))
            return cached;

        var generation = CaptureCacheGeneration();
        var snapshot = ComputeStyle(element, pseudoElement: null, ancestorsInProgress);
        StoreIfCurrent(_cache, key, snapshot, generation);
        return snapshot;
    }

    // Cached sparse projection used as the inheritance source when sparseInheritance is on.
    // Mirrors GetComputedStyleInternal (element-keyed, cleared by InvalidateAll) so the
    // sparse recursion stays ~O(N) instead of recomputing every ancestor per query.
    private CssComputedStyle GetSparseComputedStyleInternal(
        DomElement element, HashSet<DomElement> ancestorsInProgress)
    {
        var key = (element, (string?)null, RenderMode.Current);
        if (_sparseCache.TryGetValue(key, out var cached))
            return cached;

        var generation = CaptureCacheGeneration();
        var computed = ComputeStyle(
            element, pseudoElement: null, ancestorsInProgress,
            backfillInitials: false, sparseInheritance: true);
        StoreIfCurrent(_sparseCache, key, computed, generation);
        return computed;
    }

    private CssComputedStyle ComputeStyle(
        DomElement element,
        string? pseudoElement,
        HashSet<DomElement> ancestorsInProgress,
        bool backfillInitials = true,
        bool sparseInheritance = false)
    {
        // Inheritance source: the parent element's computed style (full), or its sparse
        // projection when sparseInheritance is set; for a pseudo-element, the originating
        // element's. That takes a recursive call for every ancestor, so it comes before the
        // method that computes the style, which would take much more room on the stack each time.
        var parent = GetInheritedStyle(InheritanceParent(element, pseudoElement), ancestorsInProgress, sparseInheritance);
        return ComputeStyleFrom(parent, element, pseudoElement, ancestorsInProgress, backfillInitials, sparseInheritance);
    }

    /// <summary>What <see cref="ComputeStyle"/> computes, with the style of the <paramref name="parent"/> at hand.</summary>
    private CssComputedStyle ComputeStyleFrom(
        CssComputedStyle? parent,
        DomElement element,
        string? pseudoElement,
        HashSet<DomElement> ancestorsInProgress,
        bool backfillInitials,
        bool sparseInheritance)
    {
        var parentProps = parent?.AsMap();
        var parentStyle = new Lazy<IReadOnlyDictionary<string, string>?>(parentProps);

        // 1-2. Stylesheet and inline declarations share one origin-aware cascade.
        // 3. Custom properties: resolve inheritance, registered defaults, and var().
        var computed = CreateStyleMap(element, pseudoElement, includeInlineStyle: true, hasInitials: backfillInitials,
            shareCustomProperties: true, out var sharedCustomProperties,
            room: backfillInitials ? CommonInitialValues.Length : CommonInheritedProperties.Length);

        // The `dir` attribute counts where nothing is declared: see DeclaredFlow.
        if (pseudoElement is null && DirectionAttributeOf(element) is { } direction &&
            (!computed.TryGetValue("direction", out var declaredDirection) || IsKeyword(declaredDirection, "revert-layer")))
        {
            computed["direction"] = direction;
        }

        // 4. Shorthand expansion, before the CSS-wide keywords for the reason in ComputeCascadedStyle.
        ExpandPhysicalShorthands(computed);
        var reset = pseudoElement is null ? ResetByBrowsers(element) : [];
        ResolveResets(computed, reset);
        var exceptions = backfillInitials && pseudoElement is null ? SetByBrowsers(element, computed) : [];
        ExpandAll(computed, pseudoElement, parentStyle);

        // 4b. Inheritance of the properties that few elements declare.
        var cascade = GetCascadedDeclarationMap(element, pseudoElement, includeInlineStyle: true);
        var rareNames = InheritRareProperties(computed, cascade.RareNames, reset, parent,
            leavesAttributes: sparseInheritance && element.NamespaceUri == DomNamespaces.Svg);

        // 5. attr() length substitution, and CSS-wide keywords (initial / unset / revert; inherit
        // preserved).
        ResolveLengthAttrFunctions(computed, element, _attributesReadByAttr);
        var declaredFontSize = TakeDeclaredFontSize(computed);
        ResolveCssWideKeywordProperties(computed, parentStyle, forRenderer: false);

        // 6. Relative font-weight keywords need the inherited numeric weight.
        ResolveFontWeightKeywords(computed, parentStyle);
        ResolveWritingMode(computed);
        ResolveOverlayKeyword(computed);

        // 6b. Computed values the rest of the tree inherits from. `inherit` takes the parent's
        // computed value (folded only now, after shorthand expansion, so a `font: inherit` is
        // folded too), and a relative font size becomes the length it computes to. This map is
        // what a child inherits, and what GetCascadedStyle folds a child's `inherit` to, so a value
        // left as written here was resolved a second time further down: `font-size: 5em` inherited
        // as `5em` drew a child five times its parent, and a body's `font-family: inherit` reached
        // every descendant as the literal keyword. The sparse-inheritance projection is the
        // bridge's own model, which folds `inherit` itself, and is left as it was.
        var fontSize = parent?.FontSize ?? CssFontSize.Initial;
        if (!sparseInheritance)
        {
            var missing = FoldInheritKeyword(computed, parentStyle, forRenderer: false);
            if (backfillInitials && missing is not null && parent is not null)
                exceptions = [.. exceptions, .. InheritedOnDemand(missing, parent)];

            fontSize = ResolveComputedFontSize(
                computed, declaredFontSize, fontSize, InheritanceParent(element, pseudoElement), ancestorsInProgress);
        }

        ResolveInheritedColor(computed, element, parentStyle);

        // 7. Inheritance backfill for the other inherited properties not otherwise set.
        if (parentProps != null)
        {
            foreach (var property in CommonInheritedProperties)
            {
                if (parentProps.TryGetValue(property, out var inherited) && !string.IsNullOrWhiteSpace(inherited))
                    computed.TryAdd(property, inherited);
            }
        }

        // An attr() that finds nothing leaves a font size that is not inherited. The initial one counts then (step 8).
        if (!computed.ContainsKey("font-size"))
            fontSize = CssFontSize.Initial;

        // 7b. As in 6b, for the other lengths that are inherited.
        if (!sparseInheritance && fontSize.Px is { } em && MayHaveFontRelativeLengths(computed, cascade))
            ResolveFontRelativeLengths(computed, em);

        // 8. Initial values for everything still unset. Skipped for the sparse
        // projection (see GetSparseComputedStyle), whose consumers require an
        // undeclared property to read back as absent (null) rather than as its
        // initial value — the same non-clobbering contract GetCascadedStyle keeps.
        if (backfillInitials)
        {
            foreach (var (property, value) in CommonInitialValues)
                computed.TryAdd(property, value);
        }

        if (pseudoElement is null)
            ApplyApproximateFormControlComputedSizes(computed, element);

        // 9. The flow-relative names. A full style finds them by its flow when it is asked for them. That is the
        // flow of the parent's style and what the element declares, so no search up the tree is needed for it. The
        // sparse projection is a map, and has in it those of the sizes and the ones that are declared.
        if (backfillInitials)
        {
            CompleteRadius(computed, cascade.Values);
            CompleteOverflow(computed);
            return new CssComputedStyle(StyleProperties())
            {
                FontSize = fontSize,
                Flow = DeclaredFlow(element, pseudoElement, cascade, parent?.Flow ?? CssFlow.Initial),
                InitialValues = element.NamespaceUri == DomNamespaces.Svg ? InitialValuesOnDemandInSvg : InitialValuesOnDemand,
                Exceptions = exceptions,
                RareNames = rareNames,
            };
        }

        ApplyLogicalSizeAliases(computed);
        AddLogicalNames(computed, cascade.Logical);
        return new CssComputedStyle(StyleProperties()) { RareNames = rareNames };

        IReadOnlyDictionary<string, string> StyleProperties() =>
            sharedCustomProperties is null ? computed : new ComputedStyleMap(computed, sharedCustomProperties);
    }

    // ---- Cascade -----------------------------------------------------------

    /// <summary>
    /// The map a style is computed in: the cascaded declarations of the element (or of its
    /// pseudo-element), their <c>var()</c> and <c>env()</c> functions substituted, what can be calculated
    /// calculated and the colors those of its color scheme, with its resolved custom properties in place of
    /// the declared ones. A value that is invalid then is <c>unset</c>, and that of a custom property empty.
    /// One that comes to a revert keyword is that of a declaration below: see <see cref="ResolveSlot"/>.
    /// </summary>
    /// <param name="hasInitials">See <see cref="ResolveColorScheme"/>.</param>
    /// <param name="room">How many more properties the caller expects to add.</param>
    private Dictionary<string, string> CreateStyleMap(
        DomElement element,
        string? pseudoElement,
        bool includeInlineStyle,
        bool hasInitials,
        bool shareCustomProperties,
        out IReadOnlyDictionary<string, string>? sharedCustomProperties,
        int room = 0)
    {
        var cascade = GetCascadedDeclarationMap(element, pseudoElement, includeInlineStyle);
        var (declared, pending, slots, _, _) = cascade;
        var customProperties = GetResolvedCustomProperties(element, pseudoElement, cascade);
        // An attr() in a custom property is resolved against this element during computation.
        sharedCustomProperties = shareCustomProperties &&
            customProperties is ResolvedCustomProperties { Count: > 0, RequiresAttributeResolution: false }
            ? customProperties
            : null;
        var customPropertyCount = sharedCustomProperties is null ? customProperties.Count : 0;
        var map = new Dictionary<string, string>(declared.Count + customPropertyCount + room, StringComparer.OrdinalIgnoreCase);
        PendingShorthand? substituted = null;
        string? shorthandValue = null;
        Longhand[] longhands = [];
        foreach (var kv in declared)
        {
            if (slots is not null && !IsCustomProperty(kv.Key) && slots.TryGetValue(kv.Key, out var slot))
            {
                Add(kv.Key, ResolveSlot(slot, customProperties));
            }
            else if (pending is not null && pending.TryGetValue(kv.Key, out var shorthand))
            {
                // The longhands of one shorthand follow each other, so this is done once for all of them.
                if (shorthand != substituted)
                {
                    substituted = shorthand;
                    shorthandValue = SubstituteShorthand(shorthand, customProperties);
                    longhands = shorthandValue is null ? [] : ShorthandLonghands(shorthand.Property, shorthandValue);
                }

                // An invalid shorthand is unset with its longhands. A valid one resets those it leaves out.
                var value = kv.Key.Equals(shorthand.Property, StringComparison.OrdinalIgnoreCase)
                    ? shorthandValue
                    : ValueOf(longhands, kv.Key);
                Add(kv.Key, value ?? "unset");
            }
            else if (!IsCustomProperty(kv.Key))
            {
                Add(kv.Key, ResolveLonghand(kv.Key, kv.Value, customProperties));
            }
        }

        ResolveColorScheme(map, element, pseudoElement, hasInitials);

        // A custom property is there also when it is invalid. The renderer would look for one that is
        // missing further up the tree.
        if (sharedCustomProperties is null)
        {
            foreach (var kv in customProperties)
                Add(kv.Key, kv.Value);
        }
        return map;

        void Add(string name, string value) =>
            map.Add(name, value == CustomPropertyInvalidMarker ? string.Empty : value);
    }

    /// <summary>
    /// The declared <paramref name="value"/> of <paramref name="property"/>, which is no shorthand that is
    /// taken apart, as a style is computed from it: substituted and calculated, and <c>unset</c> if it is
    /// invalid then.
    /// </summary>
    private static string ResolveLonghand(
        string property, string value, IReadOnlyDictionary<string, string> customProperties) =>
        ContainsSubstitutionFunction(value)
            ? SubstituteLonghand(property, value, customProperties) ?? "unset"
            : CalculateLonghand(property, value.Trim());

    /// <summary>A font size stays as it is written until <see cref="TakeDeclaredFontSize"/> has seen it.</summary>
    private static string CalculateLonghand(string property, string value) =>
        property.Equals("font-size", StringComparison.OrdinalIgnoreCase) ? value : Calculate(property, value);

    /// <summary>
    /// The value that a property has from <paramref name="slot"/>, as a style is computed from it: substituted
    /// and calculated, and <c>unset</c> if it is invalid then. If the declaration comes to <c>revert</c> or
    /// <c>revert-layer</c>, what is below it in the cascade counts instead.
    /// </summary>
    private static string ResolveSlot(CascadeSlot slot, IReadOnlyDictionary<string, string> customProperties)
    {
        while (true)
        {
            // It is the whole shorthand that comes to a keyword, and each longhand goes back then.
            var shorthand = slot.Shorthand;
            var declared = shorthand is null
                ? ResolveLonghand(slot.Name, slot.Value, customProperties)
                : SubstituteShorthand(shorthand, customProperties);
            if (slot.NextLower(declared) is { } lower)
            {
                slot = lower;
                continue;
            }

            // An invalid shorthand is unset with its longhands. A valid one resets those it leaves out.
            if (shorthand is not null && declared is not null &&
                !slot.Name.Equals(shorthand.Property, StringComparison.OrdinalIgnoreCase))
            {
                declared = ValueOf(ShorthandLonghands(shorthand.Property, declared), slot.Name);
            }

            return declared ?? "unset";
        }
    }

    /// <summary>
    /// The value of <paramref name="property"/>, a longhand, in <paramref name="cascade"/>, which is the one
    /// of <paramref name="element"/>, with its functions substituted. Null if it has none or is invalid then.
    /// This is for a search that asks elements for a property or two, and does not need their styles.
    /// </summary>
    private string? SubstitutedValueOf(DomElement element, CascadedDeclarations cascade, string property)
    {
        property = cascade.NameFor(property);
        if (!cascade.Values.TryGetValue(property, out var value))
            return null;

        PendingShorthand? shorthand = null;
        cascade.Pending?.TryGetValue(property, out shorthand);
        if (shorthand is null && !ContainsSubstitutionFunction(value))
            return value;

        var customProperties = GetResolvedCustomProperties(element, CollectCustomPropertyRegistrations());
        if (cascade.Slots?.GetValueOrDefault(property) is { } slot)
            return ResolveSlot(slot, customProperties);
        if (shorthand is null)
            return SubstituteLonghand(property, value, customProperties);

        return SubstituteShorthand(shorthand, customProperties) is { } substituted
            ? ValueOf(ShorthandLonghands(shorthand.Property, substituted), property)
            : null;
    }

    private static string? ValueOf(Longhand[] longhands, string name)
    {
        foreach (var longhand in longhands)
        {
            if (name.Equals(longhand.Name, StringComparison.OrdinalIgnoreCase))
                return longhand.Value;
        }

        return null;
    }

    // What a longhand comes to follows from the text that is left when its functions are substituted. Many elements come
    // to the same one, and to check it for each was a seventh of what it took to style a page with a sheet like Tailwind's.
    private static readonly BoundedCache<(string Property, string Value, bool QuirksMode), string?> SubstitutedCache = new(limit: 8192);

    /// <summary>
    /// The <paramref name="value"/> of <paramref name="property"/>, which is no shorthand that is taken
    /// apart, with its functions substituted and calculated. Null if it is invalid then: with a
    /// <c>var()</c> that finds nothing, if nothing is left, or if it is one that a sheet cannot have.
    /// </summary>
    private static string? SubstituteLonghand(
        string property,
        string value,
        IReadOnlyDictionary<string, string> customProperties)
    {
        // A reference to an empty property leaves the space around it, which is no part of a value at
        // either end.
        value = ResolveKnownCustomProperties(value,
            name => customProperties.GetValueOrDefault(name, CustomPropertyInvalidMarker)).Trim();

        var key = (property, value, CssDocumentMode.QuirksMode);
        if (!SubstitutedCache.TryGetValue(key, out var result))
        {
            result = CheckSubstituted(property, value);
            SubstitutedCache.Add(key, result);
        }

        return result;
    }

    /// <summary>
    /// The <paramref name="value"/> that a longhand has once its functions are substituted, calculated, or null if it is
    /// invalid then.
    /// </summary>
    private static string? CheckSubstituted(string property, string value)
    {
        // A flow-relative longhand is read as the physical one that it stands for by now. In quirks mode that can
        // go without a unit, on either side.
        var isUnitless = CssDocumentMode.QuirksMode &&
            CssValueParser.TryParseNumeric(value, out var number) && number.Unit == CssUnit.None;
        var readAs = isUnitless ? CssFlow.Initial.PhysicalNameOf(property) ?? property : property;

        // A {} block had a var() in it to wait for, and is invalid now, also with the text of one: `{ a: "var(--x)" }`.
        return value != CustomPropertyInvalidMarker && !value.StartsWith('{') &&
            IsAcceptableDeclarationValue(readAs, value)
            ? CalculateLonghand(property, SeparateParts(value))
            : null;
    }

    /// <summary>
    /// The value of <paramref name="shorthand"/> with its functions substituted and calculated, or null if
    /// it is invalid then, as it is with a <c>var()</c> that finds nothing or something that does not fit.
    /// </summary>
    private static string? SubstituteShorthand(
        PendingShorthand shorthand,
        IReadOnlyDictionary<string, string> customProperties)
    {
        var value = ResolveKnownCustomProperties(shorthand.Value,
            name => customProperties.GetValueOrDefault(name, CustomPropertyInvalidMarker)).Trim();
        if (value == CustomPropertyInvalidMarker)
            return null;

        var quirksMode = CssDocumentMode.QuirksMode;
        if (shorthand.Last is { } last && last.Text == value && last.QuirksMode == quirksMode)
            return last.Value;

        // It is checked as it is written: what a calculation comes out as is brought into range.
        var parts = SeparateParts(value);
        var result = IsAcceptableDeclarationValue(shorthand.Property, parts)
            ? Calculate(shorthand.Property, parts)
            : null;
        shorthand.Last = new CheckedValue(value, quirksMode, result);
        return result;
    }

    /// <summary>
    /// The cascade-winning declared values of an element or a pseudo-element.
    /// </summary>
    /// <param name="Values">
    /// The values as they are declared, with white space between their parts. That of a
    /// <paramref name="Pending"/> longhand is empty, as the shorthand's text does not say yet what it gets.
    /// </param>
    /// <param name="Pending">
    /// The properties whose values wait for the <c>var()</c> of a shorthand, each with that shorthand. Null
    /// if there are none.
    /// </param>
    /// <param name="Slots">
    /// The slots of the values that need more than their text when their functions are substituted. One may come
    /// to a revert keyword, and what is below it counts then (<see cref="CascadeSlot.MayRevert"/>). Another is
    /// declared by a flow-relative name, by which it is checked and is found in a shorthand, or by <c>all</c>.
    /// Null if there are none.
    /// </param>
    /// <param name="Logical">
    /// The flow-relative longhands that are declared. The others have them by the names of the physical ones
    /// they stand for. Null if there are none.
    /// </param>
    /// <param name="DeclaresAll">
    /// Whether <c>all</c> is among them. The properties that have other declarations too have its value where it wins.
    /// The rest are not there: see <see cref="NameFor"/>.
    /// </param>
    private sealed record CascadedDeclarations(
        IReadOnlyDictionary<string, string> Values,
        IReadOnlyDictionary<string, PendingShorthand>? Pending,
        IReadOnlyDictionary<string, CascadeSlot>? Slots,
        IReadOnlyList<LogicalName>? Logical,
        bool DeclaresAll)
    {
        /// <summary>Which of the <see cref="RareInitialValues"/> are declared. Most elements have none.</summary>
        public IReadOnlyList<string> RareNames { get; init; } = [];

        /// <summary>
        /// The name by which <paramref name="property"/> has its value: its own, or <c>all</c> if nothing else sets it.
        /// </summary>
        public string NameFor(string property) =>
            DeclaresAll && !Values.ContainsKey(property) && IsSetByAll(property) ? All : property;

        /// <summary>
        /// The size container that the declarations make of the element, or null if no container query has
        /// found it to be one yet.
        /// </summary>
        /// <remarks>
        /// Every container rule an element may match asks about the same container again. Kept with the
        /// cascade, which the search has at hand, the container costs no look-up of its own, and is forgotten
        /// when the cascade is. Any thread may set it, to one that is the same as any other's.
        /// </remarks>
        public ContainerBox? Container { get; set; }
    }

    /// <summary>
    /// A shorthand that is declared with a <c>var()</c> or an <c>env()</c>. Which part of the value each
    /// longhand gets shows only when that is substituted. The cascade comes first, so in it the longhands
    /// are pending (CSS Variables 1 §3.2). They used to get their part of the unsubstituted text, and
    /// <c>border: var(--w) solid var(--c)</c> had the width for its color.
    /// </summary>
    internal sealed class PendingShorthand(string property, string value)
    {
        public string Property => property;

        public string Value => value;

        /// <summary>
        /// The last value it was substituted to. The elements that share the declaration mostly come to the
        /// same one, which is then checked once. Any thread may set it, as it is replaced as a whole.
        /// </summary>
        public CheckedValue? Last { get; set; }
    }

    /// <summary>
    /// The value a shorthand was substituted to, as <paramref name="Text"/>, and what it comes to in the
    /// document mode it was checked in: <paramref name="Value"/>, or null if it is invalid.
    /// </summary>
    internal sealed record CheckedValue(string Text, bool QuirksMode, string? Value);

    /// <summary>
    /// Returns the cascade-winning declared values (registered stylesheets, plus the
    /// inline declaration block when <paramref name="includeInlineStyle"/> is set) for
    /// (<paramref name="element"/>, <paramref name="pseudoElement"/>), memoized for the
    /// engine's current cache generation. The returned map is shared and must be treated
    /// as read-only by callers. The memo is cleared by <see cref="InvalidateAll"/> on any
    /// stylesheet / environment / document-mutation change — the same lifecycle that
    /// governs the computed-style <see cref="_cache"/> — and a generation guard skips
    /// caching a result whose computation raced an invalidation.
    /// </summary>
    private CascadedDeclarations GetCascadedDeclarationMap(
        DomElement element,
        string? pseudoElement,
        bool includeInlineStyle)
    {
        // The mode is captured once: it keys the memo, and it selects the rule index built under it.
        var mode = RenderMode.Current;
        var key = (element, pseudoElement, includeInlineStyle, mode);
        if (_declaredCascadeCache.TryGetValue(key, out var cached))
            return cached;

        // Captured before the inline style and the sheets are read, so that the store below can
        // reject a result that raced an invalidation.
        var generation = CaptureCacheGeneration();

        // An element without inline style has one cascade, not one with it and one without, and so has
        // every pseudo-element. Most elements are like that, and a style reads both: its custom
        // properties always come from the cascade with inline style.
        var inline = includeInlineStyle && pseudoElement is null ? InlineStyleOf(element) : null;
        var map = includeInlineStyle && string.IsNullOrEmpty(inline)
            ? GetCascadedDeclarationMap(element, pseudoElement, includeInlineStyle: false)
            : ComputeCascadedDeclarationMap(element, pseudoElement, inline, mode);

        // Only memoize when no invalidation occurred while this cascade was computed: a host
        // re-sync (see the snapshot note in ComputeCascadedDeclarationMap) bumps the generation and
        // clears the cache, so a result derived from the pre-re-sync sheet snapshot is stale.
        StoreIfCurrent(_declaredCascadeCache, key, map, generation);
        return map;
    }

    private string? InlineStyleOf(DomElement element) =>
        _inlineStyleProvider is { } provider ? provider(element) : Attr(element, "style");

    /// <summary>
    /// Runs the cascade <see cref="GetCascadedDeclarationMap"/> memoizes: the sheets' rules, then the
    /// declarations of <paramref name="inline"/>, the element's inline declaration block, if any.
    /// </summary>
    private CascadedDeclarations ComputeCascadedDeclarationMap(
        DomElement element,
        string? pseudoElement,
        string? inline,
        RenderMode mode)
    {
        var winners = _reusableCascadeWinners ?? new CascadeWinners();
        _reusableCascadeWinners = null;
        var declared = ComputeCascadedDeclarationMap(element, pseudoElement, inline, mode, winners);

        // A retained slot may still point to any lower tier. Leave this entire scratch set alone
        // in that case. The declared values and pending shorthands otherwise own everything they need.
        if (declared.Slots is null && winners.TryReset())
            _reusableCascadeWinners = winners;

        return declared;
    }

    private CascadedDeclarations ComputeCascadedDeclarationMap(
        DomElement element,
        string? pseudoElement,
        string? inline,
        RenderMode mode,
        CascadeWinners winners)
    {
        // Snapshot the sheet list under the lock before iterating: selector matching (below) can call
        // back into the host (e.g. the DOM bridge) which may re-sync this engine's stylesheets
        // mid-cascade (ClearStyleSheets + AddStyleSheet) when the document mutated — e.g. while anchor
        // positioning rewrites styles — and another thread may mutate _sheets concurrently. Iterating
        // the live list under either would throw ("Collection was modified", WPT
        // content-visibility-anchor-positioning; or the concurrent-collection corruption abort,
        // WPT #1445). The snapshot keeps the in-progress cascade self-consistent and crash-free.
        CssCascadeRuleIndex? ruleIndex;
        StyleSheetEntry[] sheetsSnapshot;
        lock (_sync)
        {
            ruleIndex = UseRuleIndex ? GetOrBuildRuleIndex(mode) : null;
            sheetsSnapshot = ruleIndex is null ? [.. _sheets] : [];
        }

        var order = 0;
        CssTreeContexts? contexts = null;
        var scopes = new CssCascadeScope.Lookup(_matcher, element);

        if (ruleIndex is not null)
        {
            // Only the rules whose key this element carries, in document order (roadmap item #11).
            var candidates = new List<int>();
            ruleIndex.CollectCandidates(element, candidates);
            // Recursive cascades resolve their own conditions for their own element or pseudo-element.
            Dictionary<CssCascadeRuleIndex.ContainerCondition, bool>? containerResults = null;
            foreach (var candidate in candidates)
            {
                ref readonly var entry = ref ruleIndex[candidate];
                var source = entry.Tree is null
                    ? CssRuleSource.WithoutTree(entry.Origin)
                    : (contexts ??= new CssTreeContexts(element)).SourceOf(entry.Tree);
                if (source is null)
                    continue;

                if (entry.ContainerConditions is { } conditions &&
                    !ContainerConditionsHold(conditions, element, pseudoElement, containerResults ??= []))
                {
                    continue;
                }

                if (BestMatch(element, pseudoElement, ruleIndex.TargetsAt(candidate), scopes.RootsOf(entry.Scope, source), source) is { } match)
                    AddDeclarations(winners, ruleIndex.DeclarationsAt(candidate), pseudoElement, source, entry.LayerIndex, match, ref order);
            }
        }
        else
        {
            var layerOrders = new Dictionary<(CssOrigin, DomNode?), CssCascadeLayerOrder>();
            foreach (var entry in sheetsSnapshot)
            {
                if (!layerOrders.TryGetValue((entry.Origin, entry.Tree), out var layerOrder))
                {
                    layerOrder = new CssCascadeLayerOrder();
                    layerOrders[(entry.Origin, entry.Tree)] = layerOrder;
                }
                layerOrder.Scan(entry.Sheet.Rules, MediaApplies, SupportsApplies);
            }
            foreach (var layerOrder in layerOrders.Values)
                layerOrder.Freeze();

            foreach (var entry in sheetsSnapshot)
            {
                var source = entry.Tree is null
                    ? CssRuleSource.WithoutTree(entry.Origin)
                    : (contexts ??= new CssTreeContexts(element)).SourceOf(entry.Tree);
                if (source is null)
                    continue;

                var layerOrder = layerOrders[(entry.Origin, entry.Tree)];
                CollectFromRules(entry.Sheet.Rules, source, entry.Owner, layerOrder, CssCascadeLayerOrder.UnlayeredIndex, scope: null, scopes, element, pseudoElement, winners, ref order);
            }
        }

        if (inline is not null)
        {
            var declarations = InlineDeclarations.GetOrCheck(inline);
            var match = new RuleMatch(Specificity: int.MaxValue, Proximity: int.MaxValue);
            AddDeclarations(winners, declarations, pseudoElement, CssRuleSource.WithoutTree(CssOrigin.Author), CssCascadeLayerOrder.UnlayeredIndex, match, ref order);
        }

        FileRadius(winners);
        SpreadAll(winners);
        var logical = FileLogicalDeclarations(element, pseudoElement, inline, winners);
        return DeclarationsOf(winners, logical);
    }

    /// <summary>
    /// What <paramref name="winners"/>, the slots of a finished cascade, come to. In a method of its own, as a
    /// container query runs the cascade recursively, up the tree, and this would take room on the stack at
    /// every level.
    /// </summary>
    private static CascadedDeclarations DeclarationsOf(
        CascadeWinners winners, IReadOnlyList<LogicalName>? logical)
    {
        var map = new Dictionary<string, string>(winners.Count, StringComparer.OrdinalIgnoreCase);
        Dictionary<string, PendingShorthand>? pending = null;
        Dictionary<string, CascadeSlot>? slots = null;
        List<string>? rareNames = null;
        var declaresAll = winners.ContainsKey(All);
        foreach (var (prop, head) in winners)
        {
            var current = head.RollBack();
            map[prop] = current.Value;
            if (RareInitialValues.ContainsKey(prop))
                (rareNames ??= []).Add(prop);
            if (current.Shorthand is { } shorthand)
                (pending ??= new(StringComparer.OrdinalIgnoreCase)).Add(prop, shorthand);
            if (current.MayRevert || ((logical is not null || declaresAll) && current.IsSubstitutedByAnotherNameThan(prop)))
                (slots ??= new(StringComparer.OrdinalIgnoreCase)).Add(prop, current);
        }

        return new CascadedDeclarations(map, pending, slots, logical, declaresAll) { RareNames = rareNames ?? (IReadOnlyList<string>)[] };
    }

    /// <summary>
    /// Selects the cascade's rule-selection strategy. True — the default, and the only value
    /// production uses — buckets rules by their key and tests the candidates
    /// (<see cref="CssCascadeRuleIndex"/>); false restores the linear scan of every rule of every
    /// sheet the index replaced.
    /// </summary>
    /// <remarks>
    /// The linear scan is kept, and kept reachable, as the index's oracle: an optimisation whose
    /// claim is "same answers, less work" is only worth trusting if the old answers can still be
    /// produced and compared against. <c>CssCascadeRuleIndexTests</c> does exactly that over
    /// generated documents and sheets.
    /// </remarks>
    internal bool UseRuleIndex { get; set; } = true;

    /// <summary><see cref="CssCascadeRuleIndex.CheckedRuleCount"/> of the index for the current mode.</summary>
    internal int CheckedRuleCount
    {
        get
        {
            lock (_sync)
                return GetOrBuildRuleIndex(RenderMode.Current).CheckedRuleCount;
        }
    }

    /// <summary>
    /// The rule index for the current sheet set, built on first use after a sheet/environment
    /// change. Multithreading roadmap item #11.
    /// </summary>
    /// <remarks>
    /// Called with <see cref="_sync"/> held, and returns an immutable index the caller keeps using
    /// outside the lock — the same discipline the sheet snapshot it replaced had, and for the same
    /// reason: selector matching can call back into the host, which may re-sync this engine's
    /// stylesheets mid-cascade. A cascade that started against one index finishes against it, and
    /// the generation guard at the end refuses to memoize a result that raced the change.
    /// <para>
    /// <paramref name="mode"/> must be the calling thread's current mode: the media and supports
    /// callbacks read it during the build. Print indexes that never read the page dimensions can
    /// serve all page sizes in that document mode.
    /// </para>
    /// </remarks>
    private CssCascadeRuleIndex GetOrBuildRuleIndex(RenderMode mode)
    {
        if (_ruleIndexGeneration != _sheetGeneration)
        {
            _ruleIndexes.Clear();
            _printRuleIndexOrder?.Clear();
            _ruleIndexGeneration = _sheetGeneration;
        }

        // :visited affects matching rather than the set of indexed rules.
        var print = mode.PageWidth > 0;
        var sharedMode = new RuleIndexMode(mode.QuirksMode, print, 0, 0);
        if (_ruleIndexes.TryGetValue(sharedMode, out var current))
            return current;

        var exactMode = new RuleIndexMode(mode.QuirksMode, print, mode.PageWidth, mode.PageHeight);
        if (print && _ruleIndexes.TryGetValue(exactMode, out current))
            return current;

        var viewportWidth = _environment.ViewportWidth;
        var viewportHeight = _environment.ViewportHeight;
        var customMedia = GetOrBuildCustomMedia();
        var pageSize = print ? new MediaPageSizeDependency() : null;
        var index = CssCascadeRuleIndex.Build(
            _sheets,
            prelude => EvaluateMediaQuery(prelude, viewportWidth, viewportHeight, customMedia, pageSize),
            SupportsApplies);

        if (pageSize is { ReadsDimensions: true })
        {
            _printRuleIndexOrder ??= new(PrintRuleIndexCapacity);
            if (_printRuleIndexOrder.Count == PrintRuleIndexCapacity)
                _ruleIndexes.Remove(_printRuleIndexOrder.Dequeue());

            _printRuleIndexOrder.Enqueue(exactMode);
            _ruleIndexes.Add(exactMode, index);
        }
        else
        {
            _ruleIndexes.Add(sharedMode, index);
        }

        return index;
    }

    /// <summary>
    /// Returns the cascade layer order registry for the given origin in the current environment. A layer
    /// that is only in @media and @supports groups that do not apply there is not in it.
    /// </summary>
    public CssCascadeLayerOrder GetLayerOrder(CssOrigin origin = CssOrigin.Author)
    {
        lock (_sync)
        {
            var index = GetOrBuildRuleIndex(RenderMode.Current);
            return index.GetLayerOrder(origin);
        }
    }

    /// <summary>
    /// The custom media registry for the current sheet set, taking <see cref="_sync"/> itself.
    /// The linear-scan cascade path (<see cref="CollectFromRules"/>) runs outside the lock — it
    /// walks a sheet snapshot taken under it — so unlike <see cref="GetOrBuildRuleIndex"/> it
    /// cannot call the builder directly.
    /// </summary>
    private CustomMediaRegistry CurrentCustomMedia()
    {
        lock (_sync)
            return GetOrBuildCustomMedia();
    }

    /// <summary>
    /// The <c>@custom-media</c> definitions of the current sheet set (Media Queries 5 §3),
    /// collected on first use after a sheet change. Called with <see cref="_sync"/> held,
    /// like <see cref="GetOrBuildRuleIndex"/>, and returns an immutable registry the caller
    /// keeps using outside the lock.
    /// </summary>
    private CustomMediaRegistry GetOrBuildCustomMedia()
    {
        if (_customMediaGeneration == _sheetGeneration)
            return _customMedia;

        var registry = new CustomMediaRegistry();
        foreach (var entry in _sheets)
            CollectCustomMedia(entry.Sheet.Rules, registry);

        // Nothing defined is the overwhelmingly common case; share one instance for it so
        // an evaluation can compare against Empty rather than probe an empty dictionary.
        _customMedia = registry.Count == 0 ? CustomMediaRegistry.Empty : registry;
        _customMediaGeneration = _sheetGeneration;
        return _customMedia;
    }

    /// <summary>
    /// Files every <c>@custom-media</c> rule reachable in <paramref name="rules"/> into
    /// <paramref name="registry"/>, descending through conditional groups so a definition
    /// inside an <c>@media</c>/<c>@supports</c> block is still found. The nesting does not
    /// gate the definition: Media Queries 5 defines <c>@custom-media</c> only at the top
    /// level, so a nested one is already outside the grammar and treating it as global is
    /// the same answer as ignoring the group it sits in.
    /// </summary>
    private static void CollectCustomMedia(IReadOnlyList<CssRule> rules, CustomMediaRegistry registry)
    {
        foreach (var rule in rules)
        {
            if (rule is not CssAtRule atRule)
                continue;

            if (atRule.Name.Equals("custom-media", StringComparison.OrdinalIgnoreCase))
                registry.Define(atRule.Prelude);
            else if (atRule.Rules is { Count: > 0 } nested)
                CollectCustomMedia(nested, registry);
        }
    }

    /// <summary>
    /// True when every <c>@container</c> group enclosing a candidate rule holds for this element.
    /// These are the conditions the index could not decide at build time, because they depend on
    /// the element's query container rather than on the environment.
    /// </summary>
    private bool ContainerConditionsHold(
        CssCascadeRuleIndex.ContainerCondition condition,
        DomElement element,
        string? pseudoElement,
        Dictionary<CssCascadeRuleIndex.ContainerCondition, bool> results)
    {
        if (results.TryGetValue(condition, out var holds))
            return holds;

        // Test outer groups first so a failing ancestor also skips evaluation of its inner groups.
        holds = (condition.Outer is not { } outer || ContainerConditionsHold(outer, element, pseudoElement, results)) &&
            EvaluateContainerQuery(condition.Prelude, element, pseudoElement);
        results.Add(condition, holds);
        return holds;
    }

    /// <summary>
    /// Whether an @media rule applies its contents, for the linear scan and the @property registrations. The
    /// rule index is built with the environment that <see cref="GetOrBuildRuleIndex"/> reads once, under the
    /// lock.
    /// </summary>
    private bool MediaApplies(string prelude) =>
        EvaluateMediaQuery(prelude, _environment.ViewportWidth, _environment.ViewportHeight, CurrentCustomMedia());

    /// <summary>
    /// Whether an @supports rule applies its contents: only when its condition both parses as a
    /// &lt;supports-condition&gt; AND evaluates to true. A malformed condition (a declaration missing its
    /// parentheses, "and"/"or" mixed without grouping, …) is false; so is a well-formed but unsupported
    /// feature query — an unknown property ("unknown: green"), an invalid value ("color: rainbow"), or a
    /// &lt;general-enclosed&gt; block — resolved here through the feature-support oracle
    /// (<see cref="IsFeatureQuerySupported"/>).
    /// </summary>
    private static bool SupportsApplies(string prelude) =>
        SupportsConditionSyntax.EvaluatesTrue(prelude, IsFeatureQuerySupported);

    /// <summary>
    /// Whether what is in <paramref name="group"/> can apply to any element: not in an @media or @supports
    /// group whose condition is false, not in a rule that browsers drop because its prelude is not valid, and
    /// not in one that is no group, such as @keyframes. An @container group applies to some elements and not to
    /// others, while there is one order of the layers and one set of registered properties for all of them.
    /// What it holds always counts for these, and so does what is in @scope and @starting-style.
    /// </summary>
    /// <param name="group">The at-rule.</param>
    /// <param name="inScope">Whether an @scope is around it, which <c>@scope (> .a)</c> needs to be valid.</param>
    /// <param name="mediaApplies">Decides the condition of an @media group.</param>
    /// <param name="supportsApplies">Decides that of an @supports group.</param>
    internal static bool GroupMayApply(
        CssAtRule group, bool inScope, Func<string, bool> mediaApplies, Func<string, bool> supportsApplies) =>
        group.Name.ToLowerInvariant() switch
        {
            "media" => mediaApplies(group.Prelude),
            "supports" => supportsApplies(group.Prelude),
            "container" => IsValidContainerPrelude(group.Prelude),
            "scope" => CssCascadeScope.IsValidPrelude(group.Prelude, inScope),
            "starting-style" => string.IsNullOrWhiteSpace(group.Prelude),
            "layer" => CssLayerNameMetadata.IsAnonymous(group.Prelude) || CssLayerNameMetadata.IsValidLayerName(group.Prelude),
            _ => false,
        };

    private void CollectFromRules(
        IReadOnlyList<CssRule> rules,
        CssRuleSource source,
        DomElement? owner,
        CssCascadeLayerOrder layerOrder,
        int layerIndex,
        CssCascadeScope? scope,
        CssCascadeScope.Lookup scopes,
        DomElement element,
        string? pseudoElement,
        CascadeWinners winners,
        ref int order)
    {
        foreach (var rule in rules)
        {
            switch (rule)
            {
                case CssStyleRule styleRule:
                    if (BestMatch(element, pseudoElement, TargetsOf(styleRule, isScoped: scope is not null), scopes.RootsOf(scope, source), source) is { } match)
                        AddDeclarations(winners, CheckDeclarations(styleRule.Declarations), pseudoElement, source, layerIndex, match, ref order);
                    break;

                case CssAtRule atRule when atRule.Name.Equals("media", StringComparison.OrdinalIgnoreCase):
                    if (MediaApplies(atRule.Prelude))
                        CollectFromRules(atRule.Rules, source, owner, layerOrder, layerIndex, scope, scopes, element, pseudoElement, winners, ref order);
                    break;

                case CssAtRule atRule when atRule.Name.Equals("supports", StringComparison.OrdinalIgnoreCase):
                    if (SupportsApplies(atRule.Prelude))
                        CollectFromRules(atRule.Rules, source, owner, layerOrder, layerIndex, scope, scopes, element, pseudoElement, winners, ref order);
                    break;

                case CssAtRule atRule when atRule.Name.Equals("container", StringComparison.OrdinalIgnoreCase):
                    // An @container rule applies its contents only when the element's query container
                    // satisfies the size condition. An unresolved container/size evaluates to false,
                    // matching the prior behaviour of ignoring the rule (see CssStyleEngine.ContainerQueries).
                    if (EvaluateContainerQuery(atRule.Prelude, element, pseudoElement))
                        CollectFromRules(atRule.Rules, source, owner, layerOrder, layerIndex, scope, scopes, element, pseudoElement, winners, ref order);
                    break;

                case CssAtRule atRule when atRule.Name.Equals("scope", StringComparison.OrdinalIgnoreCase):
                    if (CssCascadeScope.Create(atRule, scope, source.Tree, owner) is { } innerScope)
                        CollectFromRules(atRule.Rules, source, owner, layerOrder, layerIndex, innerScope, scopes, element, pseudoElement, winners, ref order);
                    break;

                case CssAtRule atRule when atRule.Name.Equals("layer", StringComparison.OrdinalIgnoreCase):
                    if (atRule.HasBlock)
                    {
                        // A block without an index has an invalid name, and nothing in it applies.
                        var nestedLayerIndex = layerOrder.GetLayerIndex(atRule);
                        if (nestedLayerIndex >= 0)
                            CollectFromRules(atRule.Rules, source, owner, layerOrder, nestedLayerIndex, scope, scopes, element, pseudoElement, winners, ref order);
                    }
                    break;
            }
        }
    }

    private bool Matches(DomElement element, in CssCascadeRuleIndex.Target target, DomElement? scopingRoot, CssRuleSource source)
    {
        var context = new CssSelectorMatcher.Context(scopingRoot, source.Tree);
        if (target.Part is { } part)
        {
            return source.PartOf is { } shown &&
                Array.TrueForAll(part.Names, shown.Names.Contains) &&
                part.Host.Matches(_matcher, shown.Host, context) &&
                target.Element.Matches(_matcher, element, context);
        }

        // What is in a slot is not in the tree: only `::slotted()` is for it, and that is for nothing else.
        if ((target.Slot is null) != (source.Slot is null) || source.IsForPartsOnly)
            return false;

        return (target.Slot is null || target.Slot.Matches(_matcher, source.Slot!, context)) &&
            target.Element.Matches(_matcher, element, context);
    }

    /// <summary>By how much a rule is for an element: the best of its selectors that match it.</summary>
    private readonly record struct RuleMatch(int Specificity, int Proximity);

    /// <summary>
    /// How the rule with these <paramref name="targets"/> and scoping <paramref name="roots"/> matches
    /// <paramref name="element"/>, or its <paramref name="pseudoElement"/>, or null if it does not.
    /// </summary>
    private RuleMatch? BestMatch(
        DomElement element,
        string? pseudoElement,
        CssCascadeRuleIndex.Target[] targets,
        CssCascadeScope.Root[] roots,
        CssRuleSource source)
    {
        RuleMatch? best = null;
        foreach (ref readonly var target in targets.AsSpan())
        {
            if (target.PseudoElement != pseudoElement)
                continue;

            foreach (var root in roots)
            {
                if (!Matches(element, target, root.Element, source))
                    continue;

                // Specificity is computed once at parse time and stored on the
                // selector (CssSelector.Specificity); reuse it rather than
                // re-parsing the selector text on every match in the cascade hot
                // path.
                var spec = target.Specificity.Encoded;
                if (best is not { } known || spec > known.Specificity ||
                    (spec == known.Specificity && root.Proximity < known.Proximity))
                {
                    best = new RuleMatch(spec, root.Proximity);
                }

                // The other roots are further away.
                break;
            }
        }

        return best;
    }

    /// <summary>A declaration with what follows from it alone, whichever element it is for.</summary>
    /// <param name="Value">
    /// Its value with white space between any two parts, as layout splits it there. That of a custom property is as it
    /// is written.
    /// </param>
    /// <param name="IsValid">Whether its value is one for its property. If not, it does not count.</param>
    /// <param name="Others">
    /// What it sets besides its own property: the longhands of a shorthand, and the property by its other name, such
    /// as that without a vendor prefix.
    /// </param>
    internal readonly record struct CheckedDeclaration(CssDeclaration Declaration, string Value, bool IsValid, Longhand[] Others);

    private static readonly CssInlineDeclarationCache InlineDeclarations = new();

    /// <summary>The declarations of <paramref name="block"/>, checked for the current document mode.</summary>
    internal static CheckedDeclaration[] CheckDeclarations(CssDeclarationBlock block) =>
        [.. block.Declarations.Select(CheckDeclaration)];

    private static CheckedDeclaration CheckDeclaration(CssDeclaration declaration)
    {
        // CSS error recovery: an invalid declaration is dropped, so that a valid one before it wins.
        var (property, value) = (declaration.Name, declaration.Value.Text);
        if (!IsAcceptableDeclarationValue(property, value))
            return new CheckedDeclaration(declaration, value, IsValid: false, []);

        if (!IsCustomProperty(property))
            value = SeparateParts(value);

        // A shorthand must also compete for the longhands it sets within the
        // cascade, so a higher-precedence shorthand overrides a lower-precedence
        // longhand — most visibly an author `margin: 0` / `padding: 0` resetting the
        // user-agent list indent (`ol, ul { margin-left: 40px }`), or an author
        // `background: lime` overriding a UA `background-color: white` longhand
        // (native `<dialog>` UA chrome) — which the post-cascade expansion cannot do
        // because it keeps any already-present longhand regardless of origin. Seeding
        // each longhand with the shorthand's rank/specificity/proximity/order lets the
        // ordinary cascade comparison resolve shorthand-vs-longhand precedence.
        // `border-radius` does so only where a corner is declared: see FileRadius.
        var others = IsKeyword(property, "border-radius") ? [] : ShorthandLonghands(property, value);
        if (OtherNameOf(property) is { } otherName && IsAcceptableDeclarationValue(otherName, value))
            others = [.. others, new Longhand(otherName, value, null)];

        return new CheckedDeclaration(declaration, value, IsValid: true, others);
    }

    /// <summary>
    /// Files the <paramref name="declarations"/> of a rule or of an inline style in <paramref name="winners"/>,
    /// each with all that it sets.
    /// </summary>
    private static void AddDeclarations(
        CascadeWinners winners,
        CheckedDeclaration[] declarations,
        string? pseudoElement,
        CssRuleSource source,
        int layerIndex,
        RuleMatch match,
        ref int order)
    {
        foreach (ref readonly var item in declarations.AsSpan())
        {
            var (property, value) = (item.Declaration.Name, item.Value);
            if (!IsPropertyAllowedForPseudoElement(pseudoElement, property))
                continue;

            if (!item.IsValid)
            {
                CssEngineDiagnostics.ReportRejected(property, value);
                continue;
            }

            var rank = CascadeRank(source.Origin, item.Declaration.Important, source.Place);
            AddSlot(winners, property, value, null, rank, layerIndex, match.Specificity, match.Proximity, order);
            foreach (var (name, otherValue, shorthand) in item.Others)
                AddSlot(winners, name, otherValue, shorthand, rank, layerIndex, match.Specificity, match.Proximity, order);
            order++;
        }
    }

    private static void AddSlot(
        CascadeWinners winners,
        string property,
        string value,
        PendingShorthand? shorthand,
        int rank,
        int layerIndex,
        int specificity,
        int proximity,
        int order,
        string? name = null)
    {
        var isInline = specificity == int.MaxValue;
        if (!winners.TryGetValue(property, out var head))
        {
            winners[property] = winners.NewSlot(name ?? property, value, shorthand, rank, layerIndex, specificity, proximity, order);
            return;
        }

        // Search the linked list for a node with the same tier (Rank, LayerIndex, IsInline).
        CascadeSlot? existingTierNode = null;
        for (var curr = head; curr != null; curr = curr.NextTier)
        {
            if (curr.Rank == rank && curr.LayerIndex == layerIndex && curr.IsInline == isInline)
            {
                existingTierNode = curr;
                break;
            }
        }

        if (existingTierNode is not null)
        {
            bool beats = specificity != existingTierNode.Specificity
                ? specificity > existingTierNode.Specificity
                : proximity != existingTierNode.Proximity
                    ? proximity < existingTierNode.Proximity
                    : order >= existingTierNode.Order;
            if (beats)
            {
                existingTierNode.Name = name ?? property;
                existingTierNode.Value = value;
                existingTierNode.Shorthand = shorthand;
                existingTierNode.Specificity = specificity;
                existingTierNode.Proximity = proximity;
                existingTierNode.Order = order;
            }
            return;
        }

        var newSlot = winners.NewSlot(name ?? property, value, shorthand, rank, layerIndex, specificity, proximity, order);
        if (newSlot.Beats(head))
        {
            newSlot.NextTier = head;
            winners[property] = newSlot;
            return;
        }

        var prev = head;
        while (prev.NextTier is not null && !newSlot.Beats(prev.NextTier))
        {
            prev = prev.NextTier;
        }

        newSlot.NextTier = prev.NextTier;
        prev.NextTier = newSlot;
    }

    // What a declaration expands to depends on the declaration alone. The rule index keeps it for the rules of
    // the sheets (CssCascadeRuleIndex.DeclarationsAt). This is for inline styles, and for shorthands whose var()
    // is substituted, which many elements have alike. Bounded like the matcher's selector splits.
    private static readonly BoundedCache<(string Property, string Value), Longhand[]> LonghandCache = new(limit: 8192);

    /// <summary>What a declaration of a shorthand gives one of its longhands.</summary>
    /// <param name="Value">Its part of the shorthand's text, or empty while it is pending.</param>
    /// <param name="Shorthand">The shorthand it is pending on, or null.</param>
    internal readonly record struct Longhand(string Name, string Value, PendingShorthand? Shorthand);

    /// <summary>
    /// The longhands a declaration of <paramref name="property"/> sets, each with its part of
    /// <paramref name="value"/>, or none when it is not a modelled shorthand. When the value has something to
    /// substitute, they are pending and have no part yet. The shorthand is among them then, with all of its
    /// text: should that turn out invalid, all are unset.
    /// </summary>
    private static Longhand[] ShorthandLonghands(string property, string value)
    {
        if (LonghandCache.TryGetValue((property, value), out var cached))
            return cached;

        Longhand[] longhands;
        if (!ContainsSubstitutionFunction(value))
        {
            longhands = [.. SplitShorthand(property, value).Select(static part => new Longhand(part.Key, part.Value, null))];
        }
        else if (SplitShorthand(property, "unset") is { Count: > 0 } all)
        {
            // All of them, as a keyword is the value of each. What the text gives them would be a guess.
            var shorthand = new PendingShorthand(property, value);
            longhands =
            [
                new Longhand(property, value, shorthand),
                .. all.Keys.Select(name => new Longhand(name, string.Empty, shorthand)),
            ];
        }
        else
        {
            longhands = [];
        }

        LonghandCache.Add((property, value), longhands);
        return longhands;
    }

    /// <summary>
    /// The part of <paramref name="value"/> each longhand of <paramref name="property"/> gets, or none
    /// when it is not a modelled shorthand.
    /// </summary>
    private static Dictionary<string, string> SplitShorthand(string property, string value)
    {
        // Expand the shorthand in isolation: ExpandCssShorthands is additive and only
        // fills longhands, so every key it adds beyond the shorthand itself is exactly
        // one of that shorthand's longhands, with the shorthand's own value split per
        // the property's grammar (box 1–4 values, the background/font component order, …).
        var expanded = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            [property] = Calculate(property, value),
        };
        ExpandCssShorthands(expanded);

        // Not in that expansion, as HtmlBridge has it for its own maps: see CssStyleEngine.Corners.cs.
        if (IsKeyword(property, "border-radius"))
            SplitRadius(expanded, expanded[property]);

        expanded.Remove(property);
        return expanded;
    }

    /// <summary>
    /// The first two criteria of the cascade (CSS Cascade 5 §6.1), the higher the better: origin and
    /// importance, and between equals the context. There the outermost <paramref name="place"/> wins, and with
    /// <c>!important</c> the innermost.
    /// </summary>
    private static int CascadeRank(CssOrigin origin, bool important, int place) =>
        important
            ? origin switch { CssOrigin.Author => 3, CssOrigin.User => 4, _ => 5 } * CssTreeContexts.Count + place
            : origin switch { CssOrigin.UserAgent => 0, CssOrigin.User => 1, _ => 2 } * CssTreeContexts.Count + (CssTreeContexts.Count - 1 - place);

    private const int FirstImportantRank = 3 * CssTreeContexts.Count;

    /// <summary>
    /// The rank of a normal declaration from the origin and the context of one with <paramref name="rank"/>.
    /// <see cref="CascadeRank"/> has both in the reverse order for an important one.
    /// </summary>
    private static int NormalRankOf(int rank) =>
        rank >= FirstImportantRank ? 2 * FirstImportantRank - 1 - rank : rank;

    // One idle scratch set per thread. Taking it out of the slot while a cascade is running
    // keeps recursive container queries and reentrant host callbacks on their own scratch sets.
    [ThreadStatic]
    private static CascadeWinners? _reusableCascadeWinners;

    private sealed class CascadeWinners() : Dictionary<string, CascadeSlot>(StringComparer.OrdinalIgnoreCase)
    {
        private const int MaxReusableSlots = 128;
        private readonly List<CascadeSlot> _slots = [];
        private int _used;

        public CascadeSlot NewSlot(string name, string value, PendingShorthand? shorthand,
            int rank, int layerIndex, int specificity, int proximity, int order)
        {
            if (_used == _slots.Count)
                _slots.Add(new CascadeSlot());

            var slot = _slots[_used++];
            slot.Initialize(name, value, shorthand, rank, layerIndex, specificity, proximity, order);
            return slot;
        }

        public bool TryReset()
        {
            if (_slots.Count > MaxReusableSlots)
                return false;

            Clear();
            for (var i = 0; i < _used; i++)
                _slots[i].ClearReferences();
            _used = 0;
            return true;
        }
    }

    private sealed class CascadeSlot
    {
        public string Name { get; set; } = string.Empty; // Can be a flow-relative name or `all`.
        public string Value { get; set; } = string.Empty;
        public PendingShorthand? Shorthand { get; set; }
        public int Rank { get; private set; }
        public int LayerIndex { get; private set; }
        public int Specificity { get; set; }
        public int Proximity { get; set; }
        public int Order { get; set; }
        public CascadeSlot? NextTier { get; set; }

        public void Initialize(string name, string value, PendingShorthand? shorthand,
            int rank, int layerIndex, int specificity, int proximity, int order)
        {
            Name = name;
            Value = value;
            Shorthand = shorthand;
            Rank = rank;
            LayerIndex = layerIndex;
            Specificity = specificity;
            Proximity = proximity;
            Order = order;
        }

        public void ClearReferences()
        {
            Name = string.Empty;
            Value = string.Empty;
            Shorthand = null;
            NextTier = null;
        }

        public bool IsInline => Specificity == int.MaxValue;

        public bool Beats(CascadeSlot other)
        {
            if (Rank != other.Rank)
                return Rank > other.Rank;

            if (IsInline != other.IsInline)
                return IsInline;

            if (LayerIndex != other.LayerIndex)
                return Rank >= FirstImportantRank ? LayerIndex < other.LayerIndex : LayerIndex > other.LayerIndex;

            if (Specificity != other.Specificity)
                return Specificity > other.Specificity;

            if (Proximity != other.Proximity)
                return Proximity < other.Proximity;

            return Order >= other.Order;
        }

        /// <summary>
        /// The slot whose value counts when this one wins: this one, or for <c>revert</c> and
        /// <c>revert-layer</c> the one that it rolls back to, if there is one.
        /// </summary>
        public CascadeSlot RollBack()
        {
            var current = this;
            while (current.NextLower(current.Value) is { } lower)
                current = lower;

            return current;
        }

        /// <summary>
        /// Whether its value may come to a revert keyword only when a <c>var()</c> is substituted, and there is
        /// something below. That keyword is in the text then, in a fallback: no custom property has one for its
        /// value, as <c>--x: revert</c> rolls back <c>--x</c> itself.
        /// </summary>
        public bool MayRevert => NextTier is not null &&
            (Shorthand?.Value ?? Value).Contains("revert", StringComparison.OrdinalIgnoreCase);

        /// <summary>Whether it has functions to substitute, and is not declared as <paramref name="property"/>.</summary>
        public bool IsSubstitutedByAnotherNameThan(string property) =>
            !Name.Equals(property, StringComparison.OrdinalIgnoreCase) &&
            (Shorthand is not null || ContainsSubstitutionFunction(Value));

        /// <summary>
        /// The slot that this one rolls back to if its declaration has come to <paramref name="value"/> and that
        /// is <c>revert</c> or <c>revert-layer</c>: the next one in the cascade that is in a lower origin, or in
        /// a lower layer. Null if none is, and if the value is anything else.
        /// </summary>
        /// <remarks>
        /// <para>
        /// Which of two layers is the lower one does not depend on importance: it is the one whose normal
        /// declarations lose, for their origin, their context or their layer in it. An important
        /// <c>revert-layer</c> therefore takes back the normal declarations of its layer as well, and
        /// everything between the two, which is from higher layers. It is the same with origins and an
        /// important <c>revert</c>. This is what Chromium does.
        /// </para>
        /// <para>
        /// The style attribute is the exception, as it is above the sheets of its context for important
        /// declarations too. Theirs are between its two levels, but in a lower layer, so an important
        /// <c>revert-layer</c> in the attribute does not skip them. They are in the same origin, so an
        /// important <c>revert</c> does.
        /// </para>
        /// </remarks>
        public CascadeSlot? NextLower(string? value)
        {
            if (NextTier is null)
                return null;

            var toLowerOrigin = IsKeyword(value, "revert");
            if (!toLowerOrigin && !IsKeyword(value, "revert-layer"))
                return null;

            var slot = NextTier;
            while (slot is not null && !(toLowerOrigin ? slot.IsInLowerOriginThan(this) : slot.IsInLowerLayerThan(this)))
                slot = slot.NextTier;
            return slot;
        }

        // The contexts of an origin have ranks next to each other.
        private bool IsInLowerOriginThan(CascadeSlot other) =>
            NormalRankOf(Rank) / CssTreeContexts.Count < NormalRankOf(other.Rank) / CssTreeContexts.Count;

        private bool IsInLowerLayerThan(CascadeSlot other)
        {
            var (rank, otherRank) = (NormalRankOf(Rank), NormalRankOf(other.Rank));
            if (rank != otherRank)
                return rank < otherRank;

            if (IsInline != other.IsInline)
                return other.IsInline;

            return LayerIndex < other.LayerIndex;
        }
    }

    /// <summary>
    /// A registered style sheet, its origin, and the root of the tree it belongs to and the element it comes
    /// from, if it was given them.
    /// </summary>
    internal readonly record struct StyleSheetEntry(
        CssStyleSheet Sheet, CssOrigin Origin, DomNode? Tree = null, DomElement? Owner = null);

    // ---- Pseudo-element targeting -----------------------------------------

    /// <summary>
    /// What <paramref name="rule"/> is for by each of its selectors, without those that reach nothing.
    /// </summary>
    /// <remarks>
    /// By a selector that names a pseudo-element, in either spelling, a rule is for that one and not for the
    /// element, and only if the selector ends there. With more behind it, it is for something the cascade
    /// does not style: <c>a::before:hover</c>, or <c>x-button::part(label)::before</c>, which is for the box
    /// of an element in the button's shadow tree and gave the button one. A pseudo-element in an argument or
    /// a value is not the selector's own: <c>a[title="::x"]</c> is for the link, and so is
    /// <c>:is(.btn, .btn::before).x</c>, to which <c>.btn, .btn::before { &amp;.x { … } }</c> is desugared.
    /// <para>
    /// <c>::slotted()</c> and <c>::part()</c> are written like pseudo-elements and are none:
    /// <c>slot.wide::slotted(p)</c> is for the <c>p</c> elements in that slot, <c>slot.wide::slotted(p)::before</c>
    /// for the box of each, and <c>x-tabs::part(label):hover</c> for a label inside of the tabs that is hovered.
    /// </para>
    /// </remarks>
    /// <param name="isScoped">Whether the rule is in an <c>@scope</c>, where <c>:scope</c> may be implied.</param>
    internal static CssCascadeRuleIndex.Target[] TargetsOf(CssStyleRule rule, bool isScoped)
    {
        if (IsInInvalidRule(rule))
            return [];

        var targets = new List<CssCascadeRuleIndex.Target>(rule.Selectors.Selectors.Count);
        foreach (var selector in rule.Selectors.Selectors)
        {
            var text = CssSyntax.TrimPreservingEscapes(selector.Text);
            var start = CssSelectorMatcher.PseudoElementStart(text);
            if (start < 0)
                targets.Add(new(null, Read(text), selector.Specificity));
            else if (NormalizePseudoElement(text[start..]) is { } pseudoElement)
                targets.Add(new(pseudoElement, Read(OriginatingSelector(text[..start])), selector.Specificity));
            else if (CssSelectorMatcher.TryReadSlotted(text, start, out var slotted, out var end) &&
                TryReadBehindSlotted(text[end..], out pseudoElement))
                targets.Add(new(pseudoElement, new(slotted), selector.Specificity, Slot: Read(OriginatingSelector(text[..start]))));
            else if (CssSelectorMatcher.TryReadPart(text, start, out var names, out end) &&
                TryReadBehindPart(text[end..], out var state, out pseudoElement))
                targets.Add(new(pseudoElement, new(state), selector.Specificity, Part: new(names, Read(OriginatingSelector(text[..start])))));
        }

        return [.. targets];

        CssSelectorMatcher.ParsedSelector Read(string text) => new(isScoped ? CssCascadeScope.SpellOutRoot(text) : text);
    }

    /// <summary>
    /// Whether <paramref name="rule"/> is nested in a style rule that is not valid, at whatever depth. Nothing in
    /// such a rule counts, be it a style rule, an <c>@layer</c> or an <c>@property</c>.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The selectors that the parser makes of nested ones do not tell. An <c>:is()</c> around the parent's drops an
    /// invalid one, so that <c>a:not(.x &amp;)</c> matches every link, and <c>:is(.x, &amp;)</c> every <c>.x</c>.
    /// </para>
    /// <para>
    /// One valid selector is enough to make a rule valid. In a browser all of them have to be, but the cascade
    /// keeps the valid rest of a list (<see cref="CssSelectorGapKind.Invalid"/>), and what is nested in the rule is
    /// treated like the rule itself: for <c>.btn, :bogus { color: red; .dark &amp; { color: blue } }</c> a
    /// <c>.btn</c> is red, and blue in a <c>.dark</c>.
    /// </para>
    /// </remarks>
    internal static bool IsInInvalidRule(CssRule rule)
    {
        for (var parent = rule.ParentRule; parent is not null; parent = parent.ParentRule)
        {
            if (!CssSelectorMatcher.HasValidSelector(parent.SelectorText))
                return true;
        }

        return false;
    }

    /// <summary>
    /// Whether <paramref name="text"/> may stand behind a <c>::slotted()</c>: nothing, or a pseudo-element that is
    /// a box of its own (CSS Pseudo 4 §4). <c>::first-line</c>, <c>::first-letter</c> and <c>::selection</c> are not.
    /// </summary>
    internal static bool TryReadBehindSlotted(string text, out string? pseudoElement)
    {
        pseudoElement = NormalizePseudoElement(text);
        return text.Length == 0 || pseudoElement is "::before" or "::after" or "::marker" or "::placeholder" or "::backdrop";
    }

    /// <summary>
    /// Whether <paramref name="text"/> may stand behind a <c>::part()</c>: the pseudo-classes of a state, such as
    /// <c>:hover</c>, and then what may stand behind a <c>::slotted()</c>.
    /// </summary>
    internal static bool TryReadBehindPart(string text, out string state, out string? pseudoElement)
    {
        var start = CssSelectorMatcher.PseudoElementStart(text);
        state = start < 0 ? text : text[..start];
        pseudoElement = null;
        if (state.Length > 0 && !CssSelectorMatcher.AsksOnlyForState(state))
            return false;

        if (state.Length == 0)
            state = "*";
        return start < 0 || TryReadBehindSlotted(text[start..], out pseudoElement);
    }

    /// <summary>
    /// The selector for a pseudo-element's originating element: <paramref name="prefix"/>, what
    /// precedes the pseudo-element, with a universal selector where its compound was empty.
    /// </summary>
    /// <remarks>
    /// A pseudo-element belongs to the compound it ends, so <c>.nose div :after</c> is
    /// <c>.nose div *::after</c>: an after box for every element inside a div inside the nose. Cutting
    /// the pseudo-element off and trimming left <c>.nose div</c>, which gave a div the box as well;
    /// Acid2 then drew a black bar across the face under its nose.
    /// </remarks>
    private static string OriginatingSelector(string prefix)
    {
        var origin = CssSyntax.TrimPreservingEscapes(prefix);
        if (origin.Length == 0)
            return "*";

        var endedWithWhitespace = origin.Length < prefix.TrimStart().Length;
        var endedWithCombinator = origin[^1] is '>' or '+' or '~' && !IsEscaped(origin, origin.Length - 1);
        return endedWithWhitespace || endedWithCombinator ? origin + " *" : origin;
    }

    private static bool IsEscaped(string text, int index)
    {
        var backslashes = 0;
        while (index - backslashes - 1 >= 0 && text[index - backslashes - 1] == '\\')
            backslashes++;
        return backslashes % 2 == 1;
    }

    private static bool IsPropertyAllowedForPseudoElement(string? pseudoElement, string propertyName) =>
        pseudoElement switch
        {
            null => true,
            "::first-line" or "::first-letter" => IsFirstLineOrLetterProperty(propertyName),
            // The text of a placeholder runs like what is typed in its place, whatever the page says (CSS Pseudo 4).
            "::placeholder" => propertyName is not ("direction" or "text-orientation" or "writing-mode"),
            _ => true,
        };

    private static bool IsFirstLineOrLetterProperty(string propertyName) =>
        propertyName.StartsWith("--", StringComparison.Ordinal)
        || propertyName is "all"
        or "color"
        or "background-color"
        or "font"
        or "font-family"
        or "font-size"
        or "font-style"
        or "font-variant"
        or "font-weight"
        or "line-height"
        or "letter-spacing"
        or "word-spacing"
        or "text-decoration"
        or "text-transform";

    /// <summary>
    /// Canonicalizes a pseudo-element selector to its <c>::</c>-prefixed form
    /// (e.g. <c>:before</c> → <c>::before</c>) for the recognized rendered
    /// pseudo-elements, or <c>null</c> for empty/unrecognized input. The single
    /// source of truth shared with the HtmlBridge computed-style host.
    /// </summary>
    public static string? NormalizePseudoElement(string? pseudoElement)
    {
        if (string.IsNullOrWhiteSpace(pseudoElement))
            return null;

        pseudoElement = pseudoElement.Trim();
        if (pseudoElement.Equals("::before", StringComparison.OrdinalIgnoreCase) ||
            pseudoElement.Equals(":before", StringComparison.OrdinalIgnoreCase))
            return "::before";
        if (pseudoElement.Equals("::after", StringComparison.OrdinalIgnoreCase) ||
            pseudoElement.Equals(":after", StringComparison.OrdinalIgnoreCase))
            return "::after";
        if (pseudoElement.Equals("::first-line", StringComparison.OrdinalIgnoreCase) ||
            pseudoElement.Equals(":first-line", StringComparison.OrdinalIgnoreCase))
            return "::first-line";
        if (pseudoElement.Equals("::first-letter", StringComparison.OrdinalIgnoreCase) ||
            pseudoElement.Equals(":first-letter", StringComparison.OrdinalIgnoreCase))
            return "::first-letter";
        if (pseudoElement.Equals("::selection", StringComparison.OrdinalIgnoreCase))
            return "::selection";
        if (pseudoElement.Equals("::backdrop", StringComparison.OrdinalIgnoreCase))
            return "::backdrop";
        if (pseudoElement.Equals("::marker", StringComparison.OrdinalIgnoreCase))
            return "::marker";
        // The second is its old name, which many style sheets still have next to the other.
        if (pseudoElement.Equals("::placeholder", StringComparison.OrdinalIgnoreCase) ||
            pseudoElement.Equals("::-webkit-input-placeholder", StringComparison.OrdinalIgnoreCase))
            return "::placeholder";

        return null;
    }

    // ---- Element access over the canonical DOM ----------------------------

    private static string? Attr(DomElement element, string name) =>
        element.GetAttribute(name);

    private static string TagLower(DomElement element) =>
        element.LocalName.ToLowerInvariant();
}
