namespace Broiler.CSS.Tests;

/// <summary>
/// <see cref="CssValueParser.TryCalculate"/> evaluates a math function (CSS Values 4 §10) that needs
/// nothing but its own text for that. The style engine passes the outcome on in the function's place.
/// </summary>
public sealed class CssValueCalculationTests
{
    [Theory]
    [InlineData("calc(1 / 2)", 0.5)]
    [InlineData("calc(1.25*1.25)", 1.5625)]
    [InlineData("calc((2 + 1) * calc(2))", 6)]
    [InlineData("min(2, 3)", 2)]
    [InlineData("MAX(2, 3)", 3)]
    [InlineData("clamp(1, 5, 3)", 3)]
    [InlineData(" calc(1 - 2) ", -1)]
    public void A_Function_Over_Numbers_Is_A_Number(string text, double expected)
    {
        Assert.True(CssValueParser.TryCalculate(text, out var value));
        Assert.Equal(CssUnit.None, value.Unit);
        Assert.Equal(expected, value.Number, 12);
    }

    [Theory]
    [InlineData("calc(14% + 10%)", 24, CssUnit.Percent)]
    [InlineData("calc(100% / 4)", 25, CssUnit.Percent)]
    [InlineData("calc(.25rem * 6)", 1.5, CssUnit.Rem)]
    [InlineData("max(1em, 2EM)", 2, CssUnit.Em)]
    [InlineData("calc(0 * 2px - 4px)", -4, CssUnit.Px)]
    // An angle comes out in degrees and a time in seconds.
    [InlineData("calc(221deg - 5deg)", 216, CssUnit.Deg)]
    [InlineData("calc(1turn - 90deg)", 270, CssUnit.Deg)]
    [InlineData("calc(100grad * 2)", 180, CssUnit.Deg)]
    [InlineData("calc(3.141592653589793rad / 2)", 90, CssUnit.Deg)]
    [InlineData("calc(1s + 200ms)", 1.2, CssUnit.S)]
    [InlineData("calc(-8 / 8 * 800ms)", -0.8, CssUnit.S)]
    public void A_Function_With_One_Unit_Has_That_Unit(string text, double expected, CssUnit unit)
    {
        Assert.True(CssValueParser.TryCalculate(text, out var value));
        Assert.Equal(unit, value.Unit);
        Assert.Equal(expected, value.Number, 12);
    }

    [Theory]
    // What these are depends on the element, its containing block or the viewport.
    [InlineData("calc(100% - 20px)")]
    [InlineData("calc(2rem - 8px)")]
    // The greater of two percentages is the lesser value if they are of something negative.
    [InlineData("max(10%, 20%)")]
    [InlineData("calc(CLAMP(0%, 10%, 20%) + 5%)")]
    // No value has two kinds of unit, is an area, or can be calculated in a unit that is none here.
    [InlineData("min(1, 2px)")]
    [InlineData("calc(1deg + 1s)")]
    [InlineData("calc(10px * 2px)")]
    [InlineData("calc(1fr * 2)")]
    [InlineData("calc(2foo)")]
    // No value, or none that can be written.
    [InlineData("calc(1 / 0)")]
    [InlineData("calc(1e999)")]
    [InlineData("calc(0 * 1e999)")]
    // No math function, or not only one.
    [InlineData("2")]
    [InlineData("1 / 2")]
    [InlineData("(1 / 2)")]
    [InlineData("calc(1) 2")]
    [InlineData("calc(1) + calc(2)")]
    [InlineData("2 * calc(1)")]
    [InlineData("scale(2)")]
    [InlineData("calc(r * 2)")]
    [InlineData("calc()")]
    [InlineData("calc(1")]
    [InlineData("calc")]
    [InlineData(" ")]
    [InlineData("")]
    [InlineData(null)]
    public void Anything_Else_Is_Not_Calculated(string? text)
    {
        Assert.False(CssValueParser.TryCalculate(text, out var value));
        Assert.Equal(default, value);
    }

    [Theory]
    [InlineData(0.5, CssUnit.None, "0.5")]
    [InlineData(-24, CssUnit.Percent, "-24%")]
    [InlineData(1.5, CssUnit.Rem, "1.5rem")]
    [InlineData(1e15, CssUnit.Px, "1000000000000000px")]
    // Not 0.30000000000000004, but with more digits than a float has.
    [InlineData(0.1 + 0.2, CssUnit.S, "0.3s")]
    [InlineData(100.0 / 3, CssUnit.Percent, "33.3333333333%")]
    // A 0 has no sign, nor has what is written as one.
    [InlineData(-0.0, CssUnit.None, "0")]
    [InlineData(-1e-12, CssUnit.Deg, "0deg")]
    public void A_Value_Is_Written_As_In_A_Style_Sheet(double number, CssUnit unit, string expected) =>
        Assert.Equal(expected, new CssNumericValue(number, unit).ToCssString());
}
