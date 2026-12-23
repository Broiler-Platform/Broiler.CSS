using System;
using System.Buffers;
using System.Collections.Generic;
using System.Text;

namespace Broiler.CSS.Dom;

// Calculations for the cascade/computed-style engine. A math function computes to what it comes out as
// (CSS Values 4 §10.11), so who reads a style finds `opacity: 0.5` where the sheet says
// `opacity: calc(1 / 2)`, and `gap: 1rem` for `gap: calc(.25rem * 4)`. Layout evaluates a function only
// for some lengths, and the colour parsers for none of their arguments. One that mixes units, such as
// `calc(100% - 20px)`, depends on where it is used, and is left to them.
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

        /// <summary>The nearest of these numbers, where halves go up: 2.5 is 3 and -2.5 is -2.</summary>
        public double Fit(double number) => Math.Clamp(IsInteger ? Math.Floor(number + 0.5) : number, Least, Greatest);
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
    /// The <paramref name="value"/> of <paramref name="property"/> with what each math function comes out
    /// as in its place, if that is the same wherever it is used. A plain number needs a place where one
    /// can stand, as it would be a length or an angle elsewhere if it is 0.
    /// </summary>
    /// <remarks>
    /// What a function comes out as is a whole token. A function needs no white space next to it, and minifiers
    /// leave it out, so it goes in here: <c>calc(1px + 1px)3px</c> is <c>2px 3px</c>.
    /// </remarks>
    private static string Calculate(string property, string value)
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
                if (name.ToLowerInvariant() is not ("calc" or "min" or "max" or "clamp" or "url"))
                {
                    outer.Push(range);
                    range = NumbersOfFunction(name);
                    continue;
                }

                // Whatever is in a math function is part of its calculation, and none of its own. In a url it is
                // part of the address.
                var end = CssSyntax.FindMatching(value, index, '(', ')');
                if (end < 0)
                    break;

                if (CssValueParser.TryCalculate(value[start..(end + 1)], out var calculated) &&
                    (calculated.Unit != CssUnit.None || range is not null))
                {
                    if (calculated.Unit == CssUnit.None)
                        calculated = calculated with { Number = range!.Value.Fit(calculated.Number) };

                    result ??= new StringBuilder(value.Length);
                    result.Append(value, copied, start - copied);
                    copied = end + 1;

                    // The function needed no white space around it, and the value does where it would be read as one
                    // with what it touches. CSS takes `2` and `.5` for 2.5, and `+` and `2px` for a valid length. Layout
                    // splits what it gets at white space alone, where `25%3px`, `2px#f00` and `url(a)2px` are one part.
                    if (result.Length > 0 && result[^1] is '+' or '.' or '%' or ')')
                        result.Append(' ');
                    result.Append(calculated.ToCssString());
                    if (copied < value.Length && (CssSyntax.IsNameCharacter(value[copied]) ||
                        value[copied] is '\\' or '.' or '+' or '%' or '#' or '"' or '\''))
                    {
                        result.Append(' ');
                    }
                }

                index = end;
            }
        }

        return result is null ? value : result.Append(value, copied, value.Length - copied).ToString();
    }
}
