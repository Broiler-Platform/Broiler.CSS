using Broiler.Dom;

namespace Broiler.CSS.Dom.Tests;

/// <summary>
/// A math function that comes out as a number is that number in a style (CSS Values 4 §10.11).
/// <para>
/// REGRESSION GUARD: it used to stay as it was written, and layout, which reads a number as a number,
/// took no notice of it. <c>flex-grow: calc(1 + 1)</c> left a box without a width and
/// <c>opacity: calc(1 / 2)</c> left it opaque; <c>rgba(0, 0, 0, calc(1 / 2))</c> was no colour.
/// </para>
/// </summary>
/// <remarks>The expected values are the ones Chromium computes.</remarks>
public sealed class CssStyleEngineCalculationTests
{
    private static (CssStyleEngine Engine, DomElement Element) Build(string declarations)
    {
        var document = new DomDocument();
        var html = document.CreateElement("html");
        document.AppendChild(html);
        var element = document.CreateElement("div");
        html.AppendChild(element);

        var engine = new CssStyleEngine();
        engine.AddStyleSheet(new CssParser().ParseStyleSheet($"div {{ {declarations} }}"));
        return (engine, element);
    }

    /// <summary>What <paramref name="property"/> is to the renderer, and has to be to a script too.</summary>
    private static string? ValueOf(string property, string declarations)
    {
        var (engine, element) = Build(declarations);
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
    [InlineData("grid-template-columns", "repeat(calc(1 + 1), minmax(calc(1px + 1px), 1fr))", "repeat(2, minmax(calc(1px + 1px), 1fr))")]
    [InlineData("transition-timing-function", "steps(calc(5 / 2))", "steps(3)")]
    public void So_Is_One_In_A_Function_That_Takes_Numbers(string property, string value, string expected) =>
        Assert.Equal(expected, ValueOf(property, $"{property}: {value}"));

    [Theory]
    // These take no number, so what is calculated here is invalid, and must not turn into a valid 0.
    [InlineData("margin-top", "calc(-1 * 0)")]
    [InlineData("width", "calc(2 * 3)")]
    [InlineData("transform", "translate(calc(0 * -1))")]
    [InlineData("transform", "rotate(calc(1 + 1))")]
    [InlineData("box-shadow", "rgb(0 0 0) calc(0 * 1) 1px 5px")]
    // Lengths are for layout to calculate, and a channel of another colour for who reads that.
    [InlineData("flex", "1 1 calc(100% / 3)")]
    [InlineData("width", "calc(10px * (1 + 1))")]
    [InlineData("columns", "calc(10px * calc(1 / 2)) 2")]
    [InlineData("background-color", "rgb(from red calc(r * .5) g b)")]
    // No functions.
    [InlineData("content", "\"calc(1 + 1)\"")]
    [InlineData("font", "16px \"calc(1 + 1)\", serif")]
    [InlineData("font", "16px \"\\\"calc(1 + 1)\", serif")]
    [InlineData("background-image", "url(\"rgb(calc(1 + 1)\")")]
    [InlineData("opacity", "calc(1 / 0)")]
    [InlineData("opacity", "calc(1 / 2")]
    public void Everything_Else_Stays_As_It_Is_Written(string property, string value) =>
        Assert.Equal(value, ValueOf(property, $"{property}: {value}"));

    [Fact]
    public void A_Font_Shorthand_Takes_Calculated_Numbers_Apart()
    {
        const string Font = "font: italic calc(300 + 400) 16px/calc(1.25 / .5) serif";

        Assert.Equal("700", ValueOf("font-weight", Font));
        Assert.Equal("16px", ValueOf("font-size", Font));
        Assert.Equal("2.5", ValueOf("line-height", Font));
        Assert.Equal("serif", ValueOf("font-family", Font));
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
