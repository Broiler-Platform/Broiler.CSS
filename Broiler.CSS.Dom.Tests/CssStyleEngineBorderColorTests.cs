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
        });
    }

    /// <summary>
    /// The renderer gets the keyword. It knows the color of the text, which can come from an attribute that is not in the
    /// cascade, and is another one for a visited link.
    /// </summary>
    [Fact]
    public void The_Renderer_Gets_The_Keyword()
    {
        var document = new DomDocument();
        var link = document.CreateElement("a");
        link.SetAttribute("href", "/seen");
        document.AppendChild(link);
        var engine = new CssStyleEngine(new EveryLinkVisited());
        engine.AddStyleSheet(new CssParser().ParseStyleSheet("a { border-bottom: 1px solid } a:link { color: blue } a:visited { color: green }"));

        Assert.Equal("green", engine.GetCascadedStyle(link)["color"]);
        Assert.Equal("currentcolor", engine.GetCascadedStyle(link)["border-bottom-color"]);
        Assert.Equal("currentcolor", engine.GetCascadedDeclaredValues(link)["border-bottom-color"]);
        Assert.False(engine.GetCascadedStyle(link).ContainsKey("border-top-color"));

        // Nobody may find out that the link is a visited one.
        Assert.Equal("blue", engine.GetComputedStyle(link).GetPropertyValue("border-bottom-color"));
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
    /// What the renderer makes of the cascaded style: it inherits a color that is not there, and has that of the text for
    /// a border.
    /// </summary>
    private static string Rendered(CssStyleEngine engine, DomElement element, string property)
    {
        if (engine.GetCascadedStyle(element, includeInlineStyle: true).TryGetValue(property, out var value))
        {
            return value.Equals("currentcolor", StringComparison.OrdinalIgnoreCase) && property != "color" && !property.StartsWith("--")
                ? Rendered(engine, element, "color")
                : value;
        }

        return property != "color" ? Rendered(engine, element, "color")
            : element.ParentNode is DomElement parent ? Rendered(engine, parent, "color")
            : "rgb(0, 0, 0)";
    }

    /// <summary>The element, and an engine that uses the rule index and one that does not.</summary>
    private static (DomElement Element, CssStyleEngine[] Engines) Build(string author)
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
            var engine = new CssStyleEngine { UseRuleIndex = useRuleIndex };
            engine.AddStyleSheet(new CssParser().ParseStyleSheet(author));
            return engine;
        }
    }

    private sealed class EveryLinkVisited : ICssSelectorStateProvider
    {
        public CssElementState GetElementState(DomElement element) => CssElementState.Visited;
    }
}
