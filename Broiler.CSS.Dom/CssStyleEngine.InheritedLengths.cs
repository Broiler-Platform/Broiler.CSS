using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;
using Broiler.Dom;

namespace Broiler.CSS.Dom;

// Lengths that are inherited. One in em is relative to the font size of the element that declares it, and what is
// inside inherits the length that comes to: with `line-height: 1.5em` in 12px text the lines of a larger heading are
// 18px apart, too. Only a number, as in `line-height: 1.5`, is inherited as it is written.
public sealed partial class CssStyleEngine
{
    /// <summary>The inherited properties that have lengths, but for those of the <see cref="RareInitialValues"/>.</summary>
    private static readonly string[] CommonPropertiesWithInheritedLengths =
        ["line-height", "text-indent", "letter-spacing", "word-spacing", "text-shadow"];

    /// <summary>The inherited properties that have lengths.</summary>
    private static readonly string[] PropertiesWithInheritedLengths =
    [
        .. CommonPropertiesWithInheritedLengths, "border-spacing", "stroke-dasharray", "stroke-dashoffset", "stroke-width",
        "tab-size", "text-underline-offset", "-webkit-text-stroke", "-webkit-text-stroke-width",
    ];

    [GeneratedRegex(@"(?<![\w.%-])(?<number>[+-]?(?:\d+\.?\d*|\.\d+)(?:e[+-]?\d+)?)(?<unit>em|%)(?![\w%-])",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex FontRelativeLengthRegex();

    /// <summary>
    /// Whether <paramref name="style"/>, which comes from <paramref name="cascade"/>, may have an inherited length that is
    /// relative to the font size. Few do, and this is asked of the style of every element.
    /// </summary>
    private static bool MayHaveFontRelativeLengths(Dictionary<string, string> style, CascadedDeclarations cascade)
    {
        // One of the others that is not declared is the parent's, and has been resolved there.
        foreach (var property in cascade.RareNames.Count > 0 ? PropertiesWithInheritedLengths : CommonPropertiesWithInheritedLengths)
        {
            if (style.TryGetValue(property, out var value) &&
                (value.Contains("em", StringComparison.OrdinalIgnoreCase) || (HasFontRelativePercentages(property) && value.Contains('%'))))
                return true;
        }

        return false;
    }

    /// <summary>Those of an indent are of the width of the block, and are inherited as they are.</summary>
    private static bool HasFontRelativePercentages(string property) => property == "line-height";

    /// <summary>
    /// Replaces the inherited lengths in <paramref name="style"/> that are in em, or in percent of the font size, by those
    /// in px. In ex and ch they stay, as it takes the font to know them.
    /// </summary>
    /// <param name="em">The font size in px.</param>
    private static void ResolveFontRelativeLengths(Dictionary<string, string> style, double em)
    {
        foreach (var property in PropertiesWithInheritedLengths)
        {
            if (!style.TryGetValue(property, out var value))
                continue;

            var resolved = FontRelativeLengthRegex().Replace(value, length =>
            {
                var isPercentage = length.Groups["unit"].ValueSpan is "%";
                if (isPercentage && !HasFontRelativePercentages(property))
                    return length.Value;

                var number = double.Parse(length.Groups["number"].ValueSpan, NumberStyles.Float, CultureInfo.InvariantCulture);
                var px = isPercentage ? number / 100 * em : number * em;
                return double.IsFinite(px) ? FormatFontSizePx(px) : length.Value;
            });

            if (resolved != value)
                style[property] = Calculate(property, resolved);
        }
    }

    // ---- The font size in the renderer --------------------------------------
    //
    // The renderer inherits by itself, so its cascade has a font size only where one is declared. The computed style of an
    // element has it, but it takes that of every ancestor, and does not know what the renderer adds.

    /// <summary>The font size of an element in the renderer.</summary>
    /// <param name="Px">It in px, or null if only the renderer can know it.</param>
    /// <param name="Keyword">
    /// The size of the keyword that it is, as it is <c>medium</c> initially. That is what is inherited then, and in a
    /// monospace font it is smaller.
    /// </param>
    private readonly record struct RendererFontSize(double? Px, double? Keyword, bool IsMonospace)
    {
        public static readonly RendererFontSize Initial = new(InitialFontSizePx, InitialFontSizePx, IsMonospace: false);
    }

    /// <summary>
    /// The font size in px that an element, or its pseudo-element, with the cascaded <paramref name="style"/> has in the
    /// renderer. Null if only the renderer can know it.
    /// </summary>
    private double? FontSizeInRenderer(Dictionary<string, string> style, DomElement element, string? pseudoElement)
    {
        var parent = InheritanceParent(element, pseudoElement);

        // Most elements with such a length have a font size of their own, and that is all it takes.
        return style.TryGetValue("font-size", out var declared) &&
            TryResolveFontSizePx(declared.Trim(), parentPx: null, () => RootFontSizePx(parent, []), out var px)
                ? px
                : RendererFontSizeWith(style, pseudoElement is null ? element : null, parent, RendererFontSizeOf(parent)).Px;
    }

    /// <summary>
    /// The font size of <paramref name="element"/>, or the initial one for null. As in <see cref="FlowOf"/>, its ancestors
    /// are walked up to the nearest one already known and resolved downwards from there, each only once.
    /// </summary>
    private RendererFontSize RendererFontSizeOf(DomElement? element)
    {
        var mode = RenderMode.Current;
        var generation = CaptureCacheGeneration();
        var size = RendererFontSize.Initial;
        List<DomElement> chain = [];
        for (var current = element; current is not null; current = ParentOf(current))
        {
            if (_fontSizeCache.TryGetValue((current, mode), out var known))
            {
                size = known;
                break;
            }

            chain.Add(current);
        }

        for (var index = chain.Count - 1; index >= 0; index--)
        {
            var current = chain[index];
            var declared = GetCascadedDeclarationMap(current, null, includeInlineStyle: true).Values;
            var style = declared.ContainsKey("font-size") || declared.ContainsKey("font-family") || declared.ContainsKey(All)
                ? GetCascadedStyle(current, includeInlineStyle: true)
                : EmptyReadOnlyMap;
            size = RendererFontSizeWith(style, current, ParentOf(current), size);
            StoreIfCurrent(_fontSizeCache, (current, mode), size, generation);
        }

        return size;
    }

    /// <summary>The font size of what has the <paramref name="style"/>, where its parent has the <paramref name="inherited"/> one.</summary>
    /// <param name="element">The element that has the style, or null for a pseudo-element.</param>
    private RendererFontSize RendererFontSizeWith(
        IReadOnlyDictionary<string, string> style, DomElement? element, DomElement? parent, RendererFontSize inherited)
    {
        var isMonospace = style.TryGetValue("font-family", out var family) ? IsKeyword(family, "monospace") : inherited.IsMonospace;
        var (px, keyword, _) = inherited;
        if (style.TryGetValue("font-size", out var declared))
        {
            keyword = AbsoluteSizeKeywordPx.TryGetValue(declared.Trim(), out var size) ? size : null;
            px = TryResolveFontSizePx(declared.Trim(), inherited.Px, () => RootFontSizePx(parent, []), out var resolved) ? resolved : null;
        }
        else if (IsKeyword(element?.LocalName, "font") && Attr(element!, "size") is not null)
        {
            // The renderer applies the attribute before the style, which does not have it.
            (px, keyword) = (null, null);
        }
        else if (CssDocumentMode.QuirksMode && IsKeyword(element?.LocalName, "table"))
        {
            // In quirks mode a table does not inherit the font size (HTML Rendering, Tables).
            keyword = InitialFontSizePx;
        }

        return new(keyword is { } ofKeyword ? ofKeyword * (isMonospace ? 13.0 / 16.0 : 1) : px, keyword, isMonospace);
    }

    // ---- The spacing of a table in the renderer -----------------------------

    private const string BorderSpacing = "border-spacing";

    /// <summary>
    /// Settles what the renderer is told of the <c>border-spacing</c> in <paramref name="style"/>, the cascaded style of an
    /// element or of its pseudo-element, if that is inherited. The renderer inherits by itself, and it alone knows a spacing
    /// that comes from the <c>cellspacing</c> of a table. But it puts such an attribute of the element over what that
    /// inherits, so there it is told of the inherited spacing.
    /// </summary>
    /// <remarks>
    /// If that comes from an attribute as well, the renderer is not told, and the one of the element counts. Chromium has
    /// the other one there.
    /// </remarks>
    private void SettleInheritedSpacing(
        Dictionary<string, string> style,
        DomElement element,
        string? pseudoElement,
        Lazy<IReadOnlyDictionary<string, string>?> parentProps)
    {
        var declared = style.GetValueOrDefault(BorderSpacing) ?? style.GetValueOrDefault(All);
        if (!IsKeyword(declared, "inherit") && !IsKeyword(declared, "unset"))
            return;

        style.Remove(BorderSpacing);
        if (pseudoElement is null && Attr(element, "cellspacing") is not null && !HasSpacingFromAttribute(ParentOf(element)))
            style[BorderSpacing] = parentProps.Value?.GetValueOrDefault(BorderSpacing) ?? CssInitialValues[BorderSpacing];
    }

    /// <summary>
    /// Whether the renderer has the spacing of <paramref name="element"/> from a <c>cellspacing</c>, its own or one further
    /// up, and not from a declaration.
    /// </summary>
    private bool HasSpacingFromAttribute(DomElement? element)
    {
        for (; element is not null; element = ParentOf(element))
        {
            // The style of one that declares no spacing is not needed, and may not be known yet.
            var declared = GetCascadedDeclarationMap(element, null, includeInlineStyle: true).Values;
            if ((declared.ContainsKey(BorderSpacing) || declared.ContainsKey(All)) &&
                GetCascadedStyle(element, includeInlineStyle: true).ContainsKey(BorderSpacing))
                return false;
            if (Attr(element, "cellspacing") is not null)
                return true;
        }

        return false;
    }
}
