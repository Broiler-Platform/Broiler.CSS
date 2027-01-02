using Broiler.Dom;

namespace Broiler.CSS.Dom.Tests;

/// <summary>
/// The shorthands that a style has as they are written, <c>flex</c>, <c>flex-flow</c>, <c>gap</c>, <c>columns</c> and
/// <c>text-decoration</c>, compete in the cascade for each of their longhands (CSS Cascade 5 §6.1).
/// <para>
/// REGRESSION GUARD: the renderer got both the shorthand and the longhand, and the one that came later in the map counted.
/// Origin, importance and specificity did not. A script did not find the longhands.
/// </para>
/// </summary>
/// <remarks>The expected values are the ones that Chromium 159 has.</remarks>
public sealed class CssStyleEngineWholeShorthandTests
{
    private static readonly Dictionary<string, string[]> Shorthands = new()
    {
        ["flex"] = ["flex-grow", "flex-shrink", "flex-basis"],
        ["flex-flow"] = ["flex-direction", "flex-wrap"],
        ["gap"] = ["row-gap", "column-gap"],
        ["grid-gap"] = ["row-gap", "column-gap"],
        ["columns"] = ["column-count", "column-width", "column-height", "column-wrap"],
        ["text-decoration"] =
            ["text-decoration-line", "text-decoration-thickness", "text-decoration-style", "text-decoration-color"],
    };

    /// <summary>An engine with <paramref name="css"/>, and <c>&lt;b id="e" class="a b"&gt;</c> with the inline <paramref name="style"/> in <c>&lt;div id="p"&gt;</c>.</summary>
    private static (CssStyleEngine Engine, DomElement Element) Build(string css, string? style = null)
    {
        var document = new DomDocument();
        var parent = document.CreateElement("div");
        parent.SetAttribute("id", "p");
        document.AppendChild(parent);
        var element = document.CreateElement("b");
        element.SetAttribute("id", "e");
        element.SetAttribute("class", "a b");
        if (!string.IsNullOrEmpty(style))
            element.SetAttribute("style", style);
        parent.AppendChild(element);

        var engine = new CssStyleEngine();
        engine.AddStyleSheet(new CssParser().ParseStyleSheet(css));
        return (engine, element);
    }

    /// <summary>
    /// What the renderer comes to for <paramref name="property"/> with <paramref name="style"/>. It sets one property after the
    /// other, and a shorthand sets all of its longhands.
    /// </summary>
    private static string Drawn(IReadOnlyDictionary<string, string> style, string property)
    {
        var drawn = Alone("color", "red");
        foreach (var (name, value) in style)
        {
            if (name == property)
                drawn = value;
            else if (Shorthands.TryGetValue(name, out var longhands) && longhands.Contains(property))
                drawn = Alone(name, value);
        }

        return drawn == "currentcolor" ? "rgb(0, 0, 0)" : drawn;

        string Alone(string name, string value)
        {
            var (engine, element) = Build($"b {{ {name}: {value} }}");
            return name == "color" ? CssComputedDefaults.InitialValues[property] : engine.GetComputedStyle(element).GetPropertyValue(property);
        }
    }

    /// <summary>Checks the <paramref name="expected"/> declarations in the style that a script gets and in that for the renderer.</summary>
    private static void AssertValues(string expected, CssStyleEngine engine, DomElement element, string? pseudoElement = null)
    {
        var names = expected.Split("; ").Select(static declaration => declaration.Split(": ")[0]).ToArray();
        var (computed, rendered) = (engine.GetComputedStyle(element, pseudoElement: pseudoElement), engine.GetCascadedStyle(element, pseudoElement, includeInlineStyle: true));

        Assert.Equal(expected, string.Join("; ", names.Select(name => $"{name}: {computed.GetPropertyValue(name)}")));
        Assert.Equal(expected, string.Join("; ", names.Select(name => $"{name}: {Drawn(rendered, name)}")));
    }

    [Theory]
    // An important longhand wins over a shorthand that comes later, and only for itself.
    [InlineData(".a { row-gap: 5px !important } .b { gap: 20px }", "", "row-gap: 5px; column-gap: 20px")]
    [InlineData("#p { row-gap: 5px } .a { row-gap: inherit !important } .b { gap: 20px }", "", "row-gap: 5px; column-gap: 20px")]
    [InlineData("#p { gap: 5px 9px } .a { row-gap: inherit !important } .b { gap: 20px }", "", "row-gap: 5px; column-gap: 20px")]
    [InlineData("#p { gap: 9px 20px } .a { row-gap: 5px !important } .b { gap: inherit }", "", "row-gap: 5px; column-gap: 20px")]
    [InlineData("b { --r: 5px; --g: 20px } .a { row-gap: var(--r) !important } .b { gap: var(--g) }", "", "row-gap: 5px; column-gap: 20px")]
    [InlineData("b { --g: 9px } .a { row-gap: 5px !important } .b { gap: var(--g) 20px }", "", "row-gap: 5px; column-gap: 20px")]
    [InlineData(".a { row-gap: 5px !important }", "gap: 20px", "row-gap: 5px; column-gap: 20px")]
    [InlineData(".b { gap: 20px }", "row-gap: 5px", "row-gap: 5px; column-gap: 20px")]
    // So does a more specific one.
    [InlineData("b#e.a { row-gap: 5px } .b { gap: 20px }", "", "row-gap: 5px; column-gap: 20px")]
    [InlineData("#p { row-gap: 5px } b#e.a { row-gap: inherit } .b { gap: 20px }", "", "row-gap: 5px; column-gap: 20px")]
    [InlineData("#p { gap: 9px 20px } b#e.a { row-gap: 5px } .b { gap: inherit }", "", "row-gap: 5px; column-gap: 20px")]
    [InlineData("b#e.a { --r: 5px; row-gap: var(--r) } .b { gap: 20px }", "", "row-gap: 5px; column-gap: 20px")]
    [InlineData("b#e.a { row-gap: 5px } .b { gap: 20px !important }", "row-gap: 7px", "row-gap: 20px; column-gap: 20px")]
    [InlineData(".a { flex-grow: 0 !important } .b { flex: 1 }", "", "flex-grow: 0; flex-shrink: 1; flex-basis: 0%")]
    [InlineData("#p { flex: 3 } .a { flex-grow: inherit !important } .b { flex: 1 }", "", "flex-grow: 3; flex-shrink: 1; flex-basis: 0%")]
    [InlineData("#p { flex: 3 4 5px } .a { flex-grow: 0 !important } .b { flex: inherit }", "", "flex-grow: 0; flex-shrink: 4; flex-basis: 5px")]
    [InlineData("b { --f: 1 } .a { flex-grow: 0 !important } .b { flex: var(--f) }", "", "flex-grow: 0; flex-shrink: 1; flex-basis: 0%")]
    [InlineData(".a { flex-grow: 0 !important }", "flex: 1", "flex-grow: 0; flex-shrink: 1; flex-basis: 0%")]
    [InlineData("#e { flex-basis: 120px } .b { flex: 0 0 40px }", "", "flex-grow: 0; flex-shrink: 0; flex-basis: 120px")]
    [InlineData("#p { flex-basis: 120px } #e { flex-basis: inherit } .b { flex: 0 0 40px }", "", "flex-grow: 0; flex-shrink: 0; flex-basis: 120px")]
    [InlineData("#p { flex: 0 0 40px } #e { flex-basis: 120px } .b { flex: inherit }", "", "flex-grow: 0; flex-shrink: 0; flex-basis: 120px")]
    [InlineData("#e { --w: 40px; flex-basis: calc(3 * var(--w)) } .b { flex: 0 0 var(--w) }", "", "flex-grow: 0; flex-shrink: 0; flex-basis: 120px")]
    [InlineData("#e { flex: 0 0 40px }", "flex-basis: 120px", "flex-grow: 0; flex-shrink: 0; flex-basis: 120px")]
    [InlineData("#e { text-decoration-line: none } .b { text-decoration: underline }", "", "text-decoration-line: none")]
    [InlineData("#p { text-decoration: none } #e { text-decoration-line: inherit } .b { text-decoration: underline }", "", "text-decoration-line: none")]
    [InlineData("#p { text-decoration: underline dotted } #e { text-decoration-line: none } .b { text-decoration: inherit }", "", "text-decoration-line: none; text-decoration-style: dotted")]
    [InlineData("#e { --l: none; text-decoration-line: var(--l) } .b { text-decoration: underline }", "", "text-decoration-line: none")]
    [InlineData(".b { text-decoration: underline wavy }", "text-decoration-line: none", "text-decoration-line: none; text-decoration-style: wavy")]
    [InlineData("#e { flex-direction: column } .b { flex-flow: row wrap }", "", "flex-direction: column; flex-wrap: wrap")]
    [InlineData("#p { flex-flow: column } #e { flex-direction: inherit } .b { flex-flow: wrap }", "", "flex-direction: column; flex-wrap: wrap")]
    [InlineData("#e { --d: column; flex-direction: var(--d) } .b { flex-flow: wrap }", "", "flex-direction: column; flex-wrap: wrap")]
    [InlineData(".a { flex-direction: column !important }", "flex-flow: wrap", "flex-direction: column; flex-wrap: wrap")]
    [InlineData("#e { column-count: 4 } .b { columns: 2 50px / 30px }", "", "column-count: 4; column-width: 50px; column-height: 30px; column-wrap: auto")]
    [InlineData("#p { columns: 4 9px } #e { column-count: inherit } .b { columns: 50px }", "", "column-count: 4; column-width: 50px")]
    [InlineData("#e { --c: 4; column-count: var(--c) } .b { columns: 2 50px }", "", "column-count: 4; column-width: 50px")]
    [InlineData(".a { column-count: 4 !important }", "columns: 50px", "column-count: 4; column-width: 50px")]
    public void A_Longhand_That_Wins_Counts_And_The_Shorthand_Sets_The_Others(string css, string style, string expected)
    {
        var (engine, element) = Build(css, style);
        AssertValues(expected, engine, element);
    }

    /// <summary>One that wins also resets what it leaves out.</summary>
    [Theory]
    [InlineData(".b { gap: 20px !important } #e { row-gap: 5px }", "", "row-gap: 20px; column-gap: 20px")]
    [InlineData("#e { gap: 20px } .b { row-gap: 5px }", "", "row-gap: 20px; column-gap: 20px")]
    [InlineData("#e { flex: 1 } .b { flex-shrink: 5; flex-basis: 9px }", "", "flex-grow: 1; flex-shrink: 1; flex-basis: 0%")]
    [InlineData("#e { flex-flow: column } .b { flex-wrap: wrap }", "", "flex-direction: column; flex-wrap: nowrap")]
    [InlineData(".b { columns: 2 !important }", "column-width: 50px; column-height: 9px", "column-count: 2; column-width: auto; column-height: auto")]
    [InlineData("#e { text-decoration: underline } .b { text-decoration-style: wavy; text-decoration-color: rgb(1, 2, 3); text-decoration-thickness: 3px }", "",
        "text-decoration-line: underline; text-decoration-thickness: auto; text-decoration-style: solid; text-decoration-color: rgb(0, 0, 0)")]
    public void A_Shorthand_That_Wins_Sets_All_Of_Them(string css, string style, string expected)
    {
        var (engine, element) = Build(css, style);
        AssertValues(expected, engine, element);
    }

    /// <summary>A keyword or an invalid <c>var()</c> does to each longhand what it does to one that is declared by itself.</summary>
    [Theory]
    [InlineData("#e { row-gap: initial } .b { gap: 20px }", "", "row-gap: normal; column-gap: 20px")]
    [InlineData("#p { gap: 9px } #e { row-gap: unset } .b { gap: 20px }", "", "row-gap: normal; column-gap: 20px")]
    [InlineData("#e { row-gap: var(--none) } .b { gap: 20px }", "", "row-gap: normal; column-gap: 20px")]
    [InlineData("#e { row-gap: 5px } .b { gap: var(--none) }", "", "row-gap: 5px; column-gap: normal")]
    [InlineData("#p { gap: 9px 8px } #e { row-gap: 5px } .b { gap: var(--none, inherit) }", "", "row-gap: 5px; column-gap: 8px")]
    [InlineData("#p { gap: 9px 8px } #e { row-gap: initial } .b { gap: inherit }", "", "row-gap: normal; column-gap: 8px")]
    [InlineData("#p { flex-grow: 3 } #e { flex: inherit }", "", "flex-grow: 3; flex-shrink: 1; flex-basis: auto")]
    [InlineData("#p { flex: 0 0 40px; flex-basis: 120px } #e { flex: inherit }", "", "flex-grow: 0; flex-shrink: 0; flex-basis: 120px")]
    [InlineData("#p { flex: 0 0 40px; flex-basis: 120px } #e { flex: var(--none, inherit) }", "", "flex-grow: 0; flex-shrink: 0; flex-basis: 120px")]
    [InlineData("#p { flex: 0 0 40px; flex-basis: 120px } #e { all: inherit }", "", "flex-grow: 0; flex-shrink: 0; flex-basis: 120px")]
    [InlineData("#p { flex: 3 } #e { flex-basis: 120px; all: inherit } .a { flex: 1 !important }", "", "flex-grow: 1; flex-shrink: 1; flex-basis: 0%")]
    [InlineData("#e { flex: 2; all: unset } .b { flex-grow: 4 !important }", "", "flex-grow: 4; flex-shrink: 1; flex-basis: auto")]
    [InlineData("@layer x { .b { flex: 2 3 9px } } #e { flex-grow: revert-layer; flex-basis: 5px }", "", "flex-grow: 2; flex-shrink: 3; flex-basis: 5px")]
    [InlineData("@layer x { .b { flex-grow: 2 } } #e { flex: revert-layer }", "", "flex-grow: 2; flex-shrink: 1; flex-basis: auto")]
    [InlineData("@layer x { .b { flex-grow: 2 } } #e { flex: var(--none, revert-layer) }", "", "flex-grow: 2; flex-shrink: 1; flex-basis: auto")]
    [InlineData("@layer x { #e { flex-grow: 5 } } .b { flex: 1 }", "", "flex-grow: 1; flex-shrink: 1; flex-basis: 0%")]
    [InlineData("@layer x { .b { flex: 1 !important } } #e { flex-grow: 5 !important }", "", "flex-grow: 1; flex-shrink: 1; flex-basis: 0%")]
    public void A_Keyword_Is_For_Each_Longhand(string css, string style, string expected)
    {
        var (engine, element) = Build(css, style);
        AssertValues(expected, engine, element);
    }

    /// <summary>Other names are for the same properties. Of <c>gap</c> and <c>grid-gap</c> neither is a longhand.</summary>
    [Theory]
    [InlineData("#e { grid-gap: 20px } .b { gap: 9px }", "", "row-gap: 20px; column-gap: 20px")]
    [InlineData("#e { gap: 20px } .b { grid-gap: 9px }", "", "row-gap: 20px; column-gap: 20px")]
    [InlineData(".a { row-gap: 5px !important } .b { grid-gap: 20px }", "", "row-gap: 5px; column-gap: 20px")]
    [InlineData(".a { grid-row-gap: 5px !important } .b { grid-gap: 20px }", "", "row-gap: 5px; column-gap: 20px")]
    [InlineData(".a { grid-row-gap: 5px !important } .b { row-gap: 9px; gap: 20px }", "", "row-gap: 5px; column-gap: 20px")]
    [InlineData("#e { row-gap: 5px } .b { gap: 20px } .a { grid-row-gap: 9px; grid-column-gap: 7px }", "", "row-gap: 5px; column-gap: 7px")]
    [InlineData("#e { grid-column-gap: 5px }", "", "row-gap: normal; column-gap: 5px")]
    [InlineData(".a { -webkit-flex-grow: 0 !important } .b { -webkit-flex: 1 }", "", "flex-grow: 0; flex-shrink: 1; flex-basis: 0%")]
    [InlineData("#e { column-count: 4 } .b { -webkit-columns: 2 50px }", "", "column-count: 4; column-width: 50px")]
    public void Another_Name_Competes_Too(string css, string style, string expected)
    {
        var (engine, element) = Build(css, style);
        AssertValues(expected, engine, element);
    }

    /// <summary>What a shorthand gives its longhands. The same goes for the one that a <c>var()</c> comes to.</summary>
    [Theory]
    [InlineData("flex", "none", "0 | 0 | auto")]
    [InlineData("flex", "auto", "1 | 1 | auto")]
    [InlineData("flex", "0", "0 | 1 | 0%")]
    [InlineData("flex", "2 3", "2 | 3 | 0%")]
    [InlineData("flex", "30px", "1 | 1 | 30px")]
    [InlineData("flex", "30px 2 3", "2 | 3 | 30px")]
    [InlineData("flex", "0 auto", "0 | 1 | auto")]
    [InlineData("flex", "CONTENT", "1 | 1 | content")]
    [InlineData("flex", "calc(1 + 1) 1 calc(50% - 10px)", "2 | 1 | calc(50% - 10px)")]
    [InlineData("flex-flow", "column", "column | nowrap")]
    [InlineData("flex-flow", "wrap-reverse row-reverse", "row-reverse | wrap-reverse")]
    [InlineData("gap", "normal 5px", "normal | 5px")]
    [InlineData("grid-gap", "5px 10%", "5px | 10%")]
    [InlineData("columns", "auto", "auto | auto | auto | auto")]
    [InlineData("columns", "auto 3", "3 | auto | auto | auto")]
    [InlineData("columns", "3 auto", "3 | auto | auto | auto")]
    [InlineData("columns", "100px 3 / 40px", "3 | 100px | 40px | auto")]
    [InlineData("columns", "auto/40px", "auto | auto | 40px | auto")]
    [InlineData("text-decoration", "underline", "underline | auto | solid | rgb(0, 0, 0)")]
    [InlineData("text-decoration", "wavy underline overline rgb(1, 2, 3) 3px", "underline overline | 3px | wavy | rgb(1, 2, 3)")]
    [InlineData("text-decoration", "from-font dotted", "none | from-font | dotted | rgb(0, 0, 0)")]
    [InlineData("text-decoration", "currentcolor line-through", "line-through | auto | solid | rgb(0, 0, 0)")]
    public void A_Value_Is_Split_Like_In_A_Browser(string shorthand, string value, string expected)
    {
        // By itself, and where the longhands compete.
        Assert.Equal(expected, ValuesWith($"b {{ {shorthand}: {value} }}"));
        Assert.Equal(expected, ValuesWith($"b {{ --v: {value}; {shorthand}: var(--v) }}"));
        Assert.Equal(expected, ValuesWith($"#e {{ {shorthand}: {value} }} b {{ {Shorthands[shorthand][0]}: inherit }}"));
        Assert.Equal(expected, ValuesWith($"#e {{ --v: {value}; {shorthand}: var(--v) }} b {{ {Shorthands[shorthand][0]}: inherit }}"));

        string ValuesWith(string css)
        {
            var (engine, element) = Build(css);
            return string.Join(" | ", Shorthands[shorthand].Select(engine.GetComputedStyle(element).GetPropertyValue));
        }
    }

    /// <summary>
    /// A script has the shorthand as it is written, whether the longhands compete or not. So has the renderer if they do not,
    /// and it gets nothing twice.
    /// </summary>
    [Theory]
    [InlineData("flex", "1")]
    [InlineData("flex-flow", "column")]
    [InlineData("gap", "20px")]
    [InlineData("grid-gap", "20px")]
    [InlineData("columns", "3")]
    [InlineData("text-decoration", "underline")]
    public void The_Shorthand_Is_There_As_It_Is_Written(string shorthand, string value)
    {
        var (engine, element) = Build($".b {{ {shorthand}: {value} }}");
        Assert.Equal(value, engine.GetComputedStyle(element).GetPropertyValue(shorthand));
        Assert.Equal([new(shorthand, value)], engine.GetCascadedStyle(element));
        Assert.Equal([new(shorthand, value)], engine.GetCascadedDeclaredValues(element));
        Assert.Equal(value, engine.GetSparseComputedStyle(element)[shorthand]);
        Assert.DoesNotContain(engine.GetSparseComputedStyle(element).Keys, Shorthands[shorthand].Contains);

        (engine, element) = Build($".b {{ {shorthand}: {value} }} #e {{ {Shorthands[shorthand][0]}: initial }}");
        Assert.Equal(value, engine.GetComputedStyle(element).GetPropertyValue(shorthand));
        Assert.DoesNotContain(shorthand, engine.GetCascadedStyle(element).Keys);
    }

    /// <summary>HtmlBridge has maps of its own, and a zoomed page would be written with each property in them.</summary>
    [Fact]
    public void They_Are_Not_Expanded_In_The_Maps_Of_Others()
    {
        foreach (var shorthand in Shorthands.Keys)
        {
            var map = new Dictionary<string, string> { [shorthand] = "inherit" };
            CssStyleEngine.ExpandShorthands(map);
            Assert.Equal([shorthand], map.Keys);
        }
    }

    [Fact]
    public void A_Pseudo_Element_Has_It_Too()
    {
        var (engine, element) = Build("#e::before { content: ''; row-gap: 5px; text-decoration-line: none } .b::before { gap: 20px; text-decoration: underline }");

        AssertValues("row-gap: 5px; column-gap: 20px; text-decoration-line: none", engine, element, "::before");
    }

    /// <summary>
    /// The color of a line is one that a visited link has of its own. It is in the shorthand in one of the two styles of the
    /// link, and by itself in the other.
    /// </summary>
    [Theory]
    [InlineData("a { text-decoration: underline red } a:link { text-decoration-style: dotted }", "red")]
    [InlineData("a { text-decoration: underline red } a:visited { text-decoration-color: blue }", "blue")]
    [InlineData("a { text-decoration: underline red } a:link { text-decoration-color: initial }", "red")]
    public void A_Visited_Link_Keeps_The_Color_Of_Its_Line(string css, string color)
    {
        var document = new DomDocument();
        var link = document.CreateElement("a");
        link.SetAttribute("href", "/seen");
        document.AppendChild(link);
        var engine = new CssStyleEngine(new VisitedLinks());
        engine.AddStyleSheet(new CssParser().ParseStyleSheet(css));

        var style = engine.GetCascadedStyle(link);

        Assert.Equal("underline", style["text-decoration-line"]);
        Assert.Equal(color, style["text-decoration-color"]);
        Assert.DoesNotContain("text-decoration", style.Keys);
    }

    private sealed class VisitedLinks : ICssSelectorStateProvider
    {
        public CssElementState GetElementState(DomElement element) => CssElementState.Visited;
    }
}
