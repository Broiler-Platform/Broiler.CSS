namespace Broiler.CSS.Dom.Tests;

public sealed class CssDeclarationValidatorTests
{
    [Theory]
    // Closed-keyword properties: valid keywords are accepted.
    [InlineData("display", "block", true)]
    [InlineData("position", "absolute", true)]
    [InlineData("float", "inline-start", true)]
    [InlineData("visibility", "collapse", true)]
    [InlineData("box-sizing", "border-box", true)]
    [InlineData("font-style", "oblique", true)]
    // Closed-keyword properties: invalid keywords are rejected (error recovery).
    [InlineData("display", "bogus", false)]
    [InlineData("position", "downwards", false)]
    [InlineData("float", "middle", false)]
    [InlineData("visibility", "translucent", false)]
    [InlineData("box-sizing", "padding-box", false)]
    // The richer CSS.Dom table (superset of the old bridge copy) accepts these.
    [InlineData("display", "inline table", true)]        // two-value display syntax
    [InlineData("display", "ruby-base", true)]           // internal ruby display
    [InlineData("display", "inline-table", true)]
    [InlineData("border-style", "solid dashed", true)]   // border-style list (1..4)
    [InlineData("display", "grid-lanes", false)]         // experimental, deliberately rejected
    // Open properties accept any non-empty value.
    [InlineData("color", "rebeccapurple", true)]
    [InlineData("text-indent", "42px", true)]
    [InlineData("--custom", "anything goes", true)]
    // CSS-wide keywords and deferred substitutions are always valid.
    [InlineData("display", "inherit", true)]
    [InlineData("display", "revert", true)]
    [InlineData("display", "revert-layer", true)]
    [InlineData("position", "revert-layer", true)]
    [InlineData("display", "var(--d)", true)]
    [InlineData("color", "env(safe-area-inset-top)", true)]
    // Empty / whitespace is acceptable for a custom property alone.
    [InlineData("color", "", false)]
    [InlineData("color", "   ", false)]
    [InlineData("--custom", "", true)]
    [InlineData("--custom", "   ", true)]
    // Unknown vendor-prefixed color values are rejected; standard prefixes pass.
    [InlineData("color", "-acid3-bogus", false)]
    [InlineData("color", "-webkit-link", true)]
    // A legacy (comma-separated) rgb()/hsl() is checked against the colour parser: hsl() needs
    // percentages, so Acid3's `hsla(0, 0, 0, 1)` is invalid and dropped. Everything the parser
    // cannot judge — modern syntax, nested math, substitutions, newer colour functions — passes.
    [InlineData("color", "hsla(0, 0, 0, 1)", false)]
    [InlineData("color", "HSL(0, 0, 0)", false)]
    [InlineData("color", "rgb(0, 0, zero)", false)]
    [InlineData("border-color", "red hsla(0, 0, 0, 1)", false)]
    [InlineData("color", "hsla(0, 0%, 0%, 1)", true)]
    [InlineData("color", "hsl(120deg, 100%, 50%)", true)]
    [InlineData("color", "rgba(255, 0, 0, 0.5)", true)]
    [InlineData("color", "rgb(10%, 20%, 30%)", true)]
    [InlineData("border-color", "red hsla(0, 0%, 0%, 1)", true)]
    [InlineData("color", "rgb(0 128 128 / 50%)", true)]
    [InlineData("color", "hsl(120 100 50)", true)]
    [InlineData("color", "rgb(calc(255), 0, 0)", true)]
    [InlineData("color", "rgba(var(--rgb), 0.5)", true)]
    [InlineData("color", "hsl(from red h s l)", true)]
    [InlineData("color", "oklch(0.6 0.12 200)", true)]
    [InlineData("color", "color-mix(in srgb, currentcolor 50%, red)", true)]
    // light-dark() has two colors, or two images in a property that takes one. All of these are as in Chromium.
    [InlineData("color", "light-dark(rgb(0, 0, 0), white)", true)]
    [InlineData("color", "Light-Dark(currentcolor,light-dark(#fff, oklch(0.6 0.12 200)))", true)]
    [InlineData("color", "light-dark(Canvas, transparent)", true)]
    [InlineData("color", "light-dark(var(--colors))", true)]
    [InlineData("color", "light-dark()", false)]
    [InlineData("color", "light-dark(red)", false)]
    [InlineData("color", "light-dark(red, blue, lime)", false)]
    [InlineData("color", "light-dark(red,)", false)]
    [InlineData("color", "light-dark(red,,blue)", false)]
    [InlineData("color", "light-dark(red blue)", false)]
    [InlineData("color", "light-dark(red, blue lime)", false)]
    [InlineData("color", "light-dark(rgb(1, 2, 3) red, blue)", false)]
    [InlineData("color", "light-dark(red, inherit)", false)]
    [InlineData("color", "light-dark(red, 1px)", false)]
    [InlineData("color", "light-dark(red, colour)", false)]
    [InlineData("color", "light-dark(red, hsla(0, 0, 0, 1))", false)]
    [InlineData("color", "light-dark(red, light-dark(blue))", false)]
    [InlineData("color", "color-mix(in srgb, red, light-dark(blue))", false)]
    [InlineData("color", "color-mix(in srgb, light-dark(red, blue), light-dark(blue))", false)]
    [InlineData("border-top-color", "light-dark(red, blue", true)]
    [InlineData("border-top-color", "light-dark(red, rgb(0, 0, 255", true)]
    [InlineData("border", "1px solid light-dark(red, blue)", true)]
    [InlineData("border", "light-dark(1px solid red, 1px solid blue)", false)]
    [InlineData("box-shadow", "0 0 1px light-dark(red)", false)]
    [InlineData("width", "light-dark(1px, 2px)", false)]
    [InlineData("content", "\"light-dark(a)\"", true)]
    [InlineData("--custom", "light-dark(a)", true)]
    [InlineData("background-image", "light-dark(none, none)", true)]
    [InlineData("background-image", "light-dark(url(a.png), linear-gradient(light-dark(red, blue), lime))", true)]
    [InlineData("background-image", "light-dark(image-set(\"a.png\" 1x), url(b.png))", true)]
    [InlineData("background-image", "light-dark(url(b.png), image-set(\"a.png\" 1x))", true)]
    [InlineData("background-image", "light-dark(\"a.png\", \"b.png\")", false)]
    [InlineData("list-style-image", "light-dark(url(a.png), none)", true)]
    [InlineData("list-style-image", "light-dark(red, blue)", false)]
    [InlineData("list-style", "light-dark(url(a.png), url(b.png)) inside", true)]
    [InlineData("list-style", "light-dark(red, blue) inside", false)]
    [InlineData("background-image", "light-dark(url(a.png),)", false)]
    [InlineData("background-image", "light-dark(, url(a.png))", false)]
    [InlineData("background-image", "light-dark(url(a.png), red)", false)]
    [InlineData("background-image", "light-dark(red, url(a.png))", false)]
    [InlineData("background-image", "light-dark(light-dark(url(a.png), none), red)", false)]
    [InlineData("background-image", "light-dark(url(a.png), url(b.png) none)", false)]
    [InlineData("background", "light-dark(red, blue) light-dark(none, url(a.png))", true)]
    [InlineData("background", "light-dark(light-dark(url(a.png), none), url(b.png)) lime", true)]
    [InlineData("background", "light-dark(red url(a.png), blue)", false)]
    // color-scheme is normal | [ light | dark | <custom-ident> ]+ && only?. So are these.
    [InlineData("color-scheme", "normal", true)]
    [InlineData("color-scheme", "Light Dark", true)]
    [InlineData("color-scheme", "only light", true)]
    [InlineData("color-scheme", "dark light only", true)]
    [InlineData("color-scheme", "sepia", true)]
    [InlineData("color-scheme", "--x none", true)]
    [InlineData("color-scheme", "unset", true)]
    [InlineData("color-scheme", "var(--scheme) only", true)]
    [InlineData("color-scheme", "normal dark", false)]
    [InlineData("color-scheme", "only", false)]
    [InlineData("color-scheme", "only only", false)]
    [InlineData("color-scheme", "only dark only", false)]
    [InlineData("color-scheme", "light only dark", false)]
    [InlineData("color-scheme", "light, dark", false)]
    [InlineData("color-scheme", "dark inherit", false)]
    [InlineData("color-scheme", "default", false)]
    [InlineData("color-scheme", "1", false)]
    [InlineData("color-scheme", "\"dark\"", false)]
    [InlineData("color", "transparent", true)]
    [InlineData("color", "currentcolor", true)]
    [InlineData("color", "Canvas", true)]
    [InlineData("color", "#0f08", true)]
    // A length can have a viewport unit or be calculated from percentages, but not from numbers.
    [InlineData("vertical-align", "1vw", true)]
    [InlineData("vertical-align", "calc(50% - 2px)", true)]
    [InlineData("vertical-align", "calc(2 * 3)", false)]
    // Only one word of a background can be its color. A position and a size are none, also where no
    // space parts them from the slash.
    [InlineData("background", "red url(a.png) 0 0/10px 10px", true)]
    [InlineData("background", "url(a.png) no-repeat center/contain, red", true)]
    [InlineData("background", "red pink", false)]
    [InlineData("background", "red url(a.png) 0 0/10px 10px pink", false)]
    // CSS Values 4 calc-type-checking: a bare <number> (unitless, incl. 0) is a
    // type error as a top-level min()/max()/clamp() argument in a length context,
    // so the declaration is dropped (WPT css-values/max-unitless-zero-invalid).
    [InlineData("height", "min(0, 100%)", false)]
    [InlineData("height", "min(100%)", true)]
    [InlineData("width", "max(0, 100px)", false)]
    [InlineData("height", "clamp(0, 50%, 100%)", false)]
    [InlineData("margin-left", "min(1, 10px)", false)]
    [InlineData("top", "max(50%, min(0, 10px))", false)]   // caught in the nested min()
    // Unless it is numbers alone that are compared, and what they come to multiplies a length.
    [InlineData("width", "calc(10px * max(1, 2))", true)]
    [InlineData("margin", "1px calc(clamp(0, .5, 1) * 100%)", true)]
    [InlineData("margin", "min(0, 1px) calc(10px * max(1, 2))", false)]
    [InlineData("width", "calc(10px + max(1, 2))", false)]
    // Valid math is untouched: 0px is a length, calc() may carry a <number>, and a
    // number outside the length-property set (opacity/line-height) is not policed.
    [InlineData("height", "min(0px, 100%)", true)]
    [InlineData("width", "max(calc(100% / 3), 50px)", true)]
    [InlineData("height", "clamp(10px, 50%, 100px)", true)]
    [InlineData("width", "min(50%, var(--x))", true)]      // substitution deferred
    [InlineData("opacity", "clamp(0, 0.5, 1)", true)]      // <number> property, allowed
    [InlineData("line-height", "min(1.5, 2)", true)]       // <number> property, allowed
    // One keyword is for an axis, and up to two are for both of them. All of these are as in Chromium.
    [InlineData("overflow", "Hidden  Scroll", true)]
    [InlineData("overflow", "hidden\nclip", true)]
    [InlineData("overflow", "hidden scroll auto", false)]
    [InlineData("overflow", "hidden none", false)]
    [InlineData("overflow-x", "clip", true)]
    [InlineData("overflow-y", "hidden scroll", false)]
    [InlineData("overflow-inline", "auto", true)]
    [InlineData("overflow-block", "auto auto", false)]
    [InlineData("overflow-inline", "none", false)]
    [InlineData("overscroll-behavior", "contain none", true)]
    [InlineData("overscroll-behavior", "chain", true)]
    [InlineData("overscroll-behavior", "none none none", false)]
    [InlineData("overscroll-behavior", "contain inherit", false)]
    [InlineData("overscroll-behavior-x", "none", true)]
    [InlineData("overscroll-behavior-y", "contain none", false)]
    [InlineData("overscroll-behavior-block", "Contain", true)]
    [InlineData("overscroll-behavior-inline", "hidden", false)]
    [InlineData("overscroll-behavior-inline", "0", false)]
    // container is <'container-name'> [ / <'container-type'> ]?. All of these are as in Chromium.
    [InlineData("container", "main", true)]
    [InlineData("container", "Side main / Size", true)]
    [InlineData("container", "side \t main / size", true)]
    [InlineData("container", "main/inline-size", true)]
    [InlineData("container", "main / normal", true)]
    [InlineData("container", "none / size", true)]
    [InlineData("container", "--main / size", true)]
    [InlineData("container", "inline-size", true)]                        // a name like any other
    [InlineData("container", "Inherit", true)]
    [InlineData("container", "var(--name) / foo", true)]
    [InlineData("container", "main / scroll-state", true)]
    [InlineData("container", "main / scroll-state inline-size", true)]
    [InlineData("container", "main / size anchored scroll-state", true)]  // CSS Anchor Positioning 2
    [InlineData("container", "a\\/b / size", true)]
    [InlineData("container", "a\\ b / size", true)]
    [InlineData("container", "\\31 23 / size", true)]                     // the name 123
    [InlineData("container", "\\31  23 / size", false)]                   // the name 1, and 23 is none
    [InlineData("container", "main\\\n/ size", false)]                    // a backslash alone is no escape
    [InlineData("container", "\\ none / size", true)]                     // the name ` none`
    [InlineData("container", "N\\4fNE / size", true)]                     // none, written with an escape
    [InlineData("container", "main n\\6fne / size", false)]
    [InlineData("container", "\\61nd / size", false)]
    [InlineData("container", "main n\\6ft / size", false)]
    [InlineData("container", "d\\65 fault / size", false)]
    [InlineData("container", "revert-rule / size", false)]
    [InlineData("container", "main /", false)]
    [InlineData("container", "/ size", false)]
    [InlineData("container", "/", false)]
    [InlineData("container", "main / foo", false)]
    [InlineData("container", "main / none", false)]
    [InlineData("container", "main / inherit", false)]
    [InlineData("container", "main / size / size", false)]
    [InlineData("container", "main // size", false)]
    [InlineData("container", "main / size inline-size", false)]
    [InlineData("container", "main / size size", false)]
    [InlineData("container", "main / normal size", false)]
    [InlineData("container", "main / scroll-state scroll-state", false)]
    [InlineData("container", "main none", false)]
    [InlineData("container", "none main / size", false)]
    [InlineData("container", "inherit / size", false)]
    [InlineData("container", "main default", false)]
    [InlineData("container", "And", false)]
    [InlineData("container", "main or / size", false)]
    [InlineData("container", "not / size", false)]
    [InlineData("container", "5main", false)]
    [InlineData("container", "\"main\" / size", false)]
    [InlineData("container", "main, side / size", false)]
    [InlineData("container", "main(side) / size", false)]
    // Each of its longhands is checked by itself too.
    [InlineData("container-name", "main", true)]
    [InlineData("container-name", "Side --main", true)]
    [InlineData("container-name", "None", true)]
    [InlineData("container-name", "size", true)]                          // a name like any other
    [InlineData("container-name", "a\\ b", true)]
    [InlineData("container-name", "main\\ ", true)]                       // the name `main `
    [InlineData("container-name", "n\\6fne", true)]
    [InlineData("container-name", "revert-layer", true)]
    [InlineData("container-name", "var(--name) none", true)]              // checked once it has its value
    [InlineData("container-name", "main none", false)]
    [InlineData("container-name", "none none", false)]
    [InlineData("container-name", "main n\\6fne", false)]
    [InlineData("container-name", "main inherit", false)]
    [InlineData("container-name", "main initial", false)]                 // a layer can have this name
    [InlineData("container-name", "unset main", false)]
    [InlineData("container-name", "main Revert", false)]
    [InlineData("container-name", "main revert-layer", false)]
    [InlineData("container-name", "Default", false)]
    [InlineData("container-name", "main and", false)]
    [InlineData("container-name", "5", false)]
    [InlineData("container-name", "\"main\"", false)]
    [InlineData("container-name", "main, side", false)]
    [InlineData("container-name", "main / size", false)]
    [InlineData("container-type", "normal", true)]
    [InlineData("container-type", "Inline-Size", true)]
    [InlineData("container-type", "scroll-state", true)]
    [InlineData("container-type", "inline-size scroll-state", true)]
    [InlineData("container-type", "anchored scroll-state size", true)]
    [InlineData("container-type", "unset", true)]
    [InlineData("container-type", "size var(--type)", true)]
    [InlineData("container-type", "foo", false)]
    [InlineData("container-type", "none", false)]
    [InlineData("container-type", "block-size", false)]
    [InlineData("container-type", "size inline-size", false)]
    [InlineData("container-type", "size size", false)]
    [InlineData("container-type", "normal scroll-state", false)]
    [InlineData("container-type", "size, scroll-state", false)]
    [InlineData("container-type", "size inherit", false)]
    // writing-mode has the legacy keywords of SVG 1.1 too, and -webkit-writing-mode neither those nor the
    // sideways ones. Chromium ignores the other prefixes, so nothing is valid for them.
    [InlineData("writing-mode", "sideways-lr", true)]
    [InlineData("writing-mode", "TB-RL", true)]
    [InlineData("writing-mode", "lr", true)]
    [InlineData("writing-mode", "revert-layer", true)]
    [InlineData("writing-mode", "var(--mode)", true)]
    [InlineData("writing-mode", "bogus", false)]
    [InlineData("writing-mode", "tb-lr", false)]
    [InlineData("writing-mode", "vertical-rl vertical-lr", false)]
    [InlineData("-webkit-writing-mode", "vertical-lr", true)]
    [InlineData("-webkit-writing-mode", "inherit", true)]
    [InlineData("-webkit-writing-mode", "sideways-lr", false)]
    [InlineData("-webkit-writing-mode", "tb-rl", false)]
    [InlineData("-ms-writing-mode", "tb-rl", false)]
    [InlineData("-MS-WRITING-MODE", "vertical-rl", false)]
    [InlineData("-ms-writing-mode", "inherit", false)]
    [InlineData("-ms-writing-mode", "var(--mode)", false)]
    [InlineData("-moz-writing-mode", "vertical-rl", false)]
    [InlineData("-o-writing-mode", "vertical-rl", false)]
    [InlineData("--ms-writing-mode", "tb-rl", true)]                      // a custom property like any other
    // pointer-events takes these keywords alone, and Chromium ignores it with any prefix.
    [InlineData("pointer-events", "auto", true)]
    [InlineData("pointer-events", "none", true)]
    [InlineData("pointer-events", "visiblePainted", true)]
    [InlineData("pointer-events", "visibleFill", true)]
    [InlineData("pointer-events", "visibleStroke", true)]
    [InlineData("pointer-events", "visible", true)]
    [InlineData("pointer-events", "painted", true)]
    [InlineData("pointer-events", "fill", true)]
    [InlineData("pointer-events", "stroke", true)]
    [InlineData("pointer-events", "all", true)]
    [InlineData("Pointer-Events", "BOUNDING-BOX", true)]
    [InlineData("pointer-events", "Initial", true)]
    [InlineData("pointer-events", "var(--events) none", true)]            // checked once it has its value
    [InlineData("pointer-events", "bogus", false)]
    [InlineData("pointer-events", "visible-painted", false)]
    [InlineData("pointer-events", "hidden", false)]
    [InlineData("pointer-events", "auto none", false)]
    [InlineData("pointer-events", "inherit none", false)]
    [InlineData("pointer-events", "\"none\"", false)]
    [InlineData("pointer-events", "0", false)]
    [InlineData("-webkit-pointer-events", "none", false)]
    [InlineData("-Moz-Pointer-Events", "inherit", false)]
    [InlineData("-ms-pointer-events", "var(--events)", false)]
    [InlineData("-o-pointer-events", "bogus", false)]
    [InlineData("--pointer-events", "bogus", true)]
    // list-style is [ inside | outside ] || [ <image> | none ] || [ <counter-style> | <string> | none ]. Any name can be
    // that of an @counter-style. The answers are those of CSS.supports() in Chromium 159.
    [InlineData("list-style", "none", true)]
    [InlineData("list-style", "Square Inside url(x.png)", true)]
    [InlineData("list-style", "none disc", true)]
    [InlineData("list-style", "none none", true)]
    [InlineData("list-style", "none url(x.png) inside", true)]
    [InlineData("list-style", "\"- \" inside", true)]
    [InlineData("list-style", "bogus", true)]
    [InlineData("list-style", "--foo inside", true)]
    [InlineData("list-style", "inside outside", true)]
    [InlineData("list-style", "image-set(url(x.png) 1x)", true)]
    [InlineData("list-style", "symbols(\"*\")", true)]
    [InlineData("list-style", "Unset", true)]
    [InlineData("list-style", "var(--a) var(--b) var(--c)", true)]
    [InlineData("list-style", "none none none", false)]
    [InlineData("list-style", "none none disc", false)]
    [InlineData("list-style", "none disc url(x.png)", false)]
    [InlineData("list-style", "square circle", false)]
    [InlineData("list-style", "\"a\" \"b\"", false)]
    [InlineData("list-style", "url(x.png) url(y.png)", false)]
    [InlineData("list-style", "square / inside", false)]
    [InlineData("list-style", "square, inside", false)]
    [InlineData("list-style", "inherit square", false)]
    [InlineData("list-style", "default", false)]
    [InlineData("list-style", "5px", false)]
    [InlineData("list-style", "1foo", false)]
    [InlineData("list-style", "rgb(1, 2, 3)", false)]
    [InlineData("list-style-position", "Outside", true)]
    [InlineData("list-style-position", "none", false)]
    [InlineData("list-style-position", "inside inside", false)]
    [InlineData("list-style-image", "None", true)]
    [InlineData("list-style-image", "url(\"a b.png\")", true)]
    [InlineData("list-style-image", "linear-gradient(red, blue)", true)]
    [InlineData("list-style-image", "auto", false)]
    [InlineData("list-style-image", "none none", false)]
    [InlineData("list-style-image", "url(a.png) url(b.png)", false)]
    [InlineData("list-style-image", "\"url(a.png)\"", false)]
    [InlineData("border-collapse", "Collapse", true)]
    [InlineData("border-collapse", "separate", true)]
    [InlineData("border-collapse", "none", false)]
    [InlineData("border-collapse", "collapse separate", false)]
    // border-spacing is one length or two, and none below zero.
    [InlineData("border-spacing", "0", true)]
    [InlineData("border-spacing", "3px 4em", true)]
    [InlineData("border-spacing", "calc(1px + 1em)3px", true)]
    [InlineData("border-spacing", "calc(-1px)", true)]
    [InlineData("border-spacing", "5", false)]
    [InlineData("border-spacing", "-1px", false)]
    [InlineData("border-spacing", "1px -1px", false)]
    [InlineData("border-spacing", "10%", false)]
    [InlineData("border-spacing", "medium", false)]
    [InlineData("border-spacing", "1px 2px 3px", false)]
    // Only a custom property takes a {} block. In any other it can be the whole value while there is something to
    // substitute in it. A script cannot set the others in Chromium either.
    [InlineData("color", "red { }", false)]
    [InlineData("width", "{ a: b }", false)]
    [InlineData("width", " { a: VAR(--x) } ", true)]
    [InlineData("width", "{ env(x) }", true)]
    [InlineData("width", "1px { a: var(--x) }", false)]
    [InlineData("width", "{ a: var(--x) } { }", false)]
    [InlineData("width", "{ a: var(--x)", true)]                          // the end closes it
    [InlineData("transition", "{ }", false)]
    [InlineData("--custom", "a { b } c", true)]
    [InlineData("transform", "translate({ a: b })", true)]                // the block is the function's
    [InlineData("content", "\"{}\" '{'", true)]
    [InlineData("font-family", "a\\{b\\}", true)]
    [InlineData("background-image", "url(a{b}.png)", true)]
    public void IsAcceptableDeclarationValue_Matches_The_Cascade_Table(
        string property, string value, bool expected)
    {
        Assert.Equal(expected, CssDeclarationValidator.IsAcceptableDeclarationValue(property, value));
    }

    private static readonly string[] Sizes =
    [
        "width", "height", "inline-size", "block-size",
        "min-width", "min-height", "min-inline-size", "min-block-size",
        "max-width", "max-height", "max-inline-size", "max-block-size",
    ];

    // The one keyword that is not the same for all of them.
    [Theory]
    [InlineData("auto", false)]
    [InlineData("none", true)]
    [InlineData("None", true)]
    public void A_Maximum_Can_Be_None_And_The_Other_Sizes_Auto(string value, bool isForMaximum)
    {
        foreach (var property in Sizes)
        {
            var acceptable = property.StartsWith("max-", StringComparison.Ordinal) == isForMaximum;
            Assert.Equal(acceptable, CssDeclarationValidator.IsAcceptableDeclarationValue(property, value));
            Assert.Equal(acceptable, CssStyleEngine.EvaluatesSupportsCondition($"({property}: {value})"));
        }
    }

    // An invalid size would win over the valid one before it, and a box with such a width has none. The answers
    // are those of CSS.supports() in Chromium 159. CssLengthPercentageTests has more about calculations.
    [Theory]
    [InlineData("Min-Content", true)]
    [InlineData("max-content", true)]
    [InlineData("fit-content", true)]
    [InlineData("stretch", true)]
    [InlineData("-webkit-fill-available", true)]
    [InlineData("-webkit-fit-content", true)]
    [InlineData("-webkit-min-content", true)]
    [InlineData("-webkit-max-content", true)]
    [InlineData("-moz-available", false)]
    [InlineData("-moz-fit-content", false)]
    [InlineData("fill-available", false)]
    [InlineData("-webkit-stretch", false)]
    [InlineData("intrinsic", false)]
    [InlineData("normal", false)]
    [InlineData("medium", false)]
    [InlineData("red", false)]
    [InlineData("bogus", false)]
    [InlineData("\"10px\"", false)]
    [InlineData("auto auto", false)]
    [InlineData("10px 20px", false)]
    [InlineData("10 px", false)]
    [InlineData("0 px", false)]
    // Lengths and percentages, but none below zero.
    [InlineData("0", true)]
    [InlineData("-0px", true)]
    [InlineData("-0.00cqw", true)]
    [InlineData("1e2px", true)]
    [InlineData("50%", true)]
    [InlineData("10DVH", true)]
    [InlineData("10", false)]
    [InlineData("-5px", false)]
    [InlineData("-5%", false)]
    [InlineData("-.05cqw", false)]
    [InlineData("-0.0e1xp", false)]
    [InlineData("10deg", false)]
    [InlineData("1fr", false)]
    [InlineData("10xp", false)]
    // Units that only layout can resolve.
    [InlineData("10cqw", true)]
    [InlineData("1.5cqmin", true)]
    [InlineData("2rcap", true)]
    [InlineData("cqw", false)]
    [InlineData("10xcqw", false)]
    // A calculation is brought into range.
    [InlineData("calc(-10px)", true)]
    [InlineData("calc(10px + 5%)", true)]
    [InlineData("min(10px, 5%)", true)]
    [InlineData("-webkit-calc(100% - 10px)", true)]
    [InlineData("round(up, 50%, 10px)", true)]
    [InlineData("anchor-size(--a width)", true)]
    [InlineData("calc-size(min-content, size * 2)", true)]
    [InlineData("calc-size(min-content, size) 10px", false)]
    [InlineData("calc(1)", false)]
    [InlineData("calc(100% - 0)", false)]
    [InlineData("calc(100%-10px)", false)]
    [InlineData("100% - 10px", false)]
    [InlineData("anchor(--a right)", false)]
    [InlineData("fit-content(10px)", false)]
    [InlineData("url(a.png)", false)]
    // Hacks for old browsers, and what is left of a template without its value.
    [InlineData("100px\\9", false)]
    [InlineData("auto\\9", false)]
    [InlineData("expression(document.body.clientWidth > 800 ? '800px' : 'auto')", false)]
    [InlineData("-moz-calc(100% - 10px)", false)]
    [InlineData("undefinedpx", false)]
    [InlineData("NaNpx", false)]
    [InlineData("px", false)]
    [InlineData("%", false)]
    // What is only known later.
    [InlineData("var(--w)", true)]
    [InlineData("attr(data-w px)", true)]
    [InlineData("inherit", true)]
    [InlineData("Revert-Layer", true)]
    public void A_Size_Is_Checked_In_Full(string value, bool acceptable)
    {
        foreach (var property in Sizes)
        {
            Assert.Equal(acceptable, CssDeclarationValidator.IsAcceptableDeclarationValue(property, value));
            Assert.Equal(acceptable, CssStyleEngine.EvaluatesSupportsCondition($"({property}: {value})"));
        }
    }

    // The other flow-relative properties can win over physical ones as well, and are checked for the same reason.
    // PatternFly has a class for each side with `padding-inline-start: auto`. The answers are Chromium's.
    [Theory]
    [InlineData("margin-inline-start", "auto", true)]
    [InlineData("margin-inline-start", "-5px", true)]
    [InlineData("margin-inline-start", "5px 5px", false)]
    [InlineData("margin-inline-start", "auto 5px", false)]
    [InlineData("margin-inline-start", "calc(1px)calc(1px)", false)]
    [InlineData("margin-inline-start", "none", false)]
    [InlineData("margin-inline", "5px auto", true)]
    [InlineData("margin-inline", "1px 2px 3px", false)]
    [InlineData("padding-inline-start", "5%", true)]
    [InlineData("padding-inline-start", "auto", false)]
    [InlineData("PADDING-Inline-Start", "Auto", false)]
    [InlineData("padding-inline-start", "-5px", false)]
    [InlineData("padding-inline", "auto", false)]
    [InlineData("inset-block-end", "auto", true)]
    [InlineData("inset-block-end", "anchor(--a left)", true)]
    [InlineData("inset-block-end", "red", false)]
    [InlineData("inset-block", "1px 2px", true)]
    [InlineData("scroll-margin-block-start", "-5px", true)]
    [InlineData("scroll-margin-block-start", "5%", false)]
    [InlineData("scroll-padding-block-start", "auto", true)]
    [InlineData("scroll-padding-block-start", "-5px", false)]
    [InlineData("border-inline-start-width", "thin", true)]
    [InlineData("border-inline-start-width", "5%", false)]
    [InlineData("border-inline-start-style", "dotted", true)]
    [InlineData("border-inline-start-style", "dotted solid", false)]
    [InlineData("border-inline-start-color", "currentcolor", true)]
    [InlineData("border-inline-start-color", "bogus", false)]
    [InlineData("border-inline-color", "red blue", true)]
    [InlineData("border-inline-start", "1px solid red", true)]
    [InlineData("border-inline-start", "1px solid bogus", false)]
    [InlineData("min-inline-size", "auto", true)]
    [InlineData("min-inline-size", "none", false)]
    [InlineData("max-inline-size", "none", true)]
    [InlineData("max-inline-size", "auto", false)]
    [InlineData("max-block-size", "-moz-fit-content", false)]
    [InlineData("contain-intrinsic-inline-size", "none", true)]
    [InlineData("contain-intrinsic-inline-size", "auto 5px", true)]
    [InlineData("contain-intrinsic-inline-size", "5px auto", false)]
    [InlineData("contain-intrinsic-inline-size", "5px 5px", false)]
    [InlineData("contain-intrinsic-inline-size", "5%", false)]
    [InlineData("contain-intrinsic-inline-size", "thin", false)]
    public void A_Flow_Relative_Property_Is_Checked_In_Full(string property, string value, bool acceptable) =>
        Assert.Equal(acceptable, CssDeclarationValidator.IsAcceptableDeclarationValue(property, value));

    // The names of a radius compete for the corners, so that an invalid `border-radius: none` would take the place of a
    // valid corner. In quirks mode, too, a radius has a unit.
    [Theory]
    [InlineData("border-start-start-radius", "5px", true)]
    [InlineData("border-start-start-radius", "5px 10%", true)]
    [InlineData("border-start-start-radius", "calc(1px)calc(2px)", true)]
    [InlineData("border-start-start-radius", "calc(-1px)", true)]
    [InlineData("border-start-start-radius", "-0px", true)]
    [InlineData("border-start-start-radius", "0", true)]
    [InlineData("border-start-start-radius", "5", false)]
    [InlineData("border-start-start-radius", "-5px", false)]
    [InlineData("border-start-start-radius", "5px -5px", false)]
    [InlineData("border-start-start-radius", "5px 5px 5px", false)]
    [InlineData("border-start-start-radius", "5px / 5px", false)]
    [InlineData("border-start-start-radius", "5px/5px", false)]
    [InlineData("border-start-start-radius", "none", false)]
    [InlineData("border-start-start-radius", "calc(1)", false)]
    [InlineData("border-top-left-radius", "5px 10cqw", true)]
    [InlineData("border-top-left-radius", "5px 5", false)]
    [InlineData("border-top-left-radius", "auto", false)]
    [InlineData("border-radius", "1px 2px 3px 4px / 5%", true)]
    [InlineData("border-radius", "calc(1px / 2)/calc(4px / 2)", true)]
    [InlineData("Border-Radius", "1PX 2Px", true)]
    [InlineData("border-radius", "inherit", true)]
    [InlineData("border-radius", "var(--r) / 1px", true)]
    [InlineData("border-radius", "1px 2px 3px 4px 5px", false)]
    [InlineData("border-radius", "1px / 1px 2px 3px 4px 5px", false)]
    [InlineData("border-radius", "1px / 2px / 3px", false)]
    [InlineData("border-radius", "1px /", false)]
    [InlineData("border-radius", "/ 1px", false)]
    [InlineData("border-radius", "1px, 2px", false)]
    [InlineData("border-radius", "5", false)]
    [InlineData("BORDER-Radius", "None", false)]
    [InlineData("--border-radius", "none", true)]
    public void A_Radius_Is_Checked_In_Full(string property, string value, bool acceptable)
    {
        var before = CssDocumentMode.QuirksMode;
        try
        {
            foreach (var quirksMode in new[] { false, true })
            {
                CssDocumentMode.QuirksMode = quirksMode;
                Assert.Equal(acceptable, CssDeclarationValidator.IsAcceptableDeclarationValue(property, value));
            }
        }
        finally
        {
            CssDocumentMode.QuirksMode = before;
        }
    }

    // CSS needs no white space after a function, a percentage and a string, nor before a string, a hash, and the sign or
    // the dot of a number. What touches there was checked as one part. So a valid value was dropped, and an invalid one could
    // pass. The answers are those of CSS.supports() in Chromium 159.
    [Theory]
    [InlineData("background", "3%center navy", true)]
    [InlineData("background", "url(a.png)no-repeat 5%/cover#fff", true)]
    [InlineData("background", "red#00f", false)]
    [InlineData("background", "url(a.png)red blue", false)]
    [InlineData("margin", "calc(10px * max(1, 2))3px", true)]
    [InlineData("gap", "calc(10px * max(1, 2))5%", true)]
    [InlineData("margin", "min(0, 100%)3px", false)]
    [InlineData("margin", "5%0", true)]
    [InlineData("margin", "5%3", false)]
    [InlineData("text-indent", "5%3", false)]
    [InlineData("inset", "-100vh 0 0-100vw", true)]
    [InlineData("inset", "0 1-2px", false)]
    [InlineData("inset", "1px+2", false)]
    [InlineData("border-color", "rgb(1, 2, 3)red", true)]
    [InlineData("border-color", "rgb(1, 2)red", false)]
    [InlineData("list-style", "\"a\"inside", true)]
    [InlineData("list-style", "\"a\"\"b\"", false)]
    [InlineData("margin-inline", "5%auto", true)]
    [InlineData("margin-inline", "5%auto 1px", false)]
    [InlineData("margin-inline-start", "5%5px", false)]
    [InlineData("padding-block", "5%5px", true)]
    [InlineData("padding-block", "5%-1px", false)]
    [InlineData("inset-block", "1px+2px", true)]
    [InlineData("inset-block", "1px+2px.5em", false)]
    [InlineData("scroll-padding-inline", "5%auto", true)]
    [InlineData("border-block-color", "rgb(0 0 0)red", true)]
    [InlineData("border-inline", "2px solid#f00", true)]
    [InlineData("border-inline", "2px solid#f00#0f0", false)]
    [InlineData("border-radius", "10%calc(3px*1.5)", true)]
    [InlineData("border-radius", "10%5px/5%.5em", true)]
    [InlineData("border-radius", "10%5", false)]
    [InlineData("border-radius", "10%5px/5%-1px", false)]
    [InlineData("border-top-left-radius", "10%5px", true)]
    [InlineData("border-start-end-radius", "10%5px 1px", false)]
    public void Parts_That_Touch_Are_Checked_One_By_One(string property, string value, bool acceptable) =>
        Assert.Equal(acceptable, CssDeclarationValidator.IsAcceptableDeclarationValue(property, value));

    // As in Chromium, a unit can be missing in quirks mode, but not by the names that quirks mode is older than.
    [Theory]
    [InlineData("width", "10", true)]
    [InlineData("Height", "+1.5", true)]
    [InlineData("width", "0", true)]
    [InlineData("width", "-10", false)]
    [InlineData("width", "10 px", false)]
    [InlineData("width", "10deg", false)]
    [InlineData("width", "calc(10)", false)]
    [InlineData("height", "bogus", false)]
    [InlineData("min-width", "10", true)]
    [InlineData("max-height", "+1.5", true)]
    [InlineData("max-width", "-10", false)]
    [InlineData("min-height", "none", false)]
    [InlineData("inline-size", "10", false)]
    [InlineData("block-size", "10", false)]
    [InlineData("inline-size", "10px", true)]
    [InlineData("max-inline-size", "10", false)]
    [InlineData("margin-inline-start", "10", false)]
    [InlineData("margin-inline-start", "0", true)]
    [InlineData("padding-inline", "0 10", false)]
    [InlineData("padding-inline", "5%10", false)]
    [InlineData("padding", "5%10", true)]
    [InlineData("border-inline-start", "10 solid", false)]
    public void A_Size_In_Quirks_Mode(string property, string value, bool acceptable)
    {
        var before = CssDocumentMode.QuirksMode;
        try
        {
            CssDocumentMode.QuirksMode = true;
            Assert.Equal(acceptable, CssDeclarationValidator.IsAcceptableDeclarationValue(property, value));
        }
        finally
        {
            CssDocumentMode.QuirksMode = before;
        }
    }

    [Fact]
    public void IsAcceptableDeclarationValue_Is_Case_Insensitive_On_Property_And_Value()
    {
        Assert.True(CssDeclarationValidator.IsAcceptableDeclarationValue("DISPLAY", "BLOCK"));
        Assert.False(CssDeclarationValidator.IsAcceptableDeclarationValue("Display", "Bogus"));
        Assert.True(CssDeclarationValidator.IsAcceptableDeclarationValue("Max-Width", "None"));
        Assert.False(CssDeclarationValidator.IsAcceptableDeclarationValue("MAX-HEIGHT", "AUTO"));
    }

    [Fact]
    public void IsAcceptableDeclarationValue_Rejects_Null_Property()
    {
        Assert.Throws<ArgumentNullException>(
            () => CssDeclarationValidator.IsAcceptableDeclarationValue(null!, "block"));
    }

    [Fact]
    public void IsAcceptableDeclarationValue_Treats_Null_Value_As_Unacceptable()
    {
        Assert.False(CssDeclarationValidator.IsAcceptableDeclarationValue("color", null!));
        Assert.False(CssDeclarationValidator.IsAcceptableDeclarationValue("--custom", null!));
    }
}
