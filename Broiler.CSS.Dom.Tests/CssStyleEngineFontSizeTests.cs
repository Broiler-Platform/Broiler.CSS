using Broiler.Dom;

namespace Broiler.CSS.Dom.Tests;

/// <summary>
/// A font size that goes back to a keyword is smaller in the generic monospace family. <c>medium</c>, which it is where
/// nobody declares one, is 13px there and 16px in any other. So is what is relative to it, also for a child that inherits it
/// in a font of the other kind.
/// <para>
/// REGRESSION GUARD: the engine had 16px where nobody declares a size, whatever the font. With
/// <c>html { font-family: monospace }</c> a <c>font-size: 2rem</c> came to 32px, and the <c>&lt;code&gt;</c> in a heading was
/// as large as the rest of it.
/// </para>
/// </summary>
/// <remarks>
/// The expected sizes are those of a <c>&lt;section id="p"&gt;</c>, of the <c>&lt;div id="t"&gt;</c> in it and of the
/// <c>&lt;b id="c"&gt;</c> in that, in px and as Chromium 159 has them in a window that is 1000px wide.
/// </remarks>
public sealed class CssStyleEngineFontSizeTests
{
    [Theory]
    [InlineData("", "16 16 16")]
    [InlineData("html { font-family: monospace }", "13 13 13")]
    [InlineData("#t { font-family: monospace }", "16 13 13")]
    [InlineData("html { font-family: monospace } #t { font-family: serif }", "13 16 16")]
    [InlineData("html { font-family: monospace } #t { font-family: serif } #c { font-family: monospace }", "13 16 13")]
    [InlineData("html { font-family: monospace } #t { font-size: 2rem }", "13 26 26")]
    [InlineData("html { font-family: monospace } #t { font-size: 2em }", "13 26 26")]
    [InlineData("html { font: medium monospace } #t { font-size: 2rem }", "13 26 26")]
    [InlineData("html { font-family: monospace } #t { font-size: 2rem; font-family: serif }", "13 26 26")]
    [InlineData("html { font-family: monospace } #t { font-size: 2em; font-family: serif }", "13 32 32")]
    [InlineData("html { font-family: monospace } #t { font-size: 150% }", "13 19.5 19.5")]
    [InlineData("html { font-family: monospace } #t { font-size: larger }", "13 15.6 15.6")]
    [InlineData("html { font-family: monospace } #t { font-size: 20px }", "13 20 20")]
    [InlineData("body { font-family: monospace } #t { font-size: 2rem }", "13 32 32")]
    [InlineData("html { font-family: monospace; font-size: 20px } #t { font-size: 2rem }", "20 40 40")]
    [InlineData("html { font-family: monospace; font-size: 1rem } #t { font-size: 2rem }", "16 32 32")]
    public void A_Size_That_Nobody_Declares_Is_Medium(string sheet, string expected) => AssertSizes(expected, sheet);

    [Theory]
    [InlineData("html { font-family: monospace } #t { font-size: initial }", "13 13 13")]
    [InlineData("html { font-family: monospace } #t { font-size: inherit }", "13 13 13")]
    [InlineData("html { font-family: monospace } #t { font-size: unset }", "13 13 13")]
    [InlineData("html { font-family: monospace } #t { font-size: revert }", "13 13 13")]
    [InlineData("html { font-family: monospace } #t { font-size: var(--none) }", "13 13 13")]
    [InlineData("html { font-family: monospace } #t { font: inherit }", "13 13 13")]
    [InlineData("html { font-family: monospace } #t { font: initial }", "13 16 16")]
    [InlineData("html { font-family: monospace } #t { all: unset }", "13 13 13")]
    [InlineData("html { font-family: monospace } #t { all: initial }", "13 16 16")]
    [InlineData("html { font: 20px monospace } #t { font-size: initial }", "20 13 13")]
    [InlineData("html { font-size: initial; font-family: monospace } #t { font-size: 2rem }", "13 26 26")]
    // What inherits it has it in its own font.
    [InlineData("html { font-family: monospace } #t { font-size: initial } #c { font-family: serif }", "13 13 16")]
    [InlineData("#t { font-size: initial } #c { font-family: monospace }", "16 16 13")]
    [InlineData("#t { font: inherit } #c { font-family: monospace }", "16 16 13")]
    [InlineData("#t { font-size: var(--none) } #c { font-family: monospace }", "16 16 13")]
    [InlineData("#t { font: inherit; font-family: monospace }", "16 13 13")]
    [InlineData("html { font-size: unset } #t { font-family: monospace }", "16 13 13")]
    [InlineData("* { font: inherit } #c { font-family: monospace }", "16 16 13")]
    [InlineData("#p { all: initial } #c { font-family: monospace }", "16 16 13")]
    [InlineData("#p { font-size: medium } #t { font-size: inherit } #c { font-family: monospace }", "16 16 13")]
    public void A_Keyword_Can_Stand_For_It(string sheet, string expected) => AssertSizes(expected, sheet);

    [Theory]
    [InlineData("#t { font-size: 1.5em; font-family: monospace }", "16 19.5 19.5")]
    [InlineData("#t { font-size: 150%; font-family: monospace }", "16 19.5 19.5")]
    [InlineData("#t { font-size: larger; font-family: monospace }", "16 15.6 15.6")]
    [InlineData("#t { font-size: calc(100% * 1.5); font-family: monospace }", "16 19.5 19.5")]
    [InlineData("#t { --s: 1.5em; font-size: var(--s); font-family: monospace }", "16 19.5 19.5")]
    [InlineData("#t { font-size: 1.5em } #c { font-family: monospace }", "16 24 19.5")]
    [InlineData("#p { font-size: 1.5em } #t { font-size: 2em } #c { font-family: monospace }", "24 48 39")]
    [InlineData("#p { font-size: 1.5em } #t { font-size: inherit } #c { font-family: monospace }", "24 24 19.5")]
    [InlineData("#p { font-size: 1.5em } #t { font-size: inherit; font-family: monospace }", "24 19.5 19.5")]
    [InlineData("#t { font: 1.5em monospace } #c { font-family: serif }", "16 19.5 24")]
    [InlineData("#t { font: 1.5em monospace } #c { font-size: 2em; font-family: serif }", "16 19.5 48")]
    [InlineData("#t { font: 1.5em monospace } #c { font-size: 2em }", "16 19.5 39")]
    [InlineData("#p { font-size: medium } #t { font-size: 1.5em; font-family: monospace }", "16 19.5 19.5")]
    [InlineData("html { font: 100%/1.5 monospace } #t { font-size: 2rem }", "13 26 26")]
    [InlineData("html { font-size: 100% } #t { font-family: monospace }", "16 13 13")]
    public void What_Is_Relative_To_It_Follows_The_Font(string sheet, string expected) => AssertSizes(expected, sheet);

    /// <summary>
    /// The other keywords have sizes of their own in monospace text (<see cref="CssStyleEngineKeywordFontSizeTests"/>). What
    /// is relative to one starts from the size that it has there, and is 13/16 of that in a font of the other kind.
    /// </summary>
    [Theory]
    [InlineData("#t { font-size: small } #c { font-family: monospace }", "16 13 12")]
    [InlineData("#t { font: small monospace } #c { font-family: serif }", "16 12 13")]
    [InlineData("#t { font: small monospace } #c { font-size: 2em }", "16 12 24")]
    [InlineData("#t { font: small monospace } #c { font-size: 2em; font-family: serif }", "16 12 29.5385")]
    [InlineData("#t { font-size: small } #c { font-size: 2em; font-family: monospace }", "16 13 21.125")]
    [InlineData("#p { font: small monospace } #t { font-size: 1.5em } #c { font-family: serif }", "12 18 22.1538")]
    [InlineData("#t { font-size: xx-small } #c { font-size: 2em; font-family: monospace }", "16 9 14.625")]
    [InlineData("#t { font: xx-small monospace } #c { font-size: 2em; font-family: serif }", "16 9 22.1538")]
    [InlineData("html { font: small monospace } #t { font-size: 2rem } #c { font-size: 2rem; font-family: serif }", "12 24 24")]
    public void What_Is_Relative_To_Another_Keyword_Follows_Too(string sheet, string expected) => AssertSizes(expected, sheet);

    [Fact]
    public void In_Quirks_Mode_It_Starts_From_The_Size_There()
    {
        CssDocumentMode.QuirksMode = true;
        try
        {
            var (engine, elements) = Page("#t { font: small monospace } #c { font-size: 2em; font-family: serif }");

            Assert.Equal("24.6154px", engine.GetComputedStyle(elements[4]).GetPropertyValue("font-size"));
            Assert.Equal("24.6154px", engine.GetCascadedStyle(elements[4])["font-size"]);
        }
        finally
        {
            CssDocumentMode.QuirksMode = false;
        }
    }

    [Theory]
    [InlineData("#t { font-size: 16px; font-family: monospace }", "16 16 16")]
    [InlineData("#t { font-size: 16px } #c { font-family: monospace }", "16 16 16")]
    [InlineData("#p { font-size: 20px } #t { font-size: 1.5em; font-family: monospace }", "20 30 30")]
    [InlineData("#p { font-size: 20px } #t { font: inherit; font-family: monospace }", "20 20 20")]
    [InlineData("#t { font: 20px monospace } #c { font-size: 2em; font-family: serif }", "16 20 40")]
    [InlineData("#t { font-size: 1.5rem; font-family: monospace }", "16 24 24")]
    [InlineData("#t { font-size: 2vw; font-family: monospace }", "16 20 20")]
    // An em makes a length of it if it is calculated.
    [InlineData("#t { font-size: calc(1em * 1.5); font-family: monospace }", "16 24 24")]
    [InlineData("#t { --n: 1.5; font-size: calc(var(--n) * 1em) } #c { font-family: monospace }", "16 24 24")]
    [InlineData("html { font-family: monospace } #t { font-size: calc(1em * 2); font-family: serif }", "13 26 26")]
    public void A_Length_Is_The_Same_In_Every_Font(string sheet, string expected) => AssertSizes(expected, sheet);

    /// <summary>Pages write <c>monospace, monospace</c> to have text in the usual size.</summary>
    [Theory]
    [InlineData("#t { font-family: MonoSpace }", "16 13 13")]
    [InlineData("#t { --f: monospace; font-family: var(--f) }", "16 13 13")]
    [InlineData("#t { font-family: monospace, monospace }", "16 16 16")]
    [InlineData("#t { font-family: monospace, serif }", "16 16 16")]
    [InlineData("#t { font-family: Courier, monospace }", "16 16 16")]
    [InlineData("#t { font-family: 'monospace' }", "16 16 16")]
    [InlineData("#t { font-family: ui-monospace }", "16 16 16")]
    public void It_Is_Smaller_Only_In_The_Generic_Family_Alone(string sheet, string expected) => AssertSizes(expected, sheet);

    /// <summary>
    /// The renderer inherits by itself, and makes a keyword smaller. So it gets a size in px, or one that nobody declares,
    /// only where it would have another one. Null is none.
    /// </summary>
    [Theory]
    [InlineData("#t { font-family: monospace }", null)]
    [InlineData("#p { font-size: small } #t { font-family: monospace }", null)]
    [InlineData("#p { font-size: 20px } #t { font-family: monospace }", null)]
    [InlineData("#p { font-size: 1.5em } #t { font-family: serif }", null)]
    [InlineData("#p { font: 1.5em monospace } #t { font-family: monospace }", null)]
    [InlineData("#p { all: unset } #t { font-family: monospace }", null)]
    [InlineData("#p { font-size: 1.5em } #t { font-family: monospace }", "19.5px")]
    [InlineData("#p { font: 1.5em monospace } #t { font-family: serif }", "24px")]
    [InlineData("#t { font-size: medium; font-family: monospace }", "medium")]
    [InlineData("#p { font-size: small } #t { font-size: inherit; font-family: monospace }", "small")]
    [InlineData("#t { font-size: 1.5em }", "1.5em")]
    [InlineData("#t { font-size: 1.5em; font-family: serif }", "1.5em")]
    [InlineData("html { font-family: monospace } #t { font-size: 1.5em }", "1.5em")]
    [InlineData("html { font-family: monospace } #t { font-size: 2rem }", "2rem")]
    [InlineData("#t { font-size: calc(1em * 1.5); font-family: monospace }", "1.5em")]
    [InlineData("#t { font-size: 1.5em; font-family: monospace }", "19.5px")]
    [InlineData("#t { font-size: initial }", "16px")]
    [InlineData("#t { font-size: inherit }", "16px")]
    [InlineData("html { font-family: monospace } #t { font-size: initial }", "13px")]
    [InlineData("html { font-family: monospace } #t { font-size: inherit }", "13px")]
    public void The_Renderer_Gets_What_It_Would_Not_Have_By_Itself(string sheet, string? expected)
    {
        var (engine, elements) = Page(sheet);

        Assert.Equal(expected, engine.GetCascadedStyle(elements[3]).GetValueOrDefault("font-size"));
    }

    /// <summary>The engine does not know the size that the renderer has from an attribute.</summary>
    [Fact]
    public void The_Renderer_Keeps_The_Size_Of_An_Attribute()
    {
        var (engine, elements) = Page("#t { font-family: monospace; text-indent: 1em }", parentName: "font");
        Assert.Equal("13px", engine.GetCascadedStyle(elements[3])["text-indent"]);

        elements[2].SetAttribute("size", "5");
        Assert.DoesNotContain("font-size", engine.GetCascadedStyle(elements[3]).Keys);
        Assert.Equal("1em", engine.GetCascadedStyle(elements[3])["text-indent"]);
    }

    /// <summary>An <c>attr()</c> that finds nothing leaves no size to inherit. The initial one counts then.</summary>
    [Fact]
    public void A_Child_Has_The_Initial_Size_If_Its_Parent_Has_None()
    {
        var (engine, elements) = Page("#p { font-size: attr(data-size type(<length>)) } #t { line-height: 1.5em } #c { font-size: 2em }");

        Assert.Equal("16px", engine.GetComputedStyle(elements[3]).GetPropertyValue("font-size"));
        Assert.Equal("24px", engine.GetComputedStyle(elements[3]).GetPropertyValue("line-height"));
        Assert.Equal("32px", engine.GetComputedStyle(elements[4]).GetPropertyValue("font-size"));
    }

    [Theory]
    [InlineData("#t { font-size: 1.5em } #t::before { font-family: monospace }", "19.5px")]
    [InlineData("#t::before { font: 1.5em monospace }", "19.5px")]
    [InlineData("#t { font-family: monospace } #t::before { font-size: 2em; font-family: serif }", "32px")]
    [InlineData("html { font-family: monospace } #t::before { font-size: initial }", "13px")]
    public void A_Pseudo_Element_Inherits_It_Alike(string sheet, string expected)
    {
        var (engine, elements) = Page(sheet);

        Assert.Equal(expected, engine.GetComputedStyle(elements[3], pseudoElement: "::before").GetPropertyValue("font-size"));
        Assert.Equal(expected, engine.GetCascadedStyle(elements[3], "::before")["font-size"]);
    }

    [Fact]
    public void A_Change_Of_The_Font_Of_The_Root_Is_Seen()
    {
        var (engine, elements) = Page("#t { font-size: 2rem } #c { font: initial; font-family: monospace }");
        AssertSizes("16 32 13", engine, elements);

        elements[0].SetAttribute("style", "font-family: monospace");
        AssertSizes("13 26 13", engine, elements);

        elements[0].SetAttribute("style", "font-family: monospace, monospace");
        AssertSizes("16 32 13", engine, elements);
    }

    private static void AssertSizes(string expected, string sheet)
    {
        var (engine, elements) = Page(sheet + " * { text-indent: 1em !important }");
        AssertSizes(expected, engine, elements);

        // An em is of the same size.
        Assert.Equal(expected, Sizes(elements, element => Px(engine.GetComputedStyle(element).GetPropertyValue("text-indent"))));
        Assert.Equal(expected, Sizes(elements, element => Px(engine.GetCascadedStyle(element)["text-indent"])));
    }

    /// <summary>Asserts that a script gets the <paramref name="expected"/> sizes, and that the renderer comes to them.</summary>
    private static void AssertSizes(string expected, CssStyleEngine engine, DomElement[] elements)
    {
        Assert.Equal(expected, Sizes(elements, element => Computed(engine.GetComputedStyle(element).GetPropertyValue)));
        Assert.Equal(expected, Sizes(elements, element => Computed(engine.GetSparseComputedStyle(element).GetValueOrDefault)));

        var rendered = Rendered(engine, elements);
        Assert.Equal(expected, Sizes(elements, element => rendered[element]));

        // The computed style leaves a keyword as it is written.
        static double Computed(Func<string, string?> style) =>
            KeywordPx(style("font-size")!, style("font-family")!) ?? Px(style("font-size")!);
    }

    private static string Sizes(DomElement[] elements, Func<DomElement, double> size) =>
        string.Join(' ', elements[2..].Select(element => FormattableString.Invariant($"{size(element):0.####}")));

    /// <summary>
    /// The font sizes that a renderer has with the cascade. An element without one inherits the text of its parent: a
    /// keyword, which is sized by the font of each element, or a length, which is not.
    /// </summary>
    private static Dictionary<DomElement, double> Rendered(CssStyleEngine engine, DomElement[] elements)
    {
        var sizes = new Dictionary<DomElement, double>();
        var (text, family, size) = ("medium", "serif", 16.0);
        foreach (var element in elements)
        {
            var style = engine.GetCascadedStyle(element, includeInlineStyle: true);
            family = style.GetValueOrDefault("font-family", family);
            var parentSize = size;
            text = style.GetValueOrDefault("font-size", text);
            if (KeywordPx(text, family) is { } keyword)
            {
                size = keyword;
            }
            else
            {
                size = text == "larger" ? parentSize * 1.2
                    : CssValueParser.TryParseNumeric(text, out var number) ? number.Number * number.Unit switch
                    {
                        CssUnit.Px => 1,
                        CssUnit.Em => parentSize,
                        CssUnit.Percent => parentSize / 100,
                        CssUnit.Rem => sizes.TryGetValue(elements[0], out var root) ? root : 16,
                        CssUnit.Vw => 10,
                        _ => throw new NotSupportedException(text),
                    }
                    : throw new NotSupportedException(text);
                text = FormattableString.Invariant($"{size}px");
            }

            sizes[element] = size;
        }

        return sizes;
    }

    /// <summary>The size of a keyword that these tests use, or null for another value.</summary>
    private static double? KeywordPx(string size, string family)
    {
        var isMonospace = family.Equals("monospace", StringComparison.OrdinalIgnoreCase);
        return size switch
        {
            "medium" => isMonospace ? 13 : 16,
            "small" => isMonospace ? 12 : 13,
            "xx-small" => 9,
            _ => null,
        };
    }

    private static double Px(string length) =>
        CssValueParser.TryParseNumeric(length, out var number) && number.Unit == CssUnit.Px ? number.Number : double.NaN;

    /// <summary>The elements are html, body, #p, #t and #c, each in the one before it.</summary>
    private static (CssStyleEngine Engine, DomElement[] Elements) Page(string sheet, string parentName = "section")
    {
        var document = new DomDocument();
        DomNode parent = document;
        var elements = new List<DomElement>();
        foreach (var (name, id) in new[] { ("html", ""), ("body", ""), (parentName, "p"), ("div", "t"), ("b", "c") })
        {
            var element = document.CreateElement(name);
            element.Id = id;
            parent.AppendChild(element);
            elements.Add(element);
            parent = element;
        }

        var engine = new CssStyleEngine();
        engine.AddStyleSheet(new CssParser().ParseStyleSheet(sheet));
        engine.UpdateEnvironment(new CssEnvironment(1000, 800));
        return (engine, [.. elements]);
    }
}
