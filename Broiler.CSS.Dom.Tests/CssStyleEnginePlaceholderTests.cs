using Broiler.Dom;

namespace Broiler.CSS.Dom.Tests;

/// <summary>
/// The style of <c>::placeholder</c>, the text that a field shows while it is empty (CSS Pseudo-Elements 4).
/// <para>
/// REGRESSION GUARD: the cascade did not know the pseudo-element. A rule for it reached nothing, and who asked for its
/// style got the one of the field, with its border and its width.
/// </para>
/// </summary>
/// <remarks>Every expectation is Chromium 158's, but for a width, which that has from its layout.</remarks>
public sealed class CssStyleEnginePlaceholderTests
{
    [Theory]
    [InlineData("::placeholder { color: rgb(1, 1, 1) }")]
    [InlineData("INPUT::PLACEHOLDER { color: rgb(1, 1, 1) }")]
    [InlineData("::-webkit-input-placeholder { color: rgb(1, 1, 1) }")]
    [InlineData("p, .form .field::placeholder { color: rgb(1, 1, 1) }")]
    [InlineData(".form ::placeholder { color: rgb(1, 1, 1) }")]
    [InlineData(":is(input, select):placeholder-shown::placeholder { color: rgb(1, 1, 1) }")]
    [InlineData(".field { &::placeholder { color: rgb(1, 1, 1) } }")]
    [InlineData("@supports selector(input::placeholder) { ::placeholder { color: rgb(1, 1, 1) } }")]
    [InlineData("::placeholder { color: red } .field::placeholder { color: rgb(1, 1, 1) } input::placeholder { color: lime }")]
    [InlineData("::placeholder { color: rgb(1, 1, 1) !important } .field::placeholder { color: lime }")]
    [InlineData("::-webkit-input-placeholder { color: red } ::placeholder { color: rgb(1, 1, 1) }")]
    public void A_Rule_For_It_Reaches_It_And_Not_The_Field(string css)
    {
        var (engine, input, _) = Build(css);

        Assert.Equal("rgb(1, 1, 1)", Computed(engine, input, "color"));
        Assert.Equal("rgb(1, 1, 1)", engine.GetCascadedStyle(input, "::placeholder")["color"]);
        Assert.Equal("rgb(0, 0, 0)", engine.GetComputedStyle(input).GetPropertyValue("color"));
        Assert.False(engine.GetCascadedStyle(input).ContainsKey("color"));
    }

    [Theory]
    // Those of other browsers.
    [InlineData("::-moz-placeholder")]
    [InlineData(":-moz-placeholder")]
    [InlineData("::-ms-input-placeholder")]
    [InlineData(":-ms-input-placeholder")]
    // Nothing comes after it, and it belongs to an element.
    [InlineData("input::placeholder:hover")]
    [InlineData("input::placeholder::before")]
    [InlineData("input::before::placeholder")]
    [InlineData("::placeholder input")]
    [InlineData("input:is(::placeholder)")]
    [InlineData("input ::placeholder")]
    [InlineData("textarea::placeholder")]
    [InlineData("input:not(:placeholder-shown)::placeholder")]
    public void Another_Selector_Does_Not_Reach_It(string selector)
    {
        var (engine, input, _) = Build(selector + " { color: red }");

        Assert.Equal("rgb(0, 0, 0)", Computed(engine, input, "color"));
        Assert.Empty(engine.GetCascadedStyle(input, "::placeholder"));
        Assert.Empty(engine.GetCascadedStyle(input));
    }

    // By which a script asks for it. With one colon it is no pseudo-element, and without any no name of one.
    [Theory]
    [InlineData("::placeholder", "::placeholder")]
    [InlineData("::-WebKit-Input-Placeholder", "::placeholder")]
    [InlineData(":placeholder", null)]
    [InlineData("placeholder", null)]
    public void It_Has_Two_Names(string name, string? expected) =>
        Assert.Equal(expected, CssStyleEngine.NormalizePseudoElement(name));

    [Theory]
    [InlineData("color", "rgb(9, 9, 9)")]
    [InlineData("font-size", "20px")]
    [InlineData("font-style", "italic")]
    [InlineData("text-align", "center")]
    [InlineData("letter-spacing", "2px")]
    // These are the field's own.
    [InlineData("width", "auto")]
    [InlineData("padding-left", "0px")]
    [InlineData("border-top-style", "none")]
    [InlineData("background-color", "rgba(0, 0, 0, 0)")]
    public void It_Inherits_From_The_Field(string property, string expected)
    {
        var (engine, input, _) = Build(
            "input { color: rgb(9, 9, 9); font: italic 20px serif; text-align: center; letter-spacing: 2px; " +
            "width: 90px; padding: 5px; border: 1px solid; background-color: rgb(8, 8, 8) }");

        Assert.Equal(expected, Computed(engine, input, property));
        Assert.Empty(engine.GetCascadedStyle(input, "::placeholder"));
    }

    [Fact]
    public void The_Rough_Size_Of_A_Field_Without_One_Is_Not_Its_Size()
    {
        var (engine, input, _) = Build("");

        Assert.Equal("173px", engine.GetComputedStyle(input).GetPropertyValue("width"));
        Assert.Equal("auto", Computed(engine, input, "width"));
    }

    [Fact]
    public void Its_Values_Go_By_The_Field()
    {
        // As in Tailwind 4, with a text at half of the strength of what is typed.
        var (engine, input, area) = Build(
            "input { color: rgb(200, 0, 0); font-size: 20px; background-color: rgb(8, 8, 8) } textarea { color: teal } " +
            "::placeholder { color: color-mix(in oklab, currentcolor 50%, transparent); font-size: 1.5em; background-color: inherit }");

        Assert.Equal("color-mix(in oklab, rgb(200, 0, 0) 50%, transparent)", Computed(engine, input, "color"));
        Assert.Equal("color-mix(in oklab, rgb(200, 0, 0) 50%, transparent)", engine.GetCascadedStyle(input, "::placeholder")["color"]);
        Assert.Equal("30px", Computed(engine, input, "font-size"));
        Assert.Equal("rgb(8, 8, 8)", Computed(engine, input, "background-color"));
        Assert.Equal("color-mix(in oklab, teal 50%, transparent)", Computed(engine, area, "color"));
    }

    [Theory]
    [InlineData("direction", "ltr")]
    [InlineData("writing-mode", "horizontal-tb")]
    [InlineData("text-orientation", "mixed")]
    public void It_Runs_Like_The_Text_Of_The_Field(string property, string expected)
    {
        var (engine, input, area) = Build(
            "::placeholder { direction: rtl; writing-mode: vertical-rl; text-orientation: upright; text-align: end } " +
            "textarea { direction: rtl; writing-mode: vertical-lr; text-orientation: upright }");

        Assert.Equal(expected, Computed(engine, input, property));
        Assert.Equal("text-align", Assert.Single(engine.GetCascadedStyle(input, "::placeholder")).Key);
        Assert.Equal(engine.GetComputedStyle(area).GetPropertyValue(property), Computed(engine, area, property));
        Assert.NotEqual(expected, Computed(engine, area, property));
    }

    [Fact]
    public void It_Follows_The_State_Of_The_Field()
    {
        var (engine, input, _) = Build("::placeholder { color: red } .off::placeholder, input:disabled::placeholder { color: lime }");
        Assert.Equal("red", Computed(engine, input, "color"));

        input.SetAttribute("disabled", "");
        Assert.Equal("lime", Computed(engine, input, "color"));

        input.RemoveAttribute("disabled");
        Assert.Equal("red", engine.GetCascadedStyle(input, "::placeholder")["color"]);

        input.SetAttribute("class", "off");
        Assert.Equal("lime", engine.GetCascadedStyle(input, "::placeholder")["color"]);
    }

    private static string Computed(CssStyleEngine engine, DomElement element, string property) =>
        engine.GetComputedStyle(element, pseudoElement: "::placeholder").GetPropertyValue(property);

    /// <summary>
    /// An engine with <paramref name="css"/>, and the empty <c>input</c> of the class <c>field</c> and the empty <c>textarea</c>
    /// in the <c>form</c> of the class <c>form</c> of a document, each with a placeholder.
    /// </summary>
    private static (CssStyleEngine Engine, DomElement Input, DomElement TextArea) Build(string css)
    {
        var document = new DomDocument();
        var form = document.CreateElement("form");
        form.SetAttribute("class", "form");
        document.AppendChild(form);

        var (input, area) = (document.CreateElement("input"), document.CreateElement("textarea"));
        input.SetAttribute("class", "field");
        foreach (var field in new[] { input, area })
        {
            field.SetAttribute("placeholder", "Name");
            form.AppendChild(field);
        }

        var engine = new CssStyleEngine();
        engine.AddStyleSheet(new CssParser().ParseStyleSheet(css));
        return (engine, input, area);
    }
}
