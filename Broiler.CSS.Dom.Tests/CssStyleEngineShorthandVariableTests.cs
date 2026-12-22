using Broiler.Dom;

namespace Broiler.CSS.Dom.Tests;

/// <summary>
/// A shorthand with a <c>var()</c>, which is split when that is substituted and not before (CSS
/// Variables 1 §3.2). The values are Chromium's, in the engine's spelling.
/// </summary>
public sealed class CssStyleEngineShorthandVariableTests
{
    private const string Variables =
        "section { --w: 2px; --s: dashed; --c: teal; --border: 3px dotted navy; --two: 1px 2px; --colors: teal navy; --empty: ; " +
        "--image: url(a.png); --layers: url(a.png) no-repeat, navy; --font: italic 700 14px/1.2 serif; --container: main / inline-size; } ";

    // The width was the color, as that is what an unknown word of a border is, and with that the width
    // was `medium`. Bootstrap 5 writes nearly every border like the first one: they were thick and black.
    [Theory]
    [InlineData("border: var(--w) solid var(--c)", "border-top-width: 2px; border-left-style: solid; border-bottom-color: teal")]
    [InlineData("border: var(--c) var(--s) var(--w)", "border-top-width: 2px; border-left-style: dashed; border-bottom-color: teal")]
    [InlineData("border: var(--border)", "border-top-width: 3px; border-left-style: dotted; border-bottom-color: navy")]
    [InlineData("border: calc(var(--w) * 2) solid red", "border-right-width: 4px; border-right-style: solid; border-right-color: red")]
    [InlineData("border: var(--none, 4px) solid var(--none, navy)", "border-top-width: 4px; border-top-style: solid; border-top-color: navy")]
    [InlineData("border: var(--empty) 1px solid var(--c)", "border-top-width: 1px; border-top-style: solid; border-top-color: teal")]
    [InlineData("border: env(--none, 4px) solid red", "border-top-width: 4px; border-top-style: solid; border-top-color: red")]
    [InlineData("border-top: var(--w) solid var(--c)", "border-top-width: 2px; border-top-style: solid; border-top-color: teal")]
    [InlineData("border-inline: var(--border)", "border-left-width: 3px; border-right-style: dotted; border-left-color: navy")]
    [InlineData("border-block: var(--w) solid var(--c)", "border-top-width: 2px; border-bottom-style: solid; border-top-color: teal")]
    [InlineData("border-style: solid; border-width: var(--two)", "border-top-width: 1px; border-right-width: 2px; border-left-width: 2px")]
    [InlineData("border-style: solid; border-width: var(--w) var(--two)", "border-top-width: 2px; border-right-width: 1px; border-bottom-width: 2px; border-left-width: 1px")]
    [InlineData("border: 1px solid; border-color: var(--colors)", "border-top-color: teal; border-right-color: navy")]
    [InlineData("outline: var(--w) solid var(--c)", "outline-width: 2px; outline-style: solid; outline-color: teal")]
    [InlineData("outline: var(--border)", "outline-width: 3px; outline-style: dotted; outline-color: navy")]
    [InlineData("margin: var(--two)", "margin-top: 1px; margin-right: 2px; margin-bottom: 1px; margin-left: 2px")]
    [InlineData("padding: var(--w) var(--two)", "padding-top: 2px; padding-right: 1px; padding-bottom: 2px; padding-left: 1px")]
    [InlineData("padding: var(--empty) 4px", "padding-top: 4px; padding-left: 4px")]
    [InlineData("margin-inline: var(--two)", "margin-left: 1px; margin-right: 2px")]
    [InlineData("padding-block: var(--two)", "padding-top: 1px; padding-bottom: 2px")]
    [InlineData("position: absolute; inset: var(--two)", "top: 1px; right: 2px; bottom: 1px; left: 2px")]
    [InlineData("background: var(--c)", "background-color: teal; background-image: none")]
    [InlineData("background: var(--image)", "background-color: transparent; background-image: url(a.png); background-repeat: repeat")]
    [InlineData("background: var(--c) var(--image) center/cover", "background-color: teal; background-image: url(a.png); background-position: center; background-size: cover")]
    [InlineData("background: var(--layers)", "background-color: navy; background-image: url(a.png), none; background-repeat: no-repeat, repeat")]
    [InlineData("font: var(--font)", "font-style: italic; font-weight: 700; font-size: 14px; line-height: 1.2; font-family: serif")]
    [InlineData("container: var(--container)", "container-name: main; container-type: inline-size")]
    public void A_Shorthand_Is_Split_Once_Its_Variables_Are_Known(string declarations, string expected) =>
        AssertStyle($"{Variables} div {{ {declarations} }}", expected);

    // The longhands take part in the cascade all the same.
    [Theory]
    [InlineData("div { border: var(--w) solid var(--c); border-top-color: red; }", "border-top-color: red; border-left-color: teal; border-top-width: 2px")]
    [InlineData("div { border-top-color: red; border: var(--w) solid var(--c); }", "border-top-color: teal")]
    [InlineData("div { border: 5px dotted red; border: var(--w) solid var(--c); }", "border-top-width: 2px; border-top-style: solid; border-top-color: teal")]
    [InlineData("div { border: var(--w) solid var(--c); border: 5px dotted red; }", "border-top-width: 5px; border-top-style: dotted; border-top-color: red")]
    [InlineData("div { border: var(--border); border: var(--w) solid var(--c); }", "border-top-width: 2px; border-top-style: solid; border-top-color: teal")]
    [InlineData("div { border: var(--w) solid var(--c) !important; border-top-width: 9px; }", "border-top-width: 2px")]
    [InlineData("div { border-width: 9px !important; border: var(--w) solid var(--c); }", "border-top-width: 9px; border-top-color: teal")]
    [InlineData("#box { border-left-width: 9px; } div { border: var(--w) solid var(--c); }", "border-left-width: 9px; border-top-width: 2px")]
    [InlineData("div { border: var(--w) solid var(--c); border-color: var(--colors); }", "border-top-width: 2px; border-top-color: teal; border-right-color: navy")]
    [InlineData("@layer a { div { border: var(--w) solid var(--c); } } @layer b { div { border: 5px dotted red; border-top: revert-layer; } }",
        "border-top-width: 2px; border-top-style: solid; border-top-color: teal; border-left-width: 5px")]
    [InlineData("div { --w: 7px; border: var(--w) solid var(--c); }", "border-top-width: 7px")]
    [InlineData("section { border: var(--w) solid var(--c); } div { border: inherit; }", "border-top-width: 2px; border-top-style: solid; border-top-color: teal")]
    [InlineData("section { border: 5px solid red; } div { border: var(--none, inherit); }", "border-top-width: 5px; border-top-style: solid; border-top-color: red")]
    [InlineData("div { font-size: 40px; font: var(--font); }", "font-size: 14px")]
    [InlineData("div { font: var(--font); font-size: 40px; }", "font-size: 40px; font-style: italic")]
    [InlineData("div { background-image: none; background: var(--image); }", "background-image: url(a.png)")]
    public void A_Shorthand_With_A_Variable_Keeps_Its_Place_In_The_Cascade(string css, string expected) =>
        AssertStyle(Variables + css, expected);

    // A variable that is not there makes the declaration invalid, but too late for an earlier one to stand
    // in: all longhands are unset. A longhand the value leaves out is reset as well.
    [Theory]
    [InlineData("border: 5px solid red; border: var(--none) solid navy", "border-top-width: 0px; border-top-style: none; border-top-color: rgb(0, 0, 0)")]
    [InlineData("border: 5px solid red; border: var(--w) solid var(--none)", "border-top-width: 0px; border-top-style: none")]
    [InlineData("border: 5px solid red; border: var(--w) solid", "border-top-width: 2px; border-top-color: rgb(0, 0, 0)")]
    [InlineData("margin: 5px; margin: var(--none)", "margin-top: 0px; margin-left: 0px")]
    [InlineData("margin: 5px; margin: var(--empty)", "margin-top: 0px; margin-left: 0px")]
    [InlineData("margin: 5px; margin: 1px var(--none)", "margin-top: 0px; margin-left: 0px")]
    [InlineData("background: red; background: var(--none) url(a.png)", "background-color: rgba(0, 0, 0, 0); background-image: none")]
    [InlineData("background: red; background: var(--colors)", "background-color: rgba(0, 0, 0, 0); background-image: none")]
    [InlineData("font: 30px serif; font: var(--none)", "font-size: 10px; font-family: monospace")]
    [InlineData("outline: 3px solid red; outline: var(--none) solid red", "outline-width: ; outline-style: ; outline-color: ")]
    [InlineData("outline: 3px solid red; outline: dotted var(--c)", "outline-width: ; outline-style: dotted; outline-color: teal")]
    public void An_Invalid_Shorthand_Unsets_Its_Longhands(string declarations, string expected) =>
        AssertStyle($"{Variables} section {{ font: 10px monospace; }} div {{ {declarations} }}", expected);

    [Fact]
    public void A_Shorthand_With_A_Variable_Styles_A_Pseudo_Element_And_An_Inline_Style()
    {
        var div = Box(style: "border: var(--w) solid var(--c)");
        var engine = EngineWith(Variables + "div { --w: 6px; } div::before { margin: var(--two); border: var(--w) solid; }");

        Assert.Equal("6px", engine.GetComputedStyle(div).GetPropertyValue("border-top-width"));
        Assert.Equal("teal", engine.GetCascadedStyle(div, includeInlineStyle: true)["border-top-color"]);
        Assert.Equal("6px", engine.GetComputedStyle(div, null, "::before").GetPropertyValue("border-top-width"));
        Assert.Equal("2px", engine.GetCascadedStyle(div, "::before")["margin-left"]);
    }

    /// <summary>The declared values are as written: a consumer asks them what a page has set, and not to what.</summary>
    [Fact]
    public void Declared_Values_Are_Not_Substituted()
    {
        var declared = EngineWith(Variables + "div { margin: 0 var(--w); font-size: 40px; font: var(--font); }")
            .GetCascadedDeclaredValues(Box());

        Assert.Equal("0 var(--w)", declared["margin"]);
        Assert.Equal("0", declared["margin-top"]);
        Assert.Equal("var(--w)", declared["margin-left"]);
        Assert.Equal("var(--font)", declared["font"]);
        Assert.False(declared.ContainsKey("font-size"));
    }

    /// <summary>Asserts <paramref name="expected"/>, both for the computed style and for the renderer's cascade.</summary>
    private static void AssertStyle(string css, string expected)
    {
        var box = Box();
        var engine = EngineWith(css);
        var computed = engine.GetComputedStyle(box);
        var cascaded = engine.GetCascadedStyle(box);
        foreach (var part in expected.Split("; "))
        {
            var (property, value) = (part[..part.IndexOf(':')], part[(part.IndexOf(':') + 2)..]);
            Assert.Equal(value, computed.GetPropertyValue(property));
            Assert.Equal(value, cascaded.GetValueOrDefault(property, string.Empty));
        }
    }

    private static CssStyleEngine EngineWith(string css)
    {
        var engine = new CssStyleEngine();
        engine.AddStyleSheet(new CssParser().ParseStyleSheet(css));
        return engine;
    }

    /// <summary>A <c>div</c> in a <c>section</c>.</summary>
    private static DomElement Box(string? style = null)
    {
        var document = new DomDocument();
        var html = document.CreateElement("html");
        document.AppendChild(html);
        var section = document.CreateElement("section");
        html.AppendChild(section);
        var box = document.CreateElement("div");
        box.Id = "box";
        if (style is not null)
            box.SetAttribute("style", style);
        section.AppendChild(box);
        return box;
    }
}
