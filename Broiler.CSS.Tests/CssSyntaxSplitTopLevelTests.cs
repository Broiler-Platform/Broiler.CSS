namespace Broiler.CSS.Tests;

/// <summary>
/// <see cref="CssSyntax.SplitTopLevel"/> splits at the separators outside brackets. It counted the brackets, and
/// one closer too many, as in <c>1px); color: red</c>, kept every separator after it from being found.
/// </summary>
public sealed class CssSyntaxSplitTopLevelTests
{
    [Theory]
    [InlineData("a); b", "a)| b")]
    [InlineData("a]; b", "a]| b")]
    [InlineData("a}; b", "a}| b")]
    [InlineData("); ]; b; }", ")| ]| b| }")]
    [InlineData("f(a)); b", "f(a))| b")]
    // Within another bracket it does not close that one, nor an outer one of its own kind.
    [InlineData("(a]); b", "(a])| b")]
    [InlineData("[a)}]; b", "[a)}]| b")]
    [InlineData("[(]; a)]; b", "[(]; a)]| b")]
    // The url ends at its first parenthesis, although a comment seems to open before that.
    [InlineData("url(/*)*/); b", "url(/*)*/)| b")]
    public void A_Stray_Closer_Hides_No_Separator(string text, string expected) => AssertSplits(text, ';', expected);

    /// <summary>What is open stays open up to its own closer. By their numbers alone, these are all closed.</summary>
    [Theory]
    [InlineData("[(]); b")]
    [InlineData("([)]; b")]
    [InlineData("({)}; b")]
    [InlineData("a); (b; ]c", "a)| (b; ]c")]
    public void A_Bracket_Ends_Only_At_Its_Own_Closer(string text, string? expected = null) =>
        AssertSplits(text, ';', expected ?? text);

    /// <summary>The address of an unquoted url is one token, and what is in it neither opens nor closes anything.</summary>
    [Theory]
    [InlineData("url(a]b.png), c", "url(a]b.png)| c")]
    [InlineData("url(a}b.png), c", "url(a}b.png)| c")]
    [InlineData("url(a[b.png), c", "url(a[b.png)| c")]
    [InlineData("URL( a{b.png ), c", "URL( a{b.png )| c")]
    [InlineData("url(a[b.png), url(c]d.png), e", "url(a[b.png)| url(c]d.png)| e")]
    // A function with another name has no address.
    [InlineData("my-url(a[b), c", "my-url(a[b), c")]
    public void A_Bracket_In_The_Address_Of_A_Url_Is_Text(string text, string expected) => AssertSplits(text, ',', expected);

    [Theory]
    [InlineData("a, b", "a| b")]
    [InlineData("", "")]
    [InlineData(",", "|")]
    [InlineData("f(a, b), [c, d], {e, f}, (g, [h, {i,}])", "f(a, b)| [c, d]| {e, f}| (g, [h, {i,}])")]
    [InlineData("\"a), b\", '],\\', c', d", "\"a), b\"| '],\\', c'| d")]
    [InlineData(@"a\), b\,c, \[, d", @"a\)| b\,c| \[| d")]
    [InlineData("a /* ), */, b /* ( */, c", "a /* ), */| b /* ( */| c")]
    [InlineData("url(a[0].png), url(\"b),\"), c", "url(a[0].png)| url(\"b),\")| c")]
    [InlineData("url(data:image/svg+xml,<svg fill='red'>(,)</svg>), a", "url(data:image/svg+xml,<svg fill='red'>(,)</svg>)| a")]
    public void Text_Without_One_Splits_As_Before(string text, string expected) => AssertSplits(text, ',', expected);

    private static void AssertSplits(string text, char separator, string expected) =>
        Assert.Equal(expected.Split('|'), CssSyntax.SplitTopLevel(text, separator));
}
