using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Threading;
using Broiler.Dom;

namespace Broiler.CSS.Dom;

// Flow-relative properties, such as margin-inline-start. Which side of an element that is, is up to its writing
// mode and its direction, so the cascade finds out and goes on with the physical names (CssFlow).
public sealed partial class CssStyleEngine
{
    /// <summary>
    /// Files what is declared for flow-relative properties in <paramref name="winners"/>, the cascade of an
    /// element or of its pseudo-element, under the physical ones they stand for there. The two are one property
    /// with two names, so every criterion of the cascade decides between their declarations, as in Chromium.
    /// Null if there is nothing to file.
    /// </summary>
    /// <remarks>
    /// Not inlined, as a container query runs the cascade recursively, up the tree, and this would take room on
    /// the stack at every level.
    /// </remarks>
    /// <param name="inline">The element's inline style, if it has any and it is in the cascade.</param>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private List<LogicalName>? FileLogicalDeclarations(
        DomElement element, string? pseudoElement, string? inline, CascadeWinners winners)
    {
        List<string>? names = null;
        foreach (var name in winners.Keys)
        {
            if (CssFlow.Initial.PhysicalNameOf(name) is not null)
                (names ??= []).Add(name);
        }

        if (names is null)
            return null;

        CssFlow flow;
        if (pseudoElement is null && inline is null && InlineStyleOf(element) is { } leftOut &&
            (MayDeclareFlow(leftOut) || leftOut.Contains(CssAllShorthand.All, StringComparison.OrdinalIgnoreCase)))
        {
            // The inline style is left out of the cascade, but it counts for where the sides are.
            flow = FlowOf(element);
        }
        else
        {
            var declared = winners.ContainsKey("writing-mode") || winners.ContainsKey("direction") || winners.ContainsKey(CssAllShorthand.All)
                ? CssDeclarationCascade.DeclarationsOf(winners, null)
                : null;
            flow = DeclaredFlow(element, pseudoElement, declared, FlowOf(InheritanceParent(element, pseudoElement)));
        }

        var logical = new List<LogicalName>(names.Count);
        foreach (var name in names)
        {
            winners.Remove(name, out var slot);
            var physical = flow.PhysicalNameOf(name)!;
            var isAlone = winners.TryAdd(physical, slot!);
            logical.Add(new LogicalName(name, physical, IsForRenderer:
                isAlone && flow.IsVertical && name.EndsWith("-size", StringComparison.OrdinalIgnoreCase)));
            for (; !isAlone && slot is not null; slot = slot.NextTier)
            {
                CssDeclarationCascade.AddSlot(winners, physical, slot.Value, slot.Shorthand,
                    slot.Rank, slot.LayerIndex, slot.Specificity, slot.Proximity, slot.Order, slot.Name);
            }
        }

        return logical;
    }

    // ---- The flow of an element ---------------------------------------------

    /// <summary>
    /// The flow of <paramref name="element"/>, which its children and its pseudo-elements inherit, or the
    /// initial one for null.
    /// </summary>
    /// <remarks>
    /// It is found in the cascades of the element and its ancestors, and not in <c>GetComputedStyle</c>, for the
    /// reason <see cref="CssContainerQueries.ResolveStyleQueryProperty"/> gives. Any of them can declare one, if only in an inline
    /// style that the host alone knows, so all of them have to be asked, but each only once. They are walked up
    /// to the nearest one already known and resolved downwards from there, as in
    /// <see cref="GetResolvedCustomProperties(DomElement, Dictionary{string, CssCustomProperties.CustomPropertyRegistration})"/>.
    /// </remarks>
    internal CssFlow FlowOf(DomElement? element)
    {
        var mode = RenderMode.Current;
        var memos = _cache.StyleMemosFor(mode);
        var flow = CssFlow.Initial;
        List<DomElement>? chain = null;
        int generation;
        bool inSheets;
        lock (_cache.Sync)
        {
            generation = _cache.Generation;
            inSheets = GetOrBuildRuleIndex(mode).DeclaresFlow;
            for (var current = element; current is not null; current = ParentOf(current))
            {
                if (memos.Flows.TryGetValue((current, mode.CacheMode), out var found))
                {
                    flow = found;
                    break;
                }

                (chain ??= []).Add(current);
            }
        }

        if (chain is null)
            return flow;

        Interlocked.Add(ref _flowResolutionCount, chain.Count);
        for (var index = chain.Count - 1; index >= 0; index--)
        {
            var current = chain[index];

            // Where no rule declares a writing mode or a direction, only an inline style can. The cascade of an
            // ancestor may not be known yet, and to compute it for all of them, only to find none, took a single
            // GetCascadedDeclaredValues 28 times as long, 40 elements deep. Inside of vertical text it is needed all
            // the same: an `all` in a rule can end that.
            var declared = inSheets || flow.IsVertical || MayDeclareFlow(InlineStyleOf(current))
                ? GetCascadedDeclarationMap(current, null, includeInlineStyle: true)
                : null;
            flow = DeclaredFlow(current, null, declared, flow);
            _cache.StoreIfCurrent(memos, memos.Flows, (current, mode.CacheMode), flow, generation);
        }

        return flow;
    }

    /// <summary>How many elements have been asked for their flow: a test's measure of the memo.</summary>
    internal int FlowResolutionCount => _flowResolutionCount;

    private int _flowResolutionCount;

    private static bool MayDeclareFlow(string? inline) =>
        inline is not null && (inline.Contains("writing-mode", StringComparison.OrdinalIgnoreCase) ||
            inline.Contains("direction", StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// The flow of an element, or of its pseudo-element, whose cascade is <paramref name="declared"/>, or null
    /// if that has nothing to say about it, and which would have the <paramref name="inherited"/> one without it.
    /// The <c>dir</c> attribute counts where the cascade has no direction. The renderer has a user-agent sheet
    /// that says so, and HtmlBridge, which answers scripts, has none.
    /// </summary>
    private CssFlow DeclaredFlow(
        DomElement element, string? pseudoElement, CascadedDeclarations? declared, CssFlow inherited)
    {
        var writingMode = ValueOf("writing-mode");
        var direction = ValueOf("direction");
        if (pseudoElement is null && (direction is null || CssKeywords.IsKeyword(direction, "revert-layer")))
            direction = CssMarkup.DirectionAttributeOf(element) ?? direction;

        return writingMode is null && direction is null ? inherited : inherited.With(writingMode, direction);

        string? ValueOf(string property)
        {
            var name = declared?.NameFor(property) ?? property;
            var value = declared?.Values.GetValueOrDefault(name);
            if (CssSubstitution.ContainsSubstitutionFunction(value))
            {
                // Its own custom properties are resolved from this cascade, which may not be the memoized one yet.
                var registrations = CollectCustomPropertyRegistrations();
                var parentResolved = InheritanceParent(element, pseudoElement) is { } parent
                    ? GetResolvedCustomProperties(parent, registrations)
                    : CssPropertyMaps.EmptyReadOnlyMap;
                var customProperties = CssCustomProperties.ResolveCustomProperties(declared!, parentResolved, registrations);
                value = declared!.Slots?.GetValueOrDefault(name) is { } slot
                    ? CssDeclarationValues.ResolveSlot(slot, customProperties)
                    : CssDeclarationValues.ResolveLonghand(name, value!, customProperties);
            }

            return !CssKeywords.IsKeyword(value, "initial") ? value : property == "direction" ? "ltr" : "horizontal-tb";
        }
    }
}
