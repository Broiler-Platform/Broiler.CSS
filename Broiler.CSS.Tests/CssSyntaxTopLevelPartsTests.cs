namespace Broiler.CSS.Tests;

/// <summary>
/// <see cref="CssSyntax.FindTopLevelSeparator(ReadOnlySpan{char}, ReadOnlySpan{char}, int)"/> and what is built on it.
/// Colors, lengths, animations and selectors each had a scan of their own, that took a bracket or a separator in a
/// string, an escape or a comment for one.
/// </summary>
public sealed class CssSyntaxTopLevelPartsTests
{
    [Theory]
    [InlineData("a b", 1)]
    [InlineData("(a b),c", 5)]
    [InlineData("\"a, b\" c", 6)]
    [InlineData("a\\,b,c", 4)]
    [InlineData("#\\20 x y", 6)] // The first space ends the escape.
    [InlineData("a/* , */,", 8)]
    [InlineData("url(a,b)", -1)]
    [InlineData("a]) b", 3)] // What closes nothing is no bracket.
    [InlineData("(a] b", -1)]
    [InlineData("a\u00a0b", -1)] // Part of the name in CSS.
    public void Finds_The_First_Of_Several_Separators(string text, int index) =>
        Assert.Equal(index, CssSyntax.FindTopLevelSeparator(text, "," + CssSyntax.Whitespace));

    [Fact]
    public void A_Brace_Can_Be_A_Separator()
    {
        Assert.Equal(7, CssSyntax.FindTopLevelSeparator("a({b})c{", "{;"));
        Assert.Equal(5, CssSyntax.FindTopLevelSeparator("{a;b};", ";"));
    }

    [Theory]
    [InlineData(15)]
    [InlineData(16)]
    [InlineData(17)]
    [InlineData(1000)]
    public void Brackets_Can_Be_Nested_To_Any_Depth(int depth)
    {
        var nested = new string('(', depth) + "," + new string(')', depth);
        Assert.Equal(nested.Length, CssSyntax.FindTopLevelSeparator(nested + ",", ','));
    }

    [Theory]
    [InlineData("  a  b ", "a|b")]
    [InlineData("a(b c)\td", "a(b c)|d")]
    [InlineData("\"a b\" c", "\"a b\"|c")]
    [InlineData("", "")]
    [InlineData("a ", "a")]
    public void Parts_Are_Trimmed_And_Never_Empty(string text, string parts) =>
        Assert.Equal(parts, string.Join('|', CssSyntax.TopLevelParts(text, CssSyntax.Whitespace)));

    [Fact]
    public void An_Animation_Name_In_Quotes_Is_One_Token() =>
        Assert.Equal(["\"fade in\"", "1s", "steps(2, end)"], CssAnimation.TokenizeShorthand("\"fade in\" 1s steps(2, end)"));
}
