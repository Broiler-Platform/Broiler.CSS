using System;
using System.Collections.Generic;
using Broiler.Dom;

namespace Broiler.CSS.Dom;

// currentcolor. In the color of a text it is the inherited one. Elsewhere it is the color of the text, and a style has
// the keyword, also for a border without a color, so that an element can inherit it (CssComputedStyle). The renderer
// knows it in an outline, in a text decoration, in a shadow and in a color function, but a border or a background in it
// is black there.
public sealed partial class CssStyleEngine
{
    // A mix of a mix gets longer with each element, and CssColor4 reads one color in another only so deep. A longer one
    // is calculated before it goes into the next, which rounds it.
    private const int LongestInheritedColor = 100;

    /// <summary>
    /// Puts the inherited color in the place of <c>currentcolor</c> in that of <paramref name="style"/>, such as
    /// <c>color-mix(in oklab, currentcolor 50%, transparent)</c> for a faded text. The keyword stands for the inherited one
    /// there, as it does by itself (<see cref="ResolveColorScheme"/>). Who reads the style does not know that, and an
    /// element that inherits the color would mix it once more.
    /// </summary>
    /// <param name="parentProps">The style that the element inherits from, or null for the root.</param>
    private void ResolveInheritedColor(
        Dictionary<string, string> style, DomElement element, Lazy<IReadOnlyDictionary<string, string>?> parentProps)
    {
        if (!style.TryGetValue("color", out var color) || !color.Contains("currentcolor", StringComparison.OrdinalIgnoreCase))
            return;

        // The root inherits the initial color. A sparse style can have none, or an `inherit` that is left in it.
        var inherited = parentProps.Value is { } parent ? parent.GetValueOrDefault("color")
            : IsDark(element) ? CssLightDark.DarkColor("canvastext") : CssComputedDefaults.InitialValues["color"];
        if (inherited?.Length > LongestInheritedColor)
            inherited = CssColor4.NormalizeColorFunctions(inherited);
        if (inherited?.Length <= LongestInheritedColor && !CssKeywords.IsKeyword(inherited, "inherit"))
            style["color"] = color.Replace("currentcolor", inherited, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>The colors that the renderer takes as they are. That of a border counts if the border has a style.</summary>
    private static readonly (string Property, string? BorderStyle)[] PlainColors =
    [
        ("background-color", null),
        ("border-top-color", "border-top-style"), ("border-right-color", "border-right-style"),
        ("border-bottom-color", "border-bottom-style"), ("border-left-color", "border-left-style"),
    ];

    /// <summary>
    /// Gives the borders and the background in <paramref name="style"/>, the cascaded style of an element or of its
    /// pseudo-element, the color of the text where they have <c>currentcolor</c>. So has a border that is drawn and
    /// about whose color no declaration says a word, as with <c>border-style: solid; border-width: 1px</c>. The renderer
    /// knows one for it only from the old <c>bordercolor</c> attribute, which it applies before the style.
    /// </summary>
    private void ResolveCurrentColorForRenderer(Dictionary<string, string> style, DomElement element, string? pseudoElement)
    {
        string? textColor = null;
        foreach (var (property, borderStyle) in PlainColors)
        {
            if (style.TryGetValue(property, out var color) ? !CssKeywords.IsKeyword(color, "currentcolor") : !IsDrawnWithoutColor(borderStyle))
                continue;

            textColor ??= DeclaredTextColor(style, element, pseudoElement);
            if (textColor is null)
                return;

            style[property] = textColor;
        }

        bool IsDrawnWithoutColor(string? borderStyle) =>
            borderStyle is not null && style.TryGetValue(borderStyle, out var value) &&
            !CssKeywords.IsKeyword(value, "none") && !CssKeywords.IsKeyword(value, "hidden") &&
            (pseudoElement is not null || CssMarkup.Attr(element, "bordercolor") is null);
    }

    /// <summary>
    /// The color of the text that the renderer gets with <paramref name="style"/>, the cascaded style of an element or of
    /// its pseudo-element, or that it inherits there. Null if no declaration says it: the text has its initial color
    /// then, or that of an attribute, as in <c>&lt;font color="red"&gt;</c>, which is not in the cascade.
    /// </summary>
    private string? DeclaredTextColor(Dictionary<string, string> style, DomElement element, string? pseudoElement)
    {
        if (style.TryGetValue("color", out var color) || (pseudoElement is null && CssMarkup.Attr(element, "color") is not null))
            return color;

        var renderMode = RenderMode.Current;
        var memos = _cache.StyleMemosFor(renderMode);
        var mode = renderMode.CacheMode;
        var generation = _cache.CaptureCacheGeneration();
        List<DomElement>? asked = null;
        for (var ancestor = InheritanceParent(element, pseudoElement);
             ancestor is not null && !memos.TextColors.TryGetValue((ancestor, mode), out color);
             ancestor = ParentOf(ancestor))
        {
            (asked ??= []).Add(ancestor);

            // The style of one that declares no color is not needed, and may not be known yet. Only the root can have
            // one all the same (ResolveColorScheme).
            var declared = GetCascadedDeclarationMap(ancestor, null, includeInlineStyle: true).Values;
            if ((declared.ContainsKey("color") || declared.ContainsKey(CssAllShorthand.All) || ParentOf(ancestor) is null) &&
                GetCascadedStyle(ancestor, includeInlineStyle: true).TryGetValue("color", out color))
                break;
            if (CssMarkup.Attr(ancestor, "color") is not null)
                break;
        }

        foreach (var ancestor in asked ?? [])
            _cache.StoreIfCurrent(memos, memos.TextColors, (ancestor, mode), color, generation);

        return color;
    }
}
