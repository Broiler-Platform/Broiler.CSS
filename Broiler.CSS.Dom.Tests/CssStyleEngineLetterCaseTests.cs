using Broiler.Dom;

namespace Broiler.CSS.Dom.Tests;

/// <summary>
/// CSS has its keywords in any letter case, and a style has them in lower case, for the renderer and for script. Names that a
/// page gives are what they are written as.
/// <para>
/// REGRESSION GUARD: a style had them as they are written, and layout compares most of them with lower case. An element with
/// <c>display: BLOCK</c> was not there, and <c>float: LEFT</c> and <c>margin: 0 AUTO</c> did nothing.
/// </para>
/// </summary>
/// <remarks>The values are Chromium's, in the engine's spelling.</remarks>
public sealed class CssStyleEngineLetterCaseTests
{
    private static (CssStyleEngine Engine, DomElement Element) Build(string sheet, string? inline = null)
    {
        var document = new DomDocument();
        var html = document.CreateElement("html");
        document.AppendChild(html);
        var element = document.CreateElement("div");
        if (inline is not null)
            element.SetAttribute("style", inline);
        html.AppendChild(element);

        var engine = new CssStyleEngine();
        engine.AddStyleSheet(new CssParser().ParseStyleSheet(sheet));
        return (engine, element);
    }

    private static void AssertStyle(string expected, string sheet, string? inline = null)
    {
        var (engine, element) = Build(sheet, inline);
        var cascaded = engine.GetCascadedStyle(element, includeInlineStyle: true);
        var computed = engine.GetComputedStyle(element);
        foreach (var part in expected.Split("; "))
        {
            var property = part[..part.IndexOf(':')];
            Assert.Equal(part, $"{property}: {computed.GetPropertyValue(property)}");
            Assert.Equal(part, $"{property}: {cascaded.GetValueOrDefault(property)}");
        }
    }

    [Theory]
    [InlineData("DISPLAY: BLOCK; Float: Left; position: ABSOLUTE; text-align: CENTER", "display: block; float: left; position: absolute; text-align: center")]
    [InlineData("display: \\62lock; width: 100PX", "display: block; width: 100px")]
    [InlineData("margin: 10PX AUTO", "margin-top: 10px; margin-right: auto; margin-bottom: 10px; margin-left: auto")]
    [InlineData("border: THICK Dotted RED", "border-left-width: thick; border-left-style: dotted; border-left-color: red")]
    [InlineData("margin-inline-start: AUTO; writing-mode: VERTICAL-RL", "margin-top: auto; writing-mode: vertical-rl")]
    [InlineData("-webkit-box-orient: VERTICAL", "-webkit-box-orient: vertical")]
    // A shorthand has a name and a keyword that is the same word but for the letter case.
    [InlineData("animation: LINEAR Linear 1S", "animation: linear Linear 1s")]
    [InlineData("grid-area: SPAN 2 / Main; counter-reset: Chapter", "grid-area: span 2 / Main; counter-reset: Chapter")]
    [InlineData("font-family: Arial, SERIF; quotes: 'A' 'B'", "font-family: Arial, serif; quotes: 'A' 'B'")]
    // What a variable stands for is a keyword only where it is used.
    [InlineData("--Own: BLOCK; display: var(--Own)", "--Own: BLOCK; display: block")]
    [InlineData("--w: 10PX AUTO; margin: var(--w)", "margin-top: 10px; margin-left: auto")]
    [InlineData("--c: RED; border: 1PX SOLID var(--c)", "border-top-width: 1px; border-top-style: solid; border-top-color: red")]
    public void A_Style_Has_Keywords_In_Lower_Case(string declarations, string expected)
    {
        AssertStyle(expected, $"div {{ {declarations} }}");
        AssertStyle(expected, "", declarations);
    }

    /// <summary>One that every property takes. What asks for it by its name finds it.</summary>
    [Fact]
    public void A_Keyword_Of_Every_Property()
    {
        AssertStyle("display: inline", "div { display: BLOCK } div { display: INITIAL }");
        Assert.Equal("inherit", Build("div { color: INHERIT }") is var (engine, element) ? engine.GetCascadedDeclaredValues(element)["color"] : null);
    }

    /// <summary>A KELVIN SIGN is no <c>k</c>, so this is no value, and the one before it counts.</summary>
    [Fact]
    public void Letters_Of_Other_Scripts() => AssertStyle("display: flex", "div { display: FLEX; display: bloc\u212A }");
}
