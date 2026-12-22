using Broiler.Dom;

namespace Broiler.CSS.Dom.Tests;

/// <summary>
/// The radii of the corners (CSS Backgrounds 3 §5.1, CSS Logical Properties 1). A corner has a physical name and a
/// flow-relative one, and <c>border-radius</c> is the shorthand for all four, so that what is declared for any of them
/// competes in the cascade.
/// <para>
/// REGRESSION GUARD: the flow-relative names had no effect. Between a <c>border-radius</c> and a corner it was not the
/// cascade that decided, but which of the two came first in the map. A script did not find the corners of a
/// <c>border-radius</c>.
/// </para>
/// </summary>
/// <remarks>The expected values are the ones Chromium computes.</remarks>
public sealed class CssStyleEngineCornerTests
{
    /// <summary>Clockwise from the top left, which is the order of the expected values.</summary>
    private static readonly string[] Corners =
        ["border-top-left-radius", "border-top-right-radius", "border-bottom-right-radius", "border-bottom-left-radius"];

    private static (CssStyleEngine Engine, DomElement Div) Build(string css, string inline = "")
    {
        var document = new DomDocument();
        var section = document.CreateElement("section");
        document.AppendChild(section);
        var div = document.CreateElement("div");
        section.AppendChild(div);
        if (inline.Length > 0)
            div.SetAttribute("style", inline);

        var engine = new CssStyleEngine();
        engine.AddStyleSheet(new CssParser().ParseStyleSheet(css));
        return (engine, div);
    }

    private static Dictionary<string, string> ScriptStyle(CssStyleEngine engine, DomElement element, string? pseudoElement = null) =>
        engine.GetComputedStyle(element, pseudoElement: pseudoElement).Properties
            .ToDictionary(static property => property.Key, static property => property.Value);

    /// <summary>
    /// The corners that the renderer comes to with <paramref name="style"/>. It sets one property after the other, and
    /// has a <c>border-radius</c> of one to four parts here for all of them.
    /// </summary>
    private static string Drawn(IReadOnlyDictionary<string, string> style)
    {
        string[] radii = ["0px", "0px", "0px", "0px"];
        foreach (var (property, value) in style)
        {
            var parts = value.Split(' ');
            for (var corner = 0; corner < Corners.Length; corner++)
            {
                if (property.Equals(Corners[corner], StringComparison.OrdinalIgnoreCase))
                    radii[corner] = value;
                else if (property.Equals("border-radius", StringComparison.OrdinalIgnoreCase))
                    radii[corner] = parts[corner < parts.Length ? corner : corner == 3 && parts.Length > 1 ? 1 : 0];
            }
        }

        return string.Join(", ", radii);
    }

    private static void AssertRadii(string expected, CssStyleEngine engine, DomElement element, string? pseudoElement = null)
    {
        var script = ScriptStyle(engine, element, pseudoElement);

        Assert.Equal(expected, Drawn(engine.GetCascadedStyle(element, pseudoElement, includeInlineStyle: true)));
        Assert.Equal(expected, string.Join(", ", Corners.Select(corner => script.GetValueOrDefault(corner, "0px"))));
    }

    [Theory]
    [InlineData("horizontal-tb", "ltr", "1px, 2px, 4px, 3px")]
    [InlineData("horizontal-tb", "rtl", "2px, 1px, 3px, 4px")]
    [InlineData("vertical-rl", "ltr", "3px, 1px, 2px, 4px")]
    [InlineData("vertical-rl", "rtl", "4px, 2px, 1px, 3px")]
    [InlineData("vertical-lr", "ltr", "1px, 3px, 4px, 2px")]
    [InlineData("vertical-lr", "rtl", "2px, 4px, 3px, 1px")]
    [InlineData("sideways-rl", "ltr", "3px, 1px, 2px, 4px")]
    [InlineData("sideways-rl", "rtl", "4px, 2px, 1px, 3px")]
    [InlineData("sideways-lr", "ltr", "2px, 4px, 3px, 1px")]
    [InlineData("sideways-lr", "rtl", "1px, 3px, 4px, 2px")]
    [InlineData("tb-rl", "rtl", "4px, 2px, 1px, 3px")]
    public void A_Corner_Is_Where_The_Writing_Mode_And_The_Direction_Have_It(string writingMode, string direction, string expected)
    {
        string[] names = ["border-start-start-radius", "border-start-end-radius", "border-end-start-radius", "border-end-end-radius"];
        var (engine, div) = Build($"section {{ writing-mode: {writingMode}; direction: {direction}; }} div {{ " +
            string.Concat(names.Select(static (name, index) => $"{name}: {index + 1}px; ")) + "}");

        AssertRadii(expected, engine, div);
        Assert.Equal(expected, Drawn(engine.GetSparseComputedStyle(div, sparseInheritance: true)));

        // A script finds them by both names, and the renderer needs no other name than the physical one.
        var computed = engine.GetComputedStyle(div);
        Assert.Equal(["1px", "2px", "3px", "4px"], names.Select(computed.GetPropertyValue));
        Assert.DoesNotContain(names, engine.GetCascadedStyle(div).ContainsKey);
    }

    [Theory]
    // Of equal declarations the later one wins, whichever name it has.
    [InlineData("div { border-radius: 1px; border-start-start-radius: 2px; }", "2px, 1px, 1px, 1px")]
    [InlineData("div { border-start-start-radius: 2px; border-radius: 1px; }", "1px, 1px, 1px, 1px")]
    [InlineData("div { border-top-left-radius: 1px; border-start-start-radius: 2px; }", "2px, 0px, 0px, 0px")]
    [InlineData("div { border-start-start-radius: 2px; border-top-left-radius: 1px; }", "1px, 0px, 0px, 0px")]
    [InlineData("div { border-radius: 1px; border-top-left-radius: 2px; }", "2px, 1px, 1px, 1px")]
    [InlineData("div { border-top-left-radius: 2px; border-radius: 1px; }", "1px, 1px, 1px, 1px")]
    [InlineData("div { border-radius: 1px 2px 3px 4px; border-end-end-radius: 5px; }", "1px, 2px, 5px, 4px")]
    [InlineData("div { border-radius: 1px 2px 3px; border-end-end-radius: 5px; }", "1px, 2px, 5px, 2px")]
    [InlineData("div { border-radius: 1px 2px; border-end-start-radius: 5px; }", "1px, 2px, 1px, 5px")]
    [InlineData("div { direction: rtl; border-radius: 1px; border-start-start-radius: 0; border-end-start-radius: 0; }", "1px, 0, 0, 1px")]
    [InlineData("div { Border-RADIUS: 1px; BORDER-start-START-radius: 2px; }", "2px, 1px, 1px, 1px")]
    [InlineData("div { -webkit-border-radius: 1px; border-end-end-radius: 2px; }", "1px, 1px, 2px, 1px")]
    [InlineData("div { border-end-end-radius: 2px; -webkit-border-radius: 1px; }", "1px, 1px, 1px, 1px")]
    [InlineData("div { border-radius: 1px; -webkit-border-top-left-radius: 2px; }", "2px, 1px, 1px, 1px")]
    [InlineData("div { -webkit-border-radius: /; border-end-end-radius: 2px; }", "0px, 0px, 2px, 0px")]
    [InlineData("div { border-radius: 1px; -webkit-border-radius: none; }", "1px, 1px, 1px, 1px")]
    [InlineData("div { border-start-start-radius: 1px; -webkit-border-radius: 2px 2px 2px 2px 2px; }", "1px, 0px, 0px, 0px")]
    // The other criteria of the cascade come before that.
    [InlineData("section div { border-start-start-radius: 2px; } div { border-radius: 1px; }", "2px, 1px, 1px, 1px")]
    [InlineData("section div { border-radius: 1px; } div { border-start-start-radius: 2px; }", "1px, 1px, 1px, 1px")]
    [InlineData("section div { border-radius: 1px; } div { border-top-left-radius: 2px; }", "1px, 1px, 1px, 1px")]
    [InlineData("div { border-start-start-radius: 2px !important; border-radius: 1px; }", "2px, 1px, 1px, 1px")]
    [InlineData("div { border-radius: 1px !important; border-start-start-radius: 2px; }", "1px, 1px, 1px, 1px")]
    [InlineData("@layer { section div { border-start-start-radius: 2px; } } div { border-radius: 1px; }", "1px, 1px, 1px, 1px")]
    [InlineData("@layer { section div { border-radius: 1px; } } div { border-start-start-radius: 2px; }", "2px, 1px, 1px, 1px")]
    [InlineData("@layer { div { border-radius: 1px !important; } } div { border-start-start-radius: 2px !important; }", "1px, 1px, 1px, 1px")]
    [InlineData("@layer { div { border-radius: 1px; } } div { border-start-start-radius: revert-layer; }", "1px, 1px, 1px, 1px")]
    [InlineData("@layer { div { border-radius: 1px; } } div { border-radius: 2px; border-start-start-radius: revert-layer; }", "1px, 2px, 2px, 2px")]
    [InlineData("@layer { div { border-start-start-radius: 1px; } } div { border-radius: revert-layer; }", "1px, 0px, 0px, 0px")]
    [InlineData("@layer { div { border-radius: 1px; } } div { border-start-start-radius: var(--none, revert-layer); }", "1px, 1px, 1px, 1px")]
    [InlineData("@layer { div { --r: 1px 2px; border-radius: var(--r); } } div { border-start-start-radius: 3px; }", "3px, 2px, 1px, 2px")]
    [InlineData("@layer { div { border-end-end-radius: 1px; } } div { border-radius: var(--none, revert-layer); }", "0px, 0px, 1px, 0px")]
    [InlineData("@layer { div { border-radius: 1px; } } div { all: revert-layer; border-start-start-radius: 2px; }", "2px, 1px, 1px, 1px")]
    [InlineData("@layer { div { border-end-end-radius: 1px; } } div { all: var(--none, revert-layer); border-radius: 2px !important; }", "2px, 2px, 2px, 2px")]
    // A value is checked, and one that is invalid once its var() is substituted is `unset`.
    [InlineData("div { border-radius: 1px; border-start-start-radius: 5; }", "1px, 1px, 1px, 1px")]
    [InlineData("div { border-radius: 1px; border-start-start-radius: 2px 3px 4px; }", "1px, 1px, 1px, 1px")]
    [InlineData("div { border-start-start-radius: 1px; border-radius: none; }", "1px, 0px, 0px, 0px")]
    [InlineData("section div { border-radius: 5; } div { border-top-left-radius: 1px; }", "1px, 0px, 0px, 0px")]
    [InlineData("div { --r: 2px; border-radius: 1px; border-start-start-radius: var(--r); }", "2px, 1px, 1px, 1px")]
    [InlineData("div { --r: 2px 3px; border-radius: var(--r); border-start-start-radius: 1px; }", "1px, 3px, 2px, 3px")]
    [InlineData("div { --r: 2px; border-radius: 1px var(--r); border-end-end-radius: 3px; }", "1px, 2px, 3px, 2px")]
    [InlineData("div { --r: 2px; border-start-start-radius: 1px; border-radius: var(--r); }", "2px, 2px, 2px, 2px")]
    [InlineData("div { --r: none; border-radius: 1px; border-radius: var(--r); border-end-end-radius: 2px; }", "0px, 0px, 2px, 0px")]
    [InlineData("div { border-radius: 1px; border-end-end-radius: var(--none); }", "1px, 1px, 0px, 1px")]
    public void All_Names_Of_A_Corner_Compete_In_The_Cascade(string css, string expected)
    {
        var (engine, div) = Build(css);

        AssertRadii(expected, engine, div);
    }

    // Unlike a margin, not even one out of a variable.
    [Theory]
    [InlineData("div { border-radius: 1px; border-start-start-radius: 5; }", "1px, 1px, 1px, 1px")]
    [InlineData("div { border-start-start-radius: 1px; border-radius: 5; }", "1px, 0px, 0px, 0px")]
    [InlineData("div { --r: 5; border-radius: 1px; border-start-start-radius: var(--r); }", "0px, 1px, 1px, 1px")]
    [InlineData("div { --r: 5; border-radius: var(--r); border-start-start-radius: 1px; }", "1px, 0px, 0px, 0px")]
    public void A_Radius_Has_A_Unit_In_Quirks_Mode_Too(string css, string expected)
    {
        CssDocumentMode.QuirksMode = true;
        try
        {
            var (engine, div) = Build(css);

            AssertRadii(expected, engine, div);
        }
        finally
        {
            CssDocumentMode.QuirksMode = false;
        }
    }

    [Theory]
    [InlineData("border-radius: 1px; border-top-left-radius: initial;", "0px, 1px, 1px, 1px")]
    [InlineData("border-radius: 1px; border-start-start-radius: unset;", "0px, 1px, 1px, 1px")]
    [InlineData("border-radius: 1px; border-top-left-radius: inherit;", "7px, 1px, 1px, 1px")]
    [InlineData("border-radius: inherit; border-end-end-radius: 1px;", "7px, 8px, 1px, 8px")]
    [InlineData("border-radius: inherit;", "7px, 8px, 9px, 8px")]
    [InlineData("direction: rtl; border-start-start-radius: inherit;", "0px, 8px, 0px, 0px")]
    [InlineData("all: inherit;", "7px, 8px, 9px, 8px")]
    [InlineData("all: inherit; border-radius: 1px;", "1px, 1px, 1px, 1px")]
    [InlineData("all: inherit; border-start-start-radius: 1px;", "1px, 8px, 9px, 8px")]
    [InlineData("border-radius: 1px; border-top-left-radius: 2px; all: inherit; border-end-end-radius: 3px;", "7px, 8px, 3px, 8px")]
    [InlineData("border-radius: 1px; all: unset; border-end-end-radius: 2px;", "0px, 0px, 2px, 0px")]
    [InlineData("border-radius: 1px; border-end-end-radius: 2px; all: var(--none, unset);", "0px, 0px, 0px, 0px")]
    [InlineData("border-radius: 1px; border-top-left-radius: 0; border-radius: initial;", "0px, 0px, 0px, 0px")]
    [InlineData("border-radius: 1px; border-start-start-radius: initial; border-start-end-radius: initial; " +
        "border-end-start-radius: initial; border-end-end-radius: initial;", "0px, 0px, 0px, 0px")]
    public void A_Keyword_Is_For_The_Corners_It_Is_Declared_For(string declarations, string expected)
    {
        var (engine, div) = Build($"section {{ border-radius: 1px 8px 9px; border-start-start-radius: 7px; }} div {{ {declarations} }}");

        AssertRadii(expected, engine, div);
    }

    [Theory]
    [InlineData("div { border-radius: 1px; }", "border-start-start-radius: 2px", "2px, 1px, 1px, 1px")]
    [InlineData("div { border-start-start-radius: 2px; }", "border-radius: 1px", "1px, 1px, 1px, 1px")]
    [InlineData("div { border-start-start-radius: 2px !important; }", "border-radius: 1px", "2px, 1px, 1px, 1px")]
    [InlineData("div { border-start-start-radius: 2px; }", "direction: rtl", "0px, 2px, 0px, 0px")]
    public void An_Inline_Style_Takes_Part(string css, string inline, string expected)
    {
        var (engine, div) = Build(css, inline);

        AssertRadii(expected, engine, div);
    }

    [Fact]
    public void A_Pseudo_Element_Has_Corners_Of_Its_Own()
    {
        var (engine, div) = Build(
            "div { direction: rtl; border-radius: 9px; } div::before { border-radius: 1px; border-start-start-radius: 2px; }");

        AssertRadii("1px, 2px, 1px, 1px", engine, div, "::before");
    }

    // Each element of a page has a style, and few have a radius or an overscroll behavior.
    [Fact]
    public void A_Style_Does_Not_Keep_The_Radii_That_Nobody_Declares()
    {
        var (engine, div) = Build("section { border-radius: 1px; overscroll-behavior: contain; }");
        var style = engine.GetComputedStyle(div);

        Assert.DoesNotContain(style.AsMap().Keys,
            static name => name.EndsWith("-radius", StringComparison.Ordinal) || name.StartsWith("overscroll-", StringComparison.Ordinal));
        Assert.Equal(("0px", "0px", "auto", "auto"),
            (style.GetPropertyValue("border-radius"), style.GetPropertyValue("Border-End-End-Radius"),
                style.GetPropertyValue("overscroll-behavior-x"), style.GetPropertyValue("overscroll-behavior-inline")));
        var listed = ScriptStyle(engine, div);
        Assert.Equal(("0px", "0px", "auto", "auto"),
            (listed["border-radius"], listed["border-end-end-radius"], listed["overscroll-behavior-x"], listed["overscroll-behavior-inline"]));
    }

    // The renderer sets all corners by a border-radius and each one by its own name, in the order of the map. Of the
    // ::backdrop of a dialog it reads the border-radius alone, which has to say what has won.
    [Theory]
    [InlineData("border-radius: 1px;", "1px")]
    [InlineData("border-radius: 1px; border-start-start-radius: 2px;", "2px 1px 1px")]
    [InlineData("border-start-start-radius: 2px !important; border-radius: 1px;", "2px 1px 1px")]
    [InlineData("border-end-end-radius: 2px 3px !important; border-radius: 1px;", "1px 1px 2px / 1px 1px 3px")]
    [InlineData("border-radius: 1px 2px / 3px; border-end-start-radius: unset;", "1px 2px 1px 0px / 3px 3px 3px 0px")]
    [InlineData("border-radius: 1px; border-top-left-radius: inherit;", "9px 1px 1px")]
    [InlineData("border-start-start-radius: 2px;", null)]
    public void The_Renderer_Gets_A_Border_Radius_That_Agrees_With_The_Corners(string declarations, string? expected)
    {
        var (engine, div) = Build($"div {{ border-radius: 9px; }} div::backdrop {{ {declarations} }}");

        Assert.Equal(expected, engine.GetCascadedStyle(div, "::backdrop").GetValueOrDefault("border-radius"));
    }

    // REGRESSION GUARD: the style of such an element could not be computed.
    [Theory]
    [InlineData("border-top-left-radius: attr(data-none type(<length>));", "0px")]
    [InlineData("border-radius: 1px; border-top-left-radius: attr(data-none type(<length>));", "0px 1px 1px")]
    public void A_Corner_Without_The_Attribute_It_Asks_For_Is_Square(string declarations, string expected)
    {
        var (engine, div) = Build($"div {{ {declarations} }}");

        Assert.Equal(expected, engine.GetComputedStyle(div).GetPropertyValue("border-radius"));
        Assert.Equal(expected, engine.GetCascadedStyle(div).GetValueOrDefault("border-radius", "0px"));
    }

    // The horizontal radius comes first, whichever way the text runs, and the vertical one behind the slash.
    [Theory]
    [InlineData("border-radius: 1px 2px / 3px;", "1px 3px, 2px 3px, 1px 3px, 2px 3px", "1px 2px / 3px")]
    [InlineData("border-radius: 1px 2px 3px 4px/5px 6px; border-end-end-radius: 0;", "1px 5px, 2px 6px, 0, 4px 6px", "1px 2px 0 4px / 5px 6px 0")]
    [InlineData("border-radius: 1px; border-end-end-radius: 2px 3px;", "1px, 1px, 2px 3px, 1px", "1px 1px 2px / 1px 1px 3px")]
    [InlineData("writing-mode: vertical-rl; border-start-start-radius: 1px 2px;", "0px, 1px 2px, 0px, 0px", "0px 1px 0px 0px / 0px 2px 0px 0px")]
    [InlineData("border-radius: 1em/50%; border-end-end-radius: 1em 50%;", "1em 50%, 1em 50%, 1em 50%, 1em 50%", "1em / 50%")]
    [InlineData("border-radius: calc(1em + 1px)/calc(1em + 2px); border-end-end-radius: 0;",
        "calc(1em + 1px) calc(1em + 2px), calc(1em + 1px) calc(1em + 2px), 0, calc(1em + 1px) calc(1em + 2px)",
        "calc(1em + 1px) calc(1em + 1px) 0 / calc(1em + 2px) calc(1em + 2px) 0")]
    [InlineData("border-radius: calc(1em + 1px)0/2px; border-end-end-radius: 0;", "calc(1em + 1px) 2px, 0 2px, 0, 0 2px", "calc(1em + 1px) 0 0 / 2px 2px 0")]
    [InlineData("border-radius: 10%5px/5%.5em; border-end-end-radius: 0;", "10% 5%, 5px .5em, 0, 5px .5em", "10% 5px 0 / 5% .5em 0")]
    [InlineData("border-top-left-radius: 10%5px;", "10%5px, 0px, 0px, 0px", "10% 0px 0px / 5px 0px 0px")] // a corner stays as it is written
    [InlineData("--r: 1px 2px / 3px; border-radius: var(--r); border-start-start-radius: 4px;", "4px, 2px 3px, 1px 3px, 2px 3px", "4px 2px 1px / 4px 3px 3px")]
    public void A_Corner_Can_Be_Elliptical(string declarations, string corners, string all)
    {
        var (engine, div) = Build($"div {{ {declarations} }}");
        var script = ScriptStyle(engine, div);

        Assert.Equal(corners, string.Join(", ", Corners.Select(corner => script[corner])));
        Assert.Equal(all, script["border-radius"]);
    }

    // CSS needs no white space after a percentage or a function. The renderer does, as it takes a border-radius apart itself.
    // One with a percentage like that was dropped, and an earlier one counted.
    [Theory]
    [InlineData("border-radius: 10%calc(3px*1.5);", "10%, 4.5px, 10%, 4.5px", "10% 4.5px")]
    [InlineData("border-radius: 10%5px;", "10%, 5px, 10%, 5px", "10% 5px")]
    [InlineData("border-radius: 10%.5em 1px+2px;", "10%, .5em, 1px, +2px", "10% .5em 1px +2px")]
    [InlineData("border-radius: max(1em,5%)0;", "max(1em,5%), 0, max(1em,5%), 0", "max(1em,5%) 0")]
    [InlineData("--r: 10%5px; border-radius: var(--r);", "10%, 5px, 10%, 5px", "10% 5px")]
    [InlineData("--r: 10%5px; border-radius: var(--none, var(--r));", "10%, 5px, 10%, 5px", "10% 5px")]
    [InlineData("border-radius: 10%5px; border-end-end-radius: 0;", "10%, 5px, 0, 5px", "10% 5px 0")]
    public void The_Radii_Are_Apart_For_The_Renderer(string declarations, string corners, string all)
    {
        var (engine, div) = Build($"div {{ border-radius: 9px; {declarations} }}");

        AssertRadii(corners, engine, div);
        Assert.Equal(all, engine.GetComputedStyle(div).GetPropertyValue("border-radius"));
    }

    [Theory]
    [InlineData("border-radius: 1px 2px 3px 4px;", "1px, 2px, 4px, 3px")]
    [InlineData("direction: rtl; border-radius: 1px 2px 3px 4px;", "2px, 1px, 3px, 4px")]
    [InlineData("writing-mode: vertical-rl; border-radius: 1px 2px 3px 4px;", "2px, 3px, 1px, 4px")]
    [InlineData("direction: rtl; border-top-left-radius: 1px;", "0px, 1px, 0px, 0px")]
    [InlineData("direction: rtl; border-radius: 1px; border-start-start-radius: 2px;", "2px, 1px, 1px, 1px")]
    [InlineData("", "0px, 0px, 0px, 0px")]
    public void A_Script_Finds_The_Flow_Relative_Names_Of_Whatever_Is_Declared(string declarations, string expected)
    {
        var (engine, div) = Build($"div {{ {declarations} }}");
        var computed = engine.GetComputedStyle(div);

        Assert.Equal(expected, string.Join(", ", new[] { "start-start", "start-end", "end-start", "end-end" }
            .Select(corner => computed.GetPropertyValue($"border-{corner}-radius"))));
    }

    [Theory]
    [InlineData("border-start-start-radius: 1px;", "1px 0px 0px")]
    [InlineData("border-start-end-radius: 1px;", "0px 1px 0px 0px")]
    [InlineData("border-end-end-radius: 1px;", "0px 0px 1px")]
    [InlineData("border-end-start-radius: 1px;", "0px 0px 0px 1px")]
    [InlineData("border-radius: 1px; border-end-start-radius: 2px; border-start-end-radius: 2px;", "1px 2px")]
    [InlineData("border-radius: 1px; border-end-end-radius: 1px;", "1px")]
    [InlineData("", "0px")]
    public void A_Script_Finds_All_Corners_In_One_As_Short_As_It_Can_Be(string declarations, string expected)
    {
        var (engine, div) = Build($"div {{ {declarations} }}");

        Assert.Equal(expected, engine.GetComputedStyle(div).GetPropertyValue("border-radius"));
    }

    // Nearly every element with a radius has no other corner. HtmlBridge writes each property that the sparse style has
    // into the inline styles of a zoomed page, and the renderer takes a border-radius apart itself.
    [Fact]
    public void A_Border_Radius_By_Itself_Stays_Whole_But_For_A_Script()
    {
        var (engine, div) = Build("div { border-radius: 1px 2px; }");

        foreach (var style in new[]
            { engine.GetCascadedStyle(div), engine.GetCascadedDeclaredValues(div), engine.GetSparseComputedStyle(div, sparseInheritance: true) })
        {
            Assert.Equal("1px 2px", style["border-radius"]);
            Assert.DoesNotContain(Corners, style.ContainsKey);
        }

        var script = ScriptStyle(engine, div);
        Assert.Equal("1px 2px", script["border-radius"]);
        Assert.Equal(["1px", "2px", "1px", "2px"], Corners.Select(corner => script[corner]));
    }
}
