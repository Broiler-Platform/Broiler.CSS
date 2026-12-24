using System.Text.RegularExpressions;
using Broiler.Dom;

namespace Broiler.CSS.Dom.Tests;

/// <summary>
/// Which of several <c>@property</c> rules for one property counts: the one that would win as a style rule. Its
/// origin decides first, then its cascade layer (CSS Cascade 5 §6.4), and between equals the last one counts.
/// <para>
/// REGRESSION GUARD: the last one counted, whatever layer it was in.
/// </para>
/// </summary>
/// <remarks>
/// In the sheets, <c>P(n)</c> stands for a rule that gives <c>--r</c> the initial value n, and <c>X</c> for one that
/// is ignored for its initial value. The expected values are the ones Chromium 159 computes, but for the user agent's
/// rules, which cannot be tried there.
/// </remarks>
public sealed class CssStyleEnginePropertyLayerTests
{
    // What `var(--r, 7)` is if no rule registers the property.
    private const string Unregistered = "7";

    private static CssStyleSheet Parse(string css, string? imported = null)
    {
        var sheet = new CssParser().ParseStyleSheet(Expand(css));
        return CssImportResolver.ResolveImports(sheet, new SingleSheetLoader(imported is null ? null : Expand(imported)));

        static string Expand(string css) =>
            Regex.Replace(css, @"P\((\d)\)", "@property --r { syntax: \"*\"; inherits: false; initial-value: $1 }")
                .Replace("X", "@property --r { syntax: \"*\"; inherits: true; initial-value: var(--y) }");
    }

    private sealed class SingleSheetLoader(string? css) : ICssStyleSheetLoader
    {
        public string? LoadStyleSheet(string href, string? referrerUrl = null) => css;
    }

    /// <summary>A <c>p</c> with this <paramref name="style"/>, in a <c>div</c> with <paramref name="parentStyle"/>.</summary>
    private static DomElement Paragraph(string style = "--b: var(--r, 7)", string parentStyle = "")
    {
        var document = new DomDocument();
        var html = document.CreateElement("html");
        document.AppendChild(html);
        var div = document.CreateElement("div");
        div.SetAttribute("style", parentStyle);
        html.AppendChild(div);
        var paragraph = document.CreateElement("p");
        paragraph.SetAttribute("style", style);
        div.AppendChild(paragraph);
        return paragraph;
    }

    private static string ValueIn(CssStyleEngine engine, DomElement paragraph) =>
        engine.GetComputedStyle(paragraph).GetPropertyValue("--b");

    /// <summary>
    /// Asserts what <c>var(--r, 7)</c> is with the <paramref name="sheets"/>, by the rule index and by the linear scan,
    /// and that whether the sheets come with their document or without a tree.
    /// </summary>
    private static void AssertValue(string expected, params CssStyleSheet[] sheets)
    {
        foreach (var useRuleIndex in new[] { true, false })
        {
            foreach (var withDocument in new[] { false, true })
            {
                var paragraph = Paragraph();
                var engine = new CssStyleEngine { UseRuleIndex = useRuleIndex };
                foreach (var sheet in sheets)
                {
                    if (withDocument)
                        engine.AddStyleSheet(sheet, paragraph.OwnerDocument);
                    else
                        engine.AddStyleSheet(sheet);
                }

                Assert.Equal((useRuleIndex, withDocument, expected), (useRuleIndex, withDocument, ValueIn(engine, paragraph)));
            }
        }
    }

    [Theory]
    // One outside of any layer wins over one in a layer, and one in a later layer over one in an earlier layer.
    [InlineData("1", "P(1) @layer l { P(2) }")]
    [InlineData("1", "P(1) @media all { @layer l { P(2) } }")]
    [InlineData("1", "P(1) @layer l { @media all { P(2) } }")]
    [InlineData("1", "P(1) @layer { P(2) }")]
    [InlineData("1", "@layer a, b; @layer b { P(1) } @layer a { P(2) }")]
    [InlineData("1", "@layer l { a { b: c } } @layer m { P(1) } @layer l { P(2) }")]
    [InlineData("1", "@layer a { } @layer { P(1) } @layer a { P(2) }")]
    [InlineData("2", "@layer a, b, c; @layer b { P(1) } @layer c { P(2) } @layer a { P(3) }")]
    [InlineData("2", "@layer a { P(1) } @layer b { P(2) }")]
    [InlineData("2", "@layer l { P(1) } P(2)")]
    // The layers in a layer are below its own rules.
    [InlineData("1", "@layer a { P(1) @layer b { P(2) } }")]
    [InlineData("1", "@layer { P(1) @layer { P(2) } }")]
    [InlineData("1", "@layer a { P(1) } @layer a.b { P(2) }")]
    [InlineData("2", "@layer a.b { P(1) } @layer a { P(2) }")]
    [InlineData("1", "@layer a.x, b, a.y; @layer b { P(1) } @layer a.y { P(2) }")]
    // Of two in one layer, or in none, the later one counts, and so it does in two layers without a name.
    [InlineData("2", "@layer l { P(1) } @layer l { P(2) }")]
    [InlineData("2", "@layer a { @layer b { P(1) } } @layer a.b { P(2) }")]
    [InlineData("2", "@layer { P(1) } @layer { P(2) }")]
    [InlineData("2", "P(1) P(2) @layer l { P(3) }")]
    [InlineData("3", "P(1) @layer l { P(2) } P(3)")]
    // A layer is the same by any spelling of its name, and another one by a name in another case.
    [InlineData("1", @"@layer \61, b; @layer b { P(1) } @layer a { P(2) }")]
    [InlineData("1", "@layer a, A; @layer A { P(1) } @layer a { P(2) }")]
    // A statement or a block with a malformed name is dropped.
    [InlineData("2", "@layer b, 1x, a; @layer a { P(1) } @layer b { P(2) }")]
    [InlineData("1", "@layer l { P(1) } @layer 1x { P(2) }")]
    // A block in a style rule can be the first to name a layer, but not if the style rule is invalid.
    [InlineData("1", "a { @layer b { c: d } } @layer a { P(1) } @layer b { P(2) }")]
    [InlineData("2", "a:nope { @layer b { c: d } } @layer a { P(1) } @layer b { P(2) }")]
    // A statement is not valid there.
    [InlineData("2", "a { @layer b, a; } @layer a { P(1) } @layer b { P(2) }")]
    public void The_Layer_Decides_Before_The_Order(string expected, string css) =>
        AssertValue(expected, Parse(css));

    [Theory]
    [InlineData("1", "P(1)", "@layer l { P(2) }")]
    [InlineData("1", "@layer a, b;", "@layer b { P(1) }", "@layer a { P(2) }")]
    [InlineData("1", "@layer l { a { b: c } }", "@layer m { P(1) }", "@layer l { P(2) }")]
    [InlineData("1", "@layer a { P(1) }", "@layer a { @layer b { P(2) } }")]
    // The statement comes too late.
    [InlineData("2", "@layer b { P(1) }", "@layer a, b;", "@layer a { P(2) }")]
    [InlineData("2", "@layer l { P(1) }", "@layer l { P(2) }")]
    [InlineData("2", "P(1)", "P(2)", "@layer l { P(3) }")]
    public void The_Order_Of_The_Layers_Goes_Across_Sheets(string expected, params string[] sheets) =>
        AssertValue(expected, [.. sheets.Select(css => Parse(css))]);

    // The first one is the imported sheet. Without it, the import does not load.
    [Theory]
    [InlineData("1", "P(2)", "P(1)", "@import url(x.css) layer(l);")]
    [InlineData("1", "P(2)", "P(1)", "@import url(x.css) layer;")]
    [InlineData("1", "P(2)", "@layer a, b; @layer b { P(1) }", "@import url(x.css) layer(a);")]
    [InlineData("1", "P(1)", "@layer a, b; @import url(x.css) layer(b); @layer a { P(2) }")]
    [InlineData("1", "P(1) @layer b { a { c: d } }", "@import url(x.css) layer(a); @layer a.b { P(2) }")]
    [InlineData("2", "P(1)", "@import url(x.css) layer(l); @layer l { P(2) }")]
    // An import without a layer leaves its rules in none.
    [InlineData("1", "P(1)", "@import url(x.css); @layer l { P(2) }")]
    [InlineData("1", "P(1) @layer l { P(2) }", "@import url(x.css);")]
    // It names its layer also without its sheet, but not if its condition is false.
    [InlineData("1", null, "@import url(x.css) layer(b); @layer a { P(1) } @layer b { P(2) }")]
    [InlineData("2", "a { c: d }", "@import url(x.css) layer(b) (width < 0px); @layer a { P(1) } @layer b { P(2) }")]
    [InlineData("2", "a { c: d }", "@import url(x.css) layer(b) supports(nope: 1); @layer a { P(1) } @layer b { P(2) }")]
    public void An_Imported_Rule_Is_In_The_Layer_Of_Its_Import(string expected, string? imported, params string[] sheets) =>
        AssertValue(expected, [.. sheets.Select(css => Parse(css, imported))]);

    // A layer has its place from a group only if the group may apply. If it does, b is below a here, and 1 counts.
    [Theory]
    [InlineData("1", "@media all { * }")]
    [InlineData("2", "@media (width < 0px) { * }")]
    [InlineData("1", "@supports (order: 1) { * }")]
    [InlineData("2", "@supports (nope: 1) { * }")]
    [InlineData("1", "@container (width > 99999px) { * }")]
    [InlineData("2", "@container none (width > 0px) { * }")]
    [InlineData("1", "@scope (.none) { @scope (> .c) { * } }")]
    [InlineData("2", "@scope (> .c) { * }")]
    [InlineData("1", "@starting-style { * }")]
    [InlineData("2", "@layer 1x { * }")]
    public void A_Layer_Has_No_Place_From_A_Group_That_Does_Not_Apply(string expected, string group)
    {
        const string rules = " @layer a { P(1) } @layer b { P(2) }";
        AssertValue(expected, Parse(group.Replace("*", "@layer b, a;") + rules));
        AssertValue(expected, Parse(group.Replace("*", "@layer b { a { c: d } }") + rules));

        // The group that holds the rule itself does not matter if it may apply, and otherwise there is none.
        AssertValue("1", Parse("P(1) " + group.Replace("*", "@layer b { P(2) }")));
    }

    [Fact]
    public void Which_Rule_Counts_Follows_The_Viewport()
    {
        var paragraph = Paragraph();
        var engine = new CssStyleEngine();
        engine.AddStyleSheet(Parse("@media (width < 500px) { @layer b, a; } @layer a { P(1) } @layer b { P(2) }"));

        foreach (var (width, expected) in new[] { (800, "2"), (400, "1"), (800, "2") })
        {
            engine.UpdateEnvironment(new CssEnvironment(width, 600));
            Assert.Equal((width, expected), (width, ValueIn(engine, paragraph)));
        }
    }

    /// <summary>One engine answers for a page on the screen and in print, and each has an order of its own.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Which_Rule_Counts_Is_Up_To_The_Surface(bool printFirst)
    {
        var paragraph = Paragraph();
        var engine = new CssStyleEngine();
        engine.AddStyleSheet(Parse("@media print { @layer b, a; } @layer a { P(1) } @layer b { P(2) }"));

        foreach (var print in new[] { printFirst, !printFirst, printFirst })
        {
            using (print ? CssPagedMedia.Pin(480, 288) : default(IDisposable))
                Assert.Equal((print, print ? "1" : "2"), (print, ValueIn(engine, paragraph)));
        }
    }

    /// <summary>A length without a unit is valid in quirks mode only, and that decides about the <c>@supports</c>.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Which_Rule_Counts_Is_Up_To_The_Document_Mode(bool quirksFirst)
    {
        var paragraph = Paragraph();
        var engine = new CssStyleEngine();
        engine.AddStyleSheet(Parse("@supports (width: 200) { @layer b, a; } @layer a { P(1) } @layer b { P(2) }"));

        var previous = CssDocumentMode.QuirksMode;
        try
        {
            foreach (var quirks in new[] { quirksFirst, !quirksFirst, quirksFirst })
            {
                CssDocumentMode.QuirksMode = quirks;
                Assert.Equal((quirks, quirks ? "1" : "2"), (quirks, ValueIn(engine, paragraph)));
            }
        }
        finally
        {
            CssDocumentMode.QuirksMode = previous;
        }
    }

    [Fact]
    public void Which_Rule_Counts_Follows_The_Sheets()
    {
        var paragraph = Paragraph();
        var engine = new CssStyleEngine();
        Assert.Equal(Unregistered, ValueIn(engine, paragraph));

        foreach (var (css, expected) in new[]
                 {
                     ("@layer a, b; @layer a { P(1) }", "1"), ("@layer b { P(2) }", "2"), ("@layer a { P(3) }", "2"),
                     ("P(4)", "4"), ("@layer c { P(5) }", "4"),
                 })
        {
            engine.AddStyleSheet(Parse(css));
            Assert.Equal((css, expected), (css, ValueIn(engine, paragraph)));
        }

        engine.ClearStyleSheets();
        Assert.Equal(Unregistered, ValueIn(engine, paragraph));
        engine.AddStyleSheet(Parse("@layer b { P(2) } @layer a { P(3) }"));
        Assert.Equal("3", ValueIn(engine, paragraph));
    }

    /// <summary>A rule that is ignored registers nothing, and one in a lower layer counts.</summary>
    [Theory]
    [InlineData("1", "@layer l { P(1) } X")]
    [InlineData("1", "X @layer l { P(1) }")]
    [InlineData("1", "@layer a, b; @layer b { X } @layer a { P(1) }")]
    [InlineData("1", "@layer a, b, c; @layer c { X } @layer b { P(1) } @layer a { P(2) }")]
    [InlineData("1", "@layer a { X @layer b { P(1) } }")]
    [InlineData("1", "@layer l { P(1) X }")]
    [InlineData("1", "P(1) @layer l { X }")]
    [InlineData(Unregistered, "X @layer l { X }")]
    public void A_Rule_That_Is_Ignored_Leaves_One_In_A_Lower_Layer_Alone(string expected, string css) =>
        AssertValue(expected, Parse(css));

    // The rule that counts does so with all it says, and nothing is taken from the other. On the paragraph the value is
    // 8 if the property inherits, 1 or 2 if it has an initial value and does not, and otherwise the fallback of 7.
    [Theory]
    [InlineData("inherits: true; initial-value: 1", "inherits: false; initial-value: 2", "--b: var(--r, 7)", "8")]
    [InlineData("inherits: false; initial-value: 1", "inherits: true; initial-value: 2", "--b: var(--r, 7)", "1")]
    [InlineData("inherits: false", "inherits: false; initial-value: 2", "--b: var(--r, 7)", "7")]
    // A property with the syntax * keeps an invalid value, and one with another syntax has its initial value then.
    [InlineData("inherits: false; initial-value: 1", "syntax: '<integer>'; inherits: false; initial-value: 2", "--r: var(--none); --b: var(--r, 7)", "7")]
    [InlineData("syntax: '<integer>'; inherits: false; initial-value: 1", "inherits: false; initial-value: 2", "--r: var(--none); --b: var(--r, 7)", "1")]
    public void The_Whole_Rule_Counts(string descriptors, string descriptorsInLayer, string style, string expected)
    {
        var paragraph = Paragraph(style, parentStyle: "--r: 8");
        var engine = new CssStyleEngine();
        engine.AddStyleSheet(Parse(
            $"@property --r {{ syntax: '*'; {descriptors} }} @layer l {{ @property --r {{ syntax: '*'; {descriptorsInLayer} }} }}"));

        Assert.Equal(expected, ValueIn(engine, paragraph));
    }

    [Fact]
    public void The_Layers_Decide_For_Each_Property_On_Its_Own()
    {
        var paragraph = Paragraph("--b: var(--r) var(--s) var(--t)");
        var engine = new CssStyleEngine();
        engine.AddStyleSheet(Parse(string.Join(' ', "@layer a, b;",
            "@layer b {", Rule("--r", 1), Rule("--s", 2), "}", "@layer a {", Rule("--s", 3), Rule("--t", 4), "}", Rule("--r", 5))));

        Assert.Equal("5 2 4", ValueIn(engine, paragraph));

        static string Rule(string name, int value) =>
            $"@property {name} {{ syntax: '*'; inherits: false; initial-value: {value} }}";
    }

    // The author's rules win over the user's, and those over the user agent's, whichever sheet comes first and whatever
    // layers they are in. Each origin has its own layers.
    [Theory]
    [InlineData("1", "P(1)", "P(2)", "P(3)")]
    [InlineData("1", "@layer l { P(1) }", "P(2)", "P(3)")]
    [InlineData("2", "", "@layer l { P(2) }", "P(3)")]
    [InlineData("2", "X", "P(2)", "P(3)")]
    [InlineData("3", "", "X", "P(3)")]
    [InlineData("1", "", "@layer a, b; @layer b { P(1) } @layer a { P(2) }", "")]
    [InlineData("1", "", "", "P(1) @layer l { P(2) }")]
    [InlineData("2", "@layer a { P(1) } @layer b { P(2) }", "@layer b, a;", "@layer b, a;")]
    [InlineData("2", "@layer b, a;", "@layer a { P(1) } @layer b { P(2) }", "@layer b, a;")]
    public void The_Origin_Decides_Before_The_Layer(string expected, string author, string user, string userAgent)
    {
        var sheets = new[] { (author, CssOrigin.Author), (user, CssOrigin.User), (userAgent, CssOrigin.UserAgent) };
        foreach (var useRuleIndex in new[] { true, false })
        {
            foreach (var authorFirst in new[] { true, false })
            {
                var paragraph = Paragraph();
                var engine = new CssStyleEngine { UseRuleIndex = useRuleIndex };
                foreach (var (css, origin) in authorFirst ? sheets : [.. sheets.Reverse()])
                    engine.AddStyleSheet(Parse(css), origin);

                Assert.Equal((useRuleIndex, authorFirst, expected), (useRuleIndex, authorFirst, ValueIn(engine, paragraph)));
            }
        }
    }

    /// <summary>The layers of a component are its own, and its <c>@property</c> rules register nothing.</summary>
    [Fact]
    public void The_Layers_Of_A_Component_Are_Not_Those_Of_The_Page()
    {
        foreach (var useRuleIndex in new[] { true, false })
        {
            var paragraph = Paragraph();
            var tree = paragraph.ParentElement!.AttachShadow(DomShadowRootMode.Open);
            var engine = new CssStyleEngine { UseRuleIndex = useRuleIndex };
            engine.AddStyleSheet(Parse("@layer b, a; P(3)"), tree);
            engine.AddStyleSheet(Parse("@layer a { P(1) } @layer b { P(2) }"), paragraph.OwnerDocument);
            engine.AddStyleSheet(Parse("P(4) @layer c { P(5) }"), tree);

            Assert.Equal((useRuleIndex, "2"), (useRuleIndex, ValueIn(engine, paragraph)));
        }
    }

    /// <summary>
    /// The cascade skips a layer in a rule that is not valid. The parser tells every rule in there that it is, and
    /// one that was not parsed may not know.
    /// </summary>
    [Fact]
    public void A_Rule_Does_Not_Count_In_A_Layer_That_Is_In_An_Invalid_Rule()
    {
        var block = new CssAtRule("layer", "l", blockText: string.Empty, declarations: null, Parse("P(1)").Rules, default)
        {
            ParentRule = new CssParentRule("a:nope", null),
        };

        AssertValue(Unregistered, new CssStyleSheet([block], []));
        AssertValue("2", Parse("@layer l { P(2) }"), new CssStyleSheet([block], []));
    }
}
