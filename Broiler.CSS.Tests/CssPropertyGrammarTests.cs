using System.Text.RegularExpressions;

namespace Broiler.CSS.Tests;

/// <summary>
/// <see cref="CssPropertyGrammar"/>: which values each property takes. The answers are those of
/// <c>CSS.supports(property, value)</c> in Chromium 159, except where it says so. In the tests a <c>¦</c> is between two
/// values.
/// </summary>
public sealed partial class CssPropertyGrammarTests
{
    private static void Check(string properties, string valid, string invalid)
    {
        foreach (var property in properties.Split(", "))
        {
            Assert.All(valid.Split(" ¦ "), value => Assert.True(CssPropertyGrammar.Allows(property, value), $"valid is {property}: {value}"));
            Assert.All(invalid.Split(" ¦ "), value => Assert.False(CssPropertyGrammar.Allows(property, value), $"invalid is {property}: {value}"));
        }
    }

    [Theory]
    [InlineData("color, background-color, border-top-color, text-decoration-color, fill",
        "red ¦ RED ¦ currentColor ¦ transparent ¦ Canvas ¦ #fff ¦ #ffff ¦ #0a0b0c ¦ #0a0b0c0d", "reddish ¦ #ff ¦ #fffff ¦ #ggg ¦ fff ¦ 1 ¦ red blue ¦ red\\9 ¦ auto")]
    [InlineData("color", "rgb(1, 2, 3) ¦ rgba(1, 2, 3, .5) ¦ rgb(1 2 3 / 50%) ¦ rgb(10%, 20%, 30%) ¦ rgb(none 1 2) ¦ rgb(calc(1 + 1) 2 3)",
        "rgb(1, 2) ¦ rgb(1, 2%, 3) ¦ rgb(1 2 3, .5) ¦ rgb(1, 2, 3 / .5) ¦ rgb(1px 2 3) ¦ rgb(a) ¦ rgb(1 2 3 4)")]
    [InlineData("color", "hsl(1, 2%, 3%) ¦ hsl(1deg 2 3) ¦ hsla(0.5turn, 2%, 3%, 1) ¦ hwb(1 2% 3%) ¦ lab(1 2 3) ¦ lch(1 2 3deg) ¦ oklch(50% .1 none / .5)",
        "hsl(1, 2, 3) ¦ hsl(1% 2 3) ¦ hwb(1, 2%, 3%) ¦ lab(1, 2, 3) ¦ lch(1 2deg 3)")]
    [InlineData("color", "color(srgb 1 1 1) ¦ color(display-p3 1 0 0 / .5) ¦ color(xyz-d50 1% 2% 3%) ¦ light-dark(red, #fff) ¦ contrast-color(red)",
        "color(1 1 1) ¦ color(foo 1 1 1) ¦ color(srgb 1 1) ¦ light-dark(red) ¦ light-dark(red, url(a)) ¦ contrast-color()")]
    [InlineData("color", "color-mix(in srgb, red, blue) ¦ color-mix(in srgb, red 10%, 20% blue) ¦ color-mix(in hsl longer hue, red, blue) ¦ color-mix(red, blue)",
        "color-mix(in srgb, red) ¦ color-mix(in srgb longer hue, red, blue) ¦ color-mix(in foo, red, blue) ¦ color-mix(in srgb, red 101%, blue)")]
    [InlineData("color", "rgb(from red r g b) ¦ rgb(from red calc(r * 2) g b / alpha) ¦ oklch(from #fff l c h) ¦ color(from red srgb r g b) ¦ alpha(from red / .5)",
        "rgb(from r g b) ¦ rgb(from red r g) ¦ color(from red r g b)")]
    [InlineData("border-color", "red ¦ red #fff blue ¦ red red red red", "red red red red red ¦ red, blue ¦ red 1px ¦ none")]
    [InlineData("accent-color, caret-color", "auto ¦ red", "none ¦ auto red")]
    [InlineData("opacity, fill-opacity, shape-image-threshold", "0 ¦ .5 ¦ -1 ¦ 2 ¦ 50% ¦ calc(1 / 2)", "half ¦ 1px ¦ calc(1px) ¦ .5 .5")]
    public void Colors(string properties, string valid, string invalid) => Check(properties, valid, invalid);

    [Theory]
    [InlineData("width, height, min-width, min-height", "auto ¦ 0 ¦ 1px ¦ 1.5e1em ¦ 50% ¦ min-content ¦ fit-content ¦ stretch ¦ -webkit-fill-available ¦ calc(100% - 1px) ¦ calc-size(auto, size) ¦ anchor-size(width)",
        "none ¦ wide ¦ 1 ¦ -1px ¦ 1px 1px ¦ calc(1) ¦ anchor(top)")]
    [InlineData("max-width, max-height", "none ¦ 1px ¦ 50% ¦ max-content", "auto ¦ 5 ¦ -1px")]
    [InlineData("margin-left, margin-block-start", "auto ¦ 0 ¦ -1px ¦ 5% ¦ calc(1px + 1%) ¦ anchor-size(width, 1px)", "big ¦ 5 ¦ none ¦ 1px 1px ¦ anchor(top)")]
    [InlineData("margin", "auto ¦ 1px 2px ¦ 1px auto 3px 4px", "5 ¦ 1px 2 ¦ 1px 2px 3px 4px 5px ¦ 1px, 2px ¦ 1px inherit")]
    [InlineData("padding-top, padding-inline-end", "0 ¦ 1px ¦ 5% ¦ calc(-1px)", "auto ¦ -1px ¦ 1 ¦ none")]
    [InlineData("padding", "1px ¦ 1px 2px 3% 4px", "auto ¦ 1px auto ¦ -1px ¦ 1px / 2px")]
    [InlineData("top, inset-inline-end", "auto ¦ 0 ¦ -1px ¦ anchor(top) ¦ anchor(--a bottom, 1px) ¦ calc(anchor(50%) + 1px) ¦ anchor-size(height) ¦ anchor-size(anchor(top))",
        "none ¦ 1 ¦ anchor(foo) ¦ anchor(--a) ¦ anchor(top 1px)")]
    [InlineData("inset", "auto ¦ 1px auto 2% 0", "1 ¦ 1px 1px 1px 1px 1px")]
    [InlineData("border-top-width, outline-width, column-rule-width", "thin ¦ 0 ¦ 1px ¦ calc(1px + 1em)", "auto ¦ 1 ¦ -1px ¦ 1% ¦ calc(1px + 1%)")]
    [InlineData("border-top-style, column-rule-style", "none ¦ hidden ¦ dashed", "auto ¦ full ¦ solid solid")]
    [InlineData("outline-style", "auto ¦ none ¦ solid", "hidden")]
    [InlineData("border, border-left, border-inline-start", "none ¦ 0 ¦ red ¦ 1px solid red ¦ solid rgb(1 2 3) thin", "1 solid red ¦ 1px 2px ¦ solid solid ¦ 1px solid reddish ¦ auto")]
    [InlineData("outline", "auto ¦ 1px auto red ¦ none", "hidden ¦ 1px 1px")]
    [InlineData("outline-offset", "0 ¦ -1px", "auto ¦ 1% ¦ 1")]
    [InlineData("border-radius", "0 ¦ 1px 2% ¦ 1px 2px 3px 4px / 5px", "auto ¦ -1px ¦ 1px / ¦ / 1px ¦ 1px 2px 3px 4px 5px")]
    [InlineData("border-top-left-radius", "1px ¦ 1px 2%", "1px / 2px ¦ 1px 1px 1px")]
    [InlineData("border-image", "none ¦ url(a) 30 ¦ url(a) 30% fill / 1px / 2 round ¦ 1 / auto stretch ¦ linear-gradient(red, blue) 1 / / 2", "url(a) / 1px ¦ 30px ¦ url(a) url(b) ¦ round space stretch")]
    [InlineData("box-shadow", "none ¦ 1px 1px ¦ 0 0 5px 1px red inset ¦ rgb(1 2 3) 1px 1px, inset 0 0 1px", "0 ¦ 1px ¦ 1px 1px -1px ¦ 1px 1px none ¦ none, none ¦ 1px red 1px ¦ 1px 1px 1%")]
    [InlineData("box-sizing", "border-box ¦ content-box", "border ¦ padding-box")]
    [InlineData("aspect-ratio", "auto ¦ 1 ¦ 16 / 9 ¦ auto 1/1 ¦ 1.5 auto", "none ¦ -1 ¦ 1px ¦ 1 / 2 / 3 ¦ 1 2")]
    [InlineData("object-fit", "cover ¦ scale-down", "crop ¦ auto ¦ contain cover")]
    [InlineData("object-position, perspective-origin", "left ¦ 1px 2% ¦ top left ¦ right 1px bottom 2px", "1 ¦ top top ¦ left 1px top ¦ 1px left ¦ 1px 1px 1px")]
    [InlineData("overflow", "auto ¦ hidden clip ¦ overlay ¦ hidden overlay", "none ¦ auto auto auto ¦ -moz-scrollbars-none")]
    [InlineData("overflow-x, overflow-block", "auto ¦ overlay", "auto auto ¦ overlay overlay")]
    [InlineData("contain", "none ¦ strict ¦ size layout paint", "size size ¦ none size ¦ all")]
    [InlineData("contain-intrinsic-size", "none ¦ auto 1px ¦ 1px auto 2px", "auto ¦ 1% ¦ 1px 1px 1px")]
    [InlineData("clip", "auto ¦ rect(1px, 2px, 3px, auto) ¦ rect(1px 2px 3px 4px)", "none ¦ rect(1px) ¦ rect(1px, 2px 3px 4px) ¦ 1px")]
    [InlineData("zoom", "normal ¦ 1 ¦ 150%", "reset ¦ -1 ¦ 1px")]
    [InlineData("z-index", "auto ¦ -1 ¦ calc(1.5)", "top ¦ 1.5 ¦ 1px ¦ none")]
    public void Boxes(string properties, string valid, string invalid) => Check(properties, valid, invalid);

    [Theory]
    [InlineData("background-image, border-image-source, mask-image", "none ¦ url(a) ¦ url(\"a\") ¦ linear-gradient(red, blue)", "red ¦ '' ¦ url(a b) ¦ alpha(opacity=50) ¦ -moz-linear-gradient(red, blue) ¦ -o-linear-gradient(red, blue) ¦ cross-fade(url(a), url(b))")]
    [InlineData("background-image", "linear-gradient(red) ¦ linear-gradient(to top left, red 10%, 20%, blue 30% 40%) ¦ linear-gradient(45deg in oklch longer hue, red, blue) ¦ repeating-linear-gradient(0, red, blue)",
        "linear-gradient() ¦ linear-gradient(top, red, blue) ¦ linear-gradient(to top red, blue) ¦ linear-gradient(red, 10%) ¦ linear-gradient(10% red, blue) ¦ linear-gradient(, red, blue) ¦ linear-gradient(1px, red, blue)")]
    [InlineData("background-image", "radial-gradient(circle at top, red, blue) ¦ radial-gradient(1px 2%, red, blue) ¦ radial-gradient(at 1px 2px in lab, red, blue) ¦ radial-gradient(closest-side circle, red, blue)",
        "radial-gradient(circle 1px 2px, red, blue) ¦ radial-gradient(ellipse 1px, red, blue) ¦ radial-gradient(at top circle, red, blue) ¦ radial-gradient(1%, red, blue)")]
    [InlineData("background-image", "conic-gradient(from 1deg at top, red 1deg 50%, blue)", "conic-gradient(at top from 1deg, red, blue) ¦ conic-gradient(red 1px, blue)")]
    [InlineData("background-image", "-webkit-linear-gradient(top, red, blue) ¦ -webkit-radial-gradient(center, circle cover, red, blue) ¦ -webkit-gradient(linear, left top, right top, from(red), to(blue))",
        "-webkit-linear-gradient(to top, red, blue) ¦ -webkit-radial-gradient(circle at top, red, blue)")]
    [InlineData("background-image", "image-set(\"a\" 1x, url(b) 2x type(\"image/png\")) ¦ image(red) ¦ -webkit-cross-fade(url(a), none, 50%) ¦ light-dark(url(a), none)",
        "image-set(\"a\" -1x) ¦ image-set(none 1x) ¦ image-set(\"a\" 1x 2x) ¦ image(url(a)) ¦ light-dark(url(a), red)")]
    [InlineData("background-position", "left ¦ 1px 2% ¦ right 1px top ¦ center top 1px ¦ 1px 1px, top", "1 ¦ 1px 1px 1px ¦ top 1px left 1px 1px ¦ left right ¦ 1px, , 1px")]
    [InlineData("background-position-x", "left ¦ right 1px ¦ 5%, center", "top ¦ left left ¦ 1px left")]
    [InlineData("background-size", "cover ¦ auto ¦ 1px auto, contain", "none ¦ -1px ¦ cover 1px ¦ 1px 1px 1px")]
    [InlineData("background-repeat", "repeat-x ¦ no-repeat space ¦ round, repeat", "none ¦ repeat-x repeat-y ¦ repeat repeat repeat")]
    [InlineData("background-clip", "border-box ¦ text ¦ border-area text ¦ content-box, text", "border ¦ text border-box ¦ fill-box")]
    [InlineData("background", "none ¦ red ¦ url(a) ¦ url(a) no-repeat center / cover red ¦ 0 0 ¦ url(a), linear-gradient(red, blue) fixed content-box text blue ¦ left 1px top 2px/50% auto",
        "red blue ¦ red, blue ¦ url(a) url(b) ¦ / cover ¦ center red / cover ¦ 1px red 1px ¦ scroll fixed ¦ 1 1 ¦ url(a) 1px 2px 3px ¦ url(a),")]
    [InlineData("mask-position", "left ¦ 1px 2% ¦ right 1px top 2px, center", "1 ¦ right 1px top ¦ 1px left")]
    [InlineData("mask", "none ¦ url(a) center / 1px no-repeat ¦ url(a) alpha exclude, none ¦ fill-box no-clip url(a)", "url(a) url(b) ¦ red ¦ text")]
    [InlineData("-webkit-mask", "url(a) padding text", "url(a) no-clip")]
    [InlineData("-webkit-mask-composite", "source-over, xor", "add")]
    public void Images(string properties, string valid, string invalid) => Check(properties, valid, invalid);

    [Theory]
    [InlineData("font-size", "medium ¦ xxx-large ¦ smaller ¦ 0 ¦ 1.5rem ¦ 120% ¦ math", "huge ¦ 12 ¦ -1px ¦ 1px 1px ¦ auto")]
    [InlineData("line-height", "normal ¦ 1.5 ¦ 0 ¦ 20px ¦ 120%", "large ¦ -1 ¦ -1px ¦ auto ¦ 1 1")]
    [InlineData("letter-spacing, word-spacing", "normal ¦ 0 ¦ -1px ¦ 5%", ".4 ¦ wide ¦ none ¦ auto")]
    [InlineData("font-family", "serif ¦ Open Sans, 'A B', sans-serif ¦ a inherit ¦ ui-sans-serif ¦ -apple-system", "'a' b ¦ a, inherit ¦ 1a ¦ a,, b ¦ theme('a', b) ¦ a/b ¦ default")]
    [InlineData("font", "12px serif ¦ italic small-caps bold condensed 1em/1.5 'A', b ¦ normal normal 700 12px serif ¦ oblique 10deg 1px a ¦ caption",
        "12px ¦ serif ¦ 12 serif ¦ bold bold 12px serif ¦ 12px/-1 serif ¦ caption 12px ¦ 12px serif bold, ¦ 1001 12px serif ¦ all-small-caps 12px serif")]
    [InlineData("font-stretch", "normal ¦ ultra-expanded ¦ 50%", "wide ¦ -1% ¦ 1px")]
    [InlineData("font-feature-settings", "normal ¦ \"liga\" ¦ 'liga' off, \"smcp\" 1", "none ¦ \"lig\" ¦ liga ¦ \"liga\" 1.5 ¦ \"liga\" normal")]
    [InlineData("font-variation-settings", "normal ¦ 'wght' 1.5, 'wdth' 5", "'wght' ¦ 'wght' 1px")]
    [InlineData("font-variant", "normal ¦ none ¦ small-caps ¦ tabular-nums common-ligatures sub small-caps contextual ¦ stylistic(a)", "small-caps petite-caps ¦ normal small-caps ¦ caps ¦ styleset()")]
    [InlineData("font-variant-numeric", "normal ¦ ordinal lining-nums", "lining-nums oldstyle-nums ¦ small-caps")]
    [InlineData("font-size-adjust", "none ¦ .5 ¦ from-font ¦ cap-height 1", "auto ¦ ex-height ¦ 1px")]
    [InlineData("font-synthesis", "none ¦ style weight", "weight weight ¦ all")]
    [InlineData("text-indent", "0 ¦ -5px ¦ 5% hanging ¦ each-line 1px hanging", "deep ¦ 5 ¦ hanging ¦ 1px 1px")]
    [InlineData("text-shadow", "none ¦ 1px 1px ¦ red 1px 1px 2px, 0 0", "1px ¦ 1px 1px -1px ¦ 1px 1px 1px 1px ¦ inset 1px 1px")]
    [InlineData("text-decoration", "none ¦ underline ¦ red wavy underline 2px ¦ underline overline from-font", "under ¦ underline underline ¦ none underline ¦ 1px 1px")]
    [InlineData("text-decoration-line", "none ¦ line-through underline", "under ¦ none none ¦ red")]
    [InlineData("text-decoration-thickness", "auto ¦ from-font ¦ 1px ¦ 5%", "thin ¦ 1")]
    [InlineData("text-emphasis", "dot ¦ open circle red ¦ '*' red", "open filled ¦ '*' dot")]
    [InlineData("text-emphasis-position", "over ¦ left under", "left ¦ over under")]
    [InlineData("text-overflow", "clip ¦ ellipsis ¦ '…'", "none ¦ clip clip ¦ fade")]
    [InlineData("text-wrap", "wrap ¦ balance ¦ nowrap pretty", "none ¦ wrap nowrap")]
    [InlineData("white-space-collapse", "preserve ¦ break-spaces", "pre ¦ discard")]
    [InlineData("word-break", "break-all ¦ keep-all", "break ¦ anywhere")]
    [InlineData("overflow-wrap, word-wrap", "anywhere ¦ break-word", "all ¦ break-all")]
    [InlineData("line-break", "anywhere ¦ strict", "none")]
    [InlineData("hyphens", "none ¦ manual ¦ auto", "all")]
    [InlineData("tab-size", "4 ¦ 1.5 ¦ 1px", "wide ¦ -1 ¦ 1%")]
    [InlineData("vertical-align", "baseline ¦ -1px ¦ 5% ¦ text-top", "center ¦ 5 ¦ auto ¦ top 1px")]
    [InlineData("quotes", "none ¦ auto ¦ '«' '»' '‹' '›'", "'a' ¦ a b ¦ normal")]
    [InlineData("content", "normal ¦ none ¦ 'a' ¦ url(a) 'b' counter(c) open-quote ¦ counters(a, '.', disc) ¦ 'a' / 'b'", "a ¦ 'a' none ¦ counter() ¦ counters(a) ¦ 'a', 'b' ¦ 'a' / ¦ 1")]
    [InlineData("counter-reset, counter-increment, counter-set", "none ¦ a ¦ a 1 b -2 ¦ auto", "a none ¦ 1 ¦ a 1.5 ¦ a, b ¦ inherit a")]
    [InlineData("initial-letter", "normal ¦ 2 ¦ 1.5 3 ¦ 2 drop", "0 ¦ 2 3 drop ¦ none")]
    public void Text(string properties, string valid, string invalid) => Check(properties, valid, invalid);

    [Theory]
    [InlineData("flex-direction", "row ¦ column-reverse", "vertical ¦ row column")]
    [InlineData("flex-wrap", "nowrap ¦ wrap-reverse", "none ¦ wrap nowrap")]
    [InlineData("flex-flow", "row wrap ¦ wrap ¦ wrap-reverse column", "row row ¦ none")]
    [InlineData("flex", "none ¦ auto ¦ 1 ¦ 1 0 ¦ 1 1 0% ¦ 0 1 auto ¦ 1px 2 3 ¦ content", "foo ¦ 1 0 auto auto ¦ 1 2 3 ¦ -1 ¦ none 1 ¦ 1 1px 1")]
    [InlineData("flex-grow, flex-shrink", "0 ¦ 1.5", "auto ¦ -1 ¦ 1 0 auto ¦ 1px")]
    [InlineData("order", "-1 ¦ calc(2 * 3)", "1.5 ¦ auto ¦ first")]
    [InlineData("gap", "normal ¦ 0 ¦ 1px 2%", "auto ¦ 1 ¦ -1px ¦ 1px 1px 1px")]
    [InlineData("justify-content", "center ¦ space-between ¦ safe end ¦ left ¦ normal", "middle ¦ baseline ¦ end safe ¦ auto ¦ center center")]
    [InlineData("align-content", "center ¦ baseline ¦ first baseline ¦ stretch", "middle ¦ left ¦ auto")]
    [InlineData("align-items", "center ¦ last baseline ¦ unsafe self-end ¦ stretch", "middle ¦ auto ¦ left ¦ space-between ¦ baseline last")]
    [InlineData("align-self", "auto ¦ anchor-center ¦ flex-start", "middle ¦ top ¦ legacy")]
    [InlineData("justify-items", "legacy ¦ left legacy ¦ safe right", "auto ¦ legacy safe left")]
    [InlineData("place-items", "center ¦ center stretch ¦ first baseline safe left", "auto ¦ center center center")]
    [InlineData("grid-template-columns", "none ¦ 1px 1fr ¦ [a] auto [b c] ¦ repeat(2, [a] 1fr 5% [b]) ¦ minmax(1px, 1fr) fit-content(1px) ¦ repeat(auto-fill, minmax(1px, 1fr)) ¦ 1px repeat(auto-fit, 1px) 2px ¦ subgrid [a] repeat(2, [b])",
        "auto none ¦ 1 ¦ -1fr ¦ [span] 1px ¦ [a] ¦ minmax(1fr, 1px) ¦ repeat(auto-fit, 1fr) ¦ 1fr repeat(auto-fit, 1px) ¦ repeat(auto-fit, 1px) repeat(auto-fit, 1px) ¦ repeat(2, repeat(2, 1px)) ¦ repeat(0, 1px)")]
    [InlineData("grid-template-areas", "none ¦ 'a b' 'c d'", "a ¦ 'a', 'b'")]
    [InlineData("grid-template", "none ¦ 1px / 1fr ¦ 'a' 1px 'b' / auto ¦ [a] 'a' [b]", "1px ¦ 'a' / repeat(2, 1px) ¦ none / ")]
    [InlineData("grid", "1px / 1px ¦ auto-flow / 1fr ¦ 1px / dense auto-flow 1px ¦ 'a'", "auto-flow / auto-flow ¦ dense / 1px")]
    [InlineData("grid-auto-rows", "auto ¦ 1px 1fr min-content", "none ¦ 1px / 1px ¦ -webkit-min-content")]
    [InlineData("grid-auto-flow", "row ¦ dense column", "row column ¦ none")]
    [InlineData("grid-row-start, grid-column-end", "auto ¦ 1 ¦ -1 a ¦ span 2 ¦ span a 3 ¦ foo", "0 ¦ span ¦ span -1 ¦ 1.5 ¦ a b ¦ auto 1")]
    [InlineData("grid-row, grid-column", "1 / 3 ¦ span 2 / a ¦ auto", "1 / 2 / 3 ¦ 1 2 / ")]
    [InlineData("grid-area", "a ¦ 1 / 2 / 3 / 4", "1 / 2 / 3 / 4 / 5 ¦ a, b")]
    [InlineData("columns", "auto ¦ 2 ¦ 1px 2 ¦ auto auto ¦ 2 / 1px", "1 2 ¦ 1px 1px ¦ none")]
    [InlineData("column-count", "auto ¦ 1", "0 ¦ 1.5 ¦ none")]
    public void Layout(string properties, string valid, string invalid) => Check(properties, valid, invalid);

    [Theory]
    [InlineData("transform", "none ¦ rotate(1deg) ¦ translate(1px, 5%) scale(2) ¦ rotate(0) ¦ matrix(1, 0, 0, 1, 0, 0) ¦ perspective(none) ¦ scale(50%)translateX(0)",
        "turn ¦ rotate(1) ¦ rotate(1deg), scale(1) ¦ translate(1) ¦ translate(1px 1px) ¦ translateZ(5%) ¦ matrix(1, 0, 0, 1, 0) ¦ rotate() ¦ none rotate(1deg)")]
    [InlineData("transform-origin", "center ¦ 1px 2% 3px ¦ top left 1px", "1 ¦ 1px 1px 1% ¦ left right")]
    [InlineData("translate", "none ¦ 1px ¦ 1px 5% 1px", "1 ¦ 1px 1px 1% ¦ 1px, 1px")]
    [InlineData("rotate", "none ¦ 1deg ¦ x 1deg ¦ 1deg 1 0 0", "0 ¦ 1 ¦ x ¦ x y 1deg")]
    [InlineData("scale", "none ¦ 1 ¦ 50% 2 1", "1px ¦ 1 1 1 1")]
    [InlineData("filter, backdrop-filter", "none ¦ blur(1px) ¦ blur() brightness(50%) url(#a) ¦ drop-shadow(1px 1px 1px red) ¦ hue-rotate(0)",
        "gray ¦ alpha(opacity=50) ¦ progid:DXImageTransform.Microsoft.gradient(startColorstr='#80000000') ¦ blur(1) ¦ blur(-1px) ¦ drop-shadow(1px) ¦ blur(1px), blur(1px) ¦ \"alpha(opacity=50)\"")]
    [InlineData("clip-path", "none ¦ url(#a) ¦ circle(1px at top) border-box ¦ inset(1px 2% round 1px / 2px) ¦ polygon(evenodd, 0 0, 1px 1px) ¦ path('M0 0') ¦ margin-box",
        "auto ¦ circle(-1px) ¦ inset() ¦ polygon(0) ¦ circle(1px) circle(1px) ¦ rect(1px, 1px, 1px, 1px)")]
    [InlineData("transition", "none ¦ all 1s ¦ opacity 1s ease-in 2s, width .5s allow-discrete ¦ 1s cubic-bezier(0, 2, 1, -1) ¦ steps(2, jump-none)",
        "1 ¦ none, all 1s ¦ 1s 1s 1s ¦ 1s ease ease ease ¦ -1s 1s 1s ¦ cubic-bezier(2, 0, 1, 1) ¦ steps(0) ¦ steps(1, jump-none) ¦ a b 1s")]
    [InlineData("transition-property", "none ¦ all ¦ opacity, --a", "none, opacity ¦ opacity width ¦ 1")]
    [InlineData("transition-duration", "0s ¦ 1s, 200ms", "0 ¦ -1s ¦ auto")]
    [InlineData("transition-delay, animation-delay", "-1s ¦ 1s, 0s", "1 ¦ auto")]
    [InlineData("transition-timing-function, animation-timing-function", "ease ¦ linear(0, .5 10% 20%, 1), steps(3)", "swing ¦ linear() ¦ linear(1) ¦ spring(1 1 1 1)")]
    [InlineData("animation", "none ¦ a 1s infinite alternate both paused ¦ 1s a, 2s b 3 ¦ auto", "1s 1s 1s ¦ a b ¦ -1 ¦ 1 2")]
    [InlineData("animation-iteration-count", "infinite ¦ 1.5, 2", "-1 ¦ forever")]
    [InlineData("animation-name", "none ¦ a, 'b c' ¦ auto", "a b ¦ 1 ¦ inherit, a")]
    [InlineData("offset-path", "none ¦ ray(1deg closest-side contain) ¦ path('M0 0') ¦ border-box", "auto ¦ ray(closest-side) ¦ ray()")]
    [InlineData("will-change", "auto ¦ transform, opacity ¦ contents", "none ¦ all ¦ auto, a ¦ a b")]
    public void Effects(string properties, string valid, string invalid) => Check(properties, valid, invalid);

    [Theory]
    [InlineData("cursor", "pointer ¦ -webkit-grab ¦ url(a), auto ¦ url(a) 1 2, url(b), zoom-in", "hand ¦ -moz-grab ¦ url(a) ¦ url(a) auto ¦ url(a) 1, auto ¦ auto, url(a) ¦ pointer pointer")]
    [InlineData("user-select", "none ¦ text", "-moz-none ¦ off")]
    [InlineData("resize", "both ¦ block", "all")]
    [InlineData("appearance", "none ¦ textfield", "all ¦ button-bevel")]
    [InlineData("touch-action", "auto ¦ pan-x pan-down pinch-zoom", "pan-x pan-left ¦ auto pan-x")]
    [InlineData("scroll-snap-type", "none ¦ x mandatory ¦ both", "mandatory ¦ x y")]
    [InlineData("overscroll-behavior", "none ¦ auto contain", "scroll ¦ none none none")]
    [InlineData("color-scheme", "normal ¦ light dark ¦ only dark ¦ foo", "only ¦ normal dark ¦ light only dark")]
    [InlineData("container", "none ¦ a b ¦ a / size scroll-state", "a / ¦ / size ¦ a none ¦ and ¦ a / width")]
    [InlineData("list-style", "none ¦ square inside ¦ url(a) none ¦ 'a' outside ¦ symbols('*')", "square 5px ¦ none none none ¦ url(a) url(b) ¦ symbols(numeric 'a')")]
    [InlineData("list-style-type", "disc ¦ upper-roman ¦ none ¦ '- ' ¦ foo ¦ symbols('*')", "12 ¦ a b ¦ 'a' 'b' ¦ url(a)")]
    [InlineData("border-spacing", "0 ¦ 1px 2px", "1 ¦ 1% ¦ -1px ¦ 1px 1px 1px")]
    [InlineData("position-area", "none ¦ top left ¦ span-all ¦ block-start inline-end ¦ start end", "top bottom ¦ start left ¦ auto")]
    [InlineData("position-visibility", "always ¦ anchor-valid ¦ anchors-valid ¦ anchors-visible anchors-valid ¦ no-overflow", "anchors ¦ always anchors-valid ¦ anchor-valid anchors-valid")]
    [InlineData("position-try-fallbacks", "none ¦ flip-block, --a flip-inline ¦ top left", "flip ¦ --a top ¦ none, --a")]
    [InlineData("stroke-dasharray", "none ¦ 1 2px, 5%", "-1 ¦ auto ¦ 1,, 2")]
    [InlineData("stroke-width", "1 ¦ 1px ¦ 5%", "thin ¦ -1")]
    [InlineData("stroke-linejoin", "miter ¦ bevel", "arcs")]
    [InlineData("stroke", "none ¦ url(#a) red ¦ context-fill", "auto ¦ red url(#a) ¦ url(#a) context-fill")]
    [InlineData("shape-rendering", "auto ¦ crispEdges ¦ geometricPrecision", "crisp-edges")]
    [InlineData("text-anchor", "start ¦ middle", "center ¦ left ¦ start end")]
    [InlineData("-webkit-line-clamp", "none ¦ 3", "0 ¦ auto ¦ 1.5")]
    [InlineData("-webkit-box-orient", "vertical ¦ inline-axis", "column")]
    [InlineData("-webkit-text-stroke", "1px red ¦ thin", "1 ¦ 1px 1px")]
    public void Others(string properties, string valid, string invalid) => Check(properties, valid, invalid);

    /// <summary>A name with a prefix takes what the plain one does, also one that Chromium does not know.</summary>
    [Theory]
    [InlineData("-webkit-transform, -moz-transform, -ms-transform, -o-transform", "none ¦ rotate(1deg)", "rotate(1)")]
    [InlineData("-webkit-flex, -ms-flex", "1 1 auto", "1 1 auto auto")]
    [InlineData("-moz-user-select, -ms-user-select", "none", "-moz-none")]
    [InlineData("-ms-filter", "none", "\"alpha(opacity=50)\"")]
    [InlineData("-webkit-perspective", "none ¦ 5 ¦ 5px", "-1 ¦ auto")]
    public void Vendor_Prefixes(string properties, string valid, string invalid) => Check(properties, valid, invalid);

    /// <summary>
    /// Chromium answers otherwise about the last <c>display</c> of each, <c>text-align</c> and so on: the engine takes the
    /// words that layout can make something of.
    /// </summary>
    [Theory]
    [InlineData("display", "flex ¦ inline grid ¦ flow-root block ¦ -webkit-box ¦ run-in ¦ ruby-base", "box ¦ block block ¦ grid-lanes ¦ block contents ¦ -webkit-flex ¦ flow-root list-item")]
    [InlineData("font-style", "normal ¦ oblique", "slanted ¦ italic oblique ¦ oblique 10deg")]
    [InlineData("font-weight", "1 ¦ 1000 ¦ bolder ¦ calc(300 + 400)", "0 ¦ 1001 ¦ heavy ¦ 400 700 ¦ 450.5")]
    [InlineData("text-align", "center ¦ -webkit-center ¦ match-parent ¦ justify-all", "middle ¦ start end ¦ -webkit-auto")]
    [InlineData("text-transform", "none ¦ uppercase ¦ capitalize full-width full-size-kana", "upper ¦ uppercase lowercase ¦ none uppercase")]
    [InlineData("white-space", "nowrap ¦ pre-line ¦ preserve nowrap ¦ preserve-spaces", "none ¦ pre wrap ¦ normal wrap ¦ wrap nowrap")]
    public void What_The_Engine_Takes_On_Purpose(string properties, string valid, string invalid) => Check(properties, valid, invalid);

    [Theory]
    [InlineData("foo")]
    [InlineData("--color")]
    [InlineData("-webkit-foo")]
    [InlineData("-moz-osx-font-smoothing")]
    [InlineData("<color>")]
    [InlineData("")]
    public void A_Property_That_Is_Not_Known(string property) => Assert.Null(CssPropertyGrammar.Allows(property, "red"));

    /// <summary>
    /// What such a function stands for is not known here. Where a property takes only words, though, nobody would look for
    /// one, and a valid declaration before it is better.
    /// </summary>
    [Theory]
    [InlineData("width", "attr(data-w type(<length>), 1px)", true)]
    [InlineData("border-color", "if(style(--a): red; else: blue) --f(1)", true)]
    [InlineData("display", "if(style(--a): none; else: block)", false)]
    [InlineData("flex-direction", "--f()", false)]
    // With a # or an @ right in front of its name it is none.
    [InlineData("width", "@attr(data-w)", false)]
    [InlineData("border-color", "@if(else: red)", false)]
    [InlineData("border-color", "red @--f(1)", false)]
    [InlineData("border-color", "#var(--a)", false)]
    [InlineData("width", @"@\61ttr(data-w)", false)]
    [InlineData("width", "@ attr(data-w)", true)]
    [InlineData("width", "@a(attr(data-w))", true)]
    public void A_Function_That_Stands_For_Something_Else(string property, string value, bool expected) =>
        Assert.Equal(expected, CssPropertyGrammar.Allows(property, value));

    /// <summary>In quirks mode a few properties do without a unit or a <c>#</c>, and their shorthands do not.</summary>
    [Theory]
    [InlineData("margin-left, letter-spacing, text-indent, top, vertical-align", "5 ¦ -5", "a")]
    [InlineData("width, font-size, padding-top, border-top-width, max-height", "5", "-5")]
    [InlineData("margin, background-position, border-spacing, border-width", "5 5px", "a")]
    [InlineData("color, background-color, border-left-color", "fff ¦ 00ff00 ¦ 123", "ffff ¦ ggg")]
    [InlineData("border-color", "fff #000 123", "fff 1.5")]
    [InlineData("clip", "rect(5, 5px, 5, auto)", "rect(5)")]
    [InlineData("line-height", "5", "a")]
    [InlineData("inset, margin-inline-start, inline-size, gap, border, outline-offset, perspective", "5px", "5")]
    [InlineData("accent-color, border, background, text-decoration-color, border-block-color", "#fff", "fff")]
    public void Quirks_Mode(string properties, string valid, string invalid)
    {
        try
        {
            CssDocumentMode.QuirksMode = true;
            Check(properties, valid, invalid);
        }
        finally
        {
            CssDocumentMode.QuirksMode = false;
        }
    }

    /// <summary>What a page writes in any letter case is in lower case, as in Chromium, and what it can name itself stays.</summary>
    [Theory]
    [InlineData("display", "BLOCK", "block")]
    [InlineData("display", "Inline FLEX", "inline flex")]
    [InlineData("display", "/* A */ \\62lock", "/* A */ block")]
    [InlineData("margin", "10PX -1.5E1EM AUTO 5%", "10px -1.5e1em auto 5%")]
    [InlineData("border", "MEDIUM Dashed #FFF", "medium dashed #FFF")]
    [InlineData("-webkit-box-orient", "VERTICAL", "vertical")]
    [InlineData("pointer-events", "visiblePainted", "visiblepainted")]
    [InlineData("font", "ITALIC 12PX/NORMAL Arial, New Serif, SERIF, 'SERIF'", "italic 12px/normal Arial, New Serif, serif, 'SERIF'")]
    [InlineData("background", "URL(A.PNG) NO-REPEAT Center / COVER, Red", "URL(A.PNG) no-repeat center / cover, red")]
    // In a function, but not its name.
    [InlineData("color", "RGB(FROM Red R G B)", "RGB(from red r g b)")]
    [InlineData("background-image", "linear-gradient(TO Left, RED 5PX, light-dark(BLUE, #FFF))", "linear-gradient(to left, red 5px, light-dark(blue, #FFF))")]
    [InlineData("transform", "scaleY(5) translateX(1PX)", "scaleY(5) translateX(1px)")]
    [InlineData("clip-path", "path(EVENODD, 'M0 0L1 1')", "path(evenodd, 'M0 0L1 1')")]
    // Where there can be a name, a word is a keyword only if it is one there.
    [InlineData("animation", "LINEAR Linear 1S", "linear Linear 1s")]
    [InlineData("animation-name", "NONE, Linear", "none, Linear")]
    [InlineData("grid-area", "SPAN 2 / Auto / Foo", "span 2 / auto / Foo")]
    [InlineData("grid-template-columns", "[Start] 1FR REPEAT(2, [A] MINMAX(1PX, AUTO) [B])", "[Start] 1fr REPEAT(2, [A] MINMAX(1px, auto) [B])")]
    [InlineData("counter-reset", "Chapter 1 Verse", "Chapter 1 Verse")]
    [InlineData("container", "Card / INLINE-SIZE", "Card / inline-size")]
    [InlineData("container-name", "Card NORMAL", "Card NORMAL")]
    [InlineData("list-style", "Square INSIDE", "square inside")]
    [InlineData("list-style-type", "Own", "Own")]
    [InlineData("content", "'A' COUNTER(Chapter, UPPER-Roman) OPEN-QUOTE", "'A' COUNTER(Chapter, upper-roman) open-quote")]
    [InlineData("transition", "OPACITY 1S, --Own 2S, Foo", "opacity 1s, --Own 2s, Foo")]
    [InlineData("will-change", "CONTENTS, OPACITY", "contents, OPACITY")]
    [InlineData("color-scheme", "ONLY Dark Sepia", "only dark Sepia")]
    [InlineData("position-anchor", "--Own", "--Own")]
    // Nothing is known of these.
    [InlineData("--own", "BLOCK", "BLOCK")]
    [InlineData("foo", "BLOCK 1PX", "BLOCK 1PX")]
    [InlineData("width", "VAR(--Own, 1PX)", "VAR(--Own, 1PX)")]
    [InlineData("display", "INHERIT", "INHERIT")]
    // Nothing takes these.
    [InlineData("display", "BLOCK 1PX", "BLOCK 1PX")]
    public void The_Letter_Case_Of_A_Keyword(string property, string value, string expected) => Assert.Equal(expected, Lowered(property, value));

    private static string Lowered(string property, string value)
    {
        CssPropertyGrammar.Allows(property, value, out var lowered);
        return lowered;
    }

    /// <summary>Every word that a property takes alone, if it takes no names.</summary>
    [Fact]
    public void Every_Keyword_Is_One_In_Capitals()
    {
        var pairs = 0;
        foreach (var property in CssPropertyGrammar.Names.Where(static name => name[0] != '<' && CssPropertyGrammar.Allows(name, "made-up") == false))
        {
            foreach (var word in Word().Matches(CssPropertyGrammar.Definitions).Select(static match => match.Value).Distinct()
                .Where(word => CssPropertyGrammar.Allows(property, word) == true))
            {
                Assert.Equal((property, word), (property, Lowered(property, word.ToUpperInvariant())));
                pairs++;
            }
        }

        Assert.InRange(pairs, 2000, int.MaxValue);
    }

    /// <summary>A list that is too long to be checked can have names anywhere. Units are none.</summary>
    [Fact]
    public void A_Long_List_Keeps_Its_Words()
    {
        var tracks = string.Join(' ', Enumerable.Repeat("[Line] 1FR", 20));

        Assert.Equal(tracks.Replace("FR", "fr") + " AUTO", Lowered("grid-template-columns", tracks + " AUTO"));
    }

    /// <summary>Only the letters of ASCII have two cases: a KELVIN SIGN is no <c>k</c>, and an I with a dot no <c>i</c>.</summary>
    [Theory]
    [InlineData("bloc\u212A")]
    [InlineData("\u0130nline")]
    [InlineData("bloc\\212A")]
    public void Letters_Of_Other_Scripts(string value) => Assert.False(CssPropertyGrammar.Allows("display", value));

    /// <summary>
    /// Every name in a definition has one itself, and every type is used. A name that is there twice is a mistake already
    /// when the table is read.
    /// </summary>
    [Fact]
    public void The_Definitions_Are_Complete()
    {
        var used = Reference().Matches(CssPropertyGrammar.Definitions).Select(static match => match.Groups[1].Value.Trim('\'')).ToHashSet();
        var defined = CssPropertyGrammar.Names.Select(static name => name.Trim('<', '>')).ToHashSet();
        string[] builtIn =
        [
            "integer", "number", "zero", "unitless", "length", "percentage", "length-percentage", "angle", "time", "resolution",
            "flex", "string", "url", "hex-color", "hashless-color", "named-color", "custom-ident", "ident", "dashed-ident",
            "opentype-tag", "property", "any",
        ];

        Assert.All(CssPropertyGrammar.Names, static name => Assert.NotNull(CssPropertyGrammar.Find(name)));
        Assert.Empty(used.Except(defined).Except(builtIn));
        Assert.All(CssPropertyGrammar.Names.Where(static name => name[0] == '<'), name => Assert.Contains(name.Trim('<', '>'), used));
        Assert.Empty(builtIn.Except(used));
    }

    [GeneratedRegex("<('?[a-z0-9+-]+'?)")]
    private static partial Regex Reference();

    [GeneratedRegex("(?<![\\w<'-])-?[a-z][\\w-]*(?![\\w('-])")]
    private static partial Regex Word();
}
