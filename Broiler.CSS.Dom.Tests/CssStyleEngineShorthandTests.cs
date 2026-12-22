namespace Broiler.CSS.Dom.Tests;

/// <summary>
/// What <see cref="CssStyleEngine.ExpandShorthands"/> adds to a map of declarations.
/// </summary>
public sealed class CssStyleEngineShorthandTests
{
    [Theory]
    // One to four values stand for the four sides, clockwise from the top.
    [InlineData("inset: 1px", "top: 1px; right: 1px; bottom: 1px; left: 1px")]
    [InlineData("inset: 1px 2px", "top: 1px; right: 2px; bottom: 1px; left: 2px")]
    [InlineData("inset: 1px 2px 3px", "top: 1px; right: 2px; bottom: 3px; left: 2px")]
    [InlineData("inset: 1px 2px 3px 4px", "top: 1px; right: 2px; bottom: 3px; left: 4px")]
    [InlineData("inset: calc(1px + 2px) auto", "top: calc(1px + 2px); right: auto; bottom: calc(1px + 2px); left: auto")]
    [InlineData("margin: 1px 2px 3px", "margin-top: 1px; margin-right: 2px; margin-bottom: 3px; margin-left: 2px")]
    // One or two values stand for the two axes, the horizontal one first.
    [InlineData("overflow: hidden", "overflow-x: hidden; overflow-y: hidden")]
    [InlineData("overflow: hidden \t scroll", "overflow-x: hidden; overflow-y: scroll")]
    [InlineData("overscroll-behavior: contain", "overscroll-behavior-x: contain; overscroll-behavior-y: contain")]
    [InlineData("overscroll-behavior: contain none", "overscroll-behavior-x: contain; overscroll-behavior-y: none")]
    // One or two values stand for the two ends of an axis. Which sides of an element these are is not in the map.
    [InlineData("margin-block: 1px", "margin-block-start: 1px; margin-block-end: 1px")]
    [InlineData("margin-block: 1px 2px", "margin-block-start: 1px; margin-block-end: 2px")]
    [InlineData("margin-inline: auto", "margin-inline-start: auto; margin-inline-end: auto")]
    [InlineData("margin-inline: 1px 2px", "margin-inline-start: 1px; margin-inline-end: 2px")]
    [InlineData("padding-block: 1px", "padding-block-start: 1px; padding-block-end: 1px")]
    [InlineData("padding-block: 1px 2px", "padding-block-start: 1px; padding-block-end: 2px")]
    [InlineData("padding-inline: 1px", "padding-inline-start: 1px; padding-inline-end: 1px")]
    [InlineData("padding-inline: 1px 2px", "padding-inline-start: 1px; padding-inline-end: 2px")]
    [InlineData("inset-block: 1px", "inset-block-start: 1px; inset-block-end: 1px")]
    [InlineData("inset-inline: calc(1px + 2px) auto", "inset-inline-start: calc(1px + 2px); inset-inline-end: auto")]
    [InlineData("scroll-margin-block: 1px 2px", "scroll-margin-block-start: 1px; scroll-margin-block-end: 2px")]
    [InlineData("scroll-padding-inline: 1px", "scroll-padding-inline-start: 1px; scroll-padding-inline-end: 1px")]
    [InlineData("border-inline-width: thin 2px", "border-inline-start-width: thin; border-inline-end-width: 2px")]
    [InlineData("border-block-style: solid", "border-block-start-style: solid; border-block-end-style: solid")]
    [InlineData("border-inline-color: red rgb(0 0 0)", "border-inline-start-color: red; border-inline-end-color: rgb(0 0 0)")]
    // The whole value goes to each end of the axis, which then takes it apart.
    [InlineData("border-block-end: 1px solid red",
        "border-block-end-width: 1px; border-block-end-style: solid; border-block-end-color: red")]
    [InlineData("border-inline-start: solid",
        "border-inline-start-width: medium; border-inline-start-style: solid; border-inline-start-color: currentcolor")]
    [InlineData("border-inline: 1px solid red",
        "border-inline-start-width: 1px; border-inline-start-style: solid; border-inline-start-color: red; " +
        "border-inline-end-width: 1px; border-inline-end-style: solid; border-inline-end-color: red")]
    [InlineData("border-block: 1px solid red",
        "border-block-start-width: 1px; border-block-start-style: solid; border-block-start-color: red; " +
        "border-block-end-width: 1px; border-block-end-style: solid; border-block-end-color: red")]
    // Border sets all its longhands: what the value omits is initial, and a border not drawn has no width.
    [InlineData("border-left: solid", "border-left-width: medium; border-left-style: solid; border-left-color: currentcolor")]
    [InlineData("border-left: calc(min(1px, 2px)) solid red",
        "border-left-width: calc(min(1px, 2px)); border-left-style: solid; border-left-color: red")]
    [InlineData("border-left: 2px", "border-left-width: 2px; border-left-style: none; border-left-color: currentcolor")]
    [InlineData("border-left: red", "border-left-width: 0px; border-left-style: none; border-left-color: red")]
    [InlineData("border-left: ", "border-left-width: 0px; border-left-style: none; border-left-color: currentcolor")]
    // A line height can be a number, also a calculated one.
    [InlineData("font: 16px/calc(1.25 / .5) serif",
        "font-style: normal; font-variant: normal; font-weight: normal; font-size: 16px; line-height: calc(1.25 / .5); font-family: serif")]
    // A viewport unit makes a length, and so do percentages that are calculated. The first was a colour.
    [InlineData("border-left: 1vw solid red", "border-left-width: 1vw; border-left-style: solid; border-left-color: red")]
    [InlineData("outline: 1dvh solid red", "outline-width: 1dvh; outline-style: solid; outline-color: red")]
    [InlineData("font: 5vw/calc(100% + 2px) serif",
        "font-style: normal; font-variant: normal; font-weight: normal; font-size: 5vw; line-height: calc(100% + 2px); font-family: serif")]
    [InlineData("background: red no-repeat calc(100% - 10px) 5px / 10vw",
        "background-color: red; background-image: none; background-repeat: no-repeat; background-attachment: scroll; " +
        "background-position: calc(100% - 10px) 5px; background-size: 10vw; background-origin: padding-box; background-clip: border-box")]
    // Outline leaves out what the value does.
    [InlineData("outline: solid", "outline-style: solid")]
    [InlineData("outline: red 1px auto", "outline-width: 1px; outline-style: auto; outline-color: red")]
    // List-style sets all three. White space in a string, or in the name of a font, does not end it.
    [InlineData("list-style: Inside square", "list-style-type: square; list-style-position: inside; list-style-image: none")]
    [InlineData("list-style: none", "list-style-type: none; list-style-position: outside; list-style-image: none")]
    [InlineData("list-style: url(a.png)", "list-style-type: disc; list-style-position: outside; list-style-image: url(a.png)")]
    [InlineData("list-style: '- a  b' inside", "list-style-type: '- a  b'; list-style-position: inside; list-style-image: none")]
    [InlineData("list-style: \"a \\\" b\" none", "list-style-type: \"a \\\" b\"; list-style-position: outside; list-style-image: none")]
    [InlineData("list-style: square 5px", "")]
    [InlineData("font: 12px 'A  /  B', serif",
        "font-style: normal; font-variant: normal; font-weight: normal; font-size: 12px; line-height: normal; font-family: 'A  /  B', serif")]
    // Container has the name before the slash and the type behind it, which is reset if there is none.
    [InlineData("container: main", "container-name: main; container-type: normal")]
    [InlineData("container: none", "container-name: none; container-type: normal")]
    [InlineData("container: main / inline-size", "container-name: main; container-type: inline-size")]
    [InlineData("container: Side main/Size", "container-name: Side main; container-type: Size")]
    [InlineData("container: main / size scroll-state", "container-name: main; container-type: size scroll-state")]
    [InlineData("container: a\\/b", "container-name: a\\/b; container-type: normal")]
    [InlineData("container: a\\  / size", "container-name: a\\ ; container-type: size")] // the escaped space is the name's
    // It is taken apart before a var() has its value. The type is set all the same.
    [InlineData("container: main / var(--type, a/b)", "container-name: main; container-type: var(--type, a/b)")]
    [InlineData("container: var(--name, a/b) / size", "container-name: var(--name, a/b); container-type: size")]
    [InlineData("container: var(--container)", "container-name: var(--container); container-type: normal")]
    // An empty value stands for nothing.
    [InlineData("inset: ", "")]
    [InlineData("margin-block: ", "")]
    [InlineData("list-style: ", "")]
    [InlineData("container: ", "")]
    [InlineData("overflow: ", "")]
    [InlineData("container: / size", "")]
    [InlineData("container: main /", "")]
    public void Shorthand_Fills_In_Its_Longhands(string declarations, string added) =>
        Assert.Equal(added, Expand(declarations));

    // CSS needs no white space between two parts that cannot be read as one, and minifiers leave it out. A shorthand was
    // split at white space alone: `inset: 0 100%auto auto`, from the style sheet of @clr/ui, had `100%auto` on the right
    // and on the left.
    [Theory]
    // After a function, a percentage and a string,
    [InlineData("inset: 0 100%auto auto", "top: 0; right: 100%; bottom: auto; left: auto")]
    [InlineData("margin: calc(100% - 20px)3px",
        "margin-top: calc(100% - 20px); margin-right: 3px; margin-bottom: calc(100% - 20px); margin-left: 3px")]
    [InlineData("margin: calc(10px * max(1, 2))3px",
        "margin-top: calc(10px * max(1, 2)); margin-right: 3px; margin-bottom: calc(10px * max(1, 2)); margin-left: 3px")]
    [InlineData("padding: 5%5px 1%.5%", "padding-top: 5%; padding-right: 5px; padding-bottom: 1%; padding-left: .5%")]
    [InlineData("border-width: calc(1em + 1px)thin",
        "border-top-width: calc(1em + 1px); border-right-width: thin; border-bottom-width: calc(1em + 1px); border-left-width: thin")]
    [InlineData("border: rgb(0 0 0)2px solid",
        "border-width: 2px; border-style: solid; border-color: rgb(0 0 0); " +
        "border-top-width: 2px; border-right-width: 2px; border-bottom-width: 2px; border-left-width: 2px; " +
        "border-top-style: solid; border-right-style: solid; border-bottom-style: solid; border-left-style: solid; " +
        "border-top-color: rgb(0 0 0); border-right-color: rgb(0 0 0); border-bottom-color: rgb(0 0 0); border-left-color: rgb(0 0 0)")]
    [InlineData("background: url(a.png)no-repeat",
        "background-color: transparent; background-image: url(a.png); background-repeat: no-repeat; background-attachment: scroll; " +
        "background-position: 0% 0%; background-size: auto; background-origin: padding-box; background-clip: border-box")]
    [InlineData("background: 3%center navy",
        "background-color: navy; background-image: none; background-repeat: repeat; background-attachment: scroll; " +
        "background-position: 3% center; background-size: auto; background-origin: padding-box; background-clip: border-box")]
    [InlineData("background: url(\"a.png\")0 5%/50%auto,linear-gradient(red, blue)50%/cover#00f",
        "background-color: #00f; background-image: url(\"a.png\"), linear-gradient(red, blue); background-repeat: repeat, repeat; " +
        "background-attachment: scroll, scroll; background-position: 0 5%, 50%; background-size: 50% auto, cover; " +
        "background-origin: padding-box, padding-box; background-clip: border-box, border-box")]
    [InlineData("font: 12px/150%serif",
        "font-style: normal; font-variant: normal; font-weight: normal; font-size: 12px; line-height: 150%; font-family: serif")]
    [InlineData("list-style: \"- \"inside", "list-style-type: \"- \"; list-style-position: inside; list-style-image: none")]
    [InlineData("list-style: '- 'inside", "list-style-type: '- '; list-style-position: inside; list-style-image: none")]
    // and before a string and a hash.
    [InlineData("font: calc(1em + 2px)/calc(1em + 3px)'A'",
        "font-style: normal; font-variant: normal; font-weight: normal; font-size: calc(1em + 2px); line-height: calc(1em + 3px); font-family: 'A'")]
    [InlineData("font: italic 12px\"A B\",serif",
        "font-style: italic; font-variant: normal; font-weight: normal; font-size: 12px; line-height: normal; font-family: \"A B\",serif")]
    [InlineData("list-style: inside'- '", "list-style-type: '- '; list-style-position: inside; list-style-image: none")]
    [InlineData("border-left: 1px solid#ccc", "border-left-width: 1px; border-left-style: solid; border-left-color: #ccc")]
    [InlineData("border-left: solid#123.5px", "border-left-width: .5px; border-left-style: solid; border-left-color: #123")]
    [InlineData("border-color: rgb(0 0 0)red#0f0",
        "border-top-color: rgb(0 0 0); border-right-color: red; border-bottom-color: #0f0; border-left-color: red")]
    [InlineData("outline: 2px solid#f00", "outline-width: 2px; outline-style: solid; outline-color: #f00")]
    // Nor before the sign or the dot of a number. A hyphen is part of the name or the unit before it, if there is one.
    [InlineData("inset: -100vh 0 0-100vw", "top: -100vh; right: 0; bottom: 0; left: -100vw")] // from @clr/ui as well
    [InlineData("margin: 1px+2px.5em -3px", "margin-top: 1px; margin-right: +2px; margin-bottom: .5em; margin-left: -3px")]
    [InlineData("margin: auto.5px 0e-1-.5px", "margin-top: auto; margin-right: .5px; margin-bottom: 0e-1; margin-left: -.5px")]
    // The flow-relative ones are split as well.
    [InlineData("margin-inline: 5%auto", "margin-inline-start: 5%; margin-inline-end: auto")]
    [InlineData("padding-block: calc(100% - 20px)3px", "padding-block-start: calc(100% - 20px); padding-block-end: 3px")]
    [InlineData("inset-inline: 0-1px", "inset-inline-start: 0; inset-inline-end: -1px")]
    [InlineData("scroll-padding-block: 5%auto", "scroll-padding-block-start: 5%; scroll-padding-block-end: auto")]
    [InlineData("border-block-width: calc(1em + 1px)thin", "border-block-start-width: calc(1em + 1px); border-block-end-width: thin")]
    [InlineData("border-inline-color: rgb(0 0 0)red", "border-inline-start-color: rgb(0 0 0); border-inline-end-color: red")]
    [InlineData("border-block-end: rgb(0 0 0)2px solid",
        "border-block-end-width: 2px; border-block-end-style: solid; border-block-end-color: rgb(0 0 0)")]
    [InlineData("border-inline: 2px solid#f00",
        "border-inline-start-width: 2px; border-inline-start-style: solid; border-inline-start-color: #f00; " +
        "border-inline-end-width: 2px; border-inline-end-style: solid; border-inline-end-color: #f00")]
    public void Parts_That_Touch_Are_Split(string declarations, string added) =>
        Assert.Equal(added, Expand(declarations));

    [Theory]
    [InlineData("margin: 1e+1px 2E+0px", "margin-top: 1e+1px; margin-right: 2E+0px; margin-bottom: 1e+1px; margin-left: 2E+0px")]
    [InlineData("margin: calc(5%*2)", "margin-top: calc(5%*2); margin-right: calc(5%*2); margin-bottom: calc(5%*2); margin-left: calc(5%*2)")]
    [InlineData("margin-block: 5%calc(1px + 5%", "margin-block-start: 5%; margin-block-end: calc(1px + 5%")] // the end closes it
    [InlineData("border-left: 1px solid rgb(0 0 0/50%)", "border-left-width: 1px; border-left-style: solid; border-left-color: rgb(0 0 0/50%)")]
    [InlineData("list-style: \"100%auto#f00\"", "list-style-type: \"100%auto#f00\"; list-style-position: outside; list-style-image: none")]
    [InlineData("list-style: url(a%20b#c+.5-1.png)", "list-style-type: disc; list-style-position: outside; list-style-image: url(a%20b#c+.5-1.png)")]
    [InlineData("font: 12px A\\%B\\#C\\\"D\\)E,serif",
        "font-style: normal; font-variant: normal; font-weight: normal; font-size: 12px; line-height: normal; font-family: A\\%B\\#C\\\"D\\)E,serif")]
    public void What_Css_Reads_As_One_Is_Not_Split(string declarations, string added) =>
        Assert.Equal(added, Expand(declarations));

    // The slash before the size of a background needs no space around it, and few style sheets have any.
    // `center/cover` was taken for the color, and the image had neither position nor size.
    [Theory]
    [InlineData("url(a/b.png) center/cover no-repeat", "transparent", "center", "cover")]
    [InlineData("url(a/b.png) center / cover no-repeat", "transparent", "center", "cover")]
    [InlineData("url(a/b.png) 0 0 /10px 20px", "transparent", "0 0", "10px 20px")]
    [InlineData("url(a/b.png) left top/ 50% auto red", "red", "left top", "50% auto")]
    [InlineData("url(a/b.png) center/contain, url(a/b.png) 0 0/auto 4px red", "red", "center, 0 0", "contain, auto 4px")]
    public void The_Slash_In_A_Background_Needs_No_Space(string value, string color, string position, string size)
    {
        var expanded = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { ["background"] = value };

        CssStyleEngine.ExpandShorthands(expanded);

        Assert.Equal(color, expanded["background-color"]);
        Assert.Equal(position, expanded["background-position"]);
        Assert.Equal(size, expanded["background-size"]);
        Assert.StartsWith("url(a/b.png)", expanded["background-image"]);
    }

    // CSS Cascade §7.3. The keywords are matched without regard to case, and written in lower case.
    [Theory]
    [InlineData("font: inherit",
        "font-style: inherit; font-variant: inherit; font-weight: inherit; font-size: inherit; line-height: inherit; font-family: inherit")]
    [InlineData("margin: initial", "margin-top: initial; margin-right: initial; margin-bottom: initial; margin-left: initial")]
    [InlineData("border: Unset",
        "border-width: unset; border-style: unset; border-color: unset; " +
        "border-top-width: unset; border-right-width: unset; border-bottom-width: unset; border-left-width: unset; " +
        "border-top-style: unset; border-right-style: unset; border-bottom-style: unset; border-left-style: unset; " +
        "border-top-color: unset; border-right-color: unset; border-bottom-color: unset; border-left-color: unset")]
    [InlineData("border-left: revert", "border-left-width: revert; border-left-style: revert; border-left-color: revert")]
    [InlineData("inset-inline: inherit", "inset-inline-start: inherit; inset-inline-end: inherit")]
    [InlineData("border-block-start: Unset",
        "border-block-start-width: unset; border-block-start-style: unset; border-block-start-color: unset")]
    [InlineData("outline: REVERT-LAYER", "outline-width: revert-layer; outline-style: revert-layer; outline-color: revert-layer")]
    [InlineData("overflow: unset", "overflow-x: unset; overflow-y: unset")]
    [InlineData("container: Inherit", "container-name: inherit; container-type: inherit")]
    [InlineData("list-style: Inherit", "list-style-type: inherit; list-style-position: inherit; list-style-image: inherit")]
    [InlineData("background: inherit; background-clip: content-box",
        "background-color: inherit; background-image: inherit; background-repeat: inherit; background-attachment: inherit; " +
        "background-position: inherit; background-size: inherit; background-origin: inherit")]
    public void Css_Wide_Keyword_Goes_To_Each_Longhand(string declarations, string added) =>
        Assert.Equal(added, Expand(declarations));

    [Theory]
    [InlineData("inset: 1px 2px; left: 9px", "top: 1px; right: 2px; bottom: 1px")]
    [InlineData("INSET: 1px; Top: 9px", "right: 1px; bottom: 1px; left: 1px")]
    [InlineData("margin-inline: 1px; margin-inline-start: 9px", "margin-inline-end: 1px")]
    [InlineData("PADDING-BLOCK: 1px 2px; Padding-Block-End: 9px", "padding-block-start: 1px")]
    [InlineData("border-left: 1px solid red; border-left-style: dotted", "border-left-width: 1px; border-left-color: red")]
    // The shorthand for fewer longhands comes first, wherever it is in the map.
    [InlineData("border-inline: 1px solid red; border-inline-start: 2px dotted blue",
        "border-inline-start-width: 2px; border-inline-start-style: dotted; border-inline-start-color: blue; " +
        "border-inline-end-width: 1px; border-inline-end-style: solid; border-inline-end-color: red")]
    [InlineData("border-block-end: 1px solid red; border-block-width: 3px",
        "border-block-start-width: 3px; border-block-end-width: 3px; border-block-end-style: solid; border-block-end-color: red")]
    [InlineData("outline: 1px solid; outline-width: 9px", "outline-style: solid")]
    [InlineData("overflow-y: scroll; overflow: hidden", "overflow-x: hidden")]
    [InlineData("container: main; container-type: size", "container-name: main")]
    [InlineData("list-style: square inside; list-style-type: none", "list-style-position: inside; list-style-image: none")]
    [InlineData("container: main / size; container-name: side", "container-type: size")]
    [InlineData("font: italic 12px/2 serif; font-size: 9px; font-family: Ahem",
        "font-style: italic; font-variant: normal; font-weight: normal; line-height: 2")]
    [InlineData("background: url(a.png) no-repeat, red; background-image: none; background-clip: content-box",
        "background-color: red; background-repeat: no-repeat, repeat; background-attachment: scroll, scroll; " +
        "background-position: 0% 0%, 0% 0%; background-size: auto, auto; background-origin: padding-box, padding-box")]
    public void Longhand_That_Is_Already_There_Is_Kept(string declarations, string added) =>
        Assert.Equal(added, Expand(declarations));

    /// <summary>Expands <paramref name="declarations"/> and returns what that added, in order.</summary>
    private static string Expand(string declarations)
    {
        var before = declarations.Split(';').Select(static declaration => declaration.Split(':', 2))
            .ToDictionary(static parts => parts[0].Trim(), static parts => parts[1].Trim(), StringComparer.OrdinalIgnoreCase);
        var expanded = new Dictionary<string, string>(before, StringComparer.OrdinalIgnoreCase);

        CssStyleEngine.ExpandShorthands(expanded);

        Assert.All(before, entry => Assert.Equal(entry.Value, expanded[entry.Key]));
        return string.Join("; ", expanded.Where(entry => !before.ContainsKey(entry.Key)).Select(static entry => $"{entry.Key}: {entry.Value}"));
    }
}
