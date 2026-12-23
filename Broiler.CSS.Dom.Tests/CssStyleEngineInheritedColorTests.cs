using Broiler.Dom;

namespace Broiler.CSS.Dom.Tests;

/// <summary>
/// A color that is made from the inherited one. In the <c>color</c> of a text <c>currentcolor</c> stands for that, also
/// inside of a <c>color-mix()</c> or a relative color (CSS Color 4).
/// <para>
/// REGRESSION GUARD: a style had the keyword in there, and who reads the style took black for it. A text at half of its
/// strength was a faded black, which nobody can read on a dark page.
/// </para>
/// </summary>
/// <remarks>The expected values are the ones of Chromium, but for the root of a dark page.</remarks>
public sealed class CssStyleEngineInheritedColorTests
{
    private const string Half = "color-mix(in srgb, currentcolor 50%, white)";
    private const string Red = "rgb(200, 0, 0)";

    [Theory]
    [InlineData("color-mix(in srgb, currentcolor 50%, white)", "228, 128, 128")]
    [InlineData("COLOR-MIX(IN SRGB, CURRENTCOLOR 50%, WHITE)", "228, 128, 128")]
    [InlineData("color-mix(in oklab, currentcolor 50%, transparent)", "200, 0, 0, 128")]
    [InlineData("rgb(from currentcolor r g b / 0.5)", "200, 0, 0, 128")]
    [InlineData("hsl(from currentcolor calc(h + 120) s l)", "0, 200, 0")]
    [InlineData("oklch(from currentcolor calc(l + 0.2) calc(c / 2) h)", "225, 139, 126")]
    [InlineData("color-mix(in srgb, currentcolor, color-mix(in srgb, currentcolor, blue))", "150, 0, 64")]
    [InlineData("light-dark(color-mix(in srgb, currentcolor 50%, white), lime)", "228, 128, 128")]
    // A custom property has the keyword, for the element that uses it.
    [InlineData("var(--half)", "228, 128, 128")]
    [InlineData("var(--none, color-mix(in srgb, currentcolor 50%, white))", "228, 128, 128")]
    public void A_Color_Is_Made_From_The_Inherited_One(string color, string expected) =>
        Assert.Equal(expected, TextColor(
            $"main {{ color: teal; --half: {Half}; }} section {{ color: {Red}; }} div {{ color: {color}; }}"));

    [Theory]
    [InlineData("main { color: teal; }", "128, 192, 192")]
    [InlineData("main { color: teal; } section { all: unset; }", "128, 192, 192")]
    [InlineData("main { color: teal; } section { color: initial; }", "128, 128, 128")]
    [InlineData("", "128, 128, 128")]
    [InlineData("section { color: rgba(200, 0, 0, 0.6); }", "234, 159, 159, 204")]
    [InlineData("section { color: hsl(120deg 100% 20%); }", "128, 179, 128")]
    [InlineData("section { color: graytext; }", "192, 192, 192")]
    // Outside of sRGB, where it stays until all is calculated.
    [InlineData("section { color: color(display-p3 0 1 0); }", "62, 255, 88")]
    // The scheme of the parent counts, whose color it is.
    [InlineData("main { color-scheme: dark; }", "255, 255, 255")]
    [InlineData("main { color-scheme: dark; } section { color: linktext; }", "207, 207, 255")]
    [InlineData("div { color-scheme: dark; }", "128, 128, 128")]
    public void The_Inherited_Color_Can_Have_Any_Form(string css, string expected) =>
        Assert.Equal(expected, TextColor($"{css} div {{ color: {Half}; }}"));

    [Theory]
    [InlineData("")]
    [InlineData("color: inherit;")]
    [InlineData("color: currentcolor;")]
    [InlineData("all: unset;")]
    public void Who_Inherits_The_Color_Does_Not_Mix_It_Again(string declarations) =>
        Assert.Equal("228, 128, 128", TextColor(
            $"main {{ color: {Red}; }} section {{ color: {Half}; }} div {{ {declarations} }}"));

    [Fact]
    public void A_Mix_Of_A_Mix_Is_Mixed_Twice()
    {
        Assert.Equal("241, 191, 191", TextColor($"main {{ color: {Red}; }} section, div {{ color: {Half}; }}"));

        // A pseudo-element inherits from its element.
        Assert.Equal("241, 191, 191", TextColor($"section {{ color: {Red}; }} div, div::before {{ color: {Half}; }}", "::before"));
        Assert.Equal("228, 128, 128", TextColor($"div {{ color: {Red}; }} div::before {{ color: {Half}; }}", "::before"));
        Assert.Equal("228, 128, 128", TextColor($"section {{ color: {Red}; }} div {{ color: {Half}; }}", "::before"));
    }

    // Each has the color of the one above in it, some of them twice or more.
    [Theory]
    [InlineData("color-mix(in srgb, currentcolor 90%, white)", 248, 224, 224, 255)]
    [InlineData("color-mix(in oklab, currentcolor 95%, transparent)", 200, 0, 0, 91)]
    [InlineData("color-mix(in srgb, color-mix(in srgb, currentcolor, blue), color-mix(in srgb, currentcolor, lime) 20%)", 0, 51, 204, 255)]
    [InlineData("color-mix(in srgb, currentcolor, color-mix(in srgb, currentcolor, color-mix(in srgb, currentcolor, teal)))", 14, 119, 119, 255)]
    public void Many_In_Each_Other_Do_Not_Get_Longer_And_Longer(string color, int red, int green, int blue, int alpha)
    {
        var (engine, element) = Build($"section {{ color: {Red}; }} section div {{ color: {color}; }}", depth: 20);

        foreach (var text in new[]
                 {
                     engine.GetComputedStyle(element).GetPropertyValue("color"),
                     engine.GetCascadedStyle(element, includeInlineStyle: true)["color"],
                 })
        {
            Assert.InRange(text.Length, 1, 500);
            Assert.True(CssValueParser.TryParseColor(CssColor4.NormalizeColorFunctions(text), out var actual), text);
            Assert.InRange(actual.Red, red - 1, red + 1);
            Assert.InRange(actual.Green, green - 1, green + 1);
            Assert.InRange(actual.Blue, blue - 1, blue + 1);
            Assert.InRange(actual.Alpha, alpha - 1, alpha + 1);
        }
    }

    // Parts of 0% make no color. It has the inherited one twice, and would be twice as long in each element.
    [Fact]
    public void What_Cannot_Be_Calculated_Does_Not_Get_Longer_And_Longer()
    {
        var (engine, element) = Build(
            $"section {{ color: {Red}; }} section div {{ color: color-mix(in srgb, currentcolor 0%, currentcolor 0%); }}", depth: 20);

        Assert.InRange(engine.GetComputedStyle(element).GetPropertyValue("color").Length, 1, 500);
    }

    // The kernel reads up to 16 functions in each other. The inherited color adds none that would be too many.
    [Theory]
    [InlineData("rgb(from ", " r g b)")]
    [InlineData("color-mix(in srgb,", ",red)")]
    public void A_Value_Is_As_Deep_As_It_Can_Be_By_Itself(string start, string end)
    {
        for (var functions = 1; functions <= 16; functions++)
        {
            var color = string.Concat(Enumerable.Repeat(start, functions)) + "currentcolor" +
                string.Concat(Enumerable.Repeat(end, functions));
            Assert.Equal("255, 0, 0", TextColor($"section {{ color: red; }} section div {{ color: {color}; }}", depth: 4));
        }
    }

    // The initial color is canvastext (CSS Color 4), which is white on a dark page. The keyword by itself is that as well.
    // Chromium starts from black there.
    [Theory]
    [InlineData("", "128, 0, 0")]
    [InlineData("color-scheme: dark;", "255, 128, 128")]
    public void The_Root_Starts_From_The_Initial_Color(string declarations, string expected) =>
        Assert.Equal(expected, TextColor($"main {{ color: color-mix(in srgb, currentcolor 50%, red); {declarations} }}"));

    // The renderer has a border without a color drawn in that of the text (ResolveCurrentColorForRenderer).
    [Fact]
    public void What_Has_The_Color_Of_The_Text_Has_It_Mixed()
    {
        foreach (var css in new[]
                 {
                     $"section {{ color: {Red}; }} div {{ color: {Half}; border: 1px solid; background-color: currentcolor; }}",
                     $"main {{ color: {Red}; }} section {{ color: {Half}; }} div {{ border: 1px solid; background-color: currentcolor; }}",
                 })
        {
            var (engine, div) = Build(css);
            foreach (var property in new[] { "border-top-color", "background-color" })
            {
                Assert.Equal("228, 128, 128", Read(engine.GetComputedStyle(div).GetPropertyValue(property)));
                Assert.Equal("228, 128, 128", Read(engine.GetCascadedStyle(div)[property]));
            }
        }
    }

    [Fact]
    public void It_Follows_A_Color_That_Changes()
    {
        var hover = new Hover();
        var (engine, div) = Build(
            $"main {{ color: {Red}; }} .teal, section:hover {{ color: teal; }} div {{ color: {Half}; }}", hover);
        var section = (DomElement)div.ParentNode!;
        var main = (DomElement)section.ParentNode!;
        Assert.Equal("228, 128, 128", TextColor(engine, div));

        // A host can say how far a change reaches.
        foreach (var (hovered, expected) in new[] { (section, "128, 192, 192"), (null, "228, 128, 128") })
        {
            hover.Element = hovered;
            engine.InvalidateComputedStyleCaches(new HashSet<DomElement> { section, div });
            Assert.Equal(expected, TextColor(engine, div));
        }

        main.SetAttribute("class", "teal");
        Assert.Equal("128, 192, 192", TextColor(engine, div));

        section.SetAttribute("style", $"color: {Red}");
        Assert.Equal("228, 128, 128", TextColor(engine, div));

        section.SetAttribute("style", $"color: {Half}");
        Assert.Equal("191, 223, 223", TextColor(engine, div));

        engine.AddStyleSheet(new CssParser().ParseStyleSheet("main { color: black !important; }"));
        Assert.Equal("191, 191, 191", TextColor(engine, div));
    }

    // A script cannot find out that a link has been visited.
    [Fact]
    public void In_A_Visited_Link_The_Renderer_Has_The_Visited_Color()
    {
        var visited = new Visited();
        var (engine, div) = Build(
            $":link {{ color: rgb(0, 0, 200); }} :visited {{ color: {Red}; }} div {{ color: {Half}; }}", visited, link: true);
        Assert.Equal("128, 128, 228", TextColor(engine, div));

        visited.Element = (DomElement)div.ParentNode!;
        engine.InvalidateComputedStyleCaches();
        Assert.Equal("128, 128, 228", Read(engine.GetComputedStyle(div).GetPropertyValue("color")));
        Assert.Equal("228, 128, 128", Read(engine.GetCascadedStyle(div)["color"]));
    }

    // It leaves out what no element declares.
    [Theory]
    [InlineData("main { color: rgb(200, 0, 0); }", "color-mix(in srgb, rgb(200, 0, 0) 50%, white)")]
    [InlineData("", Half)]
    [InlineData("section { color: inherit; }", Half)]
    public void The_Sparse_Style_Has_The_Color_If_There_Is_One(string css, string expected)
    {
        var (engine, div) = Build($"{css} div {{ color: {Half}; }}");

        Assert.Equal(expected, engine.GetSparseComputedStyle(div, sparseInheritance: true)["color"]);
    }

    private static string TextColor(string css, string? pseudoElement = null, int depth = 1)
    {
        var (engine, element) = Build(css, depth: depth);
        return TextColor(engine, element, pseudoElement);
    }

    /// <summary>
    /// The color of the text in <paramref name="element"/> for a script, which has to be the one in the renderer as well. That
    /// inherits by itself what a style does not have.
    /// </summary>
    private static string TextColor(CssStyleEngine engine, DomElement element, string? pseudoElement = null)
    {
        var script = Read(engine.GetComputedStyle(element, pseudoElement: pseudoElement).GetPropertyValue("color"));

        var drawn = engine.GetCascadedStyle(element, pseudoElement, includeInlineStyle: true).GetValueOrDefault("color");
        for (var box = pseudoElement is null ? element.ParentNode : element; drawn is null && box is DomElement parent; box = box.ParentNode)
            drawn = engine.GetCascadedStyle(parent, includeInlineStyle: true).GetValueOrDefault("color");
        Assert.Equal(script, Read(drawn ?? "black"));

        return script;
    }

    private static string Read(string value)
    {
        Assert.True(CssValueParser.TryParseColor(CssColor4.NormalizeColorFunctions(value), out var color), value);
        return $"{color.Red}, {color.Green}, {color.Blue}" + (color.Alpha == 255 ? "" : $", {color.Alpha}");
    }

    /// <summary>
    /// An engine with <paramref name="css"/>, and the innermost of <paramref name="depth"/> <c>div</c>s in the <c>section</c>,
    /// or in the link, in the <c>main</c> of a document.
    /// </summary>
    private static (CssStyleEngine Engine, DomElement Div) Build(
        string css, ICssSelectorStateProvider? state = null, bool link = false, int depth = 1)
    {
        var document = new DomDocument();
        DomNode parent = document;
        foreach (var name in new[] { "main", link ? "a" : "section" }.Concat(Enumerable.Repeat("div", depth)))
        {
            var element = document.CreateElement(name);
            if (name == "a")
                element.SetAttribute("href", "/");
            parent.AppendChild(element);
            parent = element;
        }

        var engine = new CssStyleEngine(state);
        engine.AddStyleSheet(new CssParser().ParseStyleSheet(css));
        return (engine, (DomElement)parent);
    }

    private sealed class Hover : ICssSelectorStateProvider
    {
        public DomElement? Element { get; set; }

        public CssUserActionState GetUserActionState(DomElement element) =>
            ReferenceEquals(element, Element) ? CssUserActionState.Hover : CssUserActionState.None;
    }

    private sealed class Visited : ICssSelectorStateProvider
    {
        public DomElement? Element { get; set; }

        public CssElementState GetElementState(DomElement element) =>
            ReferenceEquals(element, Element) ? CssElementState.Visited : CssElementState.None;
    }
}
