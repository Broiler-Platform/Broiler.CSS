namespace Broiler.CSS.Tests;

/// <summary>
/// The character classes of CSS Syntax §4.2. The parsers of selectors, layer names, <c>@import</c>
/// preludes and <c>@supports</c> conditions each had their own copy of them.
/// </summary>
public sealed class CssSyntaxCharacterTests
{
    [Fact]
    public void Every_Character_Is_In_The_Classes_The_Specification_Puts_It_In()
    {
        for (var code = 0; code <= char.MaxValue; code++)
        {
            var character = (char)code;
            var start = character is >= 'a' and <= 'z' or >= 'A' and <= 'Z' or '_' || code >= 0x80;
            var name = start || character is >= '0' and <= '9' or '-';
            var whitespace = code is 0x09 or 0x0A or 0x0C or 0x0D or 0x20;

            Assert.True(start == CssSyntax.IsNameStart(character), $"IsNameStart(U+{code:X4})");
            Assert.True(name == CssSyntax.IsNameCharacter(character), $"IsNameCharacter(U+{code:X4})");
            Assert.True(whitespace == CssSyntax.IsWhitespace(character), $"IsWhitespace(U+{code:X4})");
        }
    }
}
