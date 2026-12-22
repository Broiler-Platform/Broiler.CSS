using Broiler.Dom;

namespace Broiler.CSS.Dom.Tests;

/// <summary>
/// Flow-relative properties (CSS Logical Properties 1). <c>margin-inline-start</c> is another name for the
/// margin at the side where the lines of an element start, so that what is declared for the two names competes
/// in the cascade.
/// <para>
/// REGRESSION GUARD: most of the longhands had no effect. The shorthands counted for text that runs from left to
/// right, whatever the direction of the element. Borders and sizes, which the renderer knows by these names, did
/// not compete with the physical ones.
/// </para>
/// <para>
/// REGRESSION GUARD: a script found one of these names only if that very name was declared, and else the empty
/// string. Browsers always have the value of the property that it stands for.
/// </para>
/// <para>
/// REGRESSION GUARD: those of the corners, of the overflow and of the overscroll behavior had no effect.
/// </para>
/// </summary>
/// <remarks>The expected values are the ones Chromium computes.</remarks>
public sealed class CssStyleEngineLogicalPropertyTests
{
    private sealed record Page(CssStyleEngine Engine, DomElement Section, DomElement Div);

    private static Page Build(string css, string inline = "", string? sectionDir = null, string? divDir = null)
    {
        var document = new DomDocument();
        var html = document.CreateElement("html");
        document.AppendChild(html);
        var section = Add(html, "section", sectionDir);
        var div = Add(section, "div", divDir);
        if (inline.Length > 0)
            div.SetAttribute("style", inline);

        var engine = new CssStyleEngine();
        engine.AddStyleSheet(new CssParser().ParseStyleSheet(css));
        return new Page(engine, section, div);

        static DomElement Add(DomElement parent, string name, string? dir)
        {
            var element = parent.OwnerDocument.CreateElement(name);
            if (dir is not null)
                element.SetAttribute("dir", dir);
            parent.AppendChild(element);
            return element;
        }
    }

    /// <summary>
    /// The styles of an element or of its pseudo-element by who asks for them. The renderer takes what is not
    /// there for the initial value, and so does the layout code of HtmlBridge, which has the sparse style.
    /// </summary>
    private static (string Reader, IReadOnlyDictionary<string, string> Style)[] Styles(Page page, string? pseudoElement = null) =>
    [
        ("renderer", page.Engine.GetCascadedStyle(page.Div, pseudoElement, includeInlineStyle: true)),
        ("script", page.Engine.GetComputedStyle(page.Div, pseudoElement: pseudoElement).Properties
            .ToDictionary(static property => property.Key, static property => property.Value)),
        ("bridge", page.Engine.GetSparseComputedStyle(page.Div, pseudoElement, sparseInheritance: true)),
    ];

    /// <summary>The sides, with their margins, that have one: <c>left 5px</c>.</summary>
    private static string Margins(IReadOnlyDictionary<string, string> style) =>
        string.Join(", ", new[] { "top", "right", "bottom", "left" }
            .Where(side => style.GetValueOrDefault($"margin-{side}", "0px") != "0px")
            .Select(side => $"{side} {style[$"margin-{side}"]}"));

    private static void AssertMargins(string expected, Page page, string? pseudoElement = null) =>
        Assert.All(Styles(page, pseudoElement), entry =>
            Assert.Equal($"{entry.Reader}: {expected}", $"{entry.Reader}: {Margins(entry.Style)}"));

    /// <summary>
    /// What a script finds by the name of a property, which it can ask for. It also gets an object with all of them,
    /// each once, that HtmlBridge makes of <see cref="CssComputedStyle.Properties"/>.
    /// </summary>
    private static string ForScript(Page page, string property, string? pseudoElement = null)
    {
        var style = page.Engine.GetComputedStyle(page.Div, pseudoElement: pseudoElement);
        var value = style.GetPropertyValue(property);
        Assert.Equal(value, style.Properties.ToDictionary(StringComparer.OrdinalIgnoreCase)[property]);
        return value;
    }

    /// <summary>
    /// Asserts that the lines of the div, or of its pseudo-element, start at <paramref name="side"/>. A margin at
    /// their start is there for everyone, and one that is declared for that side a script finds at their start.
    /// </summary>
    private static void AssertInlineStart(
        string side, string css, string? sectionDir = null, string? divDir = null, string? pseudoElement = null)
    {
        AssertMargins($"{side} 5px", With("margin-inline-start"), pseudoElement);
        Assert.Equal("5px", ForScript(With($"margin-{side}"), "margin-inline-start", pseudoElement));

        Page With(string margin) => Build($"{css} div{pseudoElement} {{ {margin}: 5px; }}", "", sectionDir, divDir);
    }

    [Theory]
    [InlineData("horizontal-tb", "ltr", "top", "bottom", "left", "right")]
    [InlineData("horizontal-tb", "rtl", "top", "bottom", "right", "left")]
    [InlineData("vertical-rl", "ltr", "right", "left", "top", "bottom")]
    [InlineData("vertical-rl", "rtl", "right", "left", "bottom", "top")]
    [InlineData("vertical-lr", "ltr", "left", "right", "top", "bottom")]
    [InlineData("vertical-lr", "rtl", "left", "right", "bottom", "top")]
    [InlineData("sideways-rl", "ltr", "right", "left", "top", "bottom")]
    [InlineData("sideways-rl", "rtl", "right", "left", "bottom", "top")]
    [InlineData("sideways-lr", "ltr", "left", "right", "bottom", "top")]
    [InlineData("sideways-lr", "rtl", "left", "right", "top", "bottom")]
    [InlineData("tb-rl", "ltr", "right", "left", "top", "bottom")]
    public void A_Side_Is_Where_The_Writing_Mode_And_The_Direction_Have_It(
        string writingMode, string direction, string blockStart, string blockEnd, string inlineStart, string inlineEnd)
    {
        string[] lengths = ["1px", "2px", "3px", "4px"];
        (string Logical, string Physical, string[] Values)[] properties =
        [
            ("margin-*", "margin-*", lengths),
            ("padding-*", "padding-*", lengths),
            ("inset-*", "*", lengths),
            ("scroll-margin-*", "scroll-margin-*", lengths),
            ("scroll-padding-*", "scroll-padding-*", lengths),
            ("border-*-width", "border-*-width", lengths),
            ("border-*-style", "border-*-style", ["solid", "dotted", "dashed", "double"]),
            ("border-*-color", "border-*-color", ["red", "lime", "blue", "teal"]),
        ];
        string[] edges = ["block-start", "block-end", "inline-start", "inline-end"];
        string[] sides = [blockStart, blockEnd, inlineStart, inlineEnd];

        foreach (var (logical, physical, values) in properties)
        {
            AssertNames(writingMode, direction,
                [.. edges.Select(edge => logical.Replace("*", edge))], [.. sides.Select(side => physical.Replace("*", side))], values);
        }
    }

    /// <summary>
    /// Asserts that each of the flow-relative names in <paramref name="logical"/> is another one for the physical
    /// name at the same place. Everyone finds its value there, and a script by both, whichever is declared.
    /// </summary>
    private static void AssertNames(string writingMode, string direction, string[] logical, string[] physical, string[] values)
    {
        var page = With(logical);
        foreach (var (_, style) in Styles(page))
            Assert.Equal(values, physical.Select(name => style.GetValueOrDefault(name)));

        // A script finds them by both names, and the renderer needs no other name than the physical one.
        var computed = page.Engine.GetComputedStyle(page.Div);
        Assert.Equal(values, logical.Select(computed.GetPropertyValue));
        var cascaded = page.Engine.GetCascadedStyle(page.Div);
        Assert.DoesNotContain(logical, cascaded.ContainsKey);

        // So does a script if it is the physical ones that are declared.
        page = With(physical);
        Assert.Equal(values, logical.Select(name => ForScript(page, name)));

        Page With(string[] names)
        {
            var declarations = names.Select((name, index) => $"{name}: {values[index]};");
            return Build($"section {{ writing-mode: {writingMode}; direction: {direction}; }} div {{ {string.Concat(declarations)} }}");
        }
    }

    // A corner is at the start or the end of the block axis, which its name has first, and of the inline axis.
    [Theory]
    [InlineData("horizontal-tb", "ltr", "top-left", "top-right", "bottom-left", "bottom-right")]
    [InlineData("horizontal-tb", "rtl", "top-right", "top-left", "bottom-right", "bottom-left")]
    [InlineData("vertical-rl", "ltr", "top-right", "bottom-right", "top-left", "bottom-left")]
    [InlineData("vertical-rl", "rtl", "bottom-right", "top-right", "bottom-left", "top-left")]
    [InlineData("vertical-lr", "ltr", "top-left", "bottom-left", "top-right", "bottom-right")]
    [InlineData("vertical-lr", "rtl", "bottom-left", "top-left", "bottom-right", "top-right")]
    [InlineData("sideways-rl", "ltr", "top-right", "bottom-right", "top-left", "bottom-left")]
    [InlineData("sideways-rl", "rtl", "bottom-right", "top-right", "bottom-left", "top-left")]
    [InlineData("sideways-lr", "ltr", "bottom-left", "top-left", "bottom-right", "top-right")]
    [InlineData("sideways-lr", "rtl", "top-left", "bottom-left", "top-right", "bottom-right")]
    public void A_Corner_Is_Where_The_Writing_Mode_And_The_Direction_Have_It(
        string writingMode, string direction, string startStart, string startEnd, string endStart, string endEnd)
    {
        string[] corners = [startStart, startEnd, endStart, endEnd];
        AssertNames(writingMode, direction,
            ["border-start-start-radius", "border-start-end-radius", "border-end-start-radius", "border-end-end-radius"],
            [.. corners.Select(static corner => $"border-{corner}-radius")],
            ["1px", "2px 5px", "3%", "4px"]);
    }

    [Theory]
    [InlineData("horizontal-tb", "ltr", "x", "y")]
    [InlineData("horizontal-tb", "rtl", "x", "y")]
    [InlineData("vertical-rl", "ltr", "y", "x")]
    [InlineData("vertical-rl", "rtl", "y", "x")]
    [InlineData("vertical-lr", "ltr", "y", "x")]
    [InlineData("sideways-rl", "ltr", "y", "x")]
    [InlineData("sideways-lr", "ltr", "y", "x")]
    public void An_Overflow_Is_On_The_Axis_That_The_Writing_Mode_Has_It_On(
        string writingMode, string direction, string inline, string block) =>
        AssertNames(writingMode, direction,
            ["overflow-inline", "overflow-block", "overscroll-behavior-inline", "overscroll-behavior-block"],
            [$"overflow-{inline}", $"overflow-{block}", $"overscroll-behavior-{inline}", $"overscroll-behavior-{block}"],
            ["hidden", "scroll", "none", "contain"]);

    [Theory]
    [InlineData("horizontal-tb", "width", "height")]
    [InlineData("vertical-rl", "height", "width")]
    [InlineData("vertical-lr", "height", "width")]
    [InlineData("sideways-lr", "height", "width")]
    public void A_Size_Is_On_The_Axis_That_The_Writing_Mode_Has_It_On(string writingMode, string inline, string block)
    {
        foreach (var bound in new[] { "", "min-", "max-", "contain-intrinsic-" })
        {
            var page = Build(
                $"section {{ writing-mode: {writingMode}; }} div {{ {bound}inline-size: 10px; {bound}block-size: 20px; }}");
            var computed = page.Engine.GetComputedStyle(page.Div);

            Assert.Equal("10px", computed.GetPropertyValue(bound + inline));
            Assert.Equal("20px", computed.GetPropertyValue(bound + block));
            Assert.Equal("10px", computed.GetPropertyValue(bound + "inline-size"));
            Assert.Equal("20px", computed.GetPropertyValue(bound + "block-size"));
        }
    }

    [Theory]
    [InlineData("horizontal-tb", "1px", "2px")]
    [InlineData("vertical-rl", "2px", "1px")]
    [InlineData("vertical-lr", "2px", "1px")]
    [InlineData("sideways-rl", "2px", "1px")]
    [InlineData("sideways-lr", "2px", "1px")]
    public void A_Script_Finds_Every_Size_By_Its_Flow_Relative_Name_Too(string writingMode, string inline, string block)
    {
        foreach (var bound in new[] { "", "min-", "max-", "contain-intrinsic-" })
        {
            var page = Build($"section {{ writing-mode: {writingMode}; }} div {{ {bound}width: 1px; {bound}height: 2px; }}");

            Assert.Equal(inline, ForScript(page, bound + "inline-size"));
            Assert.Equal(block, ForScript(page, bound + "block-size"));
        }
    }

    [Theory]
    [InlineData("margin-left: 10px", "margin-inline-start", "10px")]
    [InlineData("margin-left: 10px; direction: rtl", "margin-inline-end", "10px")]
    [InlineData("margin-left: 10px; direction: rtl", "margin-inline-start", "0px")]
    [InlineData("padding-top: 10px", "padding-block-start", "10px")]
    [InlineData("left: 10px", "inset-inline-start", "10px")]
    [InlineData("border-left: 1px solid red", "border-inline-start-width", "1px")]
    [InlineData("min-height: 110px", "min-block-size", "110px")]
    // One of the names is declared, and another one is asked for.
    [InlineData("margin: 1px; margin-inline-start: 10px", "margin-inline-end", "1px")]
    [InlineData("margin: 1px; margin-inline: 10px 20px", "margin-block-end", "1px")]
    [InlineData("inline-size: 10px; min-width: 20px", "min-inline-size", "20px")]
    // The value is the computed one.
    [InlineData("--m: 10px; margin-left: var(--m)", "margin-inline-start", "10px")]
    [InlineData("margin-left: calc(4px + 6px)", "margin-inline-start", "10px")]
    [InlineData("margin-left: 10px; margin-left: 20", "margin-inline-start", "10px")]
    [InlineData("margin-left: 10px; margin-left: var(--none)", "margin-inline-start", "0px")]
    [InlineData("margin: inherit; direction: rtl", "margin-inline-start", "2px")]
    [InlineData("all: inherit; direction: rtl", "margin-inline-start", "2px")]
    [InlineData("width: inherit; writing-mode: vertical-rl", "block-size", "5px")]
    [InlineData("MARGIN-LEFT: 10px", "Margin-Inline-Start", "10px")]
    // A corner and an axis get theirs by a shorthand, too.
    [InlineData("border-top-left-radius: 5px 6px", "border-start-start-radius", "5px 6px")]
    [InlineData("border-top-left-radius: 5px; direction: rtl", "border-start-end-radius", "5px")]
    [InlineData("border-radius: 1px 2px 3px 4px", "border-end-start-radius", "4px")]
    [InlineData("border-radius: 1px 2px 3px 4px; writing-mode: vertical-rl", "border-start-end-radius", "3px")]
    [InlineData("border-radius: 1px 2px / 3px; writing-mode: vertical-rl", "border-start-start-radius", "2px 3px")]
    [InlineData("overflow: hidden", "overflow-block", "hidden")]
    [InlineData("overflow: hidden scroll", "overflow-block", "scroll")]
    [InlineData("overflow: hidden scroll; writing-mode: vertical-rl", "overflow-block", "hidden")]
    [InlineData("overflow-y: scroll; overflow-x: auto; writing-mode: vertical-lr", "overflow-inline", "scroll")]
    [InlineData("overscroll-behavior: contain", "overscroll-behavior-inline", "contain")]
    [InlineData("overscroll-behavior: contain none; writing-mode: vertical-rl", "overscroll-behavior-inline", "none")]
    // A border without a color has that of the text.
    [InlineData("color: rgb(3, 3, 3)", "border-inline-start-color", "rgb(3, 3, 3)")]
    [InlineData("color: rgb(3, 3, 3); border-left: 1px solid; direction: rtl", "border-inline-end-color", "rgb(3, 3, 3)")]
    [InlineData("color: rgb(3, 3, 3); border: 1px solid red; border-color: currentcolor", "border-block-end-color", "rgb(3, 3, 3)")]
    // What is not declared has its initial value.
    [InlineData("", "margin-inline-start", "0px")]
    [InlineData("", "padding-block-end", "0px")]
    [InlineData("", "inset-inline-end", "auto")]
    [InlineData("", "border-block-start-width", "0px")]
    [InlineData("", "border-inline-end-style", "none")]
    [InlineData("", "border-inline-start-color", "rgb(0, 0, 0)")]
    [InlineData("", "inline-size", "auto")]
    [InlineData("", "min-block-size", "0px")]
    [InlineData("", "max-inline-size", "none")]
    [InlineData("", "border-start-start-radius", "0px")]
    [InlineData("", "border-end-end-radius", "0px")]
    [InlineData("", "overflow-inline", "visible")]
    [InlineData("", "overscroll-behavior-block", "auto")]
    public void A_Script_Finds_A_Name_That_Is_Not_Declared(string declarations, string property, string expected) =>
        Assert.Equal(expected, ForScript(Build(
            $"section {{ margin: 1px 2px 3px 4px; width: 5px; }} div {{ {declarations} }}"), property));

    // Who else reads a style takes a name that is there for a declared one.
    [Fact]
    public void Only_A_Script_Finds_A_Name_That_Is_Not_Declared()
    {
        var page = Build("div { margin-left: 1px; padding-block-start: 2px; }");

        Assert.Equal("margin-left, padding-top", Names(page.Engine.GetCascadedStyle(page.Div)));
        Assert.Equal("margin-left, padding-block-start, padding-top", Names(page.Engine.GetCascadedDeclaredValues(page.Div)));
        Assert.Equal("block-size, height, inline-size, margin-left, padding-block-start, padding-top, width",
            Names(page.Engine.GetSparseComputedStyle(page.Div, sparseInheritance: true)));

        static string Names(IReadOnlyDictionary<string, string> style) => string.Join(", ", style.Keys.Order(StringComparer.Ordinal));
    }

    // Each element of a page has a style, and hardly any is asked for one of these names. So a style has them only
    // when it is asked, declared or not.
    [Fact]
    public void A_Style_Does_Not_Keep_The_Names()
    {
        var page = Build("section { direction: rtl; } div { margin-inline: 1px 2px; inline-size: 3px; left: 4px; }");
        var style = page.Engine.GetComputedStyle(page.Div);

        Assert.DoesNotContain(style.AsMap().Keys, static name => CssFlow.Initial.PhysicalNameOf(name) is not null);
        Assert.Equal(("1px", "3px", "4px"),
            (ForScript(page, "margin-inline-start"), ForScript(page, "inline-size"), ForScript(page, "inset-inline-end")));
    }

    // The renderer lays out vertical text as horizontal text, which it then turns, and takes a width without a
    // height for both sizes. A size that is declared by its flow-relative name alone keeps that there, and it has
    // it right.
    [Theory]
    [InlineData("min-inline-size: 1px; max-width: 2px;", "max-width: 2px; min-width: 1px")]
    [InlineData("max-inline-size: 1px; block-size: auto;", "height: auto; max-width: 1px")]
    [InlineData("min-inline-size: 1px; min-width: 2px;", "min-width: 2px")]
    [InlineData("min-width: 2px; min-inline-size: 1px;", "min-width: 1px")]
    [InlineData("min-inline-size: 1px; min-width: bogus;", "min-width: 1px")]
    [InlineData("max-inline-size: 1px; max-width: calc(100%-10px);", "max-width: 1px")]
    [InlineData("writing-mode: vertical-rl; min-inline-size: 1px; min-width: 2px;", "min-inline-size: 1px; min-width: 2px")]
    [InlineData("writing-mode: vertical-rl; min-height: 2px; min-inline-size: 1px;", "min-height: 1px")]
    [InlineData("writing-mode: vertical-rl; max-block-size: 1px;", "max-block-size: 1px")]
    [InlineData("writing-mode: vertical-rl; contain-intrinsic-inline-size: auto 1px;", "contain-intrinsic-inline-size: auto 1px")]
    [InlineData("writing-mode: vertical-rl; block-size: inherit;", "block-size: 9px")]
    public void The_Renderer_Gets_A_Size_By_The_Name_It_Can_Do_With(string declarations, string expected)
    {
        var page = Build($"section {{ width: 9px; height: 8px; }} div {{ {declarations} }}");

        var sizes = page.Engine.GetCascadedStyle(page.Div)
            .Where(static property => property.Key != "writing-mode").OrderBy(static property => property.Key, StringComparer.Ordinal);

        Assert.Equal(expected, string.Join("; ", sizes.Select(static size => $"{size.Key}: {size.Value}")));
    }

    [Theory]
    // Of equal declarations the later one wins, whichever name it has.
    [InlineData("div { margin-left: 1px; margin-inline-start: 2px; }", "left 2px")]
    [InlineData("div { margin-inline-start: 2px; margin-left: 1px; }", "left 1px")]
    [InlineData("div { margin-inline-start: 2px; margin: 1px; }", "top 1px, right 1px, bottom 1px, left 1px")]
    [InlineData("div { margin: 1px; margin-inline: 2px 3px; }", "top 1px, right 3px, bottom 1px, left 2px")]
    [InlineData("div { margin-block: 1px; margin-top: 2px; }", "top 2px, bottom 1px")]
    [InlineData("div { margin-inline: 2px; margin-inline-start: 3px; }", "right 2px, left 3px")]
    [InlineData("div { margin-inline-start: 3px; margin-inline: 2px; }", "right 2px, left 2px")]
    [InlineData("div { MARGIN-Inline-START: 2px; }", "left 2px")]
    // The other criteria of the cascade come before that.
    [InlineData("section div { margin-inline-start: 2px; } div { margin-left: 1px; }", "left 2px")]
    [InlineData("section div { margin-left: 1px; } div { margin-inline-start: 2px; }", "left 1px")]
    [InlineData("div { margin-inline-start: 2px !important; margin-left: 1px; }", "left 2px")]
    [InlineData("div { margin-left: 1px !important; margin-inline-start: 2px; }", "left 1px")]
    [InlineData("@layer { section div { margin-inline-start: 2px; } } div { margin-left: 1px; }", "left 1px")]
    [InlineData("@layer { div { margin-inline-start: 2px !important; } } div { margin-left: 1px !important; }", "left 2px")]
    [InlineData("@layer { div { margin-inline-start: 2px; } } div { margin-left: revert-layer; }", "left 2px")]
    [InlineData("@layer { div { margin-left: 1px; } } div { margin-inline-start: revert-layer; }", "left 1px")]
    [InlineData("@layer { div { margin-inline: 2px 3px; } } div { margin-left: var(--none, revert-layer); }", "right 3px, left 2px")]
    [InlineData("@layer { div { --m: 2px 3px; margin-inline: var(--m); } } div { margin-left: var(--none, revert-layer); }", "right 3px, left 2px")]
    [InlineData("@layer { div { margin: 1px; } } div { margin-inline: var(--none, revert-layer); margin-top: 2px; }", "top 2px, right 1px, bottom 1px, left 1px")]
    // A value is checked, and one that is invalid once its var() is substituted is `unset`.
    [InlineData("div { margin-left: 1px; margin-inline-start: 5; }", "left 1px")]
    [InlineData("div { margin-left: 1px; margin-inline-start: none; }", "left 1px")]
    [InlineData("div { margin: 1px; margin-inline: 2px 3px 4px; }", "top 1px, right 1px, bottom 1px, left 1px")]
    [InlineData("div { margin-left: 1px; margin-inline-start: initial; }", "")]
    [InlineData("div { --m: none; margin-left: 1px; margin-inline-start: var(--m); }", "")]
    [InlineData("div { --m: 2px; margin-left: 1px; margin-inline-start: var(--m); }", "left 2px")]
    [InlineData("div { --m: 2px 3px; margin-left: 1px; margin-inline: var(--m); }", "right 3px, left 2px")]
    [InlineData("div { --m: 2px 3px; direction: rtl; margin-inline: var(--m); margin-left: 1px; }", "right 2px, left 1px")]
    [InlineData("div { margin: 1px; margin-inline: 2px var(--none); }", "top 1px, bottom 1px")]
    [InlineData("div { --m: red; margin: 1px; margin-inline: var(--m); }", "top 1px, bottom 1px")]
    public void Both_Names_Compete_In_The_Cascade(string css, string expected) =>
        AssertMargins(expected, Build(css));

    /// <summary>The radii of the corners, clockwise from the top left. What is not there is initial.</summary>
    private static string Corners(IReadOnlyDictionary<string, string> style) =>
        string.Join(", ", new[] { "top-left", "top-right", "bottom-right", "bottom-left" }
            .Select(corner => style.GetValueOrDefault($"border-{corner}-radius", "0px")));

    [Theory]
    [InlineData("div { border-start-start-radius: 5px; direction: rtl; }", "0px, 5px, 0px, 0px")]
    [InlineData("div { border-start-end-radius: 5px; writing-mode: vertical-rl; }", "0px, 0px, 5px, 0px")]
    [InlineData("div { border-start-start-radius: 5px; border-radius: 1px; }", "1px, 1px, 1px, 1px")]
    [InlineData("div { border-radius: 1px; border-start-start-radius: 5px 6px; }", "5px 6px, 1px, 1px, 1px")]
    [InlineData("div { border-top-left-radius: 1px; border-start-start-radius: 2px; }", "2px, 0px, 0px, 0px")]
    [InlineData("div { border-start-start-radius: 2px; border-top-left-radius: 1px; }", "1px, 0px, 0px, 0px")]
    [InlineData("div { direction: rtl; border-start-start-radius: 2px; border-top-left-radius: 1px; }", "1px, 2px, 0px, 0px")]
    [InlineData("div { border-radius: 1px 2px 3px / 4px 5px; BORDER-End-END-Radius: 6px; }", "1px 4px, 2px 5px, 6px, 2px 5px")]
    // The other criteria of the cascade come before the order.
    [InlineData("section div { border-start-start-radius: 2px; } div { border-radius: 1px; }", "2px, 1px, 1px, 1px")]
    [InlineData("section div { border-radius: 1px; } div { border-start-start-radius: 2px; }", "1px, 1px, 1px, 1px")]
    [InlineData("div { border-end-end-radius: 2px !important; border-radius: 1px; }", "1px, 1px, 2px, 1px")]
    [InlineData("@layer { section div { border-start-end-radius: 2px; } } div { border-radius: 1px; }", "1px, 1px, 1px, 1px")]
    [InlineData("@layer { div { border-radius: 1px 2px / 3px; } } div { border-start-end-radius: revert-layer; }", "1px 3px, 2px 3px, 1px 3px, 2px 3px")]
    [InlineData("@layer { div { border-start-start-radius: 2px; } } div { border-radius: var(--none, revert-layer); }", "2px, 0px, 0px, 0px")]
    [InlineData("div { border-start-start-radius: 2px; all: unset; border-start-end-radius: 1px; }", "0px, 1px, 0px, 0px")]
    // A radius is checked by either name, and so is the shorthand.
    [InlineData("div { border-radius: 1px; border-start-start-radius: 2px 3px 4px; }", "1px, 1px, 1px, 1px")]
    [InlineData("div { border-radius: 1px; border-start-start-radius: 2px / 3px; }", "1px, 1px, 1px, 1px")]
    [InlineData("div { border-radius: 1px; border-start-start-radius: 2px -3px; }", "1px, 1px, 1px, 1px")]
    [InlineData("div { border-radius: 1px; border-start-start-radius: 2; }", "1px, 1px, 1px, 1px")]
    [InlineData("div { border-start-start-radius: 2px; border-top-left-radius: none; }", "2px, 0px, 0px, 0px")]
    [InlineData("div { border-start-start-radius: 2px; border-radius: 1px 2px 3px 4px 5px; }", "2px, 0px, 0px, 0px")]
    [InlineData("div { border-radius: 1px; border-start-start-radius: initial; }", "0px, 1px, 1px, 1px")]
    [InlineData("div { border-radius: 1px; border-start-start-radius: calc(1px + 1px) 10%; }", "2px 10%, 1px, 1px, 1px")]
    [InlineData("div { --r: 5px 6px; border-radius: 1px; border-start-start-radius: var(--r); }", "5px 6px, 1px, 1px, 1px")]
    [InlineData("div { --r: 5px / 6px; border-radius: 1px; border-start-start-radius: var(--r); }", "0px, 1px, 1px, 1px")]
    [InlineData("div { --r: 1px 2px / 3px; border-start-start-radius: 9px; border-radius: var(--r); }", "1px 3px, 2px 3px, 1px 3px, 2px 3px")]
    [InlineData("div { --r: 1px red; border-start-start-radius: 9px; border-radius: var(--r); }", "0px, 0px, 0px, 0px")]
    // The old name of the shorthand competes as well.
    [InlineData("div { border-radius: 4px; -webkit-border-radius: 8px; }", "8px, 8px, 8px, 8px")]
    [InlineData("div { border-start-start-radius: 2px; -webkit-border-radius: 8px; }", "8px, 8px, 8px, 8px")]
    [InlineData("div { -webkit-border-radius: 8px; border-start-start-radius: 2px; }", "2px, 8px, 8px, 8px")]
    [InlineData("div { border-radius: 4px; -webkit-border-radius: foo; }", "4px, 4px, 4px, 4px")]
    [InlineData("div { --r: 8px; border-start-start-radius: 2px; -webkit-border-radius: var(--r); }", "8px, 8px, 8px, 8px")]
    public void Both_Names_Of_A_Corner_Compete_In_The_Cascade(string css, string expected) =>
        Assert.All(Styles(Build(css)), entry =>
            Assert.Equal($"{entry.Reader}: {expected}", $"{entry.Reader}: {Corners(entry.Style)}"));

    // What is expected is what the property has on the horizontal axis, and then on the vertical one.
    [Theory]
    [InlineData("overflow", "overflow-inline: hidden; overflow-block: scroll; writing-mode: vertical-rl", "scroll hidden")]
    [InlineData("overflow", "overflow-inline: hidden; overflow: scroll", "scroll scroll")]
    [InlineData("overflow", "overflow: scroll; overflow-inline: hidden", "hidden scroll")]
    [InlineData("overflow", "overflow: scroll auto; overflow-inline: hidden; writing-mode: vertical-lr", "scroll hidden")]
    [InlineData("overflow", "overflow-inline: hidden; overflow-x: scroll; overflow-y: auto", "scroll auto")]
    [InlineData("overflow", "overflow-x: scroll; overflow-y: auto; Overflow-INLINE: hidden", "hidden auto")]
    [InlineData("overflow", "overflow-block: hidden !important; overflow: scroll", "scroll hidden")]
    [InlineData("overflow", "overflow: clip visible; overflow-block: clip", "clip clip")]
    [InlineData("overflow", "overflow: scroll; overflow-inline: hidden hidden", "scroll scroll")]
    [InlineData("overflow", "overflow: scroll; overflow-inline: none", "scroll scroll")]
    [InlineData("overflow", "overflow-inline: scroll; overflow-block: scroll; overflow-x: hidden hidden", "scroll scroll")]
    [InlineData("overflow", "overflow-inline: scroll; overflow-block: scroll; overflow: hidden hidden hidden", "scroll scroll")]
    [InlineData("overflow", "--o: hidden scroll; overflow-inline: auto; overflow: var(--o)", "hidden scroll")]
    [InlineData("overscroll-behavior", "overscroll-behavior-inline: none; writing-mode: vertical-rl", "auto none")]
    [InlineData("overscroll-behavior", "overscroll-behavior-inline: none; overscroll-behavior: contain", "contain contain")]
    [InlineData("overscroll-behavior", "overscroll-behavior: contain; overscroll-behavior-inline: none", "none contain")]
    [InlineData("overscroll-behavior", "overscroll-behavior: contain none; overscroll-behavior-inline: chain; writing-mode: vertical-rl", "contain chain")]
    [InlineData("overscroll-behavior", "overscroll-behavior-y: none; overscroll-behavior-block: contain", "auto contain")]
    [InlineData("overscroll-behavior", "overscroll-behavior: contain; overscroll-behavior-inline: hidden", "contain contain")]
    [InlineData("overscroll-behavior", "overscroll-behavior-inline: contain; overscroll-behavior-x: none none", "contain auto")]
    [InlineData("overscroll-behavior", "overscroll-behavior-inline: contain; overscroll-behavior: none none none", "contain auto")]
    [InlineData("overscroll-behavior", "--o: none contain; overscroll-behavior: contain; overscroll-behavior-inline: var(--o)", "auto contain")]
    public void Both_Names_Of_An_Axis_Compete_In_The_Cascade(string property, string declarations, string expected)
    {
        var initial = CssComputedDefaults.InitialValues[property];

        Assert.All(Styles(Build($"div {{ {declarations} }}")), entry => Assert.Equal($"{entry.Reader}: {expected}",
            $"{entry.Reader}: {entry.Style.GetValueOrDefault(property + "-x", initial)} {entry.Style.GetValueOrDefault(property + "-y", initial)}"));
    }

    // The renderer sets every corner by the shorthand and each one by its own name, in the order in which it finds
    // them. For the box behind a dialog it takes the shorthand alone. So that has to say what has won.
    [Theory]
    [InlineData("border-radius: 1px", "1px")]
    [InlineData("border-radius: 1px 1px 1px 1px / 1px", "1px")]
    [InlineData("border-radius: 1px 2px", "1px 2px")]
    [InlineData("border-radius: 1px 2px 3px", "1px 2px 3px")]
    [InlineData("border-radius: 1px 2px 3px 4px/5px", "1px 2px 3px 4px / 5px")]
    [InlineData("border-radius: 5px / 10px", "5px / 10px")]
    [InlineData("border-start-start-radius: 5px; border-radius: 1px", "1px")]
    [InlineData("border-radius: 1px; border-start-start-radius: 5px 6px", "5px 1px 1px / 6px 1px 1px")]
    [InlineData("border-radius: 1px; border-end-end-radius: 5px", "1px 1px 5px")]
    [InlineData("border-top-left-radius: 5px !important; border-radius: 1px", "5px 1px 1px")]
    [InlineData("border-radius: 1px; border-end-end-radius: 5px; border-radius: 2px", "2px")]
    [InlineData("border-bottom-left-radius: 5px !important; border-radius: 1px 2px", "1px 2px 1px 5px")]
    [InlineData("border-radius: 1px; border-start-start-radius: inherit", "9px 1px 1px")]
    [InlineData("border-radius: 1px; border-start-start-radius: unset", "0px 1px 1px")]
    [InlineData("border-radius: inherit; border-start-end-radius: 1px", "9px 1px 7px 6px")]
    [InlineData("border-radius: 4px; -webkit-border-radius: 8px", "8px")]
    // It is not there if it is not declared.
    [InlineData("border-start-start-radius: 5px", null)]
    [InlineData("", null)]
    public void The_Renderer_Gets_A_Border_Radius_That_Says_What_Has_Won(string declarations, string? expected)
    {
        foreach (var pseudoElement in new[] { null, "::backdrop" })
        {
            var parent = pseudoElement is null ? "section" : "div";
            var page = Build($"{parent} {{ border-radius: 9px 8px 7px 6px; }} div{pseudoElement} {{ {declarations} }}");
            var cascaded = page.Engine.GetCascadedStyle(page.Div, pseudoElement);

            Assert.Equal(expected, cascaded.GetValueOrDefault("border-radius"));
            if (expected is not null)
            {
                var corners = new Dictionary<string, string> { ["border-radius"] = expected };
                CssStyleEngine.ExpandShorthands(corners);
                Assert.Equal(Corners(corners), Corners(cascaded));
            }
        }
    }

    // In quirks mode a length can go without a unit, and has none here, where Chromium has pixels. By a flow-relative
    // name that is invalid, unless it comes out of a variable: a longhand is read as the physical one by then.
    [Theory]
    [InlineData("div { margin-left: 1px; margin-inline-start: 5; }", "left 1px")]
    [InlineData("div { margin-left: 1px; margin-inline: 5; }", "left 1px")]
    [InlineData("div { --m: 5; margin-left: 1px; margin-inline-start: var(--m); }", "left 5")]
    [InlineData("div { --m: -5; margin-left: 1px; margin-inline-start: var(--m); }", "left -5")]
    [InlineData("div { --m: 5; margin-left: 1px; margin-inline: var(--m); }", "")]
    public void A_Unit_Can_Be_Missing_In_Quirks_Mode(string css, string expected)
    {
        CssDocumentMode.QuirksMode = true;
        try
        {
            AssertMargins(expected, Build(css));
        }
        finally
        {
            CssDocumentMode.QuirksMode = false;
        }
    }

    // Quirks mode has no radius without a unit, not even out of a variable.
    [Theory]
    [InlineData("div { border-start-start-radius: 1px; border-start-start-radius: 5; }", "1px, 0px, 0px, 0px")]
    [InlineData("div { border-start-start-radius: 1px; border-top-left-radius: 5; }", "1px, 0px, 0px, 0px")]
    [InlineData("div { border-start-start-radius: 1px; border-radius: 5; }", "1px, 0px, 0px, 0px")]
    [InlineData("div { --r: 5; border-radius: 1px; border-start-start-radius: var(--r); }", "0px, 1px, 1px, 1px")]
    [InlineData("div { --r: 5; border-start-start-radius: 1px; border-radius: var(--r); }", "0px, 0px, 0px, 0px")]
    public void A_Radius_Has_A_Unit_In_Quirks_Mode_Too(string css, string expected)
    {
        CssDocumentMode.QuirksMode = true;
        try
        {
            Assert.All(Styles(Build(css)), entry => Assert.Equal(expected, Corners(entry.Style)));
        }
        finally
        {
            CssDocumentMode.QuirksMode = false;
        }
    }

    // The parent can have its sides elsewhere.
    [Theory]
    [InlineData("section { margin: 1px 2px 3px 4px; } div { direction: rtl; margin-inline-start: inherit; }", "right 2px")]
    [InlineData("section { direction: rtl; margin-inline-start: 1px; } div { direction: ltr; margin-inline: inherit; }", "right 1px")]
    [InlineData("section { direction: rtl; margin-inline-start: 1px; } div { direction: ltr; margin-inline-start: inherit; }", "")]
    public void What_Is_Inherited_Is_The_Margin_Of_The_Same_Side(string css, string expected)
    {
        var page = Build(css);

        // HtmlBridge is given the keyword, by the name of the side.
        Assert.All(Styles(page)[..2], entry => Assert.Equal(expected, Margins(entry.Style)));
    }

    [Theory]
    [InlineData("section { border-radius: 1px 2px 3px 4px; } div { direction: rtl; border-start-start-radius: inherit; }", "0px, 2px, 0px, 0px")]
    [InlineData("section { direction: rtl; border-start-start-radius: 1px; } div { direction: ltr; border-start-start-radius: inherit; }", "0px, 0px, 0px, 0px")]
    [InlineData("section { direction: rtl; border-start-start-radius: 1px 2px; } div { direction: ltr; border-radius: inherit; }", "0px, 1px 2px, 0px, 0px")]
    public void What_Is_Inherited_Is_The_Radius_Of_The_Same_Corner(string css, string expected)
    {
        var page = Build(css);

        Assert.All(Styles(page)[..2], entry => Assert.Equal(expected, Corners(entry.Style)));
    }

    [Theory]
    [InlineData("div { margin-left: 1px; }", "margin-inline-start: 2px", "left 2px")]
    [InlineData("div { margin-inline-start: 2px !important; }", "margin-left: 1px", "left 2px")]
    [InlineData("div { margin-inline-start: 2px; }", "direction: rtl", "right 2px")]
    [InlineData("div { margin-inline-start: 2px; }", "WRITING-MODE: vertical-lr", "top 2px")]
    public void An_Inline_Style_Takes_Part(string css, string inline, string expected) =>
        AssertMargins(expected, Build(css, inline));

    // The renderer knows the two shorthands for an axis, and would put them over the longhands.
    [Theory]
    [InlineData("border: 1px solid red; border-inline-start: 2px dotted blue;", "2px dotted blue")]
    [InlineData("border-inline-start: 2px dotted blue; border: 1px solid red;", "1px solid red")]
    [InlineData("border-left: 1px solid red; border-inline: 2px dotted blue;", "2px dotted blue")]
    [InlineData("border-inline: 2px dotted blue; border-left-width: 1px;", "1px dotted blue")]
    [InlineData("border-left-width: 1px !important; border-inline: 2px dotted blue;", "1px dotted blue")]
    [InlineData("border: 1px solid red; border-inline-width: 2px 3px; border-inline-color: blue lime;", "2px solid blue")]
    [InlineData("border: 1px solid red; border-inline-style: dotted dotted dotted;", "1px solid red")]
    [InlineData("border: 1px solid red; border-inline-start-style: foo;", "1px solid red")]
    [InlineData("--b: 2px dotted blue; border-block: 1px solid red; border-inline-start: var(--b);", "2px dotted blue")]
    [InlineData("writing-mode: vertical-lr; border-inline: 1px solid red; border-block: 2px dotted blue;", "2px dotted blue")]
    public void A_Border_Is_What_Wins_For_Each_Of_Its_Parts(string declarations, string expected)
    {
        var page = Build($"div {{ {declarations} }}");

        Assert.All(Styles(page), entry => Assert.Equal(expected,
            string.Join(' ', new[] { "width", "style", "color" }.Select(part => entry.Style.GetValueOrDefault($"border-left-{part}")))));
        var cascaded = page.Engine.GetCascadedStyle(page.Div);
        Assert.False(cascaded.ContainsKey("border-inline"));
        Assert.False(cascaded.ContainsKey("border-block"));
    }

    [Theory]
    [InlineData("section { direction: rtl; }", "right")]
    [InlineData("html { direction: rtl; }", "right")]
    [InlineData("div { direction: rtl; }", "right")]
    [InlineData("div { DIRECTION: RTL; }", "right")]
    [InlineData("section { direction: rtl; } div { direction: ltr; }", "left")]
    [InlineData("section { direction: rtl; } div { direction: initial; }", "left")]
    [InlineData("section { direction: rtl; } div { direction: inherit; }", "right")]
    [InlineData("section { direction: rtl; } div { direction: unset; }", "right")]
    [InlineData("div { direction: rtl; direction: foo; }", "right")]
    [InlineData("@layer { div { direction: rtl; } } div { direction: revert-layer; }", "right")]
    [InlineData("@layer { div { direction: rtl; } } div { direction: var(--none, revert-layer); }", "right")]
    [InlineData("section { --d: rtl; } div { direction: var(--d); }", "right")]
    [InlineData("section { --d: ltr; } div { --d: rtl; direction: var(--d); }", "right")]
    [InlineData("section { direction: rtl; } div { direction: var(--none); }", "right")]
    [InlineData("section { writing-mode: vertical-rl; }", "top")]
    [InlineData("section { writing-mode: vertical-rl; direction: rtl; }", "bottom")]
    [InlineData("section { direction: rtl; } div { writing-mode: vertical-rl; }", "bottom")]
    [InlineData("section { writing-mode: vertical-rl; } div { writing-mode: horizontal-tb; }", "left")]
    [InlineData("section { writing-mode: vertical-rl; } div { writing-mode: initial; }", "left")]
    [InlineData("section { writing-mode: vertical-rl; } div { writing-mode: foo; }", "top")]
    [InlineData("section { writing-mode: vertical-rl; } div { all: initial; }", "left")]
    [InlineData("section { writing-mode: vertical-rl; } div { all: unset; }", "top")]
    public void The_Flow_Is_Declared_Or_Inherited(string css, string side) => AssertInlineStart(side, css);

    // The attribute counts where the cascade has no direction. HtmlBridge has no user-agent sheet that says so.
    [Theory]
    [InlineData("rtl", null, "", "right")]
    [InlineData("RTL", null, "", "right")]
    [InlineData(" rtl ", null, "", "left")]
    [InlineData(null, "rtl", "", "right")]
    [InlineData("rtl", "ltr", "", "left")]
    [InlineData("rtl", "foo", "", "right")]
    [InlineData("rtl", "", "", "right")]
    [InlineData("rtl", null, "section { direction: ltr; }", "left")]
    [InlineData(null, "rtl", "div { direction: ltr; }", "left")]
    [InlineData(null, "rtl", "div { direction: inherit; }", "left")]
    [InlineData(null, "rtl", "div { direction: var(--none); }", "left")]
    [InlineData(null, "rtl", "div { direction: revert-layer; }", "right")]
    [InlineData(null, "rtl", "div { direction: foo; }", "right")]
    [InlineData(null, "rtl", "div { writing-mode: vertical-rl; }", "bottom")]
    public void The_Dir_Attribute_Is_A_Direction(string? sectionDir, string? divDir, string css, string side) =>
        AssertInlineStart(side, css, sectionDir, divDir);

    [Theory]
    [InlineData("div { direction: rtl; }", null, "right")]
    [InlineData("div { direction: rtl; } div::before { direction: ltr; }", null, "left")]
    [InlineData("div::before { direction: rtl; }", null, "right")]
    [InlineData("div { --d: ltr; } div::before { --d: rtl; direction: var(--d); }", null, "right")]
    [InlineData("", "rtl", "right")]
    [InlineData("div { direction: ltr; }", "rtl", "left")]
    [InlineData("div::before { direction: ltr; }", "rtl", "left")]
    public void A_Pseudo_Element_Inherits_The_Flow_Of_Its_Element(string css, string? dir, string side) =>
        AssertInlineStart(side, css, divDir: dir, pseudoElement: "::before");

    // HtmlBridge asks for what the sheets declare, and puts the inline style over it itself. The inline style
    // still has a say in where the sides are.
    [Theory]
    [InlineData("", "margin-inline-start: 5px; margin-left: 5px")]
    [InlineData("direction: rtl", "margin-inline-start: 5px; margin-right: 5px")]
    [InlineData("margin-left: 1px", "margin-inline-start: 5px; margin-left: 5px")]
    public void What_The_Sheets_Declare_Has_Both_Names(string inline, string expected)
    {
        var page = Build("div { margin-inline-start: 5px; }", inline);

        var declared = page.Engine.GetCascadedDeclaredValues(page.Div).OrderBy(static property => property.Key, StringComparer.Ordinal);

        Assert.Equal(expected, string.Join("; ", declared.Select(static property => $"{property.Key}: {property.Value}")));
    }

    [Fact]
    public void A_Script_Finds_By_Both_Names_What_Has_Won()
    {
        var page = Build(
            "div { direction: rtl; margin: 1px; margin-inline-start: 2px; margin-inline-end: 3px; margin-left: 4px; }");
        var computed = page.Engine.GetComputedStyle(page.Div);

        Assert.Equal("2px", computed.GetPropertyValue("margin-right"));
        Assert.Equal("2px", computed.GetPropertyValue("margin-inline-start"));
        Assert.Equal("4px", computed.GetPropertyValue("margin-left"));
        Assert.Equal("4px", computed.GetPropertyValue("margin-inline-end"));
    }

    [Fact]
    public void A_Change_Of_The_Direction_Further_Up_Is_Followed()
    {
        var page = Build("div { margin-inline-start: 5px; }");
        AssertMargins("left 5px", page);

        page.Section.SetAttribute("dir", "rtl");
        AssertMargins("right 5px", page);

        page.Section.SetAttribute("style", "writing-mode: vertical-rl");
        AssertMargins("bottom 5px", page);

        page.Section.RemoveAttribute("dir");
        AssertMargins("top 5px", page);
    }

    // A host that knows how far a change reaches names the elements, and the engine keeps the rest.
    [Fact]
    public void A_Change_That_The_Host_Tells_Of_Is_Followed()
    {
        var page = Build("div { margin-inline-start: 5px; }");
        var direction = "ltr";
        page.Engine.SetInlineStyleSource(element => element == page.Section ? $"direction: {direction}" : null);
        AssertMargins("left 5px", page);

        direction = "rtl";
        page.Engine.InvalidateComputedStyleCaches(new HashSet<DomElement> { page.Section, page.Div });

        AssertMargins("right 5px", page);
    }

    // A style is a snapshot. It has the sides of its time, and the next one has those of the new direction.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_Style_Has_The_Flow_That_It_Was_Made_With(bool byHost)
    {
        var page = Build("div { margin-left: 1px; margin-right: 2px; }");
        var direction = "ltr";
        page.Engine.SetInlineStyleSource(element => element == page.Section ? $"direction: {direction}" : null);
        var style = page.Engine.GetComputedStyle(page.Div);

        direction = "rtl";
        if (byHost)
            page.Engine.InvalidateComputedStyleCaches(new HashSet<DomElement> { page.Section, page.Div });
        else
            page.Section.SetAttribute("style", "direction: rtl");

        Assert.Equal("2px", ForScript(page, "margin-inline-start"));
        Assert.Equal("1px", style.GetPropertyValue("margin-inline-start"));
    }

    // The flow is looked for up to the root, but each element is asked once, and in a list and not on the stack.
    [Theory]
    [InlineData("div { margin-inline-start: 5px; }")]
    [InlineData("div { margin-inline-start: 5px; } section { direction: rtl; }")]
    public void Each_Element_Is_Asked_For_Its_Flow_Once(string css)
    {
        const int Depth = 3000;
        var page = Build(css);
        var innermost = page.Div;
        for (var level = 1; level < Depth; level++)
        {
            var child = page.Div.OwnerDocument.CreateElement("div");
            innermost.AppendChild(child);
            innermost = child;
        }

        var side = css.Contains("rtl") ? "margin-right" : "margin-left";
        for (var element = innermost; element != page.Section; element = element.ParentElement!)
            Assert.Equal("5px", page.Engine.GetCascadedDeclaredValues(element)[side]);

        // Every one but the innermost has a child that inherits its flow.
        Assert.Equal(Depth + 1, page.Engine.FlowResolutionCount);
    }
}
