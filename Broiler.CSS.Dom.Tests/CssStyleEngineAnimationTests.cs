using Broiler.Dom;

namespace Broiler.CSS.Dom.Tests;

/// <summary>
/// The shorthand <c>animation</c> sets its longhands (CSS Animations 1 §animation).
/// <para>
/// REGRESSION GUARD: a style kept it as it is written, and had no <c>animation-name</c> then. Layout and scripts go by the longhands, so an
/// animation that a page sets the usual way had no effect.
/// </para>
/// </summary>
/// <remarks>The expected values are the ones that Chromium 159 has.</remarks>
public sealed class CssStyleEngineAnimationTests
{
    private static readonly string[] Longhands =
    [
        "animation-duration", "animation-timing-function", "animation-delay", "animation-iteration-count",
        "animation-direction", "animation-fill-mode", "animation-play-state", "animation-name",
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
    [InlineData("k", "0s | ease | 0s | 1 | normal | none | running | k")]
    [InlineData("1s k", "1s | ease | 0s | 1 | normal | none | running | k")]
    [InlineData("k 1s 2s ease-in 3 reverse both paused", "1s | ease-in | 2s | 3 | reverse | both | paused | k")]
    [InlineData("none", "0s | ease | 0s | 1 | normal | none | running | none")]
    [InlineData("k 1s -1s 0.5", "1s | ease | -1s | 0.5 | normal | none | running | k")]
    [InlineData("calc(1s * 2) k", "2s | ease | 0s | 1 | normal | none | running | k")]
    [InlineData("1s steps(4) k", "1s | steps(4) | 0s | 1 | normal | none | running | k")]
    // A word is a keyword as long as that has not been given, and the name then.
    [InlineData("1s ease ease", "1s | ease | 0s | 1 | normal | none | running | ease")]
    [InlineData("infinite infinite 1s", "1s | ease | 0s | infinite | normal | none | running | infinite")]
    [InlineData("1s both forwards", "1s | ease | 0s | 1 | normal | both | running | forwards")]
    [InlineData("1s paused paused", "1s | ease | 0s | 1 | normal | none | paused | paused")]
    [InlineData("1s auto", "1s | ease | 0s | 1 | normal | none | running | auto")]
    [InlineData("EASE Ease 1S", "1s | ease | 0s | 1 | normal | none | running | Ease")]
    // Each longhand is a list with a value for every animation.
    [InlineData("a 1s, b 2s 1s infinite", "1s, 2s | ease, ease | 0s, 1s | 1, infinite | normal, normal | none, none | running, running | a, b")]
    [InlineData("a 1s linear, none", "1s, 0s | linear, ease | 0s, 0s | 1, 1 | normal, normal | none, none | running, running | a, none")]
    public void It_Sets_Its_Longhands(string animation, string expected)
    {
        Assert.Equal(expected, ValuesOf(Build($"b {{ animation: {animation} }}"), Longhands));
        Assert.Equal(expected, ValuesOf(Build("", $"animation: {animation}"), Longhands));
        Assert.Equal(expected, ValuesOf(Build($"b {{ --a: {animation}; animation: var(--a) }}"), Longhands));
        Assert.Equal(expected, ValuesOf(Build($"b {{ -webkit-animation: {animation} }}"), Longhands));
    }

    /// <summary>It competes for each of its longhands, and resets those that it leaves out.</summary>
    [Theory]
    [InlineData("b { animation-name: x; animation-delay: 5s; animation: k 1s }", "animation-name animation-delay", "k | 0s")]
    [InlineData("b { animation: k 1s 2s; animation-name: x; animation-duration: 5s }", "animation-name animation-duration animation-delay", "x | 5s | 2s")]
    [InlineData("div b { animation: none } b { animation: k 1s }", "animation-name animation-duration", "none | 0s")]
    [InlineData("b { animation-name: x !important; animation: k 1s }", "animation-name animation-duration", "x | 1s")]
    [InlineData("b { animation: k 1s !important; animation: l 2s }", "animation-name animation-duration", "k | 1s")]
    [InlineData("b { animation: k 1s; animation: 1s k l }", "animation-name animation-duration", "k | 1s")]
    [InlineData("b { animation-timeline: none; animation-range: 10% 20%; animation: k 1s }", "animation-timeline animation-range-start animation-range-end", "auto | normal | normal")]
    [InlineData("b { animation-composition: add; animation: k 1s }", "animation-composition", "add")]
    [InlineData("b { animation: k 1s; all: initial }", "animation-name animation-duration", "none | 0s")]
    // A variable
    [InlineData("b { --t: 2s; animation: k var(--t) 1s }", "animation-name animation-duration animation-delay", "k | 2s | 1s")]
    [InlineData("b { --t: 2s; animation: k var(--t); animation-name: x }", "animation-name animation-duration", "x | 2s")]
    [InlineData("b { animation-name: x; animation: k var(--none) }", "animation-name animation-duration", "none | 0s")]
    // It is not inherited, unless it says so.
    [InlineData("div { animation: k 3s }", "animation-name animation-duration", "none | 0s")]
    [InlineData("div { animation: k 3s } b { animation: inherit }", "animation-name animation-duration animation-delay", "k | 3s | 0s")]
    [InlineData("div { animation: k 3s } b { animation: l 1s; animation: unset }", "animation-name animation-duration", "none | 0s")]
    public void The_Cascade_Is_That_Of_The_Longhands(string css, string properties, string expected) => Assert.Equal(expected, ValuesOf(Build(css), properties.Split(' ')));

    /// <summary>HtmlBridge has the declarations of a style in maps of its own, with their priority.</summary>
    [Fact]
    public void A_Map_Gets_The_Longhands_With_Their_Priority()
    {
        var declarations = new Dictionary<string, string> { ["animation"] = "k 1s !important", ["animation-delay"] = "5s" };

        CssStyleEngine.ExpandShorthands(declarations);

        Assert.Equal(("k !important", "1s !important", "5s"), (declarations["animation-name"], declarations["animation-duration"], declarations["animation-delay"]));
    }
}
