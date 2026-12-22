using Broiler.Dom;

namespace Broiler.CSS.Dom.Tests;

/// <summary>
/// What draws the markers of a list and the borders of a table is inherited, and <c>list-style</c> sets three of it.
/// <para>
/// REGRESSION GUARD: the engine inherited none of it and did not know what <c>list-style</c> stands for. An item in a
/// list with <c>list-style: none</c> had the marker <c>disc</c>, and so had the list itself. A cell in a table with
/// collapsed borders had separate ones.
/// </para>
/// </summary>
/// <remarks>The expected values are the ones Chromium 159 computes, but where a test is about a host without the style sheet of a browser.</remarks>
public sealed class CssStyleEngineListAndTableTests
{
    private const string Image = "url(\"http://x.test/a.png\")";

    private static readonly string[] Longhands = ["list-style-type", "list-style-position", "list-style-image"];

    /// <summary>
    /// A declaration for one of the properties on <c>#p</c>, and what <c>#i</c> in it has then, for each keyword that it can
    /// have itself, and for a value that is dropped.
    /// </summary>
    [Theory]
    [InlineData("list-style-type", "square")]
    [InlineData("list-style-type", "none")]
    [InlineData("list-style-position", "inside")]
    [InlineData("list-style-image", Image)]
    [InlineData("border-collapse", "collapse")]
    [InlineData("border-spacing", "3px 4px")]
    public void A_Child_Has_The_Value_Of_Its_Parent(string property, string value)
    {
        var initial = CssComputedDefaults.InitialValues[property];
        foreach (var (own, expected) in new[]
        {
            ("", value), ("inherit", value), ("unset", value), ("revert", value), ("revert-layer", value), ("initial", initial),
            ("5%", value), ("var(--none)", value), ("var(--none, initial)", initial),
        })
        {
            var declaration = own.Length == 0 ? "" : $"{property}: {own}";
            Assert.Equal((own, expected), (own, StyleOf([property], $"#p {{ {property}: {value} }} #i {{ {declaration} }}")));

            // The element is also further down, at the top of a shadow tree, and in a slot that is in something with the value.
            foreach (var place in new[] { "deep", "shadow", "slot" })
            {
                var (element, engine) = Place(place, $"{property}: {value}", declaration);
                Assert.Equal((place, own, expected), (place, own, engine.GetComputedStyle(element).GetPropertyValue(property)));

                // An `inherit` stays, for HtmlBridge to resolve.
                var sparse = engine.GetSparseComputedStyle(element, sparseInheritance: true)[property];
                Assert.Equal((place, own, expected), (place, own, sparse == "inherit" ? value : sparse));
            }
        }

        Assert.Equal(value, StyleOf([property], $"#p {{ {property}: {value} }} #i {{ all: unset }}"));
        Assert.Equal(initial, StyleOf([property], $"#p {{ {property}: {value} }} #i {{ all: initial }}"));
    }

    /// <summary>The marker, its position and its image, which <c>#p</c> has from <c>list-style</c>, and what is in it too.</summary>
    [Theory]
    [InlineData("none", "none outside none")]
    [InlineData("square", "square outside none")]
    [InlineData("inside", "disc inside none")]
    [InlineData("INSIDE lower-roman", "lower-roman inside none")]
    [InlineData(Image, "disc outside " + Image)]
    [InlineData("inside " + Image + " square", "square inside " + Image)]
    // `none` is for the marker or for the image, whichever the rest leaves open.
    [InlineData("none disc", "disc outside none")]
    [InlineData("none " + Image, "none outside " + Image)]
    [InlineData("inside none", "none inside none")]
    [InlineData("none none", "none outside none")]
    // A marker can be a string, which needs no space next to it, and any name, as an @counter-style can have it.
    [InlineData("\"- \" inside", "\"- \" inside none")]
    [InlineData("inside\"- \"", "\"- \" inside none")]
    [InlineData("my-style inside", "my-style inside none")]
    [InlineData("inside symbols(\"*\")", "symbols(\"*\") inside none")]
    [InlineData("inside outside", "outside inside none")]
    // Those that are invalid are dropped.
    [InlineData("square circle", "circle inside none")]
    [InlineData("none none disc", "circle inside none")]
    [InlineData("square, inside", "circle inside none")]
    [InlineData("5px", "circle inside none")]
    public void List_Style_Sets_All_Three(string value, string expected)
    {
        var css = $"#p {{ list-style: circle inside }} #p {{ list-style: {value} }}";

        Assert.Equal(expected, StyleOf(Longhands, css, "p"));
        Assert.Equal(expected, StyleOf(Longhands, css));
    }

    /// <summary>
    /// It competes with the longhands for each of them. The renderer takes it apart by itself, and overrides with it what
    /// it was given before.
    /// </summary>
    [Theory]
    [InlineData("#i { list-style-type: square; list-style: inside }", "disc inside none")]
    [InlineData("#i { list-style: inside; list-style-type: square }", "square inside none")]
    [InlineData("#i { list-style-type: square !important; list-style: none inside }", "square inside none")]
    [InlineData("#i#i { list-style-type: square } #i { list-style: none }", "square outside none")]
    [InlineData("#i#i { list-style: none } #i { list-style-type: square }", "none outside none")]
    // A sheet that takes the markers away, and one that brings them back.
    [InlineData("#p, #i { list-style: circle } * { list-style: none } #i { list-style-type: decimal }", "decimal outside none")]
    [InlineData("@layer a { #i { list-style: square inside } } #i { list-style: none; list-style-type: revert-layer }", "square outside none")]
    [InlineData("#p { list-style: square inside } #i { list-style: none; list-style-position: unset }", "none inside none")]
    [InlineData("#p { list-style: square inside } #i { list-style: none; list-style-type: inherit }", "square outside none")]
    // A keyword is for all three, whatever the parent declares them with.
    [InlineData("#p { list-style-type: square; list-style-position: inside } #i { list-style: none; list-style: inherit }", "square inside none")]
    [InlineData("#p { list-style: square inside } #i { list-style: none; list-style: unset }", "square inside none")]
    [InlineData("#p { list-style: square inside } #i { list-style: none; list-style: initial }", "disc outside none")]
    [InlineData("#p { list-style: square inside } #i { all: initial; list-style-position: inside }", "disc inside none")]
    // With a variable it is taken apart when that is known, and what does not fit is unset.
    [InlineData("#i { --v: square inside; list-style: var(--v) }", "square inside none")]
    [InlineData("#i { --v: square; list-style-type: circle; list-style: var(--v) inside }", "square inside none")]
    [InlineData("#i { list-style: var(--none, none); list-style-position: inside }", "none inside none")]
    [InlineData("#p { list-style: circle inside } #i { list-style: none; list-style: var(--none) }", "circle inside none")]
    [InlineData("#p { list-style: circle inside } #i { --v: square circle; list-style: none; list-style: var(--v) }", "circle inside none")]
    public void List_Style_Competes_For_Each_Of_Them(string css, string expected) =>
        Assert.Equal(expected, StyleOf(Longhands, css));

    /// <summary>The renderer gets the shorthand alone, or the longhands alone when it would come to something else.</summary>
    [Fact]
    public void The_Renderer_Gets_List_Style_Or_Its_Longhands()
    {
        var (element, engine) = Build("#i { list-style: none inside }");
        Assert.Equal(["list-style"], engine.GetCascadedStyle(element).Keys);

        (element, engine) = Build("#i#i { list-style-type: square } #i { list-style: none inside }");
        Assert.Equal(Longhands.Order(), engine.GetCascadedStyle(element).Keys.Order());
    }

    /// <summary>The renderer splits the shorthand at white space, which a style sheet can leave out.</summary>
    [Theory]
    [InlineData("list-style: url(a.png)inside\"- \"")]
    [InlineData("--v: url(a.png)inside\"- \"; list-style: var(--v)")]
    public void The_Renderer_Gets_The_Parts_Of_List_Style_Apart(string declarations)
    {
        var (element, engine) = Build($"#i {{ {declarations} }}");

        Assert.Equal("url(a.png) inside \"- \"", engine.GetCascadedStyle(element)["list-style"]);
    }

    /// <summary>
    /// The style sheet of a browser sets how the borders of a table are drawn, and the marker of a list. So these do not have
    /// it from what they are in, but when they are told to. A host may have no such sheet: then it is initial.
    /// </summary>
    [Theory]
    [InlineData("table", "border-collapse", "separate")]
    [InlineData("table", "border-spacing", "0px")]
    [InlineData("ul", "list-style-type", "disc")]
    [InlineData("ol", "list-style-type", "disc")]
    [InlineData("menu", "list-style-type", "disc")]
    [InlineData("dir", "list-style-type", "disc")]
    public void A_Table_And_A_List_Do_Not_Have_It_From_Outside(string tag, string property, string initial)
    {
        const string Around = "#p { border-collapse: collapse; border-spacing: 3px 4px; list-style: square inside } ";
        const string Browser = "table { border-collapse: separate; border-spacing: 2px } ul, menu, dir { list-style-type: disc } ol { list-style-type: decimal }";
        var outer = property switch { "border-collapse" => "collapse", "border-spacing" => "3px 4px", _ => "square" };
        var browsers = property == "border-spacing" ? "2px" : tag == "ol" ? "decimal" : initial;
        foreach (var (own, isTold) in new[]
        {
            ("", false), ($"{property}: inherit", true), ($"{property}: unset", true), ($"{property}: revert", false), ($"{property}: revert-layer", false),
            ("all: inherit", true), ("all: unset", true), ("all: revert", false), ($"{property}: var(--none)", true), ($"{property}: 5%", false),
            ($"all: inherit; {property}: revert", false), ($"all: revert; {property}: inherit", true), ($"{property}: revert; all: unset", true),
        })
        {
            var css = $"{Around} #i {{ {own} }}";
            foreach (var name in new[] { "i", "c" })
            {
                // For a script and for HtmlBridge. The renderer has a sheet that says it.
                var (element, engine) = Build(css, name, tag);
                Assert.Equal((own, name, isTold ? outer : initial), (own, name, engine.GetComputedStyle(element).GetPropertyValue(property)));
                Assert.Equal((own, name, isTold ? outer : null), (own, name, ForHtmlBridge(engine, element, property)));
            }

            Assert.Equal((own, isTold ? outer : browsers), (own, StyleOf([property], css, "c", tag, Browser)));
        }

        // It has everything else from there.
        Assert.Equal(tag == "table" ? "square inside none" : "disc inside none", ScriptStyleOf(Longhands, Around, "i", tag));
    }

    /// <summary>This is about the elements of HTML by these names. How another one is displayed does not matter.</summary>
    [Fact]
    public void Only_Those_Of_Html_Are_Reset()
    {
        const string Css = "#p, #i::before { border-collapse: collapse } #i { display: table }";
        var (element, engine) = Build(Css);
        Assert.Equal("collapse", engine.GetComputedStyle(element).GetPropertyValue("border-collapse"));

        (element, engine) = Build(Css, "i", "table", DomNamespaces.Svg);
        Assert.Equal("collapse", engine.GetComputedStyle(element).GetPropertyValue("border-collapse"));

        // A pseudo-element of a table has it from the table.
        (element, engine) = Build("#i { border-collapse: collapse }", "i", "table");
        Assert.Equal("collapse", engine.GetComputedStyle(element, pseudoElement: "::before").GetPropertyValue("border-collapse"));
    }

    /// <summary>
    /// The <paramref name="properties"/> of an element, separated by spaces. A script, HtmlBridge and the renderer have to have
    /// the same.
    /// </summary>
    private static string StyleOf(string[] properties, string css, string id = "i", string tag = "div", string browser = "")
    {
        var (element, engine) = Build(css, id, tag, browser: browser);
        var box = BoxOf(engine, element);
        return Assert.Single(new Func<string, string>[]
        {
            property => engine.GetComputedStyle(element).GetPropertyValue(property),
            property => ForHtmlBridge(engine, element, property) ?? CssComputedDefaults.InitialValues[property],
            property => box[property],
        }.Select(valueOf => string.Join(' ', properties.Select(valueOf))).Distinct());
    }

    private static string ScriptStyleOf(string[] properties, string css, string id, string tag)
    {
        var (element, engine) = Build(css, id, tag);
        return string.Join(' ', properties.Select(engine.GetComputedStyle(element).GetPropertyValue));
    }

    /// <summary>What HtmlBridge has, which resolves an <c>inherit</c> itself, or null where the property is absent.</summary>
    private static string? ForHtmlBridge(CssStyleEngine engine, DomElement element, string property)
    {
        var value = engine.GetSparseComputedStyle(element, sparseInheritance: true).GetValueOrDefault(property);
        if (value != "inherit")
            return value;

        return element.ParentElement is { } parent && ForHtmlBridge(engine, parent, property) is { } inherited
            ? inherited
            : CssComputedDefaults.InitialValues[property];
    }

    /// <summary>
    /// What the renderer has: all of the parent's, and over it what it is given, one after the other. It takes a
    /// <c>list-style</c> apart when it comes to it.
    /// </summary>
    private static Dictionary<string, string> BoxOf(CssStyleEngine engine, DomElement element)
    {
        var box = element.ParentElement is { } parent
            ? BoxOf(engine, parent)
            : new Dictionary<string, string>(CssComputedDefaults.InitialValues, StringComparer.OrdinalIgnoreCase);
        foreach (var (name, value) in engine.GetCascadedStyle(element, includeInlineStyle: true))
        {
            var given = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { [name] = value };
            CssStyleEngine.ExpandShorthands(given);
            foreach (var (longhand, its) in given)
                box[longhand] = its;
        }

        return box;
    }

    /// <summary>
    /// The element <paramref name="id"/> of a page with a <c>&lt;div id=p&gt;</c>, a <paramref name="tag"/> <c>#i</c> in it and a
    /// <c>&lt;div id=c&gt;</c> in that.
    /// </summary>
    private static (DomElement Element, CssStyleEngine Engine) Build(
        string css, string id = "i", string tag = "div", string? ns = null, string browser = "")
    {
        var document = new DomDocument();
        var parent = Add(Add(document, "html"), "div", "p");
        var element = Add(parent, tag, "i", ns: ns);
        var child = Add(element, "div", "c");
        var engine = new CssStyleEngine();
        engine.AddStyleSheet(new CssParser().ParseStyleSheet(browser), CssOrigin.UserAgent);
        engine.AddStyleSheet(new CssParser().ParseStyleSheet(css));
        return (id switch { "p" => parent, "c" => child, _ => element }, engine);
    }

    /// <summary>An element in a tree in which it has the style <paramref name="around"/> to inherit, and the engine for it.</summary>
    private static (DomElement Element, CssStyleEngine Engine) Place(string place, string around, string own)
    {
        var document = new DomDocument();
        var html = Add(document, "html");
        var engine = new CssStyleEngine();
        engine.AddStyleSheet(new CssParser().ParseStyleSheet(""), document);
        if (place == "deep")
            return (Add(Add(Add(html, "div", style: around), "p"), "b", style: own), engine);

        var host = Add(html, "x-c", style: place == "shadow" ? around : "");
        var tree = host.AttachShadow(DomShadowRootMode.Open);
        engine.AddStyleSheet(new CssParser().ParseStyleSheet(""), tree);
        if (place == "slot")
            Add(Add(tree, "div", style: around), "slot");
        return (Add(place == "slot" ? host : tree, "b", style: own), engine);
    }

    private static DomElement Add(DomNode parent, string name, string? id = null, string style = "", string? ns = null)
    {
        var document = parent as DomDocument ?? parent.OwnerDocument!;
        var element = ns is null ? document.CreateElement(name) : document.CreateElementNS(ns, name);
        if (id is not null)
            element.Id = id;
        if (style.Length > 0)
            element.SetAttribute("style", style);
        parent.AppendChild(element);
        return element;
    }
}
