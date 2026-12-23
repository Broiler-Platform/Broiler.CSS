using Broiler.Dom;

namespace Broiler.CSS.Dom.Tests;

/// <summary>
/// A declaration with an invalid value does not count, and one before it does (CSS Syntax 3 §9). Pages rely on it: they
/// have an older value first, and behind it a newer one or a hack for a single browser.
/// <para>
/// REGRESSION GUARD: of most properties the engine took any value. A <c>padding: auto</c> took the padding away, and
/// <c>filter: alpha(opacity=50)</c> the filter.
/// </para>
/// </summary>
/// <remarks>
/// Every expectation is Chromium 159's, except those of the functions that the engine does not know. Which values a
/// property takes is a question of its own, for <see cref="CssPropertyGrammar"/>.
/// </remarks>
public sealed class CssStyleEngineInvalidValueTests
{
    [Theory]
    [InlineData("color: rgb(1, 2, 3)", "color: reddish")]
    [InlineData("color: rgb(1, 2, 3)", "color: #000 \\9")]
    [InlineData("background-color: rgb(1, 2, 3)", "background-color: none")]
    [InlineData("background-image: linear-gradient(red, blue)", "background-image: -o-linear-gradient(red, blue)")]
    [InlineData("font-size: 20px", "font-size: huge")]
    [InlineData("line-height: 20px", "line-height: large")]
    [InlineData("letter-spacing: 1px", "letter-spacing: .4")]
    [InlineData("margin-left: 1px", "margin-left: big")]
    [InlineData("z-index: 1", "z-index: top")]
    [InlineData("opacity: 0.5", "opacity: half")]
    [InlineData("flex-direction: column", "flex-direction: vertical")]
    [InlineData("justify-content: center", "justify-content: middle")]
    [InlineData("transform: rotate(1deg)", "transform: rotate(1)")]
    [InlineData("filter: invert(1)", "filter: alpha(opacity=50)")]
    [InlineData("filter: invert(1)", "-ms-filter: \"alpha(opacity=50)\"")]
    [InlineData("grid-template-columns: 1px 1fr", "grid-template-columns: repeat(auto-fit, 1fr)")]
    [InlineData("transition-duration: 1s", "transition-duration: 1")]
    [InlineData("user-select: none", "user-select: -moz-none")]
    // A shorthand sets all or nothing.
    [InlineData("padding-top: 1px", "padding: auto")]
    [InlineData("margin-left: 1px", "margin: 1px 2px 3px foo")]
    [InlineData("border-top-color: rgb(1, 2, 3)", "border: 1px solid reddish")]
    [InlineData("font-size: 20px", "font: 12px")]
    [InlineData("flex-grow: 2", "flex: 1 0 auto auto")]
    [InlineData("background-color: rgb(1, 2, 3)", "background: red blue")]
    [InlineData("list-style-type: square", "list-style: circle 5px")]
    public void The_Declaration_Before_It_Counts(string valid, string invalid)
    {
        var (property, value) = (valid[..valid.IndexOf(':')], valid[(valid.IndexOf(':') + 2)..]);

        // In one rule, in one that wins over the first, with !important, in the style attribute, and over the sheet of the
        // browser.
        Assert.Equal(value, Compute(property, $"#i {{ {valid}; {invalid} }}"));
        Assert.Equal(value, Compute(property, $"#i {{ {valid} }} #i#i {{ {invalid} }}"));
        Assert.Equal(value, Compute(property, $"#i {{ {valid} }} #i {{ {invalid} !important }}"));
        Assert.Equal(value, Compute(property, $"#i {{ {valid} }}", style: invalid));
        Assert.Equal(value, Compute(property, $"#i {{ {invalid} }}", browser: $"#i {{ {valid} }}"));
    }

    /// <summary>
    /// What a <c>var()</c> stands for shows only when the cascade is done. It is too late then for a declaration before it,
    /// and the property is <c>unset</c> (CSS Variables 1 §3.1).
    /// </summary>
    [Theory]
    [InlineData("z-index: 1; z-index: var(--x)", "--x: top", "auto")]
    [InlineData("margin-left: 1px; margin-left: var(--x)", "--x: 5", "0px")]
    [InlineData("opacity: 0.5; opacity: var(--x)", "--x: half", "1")]
    [InlineData("float: left; float: var(--x)", "--x: center", "none")]
    [InlineData("transform: none; transform: rotate(var(--x))", "--x: 1", "none")]
    // Inherited ones have the value of the parent.
    [InlineData("letter-spacing: 1px; letter-spacing: var(--x)", "--x: wide", "9px")]
    [InlineData("letter-spacing: 1px; letter-spacing: calc(var(--x) * 2)", "--x: 1", "9px")]
    [InlineData("letter-spacing: 1px; letter-spacing: var(--x)", "--x: 2px", "2px")]
    public void Behind_A_Variable_It_Is_Unset(string declarations, string variable, string expected) =>
        Assert.Equal(expected, Compute(declarations[..declarations.IndexOf(':')], $"#p {{ letter-spacing: 9px }} #i {{ {variable}; {declarations} }}"));

    /// <summary>The same text can be valid for one property and not for another, and in one mode and not in the other.</summary>
    [Fact]
    public void One_Text_Is_Checked_For_Each_Property_And_Mode()
    {
        const string Css = "#i { --x: 5; z-index: var(--x); margin-left: var(--x); letter-spacing: var(--x); margin-inline-end: var(--x) }";
        string All() => string.Join(' ', new[] { "z-index", "margin-left", "letter-spacing", "margin-right" }.Select(property => Compute(property, Css)));

        for (var times = 0; times < 2; times++)
        {
            Assert.Equal("5 0px normal 0px", All());
            CssDocumentMode.QuirksMode = true;
            try
            {
                Assert.Equal("5 5 5 5", All());
            }
            finally
            {
                CssDocumentMode.QuirksMode = false;
            }
        }
    }

    /// <summary>
    /// The engine cannot tell what an <c>if()</c> comes to. Where layout looks for a word it would find none that it knows,
    /// so the one before counts, which pages have there for browsers like this one.
    /// </summary>
    [Fact]
    public void A_Word_Counts_Before_A_Function_That_Is_Not_Known()
    {
        Assert.Equal("flex", Compute("display", "#i { display: flex; display: if(media(print): none; else: grid) }"));
        Assert.Equal("column", Compute("flex-direction", "#i { flex-direction: column; flex-direction: --direction() }"));
    }

    /// <summary>What is not known is not checked: the property may be one that layout or a script asks for.</summary>
    [Fact]
    public void An_Unknown_Property_Takes_Any_Value() =>
        Assert.Equal("b 1xx", Compute("-x-unknown", "#i { -x-unknown: a; -x-unknown: b 1xx }"));

    [Theory]
    [InlineData("(font-size: 1.5rem)", true)]
    [InlineData("(font-size: huge)", false)]
    [InlineData("(color: reddish)", false)]
    [InlineData("(border: 1px solid reddish)", false)]
    [InlineData("(grid-template-columns: subgrid)", true)]
    [InlineData("(grid-template-columns: masonry)", false)]
    [InlineData("(background: -moz-linear-gradient(red, blue))", false)]
    public void Supports_Knows_It_Too(string condition, bool expected) =>
        Assert.Equal(expected, CssStyleEngine.EvaluatesSupportsCondition(condition));

    /// <summary>
    /// What <c>#i</c> has for <paramref name="property"/>, a child of <c>#p</c>, with the rule index and without it.
    /// </summary>
    private static string Compute(string property, string author, string? style = null, string browser = "")
    {
        var values = new[] { true, false }.Select(useRuleIndex =>
        {
            var document = new DomDocument();
            var parent = document.CreateElement("div");
            parent.SetAttribute("id", "p");
            document.AppendChild(parent);
            var element = document.CreateElement("div");
            element.SetAttribute("id", "i");
            if (style is not null)
                element.SetAttribute("style", style);
            parent.AppendChild(element);

            var engine = new CssStyleEngine { UseRuleIndex = useRuleIndex };
            engine.AddStyleSheet(new CssParser().ParseStyleSheet(browser), CssOrigin.UserAgent);
            engine.AddStyleSheet(new CssParser().ParseStyleSheet(author));
            return engine.GetComputedStyle(element).GetPropertyValue(property);
        }).ToArray();

        Assert.Equal(values[0], values[1]);
        return values[0];
    }
}
