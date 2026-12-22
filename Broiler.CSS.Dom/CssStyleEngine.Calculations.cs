using System;
using System.Buffers;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace Broiler.CSS.Dom;

// Calculated numbers for the cascade/computed-style engine. A math function computes to the number it
// comes out as (CSS Values 4 §10.11), so who reads a style finds `opacity: 0.5` where the sheet says
// `opacity: calc(1 / 2)`. Layout reads a number as a number and took no notice of a function there.
public sealed partial class CssStyleEngine
{
    /// <summary>The numbers that can stand somewhere. A calculated one is rounded if it has to be an
    /// integer, and kept in the range (CSS Values 4 §10.12), where one written out is invalid.</summary>
    private readonly record struct NumberRange(double Least, double Greatest, bool IsInteger = false)
    {
        public static readonly NumberRange Any = new(double.NegativeInfinity, double.PositiveInfinity);
        public static readonly NumberRange NotNegative = new(0, double.PositiveInfinity);
        public static readonly NumberRange Fraction = new(0, 1);
        public static readonly NumberRange Weight = new(1, 1000, IsInteger: true); // No other weights are modelled.
        public static readonly NumberRange Integer = new(int.MinValue, int.MaxValue, IsInteger: true);
        public static readonly NumberRange Count = new(1, int.MaxValue, IsInteger: true);
    }

    /// <summary>
    /// The numbers <paramref name="property"/> takes, with Chromium's range for them. Null when it takes
    /// none: <c>margin-top: calc(-1 * 0)</c> is invalid, although <c>margin-top: 0</c> is not.
    /// </summary>
    private static NumberRange? NumbersOfProperty(string property) => property.ToLowerInvariant() switch
    {
        "opacity" or "fill-opacity" or "stroke-opacity" or "stop-opacity" or "flood-opacity"
            or "shape-image-threshold" => NumberRange.Fraction,
        "line-height" or "font" or "flex" or "flex-grow" or "flex-shrink" or "aspect-ratio" or "zoom"
            or "animation" or "animation-iteration-count" or "tab-size" or "font-size-adjust"
            or "border-image-slice" or "border-image-width" or "border-image-outset"
            or "stroke-width" or "stroke-miterlimit" or "stroke-dasharray" => NumberRange.NotNegative,
        "scale" or "stroke-dashoffset" => NumberRange.Any,
        "font-weight" => NumberRange.Weight,
        "z-index" or "order" or "counter-increment" or "counter-reset" or "counter-set"
            or "grid-area" or "grid-row" or "grid-row-start" or "grid-row-end"
            or "grid-column" or "grid-column-start" or "grid-column-end" => NumberRange.Integer,
        "columns" or "column-count" or "orphans" or "widows" or "max-lines" or "line-clamp"
            or "-webkit-line-clamp" => NumberRange.Count,
        _ => null,
    };

    /// <summary>The numbers <paramref name="function"/> takes as an argument, or null when it takes none.</summary>
    private static NumberRange? NumbersOfFunction(string function) => function.ToLowerInvariant() switch
    {
        "scale" or "scalex" or "scaley" or "scalez" or "scale3d" or "matrix" or "matrix3d" or "rotate3d"
            or "rgb" or "rgba" or "hsl" or "hsla" or "hwb" or "lab" or "lch" or "oklab" or "oklch" or "color"
            or "cubic-bezier" or "linear" => NumberRange.Any,
        "brightness" or "contrast" or "grayscale" or "invert" or "opacity" or "saturate" or "sepia" =>
            NumberRange.NotNegative,
        "repeat" or "steps" => NumberRange.Count,
        _ => null,
    };

    private static readonly SearchValues<string> MathFunctionStarts =
        SearchValues.Create(["calc(", "min(", "max(", "clamp("], StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// The <paramref name="value"/> of <paramref name="property"/> with each math function that comes out
    /// as a number replaced by it, where a number can stand.
    /// </summary>
    private static string CalculateNumbers(string property, string value)
    {
        // Few values have one, and this is asked of every declaration of every element.
        if (!value.AsSpan().ContainsAny(MathFunctionStarts))
            return value;

        StringBuilder? result = null;
        var copied = 0;
        var range = NumbersOfProperty(property);
        var outer = new Stack<NumberRange?>();
        var quote = '\0';

        for (var index = 0; index < value.Length; index++)
        {
            var character = value[index];
            if (character == '\\')
            {
                index++;
            }
            else if (quote != '\0')
            {
                if (character == quote)
                    quote = '\0';
            }
            else if (character is '"' or '\'')
            {
                quote = character;
            }
            else if (character == ')')
            {
                outer.TryPop(out range);
            }
            else if (character == '(')
            {
                var start = index;
                while (start > copied && CssSyntax.IsNameCharacter(value[start - 1]))
                    start--;

                var name = value[start..index];
                if (name.ToLowerInvariant() is not ("calc" or "min" or "max" or "clamp"))
                {
                    outer.Push(range);
                    range = NumbersOfFunction(name);
                    continue;
                }

                // Whatever is in a math function is part of its calculation, and none of its own.
                var end = FindMatchingClosingParen(value, index);
                if (end < 0)
                    break;

                if (range is { } numbers && CssValueParser.TryCalculate(value[start..(end + 1)], out var number))
                {
                    (result ??= new StringBuilder(value.Length))
                        .Append(value, copied, start - copied)
                        .Append(FormatNumber(number.Number, numbers));
                    copied = end + 1;
                }

                index = end;
            }
        }

        return result is null ? value : result.Append(value, copied, value.Length - copied).ToString();
    }

    private static string FormatNumber(double number, NumberRange range)
    {
        // Halves go up, so 2.5 is 3 and -2.5 is -2.
        if (range.IsInteger)
            number = Math.Floor(number + 0.5);

        // The sum makes a 0 of a -0. Ten digits are more than a float holds, and leave out the last ones
        // of 0.1 + 0.2.
        return (Math.Clamp(number, range.Least, range.Greatest) + 0.0).ToString("0.##########", CultureInfo.InvariantCulture);
    }
}
