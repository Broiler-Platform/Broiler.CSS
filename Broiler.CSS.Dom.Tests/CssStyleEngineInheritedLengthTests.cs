using Broiler.Dom;

namespace Broiler.CSS.Dom.Tests;

/// <summary>
/// A length in em that is inherited is of the font size of the element that declares it, and not of each that inherits
/// it. The styles are those of a <c>&lt;div id="t"&gt;</c>, which declares it, in a <c>&lt;section id="p"&gt;</c> and
/// of a <c>&lt;b id="c"&gt;</c> inside, and the expected values are Chromium's.
/// </summary>
public sealed class CssStyleEngineInheritedLengthTests
{
    [Theory]
    [InlineData("line-height", "1.5em", "18px")]
    [InlineData("line-height", "150%", "18px")]
    [InlineData("line-height", ".75EM", "9px")]
    [InlineData("line-height", "calc(1em + 4px)", "16px")]
    [InlineData("line-height", "calc(100% + 2px)", "14px")]
    [InlineData("line-height", "max(1.5em, 20px)", "20px")]
    [InlineData("text-indent", "2em", "24px")]
    [InlineData("text-indent", "-1em", "-12px")]
    [InlineData("text-indent", "calc(10% + 1em)", "calc(10% + 12px)")]
    [InlineData("letter-spacing", ".1em", "1.2px")]
    [InlineData("word-spacing", "0.5em", "6px")]
    [InlineData("text-shadow", "0 .1em .5em red, 1em -2em lemonchiffon", "0 1.2px 6px red, 12px -24px lemonchiffon")]
    [InlineData("border-spacing", "1em", "12px")]
    [InlineData("border-spacing", ".5em calc(1em + 1px)", "6px 13px")]
    public void A_Length_In_Em_Is_Inherited_As_What_It_Comes_To(string property, string value, string expected) =>
        AssertInherited(property, expected, $"#p {{ font-size: 20px }} #t {{ font-size: 12px; {property}: {value} }} #c {{ font-size: 30px }}");

    [Theory]
    [InlineData("line-height", "1.5")]
    [InlineData("line-height", "normal")]
    [InlineData("line-height", "18px")]
    [InlineData("line-height", "1.5rem")]
    [InlineData("line-height", "5vw")]
    [InlineData("text-indent", "10%")]
    [InlineData("text-shadow", "1px 1px lemonchiffon")]
    [InlineData("line-height", "1e999em")]
    // It takes the font to know these, so each element still has its own.
    [InlineData("line-height", "3ex")]
    [InlineData("text-indent", "4ch")]
    public void Other_Values_Are_Inherited_As_They_Are_Written(string property, string value) =>
        AssertInherited(property, value, $"#p {{ font-size: 20px }} #t {{ font-size: 12px; {property}: {value} }} #c {{ font-size: 30px }}");

    [Theory]
    [InlineData("", "24px")]
    [InlineData("#p { font-size: 20px }", "30px")]
    [InlineData("#p { font-size: 20px } #t { font-size: 1.2em }", "36px")]
    [InlineData("#p { font-size: 20px } #t { font-size: 80% }", "24px")]
    [InlineData("#p { font-size: 20px } #t { font-size: larger }", "36px")]
    [InlineData("#p { font-size: small }", "19.5px")]
    [InlineData("#p { font-size: small } #t { font-size: 2em }", "39px")]
    [InlineData("#p { font-size: 9pt }", "18px")]
    [InlineData("#p { font: 12px serif }", "18px")]
    [InlineData("#p { --s: 12px } #t { font-size: var(--s) }", "18px")]
    [InlineData("#p { font-size: attr(data-size type(<length>), 12px) }", "18px")]
    [InlineData("html { font-size: 10px } #t { font-size: 1.4rem }", "21px")]
    [InlineData("html { font-size: 62.5% } #p { font-size: 1.4rem }", "21px")]
    [InlineData("#p { font-size: 2vw }", "30px")]
    [InlineData("body { font-size: 12px } #p { font-size: inherit }", "18px")]
    [InlineData("body { font-size: 12px } #p { all: unset }", "18px")]
    [InlineData("body { font-size: 12px } #p { all: initial }", "24px")]
    public void It_Is_Of_The_Font_Size_Of_The_Element_That_Declares_It(string sizes, string expected) =>
        AssertInherited("line-height", expected, sizes + " #t { line-height: 1.5em } #c { font-size: 30px }");

    [Theory]
    [InlineData("#p { font-size: 12px; line-height: 1.5em } #t { font-size: 20px; line-height: inherit }", "18px")]
    [InlineData("#p { font-size: 12px; line-height: 150% } #t { font-size: 20px; line-height: unset }", "18px")]
    [InlineData("#p { font: 12px/1.5em serif } #t { font: inherit }", "18px")]
    [InlineData("#p { font: 12px/1.5 serif } #t { font-size: 20px; line-height: inherit }", "1.5")]
    [InlineData("#t { font: 12px/1.5em serif }", "18px")]
    public void It_Is_The_Same_By_Keyword_And_In_The_Font_Shorthand(string sheet, string expected) =>
        AssertInherited("line-height", expected, sheet + " #c { font-size: 30px }");

    [Theory]
    [InlineData("#t { font-size: 12px } #t::before { line-height: 1.5em }", "18px")]
    [InlineData("#t { font-size: 12px } #t::before { font-size: 2em; line-height: 1.5em }", "36px")]
    [InlineData("#t { font-size: 12px; line-height: 1.5em } #t::before { font-size: 2em; line-height: inherit }", "18px")]
    public void A_Pseudo_Element_Has_Its_Own_Font_Size(string sheet, string expected)
    {
        var page = Page(sheet);

        Assert.Equal(expected, page.Engine.GetComputedStyle(page.Declaring, pseudoElement: "::before").GetPropertyValue("line-height"));
        Assert.Equal(expected, page.Engine.GetCascadedStyle(page.Declaring, "::before")["line-height"]);
    }

    [Fact]
    public void The_Root_Has_The_Initial_Font_Size()
    {
        var page = Page("html { line-height: 1.5em } #c { font-size: 30px }");
        var root = page.Inside.OwnerDocument.DocumentElement!;

        foreach (var element in new[] { root, page.Inside })
        {
            Assert.Equal("24px", page.Engine.GetComputedStyle(element).GetPropertyValue("line-height"));
            Assert.Equal("24px", page.Engine.GetSparseComputedStyle(element)["line-height"]);
        }

        Assert.Equal("24px", page.Engine.GetCascadedStyle(root)["line-height"]);
    }

    /// <summary>HtmlBridge takes this style, and resolves an <c>inherit</c> in it itself.</summary>
    [Fact]
    public void A_Sparse_Style_That_Leaves_Inherit_Has_It_As_It_Is_Written()
    {
        var page = Page("#t { font-size: 12px; line-height: 1.5em }");

        Assert.Equal("1.5em", page.Engine.GetSparseComputedStyle(page.Inside, sparseInheritance: true)["line-height"]);
        Assert.Equal("18px", page.Engine.GetSparseComputedStyle(page.Inside)["line-height"]);
    }

    // ---- What the renderer adds to the cascade ------------------------------

    /// <summary>In quirks mode a table does not inherit the font size, but it can have one.</summary>
    [Theory]
    [InlineData("body { font-size: 12px }", "18px", "24px")]
    [InlineData("body { font-size: 12px } #t { font-size: 50% }", "9px", "12px")]
    [InlineData("body { font-size: 12px } #p { font-size: 50% }", "9px", "9px")]
    [InlineData("body { font-size: 12px } #p { font-size: inherit }", "18px", "18px")]
    [InlineData("body { font-size: 12px } #t { font-size: 10px }", "15px", "15px")]
    [InlineData("body { font-size: 12px } #p { font-family: monospace }", "18px", "19.5px")]
    [InlineData("body { font: 12px monospace }", "18px", "19.5px")]
    [InlineData("body { font-size: 12px } #t { font-size: 2em; font-family: monospace }", "36px", "39px")]
    public void A_Table_In_Quirks_Mode_Starts_With_The_Initial_Font_Size(string sizes, string standards, string quirks)
    {
        var page = Page(sizes + " #t { line-height: 1.5em } #p.own { font-size: 10px } #p::before { line-height: 1.5em }", parentName: "table");

        Assert.Equal(standards, page.Engine.GetCascadedStyle(page.Declaring)["line-height"]);
        CssDocumentMode.QuirksMode = true;
        try
        {
            Assert.Equal(quirks, page.Engine.GetCascadedStyle(page.Declaring)["line-height"]);

            // What it generates inherits its font size.
            page.Declaring.ParentElement!.ClassName = "own";
            Assert.Equal("15px", page.Engine.GetCascadedStyle(page.Declaring.ParentElement, "::before")["line-height"]);
        }
        finally
        {
            CssDocumentMode.QuirksMode = false;
        }
    }

    /// <summary>
    /// The engine resolves an <c>inherit</c> for the renderer, by a style that does not know of the quirk. What is relative to
    /// the size goes by the one that the renderer gets.
    /// </summary>
    [Fact]
    public void A_Size_That_The_Renderer_Is_Told_To_Inherit_Counts()
    {
        var page = Page("body { font-size: 12px } #t { font-size: inherit } #c { line-height: 1.5em }", parentName: "table");
        CssDocumentMode.QuirksMode = true;
        try
        {
            Assert.Equal("12px", page.Engine.GetCascadedStyle(page.Declaring)["font-size"]);
            Assert.Equal("18px", page.Engine.GetCascadedStyle(page.Inside)["line-height"]);
        }
        finally
        {
            CssDocumentMode.QuirksMode = false;
        }
    }

    /// <summary>Text in the generic monospace font alone is 13px where other text is 16px, unless a length says its size.</summary>
    [Theory]
    [InlineData("#t { font-family: monospace }", "19.5px")]
    [InlineData("#p { font-family: monospace }", "19.5px")]
    [InlineData("#p { font-family: monospace } #t { font-family: serif }", "24px")]
    [InlineData("#p { font-size: medium } #t { font-family: monospace }", "19.5px")]
    [InlineData("#p { font-size: 14px } #t { font-family: monospace }", "21px")]
    [InlineData("#t { font-family: monospace, monospace }", "24px")]
    public void The_Renderer_Has_Smaller_Monospace_Text(string fonts, string expected)
    {
        var page = Page(fonts + " #t { line-height: 1.5em }");

        Assert.Equal(expected, page.Engine.GetCascadedStyle(page.Declaring)["line-height"]);
    }

    /// <summary>Where the engine does not know the font size, the renderer gets what is written, as before.</summary>
    [Fact]
    public void What_Only_The_Renderer_Can_Know_Stays()
    {
        var page = Page("#t { line-height: 1.5em } .size { font-size: 12px } .calculated { font-size: calc(1em + 2px) } " +
            ".inherited { font-size: inherit }", parentName: "font");
        var parent = page.Declaring.ParentElement!;
        Assert.Equal("24px", LineHeight());

        parent.SetAttribute("size", "5");
        Assert.Equal("1.5em", LineHeight());

        // A declaration is stronger than the attribute.
        parent.ClassName = "size";
        Assert.Equal("18px", LineHeight());

        parent.ClassName = "calculated";
        Assert.Equal("1.5em", LineHeight());

        page.Declaring.ClassName = "inherited";
        Assert.Equal("1.5em", LineHeight());

        page.Declaring.ClassName = "size";
        Assert.Equal("18px", LineHeight());

        string LineHeight() => page.Engine.GetCascadedStyle(page.Declaring)["line-height"];
    }

    [Fact]
    public void The_Renderer_Follows_A_Change_Of_The_Font_Size()
    {
        var hover = new Hover();
        var page = Page("#p.other { font-size: 10px } #p:hover { font-size: 30px } #t { line-height: 1.5em }", state: hover);
        var parent = page.Declaring.ParentElement!;
        Assert.Equal("24px", LineHeight());

        parent.SetAttribute("style", "font-size: 12px");
        Assert.Equal("18px", LineHeight());

        parent.RemoveAttribute("style");
        parent.ClassName = "other";
        Assert.Equal("15px", LineHeight());

        parent.ClassName = "";
        Assert.Equal("24px", LineHeight());

        // A host can say how far a change reaches.
        hover.Element = parent;
        page.Engine.InvalidateComputedStyleCaches(new HashSet<DomElement> { parent, page.Declaring, page.Inside });
        Assert.Equal("45px", LineHeight());

        string LineHeight() => page.Engine.GetCascadedStyle(page.Declaring)["line-height"];
    }

    /// <summary>
    /// Asserts that a script gets <paramref name="expected"/> for the element that declares the property and for the one
    /// inside, and the renderer for the first alone: it lets the other inherit that.
    /// </summary>
    private static void AssertInherited(string property, string expected, string sheet)
    {
        var page = Page(sheet);

        foreach (var element in new[] { page.Declaring, page.Inside })
        {
            Assert.Equal(expected, page.Engine.GetComputedStyle(element).GetPropertyValue(property));
            Assert.Equal(expected, page.Engine.GetSparseComputedStyle(element)[property]);
        }

        Assert.Equal(expected, page.Engine.GetCascadedStyle(page.Declaring)[property]);
        Assert.DoesNotContain(property, page.Engine.GetCascadedStyle(page.Inside).Keys);
    }

    private static (CssStyleEngine Engine, DomElement Declaring, DomElement Inside) Page(
        string sheet, string parentName = "section", ICssSelectorStateProvider? state = null)
    {
        var document = new DomDocument();
        DomNode parent = document;
        var elements = new List<DomElement>();
        foreach (var (name, id) in new[] { ("html", ""), ("body", ""), (parentName, "p"), ("div", "t"), ("b", "c") })
        {
            var element = document.CreateElement(name);
            element.Id = id;
            parent.AppendChild(element);
            elements.Add(element);
            parent = element;
        }

        var engine = new CssStyleEngine(state);
        engine.AddStyleSheet(new CssParser().ParseStyleSheet(sheet));
        engine.UpdateEnvironment(new CssEnvironment(1000, 800));
        return (engine, elements[^2], elements[^1]);
    }

    private sealed class Hover : ICssSelectorStateProvider
    {
        public DomElement? Element { get; set; }

        public CssUserActionState GetUserActionState(DomElement element) =>
            element == Element ? CssUserActionState.Hover : CssUserActionState.None;
    }
}
