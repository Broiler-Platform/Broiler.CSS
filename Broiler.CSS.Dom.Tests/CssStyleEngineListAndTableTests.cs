using Broiler.Dom;

namespace Broiler.CSS.Dom.Tests;

/// <summary>
/// What is in a list inherits the markers of that, and what is in a table the way its borders are drawn.
/// <para>
/// REGRESSION GUARD: the engine had initial values for these properties, and did not inherit them. The items of a list
/// with <c>list-style-type: square</c> had <c>disc</c>. And it did not take a <c>list-style</c> apart, by which most
/// pages say it.
/// </para>
/// </summary>
/// <remarks>The expected values are the ones Chromium 159 computes, with the urls as they are written.</remarks>
public sealed class CssStyleEngineListAndTableTests
{
    /// <summary>The properties, in the order in which the values are written here, with bars between them.</summary>
    private static readonly string[] Properties =
        ["list-style-type", "list-style-position", "list-style-image", "border-collapse", "border-spacing"];

    private const string Around = "list-style: url(a.png) square inside; border-collapse: collapse; border-spacing: 3px 4px";
    private const string Inherited = "square | inside | url(a.png) | collapse | 3px 4px";
    private const string Initial = "disc | outside | none | separate | 0px";

    /// <summary>
    /// What the element is in, from the outside in. A <c>!</c> marks what has the style that it is to inherit, and a
    /// <c>=</c> what is told to inherit. <c>#</c> goes into the shadow tree of the element before it, and <c>&lt;</c>
    /// back to the host, whose children are in the slots of that tree.
    /// </summary>
    private static readonly string[] Places =
    [
        "div!", "div! p", "div! p=",
        "x-c! #", "x-c! # p", "x-c! # p=", "div! x-c #", "div! x-c # x-c #", "x-c! # slot", "x-c # slot!",
        "x-c! # slot <", "x-c # div! slot <", "x-c # slot! <", "x-c # slot! < p=", "x-c # x-c # slot! < slot <",
    ];

    [Theory]
    [InlineData("", Inherited)]
    [InlineData("list-style-type: circle", "circle | inside | url(a.png) | collapse | 3px 4px")]
    [InlineData("list-style-position: outside", "square | outside | url(a.png) | collapse | 3px 4px")]
    [InlineData("list-style-image: none", "square | inside | none | collapse | 3px 4px")]
    [InlineData("border-collapse: separate", "square | inside | url(a.png) | separate | 3px 4px")]
    [InlineData("border-spacing: 5px", "square | inside | url(a.png) | collapse | 5px")]
    // A keyword is for the one property, or for the three of the shorthand.
    [InlineData("list-style-type: initial; border-spacing: initial", "disc | inside | url(a.png) | collapse | 0px")]
    [InlineData("list-style-position: initial; list-style-image: initial; border-collapse: initial", "square | outside | none | separate | 3px 4px")]
    [InlineData("list-style-type: inherit; list-style-position: unset; list-style-image: revert; border-collapse: revert-layer; border-spacing: inherit", Inherited)]
    [InlineData("list-style-type: unset; list-style-position: revert; list-style-image: revert-layer; border-collapse: inherit; border-spacing: unset", Inherited)]
    [InlineData("list-style: initial", "disc | outside | none | collapse | 3px 4px")]
    [InlineData("list-style: inherit", Inherited)]
    [InlineData("list-style: unset", Inherited)]
    [InlineData("list-style: revert", Inherited)]
    [InlineData("list-style: revert-layer", Inherited)]
    // The shorthand resets what it leaves out, and that is not inherited then.
    [InlineData("list-style: disc", "disc | outside | none | collapse | 3px 4px")]
    [InlineData("list-style: outside", "disc | outside | none | collapse | 3px 4px")]
    [InlineData("list-style: none", "none | outside | none | collapse | 3px 4px")]
    [InlineData("list-style: circle inside", "circle | inside | none | collapse | 3px 4px")]
    [InlineData("list-style: none url(b.png)", "none | outside | url(b.png) | collapse | 3px 4px")]
    [InlineData("list-style: \"- \" inside", "\"- \" | inside | none | collapse | 3px 4px")]
    [InlineData("list-style-type: decimal; list-style: inside", "disc | inside | none | collapse | 3px 4px")]
    [InlineData("list-style: inside; list-style-type: decimal", "decimal | inside | none | collapse | 3px 4px")]
    [InlineData("list-style: circle; list-style-position: inherit", "circle | inside | none | collapse | 3px 4px")]
    [InlineData("list-style: var(--none, circle)", "circle | outside | none | collapse | 3px 4px")]
    [InlineData("list-style: circle; list-style: var(--none)", Inherited)]
    [InlineData("list-style: circle; list-style: var(--none, square circle)", Inherited)]
    [InlineData("list-style: var(--none, initial); border-spacing: var(--none, 5px)", "disc | outside | none | collapse | 5px")]
    [InlineData("all: initial", Initial)]
    [InlineData("all: inherit", Inherited)]
    [InlineData("all: unset", Inherited)]
    [InlineData("all: revert", Inherited)]
    [InlineData("all: revert-layer", Inherited)]
    [InlineData("list-style: circle; border-spacing: 5px; all: unset", Inherited)]
    [InlineData("all: initial; list-style: circle; border-collapse: collapse", "circle | outside | none | collapse | 0px")]
    [InlineData("all: initial; list-style: inherit; border-spacing: inherit", "square | inside | url(a.png) | separate | 3px 4px")]
    [InlineData("list-style: circle; border-collapse: collapse; all: initial", Initial)]
    // One that is dropped leaves what is declared before it, or what is inherited.
    [InlineData("list-style: square circle; border-collapse: bogus; border-spacing: 3%", Inherited)]
    [InlineData("list-style-position: bogus; list-style-image: bogus; -webkit-list-style: none; -moz-border-spacing: 5px", Inherited)]
    [InlineData("list-style: circle; list-style: none disc none; border-spacing: 5px; border-spacing: -1px", "circle | outside | none | collapse | 5px")]
    public void They_Are_Inherited(string own, string expected)
    {
        foreach (var place in Places)
        {
            foreach (var isInline in new[] { true, false })
            {
                var (element, engine) = Build(place, Around, own, isInline);
                Assert.Equal((place, expected), (place, Join(engine.GetComputedStyle(element).GetPropertyValue)));
                Assert.Equal((place, expected), (place, Join(property => engine.GetSparseComputedStyle(element)[property])));
                Assert.Equal((place, expected), (place, ForHtmlBridge(engine, element)));
                Assert.Equal((place, expected), (place, Rendered(engine, element, Inherited)));
            }
        }
    }

    /// <summary>
    /// With nothing declared further up a script gets the initial value. For HtmlBridge a property is absent, here
    /// <c>-</c>, that is set nowhere.
    /// </summary>
    [Theory]
    [InlineData("", Initial, "- | - | - | - | -")]
    [InlineData("list-style: square circle; border-collapse: bogus; border-spacing: 3%", Initial, "- | - | - | - | -")]
    [InlineData("all: unset", Initial, "- | - | - | - | -")]
    [InlineData("list-style-type: circle; border-spacing: 5px", "circle | outside | none | separate | 5px", "circle | - | - | - | 5px")]
    [InlineData("list-style: inside", "disc | inside | none | separate | 0px", "disc | inside | none | - | -")]
    [InlineData("list-style: var(--none, inside)", "disc | inside | none | separate | 0px", "disc | inside | none | - | -")]
    [InlineData("list-style: initial", Initial, "disc | outside | none | - | -")]
    [InlineData("border-collapse: initial", Initial, "- | - | - | separate | -")]
    public void What_Is_Set_Nowhere_Is_Absent_For_HtmlBridge(string own, string expected, string forHtmlBridge)
    {
        foreach (var place in Places.Where(static place => !place.Contains('=')))
        {
            foreach (var isInline in new[] { true, false })
            {
                var (element, engine) = Build(place, "", own, isInline);
                Assert.Equal((place, expected), (place, Join(engine.GetComputedStyle(element).GetPropertyValue)));
                Assert.Equal((place, forHtmlBridge), (place, ForHtmlBridge(engine, element)));
                Assert.Equal((place, expected), (place, Rendered(engine, element, Initial)));
            }
        }
    }

    /// <summary>HtmlBridge resolves the keyword itself, with the style that it has made of the parent's.</summary>
    [Fact]
    public void An_Inherit_Is_Left_To_HtmlBridge()
    {
        var (element, engine) = Build("div! p=", Around, "list-style: inherit; border-spacing: inherit", isInline: true);

        var sparse = engine.GetSparseComputedStyle(element, sparseInheritance: true);
        Assert.All(["list-style-type", "list-style-position", "list-style-image", "border-spacing"], property => Assert.Equal("inherit", sparse[property]));
        Assert.All(Properties, property => Assert.True(CssComputedDefaults.InitialValues.ContainsKey(property)));
    }

    /// <summary>
    /// A user-agent sheet gives each list a type, so that one in a menu without markers has some. HtmlBridge has no such
    /// sheet. It takes an item for one without a marker if the type is <c>none</c> and there is no image, and so it does
    /// not get the type that the list inherits, which a script does. The rest is inherited, as it is with the sheet.
    /// </summary>
    [Theory]
    [InlineData("ul")]
    [InlineData("ol")]
    [InlineData("menu")]
    [InlineData("dir")]
    public void A_List_In_A_List_Does_Not_Inherit_The_Type_For_HtmlBridge(string name)
    {
        Assert.Equal(("- | inside | none | - | -", "none"), Item("", ""));
        Assert.Equal(("circle | inside | none | - | -", "circle"), Item("", $"{name} {{ list-style-type: circle }}"));
        Assert.Equal(("square | inside | none | - | -", "square"), Item("list-style-type: square", ""));
        Assert.Equal(("none | inside | none | - | -", "none"), Item("list-style-type: unset", ""));

        // For the same reason an item needs the image as well as the type.
        Assert.Equal(("none | outside | url(a.png) | - | -", "none"), Item("list-style: none url(a.png)", ""));

        (string ForHtmlBridge, string TypeForScripts) Item(string own, string userAgent)
        {
            var (outerItem, engine) = Build("ul!", "list-style: none inside", "", isInline: true, name: "li");
            engine.AddStyleSheet(new CssParser().ParseStyleSheet(userAgent), CssOrigin.UserAgent);
            var list = Add(outerItem, name, own);
            var item = Add(list, "li");

            // What is in the list, or before its items, has the type that the list has.
            var forHtmlBridge = ForHtmlBridge(engine, list);
            Assert.Equal(forHtmlBridge, ForHtmlBridge(engine, item));
            Assert.Equal(forHtmlBridge, ForHtmlBridge(engine, list, "::before"));
            return (forHtmlBridge, engine.GetComputedStyle(item).GetPropertyValue("list-style-type"));
        }
    }

    /// <summary>
    /// The shorthand and its longhands compete in the cascade. The type of an <c>ol</c> comes from the user-agent sheet,
    /// and a shorthand of the author resets that too.
    /// </summary>
    [Theory]
    [InlineData("", "decimal | outside | none")]
    [InlineData("#list { list-style-position: inside }", "decimal | inside | none")]
    [InlineData("#list { list-style: none }", "none | outside | none")]
    [InlineData("#list { list-style: inside }", "disc | inside | none")]
    [InlineData("#list { list-style: revert }", "decimal | outside | none")]
    [InlineData("#list { list-style: unset }", "disc | outside | none")]
    [InlineData("#list#list { list-style-type: square } #list { list-style: none }", "square | outside | none")]
    [InlineData("#list { list-style: none } #list { list-style-type: square }", "square | outside | none")]
    [InlineData("#list { list-style-type: square !important; list-style: none inside }", "square | inside | none")]
    [InlineData("#list { list-style: none !important; list-style-type: square }", "none | outside | none")]
    [InlineData("@layer a { #list { list-style: circle inside } } #list { list-style-type: revert-layer }", "circle | inside | none")]
    [InlineData("@layer a { #list { list-style-type: circle } } #list { list-style: square inside; list-style: revert-layer }", "circle | outside | none")]
    [InlineData("#list { list-style: none } #item { list-style-type: square }", "square | outside | none")]
    [InlineData("#list { list-style: square inside } #item { list-style: initial }", "disc | outside | none")]
    [InlineData("#list { list-style: square inside } #item { list-style-position: initial }", "square | outside | none")]
    public void The_Shorthand_Competes_With_Its_Longhands(string author, string expected)
    {
        var (item, engine) = Build("ol", "", "", isInline: true, name: "li");
        item.Id = "item";
        ((DomElement)item.ParentNode!).Id = "list";
        engine.AddStyleSheet(new CssParser().ParseStyleSheet("ol { list-style-type: decimal }"), CssOrigin.UserAgent);
        engine.AddStyleSheet(new CssParser().ParseStyleSheet(author));

        expected += " | separate | 0px";
        Assert.Equal(expected, Join(engine.GetComputedStyle(item).GetPropertyValue));
        Assert.Equal(expected, Rendered(engine, item, Rendered(engine, (DomElement)item.ParentNode!, Initial)));
    }

    /// <summary>
    /// The renderer takes a <c>list-style</c> apart itself, and goes by the last name that it comes to. So it gets the
    /// shorthand if that says it all, or else the longhands, and never both. It gets those too for a function and a
    /// string, which it does not always read right. What is inherited it is not told.
    /// </summary>
    [Theory]
    [InlineData("list-style: square", "list-style: square")]
    [InlineData("list-style: none inside", "list-style: none inside")]
    [InlineData("list-style: square; list-style-type: square", "list-style: square")]
    [InlineData("list-style-type: circle; list-style: square", "list-style: square")]
    [InlineData("list-style: var(--none, square)", "list-style: square")]
    [InlineData("list-style: square; list-style-type: circle", "list-style-type: circle; list-style-position: outside; list-style-image: none")]
    [InlineData("list-style-type: circle !important; list-style: square", "list-style-type: circle; list-style-position: outside; list-style-image: none")]
    [InlineData("list-style: square; list-style-position: inherit", "list-style-type: square; list-style-image: none")]
    [InlineData("list-style: url(a.png)square", "list-style-type: square; list-style-position: outside; list-style-image: url(a.png)")]
    [InlineData("list-style: \"- \" inside", "list-style-type: \"- \"; list-style-position: inside; list-style-image: none")]
    [InlineData("list-style: initial", "list-style-type: disc; list-style-position: outside; list-style-image: none")]
    [InlineData("list-style-type: circle", "list-style-type: circle")]
    [InlineData("border-collapse: collapse; border-spacing: initial", "border-collapse: collapse; border-spacing: 0px")]
    [InlineData("list-style: inherit; border-collapse: unset; border-spacing: revert", "")]
    [InlineData("list-style: square; border-spacing: 5px; all: unset", "")]
    [InlineData("list-style-type: inherit; list-style-position: revert-layer; list-style-image: unset", "")]
    public void The_Renderer_Gets_The_Shorthand_Or_The_Longhands(string own, string expected)
    {
        var (element, engine) = Build("div! p", Around, own, isInline: true);

        var told = engine.GetCascadedStyle(element, includeInlineStyle: true);
        Assert.Equal(expected, string.Join("; ", new[] { "list-style" }.Concat(Properties).Where(told.ContainsKey).Select(name => $"{name}: {told[name]}")));
    }

    /// <summary>
    /// The renderer has the spacing in a table from a <c>cellspacing</c> as well, and that is not in the cascade. The one
    /// that the engine knows would be wrong for what is in such a table.
    /// </summary>
    [Theory]
    [InlineData("border-spacing: inherit")]
    [InlineData("border-spacing: unset")]
    [InlineData("all: inherit")]
    [InlineData("all: unset")]
    public void The_Renderer_Is_Not_Told_What_May_Come_From_An_Attribute(string own)
    {
        var (cell, engine) = Build("table tr", "", "", isInline: true, name: "td");
        ((DomElement)cell.ParentNode!.ParentNode!).SetAttribute("cellspacing", "5");
        engine.AddStyleSheet(new CssParser().ParseStyleSheet("table { border-spacing: 2px }"), CssOrigin.UserAgent);

        Assert.False(engine.GetCascadedStyle(Add(cell, "table", own), includeInlineStyle: true).ContainsKey("border-spacing"));

        // Nor is the root, which has nothing to inherit.
        var root = cell.OwnerDocument.DocumentElement!;
        root.SetAttribute("style", own);
        Assert.False(engine.GetCascadedStyle(root, includeInlineStyle: true).ContainsKey("border-spacing"));
    }

    /// <summary>
    /// The renderer puts a <c>cellspacing</c> of the element itself over what that inherits. So it is told of a spacing
    /// that the parent has by itself. A <c>revert-layer</c> goes back to the attribute.
    /// </summary>
    [Theory]
    [InlineData("border-spacing: 7px", "border-spacing: inherit", "7px")]
    [InlineData("border-spacing: 7px", "all: inherit", "7px")]
    [InlineData("border-spacing: 0px", "border-spacing: inherit", "0px")]
    [InlineData("border-spacing: 7px", "border-spacing: initial", "0px")]
    [InlineData("border-spacing: 7px", "border-spacing: revert-layer", null)]
    public void The_Renderer_Is_Told_What_Counts_Over_An_Attribute(string parents, string own, string? expected)
    {
        var (table, engine) = Build("div! p", Around, own, isInline: true, name: "table");
        table.SetAttribute("cellspacing", "5");
        ((DomElement)table.ParentNode!).SetAttribute("style", parents);

        Assert.Equal(expected, engine.GetCascadedStyle(table, includeInlineStyle: true).GetValueOrDefault("border-spacing"));
    }

    private static string Join(Func<string, string?> valueOf) =>
        string.Join(" | ", Properties.Select(property => valueOf(property) ?? "-"));

    /// <summary>What HtmlBridge gets, with an <c>inherit</c> as it resolves that where everything is inherited.</summary>
    private static string ForHtmlBridge(CssStyleEngine engine, DomElement element, string? pseudoElement = null)
    {
        var sparse = engine.GetSparseComputedStyle(element, pseudoElement, sparseInheritance: true);
        var inherited = Inherited.Split(" | ");
        return Join(property => sparse.GetValueOrDefault(property) is not "inherit" and var value
            ? value
            : inherited[Array.IndexOf(Properties, property)]);
    }

    /// <summary>
    /// What the renderer has: what it is told, where it takes a <c>list-style</c> apart, and else what it inherits.
    /// </summary>
    private static string Rendered(CssStyleEngine engine, DomElement element, string inherited)
    {
        var told = new Dictionary<string, string>(engine.GetCascadedStyle(element, includeInlineStyle: true));
        CssStyleEngine.ExpandShorthands(told);
        var values = inherited.Split(" | ");
        return Join(property => told.GetValueOrDefault(property, values[Array.IndexOf(Properties, property)]));
    }

    /// <summary>
    /// An element in one of the <see cref="Places"/> that has the declarations <paramref name="own"/>, in its
    /// <c>style</c> attribute or in a style sheet, and an engine with the sheets of all the trees.
    /// </summary>
    /// <param name="around">The style of what is marked with a <c>!</c>.</param>
    private static (DomElement Element, CssStyleEngine Engine) Build(
        string place, string around, string own, bool isInline, string name = "b")
    {
        var document = new DomDocument();
        var trees = new List<DomNode> { document };
        DomNode parent = Add(document, "html");
        foreach (var step in place.Split(' '))
        {
            if (step == "#")
                trees.Add(parent = ((DomElement)parent).AttachShadow(DomShadowRootMode.Open));
            else if (step == "<")
                parent = Assert.IsType<DomShadowRoot>(parent.GetRootNode()).Host!;
            else
                parent = Add(parent, step.TrimEnd('!', '='), step[^1] switch
                {
                    '!' => around,
                    '=' => "list-style: inherit; border-collapse: inherit; border-spacing: inherit",
                    _ => "",
                });
        }

        var element = Add(parent, name, isInline ? own : "");
        var engine = new CssStyleEngine();
        foreach (var tree in trees)
            engine.AddStyleSheet(new CssParser().ParseStyleSheet(isInline ? "" : $"{name} {{ {own} }}"), tree);

        return (element, engine);
    }

    private static DomElement Add(DomNode parent, string name, string style = "")
    {
        var element = (parent as DomDocument ?? parent.OwnerDocument!).CreateElement(name);
        if (style.Length > 0)
            element.SetAttribute("style", style);
        parent.AppendChild(element);
        return element;
    }
}
