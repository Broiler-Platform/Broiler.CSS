using Broiler.Dom;

namespace Broiler.CSS.Dom.Tests;

/// <summary>
/// A border without a color has that of the text. Its color is <c>currentcolor</c> then, which an element inherits as
/// that keyword, and which turns into a color for those who read it (CSS Color 4).
/// <para>
/// REGRESSION GUARD: it was black. The arrow of a dropdown button is often drawn with <c>border-top: 5px solid</c>, and
/// was black on a dark button with white text.
/// </para>
/// </summary>
/// <remarks>Every expectation is Chromium 159's.</remarks>
public sealed class CssStyleEngineBorderColorTests
{
    // 3 is the color of the element's text, and 9 that of its parent's.
    private const string Colors = "#p { color: rgb(9, 9, 9) } #i { color: rgb(3, 3, 3) } ";
    private const string Own = "rgb(3, 3, 3)";
    private const string Parents = "rgb(9, 9, 9)";

    [Theory]
    [InlineData("")]
    [InlineData("border: 1px solid")]
    [InlineData("border-top: solid")]
    [InlineData("border-style: solid")]
    [InlineData("border-block-start: 1px solid")]
    [InlineData("border: 1px solid currentcolor")]
    [InlineData("border: 1px solid; border-top-color: CurrentColor")]
    [InlineData("border: 1px solid red; border: 2px dotted")]
    [InlineData("border: 1px solid red; border-color: initial")]
    [InlineData("border: 1px solid red; border-color: unset")]
    [InlineData("border: 1px solid red; border-top-color: revert")]
    [InlineData("border: 1px solid red; all: unset; color: rgb(3, 3, 3)")]
    // With a var() it shows only when that has its value whether there is a color.
    [InlineData("--b: 1px solid; border: 1px solid red; border: var(--b)")]
    [InlineData("--c: currentcolor; border: 1px solid var(--c)")]
    [InlineData("border: 1px solid red; border: var(--none)")]
    public void A_Border_Without_A_Color_Has_That_Of_The_Text(string declarations)
    {
        Assert.Equal(Own, Compute("border-top-color", $"{Colors} #i {{ {declarations} }}"));

        // Wherever the text has it from, and wherever in the cascade that comes.
        Assert.Equal("rgb(4, 4, 4)", Compute("border-top-color", $"{Colors} #i {{ {declarations} }} #i#i {{ color: rgb(4, 4, 4) }}"));
        Assert.Equal("rgba(4, 4, 4, 0.5)", Compute("border-top-color", $"{Colors} #i#i {{ color: var(--none, rgba(4, 4, 4, 0.5)) }} #i {{ {declarations} }}"));
        Assert.Equal(Parents, Compute("border-top-color", $"{Colors} #i {{ {declarations} }} #i#i {{ color: inherit }}"));
        Assert.Equal(Parents, Compute("border-top-color", $"{Colors} #i {{ {declarations} }} #i#i {{ color: unset }}"));
        Assert.Equal("rgb(0, 0, 0)", Compute("border-top-color", $"{Colors} #i {{ {declarations} }} #i#i {{ color: initial }}"));
    }

    [Theory]
    [InlineData("border: 1px solid rgb(5, 5, 5)", "rgb(5, 5, 5) rgb(5, 5, 5)")]
    [InlineData("border: 1px solid; border-color: rgb(5, 5, 5) currentcolor", "rgb(5, 5, 5) rgb(3, 3, 3)")]
    [InlineData("border-color: rgb(5, 5, 5); border-left: 1px solid", "rgb(5, 5, 5) rgb(3, 3, 3)")]
    [InlineData("border-left: 1px solid; border-color: rgb(5, 5, 5)", "rgb(5, 5, 5) rgb(5, 5, 5)")]
    [InlineData("border-color: rgb(5, 5, 5) !important; border: 1px solid", "rgb(5, 5, 5) rgb(5, 5, 5)")]
    public void Each_Side_Has_Its_Own(string declarations, string topAndLeft) =>
        Assert.Equal(topAndLeft,
            $"{Compute("border-top-color", $"{Colors} #i {{ {declarations} }}")} {Compute("border-left-color", $"{Colors} #i {{ {declarations} }}")}");

    /// <summary>An element that inherits a border has its own color for it, where its parent has its own.</summary>
    [Theory]
    [InlineData("#p { border: 1px solid } #i { border: inherit }", Own)]
    [InlineData("#p { border: 1px solid currentcolor } #i { border: 1px solid; border-color: inherit }", Own)]
    [InlineData("#i { border: 1px solid; border-top-color: inherit }", Own)]
    [InlineData("#p { border: 1px solid } #i#i { all: inherit; color: rgb(3, 3, 3) }", Own)]
    [InlineData("#p { border: 1px solid } #i { border: var(--none, inherit) }", Own)]
    [InlineData("#p { border: 1px solid rgb(9, 9, 9) } #i { border: inherit }", Parents)]
    public void The_Keyword_Is_Inherited_And_Not_The_Color(string author, string expected) =>
        Assert.Equal(expected, Compute("border-top-color", Colors + author));

    /// <summary>For the color itself, the keyword stands for the inherited one.</summary>
    [Theory]
    [InlineData("color: currentcolor", Parents)]
    [InlineData("color: var(--none, currentcolor); border: 1px solid", Parents)]
    public void The_Color_Of_The_Text_Can_Be_The_Keyword_Too(string declarations, string expected)
    {
        Assert.Equal(expected, Compute("color", $"{Colors} #i {{ {declarations} }}"));
        Assert.Equal(expected, Compute("border-top-color", $"{Colors} #i {{ {declarations} }}"));
    }

    /// <summary>A script never reads the keyword, except for a custom property, which is no color.</summary>
    [Theory]
    [InlineData("background-color", Own)]
    [InlineData("outline-color", Own)]
    [InlineData("text-decoration-color", Own)]
    [InlineData("-webkit-text-fill-color", Own)]
    [InlineData("fill", Own)]
    [InlineData("stroke", Own)]
    [InlineData("--color", "currentcolor")]
    public void A_Script_Reads_The_Color(string property, string expected) =>
        Assert.Equal(expected, Compute(property, $"{Colors} #i {{ {property}: currentcolor }}"));

    [Fact]
    public void A_Pseudo_Element_Has_The_Color_Of_Its_Own_Text()
    {
        var (element, engines) = Build(Colors + "#i { border: 1px solid } #i::before { color: rgb(4, 4, 4); border: inherit } #i::after { border: 1px solid }");

        Assert.All(engines, engine =>
        {
            Assert.Equal("rgb(4, 4, 4)", engine.GetComputedStyle(element, pseudoElement: "::before").GetPropertyValue("border-top-color"));
            Assert.Equal(Own, engine.GetComputedStyle(element, pseudoElement: "::after").GetPropertyValue("border-top-color"));
            Assert.Equal("rgb(4, 4, 4)", engine.GetCascadedStyle(element, "::before")["border-top-color"]);
            Assert.Equal(Own, engine.GetCascadedStyle(element, "::after")["border-top-color"]);
        });
    }

    /// <summary>
    /// The renderer gets the color, as a border in the keyword is black there. For a visited link that is another one than
    /// for a script. What is declared is the keyword.
    /// </summary>
    [Fact]
    public void The_Renderer_Gets_The_Color()
    {
        var document = new DomDocument();
        var link = document.CreateElement("a");
        link.SetAttribute("href", "/seen");
        document.AppendChild(link);
        var engine = new CssStyleEngine(new EveryLinkVisited());
        engine.AddStyleSheet(new CssParser().ParseStyleSheet("a { border-bottom: 1px solid } a:link { color: blue } a:visited { color: green }"));

        Assert.Equal("green", engine.GetCascadedStyle(link)["color"]);
        Assert.Equal("green", engine.GetCascadedStyle(link)["border-bottom-color"]);
        Assert.Equal("currentcolor", engine.GetCascadedDeclaredValues(link)["border-bottom-color"]);
        Assert.False(engine.GetCascadedStyle(link).ContainsKey("border-top-color"));

        // Nobody may find out that the link is a visited one.
        Assert.Equal("blue", engine.GetComputedStyle(link).GetPropertyValue("border-bottom-color"));
    }

    /// <summary>The color comes from wherever the text has it, and changes with that.</summary>
    [Fact]
    public void The_Renderer_Gets_The_Color_Of_An_Ancestor()
    {
        var hover = new Hover();
        var (element, engines) = Build(
            "html { color: rgb(9, 9, 9) } .all { all: initial } #p:hover { color: rgb(7, 7, 7) } #i, #i::before { border: 1px solid }", hover);
        var parent = element.ParentElement!;
        AssertColor(Parents);

        parent.SetAttribute("style", "color: rgb(8, 8, 8)");
        AssertColor("rgb(8, 8, 8)");

        parent.RemoveAttribute("style");
        parent.ClassName = "all";
        AssertColor("rgb(0, 0, 0)");

        // A host can say how far a change reaches.
        hover.Element = parent;
        foreach (var engine in engines)
            engine.InvalidateComputedStyleCaches(new HashSet<DomElement> { parent, element });
        AssertColor("rgb(7, 7, 7)");

        void AssertColor(string expected) => Assert.All(engines, engine =>
        {
            Assert.Equal(expected, engine.GetCascadedStyle(element)["border-top-color"]);
            Assert.Equal(expected, engine.GetCascadedStyle(element, "::before")["border-top-color"]);
        });
    }

    /// <summary>
    /// The keyword stays where no declaration has the color of the text. That is the initial one then, or one from an
    /// attribute, as in <c>&lt;font color="red"&gt;</c>, and only the renderer knows it.
    /// </summary>
    [Fact]
    public void The_Renderer_Gets_The_Keyword_If_The_Color_Of_The_Text_Is_Not_Declared()
    {
        var (element, engines) = Build(
            "#i, #i::before { border: 1px solid; background-color: currentcolor } .nine { color: rgb(9, 9, 9) } .three { color: rgb(3, 3, 3) }");
        var parent = element.ParentElement!;
        AssertColor("currentcolor");

        parent.ParentElement!.ClassName = "nine";
        AssertColor(Parents);

        parent.SetAttribute("color", "red");
        AssertColor("currentcolor");

        // A declaration is stronger than the attribute.
        parent.ClassName = "three";
        AssertColor(Own);

        element.SetAttribute("color", "red");
        AssertColor("currentcolor");

        element.ClassName = "nine";
        AssertColor(Parents);

        void AssertColor(string expected) => Assert.All(engines, engine =>
        {
            foreach (var style in new[] { engine.GetCascadedStyle(element), engine.GetCascadedStyle(element, "::before") })
            {
                Assert.Equal(expected, style["border-top-color"]);
                Assert.Equal(expected, style["background-color"]);
            }
        });
    }

    /// <summary>
    /// A border can be drawn without any declaration of its color. The renderer has none for it then but that of the old
    /// attribute, which it applies before the style.
    /// </summary>
    [Fact]
    public void The_Renderer_Keeps_The_Color_Of_A_Bordercolor_Attribute()
    {
        var (element, engines) = Build(Colors + "#i, #i::before { border-style: solid } .reset { border: 1px solid }");
        element.SetAttribute("bordercolor", "red");

        Assert.All(engines, engine =>
        {
            Assert.DoesNotContain("border-top-color", engine.GetCascadedStyle(element).Keys);
            Assert.Equal(Own, engine.GetCascadedStyle(element, "::before")["border-top-color"]);
        });

        element.ClassName = "reset";
        Assert.All(engines, engine => Assert.Equal(Own, engine.GetCascadedStyle(element)["border-top-color"]));
    }

    [Theory]
    [InlineData("border-style: none; border-width: 1px")]
    [InlineData("border-style: hidden; border-width: 1px")]
    [InlineData("border-width: 1px")]
    [InlineData("border-left-style: solid")]
    public void The_Renderer_Gets_No_Color_For_A_Border_That_Is_Not_Drawn(string declarations)
    {
        var (element, engines) = Build($"{Colors} #i {{ {declarations} }}");

        Assert.All(engines, engine => Assert.DoesNotContain("border-top-color", engine.GetCascadedStyle(element).Keys));
    }

    /// <summary>
    /// HtmlBridge resolves an <c>inherit</c> in this style itself. Where the color is one, there is none to give for the
    /// border yet.
    /// </summary>
    [Theory]
    [InlineData("rgb(4, 4, 4)", "rgb(4, 4, 4)")]
    [InlineData("inherit", "currentcolor")]
    public void A_Sparse_Style_That_Leaves_Inherit_Has_The_Color_If_There_Is_One(string color, string expected)
    {
        var (element, engines) = Build($"{Colors} #i {{ border: 1px solid }} #i#i {{ color: {color} }}");

        Assert.All(engines, engine =>
        {
            var style = engine.GetSparseComputedStyle(element, sparseInheritance: true);
            Assert.Equal(color, style["color"]);
            Assert.Equal(expected, style["border-top-color"]);
        });
    }

    [Fact]
    public void All_Of_A_Style_Reads_As_Its_Parts_Do()
    {
        var (element, engines) = Build(Colors + "#i { border: 1px solid; background-color: currentcolor; --x: currentcolor }");

        Assert.All(engines, engine =>
        {
            var style = engine.GetComputedStyle(element);
            Assert.All(style.Properties, property => Assert.Equal(style.GetPropertyValue(property.Key), property.Value));
            Assert.Equal(["--x"], style.Properties.Where(static property => property.Value == "currentcolor").Select(static property => property.Key));
        });
    }

    /// <summary>
    /// The value of <paramref name="property"/> on <c>#i</c>, a child of <c>#p</c>. It has to be the same for a script,
    /// for the layout code of HtmlBridge, which has the sparse style, and for the renderer.
    /// </summary>
    private static string Compute(string property, string author)
    {
        var (element, engines) = Build(author);
        return Assert.Single(engines.SelectMany(engine => new[]
        {
            engine.GetComputedStyle(element).GetPropertyValue(property),
            engine.GetSparseComputedStyle(element).GetValueOrDefault(property) ?? engine.GetSparseComputedStyle(element)["color"],
            Rendered(engine, element, property),
        }).Distinct());
    }

    /// <summary>
    /// What the renderer makes of the cascaded style: it inherits a color of the text that is not there, and has that for
    /// the keyword. But a border or a background in the keyword is black, and so is a border that is drawn without a color.
    /// </summary>
    private static string Rendered(CssStyleEngine engine, DomElement element, string property)
    {
        var style = engine.GetCascadedStyle(element, includeInlineStyle: true);
        if (style.TryGetValue(property, out var value) &&
            (property.StartsWith("--") || !value.Equals("currentcolor", StringComparison.OrdinalIgnoreCase)))
        {
            return value;
        }

        if (property == "color" && element.ParentNode is DomElement parent)
            return Rendered(engine, parent, "color");

        return property is "color" or "background-color" ||
            (property.StartsWith("border-") && style.ContainsKey(property.Replace("-color", "-style")))
                ? "rgb(0, 0, 0)"
                : Rendered(engine, element, "color");
    }

    /// <summary>The element, and an engine that uses the rule index and one that does not.</summary>
    private static (DomElement Element, CssStyleEngine[] Engines) Build(string author, ICssSelectorStateProvider? state = null)
    {
        var document = new DomDocument();
        var html = document.CreateElement("html");
        document.AppendChild(html);
        var parent = document.CreateElement("div");
        parent.Id = "p";
        html.AppendChild(parent);
        var element = document.CreateElement("div");
        element.Id = "i";
        parent.AppendChild(element);

        return (element, [Engine(useRuleIndex: true), Engine(useRuleIndex: false)]);

        CssStyleEngine Engine(bool useRuleIndex)
        {
            var engine = new CssStyleEngine(state) { UseRuleIndex = useRuleIndex };
            engine.AddStyleSheet(new CssParser().ParseStyleSheet(author));
            return engine;
        }
    }

    private sealed class EveryLinkVisited : ICssSelectorStateProvider
    {
        public CssElementState GetElementState(DomElement element) => CssElementState.Visited;
    }

    private sealed class Hover : ICssSelectorStateProvider
    {
        public DomElement? Element { get; set; }

        public CssUserActionState GetUserActionState(DomElement element) =>
            element == Element ? CssUserActionState.Hover : CssUserActionState.None;
    }
}
