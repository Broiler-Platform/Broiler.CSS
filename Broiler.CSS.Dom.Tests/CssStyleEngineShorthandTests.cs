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
    // For an alignment they are the block axis and then the inline one. The value of either can have two words.
    [InlineData("place-items: center", "align-items: center; justify-items: center")]
    [InlineData("place-items: end \t start", "align-items: end; justify-items: start")]
    [InlineData("place-items: Safe  Center", "align-items: Safe Center; justify-items: Safe Center")]
    [InlineData("place-items: last baseline", "align-items: last baseline; justify-items: last baseline")]
    [InlineData("place-items: stretch left legacy", "align-items: stretch; justify-items: left legacy")]
    [InlineData("place-self: auto", "align-self: auto; justify-self: auto")]
    [InlineData("place-self: first baseline unsafe self-end", "align-self: first baseline; justify-self: unsafe self-end")]
    [InlineData("place-content: space-between", "align-content: space-between; justify-content: space-between")]
    [InlineData("place-content: unsafe end safe right", "align-content: unsafe end; justify-content: safe right")]
    // Content is not aligned by its baseline in the inline axis, and is at the start there.
    [InlineData("place-content: Baseline", "align-content: Baseline; justify-content: start")]
    [InlineData("place-content: First baseline", "align-content: First baseline; justify-content: start")]
    [InlineData("place-content: first baseline center", "align-content: first baseline; justify-content: center")]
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
    [InlineData("place-self: var(--place)", "align-self: var(--place); justify-self: var(--place)")]
    [InlineData("place-items: safe var(--align) var(--justify, left)", "align-items: safe var(--align); justify-items: var(--justify, left)")]
    [InlineData("place-content: first var(--baseline)", "align-content: first var(--baseline); justify-content: start")]
    // An empty value stands for nothing.
    [InlineData("inset: ", "")]
    [InlineData("margin-block: ", "")]
    [InlineData("list-style: ", "")]
    [InlineData("container: ", "")]
    [InlineData("overflow: ", "")]
    [InlineData("place-items: ", "")]
    [InlineData("container: / size", "")]
    [InlineData("container: main /", "")]
    public void Shorthand_Fills_In_Its_Longhands(string declarations, string added) =>
        Assert.Equal(added, Expand(declarations));

    // White space is needed only where two parts would be read as one: `2px-3px` is one, with an odd unit.
    [Theory]
    [InlineData("inset: 0 100%auto auto", "top: 0; right: 100%; bottom: auto; left: auto")]
    [InlineData("inset: -100vh 0 0-100vw", "top: -100vh; right: 0; bottom: 0; left: -100vw")]
    [InlineData("margin: calc(100% - 20px)3px.5px", "margin-top: calc(100% - 20px); margin-right: 3px; margin-bottom: .5px; margin-left: 3px")]
    [InlineData("margin-inline: 2px+3px", "margin-inline-start: 2px; margin-inline-end: +3px")]
    [InlineData("margin-inline: 2px-3px", "margin-inline-start: 2px-3px; margin-inline-end: 2px-3px")]
    [InlineData("border-left: rgb(0 0 0)2px solid", "border-left-width: 2px; border-left-style: solid; border-left-color: rgb(0 0 0)")]
    [InlineData("border-inline-start: solid.5px#f00",
        "border-inline-start-width: .5px; border-inline-start-style: solid; border-inline-start-color: #f00")]
    [InlineData("list-style: url(a.png)inside", "list-style-type: disc; list-style-position: inside; list-style-image: url(a.png)")]
    [InlineData("font: 12px/150%\"A\",serif",
        "font-style: normal; font-variant: normal; font-weight: normal; font-size: 12px; line-height: 150%; font-family: \"A\",serif")]
    [InlineData("background: url(a.png)no-repeat 50%0/10%auto#fff",
        "background-color: #fff; background-image: url(a.png); background-repeat: no-repeat; background-attachment: scroll; " +
        "background-position: 50% 0; background-size: 10% auto; background-origin: padding-box; background-clip: border-box")]
    public void Parts_That_Touch_Are_Told_Apart(string declarations, string added) =>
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
    [InlineData("place-content: inherit", "align-content: inherit; justify-content: inherit")]
    [InlineData("place-items: initial", "align-items: initial; justify-items: initial")]
    [InlineData("place-self: revert-layer", "align-self: revert-layer; justify-self: revert-layer")]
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
    [InlineData("place-items: center; align-items: end", "justify-items: center")]
    [InlineData("Justify-Self: end; PLACE-SELF: center", "align-self: center")]
    [InlineData("place-content: baseline; justify-content: end", "align-content: baseline")]
    [InlineData("place-content: center; align-content: end; justify-content: end", "")]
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

    // HtmlBridge has the priority of a declaration at the end of its value. It was taken for a part of that, and
    // `margin: 1px !important` had `!important` for two of its sides. The rows leave it out, as it is behind every value.
    [Theory]
    [InlineData("margin: 1px", "margin-top: 1px; margin-right: 1px; margin-bottom: 1px; margin-left: 1px")]
    [InlineData("padding: 1px 2px 3px", "padding-top: 1px; padding-right: 2px; padding-bottom: 3px; padding-left: 2px")]
    [InlineData("inset: 1px 2px 3px 4px", "top: 1px; right: 2px; bottom: 3px; left: 4px")]
    [InlineData("border-width: thin 2px",
        "border-top-width: thin; border-right-width: 2px; border-bottom-width: thin; border-left-width: 2px")]
    [InlineData("border-style: solid",
        "border-top-style: solid; border-right-style: solid; border-bottom-style: solid; border-left-style: solid")]
    [InlineData("border-color: red rgb(0 0 0)",
        "border-top-color: red; border-right-color: rgb(0 0 0); border-bottom-color: red; border-left-color: rgb(0 0 0)")]
    [InlineData("overflow: hidden", "overflow-x: hidden; overflow-y: hidden")]
    [InlineData("overscroll-behavior: contain none", "overscroll-behavior-x: contain; overscroll-behavior-y: none")]
    [InlineData("border: 1px solid",
        "border-width: 1px; border-style: solid; border-color: currentcolor; " +
        "border-top-width: 1px; border-right-width: 1px; border-bottom-width: 1px; border-left-width: 1px; " +
        "border-top-style: solid; border-right-style: solid; border-bottom-style: solid; border-left-style: solid; " +
        "border-top-color: currentcolor; border-right-color: currentcolor; border-bottom-color: currentcolor; border-left-color: currentcolor")]
    [InlineData("border-top: 1px solid red", "border-top-width: 1px; border-top-style: solid; border-top-color: red")]
    [InlineData("border-right: solid", "border-right-width: medium; border-right-style: solid; border-right-color: currentcolor")]
    [InlineData("border-bottom: 1px", "border-bottom-width: 1px; border-bottom-style: none; border-bottom-color: currentcolor")]
    [InlineData("border-left: red", "border-left-width: 0px; border-left-style: none; border-left-color: red")]
    [InlineData("outline: solid", "outline-style: solid")]
    [InlineData("outline: 1px auto red", "outline-width: 1px; outline-style: auto; outline-color: red")]
    [InlineData("font: bold 12px/1.5 Ahem, serif",
        "font-style: normal; font-variant: normal; font-weight: bold; font-size: 12px; line-height: 1.5; font-family: Ahem, serif")]
    [InlineData("background: url(a.png) center/cover no-repeat, 1px 2px red",
        "background-color: red; background-image: url(a.png), none; background-repeat: no-repeat, repeat; " +
        "background-attachment: scroll, scroll; background-position: center, 1px 2px; background-size: cover, auto; " +
        "background-origin: padding-box, padding-box; background-clip: border-box, border-box")]
    [InlineData("list-style: square inside", "list-style-type: square; list-style-position: inside; list-style-image: none")]
    [InlineData("container: main", "container-name: main; container-type: normal")]
    [InlineData("container: main / size", "container-name: main; container-type: size")]
    [InlineData("margin-inline: 1px", "margin-inline-start: 1px; margin-inline-end: 1px")]
    [InlineData("inset-block: 1px 2px", "inset-block-start: 1px; inset-block-end: 2px")]
    [InlineData("border-inline-width: thin 2px", "border-inline-start-width: thin; border-inline-end-width: 2px")]
    [InlineData("border-block-end: 1px solid",
        "border-block-end-width: 1px; border-block-end-style: solid; border-block-end-color: currentcolor")]
    [InlineData("border-inline: 1px solid red",
        "border-inline-start-width: 1px; border-inline-start-style: solid; border-inline-start-color: red; " +
        "border-inline-end-width: 1px; border-inline-end-style: solid; border-inline-end-color: red")]
    // A CSS-wide keyword is the whole value with a priority, too.
    [InlineData("margin: inherit", "margin-top: inherit; margin-right: inherit; margin-bottom: inherit; margin-left: inherit")]
    [InlineData("overflow: unset", "overflow-x: unset; overflow-y: unset")]
    [InlineData("border-left: Revert", "border-left-width: revert; border-left-style: revert; border-left-color: revert")]
    [InlineData("outline: revert-layer", "outline-width: revert-layer; outline-style: revert-layer; outline-color: revert-layer")]
    [InlineData("font: inherit",
        "font-style: inherit; font-variant: inherit; font-weight: inherit; font-size: inherit; line-height: inherit; font-family: inherit")]
    [InlineData("background: initial",
        "background-color: initial; background-image: initial; background-repeat: initial; background-attachment: initial; " +
        "background-position: initial; background-size: initial; background-origin: initial; background-clip: initial")]
    [InlineData("list-style: unset", "list-style-type: unset; list-style-position: unset; list-style-image: unset")]
    [InlineData("container: inherit", "container-name: inherit; container-type: inherit")]
    [InlineData("border-inline-start: Unset",
        "border-inline-start-width: unset; border-inline-start-style: unset; border-inline-start-color: unset")]
    public void Priority_Goes_To_Each_Longhand(string declaration, string added) =>
        Assert.Equal(added.Replace(";", " !important;") + " !important", Expand(declaration + " !important"));

    [Theory]
    // It can be written in other ways. A longhand has it in the usual one.
    [InlineData("overflow: hidden!important", "overflow-x: hidden !important; overflow-y: hidden !important")]
    [InlineData("overflow: hidden scroll\t! IMPORTANT", "overflow-x: hidden !important; overflow-y: scroll !important")]
    // It makes no value valid that is not, and does not stand for one.
    [InlineData("font: 12px !important", "")]
    [InlineData("list-style: square 5px !important", "")]
    [InlineData("margin: !important", "")]
    // In a string it is none.
    [InlineData("list-style: inside '!important'", "list-style-type: '!important'; list-style-position: inside; list-style-image: none")]
    public void Priority_Is_No_Part_Of_The_Value(string declarations, string added) =>
        Assert.Equal(added, Expand(declarations));

    [Theory]
    // A value without one is expanded as it is in a map where no other has one.
    [InlineData("margin-inline: 1px !important; overflow: hidden",
        "margin-inline-start: 1px !important; margin-inline-end: 1px !important; overflow-x: hidden; overflow-y: hidden")]
    [InlineData("color: red !important; outline: solid", "outline-style: solid")]
    [InlineData("color: red !important; container: a\\  / size", "container-name: a\\ ; container-type: size")]
    // A longhand that is already there keeps its own, also a normal one that would lose in the cascade.
    [InlineData("overflow: hidden !important; overflow-x: scroll", "overflow-y: hidden !important")]
    [InlineData("overflow: hidden; overflow-x: scroll !important", "overflow-y: hidden")]
    // Of two shorthands for the same longhand, the important one wins, be it that for fewer longhands or not. In Chromium 159
    // it does so in either order.
    [InlineData("border-inline: 1px solid red !important; border-inline-start: 2px dotted blue",
        "border-inline-start-width: 1px !important; border-inline-start-style: solid !important; border-inline-start-color: red !important; " +
        "border-inline-end-width: 1px !important; border-inline-end-style: solid !important; border-inline-end-color: red !important")]
    [InlineData("border-inline: 1px solid red; border-inline-start: 2px dotted blue !important",
        "border-inline-start-width: 2px !important; border-inline-start-style: dotted !important; border-inline-start-color: blue !important; " +
        "border-inline-end-width: 1px; border-inline-end-style: solid; border-inline-end-color: red")]
    [InlineData("border: 1px solid red; border-left: 2px dotted blue !important",
        "border-left-width: 2px !important; border-left-style: dotted !important; border-left-color: blue !important; " +
        "border-width: 1px; border-style: solid; border-color: red; " +
        "border-top-width: 1px; border-right-width: 1px; border-bottom-width: 1px; " +
        "border-top-style: solid; border-right-style: solid; border-bottom-style: solid; " +
        "border-top-color: red; border-right-color: red; border-bottom-color: red")]
    public void Each_Declaration_Has_Its_Own_Priority(string declarations, string added) =>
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
