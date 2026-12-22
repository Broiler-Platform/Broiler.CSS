namespace Broiler.CSS.Tests;

/// <summary>
/// A <c>)</c>, <c>]</c> or <c>}</c> that closes nothing is a token like any other (CSS Syntax 3, "consume a
/// component value"). It makes the declaration or the rule it is in invalid, and those after it are read as ever.
/// They were lost: up to the end of the block, or of the sheet if it was in front of a block.
/// </summary>
public sealed class CssStrayCloserTests
{
    [Theory]
    [InlineData("width: 1px)")]
    [InlineData("width: 1px]")]
    [InlineData("width: ) 1px")]
    [InlineData("width: (1px))")]
    [InlineData("width: 1px) !important")]
    [InlineData("width: 1px !important)")]
    // Within another bracket
    [InlineData("width: calc(1px])")]
    [InlineData("width: calc(1px})")]
    [InlineData("width: [1px)]")]
    [InlineData("--x: (a]; b)")]
    [InlineData("--x: [a); b]")]
    [InlineData("--x: ({)}; b)")]
    // Not even a custom property may have one.
    [InlineData("--x: a)")]
    [InlineData("--x: (a])")]
    [InlineData("--x: )")]
    [InlineData("--x): a")]
    [InlineData(") width: 1px")]
    [InlineData(")")]
    // This url ends at its first parenthesis.
    [InlineData("background: url(/*)*/)")]
    [InlineData("background: url(a.png)) no-repeat")]
    public void A_Declaration_With_One_Is_Dropped_Alone(string faulty)
    {
        var block = $"top: 1px; {faulty}; color: green";

        var parser = new CssParser();
        Assert.Equal("top: 1px; color: green;", OneLine(CssSerializer.Serialize(parser.ParseDeclarations(block))));

        // The parser goes through the block of a style rule in another way.
        foreach (var (css, expected) in new[]
        {
            ("a { # } p { left: 1px }", "a { # } p { left: 1px; }"),
            ("a { b { # } } p { left: 1px }", "a { } a b { # } p { left: 1px; }"),
            ("a { @media all { # } } p { left: 1px }", "a { } @media all { a { # } } p { left: 1px; }"),
            ("@font-face { # } p { left: 1px }", "@font-face { # } p { left: 1px; }"),
            ("@keyframes k { to { # } } p { left: 1px }", "@keyframes k { to { # } } p { left: 1px; }"),
        })
        {
            var source = css.Replace("#", block);
            var sheet = parser.ParseStyleSheet(source);

            Assert.Equal(expected.Replace("#", "top: 1px; color: green;"), OneLine(CssSerializer.Serialize(sheet)));
            AssertReported(sheet, "CSS2001", faulty, source);
        }
    }

    // The ] is in the parentheses and does not close the [ in front of them, so that takes in the rest.
    [Theory]
    [InlineData("--x: [(])")]
    [InlineData("--x: (a]")]
    public void One_In_What_Is_Left_Open_Leaves_Nothing_Of_The_Rest(string faulty)
    {
        var block = $"top: 1px; {faulty}; color: green";

        Assert.Equal("top: 1px;", OneLine(CssSerializer.Serialize(new CssParser().ParseDeclarations(block))));
        Assert.Equal("a { top: 1px; }",
            OneLine(CssSerializer.Serialize(new CssParser().ParseStyleSheet($"a {{ {block} }} p {{ left: 1px }}"))));
    }

    // An open function takes in the brace of its rule and the rules after it. If there is only that brace, the
    // value stays as it is written, see CssStyleEngineCalculationTests, unless it is that of a custom property.
    [Theory]
    [InlineData("a { top: 1px; width: calc(1px } p { left: 1px }", "a { top: 1px; }")]
    [InlineData("a { top: 1px; width: calc(1px } p { left: 1px } }", "a { top: 1px; }")]
    [InlineData("@media all { a { top: 1px; width: calc(1px } }", "@media all { a { top: 1px; width: calc(1px } }; } }")]
    public void The_Brace_Of_The_Rule_In_An_Open_Function_Counts_If_More_Follows(string css, string expected) =>
        Assert.Equal(expected, OneLine(CssSerializer.Serialize(new CssParser().ParseStyleSheet(css))));

    // In a style rule this brace would close the block.
    [Theory]
    [InlineData("width: 1px}; color: green", "color: green;")]
    [InlineData("--x: a}; color: green", "color: green;")]
    [InlineData("top: 1px; } color: green", "top: 1px;")]
    [InlineData("top: 1px; }; color: green", "top: 1px; color: green;")]
    public void A_Brace_In_A_Style_Attribute_Closes_Nothing(string block, string expected) =>
        Assert.Equal(expected, OneLine(CssSerializer.Serialize(new CssParser().ParseDeclarations(block))));

    [Theory]
    [InlineData("\")]}\"")]
    [InlineData("'\\')'")]
    [InlineData(@"\) \] \}")]
    [InlineData("a /* )]} */", "a")]
    [InlineData("(a [b {c}])")]
    [InlineData("url(a]b.png) url(a}b.png)")]
    [InlineData("url(a[b.png) url(a{b.png)")]
    [InlineData("url(\"a)b.png\")")]
    // It is a url for the comment in front of it, which leaves nothing in its place.
    [InlineData("a/* c */url(b]c.png)", "aurl(b]c.png)")]
    // Browsers reject such an address, but there are pages with one, and its brackets have their closers.
    [InlineData("url(data:image/svg+xml,<svg fill='red'>(a)</svg>)")]
    public void A_Closer_That_Is_Text_Or_Closes_Something_Is_None(string value, string? expected = null)
    {
        AssertDeclarations(new CssParser().ParseDeclarations($"--x: {value}; color: green"));

        var sheet = new CssParser().ParseStyleSheet($"a {{ --x: {value}; color: green }} p {{ left: 1px }}");
        Assert.Empty(sheet.Diagnostics);
        Assert.Equal(2, sheet.Rules.Count);
        AssertDeclarations(Assert.IsType<CssStyleRule>(sheet.Rules[0]).Declarations);

        void AssertDeclarations(CssDeclarationBlock block)
        {
            Assert.Equal(["--x", "color"], block.Declarations.Select(static declaration => declaration.Name));
            Assert.Equal(expected ?? value, block.GetPropertyValue("--x"));
            Assert.Equal("green", block.GetPropertyValue("color"));
        }
    }

    /// <summary>
    /// A list of selectors with a stray closer is invalid as a whole, as is the prelude of nearly every at-rule.
    /// Reading on behind it must not make a rule of <c>a), b</c> that is for each <c>a</c> and each <c>b</c>, nor
    /// declare the layer <c>b</c>.
    /// </summary>
    [Theory]
    [InlineData("a) { width: 1px }")]
    [InlineData("a] { width: 1px }")]
    [InlineData(") { width: 1px }")]
    [InlineData("a), b { width: 1px }")]
    [InlineData("a, b) { width: 1px }")]
    [InlineData("a:not(b]) { width: 1px }")]
    [InlineData("a:not(b}, i) { width: 1px }")]
    [InlineData("a[title=b)] { width: 1px }")]
    [InlineData("a) { b { width: 1px } color: red; }")]
    [InlineData("@layer a), b;")]
    [InlineData("@layer a) { a { width: 1px } }")]
    [InlineData("@supports (width: 1px)) { a { width: 1px } }")]
    [InlineData("@container (width > 1px]), (width > 1px) { a { width: 1px } }")]
    [InlineData("@font-face ) { font-family: a }")]
    [InlineData("@page :first) { margin: 1px }")]
    [InlineData("@keyframes a) { from { width: 1px } }")]
    [InlineData("@namespace a) url(b);")]
    [InlineData("@unknown );")]
    public void A_Rule_With_One_In_Its_Prelude_Is_Dropped_Alone(string faulty)
    {
        foreach (var (css, expected) in new[]
        {
            ("p { top: 1px } # i { left: 1px }", "p { top: 1px; } i { left: 1px; }"),
            ("@media all { p { top: 1px } # i { left: 1px } }", "@media all { p { top: 1px; } i { left: 1px; } }"),
            // The declarations around it stay together.
            ("p { top: 1px; # left: 1px }", "p { top: 1px; left: 1px; }"),
        })
        {
            var source = css.Replace("#", faulty);
            var sheet = new CssParser().ParseStyleSheet(source);

            Assert.Equal(expected, OneLine(CssSerializer.Serialize(sheet)));
            AssertReported(sheet, "CSS1001", faulty, source);
        }
    }

    // One brace too many is a part of the rule after it.
    [Fact]
    public void A_Brace_Between_Rules_Drops_The_Next_One()
    {
        const string css = "p { top: 1px }} a, b { width: 1px } i { left: 1px }";
        var sheet = new CssParser().ParseStyleSheet(css);

        Assert.Equal("p { top: 1px; } i { left: 1px; }", OneLine(CssSerializer.Serialize(sheet)));
        AssertReported(sheet, "CSS1001", "} a, b { width: 1px }", css);
    }

    [Fact]
    public void A_Keyframe_With_One_Is_Dropped_Alone()
    {
        var sheet = new CssParser().ParseStyleSheet("@keyframes k { from) { top: 1px } 50% { top: 2px } to { top: 3px } }");

        Assert.Equal("@keyframes k { 50% { top: 2px; } to { top: 3px; } }", OneLine(CssSerializer.Serialize(sheet)));
    }

    // Only the query with the stray closer is invalid, so what the rule does is for the evaluation of its list to say.
    [Theory]
    [InlineData("@media print), screen { a { top: 1px; } }")]
    [InlineData("@import \"a.css\" print), screen;")]
    [InlineData("@custom-media --m print), screen;")]
    public void A_Rule_With_One_In_A_Media_Query_Is_Kept(string rule)
    {
        var sheet = new CssParser().ParseStyleSheet(rule + " p { left: 1px }");

        Assert.Empty(sheet.Diagnostics);
        Assert.Equal(rule + " p { left: 1px; }", OneLine(CssSerializer.Serialize(sheet)));
    }

    // At the end of the sheet there may be neither a semicolon nor a closing brace.
    [Theory]
    [InlineData("a { top: 1px; width: 1px)", "a { top: 1px; }")]
    [InlineData("p { top: 1px } a) { width: 1px", "p { top: 1px; }")]
    [InlineData("p { top: 1px } @layer a), b", "p { top: 1px; }")]
    [InlineData("p { top: 1px } @layer a) { a { width: 1px }", "p { top: 1px; }")]
    public void One_In_The_Last_Declaration_Or_Rule_Leaves_What_Is_Before(string css, string expected)
    {
        var sheet = new CssParser().ParseStyleSheet(css);

        Assert.Equal(expected, OneLine(CssSerializer.Serialize(sheet)));
        Assert.All(sheet.Diagnostics, diagnostic => Assert.Equal(css.Length, diagnostic.Range.Start + diagnostic.Range.Length));
    }

    private static string OneLine(string css) =>
        string.Join(' ', css.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    private static void AssertReported(CssStyleSheet sheet, string code, string faulty, string source)
    {
        var diagnostic = Assert.Single(sheet.Diagnostics);
        Assert.Equal(code, diagnostic.Code);
        Assert.Equal(faulty, source.Substring(diagnostic.Range.Start, diagnostic.Range.Length));
    }
}
