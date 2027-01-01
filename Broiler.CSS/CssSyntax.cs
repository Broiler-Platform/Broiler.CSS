using System;
using System.Collections.Generic;
using System.Text;
using Broiler.CSS.Cssom;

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

    internal static bool IsOnlyWhitespace(ReadOnlySpan<char> text)
    {
        foreach (var character in text)
        {
            if (!IsWhitespace(character))
                return false;
        }
        return true;
    }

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
    public static bool IsValidEscape(string text, int index) => IsValidEscape(text.AsSpan(), index);

    internal static bool IsValidEscape(ReadOnlySpan<char> text, int index)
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
    /// Whether the backslash starts an escape at all is <see cref="IsValidEscape(string, int)"/>'s question; this
    /// only measures one. A scanner that splits or trims selector text copies an escape whole with
    /// it, so that the space of <c>#a\ b</c> or the terminator of <c>#\20 x</c> is never read as a
    /// combinator or as trailing whitespace.
    /// </remarks>
    public static int ConsumeEscape(string text, int index) => ConsumeEscape(text.AsSpan(), index);

    internal static int ConsumeEscape(ReadOnlySpan<char> text, int index)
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
        var trimmed = TrimWhitespacePreservingEscapes(text.AsSpan());
        return trimmed.Length == text.Length ? text : trimmed.ToString();
    }

    internal static ReadOnlySpan<char> TrimWhitespacePreservingEscapes(ReadOnlySpan<char> text)
    {
        if (!text.Contains('\\'))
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

        return text[start..end];
    }

    /// <summary>
    /// Splits <paramref name="text"/> at every <paramref name="separator"/> outside brackets, strings, escapes
    /// and comments. The parts keep their white space and comments, and there is always at least one.
    /// </summary>
    /// <remarks>
    /// CSS Syntax 3, "consume a simple block": only its own closer ends the innermost open bracket. Any other is
    /// part of the text, so <c>1px); color: red</c> is two parts at <c>;</c>. Counted, that <c>)</c> kept every
    /// separator after it from being found. What is wrong with a part is for the caller to say.
    /// </remarks>
    public static IEnumerable<string> SplitTopLevel(string text, char separator)
    {
        var start = 0;
        for (var index = FindTopLevelSeparator(text, separator, start);
             index >= 0;
             index = FindTopLevelSeparator(text, separator, start))
        {
            yield return text[start..index];
            start = index + 1;
        }

        yield return text[start..];
    }

    internal static int FindCommentEnd(ReadOnlySpan<char> text, int contentStart)
    {
        var offset = text[contentStart..].IndexOf("*/", StringComparison.Ordinal);
        return offset < 0 ? -1 : contentStart + offset;
    }

    /// <summary>The characters that are white space in CSS, as separators for <see cref="TopLevelParts"/>.</summary>
    public const string Whitespace = " \t\n\r\f";

    /// <summary>
    /// The parts of <paramref name="text"/> between any of the <paramref name="separators"/> outside brackets, strings,
    /// escapes and comments. They are trimmed, and empty ones are left out.
    /// </summary>
    public static List<string> TopLevelParts(string text, ReadOnlySpan<char> separators)
    {
        var parts = new List<string>();
        var start = 0;
        while (start <= text.Length)
        {
            var separator = FindTopLevelSeparator(text, separators, start);
            var end = separator < 0 ? text.Length : separator;
            var part = TrimPreservingEscapes(text[start..end]);
            if (part.Length > 0)
                parts.Add(part);
            start = end + 1;
        }

        return parts;
    }

    /// <inheritdoc cref="FindTopLevelSeparator(ReadOnlySpan{char}, ReadOnlySpan{char}, int)"/>
    public static int FindTopLevelSeparator(ReadOnlySpan<char> text, char separator, int start = 0) =>
        FindTopLevelSeparator(text, new ReadOnlySpan<char>(in separator), start);

    /// <summary>
    /// The index of the first separator in <paramref name="text"/>, from <paramref name="start"/> on, that is outside
    /// brackets, strings, escapes and comments, or <c>-1</c> if there is none. For the brackets see
    /// <see cref="SplitTopLevel"/>. A <c>{</c> can be a separator itself, and a letter or a digit cannot.
    /// </summary>
    public static int FindTopLevelSeparator(ReadOnlySpan<char> text, ReadOnlySpan<char> separators, int start = 0)
    {
        Span<char> closers = stackalloc char[16];
        var depth = 0;
        for (var index = start; index < text.Length; index++)
        {
            // Most of a sheet is this, and it is no separator.
            var character = text[index];
            if (char.IsAsciiLetterOrDigit(character))
                continue;

            if (character is '"' or '\'')
            {
                index = SkipString(text, index) - 1;
                continue;
            }
            // An escape is passed over whole: the space of `#a\ b` is part of the name, and that of `#\20 x` ends it.
            if (IsValidEscape(text, index))
            {
                index = ConsumeEscape(text, index) - 1;
                continue;
            }
            if (character == '/' && index + 1 < text.Length && text[index + 1] == '*')
            {
                var close = FindCommentEnd(text, index + 2);
                index = close < 0 ? text.Length : close + 1;
                continue;
            }

            if (depth == 0 && separators.Contains(character))
                return index;

            var closer = character switch { '(' => ')', '[' => ']', '{' => '}', _ => '\0' };
            if (closer != '\0')
            {
                if (depth == closers.Length)
                {
                    var larger = new char[depth * 2];
                    closers.CopyTo(larger);
                    closers = larger;
                }

                closers[depth++] = closer;
                if (character == '(')
                    index = SkipUrlAddress(text, index);
            }
            else if (depth > 0 && closers[depth - 1] == character)
            {
                depth--;
            }
        }

        return -1;
    }

    /// <summary>The index behind the string that starts at <paramref name="index"/>. The end of the text ends it too.</summary>
    internal static int SkipString(ReadOnlySpan<char> text, int index)
    {
        var quote = text[index++];
        while (index < text.Length && text[index] != quote)
            index += text[index] == '\\' ? 2 : 1;
        return Math.Min(index + 1, text.Length);
    }

    /// <summary>
    /// Whether <paramref name="text"/> has a <c>)</c>, <c>]</c> or <c>}</c> in it that closes nothing, at the top
    /// level or in another bracket: <c>1px)</c>, <c>calc(1px])</c>. One in a string, an escape, a comment or the
    /// address of a url is no bracket.
    /// </summary>
    /// <remarks>
    /// No declaration is valid with one, not even that of a custom property, whose value may be nearly anything
    /// else (CSS Syntax 3 §8.2, <c>&lt;declaration-value&gt;</c>). The brace of a rule is one too where a function in
    /// front of it is left open, as in <c>a { width: calc(1px }</c>, and takes it in.
    /// </remarks>
    internal static bool HasStrayCloser(ReadOnlySpan<char> text)
    {
        if (!text.ContainsAny(')', ']', '}'))
            return false;

        var closers = new Stack<char>();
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

            switch (character)
            {
                case '"' or '\'': quote = character; break;
                case '\\' when IsValidEscape(text, index): index++; break;
                case '/' when index + 1 < text.Length && text[index + 1] == '*':
                    var commentEnd = FindCommentEnd(text, index + 2);
                    if (commentEnd < 0)
                        return false;
                    index = commentEnd + 1;
                    break;
                case '{': closers.Push('}'); break;
                case '[': closers.Push(']'); break;
                case '(': closers.Push(')'); index = SkipUrlAddress(text, index); break;
                case '}' or ']' or ')':
                    if (!closers.TryPop(out var closer) || closer != character)
                        return true;
                    break;
            }
        }
        return false;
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
    public static int FindMatching(string text, int openingIndex, char open, char close) =>
        FindMatchingDelimiter(text.AsSpan(0, text.Length), openingIndex, open, close);

    internal static int FindMatchingDelimiter(ReadOnlySpan<char> text, int openingIndex, char open, char close)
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
                var commentEnd = FindCommentEnd(text, index + 2);
                if (commentEnd < 0)
                    return -1;
                index = commentEnd + 1;
                continue;
            }
            if (character == '(')
                index = SkipUrlAddress(text, index);

            if (character == open)
                depth++;
            else if (character == close && --depth == 0)
                return index;
        }
        return -1;
    }

    /// <summary>
    /// CSS Syntax §5.4.7 "consume a component value": answers the index just past the one at
    /// <paramref name="index"/>. That is a function or a block with all that is in it, a string, a name, a hash, a
    /// number with its unit, or else a single character.
    /// </summary>
    /// <remarks>
    /// Two of them need white space in between only if they would be read as one. <c>0-100vw</c>, <c>100%auto</c>,
    /// <c>2px.5px</c>, <c>solid#f00</c> and <c>url(a.png)no-repeat</c> are two each, and <c>2px-3px</c> is one, with
    /// the unit <c>px-3px</c>.
    /// </remarks>
    public static int ConsumeComponentValue(string text, int index)
    {
        var first = text[index];
        if (first is '"' or '\'')
            return SkipString(text, index);

        if (CssLengthParser.TryScanCssNumber(text.AsSpan(index), out var length))
        {
            index += length;
            if (index < text.Length && text[index] == '%')
                return index + 1;

            CssLayerNameMetadata.TryConsumeIdent(text, ref index);
            return index;
        }

        if (first == '#')
            return CssSelectorParser.ConsumeName(text, index + 1);

        if (CssLayerNameMetadata.TryConsumeIdent(text, ref index) && (index == text.Length || text[index] != '('))
            return index;

        // The arguments of a function, or a block. One that is left open goes on to the end of the text.
        var end = text[index] switch
        {
            '(' => FindMatching(text, index, '(', ')'),
            '[' => FindMatching(text, index, '[', ']'),
            '{' => FindMatching(text, index, '{', '}'),
            _ => index,
        };
        return end < 0 ? text.Length : end + 1;
    }

    /// <summary>
    /// Lets a scanner step over the address of an unquoted <c>url(…)</c>: given a <c>(</c>, answers the index of
    /// the last character of that address, and <paramref name="open"/> itself if there is none.
    /// </summary>
    /// <remarks>
    /// <para>
    /// CSS Syntax §4.3.6: such a url is one token, so <c>url(http://x.test/a/*b.png)</c> has no comment in it, and
    /// <c>url(a]b.png)</c> and <c>url(a[b.png)</c> have no bracket. <c>url("…")</c> is a function with a string in
    /// it, and may have comments around the string.
    /// </para>
    /// <para>
    /// An address with a space, a quote or a parenthesis in it is an error, and left to the scanner. A browser
    /// drops the declaration, but a page may have <c>url(data:image/svg+xml,&lt;svg fill='red'&gt;…)</c>, and
    /// the scanners find the end of that by its quotes and parentheses. The name counts as it is written:
    /// <c>u\72l(…)</c> is not recognised.
    /// </para>
    /// </remarks>
    internal static int SkipUrlAddress(ReadOnlySpan<char> text, int open)
    {
        // A url left open ends where the text does.
        var isUrl = TryReadUrl(text, open, out var end, out var close)
            && (close == text.Length || text[close] == ')');
        return isUrl ? end - 1 : open;
    }

    /// <summary>
    /// Whether the <c>(</c> at <paramref name="open"/> is that of an unquoted <c>url(…)</c>. If so, its address
    /// ends at <paramref name="end"/>, and the white space behind it at <paramref name="close"/>. The url is
    /// invalid if anything but a <c>)</c> is there.
    /// </summary>
    internal static bool TryReadUrl(ReadOnlySpan<char> text, int open, out int end, out int close)
    {
        end = close = open;
        if (open < 3 || !text.Slice(open - 3, 3).Equals("url", StringComparison.OrdinalIgnoreCase))
            return false;
        // The end of a longer name: `-url(`, or `\:url(`, where a backslash makes the colon part of it.
        if (open > 3 && (IsNameCharacter(text[open - 4]) || IsValidEscape(text, open - 5)))
            return false;

        var start = open + 1;
        while (start < text.Length && IsWhitespace(text[start]))
            start++;
        if (start < text.Length && text[start] is '"' or '\'')
            return false;

        end = start;
        while (end < text.Length && !IsWhitespace(text[end]) && text[end] is not ('(' or ')' or '"' or '\''))
            end = IsValidEscape(text, end) ? ConsumeEscape(text, end) : end + 1;
        close = end;
        while (close < text.Length && IsWhitespace(text[close]))
            close++;
        return true;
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
    /// Returns a declaration, or the prelude of an at-rule, without its comments. What only a comment keeps apart stays
    /// apart: <c>1px/**/2px</c> is <c>1px 2px</c>, and not one number with the unit <c>px2px</c>.
    /// </summary>
    /// <remarks>
    /// A comment is no white space (CSS Syntax 3 §4.3.2), so there is a space only where the text on both sides would be
    /// read as one. Elsewhere it could make something else of the value: <c>calc(1px/**/+ 2px)</c> is invalid. This is
    /// not for the selectors of a rule or an <c>@scope</c>, where a space is a combinator.
    /// </remarks>
    internal static string RemoveCommentsBetweenTokens(string text) => ReplaceComments(text, null);

    /// <summary>
    /// Finds comments as <see cref="RemoveComments"/> does, and puts <paramref name="replacement"/> in the
    /// place of each. A space keeps apart what has only a comment between it, as in <c>1px/**/2px</c>.
    /// Nothing comes after a comment that is left open, and nothing is put in its place. Without a
    /// <paramref name="replacement"/> it is for <see cref="RemoveCommentsBetweenTokens"/>.
    /// </summary>
    internal static string ReplaceComments(string text, string? replacement)
    {
        if (!text.Contains("/*", StringComparison.Ordinal))
            return text;

        var builder = new StringBuilder(text.Length);
        var position = 0;
        var escapeEnd = -1;
        var depth = 0;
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
                escapeEnd = ConsumeEscape(text, index);
                index = escapeEnd - 1;
                continue;
            }
            if (character == '(')
            {
                depth++;
                index = SkipUrlAddress(text, index);
                continue;
            }
            if (character == ')')
                depth--;
            if (character == '/' && index + 1 < text.Length && text[index + 1] == '*')
            {
                builder.Append(text, position, index - position);
                var close = text.IndexOf("*/", index + 2, StringComparison.Ordinal);
                if (close < 0)
                    return builder.ToString();
                position = close + 2;
                var separator = replacement ?? SeparatorFor(builder, text.AsSpan(position), index == escapeEnd, depth > 0);
                builder.Append(separator);
                // Another comment may follow, and what is behind that one is still right behind the escape.
                if (index == escapeEnd && separator.Length == 0)
                    escapeEnd = position;
                index = position - 1;
            }
        }
        return builder.Append(text, position, text.Length - position).ToString();
    }

    // What has to stand between two parts of a text that had a comment between them, so that they are not read as one
    // token (CSS Syntax 3 §9 has a table of these).
    private static string SeparatorFor(StringBuilder before, ReadOnlySpan<char> after, bool isBehindEscape, bool isInParentheses)
    {
        if (before.Length == 0 || after.IsEmpty)
            return "";

        // A calculation takes a sign by itself for an operator if it has white space on both sides, and a comment is none.
        var (last, next) = (before[^1], after[0]);
        if (isInParentheses)
        {
            var isBehindSign = last == '+' || (last == '-' && (before.Length == 1 || !IsNameCharacter(before[^2])));
            var isBeforeSign = next == '-' && !(after.Length > 1 && (IsNameCharacter(after[1]) || after[1] is '.' or '\\'));
            if (isBehindSign || isBeforeSign)
                return "";
        }

        // The first space may still belong to the escape: `\61 b` is one name. That goes for one behind the comment, too.
        var startsWord = IsNameCharacter(next) || next == '\\';
        if (isBehindEscape)
            return startsWord || next == '(' || IsWhitespace(next) ? "  " : "";

        // A dot only belongs to a number: `a1/**/.b` is the name of a layer, with nothing between its parts.
        var startsFraction = next == '.' && after.Length > 1 && char.IsAsciiDigit(after[1]);
        var isOneToken = last switch
        {
            '#' or '@' => startsWord,
            '.' => char.IsAsciiDigit(next),
            '+' => startsWord || startsFraction,
            '/' => next == '*',
            _ => IsNameCharacter(last) && (startsWord || next == '(' ||
                ((startsFraction || next == '%') && (last == '-' || char.IsAsciiDigit(last)))),
        };
        return isOneToken ? " " : "";
    }

    /// <summary>
    /// Returns <paramref name="text"/> with everything closed that is still open at its end: functions,
    /// brackets, urls, strings and comments. The end of a style sheet closes them, and so does that of a
    /// <c>style</c> attribute (CSS Syntax §2.2).
    /// </summary>
    /// <remarks>
    /// <para>
    /// What is invalid has to stay so, and is returned as it is: a closer that closes nothing, as in
    /// <c>calc(1px }</c>, a newline in a string, and a space or a quote in an unquoted url. A text that lacks
    /// its closer further up, and so goes on with the rest of the sheet, mostly has one of these.
    /// </para>
    /// <para>
    /// A backslash with nothing behind it stands for U+FFFD (§4.3.7), and for nothing in a string (§4.3.5).
    /// Left where it is, it would escape what closes the text.
    /// </para>
    /// </remarks>
    public static string CloseOpenConstructs(string text)
    {
        if (text.AsSpan().IndexOfAny("([{\"'\\/") < 0)
            return text;

        var closers = new Stack<char>();
        var quote = '\0';
        var isInComment = false;
        for (var index = 0; index < text.Length; index++)
        {
            var character = text[index];
            if (character == '\\')
            {
                index = ConsumeEscape(text, index) - 1;
                if (text[index] == '\r' && index + 1 < text.Length && text[index + 1] == '\n')
                    index++;
            }
            else if (quote != '\0')
            {
                if (character is '\n' or '\r' or '\f')
                    return text;
                if (character == quote)
                    quote = '\0';
            }
            else if (character is '"' or '\'')
            {
                quote = character;
            }
            else if (character == '/' && index + 1 < text.Length && text[index + 1] == '*')
            {
                var end = text.IndexOf("*/", index + 2, StringComparison.Ordinal);
                if (end < 0)
                {
                    isInComment = true;
                    break;
                }
                index = end + 1;
            }
            else if (character == '(' && TryReadUrl(text, index, out _, out var close))
            {
                if (close == text.Length)
                    closers.Push(')');
                else if (text[close] != ')')
                    return text;
                index = close;
            }
            else if (character is '(' or '[' or '{')
            {
                closers.Push(character switch { '(' => ')', '[' => ']', _ => '}' });
            }
            else if (character is ')' or ']' or '}' && (!closers.TryPop(out var closer) || closer != character))
            {
                return text;
            }
        }

        // An even number of backslashes at the end are escaped ones.
        var isInEscape = !isInComment && (text.Length - text.AsSpan().TrimEnd('\\').Length) % 2 == 1;
        if (quote == '\0' && closers.Count == 0 && !isInComment && !isInEscape)
            return text;

        var builder = new StringBuilder(text);
        if (isInEscape)
            builder.Length--;
        if (quote != '\0')
            builder.Append(quote);
        else if (isInEscape)
            builder.Append('\uFFFD');
        else if (isInComment)
            builder.Append("*/");
        foreach (var closer in closers)
            builder.Append(closer);
        return builder.ToString();
    }
}
