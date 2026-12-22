namespace Broiler.CSS.Tests;

/// <summary>
/// The comparison functions of CSS Values 4 §10.2 — <c>min()</c>, <c>max()</c> and <c>clamp()</c> —
/// through both entry points of <see cref="CssLengthParser"/>.
/// <para>
/// REGRESSION GUARD: these had an evaluator each, and only the one behind
/// <see cref="CssLengthParser.ParseToPixels"/> knew <c>clamp()</c>. The one behind <c>ParseLength</c>
/// and <see cref="CssLengthParser.IsValidLength"/>, which layout sizes boxes with, resolved it to 0,
/// so <c>max-width: clamp(10px, 50px, 100px)</c> collapsed the box it limits.
/// </para>
/// </summary>
/// <remarks>
/// The expected lengths are the ones Chromium computes for the <c>width</c> of a box in a 400px
/// container at a font size of 16px, the bases <see cref="Parse"/> resolves against.
/// </remarks>
public sealed class CssComparisonFunctionTests
{
    private static double Parse(string value) => CssLengthParser.ParseLength(value, hundredPercent: 400, emFactor: 16);

    [Theory]
    [InlineData("clamp(10px, 50px, 100px)", 50)]
    [InlineData("clamp(10px, 5px, 100px)", 10)]
    [InlineData("clamp(10px, 500px, 100px)", 100)]
    [InlineData("CLAMP(10px, 50px, 100px)", 50)]
    // The minimum wins when the bounds cross.
    [InlineData("clamp(100px, 50px, 10px)", 100)]
    // Each argument is a calculation of its own, against the same bases.
    [InlineData("clamp(10px, 50%, 100px)", 100)]
    [InlineData("clamp(10px, 25%, 300px)", 100)]
    [InlineData("clamp(1em, 2em, 3em)", 32)]
    [InlineData("clamp(10px, 20px * 3, 100px)", 60)]
    [InlineData("clamp(10px, min(70px, 80px), 100px)", 70)]
    public void ParseLength_Evaluates_Clamp(string value, double expected)
    {
        Assert.Equal(expected, Parse(value), 6);
        Assert.True(CssLengthParser.IsValidLength(value));
    }

    [Theory]
    [InlineData("calc(clamp(10px, 50px, 100px) + 1px)", 51)]
    [InlineData("calc(2 * clamp(10px, 50px, 100px))", 100)]
    [InlineData("calc(clamp(10px, 20px, 30px) + clamp(1px, 2px, 3px))", 22)]
    [InlineData("min(clamp(10px, 50px, 100px), 40px)", 40)]
    [InlineData("max(clamp(10px, 50px, 100px), 40px)", 50)]
    public void ParseLength_Evaluates_Clamp_Inside_Another_Function(string value, double expected)
    {
        Assert.Equal(expected, Parse(value), 6);
        Assert.True(CssLengthParser.IsValidLength(value));
    }

    [Fact]
    public void ParseLength_Resolves_A_Clamps_Viewport_Units()
    {
        CssLengthParser.SetViewportSize(800, 600);

        // 10vw is 80px, over the 3rem maximum; 5vw is 40px, between the bounds.
        Assert.Equal(48, Parse("clamp(1rem, 10vw, 3rem)"), 6);
        Assert.Equal(40, Parse("clamp(1rem, 5vw, 3rem)"), 6);
    }

    /// <summary>
    /// The entry points resolve units against different things, but a value that needs none of those is
    /// the same length to both.
    /// </summary>
    [Theory]
    [InlineData("clamp(10px, 50px, 100px)")]
    [InlineData("clamp(100px, 50px, 10px)")]
    [InlineData("calc(clamp(10px, 50px, 100px) + 1px)")]
    [InlineData("min(10px, 2em, 50px)")]
    [InlineData("max(10px, 2em, 50px)")]
    [InlineData("min(10px)")]
    [InlineData("max(1em)")]
    [InlineData("min(30px, 20px) + max(1px, 2px)")]
    [InlineData("calc(3 * min(10px, 20px))")]
    public void Both_Entry_Points_Agree(string value)
    {
        var length = CssLengthParser.ParseToPixels(value);

        Assert.False(double.IsNaN(length));
        Assert.Equal(length, Parse(value), 6);
    }

    /// <summary><c>clamp()</c> takes exactly three calculations (CSS Values 4 §10.2); a browser drops
    /// the declaration that gives it any other number.</summary>
    [Theory]
    [InlineData("clamp()")]
    [InlineData("clamp(10px)")]
    [InlineData("clamp(10px, 50px)")]
    [InlineData("clamp(10px, 50px, 100px, 200px)")]
    [InlineData("clamp(10px, , 100px)")]
    [InlineData("clamp(10px, auto, 100px)")]
    public void A_Malformed_Clamp_Is_No_Length_To_Either_Entry_Point(string value)
    {
        Assert.False(CssLengthParser.IsValidLength(value));
        Assert.Equal(0, Parse(value));
        Assert.True(double.IsNaN(CssLengthParser.ParseToPixels(value)));
    }

    /// <summary>An argument is a <c>&lt;length-percentage&gt;</c>, so a bare number is not one, as it
    /// is not in <c>min()</c> and <c>max()</c>; not even a 0.</summary>
    [Theory]
    [InlineData("clamp(10, 50, 100)")]
    [InlineData("clamp(0, 50px, 100px)")]
    [InlineData("min(0, 50px)")]
    [InlineData("max(0, 50px)")]
    public void A_Bare_Number_Is_No_Argument_Of_A_Length(string value)
    {
        Assert.False(CssLengthParser.IsValidLength(value));
        Assert.Equal(0, Parse(value));
    }
}
