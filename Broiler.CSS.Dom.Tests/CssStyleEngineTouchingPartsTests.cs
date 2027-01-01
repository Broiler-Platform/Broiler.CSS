using Broiler.Dom;

namespace Broiler.CSS.Dom.Tests;

/// <summary>
/// Two parts of a value need white space in between only where they would be read as one (CSS Syntax 3 §9), and
/// minifiers leave it out anywhere else.
/// <para>
/// REGRESSION GUARD: the engine split values at white space. <c>background: url(a.png)no-repeat</c> was repeated, as
/// all of it was the image, <c>inset: 0 100%auto auto</c> had <c>100%auto</c> on two sides, and
/// <c>border-radius: 10%calc(3px*1.5)</c> was dropped.
/// </para>
/// <para>
/// REGRESSION GUARD: layout splits at white space, too, and got a value as it was written. For
/// <c>background-position: 55%center</c> it found one part, which is no position.
/// </para>
/// </summary>
/// <remarks>The values are Chromium's, in the engine's spelling.</remarks>
public sealed class CssStyleEngineTouchingPartsTests
{
    private static (CssStyleEngine Engine, DomElement Element) Build(string declarations)
    {
        var document = new DomDocument();
        var html = document.CreateElement("html");
        document.AppendChild(html);
        var element = document.CreateElement("div");
        html.AppendChild(element);

        var engine = new CssStyleEngine();
        engine.AddStyleSheet(new CssParser().ParseStyleSheet($"div {{ {declarations} }}"));
        return (engine, element);
    }

    /// <summary>
    /// Asserts <paramref name="expected"/> for the renderer and for a script. The renderer gets <c>list-style</c> and
    /// not its longhands.
    /// </summary>
    private static void AssertStyle(string declarations, string expected)
    {
        var (engine, element) = Build(declarations);
        var cascaded = engine.GetCascadedStyle(element);
        var computed = engine.GetComputedStyle(element);
        foreach (var part in expected.Split("; "))
        {
            var property = part[..part.IndexOf(':')];
            Assert.Equal(part, $"{property}: {computed.GetPropertyValue(property)}");
            if (!property.StartsWith("list-style-", StringComparison.Ordinal))
                Assert.Equal(part, $"{property}: {cascaded.GetValueOrDefault(property)}");
        }
    }

    [Theory]
    // Behind a percentage, a function or a string.
    [InlineData("inset: 0 100%auto auto", "inset: 0 100% auto auto; top: 0; right: 100%; bottom: auto; left: auto")]
    [InlineData("margin: calc(100% - 20px)3px", "margin-top: calc(100% - 20px); margin-right: 3px; margin-bottom: calc(100% - 20px); margin-left: 3px")]
    [InlineData("border: rgb(0 0 0)2px solid", "border-top-width: 2px; border-top-style: solid; border-top-color: rgb(0 0 0)")]
    [InlineData("background: url(a.png)no-repeat", "background-image: url(a.png); background-repeat: no-repeat; background-color: transparent")]
    [InlineData("background: url(a\\).png)no-repeat", "background-image: url(a\\).png); background-repeat: no-repeat")]
    [InlineData("list-style: \"x\"inside", "list-style: \"x\" inside; list-style-type: \"x\"; list-style-position: inside")]
    // In front of a hash or a string.
    [InlineData("outline: 2px solid#00f", "outline-width: 2px; outline-style: solid; outline-color: #00f")]
    [InlineData("font: 12px/150%\"A B\",serif", "font-size: 12px; line-height: 18px; font-family: \"A B\",serif")]
    [InlineData("font: 12px'A B'", "font-size: 12px; font-family: 'A B'")]
    // In front of a number with a sign, or without a digit before the dot. Behind a number a sign starts another one.
    [InlineData("inset: -100vh 0 0-100vw", "top: -100vh; right: 0; bottom: 0; left: -100vw")]
    [InlineData("margin: 2px+3px auto.5px", "margin-top: 2px; margin-right: +3px; margin-bottom: auto; margin-left: .5px")]
    [InlineData("margin: 1e+1px+3px", "margin-top: 1e+1px; margin-right: +3px")]
    [InlineData("border-left: solid.5px#f00", "border-left-width: .5px; border-left-style: solid; border-left-color: #f00")]
    // On both sides of a slash, which separates two parts by itself.
    [InlineData("background: #fff url(a.png)50%0/10%auto no-repeat", "background-color: #fff; background-image: url(a.png); " +
        "background-position: 50% 0; background-size: 10% auto; background-repeat: no-repeat")]
    // For the start and the end of an axis.
    [InlineData("margin-inline: 50%auto", "margin-left: 50%; margin-right: auto")]
    [InlineData("direction: rtl; padding-inline: 0+3px", "padding-left: +3px; padding-right: 0")]
    [InlineData("border-block-end: solid.5px#f00", "border-bottom-width: .5px; border-bottom-style: solid; border-bottom-color: #f00")]
    // Next to a variable, and in one.
    [InlineData("--a: 1px; margin: var(--a) 50%auto", "margin-top: 1px; margin-right: 50%; margin-bottom: auto")]
    [InlineData("--b: solid.5px#f00; border-top: var(--b)", "border-top-width: .5px; border-top-style: solid; border-top-color: #f00")]
    public void A_Shorthand_Is_Taken_Apart(string declarations, string expected) => AssertStyle(declarations, expected);

    /// <summary>Layout takes these apart, and so does a script.</summary>
    [Theory]
    [InlineData("border-radius", "10%calc(3px*1.5)", "10% 4.5px")]
    [InlineData("border-radius", "10%calc(100% - 3px)/5px+2px", "10% calc(100% - 3px)/5px +2px")]
    [InlineData("border-top-left-radius", "10%3px", "10% 3px")]
    [InlineData("list-style", "url(a.png)inside", "url(a.png) inside")]
    [InlineData("background-position", "55%center", "55% center")]
    [InlineData("background-position", "0-3px,1px.5px", "0 -3px,1px .5px")]
    // An escape starts a word: the keyword `center`, or a name, which stays as it is written.
    [InlineData("background-position", "5%\\63 enter", "5% center")]
    [InlineData("font", "5%\\66 oo", "5% \\66 oo")]
    [InlineData("transform-origin", "100%0", "100% 0")]
    [InlineData("transform", "scaleY(5)translate(.32rem,50%)", "scaleY(5) translate(.32rem,50%)")]
    [InlineData("quotes", "\"a\"\"b\"", "\"a\" \"b\"")]
    [InlineData("border-spacing", "2px.5px", "2px .5px")]
    [InlineData("background-position", "var(--p)", "55% center")]
    [InlineData("background-position", "5%var(--none, 3px)", "5% 3px")]
    public void Any_Other_Value_Gets_White_Space(string property, string value, string expected) =>
        AssertStyle($"--p: 55%center; {property}: {value}", $"{property}: {expected}");

    [Theory]
    // A comma and a slash separate two parts, and a bracket is where one starts or ends.
    [InlineData("transition-duration", "1s,.5s")]
    [InlineData("grid-row", "1/-1")]
    [InlineData("font-family", "\"A\",B,'C D'")]
    [InlineData("grid-template-columns", "[a]1px[b]")]
    // One name, or one number with a unit.
    [InlineData("font-family", "Font\\ 5\\+B")]
    [InlineData("container-name", "main\\")] // the parser takes off the space that is escaped
    [InlineData("transition-timing-function", "ease-in-out")]
    [InlineData("content", "\"100%auto\"")]
    // What is in a function goes with it.
    [InlineData("background-image", "linear-gradient(red 25%50%,blue)")]
    [InlineData("background-image", "url(100%auto.png)")]
    // No CSS, for a property that takes any value, as the engine does not know it.
    [InlineData("behavior", "2px(3px)")]
    [InlineData("behavior", "progid:DXImageTransform.Microsoft.Alpha(opacity=50)")]
    [InlineData("behavior", "$a+$b")]
    // The text of a custom property is its value.
    [InlineData("--c", "100%auto")]
    public void Nothing_Else_Does(string property, string value) =>
        AssertStyle($"{property}: {value}", $"{property}: {value}");

    [Theory]
    [InlineData("margin: 9px; margin: calc(10px * max(1, 2))3px", "margin-top: 20px; margin-right: 3px")]
    [InlineData("background: red; background: 3%center navy", "background-color: navy; background-position: 3% center")]
    [InlineData("border-radius: 9px; border-radius: 10%3px", "border-radius: 10% 3px")]
    // Each part of these has to be valid, and there must not be too many.
    [InlineData("margin: 9px; margin: 5%3", "margin-top: 9px")]
    [InlineData("margin: 9px; margin: 0-3", "margin-top: 9px")]
    [InlineData("margin-inline: 9px; margin-inline: 5%3px 1px", "margin-left: 9px")]
    [InlineData("margin-block-start: 9px; margin-block-start: 5%3px", "margin-top: 9px")]
    [InlineData("border-radius: 9px; border-radius: 1px-2px", "border-radius: 9px")]
    [InlineData("border-radius: 9px; border-radius: 1px 2px 3px 4%5px", "border-radius: 9px")]
    [InlineData("background: red; background: #00f#f00", "background-color: red")]
    [InlineData("--v: 1px 2px 3px 4%5px; margin: 9px; margin: var(--v)", "margin-top: 0px")]
    public void A_Declaration_Is_Checked_Part_By_Part(string declarations, string expected) => AssertStyle(declarations, expected);

    /// <summary>What a consumer finds that asks for the declared values, and splits them as layout does.</summary>
    [Fact]
    public void The_Declared_Values_Have_White_Space_As_Well()
    {
        var (engine, element) = Build("inset: 0 100%auto auto; margin: var(--a)0 calc(1px + 1px)3px; --a: 100%auto");
        var declared = engine.GetCascadedDeclaredValues(element);

        Assert.Equal("0 100% auto auto", declared["inset"]);
        Assert.Equal("auto", declared["left"]);
        Assert.Equal("var(--a) 0 calc(1px + 1px) 3px", declared["margin"]);
        Assert.Equal("100%auto", declared["--a"]);
    }

    [Fact]
    public void An_Inline_Style_And_A_Pseudo_Element_Have_Them_Too()
    {
        var (engine, element) = Build("color: red");
        element.SetAttribute("style", "margin: 100%auto; background-position: 55%center");
        engine.AddStyleSheet(new CssParser().ParseStyleSheet("div::before { padding: 5%3px; transform-origin: 100%0 }"));
        var inline = engine.GetCascadedStyle(element, includeInlineStyle: true);
        var before = engine.GetComputedStyle(element, pseudoElement: "::before");

        Assert.Equal("100%", inline["margin-top"]);
        Assert.Equal("auto", inline["margin-left"]);
        Assert.Equal("55% center", inline["background-position"]);
        Assert.Equal("3px", before.GetPropertyValue("padding-right"));
        Assert.Equal("100% 0", before.GetPropertyValue("transform-origin"));
    }
}
