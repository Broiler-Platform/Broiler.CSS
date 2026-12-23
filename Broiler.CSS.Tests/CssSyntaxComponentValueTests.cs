namespace Broiler.CSS.Tests;

/// <summary>
/// <see cref="CssSyntax.ConsumeComponentValue"/> finds the end of a component value (CSS Syntax 3 §5.4.7), which is
/// where the next one can start without white space, if the two cannot be read as one.
/// </summary>
public sealed class CssSyntaxComponentValueTests
{
    [Theory]
    // A number ends where it cannot go on, and has a unit if a name starts there.
    [InlineData("0-100vw", "0")]
    [InlineData("0+3px", "0")]
    [InlineData("2px+3px", "2px")]
    [InlineData("2px.5px", "2px")]
    [InlineData("1.5.5px", "1.5")]
    [InlineData("1e+1px+3px", "1e+1px")]
    [InlineData("-.5em#f00", "-.5em")]
    [InlineData("+2%-3px", "+2%")]
    [InlineData("100%auto", "100%")]
    [InlineData("100%50%", "100%")]
    [InlineData("1e3e\"a\"", "1e3e")]
    // The same goes for a name and a hash, which nearly everything can go on.
    [InlineData("solid#f00", "solid")]
    [InlineData("solid.5px", "solid")]
    [InlineData("auto+3px", "auto")]
    [InlineData("--x\"a\"", "--x")]
    [InlineData("a\\ b\\+c+d", "a\\ b\\+c")]
    [InlineData("\u00e9t\u00e9'a'", "\u00e9t\u00e9")]
    [InlineData("#f00.5px", "#f00")]
    [InlineData("#0-1a+2", "#0-1a")]
    // A string and a function have their own end.
    [InlineData("\"a)b\\\"c\"d", "\"a)b\\\"c\"")]
    [InlineData("'a\"b'\"c\"", "'a\"b'")]
    [InlineData("url(a.png)no-repeat", "url(a.png)")]
    [InlineData("url(a\\).png)no-repeat", "url(a\\).png)")]
    [InlineData("calc((1px + 2px) * 2)3px", "calc((1px + 2px) * 2)")]
    [InlineData("attr(a \")\")b", "attr(a \")\")")]
    // So has a block.
    [InlineData("(1px (2px))3px", "(1px (2px))")]
    [InlineData("[a b]1px", "[a b]")]
    [InlineData("{ a: b }c", "{ a: b }")]
    // Anything else is a character.
    [InlineData(",b", ",")]
    [InlineData("/2", "/")]
    [InlineData("+ 3px", "+")]
    [InlineData("- 3px", "-")]
    [InlineData(".b", ".")]
    [InlineData("%", "%")]
    [InlineData(")a", ")")]
    [InlineData(" a", " ")]
    [InlineData("\\", "\\")]
    public void Ends_Where_The_Next_Can_Start(string text, string first) =>
        Assert.Equal(first, text[..CssSyntax.ConsumeComponentValue(text, 0)]);

    [Theory]
    // What is written together here is one, with a unit or a name of its own.
    [InlineData("2px-3px")]
    [InlineData("1e1px-3px")]
    [InlineData("0--x")]
    [InlineData("100px\\9")]
    [InlineData("auto-3px")]
    [InlineData("-webkit-calc(1px)")]
    // What is left open goes on to the end.
    [InlineData("calc(1px + 2px")]
    [InlineData("\"a b")]
    [InlineData("\"a\\\"")]
    [InlineData("url(a b")]
    [InlineData("[a b")]
    public void Can_Be_All_Of_The_Text(string text) =>
        Assert.Equal(text.Length, CssSyntax.ConsumeComponentValue(text, 0));

    [Fact]
    public void Starts_Where_It_Is_Told_To() => Assert.Equal(12, CssSyntax.ConsumeComponentValue("1px a(b c)d2 3px", 10));
}
