using System;
using System.Collections.Concurrent;
using System.Collections.Frozen;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using Broiler.Dom;

namespace Broiler.CSS.Dom;

// Property metadata tables, custom-property resolution, attr() substitution,
// form-control sizing and logical-size aliases for the computed-style engine.
public sealed partial class CssStyleEngine
{
    private sealed class CustomPropertyRegistration
    {
        public required bool Inherits { get; init; }

        /// <summary>Null if none is registered, which makes it the guaranteed-invalid value. It can be empty.</summary>
        public required string? InitialValue { get; init; }

        /// <summary>Whether its syntax is <c>*</c>. Such a property keeps an invalid value, and one of
        /// another syntax is <c>unset</c> instead.</summary>
        public required bool IsUniversal { get; init; }
    }

    /// <summary>An <c>@property</c> that registers something, and by what it competes with others for that property.</summary>
    private readonly record struct PropertyRule(
        string Name, CustomPropertyRegistration Registration, CssOrigin Origin, int LayerIndex);

    private static readonly Regex LengthAttrFunctionPattern = LengthAttrRegex();

    // ---- @property registrations ------------------------------------------

    private Dictionary<string, CustomPropertyRegistration> CollectCustomPropertyRegistrations()
    {
        // Which properties are registered does not depend on whether :visited matches.
        var mode = RenderMode.Current with { VisitedLinks = false };

        // Collected under the lock, like the rule index: _sheets is mutated from other threads, and nothing
        // here calls back into the host.
        lock (_sync)
        {
            var memos = StyleMemosFor(mode);
            if (memos.RegistrationsGeneration != _sheetGeneration)
            {
                memos.Registrations.Clear();
                memos.RegistrationsGeneration = _sheetGeneration;
            }

            if (memos.Registrations.TryGetValue(mode.QuirksMode, out var current))
                return current;

            var ruleIndex = GetOrBuildRuleIndex(mode);
            var rules = new List<PropertyRule>();
            foreach (var entry in _sheets)
            {
                // An @property in a shadow tree registers nothing, as in browsers.
                if (entry.Tree is DomShadowRoot)
                    continue;

                var layerOrder = ruleIndex.GetLayerOrder(entry.Origin, entry.Tree);
                CollectPropertyRules(entry.Sheet.Rules, entry.Origin, layerOrder, CssCascadeLayerOrder.UnlayeredIndex, inScope: false, rules);
            }

            // Of several for one property the one counts that would win as a style rule (CSS Cascade 5 §6.4): its
            // origin decides, then its layer, and then which is the last. The sort leaves equal ones in their order.
            var registrations = new Dictionary<string, CustomPropertyRegistration>(StringComparer.OrdinalIgnoreCase);
            foreach (var rule in rules.OrderBy(static rule => rule.Origin).ThenBy(static rule => rule.LayerIndex))
                registrations[rule.Name] = rule.Registration;

            memos.Registrations[mode.QuirksMode] = registrations;
            return registrations;
        }
    }

    /// <summary>
    /// Adds the <c>@property</c> rules in <paramref name="rules"/> to <paramref name="found"/>, without those that
    /// register nothing. The rules are in the layer with <paramref name="layerIndex"/>, or in none.
    /// </summary>
    private void CollectPropertyRules(
        IReadOnlyList<CssRule> rules,
        CssOrigin origin,
        CssCascadeLayerOrder layerOrder,
        int layerIndex,
        bool inScope,
        List<PropertyRule> found)
    {
        foreach (var rule in rules)
        {
            if (rule is not CssAtRule atRule)
                continue;

            if (atRule.Name.Equals("property", StringComparison.OrdinalIgnoreCase) &&
                atRule.Declarations is { } declarations && !IsInInvalidRule(atRule))
            {
                var name = atRule.Prelude.Trim();
                if (name.StartsWith("--", StringComparison.Ordinal) && ReadRegistration(declarations) is { } registration)
                    found.Add(new PropertyRule(name, registration, origin, layerIndex));
            }

            if (atRule.Rules.Count == 0 || !GroupMayApply(atRule, inScope, MediaApplies, SupportsApplies))
                continue;

            // A layer without an index applies to nothing, here as for the style rules in it.
            var innerLayerIndex = atRule.Name.Equals("layer", StringComparison.OrdinalIgnoreCase)
                ? layerOrder.GetLayerIndex(atRule)
                : layerIndex;
            if (innerLayerIndex >= 0)
                CollectPropertyRules(atRule.Rules, origin, layerOrder, innerLayerIndex, inScope || atRule.Name.Equals("scope", StringComparison.OrdinalIgnoreCase), found);
        }
    }

    /// <summary>
    /// What an <c>@property</c> with these <paramref name="descriptors"/> registers, or null if the rule is invalid.
    /// Such a rule is ignored, and another one for the same property counts.
    /// </summary>
    /// <remarks>
    /// <para>
    /// As in Chromium 159, a rule needs a <c>syntax</c> and an <c>inherits</c>, and with any syntax but <c>*</c> an
    /// initial value (CSS Properties and Values API 1). The newest draft gives the first two a default, <c>*</c> and
    /// <c>true</c>.
    /// </para>
    /// <para>
    /// The initial value has to be the same for every element. It is not if it is a CSS-wide keyword, or if it has a
    /// <c>var()</c> or another function that is substituted. A value that does not fit its syntax, or is relative to a
    /// font, makes a rule invalid as well. That is not looked for.
    /// </para>
    /// </remarks>
    private static CustomPropertyRegistration? ReadRegistration(CssDeclarationBlock descriptors)
    {
        var syntax = ReadDescriptor(descriptors, "syntax", PropertySyntax.Read);
        var inherits = ReadDescriptor(descriptors, "inherits", static value =>
            ReadIdentifier(value)?.ToLowerInvariant() is ("true" or "false") and var keyword ? keyword : null);
        if (syntax is null || inherits is null)
            return null;

        var initialValue = ReadDescriptor(descriptors, "initial-value", static value =>
            SubstitutionSyntax.CheckInitialValue(value) == Substitutions.Malformed ? null : value);
        var isUniversal = syntax == PropertySyntax.Universal;
        if (string.IsNullOrWhiteSpace(initialValue) ? !isUniversal : DependsOnElement(initialValue))
            return null;

        // Only the syntax * allows a `#var(--x)`, which is no function.
        if (initialValue is not null && !isUniversal && SubstitutionSyntax.CheckInitialValue(initialValue) == Substitutions.CustomOnly)
            return null;

        return new CustomPropertyRegistration
        {
            Inherits = inherits == "true",
            InitialValue = initialValue,
            IsUniversal = isUniversal,
        };

        static bool DependsOnElement(string value) =>
            SubstitutionSyntax.CheckInitialValue(value) == Substitutions.Valid ||
            (ReadIdentifier(value) is { } word && IsReservedKeyword(word));
    }

    /// <summary>
    /// What <paramref name="read"/> makes of the last valid descriptor <paramref name="name"/>, or null if there is
    /// none. An invalid one, for which it gives null, is dropped alone, and so is any with <c>!important</c>.
    /// </summary>
    private static string? ReadDescriptor(CssDeclarationBlock descriptors, string name, Func<string, string?> read) =>
        descriptors.Declarations
            .Where(descriptor => !descriptor.Important && descriptor.Name.Equals(name, StringComparison.OrdinalIgnoreCase))
            .Select(descriptor => read(descriptor.Value.Text))
            .LastOrDefault(static value => value is not null);

    // ---- Custom-property resolution ---------------------------------------

    /// <summary>
    /// The custom properties of <paramref name="element"/>, or of its <paramref name="pseudoElement"/>,
    /// whose cascade is <paramref name="declared"/>: inherited, registered defaults applied, and
    /// <c>var()</c> and CSS-wide keywords resolved. The map is shared and must not be changed.
    /// </summary>
    private IReadOnlyDictionary<string, string> GetResolvedCustomProperties(DomElement element,
        string? pseudoElement, CascadedDeclarations declared)
    {
        // The element's own map already holds every custom property its cascade declares, inline
        // style among them, so nothing in `declared` adds to it. Overlaying them again would also
        // let a cascade without inline style (the renderer's) put a sheet's value back over the
        // element's inline one.
        var registrations = CollectCustomPropertyRegistrations();
        var resolved = GetResolvedCustomProperties(element, registrations);
        if (pseudoElement is null)
            return resolved;

        // A pseudo-element's map is resolved from that of its originating element, which it inherits
        // from (InheritanceParent), by the step that resolves a child's map from its parent's.
        return ResolveCustomProperties(declared, resolved, registrations);
    }

    private static bool DeclaresCustomProperty(IReadOnlyDictionary<string, string> declarations)
    {
        foreach (var kv in declarations)
        {
            if (IsCustomProperty(kv.Key))
                return true;
        }

        return false;
    }

    /// <summary>
    /// The resolved custom properties of <paramref name="element"/>: its parent's, less the registered
    /// ones that do not inherit, with its own cascaded ones (inline style included) over them, finalized.
    /// The map is shared, also with the elements that take their parent's unchanged, and must not be
    /// changed.
    /// </summary>
    /// <remarks>
    /// An element's map is a function of its parent's and its own cascade, so it is memoized per element
    /// with the other caches' lifecycle. Each element's styles used to rebuild the maps of all its
    /// ancestors, twice, from their cascades, which made styling a document cost the sum of its
    /// elements' depths in cascades even on a page that declares no custom property at all: on
    /// html5test.com, 40% of each pointer move. The chain is walked up to the nearest ancestor already
    /// known and resolved downwards from there, so a deep tree costs no stack.
    /// </remarks>
    private IReadOnlyDictionary<string, string> GetResolvedCustomProperties(DomElement element,
        Dictionary<string, CustomPropertyRegistration> registrations)
    {
        var renderMode = RenderMode.Current;
        var memos = StyleMemosFor(renderMode);
        var mode = renderMode.CacheMode;
        if (memos.CustomProperties.TryGetValue((element, mode), out var cached))
            return cached;

        // Captured before any ancestor's map is read, so that a map derived from one an invalidation
        // made stale is returned but never stored.
        var generation = CaptureCacheGeneration();

        var parent = ParentOf(element);
        if (parent is null)
            return ResolveAndStore(element, EmptyReadOnlyMap);

        // A parent styled earlier already supplies the complete inherited map.
        if (memos.CustomProperties.TryGetValue((parent, mode), out var parentMap))
            return ResolveAndStore(element, parentMap);

        var chain = new List<DomElement>();
        var seen = new HashSet<DomElement>(ReferenceEqualityComparer.Instance);
        IReadOnlyDictionary<string, string>? inherited = null;
        for (var current = element; current is not null && seen.Add(current); current = ParentOf(current))
        {
            if (memos.CustomProperties.TryGetValue((current, mode), out var known))
            {
                inherited = known;
                break;
            }

            chain.Add(current);
        }

        var resolved = inherited ?? EmptyReadOnlyMap;
        for (var index = chain.Count - 1; index >= 0; index--)
            resolved = ResolveAndStore(chain[index], resolved);

        return resolved;

        IReadOnlyDictionary<string, string> ResolveAndStore(DomElement current, IReadOnlyDictionary<string, string> inherited)
        {
            Interlocked.Increment(ref _customPropertyResolutionCount);
            var declared = GetCascadedDeclarationMap(current, pseudoElement: null, includeInlineStyle: true);
            var result = ResolveCustomProperties(declared, inherited, registrations);
            StoreIfCurrent(memos, memos.CustomProperties, (current, mode), result, generation);
            return result;
        }
    }

    /// <summary>How many elements' custom properties have been resolved: a test's measure of the memo.</summary>
    internal int CustomPropertyResolutionCount => _customPropertyResolutionCount;

    private int _customPropertyResolutionCount;

    /// <summary>How many different custom-property maps are memoized: a test's measure of their sharing.</summary>
    internal int DistinctCustomPropertyMapCount
    {
        get
        {
            lock (_sync)
                return _screenStyleMemos.CustomProperties.Values
                    .Concat(_printStyleMemos.Values.SelectMany(static node => node.Value.CustomProperties.Values))
                    .Distinct(ReferenceEqualityComparer.Instance).Count();
        }
    }

    /// <summary>How many computed styles are memoized: a test's measure of which ones a query needed.</summary>
    internal int MemoizedComputedStyleCount
    {
        get
        {
            lock (_sync)
                return _screenStyleMemos.Computed.Count + _printStyleMemos.Values.Sum(static node => node.Value.Computed.Count);
        }
    }

    /// <summary>
    /// The resolved custom properties of an element or a pseudo-element: <paramref name="parentResolved"/>,
    /// those of the element it inherits from, less the registered ones that do not inherit, with the
    /// custom properties among <paramref name="declared"/>, its cascade, over them. One whose value is
    /// invalid has the <see cref="CustomPropertyInvalidMarker"/>, for a child to inherit.
    /// </summary>
    private static IReadOnlyDictionary<string, string> ResolveCustomProperties(CascadedDeclarations declared,
        IReadOnlyDictionary<string, string> parentResolved, Dictionary<string, CustomPropertyRegistration> registrations)
    {
        // An element that declares none has its parent's, already resolved, unless an @property rule
        // stops one from inheriting. Most elements are like that: a page keeps its variables on :root.
        if (registrations.Count == 0 && !DeclaresCustomProperty(declared.Values))
            return parentResolved;

        // First what each property is without a declaration: inherited, or its initial value.
        var resolved = new ResolvedCustomProperties(parentResolved.Count);
        foreach (var kv in parentResolved)
        {
            resolved[kv.Key] = registrations.TryGetValue(kv.Key, out var registration) && !registration.Inherits
                ? registration.InitialValue ?? CustomPropertyInvalidMarker
                : kv.Value;
        }

        foreach (var (name, registration) in registrations)
        {
            if (registration.InitialValue is { } initial)
                resolved.TryAdd(name, initial);
        }

        // Then the declarations, and last those that refer to other properties, which need the values
        // these have here and not the text they are declared with.
        Dictionary<string, PendingCustomProperty>? pending = null;
        foreach (var kv in declared.Values)
        {
            if (!IsCustomProperty(kv.Key))
                continue;

            if (ContainsSubstitutionFunction(kv.Value))
            {
                (pending ??= new(StringComparer.OrdinalIgnoreCase)).Add(kv.Key,
                    new PendingCustomProperty(kv.Key, kv.Value, declared.Slots?.GetValueOrDefault(kv.Key)?.RollBack()));
            }
            else
            {
                DeclareCustomProperty(kv.Key, kv.Value, resolved, parentResolved, registrations);
            }
        }

        if (pending is not null)
            SubstituteCustomProperties(pending, resolved, parentResolved, registrations);

        resolved.RequiresAttributeResolution = resolved.Values.Any(UsesLengthAttr);
        return resolved;
    }

    private sealed class ResolvedCustomProperties(int capacity)
        : Dictionary<string, string>(capacity, StringComparer.OrdinalIgnoreCase)
    {
        public bool RequiresAttributeResolution { get; set; }
    }

    /// <summary>
    /// Gives <paramref name="name"/> its declared <paramref name="value"/> in <paramref name="resolved"/>,
    /// which holds what it is without a declaration. That is also what <c>unset</c> makes of it, and a
    /// revert keyword with nothing below its declaration.
    /// </summary>
    private static void DeclareCustomProperty(string name, string value, Dictionary<string, string> resolved,
        IReadOnlyDictionary<string, string> parentResolved, Dictionary<string, CustomPropertyRegistration> registrations)
    {
        if (!IsCssWideKeyword(value))
            resolved[name] = value;
        else if (IsKeyword(value, "initial"))
            resolved[name] = registrations.GetValueOrDefault(name)?.InitialValue ?? CustomPropertyInvalidMarker;
        else if (IsKeyword(value, "inherit") && parentResolved.TryGetValue(name, out var inherited))
            resolved[name] = inherited;
    }

    /// <summary>A declared custom property that has a <c>var()</c> or an <c>env()</c> to substitute.</summary>
    /// <param name="slot">The slot in the cascade that has the value, if it may come to a revert keyword.</param>
    private sealed class PendingCustomProperty(string name, string value, CascadeSlot? slot)
    {
        private CustomPropertyReference[] _references = ReferencesIn(value);
        private int _read;

        public string Name => name;

        public string Value => value;

        /// <summary>The reference that it has got to, or null when it has been through all that count.</summary>
        public CustomPropertyReference? Reference => _read < _references.Length ? _references[_read] : null;

        /// <summary>Its number in the order in which the properties are begun, or 0 before it is.</summary>
        public int Number { get; set; }

        /// <summary>
        /// The lowest number of the properties that it is known to be in a cycle with. That is its own if it
        /// was begun before the others.
        /// </summary>
        public int Low { get; set; } = int.MaxValue;

        public bool InCycle => Low <= Number;

        /// <summary>
        /// Whether it is begun, and is or may be in a cycle with a property that still waits. Who refers to it
        /// is in that cycle too then.
        /// </summary>
        public bool IsOpen { get; set; }

        /// <summary>Goes on to the next reference, in the fallback of this one or behind that.</summary>
        public void GoOn(bool useFallback) => _read = useFallback ? _read + 1 : _references[_read].Next;

        /// <summary>
        /// Takes the value of the declaration below, which is then to be substituted, if this one's has come
        /// to a revert keyword. False if there is none below, and if <paramref name="substituted"/> is
        /// anything else.
        /// </summary>
        public bool RollBack(string substituted)
        {
            if (slot?.NextLower(substituted) is not { } lower)
                return false;

            slot = lower;
            value = lower.Value;
            _references = ReferencesIn(value);
            _read = 0;
            return true;
        }
    }

    /// <summary>
    /// Declares each of the <paramref name="pending"/> properties with its functions substituted, after
    /// the ones it refers to.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Which ones it refers to shows only on the way, because a fallback counts where it is used and nowhere
    /// else. So each goes through its references in the order they are written, and waits where it comes upon
    /// a property that is not begun yet. This does not recurse, because a page can chain more properties than
    /// the call stack has room for.
    /// </para>
    /// <para>
    /// One that comes upon a property waiting for it closes a cycle, with all in between. It is in that cycle
    /// as well if it comes upon one that is done but was found in it: the cycles are the strongly connected
    /// components of what refers to what, and this is Tarjan's algorithm for them. Those in a cycle are
    /// invalid whatever fallbacks they have (CSS Variables 1 §2.3).
    /// </para>
    /// <para>
    /// A property that is known to be in a cycle uses no more fallbacks. As in Chromium, what it would refer to
    /// in one of them is not in the cycle for that, and neither is what refers to it.
    /// </para>
    /// </remarks>
    private static void SubstituteCustomProperties(Dictionary<string, PendingCustomProperty> pending,
        Dictionary<string, string> resolved, IReadOnlyDictionary<string, string> parentResolved,
        Dictionary<string, CustomPropertyRegistration> registrations)
    {
        // Each waits for the next. The open ones are these and those done whose cycle one of these is in.
        var waiting = new Stack<PendingCustomProperty>();
        var open = new Stack<PendingCustomProperty>();
        var begun = 0;
        Func<string, string> valueOf = name => resolved.GetValueOrDefault(name, CustomPropertyInvalidMarker);
        foreach (var first in pending.Values)
        {
            if (first.Number == 0)
                Begin(first);

            while (waiting.TryPeek(out var property))
            {
                if (property.Reference is { } reference)
                {
                    Follow(property, reference.Name);
                    continue;
                }

                var value = property.InCycle
                    ? CustomPropertyInvalidMarker
                    : ResolveKnownCustomProperties(property.Value, valueOf, isCustom: true);

                // It goes on waiting then. The value below may refer to one that waits for it.
                if (property.RollBack(value))
                    continue;

                End(property);
                if (value != CustomPropertyInvalidMarker)
                    DeclareCustomProperty(property.Name, value, resolved, parentResolved, registrations);
                else if (registrations.GetValueOrDefault(property.Name) is not { IsUniversal: false })
                    resolved[property.Name] = CustomPropertyInvalidMarker;
            }
        }

        void Begin(PendingCustomProperty property)
        {
            property.Number = ++begun;
            property.IsOpen = true;
            waiting.Push(property);
            open.Push(property);
        }

        void Follow(PendingCustomProperty property, string name)
        {
            if (pending.TryGetValue(name, out var other))
            {
                // The reference is followed again when that one is done.
                if (other.Number == 0)
                {
                    Begin(other);
                    return;
                }

                if (other.IsOpen)
                    property.Low = Math.Min(property.Low, other.Number);
            }

            property.GoOn(useFallback: !property.InCycle && valueOf(name) == CustomPropertyInvalidMarker);
        }

        void End(PendingCustomProperty property)
        {
            waiting.Pop();

            // It is in a cycle with one that was begun before it. The one that waits for it is so too then.
            if (property.Low < property.Number)
            {
                var next = waiting.Peek();
                next.Low = Math.Min(next.Low, property.Low);
                return;
            }

            // The cycle that it began is complete, or it is in none.
            while (open.TryPop(out var other))
            {
                other.IsOpen = false;
                if (other == property)
                    break;
            }
        }
    }

    // ---- attr() length substitution ---------------------------------------

    /// <summary>
    /// Substitutes <c>attr(&lt;name&gt; type(&lt;length&gt;) [, &lt;fallback&gt;])</c>
    /// references in a computed-value map with the element's attribute value (or the
    /// fallback), keeping only recognizable lengths. Exposed as the single canonical
    /// implementation so bridge/layout consumers no longer maintain a private copy.
    /// </summary>
    public static void ResolveLengthAttrFunctions(IDictionary<string, string> computed, DomElement element) =>
        ResolveLengthAttrFunctions(computed, element, read: null);

    // The attributes attr() has read for a result, wherever it was written: in a sheet, in an inline
    // style, or put together from a custom property. A write of one of them can change that result.
    private readonly ConcurrentDictionary<string, bool> _attributesReadByAttr = new(StringComparer.OrdinalIgnoreCase);

    private static void ResolveLengthAttrFunctions(IDictionary<string, string> computed, DomElement element,
        ConcurrentDictionary<string, bool>? read)
    {
        foreach (var (key, value) in SnapshotWhere(computed, static (_, value) =>
            UsesLengthAttr(value)))
        {
            computed[key] = ResolveLengthAttrFunctions(value, element, read);
        }
    }

    private static bool UsesLengthAttr(string value) =>
        value is not null && value.Contains("attr(", StringComparison.OrdinalIgnoreCase);

    private static string ResolveLengthAttrFunctions(string value, DomElement element, ConcurrentDictionary<string, bool>? read) =>
        LengthAttrFunctionPattern.Replace(
            value,
            match =>
            {
                var attrName = match.Groups["name"].Value;
                var fallback = match.Groups["fallback"].Success
                    ? match.Groups["fallback"].Value.Trim()
                    : string.Empty;
                read?.TryAdd(attrName, true); // Before the value is read, so that a write after that finds it.
                var attributeValue = Attr(element, attrName)?.Trim() ?? string.Empty;

                if (!string.IsNullOrEmpty(attributeValue) && IsRecognizedLengthValue(attributeValue))
                    return attributeValue;

                if (!string.IsNullOrEmpty(fallback) && IsRecognizedLengthValue(fallback))
                    return fallback;

                return string.Empty;
            });

    private static bool IsRecognizedLengthValue(string value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return false;

        var trimmed = value.Trim();
        return trimmed == "0" || !double.IsNaN(CssLengthParser.ParseToPixels(trimmed));
    }

    // ---- Form-control approximate sizing -----------------------------------

    private static void ApplyApproximateFormControlComputedSizes(Dictionary<string, string> computed, DomElement element)
    {
        string tag = TagLower(element);
        if (tag is not ("input" or "button" or "select" or "textarea" or "progress" or "meter"))
            return;

        string writingMode = computed.GetValueOrDefault("writing-mode") ?? "horizontal-tb";
        bool vertical = CssWritingMode.IsVertical(writingMode);

        double logicalInlineSize = 60;
        double logicalBlockSize = 20;

        switch (tag)
        {
            case "input":
                string type = Attr(element, "type")?.ToLowerInvariant() ?? "text";
                switch (type)
                {
                    case "hidden":
                        logicalInlineSize = 0;
                        logicalBlockSize = 0;
                        break;
                    case "checkbox":
                    case "radio":
                        logicalInlineSize = 13;
                        logicalBlockSize = 13;
                        break;
                    case "submit":
                    case "button":
                    case "reset":
                        logicalInlineSize = 72;
                        logicalBlockSize = 20;
                        ApplyButtonLikeMultilineSizing(ref logicalBlockSize, Attr(element, "value"));
                        break;
                    default:
                        logicalInlineSize = 173;
                        logicalBlockSize = 16;
                        break;
                }
                break;
            case "button":
                logicalInlineSize = 72;
                logicalBlockSize = 20;
                ApplyButtonLikeMultilineSizing(ref logicalBlockSize, GetElementRenderedText(element));
                break;
            case "select":
                logicalInlineSize = 60;
                logicalBlockSize = 19;
                ApplySelectListBoxSizing(ref logicalInlineSize, ref logicalBlockSize, element);
                break;
            case "textarea":
                logicalInlineSize = 170;
                logicalBlockSize = 40;
                break;
            case "progress":
            case "meter":
                logicalInlineSize = 120;
                logicalBlockSize = 16;
                break;
        }

        double physicalWidth = vertical ? logicalBlockSize : logicalInlineSize;
        double physicalHeight = vertical ? logicalInlineSize : logicalBlockSize;

        if (!HasExplicitSpecifiedSize(computed.GetValueOrDefault("width")) && physicalWidth > 0)
            computed["width"] = FormatPx(physicalWidth);
        if (!HasExplicitSpecifiedSize(computed.GetValueOrDefault("height")) && physicalHeight > 0)
            computed["height"] = FormatPx(physicalHeight);
    }

    /// <summary>
    /// Whether <see cref="ApplyApproximateFormControlComputedSizes"/> reads <paramref name="attribute"/> of
    /// <paramref name="element"/>. It also reads the text of a button.
    /// </summary>
    private static bool IsReadForFormControlSize(DomElement element, string attribute) => TagLower(element) switch
    {
        "input" => IsKeyword(attribute, "type") || IsKeyword(attribute, "value"),
        "select" => IsKeyword(attribute, "multiple") || IsKeyword(attribute, "size"),
        _ => false,
    };

    private static void ApplyButtonLikeMultilineSizing(ref double logicalBlockSize, string? rawText)
    {
        int lineCount = CountRenderedLines(rawText);
        if (lineCount <= 1)
            return;

        logicalBlockSize = 20 * lineCount;
    }

    private static void ApplySelectListBoxSizing(ref double logicalInlineSize, ref double logicalBlockSize, DomElement element)
    {
        int visibleRows = GetSelectVisibleRowCount(element);
        if (visibleRows <= 1)
            return;

        const double rowBlockSize = 16;
        const double chromeBlockSize = 4;
        logicalInlineSize = Math.Max(logicalInlineSize, 72);
        logicalBlockSize = (visibleRows * rowBlockSize) + chromeBlockSize;
    }

    private static int GetSelectVisibleRowCount(DomElement element)
    {
        bool isMultiple = element.HasAttribute("multiple");
        var rawSize = Attr(element, "size");
        if (rawSize != null &&
            int.TryParse(rawSize, NumberStyles.Integer, CultureInfo.InvariantCulture, out int parsedSize) &&
            parsedSize > 0)
        {
            return parsedSize;
        }

        return isMultiple ? 4 : 1;
    }

    private static int CountRenderedLines(string? rawText)
    {
        if (string.IsNullOrEmpty(rawText))
            return 1;

        return System.Net.WebUtility.HtmlDecode(rawText)
            .Replace("\r\n", "\n", StringComparison.Ordinal)
            .Replace('\r', '\n')
            .Split('\n')
            .Length;
    }

    private static string GetElementRenderedText(DomElement element)
    {
        var builder = new StringBuilder();
        AppendRenderedText(element, builder);
        return builder.ToString();
    }

    private static void AppendRenderedText(DomElement element, StringBuilder builder)
    {
        foreach (var child in element.ChildNodes)
        {
            if (child is DomText text)
            {
                if (!string.IsNullOrEmpty(text.Data))
                    builder.Append(text.Data);
                continue;
            }

            if (child is DomElement childElement)
            {
                if (childElement.LocalName.Equals("br", StringComparison.OrdinalIgnoreCase))
                {
                    builder.Append('\n');
                    continue;
                }

                AppendRenderedText(childElement, builder);
            }
        }
    }

    private static void ApplyLogicalSizeAliases(Dictionary<string, string> computed)
    {
        bool vertical = CssWritingMode.IsVertical(computed.GetValueOrDefault("writing-mode"));
        string width = computed.GetValueOrDefault("width") ?? "auto";
        string height = computed.GetValueOrDefault("height") ?? "auto";

        computed["width"] = width;
        computed["height"] = height;
        computed["block-size"] = vertical ? width : height;
        computed["inline-size"] = vertical ? height : width;
    }

    private static bool HasExplicitSpecifiedSize(string? value)
    {
        value = value?.Trim() ?? string.Empty;
        return value.Length > 0 && !string.Equals(value, "auto", StringComparison.OrdinalIgnoreCase);
    }

    private static string FormatPx(double value) =>
        $"{Math.Round(value).ToString(CultureInfo.InvariantCulture)}px";

    // ---- What browsers reset -------------------------------------------------

    /// <summary>
    /// The inherited properties that the style sheet of every browser sets on <paramref name="element"/>: how the borders
    /// of a table are drawn, and the markers of a list (HTML, Rendering). It does not take them from its parent, unless
    /// it is told to.
    /// </summary>
    /// <remarks>
    /// A host need not have that style sheet, and HtmlBridge has none. A table in a cell of another one would have the
    /// borders of that, and a list in a menu without markers would have none either. They have the initial value instead.
    /// </remarks>
    private static string[] ResetByBrowsers(DomElement element) => !CssSelectorMatcher.IsHtmlElement(element) ? [] : TagLower(element) switch
    {
        "table" => TableResets,
        "ul" or "ol" or "menu" or "dir" => ListResets,
        _ => [],
    };

    private static readonly string[] TableResets = ["border-collapse", "border-spacing"];
    private static readonly string[] ListResets = ["list-style-type"];

    /// <summary>
    /// Has <paramref name="computed"/> say for each of <paramref name="reset"/> whether it is inherited, before <c>all</c>
    /// is gone. A revert keyword goes back to the style sheet of the browser and is no reason to inherit.
    /// </summary>
    private static void ResolveResets(Dictionary<string, string> computed, string[] reset)
    {
        foreach (var property in reset)
        {
            var keyword = computed.GetValueOrDefault(property) ?? computed.GetValueOrDefault(All);
            if (IsKeyword(keyword, "inherit") || IsKeyword(keyword, "unset"))
                computed[property] = keyword!;
            else if (IsKeyword(keyword, "revert") || IsKeyword(keyword, "revert-layer"))
                computed.Remove(property);
        }
    }

    // ---- What browsers set ---------------------------------------------------

    /// <summary>
    /// What the style sheet of every browser gives <paramref name="element"/> instead of two of the initial values that are
    /// found on demand (HTML, Rendering): it keeps the text of a block apart from that around it, and names the root for a
    /// view transition. A declaration counts more, but for one that goes back to that style sheet.
    /// </summary>
    /// <remarks>
    /// A host need not have that style sheet, and HtmlBridge has none. It takes a root with the name <c>none</c> for one
    /// that the page leaves out of its view transitions.
    /// </remarks>
    /// <param name="computed">What the element declares. <c>all</c> has to be there still.</param>
    private static KeyValuePair<string, string>[] SetByBrowsers(DomElement element, Dictionary<string, string> computed)
    {
        if (!CssSelectorMatcher.IsHtmlElement(element))
            return [];

        KeyValuePair<string, string>[] bidi = UnicodeBidiOf(element) is { } value && IsLeftToBrowsers("unicode-bidi")
            ? value == "isolate" ? Isolated : [new("unicode-bidi", value)]
            : [];
        return CssSelectorMatcher.IsRoot(element) && IsLeftToBrowsers("view-transition-name")
            ? [.. bidi, new("view-transition-name", "root")]
            : bidi;

        bool IsLeftToBrowsers(string property)
        {
            var declared = computed.GetValueOrDefault(property) ?? (IsSetByAll(property) ? computed.GetValueOrDefault(All) : null);
            return declared is null || IsKeyword(declared, "revert") || IsKeyword(declared, "revert-layer");
        }
    }

    /// <summary>For the many blocks of a page.</summary>
    private static readonly KeyValuePair<string, string>[] Isolated = [new("unicode-bidi", "isolate")];

    private static string? UnicodeBidiOf(DomElement element)
    {
        var tag = TagLower(element);
        if (tag == "bdo")
            return "isolate-override";

        var direction = Attr(element, "dir")?.ToLowerInvariant();
        if (direction == "auto" && (tag is "pre" or "textarea" ||
            (tag == "input" && Attr(element, "type")?.ToLowerInvariant() is "email" or "search" or "tel" or "url")))
        {
            return "plaintext";
        }

        return direction is "auto" or "ltr" or "rtl" || IsolatedElements.Contains(tag) ? "isolate" : null;
    }

    private static readonly FrozenSet<string> IsolatedElements = FrozenSet.Create(
        "address", "article", "aside", "bdi", "blockquote", "caption", "center", "col", "colgroup", "dd", "dir", "div", "dl",
        "dt", "figcaption", "figure", "footer", "form", "h1", "h2", "h3", "h4", "h5", "h6", "header", "hgroup", "hr", "legend",
        "li", "listing", "main", "menu", "nav", "ol", "output", "p", "plaintext", "pre", "search", "section", "summary",
        "table", "tbody", "td", "tfoot", "th", "thead", "tr", "ul", "xmp");

    // ---- Property metadata -------------------------------------------------

    // Canonical initial-value and inherited-property tables live in the shared
    // CssComputedDefaults so the engine and bridge/layout consumers cannot drift.
    // These are the ones that can be in the map of a style. The rest are only found on demand.
    private static readonly Dictionary<string, string> CssInitialValues = CssComputedDefaults.InitialValues
        .Where(static entry => !CssComputedDefaults.OnDemand.ContainsKey(entry.Key))
        .ToDictionary(static entry => entry.Key, static entry => InitialKeyword(entry.Key, entry.Value), StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// The initial <paramref name="value"/> of <paramref name="property"/> as a style has it. A color that is that of the
    /// text, as of a border, is the keyword for it, as an element inherits that and no color. The shared table has what it
    /// comes to for a text with its initial color. Two colors of SVG are black whatever that is.
    /// </summary>
    private static string InitialKeyword(string property, string value) =>
        value == "rgb(0, 0, 0)" && property.EndsWith("-color", StringComparison.Ordinal) &&
        property is not ("flood-color" or "stop-color")
            ? "currentcolor"
            : value;

    private static readonly IReadOnlySet<string> CssInheritedProperties = CssComputedDefaults.InheritedProperties;

    /// <summary>
    /// The inherited properties that every computed style has. The renderer also gets what <c>unset</c> comes to for
    /// one of them.
    /// </summary>
    private static readonly string[] CommonInheritedProperties =
    [
        "color", "cursor", "font-family", "font-size", "font-style", "font-variant", "font-weight", "letter-spacing",
        "line-height", "text-align", "text-align-last", "text-indent", "text-shadow", "text-transform", "visibility",
        "white-space", "word-spacing", "writing-mode",
    ];

    /// <summary>
    /// The initial values of the other inherited properties. A computed style has one of them only if the element or an
    /// ancestor declares it, and reads as the initial value otherwise. The renderer inherits it by itself.
    /// </summary>
    private static readonly FrozenDictionary<string, string> RareInitialValues = CssInheritedProperties
        .Except(CommonInheritedProperties)
        .ToFrozenDictionary(static property => property, static property => CssInitialValues[property], StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// The initial values that a computed style only finds when it is asked for them. Besides the
    /// <see cref="RareInitialValues"/> and the <see cref="CssComputedDefaults.OnDemand"/> ones these are those of the radii
    /// and of the overscroll behavior, which few elements declare either.
    /// </summary>
    /// <remarks>
    /// Next to a shorthand that is not taken apart, an inherited property has its initial value here all the same: mostly
    /// the shorthand has reset it. The two names of <c>window-drag</c> are the exception.
    /// </remarks>
    private static readonly FrozenDictionary<string, CssInitialValue> InitialValuesOnDemand = CssInitialValues
        .Where(static entry => RareInitialValues.ContainsKey(entry.Key) || IsRadiusProperty(entry.Key) ||
            entry.Key.StartsWith("overscroll-behavior", StringComparison.Ordinal))
        .Select(static entry => KeyValuePair.Create(entry.Key,
            new CssInitialValue(entry.Value, entry.Key is "app-region" or "window-drag" ? ShorthandsOf(entry.Key) : [])))
        .Concat(CssComputedDefaults.OnDemand.Select(static entry => KeyValuePair.Create(entry.Key,
            new CssInitialValue(InitialKeyword(entry.Key, entry.Value), ShorthandsOf(entry.Key)))))
        .ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// The same for an SVG element, without those that an attribute can set there, as in <c>&lt;circle r="5"&gt;</c>. The
    /// engine does not read it, and cannot say that the element has the initial value.
    /// </summary>
    private static readonly FrozenDictionary<string, CssInitialValue> InitialValuesOnDemandInSvg = InitialValuesOnDemand
        .Where(static entry => entry.Key is not ("alignment-baseline" or "baseline-shift" or "buffered-rendering" or "clip"
            or "clip-path" or "cx" or "cy" or "d" or "flood-color" or "flood-opacity" or "lighting-color" or "mask-type" or "r"
            or "rx" or "ry" or "stop-color" or "stop-opacity" or "text-overflow" or "unicode-bidi" or "vector-effect" or "x"
            or "y"))
        .ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);

    /// <summary>The initial values that every computed style has, unless it has others.</summary>
    private static readonly KeyValuePair<string, string>[] CommonInitialValues =
        [.. CssInitialValues.Where(static entry => !InitialValuesOnDemand.ContainsKey(entry.Key))];

    [GeneratedRegex(@"attr\(\s*(?<name>[A-Za-z_][A-Za-z0-9_-]*)\s+type\(\s*<length>\s*\)\s*(?:,\s*(?<fallback>[^)]+?))?\s*\)", RegexOptions.IgnoreCase | RegexOptions.Compiled)]
    private static partial Regex LengthAttrRegex();
}
