using System;
using System.Collections.Generic;
using System.Globalization;

namespace Broiler.CSS;

public static class CssValueParser
{
    /// <summary>
    /// The 148 named colours of CSS Color 4 §6.1, and <c>transparent</c>. The style engine's
    /// <c>@supports</c> asks <see cref="TryParseColor"/> about a name rather than a list of its own,
    /// so that a page is not told a colour is supported which nothing here can resolve.
    /// </summary>
    private static readonly Dictionary<string, CssColor> NamedColors = new(StringComparer.OrdinalIgnoreCase)
    {
        ["aliceblue"] = new(240, 248, 255),
        ["antiquewhite"] = new(250, 235, 215),
        ["aqua"] = new(0, 255, 255),
        ["aquamarine"] = new(127, 255, 212),
        ["azure"] = new(240, 255, 255),
        ["beige"] = new(245, 245, 220),
        ["bisque"] = new(255, 228, 196),
        ["black"] = new(0, 0, 0),
        ["blanchedalmond"] = new(255, 235, 205),
        ["blue"] = new(0, 0, 255),
        ["blueviolet"] = new(138, 43, 226),
        ["brown"] = new(165, 42, 42),
        ["burlywood"] = new(222, 184, 135),
        ["cadetblue"] = new(95, 158, 160),
        ["chartreuse"] = new(127, 255, 0),
        ["chocolate"] = new(210, 105, 30),
        ["coral"] = new(255, 127, 80),
        ["cornflowerblue"] = new(100, 149, 237),
        ["cornsilk"] = new(255, 248, 220),
        ["crimson"] = new(220, 20, 60),
        ["cyan"] = new(0, 255, 255),
        ["darkblue"] = new(0, 0, 139),
        ["darkcyan"] = new(0, 139, 139),
        ["darkgoldenrod"] = new(184, 134, 11),
        ["darkgray"] = new(169, 169, 169),
        ["darkgreen"] = new(0, 100, 0),
        ["darkgrey"] = new(169, 169, 169),
        ["darkkhaki"] = new(189, 183, 107),
        ["darkmagenta"] = new(139, 0, 139),
        ["darkolivegreen"] = new(85, 107, 47),
        ["darkorange"] = new(255, 140, 0),
        ["darkorchid"] = new(153, 50, 204),
        ["darkred"] = new(139, 0, 0),
        ["darksalmon"] = new(233, 150, 122),
        ["darkseagreen"] = new(143, 188, 143),
        ["darkslateblue"] = new(72, 61, 139),
        ["darkslategray"] = new(47, 79, 79),
        ["darkslategrey"] = new(47, 79, 79),
        ["darkturquoise"] = new(0, 206, 209),
        ["darkviolet"] = new(148, 0, 211),
        ["deeppink"] = new(255, 20, 147),
        ["deepskyblue"] = new(0, 191, 255),
        ["dimgray"] = new(105, 105, 105),
        ["dimgrey"] = new(105, 105, 105),
        ["dodgerblue"] = new(30, 144, 255),
        ["firebrick"] = new(178, 34, 34),
        ["floralwhite"] = new(255, 250, 240),
        ["forestgreen"] = new(34, 139, 34),
        ["fuchsia"] = new(255, 0, 255),
        ["gainsboro"] = new(220, 220, 220),
        ["ghostwhite"] = new(248, 248, 255),
        ["gold"] = new(255, 215, 0),
        ["goldenrod"] = new(218, 165, 32),
        ["gray"] = new(128, 128, 128),
        ["green"] = new(0, 128, 0),
        ["greenyellow"] = new(173, 255, 47),
        ["grey"] = new(128, 128, 128),
        ["honeydew"] = new(240, 255, 240),
        ["hotpink"] = new(255, 105, 180),
        ["indianred"] = new(205, 92, 92),
        ["indigo"] = new(75, 0, 130),
        ["ivory"] = new(255, 255, 240),
        ["khaki"] = new(240, 230, 140),
        ["lavender"] = new(230, 230, 250),
        ["lavenderblush"] = new(255, 240, 245),
        ["lawngreen"] = new(124, 252, 0),
        ["lemonchiffon"] = new(255, 250, 205),
        ["lightblue"] = new(173, 216, 230),
        ["lightcoral"] = new(240, 128, 128),
        ["lightcyan"] = new(224, 255, 255),
        ["lightgoldenrodyellow"] = new(250, 250, 210),
        ["lightgray"] = new(211, 211, 211),
        ["lightgreen"] = new(144, 238, 144),
        ["lightgrey"] = new(211, 211, 211),
        ["lightpink"] = new(255, 182, 193),
        ["lightsalmon"] = new(255, 160, 122),
        ["lightseagreen"] = new(32, 178, 170),
        ["lightskyblue"] = new(135, 206, 250),
        ["lightslategray"] = new(119, 136, 153),
        ["lightslategrey"] = new(119, 136, 153),
        ["lightsteelblue"] = new(176, 196, 222),
        ["lightyellow"] = new(255, 255, 224),
        ["lime"] = new(0, 255, 0),
        ["limegreen"] = new(50, 205, 50),
        ["linen"] = new(250, 240, 230),
        ["magenta"] = new(255, 0, 255),
        ["maroon"] = new(128, 0, 0),
        ["mediumaquamarine"] = new(102, 205, 170),
        ["mediumblue"] = new(0, 0, 205),
        ["mediumorchid"] = new(186, 85, 211),
        ["mediumpurple"] = new(147, 112, 219),
        ["mediumseagreen"] = new(60, 179, 113),
        ["mediumslateblue"] = new(123, 104, 238),
        ["mediumspringgreen"] = new(0, 250, 154),
        ["mediumturquoise"] = new(72, 209, 204),
        ["mediumvioletred"] = new(199, 21, 133),
        ["midnightblue"] = new(25, 25, 112),
        ["mintcream"] = new(245, 255, 250),
        ["mistyrose"] = new(255, 228, 225),
        ["moccasin"] = new(255, 228, 181),
        ["navajowhite"] = new(255, 222, 173),
        ["navy"] = new(0, 0, 128),
        ["oldlace"] = new(253, 245, 230),
        ["olive"] = new(128, 128, 0),
        ["olivedrab"] = new(107, 142, 35),
        ["orange"] = new(255, 165, 0),
        ["orangered"] = new(255, 69, 0),
        ["orchid"] = new(218, 112, 214),
        ["palegoldenrod"] = new(238, 232, 170),
        ["palegreen"] = new(152, 251, 152),
        ["paleturquoise"] = new(175, 238, 238),
        ["palevioletred"] = new(219, 112, 147),
        ["papayawhip"] = new(255, 239, 213),
        ["peachpuff"] = new(255, 218, 185),
        ["peru"] = new(205, 133, 63),
        ["pink"] = new(255, 192, 203),
        ["plum"] = new(221, 160, 221),
        ["powderblue"] = new(176, 224, 230),
        ["purple"] = new(128, 0, 128),
        ["rebeccapurple"] = new(102, 51, 153),
        ["red"] = new(255, 0, 0),
        ["rosybrown"] = new(188, 143, 143),
        ["royalblue"] = new(65, 105, 225),
        ["saddlebrown"] = new(139, 69, 19),
        ["salmon"] = new(250, 128, 114),
        ["sandybrown"] = new(244, 164, 96),
        ["seagreen"] = new(46, 139, 87),
        ["seashell"] = new(255, 245, 238),
        ["sienna"] = new(160, 82, 45),
        ["silver"] = new(192, 192, 192),
        ["skyblue"] = new(135, 206, 235),
        ["slateblue"] = new(106, 90, 205),
        ["slategray"] = new(112, 128, 144),
        ["slategrey"] = new(112, 128, 144),
        ["snow"] = new(255, 250, 250),
        ["springgreen"] = new(0, 255, 127),
        ["steelblue"] = new(70, 130, 180),
        ["tan"] = new(210, 180, 140),
        ["teal"] = new(0, 128, 128),
        ["thistle"] = new(216, 191, 216),
        ["tomato"] = new(255, 99, 71),
        ["turquoise"] = new(64, 224, 208),
        ["violet"] = new(238, 130, 238),
        ["wheat"] = new(245, 222, 179),
        ["white"] = new(255, 255, 255),
        ["whitesmoke"] = new(245, 245, 245),
        ["yellow"] = new(255, 255, 0),
        ["yellowgreen"] = new(154, 205, 50),
        ["transparent"] = new(0, 0, 0, 0),
    };

    public static CssValue Parse(string? text)
    {
        var value = text?.Trim() ?? string.Empty;
        return new CssValue(value, TryParseNumeric(value, out var numeric) ? numeric : null);
    }

    public static bool TryParseNumeric(string? text, out CssNumericValue value)
    {
        value = default;
        if (string.IsNullOrWhiteSpace(text))
            return false;

        // The number is scanned by CssLengthParser's scanner, the one this package already agrees
        // with about the CSS <number> grammar (CSS Syntax 3 §4.3.12): an exponent belongs to the
        // number (1e2px is 100px) and a bare trailing dot does not (1.px is not a length). Only
        // splitting the unit off the end is this parser's own work.
        var input = text.Trim();
        if (!CssLengthParser.TryScanCssNumber(input, out var numberEnd) ||
            !double.TryParse(input.AsSpan(0, numberEnd), NumberStyles.Float, CultureInfo.InvariantCulture, out var number))
        {
            return false;
        }

        var suffix = input[numberEnd..];
        var unit = ParseUnit(suffix);
        if (unit == CssUnit.Unknown)
            return false;

        value = new CssNumericValue(number, unit);
        return true;
    }

    /// <summary>
    /// Evaluates a math function of CSS Values 4 §10 — <c>calc()</c>, <c>min()</c>, <c>max()</c> or
    /// <c>clamp()</c> — that comes out the same wherever it is used. That is one over plain numbers, and
    /// one with a single unit, which its value then has: <c>calc(14% + 10%)</c> is <c>24%</c> and
    /// <c>calc(.25rem * 6)</c> is <c>1.5rem</c>. False for any other, for one that has no finite value,
    /// and for what is no math function.
    /// </summary>
    /// <remarks>Angles come out in degrees and times in seconds, whatever they are written in.</remarks>
    public static bool TryCalculate(string? text, out CssNumericValue value)
    {
        value = default;
        var units = new OneUnit();
        if (!CssCalculation<OneUnit>.TryEvaluateFunction(text, units, out var result) || !double.IsFinite(result.Value))
            return false;

        // What a percentage is of can be negative, as it can for background-position, and then the
        // greater of two percentages is the lesser value.
        if (units.Unit == CssUnit.Percent && HasComparison(text!))
            return false;

        value = new CssNumericValue(result.Value, units.Unit);
        return true;
    }

    private static bool HasComparison(string text) =>
        text.Contains("min(", StringComparison.OrdinalIgnoreCase) ||
        text.Contains("max(", StringComparison.OrdinalIgnoreCase) ||
        text.Contains("clamp(", StringComparison.OrdinalIgnoreCase);

    /// <summary>Takes whichever unit comes first, and no other.</summary>
    private sealed class OneUnit : ICssUnits
    {
        /// <summary>The unit that all values are in, or <see cref="CssUnit.None"/> without any.</summary>
        public CssUnit Unit { get; private set; }

        public bool TryResolve(double number, ReadOnlySpan<char> unit, out double value)
        {
            (var resolved, value) = ParseUnit(unit.ToString()) switch
            {
                CssUnit.Grad => (CssUnit.Deg, number * 0.9),
                CssUnit.Rad => (CssUnit.Deg, number * 180 / Math.PI),
                CssUnit.Turn => (CssUnit.Deg, number * 360),
                CssUnit.Ms => (CssUnit.S, number / 1000),
                var other => (other, number),
            };

            if (Unit == CssUnit.None)
                Unit = resolved;

            // Nothing can be calculated in fr: it is a share of what is left over.
            return resolved == Unit && resolved is not (CssUnit.Fr or CssUnit.Unknown);
        }
    }

    public static bool TryParseColor(string? text, out CssColor color)
    {
        color = default;
        if (string.IsNullOrWhiteSpace(text))
            return false;

        var input = text.Trim();
        if (NamedColors.TryGetValue(input, out color))
            return true;

        if (input[0] == '#')
            return TryParseHexColor(input, out color);
        if (StartsFunction(input, "rgb"))
            return TryParseRgbColor(input, out color);
        if (StartsFunction(input, "rgba"))
            return TryParseRgbColor(input, out color);
        if (StartsFunction(input, "hsl") || StartsFunction(input, "hsla"))
            return TryParseHslColor(input, out color);
        // CSS Color 5: contrast-color(<color>) resolves to black or white, so it is an absolute
        // colour once its argument parses (WPT issue #1491 problem 6).
        if (StartsFunction(input, "contrast-color"))
            return CssContrastColor.TryResolve(input, out color);
        // CSS Color 4 §6 system colours (Canvas, ButtonFace, …) are <color> keywords too.
        if (CssSystemColors.TryResolve(input, out color))
            return true;

        return false;
    }

    private static CssUnit ParseUnit(string suffix) => suffix.ToLowerInvariant() switch
    {
        "" => CssUnit.None,
        "%" => CssUnit.Percent,
        "px" => CssUnit.Px,
        "em" => CssUnit.Em,
        "rem" => CssUnit.Rem,
        "ex" => CssUnit.Ex,
        "ch" => CssUnit.Ch,
        "ic" => CssUnit.Ic,
        "lh" => CssUnit.Lh,
        "rlh" => CssUnit.Rlh,
        "vw" => CssUnit.Vw,
        "vh" => CssUnit.Vh,
        "vmin" => CssUnit.Vmin,
        "vmax" => CssUnit.Vmax,
        "cm" => CssUnit.Cm,
        "mm" => CssUnit.Mm,
        "q" => CssUnit.Q,
        "in" => CssUnit.In,
        "pt" => CssUnit.Pt,
        "pc" => CssUnit.Pc,
        "deg" => CssUnit.Deg,
        "grad" => CssUnit.Grad,
        "rad" => CssUnit.Rad,
        "turn" => CssUnit.Turn,
        "s" => CssUnit.S,
        "ms" => CssUnit.Ms,
        "fr" => CssUnit.Fr,
        _ => CssUnit.Unknown,
    };

    private static bool TryParseHexColor(string input, out CssColor color)
    {
        color = default;
        var hex = input.AsSpan(1);
        if (hex.Length is not (3 or 4 or 6 or 8))
            return false;

        Span<byte> channels = [0, 0, 0, 255];
        var shortForm = hex.Length is 3 or 4;
        var channelCount = hex.Length is 4 or 8 ? 4 : 3;
        for (var index = 0; index < channelCount; index++)
        {
            var part = shortForm ? hex.Slice(index, 1) : hex.Slice(index * 2, 2);
            if (!byte.TryParse(part, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var parsed))
                return false;
            channels[index] = shortForm ? (byte)((parsed << 4) | parsed) : parsed;
        }

        color = new CssColor(channels[0], channels[1], channels[2], channels[3]);
        return true;
    }

    private static bool TryParseRgbColor(string input, out CssColor color)
    {
        color = default;
        if (!TryGetFunctionBody(input, out var body))
            return false;

        var normalized = body.Replace("/", ",", StringComparison.Ordinal);
        var parts = normalized.Contains(',')
            ? normalized.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
            : normalized.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length is not (3 or 4))
            return false;

        if (!TryParseRgbChannel(parts[0], out var red) ||
            !TryParseRgbChannel(parts[1], out var green) ||
            !TryParseRgbChannel(parts[2], out var blue))
        {
            return false;
        }

        byte alpha = 255;
        if (parts.Length == 4 && !TryParseAlpha(parts[3], out alpha))
            return false;

        color = new CssColor(red, green, blue, alpha);
        return true;
    }

    private static bool TryParseHslColor(string input, out CssColor color)
    {
        color = default;
        if (!TryGetFunctionBody(input, out var body))
            return false;

        var normalized = body.Replace("/", ",", StringComparison.Ordinal);
        var parts = normalized.Contains(',')
            ? normalized.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
            : normalized.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length is not (3 or 4) ||
            !TryParseHue(parts[0], out var hue) ||
            !TryParsePercentage(parts[1], out var saturation) ||
            !TryParsePercentage(parts[2], out var lightness))
        {
            return false;
        }

        byte alpha = 255;
        if (parts.Length == 4 && !TryParseAlpha(parts[3], out alpha))
            return false;

        var chroma = (1 - Math.Abs((2 * lightness) - 1)) * saturation;
        var segment = hue / 60d;
        var x = chroma * (1 - Math.Abs((segment % 2) - 1));
        var (r, g, b) = segment switch
        {
            < 1 => (chroma, x, 0d),
            < 2 => (x, chroma, 0d),
            < 3 => (0d, chroma, x),
            < 4 => (0d, x, chroma),
            < 5 => (x, 0d, chroma),
            _ => (chroma, 0d, x),
        };
        var m = lightness - (chroma / 2);
        color = new CssColor(ToByte(r + m), ToByte(g + m), ToByte(b + m), alpha);
        return true;
    }

    private static bool TryParseRgbChannel(string text, out byte value)
    {
        value = 0;
        if (text.EndsWith('%') &&
            double.TryParse(text.AsSpan(0, text.Length - 1), NumberStyles.Float, CultureInfo.InvariantCulture, out var percent))
        {
            value = ToByte(Math.Clamp(percent, 0, 100) / 100d);
            return true;
        }

        if (!double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var number))
            return false;
        value = (byte)Math.Round(Math.Clamp(number, 0, 255));
        return true;
    }

    private static bool TryParseAlpha(string text, out byte value)
    {
        value = 255;
        if (text.EndsWith('%') &&
            double.TryParse(text.AsSpan(0, text.Length - 1), NumberStyles.Float, CultureInfo.InvariantCulture, out var percent))
        {
            value = ToByte(Math.Clamp(percent, 0, 100) / 100d);
            return true;
        }

        if (!double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var number))
            return false;
        value = number <= 1 ? ToByte(Math.Clamp(number, 0, 1)) : (byte)Math.Round(Math.Clamp(number, 0, 255));
        return true;
    }

    private static bool TryParseHue(string text, out double hue)
    {
        hue = 0;
        var value = Parse(text);
        if (value.Numeric is not { } numeric)
            return false;

        hue = numeric.Unit switch
        {
            CssUnit.None or CssUnit.Deg => numeric.Number,
            CssUnit.Grad => numeric.Number * 0.9,
            CssUnit.Rad => numeric.Number * (180d / Math.PI),
            CssUnit.Turn => numeric.Number * 360d,
            _ => double.NaN,
        };
        if (double.IsNaN(hue))
            return false;
        hue = ((hue % 360) + 360) % 360;
        return true;
    }

    private static bool TryParsePercentage(string text, out double value)
    {
        value = 0;
        if (!TryParseNumeric(text, out var numeric) || numeric.Unit != CssUnit.Percent)
            return false;
        value = Math.Clamp(numeric.Number / 100d, 0, 1);
        return true;
    }

    private static bool TryGetFunctionBody(string input, out string body)
    {
        body = string.Empty;
        var open = input.IndexOf('(');
        if (open <= 0 || input[^1] != ')')
            return false;
        body = input[(open + 1)..^1].Trim();
        return true;
    }

    private static bool StartsFunction(string value, string name) =>
        value.StartsWith(name + "(", StringComparison.OrdinalIgnoreCase) && value.EndsWith(')');

    private static byte ToByte(double normalized) =>
        (byte)Math.Round(Math.Clamp(normalized, 0, 1) * 255);
}
