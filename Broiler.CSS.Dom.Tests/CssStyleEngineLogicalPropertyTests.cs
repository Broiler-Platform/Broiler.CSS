using Broiler.Dom;

namespace Broiler.CSS.Dom.Tests;

/// <summary>
/// Flow-relative properties (CSS Logical Properties 1). <c>margin-inline-start</c> is another name for the
/// margin at the side where the lines of an element start, so that what is declared for the two names competes
/// in the cascade.
/// <para>
/// REGRESSION GUARD: most of the longhands had no effect. The shorthands counted for text that runs from left to
/// right, whatever the direction of the element. Borders and sizes, which the renderer knows by these names, did
/// not compete with the physical ones.
/// </para>
/// </summary>
/// <remarks>The expected values are the ones Chromium computes.</remarks>
public sealed class CssStyleEngineLogicalPropertyTests
{
    private sealed record Page(CssStyleEngine Engine, DomElement Section, DomElement Div);

    private static Page Build(string css, string inline = "", string? sectionDir = null, string? divDir = null)
    {
        var document = new DomDocument();
        var html = document.CreateElement("html");
        document.AppendChild(html);
        var section = Add(html, "section", sectionDir);
        var div = Add(section, "div", divDir);
        if (inline.Length > 0)
            div.SetAttribute("style", inline);

        var engine = new CssStyleEngine();
        engine.AddStyleSheet(new CssParser().ParseStyleSheet(css));
        return new Page(engine, section, div);

        static DomElement Add(DomElement parent, string name, string? dir)
        {
            var element = parent.OwnerDocument.CreateElement(name);
            if (dir is not null)
                element.SetAttribute("dir", dir);
            parent.AppendChild(element);
            return element;
        }
    }

    /// <summary>
    /// The styles of an element or of its pseudo-element by who asks for them. The renderer takes what is not
    /// there for the initial value, and so does the layout code of HtmlBridge, which has the sparse style.
    /// </summary>
    private static (string Reader, IReadOnlyDictionary<string, string> Style)[] Styles(Page page, string? pseudoElement = null) =>
    [
        ("renderer", page.Engine.GetCascadedStyle(page.Div, pseudoElement, includeInlineStyle: true)),
        ("script", page.Engine.GetComputedStyle(page.Div, pseudoElement: pseudoElement).Properties
            .ToDictionary(static property => property.Key, static property => property.Value)),
        ("bridge", page.Engine.GetSparseComputedStyle(page.Div, pseudoElement, sparseInheritance: true)),
    ];

    /// <summary>The sides, with their margins, that have one: <c>left 5px</c>.</summary>
    private static string Margins(IReadOnlyDictionary<string, string> style) =>
        string.Join(", ", new[] { "top", "right", "bottom", "left" }
            .Where(side => style.GetValueOrDefault($"margin-{side}", "0px") != "0px")
            .Select(side => $"{side} {style[$"margin-{side}"]}"));

    private static void AssertMargins(string expected, Page page, string? pseudoElement = null) =>
        Assert.All(Styles(page, pseudoElement), entry =>
            Assert.Equal($"{entry.Reader}: {expected}", $"{entry.Reader}: {Margins(entry.Style)}"));

    [Theory]
    [InlineData("horizontal-tb", "ltr", "top", "bottom", "left", "right")]
    [InlineData("horizontal-tb", "rtl", "top", "bottom", "right", "left")]
    [InlineData("vertical-rl", "ltr", "right", "left", "top", "bottom")]
    [InlineData("vertical-rl", "rtl", "right", "left", "bottom", "top")]
    [InlineData("vertical-lr", "ltr", "left", "right", "top", "bottom")]
    [InlineData("vertical-lr", "rtl", "left", "right", "bottom", "top")]
    [InlineData("sideways-rl", "ltr", "right", "left", "top", "bottom")]
    [InlineData("sideways-rl", "rtl", "right", "left", "bottom", "top")]
    [InlineData("sideways-lr", "ltr", "left", "right", "bottom", "top")]
    [InlineData("sideways-lr", "rtl", "left", "right", "top", "bottom")]
    [InlineData("tb-rl", "ltr", "right", "left", "top", "bottom")]
    public void A_Side_Is_Where_The_Writing_Mode_And_The_Direction_Have_It(
        string writingMode, string direction, string blockStart, string blockEnd, string inlineStart, string inlineEnd)
    {
        string[] lengths = ["1px", "2px", "3px", "4px"];
        (string Logical, string Physical, string[] Values)[] properties =
        [
            ("margin-*", "margin-*", lengths),
            ("padding-*", "padding-*", lengths),
            ("inset-*", "*", lengths),
            ("scroll-margin-*", "scroll-margin-*", lengths),
            ("scroll-padding-*", "scroll-padding-*", lengths),
            ("border-*-width", "border-*-width", lengths),
            ("border-*-style", "border-*-style", ["solid", "dotted", "dashed", "double"]),
            ("border-*-color", "border-*-color", ["red", "lime", "blue", "teal"]),
        ];
        string[] edges = ["block-start", "block-end", "inline-start", "inline-end"];
        string[] sides = [blockStart, blockEnd, inlineStart, inlineEnd];

        foreach (var (logical, physical, values) in properties)
        {
            var declarations = edges.Select((edge, index) => $"{logical.Replace("*", edge)}: {values[index]};");
            var page = Build($"section {{ writing-mode: {writingMode}; direction: {direction}; }} div {{ {string.Concat(declarations)} }}");

            foreach (var (_, style) in Styles(page))
                Assert.Equal(values, sides.Select(side => style.GetValueOrDefault(physical.Replace("*", side))));

            // A script finds them by both names, and the renderer needs no other name than the physical one.
            var computed = page.Engine.GetComputedStyle(page.Div);
            Assert.Equal(values, edges.Select(edge => computed.GetPropertyValue(logical.Replace("*", edge))));
            var cascaded = page.Engine.GetCascadedStyle(page.Div);
            Assert.DoesNotContain(edges, edge => cascaded.ContainsKey(logical.Replace("*", edge)));
        }
    }

    [Theory]
    [InlineData("horizontal-tb", "width", "height")]
    [InlineData("vertical-rl", "height", "width")]
    [InlineData("vertical-lr", "height", "width")]
    [InlineData("sideways-lr", "height", "width")]
    public void A_Size_Is_On_The_Axis_That_The_Writing_Mode_Has_It_On(string writingMode, string inline, string block)
    {
        foreach (var bound in new[] { "", "min-", "max-", "contain-intrinsic-" })
        {
            var page = Build(
                $"section {{ writing-mode: {writingMode}; }} div {{ {bound}inline-size: 10px; {bound}block-size: 20px; }}");
            var computed = page.Engine.GetComputedStyle(page.Div);

            Assert.Equal("10px", computed.GetPropertyValue(bound + inline));
            Assert.Equal("20px", computed.GetPropertyValue(bound + block));
            Assert.Equal("10px", computed.GetPropertyValue(bound + "inline-size"));
            Assert.Equal("20px", computed.GetPropertyValue(bound + "block-size"));
        }
    }

    [Theory]
    [InlineData("horizontal-tb", "1px", "2px")]
    [InlineData("vertical-rl", "2px", "1px")]
    public void A_Script_Finds_Every_Size_By_Its_Flow_Relative_Name_Too(string writingMode, string inline, string block)
    {
        var page = Build($"section {{ writing-mode: {writingMode}; }} div {{ width: 1px; height: 2px; }}");
        var computed = page.Engine.GetComputedStyle(page.Div);

        Assert.Equal(inline, computed.GetPropertyValue("inline-size"));
        Assert.Equal(block, computed.GetPropertyValue("block-size"));
    }

    // The renderer lays out vertical text as horizontal text, which it then turns, and takes a width without a
    // height for both sizes. A size that is declared by its flow-relative name alone keeps that there, and it has
    // it right.
    [Theory]
    [InlineData("min-inline-size: 1px; max-width: 2px;", "max-width: 2px; min-width: 1px")]
    [InlineData("max-inline-size: 1px; block-size: auto;", "height: auto; max-width: 1px")]
    [InlineData("min-inline-size: 1px; min-width: 2px;", "min-width: 2px")]
    [InlineData("min-width: 2px; min-inline-size: 1px;", "min-width: 1px")]
    [InlineData("min-inline-size: 1px; min-width: bogus;", "min-width: 1px")]
    [InlineData("max-inline-size: 1px; max-width: calc(100%-10px);", "max-width: 1px")]
    [InlineData("writing-mode: vertical-rl; min-inline-size: 1px; min-width: 2px;", "min-inline-size: 1px; min-width: 2px")]
    [InlineData("writing-mode: vertical-rl; min-height: 2px; min-inline-size: 1px;", "min-height: 1px")]
    [InlineData("writing-mode: vertical-rl; max-block-size: 1px;", "max-block-size: 1px")]
    [InlineData("writing-mode: vertical-rl; contain-intrinsic-inline-size: auto 1px;", "contain-intrinsic-inline-size: auto 1px")]
    [InlineData("writing-mode: vertical-rl; block-size: inherit;", "block-size: 9px")]
    public void The_Renderer_Gets_A_Size_By_The_Name_It_Can_Do_With(string declarations, string expected)
    {
        var page = Build($"section {{ width: 9px; height: 8px; }} div {{ {declarations} }}");

        var sizes = page.Engine.GetCascadedStyle(page.Div)
            .Where(static property => property.Key != "writing-mode").OrderBy(static property => property.Key, StringComparer.Ordinal);

        Assert.Equal(expected, string.Join("; ", sizes.Select(static size => $"{size.Key}: {size.Value}")));
    }

    [Theory]
    // Of equal declarations the later one wins, whichever name it has.
    [InlineData("div { margin-left: 1px; margin-inline-start: 2px; }", "left 2px")]
    [InlineData("div { margin-inline-start: 2px; margin-left: 1px; }", "left 1px")]
    [InlineData("div { margin-inline-start: 2px; margin: 1px; }", "top 1px, right 1px, bottom 1px, left 1px")]
    [InlineData("div { margin: 1px; margin-inline: 2px 3px; }", "top 1px, right 3px, bottom 1px, left 2px")]
    [InlineData("div { margin-block: 1px; margin-top: 2px; }", "top 2px, bottom 1px")]
    [InlineData("div { margin-inline: 2px; margin-inline-start: 3px; }", "right 2px, left 3px")]
    [InlineData("div { margin-inline-start: 3px; margin-inline: 2px; }", "right 2px, left 2px")]
    [InlineData("div { MARGIN-Inline-START: 2px; }", "left 2px")]
    // The other criteria of the cascade come before that.
    [InlineData("section div { margin-inline-start: 2px; } div { margin-left: 1px; }", "left 2px")]
    [InlineData("section div { margin-left: 1px; } div { margin-inline-start: 2px; }", "left 1px")]
    [InlineData("div { margin-inline-start: 2px !important; margin-left: 1px; }", "left 2px")]
    [InlineData("div { margin-left: 1px !important; margin-inline-start: 2px; }", "left 1px")]
    [InlineData("@layer { section div { margin-inline-start: 2px; } } div { margin-left: 1px; }", "left 1px")]
    [InlineData("@layer { div { margin-inline-start: 2px !important; } } div { margin-left: 1px !important; }", "left 2px")]
    [InlineData("@layer { div { margin-inline-start: 2px; } } div { margin-left: revert-layer; }", "left 2px")]
    [InlineData("@layer { div { margin-left: 1px; } } div { margin-inline-start: revert-layer; }", "left 1px")]
    [InlineData("@layer { div { margin-inline: 2px 3px; } } div { margin-left: var(--none, revert-layer); }", "right 3px, left 2px")]
    [InlineData("@layer { div { --m: 2px 3px; margin-inline: var(--m); } } div { margin-left: var(--none, revert-layer); }", "right 3px, left 2px")]
    [InlineData("@layer { div { margin: 1px; } } div { margin-inline: var(--none, revert-layer); margin-top: 2px; }", "top 2px, right 1px, bottom 1px, left 1px")]
    // A value is checked, and one that is invalid once its var() is substituted is `unset`.
    [InlineData("div { margin-left: 1px; margin-inline-start: 5; }", "left 1px")]
    [InlineData("div { margin-left: 1px; margin-inline-start: none; }", "left 1px")]
    [InlineData("div { margin: 1px; margin-inline: 2px 3px 4px; }", "top 1px, right 1px, bottom 1px, left 1px")]
    [InlineData("div { margin-left: 1px; margin-inline-start: initial; }", "")]
    [InlineData("div { --m: none; margin-left: 1px; margin-inline-start: var(--m); }", "")]
    [InlineData("div { --m: 2px; margin-left: 1px; margin-inline-start: var(--m); }", "left 2px")]
    [InlineData("div { --m: 2px 3px; margin-left: 1px; margin-inline: var(--m); }", "right 3px, left 2px")]
    [InlineData("div { --m: 2px 3px; direction: rtl; margin-inline: var(--m); margin-left: 1px; }", "right 2px, left 1px")]
    [InlineData("div { margin: 1px; margin-inline: 2px var(--none); }", "top 1px, bottom 1px")]
    [InlineData("div { --m: red; margin: 1px; margin-inline: var(--m); }", "top 1px, bottom 1px")]
    public void Both_Names_Compete_In_The_Cascade(string css, string expected) =>
        AssertMargins(expected, Build(css));

    // In quirks mode a length can go without a unit, and has none here, where Chromium has pixels. By a flow-relative
    // name that is invalid, unless it comes out of a variable: a longhand is read as the physical one by then.
    [Theory]
    [InlineData("div { margin-left: 1px; margin-inline-start: 5; }", "left 1px")]
    [InlineData("div { margin-left: 1px; margin-inline: 5; }", "left 1px")]
    [InlineData("div { --m: 5; margin-left: 1px; margin-inline-start: var(--m); }", "left 5")]
    [InlineData("div { --m: -5; margin-left: 1px; margin-inline-start: var(--m); }", "left -5")]
    [InlineData("div { --m: 5; margin-left: 1px; margin-inline: var(--m); }", "")]
    public void A_Unit_Can_Be_Missing_In_Quirks_Mode(string css, string expected)
    {
        CssDocumentMode.QuirksMode = true;
        try
        {
            AssertMargins(expected, Build(css));
        }
        finally
        {
            CssDocumentMode.QuirksMode = false;
        }
    }

    // The parent can have its sides elsewhere.
    [Theory]
    [InlineData("section { margin: 1px 2px 3px 4px; } div { direction: rtl; margin-inline-start: inherit; }", "right 2px")]
    [InlineData("section { direction: rtl; margin-inline-start: 1px; } div { direction: ltr; margin-inline: inherit; }", "right 1px")]
    [InlineData("section { direction: rtl; margin-inline-start: 1px; } div { direction: ltr; margin-inline-start: inherit; }", "")]
    public void What_Is_Inherited_Is_The_Margin_Of_The_Same_Side(string css, string expected)
    {
        var page = Build(css);

        // HtmlBridge is given the keyword, by the name of the side.
        Assert.All(Styles(page)[..2], entry => Assert.Equal(expected, Margins(entry.Style)));
    }

    [Theory]
    [InlineData("div { margin-left: 1px; }", "margin-inline-start: 2px", "left 2px")]
    [InlineData("div { margin-inline-start: 2px !important; }", "margin-left: 1px", "left 2px")]
    [InlineData("div { margin-inline-start: 2px; }", "direction: rtl", "right 2px")]
    [InlineData("div { margin-inline-start: 2px; }", "WRITING-MODE: vertical-lr", "top 2px")]
    public void An_Inline_Style_Takes_Part(string css, string inline, string expected) =>
        AssertMargins(expected, Build(css, inline));

    // The renderer knows the two shorthands for an axis, and would put them over the longhands.
    [Theory]
    [InlineData("border: 1px solid red; border-inline-start: 2px dotted blue;", "2px dotted blue")]
    [InlineData("border-inline-start: 2px dotted blue; border: 1px solid red;", "1px solid red")]
    [InlineData("border-left: 1px solid red; border-inline: 2px dotted blue;", "2px dotted blue")]
    [InlineData("border-inline: 2px dotted blue; border-left-width: 1px;", "1px dotted blue")]
    [InlineData("border-left-width: 1px !important; border-inline: 2px dotted blue;", "1px dotted blue")]
    [InlineData("border: 1px solid red; border-inline-width: 2px 3px; border-inline-color: blue lime;", "2px solid blue")]
    [InlineData("border: 1px solid red; border-inline-style: dotted dotted dotted;", "1px solid red")]
    [InlineData("border: 1px solid red; border-inline-start-style: foo;", "1px solid red")]
    [InlineData("--b: 2px dotted blue; border-block: 1px solid red; border-inline-start: var(--b);", "2px dotted blue")]
    [InlineData("writing-mode: vertical-lr; border-inline: 1px solid red; border-block: 2px dotted blue;", "2px dotted blue")]
    public void A_Border_Is_What_Wins_For_Each_Of_Its_Parts(string declarations, string expected)
    {
        var page = Build($"div {{ {declarations} }}");

        Assert.All(Styles(page), entry => Assert.Equal(expected,
            string.Join(' ', new[] { "width", "style", "color" }.Select(part => entry.Style.GetValueOrDefault($"border-left-{part}")))));
        var cascaded = page.Engine.GetCascadedStyle(page.Div);
        Assert.False(cascaded.ContainsKey("border-inline"));
        Assert.False(cascaded.ContainsKey("border-block"));
    }

    [Theory]
    [InlineData("section { direction: rtl; }", "right")]
    [InlineData("html { direction: rtl; }", "right")]
    [InlineData("div { direction: rtl; }", "right")]
    [InlineData("div { DIRECTION: RTL; }", "right")]
    [InlineData("section { direction: rtl; } div { direction: ltr; }", "left")]
    [InlineData("section { direction: rtl; } div { direction: initial; }", "left")]
    [InlineData("section { direction: rtl; } div { direction: inherit; }", "right")]
    [InlineData("section { direction: rtl; } div { direction: unset; }", "right")]
    [InlineData("div { direction: rtl; direction: foo; }", "right")]
    [InlineData("@layer { div { direction: rtl; } } div { direction: revert-layer; }", "right")]
    [InlineData("@layer { div { direction: rtl; } } div { direction: var(--none, revert-layer); }", "right")]
    [InlineData("section { --d: rtl; } div { direction: var(--d); }", "right")]
    [InlineData("section { --d: ltr; } div { --d: rtl; direction: var(--d); }", "right")]
    [InlineData("section { direction: rtl; } div { direction: var(--none); }", "right")]
    [InlineData("section { writing-mode: vertical-rl; }", "top")]
    [InlineData("section { writing-mode: vertical-rl; direction: rtl; }", "bottom")]
    [InlineData("section { direction: rtl; } div { writing-mode: vertical-rl; }", "bottom")]
    [InlineData("section { writing-mode: vertical-rl; } div { writing-mode: horizontal-tb; }", "left")]
    [InlineData("section { writing-mode: vertical-rl; } div { writing-mode: initial; }", "left")]
    [InlineData("section { writing-mode: vertical-rl; } div { writing-mode: foo; }", "top")]
    public void The_Flow_Is_Declared_Or_Inherited(string css, string side) =>
        AssertMargins($"{side} 5px", Build(css + " div { margin-inline-start: 5px; }"));

    // The attribute counts where the cascade has no direction. HtmlBridge has no user-agent sheet that says so.
    [Theory]
    [InlineData("rtl", null, "", "right")]
    [InlineData("RTL", null, "", "right")]
    [InlineData(" rtl ", null, "", "left")]
    [InlineData(null, "rtl", "", "right")]
    [InlineData("rtl", "ltr", "", "left")]
    [InlineData("rtl", "foo", "", "right")]
    [InlineData("rtl", "", "", "right")]
    [InlineData("rtl", null, "section { direction: ltr; }", "left")]
    [InlineData(null, "rtl", "div { direction: ltr; }", "left")]
    [InlineData(null, "rtl", "div { direction: inherit; }", "left")]
    [InlineData(null, "rtl", "div { direction: var(--none); }", "left")]
    [InlineData(null, "rtl", "div { direction: revert-layer; }", "right")]
    [InlineData(null, "rtl", "div { direction: foo; }", "right")]
    [InlineData(null, "rtl", "div { writing-mode: vertical-rl; }", "bottom")]
    public void The_Dir_Attribute_Is_A_Direction(string? sectionDir, string? divDir, string css, string side) =>
        AssertMargins($"{side} 5px", Build(css + " div { margin-inline-start: 5px; }", "", sectionDir, divDir));

    [Theory]
    [InlineData("div { direction: rtl; }", null, "right")]
    [InlineData("div { direction: rtl; } div::before { direction: ltr; }", null, "left")]
    [InlineData("div::before { direction: rtl; }", null, "right")]
    [InlineData("div { --d: ltr; } div::before { --d: rtl; direction: var(--d); }", null, "right")]
    [InlineData("", "rtl", "right")]
    [InlineData("div { direction: ltr; }", "rtl", "left")]
    [InlineData("div::before { direction: ltr; }", "rtl", "left")]
    public void A_Pseudo_Element_Inherits_The_Flow_Of_Its_Element(string css, string? dir, string side) =>
        AssertMargins($"{side} 5px", Build(css + " div::before { margin-inline-start: 5px; }", divDir: dir), "::before");

    // HtmlBridge asks for what the sheets declare, and puts the inline style over it itself. The inline style
    // still has a say in where the sides are.
    [Theory]
    [InlineData("", "margin-inline-start: 5px; margin-left: 5px")]
    [InlineData("direction: rtl", "margin-inline-start: 5px; margin-right: 5px")]
    [InlineData("margin-left: 1px", "margin-inline-start: 5px; margin-left: 5px")]
    public void What_The_Sheets_Declare_Has_Both_Names(string inline, string expected)
    {
        var page = Build("div { margin-inline-start: 5px; }", inline);

        var declared = page.Engine.GetCascadedDeclaredValues(page.Div).OrderBy(static property => property.Key, StringComparer.Ordinal);

        Assert.Equal(expected, string.Join("; ", declared.Select(static property => $"{property.Key}: {property.Value}")));
    }

    [Fact]
    public void A_Script_Finds_By_Both_Names_What_Has_Won()
    {
        var page = Build(
            "div { direction: rtl; margin: 1px; margin-inline-start: 2px; margin-inline-end: 3px; margin-left: 4px; }");
        var computed = page.Engine.GetComputedStyle(page.Div);

        Assert.Equal("2px", computed.GetPropertyValue("margin-right"));
        Assert.Equal("2px", computed.GetPropertyValue("margin-inline-start"));
        Assert.Equal("4px", computed.GetPropertyValue("margin-left"));
        Assert.Equal("4px", computed.GetPropertyValue("margin-inline-end"));
    }

    [Fact]
    public void A_Change_Of_The_Direction_Further_Up_Is_Followed()
    {
        var page = Build("div { margin-inline-start: 5px; }");
        AssertMargins("left 5px", page);

        page.Section.SetAttribute("dir", "rtl");
        AssertMargins("right 5px", page);

        page.Section.SetAttribute("style", "writing-mode: vertical-rl");
        AssertMargins("bottom 5px", page);

        page.Section.RemoveAttribute("dir");
        AssertMargins("top 5px", page);
    }

    // A host that knows how far a change reaches names the elements, and the engine keeps the rest.
    [Fact]
    public void A_Change_That_The_Host_Tells_Of_Is_Followed()
    {
        var page = Build("div { margin-inline-start: 5px; }");
        var direction = "ltr";
        page.Engine.SetInlineStyleSource(element => element == page.Section ? $"direction: {direction}" : null);
        AssertMargins("left 5px", page);

        direction = "rtl";
        page.Engine.InvalidateComputedStyleCaches(new HashSet<DomElement> { page.Section, page.Div });

        AssertMargins("right 5px", page);
    }

    // The flow is looked for up to the root, but each element is asked once, and in a list and not on the stack.
    [Theory]
    [InlineData("div { margin-inline-start: 5px; }")]
    [InlineData("div { margin-inline-start: 5px; } section { direction: rtl; }")]
    public void Each_Element_Is_Asked_For_Its_Flow_Once(string css)
    {
        const int Depth = 3000;
        var page = Build(css);
        var innermost = page.Div;
        for (var level = 1; level < Depth; level++)
        {
            var child = page.Div.OwnerDocument.CreateElement("div");
            innermost.AppendChild(child);
            innermost = child;
        }

        var side = css.Contains("rtl") ? "margin-right" : "margin-left";
        for (var element = innermost; element != page.Section; element = element.ParentElement!)
            Assert.Equal("5px", page.Engine.GetCascadedDeclaredValues(element)[side]);

        // Every one but the innermost has a child that inherits its flow.
        Assert.Equal(Depth + 1, page.Engine.FlowResolutionCount);
    }
}
