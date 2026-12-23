using System.Collections.Generic;
using Broiler.Dom;

namespace Broiler.CSS.Dom;

// currentcolor in the cascade of the renderer. A style has the keyword, also for a border without a color, so that an
// element can inherit it (CssComputedStyle). The renderer knows it in an outline, in a text decoration, in a shadow and
// in a color function, but a border or a background in it is black there.
public sealed partial class CssStyleEngine
{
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
            if (style.TryGetValue(property, out var color) ? !IsKeyword(color, "currentcolor") : !IsDrawnWithoutColor(borderStyle))
                continue;

            textColor ??= DeclaredTextColor(style, element, pseudoElement);
            if (textColor is null)
                return;

            style[property] = textColor;
        }

        bool IsDrawnWithoutColor(string? borderStyle) =>
            borderStyle is not null && style.TryGetValue(borderStyle, out var value) &&
            !IsKeyword(value, "none") && !IsKeyword(value, "hidden") &&
            (pseudoElement is not null || Attr(element, "bordercolor") is null);
    }

    /// <summary>
    /// The color of the text that the renderer gets with <paramref name="style"/>, the cascaded style of an element or of
    /// its pseudo-element, or that it inherits there. Null if no declaration says it: the text has its initial color
    /// then, or that of an attribute, as in <c>&lt;font color="red"&gt;</c>, which is not in the cascade.
    /// </summary>
    private string? DeclaredTextColor(Dictionary<string, string> style, DomElement element, string? pseudoElement)
    {
        if (style.TryGetValue("color", out var color) || (pseudoElement is null && Attr(element, "color") is not null))
            return color;

        var mode = RenderMode.Current;
        var generation = CaptureCacheGeneration();
        List<DomElement>? asked = null;
        for (var ancestor = InheritanceParent(element, pseudoElement);
             ancestor is not null && !_textColorCache.TryGetValue((ancestor, mode), out color);
             ancestor = ParentOf(ancestor))
        {
            (asked ??= []).Add(ancestor);

            // The style of one that declares no color is not needed, and may not be known yet. Only the root can have
            // one all the same (ResolveColorScheme).
            var declared = GetCascadedDeclarationMap(ancestor, null, includeInlineStyle: true).Values;
            if ((declared.ContainsKey("color") || declared.ContainsKey(All) || ParentOf(ancestor) is null) &&
                GetCascadedStyle(ancestor, includeInlineStyle: true).TryGetValue("color", out color))
                break;
            if (Attr(ancestor, "color") is not null)
                break;
        }

        foreach (var ancestor in asked ?? [])
            StoreIfCurrent(_textColorCache, (ancestor, mode), color, generation);

        return color;
    }
}
