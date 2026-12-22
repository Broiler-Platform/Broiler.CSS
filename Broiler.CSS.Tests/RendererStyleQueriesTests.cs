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

    /// <summary>
    /// The end of the sheet closes every block that is open: a parse error, but the content counts. An
    /// inner block without its brace was left out.
    /// </summary>
    [Theory]
    [InlineData("@font-feature-values X { @styleset { a: 12")]
    [InlineData("@font-feature-values X { @styleset { a: 12;")]
    [InlineData("@font-feature-values X { @styleset { a: 12 }")]
    [InlineData("@font-feature-values X { @styleset { a: 12 } }")]
    [InlineData("@font-feature-values X { @styleset { a: 12 /* bold")]
    [InlineData("@font-feature-values X { @styleset { a: 12 /* bold }")]
    [InlineData("@font-feature-values X { @styleset { a: 12 } /* @swash { b: 3 }")]
    [InlineData("@media all { @font-feature-values X { @styleset { a: 12")]
    public void Unclosed_Font_Feature_Values_End_With_The_Sheet(string css)
    {
        var sheet = new CssParser().ParseStyleSheet(css);

        var types = Assert.Single(RendererStyleQueries.GetFontFeatureValues(sheet)).Value;
        var names = Assert.Single(types);
        Assert.Equal("styleset", names.Key);
        var value = Assert.Single(names.Value);
        Assert.Equal("a", value.Key);
        Assert.Equal([12], value.Value);
    }

    [Fact]
    public void Unclosed_Font_Feature_Values_Keep_The_Blocks_Before()
    {
        var sheet = new CssParser().ParseStyleSheet("@font-feature-values X { @styleset { a: 1 2 } @swash { b: 3");

        var types = RendererStyleQueries.GetFontFeatureValues(sheet)["X"];
        Assert.Equal([1, 2], types["styleset"]["a"]);
        Assert.Equal([3], types["swash"]["b"]);
    }

    [Fact]
    public void Unclosed_Font_Face_Source_Is_Found()
    {
        var sheet = new CssParser().ParseStyleSheet("@font-face { font-family: \"Brand\"; src: url(\"brand.woff2");

        Assert.Equal(
            new RendererStyleQueries.FontFace("Brand", "brand.woff2", string.Empty),
            Assert.Single(RendererStyleQueries.GetFontFaces(sheet)));
    }
}
