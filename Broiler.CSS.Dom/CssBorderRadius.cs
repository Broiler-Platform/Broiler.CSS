using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;

namespace Broiler.CSS.Dom;

// The radii of the corners of a box. border-radius is the shorthand for all four, and the only one that the cascade
// leaves whole where it can: on an element that declares no corner by itself. Nearly all that have a radius are like
// that, the renderer takes it apart itself, and HtmlBridge writes every property it finds into the inline styles of a
// zoomed page.
internal static class CssBorderRadius
{
    /// <summary>The corners, clockwise from the top left as <c>border-radius</c> has them.</summary>
    internal static readonly string[] Corners =
        ["border-top-left-radius", "border-top-right-radius", "border-bottom-right-radius", "border-bottom-left-radius"];

    /// <summary>Whether <paramref name="property"/> is <c>border-radius</c> or one of the eight names of a corner.</summary>
    internal static bool IsRadiusProperty(string property) =>
        property.EndsWith("-radius", StringComparison.OrdinalIgnoreCase) &&
        property.StartsWith("border-", StringComparison.OrdinalIgnoreCase);

    private static bool IsCorner(string property) => IsRadiusProperty(property) && !CssKeywords.IsKeyword(property, "border-radius");

    /// <summary>
    /// Files the corners of every <c>border-radius</c> in <paramref name="winners"/>, if one of them is declared by
    /// itself, too, by either name, or <c>all</c>, which is for each of them. They compete then.
    /// </summary>
    /// <remarks>Not inlined for the reason in <see cref="CssAllShorthand.SpreadAll"/>.</remarks>
    [MethodImpl(MethodImplOptions.NoInlining)]
    internal static void FileRadius(CascadeWinners winners)
    {
        if (!winners.TryGetValue("border-radius", out var slot) ||
            !(winners.ContainsKey(CssAllShorthand.All) || winners.Keys.Any(IsCorner)))
        {
            return;
        }

        for (; slot is not null; slot = slot.NextTier)
        {
            foreach (var (name, value, shorthand) in CssDeclarationValues.ShorthandLonghands("border-radius", slot.Value))
            {
                // While it is pending, it is one of its own longhands.
                if (name != "border-radius")
                    CssDeclarationCascade.AddSlot(winners, name, value, shorthand, slot.Rank, slot.LayerIndex, slot.Specificity, slot.Proximity, slot.Order);
            }
        }
    }

    internal static bool HasCorner(IReadOnlyDictionary<string, string> values) => Array.Exists(Corners, values.ContainsKey);

    /// <summary>
    /// Gives <paramref name="computed"/>, a style whose cascade has the <paramref name="declared"/> values, both
    /// <c>border-radius</c> and the corners if it has one of them. A script can ask for either, and a child can inherit
    /// either.
    /// </summary>
    internal static void CompleteRadius(
        Dictionary<string, string> computed, IReadOnlyDictionary<string, string> declared)
    {
        if (HasCorner(declared))
        {
            // One that is not declared is not in there yet.
            foreach (var corner in Corners)
                computed.TryAdd(corner, "0px");
            computed["border-radius"] = JoinRadius(Array.ConvertAll(Corners, corner => computed[corner]));
        }
        else if (computed.TryGetValue("border-radius", out var radius))
        {
            foreach (var (corner, value, _) in CssDeclarationValues.ShorthandLonghands("border-radius", radius))
                computed.TryAdd(corner, value);
        }
    }

    /// <summary>
    /// The horizontal radii in <paramref name="value"/>, and the vertical ones behind a slash. Without one they are the
    /// same.
    /// </summary>
    private static (string[] Horizontal, string[] Vertical) SplitRadii(string value)
    {
        var parts = CssShorthands.SplitCssValues(value, slash: true);
        var slash = Array.IndexOf(parts, "/");
        return slash < 0 ? (parts, parts) : (parts[..slash], parts[(slash + 1)..]);
    }

    /// <summary>
    /// Adds the corners of <paramref name="value"/>, that of a <c>border-radius</c>, to <paramref name="map"/>. A corner
    /// has a horizontal radius and a vertical one, or one if they are the same.
    /// </summary>
    internal static void SplitRadius(IDictionary<string, string> map, string value)
    {
        var (horizontal, vertical) = SplitRadii(value);
        if (horizontal.Length is 0 or > 4 || vertical.Length is 0 or > 4)
            return;

        // A short list is filled up as that of a margin is. So a keyword is for all four.
        var (x, y) = (CssBoxShorthand.SelectTrbl(horizontal), CssBoxShorthand.SelectTrbl(vertical));
        (string X, string Y)[] radii = [(x.Top, y.Top), (x.Right, y.Right), (x.Bottom, y.Bottom), (x.Left, y.Left)];
        for (var index = 0; index < Corners.Length; index++)
            map.TryAdd(Corners[index], radii[index].X == radii[index].Y ? radii[index].X : $"{radii[index].X} {radii[index].Y}");
    }

    /// <summary>The <c>border-radius</c> with these <paramref name="corners"/>, as short as it can be.</summary>
    internal static string JoinRadius(string[] corners)
    {
        // An attr() without its attribute leaves nothing.
        var radii = Array.ConvertAll(corners, static corner => CssShorthands.SplitCssValues(corner) is { Length: > 0 } radii ? radii : ["0px"]);
        var horizontal = Join(Array.ConvertAll(radii, static radius => radius[0]));
        var vertical = Join(Array.ConvertAll(radii, static radius => radius[^1]));
        return horizontal == vertical ? horizontal : $"{horizontal} / {vertical}";

        static string Join(string[] four) => string.Join(' ',
            four[3] != four[1] ? four : four[2] != four[0] ? four[..3] : four[1] != four[0] ? four[..2] : four[..1]);
    }
}
