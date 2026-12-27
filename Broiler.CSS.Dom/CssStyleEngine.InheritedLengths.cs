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
    //
    // What the renderer inherits is a text, a keyword or a length. It has another size for a keyword in a monospace font,
    // and a length is the same to it in every font. So where a length goes back to a keyword and the font is one of the
    // other kind, the engine has to say what the size is there.

    /// <summary>
    /// Gives <paramref name="style"/>, the cascaded style of an element or of its pseudo-element, its font size in px where
    /// the renderer would have a wrong one: if it goes back to a keyword, and the font is monospace and that of the parent
    /// is not, or the other way round. The element need not declare a size for that. An <c>initial</c> one is 16px in the
    /// style until here, whatever the font.
    /// </summary>
    /// <param name="declared">The font size as it is declared, or null.</param>
    private void FitFontSizeToFamily(Dictionary<string, string> style, string? declared, DomElement element, string? pseudoElement)
    {
        var isInitial = IsKeyword(declared, "initial");
        if (!style.TryGetValue("font-family", out var family) && !isInitial)
            return; // Like most elements.

        var parent = InheritanceParent(element, pseudoElement);
        var inherited = RendererFontSizeOf(parent);
        if (!isInitial && IsKeyword(family, "monospace") == inherited.IsMonospace)
            return;

        var fontSize = RendererFontSizeWith(declared, family, pseudoElement is null ? element : null, parent, inherited);
        if (fontSize is { FollowsFamily: true, Form: CssFontSizeForm.Length, Px: { } px })
            style["font-size"] = FormatFontSizePx(px);
    }

    /// <summary>
    /// The font size in px that an element, or its pseudo-element, with the cascaded <paramref name="style"/> has in the
    /// renderer. Null if only the renderer can know it.
    /// </summary>
    /// <param name="declared">The font size as it is declared, or null.</param>
    private double? FontSizeInRenderer(
        Dictionary<string, string> style, string? declared, DomElement element, string? pseudoElement)
    {
        var parent = InheritanceParent(element, pseudoElement);

        // Most elements with such a length have a font size of their own, and that is all it takes.
        return style.TryGetValue("font-size", out var size) &&
            TryResolveFontSizePx(size.Trim(), parentPx: null, () => RootFontSizePx(parent, []), out var px)
                ? px
                : RendererFontSizeWith(declared, style.GetValueOrDefault("font-family"), pseudoElement is null ? element : null,
                    parent, RendererFontSizeOf(parent)).Px;
    }

    /// <summary>
    /// The font size of <paramref name="element"/>, or the initial one for null. As in <see cref="FlowOf"/>, its ancestors
    /// are walked up to the nearest one already known and resolved downwards from there, each only once.
    /// </summary>
    private CssFontSize RendererFontSizeOf(DomElement? element)
    {
        var renderMode = RenderMode.Current;
        var memos = StyleMemosFor(renderMode);
        var mode = renderMode.CacheMode;
        var generation = CaptureCacheGeneration();
        var size = CssFontSize.Initial;
        List<DomElement> chain = [];
        for (var current = element; current is not null; current = ParentOf(current))
        {
            if (memos.FontSizes.TryGetValue((current, mode), out var known))
            {
                size = known;
                break;
            }

            chain.Add(current);
        }

        for (var index = chain.Count - 1; index >= 0; index--)
        {
            var current = chain[index];
            var cascade = GetCascadedDeclarationMap(current, null, includeInlineStyle: true);
            size = RendererFontSizeWith(DeclaredForFont(current, cascade, "font-size"), DeclaredForFont(current, cascade, "font-family"),
                current, ParentOf(current), size);
            StoreIfCurrent(memos, memos.FontSizes, (current, mode), size, generation);
        }

        return size;
    }

    /// <summary>
    /// What an element with the <paramref name="cascade"/> declares for <paramref name="property"/>, the size or the family
    /// of its font. Null if its style has nothing for it, as where <c>all</c> says that it is inherited.
    /// </summary>
    private string? DeclaredForFont(DomElement element, CascadedDeclarations cascade, string property)
    {
        var name = cascade.NameFor(property);
        if (!cascade.Values.ContainsKey(name))
            return null;

        var value = SubstitutedValueOf(element, cascade, property) ?? "unset";
        return name == All && !IsKeyword(value, "initial")
            ? null
            : ResolveLengthAttrFunctions(value, element, _attributesReadByAttr);
    }

    /// <summary>
    /// The font size in the renderer of what declares <paramref name="size"/> and <paramref name="family"/>, each null if it
    /// does not, and whose parent has the <paramref name="inherited"/> one.
    /// </summary>
    /// <param name="element">The element that declares them, or null for a pseudo-element.</param>
    private CssFontSize RendererFontSizeWith(
        string? size, string? family, DomElement? element, DomElement? parent, CssFontSize inherited)
    {
        if (size is null && IsKeyword(element?.LocalName, "font") && Attr(element!, "size") is not null)
        {
            // The renderer applies the attribute before the style, which does not have it.
            inherited = inherited with { UsualPx = null, MonospacePx = null, FollowsFamily = false };
        }
        else if (size is null && CssDocumentMode.QuirksMode && IsKeyword(element?.LocalName, "table"))
        {
            // In quirks mode a table does not inherit the font size (HTML Rendering, Tables).
            inherited = CssFontSize.Initial with { IsMonospace = inherited.IsMonospace };
        }
        else if (IsCssWideKeyword(size) && !IsKeyword(size, "initial") && parent is not null)
        {
            // The renderer gets what the computed style of the parent has.
            inherited = GetComputedStyleInternal(parent, []).FontSize;
        }

        return FontSizeWith(size, family, inherited, () => RootFontSizePx(parent, []));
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
