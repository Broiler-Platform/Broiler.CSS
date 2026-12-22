using Broiler.Dom;

namespace Broiler.CSS.Dom.Tests;

/// <summary>
/// A declaration that its <c>var()</c> or <c>env()</c> makes invalid is <c>unset</c> (CSS Values 5
/// §invalid-substitution): the property is inherited or has its initial value, and no earlier declaration
/// comes back.
/// <para>
/// REGRESSION GUARD: a longhand had an empty value then, or the <c>var()</c> as it is written. The text of a
/// Bootstrap card was not drawn, as Bootstrap writes <c>color: var(--bs-card-color)</c> and
/// <c>--bs-card-color: ;</c> for a card that has no color of its own.
/// </para>
/// </summary>
/// <remarks>
/// The expected values are the ones Chromium computes. <see cref="CssStyleEngineShorthandVariableTests"/> has
/// the shorthands.
/// </remarks>
public sealed class CssStyleEngineInvalidVariableTests
{
    private const string Parent =
        "--empty: ; --loop: var(--loop); --lost: var(--undefined); --word: foo; --number: 5; --red: red; " +
        "color: teal; font-size: 20px; font-weight: 700; text-align: right; width: 300px; opacity: 0.5;";

    private static (CssStyleEngine Engine, DomElement Element) Build(string declarations, string inlineStyle = "")
    {
        var document = new DomDocument();
        var html = document.CreateElement("html");
        document.AppendChild(html);
        var section = document.CreateElement("section");
        html.AppendChild(section);
        var element = document.CreateElement("div");
        element.SetAttribute("style", inlineStyle);
        section.AppendChild(element);

        var engine = new CssStyleEngine();
        engine.AddStyleSheet(new CssParser().ParseStyleSheet("div { display: block; }"), CssOrigin.UserAgent);
        engine.AddStyleSheet(new CssParser().ParseStyleSheet(
            $"section {{ {Parent} }} div, div::before {{ {declarations} }}"));
        return (engine, element);
    }

    /// <summary>Asserts that an element has the <paramref name="expected"/> values, to the renderer and to a script.</summary>
    private static void AssertStyle(string expected, string declarations, string inlineStyle = "")
    {
        var (engine, element) = Build(declarations, inlineStyle);
        var names = expected.Split("; ").Select(static declaration => declaration[..declaration.IndexOf(':')]).ToArray();

        var cascaded = engine.GetCascadedStyle(element, includeInlineStyle: true);
        Assert.Equal(expected, Style(name => cascaded.GetValueOrDefault(name)));
        var computed = engine.GetComputedStyle(element);
        Assert.Equal(expected, Style(name => computed.GetPropertyValue(name)));

        // The marker of an invalid value has noncharacters, and the test runner can lose a failure with one in
        // its message.
        string Style(Func<string, string?> valueOf) => string.Join("; ", names.Select(name => $"{name}: {valueOf(name)}"))
            .Replace('\uFFFE', '?').Replace('\uFFFF', '?');
    }

    [Theory]
    [InlineData("var(--empty)")]
    [InlineData("var(--undefined)")]
    [InlineData("VAR( --undefined )")]
    [InlineData("var(--loop)")]
    [InlineData("var(--lost)")]
    [InlineData("var(--undefined, var(--empty))")]
    [InlineData("var(--undefined,)")]
    [InlineData("env(undefined)")]
    [InlineData("red var(--undefined)")]
    public void An_Invalid_Longhand_Is_Unset(string value)
    {
        // Inherited, and not the value declared before.
        AssertStyle("color: teal; font-size: 20px; font-weight: 700; text-align: right",
            "color: red; font-size: 9px; font-weight: 400; text-align: left; " +
            $"color: {value}; font-size: {value}; font-weight: {value}; text-align: {value};");
        // Initial, and not the parent's. The display is not the one of a div either.
        AssertStyle("width: auto; opacity: 1; display: inline; background-color: rgba(0, 0, 0, 0); margin-left: 0px",
            "width: 9px; opacity: 0.1; background-color: red; margin-left: 9px; " +
            $"width: {value}; opacity: {value}; display: {value}; background-color: {value}; margin-left: {value};");
    }

    /// <summary>What a declaration that is written out is dropped for makes this one invalid as well.</summary>
    [Theory]
    [InlineData("display: var(--word)", "display: inline")]
    [InlineData("float: left; float: var(--word)", "float: none")]
    [InlineData("text-align: left; text-align: var(--word)", "text-align: right")]
    [InlineData("font-weight: 400; font-weight: var(--word)", "font-weight: 700")]
    [InlineData("width: 9px; width: var(--number)", "width: auto")] // a length needs a unit
    [InlineData("width: 9px; width: var(--word)", "width: auto")]
    [InlineData("height: 9px; height: calc(100% - var(--number))", "height: auto")]
    [InlineData("min-width: 9px; min-width: var(--word)", "min-width: 0px")]
    [InlineData("max-height: 9px; max-height: calc(100% - var(--number))", "max-height: none")]
    public void A_Longhand_Is_Checked_With_Its_Variables_Filled_In(string declarations, string expected) =>
        AssertStyle(expected, declarations);

    [Theory]
    [InlineData("color: var(--red)", "color: red")]
    [InlineData("color: var(--undefined, red)", "color: red")]
    [InlineData("color: var(--empty) red var(--empty)", "color: red")]
    [InlineData("content: \"var(--undefined)\"", "content: \"var(--undefined)\"")]
    [InlineData("font-family: var(--word), serif", "font-family: foo, serif")]
    // A keyword can come from a fallback.
    [InlineData("color: var(--undefined, inherit)", "color: teal")]
    [InlineData("color: var(--undefined, initial)", "color: rgb(0, 0, 0)")]
    [InlineData("width: var(--undefined, inherit)", "width: 300px")]
    public void A_Valid_Longhand_Has_Its_Value(string declarations, string expected) =>
        AssertStyle(expected, declarations);

    [Fact]
    public void It_Is_The_Same_In_An_Inline_Style_And_A_Pseudo_Element()
    {
        AssertStyle("color: teal; width: auto", "color: red; width: 9px;", "color: var(--empty); width: var(--undefined)");

        var (engine, element) = Build("color: var(--undefined); width: var(--empty); content: \"x\";", "color: navy");
        var before = engine.GetCascadedStyle(element, "::before");
        Assert.Equal(("navy", "auto"), (before["color"], before["width"]));
    }

    /// <summary>The renderer has an initial value of its own for what the engine has none for.</summary>
    [Fact]
    public void What_Has_No_Initial_Value_Here_Is_Left_Out()
    {
        var (engine, element) = Build("box-shadow: var(--empty); transition: var(--undefined);");

        var cascaded = engine.GetCascadedStyle(element);
        Assert.DoesNotContain("box-shadow", cascaded.Keys);
        Assert.DoesNotContain("transition", cascaded.Keys);
    }

    /// <summary>This is the view of what the sheet says, before anything is substituted.</summary>
    [Fact]
    public void The_Declared_Value_Stays_As_It_Is_Written()
    {
        var (engine, element) = Build("color: var(--undefined);");

        Assert.Equal("var(--undefined)", engine.GetCascadedDeclaredValues(element)["color"]);
    }
}
