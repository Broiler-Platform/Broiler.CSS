namespace Broiler.CSS.Tests;

/// <summary>
/// <see cref="CssLengthParser.IsLengthPercentage"/>: what a declaration can have for a length or a percentage.
/// </summary>
/// <remarks>
/// The answers are those of <c>CSS.supports("left", value)</c> in Chromium 159. <see cref="CssLengthExpressionTests"/>
/// is about another question, what a length comes out as. The parser finds one in <c>calc(100%-10px)</c>, which is
/// not valid, and none in <c>round(up, 50%, 10px)</c>, which is.
/// </remarks>
public sealed class CssLengthPercentageTests
{
    [Theory]
    // A number with a unit, or a 0.
    [InlineData("10px", true)]
    [InlineData(" -1.5E1Px ", true)]
    [InlineData("+.5rem", true)]
    [InlineData("50%", true)]
    [InlineData("100dvh", true)]
    [InlineData("0", true)]
    [InlineData("-0.0", true)]
    [InlineData("0e5", true)]
    [InlineData("10", false)]
    [InlineData("1e-3", false)]
    [InlineData("10xp", false)]
    [InlineData("10pxx", false)]
    [InlineData("10px2", false)]
    [InlineData("1.px", false)]
    [InlineData("1,5px", false)]
    [InlineData("10deg", false)]
    [InlineData("1fr", false)]
    [InlineData("px", false)]
    [InlineData("%", false)]
    [InlineData("", false)]
    // Units that take a container or a font to resolve.
    [InlineData("10cqw", true)]
    [InlineData("1.5CQMIN", true)]
    [InlineData("2rcap", true)]
    [InlineData("1ric", true)]
    // One value, and a sum only in a function.
    [InlineData("10 px", false)]
    [InlineData("50 %", false)]
    [InlineData("10px 20px", false)]
    [InlineData("10px/2", false)]
    [InlineData("10px + 5px", false)]
    [InlineData("100% - 10px", false)]
    [InlineData("(10px)", false)]
    [InlineData("calc(1px)calc(1px)", false)]
    [InlineData("calc(1px))", false)]
    [InlineData("calc (1px)", false)]
    [InlineData("pi", false)]
    public void A_Dimension(string value, bool expected) =>
        Assert.Equal(expected, CssLengthParser.IsLengthPercentage(value));

    [Theory]
    // A plus and a minus need white space on both sides, and the other operators none.
    [InlineData("calc(100% - 10px)", true)]
    [InlineData("calc(100%\t-\n10px)", true)]
    [InlineData("calc(100% + -10px)", true)]
    [InlineData("calc( (100% - 10px)/3 )", true)]
    [InlineData("calc(2*-10px)", true)]
    [InlineData("calc(1e-1px + 1px)", true)]
    [InlineData("calc(100%-10px)", false)]
    [InlineData("calc(100% -10px)", false)]
    [InlineData("calc(100%- 10px)", false)]
    [InlineData("calc(10px-5px)", false)]
    [InlineData("calc(100% -(10px))", false)]
    [InlineData("calc((100%) -(10px))", false)]
    [InlineData("calc(100%\u00A0- 10px)", false)]
    [InlineData("calc(100% - 10 px)", false)]
    // Something is missing.
    [InlineData("calc()", false)]
    [InlineData("calc( )", false)]
    [InlineData("calc(100% - )", false)]
    [InlineData("calc(- 10px)", false)]
    [InlineData("calc(-(10px))", false)]
    [InlineData("calc(10px 20px)", false)]
    [InlineData("calc(10px, 20px)", false)]
    // What is added has to be of one type.
    [InlineData("calc(1cqw + 1px)", true)]
    [InlineData("calc(1px + 0px)", true)]
    [InlineData("calc(100% - 0)", false)]
    [InlineData("calc(1cqw + 0)", false)]
    [InlineData("calc(10px + 5deg)", false)]
    [InlineData("calc(1px + 1fr)", false)]
    [InlineData("calc(100% - auto)", false)]
    // And in the end it has to be a length. 100vw / 1px is a number, and so is what is left of any other unit.
    [InlineData("calc((100vw - 320px) / 880px * 100px)", true)]
    [InlineData("calc(10px * 20px / 1em)", true)]
    [InlineData("calc(100% / 1px * 1em)", true)]
    [InlineData("calc(1px * (1s / 1ms))", true)]
    [InlineData("calc(1px * 90deg / 1turn)", true)]
    [InlineData("calc(1px * 1khz / 1hz * 1x / 1dpi)", true)]
    [InlineData("calc(1px / 0)", true)]
    [InlineData("calc(0)", false)]
    [InlineData("calc(2 * 3)", false)]
    [InlineData("calc(10px * 2px)", false)]
    [InlineData("calc(10px / 2px)", false)]
    [InlineData("calc(1 / 1px)", false)]
    [InlineData("calc(1px * 1s)", false)]
    [InlineData("calc(1px * 1khz)", false)]
    [InlineData("calc(1px * 1dpi)", false)]
    [InlineData("calc(1px * 1deg / 1s)", false)]
    [InlineData("calc(10px + 5px / 1px)", false)]
    // Some numbers have a name.
    [InlineData("calc(1px * pi)", true)]
    [InlineData("calc(1px * E)", true)]
    [InlineData("calc(infinity * 1px)", true)]
    [InlineData("calc(-infinity * 1px)", true)]
    [InlineData("calc(1px * NaN)", true)]
    [InlineData("calc(1px + pi)", false)]
    [InlineData("calc(1px * -pi)", false)]
    [InlineData("calc(1px * phi)", false)]
    public void A_Calculation(string value, bool expected) =>
        Assert.Equal(expected, CssLengthParser.IsLengthPercentage(value));

    [Theory]
    // The arguments have one type, and mostly it is that of the result as well.
    [InlineData("min(10px)", true)]
    [InlineData("MIN(10px,50%, 3cqw)", true)]
    [InlineData("max(calc(100% - 10px), min(5px, 1em))", true)]
    [InlineData("hypot(3px, 4px)", true)]
    [InlineData("clamp(1px, 50%, 3px)", true)]
    [InlineData("mod(10px, 3px)", true)]
    [InlineData("rem(10px, 3px)", true)]
    [InlineData("abs(-5px)", true)]
    [InlineData("-webkit-calc(100% - -webkit-calc(1px + 1px))", true)]
    [InlineData("min()", false)]
    [InlineData("min(10px,)", false)]
    [InlineData("min(0, 10px)", false)]
    [InlineData("max(1, 2)", false)]
    [InlineData("clamp(1px, 2px)", false)]
    [InlineData("clamp(1px, 2px, 3px, 4px)", false)]
    [InlineData("mod(10px)", false)]
    [InlineData("mod(10px, 3)", false)]
    [InlineData("abs(-5)", false)]
    [InlineData("-moz-calc(100% - 10px)", false)]
    // A bound can be missing, but not the value.
    [InlineData("clamp(none, 50%, 3px)", true)]
    [InlineData("clamp(1px, 50%, none)", true)]
    [InlineData("clamp(1px, none, 3px)", false)]
    [InlineData("min(none, 3px)", false)]
    // Only a number is rounded to 1 if nothing else is said.
    [InlineData("round(10px, 3px)", true)]
    [InlineData("round(to-zero, 10px, 3px)", true)]
    [InlineData("round( nearest , 10px, 3px)", true)]
    [InlineData("round(down, 10px, 3px)", true)]
    [InlineData("calc(round(1.5) * 1px)", true)]
    [InlineData("round(10px)", false)]
    [InlineData("round(up, 10px)", false)]
    [InlineData("round(upwards, 10px, 3px)", false)]
    [InlineData("round(up)", false)]
    [InlineData("round(up 10px, 3px)", false)]
    [InlineData("round(10px, 3px, 1px)", false)]
    // These are numbers and angles.
    [InlineData("calc(1px * sign(-5cqw))", true)]
    [InlineData("calc(1px * sin(30deg) * cos(1) * tan(1turn))", true)]
    [InlineData("calc(1px * sin(asin(1) + atan2(1px, 2em)))", true)]
    [InlineData("calc(1px * pow(2, 3) * sqrt(2) * exp(1) * log(8, 2) * log(2))", true)]
    [InlineData("calc(1px * progress(5s, 0s, 10s))", true)]
    [InlineData("calc(1px * sibling-index() / sibling-count())", true)]
    [InlineData("sign(5px)", false)]
    [InlineData("calc(1px * sin(1px))", false)]
    [InlineData("calc(1px * sin(1, 2))", false)]
    [InlineData("calc(1px * log(8, 2, 1))", false)]
    [InlineData("calc(1px * asin(1))", false)]
    [InlineData("calc(1px * sin(asin(1deg)))", false)]
    [InlineData("calc(1px * atan2(1px, 2))", false)]
    [InlineData("calc(1px * atan2(1, 2))", false)]
    [InlineData("calc(1px * pow(2px, 3))", false)]
    [InlineData("calc(1px * sqrt(2px))", false)]
    [InlineData("calc(1px * sibling-index(1))", false)]
    // What is not looked into.
    [InlineData("anchor-size()", true)]
    [InlineData("calc(anchor-size(--a width, 10px) / 2 + 10px)", true)]
    [InlineData("anchor-size(width) 10px", false)]
    [InlineData("random(1px, 2px)", true)]
    [InlineData("random(--a, 1px, 2px, 1px)", true)]
    [InlineData("random(calc(1px), 2px)", true)]
    [InlineData("calc(1px * random(pi, 4))", true)]
    [InlineData("random(1, 2)", false)]
    [InlineData("random(1px)", false)]
    // What it is shows only when it is substituted.
    [InlineData("var(--w)", true)]
    [InlineData("calc(100% - env(safe-area-inset-top))", true)]
    [InlineData("attr(data-w type(<length>), 10px)", true)]
    [InlineData("calc(100% - attr(data-w px))", true)]
    [InlineData("if(style(--x): 10px; else: 20px)", true)]
    [InlineData("--foo(1px)", true)]
    // There is no such function, not in a calculation either.
    [InlineData("foo(10px)", false)]
    [InlineData("calc(100% - foo(10px))", false)]
    [InlineData("calc(100% - constant(safe-area-inset-top))", false)]
    [InlineData("fit-content(10px)", false)]
    [InlineData("url(a.png)", false)]
    public void A_Function(string value, bool expected) =>
        Assert.Equal(expected, CssLengthParser.IsLengthPercentage(value));

    /// <summary>
    /// A hundred levels are the limit in Chromium too. Without one, a page could end the process with some
    /// thousands of them.
    /// </summary>
    [Theory]
    [InlineData("calc(")]
    [InlineData("calc(1px + ")]
    [InlineData("min(9px, ")]
    [InlineData("round(up, 9px, ")]
    public void Functions_Nest_A_Hundred_Levels_Deep(string open)
    {
        bool IsNested(int levels) => CssLengthParser.IsLengthPercentage(
            string.Concat(Enumerable.Repeat(open, levels)) + "1px" + new string(')', levels));

        Assert.True(IsNested(100));
        Assert.False(IsNested(101));
        Assert.False(IsNested(100_000));
    }

    /// <summary>One next to the other they are no levels.</summary>
    [Fact]
    public void A_Sum_Can_Have_Any_Number_Of_Functions() =>
        Assert.True(CssLengthParser.IsLengthPercentage(
            "calc(" + string.Join(" + ", Enumerable.Repeat("(1px) + abs(1px)", 1000)) + ")"));
}
