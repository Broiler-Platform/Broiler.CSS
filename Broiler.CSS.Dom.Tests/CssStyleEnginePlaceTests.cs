using Broiler.Dom;

namespace Broiler.CSS.Dom.Tests;

/// <summary>
/// <c>place-content</c>, <c>place-items</c> and <c>place-self</c> (CSS Box Alignment 3). Each is the shorthand for an
/// <c>align-*</c> and a <c>justify-*</c> property, and competes with these in the cascade.
/// <para>
/// REGRESSION GUARD: they had no effect. The engine left them as they are written, and the renderer knows only the
/// longhands.
/// </para>
/// </summary>
/// <remarks>
/// Every expectation is Chromium 159's. Where that computes the initial value there is none here, as for a longhand that
/// nobody declares.
/// </remarks>
public sealed class CssStyleEnginePlaceTests
{
    private static readonly string[] Targets = ["content", "items", "self"];

    [Theory]
    [InlineData("place-items: end start", "align-items: end; justify-items: start")]
    [InlineData("place-content: center", "align-content: center; justify-content: center")]
    [InlineData("place-self: center", "align-self: center; justify-self: center")]
    [InlineData("place-items: center; place-content: center",
        "align-items: center; justify-items: center; align-content: center; justify-content: center")]
    [InlineData("place-content: first baseline", "align-content: first baseline; justify-content: start")]
    [InlineData("place-self: safe center last baseline", "align-self: safe center; justify-self: last baseline")]
    public void The_Renderer_Gets_The_Longhands(string declarations, string longhands)
    {
        var (engine, _, div) = Build($"div {{ {declarations} }}");

        Assert.Equal(longhands, string.Join("; ", engine.GetCascadedStyle(div)
            .Where(static property => !property.Key.StartsWith("place-", StringComparison.Ordinal))
            .Select(static property => $"{property.Key}: {property.Value}")));
    }

    /// <summary>
    /// A value has one word or two, and the first word tells where the next value starts. Here every value of the one
    /// longhand comes before every value of the other, and by itself.
    /// </summary>
    [Theory]
    [InlineData("content")]
    [InlineData("items")]
    [InlineData("self")]
    public void Every_Value_Is_Told_From_The_Next(string target)
    {
        string[] words =
        [
            "normal", "auto", "stretch", "baseline", "space-between", "space-around", "space-evenly", "center", "start", "end",
            "flex-start", "flex-end", "flow-start", "flow-end", "self-start", "self-end", "anchor-center", "left", "right", "legacy",
        ];
        string[] firstWords = ["first", "last", "safe", "unsafe", .. words];
        string[] values = [.. words, .. firstWords.SelectMany(first => words.Select(second => $"{first} {second}"))];
        var (shorthand, align, justify) = ($"place-{target}", $"align-{target}", $"justify-{target}");
        var aligned = ValuesOf(align);
        var justified = ValuesOf(justify);

        Assert.Empty(new[] { "center", "safe center", "baseline", "first baseline" }.Except(aligned));
        Assert.Empty(new[] { "center", "safe center", "unsafe right" }.Except(justified));
        foreach (var first in aligned)
        {
            Assert.Equal((first, target == "content" && first.EndsWith("baseline", StringComparison.Ordinal) ? "start" : first), Split(first));
            foreach (var second in justified)
                Assert.Equal((first, second), Split($"{first} {second}"));
        }

        string[] ValuesOf(string property) =>
            [.. values.Where(value => CssDeclarationValidator.IsAcceptableDeclarationValue(property, value))];

        (string Align, string Justify) Split(string value)
        {
            Assert.True(CssDeclarationValidator.IsAcceptableDeclarationValue(shorthand, value), value);
            var map = new Dictionary<string, string> { [shorthand] = value };
            CssStyleEngine.ExpandShorthands(map);
            return (map[align], map[justify]);
        }
    }

    // The three behave alike, and a * stands for what they are for. The expected values are those of align-* and
    // justify-*, with a - for an initial one.
    [Theory]
    // Of equal declarations the later one wins.
    [InlineData("div { place-*: center; align-*: end }", "end center")]
    [InlineData("div { place-*: center; justify-*: end }", "center end")]
    [InlineData("div { align-*: end; place-*: center }", "center center")]
    [InlineData("div { justify-*: end; place-*: center start }", "center start")]
    [InlineData("div { place-*: center; place-*: end start }", "end start")]
    [InlineData("div { place-*: end start; place-*: center }", "center center")]
    [InlineData("div { align-*: end; place-*: center; justify-*: end }", "center end")]
    [InlineData("div { PLACE-*: Center; Align-*: End }", "end center")]
    // Before the order comes the specificity, before that the layer, and before that the importance.
    [InlineData("#box { justify-*: end } div { place-*: center }", "center end")]
    [InlineData("#box { place-*: center } div { justify-*: end }", "center center")]
    [InlineData("@layer a, b; @layer b { div { align-*: end } } @layer a { #box { place-*: center } }", "end center")]
    [InlineData("@layer a, b; @layer b { div { place-*: center } } @layer a { #box { align-*: end } }", "center center")]
    [InlineData("div { place-*: center !important; align-*: end }", "center center")]
    [InlineData("div { place-*: center !important } #box { place-*: end; justify-*: end }", "center center")]
    [InlineData("div { align-*: end !important; place-*: center }", "end center")]
    [InlineData("div { align-*: end !important; place-*: center !important }", "center center")]
    [InlineData("div { place-*: center !important; align-*: end !important }", "end center")]
    // An invalid one does not count.
    [InlineData("div { place-*: center; place-*: middle }", "center center")]
    [InlineData("div { place-*: center; place-*: end end end }", "center center")]
    [InlineData("div { place-*: center; place-*: end safe }", "center center")]
    [InlineData("div { align-*: end; place-*: 1px }", "end -")]
    // They are not inherited, unless a keyword says so.
    [InlineData("section { place-*: end start }", "- -")]
    [InlineData("section { place-*: end start } div { place-*: inherit }", "end start")]
    [InlineData("section { align-*: end } div { place-*: inherit }", "end -")]
    [InlineData("section { align-*: end } div { place-*: center; place-*: inherit }", "end -")]
    [InlineData("section { place-*: end start } div { place-*: inherit; align-*: center }", "center start")]
    [InlineData("section { place-*: end start } div { place-*: center; justify-*: inherit }", "center start")]
    [InlineData("section { place-*: end start } div { align-*: center; justify-*: center; place-*: unset }", "- -")]
    [InlineData("div { align-*: center; justify-*: center; place-*: initial }", "- -")]
    [InlineData("div { place-*: center; align-*: initial }", "- center")]
    [InlineData("div { place-*: center; justify-*: unset }", "center -")]
    [InlineData("div { place-*: INITIAL; justify-*: end }", "- end")]
    [InlineData("div { place-*: center } #box { place-*: revert }", "- -")]
    [InlineData("@layer a { div { place-*: end start } } @layer b { div { place-*: center; align-*: revert-layer } }", "end center")]
    [InlineData("@layer a { div { justify-*: end } } @layer b { div { place-*: revert-layer } }", "- end")]
    // `all` is for the longhands, too.
    [InlineData("div { place-*: center; all: unset }", "- -")]
    [InlineData("div { all: unset; place-*: center }", "center center")]
    [InlineData("section { place-*: end start } div { all: inherit }", "end start")]
    [InlineData("section { place-*: end start } div { all: inherit; align-*: center }", "center start")]
    public void The_Cascade_Decides(string css, string expected)
    {
        foreach (var target in Targets)
        {
            var (engine, _, div) = Build(css.Replace("*", target));

            AssertPlace(expected, engine, div, target);
        }
    }

    /// <summary>What the user agent has for one comes back with <c>revert</c>, and is reset like that of an author.</summary>
    [Theory]
    [InlineData("div { place-*: end start }", "", "end start")]
    [InlineData("div { place-*: end start }", "div { place-*: center }", "center center")]
    [InlineData("#box { align-*: end; justify-*: end }", "div { place-*: center }", "center center")]
    [InlineData("div { justify-*: end }", "div { place-*: center; place-*: revert }", "- end")]
    [InlineData("div { place-*: end start }", "div { place-*: center; align-*: revert }", "end center")]
    [InlineData("div { place-*: end start }", "div { justify-*: initial }", "end -")]
    [InlineData("div { place-*: end start !important }", "div { place-*: center !important; align-*: center !important }", "end start")]
    public void A_Shorthand_Counts_In_Every_Origin(string userAgent, string author, string expected)
    {
        foreach (var target in Targets)
        {
            var (engine, _, div) = Build(author.Replace("*", target));
            engine.AddStyleSheet(new CssParser().ParseStyleSheet(userAgent.Replace("*", target)), CssOrigin.UserAgent);

            AssertPlace(expected, engine, div, target);
        }
    }

    [Fact]
    public void An_Inline_Style_And_A_Pseudo_Element_Have_Them_Too()
    {
        foreach (var target in Targets)
        {
            var (engine, section, div) = Build($"div {{ align-{target}: end; justify-{target}: end !important }} " +
                $"div::before {{ place-{target}: end start; justify-{target}: center }} div::after {{ place-{target}: inherit }}");
            div.SetAttribute("style", $"place-{target}: center");
            section.SetAttribute("style", $"place-{target}: start end");

            AssertPlace("center end", engine, div, target);
            AssertPlace("start end", engine, section, target);
            AssertPlace("end center", engine, div, target, "::before");
            AssertPlace("center end", engine, div, target, "::after");
        }
    }

    /// <summary>
    /// Asserts that <paramref name="expected"/> is what a script finds for <c>align-*</c> and <c>justify-*</c>, and what
    /// the renderer gets.
    /// </summary>
    private static void AssertPlace(
        string expected, CssStyleEngine engine, DomElement element, string target, string? pseudoElement = null)
    {
        string[] longhands = [$"align-{target}", $"justify-{target}"];
        var computed = engine.GetComputedStyle(element, pseudoElement: pseudoElement);
        var cascaded = engine.GetCascadedStyle(element, pseudoElement, includeInlineStyle: true);

        var initial = target == "self" ? "auto" : "normal";
        var expectedComputed = string.Join(' ', expected.Split(' ').Select(value => value == "-" ? initial : value));
        Assert.Equal(expectedComputed, Join(longhands.Select(computed.GetPropertyValue)));
        Assert.Equal(expected, Join(longhands.Select(longhand => cascaded.GetValueOrDefault(longhand, string.Empty))));

        static string Join(IEnumerable<string> values) =>
            string.Join(' ', values.Select(static value => value.Length == 0 ? "-" : value.ToLowerInvariant()));
    }

    /// <summary>A <c>div</c> in a <c>section</c>, and an engine with <paramref name="css"/>.</summary>
    private static (CssStyleEngine Engine, DomElement Section, DomElement Div) Build(string css)
    {
        var document = new DomDocument();
        var section = document.CreateElement("section");
        document.AppendChild(section);
        var div = document.CreateElement("div");
        div.Id = "box";
        section.AppendChild(div);

        var engine = new CssStyleEngine();
        engine.AddStyleSheet(new CssParser().ParseStyleSheet(css));
        return (engine, section, div);
    }
}
