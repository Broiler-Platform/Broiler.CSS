using Broiler.Dom;

namespace Broiler.CSS.Dom.Tests;

/// <summary>
/// <c>revert</c> takes a property back to what the origin below declares: from the author's style sheets to the
/// user's, and from those to the user agent's (CSS Cascade 5 §7.3).
/// <para>
/// Every expectation is Chromium's. Each question goes to the rule index and to the full scan it replaced.
/// </para>
/// </summary>
public sealed class CssCascadeRevertTests
{
    // The numbers tell where an order comes from: 1 is the user agent's, 2 the user's, and the higher ones are
    // the author's. 0 is the initial one.
    private const string UserAgentOrder = "#i { order: 1 }";
    private const string UserOrder = "#i { order: 2 }";

    [Fact]
    public void Revert_Restores_The_Display_Of_The_User_Agent()
    {
        var (element, engines) = Build("div { display: block }", "", "#i { display: flex } #i { display: revert }");

        Assert.All(engines, engine =>
        {
            Assert.Equal("block", engine.GetComputedStyle(element).GetPropertyValue("display"));
            Assert.Equal("block", engine.GetSparseComputedStyle(element)["display"]);
            Assert.Equal("block", engine.GetCascadedStyle(element)["display"]);
            Assert.Equal("block", engine.GetCascadedDeclaredValues(element)["display"]);
        });
    }

    /// <summary>
    /// The author's goes back to the user's sheets, then to the user agent's, and is <c>unset</c> where neither
    /// declares anything. It skips whatever the author declares, in every layer, important or not.
    /// </summary>
    [Theory]
    [InlineData("#i { order: 3 } #i { order: revert }")]
    [InlineData("#i { order: 3 } #i { order: Revert }")]
    [InlineData("@layer a { #i { order: 3 } } #i { order: revert }")]
    [InlineData("@layer a { #i { order: 3 } } @layer b { #i { order: revert } }")]
    [InlineData("#i { order: 3 } #i { order: revert !important }")]
    [InlineData("#i#i { order: revert !important } #i { order: 3 !important }")]
    [InlineData("@layer a { #i { order: revert !important } } #i { order: 3 }")]
    [InlineData("@layer a { #i { order: revert !important } } #i { order: 3 !important }")]
    [InlineData("@layer a, b; @layer a { #i { order: revert !important } } @layer b { #i { order: 3 !important } }")]
    [InlineData("@layer a { #i { order: 3 } } @layer b { #i { order: revert !important } } #i { order: 4 }")]
    // The style attribute is the author's too, and is skipped with the sheets or skips them.
    [InlineData("#i { order: revert !important }", "order: 5")]
    [InlineData("#i { order: 3 }", "order: revert")]
    [InlineData("@layer a { #i { order: 3 } } #i { order: 4 }", "order: 5; order: revert !important")]
    [InlineData("#i { order: 3 } #i { order: 4 !important }", "order: revert !important")]
    [InlineData("@layer a { #i { order: 3 !important } } #i { order: 4 !important }", "order: 5; order: revert !important")]
    public void The_Authors_Goes_Back_To_The_User_And_Then_To_The_User_Agent(string author, string inline = "")
    {
        Assert.Equal("2", Compute("order", UserAgentOrder, UserOrder, author, inline));
        Assert.Equal("1", Compute("order", UserAgentOrder, "", author, inline));
        Assert.Equal("0", Compute("order", "", "", author, inline));
    }

    [Theory]
    [InlineData("", "@layer a { #i { order: revert } } #i { order: 3 }", "", "3")]
    [InlineData("", "#i#i { order: 3 } #i { order: revert }", "", "3")]
    [InlineData("", "#i { order: 3 !important }", "order: revert", "3")]
    [InlineData("#i { order: 2 !important }", "#i { order: revert !important }", "order: revert !important", "2")]
    [InlineData("#i { order: revert }", "#i { order: 3 }", "", "3")]
    public void It_Counts_Only_Where_It_Wins(string user, string author, string inline, string expected) =>
        Assert.Equal(expected, Compute("order", UserAgentOrder, user, author, inline));

    /// <summary>
    /// The user's goes back to the user agent's sheet. An important one beats all that the author declares, and
    /// what it goes back to does so as well.
    /// </summary>
    [Theory]
    [InlineData("#i { order: 2 } #i { order: revert }", "")]
    [InlineData("@layer a { #i { order: 2 } } #i { order: revert }", "")]
    [InlineData("#i { order: 2 } #i { order: revert !important }", "#i { order: 3 }", "order: 5")]
    [InlineData("#i { order: 2 } #i { order: revert !important }", "#i { order: 3 !important }", "order: 5 !important")]
    [InlineData("@layer a { #i { order: revert !important } } #i { order: 2 !important }", "#i { order: 3 !important }")]
    public void The_Users_Goes_Back_To_The_User_Agent(string user, string author, string inline = "")
    {
        Assert.Equal("1", Compute("order", UserAgentOrder, user, author, inline));
        Assert.Equal("0", Compute("order", "", user, author, inline));
    }

    /// <summary>Nothing is below the user agent's sheet, so there it is <c>unset</c>.</summary>
    [Theory]
    [InlineData("#i { order: 1 } #i { order: revert }", "", "", "0")]
    [InlineData("#i { order: 1 } #i { order: revert }", "#i { order: 2 }", "", "2")]
    [InlineData("#i { order: 1 } #i { order: revert !important }", "#i { order: 2 !important }", "#i { order: 3 !important }", "0")]
    [InlineData("#i { order: 1 !important } #i { order: revert !important }", "#i { order: 2 }", "#i { order: 3 }", "0")]
    public void The_User_Agents_Goes_Back_To_Nothing(string userAgent, string user, string author, string expected) =>
        Assert.Equal(expected, Compute("order", userAgent, user, author));

    /// <summary>What it goes back to may be the keyword again, or <c>revert-layer</c>, and the other way round.</summary>
    [Theory]
    [InlineData("#i { order: revert }", "#i { order: revert }", "", "1")]
    [InlineData("#i { order: revert }", "#i { order: 3 } #i { order: revert !important }", "", "1")]
    [InlineData("#i { order: revert-layer }", "#i { order: revert }", "", "1")]
    [InlineData("@layer a { #i { order: 2 } } #i { order: revert-layer }", "#i { order: revert }", "", "2")]
    [InlineData("@layer a { #i { order: 2 } } #i { order: revert-layer }", "#i { order: 3 } #i { order: revert !important }", "", "2")]
    [InlineData("@layer a { #i { order: 2 } } #i { order: revert }", "#i { order: revert-layer }", "", "1")]
    [InlineData("", "@layer a { #i { order: 3 } } @layer b { #i { order: revert } } #i { order: revert-layer }", "", "1")]
    [InlineData("#i { order: 2 }", "@layer a { #i { order: 3 } } @layer b { #i { order: revert } } #i { order: revert-layer }", "", "2")]
    [InlineData("", "@layer a { #i { order: 3 } } @layer b { #i { order: revert } } @layer c { #i { order: revert-layer !important } } #i { order: 4 }", "", "1")]
    [InlineData("", "@layer a { #i { order: 3 } } #i { order: revert }", "order: revert-layer", "1")]
    [InlineData("", "@layer a { #i { order: 3 } } #i { order: revert !important }", "order: revert-layer !important", "1")]
    // From the style attribute, revert-layer comes upon the important declarations of the sheets first.
    [InlineData("", "@layer a { #i { order: 3 !important } } #i { order: revert !important }", "order: revert-layer !important", "3")]
    public void It_Can_Go_Back_To_Another_Keyword(string user, string author, string inline, string expected) =>
        Assert.Equal(expected, Compute("order", UserAgentOrder, user, author, inline));

    /// <summary>
    /// The author's origin has the sheets of shadow trees as well. The page's skips them, although they are below
    /// its own sheets, and theirs skips the page's. <c>$</c> stands for the two ways in which a component
    /// reaches <c>#i</c>: as its host, and in its slot.
    /// </summary>
    [Theory]
    [InlineData("#i { order: 3 } #i { order: revert }", "$ { order: 4 }")]
    [InlineData("#i { order: 3 } #i { order: revert !important }", "$ { order: 4 }")]
    [InlineData("", "$ { order: 4 }", "order: revert")]
    [InlineData("", "$ { order: 4 } $ { order: revert }")]
    [InlineData("#i { order: 3 !important }", "$ { order: 4 } $ { order: revert !important }", "order: 5 !important")]
    [InlineData("#i { order: 3 } #i { order: revert-layer }", "$ { order: revert }")]
    public void It_Skips_The_Author_In_Every_Shadow_Tree(string author, string component, string inline = "")
    {
        foreach (var reach in new[] { ":host", "::slotted(#i)" })
        {
            Assert.Equal("2", Compute("order", UserAgentOrder, UserOrder, author, inline, component.Replace("$", reach)));
            Assert.Equal("1", Compute("order", UserAgentOrder, "", author, inline, component.Replace("$", reach)));
        }
    }

    /// <summary>A shorthand goes back with each of its longhands, to whatever set that one.</summary>
    [Theory]
    [InlineData("#i { margin: 1px 2px 3px 4px }", "", "#i { margin: 9px } #i { margin: revert }", "1px 2px 3px 4px")]
    [InlineData("#i { margin-top: 1px; margin-left: 4px }", "", "#i { margin: 9px } #i { margin: revert }", "1px 0px 0px 4px")]
    [InlineData("#i { margin: 1px }", "#i { margin-left: 2px }", "#i { margin: 9px } #i { margin: revert }", "1px 1px 1px 2px")]
    [InlineData("#i { margin: 1px }", "", "#i { margin: 9px } #i { margin-left: revert }", "9px 9px 9px 1px")]
    [InlineData("#i { margin: 1px }", "", "#i { margin: 9px } #i { margin-inline: revert }", "9px 1px 9px 1px")]
    [InlineData("#i { margin: 1px }", "", "#i { margin: revert } #i { margin-left: 9px }", "1px 1px 1px 9px")]
    [InlineData("#i { margin: 1px }", "", "#i { margin: revert !important } #i { margin: 9px; margin-top: 8px !important }", "8px 1px 1px 1px")]
    [InlineData("#i { margin: 1px }", "#i { margin: 2px } #i { margin-top: revert }", "#i { margin: revert }", "1px 2px 2px 2px")]
    public void A_Shorthand_Goes_Back_With_Its_Longhands(string userAgent, string user, string author, string expected) =>
        Assert.Equal(expected, string.Join(' ', new[] { "margin-top", "margin-right", "margin-bottom", "margin-left" }
            .Select(property => Compute(property, userAgent, user, author))));

    [Theory]
    [InlineData("border: 3px solid rgb(1, 2, 3)", "border: 9px dotted red", "border", "border-top-width", "3px")]
    [InlineData("border: 3px solid rgb(1, 2, 3)", "border: 9px dotted red", "border", "border-left-style", "solid")]
    [InlineData("border: 3px solid rgb(1, 2, 3)", "border: 9px dotted red", "border-left", "border-left-color", "rgb(1, 2, 3)")]
    [InlineData("border: 3px solid rgb(1, 2, 3)", "border: 9px dotted red", "border-left", "border-top-style", "dotted")]
    [InlineData("outline: 3px solid rgb(1, 2, 3)", "outline: 9px dotted red", "outline-style", "outline-style", "solid")]
    [InlineData("outline: 3px solid rgb(1, 2, 3)", "outline: 9px dotted red", "outline-style", "outline-width", "9px")]
    [InlineData("font-size: 11px", "font: 30px serif", "font", "font-size", "11px")]
    [InlineData("background: rgb(1, 2, 3) no-repeat", "background: red", "background", "background-repeat", "no-repeat")]
    [InlineData("container: main / size", "container: side / inline-size", "container", "container-type", "size")]
    public void Every_Modelled_Shorthand_Goes_Back(string userAgent, string author, string reverted, string property, string expected) =>
        Assert.Equal(expected, Compute(property, $"#i {{ {userAgent} }}", "", $"#i {{ {author} }} #i {{ {reverted}: revert }}"));

    /// <summary>
    /// A custom property goes back as well. The parent's, 5, is what it inherits where no origin below declares it.
    /// </summary>
    [Theory]
    [InlineData("#i { --c: 1 }", "#i { --c: 2 }", "#i { --c: 3 } #i { --c: revert }", "", "2")]
    [InlineData("#i { --c: 1 }", "", "#i { --c: 3 } #i { --c: revert }", "", "1")]
    [InlineData("#i { --c: 1 }", "", "#i { --c: 3 } #i { --c: revert !important }", "", "1")]
    [InlineData("#i { --c: 1 }", "", "#i { --c: 3 }", "--c: revert", "1")]
    [InlineData("#i { --c: 1 }", "#i { --c: revert }", "#i { --c: revert }", "", "1")]
    [InlineData("#i { --c: 1 }", "@layer a { #i { --c: 2 } } #i { --c: revert-layer }", "#i { --c: revert }", "", "2")]
    [InlineData("", "", "#i { --c: 3 } #i { --c: revert }", "", "5")]
    [InlineData("#i { --c: initial }", "", "#i { --c: 3 } #i { --c: revert }", "", "9")]
    [InlineData("#i { --c: inherit }", "", "#i { --c: 3 } #i { --c: revert }", "", "5")]
    [InlineData("", "", "@property --c { syntax: \"<integer>\"; inherits: false; initial-value: 7 } #i { --c: 3 } #i { --c: revert }", "", "7")]
    public void A_Custom_Property_Goes_Back(string userAgent, string user, string author, string inline, string expected) =>
        Assert.Equal(expected, Compute("order", userAgent, user, $"#p {{ --c: 5 }} #i {{ order: var(--c, 9) }} {author}", inline));

    /// <summary>What it goes back to is inherited, or initial, if that is what the origin below says.</summary>
    [Theory]
    [InlineData("", "5px")]
    [InlineData("#i { text-indent: 1px }", "1px")]
    [InlineData("#i { text-indent: inherit }", "5px")]
    [InlineData("#i { text-indent: initial }", "0px")]
    public void An_Inherited_Property_Goes_Back(string userAgent, string expected) =>
        Assert.Equal(expected, Compute("text-indent", userAgent, "", "#p { text-indent: 5px } #i { text-indent: 3px } #i { text-indent: revert }"));

    [Theory]
    [InlineData("revert")]
    [InlineData("var(--none, revert)")]
    public void A_Pseudo_Element_Goes_Back(string value)
    {
        var (element, engines) = Build("#i::before { order: 1 }", "", $"#i::before {{ order: 3 }} #i::before {{ order: {value} }}");

        Assert.All(engines, engine =>
            Assert.Equal("1", engine.GetComputedStyle(element, pseudoElement: "::before").GetPropertyValue("order")));
    }

    // ---- A keyword that comes out of a var() --------------------------------
    //
    // The cascade is over when a var() is substituted. It goes on from there if the value is `revert` or
    // `revert-layer` then, just as if that had been declared (CSS Variables 1 §3).

    [Theory]
    [InlineData("@layer a { #i { order: 3 } } #i { order: var(--none, revert-layer) }", "3")]
    [InlineData("@layer a { #i { order: 3 } } #i { order: var(--none, revert) }", "1")]
    [InlineData("@layer a { #i { order: 3 } } #i { order: var(--none, Revert-Layer ) }", "3")]
    [InlineData("@layer a { #i { order: 3 } } #i { order: var(--none, var(--neither, revert-layer)) }", "3")]
    [InlineData("@layer a { #i { order: 3 } } #i { order: env(none, revert-layer) }", "3")]
    [InlineData("@layer a { #i { order: 3 } } #i { --empty: ; order: var(--empty) revert-layer }", "3")]
    [InlineData("@layer a { #i { order: 3 } } #i { order: 4 } #i { order: var(--none, revert-layer) !important }", "3")]
    [InlineData("#i { order: 3 }", "3", "order: var(--none, revert-layer)")]
    [InlineData("#i { order: 3 }", "1", "order: var(--none, revert)")]
    [InlineData("#i { order: 3 !important }", "3", "order: var(--none, revert-layer) !important")]
    [InlineData("#i { order: 3 !important }", "1", "order: var(--none, revert) !important")]
    // What it goes back to is another keyword, written out or not, or a var() with a value.
    [InlineData("@layer a { #i { order: 3 } } @layer b { #i { order: revert-layer } } #i { order: var(--none, revert-layer) }", "3")]
    [InlineData("@layer a { #i { order: 3 } } @layer b { #i { order: var(--none, revert-layer) } } #i { order: revert-layer }", "3")]
    [InlineData("@layer a { #i { order: 3 } } @layer b { #i { order: var(--none, revert) } } #i { order: var(--none, revert-layer) }", "1")]
    [InlineData("@layer a { #i { --x: 3; order: var(--x) } } #i { order: var(--none, revert-layer) }", "3")]
    // It does not come to a revert keyword. That of --x is its own, and leaves it without a value.
    [InlineData("@layer a { #i { order: 3 } } #i { --x: 4; order: var(--x, revert-layer) }", "4")]
    [InlineData("@layer a { #i { order: 3 } } #i { --x: revert-layer; order: var(--x, 4) }", "4")]
    [InlineData("@layer a { #i { order: 3 } } #i { order: var(--none, unset) }", "0")]
    public void A_Var_That_Comes_To_The_Keyword_Goes_Back(string author, string expected, string inline = "") =>
        Assert.Equal(expected, Compute("order", UserAgentOrder, "", author, inline));

    [Theory]
    [InlineData("#i { order: 2 } #i { order: var(--none, revert) !important }", "#i { order: 3 !important }", "", "1")]
    [InlineData("@layer a { #i { order: 2 } } #i { order: var(--none, revert-layer) }", "", "", "2")]
    [InlineData("", "#i { order: var(--none, revert-layer) }", "::slotted(#i) { order: 4 }", "4")]
    [InlineData("", "#i { order: 3 !important }", "::slotted(#i) { order: var(--none, revert) !important }", "1")]
    public void A_Var_Goes_Back_In_Every_Origin(string user, string author, string component, string expected) =>
        Assert.Equal(expected, Compute("order", UserAgentOrder, user, author, component: component));

    /// <summary>The whole shorthand has to come to the keyword, and then each longhand goes back.</summary>
    [Theory]
    [InlineData("#i { margin: 1px 2px }", "#i { margin: 9px } #i { margin: var(--none, revert) }", "margin-right", "2px")]
    [InlineData("#i { margin-left: 1px }", "#i { margin: 9px } #i { margin: var(--none, revert) }", "margin-left", "1px")]
    [InlineData("#i { margin-left: 1px }", "#i { margin: 9px } #i { margin: var(--none, revert) }", "margin-top", "0px")]
    [InlineData("#i { margin: 1px }", "#i { margin: 9px } #i { margin-left: var(--none, revert) }", "margin-left", "1px")]
    [InlineData("#i { margin: 1px }", "#i { margin: 9px } #i { margin-left: var(--none, revert) }", "margin-top", "9px")]
    [InlineData("#i { margin: 1px }", "#i { --empty: ; margin: 9px } #i { margin: var(--empty) revert }", "margin-top", "1px")]
    [InlineData("", "@layer a { #i { margin: 9px } } #i { --empty: ; margin: var(--empty) revert }", "margin-top", "0px")]
    [InlineData("", "@layer a { #i { margin: 9px } } #i { --empty: ; margin: var(--empty) revert }", "margin-right", "0px")]
    [InlineData("#i { margin: 1px }", "#i { margin: 9px } #i { margin: 5px var(--none, revert) }", "margin-right", "0px")]
    [InlineData("#i { margin: 1px }", "#i { margin: 9px } #i { --x: 5px; margin: var(--x) revert }", "margin-right", "0px")]
    [InlineData("#i { margin-right: 1px }", "#i { --x: 5px; margin: var(--x) revert }", "margin-right", "0px")]
    [InlineData("#i { border: 3px solid rgb(1, 2, 3) }", "#i { border: var(--none, revert) }", "border-top-width", "3px")]
    [InlineData("#i { border: 3px solid rgb(1, 2, 3) }", "#i { border: var(--none, revert) }", "border-top-style", "solid")]
    [InlineData("#i { border: 3px solid rgb(1, 2, 3) }", "#i { border: var(--none, revert) }", "border-top-color", "rgb(1, 2, 3)")]
    [InlineData("#i { outline: 3px solid rgb(1, 2, 3) }", "#i { outline: 9px dotted red } #i { outline: var(--none, revert) }", "outline-width", "3px")]
    [InlineData("#i { font-size: 11px }", "#i { font: 30px serif } #i { font: var(--none, revert) }", "font-size", "11px")]
    [InlineData("#i { background: rgb(1, 2, 3) no-repeat }", "#i { background: var(--none, revert) }", "background-repeat", "no-repeat")]
    // What it goes back to is a shorthand with a var() of its own.
    [InlineData("", "@layer a { #i { --x: 3px solid; border: var(--x) red } } #i { border: var(--none, revert-layer) }", "border-top-width", "3px")]
    [InlineData("", "@layer a { #i { --x: 3px solid; border: var(--x) red } } #i { border-top: var(--none, revert-layer) }", "border-top-style", "solid")]
    [InlineData("", "@layer a { #i { --x: 3px solid; border: var(--x) red } } #i { border: revert-layer }", "border-top-style", "solid")]
    public void A_Shorthand_With_A_Var_Goes_Back_As_A_Whole(string userAgent, string author, string property, string expected) =>
        Assert.Equal(expected, Compute(property, userAgent, "", author));

    /// <summary>
    /// A size has two names, which are one property in the cascade. So one goes back to the other. Which belong
    /// together is up to the writing mode.
    /// </summary>
    [Theory]
    [InlineData("#i { inline-size: 1px }", "#i { width: 9px } #i { width: revert }", "1px")]
    [InlineData("#i { width: 1px }", "#i { width: 9px } #i { inline-size: revert }", "1px")]
    [InlineData("#i { inline-size: 1px }", "#i { width: 9px } #i { width: var(--none, revert) }", "1px")]
    [InlineData("", "@layer a { #i { inline-size: 3px } } #i { width: var(--none, revert-layer) }", "3px")]
    [InlineData("", "@layer a { #i { width: 3px } } #i { inline-size: var(--none, revert-layer) }", "3px")]
    [InlineData("", "#p { width: 5px } @layer a { #i { inline-size: inherit } } #i { inline-size: var(--none, revert-layer) }", "5px")]
    [InlineData("#i { width: 1px }", "@layer a { #i { inline-size: 3px } } @layer b { #i { width: var(--none, revert) } } #i { inline-size: var(--none, revert-layer) }", "1px")]
    [InlineData("#i { block-size: 1px; inline-size: 2px }", "#i { writing-mode: vertical-rl; width: 9px } #i { width: revert }", "1px")]
    public void A_Size_Goes_Back_To_Its_Other_Name(string userAgent, string author, string expected) =>
        Assert.Equal(expected, Compute("width", userAgent, "", author));

    /// <summary>What a query asks of a container goes back as well: its type, its name and its size.</summary>
    [Theory]
    [InlineData("#p { container-type: inline-size; width: 100px }", "#p { container-type: normal } #p { container-type: revert }", "3")]
    [InlineData("#p { container-type: inline-size; width: 100px }", "#p { container-type: normal } #p { container-type: var(--none, revert) }", "3")]
    [InlineData("", "@layer a { #p { container-type: inline-size; width: 100px } } #p { container-type: var(--none, revert-layer) }", "3")]
    [InlineData("", "#p { container-type: inline-size; width: 100px } #p { container-type: var(--none, revert-layer) }", "0")]
    [InlineData("", "@layer a { #p { width: 100px } } #p { container-type: inline-size; width: var(--none, revert-layer) }", "3")]
    [InlineData("", "@layer a { #p { width: 40px } } #p { container-type: inline-size; width: var(--none, revert-layer) }", "0")]
    [InlineData("", "@layer a { #p { inline-size: 100px } } #p { container-type: inline-size; width: var(--none, revert-layer) }", "3")]
    [InlineData("", "@layer a { #p { container: main / inline-size; width: 100px } } #p { container: var(--none, revert-layer) }", "4", "main")]
    [InlineData("", "@layer a { #p { container: main / inline-size; width: 100px } } #p { container-name: var(--none, revert-layer) }", "4", "main")]
    public void A_Container_Goes_Back(string userAgent, string author, string expected, string name = "none-other") =>
        Assert.Equal(expected, Compute("order", userAgent, "", author +
            $" @container (min-width: 50px) {{ #i {{ order: 3 }} }} @container {name} (min-width: 50px) {{ #i {{ order: 4 }} }}"));

    /// <summary>
    /// A custom property too, before those that refer to it have their values. 9 is that of a <c>var(--c, 9)</c>
    /// when <c>--c</c> has none, as one in a cycle.
    /// </summary>
    [Theory]
    [InlineData("@layer a { #i { --c: 3 } } #i { --c: var(--none, revert-layer) }", "3")]
    [InlineData("@layer a { #i { --c: 3 } } #i { --c: var(--none, revert) }", "1")]
    [InlineData("@layer a { #i { --c: var(--none, revert) } } #i { --c: var(--none, revert-layer) }", "1")]
    [InlineData("@layer a { #i { --c: 3 } } @layer b { #i { --c: var(--none, revert-layer) } } #i { --c: var(--none, revert-layer) }", "3")]
    [InlineData("@layer a { #i { --x: 3; --c: var(--x) } } #i { --c: var(--none, revert-layer) }", "3")]
    [InlineData("@layer a { #i { --c: 3 } } #i { --c: var(--d); --d: var(--none, revert-layer) }", "9")]
    [InlineData("@layer a { #i { --d: 3 } } #i { --c: var(--d); --d: var(--none, revert-layer) }", "3")]
    [InlineData("@layer a { #i { --d: 3 } } #i { --d: var(--none, revert-layer); --c: var(--d) }", "3")]
    // The one below closes a cycle, with itself or with one that waits for it.
    [InlineData("@layer a { #i { --c: var(--c) } } #i { --c: var(--none, revert-layer) }", "9")]
    [InlineData("@layer a { #i { --d: var(--c) } } #i { --c: var(--d); --d: var(--none, revert-layer) }", "9")]
    // One in a cycle does not go back, and one that refers to a cycle does.
    [InlineData("@layer a { #i { --c: 3 } } #i { --c: var(--d, revert-layer); --d: var(--c) }", "9")]
    [InlineData("@layer a { #i { --d: var(--c) } } #i { --d: var(--e, revert-layer); --e: var(--d); --c: var(--d, 4) }", "4")]
    [InlineData("@layer a { #i { --c: 3 } } #i { --c: var(--d, revert-layer); --d: var(--d) }", "3")]
    public void A_Custom_Property_With_A_Var_Goes_Back(string author, string expected) =>
        Assert.Equal(expected, Compute("order", "#i { --c: 1 }", "", $"#p {{ --c: 5 }} #i {{ order: var(--c, 9) }} {author}"));

    /// <summary>
    /// The computed <paramref name="property"/> of a <c>&lt;div id="i"&gt;</c> in a <c>&lt;div id="p"&gt;</c>. The
    /// engine has no initial value for <c>order</c>: 0 is one that is not set.
    /// </summary>
    private static string Compute(
        string property, string userAgent, string user, string author, string inline = "", string component = "")
    {
        var (element, engines) = Build(userAgent, user, author, inline, component);
        var values = engines.Select(engine => engine.GetComputedStyle(element).GetPropertyValue(property)).ToArray();

        Assert.Equal(values[1], values[0]);
        return property == "order" && values[0].Length == 0 ? "0" : values[0];
    }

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
