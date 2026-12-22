using Broiler.Dom;

namespace Broiler.CSS.Dom.Tests;

/// <summary>
/// <c>all</c> sets every property to a CSS-wide keyword, except for the custom ones, <c>direction</c> and
/// <c>unicode-bidi</c> (CSS Cascade 5 §3.2).
/// <para>
/// REGRESSION GUARD: it was kept as a property of that name, which nobody reads. <c>all: unset</c>, with which
/// pages take the look of a button away, did nothing.
/// </para>
/// </summary>
/// <remarks>
/// Every expectation is Chromium 159's, except for <see cref="A_Var_Without_A_Keyword_Unsets_Everything"/>.
/// </remarks>
public sealed class CssCascadeAllTests
{
    // The numbers tell where a value comes from: 1 is the user agent's, 2 the user's, 9 the parent's, and the others
    // are the author's. 0 is the initial one.
    private const string UserAgent = "#p, #i { display: block } #i { order: 1; margin: 1px }";
    private const string Parent = "#p { order: 9; color: rgb(9, 9, 9); margin-left: 9px } ";
    private const string Own = "order: 3; color: rgb(3, 3, 3); margin: 3px; display: flex; ";

    [Theory]
    [InlineData("initial", "0 rgb(0, 0, 0) 0px inline")]
    [InlineData("inherit", "9 rgb(9, 9, 9) 9px block")]
    [InlineData("unset", "0 rgb(9, 9, 9) 0px inline")]
    [InlineData("revert", "1 rgb(9, 9, 9) 1px block")]
    [InlineData("revert-layer", "1 rgb(9, 9, 9) 1px block")]
    [InlineData("var(--none, initial)", "0 rgb(0, 0, 0) 0px inline")]
    [InlineData("env(none, inherit)", "9 rgb(9, 9, 9) 9px block")]
    [InlineData("var(--none, var(--none, revert))", "1 rgb(9, 9, 9) 1px block")]
    [InlineData("var(--none, revert-layer)", "1 rgb(9, 9, 9) 1px block")]
    // Without a valid value it is unset.
    [InlineData("var(--none)", "0 rgb(9, 9, 9) 0px inline")]
    [InlineData("var(--none, initial initial)", "0 rgb(9, 9, 9) 0px inline")]
    public void It_Sets_What_Is_Declared_Before(string value, string expected)
    {
        Assert.Equal(expected, Values($"{Parent} #i {{ {Own} all: {value} }}"));
        Assert.Equal(expected, Values($"{Parent} #i {{ {Own} }} #i {{ ALL: {value} }}"));
        Assert.Equal(expected, Values($"{Parent} #i {{ {Own} all: {value} !important; {Own} }}"));
        Assert.Equal(expected, Values($"{Parent} @layer a {{ #i {{ {Own} all: {value} !important }} }} #i {{ {Own} }}"));

        // What is declared behind it counts, a shorthand and one with a var() too.
        const string behind = "3 rgb(3, 3, 3) 3px flex";
        Assert.Equal(behind, Values($"{Parent} #i {{ all: {value}; {Own} }}"));
        Assert.Equal(behind, Values($"{Parent} #i {{ {Own} all: {value}; {Own.Replace(": 3px", ": var(--none, 3px)")} }}"));
    }

    [Theory]
    [InlineData("all: initial", "0 rgb(0, 0, 0) 0px inline")]
    [InlineData("all: inherit", "9 rgb(9, 9, 9) 9px block")]
    [InlineData("all: var(--none, unset)", "0 rgb(9, 9, 9) 0px inline")]
    [InlineData("all: revert", "1 rgb(9, 9, 9) 1px block")]
    // The style attribute is a layer of its own, above the style sheets.
    [InlineData("all: revert-layer", "3 rgb(3, 3, 3) 3px flex")]
    [InlineData("all: unset; order: 5", "5 rgb(9, 9, 9) 0px inline")]
    [InlineData("order: 5; all: unset", "0 rgb(9, 9, 9) 0px inline")]
    public void It_Counts_In_An_Inline_Style(string inline, string expected) =>
        Assert.Equal(expected, Values($"{Parent} #i {{ {Own} }}", inline));

    [Theory]
    // It takes the keywords, and no other value.
    [InlineData("none")]
    [InlineData("3")]
    [InlineData("\"initial\"")]
    [InlineData("initial initial")]
    [InlineData("initial, unset")]
    [InlineData("")]
    public void It_Takes_Only_The_Keywords(string value)
    {
        Assert.Equal("3 rgb(3, 3, 3) 3px flex", Values($"{Parent} #i {{ {Own} all: {value} }}"));
        Assert.Equal("0 rgb(9, 9, 9) 0px inline", Values($"{Parent} #i {{ {Own} all: unset; all: {value} }}"));
    }

    /// <summary>
    /// A <c>var()</c> that comes to something else makes it invalid, as in every shorthand. Chromium gives each
    /// property what it can do with the value, and has an order of 5 and margins of 6px here.
    /// </summary>
    [Fact]
    public void A_Var_Without_A_Keyword_Unsets_Everything()
    {
        Assert.Equal("0 rgb(9, 9, 9) 0px inline", Values($"{Parent} #i {{ {Own} all: var(--none, 5) }}"));
        Assert.Equal("0 rgb(9, 9, 9) 0px inline", Values($"{Parent} #i {{ {Own} margin-inline-start: 4px; all: var(--none, 6px) }}"));
    }

    [Fact]
    public void Other_Names_With_All_In_Them_Are_None()
    {
        Assert.Equal("3 rgb(3, 3, 3) 3px flex", Values($"{Parent} #i {{ {Own} --all: initial; -webkit-all: initial; -moz-all: initial }}"));
        Assert.Equal("3", Compute("--all", "", "", "#i { --all: 3; all: initial }"));
    }

    /// <summary>It competes for every property with each of the criteria of the cascade.</summary>
    [Theory]
    [InlineData("#i { all: unset } #i#i { order: 3 }", "3")]
    [InlineData("#i#i { all: unset } #i { order: 3 }", "0")]
    [InlineData("#i { order: 3 !important; all: unset }", "3")]
    [InlineData("#i { order: 3 !important; all: unset !important }", "0")]
    [InlineData("#i { all: unset !important; order: 3 !important }", "3")]
    [InlineData("@layer a { #i { all: unset } } #i { order: 3 }", "3")]
    [InlineData("#i { all: unset } @layer a { #i { order: 3 } }", "0")]
    [InlineData("@layer a { #i { all: unset !important } } #i { order: 3 !important }", "0")]
    [InlineData("#i { all: unset }", "3", "order: 3")]
    [InlineData("#i { all: unset !important }", "0", "order: 3")]
    [InlineData("#i { order: 3 !important }", "3", "all: unset")]
    // The user's, and those of a component: its host, and an element in its slot.
    [InlineData("", "0", "", "#i { order: 2; all: unset }")]
    [InlineData("#i { order: 3 }", "3", "", "#i { all: unset }")]
    [InlineData("#i { order: 3 }", "0", "", "#i { all: unset !important }")]
    [InlineData("#i { all: revert }", "2", "", "#i { order: 2 }")]
    [InlineData("#i { all: unset }", "0", "", "", ":host { order: 4 }")]
    [InlineData("#i { order: 3 }", "3", "", "", ":host { all: unset }")]
    [InlineData("#i { order: 3 }", "0", "", "", ":host { all: unset !important }")]
    [InlineData("#i { all: unset }", "0", "", "", "::slotted(#i) { order: 4 }")]
    [InlineData("", "0", "", "", "::slotted(#i) { order: 4; all: unset }")]
    public void It_Competes_For_Each_Property(
        string author, string expected, string inline = "", string user = "", string component = "") =>
        Assert.Equal(expected, Compute("order", UserAgent, user, author, inline, component));

    /// <summary>
    /// It goes back for each property on its own, to whatever declares that one, and that can be <c>all</c> again.
    /// </summary>
    [Theory]
    [InlineData("@layer a { #i { order: 3 } } #i { order: 4; margin-left: 4px; all: revert-layer }", "3 1px")]
    [InlineData("@layer a { #i { order: 3; margin-left: 3px } } @layer b { #i { order: 4; all: revert-layer } } #i { all: revert-layer }", "3 3px")]
    [InlineData("@layer a { #i { margin-left: 3px } } @layer b { #i { all: revert-layer; order: 4 } } #i { all: revert-layer }", "4 3px")]
    [InlineData("@layer a { #i { order: 3; margin-left: 3px } } #i { all: revert }", "1 1px")]
    [InlineData("@layer a { #i { all: unset } } #i { order: 4; all: revert-layer }", "0 0px")]
    [InlineData("@layer a { #i { all: unset; order: 3 } } #i { order: 4; margin-left: 4px; all: revert-layer }", "3 0px")]
    [InlineData("@layer a { #i { all: inherit } } #i { order: 4; margin-left: revert-layer }", "4 9px")]
    [InlineData("@layer a { #i { all: var(--none, inherit) } } #i { order: var(--none, revert-layer); margin-left: 4px }", "9 4px")]
    [InlineData("@layer a { #i { order: 3; all: revert-layer !important } } #i { order: 4; margin-left: 4px }", "1 1px")]
    [InlineData("@layer a { #i { margin-left: 3px } } #i { order: 4 }", "1 3px", "margin-left: 5px; all: revert-layer; order: revert")]
    public void It_Goes_Back_Property_By_Property(string author, string expected, string inline = "") =>
        Assert.Equal(expected, $"{Compute("order", UserAgent, "", Parent + author, inline)} {Compute("margin-left", UserAgent, "", Parent + author, inline)}");

    [Theory]
    [InlineData("--x", "3")]
    [InlineData("direction", "rtl")]
    [InlineData("unicode-bidi", "isolate")]
    // Chromium keeps an element with a `contenteditable` attribute editable.
    [InlineData("-webkit-user-modify", "read-write")]
    public void It_Leaves_Some_Properties_Alone(string property, string value)
    {
        Assert.Equal(value, Compute(property, "", "", $"#i {{ {property}: {value}; all: initial }}"));
        Assert.Equal(value, Compute(property, $"#i {{ {property}: {value} }}", "", "#i { all: initial !important }"));
    }

    /// <summary>A property that nothing else declares is set as well, and is not inherited then, or is.</summary>
    [Theory]
    [InlineData("", "0 rgb(9, 9, 9) 0px 9px")]
    [InlineData("all: initial", "0 rgb(0, 0, 0) 0px 0px")]
    [InlineData("all: inherit", "9 rgb(9, 9, 9) 9px 9px")]
    [InlineData("all: unset", "0 rgb(9, 9, 9) 0px 9px")]
    [InlineData("all: revert", "0 rgb(9, 9, 9) 0px 9px")]
    [InlineData("all: var(--none, initial)", "0 rgb(0, 0, 0) 0px 0px")]
    [InlineData("all: var(--none, inherit)", "9 rgb(9, 9, 9) 9px 9px")]
    [InlineData("all: initial; color: inherit", "0 rgb(9, 9, 9) 0px 0px")]
    [InlineData("all: inherit; order: initial", "0 rgb(9, 9, 9) 9px 9px")]
    public void It_Sets_What_Nothing_Declares(string declarations, string expected)
    {
        var author = $"{Parent} #p {{ text-indent: 9px }} #i {{ {declarations} }}";
        Assert.Equal(expected, string.Join(' ', new[] { "order", "color", "margin-left", "text-indent" }
            .Select(property => Compute(property, "", "", author))));
    }

    /// <summary>A flow-relative name stands for one of the sides, and the writing mode that says for which is set too.</summary>
    [Theory]
    [InlineData("#i { margin-inline-start: 3px; all: unset }", "0px 0px")]
    [InlineData("#i { margin-left: 4px; all: unset; margin-inline-start: 3px }", "3px 0px")]
    [InlineData("#i { margin-inline: 4px; all: var(--none, unset); margin-left: 3px }", "3px 0px")]
    // In vertical text the start of a line is at the top.
    [InlineData("#p { writing-mode: vertical-rl } #i { all: unset; margin-inline-start: 3px }", "0px 3px")]
    [InlineData("#p { writing-mode: vertical-rl } #i { all: initial; margin-inline-start: 3px }", "3px 0px")]
    [InlineData("#p { writing-mode: vertical-rl } #i { all: var(--none, initial); margin-inline-start: 3px }", "3px 0px")]
    [InlineData("#i { writing-mode: vertical-rl; margin-inline-start: 3px !important; all: unset }", "3px 0px")]
    [InlineData("#p { writing-mode: vertical-rl; all: unset } #i { margin-inline-start: 3px }", "3px 0px")]
    [InlineData("#i { all: unset !important; margin-inline-start: 3px !important }", "3px 0px", "writing-mode: vertical-rl")]
    [InlineData("#i { writing-mode: vertical-rl; margin-inline-start: 3px !important }", "3px 0px", "all: initial")]
    // The direction stays, and so a line ends on the left here.
    [InlineData("#p { direction: rtl } #i { all: initial; margin-inline-end: 3px }", "3px 0px")]
    [InlineData("#i { direction: rtl; all: unset; margin-inline-end: 3px }", "3px 0px")]
    public void It_Sets_Flow_Relative_Properties(string author, string expected, string inline = "") =>
        Assert.Equal(expected, $"{Compute("margin-left", "", "", author, inline)} {Compute("margin-top", "", "", author, inline)}");

    /// <summary>
    /// A border that has only a style after it is of medium width, as in <c>border: solid</c>. In Chromium that
    /// computes to 3px.
    /// </summary>
    [Theory]
    [InlineData("all: unset; border-style: solid", "medium")]
    [InlineData("all: initial; border-top-style: dotted", "medium")]
    [InlineData("border-width: unset; border-style: solid", "medium")]
    [InlineData("all: unset; border: 1px solid", "1px")]
    [InlineData("all: revert-layer; border-style: solid", "2px")]
    [InlineData("all: unset", "0px")]
    [InlineData("all: unset; border-style: hidden", "0px")]
    [InlineData("all: unset; border-bottom-style: solid", "0px")]
    public void A_Border_With_A_Style_Has_A_Width_Again(string declarations, string expected) =>
        Assert.Equal(expected, Compute("border-top-width", "#i { border: 2px outset gray }", "", $"#i {{ {declarations} }}"));

    /// <summary>An element is a container by a property, and a query looks for one before there is a style.</summary>
    [Theory]
    [InlineData("#p { container-type: inline-size; width: 100px } @container (width > 1px) { #i { order: 3 } }", "3")]
    [InlineData("#p { container-type: inline-size; width: 100px; all: unset } @container (width > 1px) { #i { order: 3 } }", "0")]
    [InlineData("#p { all: unset; display: block; container-type: inline-size; width: 100px } @container (width > 1px) { #i { order: 3 } }", "3")]
    [InlineData("#p { container: a / inline-size; width: 100px } #p { all: var(--none, unset) } @container a (width > 1px) { #i { order: 3 } }", "0")]
    public void It_Makes_No_Container(string author, string expected) =>
        Assert.Equal(expected, Compute("order", "", "", author));

    [Theory]
    [InlineData("(all: unset)", true)]
    [InlineData("(ALL: Revert-Layer)", true)]
    [InlineData("(all: var(--x))", true)]
    [InlineData("(all: none)", false)]
    [InlineData("(all: 0)", false)]
    public void Supports_Knows_It(string condition, bool expected) =>
        Assert.Equal(expected ? "3" : "0", Compute("order", "", "", $"@supports {condition} {{ #i {{ order: 3 }} }}"));

    /// <summary>
    /// The renderer inherits these by itself, and most of them the engine does not. It has to be told of their initial
    /// values, and not of what the engine takes for the parent's.
    /// </summary>
    [Theory]
    [InlineData("border-collapse", "collapse", "separate", "separate")]
    [InlineData("border-spacing", "9px", "3px", "0px")]
    [InlineData("caption-side", "bottom", "top", "top")]
    [InlineData("empty-cells", "hide", "show", "show")]
    [InlineData("hyphens", "none", "auto", "manual")]
    [InlineData("line-break", "strict", "loose", "auto")]
    [InlineData("list-style-image", "url(\"http://x.test/9\")", "url(\"http://x.test/3\")", "none")]
    [InlineData("list-style-position", "inside", "outside", "outside")]
    [InlineData("list-style-type", "square", "circle", "disc")]
    [InlineData("orphans", "9", "3", "2")]
    [InlineData("overflow-wrap", "anywhere", "break-word", "normal")]
    [InlineData("pointer-events", "none", "all", "auto")]
    [InlineData("quotes", "\"9\" \"9\"", "\"3\" \"3\"", "auto")]
    [InlineData("tab-size", "9", "3", "8")]
    [InlineData("text-orientation", "upright", "sideways", "mixed")]
    [InlineData("widows", "9", "3", "2")]
    [InlineData("word-break", "break-all", "keep-all", "normal")]
    public void The_Renderer_Learns_Of_What_It_Inherits(string property, string parents, string own, string initial)
    {
        var parent = $"#p {{ {property}: {parents} }} ";
        foreach (var declared in new[] { "", $"{property}: {own}; " })
        {
            Assert.Equal(initial, Render(property, $"{parent} #i {{ {declared} all: initial }}"));
            Assert.Equal(parents, Render(property, $"{parent} #i {{ {declared} all: unset }}"));
            Assert.Equal(parents, Render(property, $"{parent} #i {{ {declared} all: inherit }}"));
            Assert.Equal(parents, Render(property, $"{parent} #i {{ {declared} all: revert }}"));
        }

        Assert.Equal(own, Render(property, $"{parent} #i {{ all: initial; {property}: {own} }}"));
    }

    /// <summary>
    /// Where the engine does not inherit such a property, as with <c>word-break</c>, it takes the parent to have none if
    /// it is the root that declares one.
    /// </summary>
    [Theory]
    [InlineData("all: inherit")]
    [InlineData("all: unset")]
    [InlineData("list-style-type: circle; all: inherit")]
    [InlineData("list-style-type: circle; all: unset")]
    [InlineData("word-break: break-all; all: inherit")]
    [InlineData("word-break: break-all; all: unset")]
    [InlineData("list-style-type: inherit; word-break: inherit")]
    [InlineData("list-style-type: unset; word-break: unset")]
    public void The_Renderer_Inherits_From_Further_Up(string declarations)
    {
        var author = $"html {{ list-style-type: square; word-break: keep-all }} #i {{ {declarations} }}";
        Assert.Equal("square", Render("list-style-type", author));
        Assert.Equal("keep-all", Render("word-break", author));
    }

    /// <summary>What a shorthand says that the renderer takes apart itself is not undone by what it is told.</summary>
    [Theory]
    [InlineData("all: initial; list-style: square", "list-style-type", false)]
    [InlineData("all: initial; list-style: inherit", "list-style-type", false)]
    [InlineData("list-style: square; all: initial", "list-style-type", true)]
    [InlineData("all: initial; word-wrap: break-word", "overflow-wrap", false)]
    [InlineData("word-wrap: break-word; all: initial", "overflow-wrap", true)]
    public void A_Shorthand_That_The_Renderer_Takes_Apart_Counts(string declarations, string property, bool expected)
    {
        var (element, engines) = Build("", "", $"#p {{ {property}: inherit }} #i {{ {declarations} }}");

        Assert.All(engines, engine => Assert.Equal(expected, engine.GetCascadedStyle(element).ContainsKey(property)));
    }

    /// <summary>
    /// An element inherits what its parent has, by the names of the sides that it is on. What <c>all</c> does not set
    /// stays with the parent, and so does what that only has for want of a declaration: an <c>overflow-x</c> would undo
    /// the <c>overflow</c>.
    /// </summary>
    [Fact]
    public void It_Inherits_What_The_Parent_Declares()
    {
        var (element, engines) = Build("", "",
            "#p { width: 9px; margin-inline-start: 9px; overflow: hidden; unicode-bidi: bidi-override } #i { direction: rtl; all: inherit }");

        Assert.All(engines, engine =>
        {
            foreach (var style in new[] { engine.GetCascadedStyle(element), engine.GetSparseComputedStyle(element) })
            {
                Assert.Equal("9px", style["width"]);
                Assert.Equal("9px", style["margin-left"]);
                Assert.Equal("hidden", style["overflow"]);
                Assert.Equal("rtl", style["direction"]);
                Assert.False(style.ContainsKey("margin-inline-start"));
                Assert.False(style.ContainsKey("overflow-x"));
                Assert.False(style.ContainsKey("unicode-bidi"));
            }

            Assert.False(engine.GetCascadedStyle(element).ContainsKey("inline-size"));

            // HtmlBridge resolves the keyword itself.
            var sparse = engine.GetSparseComputedStyle(element, sparseInheritance: true);
            Assert.Equal("inherit", sparse["margin-left"]);
            Assert.False(sparse.ContainsKey("all"));
        });
    }

    /// <summary>
    /// The queries for a pseudo-element ask its element first. That is 5px wide, and a container if it inherits the type
    /// of its parent, which is 9px wide.
    /// </summary>
    [Theory]
    [InlineData("", "9")]
    [InlineData("all: unset; ", "9")]
    [InlineData("all: inherit; ", "5")]
    [InlineData("all: var(--none, inherit); ", "5")]
    [InlineData("container-type: inline-size; all: revert; ", "9")]
    public void It_Can_Inherit_A_Container(string declarations, string expected)
    {
        var (element, engines) = Build("", "",
            $"#p {{ container-type: inline-size; width: 9px }} #i {{ {declarations} display: block; width: 5px }} " +
            "@container (width = 9px) { #i::before { order: 9 } } @container (width = 5px) { #i::before { order: 5 } }");

        Assert.All(engines, engine =>
            Assert.Equal(expected, engine.GetComputedStyle(element, pseudoElement: "::before").GetPropertyValue("order")));
    }

    /// <summary>The first line takes only some properties. The others are those of its element.</summary>
    [Theory]
    [InlineData("::first-line", "initial", "rgb(0, 0, 0) normal 3px")]
    [InlineData("::first-line", "unset", "rgb(3, 3, 3) 3px 3px")]
    [InlineData("::first-letter", "var(--none, initial)", "rgb(0, 0, 0) normal 3px")]
    [InlineData("::before", "initial", "rgb(0, 0, 0) normal 0px")]
    [InlineData("::before", "inherit", "rgb(3, 3, 3) 3px 3px")]
    public void It_Sets_The_Properties_Of_A_Pseudo_Element(string pseudoElement, string value, string expected)
    {
        var (element, engines) = Build("", "",
            "#i { color: rgb(3, 3, 3); letter-spacing: 3px; text-indent: 3px } " +
            $"#i{pseudoElement} {{ color: rgb(4, 4, 4); letter-spacing: 4px; all: {value} }}");

        Assert.All(engines, engine =>
        {
            var style = engine.GetComputedStyle(element, pseudoElement: pseudoElement);
            Assert.Equal(expected, string.Join(' ', new[] { "color", "letter-spacing", "text-indent" }.Select(style.GetPropertyValue)));
        });
    }

    /// <summary>
    /// The inline style says where the start of a line is also for those who ask for what the style sheets declare.
    /// The parent is in vertical text by an inline style alone, so no rule tells that there is any.
    /// </summary>
    [Theory]
    [InlineData("#i { margin-inline-start: 3px }", "", "margin-top")]
    [InlineData("#i { all: initial; margin-inline-start: 3px }", "", "margin-left")]
    [InlineData("#i { all: unset; margin-inline-start: 3px }", "", "margin-top")]
    [InlineData("#i { margin-inline-start: 3px }", "all: initial", "margin-left")]
    [InlineData("#i { margin-inline-start: 3px }", "all: unset", "margin-top")]
    public void An_Inline_Style_Says_Which_Side_It_Is(string author, string inline, string side)
    {
        var (element, engines) = Build("", "", author, inline);
        ((DomElement)element.ParentNode!).SetAttribute("style", "writing-mode: vertical-rl");

        Assert.All(engines, engine =>
        {
            Assert.Equal("3px", engine.GetCascadedDeclaredValues(element)[side]);
            Assert.Equal("3px", engine.GetCascadedStyle(element)[side]);
        });
    }

    [Fact]
    public void The_Declared_Values_Have_What_It_Sets()
    {
        var (element, engines) = Build(UserAgent, "", "#i { order: 3; margin-top: 3px; all: unset; margin-top: 4px }");

        Assert.All(engines, engine =>
        {
            var declared = engine.GetCascadedDeclaredValues(element);
            Assert.Equal("unset", declared["order"]);
            Assert.Equal("unset", declared["margin-left"]);
            Assert.Equal("4px", declared["margin-top"]);
            Assert.False(declared.ContainsKey("color"));
            Assert.False(engine.GetComputedStyle(element).AsMap().ContainsKey("all"));
            Assert.False(engine.GetCascadedStyle(element).ContainsKey("all"));
        });
    }

    /// <summary>The order, the color, the left margin and the display of <c>#i</c>.</summary>
    private static string Values(string author, string inline = "") =>
        string.Join(' ', new[] { "order", "color", "margin-left", "display" }
            .Select(property => Compute(property, UserAgent, "", author, inline)));

    /// <summary>
    /// The value of <paramref name="property"/> on <c>#i</c>, a child of <c>#p</c>. It has to be the same for a script,
    /// for the layout code of HtmlBridge, which has the sparse style, and for the renderer.
    /// </summary>
    private static string Compute(
        string property, string userAgent, string user, string author, string inline = "", string component = "")
    {
        var (element, engines) = Build(userAgent, user, author, inline, component);
        return Assert.Single(engines.SelectMany(engine => new[]
        {
            engine.GetComputedStyle(element).GetPropertyValue(property),
            engine.GetSparseComputedStyle(element).GetValueOrDefault(property),
            Rendered(engine, element, property),
        }).Select(value => string.IsNullOrEmpty(value) ? InitialValueOf(property) : value).Distinct());
    }

    /// <summary>The value of <paramref name="property"/> that the renderer has for <c>#i</c>.</summary>
    private static string Render(string property, string author)
    {
        var (element, engines) = Build("", "", author);
        return Assert.Single(engines.Select(engine => Rendered(engine, element, property)).Distinct()) ?? InitialValueOf(property);
    }

    /// <summary>
    /// What the renderer makes of the cascaded style: it inherits what is not there, or has the initial value for it,
    /// which is null here.
    /// </summary>
    private static string? Rendered(CssStyleEngine engine, DomElement? element, string property)
    {
        var isInherited = property is not ("order" or "margin-left" or "margin-top" or "display" or "border-top-width" or "unicode-bidi");
        for (; element is not null; element = isInherited ? element.ParentNode as DomElement : null)
        {
            if (engine.GetCascadedStyle(element, includeInlineStyle: true).TryGetValue(property, out var value))
                return value;
        }

        return null;
    }

    private static string InitialValueOf(string property) =>
        CssComputedDefaults.InitialValues.GetValueOrDefault(property, "0");

    /// <summary>
    /// The element, and an engine that uses the rule index and one that does not. With a style sheet for a
    /// <paramref name="component"/>, the element is in the slot of one, or is the host of one if that has a <c>:host</c>.
    /// </summary>
    private static (DomElement Element, CssStyleEngine[] Engines) Build(
        string userAgent, string user, string author, string inline = "", string component = "")
    {
        var document = new DomDocument();
        var html = document.CreateElement("html");
        document.AppendChild(html);
        var parent = document.CreateElement("div");
        parent.Id = "p";
        html.AppendChild(parent);
        var element = document.CreateElement("div");
        element.Id = "i";
        element.SetAttribute("style", inline);
        parent.AppendChild(element);

        DomShadowRoot? tree = null;
        if (component.Length > 0)
        {
            tree = (component.Contains(":host") ? element : parent).AttachShadow(DomShadowRootMode.Open);
            tree.AppendChild(document.CreateElement("slot"));
        }

        return (element, [Engine(useRuleIndex: true), Engine(useRuleIndex: false)]);

        CssStyleEngine Engine(bool useRuleIndex)
        {
            var engine = new CssStyleEngine { UseRuleIndex = useRuleIndex };
            engine.AddStyleSheet(new CssParser().ParseStyleSheet(userAgent), CssOrigin.UserAgent);
            engine.AddStyleSheet(new CssParser().ParseStyleSheet(user), CssOrigin.User);
            engine.AddStyleSheet(new CssParser().ParseStyleSheet(author), CssOrigin.Author);
            if (tree is not null)
                engine.AddStyleSheet(new CssParser().ParseStyleSheet(component), tree);
            return engine;
        }
    }
}
