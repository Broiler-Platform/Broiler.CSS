using System;
using System.Collections.Generic;

namespace Broiler.CSS.Dom;

/// <summary>The names of flow-relative properties in a style.</summary>
internal static class CssLogicalNames
{
    internal static void ApplyLogicalSizeAliases(Dictionary<string, string> computed)
    {
        bool vertical = CssWritingMode.IsVertical(computed.GetValueOrDefault("writing-mode"));
        string width = computed.GetValueOrDefault("width") ?? "auto";
        string height = computed.GetValueOrDefault("height") ?? "auto";

        computed["width"] = width;
        computed["height"] = height;
        computed["block-size"] = vertical ? width : height;
        computed["inline-size"] = vertical ? height : width;
    }

    /// <summary>
    /// Gives <paramref name="values"/> the flow-relative names that are declared back, each with the value of the
    /// property it stands for: whichever of the two names has won, the value is that of both.
    /// </summary>
    internal static void AddLogicalNames(Dictionary<string, string> values, IReadOnlyList<LogicalName>? logical)
    {
        if (logical is null)
            return;

        foreach (var (name, physical, _) in logical)
        {
            if (values.TryGetValue(physical, out var value))
                values[name] = value;
        }
    }

    /// <summary>
    /// Makes the names in <paramref name="computed"/>, the style that comes from <paramref name="cascade"/>, those
    /// that the renderer can do with. It gets the physical ones, by which it also has the size that an attribute gives
    /// an image. Vertical text it lays out as horizontal text and then turns, and there it takes a <c>width</c> without
    /// a <c>height</c> for both. So a size that is declared by its flow-relative name alone keeps that in it.
    /// </summary>
    internal static void NameForRenderer(Dictionary<string, string> computed, CascadedDeclarations cascade)
    {
        // It takes this one apart itself, and puts it over the corners if it comes later in the map. So the two have to
        // agree. It cannot go without it, as that is all it reads of a ::backdrop.
        if (computed.ContainsKey("border-radius") && CssBorderRadius.HasCorner(cascade.Values))
            computed["border-radius"] = CssBorderRadius.JoinRadius(Array.ConvertAll(CssBorderRadius.Corners, corner => computed.GetValueOrDefault(corner, "0px")));

        if (cascade.Logical is not { } logical)
            return;

        // It takes these two apart itself, and would put them over what has won for each side.
        computed.Remove("border-block");
        computed.Remove("border-inline");

        foreach (var (name, physical, isForRenderer) in logical)
        {
            if (isForRenderer && computed.Remove(physical, out var value))
                computed[name] = value;
        }
    }
}
