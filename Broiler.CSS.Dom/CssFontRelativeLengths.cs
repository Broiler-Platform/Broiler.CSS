using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;

namespace Broiler.CSS.Dom;

/// <summary>Resolves the lengths that are relative to the font size and inherited.</summary>
internal static partial class CssFontRelativeLengths
{
    /// <summary>The inherited properties that have lengths, but for those of the <see cref="CssPropertyDefaults.RareInitialValues"/>.</summary>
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
    internal static bool MayHaveFontRelativeLengths(Dictionary<string, string> style, CascadedDeclarations cascade)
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
    internal static void ResolveFontRelativeLengths(Dictionary<string, string> style, double em)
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
                return double.IsFinite(px) ? CssFontSizes.FormatFontSizePx(px) : length.Value;
            });

            if (resolved != value)
                style[property] = CssMathFunctions.Calculate(property, resolved);
        }
    }
}
