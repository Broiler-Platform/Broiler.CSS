using System;
using System.Collections.Generic;
using System.Threading;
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

    // Has the lock that guards the sheets and what is made of them here, too (CssStyleCache.Sync).
    private readonly CssStyleCache _cache = new();

    private CssContainerQueries ContainerQueries => field ??= new CssContainerQueries(this);

    private readonly List<StyleSheetEntry> _sheets = [];

    // Bumped only when the *stylesheets* or the environment change — never by a DOM mutation.
    // The rule index is a function of the sheets alone, and CssStyleCache.Generation is bumped on every
    // mutation that could affect a style, so keying the index on that would rebuild it constantly for
    // no reason.
    private int _sheetGeneration;
    // Rule indexes are immutable after construction and shared under CssStyleCache.Sync. Screen and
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
    private CssMediaQueries.CustomMediaRegistry _customMedia = CssMediaQueries.CustomMediaRegistry.Empty;
    private int _customMediaGeneration = -1;
    private readonly HashSet<DomDocument> _observedDocuments = [];
    private CssEnvironment _environment = CssEnvironment.Headless;
    // Host-supplied override for an element's inline declaration block. The HtmlBridge
    // sets this to its live ElementRuntimeState inline map (the authoritative inline the
    // JS `el.style.X=` setters and the anchor resolver mutate, which never reaches the DOM
    // `style` attribute). Null = read the `style` attribute as usual.
    private Func<DomElement, string?>? _inlineStyleProvider;

    internal CssEnvironment Environment => _environment;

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
        _cache.InvalidateAll();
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
    internal DomElement? ParentOf(DomElement element) =>
        _followsFlatTree ? CssTreeContexts.ParentInFlatTree(element) : element.ParentElement;

    private void Register(StyleSheetEntry entry)
    {
        lock (_cache.Sync)
        {
            _sheets.Add(entry);
            _followsFlatTree |= entry.Tree is not null;
            _sheetGeneration++;
            ForgetWhatRulesSee();
            _cache.InvalidateAll();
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
        lock (_cache.Sync)
        {
            if (_sheets.Count == 0)
                return;
            _sheets.Clear();
            _followsFlatTree = false;
            _sheetGeneration++;
            ForgetWhatRulesSee();
            _cache.InvalidateAll();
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
        lock (_cache.Sync)
            _sheetGeneration++;
        _cache.InvalidateAll();
    }

    /// <summary>
    /// Evaluates a media-query list against the supplied CSS environment using the
    /// same evaluator that filters stylesheet rules in this engine.
    /// </summary>
    public static bool MatchesMediaQuery(string query, CssEnvironment environment) =>
        CssMediaQueries.EvaluateMediaQuery(query, environment.ViewportWidth, environment.ViewportHeight);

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
    /// Evaluates a complete <c>&lt;supports-condition&gt;</c> — the same grammar and the same
    /// oracle the cascade applies to an <c>@supports</c> prelude, so <c>not</c>, <c>and</c>,
    /// <c>or</c> and nested parentheses are all handled, and a malformed condition is simply
    /// false rather than an error.
    /// </summary>
    /// <remarks>
    /// This is the entry point behind the CSSOM <c>CSS.supports()</c> method, which has to
    /// answer exactly as the cascade would: a page that asks whether a feature is supported and
    /// then styles with it must get one consistent answer from both. Note what the oracle above
    /// models — what the reference browser understands, not what Broiler's layout engine has
    /// implemented — which is also the right answer for <c>CSS.supports()</c>, since a page
    /// feature-detects to decide which CSS to write, not to predict how it will be painted.
    /// </remarks>
    public static bool EvaluatesSupportsCondition(string condition) =>
        CssFeatureQueries.EvaluatesSupportsCondition(condition);

    /// <summary>
    /// Public entry point to the CSS shorthand-expansion pass. Given a property map, fills in
    /// longhand properties for any shorthands present (font, margin/padding/border families, inset,
    /// background, outline, list-style, overflow, overscroll-behavior, place-content, place-items, place-self,
    /// container, and the flow-relative ones of CSS Logical Properties, whose longhands are flow-relative as
    /// well). Additive and idempotent:
    /// it never removes the shorthand key and never overwrites a longhand that is already present.
    /// This is the single canonical implementation — <c>Broiler.HtmlBridge</c> routes its
    /// computed/declared style maps through it instead of a bridge-private copy that could drift
    /// (HtmlBridge DOM/CSS promotion roadmap, Phase 2).
    /// </summary>
    /// <remarks>
    /// A value can end in a priority (<see cref="CssPriority"/>), as in HtmlBridge's maps of an inline style. It is not
    /// split with the value, and every longhand that the shorthand adds gets it. An important shorthand wins over a
    /// normal one that sets the same longhand, as in the cascade. A longhand that is already present keeps its own
    /// priority, as it does its value: a normal <c>margin-top</c> stays as it is next to an important <c>margin</c>,
    /// although that wins over it in the cascade.
    /// </remarks>
    public static void ExpandShorthands(IDictionary<string, string> declarations) =>
        CssShorthands.ExpandShorthands(declarations);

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
        var mode = RenderMode.Current;
        var memos = _cache.StyleMemosFor(mode);
        var key = (element, normalizedPseudo, mode.CacheMode);
        if (memos.Computed.TryGetValue(key, out var cached))
            return cached;

        // Computed outside any lock: ComputeStyle re-enters the host (selector matching → DOM
        // bridge) which may mutate this engine's stylesheets, and it recurses into the ancestor
        // chain. Two threads computing the same key for the same generation store equal snapshots
        // (last writer wins). A computation that raced an invalidation is returned but not stored:
        // stored, it would outlive the InvalidateAll that should have discarded it.
        var generation = _cache.CaptureCacheGeneration();
        var snapshot = ComputeStyle(element, normalizedPseudo, []);
        _cache.StoreIfCurrent(memos, memos.Computed, key, snapshot, generation);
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
        foreach (var (property, value) in CssPropertyMaps.SnapshotWhere(map, static (_, value) => CssKeywords.IsKeyword(value, "currentcolor")))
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
        var values = declared.Values is SmallPropertyMap small
            ? small.Copy()
            : new Dictionary<string, string>(declared.Values, StringComparer.OrdinalIgnoreCase);
        foreach (var longhand in declared.Pending?.Keys ?? [])
        {
            if (values[longhand].Length == 0)
                values.Remove(longhand);
        }

        CssLogicalNames.AddLogicalNames(values, declared.Logical);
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
            return CssPropertyMaps.EmptyReadOnlyMap;

        ObserveDocument(element);

        var mode = RenderMode.Current;
        var memos = _cache.StyleMemosFor(mode);
        var key = (element, NormalizePseudoElement(pseudoElement), includeInlineStyle, mode.CacheMode);
        if (memos.Cascaded.TryGetValue(key, out var cached))
            return cached;

        var generation = _cache.CaptureCacheGeneration();
        var computed = CreateRendererSnapshot(key.element, key.Item2, key.includeInlineStyle);

        // Same guard as GetCascadedDeclarationMap, and for the same reason: selector matching can
        // call back into the host mid-cascade and re-sync the stylesheets, so a result derived from
        // the pre-re-sync sheets must not be published.
        _cache.StoreIfCurrent(memos, memos.Cascaded, key, computed, generation);
        return computed;
    }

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

    private void ComputeCascadedStyle(
        DomElement element,
        string? pseudoElement,
        HashSet<DomElement> ancestorsInProgress,
        bool includeInlineStyle,
        Dictionary<string, string> scratch)
    {
        // Parent computed style — used only to resolve the CSS-wide keywords and a relative
        // font-weight, never to backfill inherited properties (the renderer's own InheritStyle
        // does that). Few elements declare either, so it is computed when first asked for.
        var parentProps = new Lazy<IReadOnlyDictionary<string, string>?>(
            () => GetInheritedStyle(InheritanceParent(element, pseudoElement), ancestorsInProgress)?.AsMap(),
            LazyThreadSafetyMode.None);

        // 1. Cascade declarations from all registered stylesheets and, when requested,
        // the inline declaration block at author origin with inline specificity.
        var cascade = GetCascadedDeclarationMap(element, pseudoElement, includeInlineStyle);

        // 2. Custom properties: inheritance, registered defaults, var().
        var computed = CreateStyleMap(element, pseudoElement, cascade, hasInitials: true, shareCustomProperties: false, out _, scratch: scratch);

        // 3. Shorthand expansion, for a shorthand with a vendor prefix. The cascade has set the longhands of
        // the others. It fills in every longhand that is missing, so it comes before step 4, which removes
        // those that a keyword resets to nothing. Then `all`, for the properties that nothing else sets.
        CssShorthands.ExpandPhysicalShorthands(computed);
        SettleInheritedSpacing(computed, element, pseudoElement, parentProps);
        CssAllShorthand.ExpandAll(computed, pseudoElement, parentProps);

        // 4. attr() length substitution, and CSS-wide keywords (initial/unset/revert resolved; inherit
        // preserved here).
        CssLengthAttributes.ResolveLengthAttrFunctions(computed, element, _attributesReadByAttr);
        var declaredFontSize = CssFontSizes.TakeDeclaredFontSize(computed);
        CssComputedKeywords.ResolveCssWideKeywordProperties(computed, parentProps, forRenderer: true);

        // 5. Relative font-weight keywords need the inherited numeric weight.
        CssComputedKeywords.ResolveFontWeightKeywords(computed, parentProps);

        // 5b. The renderer compares writing modes and overflows with the current keywords.
        CssComputedKeywords.ResolveWritingMode(computed);
        CssComputedKeywords.ResolveOverlayKeyword(computed);

        // 6. Fold any remaining `inherit` to the parent's computed (used) value so the
        // renderer projects a concrete value. Drop it if the parent has none.
        CssComputedKeywords.FoldInheritKeyword(computed, parentProps, forRenderer: true);
        ResolveInheritedColor(computed, element, parentProps);
        // The renderer takes a keyword that is left (see InheritedValue) for what is written at the element of a
        // pseudo-element. The box of that has the right font size already.
        if (pseudoElement is not null && CssKeywords.IsKeyword(computed.GetValueOrDefault("font-size"), "inherit"))
            computed.Remove("font-size");
        GiveListStyleOnce(computed);

        // 7. Last, as what a size inherits is that of the same physical name.
        CssLogicalNames.NameForRenderer(computed, cascade);
        ResolveCurrentColorForRenderer(computed, element, pseudoElement);
        FitFontSizeToFamily(computed, declaredFontSize, element, pseudoElement);
        if (CssFontRelativeLengths.MayHaveFontRelativeLengths(computed, cascade) &&
            FontSizeInRenderer(computed, declaredFontSize, element, pseudoElement) is { } fontSize)
        {
            CssFontRelativeLengths.ResolveFontRelativeLengths(computed, fontSize);
        }
    }

    /// <summary>
    /// Leaves in <paramref name="computed"/>, a style for the renderer, either <c>list-style</c>, which that takes
    /// apart by itself, or its longhands, if another declaration has won for one of them. The renderer would undo that
    /// one if it came to <c>list-style</c> after it.
    /// </summary>
    private static void GiveListStyleOnce(Dictionary<string, string> computed)
    {
        if (!computed.TryGetValue(CssShorthands.ListStyle, out var value))
            return;

        var longhands = CssDeclarationValues.ShorthandLonghands(CssShorthands.ListStyle, value);
        if (Array.TrueForAll(longhands, longhand => computed.GetValueOrDefault(longhand.Name) == longhand.Value))
        {
            foreach (var longhand in longhands)
                computed.Remove(longhand.Name);
        }
        else
        {
            computed.Remove(CssShorthands.ListStyle);
        }
    }

    /// <summary>
    /// The element a style inherits from: a pseudo-element's is its originating element, and a
    /// principal box's its parent element.
    /// </summary>
    internal DomElement? InheritanceParent(DomElement element, string? pseudoElement) =>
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
            computed["font-size"] = CssFontSizes.FormatFontSizePx(px);

        // What is relative to it goes by the size that can be read.
        return fontSize with
        {
            UsualPx = CssFontSizes.RoundFontSizePx(fontSize.UsualPx!.Value),
            MonospacePx = CssFontSizes.RoundFontSizePx(fontSize.MonospacePx!.Value),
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
        var isMonospace = family is null || (CssKeywords.IsCssWideKeyword(family) && !CssKeywords.IsKeyword(family, "initial"))
            ? inherited.IsMonospace
            : CssKeywords.IsKeyword(family, "monospace");
        if (size is null)
            return isMonospace == inherited.IsMonospace ? inherited : inherited with { IsMonospace = isMonospace };

        if (CssKeywords.IsCssWideKeyword(size))
        {
            // The style has what the keyword stands for, and the initial size is in px there.
            var source = CssKeywords.IsKeyword(size, "initial") ? CssFontSize.Initial : inherited;
            var form = source.Form == CssFontSizeForm.Keyword ? CssFontSizeForm.Keyword : CssFontSizeForm.Length;
            return source with { IsMonospace = isMonospace, Form = form };
        }

        size = size.Trim();
        if (CssFontSizes.KeywordFontSizes.TryGetValue(size, out var keyword))
        {
            var monospacePx = CssDocumentMode.QuirksMode ? keyword.QuirksMonospacePx : keyword.MonospacePx;
            return new(keyword.Px, monospacePx, FollowsFamily: true, isMonospace, CssFontSizeForm.Keyword);
        }

        var value = CssMathFunctions.Calculate("font-size", size);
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
            ? new(px / CssFontSizes.MonospaceSizeRatio, px, FollowsFamily: true, isMonospace, CssFontSizeForm.Length)
            : new(px, px * CssFontSizes.MonospaceSizeRatio, FollowsFamily: true, isMonospace, CssFontSizeForm.Length);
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
                px = larger * CssFontSizes.RelativeSizeRatio;
                return true;
            case "smaller":
                if (parentPx is not { } smaller)
                    return false;
                px = smaller / CssFontSizes.RelativeSizeRatio;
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

    private CssComputedStyle GetComputedStyleInternal(DomElement element, HashSet<DomElement> ancestorsInProgress)
    {
        var mode = RenderMode.Current;
        var memos = _cache.StyleMemosFor(mode);
        var key = (element, (string?)null, mode.CacheMode);
        if (memos.Computed.TryGetValue(key, out var cached))
            return cached;

        var generation = _cache.CaptureCacheGeneration();
        var snapshot = ComputeStyle(element, pseudoElement: null, ancestorsInProgress);
        _cache.StoreIfCurrent(memos, memos.Computed, key, snapshot, generation);
        return snapshot;
    }

    // Cached sparse projection used as the inheritance source when sparseInheritance is on.
    // Mirrors GetComputedStyleInternal (element-keyed, cleared by InvalidateAll) so the
    // sparse recursion stays ~O(N) instead of recomputing every ancestor per query.
    private CssComputedStyle GetSparseComputedStyleInternal(
        DomElement element, HashSet<DomElement> ancestorsInProgress)
    {
        var mode = RenderMode.Current;
        var memos = _cache.StyleMemosFor(mode);
        var key = (element, (string?)null, mode.CacheMode);
        if (memos.Sparse.TryGetValue(key, out var cached))
            return cached;

        var generation = _cache.CaptureCacheGeneration();
        var computed = ComputeStyle(
            element, pseudoElement: null, ancestorsInProgress,
            backfillInitials: false, sparseInheritance: true);
        _cache.StoreIfCurrent(memos, memos.Sparse, key, computed, generation);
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
        var cascade = GetCascadedDeclarationMap(element, pseudoElement, includeInlineStyle: true);

        // 3. Custom properties: resolve inheritance, registered defaults, and var().
        var computed = CreateStyleMap(element, pseudoElement, cascade, hasInitials: backfillInitials,
            shareCustomProperties: true, out var sharedCustomProperties,
            room: backfillInitials ? CssPropertyDefaults.CommonInitialValues.Length : CssPropertyDefaults.CommonInheritedProperties.Length);

        // The `dir` attribute counts where nothing is declared: see DeclaredFlow.
        if (pseudoElement is null && CssMarkup.DirectionAttributeOf(element) is { } direction &&
            (!computed.TryGetValue("direction", out var declaredDirection) || CssKeywords.IsKeyword(declaredDirection, "revert-layer")))
        {
            computed["direction"] = direction;
        }

        // 4. Shorthand expansion, before the CSS-wide keywords for the reason in ComputeCascadedStyle.
        CssShorthands.ExpandPhysicalShorthands(computed);
        var reset = pseudoElement is null ? CssPropertyDefaults.ResetByBrowsers(element) : [];
        CssPropertyDefaults.ResolveResets(computed, reset);
        var exceptions = backfillInitials && pseudoElement is null ? CssPropertyDefaults.SetByBrowsers(element, computed) : [];
        CssAllShorthand.ExpandAll(computed, pseudoElement, parentStyle);

        // 4b. Inheritance of the properties that few elements declare.
        var rareNames = CssInheritance.InheritRareProperties(computed, cascade.RareNames, reset, parent,
            leavesAttributes: sparseInheritance && element.NamespaceUri == DomNamespaces.Svg);

        // 5. attr() length substitution, and CSS-wide keywords (initial / unset / revert; inherit
        // preserved).
        CssLengthAttributes.ResolveLengthAttrFunctions(computed, element, _attributesReadByAttr);
        var declaredFontSize = CssFontSizes.TakeDeclaredFontSize(computed);
        CssComputedKeywords.ResolveCssWideKeywordProperties(computed, parentStyle, forRenderer: false);

        // 6. Relative font-weight keywords need the inherited numeric weight.
        CssComputedKeywords.ResolveFontWeightKeywords(computed, parentStyle);
        CssComputedKeywords.ResolveWritingMode(computed);
        CssComputedKeywords.ResolveOverlayKeyword(computed);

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
            var missing = CssComputedKeywords.FoldInheritKeyword(computed, parentStyle, forRenderer: false);
            if (backfillInitials && missing is not null && parent is not null)
                exceptions = [.. exceptions, .. CssInheritance.InheritedOnDemand(missing, parent)];

            fontSize = ResolveComputedFontSize(
                computed, declaredFontSize, fontSize, InheritanceParent(element, pseudoElement), ancestorsInProgress);
        }

        ResolveInheritedColor(computed, element, parentStyle);

        // 7. Inheritance backfill for the other inherited properties not otherwise set.
        if (parentProps != null)
        {
            foreach (var property in CssPropertyDefaults.CommonInheritedProperties)
            {
                if (parentProps.TryGetValue(property, out var inherited) && !string.IsNullOrWhiteSpace(inherited))
                    computed.TryAdd(property, inherited);
            }
        }

        // An attr() that finds nothing leaves a font size that is not inherited. The initial one counts then (step 8).
        if (!computed.ContainsKey("font-size"))
            fontSize = CssFontSize.Initial;

        // 7b. As in 6b, for the other lengths that are inherited.
        if (!sparseInheritance && fontSize.Px is { } em && CssFontRelativeLengths.MayHaveFontRelativeLengths(computed, cascade))
            CssFontRelativeLengths.ResolveFontRelativeLengths(computed, em);

        // 8. Initial values for everything still unset. Skipped for the sparse
        // projection (see GetSparseComputedStyle), whose consumers require an
        // undeclared property to read back as absent (null) rather than as its
        // initial value — the same non-clobbering contract GetCascadedStyle keeps.
        if (backfillInitials)
        {
            foreach (var (property, value) in CssPropertyDefaults.CommonInitialValues)
                computed.TryAdd(property, value);
        }

        if (pseudoElement is null)
            CssFormControlSizes.ApplyApproximateFormControlComputedSizes(computed, element);

        // 9. The flow-relative names. A full style finds them by its flow when it is asked for them. That is the
        // flow of the parent's style and what the element declares, so no search up the tree is needed for it. The
        // sparse projection is a map, and has in it those of the sizes and the ones that are declared.
        if (backfillInitials)
        {
            CssBorderRadius.CompleteRadius(computed, cascade.Values);
            CssComputedKeywords.CompleteOverflow(computed);
            return new CssComputedStyle(StyleProperties())
            {
                FontSize = fontSize,
                Flow = DeclaredFlow(element, pseudoElement, cascade, parent?.Flow ?? CssFlow.Initial),
                InitialValues = element.NamespaceUri == DomNamespaces.Svg ? CssPropertyDefaults.InitialValuesOnDemandInSvg : CssPropertyDefaults.InitialValuesOnDemand,
                Exceptions = exceptions,
                RareNames = rareNames,
            };
        }

        CssLogicalNames.ApplyLogicalSizeAliases(computed);
        CssLogicalNames.AddLogicalNames(computed, cascade.Logical);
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
    /// One that comes to a revert keyword is that of a declaration below: see <see cref="CssDeclarationValues.ResolveSlot"/>.
    /// </summary>
    /// <param name="hasInitials">See <see cref="ResolveColorScheme"/>.</param>
    /// <param name="room">How many more properties the caller expects to add.</param>
    private Dictionary<string, string> CreateStyleMap(
        DomElement element,
        string? pseudoElement,
        CascadedDeclarations cascade,
        bool hasInitials,
        bool shareCustomProperties,
        out IReadOnlyDictionary<string, string>? sharedCustomProperties,
        int room = 0,
        Dictionary<string, string>? scratch = null)
    {
        var (declared, pending, slots, _, _) = cascade;
        var customProperties = GetResolvedCustomProperties(element, pseudoElement, cascade);
        // An attr() in a custom property is resolved against this element during computation.
        sharedCustomProperties = shareCustomProperties &&
            customProperties is CssCustomProperties.ResolvedCustomProperties { Count: > 0, RequiresAttributeResolution: false }
            ? customProperties
            : null;
        var customPropertyCount = sharedCustomProperties is null ? customProperties.Count : 0;
        var capacity = declared.Count + customPropertyCount + room;
        var map = scratch ?? new Dictionary<string, string>(capacity, StringComparer.OrdinalIgnoreCase);
        scratch?.EnsureCapacity(capacity);
        PendingShorthand? substituted = null;
        string? shorthandValue = null;
        Longhand[] longhands = [];
        foreach (var kv in declared)
        {
            if (slots is not null && !CssKeywords.IsCustomProperty(kv.Key) && slots.TryGetValue(kv.Key, out var slot))
            {
                Add(kv.Key, CssDeclarationValues.ResolveSlot(slot, customProperties));
            }
            else if (pending is not null && pending.TryGetValue(kv.Key, out var shorthand))
            {
                // The longhands of one shorthand follow each other, so this is done once for all of them.
                if (shorthand != substituted)
                {
                    substituted = shorthand;
                    shorthandValue = CssDeclarationValues.SubstituteShorthand(shorthand, customProperties);
                    longhands = shorthandValue is null ? [] : CssDeclarationValues.ShorthandLonghands(shorthand.Property, shorthandValue);
                }

                // An invalid shorthand is unset with its longhands. A valid one resets those it leaves out.
                var value = kv.Key.Equals(shorthand.Property, StringComparison.OrdinalIgnoreCase)
                    ? shorthandValue
                    : CssDeclarationValues.ValueOf(longhands, kv.Key);
                Add(kv.Key, value ?? "unset");
            }
            else if (!CssKeywords.IsCustomProperty(kv.Key))
            {
                Add(kv.Key, CssDeclarationValues.ResolveLonghand(kv.Key, kv.Value, customProperties));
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
            map.Add(name, value == CssSubstitution.CustomPropertyInvalidMarker ? string.Empty : value);
    }

    /// <summary>
    /// The value of <paramref name="property"/>, a longhand, in <paramref name="cascade"/>, which is the one
    /// of <paramref name="element"/>, with its functions substituted. Null if it has none or is invalid then.
    /// This is for a search that asks elements for a property or two, and does not need their styles.
    /// </summary>
    internal string? SubstitutedValueOf(DomElement element, CascadedDeclarations cascade, string property)
    {
        property = cascade.NameFor(property);
        if (!cascade.Values.TryGetValue(property, out var value))
            return null;

        PendingShorthand? shorthand = null;
        cascade.Pending?.TryGetValue(property, out shorthand);
        if (shorthand is null && !CssSubstitution.ContainsSubstitutionFunction(value))
            return value;

        var customProperties = GetResolvedCustomProperties(element, CollectCustomPropertyRegistrations());
        if (cascade.Slots?.GetValueOrDefault(property) is { } slot)
            return CssDeclarationValues.ResolveSlot(slot, customProperties);
        if (shorthand is null)
            return CssDeclarationValues.SubstituteLonghand(property, value, customProperties);

        return CssDeclarationValues.SubstituteShorthand(shorthand, customProperties) is { } substituted
            ? CssDeclarationValues.ValueOf(CssDeclarationValues.ShorthandLonghands(shorthand.Property, substituted), property)
            : null;
    }

    /// <summary>
    /// Returns the cascade-winning declared values (registered stylesheets, plus the
    /// inline declaration block when <paramref name="includeInlineStyle"/> is set) for
    /// (<paramref name="element"/>, <paramref name="pseudoElement"/>), memoized for the
    /// engine's current cache generation. The returned map is shared and must be treated
    /// as read-only by callers. The memo is cleared by <see cref="CssStyleCache.InvalidateAll"/> on any
    /// stylesheet / environment / document-mutation change — the same lifecycle that
    /// governs the computed-style <see cref="StyleMemos.Computed"/> — and a generation guard skips
    /// caching a result whose computation raced an invalidation.
    /// </summary>
    internal CascadedDeclarations GetCascadedDeclarationMap(
        DomElement element,
        string? pseudoElement,
        bool includeInlineStyle)
    {
        // The mode is captured once: it keys the memo, and it selects the rule index built under it.
        var mode = RenderMode.Current;
        var memos = _cache.StyleMemosFor(mode);
        var key = (element, pseudoElement, includeInlineStyle, mode.CacheMode);
        if (memos.Declared.TryGetValue(key, out var cached))
            return cached;

        // Captured before the inline style and the sheets are read, so that the store below can
        // reject a result that raced an invalidation.
        var generation = _cache.CaptureCacheGeneration();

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
        _cache.StoreIfCurrent(memos, memos.Declared, key, map, generation);
        return map;
    }

    private string? InlineStyleOf(DomElement element) =>
        _inlineStyleProvider is { } provider ? provider(element) : CssMarkup.Attr(element, "style");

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
        lock (_cache.Sync)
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
            var candidates = winners.Candidates;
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
                    CssDeclarationCascade.AddDeclarations(winners, ruleIndex.DeclarationsAt(candidate), pseudoElement, source, entry.LayerIndex, match, ref order);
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
                layerOrder.Scan(entry.Sheet.Rules, MediaApplies, CssConditionalGroups.SupportsApplies);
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
            CssDeclarationCascade.AddDeclarations(winners, declarations, pseudoElement, CssRuleSource.WithoutTree(CssOrigin.Author), CssCascadeLayerOrder.UnlayeredIndex, match, ref order);
        }

        CssBorderRadius.FileRadius(winners);
        CssAllShorthand.SpreadAll(winners);
        var logical = FileLogicalDeclarations(element, pseudoElement, inline, winners);
        return CssDeclarationCascade.DeclarationsOf(winners, logical);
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
            lock (_cache.Sync)
                return GetOrBuildRuleIndex(RenderMode.Current).CheckedRuleCount;
        }
    }

    /// <summary>
    /// The rule index for the current sheet set, built on first use after a sheet/environment
    /// change. Multithreading roadmap item #11.
    /// </summary>
    /// <remarks>
    /// Called with <see cref="CssStyleCache.Sync"/> held, and returns an immutable index the caller keeps using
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
        var pageSize = print ? new CssMediaQueries.MediaPageSizeDependency() : null;
        var index = CssCascadeRuleIndex.Build(
            _sheets,
            prelude => CssMediaQueries.EvaluateMediaQuery(prelude, viewportWidth, viewportHeight, customMedia, pageSize),
            CssConditionalGroups.SupportsApplies);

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
        lock (_cache.Sync)
        {
            var index = GetOrBuildRuleIndex(RenderMode.Current);
            return index.GetLayerOrder(origin);
        }
    }

    /// <summary>
    /// The custom media registry for the current sheet set, taking <see cref="CssStyleCache.Sync"/> itself.
    /// The linear-scan cascade path (<see cref="CollectFromRules"/>) runs outside the lock — it
    /// walks a sheet snapshot taken under it — so unlike <see cref="GetOrBuildRuleIndex"/> it
    /// cannot call the builder directly.
    /// </summary>
    private CssMediaQueries.CustomMediaRegistry CurrentCustomMedia()
    {
        lock (_cache.Sync)
            return GetOrBuildCustomMedia();
    }

    /// <summary>
    /// The <c>@custom-media</c> definitions of the current sheet set (Media Queries 5 §3),
    /// collected on first use after a sheet change. Called with <see cref="CssStyleCache.Sync"/> held,
    /// like <see cref="GetOrBuildRuleIndex"/>, and returns an immutable registry the caller
    /// keeps using outside the lock.
    /// </summary>
    private CssMediaQueries.CustomMediaRegistry GetOrBuildCustomMedia()
    {
        if (_customMediaGeneration == _sheetGeneration)
            return _customMedia;

        var registry = new CssMediaQueries.CustomMediaRegistry();
        foreach (var entry in _sheets)
            CssMediaQueries.CollectCustomMedia(entry.Sheet.Rules, registry);

        // Nothing defined is the overwhelmingly common case; share one instance for it so
        // an evaluation can compare against Empty rather than probe an empty dictionary.
        _customMedia = registry.Count == 0 ? CssMediaQueries.CustomMediaRegistry.Empty : registry;
        _customMediaGeneration = _sheetGeneration;
        return _customMedia;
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
            ContainerQueries.EvaluateContainerQuery(condition.Prelude, element, pseudoElement);
        results.Add(condition, holds);
        return holds;
    }

    /// <summary>
    /// Whether an @media rule applies its contents, for the linear scan and the @property registrations. The
    /// rule index is built with the environment that <see cref="GetOrBuildRuleIndex"/> reads once, under the
    /// lock.
    /// </summary>
    private bool MediaApplies(string prelude) =>
        CssMediaQueries.EvaluateMediaQuery(prelude, _environment.ViewportWidth, _environment.ViewportHeight, CurrentCustomMedia());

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
                    if (BestMatch(element, pseudoElement, CssRuleTargets.TargetsOf(styleRule, isScoped: scope is not null), scopes.RootsOf(scope, source), source) is { } match)
                        CssDeclarationCascade.AddDeclarations(winners, CssDeclarationValues.CheckDeclarations(styleRule.Declarations), pseudoElement, source, layerIndex, match, ref order);
                    break;

                case CssAtRule atRule when atRule.Name.Equals("media", StringComparison.OrdinalIgnoreCase):
                    if (MediaApplies(atRule.Prelude))
                        CollectFromRules(atRule.Rules, source, owner, layerOrder, layerIndex, scope, scopes, element, pseudoElement, winners, ref order);
                    break;

                case CssAtRule atRule when atRule.Name.Equals("supports", StringComparison.OrdinalIgnoreCase):
                    if (CssConditionalGroups.SupportsApplies(atRule.Prelude))
                        CollectFromRules(atRule.Rules, source, owner, layerOrder, layerIndex, scope, scopes, element, pseudoElement, winners, ref order);
                    break;

                case CssAtRule atRule when atRule.Name.Equals("container", StringComparison.OrdinalIgnoreCase):
                    // An @container rule applies its contents only when the element's query container
                    // satisfies the size condition. An unresolved container/size evaluates to false,
                    // matching the prior behaviour of ignoring the rule (see CssStyleEngine.ContainerQueries).
                    if (ContainerQueries.EvaluateContainerQuery(atRule.Prelude, element, pseudoElement))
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

    private static readonly CssInlineDeclarationCache InlineDeclarations = new();

    // One idle scratch set per thread. Taking it out of the slot while a cascade is running
    // keeps recursive container queries and reentrant host callbacks on their own scratch sets.
    [ThreadStatic]
    private static CascadeWinners? _reusableCascadeWinners;

    /// <summary>
    /// Canonicalizes a pseudo-element selector to its <c>::</c>-prefixed form
    /// (e.g. <c>:before</c> → <c>::before</c>) for the recognized rendered
    /// pseudo-elements, or <c>null</c> for empty/unrecognized input. The single
    /// source of truth shared with the HtmlBridge computed-style host.
    /// </summary>
    public static string? NormalizePseudoElement(string? pseudoElement) =>
        CssRuleTargets.NormalizePseudoElement(pseudoElement);
}
