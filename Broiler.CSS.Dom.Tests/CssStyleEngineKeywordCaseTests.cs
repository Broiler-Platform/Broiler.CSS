using Broiler.Dom;

namespace Broiler.CSS.Dom.Tests;

/// <summary>
/// A keyword is the same in any case (CSS Values 4 §4.1), and so is a unit. A style has them in lower case, in which the
/// renderer, HtmlBridge and the scripts of a page know them, and leaves the names that a page has chosen as they are written.
/// <para>
/// REGRESSION GUARD: a style had the keywords as they are written too, and layout compares most of them with those in lower
/// case. A <c>div</c> with <c>display: BLOCK</c> was not drawn, and <c>float: LEFT</c> did nothing. Nor did
/// <c>width: 100PX</c> on a table, and <c>transform-origin: 10PX 5PX</c>.
/// </para>
/// </summary>
/// <remarks>
/// The expected values are the ones that Chromium 159 has. Which words of a value are keywords is a question of its own, for
/// <see cref="CssPropertyGrammar"/>.
/// </remarks>
public sealed class CssStyleEngineKeywordCaseTests
{
    /// <summary>An engine with <paramref name="css"/>, and a <c>b</c> with the inline <paramref name="style"/> in a <c>div</c>.</summary>
    private static (CssStyleEngine Engine, DomElement Element) Build(string css, string? style = null)
    {
        var document = new DomDocument();
        var parent = document.CreateElement("div");
        document.AppendChild(parent);
        var element = document.CreateElement("b");
        if (style is not null)
            element.SetAttribute("style", style);
        parent.AppendChild(element);

        var engine = new CssStyleEngine();
        engine.AddStyleSheet(new CssParser().ParseStyleSheet(css));
        return (engine, element);
    }

    /// <summary>Checks what the renderer, a script and HtmlBridge have for the <paramref name="property"/>.</summary>
    private static void AssertValue(string expected, string property, CssStyleEngine engine, DomElement element)
    {
        Assert.Equal(expected, engine.GetCascadedStyle(element, includeInlineStyle: true).GetValueOrDefault(property));
        Assert.Equal(expected, engine.GetComputedStyle(element).GetPropertyValue(property));
        Assert.Equal(expected, engine.GetSparseComputedStyle(element).GetValueOrDefault(property));
    }

    /// <summary>What layout goes by, from a sheet and from a <c>style</c> attribute.</summary>
    [Theory]
    [InlineData("display", "BLOCK", "block")]
    [InlineData("display", "Flex", "flex")]
    [InlineData("display", "Inline-Block", "inline-block")]
    [InlineData("display", "NONE", "none")]
    [InlineData("float", "LEFT", "left")]
    [InlineData("position", "ABSOLUTE", "absolute")]
    [InlineData("text-align", "CENTER", "center")]
    [InlineData("visibility", "HIDDEN", "hidden")]
    [InlineData("white-space", "NOWRAP", "nowrap")]
    [InlineData("vertical-align", "Middle", "middle")]
    [InlineData("width", "MIN-CONTENT", "min-content")]
    [InlineData("margin-left", "Auto", "auto")]
    [InlineData("border-collapse", "COLLAPSE", "collapse")]
    [InlineData("word-break", "Break-All", "break-all")]
    [InlineData("text-anchor", "MIDDLE", "middle")]
    [InlineData("background-image", "linear-gradient(TO Right, Red, #00F)", "linear-gradient(to right, red, #00F)")]
    // Units
    [InlineData("width", "100PX", "100px")]
    [InlineData("transform-origin", "10PX 5PX", "10px 5px")]
    [InlineData("transform", "translateX(2EM)", "translateX(2em)")]
    public void A_Keyword_Is_In_Lower_Case(string property, string value, string expected)
    {
        var (engine, element) = Build($"b {{ {property}: {value} }}");
        AssertValue(expected, property, engine, element);
        Assert.Equal(expected, engine.GetCascadedDeclaredValues(element)[property]);

        (engine, element) = Build("", style: $"{property}: {value}");
        AssertValue(expected, property, engine, element);

        // Only when the variable is substituted is there a word to look at. It stays as it is itself.
        (engine, element) = Build($"b {{ --x: {value}; {property}: var(--x) }}");
        AssertValue(expected, property, engine, element);
        Assert.Equal(value, engine.GetComputedStyle(element).GetPropertyValue("--x"));

        (engine, element) = Build($"b {{ {property}: var(--none, {value}) }}");
        AssertValue(expected, property, engine, element);
    }

    [Theory]
    [InlineData("list-style: NONE", "list-style-type: none; list-style-image: none")]
    [InlineData("border: Thick DASHED Red", "border-top-width: thick; border-left-style: dashed; border-right-color: red")]
    [InlineData("border-inline-start: 1px Dotted BLUE", "border-left-style: dotted; border-left-color: blue")]
    [InlineData("flex-flow: COLUMN Wrap", "flex-flow: column wrap")]
    [InlineData("margin: 0 AUTO", "margin-left: auto; margin-right: auto")]
    [InlineData("margin: 10PX AUTO", "margin-top: 10px; margin-left: auto")]
    [InlineData("overflow: HIDDEN Scroll", "overflow-x: hidden; overflow-y: scroll")]
    [InlineData("place-items: Safe CENTER Stretch", "align-items: safe center; justify-items: stretch")]
    [InlineData("font: Italic BOLD 12px/Normal Arial, SERIF", "font-style: italic; font-weight: 700; line-height: normal; font-family: Arial, serif")]
    [InlineData("background: url(A.PNG) No-Repeat Red", "background-image: url(A.PNG); background-repeat: no-repeat; background-color: red")]
    [InlineData("container: Main / Inline-Size", "container-name: Main; container-type: inline-size")]
    public void So_It_Is_In_The_Parts_Of_A_Shorthand(string shorthand, string expected)
    {
        var (name, value) = (shorthand[..shorthand.IndexOf(':')], shorthand[(shorthand.IndexOf(':') + 2)..]);
        foreach (var declarations in new[] { shorthand, $"--x: {value}; {name}: var(--x)" })
        {
            var (engine, element) = Build($"b {{ {declarations} }}");
            var style = engine.GetComputedStyle(element);

            Assert.All(expected.Split("; "), part =>
                Assert.Equal(part, $"{part[..part.IndexOf(':')]}: {style.GetPropertyValue(part[..part.IndexOf(':')])}"));
        }
    }

    /// <summary>Two names are the same only if they are written alike.</summary>
    [Theory]
    [InlineData("animation-name", "Slide")]
    [InlineData("grid-row-start", "Main")]
    [InlineData("grid-template-areas", "\"Head Main\"")]
    [InlineData("counter-reset", "Item 1")]
    [InlineData("counter-increment", "Item")]
    [InlineData("list-style-type", "My-Style")]
    [InlineData("container-name", "Main")]
    [InlineData("anchor-name", "--Main")]
    [InlineData("page", "Cover")]
    [InlineData("font-family", "Arial, \"Segoe UI\"")]
    [InlineData("content", "\"NONE\"")]
    [InlineData("background-image", "url(Block.PNG)")]
    [InlineData("transform", "translateX(1px)")]
    [InlineData("color", "#ABCDEF")]
    [InlineData("--Main", "BLOCK")]
    // Nobody knows what is a keyword in this one.
    [InlineData("-x-unknown", "BLOCK")]
    public void All_Else_Stays_As_It_Is_Written(string property, string value)
    {
        var (engine, element) = Build($"b {{ {property}: {value} }}");
        AssertValue(value, property, engine, element);
        Assert.Equal(value, engine.GetCascadedDeclaredValues(element)[property]);

        (engine, element) = Build($"b {{ --x: {value}; {property}: var(--x) }}");
        AssertValue(value, property, engine, element);
    }

    /// <summary>Every property takes these.</summary>
    [Theory]
    [InlineData("INHERIT", "flex", "Slide")]
    [InlineData("Initial", "inline", "none")]
    [InlineData("Unset", "inline", "none")]
    [InlineData("REVERT", "inline", "none")]
    [InlineData("Revert-Layer", "inline", "none")]
    public void A_Css_Wide_Keyword(string keyword, string display, string animation)
    {
        var (engine, element) = Build($"div {{ display: FLEX; animation-name: Slide }} b {{ display: {keyword}; animation-name: {keyword} }}");

        Assert.Equal(display, engine.GetComputedStyle(element).GetPropertyValue("display"));
        Assert.Equal(animation, engine.GetComputedStyle(element).GetPropertyValue("animation-name"));
    }

    [Fact]
    public void A_Pseudo_Element_Has_It_Too()
    {
        var (engine, element) = Build("b::before { content: Open-Quote \"A\" counter(Item, UPPER-ROMAN); display: BLOCK; float: Right }");
        var box = engine.GetCascadedStyle(element, "::before");

        Assert.Equal("open-quote \"A\" counter(Item, upper-roman)", box["content"]);
        Assert.Equal("block", box["display"]);
        Assert.Equal("right", box["float"]);
    }

    /// <summary>A Kelvin sign is no <c>k</c>, so this is not valid, and the declaration before it counts.</summary>
    [Fact]
    public void A_Letter_That_Only_Looks_The_Same_Is_Another()
    {
        var (engine, element) = Build("b { display: flex; display: bloc\u212a }");

        AssertValue("flex", "display", engine, element);
    }
}
