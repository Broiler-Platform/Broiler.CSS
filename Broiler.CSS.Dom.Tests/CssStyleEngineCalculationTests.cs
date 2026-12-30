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

    /// <summary>
    /// A function needs no white space next to it, and minifiers leave it out. What it comes out as is a value of its
    /// own all the same.
    /// <para>
    /// REGRESSION GUARD: it was put right against its neighbour. <c>calc(1px + 1px)3px</c> was <c>2px3px</c>, which is
    /// no length, and <c>z-index: calc(1 + 1)3</c> was 23.
    /// </para>
    /// </summary>
    [Theory]
    [InlineData("background-position", "calc(1px + 1px)3px", "2px 3px")]
    [InlineData("background-position", "calc(1px + 1px)-3px", "2px -3px")]
    [InlineData("background-position", "calc(1px + 1px)+3px", "2px +3px")]
    [InlineData("background-position", "calc(1px + 1px).5px", "2px .5px")]
    [InlineData("background-position", "calc(1px + 1px)center", "2px center")]
    [InlineData("background-position", "calc(1px + 1px)\\63 enter", "2px center")]
    [InlineData("grid-row-start", "calc(1 + 1)\\66 oo", "2 \\66 oo")]
    [InlineData("background-position", "calc(50% / 2)3px", "25% 3px")]
    [InlineData("background-position", "calc(1px + 1px)calc(1px + 2px)", "2px 3px")]
    [InlineData("background-position", "calc(1px + 1px)calc(100% - 3px)", "2px calc(100% - 3px)")]
    [InlineData("box-shadow", "0 0 calc(1px + 1px)#f00", "0 0 2px #f00")]
    [InlineData("flex", "calc(1 + 1).5 0%", "2 .5 0%")]
    // The same goes for what comes before it.
    [InlineData("background-position", "5%calc(1px + 1px)", "5% 2px")]
    [InlineData("background-position", "calc(100% - 3px)calc(1px + 1px)", "calc(100% - 3px) 2px")]
    // In a function, whichever it is.
    [InlineData("background-color", "rgb(calc(100 * 2)0 0/calc(1 / 2))", "rgb(200 0 0/0.5)")]
    [InlineData("background-image", "linear-gradient(red calc(10px * 2)calc(50% / 2), blue)", "linear-gradient(red 20px 25%, blue)")]
    // With a variable in it. Where one is next to it, white space has gone in already.
    [InlineData("background-position", "calc(var(--one) + 1px)3px", "2px 3px")]
    [InlineData("box-shadow", "0 calc(-1*var(--one))0 red", "0 -1px 0 red")]
    [InlineData("box-shadow", "0 0 calc(var(--one) + 1px)var(--one)red", "0 0 2px 1px red")]
    public void What_Touches_A_Calculation_Stays_Apart_From_Its_Value(string property, string value, string expected) =>
        Assert.Equal(expected, ValueOf(property, $"--one: 1px; {property}: {value}"));

    [Theory]
    [InlineData("transition-duration", "1s,calc(1s / 2),1s", "1s,0.5s,1s")]
    [InlineData("grid-area", "1/calc(1 + 1)/3", "1/2/3")]
    [InlineData("grid-template-columns", "[a]calc(1px + 1px)[b]", "[a]2px[b]")]
    [InlineData("text-indent", "round(2*calc(1px + 1px)*3, 1px)", "round(2*2px*3, 1px)")]
    [InlineData("border-radius", "5%\ncalc(1px + 1px)\t3px", "5%\n2px\t3px")]
    public void Nothing_Goes_In_Where_The_Value_Is_Apart_Already(string property, string value, string expected) =>
        Assert.Equal(expected, ValueOf(property, $"{property}: {value}"));

    /// <summary>The shorthands are split at white space, and each side of the first one had all of <c>2px3px</c>.</summary>
    [Theory]
    [InlineData("margin: calc(1px + 1px)3px", "margin: 2px 3px; margin-top: 2px; margin-right: 3px; margin-bottom: 2px; margin-left: 3px")]
    [InlineData("margin: calc(1px + 1px)/**/3px", "margin-top: 2px; margin-right: 3px")]
    [InlineData("padding: 1px calc(2px*2)5px", "padding-top: 1px; padding-right: 4px; padding-bottom: 5px; padding-left: 4px")]
    [InlineData("inset: 5%calc(1px + 1px)calc(50% / 2)calc(1px + 2px)", "top: 5%; right: 2px; bottom: 25%; left: 3px")]
    [InlineData("border: calc(1px + 1px)solid red", "border-top-width: 2px; border-top-style: solid; border-top-color: red")]
    [InlineData("border-left: calc(1px + 1px)#f00 solid", "border-left-width: 2px; border-left-style: solid; border-left-color: #f00")]
    [InlineData("outline: rgb(0 0 0)calc(1px + 1px)solid", "outline-width: 2px; outline-style: solid; outline-color: rgb(0 0 0)")]
    [InlineData("font: calc(300 + 400)calc(8px * 2)/calc(1.25 / .5)\"A B\"",
        "font-weight: 700; font-size: 16px; line-height: 2.5; font-family: \"A B\"")]
    [InlineData("font: calc(8px * 2)'A B'", "font-size: 16px; font-family: 'A B'")]
    [InlineData("background: url(a.png)calc(1px + 1px)3px/calc(2px * 2)5px no-repeat",
        "background-image: url(a.png); background-position: 2px 3px; background-size: 4px 5px; background-repeat: no-repeat")]
    // The flow-relative ones are as well.
    [InlineData("margin-inline: calc(1px + 1px)3px", "margin-left: 2px; margin-right: 3px")]
    [InlineData("direction: rtl; padding-inline: calc(1px + 1px)3px", "padding-left: 3px; padding-right: 2px")]
    [InlineData("inset-block: 5%calc(1px + 1px)", "top: 5%; bottom: 2px")]
    [InlineData("scroll-margin-block: calc(1px + 1px)calc(1px + 2px)", "scroll-margin-top: 2px; scroll-margin-bottom: 3px")]
    [InlineData("border-inline-end: calc(1px + 1px)solid red", "border-right-width: 2px; border-right-style: solid; border-right-color: red")]
    public void A_Shorthand_Is_Split_Next_To_A_Calculation(string declarations, string expected) =>
        Assert.All(expected.Split("; "), longhand =>
        {
            var property = longhand[..longhand.IndexOf(':')];
            Assert.Equal(longhand, $"{property}: {ValueOf(property, declarations)}");
        });

    [Theory]
    // These take no number, and what is calculated must not turn into a valid 0.
    [InlineData("margin-top", "1px", "calc(-1 * 0)")]
    [InlineData("text-indent", "1px", "calc(2 * 3)")]
    [InlineData("transform", "none", "translate(calc(0 * -1))")]
    [InlineData("transform", "none", "rotate(calc(1 + 1))")]
    [InlineData("box-shadow", "none", "rgb(0 0 0) calc(0 * 1) 1px 5px")]
    // Nor must it turn into a valid value with what touches it. This was 23, 0.5%, 2px, +2px and .5.
    [InlineData("z-index", "1", "calc(1 + 1)3")]
    [InlineData("opacity", "0.1", "calc(1 / 2)%")]
    [InlineData("line-height", "1", "calc(1 + 1)px")]
    [InlineData("margin-top", "1px", "+calc(1px + 1px)")]
    [InlineData("flex-grow", "1", ".calc(1 + 4)")]
    // An address without quotes has no white space in it.
    [InlineData("background-image", "none", "url(calc(1px + 1px)3px)")]
    public void An_Invalid_Value_With_A_Calculation_Does_Not_Count(string property, string valid, string invalid) =>
        Assert.Equal(valid, ValueOf(property, $"{property}: {valid}; {property}: {invalid}"));

    [Theory]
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
    [InlineData("content", "\"calc(1px + 1px)3px\"")]
    [InlineData("background-image", "url(\"calc(1px + 1px)3px\")")]
    [InlineData("opacity", "calc(1 / 0)")]
    public void Everything_Else_Stays_As_It_Is_Written(string property, string value) =>
        Assert.Equal(value, ValueOf(property, $"{property}: {value}"));

    /// <summary>
    /// A function that is not closed goes on to the end of the sheet. The brace of the rule is in it then, which
    /// is invalid, and the declaration before it counts.
    /// </summary>
    [Fact]
    public void A_Function_That_Is_Not_Closed_Is_Dropped() =>
        Assert.Equal("0.3", ValueOf("opacity", "opacity: 0.3; opacity: calc(1 / 2"));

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
