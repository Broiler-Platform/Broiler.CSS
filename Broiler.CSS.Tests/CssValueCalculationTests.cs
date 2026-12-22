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
    // A length comes out differently from one element to the next, or could.
    [InlineData("calc(10px / 2)")]
    [InlineData("calc(1em)")]
    [InlineData("min(1, 2px)")]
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
}
