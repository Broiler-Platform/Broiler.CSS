namespace Broiler.CSS.Tests;

/// <summary>
/// <see cref="CssSyntax.CloseAtEnd"/> does to a text what the end of a style sheet does to it: strings,
/// comments, functions and blocks that are open end there (CSS Syntax 3 §4.3 and §5.4).
/// </summary>
public sealed class CssSyntaxCloseAtEndTests
{
    [Theory]
    [InlineData("calc(1px + 2px", "calc(1px + 2px)")]
    [InlineData("calc((1px + 2px) * (3", "calc((1px + 2px) * (3))")]
    [InlineData("{ a: f([b, {c", "{ a: f([b, {c}])}")]
    [InlineData("f(", "f()")]
    [InlineData("\"a", "\"a\"")]
    [InlineData("'a \" b ", "'a \" b '")] // White space is part of a string,
    [InlineData("f(a \n", "f(a)")]         // and of nothing else.
    [InlineData("f(a\\ ", "f(a\\ )")]      // Unless it is escaped.
    [InlineData("f(a\u00A0", "f(a\u00A0)")] // A no-break space is none.
    [InlineData("\"a\\\r\nb", "\"a\\\r\nb\"")]
    [InlineData("url(\"a.png", "url(\"a.png\")")]
    [InlineData("url( \"a.png", "url( \"a.png\")")]
    [InlineData("url(a.png", "url(a.png)")]
    [InlineData("url(a) f(b", "url(a) f(b)")]
    [InlineData("URL( a[b ", "URL( a[b)")]
    [InlineData("f(url(a[{\\ \\\"/*b", "f(url(a[{\\ \\\"/*b))")] // One token, whatever it has in it.
    [InlineData("my-url(a[b", "my-url(a[b])")]
    [InlineData("\\:url(a[b", "\\:url(a[b])")]
    [InlineData("f(a /* b", "f(a)")]
    [InlineData("f(a /* b */", "f(a)")]
    [InlineData("a /* b", "a")]
    [InlineData("/* a", "")]
    [InlineData("f(a /", "f(a /)")]
    // A backslash is an escape without a character: nothing in a string, U+FFFD elsewhere.
    [InlineData("f(\"a\\", "f(\"a\")")]
    [InlineData("f(a\\", "f(a\\\uFFFD)")]
    [InlineData("a\\", "a\\\uFFFD")]
    // What closes nothing is skipped over, in a block and outside.
    [InlineData("a {} } b { c: d) ] e(", "a {} } b { c: d) ] e()}")]
    public void What_Is_Open_Is_Closed(string text, string expected) =>
        Assert.Equal(expected, CssSyntax.CloseAtEnd(text));

    [Theory]
    [InlineData("")]
    [InlineData(" 1px /* a */ ")]
    [InlineData("f(\\), \")\", ')', /* ( */ [a], {b}) ")]
    [InlineData("url(//x/*.png) url( a[b ) url()")]
    [InlineData("a) } ]")]
    [InlineData("\"a\\\\\"")]
    [InlineData("a\0b")]
    // Invalid, however it ends.
    [InlineData("calc(1px }")]
    [InlineData("[a )")]
    [InlineData("\"a\nb")]
    [InlineData("url(a b")]
    [InlineData("url(a\"b")]
    [InlineData("url(a'b")]
    [InlineData("url(a(b")]
    public void Any_Other_Text_Stays_As_It_Is(string text) =>
        Assert.Same(text, CssSyntax.CloseAtEnd(text));
}
