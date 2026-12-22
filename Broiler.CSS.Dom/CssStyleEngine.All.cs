using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;

namespace Broiler.CSS.Dom;

// The `all` shorthand, which sets the properties of an element to a CSS-wide keyword (CSS Cascade 5 §3.2). It cannot
// be taken apart like the other shorthands: the engine takes any property that a sheet declares, and has no list of
// them all. So it competes with the other declarations of an element for what they set, and a style that is made of
// them gets what it says about the rest.
public sealed partial class CssStyleEngine
{
    private const string All = "all";

    /// <summary>
    /// Whether <c>all</c> sets <paramref name="property"/>: any but the custom ones, <c>direction</c> and
    /// <c>unicode-bidi</c>. Chromium leaves out <c>-webkit-user-modify</c> too, by which an element with a
    /// <c>contenteditable</c> attribute can be edited.
    /// </summary>
    private static bool IsSetByAll(string property) =>
        !IsCustomProperty(property) && !IsKeyword(property, "direction") && !IsKeyword(property, "unicode-bidi") &&
        !property.EndsWith("user-modify", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// The inherited properties of lists, tables, line breaking and the like that the engine leaves to the renderer: they
    /// are not in <see cref="CssInheritedProperties"/>. The renderer inherits what it is not told about, so it needs the
    /// initial value where that counts.
    /// </summary>
    private static readonly Dictionary<string, string> InheritedByRenderer = new(StringComparer.OrdinalIgnoreCase)
    {
        ["border-collapse"] = "separate",
        ["border-spacing"] = "0px",
        ["caption-side"] = "top",
        ["empty-cells"] = "show",
        ["hyphens"] = "manual",
        ["line-break"] = "auto",
        ["list-style-image"] = "none",
        ["list-style-position"] = "outside",
        ["list-style-type"] = "disc",
        ["orphans"] = "2",
        ["overflow-wrap"] = "normal",
        ["pointer-events"] = "auto",
        ["quotes"] = "auto",
        ["tab-size"] = "8",
        ["text-orientation"] = "mixed",
        ["widows"] = "2",
        ["word-break"] = "normal",
    };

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
    private static void SpreadAll(Dictionary<string, CascadeSlot> winners)
    {
        if (!winners.TryGetValue(All, out var all))
            return;

        foreach (var property in winners.Keys.ToArray())
        {
            if (!IsSetByAll(property) || winners[property] == all)
                continue;

            for (var slot = all; slot is not null; slot = slot.NextTier)
            {
                AddSlot(winners, property, slot.Value, null,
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
    /// <param name="forRenderer">Whether the style is for the renderer, which inherits more than the engine does.</param>
    private static void ExpandAll(
        Dictionary<string, string> computed,
        string? pseudoElement,
        Lazy<IReadOnlyDictionary<string, string>?> parentProps,
        bool forRenderer)
    {
        if (!computed.Remove(All, out var keyword))
            return;

        if (IsKeyword(keyword, "initial"))
        {
            foreach (var property in CssInheritedProperties)
                Add(property);
            if (!forRenderer)
                return;

            foreach (var property in InheritedByRenderer.Keys)
            {
                // The renderer takes these two names apart. What they say counts, unless `all` has set them too.
                var otherName = property switch
                {
                    "list-style-image" or "list-style-position" or "list-style-type" => "list-style",
                    "overflow-wrap" => "word-wrap",
                    _ => property,
                };
                if (IsKeyword(computed.GetValueOrDefault(otherName, "initial"), "initial"))
                    Add(property);
            }
        }
        else if (IsKeyword(keyword, "inherit") && parentProps.Value is { } parent)
        {
            // What is inherited anyway is left out, and what the parent only has because it is initial.
            foreach (var (property, value) in parent)
            {
                if (IsSetByAll(property) && !IsInheritedCssProperty(property) && !CssFlow.IsLogical(property) &&
                    CssInitialValues.GetValueOrDefault(property) != value)
                {
                    Add(property);
                }
            }
        }

        void Add(string property)
        {
            if (IsPropertyAllowedForPseudoElement(pseudoElement, property))
                computed.TryAdd(property, keyword);
        }
    }
}
