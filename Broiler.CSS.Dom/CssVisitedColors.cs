using System;
using System.Collections.Generic;

namespace Broiler.CSS.Dom;

/// <summary>Gives a visited link the colors of its visited style, and nothing else of that.</summary>
internal static class CssVisitedColors
{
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
    internal static void TakeVisitedColors(Dictionary<string, string> unvisited, Dictionary<string, string> visited)
    {
        // One of the two can have a text-decoration as it is written, with the color in it, and the other its longhands.
        if (unvisited.ContainsKey(CssWholeShorthands.TextDecoration) != visited.ContainsKey(CssWholeShorthands.TextDecoration))
        {
            CssWholeShorthands.TakeApart(unvisited, CssWholeShorthands.TextDecoration);
            CssWholeShorthands.TakeApart(visited, CssWholeShorthands.TextDecoration);
        }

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
}
