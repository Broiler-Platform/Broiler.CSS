namespace Broiler.CSS.Tests;

/// <summary>
/// <c>rem</c> goes by the font size of the root element (CSS Values 4 §6.1.1), which <c>ParseLength</c> is given as
/// <c>rootEmFactor</c>, in a math function as well as by itself.
/// </summary>
/// <remarks>
/// It was 16px whatever the root had. With <c>html { font-size: 62.5% }</c>, for a rem of 10px, a
/// <c>width: calc(10rem + 4px)</c> was 164px. The expected lengths are the ones Chromium computes for the
/// <c>left</c> of a box in a 400px container and for its border, at a font size of 20px and in a viewport of 800 by
/// 600.
/// </remarks>
public sealed class CssRootFontSizeTests
{
    private const double RootEm = 10;

    private static double Parse(string value, double? rootEm)
    {
        CssLengthParser.SetViewportSize(800, 600);
        return CssLengthParser.ParseLength(value, hundredPercent: 400, emFactor: 20, defaultUnit: null,
            fontAdjust: false, returnPoints: false, rootEmFactor: rootEm);
    }

    [Theory]
    [InlineData("10rem", 100)]
    [InlineData("-1.5rem", -15)]
    [InlineData("1.5e1rem", 150)]
    [InlineData("10REM", 100)]
    [InlineData("calc(10rem + 4px)", 104)]
    [InlineData("calc(4px + 10rem)", 104)]
    [InlineData("calc(200px - 10rem)", 100)]
    [InlineData("calc(1Rem + 1px)", 11)]
    [InlineData("calc(1rem / 4 + 1px)", 3.5)]
    [InlineData("calc((1rem + 2px) * 3)", 36)]
    [InlineData("calc(-1 * (2rem - 50px))", 30)]
    [InlineData("max(10rem, 4px)", 100)]
    [InlineData("min(10rem, 500px)", 100)]
    [InlineData("clamp(4px, 10rem, 500px)", 100)]
    [InlineData("clamp(10rem, 1vw, 20rem)", 100)]
    [InlineData("calc(min(2rem, 50px) + max(1rem, 5px))", 30)]
    // Next to a unit that goes by something else.
    [InlineData("calc(50% + 2rem)", 220)]
    [InlineData("calc(1em + 1rem)", 30)]
    public void Rem_Is_The_Font_Size_Of_The_Root(string value, double expected) =>
        Assert.Equal(expected, Parse(value, RootEm), 6);

    /// <summary>As for the <c>sizes</c> of an image and in a media query, which belong to no element.</summary>
    [Theory]
    [InlineData("10rem", 160)]
    [InlineData("calc(10rem + 4px)", 164)]
    [InlineData("max(10rem, 4px)", 160)]
    public void Without_A_Root_Rem_Is_The_Default_Font_Size(string value, double expected)
    {
        Assert.Equal(expected, Parse(value, rootEm: null), 6);
        Assert.Equal(expected, CssLengthParser.ParseLength(value, 400, emFactor: 20), 6);
        Assert.Equal(expected, CssLengthParser.ParseLength(value, 400, emFactor: 20, defaultUnit: null), 6);
        Assert.Equal(expected, CssLengthParser.ParseLength(value, 400, 20, null, false, false, null, null), 6);
        Assert.Equal(expected, CssLengthParser.ParseToPixels(value), 6);
    }

    [Theory]
    [InlineData("10rem")]
    [InlineData("calc(10rem + 4px)")]
    [InlineData("clamp(1rem, 50% - .7rem, 33.3rem)")]
    [InlineData("calc(1rem / 3 + 1rlh)")]
    public void A_Root_Of_16px_Is_Like_None(string value) =>
        Assert.Equal(Parse(value, rootEm: null), Parse(value, rootEm: 16));

    [Theory]
    [InlineData("10px")]
    [InlineData("10%")]
    [InlineData("10em")]
    [InlineData("10ex")]
    [InlineData("10ch")]
    [InlineData("10ic")]
    [InlineData("10lh")]
    [InlineData("10rlh")]
    [InlineData("10pt")]
    [InlineData("10pc")]
    [InlineData("10in")]
    [InlineData("10cm")]
    [InlineData("10mm")]
    [InlineData("10q")]
    [InlineData("10vw")]
    [InlineData("10vh")]
    [InlineData("10vmin")]
    [InlineData("10vmax")]
    [InlineData("10vi")]
    [InlineData("10vb")]
    [InlineData("10")]
    public void No_Other_Unit_Goes_By_The_Font_Size_Of_The_Root(string value)
    {
        Assert.NotEqual(0, Parse(value, RootEm));
        Assert.Equal(Parse(value, rootEm: null), Parse(value, RootEm));
    }

    [Fact]
    public void The_Default_Unit_Can_Be_Rem() =>
        Assert.Equal(30, CssLengthParser.ParseLength("3", 400, 20, CssConstants.Rem, false, false, rootEmFactor: RootEm), 6);

    /// <summary><c>rem</c> gets the zoom of the element, like <c>px</c>, whatever the root's font size is.</summary>
    [Fact]
    public void Rem_Is_Zoomed()
    {
        CssLengthParser.SetElementZoom(absoluteZoom: 2, percentZoom: 1);
        try
        {
            Assert.Equal(208, Parse("calc(10rem + 4px)", RootEm), 6);
        }
        finally
        {
            CssLengthParser.SetElementZoom(1, 1);
        }
    }

    [Theory]
    [InlineData("1rem", 10, 16)]
    [InlineData("calc(1rem + 4px)", 14, 20)]
    [InlineData("max(1rem, 4px)", 10, 16)]
    [InlineData("clamp(1px, .5rem, 50px)", 5, 8)]
    [InlineData("calc(3rem - 4px)", 26, 44)]
    [InlineData("1em", 20, 20)]
    [InlineData("thin", 1, 1)]
    [InlineData("medium", 3, 3)]
    [InlineData("thick", 5, 5)]
    [InlineData("", 3, 3)]
    public void So_It_Is_In_The_Width_Of_A_Border(string value, double expected, double expectedWithoutRoot)
    {
        Assert.Equal(expected, CssLengthParser.GetActualBorderWidth(value, 20, RootEm), 6);
        Assert.Equal(expectedWithoutRoot, CssLengthParser.GetActualBorderWidth(value, 20), 6);
    }

    /// <summary>
    /// The packages of Broiler are updated one by one, so a Broiler.Layout that was compiled before there was a
    /// <c>rootEmFactor</c> runs with this assembly too. It calls these two by their exact parameters.
    /// </summary>
    [Fact]
    public void The_Methods_That_Compiled_Assemblies_Call_Are_Still_There()
    {
        Assert.NotNull(typeof(CssLengthParser).GetMethod(nameof(CssLengthParser.ParseLength),
        [
            typeof(string), typeof(double), typeof(double), typeof(string), typeof(bool), typeof(bool),
            typeof(double?), typeof(double?),
        ]));
        Assert.NotNull(typeof(CssLengthParser).GetMethod(nameof(CssLengthParser.GetActualBorderWidth),
            [typeof(string), typeof(double)]));
    }

    // ---- Without the metrics of a font ----------------------------------------

    /// <summary>
    /// <c>ParseToPixels</c> has a viewport of its own, and can take both font sizes. A container query has them, and
    /// the callers that do not give them get the default one, as before.
    /// </summary>
    [Theory]
    [InlineData("10em", 200, 160)]
    [InlineData("10rem", 100, 160)]
    [InlineData("10REM", 100, 160)]
    [InlineData("calc(1em + 1rem)", 30, 32)]
    [InlineData("max(10rem, 4em)", 100, 160)]
    [InlineData("calc(10vw - 1rem)", 90, 84)]
    // No other unit goes by them.
    [InlineData("10ex", 80, 80)]
    [InlineData("10ch", 80, 80)]
    [InlineData("10ic", 160, 160)]
    [InlineData("10lh", 192, 192)]
    [InlineData("10rlh", 192, 192)]
    [InlineData("75pt", 100, 100)]
    [InlineData("10px", 10, 10)]
    [InlineData("10", 10, 10)]
    public void ParseToPixels_Can_Take_The_Font_Sizes(string value, double expected, double expectedWithoutThem)
    {
        Assert.Equal(expected, CssLengthParser.ParseToPixels(value, 1000, 800, null, emFactor: 20, rootEmFactor: RootEm), 6);
        Assert.Equal(expectedWithoutThem, CssLengthParser.ParseToPixels(value, 1000, 800), 6);
    }

    /// <summary>A percentage is no length to it, unless the caller says what it is of. That can be 0.</summary>
    [Theory]
    [InlineData(null, double.NaN)]
    [InlineData(40.0, 30)]
    [InlineData(0.0, 10)]
    public void ParseToPixels_Can_Take_What_A_Percentage_Is_Of(double? hundredPercent, double expected) =>
        Assert.Equal(expected, CssLengthParser.ParseToPixels("calc(50% + 1rem)", 1000, 800, null, 20, RootEm, hundredPercent), 6);

    /// <summary>As for the two above, an assembly that was compiled before calls it by these parameters.</summary>
    [Fact]
    public void ParseToPixels_Is_Still_There_Without_The_Font_Sizes() =>
        Assert.NotNull(typeof(CssLengthParser).GetMethod(nameof(CssLengthParser.ParseToPixels),
            [typeof(string), typeof(int), typeof(int), typeof(string)]));
}
