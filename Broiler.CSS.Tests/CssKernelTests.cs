namespace Broiler.CSS.Tests;

public sealed class CssKernelTests
{
    [Fact]
    public void Parser_Preserves_Rules_AtRules_And_Raw_Values()
    {
        const string css = """
            @charset "utf-8";
            @font-face { font-family: "Phase Zero"; src: url(font.woff2); }
            @media screen {
              .card, #hero:hover { margin: 1px 2px; color: RED !important; }
            }
            """;

        var sheet = new CssParser().ParseStyleSheet(css);

        Assert.Empty(sheet.Diagnostics);
        Assert.Equal(3, sheet.Rules.Count);
        var charset = Assert.IsType<CssAtRule>(sheet.Rules[0]);
        Assert.Equal("charset", charset.Name);
        Assert.False(charset.HasBlock);

        var fontFace = Assert.IsType<CssAtRule>(sheet.Rules[1]);
        Assert.Equal("Phase Zero", fontFace.Declarations!.GetPropertyValue("font-family")!.Trim('"'));
        Assert.Equal("url(font.woff2)", fontFace.Declarations.GetPropertyValue("src"));

        var media = Assert.IsType<CssAtRule>(sheet.Rules[2]);
        var style = Assert.IsType<CssStyleRule>(Assert.Single(media.Rules));
        Assert.Equal([".card", "#hero:hover"], style.Selectors.Selectors.Select(static selector => selector.Text));
        Assert.Equal("1px 2px", style.Declarations.GetPropertyValue("margin"));
        Assert.True(style.Declarations.GetLastDeclaration("color")!.Important);
        Assert.Equal("RED", style.Declarations.GetPropertyValue("color"));
    }

    // A sheet repeats itself: AdminLTE's 7,123 declarations have 626 names and 1,261 values between
    // them. Each declaration kept a name and a value of its own, a quarter of what the sheet took.
    [Fact]
    public void Declarations_Of_A_Sheet_Share_Equal_Names_And_Values()
    {
        var sheet = new CssParser().ParseStyleSheet(
            ".a { COLOR: red; } @media screen { .b { color: red !important; --Color: red; } } .c { color: RED; }");
        var first = Assert.IsType<CssStyleRule>(sheet.Rules[0]).Declarations.Declarations[0];
        var media = Assert.IsType<CssAtRule>(sheet.Rules[1]);
        var nested = Assert.IsType<CssStyleRule>(Assert.Single(media.Rules)).Declarations.Declarations;
        var last = Assert.IsType<CssStyleRule>(sheet.Rules[2]).Declarations.Declarations[0];

        Assert.Same(first.Name, nested[0].Name);
        Assert.Same(first.Value, nested[0].Value);
        Assert.Same(first.Value, nested[1].Value);
        Assert.Same(first.Name, last.Name);

        // What differs is still told apart: importance, a custom property's case and a value's.
        Assert.False(first.Important);
        Assert.True(nested[0].Important);
        Assert.Equal("--Color", nested[1].Name);
        Assert.Equal("red", first.Value.Text);
        Assert.Equal("RED", last.Value.Text);
    }

    [Fact]
    public void Declaration_Parser_Recovers_And_Last_Declaration_Wins()
    {
        var declarations = new CssParser().ParseDeclarations(
            "color red; color: blue; --Token: 12px; background-image: url(data:image/png;base64,AAAA); color: red !important");

        Assert.Equal(4, declarations.Declarations.Count);
        Assert.Equal("red", declarations.GetPropertyValue("color"));
        Assert.True(declarations.GetLastDeclaration("color")!.Important);
        Assert.Equal("12px", declarations.GetPropertyValue("--Token"));
        Assert.Equal("url(data:image/png;base64,AAAA)", declarations.GetPropertyValue("background-image"));
    }

    // CSS Variables 1 §2: a custom property may be empty, and no other property may.
    [Theory]
    [InlineData("--x:;", false)]
    [InlineData("--x: ;", false)]
    [InlineData("--x: /* nothing */;", false)]
    [InlineData("--x:", false)]
    [InlineData("--x: !important;", true)]
    public void Parser_Keeps_An_Empty_Custom_Property(string declaration, bool important)
    {
        var sheet = new CssParser().ParseStyleSheet($"p {{ width: 1px; {declaration} }}");
        var declarations = Assert.IsType<CssStyleRule>(Assert.Single(sheet.Rules)).Declarations;

        Assert.Empty(sheet.Diagnostics);
        Assert.Equal(2, declarations.Declarations.Count);

        // As it is parsed, and as it reads back once it has been written out.
        foreach (var block in new[] { declarations, new CssParser().ParseDeclarations(CssSerializer.Serialize(declarations)) })
        {
            Assert.Equal("", block.GetPropertyValue("--x"));
            Assert.Equal(important, block.GetLastDeclaration("--x")!.Important);
        }
    }

    [Theory]
    [InlineData("color:;")]
    [InlineData("color: !important;")]
    [InlineData("--x;")]
    [InlineData("--x: !x;")]
    public void Parser_Drops_Any_Other_Declaration_Without_A_Value(string declaration)
    {
        var sheet = new CssParser().ParseStyleSheet($"p {{ width: 1px; {declaration} }}");

        Assert.Single(sheet.Diagnostics);
        Assert.Equal("width", Assert.Single(Assert.IsType<CssStyleRule>(Assert.Single(sheet.Rules)).Declarations.Declarations).Name);
    }

    [Theory]
    [InlineData("#host > p.item[data-state='active']:first-child", 1, 3, 1)]
    [InlineData(":is(.card, #featured)", 1, 0, 0)]
    [InlineData(":where(#featured, .card)", 0, 0, 0)]
    [InlineData("p:nth-child(2 of #featured, .card)", 1, 1, 1)]
    public void Selector_Specificity_Handles_Level_Four_Functions(
        string selector,
        int ids,
        int classes,
        int types)
    {
        Assert.Equal(
            new CssSpecificity(ids, classes, types),
            CssSelectorParser.CalculateSpecificity(selector));
    }

    /// <summary>
    /// <c>:is()</c> drops a selector that names a pseudo-element, in either spelling, and what it drops has
    /// no weight. Two colons in a value and an escaped colon in a name do not name one, and one that follows
    /// the <c>:is()</c> weighs what a type selector does.
    /// </summary>
    [Theory]
    [InlineData(":is(.card, #featured::before)", 0, 1, 0)]
    [InlineData(":is(.card, #featured:after)", 0, 1, 0)]
    [InlineData(":is(.card, #featured::before:hover)", 0, 1, 0)]
    [InlineData(":is(:is(p, #featured::before), p)", 0, 0, 1)]
    [InlineData(":is(p, #featured:not(::before))", 0, 0, 1)]
    [InlineData(":is(p, #featured:nth-child(1 of :before))", 0, 0, 1)]
    [InlineData(":is(p, #featured:host(::before))", 0, 0, 1)]
    [InlineData(":is(p, #featured:not(:is(::before)))", 1, 0, 0)]
    [InlineData("p:not(:is(#featured::before))", 0, 0, 1)]
    [InlineData(":is(p, [title='::x'])", 0, 1, 0)]
    [InlineData(@":is(p, .x\:before)", 0, 1, 0)]
    [InlineData(":is(.card, #featured)::before", 1, 0, 1)]
    public void A_Selector_That_Is_Drops_Has_No_Specificity(
        string selector,
        int ids,
        int classes,
        int types)
    {
        Assert.Equal(
            new CssSpecificity(ids, classes, types),
            CssSelectorParser.CalculateSpecificity(selector));
    }

    [Theory]
    [InlineData("12px", CssUnit.Px)]
    [InlineData("25%", CssUnit.Percent)]
    [InlineData("-1.5rem", CssUnit.Rem)]
    [InlineData("500ms", CssUnit.Ms)]
    public void Value_Parser_Recognizes_Numeric_Units(
        string source,
        CssUnit unit)
    {
        var value = CssValueParser.Parse(source);

        // A recognised numeric value carries its parsed magnitude and unit; the
        // unit alone distinguishes number (None) / percentage (Percent) /
        // dimension (any other unit), so it fully captures the value's kind.
        Assert.NotNull(value.Numeric);
        Assert.Equal(unit, value.Numeric!.Value.Unit);
    }

    [Theory]
    [InlineData(" red ", "red")]
    [InlineData("#123", "#123")]
    [InlineData("#12e4f6", "#12e4f6")]
    [InlineData("rgb(1, 2, 3)", "rgb(1, 2, 3)")]
    [InlineData("\"10px\"", "\"10px\"")]
    [InlineData("url(10px)", "url(10px)")]
    [InlineData("calc(10px)", "calc(10px)")]
    [InlineData("--10px", "--10px")]
    [InlineData("10px 20px", "10px 20px")]
    [InlineData("  ", "")]
    [InlineData(null, "")]
    public void Value_Parser_Keeps_Anything_But_A_Number_As_Text(string? source, string text)
    {
        var value = CssValueParser.Parse(source);

        Assert.Equal(text, value.Text);
        Assert.Null(value.Numeric);
    }

    [Theory]
    [InlineData("#0f08", 0, 255, 0, 136)]
    [InlineData("rgba(255, 0, 0, 0.5)", 255, 0, 0, 128)]
    [InlineData("hsl(120, 100%, 50%)", 0, 255, 0, 255)]
    [InlineData("transparent", 0, 0, 0, 0)]
    public void Value_Parser_Recognizes_Colors(
        string source,
        byte red,
        byte green,
        byte blue,
        byte alpha)
    {
        Assert.True(CssValueParser.TryParseColor(source, out var color));
        Assert.Equal(new CssColor(red, green, blue, alpha), color);
    }

    [Fact]
    public void Serialization_Is_Deterministic_And_RoundTrips()
    {
        const string source = """
            .card,#hero { color: RED!important; margin: 1px 2px; }
            @supports (display: grid) { .grid { display: grid; } }
            """;
        var parser = new CssParser();
        var first = CssSerializer.Serialize(parser.ParseStyleSheet(source));
        var second = CssSerializer.Serialize(parser.ParseStyleSheet(first));

        Assert.Equal(first, second);
        Assert.Contains(".card, #hero", first, StringComparison.Ordinal);
        Assert.Contains("color: RED !important;", first, StringComparison.Ordinal);
    }

    [Fact]
    public void Individual_Rules_And_Declaration_Blocks_Can_Be_Serialized()
    {
        var parser = new CssParser();
        var rule = Assert.Single(parser.ParseStyleSheet(".card { color: red !important; }").Rules);
        var styleRule = Assert.IsType<CssStyleRule>(rule);

        Assert.Equal(
            ".card {\n  color: red !important;\n}",
            CssSerializer.Serialize(rule).ReplaceLineEndings("\n"));
        Assert.Equal(
            "color: red !important;\n",
            CssSerializer.Serialize(styleRule.Declarations).ReplaceLineEndings("\n"));
    }

    [Fact]
    public void Parser_Reports_Unterminated_And_Malformed_Input()
    {
        var sheet = new CssParser().ParseStyleSheet(
            ".valid { color: red; broken declaration; } .unterminated { width: 10px");

        Assert.Contains(sheet.Diagnostics, static diagnostic => diagnostic.Code == "CSS2001");
        Assert.Contains(sheet.Diagnostics, static diagnostic => diagnostic.Code == "CSS1002");
        Assert.Equal(2, sheet.Rules.Count);
    }

    [Fact]
    public void Unclosed_Parenthesis_In_Value_Swallows_Following_Braces_Until_Matched()
    {
        // CSS Syntax "consume a simple block": a } that sits inside an unclosed
        // ( … ) is a stray token, not the end of the rule's block.  #a's
        // unclosed "x(y" therefore extends its block across the intervening
        // "body { … }" (its braces are consumed as part of the ( … ) block)
        // until the ) is matched — so no standalone body/background:red rule
        // survives.  Regression for WPT
        // css/CSS2/fonts/font-family-invalid-characters-002 and -004.
        var sheet = new CssParser().ParseStyleSheet(
            "#a { font-family: x(y; } body { background: red; }) }\n#b { color: green; }");

        var styleRules = sheet.Rules.OfType<CssStyleRule>().ToList();
        Assert.Equal(2, styleRules.Count);
        Assert.Equal("#a", Assert.Single(styleRules[0].Selectors.Selectors).Text);
        Assert.Equal("#b", Assert.Single(styleRules[1].Selectors.Selectors).Text);
        Assert.Equal("green", styleRules[1].Declarations.GetPropertyValue("color"));
        Assert.DoesNotContain(
            styleRules,
            static rule => rule.Selectors.Selectors.Any(static selector => selector.Text == "body"));
    }

    // Skipped, not deleted: the round-trip property it checks — parse, serialise, parse again,
    // and get the same text — is worth keeping, but the corpus it reads has never been in this
    // repository. tests/css/phase0/css-engine-differential-corpus.json appears in no commit on
    // any branch, so the test threw DirectoryNotFoundException on every run there has ever been,
    // and it did so from FindCorpusPath before reaching a single assertion.
    //
    // A declared skip rather than an early return, because the two report differently and only
    // one of them is true: an early return would show green, claiming a corpus was checked when
    // none exists. Committing the corpus is what retires this — delete the Skip then. xunit
    // 2.5.3 has no conditional skip, so it cannot be made to depend on the file being present.
    [Fact(Skip = "Corpus tests/css/phase0/css-engine-differential-corpus.json is not in this repository.")]
    public void Phase_Zero_Corpus_Parses_And_Serializes_Stably()
    {
        var corpusPath = FindCorpusPath();
        var json = System.Text.Json.JsonDocument.Parse(File.ReadAllText(corpusPath));
        var parser = new CssParser();

        foreach (var item in json.RootElement.EnumerateArray())
        {
            var css = item.GetProperty("css").GetString();
            var first = parser.ParseStyleSheet(css);
            var serialized = CssSerializer.Serialize(first);
            var second = parser.ParseStyleSheet(serialized);

            Assert.NotEmpty(first.Rules);
            Assert.Equal(serialized, CssSerializer.Serialize(second));
        }
    }

    private static string FindCorpusPath()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            var corpus = Path.Combine(
                directory.FullName,
                "tests",
                "css",
                "phase0",
                "css-engine-differential-corpus.json");
            if (File.Exists(corpus))
                return corpus;
            directory = directory.Parent;
        }
        throw new DirectoryNotFoundException("Could not locate the CSS Phase 0 corpus.");
    }

    [Fact]
    public void Parser_Allows_Valid_Leading_Imports_And_Layer_Statements()
    {
        const string css = """
            @charset "utf-8";
            @layer reset, base;
            @import url(a.css);
            @import url(b.css) layer(base);
            p { color: red; }
            """;

        var sheet = new CssParser().ParseStyleSheet(css);
        Assert.Empty(sheet.Diagnostics);
        Assert.Equal(5, sheet.Rules.Count);
        Assert.Equal("charset", ((CssAtRule)sheet.Rules[0]).Name);
        Assert.Equal("layer", ((CssAtRule)sheet.Rules[1]).Name);
        Assert.Equal("import", ((CssAtRule)sheet.Rules[2]).Name);
        Assert.Equal("import", ((CssAtRule)sheet.Rules[3]).Name);
        Assert.IsType<CssStyleRule>(sheet.Rules[4]);
    }

    [Theory]
    [InlineData("p { color: red; } @import url(b.css);", 1)]
    [InlineData("@media screen { p { color: red; } } @import url(b.css);", 1)]
    [InlineData("@layer foo { p { color: red; } } @import url(b.css);", 1)]
    [InlineData("@namespace svg url(http://www.w3.org/2000/svg); @import url(b.css);", 1)]
    [InlineData("@import url(a.css); @layer reset; @import url(b.css);", 2)]
    [InlineData("@import url(a.css) { p { color: red; } }", 0)]
    public void Parser_Diagnoses_And_Ignores_Misplaced_Import_Rules(string css, int expectedValidRules)
    {
        var sheet = new CssParser().ParseStyleSheet(css);
        Assert.Single(sheet.Diagnostics);
        Assert.Equal("CSS1005", sheet.Diagnostics[0].Code);
        Assert.Equal(CssDiagnosticSeverity.Warning, sheet.Diagnostics[0].Severity);
        Assert.Equal(expectedValidRules, sheet.Rules.Count);
    }

    [Fact]
    public void Parser_Diagnoses_And_Ignores_Nested_Import_Inside_Style_Rule()
    {
        const string css = """
            div {
                @import url(nested.css);
                color: blue;
            }
            """;

        var sheet = new CssParser().ParseStyleSheet(css);
        Assert.Single(sheet.Diagnostics);
        Assert.Equal("CSS1005", sheet.Diagnostics[0].Code);
        var styleRule = Assert.IsType<CssStyleRule>(Assert.Single(sheet.Rules));
        Assert.Equal("blue", styleRule.Declarations.GetPropertyValue("color"));
    }

    /// <summary>
    /// An escaped ampersand is part of a class name, as in Tailwind's <c>.\[\&amp;\>p\]\:mt-0</c>, and an
    /// escaped quote opens no string. The first was replaced by the parent, and the second hid the
    /// nesting selector after it.
    /// </summary>
    [Theory]
    [InlineData(@".\[\&\]\:c", @".p .\[\&\]\:c")]
    [InlineData(@"&.\[\&\]\:c", @".p.\[\&\]\:c")]
    [InlineData(@".content-\[\'\] &", @".content-\[\'\] .p")]
    [InlineData(@"[title=""&""] &", @"[title=""&""] .p")]
    public void Nested_Selector_Keeps_Escaped_Characters(string nested, string expected)
    {
        var sheet = new CssParser().ParseStyleSheet(".p { " + nested + " { color: red; } }");

        var rule = Assert.IsType<CssStyleRule>(sheet.Rules[^1]);
        Assert.Equal(expected, Assert.Single(rule.Selectors.Selectors).Text);
    }

    /// <summary>
    /// <c>&amp;</c> cannot stand for a pseudo-element, just as <c>:is()</c> cannot (CSS Nesting 1). Put in
    /// its place as it is, a parent that names one made it a pseudo-element of the nested selector. One in an
    /// argument that drops it, or in a value, is none of the parent's.
    /// </summary>
    [Theory]
    [InlineData("p::before", ".dark &", ".dark :is(p::before)")]
    [InlineData("p:before", "&.x", ":is(p:before).x")]
    [InlineData("p:After", ".dark &", ".dark :is(p:After)")]
    [InlineData("p::before", "b", ":is(p::before) b")]
    [InlineData("p::part(label)", "&:hover", ":is(p::part(label)):hover")]
    [InlineData("p", "&::before", "p::before")]
    [InlineData("p:is(::before, .y)", "&.x", "p:is(::before, .y).x")]
    [InlineData("p[title=\"::before\"]", "&.x", "p[title=\"::before\"].x")]
    public void Nested_Selector_Takes_Over_No_Pseudo_Element_Of_Its_Parent(string parent, string nested, string expected)
    {
        var sheet = new CssParser().ParseStyleSheet(parent + " { " + nested + " { color: red; } }");

        var rule = Assert.IsType<CssStyleRule>(sheet.Rules[^1]);
        Assert.Equal(expected, Assert.Single(rule.Selectors.Selectors).Text);
    }

    /// <summary>
    /// A conditional group nested in a style rule may hold declarations itself, which were dropped, 6,684
    /// blocks of them in the style sheets of daisyUI. Each run of declarations is a rule for what the style
    /// rule matches, at the place it is written in (CSS Nesting 1, "nested declarations rule"). Those after a
    /// nested rule used to come before it.
    /// </summary>
    [Theory]
    [InlineData(".a { @media all { top: 0 } }", ".a { } @media all { .a { top: 0; } }")]
    [InlineData(".a { @supports (top: 0) { top: 0; left: 0; } }", ".a { } @supports (top: 0) { .a { top: 0; left: 0; } }")]
    [InlineData(".a { @layer l { top: 0 } @starting-style { top: 1px } }", ".a { } @layer l { .a { top: 0; } } @starting-style { .a { top: 1px; } }")]
    [InlineData(".a { @media all { @container (width > 0) { top: 0 } } }", ".a { } @media all { @container (width > 0) { .a { top: 0; } } }")]
    [InlineData(".a { &:hover { @media all { top: 0 } } }", ".a { } .a:hover { } @media all { .a:hover { top: 0; } }")]
    [InlineData(".a { @media all { top: 0; &.b { top: 1px } top: 2px } }", ".a { } @media all { .a { top: 0; } .a.b { top: 1px; } .a { top: 2px; } }")]
    [InlineData(".a { top: 0; .b { top: 1px } top: 2px; left: 0 }", ".a { top: 0; } .a .b { top: 1px; } .a { top: 2px; left: 0; }")]
    [InlineData(".a { top: 0; @media all { top: 1px } top: 2px }", ".a { top: 0; } @media all { .a { top: 1px; } } .a { top: 2px; }")]
    // The selector is the style rule's own. `&` would be :is(.a::before, #b), which matches no pseudo-element.
    [InlineData(".a::before, #b { @media all { top: 0 } }", ".a::before, #b { } @media all { .a::before, #b { top: 0; } }")]
    // A stray semicolon ends no rule here, and does not cost the next one either.
    [InlineData(".a { @media all { ; .b { top: 0 } ; top: 1px } }", ".a { } @media all { .a .b { top: 0; } .a { top: 1px; } }")]
    public void Declarations_In_A_Nested_Block_Are_Rules_In_Their_Place(string css, string expected)
    {
        var sheet = new CssParser().ParseStyleSheet(css);

        Assert.Empty(sheet.Diagnostics);
        Assert.Equal(expected, OnOneLine(sheet));
    }

    /// <summary>
    /// Only a style rule brings declarations into a group. At the top level one makes the rule after it
    /// invalid, and in <c>@scope</c> they are not for what the style rule matches.
    /// </summary>
    [Theory]
    [InlineData("@media all { top: 0; .a { top: 1px } .b { top: 2px } }", "@media all { .b { top: 2px; } }")]
    [InlineData(".a { @scope (.b) { top: 0 } }", ".a { } @scope (.b) { top: 0 }")]
    public void Declarations_In_Other_Groups_Are_No_Rules(string css, string expected)
    {
        var sheet = new CssParser().ParseStyleSheet(css);

        Assert.Equal("CSS1001", Assert.Single(sheet.Diagnostics).Code);
        Assert.Equal(expected, OnOneLine(sheet));
    }

    [Fact]
    public void The_Range_Of_Nested_Declarations_Is_Their_Own()
    {
        const string css = ".a { top: 0; @media all { /**/ left: 0; right: 0 } .b { top: 0 } bottom: 0; ; top: 1px; }";

        var rules = new CssParser().ParseStyleSheet(css).Rules
            .SelectMany(static rule => rule is CssAtRule group ? group.Rules : [rule])
            .Cast<CssStyleRule>();

        Assert.Equal(
            [css, "left: 0; right: 0", ".b { top: 0 }", "bottom: 0; ; top: 1px"],
            rules.Select(static rule => css.Substring(rule.Range.Start, rule.Range.Length)));
    }

    private static string OnOneLine(CssStyleSheet sheet) =>
        string.Join(' ', CssSerializer.Serialize(sheet).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
}
