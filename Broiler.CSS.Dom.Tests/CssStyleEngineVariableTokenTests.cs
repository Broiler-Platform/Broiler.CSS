using Broiler.Dom;

namespace Broiler.CSS.Dom.Tests;

/// <summary>
/// What takes the place of a <c>var()</c> or an <c>env()</c> is whole tokens (CSS Variables 1 §3), and none of them is
/// read as one with what touches it.
/// <para>
/// REGRESSION GUARD: only some were kept apart. <c>var(--f)(1px + 2px)</c> was a calculation where <c>--f</c> is
/// <c>calc</c>, and <c>.var(--x)</c> was <c>.7px</c> where <c>--x</c> is <c>7px</c>.
/// </para>
/// </summary>
/// <remarks>
/// The expected values are the ones Chromium 159 computes, in the engine's spelling.
/// <see cref="CssStyleEngineShorthandVariableTests"/> has more of those that a value can have side by side.
/// </remarks>
public sealed class CssStyleEngineVariableTokenTests
{
    private const string Variables =
        "--x: 7px; --n: 5; --five: calc(5); --empty: ; --sum: (1px + 2px); --plus: 1px +; --minus: 1px -; --dot: .; " +
        "--calc: calc; --var: var; --rgb: rgb; --url: url; --hash: #; --at: @; --slash: /; --red: red; --hex: f00; ";

    /// <summary>The value of <paramref name="property"/> on a <c>p</c> in a <c>div</c> with the variables, to the renderer and to a script.</summary>
    private static string ValueOf(string property, string css, string? inlineStyle = null)
    {
        var document = new DomDocument();
        var html = document.CreateElement("html");
        document.AppendChild(html);
        var div = document.CreateElement("div");
        div.SetAttribute("style", Variables + "color: teal; line-height: 3");
        html.AppendChild(div);
        var paragraph = document.CreateElement("p");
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
    /// Asserts a value for declarations in a <c>style</c> attribute and in a rule. Both end with them, and leave open
    /// what they do.
    /// </summary>
    private static void AssertValue(string expected, string property, string declarations)
    {
        Assert.Equal(expected, ValueOf(property, "", declarations));
        Assert.Equal(expected, ValueOf(property, $"p {{ {declarations}"));
    }

    /// <summary>
    /// Asserts that the last of the <paramref name="declarations"/> is <c>unset</c>, and that none of the earlier ones
    /// counts for it.
    /// </summary>
    private static void AssertUnset(string declarations)
    {
        const string Earlier = "width: 9px; margin: 9px; color: navy; line-height: 9; opacity: 0.9; z-index: 9; " +
            "transform: scale(9); background-image: url(9.png); font-family: Nine; ";
        var property = declarations.Split("; ")[^1].Split(':')[0];
        property = property == "margin" ? "margin-left" : property;

        var unset = ValueOf(property, "", $"{property}: unset");
        Assert.NotEqual(unset, ValueOf(property, "", Earlier));
        AssertValue(unset, property, Earlier + declarations);
    }

    [Theory]
    // A name and a parenthesis are no function.
    [InlineData("width: var(--calc)(1px + 2px)")]
    [InlineData("width: var(--calc)var(--sum)")]
    [InlineData("width: var(--calc)var(--empty)(1px + 2px)")]
    [InlineData("width: var(--none, calc )(1px + 2px)")]
    [InlineData("width: env(x, calc)(1px + 2px)")]
    [InlineData("color: var(--var)(--red)")]
    [InlineData("color: var(--rgb)(255, 0, 0)")]
    [InlineData("background-image: var(--url)(a.png)")]
    [InlineData("margin: var(--x)(1px)")]
    // A dot and a sign are no part of the number behind them, nor of one that a calculation comes out as.
    [InlineData("width: .var(--x)")]
    [InlineData("width: +var(--x)")]
    [InlineData("width: .env(x, 7px)")]
    [InlineData("width: +var(--none, 7px)")]
    [InlineData("width: var(--none, .var(--x))")]
    [InlineData("width: +var(--empty)7px")]
    [InlineData("width: var(--dot)7px")]
    [InlineData("width: 5.var(--x)")]
    [InlineData("margin: 1px +var(--x)")]
    [InlineData("opacity: .var(--n)")]
    [InlineData("opacity: .var(--five)")]
    [InlineData("line-height: .var(--n)")]
    [InlineData("line-height: +var(--five)")]
    [InlineData("z-index: +var(--n)")]
    [InlineData("transform: translateX(.var(--x))")]
    // Nor is a sign an operator that has white space on one side only.
    [InlineData("width: calc(1px +var(--x))")]
    [InlineData("width: calc(1px+var(--x))")]
    [InlineData("width: calc(1px +var(--sum))")]
    [InlineData("width: calc(var(--x)+ 1px)")]
    [InlineData("width: calc(var(--x)- 1px)")]
    [InlineData("width: calc(var(--x)-1px)")]
    [InlineData("width: calc(var(--sum)- 1px)")]
    [InlineData("width: calc(var(--plus)2px)")]
    [InlineData("width: calc(var(--minus)2px)")]
    [InlineData("width: calc(var(--minus)-2px)")]
    [InlineData("width: calc(var(--minus)(2px))")]
    [InlineData("margin: var(--x)+ 1px")]
    [InlineData("margin: var(--x)- 1px")]
    [InlineData("line-height: calc(1 +var(--n))")]
    [InlineData("transform: translateX(calc(1px +var(--x)))")]
    // The others that make something of what follows them
    [InlineData("color: var(--hash)f00")]
    [InlineData("color: var(--hash)var(--hex)")]
    [InlineData("color: var(--at)red")]
    [InlineData("color: red var(--slash)*")]
    [InlineData("margin: var(--x).a")]
    [InlineData("opacity: var(--n)%")]
    [InlineData("line-height: var(--five)%")]
    public void Tokens_That_No_Property_Takes_Side_By_Side_Make_It_Unset(string declaration) => AssertUnset(declaration);

    /// <summary>
    /// In a custom property they are kept apart by an empty comment, as in Chromium. White space would make another
    /// value of them where that is used: <c>calc(1px + 7px)</c>.
    /// </summary>
    [Theory]
    [InlineData("var(--calc)(1px + 2px)", "calc/**/(1px + 2px)", "width: var(--y)")]
    [InlineData("var(--var)(--red)", "var/**/(--red)", "color: var(--y)")]
    [InlineData(".var(--x)", "./**/7px", "width: var(--y)")]
    [InlineData("+var(--x)", "+/**/7px", "width: var(--y)")]
    [InlineData("+var(--x)", "+/**/7px", "width: calc(1px var(--y))")]
    [InlineData("1px +var(--x)", "1px +/**/7px", "width: calc(var(--y))")]
    [InlineData("var(--none, +var(--x))", "+/**/7px", "width: calc(1px var(--y))")]
    [InlineData("+var(--empty)var(--x)", "+/**/7px", "width: calc(1px var(--y))")]
    [InlineData("var(--minus)2px", "1px -/**/2px", "width: calc(var(--y))")]
    [InlineData("var(--x)- 1px", "7px/**/- 1px", "width: calc(var(--y))")]
    [InlineData("var(--hash)f00", "#/**/f00", "color: var(--y)")]
    [InlineData("var(--at)red", "@/**/red", "color: var(--y)")]
    [InlineData("red var(--slash)*", "red //**/*", "color: var(--y)")]
    [InlineData("var(--n)%", "5/**/%", "opacity: var(--y)")]
    public void A_Custom_Property_Keeps_Them_Apart(string value, string expected, string use)
    {
        AssertValue(expected, "--y", $"--y: {value}");
        AssertUnset($"--y: {value}; {use}");
        AssertUnset($"--y: {value}; --z: var(--y); {use.Replace("--y", "--z")}");
    }

    /// <summary>Between those that a value can have side by side is white space, unless they stay apart without it.</summary>
    [Theory]
    [InlineData("var(--x)var(--n)", "7px 5")]
    [InlineData("var(--n)px", "5 px")]
    [InlineData("var(--n)e3", "5 e3")]
    [InlineData("var(--n)-1", "5 -1")]
    [InlineData("var(--n)+1", "5 +1")]
    [InlineData("var(--n).1", "5 .1")]
    [InlineData("var(--n)+.1", "5 +.1")]
    [InlineData("var(--n)-.1", "5 -.1")]
    [InlineData("var(--red)-a", "red -a")]
    [InlineData("var(--red)--a", "red --a")]
    [InlineData("var(--red)é", "red é")]
    [InlineData("var(--red)url(a)", "red url(a)")]
    [InlineData("var(--sum)0", "(1px + 2px) 0")]
    [InlineData("url(a)var(--x)", "url(a) 7px")]
    [InlineData("10%var(--x)", "10% 7px")]
    // These do.
    [InlineData("2*var(--x)*3", "2*7px*3")]
    [InlineData("16/var(--n)/9", "16/5/9")]
    [InlineData("*var(--slash)", "*/")]
    [InlineData("var(--slash)var(--n)", "/5")]
    [InlineData("a,var(--x),b", "a,7px,b")]
    [InlineData("[var(--red)]", "[red]")]
    [InlineData("a(var(--x))", "a(7px)")]
    [InlineData("\"a.\"var(--x)\"b\"", "\"a.\"7px\"b\"")]
    [InlineData("var(--x)#f00", "7px#f00")]
    [InlineData("var(--empty)(a)", "(a)")]
    [InlineData("1px +var(--empty) var(--x)", "1px + 7px")]
    // The engine reads such a url, and it is one token.
    [InlineData("url(b/1.var(--n)/a.png)", "url(b/1.5/a.png)")]
    [InlineData("url(b+var(--n))", "url(b+5)")]
    public void Others_Are_Written_Side_By_Side(string value, string expected) => AssertValue(expected, "--y", $"--y: {value}");

    // The white space that ends an escape is part of it, and keeps nothing apart.
    [Theory]
    [InlineData(@"--a: \62; font-family: var(--a)c", @"\62  c")]
    [InlineData(@"--a: \62; font-family: var(--a)5", @"\62  5")]
    [InlineData(@"--a: \62; --b: var(--a) var(--empty); font-family: var(--b)c", @"\62   c")]
    [InlineData(@"--a: b\.; font-family: var(--a)c", @"b\.  c")]
    [InlineData(@"--a: b\+; font-family: var(--a)c", @"b\+  c")]
    [InlineData(@"--a: b\-; font-family: var(--a)c", @"b\-  c")]
    [InlineData(@"--a: b\,; font-family: var(--a)c", @"b\,  c")]
    [InlineData(@"--a: b; font-family: var(--a)\63", @"b \63")]
    [InlineData(@"--a: \22, b; font-family: var(--a)", @"\22, b")]
    public void An_Escape_Is_Part_Of_A_Name(string declarations, string expected) =>
        AssertValue(expected, "font-family", declarations);

    [Fact]
    public void A_Name_With_An_Escape_And_A_Parenthesis_Are_No_Function() => AssertUnset(@"--a: b\(; font-family: var(--a)(c)");

    [Theory]
    [InlineData("width: calc(1px + var(--x))", "8px")]
    [InlineData("width: calc(var(--x) + 1px)", "8px")]
    [InlineData("width: calc(var(--x) - 1px)", "6px")]
    [InlineData("width: calc(var(--plus) 2px)", "3px")]
    [InlineData("width: calc(var(--x)*2)", "14px")]
    [InlineData("width: calc(2*var(--sum))", "6px")]
    [InlineData("width: calc(-1*var(--x) + 10px)", "3px")]
    [InlineData("width: calc(var(--x)/2*var(--n))", "17.5px")]
    [InlineData("color: rgb(var(--n)var(--n)var(--n)/var(--none,.5))", "rgb(5 5 5/.5)")]
    // The text of a comment in a string and in a url is none.
    [InlineData("--s: \"a/**/b\"; content: var(--s)", "\"a/**/b\"")]
    [InlineData("--u: url(a/**/b.png); background-image: var(--u)", "url(a/**/b.png)")]
    public void A_Valid_Value_Stays_Valid(string declarations, string expected) =>
        AssertValue(expected, declarations.Split("; ")[^1].Split(':')[0], declarations);

    /// <summary>
    /// The end of a sheet leaves a string open and a url, and what follows the <c>var()</c> is in it. Nothing is put in
    /// between then.
    /// </summary>
    [Theory]
    [InlineData("content: var(--p)0; --p: \"a", "\"a0\"")]
    [InlineData("content: var(--p)0; --p: \"a+", "\"a+0\"")]
    [InlineData("content: var(--p)(b); --p: 'a", "'a(b)'")]
    [InlineData("background-image: var(--p)b; --p: url(a", "url(ab)")]
    [InlineData("background-image: var(--p)5; --p: url(a.", "url(a.5)")]
    public void What_Is_Open_Takes_In_What_Follows(string declarations, string expected) =>
        AssertValue(expected, declarations.Split(':')[0], declarations);

    /// <summary>
    /// Behind a <c>#</c> or an <c>@</c>, the text of a function is that of a hash or an at-keyword with a parenthesis
    /// behind it. No property takes that, and an earlier declaration counts. It was a color where <c>--hex</c> is
    /// <c>f00</c>.
    /// </summary>
    [Theory]
    [InlineData("color: navy; color: #var(--hex)", "color", "navy")]
    [InlineData("color: navy; color: #VAR(--hex)", "color", "navy")]
    [InlineData(@"color: navy; color: #v\61r(--hex)", "color", "navy")]
    [InlineData("color: navy; color: #env(x, f00)", "color", "navy")]
    [InlineData("color: navy; color: @var(--red)", "color", "navy")]
    [InlineData("color: navy; color: red #var(--hex)", "color", "navy")]
    [InlineData("color: navy; color: rgb(#var(--n), 0, 0)", "color", "navy")]
    [InlineData("color: navy; color: #var(x)", "color", "navy")]
    [InlineData("width: 9px; width: #var(--x)", "width", "9px")]
    [InlineData("fill: navy; fill: #var(--hex)", "fill", "navy")]
    [InlineData("box-shadow: 0 0 9px navy; box-shadow: 0 0 1px #var(--hex)", "box-shadow", "0 0 9px navy")]
    [InlineData("border: 9px solid navy; border: 1px solid #var(--hex)", "border-left-width", "9px")]
    [InlineData("background: navy; background: linear-gradient(#var(--hex), red)", "background-color", "navy")]
    public void A_Hash_In_Front_Of_One_Makes_The_Declaration_Invalid(string declarations, string property, string expected)
    {
        AssertValue(expected, property, declarations);

        var invalid = declarations.Split("; ")[^1].Split(": ");
        Assert.False(CssDeclarationValidator.IsAcceptableDeclarationValue(invalid[0], invalid[1]));
        Assert.False(CssStyleEngine.EvaluatesSupportsCondition($"({invalid[0]}: {invalid[1]})"));

        // A custom property has it as it is written. Another one cannot get it from there either.
        AssertValue(invalid[1], "--y", $"--y: 1; --y: {invalid[1]}");
        AssertUnset($"--y: {invalid[1]}; color: var(--y)");
        Assert.True(CssDeclarationValidator.IsAcceptableDeclarationValue("--y", invalid[1]));
        Assert.True(CssStyleEngine.EvaluatesSupportsCondition($"(--y: {invalid[1]})"));
    }

    // With a function next to it, it waits for that, and is invalid too late for an earlier declaration to count.
    [Theory]
    [InlineData("color: var(--red) #var(--hex)")]
    [InlineData("color: #var(--hex)var(--red)")]
    [InlineData("color: var(--none, #var(--hex))")]
    [InlineData("margin: var(--x) #var(--x)")]
    public void Beside_A_Function_It_Is_Unset(string declaration) => AssertUnset(declaration);

    [Theory]
    [InlineData("#var(--red) var(--red)", "#var(--red) red")]
    [InlineData("var(--none, #var(--red))", "#var(--red)")]
    [InlineData("#var(--y)", "#var(--y)")] // no cycle
    public void It_Refers_To_Nothing(string value, string expected) => AssertValue(expected, "--y", $"--y: {value}");
}
