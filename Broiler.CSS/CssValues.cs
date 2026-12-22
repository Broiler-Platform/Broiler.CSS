using System;
using System.Globalization;

namespace Broiler.CSS;

public enum CssUnit
{
    None,
    Percent,
    Px,
    Em,
    Rem,
    Ex,
    Ch,
    Ic,
    Lh,
    Rlh,
    Vw,
    Vh,
    Vmin,
    Vmax,
    // CSS Values 4 §6.1.4: the logical viewport units, resolved against the
    // root element's writing mode (vi = inline axis, vb = block axis).
    Vi,
    Vb,
    Cm,
    Mm,
    Q,
    In,
    Pt,
    Pc,
    Deg,
    Grad,
    Rad,
    Turn,
    S,
    Ms,
    Fr,
    Unknown,
}

public readonly record struct CssNumericValue(double Number, CssUnit Unit)
{
    public bool IsPercentage => Unit == CssUnit.Percent;

    /// <summary>The value as a style sheet writes it, with ten decimals at most.</summary>
    /// <remarks>
    /// That is more than a float has, and leaves out the last ones of <c>0.1 + 0.2</c>. A negative 0 is
    /// written without its sign.
    /// </remarks>
    public string ToCssString()
    {
        var number = (Math.Round(Number, 10) + 0.0).ToString("0.##########", CultureInfo.InvariantCulture);
        return Unit switch
        {
            CssUnit.None => number,
            CssUnit.Percent => $"{number}%",
            _ => number + Unit.ToString().ToLowerInvariant(),
        };
    }
}

public readonly record struct CssColor(byte Red, byte Green, byte Blue, byte Alpha = 255)
{
    public string ToCssString() =>
        Alpha == 255
            ? $"rgb({Red}, {Green}, {Blue})"
            : string.Create(
                CultureInfo.InvariantCulture,
                $"rgba({Red}, {Green}, {Blue}, {Alpha / 255d:0.###})");
}

public sealed class CssValue(string text, CssNumericValue? numeric = null)
{
    public string Text { get; } = text;

    public CssNumericValue? Numeric { get; } = numeric;
}
