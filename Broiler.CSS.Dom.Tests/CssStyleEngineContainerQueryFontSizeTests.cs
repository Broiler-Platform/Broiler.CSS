using Broiler.Dom;

namespace Broiler.CSS.Dom.Tests;

/// <summary>
/// The font sizes that an <c>@container</c> query goes by. An <c>em</c> is that of the container, and a <c>rem</c> that
/// of the root, in a bound and in the size that a container declares. Both were 16px on any page.
/// </summary>
/// <remarks>
/// The outcomes are Chromium's, in a viewport of 1000 by 800, unless it says otherwise. The elements are given by their
/// inline styles, from the one inside of the root to the container.
/// </remarks>
public sealed class CssStyleEngineContainerQueryFontSizeTests
{
    private const string Container = "container-type: inline-size;";

    // ---- A bound --------------------------------------------------------------

    [Theory]
    [InlineData("10px", "10rem", 100)]
    [InlineData("10px", "calc(10rem + 1px)", 101)]
    [InlineData("10px", "10em", 200)]
    [InlineData("62.5%", "10rem", 100)]
    [InlineData("62.5%", "calc(10rem + 1px)", 101)]
    [InlineData("62.5%", "10em", 200)]
    [InlineData("16px", "10rem", 160)]
    [InlineData("16px", "calc(10rem + 1px)", 161)]
    [InlineData("16px", "10em", 200)]
    [InlineData("10px", "10REM", 100)]
    [InlineData("10px", "10Em", 200)]
    [InlineData("10px", "1.25e1rem", 125)]
    [InlineData("10px", "calc(3em - 1rem)", 50)]
    [InlineData("10px", "calc((1rem + 2em) * 3)", 150)]
    [InlineData("10px", "min(10rem, 10em)", 100)]
    [InlineData("10px", "max(10rem, 10em)", 200)]
    [InlineData("10px", "clamp(5em, 15rem, 10em)", 150)]
    [InlineData("10px", "calc(10vw + 2rem)", 120)]
    public void A_Bound_Goes_By_The_Font_Sizes_Of_The_Container_And_The_Root(string root, string bound, int width) =>
        AssertBound(width, bound, root, "font-size: 20px;");

    /// <summary>The other forms of a condition read their bounds in the same way.</summary>
    [Theory]
    [InlineData("(max-width: 10rem)", 100, 101)]
    [InlineData("(max-width: 10em)", 200, 201)]
    [InlineData("(width <= 10rem)", 100, 101)]
    [InlineData("(10rem >= width)", 100, 101)]
    [InlineData("(5rem < width < 10em)", 199, 200)]
    [InlineData("(10rem < width < 100em)", 101, 100)]
    [InlineData("not (width > 10rem)", 100, 101)]
    [InlineData("(max-width: 1rem) or (inline-size < 10em)", 199, 200)]
    public void Every_Form_Of_A_Bound_Does(string query, int applies, int doesNot)
    {
        Assert.True(Applies(query, "10px", $"{Container} font-size: 20px; width: {applies}px;"));
        Assert.False(Applies(query, "10px", $"{Container} font-size: 20px; width: {doesNot}px;"));
    }

    // ---- What the font sizes are ----------------------------------------------

    [Theory]
    [InlineData("2rem", 320)] // the root's own rem is the initial font size
    [InlineData("2em", 320)]
    [InlineData("50%", 80)]
    [InlineData("larger", 192)]
    [InlineData("small", 130)]
    [InlineData("1vw", 100)]
    [InlineData("0", 0)]
    [InlineData("calc(5px * 2)", 100)]
    // The renderer calculates these, and a query cannot wait for it.
    [InlineData("calc(1rem - 6px)", 100)]
    [InlineData("calc(50% + 2px)", 100)]
    [InlineData("calc(100% + .4vw)", 200)]
    [InlineData("clamp(8px, 1vw, 14px)", 100)]
    [InlineData("max(1vw, 12px)", 120)]
    [InlineData("1vi", 100)]
    public void The_Root_Can_Have_Any_Font_Size(string root, int width) =>
        AssertBound(width, "10rem", root, "font-size: 20px;");

    [Theory]
    [InlineData("", "", 100)]
    [InlineData("font-size: 30px;", "", 300)]
    [InlineData("font-size: 30px;", "font-size: 2em;", 600)]
    [InlineData("font-size: 30px;", "font-size: 2rem;", 200)]
    [InlineData("font-size: 30px;", "font-size: 50%;", 150)]
    [InlineData("font-size: 30px;", "font-size: larger;", 360)]
    [InlineData("font-size: 30px;", "font-size: small;", 130)]
    [InlineData("font-size: 30px;", "font-size: initial;", 160)]
    [InlineData("font-size: 30px;", "font-size: inherit;", 300)]
    [InlineData("font-size: 30px;", "font-size: unset;", 300)]
    [InlineData("font-size: 30px;", "font: 25px serif;", 250)]
    [InlineData("--size: 25px;", "font-size: var(--size);", 250)]
    [InlineData("font-size: medium;", "font-family: monospace;", 130)]
    [InlineData("", "font-size: 2vw;", 200)]
    // And those that it takes the renderer to know. What they come to is inherited, and not what is declared.
    [InlineData("font-size: 30px;", "font-size: calc(1em + 4px);", 340)]
    [InlineData("font-size: 30px;", "font-size: calc(50% + 1rem);", 250)]
    [InlineData("font-size: 30px;", "font-size: clamp(1rem, 5vw, 1.5em);", 450)]
    [InlineData("font-size: calc(1em + 4px);", "", 140)]
    [InlineData("font-size: calc(1em + 4px);", "font-size: inherit;", 140)]
    [InlineData("font-size: calc(1em + 4px);", "font-size: unset;", 140)]
    [InlineData("font-size: calc(1em + 4px);", "font-size: var(--none, inherit);", 140)]
    [InlineData("font-size: calc(1em + 4px);", "font-size: 2em;", 280)]
    [InlineData("font-size: calc(1em + 4px);", "font-size: 50%;", 70)]
    [InlineData("font-size: calc(1em + 4px);", "font-size: 2rem;", 200)]
    public void The_Container_Can_Have_Any_Font_Size(string parent, string container, int width) =>
        AssertBound(width, "10em", "10px", parent, container);

    /// <summary>One that the engine cannot calculate, as Chromium does, is taken for the inherited one.</summary>
    [Fact]
    public void A_Font_Size_That_The_Engine_Cannot_Read_Is_Taken_For_The_Inherited_One() =>
        AssertBound(300, "10em", "10px", "font-size: 30px;", "font-size: 5cqw;");

    /// <summary>The element that the rule is for, and any other that is no container, do not matter.</summary>
    [Fact]
    public void The_Font_Size_Of_The_Element_That_Asks_Does_Not_Count()
    {
        const string sheet = "#target { font-size: 50px } @container (min-width: 10em) { #target { color: rgb(1, 2, 3) } }";
        string[] elements = ["font-size: 12px;", $"{Container} font-size: 20px; width: 200px;", "font-size: 40px;"];
        Assert.True(IsColored(Page(sheet, "10px", elements)));

        elements[1] = $"{Container} font-size: 20px; width: 199px;";
        Assert.False(IsColored(Page(sheet, "10px", elements)));
    }

    /// <summary>The size of the text in a container can be up to a query itself, which asks the one around it.</summary>
    [Theory]
    [InlineData("500px", 300)]
    [InlineData("499px", 200)]
    public void The_Font_Size_Can_Come_From_A_Query(string outerWidth, int width)
    {
        foreach (var (actual, applies) in new[] { (width - 1, false), (width, true) })
        {
            var page = Page(
                "div { font-size: 20px } @container outer (min-width: 50rem) { div { font-size: 30px } } " +
                "@container inner (min-width: 10em) { #target { color: rgb(1, 2, 3) } }",
                "10px",
                $"container: outer / inline-size; width: {outerWidth};",
                $"container: inner / inline-size; width: {actual}px;");
            Assert.Equal(applies, IsColored(page));
        }
    }

    // ---- The size that a container declares -----------------------------------

    [Theory]
    [InlineData("width: 13rem;", 130)]
    [InlineData("width: 10em;", 200)]
    [InlineData("width: 10EM;", 200)]
    [InlineData("inline-size: 13rem;", 130)]
    [InlineData("inline-size: 10em;", 200)]
    [InlineData("width: calc(10rem + 1em);", 120)]
    [InlineData("width: max(10rem, 4em);", 100)]
    [InlineData("width: clamp(1em, 50vw, 30rem);", 300)]
    [InlineData("--width: 10em; width: var(--width);", 200)]
    [InlineData("writing-mode: vertical-rl; block-size: 10em; container-type: size;", 200)]
    public void A_Declared_Size_Goes_By_The_Font_Sizes_As_Well(string size, int width)
    {
        AssertWidth(width, "10px", $"font-size: 20px; {size}");
        AssertWidth(width, "62.5%", $"font-size: 20px; {size}");
    }

    [Fact]
    public void So_Does_A_Height()
    {
        const string container = "container-type: size; font-size: 20px; width: 1px; height: calc(10rem + 1em);";
        Assert.True(Applies("(height = 120px)", "10px", container));
        Assert.True(Applies("(min-height: 6em) and (max-height: 12rem)", "10px", container));
    }

    /// <summary>
    /// A size is inherited as what it comes to on the element that declares it, whose font size counts. A custom property
    /// is inherited as it is written.
    /// </summary>
    [Theory]
    [InlineData(300, "font-size: 30px; width: 10em;", "font-size: 20px; width: inherit;")]
    [InlineData(300, "font-size: 30px; width: 10em;", "font-size: 12px; width: inherit;", "font-size: 20px; width: inherit;")]
    [InlineData(300, "font-size: 30px; inline-size: 10em;", "font-size: 20px; inline-size: inherit;")]
    [InlineData(100, "font-size: 30px; width: 10rem;", "font-size: 20px; width: inherit;")]
    [InlineData(200, "font-size: 30px; --width: 10em;", "font-size: 20px; width: var(--width);")]
    public void An_Inherited_Size_Is_Of_The_Font_Size_Of_The_Element_That_Declares_It(int width, params string[] elements) =>
        AssertWidth(width, "10px", elements);

    // ---- Which container is asked ---------------------------------------------

    /// <summary>The outer container has a font size of 30px, and the inner one of 20px.</summary>
    [Theory]
    [InlineData("(min-width: 10em)", 1, 200, true)]
    [InlineData("(min-width: 10em)", 999, 199, false)]
    [InlineData("outer (min-width: 10em)", 300, 1, true)]
    [InlineData("outer (min-width: 10em)", 299, 999, false)]
    [InlineData("outer (min-width: 10rem)", 100, 1, true)]
    [InlineData("outer (min-width: 10rem)", 99, 999, false)]
    // Each condition of a list has its own.
    [InlineData("outer (min-width: 10em), (min-width: 10em)", 299, 200, true)]
    [InlineData("outer (min-width: 10em), (min-width: 10em)", 299, 199, false)]
    // The inner one has no height, so the outer one is asked for the width too.
    [InlineData("(min-width: 10em) and (min-height: 10em)", 300, 1, true)]
    [InlineData("(min-width: 10em) and (min-height: 10em)", 299, 999, false)]
    public void An_Em_Is_That_Of_The_Container_That_Is_Asked(string query, int outer, int inner, bool applies) =>
        Assert.Equal(applies, Applies(query, "10px",
            $"container: outer / size; font-size: 30px; width: {outer}px; height: 300px;",
            $"{Container} font-size: 20px; width: {inner}px;"));

    [Theory]
    [InlineData("10em", 200)]
    [InlineData("10rem", 100)]
    public void A_Pseudo_Element_Asks_Its_Own_Element(string bound, int width)
    {
        foreach (var (actual, applies) in new[] { (width - 1, false), (width, true) })
        {
            var (engine, target) = Page($"@container (min-width: {bound}) {{ #target::before {{ color: rgb(1, 2, 3) }} }}", "10px");
            target.SetAttribute("style", $"{Container} font-size: 20px; width: {actual}px;");

            Assert.Equal(applies, engine.GetCascadedDeclaredValues(target, "::before").ContainsKey("color"));
        }
    }

    [Fact]
    public void The_Root_Can_Be_The_Container()
    {
        const string sheet = "html { container-type: inline-size; width: 20rem }";
        Assert.True(IsColored(Page(sheet + "@container (width = 200px) { #target { color: rgb(1, 2, 3) } }", "10px")));
        Assert.True(IsColored(Page(sheet + "@container (min-width: 20em) { #target { color: rgb(1, 2, 3) } }", "10px")));
    }

    /// <summary>What is in a shadow tree has the root of the page, and inherits the font size of the host.</summary>
    [Theory]
    [InlineData("(width = 200px)", "20rem", true)]
    [InlineData("(width = 201px)", "20rem", false)]
    [InlineData("(min-width: 10rem)", "100px", true)]
    [InlineData("(min-width: 10rem)", "99px", false)]
    [InlineData("(min-width: 10em)", "300px", true)]
    [InlineData("(min-width: 10em)", "299px", false)]
    public void A_Container_In_A_Shadow_Tree_Goes_By_The_Font_Sizes_Of_The_Page(string query, string width, bool applies)
    {
        var (engine, host) = Page("", "10px", "font-size: 30px;");
        var document = host.OwnerDocument!;
        var tree = host.AttachShadow(DomShadowRootMode.Open);
        var container = document.CreateElement("div");
        container.SetAttribute("style", $"{Container} width: {width};");
        tree.AppendChild(container);
        var target = document.CreateElement("b");
        container.AppendChild(target);
        engine.AddStyleSheet(new CssParser().ParseStyleSheet($"@container {query} {{ b {{ color: rgb(1, 2, 3) }} }}"), tree);

        Assert.Equal(applies, IsColored((engine, target)));
    }

    // ---- What stays as it was -------------------------------------------------

    /// <summary>
    /// Those that go by a font are of the default one, whatever the page has. In Chromium they are of that of the
    /// container, or for <c>rlh</c> of the root.
    /// </summary>
    [Theory]
    [InlineData("10ch", 80)]
    [InlineData("10ex", 80)]
    [InlineData("10ic", 160)]
    [InlineData("10lh", 192)]
    [InlineData("10rlh", 192)]
    [InlineData("100px", 100)]
    [InlineData("75pt", 100)]
    [InlineData("10vw", 100)]
    [InlineData("calc(1ch + 2px)", 10)]
    public void No_Other_Unit_Goes_By_The_Font_Sizes(string length, int width)
    {
        foreach (var root in new[] { "10px", "16px" })
        {
            AssertBound(width, length, root, "font-size: 20px;");
            AssertWidth(width, root, $"font-size: 20px; width: {length};");
        }
    }

    /// <summary>A bound that the engine cannot read is unknown, so that its negation does not apply either.</summary>
    [Theory]
    [InlineData("calc(10rem + 1%)")]
    [InlineData("calc(1em + 1cqw)")] // Chromium reads a container unit
    [InlineData("calc(1em * 1em)")]
    [InlineData("calc(1em + 1)")]
    [InlineData("10rems")]
    [InlineData("rem")]
    public void A_Bound_That_Is_No_Length_Is_Still_Unknown(string bound)
    {
        const string container = $"{Container} font-size: 20px; width: 200px;";
        Assert.False(Applies($"(min-width: {bound})", "10px", container));
        Assert.False(Applies($"not (min-width: {bound})", "10px", container));
    }

    [Fact]
    public void A_Viewport_Unit_Next_To_A_Rem_Is_Unknown_Without_A_Viewport()
    {
        foreach (var query in new[] { "(min-width: calc(1vw + 1rem))", "not (min-width: calc(1vw + 1rem))" })
        {
            var page = Page($"@container {query} {{ #target {{ color: rgb(1, 2, 3) }} }}", "10px", $"{Container} width: 200px;");
            page.Engine.UpdateEnvironment(CssEnvironment.Headless);
            Assert.False(IsColored(page));
        }
    }

    /// <summary>Layout sets these for the thread, and they are for its lengths alone.</summary>
    [Fact]
    public void The_Viewport_And_The_Zoom_Of_The_Thread_Do_Not_Count()
    {
        CssLengthParser.SetViewportSize(500, 400);
        CssLengthParser.SetElementZoom(2, 2);
        try
        {
            AssertBound(120, "calc(10vw + 2rem)", "10px", "font-size: 20px;");
            AssertWidth(300, "10px", "font-size: 20px; width: calc(10vw + 10em);");
        }
        finally
        {
            CssLengthParser.SetElementZoom(1, 1);
        }
    }

    /// <summary>In a media query both units are the initial font size, whatever that of the root is.</summary>
    [Theory]
    [InlineData("(min-width: 62.5rem)", true)]
    [InlineData("(min-width: 62.5em)", true)]
    [InlineData("(min-width: calc(62.5rem + 1px))", false)]
    [InlineData("(min-width: calc(62.5em + 1px))", false)]
    public void A_Media_Query_Does_Not_Go_By_The_Font_Size_Of_The_Root(string query, bool applies) =>
        Assert.Equal(applies, IsColored(Page($"@media {query} {{ #target {{ color: rgb(1, 2, 3) }} }}", "10px")));

    /// <summary>
    /// 8.2 times 100 is 819.9999999999999 in floating point, and 1.1 times 100 is 110.00000000000001. By 16 it was exact.
    /// </summary>
    [Theory]
    [InlineData("(max-width: 8.2rem)", "820px")]
    [InlineData("(max-width: 110px)", "1.1rem")]
    [InlineData("(min-width: 1.1rem)", "110px")]
    [InlineData("(min-width: 435px)", "4.35rem")]
    public void Equal_Lengths_Are_Equal_Whatever_The_Font_Size_Is(string query, string width) =>
        Assert.True(Applies(query, "100px", $"{Container} width: {width};"));

    // ---- Changes, and what a query costs --------------------------------------

    /// <summary>
    /// A container is remembered with its size. A host whose inline styles are not in the document clears the results of
    /// what a change of them reaches.
    /// </summary>
    [Theory]
    [InlineData(0, "(min-width: 10rem)", "width: 100px;", false)]
    [InlineData(0, "(min-width: 10rem)", "width: 100px;", true)]
    [InlineData(0, "(max-width: 100px)", "width: 10rem;", false)]
    [InlineData(0, "(max-width: 100px)", "width: 10rem;", true)]
    [InlineData(1, "(min-width: 10em)", "width: 100px;", false)]
    [InlineData(1, "(min-width: 10em)", "width: 100px;", true)]
    [InlineData(1, "(max-width: 100px)", "width: 10em;", false)]
    [InlineData(1, "(max-width: 100px)", "width: 10em;", true)]
    public void A_Change_Of_A_Font_Size_Further_Up_Is_Followed(int changed, string query, string container, bool byHost)
    {
        var (engine, target) = Page($"@container {query} {{ #target {{ color: rgb(1, 2, 3) }} }}", "16px", "", Container + container);
        List<DomElement> elements = [];
        for (var element = target; element is not null; element = element.ParentElement)
            elements.Insert(0, element);

        var inline = "";
        if (byHost)
            engine.SetInlineStyleSource(element => element == elements[changed] ? inline : element.GetAttribute("style"));
        foreach (var (size, applies) in new[] { ("10px", true), ("11px", false), ("62.5%", true), ("calc(6px + .5vw)", false), ("10px", true) })
        {
            inline = $"font-size: {size};";
            if (byHost)
                engine.InvalidateComputedStyleCaches(elements[changed..].ToHashSet());
            else
                elements[changed].SetAttribute("style", inline);

            Assert.Equal(applies, IsColored((engine, target)));
        }
    }

    /// <summary>
    /// How many elements around the one that asks have to be looked at. For a <c>rem</c> that is the root besides those up
    /// to the container, and not all in between: a page that has its breakpoints in it asks for every element in a container.
    /// </summary>
    [Theory]
    [InlineData("(min-width: 100px)", 1)]
    [InlineData("(min-width: 10rem)", 2)]
    [InlineData("(min-width: calc(10rem + 1px)) and (max-width: 100rem)", 2)]
    [InlineData("(min-width: 10em)", 5)]
    public void Only_The_Font_Sizes_That_Count_Are_Looked_For(string query, int expected)
    {
        var state = new HoverQuestions();
        var (engine, target) = Page(
            $":hover {{ color: red }} @container {query} {{ #target {{ color: rgb(1, 2, 3) }} }}", "10px", state,
            "", "", "", Container + "width: 200px;");
        engine.GetCascadedDeclaredValues(target);

        Assert.Equal(expected, state.Elements.Count(element => !ReferenceEquals(element, target)));
    }

    /// <summary>The elements that a :hover rule was tested against, once for each time it was.</summary>
    private sealed class HoverQuestions : ICssSelectorStateProvider
    {
        public List<DomElement> Elements { get; } = [];

        public CssUserActionState GetUserActionState(DomElement element)
        {
            Elements.Add(element);
            return CssUserActionState.None;
        }
    }

    // ---- The pages ------------------------------------------------------------

    /// <summary>Asserts that <c>(min-width: <paramref name="bound"/>)</c> applies from <paramref name="width"/> pixels on.</summary>
    private static void AssertBound(int width, string bound, string root, params string[] elements)
    {
        if (width > 0)
            Assert.False(AppliesAt(width - 1));
        Assert.True(AppliesAt(width));

        bool AppliesAt(int actual) =>
            Applies($"(min-width: {bound})", root, [.. elements[..^1], $"{elements[^1]} {Container} width: {actual}px;"]);
    }

    /// <summary>Asserts that a query finds the innermost element to be <paramref name="width"/> pixels wide.</summary>
    private static void AssertWidth(int width, string root, params string[] elements)
    {
        elements = [.. elements[..^1], $"{Container} {elements[^1]}"];
        Assert.True(Applies($"(min-width: {width}px)", root, elements));
        Assert.False(Applies($"(min-width: {width + 1}px)", root, elements));
    }

    private static bool Applies(string query, string root, params string[] elements) =>
        IsColored(Page($"@container {query} {{ #target {{ color: rgb(1, 2, 3) }} }}", root, elements));

    private static bool IsColored((CssStyleEngine Engine, DomElement Target) page) =>
        page.Engine.GetComputedStyle(page.Target).GetPropertyValue("color") == "rgb(1, 2, 3)";

    private static (CssStyleEngine Engine, DomElement Target) Page(string sheet, string root, params string[] elements) =>
        Page(sheet, root, state: null, elements);

    private static (CssStyleEngine Engine, DomElement Target) Page(
        string sheet, string root, ICssSelectorStateProvider? state, params string[] elements)
    {
        var document = new DomDocument();
        var parent = document.CreateElement("html");
        document.AppendChild(parent);
        foreach (var style in elements)
        {
            var element = document.CreateElement("div");
            element.SetAttribute("style", style);
            parent.AppendChild(element);
            parent = element;
        }

        var target = document.CreateElement("p");
        target.Id = "target";
        parent.AppendChild(target);

        var engine = new CssStyleEngine(state);
        engine.AddStyleSheet(new CssParser().ParseStyleSheet($"html {{ font-size: {root} }} {sheet}"));
        engine.UpdateEnvironment(new CssEnvironment(1000, 800));
        return (engine, target);
    }
}
