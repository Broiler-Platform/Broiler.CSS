using System;
using System.Collections.Generic;

namespace Broiler.CSS.Dom;

/// <summary>What the <c>var()</c> and <c>env()</c> functions in a value say about it before they are substituted.</summary>
internal enum Substitutions
{
    /// <summary>There are none.</summary>
    None,

    /// <summary>
    /// There are none, but the name of one has a <c>#</c> or an <c>@</c> right in front of it, as in
    /// <c>#var(--x)</c>. Only a custom property can have that.
    /// </summary>
    CustomOnly,

    /// <summary>All are written as they have to be. Whether the value is valid shows when they are substituted.</summary>
    Valid,

    /// <summary>One is not, and the value is invalid for every property, a custom one included.</summary>
    Malformed,
}

/// <summary>
/// Finds the functions in a value that are substituted, <c>var()</c> and <c>env()</c>, and checks how they are
/// written. It also finds others by their names.
/// </summary>
/// <remarks>
/// <para>
/// This is their grammar (CSS Variables 1 §3, CSS Environment Variables 1 §3). The end of the text closes what is
/// still open.
/// <code>
/// var( &lt;custom-property-name&gt; [ , &lt;declaration-value&gt;? ]? )
/// env( &lt;custom-ident&gt; &lt;integer [0,∞]&gt;* [ , &lt;declaration-value&gt;? ]? )
/// </code>
/// </para>
/// <para>
/// The fallback, a <c>&lt;declaration-value&gt;</c>, may be nearly anything (CSS Syntax 3 §8.2). It has no closer
/// that closes nothing, no string with a newline in it and no broken url, and outside of brackets neither a
/// <c>;</c> nor a <c>!</c>.
/// </para>
/// <para>
/// The text of a function in a string is none, and nor is the end of a longer name, as in <c>myvar(--x)</c>. A name
/// is what its escapes stand for, so that <c>v\61r(--x)</c> is a <c>var()</c>.
/// </para>
/// <para>
/// With a <c>#</c> or an <c>@</c> right in front of it, a name is one token with that (CSS Syntax 3 §4.3.1). So
/// <c>#var(--x)</c> is a hash and a block in parentheses, while <c># var(--x)</c> has a function.
/// </para>
/// </remarks>
internal static class SubstitutionSyntax
{
    /// <summary>A <c>var()</c> or an <c>env()</c>: where its name starts, and where its parenthesis opens.</summary>
    public readonly record struct Function(int Start, int Open, bool IsEnv);

    /// <summary>Whether <paramref name="value"/> has a <c>var()</c> or an <c>env()</c>, malformed or not.</summary>
    public static bool HasFunction(string value) => MayHaveFunction(value) && Find(value, 0) is not null;

    /// <summary>The first function in <paramref name="value"/> from <paramref name="start"/> on, or null.</summary>
    /// <remarks>
    /// This is for a value that is declared. The parser has taken the comments out of it, which one that a script
    /// has <see cref="Check"/> look at may still have. It leaves <c>#var(--x)</c> of <c>#/**/var(--x)</c> as well,
    /// where a browser has a function to substitute.
    /// </remarks>
    public static Function? Find(string value, int start)
    {
        while (TryFindName(value, ref start, out var name))
        {
            if (IsFunction(value, name, start, out var isEnv))
                return new Function(name, start, isEnv);
        }

        return null;
    }

    /// <summary>
    /// The first function from <paramref name="start"/> on that is called <paramref name="function"/>, which is neither
    /// <c>var</c> nor <c>env</c>.
    /// </summary>
    public static Function? Find(string function, string value, int start)
    {
        // Every value is asked, and few have it. A name with an escape in it is not worth the search.
        if (value.IndexOf(function, start, StringComparison.OrdinalIgnoreCase) < 0)
            return null;

        while (TryFindName(value, ref start, out var name))
        {
            if (IsFunctionNamed(function, value, name, start))
                return new Function(name, start, IsEnv: false);
        }

        return null;
    }

    /// <summary>
    /// Checks every function in <paramref name="value"/>, also one in a fallback, in the arguments of another
    /// function, in brackets or in a <c>{}</c> block. Whatever else may be wrong with the value is not looked for.
    /// </summary>
    /// <remarks>
    /// This goes through the text once. It does not recurse, because a page can nest more brackets than the call
    /// stack has room for.
    /// </remarks>
    public static Substitutions Check(string value)
    {
        if (!MayHaveFunction(value))
            return Substitutions.None;

        var result = Substitutions.None;

        // Whether there is another function that a browser substitutes. Until then it takes a `#var(--x)` beside or in
        // that for any property.
        var hasOther = false;

        // The brackets that are open, the innermost on top, and how many of them have a fallback in them. Most values
        // are a `var(--x)` with nothing in brackets, and need no stack.
        Stack<(char Closer, bool IsFallback)>? open = null;
        var fallbacks = 0;
        for (var index = 0; index < value.Length;)
        {
            if (IsInName(value, index))
            {
                var name = index;
                index = ConsumeName(value, index);
                if (IsFunction(value, name, index, out var isEnv))
                {
                    if (!TryReadArguments(value, ref index, isEnv))
                        return Substitutions.Malformed;

                    result = Substitutions.Valid;
                    if (index < value.Length && value[index] == ',')
                    {
                        (open ??= new()).Push((')', true));
                        fallbacks++;
                    }

                    index++;
                }
                else if (IsUnquotedUrl(value, name, index))
                {
                    // This is one token, and nothing in it is a bracket or a comment. Outside of a fallback, a broken
                    // one is read like any other function, as elsewhere (CssSyntax.SkipUrlAddress).
                    var end = ConsumeUrlAddress(value, index + 1);
                    if (end == value.Length || value[end] == ')')
                        index = end + 1;
                    else if (fallbacks > 0)
                        return Substitutions.Malformed;
                }
                else
                {
                    hasOther |= IsSubstitutedByBrowsers(value, name, index);
                }

                continue;
            }

            var innermost = open is { Count: > 0 } ? open.Peek() : default;
            var character = value[index];
            switch (character)
            {
                case '"' or '\'':
                    index = ConsumeString(value, index, out var isBroken);
                    if (isBroken && fallbacks > 0)
                        return Substitutions.Malformed;
                    continue;

                case '#' or '@':
                    // One token with the name behind it, so that this is not the name of a function.
                    var start = index + 1;
                    index = ConsumeName(value, start);
                    if (result == Substitutions.None && IsFunction(value, start, index, out _))
                        result = Substitutions.CustomOnly;
                    continue;

                case '/' when IsCommentStart(value, index):
                    index = ConsumeComment(value, index);
                    continue;

                case '(':
                    (open ??= new()).Push((')', false));
                    break;

                case '[':
                    (open ??= new()).Push((']', false));
                    break;

                case '{':
                    (open ??= new()).Push(('}', false));
                    break;

                case ')' or ']' or '}':
                    if (character == innermost.Closer)
                    {
                        open!.Pop();
                        fallbacks -= innermost.IsFallback ? 1 : 0;
                    }
                    else if (fallbacks > 0)
                    {
                        return Substitutions.Malformed;
                    }
                    break;

                case ';' or '!' when innermost.IsFallback:
                    return Substitutions.Malformed;
            }

            index++;
        }

        return hasOther && result == Substitutions.CustomOnly ? Substitutions.None : result;
    }

    /// <summary>
    /// The <paramref name="name"/> in a <c>var()</c> as the parser files a declaration of the property: <c>\--x</c>
    /// is <c>--x</c>, and the escapes behind the hyphens stay as they are written.
    /// </summary>
    public static string CustomPropertyNameOf(string name)
    {
        if (name.StartsWith("--", StringComparison.Ordinal) || !name.Contains('\\'))
            return name;

        var end = 0;
        for (var hyphens = 0; hyphens < 2; hyphens++)
        {
            var start = end;
            if (start == name.Length)
                return name;

            end = IsEscape(name, start) ? ConsumeEscape(name, start) : start + 1;
            if (RendererStyleQueries.UnescapeIdentifier(name[start..end]) != "-")
                return name;
        }

        return string.Concat("--", name.AsSpan(end));
    }

    /// <summary>
    /// Whether it takes a closer look to see if <paramref name="value"/> has a function. Every declaration is asked,
    /// and few have the text of one. With a backslash, the name can be written in another way.
    /// </summary>
    private static bool MayHaveFunction(string value) =>
        value.Contains('(') &&
        (value.Contains("var(", StringComparison.OrdinalIgnoreCase) ||
            value.Contains("env(", StringComparison.OrdinalIgnoreCase) ||
            value.Contains('\\'));

    // ---- The functions -----------------------------------------------------

    private static bool IsFunction(string value, int start, int end, out bool isEnv)
    {
        isEnv = IsFunctionNamed("env", value, start, end);
        return isEnv || IsFunctionNamed("var", value, start, end);
    }

    // An attr(), an if() or a custom function.
    private static bool IsSubstitutedByBrowsers(string value, int start, int end) =>
        IsFunctionNamed("attr", value, start, end) || IsFunctionNamed("if", value, start, end) ||
        (end < value.Length && value[end] == '(' && IsCustomPropertyName(value.AsSpan(start, end - start)));

    /// <summary>
    /// Whether what is between <paramref name="start"/> and <paramref name="end"/>, which <see cref="ConsumeName"/>
    /// has found, is <paramref name="name"/>, and has a parenthesis right behind it.
    /// </summary>
    private static bool IsFunctionNamed(string name, string value, int start, int end)
    {
        if (end == value.Length || value[end] != '(')
            return false;

        var written = value.AsSpan(start, end - start);
        return written.Length == name.Length
            ? written.Equals(name, StringComparison.OrdinalIgnoreCase)
            : written.Contains('\\') &&
                RendererStyleQueries.UnescapeIdentifier(written.ToString()).Equals(name, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Goes from the <c>(</c> of a function at <paramref name="index"/> to the comma before its fallback, to its
    /// <c>)</c>, or to the end of the text. False if anything is in between that does not belong there.
    /// </summary>
    private static bool TryReadArguments(string value, ref int index, bool isEnv)
    {
        var start = SkipTrivia(value, index + 1);
        index = ConsumeName(value, start);
        var name = value.AsSpan(start, index - start);
        if (isEnv ? !IsIdentifier(name) : !IsCustomPropertyName(name))
            return false;

        index = SkipTrivia(value, index);
        if (isEnv)
        {
            for (var end = ConsumeInteger(value, index); end > index; end = ConsumeInteger(value, index))
                index = SkipTrivia(value, end);
        }

        return index == value.Length || value[index] is ',' or ')';
    }

    // Something has to follow the two hyphens (CSS Variables 1 §2).
    private static bool IsCustomPropertyName(ReadOnlySpan<char> name) =>
        name is ['-', '-', _, ..] || (name.Contains('\\') && CustomPropertyNameOf(name.ToString()) is ['-', '-', _, ..]);

    // ConsumeName goes over a number as well, and over a hyphen alone.
    private static bool IsIdentifier(ReadOnlySpan<char> name)
    {
        var rest = name is ['-', ..] ? name[1..] : name;
        return rest.Length > 0 && (CssSyntax.IsNameStart(rest[0]) || rest[0] is '-' or '\\');
    }

    /// <summary>
    /// The index past the integer at <paramref name="index"/>, or <paramref name="index"/> itself if none is there or
    /// if it is below 0. What makes another number of it, as in <c>1.5</c>, <c>1e3</c> and <c>1px</c>, is left, and
    /// does not belong where it is then.
    /// </summary>
    private static int ConsumeInteger(string value, int index)
    {
        var start = index < value.Length && value[index] is '+' or '-' ? index + 1 : index;
        var end = start;
        while (end < value.Length && char.IsAsciiDigit(value[end]))
            end++;

        var digits = value.AsSpan(start, end - start);
        return digits.IsEmpty || (value[index] == '-' && digits.ContainsAnyExcept('0')) ? index : end;
    }

    // ---- The text around them ----------------------------------------------

    /// <summary>
    /// Finds the next name from <paramref name="index"/> on that is not in a string and has no <c>#</c> or <c>@</c> right in
    /// front of it, and goes on to its end. False if there is none.
    /// </summary>
    private static bool TryFindName(string text, ref int index, out int start)
    {
        for (start = index; start < text.Length; start = index)
        {
            if (IsInName(text, start))
            {
                index = ConsumeName(text, start);
                return true;
            }

            index = text[start] switch
            {
                '"' or '\'' => ConsumeString(text, start, out _),
                '#' or '@' => ConsumeName(text, start + 1),
                _ => start + 1,
            };
        }

        return false;
    }

    private static bool IsInName(string text, int index) =>
        CssSyntax.IsNameCharacter(text[index]) || IsEscape(text, index);

    // A backslash at the end of the text is an escape too (CSS Syntax 3 §4.3.8).
    private static bool IsEscape(string text, int index) =>
        text[index] == '\\' && (index == text.Length - 1 || CssSyntax.IsValidEscape(text, index));

    // A carriage return and a line feed are one newline.
    private static int ConsumeEscape(string text, int index)
    {
        index = CssSyntax.ConsumeEscape(text, index);
        return text[index - 1] == '\r' && index < text.Length && text[index] == '\n' ? index + 1 : index;
    }

    // All that is written together. If that starts with a digit, it is a number with its unit.
    private static int ConsumeName(string text, int index)
    {
        while (index < text.Length)
        {
            if (CssSyntax.IsNameCharacter(text[index]))
                index++;
            else if (IsEscape(text, index))
                index = ConsumeEscape(text, index);
            else
                break;
        }

        return index;
    }

    private static int ConsumeString(string text, int index, out bool isBroken)
    {
        isBroken = false;
        var quote = text[index++];
        while (index < text.Length && text[index] != quote)
        {
            isBroken |= text[index] is '\n' or '\r' or '\f';
            index = text[index] == '\\' ? ConsumeEscape(text, index) : index + 1;
        }

        return Math.Min(index + 1, text.Length);
    }

    private static bool IsUnquotedUrl(string value, int start, int end)
    {
        if (!IsFunctionNamed("url", value, start, end))
            return false;

        var address = SkipWhitespace(value, end + 1);
        return address == value.Length || value[address] is not ('"' or '\'');
    }

    // Stops at what cannot be in the address of a url: a `)` or the end of the text, if the url is a valid one.
    private static int ConsumeUrlAddress(string text, int index)
    {
        index = SkipWhitespace(text, index);
        while (index < text.Length && !CssSyntax.IsWhitespace(text[index]) && text[index] is not ('(' or ')' or '"' or '\''))
        {
            if (text[index] == '\\' && !IsEscape(text, index))
                return index;
            index = text[index] == '\\' ? ConsumeEscape(text, index) : index + 1;
        }

        return SkipWhitespace(text, index);
    }

    private static int SkipWhitespace(string text, int index)
    {
        while (index < text.Length && CssSyntax.IsWhitespace(text[index]))
            index++;
        return index;
    }

    private static int SkipTrivia(string text, int index)
    {
        while ((index = SkipWhitespace(text, index)) < text.Length && IsCommentStart(text, index))
            index = ConsumeComment(text, index);
        return index;
    }

    private static bool IsCommentStart(string text, int index) =>
        text[index] == '/' && index + 1 < text.Length && text[index + 1] == '*';

    private static int ConsumeComment(string text, int index)
    {
        var end = text.IndexOf("*/", index + 2, StringComparison.Ordinal);
        return end < 0 ? text.Length : end + 2;
    }
}
