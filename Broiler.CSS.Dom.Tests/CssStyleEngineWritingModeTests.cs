using Broiler.Dom;

namespace Broiler.CSS.Dom.Tests;

/// <summary>
/// Which declaration of a <c>writing-mode</c> wins, and what it computes to.
/// <para>
/// REGRESSION GUARD: the cascade used to take any value for the property, so <c>writing-mode: bogus</c> won
/// over a valid declaration before it. The legacy keywords of SVG 1.1 stayed as they were written, and
/// <c>writing-mode: tb-rl</c> counted as horizontal.
/// </para>
/// </summary>
/// <remarks>The expected values are the ones Chromium 159 computes.</remarks>
public sealed class CssStyleEngineWritingModeTests
{
    // The writing mode of the parent: one that no test expects for another reason.
    private const string Inherited = "sideways-lr";

    /// <summary>An element with a parent that has the <see cref="Inherited"/> writing mode.</summary>
    private static (CssStyleEngine Engine, DomElement Element) Build(string css, string? inline = null)
    {
        var document = new DomDocument();
        var html = document.CreateElement("html");
        document.AppendChild(html);
        html.SetAttribute("style", $"writing-mode: {Inherited}");
        var element = document.CreateElement("div");
        html.AppendChild(element);
        element.SetAttribute("class", "x");
        if (inline is not null)
            element.SetAttribute("style", inline);

        var engine = new CssStyleEngine();
        engine.AddStyleSheet(new CssParser().ParseStyleSheet(css));
        return (engine, element);
    }

    /// <summary>
    /// Asserts the writing mode of the element everywhere it is read: by a script, by the layout code of
    /// HtmlBridge, which has the sparse styles, and by the renderer, which takes the parent's if the cascade
    /// has none. What a child inherits has to be the same.
    /// </summary>
    private static void AssertWritingMode(string expected, CssStyleEngine engine, DomElement element)
    {
        var child = element.OwnerDocument.CreateElement("p");
        element.AppendChild(child);

        Assert.Equal(expected, engine.GetComputedStyle(element).GetPropertyValue("writing-mode"));
        Assert.Equal(expected, engine.GetComputedStyle(child).GetPropertyValue("writing-mode"));
        Assert.Equal(expected, engine.GetSparseComputedStyle(element)["writing-mode"]);
        Assert.Equal(expected, engine.GetCascadedStyle(element, includeInlineStyle: true).GetValueOrDefault("writing-mode", Inherited));

        // With sparse inheritance `inherit` stays, for HtmlBridge to resolve.
        var sparse = engine.GetSparseComputedStyle(element, sparseInheritance: true)["writing-mode"];
        Assert.Equal(expected, sparse == "inherit" ? Inherited : sparse);
    }

    /// <summary>Asserts what <paramref name="declarations"/> come to in a sheet and in a style attribute.</summary>
    private static void AssertWritingMode(string expected, string declarations)
    {
        var (engine, element) = Build($"div {{ {declarations} }}");
        AssertWritingMode(expected, engine, element);

        (engine, element) = Build("", declarations);
        AssertWritingMode(expected, engine, element);
    }

    [Theory]
    [InlineData("writing-mode: horizontal-tb", "horizontal-tb")]
    [InlineData("writing-mode: vertical-rl", "vertical-rl")]
    [InlineData("writing-mode: vertical-lr", "vertical-lr")]
    [InlineData("writing-mode: sideways-rl", "sideways-rl")]
    [InlineData("writing-mode: horizontal-tb; writing-mode: sideways-lr", "sideways-lr")]
    [InlineData("writing-mode: lr", "horizontal-tb")]
    [InlineData("writing-mode: lr-tb", "horizontal-tb")]
    [InlineData("writing-mode: rl", "horizontal-tb")]
    [InlineData("writing-mode: rl-tb", "horizontal-tb")]
    [InlineData("writing-mode: tb", "vertical-rl")]
    [InlineData("writing-mode: tb-rl", "vertical-rl")]
    // Layout compares the keywords with regard to case.
    [InlineData("writing-mode: TB-RL", "vertical-rl")]
    [InlineData("WRITING-MODE: Vertical-LR", "vertical-lr")]
    public void A_Keyword_Computes_To_A_Current_One(string declarations, string expected) =>
        AssertWritingMode(expected, declarations);

    [Theory]
    [InlineData("writing-mode: vertical-rl; writing-mode: bogus", "vertical-rl")]
    [InlineData("writing-mode: tb-rl; writing-mode: bogus !important", "vertical-rl")]
    [InlineData("writing-mode: vertical-rl; writing-mode: tb-lr", "vertical-rl")] // Internet Explorer's
    [InlineData("writing-mode: vertical-rl; writing-mode: vertical-lr vertical-lr", "vertical-rl")]
    [InlineData("writing-mode: bogus", Inherited)]
    public void An_Invalid_Declaration_Is_Dropped(string declarations, string expected) =>
        AssertWritingMode(expected, declarations);

    [Theory]
    [InlineData("writing-mode: tb-rl; writing-mode: initial", "horizontal-tb")]
    [InlineData("writing-mode: tb-rl; writing-mode: inherit", Inherited)]
    [InlineData("writing-mode: tb-rl; writing-mode: unset", Inherited)]
    [InlineData("writing-mode: tb-rl; writing-mode: revert", Inherited)]
    [InlineData("writing-mode: tb-rl; writing-mode: Revert-Layer", Inherited)]
    public void A_Css_Wide_Keyword_Is_Valid(string declarations, string expected) =>
        AssertWritingMode(expected, declarations);

    // It is no writing mode, and still not invalid: the renderer is given what it stands for, and HtmlBridge
    // the keyword.
    [Fact]
    public void Inherit_Is_Left_To_What_Resolves_It()
    {
        var (engine, element) = Build("div { writing-mode: inherit; }");

        Assert.Equal(Inherited, engine.GetCascadedStyle(element)["writing-mode"]);
        Assert.Equal("inherit", engine.GetSparseComputedStyle(element, sparseInheritance: true)["writing-mode"]);
    }

    [Theory]
    [InlineData("--mode: vertical-rl; writing-mode: var(--mode)", "vertical-rl")]
    [InlineData("--mode: tb; writing-mode: var(--mode)", "vertical-rl")]
    [InlineData("--mode: LR-TB; writing-mode: var(--mode)", "horizontal-tb")]
    [InlineData("writing-mode: var(--none, tb-rl)", "vertical-rl")]
    [InlineData("writing-mode: env(none, rl)", "horizontal-tb")]
    [InlineData("writing-mode: var(--none, initial)", "horizontal-tb")]
    // One that comes to no writing mode still wins, and the property inherits.
    [InlineData("--mode: bogus; writing-mode: vertical-rl; writing-mode: var(--mode)", Inherited)]
    [InlineData("--mode: ; writing-mode: vertical-rl; writing-mode: var(--mode)", Inherited)]
    [InlineData("writing-mode: vertical-rl; writing-mode: var(--none)", Inherited)]
    [InlineData("writing-mode: vertical-rl; writing-mode: env(none)", Inherited)]
    public void A_Substituted_Value_Computes_Like_A_Written_One(string declarations, string expected) =>
        AssertWritingMode(expected, declarations);

    // Of the prefixes that the cascade strips, Chromium knows only this one, and by it takes fewer keywords.
    [Theory]
    [InlineData("-webkit-writing-mode: vertical-rl", "vertical-rl")]
    [InlineData("writing-mode: vertical-lr; -webkit-writing-mode: vertical-rl", "vertical-rl")]
    [InlineData("writing-mode: vertical-lr; -webkit-writing-mode: horizontal-tb", "horizontal-tb")]
    [InlineData("writing-mode: vertical-lr; -webkit-writing-mode: initial", "horizontal-tb")]
    [InlineData("--mode: tb-rl; -webkit-writing-mode: var(--mode)", "vertical-rl")]
    [InlineData("writing-mode: vertical-lr; -webkit-writing-mode: tb-rl", "vertical-lr")]
    [InlineData("writing-mode: vertical-lr; -webkit-writing-mode: sideways-rl", "vertical-lr")]
    [InlineData("writing-mode: vertical-lr; -webkit-writing-mode: bogus", "vertical-lr")]
    public void The_Webkit_Name_Stands_For_The_Property(string declarations, string expected) =>
        AssertWritingMode(expected, declarations);

    // `-ms-writing-mode: tb-rl` is what pages have for old Internet Explorer. It wins over nothing, not even
    // over the inherited value, and neither does anything else that has one of these names.
    [Theory]
    [InlineData("-ms-writing-mode: tb-rl", Inherited)]
    [InlineData("writing-mode: horizontal-tb; -ms-writing-mode: tb-rl", "horizontal-tb")]
    [InlineData("writing-mode: vertical-lr; -ms-writing-mode: tb-rl !important", "vertical-lr")]
    [InlineData("writing-mode: vertical-lr; -MS-Writing-Mode: lr-tb", "vertical-lr")]
    [InlineData("writing-mode: vertical-lr; -ms-writing-mode: vertical-rl", "vertical-lr")]
    [InlineData("writing-mode: vertical-lr; -ms-writing-mode: initial", "vertical-lr")]
    [InlineData("writing-mode: vertical-lr; --mode: tb-rl; -ms-writing-mode: var(--mode)", "vertical-lr")]
    [InlineData("-moz-writing-mode: tb-rl", Inherited)]
    [InlineData("writing-mode: vertical-lr; -o-writing-mode: tb-rl", "vertical-lr")]
    public void The_Other_Prefixed_Names_Are_Ignored(string declarations, string expected) =>
        AssertWritingMode(expected, declarations);

    [Theory]
    [InlineData(".x { writing-mode: horizontal-tb; } div.x { -ms-writing-mode: tb-rl; }", null, "horizontal-tb")]
    [InlineData("div { writing-mode: vertical-lr; }", "-ms-writing-mode: tb-rl", "vertical-lr")]
    [InlineData("div.x { writing-mode: tb-rl; } div { writing-mode: horizontal-tb; }", null, "vertical-rl")]
    [InlineData("div { writing-mode: tb-rl; }", "writing-mode: bogus", "vertical-rl")]
    [InlineData("@layer a { div { writing-mode: tb-rl; } } div { writing-mode: revert-layer; }", null, "vertical-rl")]
    public void What_Is_Dropped_Does_Not_Take_Part_In_The_Cascade(string css, string? inline, string expected)
    {
        var (engine, element) = Build(css, inline);
        AssertWritingMode(expected, engine, element);
    }

    // What a sheet declares stays as it is written, as in the CSSOM.
    [Fact]
    public void A_Declared_Value_Keeps_The_Legacy_Keyword()
    {
        var (engine, element) = Build("div { writing-mode: tb-rl; -ms-writing-mode: lr-tb; }");
        var declared = engine.GetCascadedDeclaredValues(element);

        Assert.Equal("tb-rl", declared["writing-mode"]);
        Assert.False(declared.ContainsKey("-ms-writing-mode"));
    }

    [Theory]
    [InlineData("tb", "50px", "100px")]
    [InlineData("tb-rl", "50px", "100px")]
    [InlineData("lr", "100px", "50px")]
    [InlineData("rl-tb", "100px", "50px")]
    public void Logical_Sizes_Have_The_Axes_Of_A_Legacy_Writing_Mode(string writingMode, string width, string height)
    {
        var (engine, element) = Build($"div {{ writing-mode: {writingMode}; inline-size: 100px; block-size: 50px; }}");
        var style = engine.GetComputedStyle(element);

        Assert.Equal(width, style.GetPropertyValue("width"));
        Assert.Equal(height, style.GetPropertyValue("height"));
    }

    // Container queries do not look at writing modes yet. When they do, a legacy keyword must not pass for an
    // unknown one, and the container for one that inherits: it is horizontal in a vertical parent, so that
    // what it has is a width.
    [Theory]
    [InlineData("horizontal-tb")]
    [InlineData("lr")]
    [InlineData("lr-tb")]
    [InlineData("rl")]
    [InlineData("rl-tb")]
    public void A_Container_In_A_Legacy_Horizontal_Writing_Mode_Is_Asked_For_Its_Width(string writingMode)
    {
        var (engine, container) = Build(
            "@container (width = 110px) { p { color: green; } }",
            $"container-type: inline-size; writing-mode: {writingMode}; width: 110px; height: 120px;");
        var child = container.OwnerDocument.CreateElement("p");
        container.AppendChild(child);
        engine.UpdateEnvironment(new CssEnvironment(1280, 720));

        Assert.Equal("green", engine.GetComputedStyle(child).GetPropertyValue("color"));
    }

    [Theory]
    [InlineData("(writing-mode: sideways-lr)", true)]
    [InlineData("(writing-mode: tb-rl)", true)]
    [InlineData("(writing-mode: unset)", true)]
    [InlineData("(writing-mode: var(--mode))", true)]
    [InlineData("(writing-mode: bogus)", false)]
    [InlineData("(writing-mode: tb-lr)", false)]
    [InlineData("(-webkit-writing-mode: vertical-rl)", true)]
    [InlineData("(-webkit-writing-mode: tb-rl)", false)]
    [InlineData("(-ms-writing-mode: tb-rl)", false)]
    [InlineData("(-ms-writing-mode: inherit)", false)]
    public void A_Feature_Query_Knows_What_The_Cascade_Takes(string condition, bool supported) =>
        Assert.Equal(supported, CssStyleEngine.EvaluatesSupportsCondition(condition));
}
