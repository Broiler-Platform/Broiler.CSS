using Broiler.Dom;

namespace Broiler.CSS.Dom.Tests;

/// <summary>
/// What the <c>overflow</c> of an element computes to (CSS Overflow 3 §3.1). What one axis has depends on the other,
/// and <c>overlay</c> is another word for <c>auto</c>.
/// <para>
/// REGRESSION GUARD: a script read <c>visible</c> for the axis beside one that scrolls, and an <c>overlay</c> was
/// dropped like an invalid value.
/// </para>
/// </summary>
/// <remarks>The expected values are the ones Chromium 159 computes.</remarks>
public sealed class CssStyleEngineOverflowTests
{
    private static (CssStyleEngine Engine, DomElement Section, DomElement Div) Build(string css, string inline = "")
    {
        var document = new DomDocument();
        var section = document.CreateElement("section");
        document.AppendChild(section);
        var div = document.CreateElement("div");
        section.AppendChild(div);
        if (inline.Length > 0)
            div.SetAttribute("style", inline);

        var engine = new CssStyleEngine();
        engine.AddStyleSheet(new CssParser().ParseStyleSheet(css));
        return (engine, section, div);
    }

    /// <summary>
    /// Asserts that a script finds <paramref name="expected"/>, the value of the shorthand, by the name of that, and its
    /// parts by those of the axes.
    /// </summary>
    private static void AssertOverflow(string expected, CssComputedStyle style)
    {
        var axes = expected.Split(' ');

        Assert.Equal(expected, style.GetPropertyValue("overflow"));
        Assert.Equal(axes[0], style.GetPropertyValue("overflow-x"));
        Assert.Equal(axes[^1], style.GetPropertyValue("overflow-y"));
    }

    [Theory]
    [InlineData("visible visible", "visible")]
    [InlineData("visible hidden", "auto hidden")]
    [InlineData("visible clip", "visible clip")]
    [InlineData("visible scroll", "auto scroll")]
    [InlineData("visible auto", "auto")]
    [InlineData("visible overlay", "auto")]
    [InlineData("hidden visible", "hidden auto")]
    [InlineData("hidden hidden", "hidden")]
    [InlineData("hidden clip", "hidden clip")]
    [InlineData("hidden scroll", "hidden scroll")]
    [InlineData("hidden auto", "hidden auto")]
    [InlineData("hidden overlay", "hidden auto")]
    [InlineData("clip visible", "clip visible")]
    [InlineData("clip hidden", "clip hidden")]
    [InlineData("clip clip", "clip")]
    [InlineData("clip scroll", "clip scroll")]
    [InlineData("clip auto", "clip auto")]
    [InlineData("clip overlay", "clip auto")]
    [InlineData("scroll visible", "scroll auto")]
    [InlineData("scroll hidden", "scroll hidden")]
    [InlineData("scroll clip", "scroll clip")]
    [InlineData("scroll scroll", "scroll")]
    [InlineData("scroll auto", "scroll auto")]
    [InlineData("auto visible", "auto")]
    [InlineData("auto hidden", "auto hidden")]
    [InlineData("auto clip", "auto clip")]
    [InlineData("auto auto", "auto")]
    [InlineData("overlay visible", "auto")]
    [InlineData("overlay hidden", "auto hidden")]
    [InlineData("overlay clip", "auto clip")]
    [InlineData("overlay overlay", "auto")]
    [InlineData("Hidden VISIBLE", "hidden auto")]
    public void The_Two_Axes_Of_An_Overflow(string declared, string expected)
    {
        var axes = declared.Split(' ');
        foreach (var declarations in new[]
        {
            $"overflow: {declared}",
            $"overflow-x: {axes[0]}; overflow-y: {axes[1]}",
            $"overflow-block: {axes[1]}; overflow-inline: {axes[0]}",
        })
        {
            var (engine, _, div) = Build($"div {{ {declarations} }} div::before {{ {declarations} }}");
            AssertOverflow(expected, engine.GetComputedStyle(div));
            AssertOverflow(expected, engine.GetComputedStyle(div, pseudoElement: "::before"));

            (engine, _, div) = Build("", declarations);
            AssertOverflow(expected, engine.GetComputedStyle(div));
        }
    }

    [Theory]
    [InlineData("", "visible")]
    [InlineData("overflow-x: hidden", "hidden auto")]
    [InlineData("overflow-y: scroll", "auto scroll")]
    [InlineData("overflow-x: overlay", "auto")]
    [InlineData("overflow-x: clip", "clip visible")]
    [InlineData("overflow-y: clip", "visible clip")]
    [InlineData("overflow: hidden; overflow-x: visible", "auto hidden")]
    [InlineData("overflow: hidden; overflow-x: visible; overflow-y: visible", "visible")]
    [InlineData("overflow: hidden; overflow-x: initial", "auto hidden")]
    [InlineData("overflow: hidden; overflow-y: scroll", "hidden scroll")]
    [InlineData("overflow-y: scroll; overflow: hidden", "hidden")]
    [InlineData("overflow-x: hidden; overflow: initial", "visible")]
    // An overlay counts like any other value, and what is none goes by an earlier one.
    [InlineData("overflow: hidden; overflow: overlay", "auto")]
    [InlineData("overflow: hidden; overflow-x: overlay", "auto hidden")]
    [InlineData("overflow: hidden; overflow-x: overlay overlay", "hidden")]
    [InlineData("overflow: hidden; overflow: overlay overlay overlay", "hidden")]
    [InlineData("--o: overlay; overflow: hidden var(--o)", "hidden auto")]
    [InlineData("--o: overlay; overflow-y: var(--o)", "auto")]
    [InlineData("overflow: hidden; overflow: var(--none)", "visible")]
    public void An_Overflow_By_More_Than_One_Name(string declarations, string expected)
    {
        var (engine, _, div) = Build($"div {{ {declarations} }}");
        AssertOverflow(expected, engine.GetComputedStyle(div));
    }

    /// <summary>What is inherited is what the parent computes to, and not what is declared for it.</summary>
    [Theory]
    [InlineData("overflow-x: hidden", "overflow: inherit", "hidden auto")]
    [InlineData("overflow-x: hidden", "overflow-x: inherit", "hidden auto")]
    [InlineData("overflow-x: hidden", "overflow-y: inherit", "auto")]
    [InlineData("overflow-x: hidden", "overflow: inherit; overflow-x: visible", "auto")]
    [InlineData("overflow-x: hidden", "all: inherit", "hidden auto")]
    [InlineData("overflow-y: scroll", "overflow-x: inherit", "auto")]
    [InlineData("overflow-x: clip", "overflow: inherit", "clip visible")]
    [InlineData("overflow-x: clip", "overflow-y: inherit", "visible")]
    [InlineData("overflow: hidden scroll", "overflow-y: inherit", "auto scroll")]
    [InlineData("overflow: overlay", "overflow: inherit", "auto")]
    [InlineData("overflow: hidden", "", "visible")]
    public void An_Overflow_Is_Inherited_As_It_Computes(string section, string div, string expected)
    {
        var (engine, _, element) = Build($"section {{ {section} }} div {{ {div} }}");
        AssertOverflow(expected, engine.GetComputedStyle(element));
    }

    /// <summary>The axes have flow-relative names, too, which stand for the other one in vertical text.</summary>
    [Theory]
    [InlineData("horizontal-tb", "hidden", "auto")]
    [InlineData("vertical-rl", "auto", "hidden")]
    public void The_Flow_Relative_Names_Have_What_The_Axes_Compute_To(string writingMode, string inline, string block)
    {
        var (engine, _, div) = Build($"div {{ writing-mode: {writingMode}; overflow-x: hidden }}");
        var style = engine.GetComputedStyle(div);

        Assert.Equal(inline, style.GetPropertyValue("overflow-inline"));
        Assert.Equal(block, style.GetPropertyValue("overflow-block"));
    }

    /// <summary>
    /// The renderer and the layout code of HtmlBridge know no <c>overlay</c>. A declaration still has it.
    /// </summary>
    [Theory]
    [InlineData("overflow", "overlay", "auto")]
    [InlineData("overflow", "Overlay", "auto")]
    [InlineData("overflow", "hidden overlay", "hidden auto")]
    [InlineData("overflow-x", "overlay", "auto")]
    [InlineData("overflow-y", "overlay", "auto")]
    [InlineData("overflow", "hidden", "hidden")]
    public void An_Overlay_Is_Auto_For_Whoever_Lays_Out(string property, string declared, string expected)
    {
        var (engine, _, div) = Build($"div {{ {property}: {declared} }}");

        Assert.Equal(expected, engine.GetCascadedStyle(div)[property]);
        Assert.Equal(expected, engine.GetSparseComputedStyle(div)[property]);
        Assert.Equal(expected, engine.GetSparseComputedStyle(div, sparseInheritance: true)[property]);
        Assert.Equal(declared.ToLowerInvariant(), engine.GetCascadedDeclaredValues(div)[property]);
    }

    /// <summary>
    /// A sparse style says nothing of an axis that nothing is declared for: HtmlBridge has the style sheet of the
    /// browser for that.
    /// </summary>
    [Fact]
    public void A_Sparse_Style_Has_The_Axes_As_They_Are_Declared()
    {
        var (engine, _, div) = Build("div { overflow-x: hidden }");
        var style = engine.GetSparseComputedStyle(div, sparseInheritance: true);

        Assert.Equal("hidden", style["overflow-x"]);
        Assert.False(style.ContainsKey("overflow-y"));
        Assert.False(style.ContainsKey("overflow"));

        (engine, _, div) = Build("div { overflow: visible scroll }");
        Assert.Equal("visible", engine.GetSparseComputedStyle(div, sparseInheritance: true)["overflow-x"]);
    }
}
