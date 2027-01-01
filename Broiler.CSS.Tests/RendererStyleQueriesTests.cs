namespace Broiler.CSS.Tests;

public sealed class RendererStyleQueriesTests
{
    /// <summary>
    /// CSS Syntax 3 §4.3.7: an escape consumes up to six hex digits and one following white space
    /// character; zero, a surrogate, or a value above U+10FFFF decodes to U+FFFD. A surrogate used
    /// to reach <see cref="char.ConvertFromUtf32"/> and throw, and zero or an out-of-range value
    /// was dropped.
    /// </summary>
    [Theory]
    [InlineData(@"\41 BC", "ABC")]
    [InlineData("\\41\r\nBC", "ABC")]
    [InlineData("\\41\u00A0BC", "A\u00A0BC")]
    [InlineData(@"\1F600", "\U0001F600")]
    [InlineData(@"a\-b", "a-b")]
    [InlineData(@"\D800", "�")]
    [InlineData(@"\DFFF x", "�x")]
    [InlineData(@"\0", "�")]
    [InlineData(@"\110000", "�")]
    [InlineData(@"\FFFFFF", "�")]
    public void UnescapeIdentifier_Decodes_Escapes_And_Replaces_Invalid_Code_Points(string escaped, string expected)
    {
        Assert.Equal(expected, RendererStyleQueries.UnescapeIdentifier(escaped));
    }

    [Fact]
    public void Font_Face_Family_With_A_Surrogate_Escape_Parses_Instead_Of_Throwing()
    {
        var sheet = new CssParser().ParseStyleSheet(@"@font-face { font-family: Brand\D800; src: url(brand.woff2); }");

        var face = Assert.Single(RendererStyleQueries.GetFontFaces(sheet));
        Assert.Contains("�", face.Family);
    }

    /// <summary>A <c>)</c> in quotes, or escaped, is part of the address, which was cut off there.</summary>
    [Theory]
    [InlineData("url(a.woff2)", "a.woff2")]
    [InlineData("url( a.woff2 ) format('woff2')", "a.woff2")]
    [InlineData("url(\"a.woff2\") format(\"woff2\")", "a.woff2")]
    [InlineData("url( 'a.woff2' ), url(b.woff)", "a.woff2")]
    [InlineData("local(\"A\"), URL(\"a.woff2\")", "a.woff2")]
    [InlineData("url(\"a(1).woff2\")", "a(1).woff2")]
    [InlineData("url('a(1).woff2') format('woff2'), url('b).woff')", "a(1).woff2")]
    [InlineData("url(\"data:font/ttf,%00)'(%01\")", "data:font/ttf,%00)'(%01")]
    [InlineData("url('data:font/ttf,%00)\"(%01')", "data:font/ttf,%00)\"(%01")]
    [InlineData("url(\"data:font/ttf;base64,AAEAAA==\")", "data:font/ttf;base64,AAEAAA==")]
    [InlineData(@"url(""a\"")b.woff2"")", @"a\"")b.woff2")]
    [InlineData(@"url(a\(1\).woff2)", @"a\(1\).woff2")]
    public void Font_Face_Source_Is_The_Whole_First_Url(string source, string expected)
    {
        var sheet = new CssParser().ParseStyleSheet($"@font-face {{ font-family: A; src: {source}; }}");

        Assert.Equal(expected, Assert.Single(RendererStyleQueries.GetFontFaces(sheet)).Source);
    }

    /// <summary>
    /// An <c>@font-face</c> is not valid in a style rule, and browsers do not load the font. The font of the
    /// <c>@media</c> is there, and that in a style rule was so too. What is written has no more fonts than that.
    /// </summary>
    [Theory]
    [InlineData("a { @font-face { font-family: Nested; src: url(a.woff2) } }")]
    [InlineData("a { @media all { @font-face { font-family: Nested; src: url(a.woff2) } } }")]
    [InlineData("a { @scope { @font-face { font-family: Nested; src: url(a.woff2) } } }")]
    public void A_Font_In_A_Style_Rule_Is_Not_There(string nested)
    {
        var sheet = new CssParser().ParseStyleSheet(
            nested + " @media all { @font-face { font-family: Valid; src: url(b.woff2) } }");
        var written = new CssParser().ParseStyleSheet(CssSerializer.Serialize(sheet));

        Assert.Equal("Valid", Assert.Single(RendererStyleQueries.GetFontFaces(sheet)).Family);
        Assert.Equal("Valid", Assert.Single(RendererStyleQueries.GetFontFaces(written)).Family);
    }

    /// <summary>
    /// The end of the sheet closes the last block of <c>@font-feature-values</c>, which was left out. So was
    /// one with a brace in a comment, and all behind it.
    /// </summary>
    [Theory]
    [InlineData("@font-feature-values A { @styleset { x: 1; y: 2 3", "styleset x 1", "styleset y 2 3")]
    [InlineData("@font-feature-values A { @styleset { x: 1 } @swash { y: 2", "styleset x 1", "swash y 2")]
    [InlineData("@font-feature-values A { @styleset { x: 1 /* c", "styleset x 1")]
    [InlineData("@font-feature-values A { @styleset { /* { */ x: 1 } @swash { y: 2 } }", "styleset x 1", "swash y 2")]
    public void Font_Feature_Values_Include_The_Last_Block(string css, params string[] expected) =>
        Assert.Equal(expected, FeatureValuesOf(css));

    /// <summary>
    /// A block in a comment was read like any other, whether the comment is closed or not. One behind the
    /// name of a block was part of the name.
    /// </summary>
    [Theory]
    [InlineData("@font-feature-values A { /* @swash { y: 2 } */ @styleset { x: 1 } }")]
    [InlineData("@font-feature-values A { @styleset { x: 1 } /* @swash { y: 2 }")]
    [InlineData("@font-feature-values A { @styleset { x: 1 } /* @swash { y: 2")]
    [InlineData("@font-feature-values A { @styleset/* c */{ x: 1 } }")]
    public void Font_Feature_Values_Have_None_Of_A_Comment(string css) =>
        Assert.Equal(["styleset x 1"], FeatureValuesOf(css));

    /// <summary>A comment separates two numbers, and the two words of a family. They were <c>12</c> and <c>AB</c>.</summary>
    [Fact]
    public void Font_Feature_Values_Are_Kept_Apart_By_A_Comment()
    {
        Assert.Equal(["styleset x 1 2 3"], FeatureValuesOf("@font-feature-values A { @styleset { x: 1/**/2/* c *//**/3 } }"));

        var sheet = new CssParser().ParseStyleSheet("@font-feature-values A/**/B { @styleset { x: 1 } }");
        Assert.Equal(["A B"], RendererStyleQueries.GetFontFeatureValues(sheet).Keys);
    }

    // The type of the block, the name and the numbers of each value.
    private static IEnumerable<string> FeatureValuesOf(string css) =>
        RendererStyleQueries.GetFontFeatureValues(new CssParser().ParseStyleSheet(css))["A"].SelectMany(static type =>
            type.Value.Select(name => $"{type.Key} {name.Key} {string.Join(' ', name.Value)}"));
}
