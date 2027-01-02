using Broiler.Dom;

namespace Broiler.CSS.Dom.Tests;

/// <summary>
/// The shorthand <c>transition</c> sets its longhands (CSS Transitions 2 §transition-shorthand-property).
/// <para>
/// REGRESSION GUARD: a style kept it as it is written, and had no <c>transition-duration</c> then. Bootstrap asks for that to know how
/// long it has to wait, got no number and did not wait at all.
/// </para>
/// </summary>
/// <remarks>The expected values are the ones that Chromium 159 has.</remarks>
public sealed class CssStyleEngineTransitionTests
{
    private static readonly string[] Longhands =
    [
        "transition-property", "transition-duration", "transition-timing-function", "transition-delay", "transition-behavior",
    ];

    /// <summary>An engine with <paramref name="css"/>, and a <c>b</c> with the inline <paramref name="style"/> in a <c>div</c>.</summary>
    private static (CssStyleEngine Engine, DomElement Element) Build(string css, string? style = null)
    {
        var document = new DomDocument();
        var parent = document.CreateElement("div");
        document.AppendChild(parent);
        var element = document.CreateElement("b");
        if (style is not null)
            element.SetAttribute("style", style);
        parent.AppendChild(element);

        var engine = new CssStyleEngine();
        engine.AddStyleSheet(new CssParser().ParseStyleSheet(css));
        return (engine, element);
    }

    /// <summary>What a script has for the <paramref name="properties"/>, and the renderer too where it has a value.</summary>
    private static string ValuesOf((CssStyleEngine Engine, DomElement Element) page, params string[] properties)
    {
        var (rendered, computed) = (page.Engine.GetCascadedStyle(page.Element, includeInlineStyle: true), page.Engine.GetComputedStyle(page.Element));
        Assert.All(properties, property => Assert.Equal(computed.GetPropertyValue(property), rendered.GetValueOrDefault(property, computed.GetPropertyValue(property))));
        return string.Join(" | ", properties.Select(computed.GetPropertyValue));
    }

    [Theory]
    [InlineData("opacity .05s ease-in", "opacity | 0.05s | ease-in | 0s | normal")]
    [InlineData("1s", "all | 1s | ease | 0s | normal")]
    [InlineData("all 1s", "all | 1s | ease | 0s | normal")]
    [InlineData("none", "none | 0s | ease | 0s | normal")]
    [InlineData("none 1s", "none | 1s | ease | 0s | normal")]
    // The first time is the duration, unless it is negative.
    [InlineData("opacity 200ms ease 1s", "opacity | 0.2s | ease | 1s | normal")]
    [InlineData("-1s opacity 2s", "opacity | 2s | ease | -1s | normal")]
    [InlineData("opacity calc(1s / 4) calc(100ms + 1s)", "opacity | 0.25s | ease | 1.1s | normal")]
    [InlineData("2s ease-in display 1s allow-discrete", "display | 2s | ease-in | 1s | allow-discrete")]
    // Each longhand is a list with a value for every transition.
    [InlineData("opacity 1s, width 2s ease-in 1s", "opacity, width | 1s, 2s | ease, ease-in | 0s, 1s | normal, normal")]
    [InlineData("display 1s allow-discrete, 2s", "display, all | 1s, 2s | ease, ease | 0s, 0s | allow-discrete, normal")]
    // The functions
    [InlineData("opacity 1s cubic-bezier(.4,0,.2,1)", "opacity | 1s | cubic-bezier(0.4, 0, 0.2, 1) | 0s | normal")]
    [InlineData("opacity 1s cubic-bezier(0, 2, 1, -1) 2s, width 3s", "opacity, width | 1s, 3s | cubic-bezier(0, 2, 1, -1), ease | 2s, 0s | normal, normal")]
    [InlineData("opacity 1s steps(4, jump-none)", "opacity | 1s | steps(4, jump-none) | 0s | normal")]
    [InlineData("opacity 1s steps(4, end), width 1s steps(2,start)", "opacity, width | 1s, 1s | steps(4), steps(2, start) | 0s, 0s | normal, normal")]
    [InlineData("opacity 1s step-start, width 1s step-end", "opacity, width | 1s, 1s | steps(1, start), steps(1) | 0s, 0s | normal, normal")]
    [InlineData("opacity 1s linear", "opacity | 1s | linear | 0s | normal")]
    [InlineData("opacity 1s linear(0, .5, 1) 2s", "opacity | 1s | linear(0 0%, 0.5 50%, 1 100%) | 2s | normal")]
    [InlineData("opacity 1s linear(0, 20% 40% .5, .7, .8, 1)", "opacity | 1s | linear(0 0%, 0.5 20%, 0.5 40%, 0.7 60%, 0.8 80%, 1 100%) | 0s | normal")]
    [InlineData("opacity 1s linear(0 50%, .5 20%, .7, 1 10%)", "opacity | 1s | linear(0 50%, 0.5 50%, 0.7 50%, 1 50%) | 0s | normal")]
    // Keywords, units, functions and the names of properties are the same in any case.
    [InlineData("ALL 1S EASE-IN 500MS", "all | 1s | ease-in | 0.5s | normal")]
    [InlineData("None 1s", "none | 1s | ease | 0s | normal")]
    [InlineData("Display 1s Allow-Discrete STEPS(4, JUMP-BOTH)", "display | 1s | steps(4, jump-both) | 0s | allow-discrete")]
    [InlineData("OPACITY 1s Cubic-Bezier(0, 0, 1, 1), BackGround 1s, -WEBKIT-Transform 1s", "opacity, background, -webkit-transform | 1s, 1s, 1s | cubic-bezier(0, 0, 1, 1), ease, ease | 0s, 0s, 0s | normal, normal, normal")]
    // Any other name stays as it is written, and so does a custom property.
    [InlineData("Foo 1s, --Foo 2s, --Opacity 3s, -MOZ-Transform 4s", "Foo, --Foo, --Opacity, -MOZ-Transform | 1s, 2s, 3s, 4s | ease, ease, ease, ease | 0s, 0s, 0s, 0s | normal, normal, normal, normal")]
    // A word is a keyword as long as that has not been given, and a name then.
    [InlineData("EASE Ease 1s", "Ease | 1s | ease | 0s | normal")]
    [InlineData("normal 1s normal", "normal | 1s | ease | 0s | normal")]
    public void It_Sets_Its_Longhands(string transition, string expected)
    {
        Assert.Equal(expected, ValuesOf(Build($"b {{ transition: {transition} }}"), Longhands));
        Assert.Equal(expected, ValuesOf(Build("", $"transition: {transition}"), Longhands));
        Assert.Equal(expected, ValuesOf(Build($"b {{ --t: {transition}; transition: var(--t) }}"), Longhands));
        Assert.Equal(expected, ValuesOf(Build($"b {{ -webkit-transition: {transition} }}"), Longhands));
    }

    /// <summary>It competes for each of its longhands, and resets those that it leaves out.</summary>
    [Theory]
    [InlineData("b { transition-duration: 5s; transition-delay: 3s; transition-behavior: allow-discrete; transition: opacity 1s }", "opacity | 1s | ease | 0s | normal")]
    [InlineData("b { transition: opacity 1s 2s; transition-duration: 5s; transition-property: width }", "width | 5s | ease | 2s | normal")]
    [InlineData("div b { transition: none } b { transition: opacity 1s }", "none | 0s | ease | 0s | normal")]
    [InlineData("div b { transition: opacity 1s } b { transition-duration: 5s }", "opacity | 1s | ease | 0s | normal")]
    [InlineData("b { transition: opacity 1s; transition: width 1s 2s 3s; transition: none, width 1s }", "opacity | 1s | ease | 0s | normal")]
    [InlineData("b { transition: opacity 1s; all: initial; transition-delay: 3s }", "all | 0s | ease | 3s | normal")]
    // Importance
    [InlineData("b { transition: opacity 1s !important; transition: width 2s; transition-duration: 5s }", "opacity | 1s | ease | 0s | normal")]
    [InlineData("b { transition-duration: 5s !important; transition: opacity 1s }", "opacity | 5s | ease | 0s | normal")]
    [InlineData("b { transition: opacity 1s !important; transition-duration: 5s !important }", "opacity | 5s | ease | 0s | normal")]
    // A variable
    [InlineData("b { --t: 2s; transition: opacity var(--t) 1s }", "opacity | 2s | ease | 1s | normal")]
    [InlineData("b { --t: 2s; transition-property: width; transition: opacity var(--t); transition-delay: 3s }", "opacity | 2s | ease | 3s | normal")]
    [InlineData("b { --p: OPACITY, Foo; --e: EASE-IN; transition: var(--p) .5S var(--e) }", "opacity, Foo | 0s, 0.5s | ease, ease-in | 0s, 0s | normal, normal")]
    [InlineData("b { transition: width 2s; transition-delay: 3s; transition: opacity var(--none) }", "all | 0s | ease | 0s | normal")]
    // It is not inherited, unless it says so.
    [InlineData("div { transition: opacity 3s } b { transition-delay: 1s }", "all | 0s | ease | 1s | normal")]
    [InlineData("div { transition: opacity 3s } b { transition: inherit }", "opacity | 3s | ease | 0s | normal")]
    [InlineData("div { transition: opacity 3s } b { transition-duration: inherit }", "all | 3s | ease | 0s | normal")]
    // The older name is another one for the same.
    [InlineData("b { -webkit-transition: width 2s; transition: opacity 1s }", "opacity | 1s | ease | 0s | normal")]
    [InlineData("b { transition: opacity 1s; -webkit-transition: width 2s }", "width | 2s | ease | 0s | normal")]
    [InlineData("b { transition-delay: 3s; -webkit-transition: width 2s; transition-duration: 5s }", "width | 5s | ease | 0s | normal")]
    [InlineData("b { --t: 2s; transition: opacity 1s 3s; -webkit-transition: width var(--t) }", "width | 2s | ease | 0s | normal")]
    [InlineData("b { transition: opacity 1s; -webkit-transition: width var(--none) }", "all | 0s | ease | 0s | normal")]
    [InlineData("b { -webkit-transition: width 2s !important; transition: opacity 1s }", "width | 2s | ease | 0s | normal")]
    [InlineData("div { transition: opacity 3s } b { transition: width 1s; -webkit-transition: inherit }", "opacity | 3s | ease | 0s | normal")]
    public void The_Cascade_Is_That_Of_The_Longhands(string css, string expected) => Assert.Equal(expected, ValuesOf(Build(css), Longhands));

    /// <summary>
    /// HtmlBridge has the declarations of a style in maps of its own, with their priority. They are not computed there: for
    /// <c>element.style</c>, Chromium has <c>200ms</c> and <c>step-end</c>, too.
    /// </summary>
    [Fact]
    public void A_Map_Gets_The_Longhands_With_Their_Priority()
    {
        var declarations = new Dictionary<string, string> { ["transition"] = "opacity 200ms step-end !important", ["transition-delay"] = "5s" };

        CssStyleEngine.ExpandShorthands(declarations);

        Assert.Equal(
            ("opacity !important", "200ms !important", "step-end !important", "5s", "normal !important"),
            (declarations["transition-property"], declarations["transition-duration"], declarations["transition-timing-function"],
                declarations["transition-delay"], declarations["transition-behavior"]));
    }
}
