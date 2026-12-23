using Broiler.Dom;

namespace Broiler.CSS.Dom.Tests;

/// <summary>
/// A declaration with a malformed <c>var()</c> or <c>env()</c> is invalid when it is parsed (CSS Variables 1 §3),
/// whatever its property, and an earlier one counts. Where all of them are well-formed, it is valid until they are
/// substituted.
/// <para>
/// REGRESSION GUARD: the text <c>var(</c> was enough for a declaration to be kept. Momentum UI ships
/// <c>color: var(inherit, #00853C)</c>, which won over the color before it and was the color as it is written.
/// </para>
/// </summary>
/// <remarks>
/// The expected values are the ones Chromium 159 computes. <see cref="CssStyleEngineInvalidVariableTests"/> has what
/// is invalid only once it is substituted.
/// </remarks>
public sealed class CssStyleEngineVariableSyntaxTests
{
    /// <summary>The value of <paramref name="property"/> on a <c>p</c> in a teal <c>div</c>, to the renderer and to a script.</summary>
    private static string? ValueOf(string property, string css, string? inlineStyle = null)
    {
        var document = new DomDocument();
        var html = document.CreateElement("html");
        document.AppendChild(html);
        var div = document.CreateElement("div");
        div.SetAttribute("style", "color: teal; --red: red");
        html.AppendChild(div);
        var paragraph = document.CreateElement("p");
        paragraph.Id = "p";
        if (inlineStyle is not null)
            paragraph.SetAttribute("style", inlineStyle);
        div.AppendChild(paragraph);

        var engine = new CssStyleEngine();
        engine.AddStyleSheet(new CssParser().ParseStyleSheet(css));
        var computed = engine.GetComputedStyle(paragraph).GetPropertyValue(property);
        Assert.Equal(computed, engine.GetCascadedStyle(paragraph, includeInlineStyle: true).GetValueOrDefault(property, computed));
        return computed;
    }

    /// <summary>
    /// Asserts what <c>color</c> is with <paramref name="value"/> declared after <c>green</c>, in a <c>style</c>
    /// attribute and in a sheet, and that both answers about support agree with it.
    /// </summary>
    private static void AssertColor(string expected, string value)
    {
        Assert.Equal(expected, ValueOf("color", "", $"color: green; color: {value}"));
        Assert.Equal(expected, ValueOf("color", $"p {{ color: green; color: {value}; }}"));

        var isValid = expected != "green";
        foreach (var property in new[] { "color", "width", "margin", "--a" })
        {
            Assert.Equal(isValid, CssDeclarationValidator.IsAcceptableDeclarationValue(property, value));
            Assert.Equal(isValid, CssStyleEngine.EvaluatesSupportsCondition($"({property}: {value})"));
            Assert.Equal(isValid ? "red" : "green",
                ValueOf("color", $"p {{ color: green }} @supports ({property}: {value}) {{ p {{ color: red }} }}"));
        }

        // A custom property has the earlier value too, or any other than that.
        foreach (var custom in new[] { ValueOf("--a", "", $"--a: 1; --a: {value}"), ValueOf("--a", $"p {{ --a: 1; --a: {value}; }}") })
            Assert.Equal(!isValid, custom == "1");
    }

    [Theory]
    // No name of a custom property
    [InlineData("var()")]
    [InlineData("var( )")]
    [InlineData("var(,)")]
    [InlineData("var(, red)")]
    [InlineData("var(x)")]
    [InlineData("VAR(x, red)")]
    [InlineData("var(inherit, #00853C)")]
    [InlineData("var(-x, red)")]
    [InlineData("var(--)")]
    [InlineData("var(--, red)")]
    [InlineData("var(1, red)")]
    [InlineData("var(\"--x\", red)")]
    [InlineData("var((--x), red)")]
    [InlineData("var(var(--x), red)")]
    // Something else beside it
    [InlineData("var(--x y)")]
    [InlineData("var(--x 1, red)")]
    [InlineData("var(--x --y, red)")]
    [InlineData("var(--x: red)")]
    [InlineData("var(--x.y, red)")]
    [InlineData("var(--x(), red)")]
    [InlineData("var(--x var(--y), red)")]
    [InlineData("var(--x;, red)")]
    [InlineData("var(--x!, red)")]
    // A fallback that is no <declaration-value>
    [InlineData("var(--x, red;)")]
    [InlineData("var(--x, a; b)")]
    [InlineData("var(--x, red !important)")]
    [InlineData("var(--x, var(--y, !))")]
    [InlineData("var(--x, [var(--y, ;)])")]
    [InlineData("var(--x, url(a b))")]
    [InlineData("var(--x, url(a\"b\"))")]
    [InlineData("var(--x, url(a(b)))")]
    [InlineData("var(--x, (url(a b)))")]
    // One malformed function is enough, wherever it is.
    [InlineData("red var(x)")]
    [InlineData("# var(x)")]
    [InlineData("#a env(1px)")]
    [InlineData("var(--red) var(x)")]
    [InlineData("var(x) var(--red)")]
    [InlineData("var(--red)var(x)")]
    [InlineData("inherit var(x)")]
    [InlineData("rgb(var(x), 0, 0)")]
    [InlineData("calc(1px * (1 + var(x)))")]
    [InlineData("[var(x)]")]
    [InlineData("(var(x))")]
    [InlineData("foo([{(var(x))}])")]
    [InlineData("url(\"a\" var(x))")]
    [InlineData("url(var(x))")]
    [InlineData("var(--x, var(y))")]
    [InlineData("var(--red, var(y))")]
    [InlineData("var(--x, var(--y, var()))")]
    [InlineData("var(--x, rgb(var(y), 0, 0))")]
    [InlineData("var(--x, { a: var(y) })")]
    [InlineData("var(--x, env(1))")]
    [InlineData("env(x, var(y))")]
    // An env() takes a name and integers that are not below 0.
    [InlineData("env()")]
    [InlineData("env(, red)")]
    [InlineData("env(1px)")]
    [InlineData("env(1, red)")]
    [InlineData("env(-, red)")]
    [InlineData("env(-1, red)")]
    [InlineData("env(\"x\", red)")]
    [InlineData("env(x y, red)")]
    [InlineData("env(x 0 y, red)")]
    [InlineData("env(x -1, red)")]
    [InlineData("env(x 0 -1, red)")]
    [InlineData("env(x 1-2, red)")]
    [InlineData("env(x 1.0, red)")]
    [InlineData("env(x .5, red)")]
    [InlineData("env(x 1e1, red)")]
    [InlineData("env(x 1px, red)")]
    [InlineData("env(x 1%, red)")]
    [InlineData("env(x + 1, red)")]
    [InlineData("env(x var(--y), red)")]
    [InlineData("env(x, red;)")]
    // Only the white space of CSS is any.
    [InlineData("var(\u00a0--x, red)")]
    [InlineData("var(--x\v, red)")]
    // Escapes
    [InlineData(@"var(\78, red)")]
    [InlineData(@"var(\-\-, red)")]
    [InlineData(@"var(--\78  y, red)")]
    [InlineData("var(--x\\\ny, red)")]
    [InlineData(@"v\61r(x, red)")]
    public void A_Malformed_Function_Drops_The_Declaration(string value) => AssertColor("green", value);

    [Theory]
    [InlineData("var(--x)", "teal")]
    [InlineData("var(--red)", "red")]
    [InlineData("var( --red )", "red")]
    [InlineData("var(\t--red\r\n)", "red")]
    [InlineData("Var(--red)", "red")]
    [InlineData("var(--x,red)", "red")]
    [InlineData("var(--x , red )", "red")]
    // The fallback can be empty.
    [InlineData("var(--x,)", "teal")]
    [InlineData("var(--x, )", "teal")]
    [InlineData("env(x,)", "teal")]
    // It can hold functions, and in brackets and strings nearly anything.
    [InlineData("var(--x, var(--y, red))", "red")]
    [InlineData("var(--x, env(y, var(--red)))", "red")]
    [InlineData("var(--red, (;))", "red")]
    [InlineData("var(--red, [!])", "red")]
    [InlineData("var(--red, foo(a; b!))", "red")]
    [InlineData("var(--red, { a: b !important; c: d })", "red")]
    [InlineData("var(--red, { a: var(--y) } b)", "red")]
    [InlineData("var(--red, ,,)", "red")]
    [InlineData("var(--red, \"var(x) ) ; !\")", "red")]
    [InlineData("var(--red, 'a\\\nb')", "red")]
    [InlineData("var(--red, myvar(y))", "red")]
    [InlineData("var(--red, #var(y))", "red")]
    [InlineData("var(--red, @env(;))", "red")]
    [InlineData("var(--red, attr(x))", "red")]
    // An unquoted url is one token.
    [InlineData("var(--red, url(a;b!c.png))", "red")]
    [InlineData("var(--red, url( a\\);b\\ c.png ))", "red")]
    [InlineData("var(--red, url(http://x.test/a/*b.png) var(--y))", "red")]
    [InlineData("var(--red, url())", "red")]
    [InlineData("var(--red, url( \"a b\" ))", "red")]
    [InlineData("var(--red, #url(a b))", "red")] // and no url behind a #
    // A name of a custom property is nearly any.
    [InlineData("var(---, red)", "red")]
    [InlineData("var(--1, red)", "red")]
    [InlineData("var(--é\u00a0😀, red)", "red")]
    [InlineData("env(x, red)", "red")]
    [InlineData("env( x , red)", "red")]
    [InlineData("env(--x, red)", "red")]
    [InlineData("env(--, red)", "red")]
    [InlineData("env(-x, red)", "red")]
    [InlineData("env(inherit, red)", "red")]
    // The indices of an env()
    [InlineData("env(viewport-segment-width 0 0, red)", "red")]
    [InlineData("env(viewport-segment-width 0 0)", "teal")]
    [InlineData("env(x 01 2 3 , red)", "red")]
    [InlineData("env(x +1 -0, red)", "red")]
    [InlineData("env(x+1+2, red)", "red")]
    // Escapes
    [InlineData(@"var(--spacing-1\.5, red)", "red")]
    [InlineData(@"var(--a\,b, red)", "red")]
    [InlineData(@"var(--a\), red)", "red")]
    [InlineData(@"var(--\78 , red)", "red")]
    [InlineData(@"var(--\ , red)", "red")]
    [InlineData("var(--\\78\r\n, red)", "red")]
    [InlineData(@"env(\78, red)", "red")]
    [InlineData(@"env(\31, red)", "red")]
    [InlineData(@"env(-\31 1, red)", "red")]
    public void A_Well_Formed_One_Is_Kept_Until_It_Is_Substituted(string value, string expected) => AssertColor(expected, value);

    /// <summary>For any property, in an attribute, in a rule and in a nested one.</summary>
    [Theory]
    [InlineData("color: green; color: var(x)", "color", "green")]
    [InlineData("color: green; color: var(x) !important", "color", "green")]
    [InlineData("--a: 1; --a: var(x)", "--a", "1")]
    [InlineData("--a: 1; color: var(--a, red); --a: env(1px)", "--a", "1")]
    [InlineData("--red: var(x); color: var(--red)", "color", "red")] // the one that is inherited
    // A shorthand and a flow-relative property leave the longhands alone.
    [InlineData("margin: 4px; margin: 1px var(x)", "margin-left", "4px")]
    [InlineData("margin-left: 4px; margin: env()", "margin-left", "4px")]
    [InlineData("margin-left: 4px; margin-inline-start: var(x)", "margin-left", "4px")]
    [InlineData("font: 12px serif; font: var(x)", "font-size", "12px")]
    [InlineData("border-top-color: red; border: var(--w y) solid", "border-top-color", "red")]
    [InlineData("border-top-color: red; border: 1px solid #var(--x, 00f)", "border-top-color", "red")]
    [InlineData("margin: 4px; margin: 1px @var(--x, 2px)", "margin-left", "4px")]
    [InlineData("margin-left: 4px; margin-inline-start: #env(x, 2px)", "margin-left", "4px")]
    [InlineData("color: green; all: #var(--x, unset)", "color", "green")]
    [InlineData("fill: blue; fill: url(#var(--x, a))", "fill", "blue")]
    public void The_Earlier_Declaration_Counts(string declarations, string property, string expected)
    {
        Assert.Equal(expected, ValueOf(property, "", declarations));
        Assert.Equal(expected, ValueOf(property, $"p {{ {declarations} }}"));
        Assert.Equal(expected, ValueOf(property, $"div {{ & > p {{ {declarations} }} }}"));
    }

    [Theory]
    [InlineData("p { color: green } #p { color: var(x) }")]
    [InlineData("p { color: green } p { color: var(x) !important }")]
    [InlineData("p { color: green } p { @media all { color: var(x) } }")]
    [InlineData("@layer a { p { color: green } } p { color: var(x, revert-layer) }")]
    [InlineData("p { color: green } p { color: { a: var(x) }; }")]
    [InlineData("p { color: green } p { all: var(x) }")]
    [InlineData("p { color: green } p { all: var(--x, unset;) }")]
    [InlineData("p { color: green } p { all: \"var(--x)\" }")]
    public void So_Does_One_That_Would_Lose_To_A_Valid_One(string css) => Assert.Equal("green", ValueOf("color", css));

    /// <summary>
    /// The end of a style attribute, and that of a sheet, closes what is open, in a <c>var()</c> as elsewhere. The
    /// brace of the rule is in the function if the sheet goes on, and closes nothing there.
    /// </summary>
    [Theory]
    [InlineData("var(--x, red", "red")]
    [InlineData("var(--x, var(--y, red", "red")]
    [InlineData("var(--red", "red")]
    [InlineData("env(x 0, red", "red")]
    [InlineData("var(--x", "teal")]
    [InlineData("var(--x,", "teal")]
    [InlineData("var(--red, \"a", "red")]
    [InlineData("var(--red, url(a", "red")]
    [InlineData("var(--red, [{", "red")]
    [InlineData(@"var(--red, \", "red")]
    [InlineData(@"var(--x\", "teal")]
    [InlineData("var(", "green")]
    [InlineData("var(x", "green")]
    [InlineData("var(--", "green")]
    [InlineData("var(--x y", "green")]
    [InlineData("var(--x, var(y", "green")]
    [InlineData("var(--x, url(a b", "green")]
    [InlineData("env(", "green")]
    [InlineData("env(x y", "green")]
    public void The_End_Closes_A_Function(string value, string expected)
    {
        Assert.Equal(expected, ValueOf("color", "", $"color: green; color: {value}"));
        Assert.Equal(expected, ValueOf("color", $"p {{ color: green; color: {value}"));

        // A custom property keeps its text, and is just as open where it is used.
        Assert.Equal(expected, ValueOf("color", "", $"color: var(--a); --a: green; --a: {value}"));
    }

    [Theory]
    [InlineData("p { color: green; color: var(--x, red }")]
    [InlineData("p { color: green; color: var(--red; }")]
    [InlineData("p { color: green; color: var(--red, [a } b {")]
    [InlineData("@media all { p { color: green; color: env(x, red } }")]
    public void The_Brace_Of_The_Rule_Closes_None(string css) => Assert.Equal("green", ValueOf("color", css));

    // A closer that closes nothing. The parser drops a declaration for that, and a script has only the validator.
    [Theory]
    [InlineData("var(--x, ])")]
    [InlineData("var(--x, })")]
    [InlineData("var(--x, (])")]
    [InlineData("var(--x, [)])")]
    [InlineData("var(--x, { (} ))")]
    [InlineData("var(--x, \"a\nb\")")]
    [InlineData("var(--x, 'a\r\n')")]
    [InlineData("var(--x, var(--y, a]))")]
    public void A_Script_Cannot_Set_What_No_Sheet_Can_Have(string value)
    {
        Assert.False(CssDeclarationValidator.IsAcceptableDeclarationValue("color", value));
        Assert.False(CssDeclarationValidator.IsAcceptableDeclarationValue("--a", value));
    }

    // The parser takes the comments out of a sheet, but not out of what a script asks about.
    [Theory]
    [InlineData("var(/* ) */--x/**/, red)", true)]
    [InlineData("var(--x, red /* ; ! ) \" */)", true)]
    [InlineData("env(x/**/1/**/2, red)", true)]
    [InlineData("var(--x, red /*", true)]
    [InlineData("/* var(x) */ var(--x)", true)]
    [InlineData("#/**/var(--x)", true)]
    [InlineData("@/**/var(x)", false)]
    [InlineData("var(--x/**/y)", false)]
    [InlineData("var(/*--x*/)", false)]
    [InlineData("var(--x/, red)", false)]
    [InlineData("env(x/**/-1)", false)]
    public void A_Comment_Is_No_Argument(string value, bool isValid) =>
        Assert.Equal(isValid, CssDeclarationValidator.IsAcceptableDeclarationValue("color", value));

    // A carriage return and a line feed are one newline, which can be escaped in a string and end an escape.
    [Theory]
    [InlineData("var(--red, 'a\\\r\nb')")]
    [InlineData("var(--red, '\\41\r\nb')")]
    [InlineData("var(--red, '\\\\' \r\n)")]
    public void Two_Characters_Are_One_Newline(string value)
    {
        Assert.Equal("red", ValueOf("color", "", $"color: green; color: {value}"));
        Assert.True(CssDeclarationValidator.IsAcceptableDeclarationValue("color", value));
    }

    /// <summary>
    /// The text of a function in a string is none, and neither is a longer name. The value is checked as it is
    /// written then, and is nothing for a width or a <c>display</c>.
    /// </summary>
    [Theory]
    [InlineData("\"var(--x)\"")]
    [InlineData("'env(x)'")]
    [InlineData("\"var(x)\"")]
    [InlineData("\"\\\"var(x)\"")]
    [InlineData("url(\"var(x)\")")]
    [InlineData("myvar(--x)")]
    [InlineData("my-var(x)")]
    [InlineData("-env(1)")]
    [InlineData("évar(x)")]
    [InlineData("1var(x)")]
    [InlineData(@"m\var(x)")]
    [InlineData(@"\3a var(x)")]
    [InlineData(@"\""var(x)")]
    [InlineData("var (x)")]
    [InlineData("var")]
    [InlineData("var myvar(x)")]
    [InlineData("#avar(x)")]
    [InlineData("@my-env(x)")]
    [InlineData(@"#a\ var(x)")]
    [InlineData("{ a: \"var(--x)\" }")]
    [InlineData("{ a: myvar(x) }")]
    public void What_Only_Looks_Like_A_Function_Is_Checked_As_It_Is_Written(string value)
    {
        foreach (var (property, valid) in new[] { ("width", "1px"), ("display", "block") })
        {
            Assert.Equal(valid, ValueOf(property, "", $"{property}: {valid}; {property}: {value}"));
            Assert.Equal(valid, ValueOf(property, $"p {{ {property}: {valid}; }} p {{ {property}: {value}; }}"));
            Assert.False(CssDeclarationValidator.IsAcceptableDeclarationValue(property, value));
            Assert.False(CssStyleEngine.EvaluatesSupportsCondition($"({property}: {value})"));
        }

        // A custom property may have it, malformed or not, and it stays as it is.
        Assert.Equal(value, ValueOf("--a", "", $"--a: 1; --a: {value}"));
        Assert.True(CssStyleEngine.EvaluatesSupportsCondition($"(--a: {value})"));
    }

    [Theory]
    [InlineData("content", "\"a\"", "\"var(x)\"")]
    [InlineData("background-image", "none", "url(\"var(x).png\")")]
    [InlineData("background-image", "none", "linear-gradient(#00f, red), url(\"var(x).png\")")]
    [InlineData("font-family", "serif", "\"var(--x)\"")]
    public void The_Text_Of_One_In_A_String_Is_Valid_Where_A_String_Is(string property, string earlier, string value)
    {
        Assert.Equal(value, ValueOf(property, "", $"{property}: {earlier}; {property}: {value}"));
        Assert.True(CssStyleEngine.EvaluatesSupportsCondition($"({property}: {value})"));
    }

    [Fact]
    public void So_It_Is_In_A_Shorthand() =>
        Assert.Equal("\"var(--x)\", serif", ValueOf("font-family", "", "font: 9px a; font: 12px \"var(--x)\", serif"));

    // A {} block waits for the substitution only if there is one to make in it.
    [Theory]
    [InlineData("{ a: \"var(--x)\" }")]
    [InlineData("{ 'env(x)' }")]
    [InlineData("{ a: myvar(--x) }")]
    public void The_Text_Of_One_In_A_Block_Is_Nothing_To_Wait_For(string value)
    {
        AssertDropped("color", "green");
        AssertDropped("margin-left", "1px");

        void AssertDropped(string property, string valid)
        {
            Assert.Equal(valid, ValueOf(property, "", $"{property}: {valid}; {property}: {value}"));
            Assert.Equal(valid, ValueOf(property, $"p {{ {property}: {valid} }} p {{ {property}: {value}; }}"));
            Assert.False(CssDeclarationValidator.IsAcceptableDeclarationValue(property, value));
        }
    }

    /// <summary>
    /// A <c>#</c> or an <c>@</c> is one token with the name right behind it (CSS Syntax 3 §4.3.1), and the parenthesis
    /// after that opens a block. That is nothing to substitute, and only a custom property can have it.
    /// <para>
    /// REGRESSION GUARD: the part behind the <c>#</c> was substituted, and <c>#var(--x, 00f)</c> was blue.
    /// </para>
    /// </summary>
    [Theory]
    [InlineData("#var(--red)")]
    [InlineData("#var(--x)")]
    [InlineData("#var(--x, 00f)")]
    [InlineData("#VAR( --red )")]
    [InlineData("@var(--red)")]
    [InlineData("@var(--x, red)")]
    [InlineData("#env(x, red)")]
    [InlineData("@Env(x)")]
    // Nor is it a malformed one.
    [InlineData("#var(x)")]
    [InlineData("@var()")]
    [InlineData("@env(1px)")]
    // The name counts by what its escapes stand for.
    [InlineData(@"#v\61r(--red)")]
    [InlineData(@"#\76 ar(--red)")]
    [InlineData(@"@\76 ar(x)")]
    [InlineData(@"@\65nv(x, red)")]
    // Whatever is in front of the two
    [InlineData("red #var(--red)")]
    [InlineData("1px solid @var(--red)")]
    [InlineData("#a#var(--red)")]
    [InlineData("##var(--red)")]
    [InlineData("#@var(--red)")]
    [InlineData("@#var(--red)")]
    [InlineData("1#var(--red)")]
    [InlineData("a@var(--red)")]
    [InlineData("\"a\"#var(--red)")]
    [InlineData("#var(--red)#var(--red)")]
    // In brackets
    [InlineData("rgb(#var(--red), 0, 0)")]
    [InlineData("calc(1px * (1 + #var(--x)))")]
    [InlineData("#var(#var(--red))")]
    [InlineData("[@var(--red)]")]
    [InlineData("{ a: #var(--red) }")]
    [InlineData("url(\"a\" #var(--red))")]
    public void A_Name_Behind_A_Hash_Or_An_At_Sign_Is_No_Function(string value)
    {
        Assert.Equal(value, ValueOf("--a", "", $"--a: 1; --a: {value}"));
        Assert.Equal(value, ValueOf("--a", $"p {{ --a: 1; --a: {value}; }}"));
        Assert.True(CssDeclarationValidator.IsAcceptableDeclarationValue("--a", value));
        Assert.True(CssStyleEngine.EvaluatesSupportsCondition($"(--a: {value})"));

        foreach (var (property, valid) in new[] { ("color", "green"), ("width", "1px"), ("margin-left", "1px"), ("fill", "blue"), ("-webkit-app-region", "drag") })
        {
            Assert.Equal(valid, ValueOf(property, "", $"{property}: {valid}; {property}: {value}"));
            Assert.Equal(valid, ValueOf(property, $"p {{ {property}: {valid}; {property}: {value}; }}"));
            Assert.False(CssDeclarationValidator.IsAcceptableDeclarationValue(property, value));
            Assert.False(CssStyleEngine.EvaluatesSupportsCondition($"({property}: {value})"));
        }

        // It is as invalid where a var() puts it, which is too late for the earlier declaration.
        Assert.Equal("teal", ValueOf("color", "", $"--a: {value}; color: green; color: var(--a)"));
    }

    // With a function beside it, in it or around it, that shows when the function is substituted.
    [Theory]
    [InlineData("#var(--red) var(--red)")]
    [InlineData("var(--red) @env(x)")]
    [InlineData("var(--red)#var(--red)")]
    [InlineData("rgb(#var(--x), var(--x, 0), 0)")]
    [InlineData("#var(var(--red))")]
    [InlineData("#var(--x, env(x, red))")]
    [InlineData("var(--x, #var(--red))")]
    public void It_Is_Invalid_Once_A_Function_With_It_Is_Substituted(string value) => AssertColor("teal", value);

    /// <summary>
    /// With anything in between, there is a function behind the <c>#</c> or the <c>@</c>. So there can be in the block
    /// that follows the name, whatever name that is.
    /// </summary>
    [Theory]
    [InlineData("# var(--red)", "# red")]
    [InlineData("@ var(--red)", "@ red")]
    [InlineData("#\nenv(x, red)", "#\nred")]
    [InlineData("#a var(--red)", "#a red")]
    [InlineData("@a var(--red)", "@a red")]
    [InlineData("#00f env(x, red)", "#00f red")]
    [InlineData("#,var(--red)", "#,red")]
    [InlineData("#a/var(--red)", "#a/red")]
    [InlineData("#(var(--red))", "#(red)")]
    [InlineData("\"#\"var(--red)", "\"#\"red")]
    [InlineData("'@' var(--red)", "'@' red")]
    [InlineData("#var(var(--red))", "#var(red)")]
    [InlineData("@env(x, var(--red))", "@env(x, red)")]
    [InlineData("#url(var(--red))", "#url(red)")]
    [InlineData("#var(--x) var(--red)", "#var(--x) red")]
    [InlineData("var(--red)@var(--x)", "red@var(--x)")]
    [InlineData("var(--x, #var(y))", "#var(y)")]
    public void One_With_Something_In_Between_Is_Substituted(string value, string expected)
    {
        Assert.Equal(expected, ValueOf("--a", "", $"--a: 1; --a: {value}"));
        Assert.Equal(expected, ValueOf("--a", $"p {{ --a: 1; --a: {value}; }}"));
        foreach (var property in new[] { "color", "width", "display", "--a" })
        {
            Assert.True(CssDeclarationValidator.IsAcceptableDeclarationValue(property, value));
            Assert.True(CssStyleEngine.EvaluatesSupportsCondition($"({property}: {value})"));
        }

        Assert.NotEqual("green", ValueOf("color", "", $"color: green; color: {value}"));
    }

    // Properties that name each other like that are in no cycle.
    [Theory]
    [InlineData("--a: #var(--a)", "#var(--a)")]
    [InlineData("--a: #var(--b); --b: @var(--a)", "#var(--b)")]
    [InlineData("--a: var(--b); --b: #var(--a)", "#var(--a)")]
    [InlineData("--b: @var(--a); --a: var(--b, 1)", "@var(--a)")]
    public void It_Refers_To_Nothing(string declarations, string expected) =>
        Assert.Equal(expected, ValueOf("--a", "", declarations));

    /// <summary>
    /// A browser also substitutes an <c>attr()</c>, an <c>if()</c> and a custom function, and keeps the declaration
    /// until then, whatever is in it. So nothing can be said about it here.
    /// </summary>
    [Theory]
    [InlineData("attr(x, #var(--y))", true)]
    [InlineData("if(else: @env(y))", true)]
    [InlineData("--f(#var(--y))", true)]
    [InlineData("foo(#var(--y)) [ATTR(x)]", true)]
    [InlineData(@"\69 f(else: 1) #var(--y)", true)]
    [InlineData(@"\--f(1) #var(--y)", true)]
    [InlineData("attr #var(--y)", false)]
    [InlineData("attr (x) #var(--y)", false)]
    [InlineData("--f #var(--y)", false)]
    [InlineData("my-if(1) #var(--y)", false)]
    [InlineData("#attr(x) #var(--y)", false)]
    [InlineData("\"attr(x)\" #var(--y)", false)]
    public void A_Browser_Has_More_Functions_To_Wait_For(string value, bool isValid)
    {
        Assert.Equal(isValid, CssDeclarationValidator.IsAcceptableDeclarationValue("z-index", value));
        Assert.Equal(isValid, CssStyleEngine.EvaluatesSupportsCondition($"(z-index: {value})"));
        Assert.True(CssDeclarationValidator.IsAcceptableDeclarationValue("--a", value));
    }

    /// <summary>
    /// Only the functions are checked. Chromium drops a declaration for a broken url as well, but pages have some
    /// that the engine reads (<c>CssSyntax.SkipUrlAddress</c>), with a <c>var()</c> beside them as without.
    /// </summary>
    [Theory]
    [InlineData("url(data:image/svg+xml,<svg fill='red'>) var(--x, red)")]
    [InlineData("var(--x, red) url(data:image/svg+xml,<svg fill='red'>)")]
    [InlineData("var(--x, var(--y, 0)) 0 url(a b.png)")]
    public void A_Broken_Url_Beside_One_Is_Left_Alone(string value) =>
        Assert.True(CssDeclarationValidator.IsAcceptableDeclarationValue("background", value));

    /// <summary>
    /// The hyphens of a custom property's name may be escaped. The declaration is found by <c>--b</c> then, also
    /// where that decides which property comes first or that there is a cycle. The reference was the value.
    /// </summary>
    [Theory]
    [InlineData(@"color: var(\--red)")]
    [InlineData(@"color: var(-\-red)")]
    [InlineData(@"color: var(\2d-red)")]
    [InlineData(@"color: var( \2d\2d red )")]
    [InlineData(@"color: var(\00002d\-red, blue)")]
    [InlineData(@"--b\,c: red; color: var(\--b\,c, blue)")]
    [InlineData(@"\--b: red; color: var(--b, blue)")]
    [InlineData(@"--a: var(\--b); --b: red; color: var(--a, blue)")]
    [InlineData(@"--b: red; --a: var(\--b); color: var(--a, blue)")]
    [InlineData(@"--a: var(\--b, blue); --b: var(--a, blue); color: var(--a, red)")]
    [InlineData(@"--b: var(--a, blue); --a: var(\--b, blue); color: var(--b, red)")]
    // So may the name of the function be.
    [InlineData(@"color: v\61r(--red)")]
    [InlineData(@"color: \var(--red)")]
    [InlineData(@"color: v\41 \72 (--red, blue)")]
    [InlineData(@"color: \65nv(x, red)")]
    [InlineData(@"--a: v\61r(--b); --b: red; color: var(--a, blue)")]
    public void A_Name_Counts_By_What_Its_Escapes_Stand_For(string declarations)
    {
        Assert.Equal("red", ValueOf("color", "", "color: green; " + declarations));
        Assert.Equal("red", ValueOf("color", $"p {{ color: green; {declarations}; }}"));
    }

    /// <summary>
    /// What <c>@supports</c> asks is whether the declaration would be kept. A <c>var()</c> does not make a property
    /// that nobody knows a known one.
    /// </summary>
    [Theory]
    [InlineData("(color: var(--x)) and (color: var(x))", false)]
    [InlineData("(color: var(x)) or (--a: var(--x))", true)]
    [InlineData("not (color: var(x))", true)]
    [InlineData("not (--a: env(1px))", true)]
    [InlineData("(color: var(--x) !important)", true)]
    [InlineData("(color: var(x) !important)", false)]
    [InlineData("(unknown: var(--x))", false)]
    [InlineData("(unknown: env(x))", false)]
    [InlineData("not (unknown: var(--x))", true)]
    [InlineData("(-webkit-text-fill-color: var(--x))", true)]
    [InlineData("(width: { a: var(--x) })", true)]
    [InlineData("(width: 1px { a: var(--x) })", false)]
    [InlineData("(--a: { b: var(x) })", false)]
    [InlineData("(--a: 1px { b: var(--x) })", true)]
    [InlineData("(color: #var(--x))", false)]
    [InlineData("(color: @env(x))", false)]
    [InlineData("not (color: #var(--x))", true)]
    [InlineData("(color: # var(--x)) and (color: #a var(--x))", true)]
    [InlineData("(--a: #var(x)) and (--a: @env(1))", true)]
    public void A_Supports_Condition_Knows_Both(string condition, bool isTrue)
    {
        Assert.Equal(isTrue, CssStyleEngine.EvaluatesSupportsCondition(condition));
        Assert.Equal(isTrue ? "red" : "green", ValueOf("color", $"p {{ color: green }} @supports {condition} {{ p {{ color: red }} }}"));
    }

    /// <summary>A page can nest far more than the call stack has room for.</summary>
    [Theory]
    [InlineData("(", ")")]
    [InlineData("[{", "}]")]
    [InlineData("var(--x, ", ")")]
    [InlineData("env(x 0,rgb(", "))")]
    public void Any_Depth_Is_Checked(string open, string close)
    {
        var (before, after) = (string.Concat(Enumerable.Repeat(open, 100_000)), string.Concat(Enumerable.Repeat(close, 100_000)));

        Assert.True(CssDeclarationValidator.IsAcceptableDeclarationValue("--a", $"{before}var(--y){after}"));
        Assert.True(CssDeclarationValidator.IsAcceptableDeclarationValue("--a", $"{before}var(--y)"));
        Assert.False(CssDeclarationValidator.IsAcceptableDeclarationValue("--a", $"{before}var(y){after}"));
        Assert.False(CssDeclarationValidator.IsAcceptableDeclarationValue("--a", $"{before}var(--y){after} var(y)"));
    }
}
