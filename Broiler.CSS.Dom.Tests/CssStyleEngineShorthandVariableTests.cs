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
    [InlineData("inset-inline: var(--two)", "left: 1px; right: 2px")]
    [InlineData("direction: rtl; inset-inline: var(--two)", "left: 2px; right: 1px")]
    [InlineData("border-inline-start: var(--border)", "border-left-width: 3px; border-left-style: dotted; border-left-color: navy")]
    [InlineData("border-style: solid; border-block-width: var(--two)", "border-top-width: 1px; border-bottom-width: 2px")]
    [InlineData("position: absolute; inset: var(--two)", "top: 1px; right: 2px; bottom: 1px; left: 2px")]
    [InlineData("background: var(--c)", "background-color: teal; background-image: none")]
    [InlineData("background: var(--image)", "background-color: transparent; background-image: url(a.png); background-repeat: repeat")]
    [InlineData("background: var(--c) var(--image) center/cover", "background-color: teal; background-image: url(a.png); background-position: center; background-size: cover")]
    [InlineData("background: var(--layers)", "background-color: navy; background-image: url(a.png), none; background-repeat: no-repeat, repeat")]
    [InlineData("font: var(--font)", "font-style: italic; font-weight: 700; font-size: 14px; line-height: 1.2; font-family: serif")]
    [InlineData("container: var(--container)", "container-name: main; container-type: inline-size")]
    [InlineData("overflow: var(--none, hidden scroll)", "overflow-x: hidden; overflow-y: scroll")]
    [InlineData("overscroll-behavior: contain var(--none, none)", "overscroll-behavior-x: contain; overscroll-behavior-y: none")]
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

    // The same goes for a variable that is there and does not fit: with a part too many, or a wrong one. The
    // others were taken for the longhands they are for, and `margin: var(--v)` with `1px red` had two red ones.
    [Theory]
    [InlineData("--v: 1px 2px 3px 4px 5px; margin: var(--v)")]
    [InlineData("--v: 1px red; margin: var(--v)")]
    [InlineData("--v: 1px 2; margin: var(--v)")]
    [InlineData("--v: 5%2; margin: var(--v)")]
    [InlineData("--v: 1px 2-3px; margin: var(--v)")]
    [InlineData("--v: calc(1 + 1); margin: var(--v)")]
    [InlineData("--v: 1deg; margin: var(--v)")]
    [InlineData("--v: 1px; margin: var(--v) var(--none, inherit)")]
    [InlineData("--v: 1px 2px 3px; margin-block: var(--v)")]
    [InlineData("--v: 1%2%3%; margin-block: var(--v)")]
    [InlineData("--v: 1px 2px 3px; margin-inline: var(--v)")]
    [InlineData("--v: 1px solid; inset: var(--v)")]
    [InlineData("--v: 1px 2px 3px; inset-block: var(--v)")]
    [InlineData("--v: 1px red; inset-inline: var(--v)")]
    [InlineData("--v: 10%; scroll-margin-block: var(--v)")]
    [InlineData("--v: 1px 2px 3px; scroll-margin-inline: var(--v)")]
    [InlineData("--v: -1px; scroll-padding-block: var(--v)")]
    [InlineData("--v: auto 1px 2px; scroll-padding-inline: var(--v)")]
    [InlineData("--v: -1px; padding: var(--v)")]
    [InlineData("--v: 5%-1px; padding: var(--v)")]
    [InlineData("--v: -1dvh; padding: 1px var(--v)")]
    [InlineData("--v: auto; padding: var(--v)")]
    [InlineData("--v: 1px 2px 3px; padding: var(--v) var(--v)")]
    [InlineData("--v: 1px 2px 3px; padding-block: var(--v)")]
    [InlineData("--v: -1px; padding-inline: 1px var(--v)")]
    [InlineData("--v: 1px solid red blue; border: var(--v)")]
    [InlineData("--v: 1px 2px; border: var(--v) solid")]
    [InlineData("--v: solid dotted; border-left: var(--v)")]
    [InlineData("--v: 1px solid bogus; border-top: var(--v)")]
    [InlineData("--v: 1px solid #12345; border-right: var(--v)")]
    [InlineData("--v: 1px solid rgb(1, 2); border: var(--v)")]
    [InlineData("--v: 10%; border-bottom: var(--v) solid")]
    [InlineData("--v: 5; border-inline: var(--v) solid")]
    [InlineData("--v: auto; border-block: var(--v)")]
    [InlineData("--v: 1px 2px; border-block-start: var(--v)")]
    [InlineData("--v: solid dotted; border-block-end: var(--v)")]
    [InlineData("--v: 1px solid red blue; border-inline-start: var(--v)")]
    [InlineData("--v: 5; border-inline-end: var(--v)")]
    [InlineData("--v: 1px 2px 3px; border-inline-width: var(--v)")]
    [InlineData("--v: 1px red; border-block-width: var(--v)")]
    [InlineData("--v: solid dotted dashed; border-inline-style: var(--v)")]
    [InlineData("--v: red blue red; border-inline-color: var(--v)")]
    [InlineData("--v: 1px; border-block-color: var(--v)")]
    [InlineData("--v: 1px solid; border-width: var(--v)")]
    [InlineData("--v: -1px; border-width: var(--v)")]
    [InlineData("--v: 1px 2px 3px; border-width: var(--v) var(--v)")]
    [InlineData("--v: solid 1px; border-style: var(--v)")]
    [InlineData("--v: red blue red blue red; border-color: var(--v)")]
    [InlineData("--v: rgb(1, 2); border-color: var(--v)")]
    [InlineData("--v: hidden; outline: var(--v)")]
    [InlineData("--v: 1px auto solid; outline: var(--v)")]
    [InlineData("--v: 12px; font: var(--v)")]
    [InlineData("--v: serif; font: var(--v)")]
    [InlineData("--v: 12 serif; font: var(--v)")]
    [InlineData("--v: -12px serif; font: var(--v)")]
    [InlineData("--v: 12px/-1 serif; font: var(--v)")]
    [InlineData("--v: bogus 12px serif; font: var(--v)")]
    [InlineData("--v: bold 300 12px serif; font: var(--v)")]
    [InlineData("--v: 12px serif,; font: var(--v)")]
    [InlineData("--v: 12px serif 5px; font: var(--v)")]
    [InlineData("--v: 12px inherit; font: var(--v)")]
    [InlineData("--v: 12px \"A\" B; font: var(--v)")]
    [InlineData("--v: bogus; background: var(--v)")]
    [InlineData("--v: rgb(1, 2, 3) rgb(4, 5, 6); background: var(--v)")]
    [InlineData("--v: rgb(1, 2, 3), url(a.png); background: var(--v)")]
    [InlineData("--v: ; background: var(--v), red")]
    [InlineData("--v: url(a.png) url(b.png); background: var(--v)")]
    [InlineData("--v: 1px red 2px; background: var(--v)")]
    [InlineData("--v: left right; background: var(--v)")]
    [InlineData("--v: red / 5px; background: var(--v)")]
    [InlineData("--v: left / -5px; background: var(--v)")]
    [InlineData("--v: left / 5px 6px 7px; background: var(--v)")]
    [InlineData("--v: left/cover 5px; background: var(--v)")]
    [InlineData("--v: left /; background: var(--v)")]
    [InlineData("--v: fixed local; background: var(--v)")]
    [InlineData("--v: repeat-x no-repeat; background: var(--v)")]
    [InlineData("--v: content-box content-box content-box; background: var(--v)")]
    [InlineData("--v: main / bogus; container: var(--v)")]
    [InlineData("--v: hidden none; overflow: var(--v)")]
    [InlineData("--v: hidden scroll; overflow: var(--v) auto")]
    [InlineData("--v: hidden; overscroll-behavior: var(--v)")]
    [InlineData("--v: square circle; list-style: var(--v)")]
    [InlineData("--v: none; list-style: var(--v) none square")]
    [InlineData("--v: 1px; list-style: var(--v)")]
    public void A_Variable_That_Does_Not_Fit_Unsets_The_Longhands(string declarations)
    {
        var shorthand = declarations.Split(';')[^1].Split(':')[0].Trim();

        Assert.Equal(StyleOf($"{Earlier} {shorthand}: unset"), StyleOf($"{Earlier} {declarations}"));
        Assert.NotEqual(StyleOf(Earlier), StyleOf($"{Earlier} {declarations}"));
    }

    // Every longhand is declared before. An invalid shorthand has won over that all the same.
    private const string Earlier =
        "margin: 9px; padding: 9px; inset: 9px; border: 9px dotted blue; outline: 9px dotted blue; font: 9px Nine; " +
        "background: url(9.png) 9px 9px / 9px round fixed content-box blue; container: nine / size; list-style: url(9.png) inside nine; " +
        "overflow: auto; overscroll-behavior: contain; " +
        "scroll-margin-block: 9px; scroll-margin-inline: 9px; scroll-padding-block: 9px; scroll-padding-inline: 9px;";

    // A unit or a function that the engine does not know may fit, and the other parts are not lost for it.
    [Theory]
    [InlineData("--v: 1cqw round(1.4px, 1px); margin: var(--v)", "margin-top: 1cqw; margin-right: round(1.4px, 1px)")]
    [InlineData("--v: 1px solid if(else: red); border: var(--v)", "border-left-style: solid; border-left-color: if(else: red)")]
    [InlineData("--v: 1px solid -webkit-link; border: var(--v)", "border-left-style: solid; border-left-color: -webkit-link")]
    [InlineData("--v: linear-gradient(red, blue) text; background: var(--v)", "background-image: linear-gradient(red, blue)")]
    [InlineData("--v: condensed oblique 10deg 12px -apple-system, A\\ B; font: var(--v)", "font-size: 12px; font-family: -apple-system, A\\ B")]
    // Nor for a calculation that comes out below the range, which is brought into it, or for a negative 0.
    [InlineData("--v: 1px calc(0px - 1px); padding: var(--v)", "padding-top: 1px")]
    [InlineData("--v: 1px -0px; padding: var(--v)", "padding-top: 1px; padding-right: -0px")]
    public void What_The_Engine_Cannot_Judge_Fits(string declarations, string expected) =>
        AssertStyle($"div {{ {declarations} }}", expected);

    /// <summary>The unitless-length quirk holds for a value out of a variable too.</summary>
    [Fact]
    public void A_Number_Is_A_Length_Only_In_Quirks_Mode()
    {
        const string Css = "div { --v: 1px 5; margin: var(--v); }";
        AssertStyle(Css, "margin-top: 0px; margin-right: 0px");

        CssDocumentMode.QuirksMode = true;
        try
        {
            AssertStyle(Css, "margin-top: 1px; margin-right: 5");
        }
        finally
        {
            CssDocumentMode.QuirksMode = false;
        }
    }

    /// <summary>
    /// A shorthand has the style of its value written out, whichever of its parts a variable stands for: one of
    /// them, several in a row or all.
    /// </summary>
    [Theory]
    [InlineData("margin", "1px|2%|calc(1em + 1px)|auto")]
    [InlineData("padding", "1px|2%|calc(1em + 1px)|0")]
    [InlineData("inset", "1px|auto|2%|0")]
    [InlineData("border", "thin|dashed|rgb(1, 2, 3)")]
    [InlineData("border-left", "red|solid|calc(1px + 1px)")]
    [InlineData("border-top", "solid|2px")]
    [InlineData("border-right", "none")]
    [InlineData("border-bottom", "1px|double|currentcolor")]
    [InlineData("border-width", "1px|medium|.5em|0")]
    [InlineData("border-style", "solid|none|hidden|inset")]
    [InlineData("border-color", "red|#0f08|hsl(120, 50%, 50%)|transparent")]
    [InlineData("outline", "2px|auto|blue")]
    [InlineData("font", "italic|small-caps|300|1.5em|/|normal|\"A B\",|Open|Sans,|serif")]
    [InlineData("background", "url(a.png)|1px|2%|/|auto|3px|repeat-x|local|padding-box|border-box,|linear-gradient(red, blue),|center|red")]
    [InlineData("container", "side|main|/|inline-size")]
    [InlineData("list-style", "none|inside|url(a.png)")]
    [InlineData("list-style", "outside|\"a  b\"")]
    [InlineData("margin-block", "1px|auto")]
    [InlineData("margin-inline", "-1px|2%")]
    [InlineData("padding-block", "1px|2%")]
    [InlineData("inset-inline", "auto|-1px")]
    [InlineData("scroll-margin-inline", "-1px|2px")]
    [InlineData("scroll-padding-block", "auto|2%")]
    [InlineData("padding-inline", "1em")]
    [InlineData("border-inline", "1px|solid|red")]
    [InlineData("border-block", "dotted|thick")]
    [InlineData("border-inline-end", "1px|solid|red")]
    [InlineData("border-block-width", "1px|thick")]
    [InlineData("border-inline-style", "dotted|none")]
    [InlineData("border-block-color", "red|teal")]
    public void A_Variable_Changes_Nothing_About_The_Value(string shorthand, string value)
    {
        var parts = value.Split('|');
        var written = StyleOf($"{shorthand}: {string.Join(' ', parts)}");

        for (var start = 0; start < parts.Length; start++)
        {
            for (var end = start + 1; end <= parts.Length; end++)
            {
                var text = string.Join(' ', [.. parts[..start], "var(--v)", .. parts[end..]]);
                Assert.Equal(written, StyleOf($"--v: {string.Join(' ', parts[start..end])}; {shorthand}: {text}"));
            }
        }
    }

    // White space is not needed between two tokens, and minifiers leave it out. The two were put together:
    // `margin: var(--a)0` with `1px` was `1px0`.
    [Theory]
    [InlineData("--a: 1px; --b: 2px; margin: var(--a)var(--b)", "margin-top: 1px; margin-right: 2px")]
    [InlineData("--a: 1px; margin: 0 var(--a)0 2%", "margin-top: 0; margin-right: 1px; margin-bottom: 0; margin-left: 2%")]
    [InlineData("--a: 1px; margin: var(--a)-2px", "margin-top: 1px; margin-right: -2px")]
    [InlineData("--a: 1px; margin: var(--a)+2px", "margin-top: 1px; margin-right: +2px")]
    [InlineData("--a: 10%; margin: var(--a).5px", "margin-top: 10%; margin-right: .5px")]
    [InlineData("--a: 1px; --m: var(--a)2px; margin: var(--m)", "margin-top: 1px; margin-right: 2px")]
    [InlineData("margin: var(--none, 1px)var(--none, 2px)", "margin-top: 1px; margin-right: 2px")]
    [InlineData("--w: 1px; border: var(--w)solid#f00", "border-left-width: 1px; border-left-style: solid; border-left-color: #f00")]
    // The same goes for a function that is written out next to one, also when it becomes a number.
    [InlineData("--a: 1px; margin: calc(var(--a) + 1em)0 var(--a)", "margin-top: calc(1px + 1em); margin-right: 0; margin-bottom: 1px")]
    [InlineData("--a: 1px; margin: calc(var(--a)*2)0 var(--a)", "margin-top: 2px; margin-right: 0; margin-bottom: 1px")]
    [InlineData("--a: 12px; font: var(--a)\"A B\"", "font-size: 12px; font-family: \"A B\"")]
    [InlineData("--f: 12px\"A\\\"B\",C\\\"D,E; font: var(--f)", "font-size: 12px; font-family: \"A\\\"B\",C\\\"D,E")]
    [InlineData("--f: calc(20px / 2)/calc(1 + 1) serif; font: var(--f)", "font: 10px/2 serif; font-size: 10px; line-height: 2")]
    [InlineData("--a: url(a.png); background: var(--a)center/cover", "background-image: url(a.png); background-position: center; background-size: cover")]
    // And for a property that is no shorthand.
    [InlineData("--a: 1px; border-radius: 0 var(--a)0 2px", "border-radius: 0 1px 0 2px")]
    [InlineData("--a: inset; --b: red; box-shadow: var(--a)0 0 0 calc(1px + 1px)var(--b)", "box-shadow: inset 0 0 0 2px red")]
    [InlineData("--a: 1px; width: calc(var(--a)*2)", "width: 2px")]
    // A number and a unit are two tokens, which make no length.
    [InlineData("--a: 5; margin: 1px; margin: var(--a)px", "margin-top: 0px")]
    [InlineData("--a: 5; margin: 1px; margin: var(--a)%", "margin-top: 0px")]
    public void Tokens_That_Touch_Stay_Apart(string declarations, string expected) =>
        AssertStyle($"div {{ {declarations} }}", expected);

    // A variable can bring them along as well.
    [Theory]
    [InlineData("--v: 5%auto 0-1px; margin: var(--v)", "margin-top: 5%; margin-right: auto; margin-bottom: 0; margin-left: -1px")]
    [InlineData("--v: 5%1px+2px.5em; padding: var(--v)", "padding-top: 5%; padding-right: 1px; padding-bottom: +2px; padding-left: .5em")]
    [InlineData("--v: auto.5px; inset-inline: var(--v)", "left: auto; right: .5px")]
    [InlineData("--v: 3%center navy; background: var(--v)", "background-position: 3% center; background-color: navy")]
    [InlineData("--v: url(a.png)0 5%/50%auto#fff; background: var(--v)",
        "background-image: url(a.png); background-position: 0 5%; background-size: 50% auto; background-color: #fff")]
    [InlineData("--v: 12px/150%serif; font: var(--v)", "font-size: 12px; line-height: 18px; font-family: serif")]
    [InlineData("--v: italic.5rem\"A B\",serif; font: var(--v)", "font-style: italic; font-family: \"A B\",serif")]
    public void Parts_That_Touch_In_A_Variable_Are_Split(string declarations, string expected) =>
        AssertStyle($"div {{ {declarations} }}", expected);

    // Without a variable, a shorthand was split at white space alone, and one of its checks could drop it for that.
    [Theory]
    [InlineData("inset: 0 100%auto auto", "top: 0; right: 100%; bottom: auto; left: auto")]
    [InlineData("inset: -100vh 0 0-100vw", "top: -100vh; right: 0; bottom: 0; left: -100vw")]
    [InlineData("margin: calc(100% - 20px)3px",
        "margin-top: calc(100% - 20px); margin-right: 3px; margin-bottom: calc(100% - 20px); margin-left: 3px")]
    [InlineData("margin: 9px; margin: calc(10px * max(1, 2))3px", "margin-top: 20px; margin-right: 3px; margin-bottom: 20px; margin-left: 3px")]
    [InlineData("background: url(a.png)no-repeat", "background-image: url(a.png); background-repeat: no-repeat; background-color: transparent")]
    [InlineData("background: red; background: 3%center navy", "background-color: navy; background-position: 3% center; background-image: none")]
    [InlineData("border: rgb(0 0 0)2px solid", "border-top-width: 2px; border-right-style: solid; border-bottom-color: rgb(0 0 0)")]
    [InlineData("border-radius: 9px; border-radius: 10%calc(3px*1.5)", "border-radius: 10% 4.5px")]
    [InlineData("margin-inline: 9px; margin-inline: 5%auto", "margin-left: 5%; margin-right: auto")]
    [InlineData("direction: rtl; margin-inline: 9px; margin-inline: 5%auto", "margin-left: auto; margin-right: 5%")]
    [InlineData("writing-mode: vertical-rl; padding-block: calc(100% - 20px)3px", "padding-right: calc(100% - 20px); padding-left: 3px")]
    [InlineData("border-inline: rgb(0 0 0)2px solid", "border-left-width: 2px; border-right-style: solid; border-left-color: rgb(0 0 0)")]
    [InlineData("border-block-end: 2px solid#f00", "border-bottom-width: 2px; border-bottom-style: solid; border-bottom-color: #f00")]
    // An invalid one is still dropped, for a number without a unit and for a color too many.
    [InlineData("margin: 9px; margin: 5%3", "margin-top: 9px; margin-right: 9px")]
    [InlineData("background: blue; background: red#00f", "background-color: blue")]
    public void Parts_That_Touch_Are_Split_Without_A_Variable_Too(string declarations, string expected) =>
        AssertStyle($"div {{ {declarations} }}", expected);

    // Only a shorthand is split. A longhand may have several parts as well, and stays as it is written.
    [Theory]
    [InlineData("background-position", "3%center")]
    [InlineData("background-size", "50%auto")]
    [InlineData("border-spacing", "calc(1px + 1vw)3px")]
    [InlineData("box-shadow", "0 0 5px rgb(0 0 0)inset")]
    [InlineData("text-shadow", "0 0 0#000")]
    [InlineData("transform", "translateX(5%)scale(2)")]
    public void A_Longhand_Stays_As_It_Is_Written(string property, string value) =>
        AssertStyle($"div {{ {property}: {value} }}", $"{property}: {value}");

    /// <summary>
    /// A shorthand has the same style with and without the white space at each <c>|</c> in <paramref name="value"/>, where
    /// CSS needs none, written out or with a variable.
    /// </summary>
    [Theory]
    [InlineData("margin", "5%|auto|+1px|.5em")]
    [InlineData("padding", "calc(1em + 1px)|5%|calc(100% - 1px)|0")]
    [InlineData("inset", "0|-1px auto|.5em")]
    [InlineData("border", "rgb(1, 2, 3)|2px dashed")]
    [InlineData("border-left", "solid|#f00|+2px")]
    [InlineData("border-width", "calc(1em + 1px)|thin|.5em|+1px")]
    [InlineData("border-color", "red|#0f08 rgb(1 2 3)|hsl(120, 50%, 50%)")]
    [InlineData("border-radius", "5%|1px|.5em / 1%|calc(1em + 1px)|2%")]
    [InlineData("outline", "auto|#f00|.5em")]
    [InlineData("font", "italic|.5em/150%|\"A B\", serif")]
    [InlineData("font", "bold calc(1em + 1px)/calc(1em + 2px)|Open Sans, 'B'")]
    [InlineData("background", "url(a.png)|1%|2% / 3%|auto no-repeat|#f00")]
    [InlineData("background", "linear-gradient(red, blue)|round, url(\"b.png\")|left|+1px top|.5px, url(c.png)|navy")]
    [InlineData("list-style", "url(a.png)|\"- \"|inside")]
    [InlineData("margin-block", "5%|auto")]
    [InlineData("margin-inline", "0|-1px")]
    [InlineData("padding-block", "1px|+2%")]
    [InlineData("padding-inline", "calc(1em + 1px)|0")]
    [InlineData("inset-block", "auto|.5em")]
    [InlineData("inset-inline", "5%|5%")]
    [InlineData("scroll-margin-block", "1px|+2px")]
    [InlineData("scroll-padding-inline", "5%|auto")]
    [InlineData("border-block", "dotted|#f00")]
    [InlineData("border-inline", "rgb(1, 2, 3)|thick double")]
    [InlineData("border-inline-start", "solid|.5em red")]
    [InlineData("border-block-width", "calc(1em + 1px)|thin")]
    [InlineData("border-inline-color", "red|#0f0")]
    public void White_Space_That_Css_Does_Not_Need_Changes_Nothing(string shorthand, string value)
    {
        var (apart, touching) = (value.Replace('|', ' '), value.Replace("|", ""));

        // The renderer takes two of them apart itself, and gets the white space for that. The others stay as they are written.
        var itself = shorthand is "border-radius" or "list-style" ? "" : shorthand;
        var expected = StyleOf($"{shorthand}: {apart}", itself);

        Assert.NotEqual(StyleOf("", itself), expected);
        Assert.Equal(expected, StyleOf($"{shorthand}: {touching}", itself));
        Assert.Equal(expected, StyleOf($"--v: {touching}; {shorthand}: var(--v)", itself));
    }

    // The end of a sheet closes the reference.
    [Fact]
    public void A_Token_That_Touches_An_Open_Reference_Stays_Apart() =>
        AssertStyle("div { --a: 1px; margin: var(--m); --m: 10%var(--a", "margin-top: 10%; margin-right: 1px");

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

    /// <summary>They have no white space either that the page has not.</summary>
    [Fact]
    public void A_Declared_Shorthand_Stays_As_It_Is_Written()
    {
        var declared = EngineWith("div { margin: 5%auto; border-radius: 10%5px; }").GetCascadedDeclaredValues(Box());

        Assert.Equal("5%auto", declared["margin"]);
        Assert.Equal("5%", declared["margin-top"]);
        Assert.Equal("auto", declared["margin-left"]);
        Assert.Equal("10%5px", declared["border-radius"]);
    }

    /// <summary>
    /// Asserts <paramref name="expected"/>, both for the computed style and for the renderer's cascade. In that the
    /// color of a border that has none is <c>currentcolor</c>.
    /// </summary>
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
            Assert.Equal(value, CssComputedStyle.Resolve(cascaded, property, cascaded.GetValueOrDefault(property, string.Empty)));
        }
    }

    /// <summary>
    /// All of the style that <paramref name="declarations"/> make, but for the property <paramref name="except"/>, for the
    /// computed style and for the renderer's cascade.
    /// </summary>
    private static string StyleOf(string declarations, string except = "")
    {
        var box = Box();
        var engine = EngineWith($"section {{ font: italic bold 20px/2 Section; }} div {{ {declarations} }}");
        return string.Join('\n', engine.GetComputedStyle(box).Properties.Concat(engine.GetCascadedStyle(box))
            .Where(property => property.Key != "--v" && property.Key != except).Select(static property => $"{property.Key}: {property.Value}").Order());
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
