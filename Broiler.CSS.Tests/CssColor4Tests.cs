namespace Broiler.CSS.Tests;

/// <summary>
/// CSS Color 4/5 colour functions, resolved to the <c>rgba()</c> form the rest of the pipeline
/// reads (<see cref="CssColor4"/>).
/// </summary>
/// <remarks>
/// The values pinned here are the ones a browser produces, not ones read back off this
/// implementation: every conversion below was cross-checked against the reference numbers WPT's own
/// <c>css/css-color</c> reftests state, and the sRGB cases are exact by construction
/// (<c>color(srgb 0 0.5 0.5)</c> <i>is</i> <c>rgb(0, 128, 128)</c>). A tolerance appears only where
/// the answer genuinely depends on the transfer function's last bit.
/// </remarks>
public sealed class CssColor4Tests
{
    private static (int R, int G, int B, double A) Resolve(string value)
    {
        Assert.True(CssColor4.TryParse(value, out var rgba), $"failed to parse: {value}");
        return (
            (int)System.Math.Round(rgba.R),
            (int)System.Math.Round(rgba.G),
            (int)System.Math.Round(rgba.B),
            rgba.A);
    }

    private static void AssertClose(string value, int r, int g, int b, int tolerance = 1)
    {
        var actual = Resolve(value);
        Assert.True(
            System.Math.Abs(actual.R - r) <= tolerance &&
            System.Math.Abs(actual.G - g) <= tolerance &&
            System.Math.Abs(actual.B - b) <= tolerance,
            $"{value}: expected ~rgb({r}, {g}, {b}), got rgb({actual.R}, {actual.G}, {actual.B})");
    }

    // ---------------------------------------------------------------- the gap that started this

    /// <summary>
    /// The defect the whole class exists for: the canonical parser reads only <c>rgb()</c>,
    /// <c>hsl()</c>, hex and the named colours, and an unrecognised value does not fail visibly —
    /// it folds to <i>opaque black</i>. So every one of these painted a solid black box.
    /// </summary>
    [Theory]
    [InlineData("hwb(180 0% 50%)")]
    [InlineData("lab(50% -20 -10)")]
    [InlineData("lch(50% 30 200)")]
    [InlineData("oklab(0.6 -0.1 -0.05)")]
    [InlineData("oklch(0.6 0.12 200)")]
    [InlineData("color(srgb 0 0.5 0.5)")]
    [InlineData("color(display-p3 0 0.5 0.5)")]
    [InlineData("color-mix(in srgb, red, blue)")]
    [InlineData("rgb(0 128 128 / 50%)")]
    public void EveryColorFourFunctionResolvesToSomethingOtherThanBlack(string value)
    {
        var actual = Resolve(value);
        Assert.NotEqual((0, 0, 0), (actual.R, actual.G, actual.B));
    }

    [Fact]
    public void ColorInSrgbIsExact()
    {
        Assert.Equal((0, 128, 128, 1.0), Resolve("color(srgb 0 0.5 0.5)"));
        Assert.Equal((255, 255, 255, 1.0), Resolve("color(srgb 1 1 1)"));
        Assert.Equal((0, 0, 0, 1.0), Resolve("color(srgb 0 0 0)"));
    }

    /// <summary>HWB's whiteness/blackness scale a fully saturated hue; at w+b ≥ 1 the hue drops out
    /// entirely and the result is the grey their ratio names (CSS Color 4 §7).</summary>
    [Fact]
    public void HwbScalesTheHueAndCollapsesToGreyWhenSaturated()
    {
        Assert.Equal((0, 128, 128, 1.0), Resolve("hwb(180 0% 50%)"));
        Assert.Equal((128, 128, 128, 1.0), Resolve("hwb(180 50% 50%)"));
        Assert.Equal((191, 191, 191, 1.0), Resolve("hwb(0 75% 25%)"));
    }

    [Fact]
    public void LabAndLchAgreeWhenTheyNameTheSameColor()
    {
        // lch(50% 30 200) is lab(50%, 30·cos200°, 30·sin200°) by definition, so the two notations
        // must land on the same pixel — the polar unwind is the only thing between them.
        var lch = Resolve("lch(50% 30 200)");
        var lab = Resolve("lab(50% -28.191 -10.261)");
        Assert.Equal(lab, lch);
    }

    [Fact]
    public void OklabAndOklchAgreeWhenTheyNameTheSameColor()
    {
        var oklch = Resolve("oklch(0.6 0.12 200)");
        var oklab = Resolve("oklab(0.6 -0.112763 -0.041042)");
        Assert.Equal(oklab, oklch);
    }

    /// <summary>
    /// WPT <c>oklab-l-over-1-1</c>/<c>oklch-l-over-1-2</c>: an over-range lightness is clamped, so
    /// the out-of-range spelling and the in-range one must paint identically. Missing this made the
    /// two take different branches of the gamut mapper and paint different colours.
    /// </summary>
    [Fact]
    public void LightnessIsClampedToItsSpaceRange()
    {
        Assert.Equal(Resolve("oklab(1 0.5 0.2)"), Resolve("oklab(1.5 0.5 0.2)"));
        Assert.Equal(Resolve("oklch(100% 0.5 50)"), Resolve("oklch(150% 0.5 50)"));
        Assert.Equal(Resolve("lab(100% 20 30)"), Resolve("lab(150% 20 30)"));
        Assert.Equal(Resolve("oklab(0 0.5 0.2)"), Resolve("oklab(-0.5 0.5 0.2)"));
    }

    /// <summary>
    /// CSS Color 4 §4.4: a missing component rendered on its own is zero. WPT
    /// <c>gradient-single-stop-none-interpolation</c> asserts exactly this, and it is the reason
    /// that test rendered a blank page against a blank reference and "passed" while painting none
    /// of what it asks for.
    /// </summary>
    [Fact]
    public void NoneComponentsResolveToZero()
    {
        Assert.Equal(Resolve("color(srgb 0 0.5 0.5)"), Resolve("color(srgb none 0.5 0.5)"));
        Assert.Equal(Resolve("color(srgb 0 0 0)"), Resolve("color(srgb none none none)"));
        Assert.Equal(Resolve("oklch(0.8 0.4 0)"), Resolve("oklch(0.8 0.4 none)"));
    }

    /// <summary>The name of a space has no case, and <c>xyz</c> is not the same with the white of D50. The
    /// values are Chromium's.</summary>
    [Theory]
    [InlineData("color(xyz-d50 0.2 0.3 0.1)", 86, 166, 83)]
    [InlineData("color(xyz-d65 0.2 0.3 0.1)", 104, 164, 67)]
    [InlineData("color(XYZ 0.2 0.3 0.1)", 104, 164, 67)]
    [InlineData("color(sRGB 0.2 0.5 0.7)", 51, 128, 179)]
    public void ColorKnowsASpaceByItsName(string value, int r, int g, int b) => AssertClose(value, r, g, b);

    /// <summary>There is no chroma below 0 (§9.3).</summary>
    [Theory]
    [InlineData("oklch(60% -0.1 150)", "oklch(60% 0 150)")]
    [InlineData("lch(60 -10 150)", "lch(60 0 150)")]
    [InlineData("oklch(from red l calc(c - 1) h)", "oklch(0.627966 0 0)")]
    public void AChromaIsNotNegative(string value, string expected)
    {
        Assert.Equal(Resolve(expected), Resolve(value));
    }

    // ---------------------------------------------------------------- alpha

    /// <summary>
    /// The base parser rewrites the slash to a comma and then splits on commas, which turns three
    /// space-separated channels into one token and fails its own arity check — so the modern alpha
    /// spelling parsed as nothing and painted black, while the legacy comma form worked.
    /// </summary>
    [Fact]
    public void ModernSlashAlphaIsRead()
    {
        Assert.Equal((0, 128, 128, 0.5), Resolve("rgb(0 128 128 / 50%)"));
        Assert.Equal((0, 128, 128, 0.5), Resolve("rgb(0 128 128 / 0.5)"));
        Assert.Equal((0, 128, 128, 0.5), Resolve("rgba(0 128 128 / 0.5)"));
        Assert.False(CssColor4.TryParse("rgb(0, 128, 128 / 0.5)", out _));
        Assert.Equal((0, 128, 128, 1.0), Resolve("hsl(180 100% 25% / 1)"));
    }

    /// <summary>The legacy comma form is the base parser's business and must be left to it, so the
    /// two never disagree about the same value.</summary>
    [Fact]
    public void LegacyCommaFormIsDeclined()
    {
        Assert.False(CssColor4.TryParse("rgb(0, 128, 128)", out _));
        Assert.False(CssColor4.TryParse("rgba(0, 128, 128, 0.5)", out _));
        Assert.False(CssColor4.TryParse("hsl(180, 100%, 25%)", out _));
    }

    // ---------------------------------------------------------------- color-mix

    [Fact]
    public void ColorMixInSrgbIsTheMidpoint()
    {
        Assert.Equal((128, 0, 128, 1.0), Resolve("color-mix(in srgb, red, blue)"));
        Assert.Equal((64, 0, 191, 1.0), Resolve("color-mix(in srgb, red 25%, blue 75%)"));
    }

    /// <summary>CSS Color 5 §3.2: one stated percentage leaves the rest to the other colour.</summary>
    [Fact]
    public void ColorMixFillsInTheOmittedPercentage()
    {
        Assert.Equal(
            Resolve("color-mix(in srgb, red 25%, blue 75%)"),
            Resolve("color-mix(in srgb, red 25%, blue)"));
    }

    /// <summary>Percentages summing under 100% scale the *alpha* rather than the colours (§3.2), so
    /// the hue is the same as the full mix and only the transparency differs.</summary>
    [Fact]
    public void ColorMixUnderOneHundredPercentScalesAlpha()
    {
        var mixed = Resolve("color-mix(in srgb, red 25%, blue 25%)");
        Assert.Equal((128, 0, 128), (mixed.R, mixed.G, mixed.B));
        Assert.Equal(0.5, mixed.A, 3);
    }

    /// <summary>
    /// A colour is weighed by its alpha as well (CSS Color 4 §12.3), so <c>transparent</c> fades the
    /// other colour and changes nothing else about it. Mixed by its channels, which are black's, it
    /// darkened it instead: <c>color-mix(in srgb, red, transparent)</c> was half a maroon.
    /// </summary>
    [Theory]
    [InlineData("srgb")]
    [InlineData("srgb-linear")]
    [InlineData("lab")]
    [InlineData("oklab")]
    [InlineData("xyz")]
    [InlineData("xyz-d50")]
    [InlineData("xyz-d65")]
    [InlineData("lch")]
    [InlineData("oklch")]
    [InlineData("hsl")]
    [InlineData("hwb")]
    public void MixingInTransparentOnlyFades(string space)
    {
        Assert.Equal("rgba(51, 102, 153, 0.5)", CssColor4.NormalizeColorFunctions($"color-mix(in {space}, #336699, transparent)"));
        Assert.Equal("rgba(51, 102, 153, 0.2)", CssColor4.NormalizeColorFunctions($"color-mix(in {space}, transparent 80%, #336699)"));

        // Percentages under 100% together scale the alpha once more (§3.2 of CSS Color 5).
        Assert.Equal("rgba(51, 102, 153, 0.2)", CssColor4.NormalizeColorFunctions($"color-mix(in {space}, #336699 20%, transparent 20%)"));
    }

    /// <summary>What is partly there counts for that part. The expected colours are the values Chromium
    /// computes for the mixes.</summary>
    [Theory]
    [InlineData("color-mix(in srgb, rgba(255, 0, 0, 0.5), blue)", "color(srgb 0.334204 0 0.665796 / 0.75098)")]
    [InlineData("color-mix(in srgb, rgba(255, 0, 0, 0.5) 25%, rgba(0, 0, 255, 0.25))", "color(srgb 0.4 0 0.6 / 0.313726)")]
    [InlineData("color-mix(in lab, rgba(255, 0, 0, 0.5), blue)", "lab(37.8284 72.4852 -51.2317 / 0.75098)")]
    [InlineData("color-mix(in oklab, rgba(255, 255, 255, 0.5), #336699)", "oklab(0.666637 -0.0219712 -0.0618828 / 0.75098)")]
    [InlineData("color-mix(in srgb-linear, rgba(0, 128, 0, 0.2), white)", "color(srgb-linear 0.833333 0.86931 0.833333 / 0.6)")]
    [InlineData("color-mix(in xyz, rgba(0, 128, 0, 0.2), white)", "color(xyz-d65 0.804954 0.859032 0.911702 / 0.6)")]
    public void ColorMixWeighsAColorByItsAlpha(string mix, string computed)
    {
        var (expected, actual) = (Resolve(computed), Resolve(mix));

        AssertClose(mix, expected.R, expected.G, expected.B);
        Assert.Equal(expected.A, actual.A, 2);
    }

    /// <summary>Two colours that are not there at all leave nothing to weigh, and nothing to see.</summary>
    [Fact]
    public void MixingTwoFullyTransparentColorsIsFullyTransparent()
    {
        Assert.Equal(0, Resolve("color-mix(in srgb, transparent, rgba(0, 128, 0, 0))").A);
        Assert.Equal(0, Resolve("color-mix(in oklch, transparent, rgba(0, 128, 0, 0))").A);
    }

    /// <summary>A polar space mixes the hue round the circle, and which way round is a visible
    /// choice rather than a rounding one — <c>longer hue</c> takes the other arc.</summary>
    [Fact]
    public void ColorMixHonoursTheHueArc()
    {
        var shorter = Resolve("color-mix(in hsl, hsl(20 100% 50%), hsl(320 100% 50%))");
        var longer = Resolve("color-mix(in hsl longer hue, hsl(20 100% 50%), hsl(320 100% 50%))");
        Assert.NotEqual((shorter.R, shorter.G, shorter.B), (longer.R, longer.G, longer.B));
    }

    /// <summary>
    /// White, black and the greys have no hue, so in a polar space they take the other colour's (CSS
    /// Color 4 §12.2). They were mixed with the number their conversion yields: 0, which is red, in
    /// <c>hsl</c> and <c>hwb</c>, and in <c>lch</c> and <c>oklch</c> the angle between two rounding
    /// errors, which made white and blue green. The expected colours are the values Chromium computes.
    /// </summary>
    [Theory]
    [InlineData("color-mix(in oklch, white, blue)", "oklch(0.725987 0.15663 264.051)")]
    [InlineData("color-mix(in oklch, blue, black)", "oklch(0.225991 0.156605 264.051)")]
    [InlineData("color-mix(in lch, gray, red)", "lch(53.9372 53.4327 40.856)")]
    [InlineData("color-mix(in hsl, white, blue)", "color(srgb 0.625 0.625 0.875)")]
    [InlineData("color-mix(in hwb, white, blue)", "color(srgb 0.5 0.5 1)")]
    // A grey with a touch of blue. Both spaces draw the line at a chroma of 0.02, which is far more
    // colour in oklch than in lch.
    [InlineData("color-mix(in lch, #6c757d, red)", "lch(51.4827 56.4462 324.912)")]
    [InlineData("color-mix(in oklch, #6c757d, red)", "oklch(0.592748 0.137089 29.2346)")]
    // The longer way from a hue to itself is all the way round.
    [InlineData("color-mix(in oklch longer hue, white, blue)", "oklch(0.725987 0.15663 84.0509)")]
    public void AColorWithoutAHueTakesTheOthers(string mix, string computed)
    {
        var expected = Resolve(computed);
        AssertClose(mix, expected.R, expected.G, expected.B);
    }

    /// <summary>A hue that is spelled out counts in the space it is written for, whatever the chroma,
    /// and in no other; <c>none</c> is no hue in any. Again as Chromium has it.</summary>
    [Theory]
    [InlineData("color-mix(in oklch, oklch(1 0 0), blue)", "oklch(0.725991 0.156605 312.025)")]
    [InlineData("color-mix(in hsl, hsla(120, 0%, 40%, 1), blue)", "color(srgb 0.225 0.675 0.675)")]
    [InlineData("color-mix(in hwb, hwb(120 60% 40%), blue)", "color(srgb 0.3 0.8 0.8)")]
    [InlineData("color-mix(in oklch, lch(50 0 120), blue)", "oklch(0.510473 0.156612 264.051)")]
    [InlineData("color-mix(in oklch, oklch(0.5 0.1 none), blue)", "oklch(0.475991 0.206605 264.051)")]
    [InlineData("color-mix(in oklch, lch(50 20 none), blue)", "oklch(0.513743 0.186649 264.051)")]
    public void AWrittenHueCountsInItsOwnSpace(string mix, string computed)
    {
        var expected = Resolve(computed);
        AssertClose(mix, expected.R, expected.G, expected.B);
    }

    [Fact]
    public void AWrittenHueReachesAMixThroughCurrentColor()
    {
        Assert.Equal(
            CssColor4.NormalizeColorFunctions("color-mix(in oklch, oklch(1 0 0), blue)"),
            CssColor4.NormalizeColorFunctions("color-mix(in oklch, currentcolor, blue)", "oklch(1 0 0)"));
    }

    /// <summary>With no hue on either side there is none in the mix, and the longer way round does not
    /// make one up.</summary>
    [Fact]
    public void TwoColorsWithoutAHueMixToOneWithout()
    {
        var grey = Resolve("color-mix(in oklch longer hue, white, black)");
        Assert.Equal((grey.R, grey.R), (grey.G, grey.B));

        Assert.Equal(
            Resolve("oklch(0.5 0.1 0 / 0.25)"),
            Resolve("color-mix(in oklch longer hue, transparent, oklch(0.5 0.1 none) 25%)"));
    }

    /// <summary>
    /// A grey converted from another space has channels a rounding error apart, which is no hue and no
    /// saturation. Chromium takes it for both here, so the expected colours are not its own but those of
    /// the grey's <c>rgb()</c> spelling.
    /// </summary>
    [Theory]
    [InlineData("hsl", "oklch(1 0 0)", "white")]
    [InlineData("hsl", "lab(40 0 0)", "rgb(94 94 94 / 1)")]
    [InlineData("hwb", "oklch(0.5 0 120)", "rgb(99 99 99 / 1)")]
    [InlineData("hwb", "color(xyz-d65 0 0 0)", "black")]
    public void AConvertedGreyHasNoHueEither(string space, string converted, string plain)
    {
        var expected = Resolve($"color-mix(in {space}, {plain}, #336699)");
        AssertClose($"color-mix(in {space}, {converted}, #336699)", expected.R, expected.G, expected.B);
    }

    /// <summary>Half of two channels is rounded up, as Chromium does it. By way of a scale from 0 to 1 it can be
    /// a trifle less than that, 163.49999999999997 for the first.</summary>
    [Theory]
    [InlineData("color-mix(in srgb, rgb(72 72 72), white)", "rgba(164, 164, 164, 1)")]
    [InlineData("color-mix(in srgb, rgb(40 40 40), white)", "rgba(148, 148, 148, 1)")]
    public void HalfOfTwoChannelsIsRoundedUp(string mix, string expected)
    {
        Assert.Equal(expected, CssColor4.NormalizeColorFunctions(mix));
    }

    /// <summary>Without a <c>currentcolor</c> the caller supplies, the mix is left unconverted
    /// rather than resolved against an invented black.</summary>
    [Fact]
    public void ColorMixWithCurrentColorNeedsTheCallerToSupplyIt()
    {
        Assert.False(CssColor4.TryParse("color-mix(in srgb, currentcolor, blue)", out _));

        var resolved = CssColor4.NormalizeColorFunctions(
            "color-mix(in srgb, currentcolor, blue)", "rgba(255, 0, 0, 1)");
        Assert.Equal("rgba(128, 0, 128, 1)", resolved);
    }

    // ---------------------------------------------------------------- relative colour syntax

    /// <summary>
    /// CSS Color 5 §4. The channel keywords are bound in the <i>destination</i> space, so naming
    /// them straight through is an identity and re-ordering them permutes the colour.
    /// </summary>
    [Fact]
    public void RelativeSyntaxRebindsTheOriginsChannels()
    {
        Assert.Equal((255, 0, 0, 1.0), Resolve("rgb(from red r g b)"));
        Assert.Equal((0, 0, 255, 1.0), Resolve("rgb(from red b g r)"));
        Assert.Equal((255, 255, 255, 1.0), Resolve("color(from lime srgb g g g)"));
    }

    [Fact]
    public void RelativeSyntaxCarriesTheOriginsAlphaWhenNoneIsStated()
    {
        Assert.Equal(0.5, Resolve("rgb(from rgb(255 0 0 / 0.5) r g b)").A, 3);
        Assert.Equal(0.25, Resolve("rgb(from rgb(255 0 0 / 0.5) r g b / 0.25)").A, 3);
    }

    /// <summary>A relative colour's components may be arithmetic over the bound keywords.</summary>
    [Fact]
    public void RelativeSyntaxEvaluatesCalcOverTheChannels()
    {
        Assert.Equal((255, 0, 0, 0.3), Resolve("rgb(from rgb(255 0 0 / 0.5) r g b / calc(alpha - 0.2))"));
        Assert.Equal((128, 0, 0, 1.0), Resolve("rgb(from rgb(255 0 0) calc(r / 2) g b)"));
    }

    /// <summary>
    /// A percentage is relative to its component's range in the destination space (CSS Color 4 gives
    /// one per component), whatever the origin. The range used to be picked from the channel's letter
    /// alone, which <c>a</c>, <c>b</c>, <c>c</c> and <c>l</c> share between spaces that disagree about
    /// it, and lightness from the origin's own: over a black origin, <c>lab()</c> read 50% as 0.5.
    /// The number each stands for is the one Chromium computes.
    /// </summary>
    [Theory]
    [InlineData("rgb(from red 50% 50% 50%)", "rgb(127.5 127.5 127.5 / 1)")]
    [InlineData("rgb(from black 100% 20% 0%)", "rgb(255 51 0 / 1)")]
    [InlineData("hsl(from red 0 50% 50%)", "hsl(0 50 50 / 1)")]
    [InlineData("hsl(from black 0 50% 50%)", "hsl(0 50 50 / 1)")]
    [InlineData("hwb(from red 0 20% 30%)", "hwb(0 20 30)")]
    [InlineData("lab(from red 50 50% 50%)", "lab(50 62.5 62.5)")]
    [InlineData("lab(from black 50% 0 0)", "lab(50 0 0)")]
    [InlineData("lab(from white 50% 50% -50%)", "lab(50 62.5 -62.5)")]
    [InlineData("lch(from red 50% 50% 30)", "lch(50 75 30)")]
    [InlineData("lch(from black 50% 50% 30)", "lch(50 75 30)")]
    [InlineData("oklab(from red 0.6 50% 0)", "oklab(0.6 0.2 0)")]
    [InlineData("oklab(from white 50% 50% -25%)", "oklab(0.5 0.2 -0.1)")]
    [InlineData("oklch(from red 0.6 50% 30)", "oklch(0.6 0.2 30)")]
    [InlineData("oklch(from white 50% 50% 30)", "oklch(0.5 0.2 30)")]
    [InlineData("color(from red srgb 50% 50% 50%)", "color(srgb 0.5 0.5 0.5)")]
    [InlineData("color(from red display-p3 50% 25% 75%)", "color(display-p3 0.5 0.25 0.75)")]
    [InlineData("color(from red xyz-d50 50% 25% 75%)", "color(xyz-d50 0.5 0.25 0.75)")]
    public void RelativePercentagesUseTheDestinationSpacesRange(string relative, string absolute)
    {
        Assert.Equal(Resolve(absolute), Resolve(relative));
    }

    /// <summary>With no channel keyword in it a relative colour is its absolute spelling, so the two
    /// may not differ, whatever the origin's own lightness, chroma or alpha.</summary>
    [Theory]
    [InlineData("rgb", "50% 25% 75%")]
    [InlineData("hsl", "200 50% 40%")]
    [InlineData("hwb", "200 20% 30%")]
    [InlineData("lab", "50% 20% -30%")]
    [InlineData("lch", "50% 20% 200")]
    [InlineData("oklab", "50% 20% -30%")]
    [InlineData("oklch", "50% 20% 200")]
    public void ARelativeColorOfPlainPercentagesIsTheAbsoluteOne(string function, string components)
    {
        var absolute = Resolve($"{function}({components} / 80%)");
        foreach (var origin in new[] { "red", "black", "white", "rgb(10 200 90 / 0.5)" })
            Assert.Equal(absolute, Resolve($"{function}(from {origin} {components} / 80%)"));
    }

    /// <summary>And <c>calc()</c> does not change what a percentage in it is worth; it used to be
    /// read as the bare number, so <c>calc(50%)</c> of an <c>rgb()</c> channel was 50.</summary>
    [Theory]
    [InlineData("rgb(from red calc(50%) g b)", "rgb(127.5 0 0 / 1)")]
    [InlineData("rgb(from red calc(100% / 4 + 50%) g b)", "rgb(191.25 0 0 / 1)")]
    [InlineData("rgb(from red r g b / calc(alpha * 50%))", "rgb(255 0 0 / 0.5)")]
    [InlineData("hsl(from red h calc(50%) calc(25%))", "hsl(0 50 25 / 1)")]
    [InlineData("lab(from black calc(50%) calc(40%) calc(-20%))", "lab(50 50 -25)")]
    [InlineData("lch(from black calc(50%) calc(20%) 30)", "lch(50 30 30)")]
    [InlineData("oklab(from red calc(50%) calc(25%) calc(-25%))", "oklab(0.5 0.1 -0.1)")]
    [InlineData("oklch(from white calc(l * 50%) calc(25%) 30)", "oklch(0.5 0.1 30)")]
    [InlineData("color(from red srgb calc(50%) g b)", "color(srgb 0.5 0 0)")]
    public void APercentageInsideCalcIsWorthTheSame(string relative, string absolute)
    {
        Assert.Equal(Resolve(absolute), Resolve(relative));
    }

    /// <summary>The other math functions do as well. Tabler darkens a text that is too light with
    /// <c>min(l, 0.47)</c>, and chooses black or white on a colour with a <c>clamp()</c>. The
    /// colours are the ones Chromium computes.</summary>
    [Theory]
    [InlineData("oklch(from red min(l, 0.47) calc(c * 0.5) h)", "oklch(0.47 0.128852 29.2346)")]
    [InlineData("oklch(from white MAX(0.3, min(L, 0.6)) c h)", "oklch(0.6 0 0)")]
    [InlineData("oklch(from white clamp(0.2, (0.669 - l) * 1000, 0.98) 0 0)", "oklch(0.2 0 0)")]
    [InlineData("oklch(from black clamp(0.2, (0.669 - l) * 1000, 0.98) 0 0)", "oklch(0.98 0 0)")]
    [InlineData("oklab(from white calc(-1 * min(-0.5, a)) a b)", "oklab(0.5 0 0)")]
    [InlineData("rgb(from red min(50%, 20%) max(g, b, 51) b / max(alpha / 4, 0.5))", "rgb(51 51 0 / 0.5)")]
    [InlineData("rgb(from red calc((r - 55) / (1 + 1)) g b)", "rgb(100 0 0 / 1)")]
    public void AnyMathFunctionTakesTheChannels(string relative, string absolute)
    {
        var expected = Resolve(absolute);
        AssertClose(relative, expected.R, expected.G, expected.B);
        Assert.Equal(expected.A, Resolve(relative).A, 3);
    }

    /// <summary>A number and a percentage do not go together in any of them.</summary>
    [Theory]
    [InlineData("oklch(from red calc(l - 10%) c h)")]
    [InlineData("oklch(from red min(l, 30%) c h)")]
    [InlineData("oklch(from red calc(-l) c h)")]
    [InlineData("oklch(from red min() c h)")]
    [InlineData("oklch(from red clamp(l, 0.2) c h)")]
    [InlineData("oklch(from red calc(l * 2px) c h)")]
    [InlineData("oklch(from red (l) c h)")]
    [InlineData("oklch(from red calc(l c h)")]
    public void AnInvalidCalculationMakesNoColor(string relative)
    {
        Assert.False(CssColor4.TryParse(relative, out _));
    }

    /// <summary>A hue is a number or an angle and has no percentage range, so a browser rejects one
    /// there, and the absolute notation here declines it too.</summary>
    [Theory]
    [InlineData("hsl(from red 50% s l)", "hsl(50% 50% 50% / 1)")]
    [InlineData("hwb(from red 50% w b)", "hwb(50% 20% 30%)")]
    [InlineData("lch(from red l c 50%)", "lch(50% 50% 50%)")]
    [InlineData("oklch(from red l c calc(50%))", "oklch(50% 50% 50%)")]
    public void AHueTakesNoPercentage(string relative, string absolute)
    {
        Assert.False(CssColor4.TryParse(relative, out _));
        Assert.False(CssColor4.TryParse(absolute, out _));
    }

    /// <summary>The angle has its units here, too, as in the absolute notation.</summary>
    [Theory]
    [InlineData("oklch(from red 0.6 0.1 0.25turn)", "oklch(0.6 0.1 90)")]
    [InlineData("lch(from red 50 30 200DEG)", "lch(50 30 200)")]
    [InlineData("hsl(from red 120deg s l)", "hsl(120 100% 50% / 1)")]
    [InlineData("hwb(from red 100grad 20% 30%)", "hwb(90 20% 30%)")]
    public void ARelativeColorsHueCanBeAnAngle(string relative, string absolute)
    {
        Assert.Equal(Resolve(absolute), Resolve(relative));
    }

    /// <summary>The origin may itself be any colour, including one this class had to resolve first.</summary>
    [Fact]
    public void RelativeSyntaxAcceptsAFunctionAsItsOrigin()
    {
        Assert.Equal(
            Resolve("color(srgb 0.25 0.5 0.75)"),
            Resolve("color(from color(srgb 0.25 0.5 0.75) srgb r g b)"));
    }

    /// <summary>Round-tripping through a wider space must come back where it started, which is what
    /// pins the inverse primary matrices against the forward ones.</summary>
    [Theory]
    [InlineData("display-p3", "r g b")]
    [InlineData("display-p3-linear", "r g b")]
    [InlineData("a98-rgb", "r g b")]
    [InlineData("prophoto-rgb", "r g b")]
    [InlineData("rec2020", "r g b")]
    [InlineData("srgb", "r g b")]
    [InlineData("srgb-linear", "r g b")]
    [InlineData("xyz-d50", "x y z")]
    [InlineData("xyz-d65", "x y z")]
    public void RelativeSyntaxRoundTripsThroughAWiderSpace(string space, string channels)
    {
        var original = Resolve("rgb(64 128 192 / 1)");
        var roundTripped = Resolve($"color(from rgb(64 128 192 / 1) {space} {channels})");

        // Re-reading the same colour in another space and converting straight back is an identity
        // up to the transfer functions' last bit; anything larger means a matrix is out of step.
        Assert.True(
            System.Math.Abs(original.R - roundTripped.R) <= 1 &&
            System.Math.Abs(original.G - roundTripped.G) <= 1 &&
            System.Math.Abs(original.B - roundTripped.B) <= 1,
            $"{space}: rgb({original.R}, {original.G}, {original.B}) -> " +
            $"rgb({roundTripped.R}, {roundTripped.G}, {roundTripped.B})");
    }

    /// <summary>An <c>xyz</c> relative colour names its channels <c>x y z</c>, not <c>r g b</c>.</summary>
    [Fact]
    public void XyzSpacesBindXyzChannelNames()
    {
        Assert.Equal(
            Resolve("rgb(64 128 192 / 1)"),
            Resolve("color(from rgb(64 128 192 / 1) xyz-d65 x y z)"));
        Assert.False(CssColor4.TryParse("color(from red xyz-d65 r g b)", out _));
    }

    /// <summary>A grey has no hue to lend a relative colour either: the keyword is 0, unless the origin
    /// spells a hue out for the same space.</summary>
    [Theory]
    [InlineData("lch(from gray 42 67.5 calc(h + 40))", "lch(42 67.5 40)")]
    [InlineData("oklch(from white 0.6 0.168 calc(h + 40))", "oklch(0.6 0.168 40)")]
    [InlineData("oklch(from #6c757d l 0.1 h)", "oklch(0.557531 0.1 0)")]
    [InlineData("oklch(from oklch(0.5 0 120) l 0.1 h)", "oklch(0.5 0.1 120)")]
    [InlineData("oklch(from oklch(0.6 0 510) l 0.1 calc(h / 2))", "oklch(0.6 0.1 75)")]
    [InlineData("oklch(from lch(50 0 120) l 0.1 h)", "oklch(0.568964 0.1 0)")]
    [InlineData("hsla(from hsl(120 0% 40% / 1) h 50 40)", "hsl(120 50% 40% / 1)")]
    [InlineData("hsl(from lab(50 0 0) h 50 40)", "hsl(0 50% 40% / 1)")]
    public void ARelativeColorsHueIsZeroForAGreyOrigin(string relative, string absolute)
    {
        var expected = Resolve(absolute);
        AssertClose(relative, expected.R, expected.G, expected.B);
    }

    /// <summary>A colour outside sRGB is mapped into it before its channels are read, hue and all, so
    /// naming them straight through is still an identity: its hue as written would not go with the
    /// lightness and chroma it was mapped to.</summary>
    [Theory]
    [InlineData("lch(from lch(79.421 49.131 232.562) l c h)", "lch(79.421 49.131 232.562)")]
    [InlineData("oklch(from oklch(0.8 0.3 150) l c h)", "oklch(0.8 0.3 150)")]
    public void AnOriginOutsideSrgbKeepsTheHueItIsMappedTo(string relative, string absolute)
    {
        var expected = Resolve(absolute);
        AssertClose(relative, expected.R, expected.G, expected.B);
    }

    // ---------------------------------------------------------------- gamut mapping

    /// <summary>
    /// CSS Color 4 §13.2. Clipping each channel independently shifts hue as well as saturation, and
    /// does it most on exactly the colours a wide-gamut notation exists to express: the naive clip
    /// of <c>oklch(0.8 0.4 0)</c> is a flat <c>rgb(255, 0, 179)</c>, where reducing chroma keeps the
    /// hue and lands where a browser puts it.
    /// </summary>
    [Fact]
    public void OutOfGamutColorsAreMappedRatherThanClipped()
    {
        var mapped = Resolve("oklch(0.8 0.4 0)");
        Assert.NotEqual((255, 0, 179), (mapped.R, mapped.G, mapped.B));
        AssertClose("oklch(0.8 0.4 0)", 255, 146, 186, tolerance: 6);
    }

    /// <summary>And nothing sRGB can already show may move, which is the property that makes the
    /// mapper safe to run on every conversion.</summary>
    [Fact]
    public void InGamutColorsAreUntouchedByTheMapper()
    {
        Assert.Equal((0, 128, 128, 1.0), Resolve("color(srgb 0 0.5 0.5)"));
        Assert.Equal((255, 255, 255, 1.0), Resolve("color(srgb 1 1 1)"));
        AssertClose("lab(50% -20 -10)", 65, 129, 135);
    }

    // ---------------------------------------------------------------- the normaliser

    /// <summary>A value holding no colour function comes back as the very same instance, so the
    /// getters this runs behind stay allocation-free on the overwhelmingly common path.</summary>
    [Theory]
    [InlineData("none")]
    [InlineData("10px 20px 5px rgba(0, 0, 0, 0.5)")]
    [InlineData("linear-gradient(to right, red, blue)")]
    [InlineData("url(a.png) no-repeat")]
    public void AValueWithNoColorFunctionIsReturnedUnchanged(string value)
    {
        Assert.Same(value, CssColor4.NormalizeColorFunctions(value));
    }

    /// <summary>The rewrite works over a whole declaration, because the values that need it most
    /// are compound.</summary>
    [Fact]
    public void EveryColorInACompoundValueIsRewritten()
    {
        Assert.Equal(
            "linear-gradient(to right, rgba(0, 128, 128, 1), rgba(128, 0, 128, 1))",
            CssColor4.NormalizeColorFunctions(
                "linear-gradient(to right, color(srgb 0 0.5 0.5), color-mix(in srgb, red, blue))"));

        Assert.Equal(
            "10px 20px 5px rgba(0, 128, 128, 1)",
            CssColor4.NormalizeColorFunctions("10px 20px 5px color(srgb 0 0.5 0.5)"));
    }

    /// <summary>An unconvertible function is left exactly as written, and a later one in the same
    /// value is still converted — a value is not all-or-nothing.</summary>
    [Fact]
    public void AnUnconvertibleFunctionIsLeftAloneWithoutStoppingTheScan()
    {
        Assert.Equal(
            "color(not-a-space 1 2 3) rgba(0, 128, 128, 1)",
            CssColor4.NormalizeColorFunctions("color(not-a-space 1 2 3) color(srgb 0 0.5 0.5)"));
    }

    /// <summary>The <c>lab</c> inside <c>oklab</c> is not a function of its own; reading it as one
    /// would rewrite half an identifier.</summary>
    [Fact]
    public void AFunctionNameIsNotMatchedInsideALongerIdentifier()
    {
        var oklab = CssColor4.NormalizeColorFunctions("oklab(0.6 -0.1 -0.05)");
        Assert.StartsWith("rgba(", oklab);
        Assert.DoesNotContain("ok", oklab);
    }
}
