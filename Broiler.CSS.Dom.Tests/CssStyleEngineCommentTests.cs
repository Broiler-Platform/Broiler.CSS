using Broiler.Dom;

namespace Broiler.CSS.Dom.Tests;

/// <summary>
/// A comment between two values separates them, and is no white space (CSS Syntax 3 §4.3.2).
/// <para>
/// REGRESSION GUARD: the parser took it out and left nothing. <c>margin: 1px/**/2px</c> was one number with the unit
/// <c>px2px</c>, and the declaration was dropped, while <c>color: re/**/d</c> was red.
/// </para>
/// </summary>
/// <remarks>The expected values are the ones that Chromium 159 has, in the engine's spelling.</remarks>
public sealed class CssStyleEngineCommentTests
{
    /// <summary>A <c>b</c> with the inline <paramref name="style"/> in a <c>div</c>.</summary>
    private static DomElement CreateElement(string? style = null)
    {
        var document = new DomDocument();
        var parent = document.CreateElement("div");
        parent.SetAttribute("class", "a");
        document.AppendChild(parent);
        var element = document.CreateElement("b");
        element.SetAttribute("class", "x y");
        if (style is not null)
            element.SetAttribute("style", style);
        parent.AppendChild(element);
        return element;
    }

    private static string ValueOf(string property, string css, string? style = null)
    {
        var engine = new CssStyleEngine();
        engine.AddStyleSheet(new CssParser().ParseStyleSheet(css));
        return engine.GetComputedStyle(CreateElement(style)).GetPropertyValue(property);
    }

    [Theory]
    [InlineData("margin: 1px/**/2px", "margin-top: 1px; margin-right: 2px")]
    [InlineData("margin: 1px/**/-2px/* c *//**/auto", "margin-top: 1px; margin-right: -2px; margin-bottom: auto")]
    [InlineData("margin: 0/**/.5px", "margin-top: 0; margin-right: .5px")]
    [InlineData("margin: 1px/**/calc(1px + 1px)", "margin-top: 1px; margin-right: 2px")]
    [InlineData("animation: k 1s/**/ease-in", "animation-name: k; animation-duration: 1s; animation-timing-function: ease-in")]
    [InlineData("transition: opacity 1s/**/ease-in", "transition: opacity 1s ease-in")]
    [InlineData("border-top: 1px/**/solid/**/red", "border-top-width: 1px; border-top-style: solid; border-top-color: red")]
    [InlineData("background: red/**/url(a.png)", "background-color: red; background-image: url(a.png)")]
    [InlineData("font-family: a/**/b", "font-family: a b")]
    public void A_Comment_Separates_Two_Values(string declaration, string expected)
    {
        var (name, value) = (declaration[..declaration.IndexOf(':')], declaration[(declaration.IndexOf(':') + 2)..]);
        foreach (var part in expected.Split("; "))
        {
            var property = part[..part.IndexOf(':')];
            Assert.Equal(part, $"{property}: {ValueOf(property, $"b {{ {declaration} }}")}");
            // The end of the sheet closes the rule, and a comment.
            Assert.Equal(part, $"{property}: {ValueOf(property, $"b {{ {declaration}/* c")}");
            Assert.Equal(part, $"{property}: {ValueOf(property, "", declaration)}");
            Assert.Equal(part, $"{property}: {ValueOf(property, $"b {{ --v: {value}; {name}: var(--v) }}")}");
        }
    }

    /// <summary>What a comment divides is not one token, and the declaration in front stays.</summary>
    [Theory]
    [InlineData("margin-top: 1/**/px")]
    [InlineData("margin-top: 1/**/%")]
    [InlineData("margin-top: -/**/1px")]
    [InlineData("margin-top: calc/**/(1px)")]
    [InlineData("mar/**/gin-top: 1px")]
    // An operator needs white space on both sides.
    [InlineData("margin-top: calc(1px/**/+ 2px)")]
    [InlineData("margin-top: calc(1px/**/- 2px)")]
    [InlineData("margin-top: calc(5px -/**/2px)")]
    [InlineData("color: re/**/d")]
    [InlineData("color: #/**/f00")]
    [InlineData("color: #f/**/00")]
    [InlineData("color: red ! import/**/ant")]
    public void A_Comment_Joins_Nothing(string declaration)
    {
        Assert.Equal("9px", ValueOf("margin-top", $"b {{ margin-top: 9px; {declaration} }}"));
        Assert.Equal("lime", ValueOf("color", $"b {{ color: lime; {declaration} }}"));
    }

    [Theory]
    [InlineData("margin-top/**/:/**/3px/**/")]
    [InlineData("margin-top: 3px/**/!/**/important; margin-top: 4px")]
    [InlineData("margin-top: calc(5px /**/- 2px)")]
    [InlineData("margin-top: max(1px/**/,/**/3px)")]
    [InlineData("margin-top: var(--none/**/,/**/3px)")]
    public void A_Comment_Changes_Nothing_Elsewhere(string declarations) =>
        Assert.Equal("3px", ValueOf("margin-top", $"b {{ {declarations} }}"));

    /// <summary>
    /// A custom property goes into other values, where its comments count as well. Chromium gives a script the comment,
    /// <c>1px/**/2px</c>, and here it is a space.
    /// </summary>
    [Fact]
    public void A_Custom_Property_Keeps_Its_Values_Apart()
    {
        Assert.Equal("1px 2px", ValueOf("--x", "b { --x: 1px/**/2px }"));
        Assert.Equal("1px 2px", ValueOf("--x", "@property --x { syntax: '*'; inherits: false; initial-value: 1px/**/2px }"));
        Assert.Equal("", ValueOf("--xy", "b { --x/**/y: 1px }"));
        Assert.Equal("2px", ValueOf("margin-right", "b { --x: 2px; margin: 1px/**/var(--x) }"));
        // `#` and a function, which is invalid only once it is substituted.
        Assert.Equal("rgb(0, 0, 0)", ValueOf("color", "b { --x: f00; color: lime; color: #/**/var(--x) }"));
    }

    /// <summary>In a selector a space is a combinator, so a comment still leaves nothing there.</summary>
    [Theory]
    [InlineData(".x/**/.y", true)]
    [InlineData("b/**/.x/**/:first-child", true)]
    [InlineData(":is(.x/**/.y)", true)]
    [InlineData(".a/**/.x", false)]
    [InlineData(".a/**/ .x", true)]
    [InlineData(".a/**/>/**/.x", true)]
    [InlineData(".none/**/,/**/.y", true)]
    public void A_Comment_In_A_Selector_Is_No_Combinator(string selector, bool matches)
    {
        var expected = matches ? "2px" : "0px";
        Assert.Equal(expected, ValueOf("margin-right", $"{selector} {{ margin-right: 2px }}"));
        Assert.Equal(expected, ValueOf("margin-right", $"@scope ({selector}) {{ :scope {{ margin-right: 2px }} }}"));
        Assert.Equal(matches && !selector.Contains(".a", StringComparison.Ordinal) ? "2px" : "0px",
            ValueOf("margin-right", $".a {{ {selector} {{ margin-right: 2px }} }}"));
    }
}
