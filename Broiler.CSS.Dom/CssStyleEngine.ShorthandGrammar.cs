using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace Broiler.CSS.Dom;

// Which values a shorthand can get from a var(). A declaration that is written out is dropped if its value is
// invalid, and the cascade is lenient about that (IsAcceptableDeclarationValue): a declaration dropped by
// mistake is lost. One with a var() has already won in the cascade when the value is known. If that does not
// fit, all longhands are unset (CSS Variables 1 §3.2), and none takes a part of it.
public sealed partial class CssStyleEngine
{
    /// <summary>
    /// <paramref name="value"/> with white space between any two of its parts. CSS needs none where two cannot be read
    /// as one, and minifiers leave it out there: <c>100%auto</c>, <c>calc(1px + 1em)0</c>, <c>solid#f00</c>,
    /// <c>12px"A B"</c>, <c>0-1px</c>.
    /// </summary>
    private static string SeparateParts(string value)
    {
        StringBuilder? separated = null;
        var copied = 0;
        for (var index = 0; index < value.Length;)
        {
            // A part starts with one of these or with a number,
            if (value[index] is '"' or '\'' or '#' || EndOfNumber(value, index) > index)
                SeparateAt(index);

            index = EndOfToken(value, index);

            // and ends with one of these.
            if (value[index - 1] is '"' or '\'' or ')' or '%')
                SeparateAt(index);
        }

        return separated is null ? value : separated.Append(value, copied, value.Length - copied).ToString();

        void SeparateAt(int position)
        {
            if (position <= copied || position >= value.Length || IsBetweenParts(value[position - 1]) || IsBetweenParts(value[position]))
                return;

            (separated ??= new StringBuilder(value.Length + 8)).Append(value, copied, position - copied).Append(' ');
            copied = position;
        }

        static bool IsBetweenParts(char character) => char.IsWhiteSpace(character) || character is ',' or '/';
    }

    /// <summary>
    /// The index past what is read as one from <paramref name="start"/> on (CSS Syntax 3 §4.3): a string, a number with
    /// its unit, a name, a hash, a function with all that is in it, or else a single character, as the <c>%</c> behind a
    /// number is here.
    /// </summary>
    private static int EndOfToken(string value, int start)
    {
        if (value[start] is '"' or '\'')
            return SubstitutionSyntax.ConsumeString(value, start, out _);

        // No unit starts with a hyphen, so one behind a number is the sign of the next, as in `0-1px`.
        var end = EndOfNumber(value, start);
        if (end > start && end < value.Length && value[end] == '-')
            return end;

        end = SubstitutionSyntax.ConsumeName(value, value[start] == '#' ? start + 1 : end);
        if (end < value.Length && value[end] == '(')
        {
            var close = CssSyntax.FindMatching(value, end, '(', ')');
            return close < 0 ? value.Length : close + 1;
        }

        return Math.Max(end, start + 1);
    }

    /// <summary>
    /// The index past the number at <paramref name="start"/>, but for its unit, or <paramref name="start"/> itself if
    /// none is there (CSS Syntax 3 §4.3.12).
    /// </summary>
    private static int EndOfNumber(string value, int start)
    {
        var digits = value[start] is '+' or '-' ? start + 1 : start;
        var end = EndOfDigits(digits);
        if (end < value.Length && value[end] == '.' && EndOfDigits(end + 1) is var fraction && fraction > end + 1)
            end = fraction;
        if (end == digits)
            return start;

        if (end < value.Length && value[end] is 'e' or 'E')
        {
            digits = end + 1 < value.Length && value[end + 1] is '+' or '-' ? end + 2 : end + 1;
            if (EndOfDigits(digits) is var exponent && exponent > digits)
                end = exponent;
        }

        return end;

        int EndOfDigits(int index)
        {
            while (index < value.Length && char.IsAsciiDigit(value[index]))
                index++;
            return index;
        }
    }

    /// <summary>
    /// Whether <paramref name="value"/> has as many parts as <paramref name="shorthand"/> takes, and only such as it
    /// takes.
    /// </summary>
    /// <remarks>
    /// What the engine does not know, a unit or a function, can be anything here, so that a valid value is not
    /// lost for it.
    /// </remarks>
    private static bool FitsShorthand(string shorthand, string value)
    {
        if (IsCssWideKeyword(value))
            return true;

        value = value.ToLowerInvariant();
        var parts = SplitCssValues(value);
        return shorthand.ToLowerInvariant() switch
        {
            "margin" or "inset" => parts.Length <= 4 && parts.All(IsMargin),
            "margin-block" or "margin-inline" or "inset-block" or "inset-inline" =>
                parts.Length <= 2 && parts.All(IsMargin),
            "padding" => parts.Length <= 4 && parts.All(IsPadding),
            "padding-block" or "padding-inline" => parts.Length <= 2 && parts.All(IsPadding),
            "scroll-margin-block" or "scroll-margin-inline" => parts.Length <= 2 && parts.All(IsScrollMargin),
            "scroll-padding-block" or "scroll-padding-inline" =>
                parts.Length <= 2 && parts.All(static part => part == "auto" || IsPadding(part)),
            "border-width" => parts.Length <= 4 && parts.All(IsLineWidth),
            "border-block-width" or "border-inline-width" => parts.Length <= 2 && parts.All(IsLineWidth),
            "border-color" => parts.Length <= 4 && parts.All(IsColorPart),
            "border-block-color" or "border-inline-color" => parts.Length <= 2 && parts.All(IsColorPart),
            "border" or "border-top" or "border-right" or "border-bottom" or "border-left"
                or "border-block" or "border-block-start" or "border-block-end"
                or "border-inline" or "border-inline-start" or "border-inline-end" => IsLine(parts, isOutline: false),
            "outline" => IsLine(parts, isOutline: true),
            "font" => IsFont(NormalizeFontSlashTokens(parts)),
            "background" => IsBackground(value),
            _ => true, // the others, such as border-style, border-radius, list-style and overflow, have been checked in full
        };

        static bool IsMargin(string part) => part == "auto" || IsLengthPart(part);
        static bool IsScrollMargin(string part) => IsLengthPart(part) && KindOf(part) != PartKind.Percentage;
        static bool IsPadding(string part) => IsLengthPart(part) && !IsNegative(part);
    }

    /// <summary>What a part of a value is by itself.</summary>
    private enum PartKind
    {
        Keyword,
        Zero, // a number that can stand for a length as well
        Number,
        Length,
        Percentage,
        OtherDimension,
        Color,
        Image,
        Unknown,
    }

    private static PartKind KindOf(string part)
    {
        var isNumeric = CssValueParser.TryParseNumeric(part, out var numeric);
        if (isNumeric || CssValueParser.TryCalculate(part, out numeric))
        {
            return numeric.Unit switch
            {
                CssUnit.None => isNumeric && numeric.Number == 0 ? PartKind.Zero : PartKind.Number,
                CssUnit.Percent => PartKind.Percentage,
                CssUnit.Deg or CssUnit.Grad or CssUnit.Rad or CssUnit.Turn or CssUnit.S or CssUnit.Ms or CssUnit.Fr =>
                    PartKind.OtherDimension,
                _ => PartKind.Length,
            };
        }

        // A calculation with several units, and a viewport unit such as dvh.
        if (CssLengthParser.IsValidLength(part))
            return PartKind.Length;

        var open = part.IndexOf('(');
        if (open >= 0)
        {
            return IsImageFunction(part) ? PartKind.Image
                : ColorFunctions.Contains(part[..open]) ? PartKind.Color
                : PartKind.Unknown;
        }

        if (part == "currentcolor" || CssValueParser.TryParseColor(part, out _))
            return PartKind.Color;

        // A number with a unit that is not known, such as 1cqw.
        return char.IsAsciiDigit(part.TrimStart('+', '-', '.').FirstOrDefault()) ? PartKind.Unknown : PartKind.Keyword;
    }

    /// <summary>Whether <paramref name="part"/> is a length or a percentage.</summary>
    private static bool IsLengthPart(string part) => KindOf(part) switch
    {
        PartKind.Zero or PartKind.Length or PartKind.Percentage or PartKind.Unknown => true,
        PartKind.Number => CssDocumentMode.QuirksMode,
        _ => false,
    };

    /// <summary>Whether <paramref name="part"/> is written as a negative number. A calculation is brought into range.</summary>
    private static bool IsNegative(string part) =>
        part.StartsWith('-') && (!CssValueParser.TryParseNumeric(part, out var numeric) || numeric.Number < 0);

    private static bool IsLineWidth(string part) =>
        part is "thin" or "medium" or "thick" ||
        (IsLengthPart(part) && !IsNegative(part) && KindOf(part) != PartKind.Percentage);

    private static bool IsColorPart(string part) =>
        (KindOf(part) is PartKind.Color or PartKind.Unknown && !HasInvalidLegacyColorFunction(part)) ||
        part.StartsWith("-webkit-", StringComparison.Ordinal);

    /// <summary>Whether <paramref name="part"/> is an image, or a function that the engine does not know.</summary>
    private static bool IsImagePart(string part) =>
        part[0] is not ('"' or '\'') && part.Contains('(') && KindOf(part.ToLowerInvariant()) is PartKind.Image or PartKind.Unknown;

    /// <summary>Whether <paramref name="parts"/> are a width, a style and a color, each once at most and in any order.</summary>
    private static bool IsLine(string[] parts, bool isOutline)
    {
        int widths = 0, styles = 0, colors = 0;
        foreach (var part in parts)
        {
            // An outline cannot be hidden, and a border not auto.
            if (part == "auto" ? isOutline : IsBorderStyleKeyword(part) && !(isOutline && part == "hidden"))
                styles++;
            else if (KindOf(part) == PartKind.Unknown)
                continue;
            else if (IsLineWidth(part))
                widths++;
            else if (IsColorPart(part))
                colors++;
            else
                return false;
        }

        return widths <= 1 && styles <= 1 && colors <= 1;
    }

    /// <summary>
    /// Whether <paramref name="parts"/> are a font: keywords, a size with a line height behind a slash if
    /// any, and the families.
    /// </summary>
    private static bool IsFont(string[] parts)
    {
        // The keywords, each for a longhand of its own.
        var longhands = new HashSet<string>();
        var index = 0;
        for (; index < parts.Length; index++)
        {
            var isAngle = index > 0 && parts[index - 1] == "oblique" && KindOf(parts[index]) == PartKind.OtherDimension;
            if (parts[index] == "normal" || isAngle)
                continue;
            if (FontKeywordLonghand(parts[index]) is not { } longhand)
                break;
            if (!longhands.Add(longhand))
                return false;
        }

        if (index >= parts.Length - 1)
            return false;

        // A number is no size. The expansion would take a weight that is none of the hundreds for one.
        var size = CssSyntax.SplitTopLevel(parts[index], '/').ToArray();
        return size.Length <= 2 && IsFontSizeToken(size[0]) && KindOf(size[0]) != PartKind.Number && !IsNegative(size[0]) &&
            (size.Length == 1 || (IsFontLineHeightToken(size[1]) && !IsNegative(size[1]))) &&
            IsFontFamilyList(string.Join(' ', parts[(index + 1)..]));
    }

    /// <summary>The longhand that a keyword before the size of a font is for, or null if it is none.</summary>
    private static string? FontKeywordLonghand(string keyword) => keyword switch
    {
        "italic" or "oblique" => "font-style",
        "small-caps" => "font-variant",
        "bold" or "bolder" or "lighter"
            or "100" or "200" or "300" or "400" or "500" or "600" or "700" or "800" or "900" => "font-weight",
        "ultra-condensed" or "extra-condensed" or "condensed" or "semi-condensed"
            or "semi-expanded" or "expanded" or "extra-expanded" or "ultra-expanded" => "font-stretch",
        _ => null,
    };

    /// <summary>Whether each name in a list of families is a string, or identifiers other than a lone CSS-wide keyword.</summary>
    private static bool IsFontFamilyList(string value)
    {
        foreach (var item in CssSyntax.SplitTopLevel(value, ','))
        {
            var name = item.Trim();
            if (name.Length > 1 && name[0] is '"' or '\'' && name.IndexOf(name[0], 1) == name.Length - 1)
                continue;

            // An escape and a function are taken for part of a name.
            var words = SplitCssValues(name);
            if (words.Length == 0 || IsCssWideKeyword(name) ||
                !words.All(static word => word.Contains('\\') || word.Contains('(') || IsMediaIdent(word)))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Whether <paramref name="value"/> is a list of background layers, with a color in the last one if any.</summary>
    private static bool IsBackground(string value)
    {
        var layers = CssSyntax.SplitTopLevel(value, ',').ToArray();
        return layers[..^1].All(static layer => IsBackgroundLayer(layer, isLast: false)) &&
            IsBackgroundLayer(layers[^1], isLast: true);
    }

    /// <summary>
    /// The forms of a background position, with <c>h</c> for left or right, <c>v</c> for top or bottom,
    /// <c>c</c> for center, and <c>l</c> for a length or a percentage.
    /// </summary>
    private static readonly HashSet<string> PositionForms =
    [
        "h", "v", "c", "l",
        "hv", "vh", "hc", "ch", "vc", "cv", "cc", "hl", "lv", "lc", "cl", "ll",
        "hlv", "hvl", "vlh", "vhl", "hlc", "vlc", "chl", "cvl",
        "hlvl", "vlhl",
    ];

    private static bool IsBackgroundLayer(string layer, bool isLast)
    {
        int images = 0, sizes = 0, repeats = 0, attachments = 0, boxes = 0, colors = 0;
        var position = string.Empty;
        var positionEnd = 0;
        var parts = SplitCssValues(layer, slash: true);
        for (var index = 0; index < parts.Length; index++)
        {
            var part = parts[index];
            if (PositionForm(part) is { } form)
            {
                // The parts of a position stand together.
                if (position.Length > 0 && index != positionEnd)
                    return false;

                position += form;
                positionEnd = index + 1;
            }
            else if (part == "/")
            {
                // Right behind a position there can be one size or two. Cover and contain are both in one.
                if (position.Length == 0 || index != positionEnd)
                    return false;

                for (; index + 1 < parts.Length && IsBackgroundSize(parts[index + 1]); index++)
                    sizes += parts[index + 1] is "cover" or "contain" ? 2 : 1;

                if (sizes is not (1 or 2))
                    return false;
            }
            else if (part == "none" || KindOf(part) == PartKind.Image)
                images++;
            else if (part is "repeat-x" or "repeat-y")
                repeats += 2;
            else if (part is "repeat" or "no-repeat" or "space" or "round")
                repeats++;
            else if (part is "scroll" or "fixed" or "local")
                attachments++;
            else if (part is "content-box" or "padding-box" or "border-box" or "border-area" or "text")
                boxes++;
            else if (isLast && IsColorPart(part))
                colors++;
            else if (KindOf(part) != PartKind.Unknown)
                return false;
        }

        return parts.Length > 0 && (position.Length == 0 || PositionForms.Contains(position)) &&
            images <= 1 && repeats <= 2 && attachments <= 1 && boxes <= 2 && colors <= 1;

        static char? PositionForm(string part) => part switch
        {
            "left" or "right" => 'h',
            "top" or "bottom" => 'v',
            "center" => 'c',
            _ => IsLengthPart(part) && KindOf(part) != PartKind.Unknown ? 'l' : null,
        };

        static bool IsBackgroundSize(string part) =>
            part is "auto" or "cover" or "contain" || (IsLengthPart(part) && !IsNegative(part));
    }
}
