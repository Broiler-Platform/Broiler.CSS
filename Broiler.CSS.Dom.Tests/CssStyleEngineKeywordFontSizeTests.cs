using Broiler.Dom;

namespace Broiler.CSS.Dom.Tests;

/// <summary>
/// An em in text that is sized by a keyword, such as <c>small</c>, is as large as browsers make that: one size in most
/// fonts, and another where the generic <c>monospace</c> is the only family. For some keywords that is another one again in
/// quirks mode. The sizes are Chromium 159's, and Broiler.Layout has the same ones for the text itself.
/// </summary>
/// <remarks>
/// In monospace every keyword was 13/16 of its usual size, as <c>medium</c> is: <c>small</c> was 10.5625px, and not 12px.
/// </remarks>
public sealed class CssStyleEngineKeywordFontSizeTests
{
    [Theory]
    [InlineData("xx-small", 9, 9, 9)]
    [InlineData("x-small", 10, 10, 9)]
    [InlineData("small", 13, 12, 10)]
    [InlineData("medium", 16, 13, 13)]
    [InlineData("large", 18, 16, 16)]
    [InlineData("x-large", 24, 20, 20)]
    [InlineData("xx-large", 32, 26, 26)]
    [InlineData("xxx-large", 48, 39, 40)]
    [InlineData("XXX-Large", 48, 39, 40)]
    [InlineData("-webkit-xxx-large", 48, 39, 40)]
    public void An_Em_Is_The_Size_That_The_Keyword_Has_In_Browsers(
        string keyword, int px, int monospacePx, int quirksMonospacePx)
    {
        string[] sizes =
        [
            Em(keyword, "serif", quirks: false),
            Em(keyword, "serif", quirks: true),
            Em(keyword, "monospace", quirks: false),
            Em(keyword, "monospace", quirks: true),
        ];

        Assert.Equal([$"{px}px", $"{px}px", $"{monospacePx}px", $"{quirksMonospacePx}px"], sizes);
    }

    /// <summary>The keyword is inherited, and not the size that it has where it is declared.</summary>
    [Theory]
    [InlineData("#p { font-size: small } #t { font-family: monospace }", "12px")]
    [InlineData("#p { font-size: small; font-family: monospace }", "12px")]
    [InlineData("#p { font-size: small; font-family: monospace } #t { font-family: serif }", "13px")]
    [InlineData("#p { font-size: small } #t { font-size: inherit; font-family: monospace }", "12px")]
    [InlineData("#p { font: xxx-large serif } #t { font-family: monospace }", "39px")]
    [InlineData("#p { font-size: small } #t { font-family: monospace, monospace }", "13px")]
    [InlineData("#p { font-size: small } #t { font-family: \"monospace\" }", "13px")]
    public void It_Is_Of_The_Family_That_The_Keyword_Is_Inherited_Into(string sheet, string expected)
    {
        var (engine, _, element) = Page(sheet + " #t { line-height: 1em }");

        Assert.Equal(expected, engine.GetComputedStyle(element).GetPropertyValue("line-height"));
        Assert.Equal(expected, engine.GetCascadedStyle(element)["line-height"]);
    }

    /// <summary>In quirks mode a table does not inherit the font size, but the family.</summary>
    [Fact]
    public void A_Table_In_Quirks_Mode_Has_The_Initial_Size_Of_Its_Family() => InMode(quirks: true, () =>
    {
        var (engine, _, element) = Page("body { font: 20px monospace } #t { line-height: 1em }", parentName: "table");

        Assert.Equal("13px", engine.GetCascadedStyle(element)["line-height"]);
    });

    [Theory]
    [InlineData("xx-small")]
    [InlineData("x-small")]
    [InlineData("small")]
    [InlineData("medium")]
    [InlineData("large")]
    [InlineData("x-large")]
    [InlineData("xx-large")]
    [InlineData("xxx-large")]
    [InlineData("-webkit-xxx-large")]
    [InlineData("smaller")]
    [InlineData("larger")]
    public void The_Font_Shorthand_Takes_Every_Keyword(string keyword)
    {
        var (engine, _, element) = Page($"#t {{ font: italic {keyword}/1.5 serif }}");
        var style = engine.GetCascadedStyle(element);

        Assert.Equal(
            (keyword, "1.5", "serif", "italic"),
            (style["font-size"], style["line-height"], style["font-family"], style["font-style"]));
    }

    [Theory]
    [InlineData("xxxx-large serif")]
    [InlineData("xxx-small serif")]
    [InlineData("-webkit-xx-large serif")]
    [InlineData("xxx-large")]
    public void The_Font_Shorthand_Takes_Nothing_Else(string font)
    {
        var (engine, _, element) = Page($"#t {{ font: {font} }}");

        Assert.DoesNotContain("font-size", engine.GetCascadedStyle(element).Keys);
    }

    /// <summary>
    /// What <c>1em</c> comes to in a page with the font on its <c>&lt;html&gt;</c>: for a script and for the renderer, for
    /// a child, and as <c>1rem</c>.
    /// </summary>
    private static string Em(string keyword, string family, bool quirks)
    {
        string? em = null;
        InMode(quirks, () =>
        {
            var (engine, html, element) = Page(
                $"html {{ font-size: {keyword}; font-family: {family}; line-height: 1em }} #p {{ font-size: 1rem }} #t {{ font-size: 1em }}");

            em = engine.GetComputedStyle(html).GetPropertyValue("line-height");
            Assert.Equal(em, engine.GetCascadedStyle(html)["line-height"]);
            Assert.Equal(em, engine.GetComputedStyle(element.ParentElement!).GetPropertyValue("font-size"));
            Assert.Equal(em, engine.GetComputedStyle(element).GetPropertyValue("font-size"));
        });

        return em!;
    }

    /// <summary>A <c>&lt;div id="t"&gt;</c> in a <c>&lt;section id="p"&gt;</c>, or in a parent of another name.</summary>
    private static (CssStyleEngine Engine, DomElement Html, DomElement Element) Page(string sheet, string parentName = "section")
    {
        var document = new DomDocument();
        DomNode parent = document;
        foreach (var (name, id) in new[] { ("html", ""), ("body", ""), (parentName, "p"), ("div", "t") })
        {
            var element = document.CreateElement(name);
            element.Id = id;
            parent.AppendChild(element);
            parent = element;
        }

        var engine = new CssStyleEngine();
        engine.AddStyleSheet(new CssParser().ParseStyleSheet(sheet));
        engine.UpdateEnvironment(new CssEnvironment(1000, 800));
        return (engine, document.DocumentElement!, (DomElement)parent);
    }

    private static void InMode(bool quirks, Action test)
    {
        var before = CssDocumentMode.QuirksMode;
        CssDocumentMode.QuirksMode = quirks;
        try
        {
            test();
        }
        finally
        {
            CssDocumentMode.QuirksMode = before;
        }
    }
}
