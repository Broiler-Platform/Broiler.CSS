using Broiler.Dom;

namespace Broiler.CSS.Dom.Tests;

/// <summary>
/// The color scheme of an element (CSS Color Adjust 1 §2) and what goes by it: <c>light-dark()</c>, which has a color for
/// a light one and one for a dark one, or two images (CSS Color 5), the system colors, and the initial color of the text.
/// <para>
/// REGRESSION GUARD: a style had the function as it is written. The renderer does not know it, and all these colors were
/// black there. So was the text of a dark page that has no color of its own, on a ground that is nearly black.
/// </para>
/// </summary>
/// <remarks>The expected values are the ones Chromium chooses, for a user who prefers a light scheme.</remarks>
public sealed class CssStyleEngineColorSchemeTests
{
    /// <summary>
    /// An engine with <paramref name="css"/>, and the <c>div</c> in the <c>section</c> in the <c>main</c> of a document.
    /// </summary>
    private static (CssStyleEngine Engine, DomElement Div) Build(string css, ICssSelectorStateProvider? state = null)
    {
        var document = new DomDocument();
        DomNode parent = document;
        foreach (var name in new[] { "main", "section", "div" })
        {
            var element = document.CreateElement(name);
            parent.AppendChild(element);
            parent = element;
        }

        var engine = new CssStyleEngine(state);
        engine.AddStyleSheet(new CssParser().ParseStyleSheet(css));
        return (engine, (DomElement)parent);
    }

    /// <summary>Checks the value that a script, the renderer and HtmlBridge have for a property that is declared.</summary>
    private static void AssertValue(
        string expected, CssStyleEngine engine, DomElement element, string property, string? pseudoElement = null)
    {
        Assert.Equal(expected, engine.GetComputedStyle(element, pseudoElement: pseudoElement).GetPropertyValue(property));
        Assert.Equal(expected, engine.GetCascadedStyle(element, pseudoElement, includeInlineStyle: true)[property]);
        Assert.Equal(expected, engine.GetSparseComputedStyle(element, pseudoElement, sparseInheritance: true)[property]);
    }

    /// <summary>The color of the text in <paramref name="element"/>, for a script and in the renderer, which inherits it by itself.</summary>
    private static (CssColor Script, CssColor Renderer) TextColors(CssStyleEngine engine, DomElement element, string? pseudoElement = null)
    {
        var renderer = engine.GetCascadedStyle(element, pseudoElement, includeInlineStyle: true).GetValueOrDefault("color");
        for (var box = pseudoElement is null ? element.ParentNode : element; renderer is null && box is DomElement parent; box = box.ParentNode)
            renderer = engine.GetCascadedStyle(parent, includeInlineStyle: true).GetValueOrDefault("color");

        return (Read(engine.GetComputedStyle(element, pseudoElement: pseudoElement).GetPropertyValue("color")), Read(renderer ?? "black"));

        static CssColor Read(string value)
        {
            Assert.True(CssValueParser.TryParseColor(value, out var color), value);
            return color;
        }
    }

    [Theory]
    [InlineData("", "red")]
    [InlineData("div { color-scheme: light; }", "red")]
    [InlineData("div { color-scheme: dark; }", "blue")]
    [InlineData("div { color-scheme: DARK; }", "blue")]
    [InlineData("div { color-scheme: only dark; }", "blue")]
    [InlineData("div { color-scheme: dark only; }", "blue")]
    // With both it is the user who decides.
    [InlineData("div { color-scheme: light dark; }", "red")]
    [InlineData("div { color-scheme: dark light; }", "red")]
    // There may be other schemes some day.
    [InlineData("div { color-scheme: sepia; }", "red")]
    [InlineData("div { color-scheme: sepia dark; }", "blue")]
    [InlineData("div { color-scheme: none; }", "red")]
    // It is inherited, from the nearest one that declares it.
    [InlineData("main { color-scheme: dark; }", "blue")]
    [InlineData("main { color-scheme: dark; } section { color-scheme: light; }", "red")]
    [InlineData("main { color-scheme: dark; } section { color-scheme: inherit; }", "blue")]
    [InlineData("main { color-scheme: dark; } div { color-scheme: normal; }", "red")]
    [InlineData("main { color-scheme: dark; } div { color-scheme: initial; }", "red")]
    [InlineData("main { color-scheme: dark; } div { color-scheme: inherit; }", "blue")]
    [InlineData("main { color-scheme: dark; } div { color-scheme: unset; }", "blue")]
    [InlineData("main { color-scheme: dark; } div { color-scheme: light; color-scheme: revert; }", "blue")]
    [InlineData(
        "main { color-scheme: dark; } @layer { div { color-scheme: light; } } div { color-scheme: revert-layer; }", "red")]
    [InlineData("main { color-scheme: dark; } div { all: initial; }", "red")]
    [InlineData("main { color-scheme: dark; } div { all: unset; }", "blue")]
    [InlineData("main { color-scheme: dark; } section { all: initial; }", "red")]
    [InlineData("main { color-scheme: dark; } section { all: initial; color-scheme: inherit; }", "blue")]
    // The value can come from a variable, and one that there is not leaves the inherited scheme.
    [InlineData("div { --scheme: dark; color-scheme: var(--scheme); }", "blue")]
    [InlineData("main { --scheme: dark; } section { color-scheme: var(--scheme); }", "blue")]
    [InlineData("main { color-scheme: dark; } section { color-scheme: light; color-scheme: var(--scheme); }", "blue")]
    [InlineData("main { color-scheme: dark; } div { color-scheme: light; color-scheme: var(--scheme); }", "blue")]
    // An invalid one does not count.
    [InlineData("div { color-scheme: dark; color-scheme: light, dark; }", "blue")]
    [InlineData("section { color-scheme: dark; color-scheme: only; }", "blue")]
    public void The_Color_Scheme_Of_The_Element_Decides(string css, string expected)
    {
        var (engine, div) = Build($"{css} div {{ color: light-dark(red, blue); }}");

        AssertValue(expected, engine, div, "color");
    }

    [Theory]
    [InlineData("color: light-dark(red, blue)", "color", "red", "blue")]
    [InlineData("color: LIGHT-DARK( Red , #00F )", "color", "Red", "#00F")]
    [InlineData("color: light-dark(rgb(1, 2, 3), hsl(from red h s l))", "color",
        "rgb(1, 2, 3)", "hsl(from red h s l)")]
    [InlineData("color: light-dark(light-dark(lime, red), blue)", "color", "lime", "blue")]
    [InlineData("color: light-dark(red, light-dark(blue, lime))", "color", "red", "lime")]
    [InlineData("color: color-mix(in srgb, light-dark(red, blue) 20%, light-dark(lime, white))", "color",
        "color-mix(in srgb, red 20%, lime)", "color-mix(in srgb, blue 20%, white)")]
    // Any property that has a color, and any shorthand.
    [InlineData("fill: light-dark(red, blue)", "fill", "red", "blue")]
    [InlineData("scrollbar-color: light-dark(red, blue) light-dark(lime, white)", "scrollbar-color",
        "red lime", "blue white")]
    [InlineData("box-shadow: 0 0 1px light-dark(red, blue), 1px 1px light-dark(lime, white)inset", "box-shadow",
        "0 0 1px red, 1px 1px lime inset", "0 0 1px blue, 1px 1px white inset")]
    [InlineData("background-image: linear-gradient(light-dark(red, blue)5%, light-dark(lime, white) 9px)", "background-image",
        "linear-gradient(red 5%, lime 9px)", "linear-gradient(blue 5%, white 9px)")]
    [InlineData("border: 1px solid light-dark(red, blue)", "border-left-color", "red", "blue")]
    [InlineData("border-color: light-dark(red, blue) light-dark(lime, white)", "border-left-color", "lime", "white")]
    [InlineData("border-block-color: light-dark(red, blue) lime", "border-top-color", "red", "blue")]
    [InlineData("background: light-dark(red, blue) no-repeat", "background-color", "red", "blue")]
    // Images
    [InlineData("background-image: light-dark(url(a.png), url(b.png))", "background-image", "url(a.png)", "url(b.png)")]
    [InlineData("background-image: light-dark(none, linear-gradient(red, light-dark(red, blue)))", "background-image",
        "none", "linear-gradient(red, blue)")]
    [InlineData("background-image: light-dark(image-set(\"a.png\" 1x), url(b.png)), url(c.png)", "background-image",
        "image-set(\"a.png\" 1x), url(c.png)", "url(b.png), url(c.png)")]
    [InlineData("background: light-dark(url(a.png), url(b.png)) light-dark(red, blue)", "background-image",
        "url(a.png)", "url(b.png)")]
    [InlineData("background: light-dark(url(a.png), url(b.png)) light-dark(red, blue)", "background-color",
        "red", "blue")]
    [InlineData("background: light-dark(light-dark(none, url(a.png)), url(b.png)) lime", "background-image",
        "none", "url(b.png)")]
    [InlineData("background: light-dark(light-dark(none, url(a.png)), url(b.png)) lime", "background-color",
        "lime", "lime")]
    [InlineData("list-style-image: light-dark(url(a.png), url(b.png))", "list-style-image", "url(a.png)", "url(b.png)")]
    // A variable can have the function, an argument or both arguments.
    [InlineData("--c: light-dark(red, blue); color: var(--c)", "color", "red", "blue")]
    [InlineData("--c: 1px solid light-dark(red, blue); border: var(--c)", "border-left-color", "red", "blue")]
    [InlineData("--c: blue; color: light-dark(red, var(--c))", "color", "red", "blue")]
    [InlineData("--c: red, blue; color: light-dark(var(--c))", "color", "red", "blue")]
    // This is just text.
    [InlineData("content: \"light-dark(red, blue)\"", "content",
        "\"light-dark(red, blue)\"", "\"light-dark(red, blue)\"")]
    // The system colors have no function, and a reader knows those of a light scheme by their names.
    [InlineData("color: canvastext", "color", "canvastext", "rgb(255, 255, 255)")]
    [InlineData("color: LinkText", "color", "LinkText", "rgb(158, 158, 255)")]
    [InlineData("color: light-dark(red, canvastext)", "color", "red", "rgb(255, 255, 255)")]
    [InlineData("color: color-mix(in srgb, canvastext 20%, red)", "color",
        "color-mix(in srgb, canvastext 20%, red)", "color-mix(in srgb, rgb(255, 255, 255) 20%, red)")]
    [InlineData("--c: canvas; background-color: var(--c)", "background-color", "canvas", "rgb(18, 18, 18)")]
    [InlineData("border: 1px solid GrayText", "border-left-color", "GrayText", "rgb(128, 128, 128)")]
    [InlineData("border-inline-start: 1px solid field", "border-left-color", "field", "rgb(59, 59, 59)")]
    [InlineData("outline: 1px solid Highlight", "outline-color", "Highlight", "rgba(0, 65, 198, 0.8)")]
    [InlineData("box-shadow: 0 0 1px canvastext,1px 1px linktext inset", "box-shadow",
        "0 0 1px canvastext,1px 1px linktext inset", "0 0 1px rgb(255, 255, 255),1px 1px rgb(158, 158, 255) inset")]
    [InlineData("background: canvas url(menu.png) no-repeat", "background-color", "canvas", "rgb(18, 18, 18)")]
    [InlineData("background: canvas url(menu.png) no-repeat", "background-image", "url(menu.png)", "url(menu.png)")]
    [InlineData("background-image: linear-gradient(canvas,ButtonFace 9px)", "background-image",
        "linear-gradient(canvas,ButtonFace 9px)", "linear-gradient(rgb(18, 18, 18),rgb(107, 107, 107) 9px)")]
    [InlineData("fill: canvastext", "fill", "canvastext", "rgb(255, 255, 255)")]
    [InlineData("filter: url(#menu) drop-shadow(0 0 1px canvastext)", "filter",
        "url(#menu) drop-shadow(0 0 1px canvastext)", "url(#menu) drop-shadow(0 0 1px rgb(255, 255, 255))")]
    public void A_Style_Has_The_One_That_Counts(string declarations, string property, string light, string dark)
    {
        foreach (var (scheme, expected) in new[] { ("light", light), ("dark", dark) })
        {
            var (engine, div) = Build($"section {{ color-scheme: {scheme}; }} div {{ {declarations}; }}");

            AssertValue(expected, engine, div, property);
        }
    }

    // The renderer takes this shorthand apart itself.
    [Fact]
    public void A_Marker_Has_The_Image_That_Counts()
    {
        var (engine, div) = Build(
            "section { color-scheme: dark; } div { list-style: inside light-dark(url(a.png), url(b.png)) square; }");

        var script = engine.GetComputedStyle(div);
        Assert.Equal("url(b.png)", script.GetPropertyValue("list-style-image"));
        Assert.Equal("inside", script.GetPropertyValue("list-style-position"));
        Assert.Equal("square", script.GetPropertyValue("list-style-type"));
        Assert.Equal("inside url(b.png) square", engine.GetCascadedStyle(div)["list-style"]);
    }

    // The names of the system colors are words like any other elsewhere.
    [Theory]
    [InlineData("grid-row-start", "menu")]
    [InlineData("transition-property", "background, color")]
    [InlineData("will-change", "scrollbar")]
    [InlineData("animation-name", "highlight")]
    [InlineData("font-family", "Window, Menu")]
    [InlineData("background-image", "url(\"canvas (mark).png\")")]
    [InlineData("background-image", "url('a\\'canvas')")]
    [InlineData("background-image", "url( window.png )")]
    [InlineData("background-image", "url(field.png)")]
    [InlineData("background-color", "attr(data-mark type(<color>), red)")]
    public void A_Word_Is_Not_Always_A_Color(string property, string value)
    {
        var (engine, div) = Build($"div {{ color-scheme: dark; {property}: {value}; }}");

        Assert.Equal(value, engine.GetCascadedStyle(div)[property]);
    }

    [Theory]
    [InlineData("main { color-scheme: dark; }", 255)]
    [InlineData("main { --scheme: dark; color-scheme: var(--scheme); }", 255)]
    [InlineData("main { color-scheme: light dark; }", 0)]
    // It is inherited as what it is at the root, into another scheme too.
    [InlineData("main { color-scheme: dark; } div { color-scheme: light; }", 255)]
    [InlineData("section { color-scheme: dark; }", 0)]
    [InlineData("div { color-scheme: dark; }", 0)]
    [InlineData("main { color-scheme: dark; color: black; }", 0)]
    [InlineData("main { color-scheme: dark; } section { all: unset; }", 255)]
    // The keyword gives an element the one of its own scheme.
    [InlineData("div { color-scheme: dark; color: initial; }", 255)]
    [InlineData("section { color-scheme: dark; color: initial; } div { color-scheme: light; }", 255)]
    [InlineData("main { color-scheme: dark; } div { color-scheme: light; color: initial; }", 0)]
    [InlineData("main { color-scheme: dark; } div { all: initial; }", 0)]
    [InlineData("div { all: initial; color-scheme: dark; }", 255)]
    [InlineData("main { color-scheme: dark; } section { color: red; } div { color: initial; }", 255)]
    // A system color is inherited as what it is, too.
    [InlineData("section { color: canvastext; } div { color-scheme: dark; }", 0)]
    [InlineData("section { color-scheme: dark; color: canvastext; } div { color-scheme: light; }", 255)]
    public void A_Text_Without_A_Color_Is_White_In_A_Dark_Scheme(string css, byte expected)
    {
        var (engine, div) = Build(css);

        var color = new CssColor(expected, expected, expected);
        Assert.Equal((color, color), TextColors(engine, div));
        Assert.Equal((color, color), TextColors(engine, div, "::before"));
    }

    // Chromium has black for a keyword at the root that stands for an inherited color. There is none, so the initial one
    // counts (CSS Cascade 5 §7.2), and black cannot be read there.
    [Theory]
    [InlineData("inherit")]
    [InlineData("unset")]
    [InlineData("revert")]
    [InlineData("currentcolor")]
    [InlineData("var(--color)")]
    public void The_Root_Has_No_Color_To_Inherit(string color)
    {
        var (engine, div) = Build($"main {{ color-scheme: dark; color: {color}; }}");

        var white = new CssColor(255, 255, 255);
        Assert.Equal((white, white), TextColors(engine, div));
    }

    [Theory]
    [InlineData("light-dark(red)")]
    [InlineData("light-dark(red, blue, lime)")]
    [InlineData("light-dark(red, 1px)")]
    [InlineData("var(--color)")]
    [InlineData("light-dark(red, var(--color))")]
    [InlineData("light-dark(var(--one))")]
    public void What_Is_Invalid_Has_No_Color(string color)
    {
        var (engine, div) = Build(
            $"section {{ --one: red; color-scheme: dark; }} div {{ background-color: lime; background-color: {color}; }}");

        // The parser drops a declaration that it can see is invalid. One with a variable has already won.
        var expected = color.Contains("var(") ? "rgba(0, 0, 0, 0)" : "lime";
        Assert.Equal(expected, engine.GetComputedStyle(div).GetPropertyValue("background-color"));
    }

    // A stack overflow would take the whole process down.
    [Fact]
    public void One_In_The_Other_Without_End_Is_Invalid()
    {
        const int depth = 100_000;
        var nested = string.Concat(Enumerable.Repeat("light-dark(red, ", depth)) + "blue" + new string(')', depth);

        var (engine, div) = Build(
            $"div {{ color: lime; color: {nested}; background-image: light-dark({nested}, none); }}");

        AssertValue("lime", engine, div, "color");
        Assert.DoesNotContain("background-image", engine.GetCascadedStyle(div));
    }

    [Fact]
    public void A_Color_Is_Inherited_And_Not_The_Function()
    {
        var (engine, div) = Build(
            "section { color: light-dark(red, blue); border-color: light-dark(red, blue); } " +
            "div { color-scheme: dark; border-color: inherit; }");

        var script = engine.GetComputedStyle(div);
        Assert.Equal("red", script.GetPropertyValue("color"));
        Assert.Equal("red", script.GetPropertyValue("border-top-color"));

        // The renderer inherits what its parent box has.
        Assert.Equal("red", engine.GetCascadedStyle((DomElement)div.ParentNode!)["color"]);
        Assert.DoesNotContain("color", engine.GetCascadedStyle(div));
    }

    // Nobody knows what a custom property is for before it is used.
    [Fact]
    public void A_Custom_Property_Keeps_The_Function_For_The_Element_That_Uses_It()
    {
        var (engine, div) = Build(
            "section { --color: light-dark(red, blue); color: var(--color); } " +
            "div { color-scheme: dark; color: var(--color); }");

        AssertValue("blue", engine, div, "color");
        AssertValue("red", engine, (DomElement)div.ParentNode!, "color");
        Assert.Equal("light-dark(red, blue)", engine.GetComputedStyle(div).GetPropertyValue("--color"));
        Assert.Equal("light-dark(red, blue)", engine.GetCascadedStyle((DomElement)div.ParentNode!)["--color"]);
    }

    [Theory]
    [InlineData("div { color-scheme: dark; }", "blue")]
    [InlineData("section { color-scheme: dark; } div { color-scheme: light; }", "red")]
    [InlineData("div::before { color-scheme: dark; }", "blue")]
    [InlineData("div { color-scheme: dark; } div::before { color-scheme: light; }", "red")]
    [InlineData("div { color-scheme: dark; } div::before { all: initial; }", "red")]
    public void A_Pseudo_Element_Has_The_Scheme_Of_Its_Element_Or_Its_Own(string css, string expected)
    {
        var (engine, div) = Build($"{css} div::before {{ content: \"\"; color: light-dark(red, blue); }}");

        AssertValue(expected, engine, div, "color", "::before");
    }

    [Theory]
    [InlineData("", "normal")]
    [InlineData("main { color-scheme: dark; }", "dark")]
    [InlineData("main { color-scheme: dark; } div { color-scheme: initial; }", "normal")]
    [InlineData("main { color-scheme: dark; } div { color-scheme: light dark; }", "light dark")]
    public void A_Script_Finds_The_Color_Scheme(string css, string expected)
    {
        var (engine, div) = Build(css);

        Assert.Equal(expected, engine.GetComputedStyle(div).GetPropertyValue("color-scheme"));
    }

    [Fact]
    public void A_Scheme_That_Changes_Changes_The_Colors_In_It()
    {
        var hover = new Hover();
        var (engine, div) = Build(
            ".dark, section:hover { color-scheme: dark; } section, div { color: light-dark(red, blue); }", hover);
        var section = (DomElement)div.ParentNode!;
        var main = (DomElement)section.ParentNode!;
        AssertColors("red", "red");

        // A host can say how far a change reaches.
        foreach (var (hovered, color) in new[] { (section, "blue"), (null, "red") })
        {
            hover.Element = hovered;
            engine.InvalidateComputedStyleCaches(new HashSet<DomElement> { section, div });
            AssertColors(color, color);
        }

        main.SetAttribute("class", "dark");
        AssertColors("blue", "blue");

        section.SetAttribute("style", "color-scheme: light");
        AssertColors("red", "red");

        div.SetAttribute("style", "color-scheme: inherit; color: light-dark(lime, white)");
        section.RemoveAttribute("style");
        AssertColors("blue", "white");

        engine.AddStyleSheet(new CssParser().ParseStyleSheet("section { color-scheme: normal; }"));
        AssertColors("red", "lime");

        void AssertColors(string ofSection, string ofDiv)
        {
            AssertValue(ofDiv, engine, div, "color");
            AssertValue(ofSection, engine, section, "color");
        }
    }

    // The renderer has a border without a color drawn in that of the text (ResolveCurrentColorForRenderer).
    [Fact]
    public void A_Border_Has_The_Color_Of_The_Text_That_Counts()
    {
        var (engine, div) = Build(
            "main { color-scheme: dark; } section { color: light-dark(red, blue); } " +
            "div { color-scheme: light; border: 1px solid; background-color: currentcolor; }");

        var style = engine.GetCascadedStyle(div);
        Assert.Equal("blue", style["border-top-color"]);
        Assert.Equal("blue", style["background-color"]);
    }

    [Fact]
    public void A_Border_Has_The_Color_Of_A_Text_Without_One()
    {
        var (engine, div) = Build("main { color-scheme: dark; } div, div::before { content: \"\"; border: 1px solid; }");
        var section = (DomElement)div.ParentNode!;
        var main = (DomElement)section.ParentNode!;
        AssertBorders("rgb(255, 255, 255)");

        section.SetAttribute("style", "color: red");
        AssertBorders("red");

        section.RemoveAttribute("style");
        main.SetAttribute("style", "color-scheme: normal");
        Assert.Equal("currentcolor", engine.GetCascadedStyle(div)["border-top-color"]);
        Assert.Equal("rgb(0, 0, 0)", engine.GetComputedStyle(div).GetPropertyValue("border-top-color"));

        void AssertBorders(string expected)
        {
            foreach (var pseudoElement in new[] { null, "::before" })
            {
                Assert.Equal(expected, engine.GetCascadedStyle(div, pseudoElement)["border-top-color"]);
                Assert.Equal(expected,
                    engine.GetComputedStyle(div, pseudoElement: pseudoElement).GetPropertyValue("border-top-color"));
            }
        }
    }

    // HtmlBridge does without what nobody declares.
    [Fact]
    public void The_Sparse_Style_Does_Not_Have_The_Initial_Color()
    {
        var (engine, div) = Build("main { color-scheme: dark; }");

        Assert.DoesNotContain("color", engine.GetSparseComputedStyle(div, sparseInheritance: true));
        Assert.DoesNotContain("color", engine.GetSparseComputedStyle((DomElement)div.ParentNode!.ParentNode!));
    }

    [Theory]
    [InlineData("(color: light-dark(red, blue))", true)]
    [InlineData("(background-image: light-dark(none, url(a.png)))", true)]
    [InlineData("(color: light-dark(red))", false)]
    [InlineData("(color: light-dark(red, 1px))", false)]
    [InlineData("(width: light-dark(1px, 2px))", false)]
    [InlineData("(color-scheme: light dark)", true)]
    [InlineData("(color-scheme: light, dark)", false)]
    public void A_Supports_Condition_Says_What_There_Is(string condition, bool expected) =>
        Assert.Equal(expected, CssStyleEngine.EvaluatesSupportsCondition(condition));

    private sealed class Hover : ICssSelectorStateProvider
    {
        public DomElement? Element { get; set; }

        public CssUserActionState GetUserActionState(DomElement element) =>
            element == Element ? CssUserActionState.Hover : CssUserActionState.None;
    }
}
