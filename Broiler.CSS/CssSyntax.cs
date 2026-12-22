using System;
using System.Collections.Generic;
using System.Text;

namespace Broiler.CSS;

public static class CssSyntax
{
    /// <summary>
    /// CSS Syntax §4.2 "ident-start code point": a letter, <c>_</c> or anything outside ASCII. A name
    /// may also start with a hyphen or an escape, which depends on what follows it.
    /// </summary>
    public static bool IsNameStart(char character) =>
        char.IsAsciiLetter(character) || character == '_' || character >= 0x80;

    /// <summary>
    /// CSS Syntax §4.2 "ident code point", which can continue a name: one that can start it, a digit
    /// or a hyphen.
    /// </summary>
    public static bool IsNameCharacter(char character) =>
        IsNameStart(character) || char.IsAsciiDigit(character) || character == '-';

    /// <summary>
    /// CSS Syntax §4.2 "whitespace": a space, a tab or a newline. A carriage return and a form feed
    /// count as newlines, as this text has not been through the preprocessing that replaces them.
    /// </summary>
    public static bool IsWhitespace(char character) => character is ' ' or '\t' or '\n' or '\r' or '\f';

    /// <summary>
    /// CSS Syntax §4.3.8 "check if two code points are a valid escape": a <c>\</c> that is
    /// not followed by a newline starts an escape, and the code point after it is part of
    /// the surrounding token rather than a delimiter of its own.
    /// </summary>
    /// <remarks>
    /// Callers scanning raw CSS text for structural characters must consult this before
    /// acting on <c>{</c>, <c>}</c>, <c>;</c>, <c>:</c> and friends. Acid2's parser section
    /// contains <c>error: \};</c>, whose escaped brace closed the rule early and desynced
    /// every rule after it — the whole tail of the stylesheet was silently dropped.
    /// Escapes inside a string are handled by the callers' own quote state.
    /// </remarks>
    public static bool IsValidEscape(string text, int index)
    {
        if (index < 0 || index >= text.Length || text[index] != '\\')
            return false;
        if (index + 1 >= text.Length)
            return false;
        return text[index + 1] is not ('\n' or '\r' or '\f');
    }

    /// <summary>
    /// CSS Syntax §4.3.7 "consume an escaped code point": given the <c>\</c> at
    /// <paramref name="index"/>, answers the index just past the escape — up to six hex digits and
    /// the one whitespace character that may terminate them, or else the single escaped character.
    /// </summary>
    /// <remarks>
    /// Whether the backslash starts an escape at all is <see cref="IsValidEscape"/>'s question; this
    /// only measures one. A scanner that splits or trims selector text copies an escape whole with
    /// it, so that the space of <c>#a\ b</c> or the terminator of <c>#\20 x</c> is never read as a
    /// combinator or as trailing whitespace.
    /// </remarks>
    public static int ConsumeEscape(string text, int index)
    {
        index++;
        var digits = 0;
        while (index < text.Length && digits < 6 && Uri.IsHexDigit(text[index]))
        {
            index++;
            digits++;
        }
        if (digits > 0)
        {
            if (index < text.Length && char.IsWhiteSpace(text[index]))
                index++;
        }
        else if (index < text.Length)
        {
            index++;
        }
        return index;
    }

    /// <summary>
    /// Trims whitespace from both ends of <paramref name="text"/>, except trailing whitespace that
    /// belongs to an escape.
    /// </summary>
    /// <remarks>
    /// Acid3 hides its test 28 "FAIL" with <c>#\  { … }</c>: an id selector for a single space,
    /// then the space before the block. A plain <see cref="string.Trim()"/> deleted both spaces and
    /// left <c>#\</c>, an empty id, so the rule matched nothing. Leading whitespace cannot be
    /// escaped and is trimmed as usual.
    /// </remarks>
    public static string TrimPreservingEscapes(string text)
    {
        if (text.IndexOf('\\') < 0)
            return text.Trim();

        var start = 0;
        while (start < text.Length && char.IsWhiteSpace(text[start]))
            start++;

        var escapedEnd = start;
        for (var index = start; index < text.Length;)
        {
            if (IsValidEscape(text, index))
            {
                index = ConsumeEscape(text, index);
                escapedEnd = index;
            }
            else
            {
                index++;
            }
        }

        var end = text.Length;
        while (end > escapedEnd && char.IsWhiteSpace(text[end - 1]))
            end--;

        return start == 0 && end == text.Length ? text : text[start..end];
    }

    public static IEnumerable<string> SplitTopLevel(string text, char separator)
    {
        var start = 0;
        var braces = 0;
        var brackets = 0;
        var parentheses = 0;
        char quote = '\0';

        for (var index = 0; index < text.Length; index++)
        {
            var character = text[index];
            if (quote != '\0')
            {
                if (character == '\\')
                    index++;
                else if (character == quote)
                    quote = '\0';
                continue;
            }

            if (character is '"' or '\'')
            {
                quote = character;
                continue;
            }
            if (IsValidEscape(text, index))
            {
                index++;
                continue;
            }
            if (character == '/' && index + 1 < text.Length && text[index + 1] == '*')
            {
                var close = text.IndexOf("*/", index + 2, StringComparison.Ordinal);
                index = close < 0 ? text.Length : close + 1;
                continue;
            }

            switch (character)
            {
                case '{': braces++; break;
                case '}': braces--; break;
                case '[': brackets++; break;
                case ']': brackets--; break;
                case '(': parentheses++; index = SkipUrlWithCommentMark(text, index); break;
                case ')': parentheses--; break;
            }

            if (character == separator && braces == 0 && brackets == 0 && parentheses == 0)
            {
                yield return text[start..index];
                start = index + 1;
            }
        }

        yield return text[start..];
    }

    /// <summary>
    /// Finds the <paramref name="close"/> that matches the <paramref name="open"/> at
    /// <paramref name="openingIndex"/>, counting nesting and ignoring anything inside a string, an
    /// escape or a comment, and returns <c>-1</c> when the text ends first.
    /// </summary>
    /// <remarks>
    /// The failure answer used to be <c>text.Length - 1</c>, which is a valid index into every
    /// non-empty input, so the <c>index &lt; 0</c> test every caller writes on a search never fired
    /// and an unterminated <c>translateY(</c> handed back the rest of the string as its argument.
    /// The four private copies of this scan in this repository all answered <c>-1</c>; this one now
    /// agrees with them.
    /// </remarks>
    public static int FindMatching(string text, int openingIndex, char open, char close)
    {
        var depth = 0;
        char quote = '\0';
        for (var index = openingIndex; index < text.Length; index++)
        {
            var character = text[index];
            if (quote != '\0')
            {
                if (character == '\\')
                    index++;
                else if (character == quote)
                    quote = '\0';
                continue;
            }

            if (character is '"' or '\'')
            {
                quote = character;
                continue;
            }
            if (IsValidEscape(text, index))
            {
                index++;
                continue;
            }
            if (character == '/' && index + 1 < text.Length && text[index + 1] == '*')
            {
                var commentEnd = text.IndexOf("*/", index + 2, StringComparison.Ordinal);
                if (commentEnd < 0)
                    return -1;
                index = commentEnd + 1;
                continue;
            }
            if (character == '(')
                index = SkipUrlWithCommentMark(text, index);

            if (character == open)
                depth++;
            else if (character == close && --depth == 0)
                return index;
        }
        return -1;
    }

    /// <summary>
    /// Lets a scanner that looks for comments step over the address of an unquoted <c>url(…)</c>: given a
    /// <c>(</c>, answers the index of the last character of that address if there is a <c>/*</c> in it, and
    /// <paramref name="open"/> itself in any other case.
    /// </summary>
    /// <remarks>
    /// <para>
    /// CSS Syntax §4.3.6: such a url is one token, so <c>url(http://x.test/a/*b.png)</c> has no comment in it.
    /// <c>url("…")</c> is a function with a string in it, and may have comments around the string.
    /// </para>
    /// <para>
    /// An address with a space, a quote or a parenthesis in it is an error, and left to the scanner. A browser
    /// drops the declaration, but a page may have <c>url(data:image/svg+xml,&lt;svg fill='red'&gt;…)</c>, and
    /// the scanners find the end of that by its quotes and parentheses. An address without a <c>/*</c> is left
    /// to them as well. The name counts as it is written: <c>u\72l(…)</c> is not recognised.
    /// </para>
    /// </remarks>
    internal static int SkipUrlWithCommentMark(string text, int open)
    {
        if (open < 3 || string.Compare(text, open - 3, "url", 0, 3, StringComparison.OrdinalIgnoreCase) != 0)
            return open;
        // The end of a longer name: `-url(`, or `\:url(`, where a backslash makes the colon part of it.
        if (open > 3 && (IsNameCharacter(text[open - 4]) || IsValidEscape(text, open - 5)))
            return open;

        var start = open + 1;
        while (start < text.Length && IsWhitespace(text[start]))
            start++;
        var end = start;
        while (end < text.Length && !IsWhitespace(text[end]) && text[end] is not ('(' or ')' or '"' or '\''))
            end = IsValidEscape(text, end) ? ConsumeEscape(text, end) : end + 1;
        var close = end;
        while (close < text.Length && IsWhitespace(text[close]))
            close++;

        // A url left open ends where the text does.
        var isUrl = close == text.Length || text[close] == ')';
        return isUrl && text.IndexOf("/*", start, end - start, StringComparison.Ordinal) >= 0 ? end - 1 : open;
    }

    /// <summary>
    /// Returns <paramref name="text"/> without its comments, and with nothing in their place. A comment
    /// left open runs to the end of the text.
    /// </summary>
    /// <remarks>
    /// A <c>/*</c> opens no comment in a string or in an unquoted <c>url(…)</c>. It was looked for without
    /// regard to either, which made <c>content: "a/*b"</c> an open string and cut
    /// <c>url(http://x.test/a/*b.png)</c> short.
    /// </remarks>
    public static string RemoveComments(string text) => ReplaceComments(text, "");

    /// <summary>
    /// Finds comments as <see cref="RemoveComments"/> does, and puts <paramref name="replacement"/> in the
    /// place of each. A space keeps apart what has only a comment between it, as in <c>1px/**/2px</c>.
    /// Nothing comes after a comment that is left open, and nothing is put in its place.
    /// </summary>
    internal static string ReplaceComments(string text, string replacement)
    {
        if (!text.Contains("/*", StringComparison.Ordinal))
            return text;

        var builder = new StringBuilder(text.Length);
        var position = 0;
        char quote = '\0';
        for (var index = 0; index < text.Length; index++)
        {
            var character = text[index];
            if (quote != '\0')
            {
                // CSS Syntax §4.3.5: a newline ends the string, but not one that belongs to an escape, and
                // a carriage return and a line feed are one newline.
                if (character == '\\')
                {
                    index = ConsumeEscape(text, index) - 1;
                    if (text[index] == '\r' && index + 1 < text.Length && text[index + 1] == '\n')
                        index++;
                }
                else if (character == quote || character is '\n' or '\r' or '\f')
                {
                    quote = '\0';
                }
                continue;
            }

            if (character is '"' or '\'')
            {
                quote = character;
                continue;
            }
            if (IsValidEscape(text, index))
            {
                index++;
                continue;
            }
            if (character == '(')
            {
                index = SkipUrlWithCommentMark(text, index);
                continue;
            }
            if (character == '/' && index + 1 < text.Length && text[index + 1] == '*')
            {
                builder.Append(text, position, index - position);
                var close = text.IndexOf("*/", index + 2, StringComparison.Ordinal);
                if (close < 0)
                    return builder.ToString();
                builder.Append(replacement);
                position = close + 2;
                index = position - 1;
            }
        }
        return builder.Append(text, position, text.Length - position).ToString();
    }
}
