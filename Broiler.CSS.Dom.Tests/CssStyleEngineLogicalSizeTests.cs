using Broiler.Dom;

namespace Broiler.CSS.Dom.Tests;

/// <summary>
/// The sizes in a style where a physical and a logical name meet. <c>width</c> and <c>inline-size</c> are one
/// property in a horizontal writing mode, and so are three more pairs.
/// <para>
/// REGRESSION GUARD: the physical name used to win, whatever the cascade said. The style of
/// <c>width: 300px; inline-size: 100px</c> had a width of 300px, and an inline size of 100px next to it.
/// </para>
/// </summary>
/// <remarks>The expected values are the ones Chromium 159 computes.</remarks>
public sealed class CssStyleEngineLogicalSizeTests
{
    /// <summary>The names that a size has, each pair with a writing mode in which they are the same one.</summary>
    private static readonly (string Physical, string Logical, string WritingMode)[] Pairs =
    [
        ("width", "inline-size", "horizontal-tb"),
        ("height", "block-size", "horizontal-tb"),
        ("height", "inline-size", "vertical-rl"),
        ("width", "block-size", "vertical-rl"),
    ];

    /// <summary>An element with the id and the class <c>x</c>, in a parent.</summary>
    private static (CssStyleEngine Engine, DomElement Element) Build(
        string css, string inline = "", string parent = "", string tag = "div")
    {
        var document = new DomDocument();
        var html = document.CreateElement("html");
        document.AppendChild(html);
        html.SetAttribute("style", parent);
        var element = document.CreateElement(tag);
        html.AppendChild(element);
        element.Id = "x";
        element.SetAttribute("class", "x");
        element.SetAttribute("style", inline);

        var engine = new CssStyleEngine();
        engine.AddStyleSheet(new CssParser().ParseStyleSheet(css));
        return (engine, element);
    }

    /// <summary>What HtmlBridge copies of a style for a script.</summary>
    private static IReadOnlyDictionary<string, string> Properties(CssComputedStyle style) =>
        style.Properties.ToDictionary(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Asserts the size of an element everywhere it is read: by a script, by the layout code of HtmlBridge, which
    /// has the sparse styles, and by the renderer. Both names have it. The renderer gets only what is declared,
    /// and only one of the names, as its own rule for two of them does not know which one wins.
    /// </summary>
    private static void AssertSize(
        string expected, CssStyleEngine engine, DomElement element, string physical, string logical)
    {
        foreach (var style in new[]
        {
            Properties(engine.GetComputedStyle(element)),
            engine.GetSparseComputedStyle(element),
            engine.GetSparseComputedStyle(element, sparseInheritance: true),
        })
        {
            Assert.Equal(expected, style[physical]);
            Assert.Equal(expected, style[logical]);
        }

        var cascaded = engine.GetCascadedStyle(element, includeInlineStyle: true);
        Assert.Equal(expected, cascaded.GetValueOrDefault(physical, "auto"));
        Assert.False(cascaded.ContainsKey(logical));
    }

    // Here `physical` and `logical` stand for each pair of names.
    [Theory]
    // By order.
    [InlineData("", "physical: 300px; logical: 100px", "100px")]
    [InlineData("", "logical: 100px; physical: 300px", "300px")]
    [InlineData(".x { physical: 300px } .x { logical: 100px }", "", "100px")]
    [InlineData(".x { logical: 100px } .x { physical: 300px }", "", "300px")]
    // By every other criterion of the cascade.
    [InlineData("#x { physical: 300px } .x { logical: 100px }", "", "300px")]
    [InlineData("#x { logical: 100px } .x { physical: 300px }", "", "100px")]
    [InlineData("#x { physical: 300px }", "logical: 100px", "100px")]
    [InlineData(".x { physical: 300px !important }", "logical: 100px", "300px")]
    [InlineData("@layer { #x { logical: 100px } } .x { physical: 300px }", "", "300px")]
    [InlineData("@scope (#x) { :scope { physical: 300px } } @scope (html) { .x { logical: 100px } }", "", "300px")]
    // Any valid value can win.
    [InlineData("", "physical: 300px; logical: auto", "auto")]
    [InlineData("", "logical: 100px; physical: auto", "auto")]
    [InlineData("", "physical: auto; logical: 100px", "100px")]
    [InlineData("", "physical: 300px; logical: 50%", "50%")]
    [InlineData("", "physical: 300px; logical: max-content", "max-content")]
    [InlineData("", "physical: 300px; logical: calc(50px + 50px)", "100px")]
    [InlineData("", "physical: 300px; logical: initial", "auto")]
    [InlineData("", "logical: 100px; physical: unset", "auto")]
    [InlineData("", "physical: 300px; logical: revert", "auto")]
    [InlineData("", "physical: 300px; logical: stretch", "stretch")]
    [InlineData("", "physical: 300px; logical: 0px", "0px")]
    // An invalid one cannot, and a size of 300px must not come to nothing by it.
    [InlineData("", "physical: 300px; logical: 100", "300px")]
    [InlineData("", "physical: 300px; logical: bogus", "300px")]
    [InlineData("", "physical: 300px; logical: none", "300px")]
    [InlineData("", "physical: 300px; logical: -5px", "300px")]
    [InlineData("", "physical: 300px; logical: 100xp", "300px")]
    [InlineData("", "physical: 300px; logical: 100px 100px", "300px")]
    [InlineData(".x { physical: 300px } .x { logical: -moz-available }", "", "300px")]
    // One name can roll back to the other.
    [InlineData("@layer { .x { logical: 100px } } .x { physical: revert-layer }", "", "100px")]
    [InlineData("@layer { .x { physical: 300px } } .x { logical: revert-layer }", "", "300px")]
    [InlineData("@layer { .x { physical: 300px } } .x { logical: 100px } .x { physical: revert-layer }", "", "300px")]
    // A variable has won by the time that it turns out to be invalid.
    [InlineData("", "--w: 100px; physical: 300px; logical: var(--w)", "100px")]
    [InlineData("", "--w: 100px; logical: var(--w); physical: 300px", "300px")]
    [InlineData("", "--w: 50px; physical: 300px; logical: calc(var(--w) * 2)", "100px")]
    [InlineData("", "physical: 300px; logical: var(--none)", "auto")]
    [InlineData("", "--w: 100; physical: 300px; logical: var(--w)", "auto")]
    [InlineData("", "--w: bogus; physical: 300px; logical: var(--w)", "auto")]
    [InlineData("", "--w: -5px; physical: 300px; logical: var(--w)", "auto")]
    public void The_Name_That_Wins_In_The_Cascade_Counts(string css, string inline, string expected)
    {
        foreach (var (physical, logical, writingMode) in Pairs)
        {
            string Named(string text) => text.Replace("physical", physical).Replace("logical", logical);

            var (engine, element) = Build(Named(css), $"writing-mode: {writingMode}; {Named(inline)}");
            AssertSize(expected, engine, element, physical, logical);

            // The writing mode can be the parent's as well.
            (engine, element) = Build(Named(css), Named(inline), $"writing-mode: {writingMode}");
            AssertSize(expected, engine, element, physical, logical);
        }
    }

    // In the other writing mode the same two names are different sizes, and both count.
    [Theory]
    [InlineData("vertical-rl", "width: 300px; inline-size: 100px", "300px", "100px")]
    [InlineData("vertical-rl", "inline-size: 100px; width: 300px", "300px", "100px")]
    [InlineData("vertical-lr", "height: 300px; block-size: 100px", "100px", "300px")]
    [InlineData("sideways-lr", "block-size: 100px; height: 300px", "100px", "300px")]
    [InlineData("horizontal-tb", "height: 300px; inline-size: 100px", "100px", "300px")]
    [InlineData("horizontal-tb", "width: 300px; block-size: 100px", "300px", "100px")]
    // With three or all four names.
    [InlineData("horizontal-tb", "width: 300px; inline-size: 100px; block-size: 50px", "100px", "50px")]
    [InlineData("vertical-rl", "width: 300px; inline-size: 100px; block-size: 50px", "50px", "100px")]
    [InlineData("vertical-rl", "inline-size: 100px; block-size: 50px; width: 300px; height: 200px", "300px", "200px")]
    public void Names_Of_Two_Sizes_Both_Count(string writingMode, string inline, string width, string height)
    {
        var (engine, element) = Build("", $"writing-mode: {writingMode}; {inline}");
        AssertSizes(width, height, engine, element, vertical: writingMode != "horizontal-tb");
    }

    /// <summary>
    /// Asserts both sizes of an element everywhere they are read. The renderer finds each by one name, in vertical
    /// text the logical one if that is declared alone.
    /// </summary>
    private static void AssertSizes(
        string width, string height, CssStyleEngine engine, DomElement element, bool vertical, string? pseudoElement = null)
    {
        var (sameAsWidth, sameAsHeight) = vertical ? ("block-size", "inline-size") : ("inline-size", "block-size");
        foreach (var style in new[]
        {
            Properties(engine.GetComputedStyle(element, pseudoElement: pseudoElement)),
            engine.GetSparseComputedStyle(element, pseudoElement),
        })
        {
            Assert.Equal((width, height), (style["width"], style["height"]));
            Assert.Equal((width, height), (style[sameAsWidth], style[sameAsHeight]));
        }

        var cascaded = engine.GetCascadedStyle(element, pseudoElement, includeInlineStyle: true);
        Assert.Equal((width, height), (ByOneName("width", sameAsWidth), ByOneName("height", sameAsHeight)));

        string ByOneName(string physical, string logical)
        {
            Assert.False(cascaded.ContainsKey(physical) && cascaded.ContainsKey(logical));
            return cascaded.GetValueOrDefault(physical) ?? cascaded.GetValueOrDefault(logical) ?? "auto";
        }
    }

    // `inherit` takes what the parent has on the same axis, and by its writing mode that can have the other name.
    [Theory]
    [InlineData("width: 300px; height: 200px", "inline-size: inherit", "300px", "auto")]
    [InlineData("width: 300px; height: 200px", "writing-mode: vertical-rl; inline-size: inherit", "auto", "200px")]
    [InlineData("width: 300px; height: 200px", "writing-mode: vertical-rl; block-size: inherit", "300px", "auto")]
    [InlineData("writing-mode: vertical-rl; width: 300px; height: 200px", "inline-size: inherit", "auto", "200px")]
    [InlineData("writing-mode: vertical-rl; width: 300px; height: 200px", "writing-mode: horizontal-tb; inline-size: inherit", "300px", "auto")]
    [InlineData("inline-size: 300px; block-size: 200px", "writing-mode: vertical-rl; inline-size: inherit", "auto", "200px")]
    [InlineData("width: 300px; height: 200px", "--size: inherit; inline-size: var(--size, inherit)", "300px", "auto")]
    // It competes like any other value.
    [InlineData("width: 300px; height: 200px", "width: 50px; inline-size: inherit", "300px", "auto")]
    [InlineData("width: 300px; height: 200px", "inline-size: inherit; width: 50px", "50px", "auto")]
    [InlineData("width: 300px; height: 200px", "writing-mode: vertical-rl; height: 50px; inline-size: inherit", "auto", "200px")]
    // What the parent has is what has won there, and without the keyword it is not inherited.
    [InlineData("inline-size: 300px; width: 100px", "inline-size: inherit", "100px", "auto")]
    [InlineData("width: 300px; inline-size: 100px", "", "auto", "auto")]
    public void Inherit_Takes_The_Size_On_The_Same_Axis(string parent, string inline, string width, string height)
    {
        var (engine, element) = Build("", inline, parent);
        var vertical = engine.GetComputedStyle(element).GetPropertyValue("writing-mode") != "horizontal-tb";
        AssertSizes(width, height, engine, element, vertical);

        // With sparse inheritance `inherit` stays, for HtmlBridge to resolve, by the name of the axis.
        var sparse = engine.GetSparseComputedStyle(element, sparseInheritance: true);
        var ofParent = engine.GetComputedStyle(element.ParentElement!);
        foreach (var (physical, expected) in new[] { ("width", width), ("height", height) })
        {
            Assert.Equal(expected, sparse[physical] == "inherit" ? ofParent.GetPropertyValue(physical) : sparse[physical]);
        }
    }

    // The renderer is told only what is declared, and that by the physical names. It has set the width and the
    // height of an <img> by its attributes before, and an `inline-size` or a `block-size: auto` would not replace
    // those. In vertical text a logical name that has no other next to it stays as it is.
    [Theory]
    [InlineData("width: 300px; height: 200px", "width: 300px; height: 200px")]
    [InlineData("inline-size: 300px; block-size: 200px", "width: 300px; height: 200px")]
    [InlineData("writing-mode: vertical-rl; inline-size: 300px", "inline-size: 300px")]
    [InlineData("width: 300px; block-size: 200px", "width: 300px; height: 200px")]
    [InlineData("width: 300px; inline-size: 100px; block-size: 200px", "width: 100px; height: 200px")]
    [InlineData("block-size: auto", "height: auto")]
    [InlineData("inline-size: 100px; width: bogus", "width: 100px")]
    [InlineData("width: bogus", "")]
    [InlineData("color: red", "")]
    public void The_Renderer_Gets_Only_What_Is_Declared(string inline, string expected)
    {
        var (engine, element) = Build("", inline);
        var cascaded = engine.GetCascadedStyle(element, includeInlineStyle: true);

        Assert.Equal(expected, string.Join("; ", new[] { "width", "height", "inline-size", "block-size" }
            .Where(cascaded.ContainsKey).Select(name => $"{name}: {cascaded[name]}")));
    }

    // Its cascade has the inline style only on request, and which name wins can be up to that.
    [Fact]
    public void The_Renderers_Cascade_Is_Merged_With_And_Without_The_Inline_Style()
    {
        var (engine, element) = Build(".x { inline-size: 100px; width: 300px }", "inline-size: 50px");

        Assert.Equal("300px", engine.GetCascadedStyle(element)["width"]);
        Assert.Equal("50px", engine.GetCascadedStyle(element, includeInlineStyle: true)["width"]);
    }

    // Who asks for what is declared finds it by both names, and by both what has won. HtmlBridge reads the width there.
    [Fact]
    public void Declared_Values_Keep_Both_Names()
    {
        var (engine, element) = Build(".x { width: 300px; inline-size: 100px }");
        var declared = engine.GetCascadedDeclaredValues(element);

        Assert.Equal(("100px", "100px"), (declared["width"], declared["inline-size"]));
    }

    // A pseudo-element has the writing mode of its element, or one of its own.
    [Theory]
    [InlineData("", "", "100px", "auto")]
    [InlineData("writing-mode: vertical-rl", "", "300px", "100px")]
    [InlineData("", "writing-mode: vertical-rl;", "300px", "100px")]
    [InlineData("writing-mode: vertical-rl", "writing-mode: horizontal-tb;", "100px", "auto")]
    [InlineData("", "--mode: vertical-rl; writing-mode: var(--mode);", "300px", "100px")]
    public void A_Pseudo_Element_Has_Its_Own_Sizes(string inline, string declarations, string width, string height)
    {
        var (engine, element) = Build($".x::before {{ {declarations} width: 300px; inline-size: 100px }}", inline);
        AssertSizes(width, height, engine, element, vertical: height != "auto", "::before");
    }

    // Browsers size a dialog by its logical names in their own sheet. The author's width wins over those.
    [Theory]
    [InlineData("", "fit-content")]
    [InlineData("width: 300px", "300px")]
    [InlineData("width: auto", "auto")]
    [InlineData("inline-size: 100px", "100px")]
    public void A_Size_From_The_User_Agent_Loses_By_Either_Name(string inline, string width)
    {
        var (engine, element) = Build("", inline, tag: "dialog");
        engine.AddStyleSheet(new CssParser().ParseStyleSheet(
            "dialog { inline-size: fit-content; block-size: fit-content }"), CssOrigin.UserAgent);

        var style = engine.GetComputedStyle(element);
        Assert.Equal((width, width), (style.GetPropertyValue("width"), style.GetPropertyValue("inline-size")));
        Assert.Equal("fit-content", style.GetPropertyValue("height"));
    }

    // The size of a form control stands in for `auto`, so it counts where that wins, and only there.
    [Theory]
    [InlineData("inline-size: 100px; width: auto", true)]
    [InlineData("width: 300px; inline-size: auto", true)]
    [InlineData("width: auto; inline-size: 100px", false)]
    [InlineData("inline-size: auto; width: 300px", false)]
    public void A_Form_Control_Has_Its_Own_Size_If_Auto_Wins(string inline, bool own)
    {
        var (engine, plain) = Build("", tag: "input");
        var ownWidth = engine.GetComputedStyle(plain).GetPropertyValue("width");
        Assert.NotEqual("auto", ownWidth);

        (engine, var element) = Build("", inline, tag: "input");
        var style = engine.GetComputedStyle(element);
        Assert.Equal(own, style.GetPropertyValue("width") == ownWidth);
        Assert.Equal(style.GetPropertyValue("width"), style.GetPropertyValue("inline-size"));
    }

    // A style is remembered, and the writing mode that it depends on can be that of an element further out.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Sizes_Follow_A_Change_Of_The_Inherited_Writing_Mode(bool byHost)
    {
        var (engine, element) = Build("", "width: 300px; inline-size: 100px");
        var parent = element.ParentElement!;
        var ofParent = "";
        engine.SetInlineStyleSource(e => ReferenceEquals(e, parent) ? ofParent : e.GetAttribute("style"));
        AssertSizes("100px", "auto", engine, element, vertical: false);

        Change("writing-mode: vertical-rl");
        AssertSizes("300px", "100px", engine, element, vertical: true);

        Change("color: red");
        AssertSizes("100px", "auto", engine, element, vertical: false);

        void Change(string style)
        {
            ofParent = style;
            if (byHost)
                engine.InvalidateComputedStyleCaches(new HashSet<DomElement> { parent, element });
            else
                parent.SetAttribute("style", style);
        }
    }

    // In quirks mode a size can go without a unit, and has none here, where Chromium has pixels. By its logical
    // name that is invalid, unless it comes out of a variable: it is read as the physical size by then.
    [Theory]
    [InlineData("inline-size: 50px; width: 100", "100", "auto")]
    [InlineData("width: 50px; inline-size: 100", "50px", "auto")]
    [InlineData("--w: 100; inline-size: 50px; width: var(--w)", "100", "auto")]
    [InlineData("--w: 100; width: 50px; inline-size: var(--w)", "100", "auto")]
    [InlineData("--w: 100; inline-size: var(--w); block-size: var(--w)", "100", "100")]
    [InlineData("--w: -100; inline-size: 50px; width: var(--w)", "auto", "auto")]
    public void A_Unit_Can_Be_Missing_In_Quirks_Mode(string inline, string width, string height)
    {
        CssDocumentMode.QuirksMode = true;
        try
        {
            var (engine, element) = Build("", inline);
            AssertSizes(width, height, engine, element, vertical: false);
        }
        finally
        {
            CssDocumentMode.QuirksMode = false;
        }
    }

    // To find the inherited writing mode can take a walk up to the root. Only where a logical name is declared is
    // it needed.
    [Theory]
    [InlineData("color: red", 0)]
    [InlineData("width: 300px; height: 200px", 0)]
    [InlineData("writing-mode: vertical-rl; width: 300px", 0)]
    [InlineData("inline-size: 300px; block-size: 200px", 1)]
    [InlineData("width: 300px; inline-size: 100px", 1)]
    [InlineData("width: 300px; block-size: 100px", 1)]
    [InlineData("inline-size: inherit", 1)]
    public void The_Writing_Mode_Is_Looked_For_Only_For_A_Logical_Name(string inline, int expected)
    {
        var (engine, element) = Build("", inline);
        engine.GetComputedStyle(element);
        engine.GetSparseComputedStyle(element);
        engine.GetCascadedStyle(element, includeInlineStyle: true);

        // The parent is the one element that is further out, and is asked once.
        Assert.Equal(expected, engine.FlowResolutionCount);
    }
}
