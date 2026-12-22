namespace Broiler.CSS.Tests;

/// <summary>
/// The math functions of CSS Values 4 §10 through both entry points of <see cref="CssLengthParser"/>:
/// <c>ParseLength</c>, which layout sizes boxes with, and <see cref="CssLengthParser.ParseToPixels"/>,
/// which the style engine reads media queries and shorthands with.
/// <para>
/// REGRESSION GUARD: the two had an evaluator each, and each lacked something the other knew.
/// <c>ParseLength</c> could not add numbers, so <c>calc(1rem * calc(1 - 0))</c>, the gap that
/// Tailwind's <c>space-x-4</c> leaves between boxes, was 0. <c>ParseToPixels</c> knew no function
/// inside another, so <c>calc(min(10px, 20px))</c> was no length.
/// </para>
/// </summary>
/// <remarks>
/// The expected lengths are the ones Chromium computes for the <c>left</c> of a box in a 400px
/// container, at a font size of 16px and in a viewport of 800 by 600, and what is no length here is a
/// declaration it drops. Where this parser takes more than Chromium does, the test says so.
/// </remarks>
public sealed class CssLengthExpressionTests
{
    private static double Parse(string value, string? defaultUnit = null)
    {
        CssLengthParser.SetViewportSize(800, 600);
        return CssLengthParser.ParseLength(value, hundredPercent: 400, emFactor: 16, defaultUnit);
    }

    private static double ToPixels(string value) => CssLengthParser.ParseToPixels(value, 800, 600);

    [Theory]
    // Numbers are added, compared and nested like lengths, as long as the outcome is a length.
    [InlineData("calc(1rem * calc(1 - 0))", 16)]
    [InlineData("calc(10px * (1 + 2))", 30)]
    [InlineData("calc((1 + 2) * (10px - 4px))", 18)]
    [InlineData("calc(90px / (2 + 1))", 30)]
    [InlineData("calc(min(2, 3) * 10px)", 20)]
    [InlineData("calc(10px * clamp(1, 5, 3))", 30)]
    // A function is a value wherever a value can be.
    [InlineData("calc(min(10px, 20px))", 10)]
    [InlineData("calc(100vh - (calc(3.5rem + 1px)))", 543)]
    [InlineData("max((min(3px, 9px)))", 3)]
    [InlineData("clamp(1rem, calc(max(1vw, 2vh)), 2rem)", 16)]
    // The sign of an exponent is no operator.
    [InlineData("1e-1px", 0.1)]
    [InlineData("calc(1e-1px + 2e+1px)", 20.1)]
    // A unit is one in any case.
    [InlineData("10PX", 10)]
    [InlineData("calc(10Px + 1REM)", 26)]
    public void What_One_Evaluator_Knew_Both_Entry_Points_Know(string value, double expected) =>
        AssertLength(expected, value);

    [Theory]
    [InlineData("calc(2px + 3px * 4)", 14)]
    [InlineData("calc(10px - 2px - 3px)", 5)]
    [InlineData("calc(100px / 2 * 3)", 150)]
    [InlineData("calc(24px / 2 / 3)", 4)]
    [InlineData("calc(2 * -3px)", -6)]
    [InlineData("calc(5px - -3px)", 8)]
    public void Operators_Bind_And_Associate_As_In_Arithmetic(string value, double expected) =>
        AssertLength(expected, value);

    /// <summary>Not CSS, and Chromium drops all of these, but this parser has always taken them.</summary>
    [Theory]
    [InlineData("calc(10px+5px)", 15)]
    [InlineData("calc(10px -5px)", 5)]
    [InlineData("10 px", 10)]
    [InlineData("min(30px, 20px) - 5px", 15)]
    public void Loose_White_Space_And_A_Bare_Sum_Are_Tolerated(string value, double expected) =>
        AssertLength(expected, value);

    private static void AssertLength(double expected, string value)
    {
        Assert.Equal(expected, Parse(value), 6);
        Assert.True(CssLengthParser.IsValidLength(value));
        Assert.Equal(expected, ToPixels(value), 6);
    }

    [Theory]
    [InlineData("calc((100% - (3 - 1) * 12px) / 3)", 125.333333)]
    [InlineData("calc(100% * (2 / 3))", 266.666667)]
    [InlineData("min(50%, 10px * (30 + 1))", 200)]
    public void A_Percentage_Needs_Something_To_Resolve_Against(string value, double expected)
    {
        Assert.Equal(expected, Parse(value), 6);
        Assert.True(CssLengthParser.IsValidLength(value));
        Assert.True(double.IsNaN(ToPixels(value)));
    }

    [Theory]
    // A number does not join a length, nor does a length multiply or divide one.
    [InlineData("calc(10px + 5)")]
    [InlineData("calc(100px - 6 / 2)")]
    [InlineData("calc(10px * 2px)")]
    [InlineData("calc(2 / 1px)")]
    [InlineData("calc(1px / 0)")]
    [InlineData("min(0, 50px)")]
    [InlineData("max(1, 5px)")]
    [InlineData("clamp(0px, 50, 100px)")]
    [InlineData("clamp(0px, 50px, 100)")]
    // Something is missing, or left over.
    [InlineData("calc()")]
    [InlineData("calc(10px +)")]
    [InlineData("calc(* 2px)")]
    [InlineData("calc(10px 5px)")]
    [InlineData("calc(10px")]
    [InlineData("calc(10px))")]
    [InlineData("calc(10px, 5px)")]
    [InlineData("min(10px,)")]
    [InlineData("10px 5px")]
    [InlineData("px")]
    // No function, and no unit, that there is.
    [InlineData("calc (10px)")]
    [InlineData("foo(10px)")]
    [InlineData("calc(-(5px))")]
    [InlineData("calc(1px + 2foo)")]
    // A percent sign makes no percentage of whatever comes before it.
    [InlineData("foo%")]
    [InlineData("calc(foo% + 5px)")]
    [InlineData("calc(3%px)")]
    public void What_Is_No_Length_Is_None_To_Either_Entry_Point(string value)
    {
        Assert.Equal(0, Parse(value));
        Assert.False(CssLengthParser.IsValidLength(value));
        Assert.True(double.IsNaN(ToPixels(value)));
    }

    [Theory]
    [InlineData("calc(2 * 3)", 6)]
    [InlineData("calc(6)", 6)]
    [InlineData("calc(0)", 0)]
    [InlineData("max(1, 2)", 2)]
    public void A_Number_That_Is_Calculated_Is_A_Length_To_ParseToPixels_Alone(string value, double expected)
    {
        Assert.Equal(0, Parse(value));
        Assert.False(CssLengthParser.IsValidLength(value));
        Assert.Equal(expected, ToPixels(value), 6);
    }

    /// <summary>As in an HTML attribute. The default unit used to apply to <c>calc(6)</c> and to
    /// nothing else.</summary>
    [Fact]
    public void A_Number_By_Itself_Is_In_The_Default_Unit_Or_In_Pixels()
    {
        AssertLength(6, "6");
        Assert.Equal(96, Parse("6", defaultUnit: "em"), 6);
        Assert.Equal(6, Parse("6px", defaultUnit: "em"), 6);
        Assert.Equal(0, Parse("calc(6)", defaultUnit: "em"));
    }

    [Theory]
    [InlineData("calc(6pt + 6pt)", 12)]
    [InlineData("calc(6pt + 8px)", 12)]
    public void Points_And_Pixels_Can_Be_Asked_For_In_Points(string value, double expected) =>
        Assert.Equal(expected,
            CssLengthParser.ParseLength(value, 400, 16, defaultUnit: null, fontAdjust: true, returnPoints: true), 6);

    [Theory]
    [InlineData("calc(1lh + 1px)", 31, 25)]
    [InlineData("calc(1rlh + 1px)", 41, 20.2)]
    public void Line_Height_Units_Take_The_Given_Height_Or_That_Of_The_Font(string value, double given, double ofFont)
    {
        Assert.Equal(given, CssLengthParser.ParseLength(value, 400, emFactor: 20, defaultUnit: null, fontAdjust: false,
            returnPoints: false, lineHeightFactor: 30, rootLineHeightFactor: 40), 6);
        Assert.Equal(ofFont, CssLengthParser.ParseLength(value, 400, emFactor: 20), 6);
        Assert.Equal(20.2, ToPixels(value), 6);
    }

    /// <summary>
    /// REGRESSION GUARD: a page could end the process with a calculation nested some thousand levels
    /// deep, because a .NET stack overflow cannot be caught. Chromium takes 100 levels too.
    /// </summary>
    [Theory]
    [InlineData("calc(1px + ", 101)]
    [InlineData("calc(", 1)]
    [InlineData("min(9px, ", 1)]
    public void Functions_Nest_A_Hundred_Levels_Deep(string open, double expected)
    {
        static string Nested(string open, int levels) =>
            string.Concat(Enumerable.Repeat(open, levels)) + "1px" + new string(')', levels);

        AssertLength(expected, Nested(open, 100));
        foreach (var levels in new[] { 101, 100_000 })
        {
            Assert.Equal(0, Parse(Nested(open, levels)));
            Assert.True(double.IsNaN(ToPixels(Nested(open, levels))));
        }

        // Parentheses are levels as well.
        AssertLength(1, "calc" + Nested("(", 100));
        Assert.False(CssLengthParser.IsValidLength("calc" + Nested("(", 101)));
    }

    /// <summary>The terms of a sum are not levels: <c>ParseToPixels</c> gave up on the seventeenth.</summary>
    [Fact]
    public void A_Sum_Can_Have_Any_Number_Of_Terms() =>
        AssertLength(10_000, "calc(" + string.Join(" + ", Enumerable.Repeat("(1px)", 10_000)) + ")");
}
