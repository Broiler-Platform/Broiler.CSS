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
    // List-style sets all three. A none is for the type and for the image, unless something else is.
    [InlineData("list-style: square", "list-style-type: square; list-style-position: outside; list-style-image: none")]
    [InlineData("list-style: Inside", "list-style-type: disc; list-style-position: inside; list-style-image: none")]
    [InlineData("list-style: none", "list-style-type: none; list-style-position: outside; list-style-image: none")]
    [InlineData("list-style: none inside none", "list-style-type: none; list-style-position: inside; list-style-image: none")]
    [InlineData("list-style: none Circle", "list-style-type: Circle; list-style-position: outside; list-style-image: none")]
    [InlineData("list-style: url(a.png)", "list-style-type: disc; list-style-position: outside; list-style-image: url(a.png)")]
    [InlineData("list-style: url(a.png) none", "list-style-type: none; list-style-position: outside; list-style-image: url(a.png)")]
    [InlineData("list-style: url(A.png)square inside", "list-style-type: square; list-style-position: inside; list-style-image: url(A.png)")]
    [InlineData("list-style: inside inside", "list-style-type: inside; list-style-position: inside; list-style-image: none")]
    [InlineData("list-style: \"-  \" inside", "list-style-type: \"-  \"; list-style-position: inside; list-style-image: none")]
    [InlineData("list-style: 'a\\' (b'inside", "list-style-type: 'a\\' (b'; list-style-position: inside; list-style-image: none")]
    // Nothing says which of them a function is for that can be any value.
    [InlineData("list-style: var(--x) inside", "")]
    [InlineData("list-style: if(else: square)", "")]
    // White space in the name of a font is part of it.
    [InlineData("font: 12px \"A  /  B\", serif",
        "font-style: normal; font-variant: normal; font-weight: normal; font-size: 12px; line-height: normal; font-family: \"A  /  B\", serif")]
    // An empty value stands for nothing.
    [InlineData("inset: ", "")]
    [InlineData("margin-block: ", "")]
    [InlineData("container: ", "")]
    [InlineData("container: / size", "")]
    [InlineData("container: main /", "")]
    [InlineData("list-style: ", "")]
    [InlineData("list-style: square circle", "")]
    public void Shorthand_Fills_In_Its_Longhands(string declarations, string added) =>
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
    [InlineData("container: Inherit", "container-name: inherit; container-type: inherit")]
    [InlineData("list-style: Revert", "list-style-type: revert; list-style-position: revert; list-style-image: revert")]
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
    [InlineData("container: main; container-type: size", "container-name: main")]
    [InlineData("container: main / size; container-name: side", "container-type: size")]
    [InlineData("list-style: inside; list-style-type: square", "list-style-position: inside; list-style-image: none")]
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
