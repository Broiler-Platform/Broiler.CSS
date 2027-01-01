using System.Text.RegularExpressions;

namespace Broiler.CSS.Tests;

/// <summary>
/// <see cref="CssPropertyGrammar.LowerKeywords"/>: a keyword and a unit are the same in any case, and a name that a page has
/// chosen is not (CSS Values 4 §4.1 and §4.2).
/// </summary>
/// <remarks>
/// The words of an expected value have the case that they have in Chromium 159 when a script reads the declaration. It has
/// the names of functions in lower case too, and calculations. These stay as they are written here.
/// </remarks>
public sealed partial class CssKeywordCaseTests
{
    [Theory]
    [InlineData("display", "BLOCK", "block")]
    [InlineData("display", "Inline FLOW-ROOT", "inline flow-root")]
    [InlineData("text-align", "-WEBKIT-Center", "-webkit-center")]
    [InlineData("justify-content", "SAFE Center", "safe center")]
    [InlineData("grid-auto-flow", "Row  DENSE", "row  dense")]
    [InlineData("border", "Thick DASHED Red", "thick dashed red")]
    [InlineData("margin", "0 AUTO", "0 auto")]
    [InlineData("color", "CurrentColor", "currentcolor")]
    [InlineData("color", "CanvasText", "canvastext")]
    [InlineData("shape-rendering", "crispEdges", "crispedges")]
    [InlineData("mask-composite", "ADD, Exclude", "add, exclude")]
    [InlineData("display", "/* A Box */ BLOCK", "/* A Box */ block")]
    // By another name of the property.
    [InlineData("-webkit-appearance", "NONE", "none")]
    [InlineData("DISPLAY", "NONE", "none")]
    // In a function, also where the table says nothing of the arguments.
    [InlineData("background-image", "linear-gradient(TO Right, Red, Blue)", "linear-gradient(to right, red, blue)")]
    [InlineData("background-image", "radial-gradient(CIRCLE Closest-Side AT Left, Red, #ABC)", "radial-gradient(circle closest-side at left, red, #ABC)")]
    [InlineData("color", "color-mix(IN Hsl LONGER Hue, light-dark(RED, Blue), Lime)", "color-mix(in hsl longer hue, light-dark(red, blue), lime)")]
    [InlineData("color", "rgb(FROM Red R G B / NONE)", "rgb(from red r g b / none)")]
    [InlineData("clip-path", "polygon(EVENODD, 0 0, 1px 1px, 2px 0) Border-Box", "polygon(evenodd, 0 0, 1px 1px, 2px 0) border-box")]
    [InlineData("clip-path", "shape(FROM 0 0, LINE TO 10px 10px)", "shape(from 0 0, line to 10px 10px)")]
    [InlineData("background-image", "-webkit-gradient(LINEAR, Left TOP, right bottom, from(RED), to(Blue))",
        "-webkit-gradient(linear, left top, right bottom, from(red), to(blue))")]
    [InlineData("animation-timing-function", "steps(2, JUMP-END), Ease", "steps(2, jump-end), ease")]
    [InlineData("width", "calc-size(AUTO, Size)", "calc-size(auto, size)")]
    [InlineData("grid-template-columns", "repeat(AUTO-FILL, minmax(MIN-CONTENT, 9px))", "repeat(auto-fill, minmax(min-content, 9px))")]
    // An escape stands for a letter. A space that ends one stays, as it can be all that is between two parts.
    [InlineData("display", @"\42 lock", "block")]
    [InlineData("float", @"\4c EFT", "left")]
    [InlineData("border-top", @"Soli\64 #F00", "solid #F00")]
    [InlineData("display", @"inlin\65  flow-root", "inline  flow-root")]
    public void A_Keyword_Is_In_Lower_Case(string property, string value, string expected) =>
        Assert.Equal(expected, CssPropertyGrammar.LowerKeywords(property, value));

    [Theory]
    // Animations and transitions
    [InlineData("animation-name", "Slide, NONE, \"Fade In\"", "Slide, none, \"Fade In\"")]
    [InlineData("animation", "1S Slide EASE-IN Both", "1s Slide ease-in both")]
    [InlineData("transition", "ALL 1s LINEAR, Foo 1s, --Foo 2s", "all 1s linear, Foo 1s, --Foo 2s")]
    [InlineData("transition-property", "ALL, Foo, --Foo", "all, Foo, --Foo")]
    [InlineData("will-change", "Scroll-Position, CONTENTS, Foo", "scroll-position, contents, Foo")]
    [InlineData("animation-timeline", "--Foo, scroll(ROOT Block)", "--Foo, scroll(root block)")]
    // Grid lines and areas
    [InlineData("grid-row-start", "SPAN Foo", "span Foo")]
    [InlineData("grid-area", "AUTO / Foo / SPAN 2 / Bar", "auto / Foo / span 2 / Bar")]
    [InlineData("grid-template-columns", "[Foo Bar] minmax(AUTO, 1FR) [Baz] MAX-CONTENT", "[Foo Bar] minmax(auto, 1fr) [Baz] max-content")]
    [InlineData("grid-template-columns", "SUBGRID [Foo] repeat(2, [Bar])", "subgrid [Foo] repeat(2, [Bar])")]
    [InlineData("grid-template", "[Foo] \"Head Head\" MIN-CONTENT / AUTO", "[Foo] \"Head Head\" min-content / auto")]
    // Counters. The styles that CSS names are keywords, and that of an @counter-style is not.
    [InlineData("counter-reset", "Foo 1 Bar", "Foo 1 Bar")]
    [InlineData("counter-increment", "NONE", "none")]
    [InlineData("content", "counter(Foo, UPPER-ROMAN) counters(Foo, \"A.\", Bar) Open-Quote", "counter(Foo, upper-roman) counters(Foo, \"A.\", Bar) open-quote")]
    [InlineData("content", "counter(Disc, DISC) counter(None, NONE)", "counter(Disc, disc) counter(None, none)")]
    [InlineData("list-style-type", "Lower-Greek", "lower-greek")]
    [InlineData("list-style-type", "Foo", "Foo")]
    [InlineData("list-style-type", "symbols(CYCLIC \"A\" \"B\")", "symbols(cyclic \"A\" \"B\")")]
    // Fonts. The generic families are keywords.
    [InlineData("font-family", "Segoe UI, \"Serif\", Arial, Sans-Serif", "Segoe UI, \"Serif\", Arial, sans-serif")]
    [InlineData("font-family", "Pro Serif, MONOSPACE", "Pro Serif, monospace")]
    [InlineData("font", "ITALIC Bold 12PX/NORMAL Arial, SERIF", "italic bold 12px/normal Arial, serif")]
    [InlineData("font-variant-alternates", "HISTORICAL-FORMS stylistic(Foo)", "historical-forms stylistic(Foo)")]
    [InlineData("font-feature-settings", "\"Liga\" ON", "\"Liga\" on")]
    // Containers, anchors, pages and color schemes
    [InlineData("container", "Foo / INLINE-SIZE", "Foo / inline-size")]
    [InlineData("container-name", "Inline-Size", "Inline-Size")]
    [InlineData("position-try-fallbacks", "--Foo FLIP-BLOCK, TOP Left", "--Foo flip-block, top left")]
    [InlineData("left", "anchor(--Foo RIGHT)", "anchor(--Foo right)")]
    [InlineData("page", "Foo", "Foo")]
    [InlineData("color-scheme", "Only DARK Foo", "only dark Foo")]
    // Strings and addresses
    [InlineData("quotes", "\"NONE\" 'Auto'", "\"NONE\" 'Auto'")]
    [InlineData("background", "url(No-Repeat.PNG) No-Repeat CENTER / Cover Red", "url(No-Repeat.PNG) no-repeat center / cover red")]
    [InlineData("cursor", "url(\"A B.cur\") 1 2, POINTER", "url(\"A B.cur\") 1 2, pointer")]
    [InlineData("clip-path", "path(EvenOdd, \"M0 0L10 10\")", "path(evenodd, \"M0 0L10 10\")")]
    // Calculations, colors in digits and the names of functions
    [InlineData("transform", "translateX(1PX) Rotate(1DEG)", "translateX(1px) Rotate(1deg)")]
    [InlineData("width", "Calc(1E1PX + 1EM)", "Calc(1E1PX + 1EM)")]
    [InlineData("color", "#ABCDEF", "#ABCDEF")]
    public void All_Else_Stays_As_It_Is_Written(string property, string value, string expected) =>
        Assert.Equal(expected, CssPropertyGrammar.LowerKeywords(property, value));

    /// <summary>A unit comes right behind a number, so it is none of the names that a page chooses.</summary>
    [Theory]
    [InlineData("width", "100PX", "100px")]
    [InlineData("width", "60Q", "60q")]
    [InlineData("width", "1E2PX", "1e2px")]
    [InlineData("margin", "1EM 2Rem 3VW 4%", "1em 2rem 3vw 4%")]
    [InlineData("transform-origin", "LEFT 10PX", "left 10px")]
    [InlineData("filter", "drop-shadow(1PX 2PX RED)", "drop-shadow(1px 2px red)")]
    [InlineData("background-image", "linear-gradient(45DEG, RED 1PX, #ABC 50%)", "linear-gradient(45deg, red 1px, #ABC 50%)")]
    // With an escape
    [InlineData("width", @"100p\78", "100px")]
    [InlineData("width", @"100\50 x", "100px")]
    [InlineData("margin", @"1p\58  2PX", "1px  2px")]
    // A name or a string can look like one.
    [InlineData("animation", "1S S", "1s S")]
    [InlineData("grid-template-columns", "[PX] 1FR [Em]", "[PX] 1fr [Em]")]
    [InlineData("counter-reset", "PX 1", "PX 1")]
    [InlineData("content", "\"10PX\"", "\"10PX\"")]
    public void A_Unit_Is_In_Lower_Case(string property, string value, string expected) =>
        Assert.Equal(expected, CssPropertyGrammar.LowerKeywords(property, value));

    /// <summary>
    /// A word that can be a keyword and a name is the keyword as long as nothing before it is, and the name otherwise
    /// (CSS Values 4 §4.2).
    /// </summary>
    [Theory]
    [InlineData("animation", "EASE Ease", "ease Ease")]
    [InlineData("animation", "ease EASE", "ease EASE")]
    [InlineData("animation", "1s INFINITE Infinite, Paused Reverse REVERSE", "1s infinite Infinite, paused reverse REVERSE")]
    [InlineData("animation", "1s NONE NONE", "1s none none")]
    [InlineData("list-style", "INSIDE Outside", "inside Outside")]
    [InlineData("list-style", "Square INSIDE", "square inside")]
    [InlineData("font", "SMALL Small", "small Small")]
    [InlineData("font", "12px Small Fonts", "12px Small Fonts")]
    [InlineData("container", "Size / SIZE", "Size / size")]
    [InlineData("grid-template-columns", "[None] AUTO [Dense]", "[None] auto [Dense]")]
    [InlineData("transition", "EASE 1s", "ease 1s")]
    public void The_First_Word_That_Can_Be_A_Keyword_Is_One(string property, string value, string expected) =>
        Assert.Equal(expected, CssPropertyGrammar.LowerKeywords(property, value));

    /// <summary>What a value like this comes to shows only later, or not at all.</summary>
    [Theory]
    [InlineData("display", "var(--Foo, BLOCK)")]
    [InlineData("border", "1px SOLID attr(Data-Color)")]
    [InlineData("--display", "BLOCK")]
    [InlineData("-x-unknown", "BLOCK")]
    [InlineData("<color>", "RED")]
    [InlineData("display", "INHERIT")]
    [InlineData("display", "")]
    public void A_Value_That_Is_Not_Known_Stays_As_A_Whole(string property, string value) =>
        Assert.Equal(value, CssPropertyGrammar.LowerKeywords(property, value));

    /// <summary>Of the letters that are not in ASCII, .NET has one in lower case as one that is: the Kelvin sign, as a <c>k</c>.</summary>
    [Theory]
    [InlineData("display", "bloc\u212a")]
    [InlineData("display", @"bloc\212a")]
    [InlineData("color", "blac\u212a")]
    [InlineData("overflow-wrap", "brea\u212a-word")]
    public void A_Letter_That_Only_Looks_The_Same_Is_Another(string property, string value)
    {
        Assert.False(CssPropertyGrammar.Allows(property, value));
        Assert.Equal(value, CssPropertyGrammar.LowerKeywords(property, value));
    }

    /// <summary>Every property, with each word that it takes.</summary>
    [Fact]
    public void No_Property_Is_Left_Out()
    {
        var words = Word().Matches(CssPropertyGrammar.Definitions).Select(static match => match.Value).Distinct().ToArray();
        var pairs = 0;
        foreach (var property in CssPropertyGrammar.Names.Where(static name => name[0] != '<' && CssPropertyGrammar.Allows(name, "foo") == false))
        {
            foreach (var word in words.Where(word => CssPropertyGrammar.Allows(property, word) == true))
            {
                Assert.Equal((property, word), (property, CssPropertyGrammar.LowerKeywords(property, word.ToUpperInvariant())));
                pairs++;
            }
        }

        Assert.True(pairs > 1500, $"There were only {pairs}.");
    }

    /// <summary>A list can be as long as it likes, and then nothing says which of its words are names. Few look like a keyword.</summary>
    [Fact]
    public void A_Long_Value_Has_Its_Keywords_In_Lower_Case_Too()
    {
        var value = string.Join(", ", Enumerable.Repeat("Foo 1s EASE", 30));

        Assert.Equal(value.Replace("EASE", "ease"), CssPropertyGrammar.LowerKeywords("transition", value));
    }

    /// <summary>Each function is read once, however many are around it.</summary>
    [Fact]
    public void Nested_Functions_Take_No_Longer_Than_Others()
    {
        Assert.Equal(Nest("in srgb", "red"), CssPropertyGrammar.LowerKeywords("color", Nest("IN SRGB", "RED")));

        static string Nest(string space, string color) =>
            Enumerable.Range(0, 90).Aggregate(color, (inner, _) => $"color-mix({space}, {inner} 10%, {color})");
    }

    [GeneratedRegex("-?[a-z][a-z0-9-]*")]
    private static partial Regex Word();
}
