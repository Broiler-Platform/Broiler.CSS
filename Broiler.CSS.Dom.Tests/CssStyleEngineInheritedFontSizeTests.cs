using Broiler.Dom;

namespace Broiler.CSS.Dom.Tests;

/// <summary>
/// An element that inherits its font size by a keyword has the size of its parent. The renderer gets that in px, or as an
/// absolute-size keyword, where the engine knows it. A calculation that mixes units stays as it is written, and so does a
/// length that takes the font to know. These are relative to the size around the parent, so the renderer applied them once
/// more: in 20px text, what inherited from <c>calc(1em + 4px)</c> was 28px and not 24px. It gets the keyword there now, and
/// inherits by itself.
/// </summary>
/// <remarks>
/// The styles are those of a <c>&lt;b id="c"&gt;</c>, and of its <c>::before</c>, in a <c>&lt;div id="p"&gt;</c> in a
/// <c>&lt;section id="g"&gt;</c>.
/// </remarks>
public sealed class CssStyleEngineInheritedFontSizeTests
{
    /// <summary>What lets an element inherit its font size, though something else may have been declared for it.</summary>
    private static readonly string[] Inheriting =
    [
        "font-size: inherit", "font-size: unset", "font-size: revert", "font-size: revert-layer", "font-size: InHerit",
        "font: inherit", "font: 9px serif; font-size: inherit", "font-size: var(--none, inherit)",
        "font-size: 9px; all: inherit", "font-size: 9px; all: unset",
    ];

    [Theory]
    [InlineData("calc(1em + 4px)")]
    [InlineData("calc(50% + 4px)")]
    [InlineData("calc(1px + 1in)")]
    [InlineData("min(1.5em, 40px)")]
    [InlineData("calc(1.375rem + 1.5vw)")]
    [InlineData("3ex")]
    [InlineData("3ch")]
    [InlineData("2ic")]
    [InlineData("1.5lh")]
    public void The_Renderer_Inherits_A_Size_That_Only_It_Knows(string size)
    {
        foreach (var declaration in Inheriting)
        {
            var (engine, element) = Page($"#p {{ font-size: {size} }} #c, #c::before {{ {declaration} }}");

            Assert.Equal("inherit", engine.GetCascadedStyle(element)["font-size"]);

            // It lets the box of a pseudo-element inherit before it applies this.
            Assert.DoesNotContain("font-size", engine.GetCascadedStyle(element, "::before").Keys);
        }
    }

    [Theory]
    [InlineData("24px", "24px")]
    [InlineData("150%", "30px")]
    [InlineData("1.5em", "30px")]
    [InlineData("smaller", "16.6667px")]
    [InlineData("calc(1.5 * 100%)", "30px")]
    [InlineData("calc(10px * 3)", "30px")]
    [InlineData("0", "0px")]
    [InlineData("large", "large")]
    public void It_Gets_Any_Other_Size_As_Before(string size, string expected)
    {
        foreach (var declaration in Inheriting)
        {
            var (engine, element) = Page($"#p {{ font-size: {size} }} #c, #c::before {{ {declaration} }}");

            Assert.Equal(expected, engine.GetCascadedStyle(element)["font-size"]);

            // This is of the element, which has that size.
            Assert.Equal(expected, engine.GetCascadedStyle(element, "::before")["font-size"]);
        }
    }

    /// <summary>A percentage of a size that is not known is not, either: half of it applied to what inherits it, too.</summary>
    [Theory]
    [InlineData("50%")]
    [InlineData("1.5em")]
    [InlineData("larger")]
    [InlineData("inherit")]
    public void A_Size_That_Is_Relative_To_Such_A_One_Is_Not_Known_Either(string size)
    {
        var (engine, element) = Page($"#g {{ font-size: calc(1em + 4px) }} #p {{ font-size: {size} }} #c {{ font: inherit }}");

        Assert.Equal("inherit", engine.GetCascadedStyle(element)["font-size"]);
    }

    [Fact]
    public void Only_The_Size_Is_Left_To_The_Renderer()
    {
        var (engine, element) = Page(
            "#p { font: italic 700 calc(1em + 4px)/2 cursive; color: green; letter-spacing: 2px } #c { font: inherit; color: inherit; letter-spacing: unset }");

        var style = engine.GetCascadedStyle(element);
        Assert.Equal(
            ("italic", "700", "inherit", "2", "cursive", "green", "2px"),
            (style["font-style"], style["font-weight"], style["font-size"], style["line-height"], style["font-family"],
                style["color"], style["letter-spacing"]));
    }

    /// <summary>What does not inherit has the initial size, and the root has nothing to inherit from.</summary>
    [Fact]
    public void An_Initial_Size_Is_Not_Inherited()
    {
        var (engine, element) = Page("html { font-size: inherit } #p { font-size: 3ex } #c { font-size: initial }");

        Assert.Equal("16px", engine.GetCascadedStyle(element)["font-size"]);
        Assert.DoesNotContain("font-size", engine.GetCascadedStyle(element.OwnerDocument.DocumentElement!).Keys);
    }

    /// <summary>For a script the element has what the parent has, as it is written.</summary>
    [Fact]
    public void A_Computed_Style_Has_The_Size_Of_The_Parent_As_Before()
    {
        foreach (var declaration in Inheriting)
        {
            var (engine, element) = Page($"#p {{ font-size: calc(1em + 4px) }} #c {{ {declaration} }}");

            Assert.Equal("calc(1em + 4px)", engine.GetComputedStyle(element).GetPropertyValue("font-size"));
            Assert.Equal("calc(1em + 4px)", engine.GetSparseComputedStyle(element)["font-size"]);
        }
    }

    /// <summary>HtmlBridge takes this style, and resolves an <c>inherit</c> in it itself, but no <c>unset</c>.</summary>
    [Theory]
    [InlineData("inherit", "inherit")]
    [InlineData("unset", "calc(1em + 4px)")]
    [InlineData("revert", "calc(1em + 4px)")]
    public void So_Has_A_Sparse_Style_That_Leaves_Inherit(string keyword, string expected)
    {
        var (engine, element) = Page($"#p {{ font-size: calc(1em + 4px) }} #c {{ font-size: {keyword} }}");

        Assert.Equal(expected, engine.GetSparseComputedStyle(element, sparseInheritance: true)["font-size"]);
    }

    private static (CssStyleEngine Engine, DomElement Element) Page(string sheet)
    {
        var document = new DomDocument();
        DomNode parent = document;
        foreach (var (name, id) in new[] { ("html", ""), ("body", ""), ("section", "g"), ("div", "p"), ("b", "c") })
        {
            var element = document.CreateElement(name);
            element.Id = id;
            parent.AppendChild(element);
            parent = element;
        }

        var engine = new CssStyleEngine();
        engine.AddStyleSheet(new CssParser().ParseStyleSheet("body { font-size: 20px } " + sheet));
        return (engine, (DomElement)parent);
    }
}
