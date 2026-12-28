using System.Collections.Generic;
using Broiler.Dom;

namespace Broiler.CSS.Dom;

// The color scheme of an element (CSS Color Adjust 1 §2) and the colors that go by it: light-dark(), which has a color
// for a light one and one for a dark one, or two images (CSS Color 5), the system colors, and the one that a text has if
// nobody says another. Who reads a color does not know which element it is for, so a style has what counts there.
public sealed partial class CssStyleEngine
{
    /// <summary>
    /// Gives the colors in <paramref name="style"/>, which has what the element, or its pseudo-element, declares, the
    /// values that they have in its color scheme. Its custom properties are not in there, and stay as they are: one of
    /// them goes by the scheme of the element that uses it.
    /// </summary>
    /// <param name="hasInitials">
    /// Whether the style has initial values too, which here means the color of the text at the root.
    /// </param>
    private void ResolveColorScheme(
        Dictionary<string, string> style, DomElement element, string? pseudoElement, bool hasInitials)
    {
        var parent = InheritanceParent(element, pseudoElement);
        var isDark = CssLightDark.IsDark(style.GetValueOrDefault("color-scheme") ?? style.GetValueOrDefault(CssAllShorthand.All)) ?? IsDark(parent);
        foreach (var (property, value) in CssPropertyMaps.SnapshotWhere(style, static (_, value) => CssLightDark.FindLightDark(value, 0) is not null))
            style[property] = CssLightDark.ResolveLightDark(value, isDark);

        // For the color itself, the keyword stands for the inherited one.
        if (style.TryGetValue("color", out var color) && CssKeywords.IsKeyword(color, "currentcolor"))
            style["color"] = "inherit";

        // Who reads a style knows what the system colors are in a light scheme, and that a text is black there.
        if (!isDark)
            return;

        foreach (var (property, value) in CssPropertyMaps.SnapshotWhere(style, static (property, value) =>
            CssSystemColors.MayBeIn(value) && CssLightDark.TakesColors(property)))
        {
            style[property] = CssLightDark.ColorNames().Replace(value, static name => CssLightDark.DarkColor(name.Value) ?? name.Value);
        }

        color = style.GetValueOrDefault("color") ?? style.GetValueOrDefault(CssAllShorthand.All);
        if (CssKeywords.IsKeyword(color, "initial") || (parent is null && (color is null ? hasInitials : CssKeywords.IsCssWideKeyword(color))))
            style["color"] = CssLightDark.DarkColor("canvastext")!;
    }

    /// <summary>
    /// Whether <paramref name="element"/> has a dark color scheme, declared or inherited. The initial one is light.
    /// </summary>
    /// <remarks>
    /// It is found in the cascades of the element and its ancestors, up to the nearest one that declares a scheme or is
    /// known, and not in their styles, which may not be needed for anything else.
    /// </remarks>
    private bool IsDark(DomElement? element)
    {
        var renderMode = RenderMode.Current;
        var memos = _cache.StyleMemosFor(renderMode);
        var mode = renderMode.CacheMode;
        var generation = _cache.CaptureCacheGeneration();
        var isDark = false;
        List<DomElement>? asked = null;
        for (;
             element is not null && !memos.DarkSchemes.TryGetValue((element, mode), out isDark);
             element = ParentOf(element))
        {
            (asked ??= []).Add(element);
            var cascade = GetCascadedDeclarationMap(element, null, includeInlineStyle: true);
            if (CssLightDark.IsDark(SubstitutedValueOf(element, cascade, "color-scheme")) is { } declared)
            {
                isDark = declared;
                break;
            }
        }

        foreach (var known in asked ?? [])
            _cache.StoreIfCurrent(memos, memos.DarkSchemes, (known, mode), isDark, generation);

        return isDark;
    }
}
