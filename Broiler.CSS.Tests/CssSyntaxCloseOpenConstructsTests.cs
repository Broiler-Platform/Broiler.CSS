namespace Broiler.CSS.Tests;

/// <summary>
/// <see cref="CssSyntax.CloseOpenConstructs"/> does what the end of a style sheet does: it closes all that
/// is still open. What reads a value looks for the closing character, so a <c>calc(100px + 20px</c> at the
/// end of a sheet was lost.
/// </summary>
public sealed class CssSyntaxCloseOpenConstructsTests
{
    [Theory]
    [InlineData("calc(100px + 20px", "calc(100px + 20px)")]
    [InlineData("linear-gradient(rgb(1, 2, 3), rgb(4, 5, 6", "linear-gradient(rgb(1, 2, 3), rgb(4, 5, 6))")]
    [InlineData("f([{1", "f([{1}])")]
    [InlineData("[a] 1fr [b", "[a] 1fr [b]")]
    [InlineData("url(\"a.png", "url(\"a.png\")")]
    // An unquoted url is one token: nothing opens in it, and no comment either.
    [InlineData("url(", "url()")]
    [InlineData("url( a.png ", "url( a.png )")]
    [InlineData("url(http://x.test/a/*[b", "url(http://x.test/a/*[b)")]
    [InlineData("url(a[b), calc(1px", "url(a[b), calc(1px)")]
    [InlineData("calc(1px/* ) */ + 2px /* c", "calc(1px/* ) */ + 2px /* c*/)")]
    [InlineData("1px /* c", "1px /* c*/")]
    // A string keeps its white space, and holds brackets and the other kind of quote.
    [InlineData("\"a\" 'b\") ", "\"a\" 'b\") '")]
    // An escaped closer closes nothing.
    [InlineData(@"f(a\)", @"f(a\))")]
    [InlineData(@"""a\""", @"""a\""""")]
    // A newline that belongs to an escape does not end the string.
    [InlineData("\"a\\\nb", "\"a\\\nb\"")]
    [InlineData("\"a\\\r\nb", "\"a\\\r\nb\"")]
    [InlineData("\"\\41\r\nb", "\"\\41\r\nb\"")]
    public void Closes_What_Is_Open_From_The_Inside_Out(string text, string expected)
    {
        Assert.Equal(expected, CssSyntax.CloseOpenConstructs(text));
    }

    [Theory]
    [InlineData(@"b\", "b�")]
    [InlineData(@"url(a\", "url(a�)")]
    [InlineData(@"""x\", "\"x\"")]
    [InlineData(@"""x\\", @"""x\\""")]
    [InlineData(@"f(/* c\", @"f(/* c\*/)")]
    public void An_Escape_Without_Its_Character_Escapes_No_Closer(string text, string expected)
    {
        Assert.Equal(expected, CssSyntax.CloseOpenConstructs(text));
    }

    [Theory]
    [InlineData("")]
    [InlineData("10px")]
    [InlineData("calc(1px + 2px) [a] \"b\" 'c'")]
    [InlineData(@"a\( \[ \""")]
    [InlineData("\"(\"")]
    [InlineData("1 / 2 /* ( */")]
    // Closing these would hide that they are invalid.
    [InlineData("calc(1px }")]
    [InlineData("min(calc(1px] ")]
    [InlineData("a) calc(1px")]
    [InlineData("\"a\n")]
    [InlineData("\"a\rb\" calc(1px")]
    [InlineData("\"a\fb")]
    [InlineData("url(a b")]
    [InlineData("url(a'b")]
    [InlineData("url(http://x.test/a/*b.png; }")]
    public void Leaves_Anything_Else_As_It_Is(string text)
    {
        Assert.Same(text, CssSyntax.CloseOpenConstructs(text));
    }
}
