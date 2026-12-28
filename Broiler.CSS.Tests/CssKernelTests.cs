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
    [InlineData(":nth-child(1 of\n#a.b)", 1, 2, 0)]
    [InlineData(":nth-child(1 of.b)", 0, 2, 0)]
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
    /// <c>::slotted()</c> weighs what a pseudo-element does and <c>:host()</c> what a pseudo-class does, and
    /// both what their argument does as well (CSS Scoping 1 §3.2).
    /// </summary>
    [Theory]
    [InlineData("::slotted(p)", 0, 0, 2)]
    [InlineData("::slotted(*)", 0, 0, 1)]
    [InlineData("slot.wide::slotted(p.note#x)", 1, 2, 3)]
    [InlineData("::slotted(:is(p, #x))::before", 1, 0, 2)]
    [InlineData(":host", 0, 1, 0)]
    [InlineData(":host(.wide)", 0, 2, 0)]
    [InlineData(":host(x-tabs#x) ::slotted(p)", 1, 1, 3)]
    [InlineData(":host-context(.dark)", 0, 2, 0)]
    [InlineData("::part(label)", 0, 0, 1)]
    public void Slotted_And_Host_Add_The_Weight_Of_Their_Argument(string selector, int ids, int classes, int types) =>
        Assert.Equal(new CssSpecificity(ids, classes, types), CssSelectorParser.CalculateSpecificity(selector));

    /// <summary>
    /// The rule index files <c>slot.wide::slotted(p)</c> for the p elements it is for, and not for the slot.
    /// </summary>
    [Theory]
    [InlineData("::slotted(p)", CssSelectorKeyKind.Type, "p")]
    [InlineData("slot.wide::slotted(p)", CssSelectorKeyKind.Type, "p")]
    [InlineData("#bar > slot.wide::SLOTTED( p.note )::before", CssSelectorKeyKind.Class, "note")]
    [InlineData("::slotted([slot=tab]#x)", CssSelectorKeyKind.Id, "x")]
    [InlineData("::slotted(*)", CssSelectorKeyKind.Universal, "")]
    [InlineData("slot::slotted(p, b)", CssSelectorKeyKind.Universal, "")]
    [InlineData(":host(.wide)", CssSelectorKeyKind.Universal, "")]
    [InlineData("x-button::part(label)", CssSelectorKeyKind.Universal, "")]
    [InlineData(".bar #x::PART(label):hover", CssSelectorKeyKind.Universal, "")]
    public void A_Slotted_Rule_Is_Keyed_On_What_Is_In_The_Slot(string selector, CssSelectorKeyKind kind, string name)
    {
        var key = CssSelectorParser.GetKey(selector);

        Assert.Equal(kind, key.Kind);
        Assert.Equal(name, key.Name ?? string.Empty);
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

    /// <summary>
    /// The end of the sheet closes every block that is still open: a parse error, but the content counts
    /// (CSS Syntax 3, "consume a simple block"). Each open block used to lose its last character, as if that
    /// were the missing brace: <c>order: 12</c> came out as 1 and, two blocks deep, <c>100px</c> as 100.
    /// </summary>
    [Theory]
    [InlineData("a { order: 12", "order: 12;")]
    [InlineData("a { order: 1", "order: 1;")]
    [InlineData("a { content: \"x\"", "content: \"x\";")]
    [InlineData("a { color: red !important", "color: red !important;")]
    [InlineData("a { { order: 1; } order: 12", "order: 12;")] // behind a block without a selector
    public void Unclosed_Style_Rule_Keeps_Its_Last_Character(string css, string expected)
    {
        var sheet = new CssParser().ParseStyleSheet(css);

        var rule = Assert.IsType<CssStyleRule>(Assert.Single(sheet.Rules));
        Assert.Equal(expected, CssSerializer.Serialize(rule.Declarations).TrimEnd());
        Assert.Equal(new CssSourceRange(0, css.Length), rule.Range);
        Assert.Equal([("CSS1002", rule.Range)], CodesAndRanges(sheet));
    }

    [Fact]
    public void Unclosed_Nested_Style_Rule_Keeps_Its_Last_Character()
    {
        const string css = ".a { .b { width: 100px";
        var sheet = new CssParser().ParseStyleSheet(css);

        Assert.Equal(2, sheet.Rules.Count);
        var outer = Assert.IsType<CssStyleRule>(sheet.Rules[0]);
        var inner = Assert.IsType<CssStyleRule>(sheet.Rules[1]);
        Assert.Equal("100px", inner.Declarations.GetPropertyValue("width"));
        Assert.Equal(new CssSourceRange(0, css.Length), outer.Range);
        Assert.Equal(new CssSourceRange(5, css.Length - 5), inner.Range);
        Assert.Equal([("CSS1002", outer.Range), ("CSS1002", inner.Range)], CodesAndRanges(sheet));
    }

    // What the outer block lost here was the brace of the inner one. That one is closed, but was reported
    // as unterminated and lost its own last character as well.
    [Fact]
    public void Closed_Rule_In_An_Unclosed_One_Keeps_Its_Brace()
    {
        const string css = ".a { .b { width: 100px}";
        var sheet = new CssParser().ParseStyleSheet(css);

        Assert.Equal(2, sheet.Rules.Count);
        var inner = Assert.IsType<CssStyleRule>(sheet.Rules[1]);
        Assert.Equal("100px", inner.Declarations.GetPropertyValue("width"));
        Assert.Equal(new CssSourceRange(5, css.Length - 5), inner.Range);
        Assert.Equal([("CSS1002", new CssSourceRange(0, css.Length))], CodesAndRanges(sheet));
    }

    [Fact]
    public void Unclosed_At_Rule_Keeps_Its_Last_Character()
    {
        const string css = "@font-face { font-family: Ahem";
        var sheet = new CssParser().ParseStyleSheet(css);

        var fontFace = Assert.IsType<CssAtRule>(Assert.Single(sheet.Rules));
        Assert.Equal("Ahem", fontFace.Declarations!.GetPropertyValue("font-family"));
        Assert.Equal(" font-family: Ahem", fontFace.BlockText);
        Assert.Equal(new CssSourceRange(0, css.Length), fontFace.Range);
        Assert.Equal([("CSS1004", fontFace.Range)], CodesAndRanges(sheet));
    }

    [Fact]
    public void Unclosed_Style_Rule_In_An_Unclosed_At_Rule_Keeps_Its_Last_Character()
    {
        const string css = "@media screen { a { order: 12";
        var sheet = new CssParser().ParseStyleSheet(css);

        var media = Assert.IsType<CssAtRule>(Assert.Single(sheet.Rules));
        var style = Assert.IsType<CssStyleRule>(Assert.Single(media.Rules));
        Assert.Equal("12", style.Declarations.GetPropertyValue("order"));
        Assert.Equal(new CssSourceRange(0, css.Length), media.Range);
        Assert.Equal(new CssSourceRange(16, css.Length - 16), style.Range);
        Assert.Equal([("CSS1004", media.Range), ("CSS1002", style.Range)], CodesAndRanges(sheet));
    }

    [Fact]
    public void Nested_At_Rules_Expose_Exact_Block_Text_After_Parser_Reuse()
    {
        const string inner = " /* } */ a { content: \"}\"; background-image: url(test/{x}.png); } ";
        const string outer = "\r\n @layer base {" + inner + "} \r\n";
        const string css = "@media screen {" + outer + "} @unknown {} @tail;";
        var parser = new CssParser();
        var sheet = parser.ParseStyleSheet(css);
        var media = Assert.IsType<CssAtRule>(sheet.Rules[0]);
        var layer = Assert.IsType<CssAtRule>(Assert.Single(media.Rules));
        var empty = Assert.IsType<CssAtRule>(sheet.Rules[1]);
        var statement = Assert.IsType<CssAtRule>(sheet.Rules[2]);

        Assert.Empty(sheet.Diagnostics);
        Assert.True(media.HasBlock);
        Assert.True(empty.HasBlock);
        Assert.False(statement.HasBlock);

        parser.ParseStyleSheet("@media print { p { color: red } }");

        Assert.Equal(outer, media.BlockText);
        Assert.Equal(inner, layer.BlockText);
        Assert.Same(layer.BlockText, layer.BlockText);
        Assert.Equal("", empty.BlockText);
        Assert.Null(statement.BlockText);

        var style = Assert.IsType<CssStyleRule>(Assert.Single(layer.Rules));
        Assert.Equal(@"a { content: ""}""; background-image: url(test/{x}.png); }",
            css.Substring(style.Range.Start, style.Range.Length));
        Assert.Equal("url(test/{x}.png)", style.Declarations.GetPropertyValue("background-image"));
    }

    [Fact]
    public void An_Unclosed_Group_Keeps_A_Closed_Inner_Block_And_Its_Diagnostic_Offsets()
    {
        const string inner = " p { color: red; broken declaration; } ";
        const string outer = " @supports (display: block) {" + inner + "} ";
        const string css = "@media screen {" + outer;
        var sheet = new CssParser().ParseStyleSheet(css);

        var media = Assert.IsType<CssAtRule>(Assert.Single(sheet.Rules));
        var supports = Assert.IsType<CssAtRule>(Assert.Single(media.Rules));
        Assert.Equal(outer, media.BlockText);
        Assert.Equal(inner, supports.BlockText);
        var style = Assert.IsType<CssStyleRule>(Assert.Single(supports.Rules));
        Assert.Equal("red", style.Declarations.GetPropertyValue("color"));
        Assert.Equal([
            ("CSS1004", new CssSourceRange(0, css.Length)),
            ("CSS2001", new CssSourceRange(css.IndexOf("broken", StringComparison.Ordinal), "broken declaration".Length)),
        ], CodesAndRanges(sheet));
    }

    [Fact]
    public void Unclosed_Layer_Block_With_An_Invalid_Name_Ends_Where_The_Text_Does()
    {
        const string css = "@layer 1bad { a { order: 12";
        var sheet = new CssParser().ParseStyleSheet(css);

        Assert.Empty(sheet.Rules);
        var all = new CssSourceRange(0, css.Length);
        Assert.Equal([("CSS1004", all), ("CSS1006", all)], CodesAndRanges(sheet));
    }

    private static IEnumerable<(string, CssSourceRange)> CodesAndRanges(CssStyleSheet sheet) =>
        sheet.Diagnostics.Select(static diagnostic => (diagnostic.Code, diagnostic.Range));

    /// <summary>
    /// The end of the sheet closes functions and strings too (CSS Syntax 3 §2.2). They were kept as they are
    /// written, and what reads a value looks for the closing character: <c>calc(100px + 20px</c> was 0.
    /// </summary>
    [Theory]
    [InlineData("a { width: calc(100px + 20px", "a { width: calc(100px + 20px); }")]
    [InlineData("a { width: calc(100px + 20px/* c", "a { width: calc(100px + 20px); }")]
    [InlineData("a { color: red; b { color: rgb(1, 2, 3", "a { color: red; } a b { color: rgb(1, 2, 3); }")]
    [InlineData("@media all { a { color: rgb(1, 2, 3", "@media all { a { color: rgb(1, 2, 3); } }")]
    [InlineData("a { @media all { color: rgb(1, 2, 3", "a { } @media all { a { color: rgb(1, 2, 3); } }")]
    [InlineData("@font-face { font-family: A; src: url(a.woff2", "@font-face { font-family: A; src: url(a.woff2); }")]
    [InlineData("@page { @top-left { } size: calc(1in + 2in", "@page { size: calc(1in + 2in); }")]
    [InlineData("a { content: \"x", "a { content: \"x\"; }")]
    [InlineData("@import url(a.css", "@import url(a.css);")]
    [InlineData("@import \"a.css", "@import \"a.css\";")]
    // What is open holds all that follows, so this is no priority. In front of a comment it is one.
    [InlineData("a { width: calc(1px !important", "a { width: calc(1px !important); }")]
    [InlineData("a { width: 1px !important /* c", "a { width: 1px !important; }")]
    // Invalid, and still so: the brace is in the function, and a newline does not go in a string. Nor does a
    // space go in a url, whose `/*` opens no comment. Closed at that, it was a valid one for something else.
    [InlineData("a { width: calc(1px }", "a { }")]
    [InlineData("a { content: \"x\n", "a { content: \"x; }")]
    [InlineData("a { cursor: url(http://x.test/a/*b.cur; }", "a { cursor: url(http://x.test/a; }")]
    public void The_End_Of_The_Sheet_Closes_What_Is_Open_In_A_Value(string css, string expected)
    {
        Assert.Equal(expected, OneLine(new CssParser().ParseStyleSheet(css)));
    }

    [Fact]
    public void So_Does_The_End_Of_A_Style_Attribute()
    {
        var declarations = new CssParser().ParseDeclarations("color: rgb(1, 2, 3); width: calc(100px + 20px");

        Assert.Equal("rgb(1, 2, 3)", declarations.GetPropertyValue("color"));
        Assert.Equal("calc(100px + 20px)", declarations.GetPropertyValue("width"));
    }

    /// <summary>The value of a custom property is its text, which Chromium reads back as it is written.</summary>
    [Theory]
    [InlineData("a { --p: f(1", "f(1")]
    [InlineData("a { --p: \"x", "\"x")]
    [InlineData("a { --p: f(1 !important", "f(1 !important")]
    [InlineData("a { --p: f(\"}\" \\}", "f(\"}\" \\}")]
    public void A_Custom_Property_Keeps_Its_Text_Open(string css, string expected)
    {
        var rule = Assert.IsType<CssStyleRule>(Assert.Single(new CssParser().ParseStyleSheet(css).Rules));

        var declaration = Assert.Single(rule.Declarations.Declarations);
        Assert.Equal(expected, declaration.Value.Text);
        Assert.False(declaration.Important);
    }

    [Fact]
    public void So_Does_Its_Initial_Value()
    {
        var sheet = new CssParser().ParseStyleSheet("@property --p { syntax: \"*\"; inherits: false; Initial-Value: f(1");

        var property = Assert.IsType<CssAtRule>(Assert.Single(sheet.Rules));
        Assert.Equal("f(1", property.Declarations!.GetPropertyValue("initial-value"));
    }

    /// <summary>
    /// What is left open takes in the braces of the rules around it. They close nothing in there, which is invalid
    /// in any property, also in a custom one (CSS Variables 1 §2). They were kept in the value.
    /// </summary>
    [Theory]
    [InlineData("a { opacity: 0; opacity: calc(1 / 2 }", "a { opacity: 0; }")]
    [InlineData("@media all { a { color: red; color: rgb(1, 2, 3 } }", "@media all { a { color: red; } }")]
    [InlineData("a { @media all { top: 1px; top: max(2px, (3px) } }", "a { } @media all { a { top: 1px; } }")]
    [InlineData("@font-face { font-family: A; src: url(\"a.woff2\" }", "@font-face { font-family: A; }")]
    [InlineData("a { width: 1px; --p: calc(1px }", "a { width: 1px; }")]
    [InlineData("a { --p: 1; --p: [(b) }", "a { --p: 1; }")]
    [InlineData("a { b { width: 1px; --p: (c; d } }", "a { } a b { width: 1px; }")]
    [InlineData("@media all { a { width: 1px; \\--p: url(\"b\" } }", "@media all { a { width: 1px; } }")]
    public void A_Declaration_With_The_Brace_Of_Its_Rule_In_It_Is_Dropped(string css, string expected)
    {
        var sheet = new CssParser().ParseStyleSheet(css);

        Assert.Equal(expected, OneLine(sheet));
        Assert.Contains("CSS2001", sheet.Diagnostics.Select(static diagnostic => diagnostic.Code));
    }

    // No rule is around a style attribute, but a brace at its end closes nothing either.
    [Theory]
    [InlineData("width: 1px; width: calc(2px}", "width: 1px;")]
    [InlineData("width: 1px; --p: (a}", "width: 1px;")]
    [InlineData("--p: 1; --p: [a }} ", "--p: 1;")]
    public void So_Is_One_With_A_Brace_At_The_End_Of_A_Style_Attribute(string block, string expected) =>
        Assert.Equal(expected, OneLine(CssSerializer.Serialize(new CssParser().ParseDeclarations(block))));

    // What is closed at the end takes no room in the source.
    [Theory]
    [InlineData("a { width: calc(1px", "CSS1002")]
    [InlineData("a { width(1px", "CSS1002", "CSS2001")]
    [InlineData("a { wi/dth: calc(1px", "CSS1002", "CSS2002")]
    [InlineData("@import url(a.css", "CSS1003")]
    public void What_The_End_Closes_Is_Not_In_A_Source_Range(string css, params string[] codes)
    {
        var sheet = new CssParser().ParseStyleSheet(css);

        Assert.Equal(codes, sheet.Diagnostics.Select(static diagnostic => diagnostic.Code));
        Assert.All(sheet.Diagnostics, diagnostic =>
            Assert.Equal(css.Length, diagnostic.Range.Start + diagnostic.Range.Length));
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
    /// An <c>@layer</c> block takes the name of one layer or none (CSS Cascade 5). With anything else nothing
    /// of it is left, whatever is in it, and the rest is parsed as if it were not there: an <c>@import</c>
    /// after it is in time, and the declarations around it in a style rule stay together.
    /// </summary>
    [Theory]
    [InlineData("@layer a, b { @property --x { syntax: \"*\" } @font-face { font-family: F } .x { nonsense } }", "")]
    [InlineData("@layer 1bad { } @import url(b.css);", "@import url(b.css);")]
    [InlineData("@layer a . b { } .x { width: 1px }", ".x { width: 1px; }")]
    [InlineData("@media all { @layer a, { } .x { width: 1px } }", "@media all { .x { width: 1px; } }")]
    [InlineData(
        ".x { .y { width: 1px } color: red; @layer a b { @media all { width: 2px } } width: 3px }",
        ".x { } .x .y { width: 1px; } .x { color: red; width: 3px; }")]
    public void Parser_Diagnoses_And_Ignores_A_Layer_Block_With_An_Invalid_Name(string css, string expected) =>
        AssertDiagnosedAndIgnored("CSS1006", css, expected);

    /// <summary>
    /// A layer statement holds no rules, and so it cannot be in a style rule (CSS Nesting 1 §"conditionals"), nor in
    /// a group in one. Nothing is left of it, and the declarations around it stay together.
    /// </summary>
    [Theory]
    [InlineData(".btn { @layer base; color: red }", ".btn { color: red; }")]
    [InlineData(".btn { color: red; @layer a, b.c; margin: 0 }", ".btn { color: red; margin: 0; }")]
    [InlineData(".btn { color: red; @layer; margin: 0 }", ".btn { color: red; margin: 0; }")]
    [InlineData(
        ".btn { .y { width: 1px } color: red; @layer base; margin: 0 }",
        ".btn { } .btn .y { width: 1px; } .btn { color: red; margin: 0; }")]
    [InlineData(".btn { .y { @layer a; width: 1px } }", ".btn { } .btn .y { width: 1px; }")]
    [InlineData(
        ".btn { @media all { color: red; @layer a; margin: 0 } }",
        ".btn { } @media all { .btn { color: red; margin: 0; } }")]
    [InlineData(".btn { @layer a { @layer b; color: red } }", ".btn { } @layer a { .btn { color: red; } }")]
    [InlineData(".btn { @media all { @layer a, b; } }", ".btn { } @media all { }")]
    [InlineData("@media all { .btn { @layer a; color: red } }", "@media all { .btn { color: red; } }")]
    [InlineData("@scope (.x) { .btn { @layer a; color: red } }", "@scope (.x) { .btn { color: red; } }")]
    [InlineData(
        ".btn { @scope (.x) { .y { @layer a; color: red } } }",
        ".btn { } @scope (.btn .x) { .y { color: red; } }")]
    public void Parser_Diagnoses_And_Ignores_A_Layer_Statement_In_A_Style_Rule(string css, string expected) =>
        AssertDiagnosedAndIgnored("CSS1008", css, expected);

    [Fact]
    public void A_Layer_Statement_In_A_Style_Rule_Is_Ignored_Without_A_Semicolon_As_Well()
    {
        const string css = ".btn { color: red; @layer a }";
        var sheet = new CssParser().ParseStyleSheet(css);

        Assert.Equal(".btn { color: red; }", OneLine(sheet));
        Assert.Equal([("CSS1008", new CssSourceRange(css.IndexOf('@'), "@layer a ".Length))], CodesAndRanges(sheet));
    }

    /// <summary>
    /// Of the at-rules only those that hold rules can be in a style rule (CSS Nesting 1 §"conditionals"). Nothing is
    /// left of any other, be it in a style rule, in a group there or directly in an <c>@scope</c> there, and the
    /// declarations around it stay together. The places are the ones where Chromium 159 drops it.
    /// </summary>
    [Theory]
    [InlineData("@font-face { font-family: F; src: url(x) }")]
    [InlineData("@keyframes k { to { top: 0 } }")]
    [InlineData("@-webkit-keyframes k { to { top: 0 } }")]
    [InlineData("@property --x { syntax: \"*\"; inherits: false }")]
    [InlineData("@counter-style c { system: cyclic; symbols: \"x\" }")]
    [InlineData("@font-palette-values --p { font-family: F }")]
    [InlineData("@font-feature-values F { @styleset { a: 1 } }")]
    [InlineData("@page { margin: 0 }")]
    [InlineData("@position-try --t { top: 0 }")]
    [InlineData("@custom-media --m all;")]
    [InlineData("@foo { a: b }")]
    [InlineData("@foo bar;")]
    // One that holds rules does so in its block.
    [InlineData("@media all;")]
    [InlineData("@scope (.x);")]
    // What is wrong in it is not reported as well.
    [InlineData("@font-face { nonsense; @foo; }")]
    [InlineData("@keyframes k { color: red }")]
    public void Parser_Diagnoses_And_Ignores_What_Is_Not_Valid_In_A_Style_Rule(string atRule)
    {
        // The at-rule stands for the *.
        foreach (var (css, expected) in new[]
                 {
                     (".a { top: 0; * left: 0 }", ".a { top: 0; left: 0; }"),
                     (".a { .b { top: 0; * left: 0 } }", ".a { } .a .b { top: 0; left: 0; }"),
                     (".a { @media all { top: 0; * left: 0 } }", ".a { } @media all { .a { top: 0; left: 0; } }"),
                     (".a { @layer l { @media all { * } } }", ".a { } @layer l { @media all { } }"),
                     (".a { @scope (.b) { top: 0; * left: 0 } }", ".a { } @scope (.a .b) { :where(:scope) { top: 0; left: 0; } }"),
                     (".a { @scope { @media all { @scope (.b) { * } } } }", ".a { } @scope { @media all { @scope (.b) { } } }"),
                     (".a { @scope { @media all { .b { * } } } }", ".a { } @scope { @media all { .b { } } }"),
                     ("@scope (.b) { .a { top: 0; * left: 0 } }", "@scope (.b) { .a { top: 0; left: 0; } }"),
                 })
        {
            AssertDiagnosedAndIgnored("CSS1008", css.Replace("*", atRule), expected);
        }
    }

    /// <summary>
    /// The same at-rules are valid outside of style rules, and with Chromium 159 also in a group in an <c>@scope</c>
    /// that is in a style rule. The selectors of keyframes are not relative to what is around them, wherever that is.
    /// </summary>
    [Theory]
    [InlineData("@font-face { src: url(x); }")]
    [InlineData("@keyframes k { from { top: 0; } 50% { top: 1px; } & { top: 2px; } }")]
    [InlineData("@property --x { syntax: \"*\"; inherits: false; }")]
    [InlineData("@foo { a: b }")]
    [InlineData("@layer a, b;")]
    public void Parser_Keeps_An_At_Rule_Where_It_Is_Valid(string atRule)
    {
        foreach (var (css, expected) in new[]
                 {
                     ("*", "*"),
                     ("@media all { * }", "@media all { * }"),
                     ("@scope (.x) { * }", "@scope (.x) { * }"),
                     ("@scope (.x) { @media all { * } }", "@scope (.x) { @media all { * } }"),
                     (".a { @scope (.x) { @media all { * } } }", ".a { } @scope (.a .x) { @media all { * } }"),
                     (".a { @media all { @scope (.x) { @layer l { @media all { * } } } } }",
                         ".a { } @media all { @scope (.a .x) { @layer l { @media all { * } } } }"),
                 })
        {
            var sheet = new CssParser().ParseStyleSheet(css.Replace("*", atRule));

            Assert.Equal(expected.Replace("*", atRule), OneLine(sheet));
            Assert.Empty(sheet.Diagnostics);
        }
    }

    /// <summary>
    /// The text of a block is written if the parser does not read the block. That of a group has what the parser has
    /// left out as well. In <c>a { @media all { @layer b; } }</c> that came back, as the group is written on its own.
    /// </summary>
    [Theory]
    [InlineData("@media all { nonsense }", "@media all { }")]
    [InlineData("@layer a { /* c */ }", "@layer a { }")]
    [InlineData("@supports (top: 0) { , { top: 0 } }", "@supports (top: 0) { }")]
    [InlineData("@font-feature-values F { @styleset { a: 1 } }", "@font-feature-values F { @styleset { a: 1 } }")]
    [InlineData("@position-try --t { top: 0 }", "@position-try --t { top: 0 }")]
    [InlineData("@foo { a: b }", "@foo { a: b }")]
    public void The_Text_Of_A_Block_Is_Written_Only_If_It_Is_Not_Read(string css, string expected) =>
        Assert.Equal(expected, OneLine(new CssParser().ParseStyleSheet(css)));

    /// <summary>Chromium 159 takes an <c>@view-transition</c> in a style rule, although it holds no rules.</summary>
    [Fact]
    public void Parser_Keeps_A_View_Transition_In_A_Style_Rule()
    {
        var sheet = new CssParser().ParseStyleSheet(".a { top: 0; @view-transition { navigation: auto } left: 0 }");

        Assert.Equal(".a { top: 0; } @view-transition { navigation: auto } .a { left: 0; }", OneLine(sheet));
        Assert.Empty(sheet.Diagnostics);
    }

    /// <summary>
    /// Directly in an <c>@scope</c> a layer statement is valid, also if that is in a style rule. Chromium 159 takes it
    /// for such, and it has its place among the declarations.
    /// </summary>
    [Theory]
    [InlineData(
        "@scope (.x) { top: 0; @layer a, b; left: 0 }",
        "@scope (.x) { :where(:scope) { top: 0; } @layer a, b; :where(:scope) { left: 0; } }")]
    [InlineData(
        ".btn { @scope (.x) { top: 0; @layer a, b; left: 0 } }",
        ".btn { } @scope (.btn .x) { :where(:scope) { top: 0; } @layer a, b; :where(:scope) { left: 0; } }")]
    [InlineData(".btn { @scope (.x) { @media all { @layer a; } } }", ".btn { } @scope (.btn .x) { @media all { @layer a; } }")]
    [InlineData(".btn { @media all { @scope (.x) { @layer a; } } }", ".btn { } @media all { @scope (.btn .x) { @layer a; } }")]
    public void Parser_Keeps_A_Layer_Statement_In_A_Scope(string css, string expected)
    {
        var sheet = new CssParser().ParseStyleSheet(css);

        Assert.Equal(expected, OneLine(sheet));
        Assert.Empty(sheet.Diagnostics);
    }

    /// <summary>Asserts that one thing in <paramref name="css"/> is reported, and that the rest is parsed as without it.</summary>
    private static void AssertDiagnosedAndIgnored(string code, string css, string expected)
    {
        var sheet = new CssParser().ParseStyleSheet(css);

        Assert.Equal(expected, OneLine(sheet));
        var diagnostic = Assert.Single(sheet.Diagnostics);
        Assert.Equal(code, diagnostic.Code);
        Assert.Equal(CssDiagnosticSeverity.Warning, diagnostic.Severity);

        var without = new CssParser().ParseStyleSheet(css.Remove(diagnostic.Range.Start, diagnostic.Range.Length));
        Assert.Equal(expected, OneLine(without));
        Assert.Empty(without.Diagnostics);

        var readAgain = new CssParser().ParseStyleSheet(CssSerializer.Serialize(sheet));
        Assert.Equal(expected, OneLine(readAgain));
        Assert.Empty(readAgain.Diagnostics);
    }

    [Theory]
    [InlineData("@layer { }")]
    [InlineData("@layer a.b { }")]
    [InlineData(@"@layer a\,b { }")]
    public void Parser_Keeps_A_Layer_Block_With_One_Name_Or_None(string css)
    {
        var sheet = new CssParser().ParseStyleSheet(css);

        Assert.Empty(sheet.Diagnostics);
        Assert.Equal(css, OneLine(sheet));
    }

    // The rules as the serializer writes them, on one line.
    private static string OneLine(CssStyleSheet sheet) => OneLine(CssSerializer.Serialize(sheet));

    private static string OneLine(string css) =>
        string.Join(' ', css.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    /// <summary>
    /// Declarations directly in a conditional group nested in a style rule are a rule of their own there, with
    /// that style rule's selector (CSS Nesting 1, "nested declarations rule"). They were taken for the start of
    /// a rule without a block and dropped, 6,684 times in the style sheets of daisyUI.
    /// </summary>
    [Theory]
    [InlineData("@media (forced-colors:active)")]
    [InlineData("@supports (color: red)")]
    [InlineData("@container (min-width: 1px)")]
    [InlineData("@layer base")]
    [InlineData("@starting-style")]
    public void Declarations_In_A_Nested_Group_Make_A_Rule(string group)
    {
        var sheet = new CssParser().ParseStyleSheet($".btn{{margin:0;{group}{{color:graytext;border-color:graytext}}}}");

        Assert.Empty(sheet.Diagnostics);
        Assert.Equal(
            $".btn {{ margin: 0; }} {group} {{ .btn {{ color: graytext; border-color: graytext; }} }}",
            OneLine(sheet));
    }

    /// <summary>
    /// The rule has the parent's selector as it is, and not what <c>&amp;</c> would make of it. There is one for
    /// each run of declarations, in its place among the nested rules. Only what comes before all of these is the
    /// parent's own. What came after a nested style rule used to be gathered in front of it as well.
    /// </summary>
    [Theory]
    [InlineData(".btn { &.x { @media all { color: red } } }", ".btn { } .btn.x { } @media all { .btn.x { color: red; } }")]
    [InlineData(
        ".btn::before { @media all { color: red; & { color: blue } } }",
        ".btn::before { } @media all { .btn::before { color: red; } :is(.btn::before) { color: blue; } }")]
    [InlineData("#a, .b { @media all { color: red } }", "#a, .b { } @media all { #a, .b { color: red; } }")]
    [InlineData(
        ".btn { @media all { color: blue; @supports (color: red) { color: red } margin: 0 } }",
        ".btn { } @media all { .btn { color: blue; } @supports (color: red) { .btn { color: red; } } .btn { margin: 0; } }")]
    [InlineData(
        ".btn { @media all { color: red; margin: 0; & { color: blue } color: green; .y { width: 1px } height: 1px } }",
        ".btn { } @media all { .btn { color: red; margin: 0; } .btn { color: blue; } .btn { color: green; } .btn .y { width: 1px; } .btn { height: 1px; } }")]
    [InlineData(
        ".btn { color: blue; @media all { color: red } color: green; .y { width: 1px } height: 1px }",
        ".btn { color: blue; } @media all { .btn { color: red; } } .btn { color: green; } .btn .y { width: 1px; } .btn { height: 1px; }")]
    [InlineData(
        ".btn { & { @media all { color: red } } color: green }",
        ".btn { } .btn { } @media all { .btn { color: red; } } .btn { color: green; }")]
    [InlineData(
        ".btn { @media all { & { color: red } } color: green }",
        ".btn { } @media all { .btn { color: red; } } .btn { color: green; }")]
    [InlineData(
        ".btn { @media all { .y { color: red }; ; .z { color: blue } } }",
        ".btn { } @media all { .btn .y { color: red; } .btn .z { color: blue; } }")]
    [InlineData(".btn { .y { color: blue } color: red }", ".btn { } .btn .y { color: blue; } .btn { color: red; }")]
    [InlineData(
        ".btn { color: blue; & { color: red } color: green; margin: 0; .y { .z { width: 1px } height: 1px } height: 2px }",
        ".btn { color: blue; } .btn { color: red; } .btn { color: green; margin: 0; } .btn .y { } .btn .y .z { width: 1px; } .btn .y { height: 1px; } .btn { height: 2px; }")]
    [InlineData(".btn { .y { } color: red }", ".btn { } .btn .y { } .btn { color: red; }")]
    [InlineData(".btn { @media all { } color: red }", ".btn { } @media all { } .btn { color: red; }")]
    // Only a style rule or a group comes between declarations. A block without a selector is not valid.
    [InlineData(".btn { color: blue; { top: 0 } color: red }", ".btn { color: blue; color: red; }")]
    [InlineData(".btn { color: blue; { top: 0 }; color: red }", ".btn { color: blue; color: red; }")]
    [InlineData(".btn { .y { } color: blue; { top: 0 } color: red }", ".btn { } .btn .y { } .btn { color: blue; color: red; }")]
    // Nor does a custom property that holds a block.
    [InlineData(
        ".btn { margin: 0; --x: { a: b }; color: red; .y { width: 1px } --x:hover { a: b }; color: green }",
        ".btn { margin: 0; --x: { a: b }; color: red; } .btn .y { width: 1px; } .btn { --x: hover { a: b }; color: green; }")]
    // As they were before
    [InlineData(".btn { @media all { & { color: red } } }", ".btn { } @media all { .btn { color: red; } }")]
    [InlineData("@media all { .btn { color: red } }", "@media all { .btn { color: red; } }")]
    [InlineData(".btn { color: red; .y { color: blue } }", ".btn { color: red; } .btn .y { color: blue; }")]
    public void Nested_Declarations_Keep_Selector_And_Place(string css, string expected)
    {
        var sheet = new CssParser().ParseStyleSheet(css);

        Assert.Empty(sheet.Diagnostics);
        Assert.Equal(expected, OneLine(sheet));
        Assert.Equal(expected, OneLine(new CssParser().ParseStyleSheet(CssSerializer.Serialize(sheet))));
    }

    /// <summary>
    /// What starts like a custom property is one, and never a nested rule (CSS Syntax 3
    /// §"consume-qualified-rule"). Its value may hold <c>{}</c> blocks, and runs to the next <c>;</c> outside of
    /// them. With a block it was taken for a rule with a selector such as <c>--x:</c>, and in a <c>style</c>
    /// attribute it was dropped for a <c>!</c> in the block. The declarations are Chromium's.
    /// </summary>
    [Theory]
    [InlineData("--x: { a: b }; color: red", "--x: { a: b }; color: red;")]
    [InlineData("--x: 1px { }; color: red", "--x: 1px { }; color: red;")]
    [InlineData("--x:{a:b;c:d}", "--x: {a:b;c:d};")]
    [InlineData("--x:hover { color: blue } color: red; margin: 0", "--x: hover { color: blue } color: red; margin: 0;")]
    [InlineData("--x: {}; --y:{}", "--x: {}; --y: {};")]
    [InlineData("--x: a {b;} [{;}] {c {;} ;} d; color: red", "--x: a {b;} [{;}] {c {;} ;} d; color: red;")]
    // A brace in a string or an escape opens and closes nothing.
    [InlineData("--x: { '}' ; \"{\" }; color: red", "--x: { '}' ; \"{\" }; color: red;")]
    [InlineData(@"--x: { \} ; }; --y: \{ a; color: red", @"--x: { \} ; }; --y: \{ a; color: red;")]
    // White space and comments may come before the colon, and escapes in the name.
    [InlineData("--x\n: { a: b }; color: red", "--x: { a: b }; color: red;")]
    [InlineData("--x/* { ; : */ : { a: b }; color: red", "--x: { a: b }; color: red;")]
    [InlineData(@"--a\:b:hover { a: b }; color: red", @"--a\:b: hover { a: b }; color: red;")]
    [InlineData(@"--\{\;: { a: b }; color: red", @"--\{\;: { a: b }; color: red;")]
    [InlineData(@"\--x: { a: b }; -\2d y:hover { a: b }; \2D\00002dz: 1px", "--x: { a: b }; --y: hover { a: b }; --z: 1px;")]
    // Outside the blocks a `!` can only be that of `!important`. Inside it can be anything, and so can an escaped one.
    [InlineData("--x: { a: b } !important; color: red", "--x: { a: b } !important; color: red;")]
    [InlineData("--x: { a: b !important }; color: red", "--x: { a: b !important }; color: red;")]
    [InlineData("--x: { ! } { a ! b } !important", "--x: { ! } { a ! b } !important;")]
    [InlineData(@"--x: { a: b } \!important; color: red", @"--x: { a: b } \!important; color: red;")]
    public void A_Custom_Property_May_Hold_Blocks(string body, string expected)
    {
        foreach (var (css, rules) in new[]
        {
            ($".b {{ {body} }}", $".b {{ {expected} }}"),
            ($".b {{ @media all {{ {body} }} }}", $".b {{ }} @media all {{ .b {{ {expected} }} }}"),
        })
        {
            var sheet = new CssParser().ParseStyleSheet(css);

            Assert.Empty(sheet.Diagnostics);
            Assert.Equal(rules, OneLine(sheet));
            Assert.Equal(rules, OneLine(new CssParser().ParseStyleSheet(CssSerializer.Serialize(sheet))));
        }

        Assert.Equal(expected, OneLine(CssSerializer.Serialize(new CssParser().ParseDeclarations(body))));
    }

    // One that is malformed is dropped up to that same `;`, and nothing else is.
    [Theory]
    [InlineData("--x: { a: b } ! c")]
    [InlineData("--x: { a: b } !important !important")]
    [InlineData("--x: !important { a: b; c: d }")]
    [InlineData("--: { a: b; c: d }")]
    public void A_Malformed_Custom_Property_Is_Dropped_With_Its_Blocks(string declaration)
    {
        var css = $".b {{ width: 1px; {declaration}; color: red }}";
        var sheet = new CssParser().ParseStyleSheet(css);

        Assert.Equal(".b { width: 1px; color: red; }", OneLine(sheet));
        var diagnostic = Assert.Single(sheet.Diagnostics);
        Assert.Equal("CSS2002", diagnostic.Code);
        Assert.Equal(declaration, css.Substring(diagnostic.Range.Start, diagnostic.Range.Length));
    }

    // A style attribute or a sheet may end in a block, which then holds a `!important` too.
    [Fact]
    public void A_Block_Left_Open_Holds_The_Rest_Of_The_Text()
    {
        const string text = "--x: { a: b; c: d !important";
        var rule = Assert.IsType<CssStyleRule>(Assert.Single(new CssParser().ParseStyleSheet(".b { " + text).Rules));

        foreach (var block in new[] { new CssParser().ParseDeclarations(text), rule.Declarations })
        {
            var declaration = Assert.Single(block.Declarations);
            Assert.Equal("{ a: b; c: d !important", declaration.Value.Text);
            Assert.False(declaration.Important);
        }
    }

    // Anything else before a block that can be a selector is one, that of a nested rule. `--x` alone is a type
    // selector.
    [Theory]
    [InlineData("a:hover { color: blue }", ".b a:hover { color: blue; }")]
    [InlineData("&:hover { color: blue }", ".b:hover { color: blue; }")]
    [InlineData("-x:hover { color: blue }", ".b -x:hover { color: blue; }")]
    [InlineData(@"\-x:hover { color: blue }", @".b \-x:hover { color: blue; }")]
    [InlineData(@"\61\62:hover { color: blue }", @".b \61\62:hover { color: blue; }")]
    [InlineData("--x { color: blue }", ".b --x { color: blue; }")]
    [InlineData("--x a:hover { color: blue }", ".b --x a:hover { color: blue; }")]
    [InlineData(@"--x\: { color: blue }", @".b --x\: { color: blue; }")]
    // The name of a pseudo-class or a pseudo-element comes right behind its colons, where only a comment can be too.
    [InlineData("a:/* c */hover { color: blue }", ".b a:hover { color: blue; }")]
    [InlineData(@"a:\68over { color: blue }", @".b a:\68over { color: blue; }")]
    [InlineData("a::before { color: blue }", ".b a::before { color: blue; }")]
    [InlineData("::-webkit-scrollbar { color: blue }", ".b ::-webkit-scrollbar { color: blue; }")]
    [InlineData("a :not(i):hover::after { color: blue }", ".b a :not(i):hover::after { color: blue; }")]
    // These are no colons of the selector's own.
    [InlineData("[title=\": {\"] { color: blue }", ".b [title=\": {\"] { color: blue; }")]
    [InlineData(@"a\: { color: blue }", @".b a\: { color: blue; }")]
    [InlineData(@"a\: b { color: blue }", @".b a\: b { color: blue; }")]
    // Which pseudo-classes there are the parser does not know.
    [InlineData("color:red { }", ".b color:red { }")]
    public void What_Can_Be_A_Selector_Before_A_Block_Is_One(string nested, string expected)
    {
        foreach (var css in new[] { $".b {{ {nested} margin: 0 }}", $".b {{ {nested}; margin: 0 }}" })
        {
            var sheet = new CssParser().ParseStyleSheet(css);

            Assert.Empty(sheet.Diagnostics);
            Assert.Equal($".b {{ }} {expected} .b {{ margin: 0; }}", OneLine(sheet));
        }
    }

    /// <summary>
    /// For any property but a custom one a <c>{}</c> block makes a declaration invalid. There may be nothing
    /// beside it (CSS Syntax 3 §"consume-declaration"), and alone it is a value that no property takes. A
    /// <c>style</c> attribute and an at-rule kept the declaration, which won over an earlier valid one, and in a
    /// style rule it was taken for a nested one. What is left is what Chromium keeps.
    /// </summary>
    [Theory]
    [InlineData("color: red { }")]
    [InlineData("color: red{}")]
    [InlineData("color: red /* c */ { a: b; c: d }")]
    [InlineData("color: { }")]
    [InlineData("color:{a:b;c:d}")]
    [InlineData("COLOR/* c */ : { a: b }")]
    [InlineData("color: { a: b } red")]
    [InlineData("color: { } { }")]
    [InlineData("color: \"}\" { '}' } url(a}b)")]
    [InlineData("color: (red) { }")]
    // It is still there without its priority. In the block a `!` may be anything.
    [InlineData("color: red { } !important")]
    [InlineData("color: { a: b } !important")]
    [InlineData("color: red !important { }")]
    [InlineData("color: { a ! b }")]
    [InlineData("-x: { a: b !important }")]
    // With something else beside the block a var() does not help.
    [InlineData("color: red { a: var(--x) }")]
    [InlineData("color: { a: var(--x) } red")]
    [InlineData("color: { a: var(--x) } { }")]
    [InlineData("color: var(--x) { }")]
    [InlineData("color: var(--x){ }")] // Chromium 159 counts the var() only if a space parts the two, and keeps this.
    [InlineData("color: { } env(x)")]
    [InlineData("color: { a: var(--x) } ! x")]
    public void Only_A_Custom_Property_May_Hold_Blocks(string faulty)
    {
        var block = $"top: 1px; {faulty}; margin: 0";

        Assert.Equal("top: 1px; margin: 0;", OneLine(CssSerializer.Serialize(new CssParser().ParseDeclarations(block))));

        // The parser goes through the block of a style rule in another way.
        foreach (var css in new[]
        {
            "a { # } p { left: 1px; }",
            "@media all { a { # } } p { left: 1px; }",
            "@keyframes k { to { # } } p { left: 1px; }",
            "@font-face { # } p { left: 1px; }",
            "@counter-style c { # } p { left: 1px; }",
            "@page { # } p { left: 1px; }",
        })
        {
            Assert.Equal(css.Replace("#", "top: 1px; margin: 0;"), OneLine(new CssParser().ParseStyleSheet(css.Replace("#", block))));
        }
        Assert.Equal(
            "a { } a b { top: 1px; margin: 0; } @media all { a { top: 1px; margin: 0; } }",
            OneLine(new CssParser().ParseStyleSheet($"a {{ b {{ {block} }} @media all {{ {block} }} }}")));
    }

    // The block may be left open by the end of a sheet or of an attribute.
    [Theory]
    [InlineData("color: red {")]
    [InlineData("color: {")]
    [InlineData("color: red { a: b; margin: 0")]
    [InlineData("color: red { a: var(--x")]
    [InlineData("color: red { \"a\nb")]
    [InlineData("color: { url(a b")]
    public void So_It_Is_With_A_Block_Left_Open(string faulty)
    {
        Assert.Equal("top: 1px;", OneLine(CssSerializer.Serialize(new CssParser().ParseDeclarations("top: 1px; " + faulty))));
        Assert.Equal("a { top: 1px; }", OneLine(new CssParser().ParseStyleSheet("a { top: 1px; " + faulty)));
        Assert.Equal("@page { top: 1px; }", OneLine(new CssParser().ParseStyleSheet("@page { top: 1px; " + faulty)));
    }

    /// <summary>
    /// Without a <c>;</c> behind the block, what follows up to the next one is in the same declaration and is
    /// dropped with it. A style rule could have a nested rule there, and what follows that is read by itself.
    /// </summary>
    [Theory]
    [InlineData("color: red { } margin: 0; top: 1px")]
    [InlineData("color: { a: b } margin: 0; top: 1px")]
    [InlineData("color: { a: var(--x) } margin: 0; top: 1px")]
    [InlineData("color: var(--x) { } margin: 0; top: 1px")]
    public void What_Follows_A_Block_Is_Read_On_In_A_Style_Rule_Only(string body)
    {
        Assert.Equal("top: 1px;", OneLine(CssSerializer.Serialize(new CssParser().ParseDeclarations(body))));
        Assert.Equal("@page { top: 1px; }", OneLine(new CssParser().ParseStyleSheet($"@page {{ {body} }}")));
        Assert.Equal(".b { margin: 0; top: 1px; }", OneLine(new CssParser().ParseStyleSheet($".b {{ {body} }}")));
    }

    /// <summary>
    /// A block with a <c>var()</c> or an <c>env()</c> in it is a valid value until that is substituted, if it is
    /// the whole value (CSS Variables 1 §3). In a style rule it was taken for a nested one, with a selector
    /// <c>color:</c>. White space and an <c>!important</c> behind it are no part of the value in CSS Syntax 3.
    /// Chromium 159 counts the white space, and drops the declaration for it.
    /// </summary>
    [Theory]
    [InlineData("color: { a: var(--x) }", "color: { a: var(--x) };")]
    [InlineData("color:{VAR(--x)}", "color: {VAR(--x)};")]
    [InlineData("color/* : { */: /* c */ { a: b; c: { env(x) } } /* c */", "color: { a: b; c: { env(x) } };")]
    [InlineData("color: { a: var(--x) } !important", "color: { a: var(--x) } !important;")]
    [InlineData("color: { a: var(--x) }/* c */! /* c */IMPORTANT ", "color: { a: var(--x) } !important;")]
    [InlineData("color: { a ! var(--x) !important }", "color: { a ! var(--x) !important };")]
    public void A_Block_With_A_Variable_May_Be_The_Whole_Value(string declaration, string expected)
    {
        var body = $"top: 1px; {declaration}; margin: 0";
        expected = $"top: 1px; {expected} margin: 0;";

        Assert.Equal(expected, OneLine(CssSerializer.Serialize(new CssParser().ParseDeclarations(body))));
        foreach (var (css, rules) in new[]
        {
            ($".b {{ {body} }}", $".b {{ {expected} }}"),
            ($".b {{ i {{ left: 1px }} {body} }}", $".b {{ }} .b i {{ left: 1px; }} .b {{ {expected} }}"),
            ($".b {{ @media all {{ {body} }} }}", $".b {{ }} @media all {{ .b {{ {expected} }} }}"),
            ($"@keyframes k {{ to {{ {body} }} }}", $"@keyframes k {{ to {{ {expected} }} }}"),
            ($"@page {{ {body} }}", $"@page {{ {expected} }}"),
        })
        {
            var sheet = new CssParser().ParseStyleSheet(css);

            Assert.Empty(sheet.Diagnostics);
            Assert.Equal(rules, OneLine(sheet));
            Assert.Equal(rules, OneLine(new CssParser().ParseStyleSheet(CssSerializer.Serialize(sheet))));
        }
    }

    [Theory]
    [InlineData("color: { a: var(--x)", "color: { a: var(--x)};")]
    [InlineData("color: { a: var(--x", "color: { a: var(--x)};")]
    [InlineData("color: { a: var(--x); b: c !important", "color: { a: var(--x); b: c !important};")]
    [InlineData("color: { a: var(--x) } !important", "color: { a: var(--x) } !important;")]
    [InlineData("color: { a: var(--x) }", "color: { a: var(--x) };")]
    public void So_It_May_At_The_End_Of_The_Text(string text, string expected)
    {
        Assert.Equal(expected, OneLine(CssSerializer.Serialize(new CssParser().ParseDeclarations(text))));
        Assert.Equal($".b {{ {expected} }}", OneLine(new CssParser().ParseStyleSheet(".b { " + text)));
    }

    // A brace in a string, an escape or a url is text, and a block in a function or in brackets is theirs.
    [Theory]
    [InlineData("content: \"{}\"")]
    [InlineData("content: '}' \"{\"")]
    [InlineData(@"content: ""\""{""")]
    [InlineData(@"font-family: a\{b\}")]
    [InlineData(@"font-family: \{")]
    [InlineData("background: url(a{b}.png)")]
    [InlineData("background: url(a{b.png) red")]
    [InlineData("background: url(\"a{b\")")]
    [InlineData("width: calc({ a: b })")]
    [InlineData("grid-area: [a { b; c }]")]
    [InlineData("color: var(--x, { a: b })")]
    [InlineData("color: red var(--x, red { })")]
    [InlineData("color: red/* { } */", "color: red")]
    public void A_Brace_In_Something_Else_Makes_No_Block(string declaration, string? expected = null)
    {
        var body = $"top: 1px; {declaration}; margin: 0";
        expected = $"top: 1px; {expected ?? declaration}; margin: 0;";

        Assert.Equal(expected, OneLine(CssSerializer.Serialize(new CssParser().ParseDeclarations(body))));
        foreach (var css in new[] { ".b { # }", "@font-face { # }", "@counter-style c { # }", "@page { # }" })
        {
            var sheet = new CssParser().ParseStyleSheet(css.Replace("#", body));

            Assert.Empty(sheet.Diagnostics);
            Assert.Equal(css.Replace("#", expected), OneLine(sheet));
        }
    }

    /// <summary>
    /// The <c>initial-value</c> of an <c>@property</c> is the value of a custom property, and may have any blocks as
    /// well. Chromium has them beside something else too, which the text of CSS Syntax 3 does not allow. The other
    /// descriptors may not.
    /// </summary>
    [Theory]
    [InlineData("{ a: b }")]
    [InlineData("{}")]
    [InlineData("{ a: b; c: d } { }")]
    [InlineData("a { b; c } d")]
    [InlineData("{ a: b !important }")]
    public void An_Initial_Value_May_Hold_Blocks(string value)
    {
        var sheet = new CssParser().ParseStyleSheet(
            "@property --x { syntax: \"*\"; syntax: \"<length>\" { }; inherits: false; inherits: { true }; " +
            $"initial-value: 1px; Initial-Value: {value} }}");

        var declarations = Assert.IsType<CssAtRule>(Assert.Single(sheet.Rules)).Declarations!;
        Assert.Equal("\"*\"", declarations.GetPropertyValue("syntax"));
        Assert.Equal("false", declarations.GetPropertyValue("inherits"));
        Assert.Equal(value, declarations.GetPropertyValue("initial-value"));
        Assert.False(declarations.GetLastDeclaration("initial-value")!.Important);
        Assert.Equal(["CSS2002", "CSS2002"], sheet.Diagnostics.Select(static diagnostic => diagnostic.Code));
    }

    /// <summary>
    /// It may also be empty, which is not the same as none, and an escaped <c>!</c> is a part of it. The other
    /// descriptors may not be empty.
    /// </summary>
    [Theory]
    [InlineData("", "")]
    [InlineData(" /* c */ ", "")]
    [InlineData("a\\!important", "a\\!important")]
    [InlineData("a !important", "a", true)]
    [InlineData("a\\! !important", "a\\!", true)]
    [InlineData("!important", "", true)]
    public void An_Initial_Value_Is_Read_Like_That_Of_A_Custom_Property(string value, string expected, bool important = false)
    {
        var sheet = new CssParser().ParseStyleSheet(
            $"@property --x {{ syntax:; initial-value: 1px; initial-value:{value}; --x:{value}; inherits: /* c */ }}");

        var declarations = Assert.IsType<CssAtRule>(Assert.Single(sheet.Rules)).Declarations!;
        Assert.Equal(["initial-value", "initial-value", "--x"], declarations.Declarations.Select(static declaration => declaration.Name));
        foreach (var declaration in declarations.Declarations.Skip(1))
        {
            Assert.Equal(expected, declaration.Value.Text);
            Assert.Equal(important, declaration.Important);
        }

        Assert.Equal(["CSS2002", "CSS2002"], sheet.Diagnostics.Select(static diagnostic => diagnostic.Code));
    }

    /// <summary>
    /// What reads like a declaration in front of a block is no selector: there is a space, or something else that is
    /// no name, behind a colon. The rule is dropped with all that is in it, and in a style rule the declarations
    /// around it stay together. It was kept for one that matches nothing. But in a list, the selectors behind the
    /// first comma did match, and so did a <c>:not(&amp;)</c> in the block.
    /// </summary>
    [Theory]
    [InlineData("color: red { }")]
    [InlineData("color: { a: b }")]
    [InlineData("transition: color 1s, i { width: 1px }")]
    [InlineData("width:1px, i { width: 1px }")]
    [InlineData("color:#fff, i { width: 1px }")]
    [InlineData("color:\nred { i { width: 1px } :not(&) { width: 1px } @media all { width: 1px } @layer a; }")]
    [InlineData("color: { i { width: 1px } }")]
    [InlineData("i:hover a: hover { width: 1px }")]
    [InlineData("&: i { width: 1px }")]
    [InlineData("i, a:: before { width: 1px }")]
    [InlineData("a:/* c */ hover, i { width: 1px }")]
    [InlineData(": { width: 1px }")]
    [InlineData("a:, i { width: 1px }")]
    [InlineData("i, a:{ width: 1px }")]
    public void What_Is_Neither_A_Declaration_Nor_A_Rule_Is_Dropped_With_Its_Block(string faulty)
    {
        foreach (var (css, expected) in new[]
        {
            (".b { top: 1px; # margin: 0 }", ".b { top: 1px; margin: 0; }"),
            (".b { u { top: 1px } left: 1px; # margin: 0 }", ".b { } .b u { top: 1px; } .b { left: 1px; margin: 0; }"),
            (".b { @media all { # margin: 0 } }", ".b { } @media all { .b { margin: 0; } }"),
            ("@scope (.b) { # margin: 0 }", "@scope (.b) { :where(:scope) { margin: 0; } }"),
            ("p { top: 1px } # p { left: 1px }", "p { top: 1px; } p { left: 1px; }"),
            ("@media all { # p { left: 1px } }", "@media all { p { left: 1px; } }"),
        })
        {
            var source = css.Replace("#", faulty);
            var sheet = new CssParser().ParseStyleSheet(source);

            Assert.Equal(expected, OneLine(sheet));
            var diagnostic = Assert.Single(sheet.Diagnostics);
            Assert.Equal("CSS1001", diagnostic.Code);
            Assert.Equal(faulty, source.Substring(diagnostic.Range.Start, diagnostic.Range.Length));
        }
    }

    [Fact]
    public void A_Declaration_With_A_Block_Is_Reported_Where_It_Is()
    {
        const string css = "p { top: 1px } .b { color: { a: b }; margin: 0 } @page { size: a { }; margin: 0 }";
        var sheet = new CssParser().ParseStyleSheet(css);

        Assert.Equal(["CSS2002", "CSS2002"], sheet.Diagnostics.Select(static diagnostic => diagnostic.Code));
        Assert.Equal(
            ["color: { a: b }", "size: a { }"],
            sheet.Diagnostics.Select(static diagnostic => css.Substring(diagnostic.Range.Start, diagnostic.Range.Length)));
    }

    /// <summary>
    /// An at-rule in a block of declarations, such as a margin box of an <c>@page</c>, ends behind its own block or at
    /// its <c>;</c>, and what follows is read by itself (CSS Syntax 3, "consume a block's contents"). It is ignored,
    /// but took the declaration behind its block along, up to the next <c>;</c>. The declarations are Chromium's.
    /// </summary>
    [Theory]
    [InlineData("@page { @top-left { content: \"x\" } margin: 1px; size: 3in }", "@page { margin: 1px; size: 3in; }")]
    [InlineData("@page { margin: 1px; @top-left { content: \"x\" } size: 3in }", "@page { margin: 1px; size: 3in; }")]
    [InlineData(
        "@page { size: 3in; @bottom-center { content: counter(page) } @top-left { color: red } margin: 1px !important }",
        "@page { size: 3in; margin: 1px !important; }")]
    [InlineData("@page{@top-left{content:\"x\"}margin:1px}", "@page { margin: 1px; }")]
    [InlineData("@font-face { @foo { a: b } font-family: a; src: url(b) }", "@font-face { font-family: a; src: url(b); }")]
    [InlineData("@property --x { syntax: \"*\"; @foo { a: b } inherits: false }", "@property --x { syntax: \"*\"; inherits: false; }")]
    [InlineData("@counter-style x { @foo { a: b } system: cyclic; symbols: a }", "@counter-style x { system: cyclic; symbols: a; }")]
    [InlineData(
        "@font-palette-values --x { font-family: a; @foo { a: b } base-palette: 1 }",
        "@font-palette-values --x { font-family: a; base-palette: 1; }")]
    // The blocks in a value are still a part of it.
    [InlineData(
        "@property --x { @foo { } initial-value: { a: b }; @foo { } syntax: \"*\"; inherits: false }",
        "@property --x { initial-value: { a: b }; syntax: \"*\"; inherits: false; }")]
    [InlineData(
        "@property --x { syntax: \"*\"; initial-value: @foo { a: b } c; inherits: false }",
        "@property --x { syntax: \"*\"; initial-value: @foo { a: b } c; inherits: false; }")]
    [InlineData("@page { @foo { } --x: { @foo { a: b } c: d } e; size: 3in }", "@page { --x: { @foo { a: b } c: d } e; size: 3in; }")]
    [InlineData("@page { --x: @foo { a: b } c: d; size: 3in }", "@page { --x: @foo { a: b } c: d; size: 3in; }")]
    public void An_At_Rule_In_A_Block_Of_Declarations_Leaves_The_Next_One(string css, string expected) =>
        Assert.Equal(expected, OneLine(new CssParser().ParseStyleSheet(css)));

    [Theory]
    [InlineData("@foo { a: b }")]
    [InlineData("@media print { p { top: 1px } top: 1px; }")]
    [InlineData("@foo { '}' \"}\" /* } */ \\} url(}) ( } ) [ } ] }")]
    [InlineData("@foo '{;' /* {; */ \\{ \\; url({;) ({ a: b; }) [{;}] { a: b }")]
    // A stray closer in front of the block does not make it longer.
    [InlineData("@foo ) ] { a: b }")]
    // Without a block the semicolon ends it.
    [InlineData("@foo;")]
    [InlineData("@foo a: b;")]
    // What a name can start with
    [InlineData("@FOO { a: b }")]
    [InlineData("@-foo { a: b }")]
    [InlineData("@--1 { a: b }")]
    [InlineData("@_ { a: b }")]
    [InlineData("@\u00e9 { a: b }")]
    [InlineData(@"@\66oo { a: b }")]
    [InlineData(@"@-\66oo { a: b }")]
    public void An_At_Rule_In_A_Block_Of_Declarations_Is_Ignored_Alone(string atRule)
    {
        foreach (var block in new[]
        {
            "# top: 1px; color: red",
            "top: 1px; # color: red",
            "top: 1px;#color: red",
            "top: 1px; # # /* c */ # color: red",
            "/* c */ # ; ; # ; top: 1px; color: red; #",
        })
        {
            var text = block.Replace("#", atRule);
            var css = $"@media all {{ @page {{ {text} }} p {{ left: 1px }} }}";
            var sheet = new CssParser().ParseStyleSheet(css);

            Assert.Equal("@media all { @page { top: 1px; color: red; } p { left: 1px; } }", OneLine(sheet));
            Assert.Equal(block.Count(static character => character == '#'), sheet.Diagnostics.Count);
            Assert.All(sheet.Diagnostics, diagnostic =>
            {
                Assert.Equal("CSS1007", diagnostic.Code);
                Assert.Equal(CssDiagnosticSeverity.Warning, diagnostic.Severity);
                Assert.Equal(atRule.TrimEnd(';'), css.Substring(diagnostic.Range.Start, diagnostic.Range.Length));
            });

            // A style attribute is such a block, too.
            Assert.Equal("top: 1px; color: red;", OneLine(CssSerializer.Serialize(new CssParser().ParseDeclarations(text))));
        }
    }

    /// <summary>
    /// Anything else that is not valid goes on to the <c>;</c>, whatever blocks are in it, and so it does in Chromium:
    /// a nested rule, an <c>@</c> that has no name right behind it, or an at-rule that something is in front of.
    /// </summary>
    [Theory]
    [InlineData("a { top: 1px } left: 1px")]
    [InlineData("{ top: 1px } left: 1px")]
    [InlineData("@ { top: 1px } left: 1px")]
    [InlineData("@ foo { top: 1px } left: 1px")]
    [InlineData("@/**/foo { top: 1px } left: 1px")]
    [InlineData("@1 { top: 1px } left: 1px")]
    [InlineData("@- { top: 1px } left: 1px")]
    [InlineData("@-1 { top: 1px } left: 1px")]
    [InlineData("@'foo' { top: 1px } left: 1px")]
    [InlineData("a @foo { top: 1px } left: 1px")]
    public void Only_An_At_Rule_Ends_With_Its_Block(string faulty)
    {
        foreach (var (block, expected) in new[]
        {
            ($"top: 1px; {faulty}; color: red", "top: 1px; color: red;"),
            ($"@foo {{ }} {faulty}; color: red", "color: red;"),
        })
        {
            Assert.Equal($"@page {{ {expected} }}", OneLine(new CssParser().ParseStyleSheet($"@page {{ {block} }}")));
            Assert.Equal(expected, OneLine(CssSerializer.Serialize(new CssParser().ParseDeclarations(block))));
        }
    }

    // The end of the sheet closes it, as it does the block around it.
    [Theory]
    [InlineData("@page { size: 3in; @foo { a: b")]
    [InlineData("@page { size: 3in; @foo { a: b }")]
    [InlineData("@page { size: 3in; @foo {")]
    [InlineData("@page { size: 3in; @foo a: b")]
    [InlineData("@page { size: 3in; @foo")]
    // What it leaves open takes in the rest.
    [InlineData("@page { size: 3in; @foo ( { a: b } top: 1px; } p { left: 1px }")]
    [InlineData("@page { size: 3in; @foo { ( } top: 1px; } p { left: 1px }")]
    public void An_At_Rule_In_A_Block_Of_Declarations_May_Be_Left_Open(string css)
    {
        var sheet = new CssParser().ParseStyleSheet(css);

        Assert.Equal("@page { size: 3in; }", OneLine(sheet));
        var start = css.IndexOf("@foo", StringComparison.Ordinal);
        Assert.Equal(
            [("CSS1004", new CssSourceRange(0, css.Length)), ("CSS1007", new CssSourceRange(start, css.Length - start))],
            CodesAndRanges(sheet));
    }

    // Whoever makes something of the margin boxes reads them there.
    [Fact]
    public void The_Margin_Boxes_Of_A_Page_Are_Only_In_Its_Text()
    {
        const string text = " @top-left { content: \"x\" } margin: 1px; @top-right { content: \"y\" } ";
        var page = Assert.IsType<CssAtRule>(Assert.Single(new CssParser().ParseStyleSheet($"@page {{{text}}}").Rules));

        Assert.Equal(text, page.BlockText);
        Assert.Equal("margin", Assert.Single(page.Declarations!.Declarations).Name);
        Assert.Empty(page.Rules);
    }

    [Fact]
    public void What_Is_Wrong_Behind_An_At_Rule_In_A_Block_Of_Declarations_Has_Its_Source_Range()
    {
        const string css = "p { top: 1px } @media all { @page { size: 3in; @top-left { } nonsense; @foo; @top-right { } /* c */ a: ; b } }";
        var sheet = new CssParser().ParseStyleSheet(css);

        Assert.Equal(
            [
                ("CSS1007", "@top-left { }"),
                ("CSS2001", "nonsense"),
                ("CSS1007", "@foo"),
                ("CSS1007", "@top-right { }"),
                ("CSS2002", "a:"),
                ("CSS2001", "b"),
            ],
            CodesAndRanges(sheet).Select(static item => (item.Item1, css.Substring(item.Item2.Start, item.Item2.Length))));
    }

    /// <summary>
    /// A list of rules holds no declarations, be it a sheet, a group at its top level or <c>@keyframes</c>. There
    /// a <c>;</c> is part of the selector of the next rule, which is dropped for it (CSS Syntax 3 §5.4.2).
    /// </summary>
    [Theory]
    [InlineData(".a { width: 1px }; .b { width: 2px } .c { width: 3px }", ".a { width: 1px; } .c { width: 3px; }")]
    [InlineData("color: red; .b { width: 2px } .c { width: 3px }", ".c { width: 3px; }")]
    [InlineData("@media all { color: red; .b { width: 2px } .c { width: 3px } }", "@media all { .c { width: 3px; } }")]
    [InlineData("@media all { .b { width: 2px } color: red } .c { width: 3px }", "@media all { .b { width: 2px; } } .c { width: 3px; }")]
    [InlineData("@keyframes k { color: red; from { width: 2px } to { width: 3px } }", "@keyframes k { to { width: 3px; } }")]
    [InlineData(
        ".a { @scope { @media all { @keyframes k { color: red } } } }",
        ".a { } @scope { @media all { @keyframes k { color: red } } }")]
    // A group in an @scope is a list of rules too, if there is no style rule around them.
    [InlineData(
        "@scope (.a) { @media all { color: red; .b { width: 2px } .c { width: 3px } } }",
        "@scope (.a) { @media all { .c { width: 3px; } } }")]
    public void A_Declaration_In_A_List_Of_Rules_Is_Dropped_With_The_Rule_After_It(string css, string expected)
    {
        var sheet = new CssParser().ParseStyleSheet(css);

        Assert.Equal("CSS1001", Assert.Single(sheet.Diagnostics).Code);
        Assert.Equal(expected, OneLine(sheet));
    }

    /// <summary>
    /// A rule without a selector is invalid, and so is all that is in it, also if there is a comma where the
    /// selectors belong. It matched nothing, but the rules nested in it were relative to nothing and so stood on
    /// their own: <c>{ a { width: 1px } }</c> was for every <c>a</c>. The layers in it counted as well.
    /// </summary>
    [Theory]
    [InlineData("{ a { width: 1px } }")]
    [InlineData("{ width: 1px; & a { width: 1px } height: 1px }")]
    [InlineData("{ @media all { a { width: 1px } } }")]
    [InlineData("{ @layer b; }")]
    [InlineData("{ @property --x { syntax: \"*\"; inherits: false } }")]
    [InlineData("{ { a { width: 1px } } }")]
    [InlineData("{ }")]
    [InlineData(", { a { width: 1px } }")]
    [InlineData(", /* c */ , { @layer b; }")]
    public void A_Rule_Without_A_Selector_Is_Dropped_With_All_That_Is_In_It(string faulty)
    {
        foreach (var (css, expected) in new[]
        {
            ("#", ""),
            ("p { top: 1px } /* c */ # i { left: 1px }", "p { top: 1px; } i { left: 1px; }"),
            ("@media all { # p { top: 1px } } i { left: 1px }", "@media all { p { top: 1px; } } i { left: 1px; }"),
            ("@layer a { @supports (top: 1px) { p { top: 1px } # } }", "@layer a { @supports (top: 1px) { p { top: 1px; } } }"),
            ("@keyframes k { # to { top: 1px } }", "@keyframes k { to { top: 1px; } }"),
        })
        {
            var source = css.Replace("#", faulty);
            var sheet = new CssParser().ParseStyleSheet(source);

            Assert.Equal(expected, OneLine(sheet));
            var diagnostic = Assert.Single(sheet.Diagnostics);
            Assert.Equal("CSS1001", diagnostic.Code);
            Assert.Equal(faulty, source.Substring(diagnostic.Range.Start, diagnostic.Range.Length));
        }

        // The declarations around it stay together in a style rule, as they do around other invalid rules.
        var nested = new CssParser().ParseStyleSheet($"p {{ top: 1px; {faulty} left: 1px }}");
        Assert.Equal("p { top: 1px; left: 1px; }", OneLine(nested));
        Assert.Empty(nested.Diagnostics);
    }

    /// <summary>
    /// A selector that is missing beside a comma makes the whole list invalid. It was left out, and the rule was for
    /// what the others match: <c>a, { width: 1px }</c> was for every <c>a</c>.
    /// </summary>
    [Theory]
    [InlineData("a, { width: 1px }")]
    [InlineData(", a { width: 1px }")]
    [InlineData("a,, b { width: 1px }")]
    [InlineData("a,\r\n\t, b { width: 1px }")]
    [InlineData("a, /* b */ { width: 1px }")]
    [InlineData("a:is(b, i), { width: 1px }")]
    [InlineData("a, { width: 1px; b { width: 1px } @media all { width: 1px } }")]
    public void A_Rule_With_A_Selector_Missing_In_Its_List_Is_Dropped(string faulty)
    {
        var source = $"@media all {{ {faulty} b {{ top: 1px }} }} @keyframes k {{ {faulty} to {{ top: 1px }} }} " +
            $"{faulty} p {{ top: 1px; {faulty} left: 1px; @media all {{ {faulty} right: 1px }} }}";
        var sheet = new CssParser().ParseStyleSheet(source);

        Assert.Equal(
            "@media all { b { top: 1px; } } @keyframes k { to { top: 1px; } } " +
            "p { top: 1px; left: 1px; } @media all { p { right: 1px; } }",
            OneLine(sheet));
        Assert.Equal(5, sheet.Diagnostics.Count);
        Assert.All(sheet.Diagnostics, diagnostic =>
        {
            Assert.Equal("CSS1001", diagnostic.Code);
            Assert.Equal(faulty, source.Substring(diagnostic.Range.Start, diagnostic.Range.Length));
        });
    }

    /// <summary>
    /// A comma in a string or a name separates nothing, an <c>:is()</c> or a <c>:where()</c> does without the entries
    /// that are not valid, and white space that is none in CSS is a name.
    /// </summary>
    [Theory]
    [InlineData("a, b")]
    [InlineData("a\\,")]
    [InlineData("[title=\",\"], a")]
    [InlineData("a:is(b,), a:where(, b,, i)")]
    [InlineData("a,\u00a0")]
    [InlineData("a, \u3000, b")]
    public void A_List_That_No_Selector_Is_Missing_In_Is_Kept(string selectors)
    {
        var sheet = new CssParser().ParseStyleSheet($"{selectors} {{ width: 1px }} p {{ {selectors} {{ width: 1px }} }}");

        Assert.Empty(sheet.Diagnostics);
        Assert.Equal(3, sheet.Rules.Count);
    }

    /// <summary>
    /// A <c>)</c> or <c>]</c> that closes nothing makes the selectors or the declaration it is in invalid, and what
    /// comes after that is read as ever, on any level. The brackets were counted, and with one closer too many no
    /// <c>{</c> and no <c>;</c> was found any more. <see cref="CssStrayCloserTests"/> has the details.
    /// </summary>
    [Theory]
    [InlineData(".b) { color: blue } .b { color: red }", "^.b { color: red; }", "CSS1001", ".b) { color: blue }")]
    [InlineData(
        ".b { color: red } .x] { top: 0 } .b { color: lime }",
        "^.b { color: red; } ^.b { color: lime; }", "CSS1001", ".x] { top: 0 }")]
    [InlineData(
        ".b { width: a); color: red } .c { margin: 0 }",
        "^.b { color: red; } ^.c { margin: 0; }", "CSS2001", "width: a)")]
    public void A_Closer_Too_Many_Spoils_Only_What_It_Is_In(string rules, string expected, string code, string faulty)
    {
        foreach (var (around, expectedAround, parent) in new[]
        {
            ("#", "#", ""),
            ("@media all { # }", "@media all { # }", ""),
            (".a { # }", ".a { } #", ".a "),
            (".a { @media all { # } }", ".a { } @media all { # }", ".a "),
        })
        {
            var source = around.Replace("#", rules);
            var sheet = new CssParser().ParseStyleSheet(source);

            Assert.Equal(expectedAround.Replace("#", expected.Replace("^", parent)), OneLine(sheet));
            var diagnostic = Assert.Single(sheet.Diagnostics);
            Assert.Equal(code, diagnostic.Code);
            Assert.Equal(faulty, source.Substring(diagnostic.Range.Start, diagnostic.Range.Length));
        }
    }

    [Theory]
    [InlineData("color: green; color: blue) ; width: 5px", "color: green; width: 5px;")]
    // The ) closes nothing in the [, and not the ( in front of that either. So the first ; is in the parentheses.
    [InlineData("color: green; --p: ( [ ) ] ; ) ; width: 5px", "color: green; width: 5px;")]
    [InlineData("color: green; --p: ( [ ) ] ; width: 5px", "color: green;")]
    public void So_Does_One_In_A_Style_Attribute(string block, string expected) =>
        Assert.Equal(expected, OneLine(CssSerializer.Serialize(new CssParser().ParseDeclarations(block))));

    /// <summary>
    /// Old pages have <c>&lt;!--</c> and <c>--&gt;</c> around the content of a <c>&lt;style&gt;</c>, to hide it from
    /// browsers that did not know the element. Between the rules of a sheet they are passed over (CSS Syntax 3,
    /// "consume a stylesheet's contents"). They were taken for the start of a selector, and the rule was lost.
    /// </summary>
    [Theory]
    [InlineData("<!-- a { top: 1px } p { top: 2px } -->", "a { top: 1px; } p { top: 2px; }")]
    [InlineData("<!--a{top:1px}-->p{top:2px}<!--", "a { top: 1px; } p { top: 2px; }")]
    [InlineData("<!--\r\n\ta { top: 1px }\r\n-->\r\n", "a { top: 1px; }")]
    [InlineData("<!----> --> <!-- /* c */ --> /* <!-- */ a { top: 1px }", "a { top: 1px; }")]
    [InlineData("<!-- @import url(a.css); --> @import url(b.css); a { top: 1px }", "@import url(a.css); @import url(b.css); a { top: 1px; }")]
    [InlineData("<!-- @media all { a { top: 1px } } -->", "@media all { a { top: 1px; } }")]
    [InlineData("<!-- @layer a; --> @layer b;", "@layer a; @layer b;")]
    [InlineData("<!-- -->", "")]
    public void A_Comment_Mark_Of_Html_Between_The_Rules_Of_A_Sheet_Is_Skipped(string css, string expected)
    {
        var sheet = new CssParser().ParseStyleSheet(css);

        Assert.Empty(sheet.Diagnostics);
        Assert.Equal(expected, OneLine(sheet));
        // No mark is a part of a rule's source.
        Assert.All(sheet.Rules, rule =>
        {
            var range = rule is CssStyleRule style ? style.Range : ((CssAtRule)rule).Range;
            Assert.Matches("^[@ap]", css[range.Start..]);
        });
    }

    /// <summary>An <c>@import</c> has to come before the other rules, but only before the valid ones.</summary>
    [Theory]
    [InlineData("{ a { width: 1px } }")]
    [InlineData("a) { width: 1px }")]
    [InlineData("a, { width: 1px }")]
    [InlineData("a: b { width: 1px }")]
    [InlineData("a; b { width: 1px }")]
    public void A_Rule_That_Is_Dropped_Does_Not_End_The_Imports(string dropped)
    {
        var sheet = new CssParser().ParseStyleSheet(dropped + " @import url(a.css); p { top: 1px } @import url(b.css);");

        Assert.Equal("@import url(a.css); p { top: 1px; }", OneLine(sheet));
        Assert.Equal(["CSS1001", "CSS1005"], sheet.Diagnostics.Select(static diagnostic => diagnostic.Code));
    }

    /// <summary>
    /// What is in an <c>@scope</c> is about its scoping root and not about the style rule around it. That is what
    /// <c>&amp;</c> and declarations stand for there, with no specificity (CSS Cascade 6 §"scope-effects" and
    /// §"scoped-declarations"), and what the other selectors are relative to without saying so.
    /// </summary>
    [Fact]
    public void A_Nested_Scope_Is_About_Its_Scoping_Root()
    {
        var sheet = new CssParser().ParseStyleSheet("""
            .btn {
                @scope (.x) {
                    color: red;
                    & > .y { width: 1px }
                    .y { width: 2px }
                    :scope { width: 3px }
                    @media all { color: blue }
                }
            }
            """);

        Assert.Empty(sheet.Diagnostics);
        Assert.Equal(
            ".btn { } @scope (.btn .x) { :where(:scope) { color: red; } :where(:scope) > .y { width: 1px; } " +
            ".y { width: 2px; } :scope { width: 3px; } @media all { :where(:scope) { color: blue; } } }",
            OneLine(sheet));
        var declarations = Assert.IsType<CssStyleRule>(Assert.IsType<CssAtRule>(sheet.Rules[1]).Rules[0]);
        Assert.Equal(default, Assert.Single(declarations.Selectors.Selectors).Specificity);
    }

    // The same selector on a style rule is an ordinary parent.
    [Fact]
    public void A_Rule_Nested_In_One_For_The_Scoping_Root_Is_Relative_To_It()
    {
        var sheet = new CssParser().ParseStyleSheet(":where(:scope) { @media all { .y { color: red } } }");

        Assert.Equal(":where(:scope) { } @media all { :where(:scope) .y { color: red; } }", OneLine(sheet));
    }

    /// <summary>
    /// The <c>&lt;scope-start&gt;</c> of an <c>@scope</c> in a style rule is relative to that rule, like the
    /// selector of a rule in its place. The <c>&lt;scope-end&gt;</c> is relative to the scoping root, for which
    /// <c>&amp;</c> stands there (CSS Nesting 1 §"nesting-at-scope"). Each still says so without the style rule.
    /// </summary>
    [Theory]
    [InlineData(".btn { @scope (.x) { } }", ".btn { } @scope (.btn .x) { }")]
    [InlineData(".btn { @scope (> .x, &.y, .dark &) { } }", ".btn { } @scope (.btn > .x, .btn.y, .dark .btn) { }")]
    [InlineData(".a, .b { @scope (.x) { } }", ".a, .b { } @scope (:is(.a, .b) .x) { }")]
    [InlineData(".btn { &.x { @media all { @scope (&) { } } } }", ".btn { } .btn.x { } @media all { @scope (.btn.x) { } }")]
    [InlineData(".btn { @scope (.x) to (.y, > .z, & + &) { } }", ".btn { } @scope (.btn .x) to (.y, > .z, :where(:scope) + :where(:scope)) { }")]
    [InlineData(".btn { @scope to (.y) { } }", ".btn { } @scope to (.y) { }")]
    [InlineData(".btn { @scope { } }", ".btn { } @scope { }")]
    [InlineData(@".btn { @scope ([title=""&""] .\&) { } }", @".btn { } @scope (.btn [title=""&""] .\&) { }")]
    // How daisyUI writes it
    [InlineData(".join{@scope(&){& :where(:scope>:first-child){width:1px}}}",
        ".join { } @scope (.join) { :where(:scope) :where(:scope>:first-child) { width: 1px; } }")]
    // In no style rule `&` is for the scoping root around the @scope, and that of the document outside of any.
    [InlineData("@scope (.x) to (.y) { }", "@scope (.x) to (.y) { }")]
    [InlineData("@scope (& > .x) to (&.y) { }", "@scope (:where(:scope) > .x) to (:where(:scope).y) { }")]
    [InlineData("@scope (.x) { @scope (& > .y, .z, > .w) { } }", "@scope (.x) { @scope (:where(:scope) > .y, .z, > .w) { } }")]
    // One that does not fit the grammar stays what it is.
    [InlineData(".btn { @scope () { } }", ".btn { } @scope () { }")]
    [InlineData(".btn { @scope (.x,) { } }", ".btn { } @scope (.x,) { }")]
    [InlineData(".btn { @scope (&) to(.y) { } }", ".btn { } @scope (&) to(.y) { }")]
    public void The_Prelude_Of_A_Nested_Scope_Stands_Without_The_Style_Rule(string css, string expected)
    {
        var sheet = new CssParser().ParseStyleSheet(css);

        Assert.Empty(sheet.Diagnostics);
        Assert.Equal(expected, OneLine(sheet));
        Assert.Equal(expected, OneLine(new CssParser().ParseStyleSheet(CssSerializer.Serialize(sheet))));
    }

    /// <summary>
    /// The body of an <c>@scope</c> holds declarations outside of style rules as well (CSS Cascade 6
    /// §"scoped-declarations"). They were dropped there with the rule after them.
    /// </summary>
    [Theory]
    [InlineData("@scope (.x) { color: red }", "@scope (.x) { :where(:scope) { color: red; } }")]
    [InlineData("@scope { color: red }", "@scope { :where(:scope) { color: red; } }")]
    [InlineData(
        "@scope (.x) { color: red; margin: 0; .y { width: 1px } color: blue; & { width: 2px } }",
        "@scope (.x) { :where(:scope) { color: red; margin: 0; } .y { width: 1px; } :where(:scope) { color: blue; } :where(:scope) { width: 2px; } }")]
    [InlineData(
        "@media all { @scope (.x) { @scope (.y) { color: red } } }",
        "@media all { @scope (.x) { @scope (.y) { :where(:scope) { color: red; } } } }")]
    [InlineData("@scope (.x) { ; .y { width: 1px }; .z { width: 2px } }", "@scope (.x) { .y { width: 1px; } .z { width: 2px; } }")]
    [InlineData(
        "@scope (.x) { color: red; @keyframes k { to { width: 1px } } margin: 0; @layer a; padding: 0 }",
        "@scope (.x) { :where(:scope) { color: red; } @keyframes k { to { width: 1px; } } :where(:scope) { margin: 0; } @layer a; :where(:scope) { padding: 0; } }")]
    // What else is in it is not changed.
    [InlineData(
        "@scope (.x) { > .y, :scope { width: 1px } @media all { + .z { width: 2px } & { width: 3px } } }",
        "@scope (.x) { > .y, :scope { width: 1px; } @media all { + .z { width: 2px; } :where(:scope) { width: 3px; } } }")]
    [InlineData(
        "@scope (.x) { @layer a, b; @keyframes k { from { width: 1px } 50% { width: 2px } } }",
        "@scope (.x) { @layer a, b; @keyframes k { from { width: 1px; } 50% { width: 2px; } } }")]
    public void A_Scope_Holds_What_A_Style_Rule_Does(string css, string expected)
    {
        var sheet = new CssParser().ParseStyleSheet(css);

        Assert.Empty(sheet.Diagnostics);
        Assert.Equal(expected, OneLine(sheet));
        Assert.Equal(expected, OneLine(new CssParser().ParseStyleSheet(CssSerializer.Serialize(sheet))));
    }

    [Theory]
    [InlineData(".a:is(.x,,.y), /**/ { color: red }", "")]
    [InlineData(".host { & :is(.x,.y), /**/ { color: red } }", ".host { }")]
    [InlineData("@scope (.x) { &, /**/ { color: red } }", "@scope (.x) { }")]
    public void Empty_Selector_Entries_Are_Reported_Before_Rewriting(string css, string expected)
    {
        var sheet = new CssParser().ParseStyleSheet(css);
        var diagnostic = Assert.Single(sheet.Diagnostics);
        Assert.Equal("CSS1001", diagnostic.Code);
        Assert.Contains("empty entry", diagnostic.Message);
        Assert.Equal(expected, OneLine(sheet));
    }

    [Theory]
    [InlineData(".a:is(.x,,.y), .b { color: red }", ".a:is(.x,,.y), .b { color: red; }")]
    [InlineData(".a,\u00a0 { color: red }", ".a { color: red; }")]
    public void Selector_Validation_Uses_Top_Level_Commas_And_Css_Whitespace(string css, string expected)
    {
        var sheet = new CssParser().ParseStyleSheet(css);
        Assert.Empty(sheet.Diagnostics);
        Assert.Equal(expected, OneLine(sheet));
    }

    /// <summary>
    /// A rule in an <c>@scope</c> is relative to its scoping root without saying so, and what is nested in it
    /// refers to that. So <c>&amp;</c> has to say so where it does not start the selector, and beside a
    /// <c>:scope</c>, which makes the selector an absolute one. In a list each selector is relative for itself.
    /// </summary>
    [Theory]
    [InlineData(".y", ".z", ".y .z")]
    [InlineData(".y", "&.z", ".y.z")]
    [InlineData("> .y", "> .z", "> .y > .z")]
    [InlineData(":scope > .y", ".z", ":scope > .y .z")]
    [InlineData("&", "&:hover", ":where(:scope):hover")]
    [InlineData(".y", ".z &", ".z :is(:where(:scope) .y)")]
    [InlineData("> .y", ":not(&)", ":not(:where(:scope) > .y)")]
    [InlineData(".y", "& + &", ":where(:scope) .y + :is(:where(:scope) .y)")]
    [InlineData(".y", ":scope", ":where(:scope) .y :scope")]
    [InlineData(".y", "&:not(:scope)", ":where(:scope) .y:not(:scope)")]
    [InlineData(".y:not(:scope)", ":scope", ".y:not(:scope) :scope")]
    [InlineData("> .y, .dark :scope", ".z", ":is(:where(:scope) > .y, .dark :scope) .z")]
    public void A_Rule_Nested_In_A_Scoped_One_Keeps_The_Scoping_Root(string parent, string nested, string expected)
    {
        var sheet = new CssParser().ParseStyleSheet($"@scope (.x) {{ {parent} {{ {nested} {{ width: 1px }} }} }}");

        var rule = Assert.IsType<CssStyleRule>(Assert.IsType<CssAtRule>(Assert.Single(sheet.Rules)).Rules[^1]);
        Assert.Equal(expected, Assert.Single(rule.Selectors.Selectors).Text);

        // The <scope-start> of an @scope in its place is relative in the same way.
        sheet = new CssParser().ParseStyleSheet($"@scope (.x) {{ {parent} {{ @scope ({nested}) {{ width: 1px }} }} }}");
        Assert.Equal($"({expected})", Assert.IsType<CssAtRule>(Assert.IsType<CssAtRule>(Assert.Single(sheet.Rules)).Rules[^1]).Prelude);
    }

    /// <summary>
    /// Outside of style rules a <c>&amp;</c> has no parent to stand for. It stays in the selector, which has the
    /// text of a browser's <c>selectorText</c> then, and has no weight. What is nested refers to it as to any parent.
    /// </summary>
    [Theory]
    [InlineData("& { width: 1px }", "& { width: 1px; }", 0)]
    [InlineData("@media all { .x & > .y { width: 1px } }", "@media all { .x & > .y { width: 1px; } }", 2)]
    [InlineData("& { .x { width: 1px } }", "& { } & .x { width: 1px; }", 1)]
    [InlineData("& { > .x { width: 1px } .y & { width: 2px } }", "& { } & > .x { width: 1px; } .y & { width: 2px; }", 1)]
    [InlineData("& { @media all { width: 1px } }", "& { } @media all { & { width: 1px; } }", 0)]
    public void A_Nesting_Selector_Outside_Of_A_Style_Rule_Stays(string css, string expected, int classes)
    {
        var sheet = new CssParser().ParseStyleSheet(css);

        Assert.Empty(sheet.Diagnostics);
        Assert.Equal(expected, OneLine(sheet));
        var last = sheet.Rules[^1] is CssAtRule group ? group.Rules[^1] : sheet.Rules[^1];
        Assert.Equal(new CssSpecificity(0, classes, 0), Assert.Single(Assert.IsType<CssStyleRule>(last).Selectors.Selectors).Specificity);
    }

    [Theory]
    [InlineData(".a", true)]
    [InlineData("> :scope", true)]
    [InlineData(" + :scope", true)]
    [InlineData(".a .b::before:hover", true)]
    [InlineData("[title=':scope']", true)]
    [InlineData(@".a\:scope", true)]
    [InlineData(":scope-x", true)]
    [InlineData("::scope", true)]
    [InlineData(":scope", false)]
    [InlineData(".a:SCOPE.b", false)]
    [InlineData(@":\73 cope .a", false)]
    [InlineData(".a :not(.b, .c:where(:scope))", false)]
    [InlineData("::part(x):is(:scope)", false)]
    [InlineData(":is(:bogus(:scope), .a)", false)]
    public void A_Selector_Is_Relative_To_The_Scoping_Root_Unless_It_Names_That(string selector, bool isRelative) =>
        Assert.Equal(isRelative, CssSelectorParser.IsRelativeToScope(selector));

    /// <summary>
    /// The selector of a nested rule is made an absolute one, which does not tell whether the rule around it was
    /// valid. So each rule knows that one, as it is written, on either side of a group and of an <c>@scope</c>.
    /// </summary>
    [Fact]
    public void A_Nested_Rule_Knows_The_Rule_Around_It()
    {
        var sheet = new CssParser().ParseStyleSheet("""
            .a/*,*/, :b {
                .y & { @media all { top: 0; > .z { top: 1px } } left: 0 }
                @scope (.s) { bottom: 0; @layer l; .t { &-u { .v { } } } @media all { @keyframes k { to { } } } }
            }
            @media all { .w { } }
            @scope (.x) { > .y { & { } } }
            .p { @scope (.r) { @layer q
            """);

        Assert.Equal(
            [
                ".a, :b",
                ".y :is(.a, :b) < .a, :b",
                "@media all < .y & < .a, :b",
                ".y :is(.a, :b) < .y & < .a, :b",
                ".y :is(.a, :b) > .z < .y & < .a, :b",
                ".y :is(.a, :b) < .y & < .a, :b",
                "@scope (:is(.a, :b) .s) < .a, :b",
                ":where(:scope) < .a, :b",
                "@layer l < .a, :b",
                ".t < .a, :b",
                ":is() < .t < .a, :b",
                ":is() .v < &-u < .t < .a, :b",
                "@media all < .a, :b",
                "@keyframes k < .a, :b",
                "to < .a, :b",
                "@media all",
                ".w",
                "@scope (.x)",
                "> .y",
                "> .y < > .y",
                ".p",
                "@scope (.p .r) < .p",
                "@layer q < .p",
            ],
            Describe(sheet.Rules));

        static IEnumerable<string> Describe(IEnumerable<CssRule> rules) => rules.SelectMany(static rule =>
        {
            var text = rule is CssAtRule group ? $"@{group.Name} {group.Prelude}"
                : string.Join(", ", ((CssStyleRule)rule).Selectors.Selectors);
            for (var parent = rule.ParentRule; parent is not null; parent = parent.ParentRule)
                text += " < " + parent.SelectorText;
            return Describe((rule as CssAtRule)?.Rules ?? []).Prepend(text);
        });
    }

    [Fact]
    public void Declarations_After_A_Nested_Rule_Have_A_Source_Range_Of_Their_Own()
    {
        const string css = ".a { top: 0; .b { top: 1px } left: 0; ; right: 0 }";
        var sheet = new CssParser().ParseStyleSheet(css);

        Assert.Equal(
            [css, ".b { top: 1px }", "left: 0; ; right: 0"],
            sheet.Rules.Cast<CssStyleRule>().Select(static rule => css.Substring(rule.Range.Start, rule.Range.Length)));
    }

    [Fact]
    public void Nested_Declarations_And_What_Is_Wrong_With_Them_Have_Their_Source_Range()
    {
        const string css = ".a { width: 1px } .btn { @media all { & { width: 2px } color: red; nonsense; margin: 0 } }";
        var sheet = new CssParser().ParseStyleSheet(css);

        string Source(CssSourceRange range) => css.Substring(range.Start, range.Length);
        var rule = Assert.IsType<CssStyleRule>(Assert.IsType<CssAtRule>(sheet.Rules[^1]).Rules[^1]);
        Assert.Equal(["color", "margin"], rule.Declarations.Declarations.Select(static declaration => declaration.Name));
        Assert.Equal("color: red; nonsense; margin: 0", Source(rule.Range));
        var diagnostic = Assert.Single(sheet.Diagnostics);
        Assert.Equal("CSS2001", diagnostic.Code);
        Assert.Equal("nonsense", Source(diagnostic.Range));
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
    /// <c>&amp;</c> is <c>:is()</c> around the parent's selector (CSS Nesting 1). The text of the selector alone
    /// takes its place only where that means the same: at the start, also of a selector in an argument other than
    /// that of <c>:has()</c>, or for a parent that is one compound. A name right behind the <c>&amp;</c> is
    /// invalid, as only Sass makes a class name of <c>&amp;-primary</c>.
    /// </summary>
    [Theory]
    [InlineData(".nav .item", "&:hover", ".nav .item:hover")]
    [InlineData(".nav .item", "& + &", ".nav .item + :is(.nav .item)")]
    [InlineData(".nav .item", ".dark &", ".dark :is(.nav .item)")]
    [InlineData(".nav .item", ":has(&)", ":has(:is(.nav .item))")]
    [InlineData(".nav .item", "p:has(> b, &)", "p:has(> b, :is(.nav .item))")]
    [InlineData(".nav .item", "a:not(&)", "a:not(.nav .item)")]
    [InlineData(".nav .item", ":is(.x, & > b)", ":is(.x, .nav .item > b)")]
    [InlineData(".nav .item", "a:not(.x &)", "a:not(.x :is(.nav .item))")]
    [InlineData(".nav .item", @".x\(&", @".x\(:is(.nav .item)")]
    [InlineData(".wrap .btn", ".wrap &", ".wrap :is(.wrap .btn)")]
    [InlineData(".wrap .btn", "&.x", ".wrap .btn.x")]
    [InlineData(".wrap .btn", "& > .y", ".wrap .btn > .y")]
    [InlineData("li:nth-child(2n + 1)", ".dark &", ".dark li:nth-child(2n + 1)")]
    [InlineData("li", ".x&", ".x:is(li)")]
    [InlineData("li", @".a\31 &", @".a\31 :is(li)")]
    [InlineData(".item", ".x&", ".x.item")]
    [InlineData(".item", "+ &", ".item + .item")]
    [InlineData(".item", "&-primary", ":is()")]
    public void Nested_Selector_Reads_The_Nesting_Selector_As_Is_Around_The_Parent(string parent, string nested, string expected)
    {
        var sheet = new CssParser().ParseStyleSheet(parent + " { " + nested + " { color: red; } }");

        var rule = Assert.IsType<CssStyleRule>(sheet.Rules[^1]);
        Assert.Equal(expected, Assert.Single(rule.Selectors.Selectors).Text);
    }
}
