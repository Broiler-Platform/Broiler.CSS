using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Broiler.Dom;

namespace Broiler.CSS.Dom;

// Which custom properties the sheets register, and those of an element, found up the tree. What they come to is
// worked out in CssCustomProperties.
public sealed partial class CssStyleEngine
{
    // ---- @property registrations ------------------------------------------

    internal Dictionary<string, CssCustomProperties.CustomPropertyRegistration> CollectCustomPropertyRegistrations()
    {
        // Which properties are registered does not depend on whether :visited matches.
        var mode = RenderMode.Current with { VisitedLinks = false };

        // Collected under the lock, like the rule index: _sheets is mutated from other threads, and nothing
        // here calls back into the host.
        lock (_cache.Sync)
        {
            var memos = _cache.StyleMemosFor(mode);
            if (memos.RegistrationsGeneration != _sheetGeneration)
            {
                memos.Registrations.Clear();
                memos.RegistrationsGeneration = _sheetGeneration;
            }

            if (memos.Registrations.TryGetValue(mode.QuirksMode, out var current))
                return current;

            var ruleIndex = GetOrBuildRuleIndex(mode);
            var rules = new List<CssCustomProperties.PropertyRule>();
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
            var registrations = new Dictionary<string, CssCustomProperties.CustomPropertyRegistration>(StringComparer.OrdinalIgnoreCase);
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
        List<CssCustomProperties.PropertyRule> found)
    {
        foreach (var rule in rules)
        {
            if (rule is not CssAtRule atRule)
                continue;

            if (atRule.Name.Equals("property", StringComparison.OrdinalIgnoreCase) &&
                atRule.Declarations is { } declarations && !CssConditionalGroups.IsInInvalidRule(atRule))
            {
                var name = atRule.Prelude.Trim();
                if (name.StartsWith("--", StringComparison.Ordinal) && CssCustomProperties.ReadRegistration(declarations) is { } registration)
                    found.Add(new CssCustomProperties.PropertyRule(name, registration, origin, layerIndex));
            }

            if (atRule.Rules.Count == 0 || !CssConditionalGroups.GroupMayApply(atRule, inScope, MediaApplies, CssConditionalGroups.SupportsApplies))
                continue;

            // A layer without an index applies to nothing, here as for the style rules in it.
            var innerLayerIndex = atRule.Name.Equals("layer", StringComparison.OrdinalIgnoreCase)
                ? layerOrder.GetLayerIndex(atRule)
                : layerIndex;
            if (innerLayerIndex >= 0)
                CollectPropertyRules(atRule.Rules, origin, layerOrder, innerLayerIndex, inScope || atRule.Name.Equals("scope", StringComparison.OrdinalIgnoreCase), found);
        }
    }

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
        return CssCustomProperties.ResolveCustomProperties(declared, resolved, registrations);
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
    internal IReadOnlyDictionary<string, string> GetResolvedCustomProperties(DomElement element,
        Dictionary<string, CssCustomProperties.CustomPropertyRegistration> registrations)
    {
        var renderMode = RenderMode.Current;
        var memos = _cache.StyleMemosFor(renderMode);
        var mode = renderMode.CacheMode;
        if (memos.CustomProperties.TryGetValue((element, mode), out var cached))
            return cached;

        // Captured before any ancestor's map is read, so that a map derived from one an invalidation
        // made stale is returned but never stored.
        var generation = _cache.CaptureCacheGeneration();

        var parent = ParentOf(element);
        if (parent is null)
            return ResolveAndStore(element, CssPropertyMaps.EmptyReadOnlyMap);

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

        var resolved = inherited ?? CssPropertyMaps.EmptyReadOnlyMap;
        for (var index = chain.Count - 1; index >= 0; index--)
            resolved = ResolveAndStore(chain[index], resolved);

        return resolved;

        IReadOnlyDictionary<string, string> ResolveAndStore(DomElement current, IReadOnlyDictionary<string, string> inherited)
        {
            Interlocked.Increment(ref _customPropertyResolutionCount);
            var declared = GetCascadedDeclarationMap(current, pseudoElement: null, includeInlineStyle: true);
            var result = CssCustomProperties.ResolveCustomProperties(declared, inherited, registrations);
            _cache.StoreIfCurrent(memos, memos.CustomProperties, (current, mode), result, generation);
            return result;
        }
    }

    /// <summary>How many elements' custom properties have been resolved: a test's measure of the memo.</summary>
    internal int CustomPropertyResolutionCount => _customPropertyResolutionCount;

    private int _customPropertyResolutionCount;

    /// <inheritdoc cref="CssStyleCache.DistinctCustomPropertyMapCount"/>
    internal int DistinctCustomPropertyMapCount => _cache.DistinctCustomPropertyMapCount;

    /// <inheritdoc cref="CssStyleCache.MemoizedComputedStyleCount"/>
    internal int MemoizedComputedStyleCount => _cache.MemoizedComputedStyleCount;

    // ---- attr() length substitution ---------------------------------------

    /// <summary>
    /// Substitutes <c>attr(&lt;name&gt; type(&lt;length&gt;) [, &lt;fallback&gt;])</c>
    /// references in a computed-value map with the element's attribute value (or the
    /// fallback), keeping only recognizable lengths. Exposed as the single canonical
    /// implementation so bridge/layout consumers no longer maintain a private copy.
    /// </summary>
    public static void ResolveLengthAttrFunctions(IDictionary<string, string> computed, DomElement element) =>
        CssLengthAttributes.ResolveLengthAttrFunctions(computed, element, read: null);

    // The attributes attr() has read for a result, wherever it was written: in a sheet, in an inline
    // style, or put together from a custom property. A write of one of them can change that result.
    private readonly ConcurrentDictionary<string, bool> _attributesReadByAttr = new(StringComparer.OrdinalIgnoreCase);
}
