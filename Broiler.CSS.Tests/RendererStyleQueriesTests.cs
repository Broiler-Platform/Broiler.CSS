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
    /// The end of the sheet closes the last block of <c>@font-feature-values</c>, which was left out. So was
    /// one with a brace in a comment, and all behind it.
    /// </summary>
    [Theory]
    [InlineData("@font-feature-values A { @styleset { x: 1; y: 2 3", "styleset x 1", "styleset y 2 3")]
    [InlineData("@font-feature-values A { @styleset { x: 1 } @swash { y: 2", "styleset x 1", "swash y 2")]
    [InlineData("@font-feature-values A { @styleset { x: 1 /* c", "styleset x 1")]
    [InlineData("@font-feature-values A { @styleset { /* { */ x: 1 } @swash { y: 2 } }", "styleset x 1", "swash y 2")]
    public void Font_Feature_Values_Include_The_Last_Block(string css, params string[] expected)
    {
        var types = RendererStyleQueries.GetFontFeatureValues(new CssParser().ParseStyleSheet(css))["A"];

        Assert.Equal(expected, types.SelectMany(static type =>
            type.Value.Select(name => $"{type.Key} {name.Key} {string.Join(' ', name.Value)}")));
    }

    // CSS drops an @layer block with an invalid name, and everything in it.
    [Theory]
    [InlineData("@media all { RULES }", true)]
    [InlineData("@layer { RULES }", true)]
    [InlineData("@layer a.b { RULES }", true)]
    [InlineData(@"@layer a\ { RULES }", true)]
    [InlineData("@layer 1x { RULES }", false)]
    [InlineData("@layer a, b { RULES }", false)]
    [InlineData("@layer 1x { @media all { RULES } }", false)]
    [InlineData("@layer a { @layer 1x { RULES } }", false)]
    public void Rules_In_A_Layer_Block_Count_If_Its_Name_Is_Valid(string css, bool count)
    {
        var sheet = new CssParser().ParseStyleSheet(css.Replace("RULES", """
            @font-face { font-family: Brand; src: url(brand.woff2); }
            @font-feature-values Brand { @styleset { fancy: 1; } }
            p::before, p::after { content: "x"; }
            """));

        Assert.Equal(count, RendererStyleQueries.GetFontFaces(sheet).Count == 1);
        Assert.Equal(count, RendererStyleQueries.GetFontFeatureValues(sheet).ContainsKey("Brand"));
        Assert.Equal(count, RendererStyleQueries.HasGeneratedPseudoElementRules(sheet, before: true));
        Assert.Equal(count, RendererStyleQueries.HasGeneratedPseudoElementRules(sheet, before: false));
    }
}
