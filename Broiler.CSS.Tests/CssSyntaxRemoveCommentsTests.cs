namespace Broiler.CSS.Tests;

/// <summary>
/// <see cref="CssSyntax.RemoveComments"/> takes out what a browser reads as a comment and nothing else. It
/// looked for <c>/*</c> wherever it was, so <c>content: "/* x */"</c> was <c>""</c>, <c>content: "a/*b"</c>
/// lost the end of its string and <c>url(http://x.test/a/*b.png)</c> the end of its address.
/// </summary>
public sealed class CssSyntaxRemoveCommentsTests
{
    [Theory]
    [InlineData("1px /* c */ 2px", "1px  2px")]
    [InlineData("a/* c */.b", "a.b")]
    [InlineData("/**/a/***//* /* */b/* c", "ab")]
    [InlineData("a/*/b*/c", "ac")]
    [InlineData("a/b * c*/", "a/b * c*/")]
    // What is in a comment opens no string.
    [InlineData("/* don't */a/* \" */b", "ab")]
    // A comment follows a string, a url and an escape like anything else.
    [InlineData("\"a\"/* c */'b'/* c */", "\"a\"'b'")]
    [InlineData(@"""a\\""/* c */", @"""a\\""")]
    [InlineData("url(a/*b)/* c */ url( \"a\" /* c */ )", "url(a/*b) url( \"a\"  )")]
    [InlineData(@".a\""b/* c */", @".a\""b")]
    // A newline ends a string that is left open.
    [InlineData("\"a\n/* c */b", "\"a\nb")]
    // Only url has an address without quotes, and not a longer name that ends in it.
    [InlineData("(a/*c*/) my-url(a/*c*/) curl(a/*c*/)", "(a) my-url(a) curl(a)")]
    [InlineData(@"\:url(a/*c*/)", @"\:url(a)")]
    public void A_Comment_Is_Removed(string text, string expected) =>
        Assert.Equal(expected, CssSyntax.RemoveComments(text));

    [Theory]
    [InlineData("/* c */1px/**/2px/* c */", " 1px 2px ")]
    // There is nothing to keep apart where the text ends in a comment that is left open.
    [InlineData("1px/**/2px/* c", "1px 2px")]
    public void A_Comment_Leaves_Its_Replacement(string text, string expected) =>
        Assert.Equal(expected, CssSyntax.ReplaceComments(text, " "));

    /// <summary>
    /// A comment in a declaration or a prelude leaves a space where it is all that keeps two tokens apart, and nothing anywhere else.
    /// </summary>
    [Theory]
    [InlineData("margin: 1px/**/2px/**/-3px", "margin: 1px 2px -3px")]
    [InlineData("1px/* a *//* b */2px", "1px 2px")]
    [InlineData("1/**/.5px 1/**/% 1/**/px", "1 .5px 1 % 1 px")]
    [InlineData("#/**/f00 #f/**/00 re/**/d", "# f00 #f 00 re d")]
    [InlineData("rgb/**/(0 0 0) a-/**/b -/**/1px +/**/.5px", "rgb (0 0 0) a- b - 1px + .5px")]
    [InlineData("calc(2//**/*/**/3)", "calc(2/ *3)")]
    // These are two tokens as they are.
    [InlineData("1px/**/,/**/2px 1px/**/#f00 1px/**/+2px \"a\"/**/\"b\"", "1px,2px 1px#f00 1px+2px \"a\"\"b\"")]
    [InlineData("calc(1px)/**/2px url(a.png)/**/b 50%/**/a", "calc(1px)2px url(a.png)b 50%a")]
    [InlineData("1px /**/2px/**/ 3px", "1px 2px 3px")]
    // A calculation would take a sign with white space on both sides for an operator.
    [InlineData("calc(1px/**/+ 2px) calc(1px/**/- 2px)", "calc(1px+ 2px) calc(1px- 2px)")]
    [InlineData("calc(1px +/**/2px) calc(1px -/**/2px)", "calc(1px +2px) calc(1px -2px)")]
    [InlineData("calc(1px/**/-2px) max(1px/**/-.5px)", "calc(1px -2px) max(1px -.5px)")]
    // The first space ends the escape, and is no part of the text then.
    [InlineData(@"\61/**/b \61 /**/b", @"\61  b \61   b")]
    [InlineData(@"\61/**//**/b \61/**/ b \61/**/(b)", @"\61  b \61   b \61  (b)")]
    [InlineData(@"\61/**/.b \61/**/, b", @"\61.b \61, b")]
    [InlineData("a/**/.b a1/**/.b a./**/b a-/**/.b", "a.b a1.b a.b a-.b")]
    // A number can take the place of the function.
    [InlineData("+/**/var(--x)", "+ var(--x)")]
    [InlineData("/**/1px/**/", "1px")]
    [InlineData("1px/**//* c", "1px")]
    [InlineData("\"1/**/2\" url(1/**/2)", "\"1/**/2\" url(1/**/2)")]
    public void A_Comment_Keeps_Tokens_Apart(string text, string expected) =>
        Assert.Equal(expected, CssSyntax.RemoveCommentsBetweenTokens(text));

    [Theory]
    [InlineData("\"/* x */\"")]
    [InlineData("\"a/*b\"")]
    [InlineData("'a/*b' '*/'")]
    [InlineData("'\"/*'")]
    [InlineData(@"""\""/* x */""")]
    // An escaped newline does not end the string, nor does the one that ends a hex escape.
    [InlineData("\"a\\\n/* x */\"")]
    [InlineData("\"a\\\r\n/* x */\"")]
    [InlineData("\"\\61\n/* x */\"")]
    [InlineData("\"\\61\r\n/* x */\"")]
    public void A_String_Has_No_Comments(string text) => Assert.Equal(text, CssSyntax.RemoveComments(text));

    [Theory]
    [InlineData("url(http://x.test/a/*b.png)")]
    [InlineData("url(http://x.test/a/*b*/c.png), url(/*)")]
    [InlineData("url(\"http://x.test/a/*b*/c.png\")")]
    [InlineData("URL( \n/*b.png\t )")]
    [InlineData(@"url(a\)/*b)")]
    [InlineData(@"url(a\20 b/*c)")]
    [InlineData(":url(/*b)")]
    [InlineData("url(a/*b")]
    public void A_Url_Has_No_Comments(string text) => Assert.Equal(text, CssSyntax.RemoveComments(text));

    /// <summary>
    /// An unquoted url with a space, a quote or a parenthesis in it is an error, and a browser drops the
    /// declaration. Pages have them, and the comments in them are removed as they always were.
    /// </summary>
    [Theory]
    [InlineData("url(/* it's */ a.png)", "url( a.png)")]
    [InlineData("url(/* (1) */a.png)", "url(a.png)")]
    [InlineData("url(data:image/svg+xml,<svg fill='red'>/* c */</svg>)", "url(data:image/svg+xml,<svg fill='red'></svg>)")]
    public void An_Invalid_Url_Is_Read_As_Before(string text, string expected) =>
        Assert.Equal(expected, CssSyntax.RemoveComments(text));

    /// <summary>
    /// What finds the end of a declaration and of a rule skips comments too, and took the <c>/*</c> of an
    /// unquoted url for one that is left open. All that came after it was lost.
    /// </summary>
    [Theory]
    [InlineData("url(http://x.test/a/*b.png)")]
    [InlineData("url(http://x.test/a/*b[0]{.png), url(\"c*/d.png\")")]
    [InlineData("\"a/*b\"")]
    [InlineData("url(/* it's */ a.png)", "url( a.png)")]
    [InlineData("url(/* (1); */a.png)", "url(a.png)")]
    [InlineData(
        "url(data:image/svg+xml,<svg><style>/* c */</style><path transform='rotate(4)'/></svg>)",
        "url(data:image/svg+xml,<svg><style></style><path transform='rotate(4)'/></svg>)")]
    public void What_Follows_A_Value_Is_Still_Read(string value, string? expected = null)
    {
        var declarations = $"--v: {value}; color: green";
        AssertDeclarations(new CssParser().ParseDeclarations(declarations));

        var sheet = new CssParser().ParseStyleSheet(
            $"@font-face {{ {declarations} }} a {{ {declarations}; b {{ {declarations} }} }} p {{ {declarations} }}");

        Assert.Empty(sheet.Diagnostics);
        Assert.Equal(["a", "a b", "p"], sheet.Rules.OfType<CssStyleRule>().Select(rule => Assert.Single(rule.Selectors.Selectors).Text));
        Assert.All(sheet.Rules, rule => AssertDeclarations(rule is CssStyleRule style ? style.Declarations : ((CssAtRule)rule).Declarations!));

        void AssertDeclarations(CssDeclarationBlock block)
        {
            Assert.Equal(["--v", "color"], block.Declarations.Select(declaration => declaration.Name));
            Assert.Equal(expected ?? value, block.GetPropertyValue("--v"));
            Assert.Equal("green", block.GetPropertyValue("color"));
        }
    }

    /// <summary>A url is looked at once, however many are opened inside one another.</summary>
    [Theory]
    [InlineData("url(")]
    [InlineData("url(/*")]
    [InlineData("url( ")]
    public async Task Many_Open_Urls_Are_Read_Quickly(string open)
    {
        var text = "/**/" + string.Concat(Enumerable.Repeat(open, 200_000));

        var reading = Task.Run(
            () =>
            {
                CssSyntax.RemoveComments(text);
                new CssParser().ParseStyleSheet("a { color: " + text);
            },
            TestContext.Current.CancellationToken);

        await reading.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
    }
}
