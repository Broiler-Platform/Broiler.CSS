using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;

namespace Broiler.CSS.Dom;

// The `all` shorthand, which sets the properties of an element to a CSS-wide keyword (CSS Cascade 5 §3.2). It cannot
// be taken apart like the other shorthands: the engine takes any property that a sheet declares, and has no list of
// them all. So it competes with the other declarations of an element for what they set, and a style that is made of
// them gets what it says about the rest.
internal static class CssAllShorthand
{
    internal const string All = "all";

    /// <summary>
    /// Whether <c>all</c> sets <paramref name="property"/>: any but the custom ones, <c>direction</c> and
    /// <c>unicode-bidi</c>. Chromium leaves out <c>-webkit-user-modify</c> too, by which an element with a
    /// <c>contenteditable</c> attribute can be edited.
    /// </summary>
    internal static bool IsSetByAll(string property) =>
        !CssKeywords.IsCustomProperty(property) && !CssKeywords.IsKeyword(property, "direction") && !CssKeywords.IsKeyword(property, "unicode-bidi") &&
        !property.EndsWith("user-modify", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Lets what <paramref name="winners"/> has for <c>all</c> compete for each other property in it that <c>all</c> sets.
    /// Every criterion of the cascade decides between the two then, and a revert keyword goes back to what is below for
    /// that property.
    /// </summary>
    /// <remarks>
    /// Not inlined, as a container query runs the cascade recursively, up the tree, and this would take room on
    /// the stack at every level.
    /// </remarks>
    [MethodImpl(MethodImplOptions.NoInlining)]
    internal static void SpreadAll(CascadeWinners winners)
    {
        if (!winners.TryGetValue(All, out var all))
            return;

        foreach (var property in winners.Keys.ToArray())
        {
            if (!IsSetByAll(property) || winners[property] == all)
                continue;

            for (var slot = all; slot is not null; slot = slot.NextTier)
            {
                CssDeclarationCascade.AddSlot(winners, property, slot.Value, null,
                    slot.Rank, slot.LayerIndex, slot.Specificity, slot.Proximity, slot.Order, All);
            }
        }
    }

    /// <summary>
    /// Replaces <c>all</c> in <paramref name="computed"/> by what it says about the properties that are not there. With
    /// <c>unset</c> that is nothing, and so it is with a revert keyword that has found nothing below: they are inherited
    /// or have their initial values without a declaration, too.
    /// </summary>
    /// <param name="parentProps">The style that the element inherits from.</param>
    internal static void ExpandAll(
        Dictionary<string, string> computed,
        string? pseudoElement,
        Lazy<IReadOnlyDictionary<string, string>?> parentProps)
    {
        if (!computed.Remove(All, out var keyword))
            return;

        if (CssKeywords.IsKeyword(keyword, "initial"))
        {
            // These are inherited otherwise, by the renderer as well. What a shorthand says about one counts, unless
            // `all` has set that too.
            foreach (var property in CssPropertyDefaults.CssInheritedProperties)
            {
                if (IsSetByAll(property) && Array.TrueForAll(CssInheritance.ShorthandsOf(property),
                    shorthand => CssKeywords.IsKeyword(computed.GetValueOrDefault(shorthand, "initial"), "initial")))
                {
                    Add(property);
                }
            }
        }
        else if (CssKeywords.IsKeyword(keyword, "inherit") && parentProps.Value is { } parent)
        {
            // What is inherited anyway is left out, and what the parent only has because it is initial.
            foreach (var (property, value) in parent)
            {
                if (IsSetByAll(property) && !CssPropertyDefaults.IsInheritedCssProperty(property) && !CssFlow.IsLogical(property) &&
                    CssPropertyDefaults.CssInitialValues.GetValueOrDefault(property) != value)
                {
                    Add(property);
                }
            }
        }

        void Add(string property)
        {
            if (CssRuleTargets.IsPropertyAllowedForPseudoElement(pseudoElement, property))
                computed.TryAdd(property, keyword);
        }
    }
}
