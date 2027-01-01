using Broiler.Dom;

namespace Broiler.CSS.Dom.Tests;

/// <summary>Which properties an important declaration has won. An animation changes only the others (CSS Cascade 5 §6.1).</summary>
/// <remarks>In Chromium 159, an animation of each of these properties has an effect or not as it says here.</remarks>
public sealed class CssStyleEngineImportantPropertyTests
{
    /// <summary>An engine with <paramref name="css"/>, and a <c>b</c> with the inline <paramref name="style"/> in a <c>div</c>.</summary>
    private static (CssStyleEngine Engine, DomElement Element) Build(string css, string? style = null, CssOrigin origin = CssOrigin.Author)
    {
        var document = new DomDocument();
        var parent = document.CreateElement("div");
        document.AppendChild(parent);
        var element = document.CreateElement("b");
        if (style is not null)
            element.SetAttribute("style", style);
        parent.AppendChild(element);

        var engine = new CssStyleEngine();
        engine.AddStyleSheet(new CssParser().ParseStyleSheet(css), origin);
        return (engine, element);
    }

    private static void AssertImportant(IReadOnlySet<string> properties, string important, string others)
    {
        Assert.All(important.Split(' ', StringSplitOptions.RemoveEmptyEntries), name => Assert.Contains(name, properties));
        Assert.All(others.Split(' ', StringSplitOptions.RemoveEmptyEntries), name => Assert.DoesNotContain(name, properties));
    }

    [Theory]
    [InlineData("b { width: 5px !important; height: 5px }", "width", "height opacity")]
    [InlineData("b { width: 5px !important } div b { width: 9px }", "width", "")]
    [InlineData("b { width: 5px !important; width: red !important; height: red !important }", "width", "height")]
    [InlineData("b { width: 9px } @layer a { b { width: 5px !important } }", "width", "")]
    [InlineData("b { width: 9px } @media print { b { width: 5px !important } }", "", "width")]
    [InlineData("b { width: revert-layer !important; height: inherit !important }", "width height", "")]
    [InlineData("b { --a: 5px !important; --b: 5px }", "--a", "--b")]
    [InlineData("div { color: red !important }", "", "color")]
    // A shorthand is for its longhands, and each of them competes by itself.
    [InlineData("b { margin: 5px !important }", "margin-top margin-left", "padding-left")]
    [InlineData("b { margin-left: 5px !important; margin: 9px }", "margin-left", "margin-right")]
    [InlineData("b { margin: 5px !important; margin-left: 9px }", "margin-left margin-right", "")]
    [InlineData("b { --a: 5px; margin: var(--a) !important }", "margin-left margin-right", "")]
    [InlineData("b { border-radius: 5px !important }", "border-top-left-radius border-bottom-right-radius", "")]
    [InlineData("b { --a: 5px; border-radius: var(--a) !important }", "border-top-left-radius border-bottom-right-radius", "")]
    [InlineData("b { border-radius: 5px !important; border-top-left-radius: 9px }", "border-top-left-radius border-bottom-right-radius", "")]
    [InlineData("b { border-top-left-radius: 5px !important; border-radius: 9px }", "border-top-left-radius", "border-bottom-right-radius")]
    // These are left whole in a style.
    [InlineData("b { gap: 5px !important }", "row-gap column-gap", "")]
    [InlineData("b { gap: 5px !important; row-gap: 9px }", "row-gap column-gap", "")]
    [InlineData("b { row-gap: 5px !important; gap: 9px }", "row-gap", "column-gap")]
    [InlineData("b { flex: 1 1 5px !important }", "flex-basis flex-grow", "order")]
    [InlineData("b { columns: 2 50px !important }", "column-count column-width", "column-gap")]
    [InlineData("b { text-decoration: underline !important }", "text-decoration-line text-decoration-style", "")]
    [InlineData("b { columns: 2 !important }", "column-count column-width column-height column-wrap", "")]
    [InlineData("b { flex-grow: 2 !important; flex: 1 }", "flex-grow", "flex-shrink flex-basis")]
    [InlineData("b { flex: 1 !important; flex-grow: 2 }", "flex-grow flex-shrink flex-basis", "")]
    [InlineData("b { --a: 5px; gap: var(--a) !important; row-gap: 9px }", "row-gap column-gap", "")]
    [InlineData("b { grid-row-gap: 5px !important; grid-gap: 9px }", "row-gap", "column-gap")]
    [InlineData("div { gap: 9px } b { gap: inherit !important; row-gap: 5px }", "row-gap column-gap", "")]
    [InlineData("b { text-decoration-line: none !important; text-decoration: underline }", "text-decoration-line", "text-decoration-style")]
    [InlineData("b { contain-intrinsic-size: 5px !important }", "contain-intrinsic-height contain-intrinsic-width", "")]
    [InlineData("b { content-visibility: auto !important; contain-intrinsic-width: 5px !important }", "contain-intrinsic-width", "contain-intrinsic-height")]
    // Which side a flow-relative one is for is up to the element.
    [InlineData("b { margin-inline-start: 5px !important }", "margin-left", "margin-right")]
    [InlineData("b { margin-inline-start: 5px !important; direction: rtl }", "margin-right", "margin-left")]
    // `all` is for the properties that nothing else declares, too, but not for a variable.
    [InlineData("b { all: unset !important; width: 9px; --a: 9px }", "width opacity color margin-left", "--a")]
    [InlineData("b { width: 5px !important; all: unset }", "width", "opacity color")]
    public void It_Is_What_An_Important_Declaration_Has_Won(string css, string important, string others)
    {
        var (engine, element) = Build(css);

        AssertImportant(engine.GetImportantProperties(element), important, others);
        AssertImportant(engine.GetImportantProperties(element, includeInlineStyle: true), important, others);
    }

    [Fact]
    public void A_Style_Attribute_Counts_Where_It_Is_Asked_For()
    {
        var (engine, element) = Build("b { width: 9px; height: 5px !important }", "width: 5px !important; height: 9px");

        AssertImportant(engine.GetImportantProperties(element, includeInlineStyle: true), "width height", "opacity");
        AssertImportant(engine.GetImportantProperties(element), "height", "width");
    }

    [Fact]
    public void A_Pseudo_Element_Has_Its_Own()
    {
        var (engine, element) = Build("b::before { width: 5px !important } b { height: 5px !important }", "opacity: 1 !important");

        AssertImportant(engine.GetImportantProperties(element, "::before", includeInlineStyle: true), "width", "height opacity");
        AssertImportant(engine.GetImportantProperties(element, includeInlineStyle: true), "height opacity", "width");
    }

    [Fact]
    public void The_Browser_Has_Important_Declarations_Too()
    {
        var (engine, element) = Build("b { width: 5px !important }", "width: 9px", CssOrigin.UserAgent);

        AssertImportant(engine.GetImportantProperties(element, includeInlineStyle: true), "width", "height");
    }
}
