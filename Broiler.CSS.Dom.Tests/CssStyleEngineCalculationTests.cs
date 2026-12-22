using Broiler.Dom;

namespace Broiler.CSS.Dom.Tests;

/// <summary>
/// A math function is what it comes out as in a style (CSS Values 4 §10.11), if that is the same wherever
/// it is used: <c>calc(1 / 2)</c> is 0.5 and <c>calc(.25rem * 4)</c> is 1rem.
/// <para>
/// REGRESSION GUARD: it used to stay as it was written, and layout evaluates a function for some lengths
/// only. <c>flex-grow: calc(1 + 1)</c> left a box without a width, <c>opacity: calc(1 / 2)</c> left it
/// opaque, and <c>gap: calc(.25rem * 4)</c> left no gap. <c>hsl(221deg, 14%, calc(14% + 10%))</c>, as
/// Bulma writes its colours, was no colour.
/// </para>
/// </summary>
/// <remarks>The expected values are the ones Chromium computes.</remarks>
public sealed class CssStyleEngineCalculationTests
{
    private static (CssStyleEngine Engine, DomElement Element) Build(string declarations, string end = " }")
    {
        var document = new DomDocument();
        var html = document.CreateElement("html");
        document.AppendChild(html);
        var element = document.CreateElement("div");
        html.AppendChild(element);

        var engine = new CssStyleEngine();
        engine.AddStyleSheet(new CssParser().ParseStyleSheet($"div {{ {declarations}{end}"));
        return (engine, element);
    }

    /// <summary>What <paramref name="property"/> is to the renderer, and has to be to a script too.</summary>
    private static string? ValueOf(string property, string declarations, string end = " }")
    {
        var (engine, element) = Build(declarations, end);
        var cascaded = engine.GetCascadedStyle(element).GetValueOrDefault(property);
        Assert.Equal(cascaded, engine.GetComputedStyle(element).GetPropertyValue(property));
        return cascaded;
    }

    [Theory]
    [InlineData("opacity", "calc(1 / 2)", "0.5")]
    [InlineData("opacity", "min(1, .5)", "0.5")]
    [InlineData("line-height", "calc(1.25 / .5)", "2.5")]
    [InlineData("flex-grow", "CALC(1 / 2)", "0.5")]
    [InlineData("order", "max(1, 2)", "2")]
    [InlineData("font-weight", "calc(300 + 400)", "700")]
    [InlineData("scale", "calc(1 - 2)", "-1")]
    // Next to other values, and in the shorthands that the renderer takes apart.
    [InlineData("aspect-ratio", "calc(4 * 4) / 9", "16 / 9")]
    [InlineData("grid-area", "calc(1 + 1) / span calc(1 + 1)", "2 / span 2")]
    [InlineData("flex", "calc(1 + 1) 1 0%", "2 1 0%")]
    [InlineData("columns", "calc(1 + 1) 100px", "2 100px")]
    // To the nearest integer, where one is needed, and halves up.
    [InlineData("z-index", "calc(5 / 2)", "3")]
    [InlineData("z-index", "calc(-5 / 2)", "-2")]
    [InlineData("z-index", "calc(0 * -1)", "0")]
    // Kept in the range of the property, which a number that is written out has to be in.
    [InlineData("opacity", "calc(1 + 1)", "1")]
    [InlineData("opacity", "calc(0 - 1)", "0")]
    [InlineData("line-height", "calc(0 - 1)", "0")]
    [InlineData("column-count", "calc(0)", "1")]
    [InlineData("font-weight", "calc(1200)", "1000")]
    [InlineData("z-index", "calc(1e12)", "2147483647")]
    // Without a sign on 0, or the last digits of a double, but with more of them than a float has.
    [InlineData("flex-grow", "calc(0 * -1)", "0")]
    [InlineData("opacity", "calc(.923 + .019)", "0.942")]
    [InlineData("line-height", "calc(1.25 / .875)", "1.4285714286")]
    public void A_Calculated_Number_Is_A_Number(string property, string value, string expected) =>
        Assert.Equal(expected, ValueOf(property, $"{property}: {value}"));

    [Theory]
    [InlineData("transform", "translate(1px, 2px) scale(calc(1.25*1.25))", "translate(1px, 2px) scale(1.5625)")]
    [InlineData("box-shadow", "0 0 5px rgba(0, 0, 0, calc(.2 + .3))", "0 0 5px rgba(0, 0, 0, 0.5)")]
    [InlineData("background-color", "rgb(calc(100 * 2) 0 0 / calc(1 / 2))", "rgb(200 0 0 / 0.5)")]
    [InlineData("background-image", "linear-gradient(rgb(calc(100 + 100) 0 0), blue)", "linear-gradient(rgb(200 0 0), blue)")]
    [InlineData("filter", "brightness(calc(1 - 2)) opacity(calc(1 / 2))", "brightness(0) opacity(0.5)")]
    [InlineData("grid-template-columns", "repeat(calc(1 + 1), 10px)", "repeat(2, 10px)")]
    [InlineData("transition-timing-function", "steps(calc(5 / 2))", "steps(3)")]
    public void So_Is_One_In_A_Function_That_Takes_Numbers(string property, string value, string expected) =>
        Assert.Equal(expected, ValueOf(property, $"{property}: {value}"));

    [Theory]
    [InlineData("flex-basis", "calc(100% / 4)", "25%")]
    [InlineData("flex", "1 1 calc(100% / 4)", "1 1 25%")]
    [InlineData("width", "calc(100% / 3)", "33.3333333333%")]
    [InlineData("row-gap", "calc(.25rem * 4)", "1rem")]
    [InlineData("border-radius", "calc(8px * 3) calc(1em / 2)", "24px 0.5em")]
    [InlineData("background-position", "calc(-1 * 20%) 0px", "-20% 0px")]
    [InlineData("animation-delay", "calc(-8 / 8 * 800ms)", "-0.8s")]
    // Only the number of columns has to be an integer, neither the width nor what it is made of.
    [InlineData("columns", "calc(5px * calc(1 / 2)) 2", "2.5px 2")]
    // In a function, whichever it is.
    [InlineData("background-color", "hsl(calc(221deg - 5deg), 14%, calc(14% + 10%))", "hsl(216deg, 14%, 24%)")]
    [InlineData("background-color", "color-mix(in srgb, red calc(0.5 * 100%), blue)", "color-mix(in srgb, red 50%, blue)")]
    [InlineData("background-image", "linear-gradient(calc(45deg * 2), red calc(50% - 20% / 2), blue)", "linear-gradient(90deg, red 40%, blue)")]
    [InlineData("transform", "translateX(calc(-100% * -1)) rotate(calc(1turn / 4))", "translateX(100%) rotate(90deg)")]
    [InlineData("grid-template-columns", "repeat(2, minmax(calc(2px * 5), 1fr))", "repeat(2, minmax(10px, 1fr))")]
    public void A_Calculation_With_One_Unit_Is_A_Value_With_That_Unit(string property, string value, string expected) =>
        Assert.Equal(expected, ValueOf(property, $"{property}: {value}"));

    [Theory]
    // These take no number, so what is calculated here is invalid, and must not turn into a valid 0.
    [InlineData("margin-top", "calc(-1 * 0)")]
    [InlineData("width", "calc(2 * 3)")]
    [InlineData("transform", "translate(calc(0 * -1))")]
    [InlineData("transform", "rotate(calc(1 + 1))")]
    [InlineData("box-shadow", "rgb(0 0 0) calc(0 * 1) 1px 5px")]
    // These depend on the element, on what they are a percentage of, or on another colour.
    [InlineData("width", "calc(100% - 20px)")]
    [InlineData("border-radius", "calc(2rem - 8px)")]
    [InlineData("background-position", "max(10%, 20%) 0px")]
    [InlineData("background-color", "rgb(from red calc(r * .5) g b)")]
    // No functions.
    [InlineData("content", "\"calc(1 + 1)\"")]
    [InlineData("font", "16px \"calc(1 + 1)\", serif")]
    [InlineData("font", "16px \"\\\"calc(1 + 1)\", serif")]
    [InlineData("background-image", "url(\"rgb(calc(1 + 1)\")")]
    [InlineData("opacity", "calc(1 / 0)")]
    public void Everything_Else_Stays_As_It_Is_Written(string property, string value) =>
        Assert.Equal(value, ValueOf(property, $"{property}: {value}"));

    /// <summary>
    /// A function that is not closed goes on to the end of the sheet. The brace of the rule is in it then,
    /// and Chromium drops the declaration.
    /// </summary>
    [Fact]
    public void So_Does_A_Function_That_Is_Not_Closed() =>
        Assert.Equal("calc(1 / 2 }", ValueOf("opacity", "opacity: calc(1 / 2"));

    /// <summary>
    /// Without that brace, the end of the sheet closes the function. A custom property keeps its text as it
    /// is written, and the end of the value that it is filled into closes it.
    /// </summary>
    [Theory]
    [InlineData("opacity", "opacity: calc(1 / 2", "0.5")]
    [InlineData("background-color", "background-color: rgb(calc(100 * 2) 0 0 / calc(1 / 2", "rgb(200 0 0 / 0.5)")]
    [InlineData("opacity", "opacity: var(--half, calc(1 / 2", "0.5")]
    [InlineData("opacity", "opacity: var(--half); --half: calc(1 / 2", "0.5")]
    [InlineData("width", "width: calc(var(--wide) + 1%); --wide: calc(100% - 20px", "calc(calc(100% - 20px + 1%))")]
    [InlineData("font-family", "font-family: var(--brand), serif; --brand: \"Foo", "\"Foo, serif\"")]
    [InlineData("border-top-color", "border: 1px solid var(--brand); --brand: rgb(1, 2, 3", "rgb(1, 2, 3)")]
    [InlineData("opacity", "opacity: var(--half) } @property --half { inherits: false; initial-value: calc(1 / 2", "0.5")]
    [InlineData("--half", "opacity: var(--half); --half: calc(1 / 2", "calc(1 / 2")]
    [InlineData("--copy", "--copy: var(--half); --half: calc(1 / 2", "calc(1 / 2")]
    public void A_Function_That_Ends_With_The_Sheet_Is_Closed(string property, string declarations, string expected) =>
        Assert.Equal(expected, ValueOf(property, declarations, end: string.Empty));

    [Fact]
    public void A_Font_Shorthand_Takes_Calculated_Numbers_Apart()
    {
        const string Font = "font: italic calc(300 + 400) 16px/calc(1.25 / .5) serif";

        Assert.Equal("700", ValueOf("font-weight", Font));
        Assert.Equal("16px", ValueOf("font-size", Font));
        Assert.Equal("2.5", ValueOf("line-height", Font));
        Assert.Equal("serif", ValueOf("font-family", Font));
    }

    /// <summary>A size in em is of the parent's, and a child takes the size and not the calculation.</summary>
    [Fact]
    public void A_Font_Size_Is_Calculated_Before_It_Is_Computed()
    {
        var (engine, element) = Build("font-size: calc(1em * 1.5)");
        var child = element.OwnerDocument!.CreateElement("div");
        element.AppendChild(child);

        Assert.Equal("24px", engine.GetComputedStyle(element).GetPropertyValue("font-size"));
        Assert.Equal("36px", engine.GetComputedStyle(child).GetPropertyValue("font-size"));
    }

    /// <summary>A weight that is not valid as it is written stays invalid.</summary>
    [Theory]
    [InlineData("1200")]
    [InlineData("calc(1px)")]
    [InlineData("(300 + 400)")]
    public void Only_A_Calculated_Weight_Is_Brought_Into_Range(string weight) =>
        Assert.Equal("300", ValueOf("font-weight", $"font-weight: 300; font-weight: {weight}"));

    [Fact]
    public void Custom_Properties_Are_Filled_In_First_And_Stay_As_They_Are_Declared()
    {
        const string Declarations = "--level: calc(1 + 1); --half: .5; z-index: calc(var(--level) + 1); opacity: calc(var(--half) / 2)";

        Assert.Equal("3", ValueOf("z-index", Declarations));
        Assert.Equal("0.25", ValueOf("opacity", Declarations));
        Assert.Equal("calc(1 + 1)", ValueOf("--level", Declarations));
    }

    [Fact]
    public void A_Child_Inherits_The_Number()
    {
        var (engine, element) = Build("line-height: calc(1 + 1); opacity: calc(1 / 2)");
        var child = element.OwnerDocument!.CreateElement("p");
        element.AppendChild(child);

        Assert.Equal("2", engine.GetComputedStyle(child).GetPropertyValue("line-height"));
    }

    /// <summary>This is the view of what the sheet says, before anything is computed.</summary>
    [Fact]
    public void The_Declared_Value_Stays_As_It_Is_Written()
    {
        var (engine, element) = Build("opacity: calc(1 / 2)");

        Assert.Equal("calc(1 / 2)", engine.GetCascadedDeclaredValues(element)["opacity"]);
    }
}
