using System.Collections.Generic;
using Broiler.Dom;

namespace Broiler.CSS.Dom.Tests;

/// <summary>
/// Separators are found where CSS has them: a keyword such as <c>and</c> or <c>of</c> is a word whatever white
/// space is around it, and a bracket in a string is text.
/// </summary>
public sealed class CssTokenBoundaryTests
{
    [Theory]
    [InlineData("screen and\n  (min-width: 1px)", true)]
    [InlineData("screen\nand\n(min-width: 1px)", true)]
    [InlineData("screen and\t(min-width: 1px)", true)]
    [InlineData("screen AND\r\n(min-width: 1px)", true)]
    [InlineData("(min-width: 1px)and (max-width: 9999px)", true)]
    [InlineData("(min-width: 1px) and\n(max-width: 10px)", false)]
    // `and(` is a function, and the others are not the word.
    [InlineData("screen and(min-width: 1px)", false)]
    [InlineData("screen band (min-width: 1px)", false)]
    [InlineData("screen and and (min-width: 1px)", false)]
    [InlineData("screen and\n", false)]
    [InlineData("and (min-width: 1px)", false)]
    public void Media_Query_Takes_Any_White_Space_Around_And(string query, bool matches)
    {
        Assert.Equal(matches, CssStyleEngine.MatchesMediaQuery(query, new CssEnvironment(800, 600)));

        var (first, _) = TwoItems();
        var engine = new CssStyleEngine();
        engine.UpdateEnvironment(new CssEnvironment(800, 600));
        engine.AddStyleSheet(new CssParser().ParseStyleSheet($"@media {query} {{ p {{ opacity: 0.5 }} }}"));
        Assert.Equal(matches ? "0.5" : "1", engine.GetComputedStyle(first).GetPropertyValue("opacity"));
    }

    [Theory]
    [InlineData(":nth-child(1 of .item)")]
    [InlineData(":nth-child(1 of\n.item)")]
    [InlineData(":nth-child(1\nof\n.item)")]
    [InlineData(":nth-child(1\tOF .item)")]
    [InlineData(":nth-child(1 of.item)")]
    [InlineData(":nth-last-child(2 of\n.item)")]
    public void Nth_Child_Takes_Any_White_Space_Around_Of(string selector)
    {
        var (first, second) = TwoItems();
        var matcher = new CssSelectorMatcher();
        Assert.True(matcher.Matches(first, selector));
        Assert.False(matcher.Matches(second, selector));
    }

    [Theory]
    [InlineData(":nth-child(1 of\n:made-up)")]
    [InlineData(":nth-child(1 of :made-up)")]
    public void Gaps_In_The_Selectors_Behind_Of_Are_Reported(string selector) =>
        Assert.Contains(CssSelectorMatcher.DescribeGaps(selector), static gap => gap.Text.Contains("made-up"));

    [Theory]
    [InlineData("url(\"a(.png\"), url(\"b.png\")", "url(\"a(.png\"), url(\"b.png\")")]
    [InlineData("url('a).png'), url(b.png)", "url('a).png'), url(b.png)")]
    [InlineData("url(a\\(.png), url(b.png)", "url(a\\(.png), url(b.png)")]
    [InlineData("linear-gradient(red, blue), url(b.png)", "linear-gradient(red, blue), url(b.png)")]
    [InlineData("url(a.png),", "url(a.png)")]
    public void Background_Layers_Are_Not_Split_By_What_Is_In_A_String(string value, string images)
    {
        var declarations = new Dictionary<string, string> { ["background"] = value };
        CssStyleEngine.ExpandShorthands(declarations);
        Assert.Equal(images, declarations["background-image"]);
    }

    [Theory]
    [InlineData("p/* ) */", true)]
    [InlineData("div/* ) */", false)]
    [InlineData("body/* > */ > p", true)]
    [InlineData("p:is(.item/* ) */)", true)]
    [InlineData("p:is(/* , */.none)", false)]
    [InlineData("body >\n p", true)]
    [InlineData("body\u00a0p", false)] // One name, and not two.
    public void Selectors_Are_Not_Split_By_What_Is_In_A_Comment(string selector, bool matches) =>
        Assert.Equal(matches, new CssSelectorMatcher().Matches(TwoItems().First, selector));

    private static (DomElement First, DomElement Second) TwoItems()
    {
        var document = new DomDocument();
        var body = document.CreateElement("body");
        document.AppendChild(body);
        var first = document.CreateElement("p");
        var second = document.CreateElement("p");
        first.ClassName = second.ClassName = "item";
        body.AppendChild(first);
        body.AppendChild(second);
        return (first, second);
    }
}
