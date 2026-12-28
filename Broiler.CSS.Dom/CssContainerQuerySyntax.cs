using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Broiler.CSS.Cssom;

namespace Broiler.CSS.Dom;

/// <summary>The grammar of an <c>@container</c> prelude (CSS Conditional 5).</summary>
internal static class CssContainerQuerySyntax
{
    /// <summary>Splits an optional leading <c>&lt;container-name&gt;</c> off a container condition. A
    /// leading identifier that is not <c>not</c>/<c>and</c>/<c>or</c> and not the start of a
    /// parenthesised query is the name, as it is written; the remainder is the condition, which is empty if
    /// there is only a name.</summary>
    internal static (string? Name, string Condition) SplitContainerName(string member)
    {
        var text = CssSyntax.TrimPreservingEscapes(member);
        if (text.Length == 0 || text[0] == '(')
            return (null, text);

        var i = EndOfWord(text, 0);
        var first = text[..i];
        if (IsCombinator(first))
            return (null, text);

        // An identifier immediately followed by '(' is a FUNCTION, not a container name —
        // `@container style(--x: y)` queries an unnamed container, it does not name one "style".
        // Reading it as a name sent the lookup hunting for container-name: style, found nothing,
        // and made every style query false.
        if (i < text.Length && text[i] == '(')
            return (null, text);

        return (first, text[i..].TrimStart());
    }

    /// <summary>The parser trims a value without regard to an escape at its end, and leaves <c>main\</c> of
    /// <c>main\ </c>. This puts the space back that the escape needs.</summary>
    private static string RestoreEscapedSpace(string text) => text.EndsWith('\\') ? text + " " : text;

    /// <summary>The index behind the word at <paramref name="start"/>, which ends before white space or a
    /// parenthesis, but not before one that is part of an escape.</summary>
    private static int EndOfWord(string text, int start)
    {
        var i = start;
        while (i < text.Length && !char.IsWhiteSpace(text[i]) && text[i] != '(')
            i = SkipCharacter(text, i);
        return i;
    }

    /// <summary>The index behind the character at <paramref name="index"/>, or behind the escape that
    /// starts there.</summary>
    private static int SkipCharacter(string text, int index) =>
        CssSyntax.IsValidEscape(text, index) ? CssSyntax.ConsumeEscape(text, index) : index + 1;

    /// <summary>
    /// Whether a word is a <c>&lt;container-name&gt;</c>, in a query or in a declaration: an identifier
    /// other than <c>none</c>, <c>and</c>, <c>or</c>, <c>not</c>, <c>default</c> and the CSS-wide keywords,
    /// also if one of them is written with an escape. The name of a layer can be any identifier, these
    /// included.
    /// </summary>
    internal static bool IsContainerName(string word) => IsCustomIdentifier(word) && !IsCombinator(word);

    /// <summary>Whether <paramref name="word"/> is an identifier that a page can choose, for which <c>none</c> is taken.</summary>
    internal static bool IsCustomIdentifier(string word)
    {
        if (!CssLayerNameMetadata.IsValidSegment(word))
            return false;

        var name = RendererStyleQueries.UnescapeIdentifier(word);
        return !CssKeywords.IsReservedKeyword(name) && name.ToLowerInvariant() is not ("none" or "default");
    }

    /// <summary>
    /// Whether a declared <c>container-name</c> includes <paramref name="queryName"/>, in which the escapes
    /// are resolved. CSS compares names as identifiers: with regard to case, and by the characters that an
    /// escape stands for.
    /// </summary>
    internal static bool ContainerNameMatches(string? declaredNames, string queryName)
    {
        if (declaredNames is null)
            return false;

        // This is asked of one ancestor after the other, and most of them have other names. Only an escape
        // can keep a name from being found in the text.
        if (!declaredNames.Contains('\\') && !declaredNames.Contains(queryName, StringComparison.Ordinal))
            return false;

        foreach (var word in SplitContainerNames(RestoreEscapedSpace(declaredNames)))
        {
            // The declared word has to be a name as well: `5main` is none, and `\35 main` does not find it.
            if (RendererStyleQueries.UnescapeIdentifier(word) == queryName && IsContainerName(word))
                return true;
        }

        return false;
    }

    /// <summary>The words of a <c>container-name</c>, as they are written. White space ends a word, unless it
    /// is part of an escape.</summary>
    private static List<string> SplitContainerNames(string value)
    {
        var words = new List<string>();
        for (var i = 0; i < value.Length; i++)
        {
            var start = i;
            while (i < value.Length && !char.IsWhiteSpace(value[i]))
                i = SkipCharacter(value, i);

            if (i > start)
                words.Add(value[start..i]);
        }

        return words;
    }

    // ---- Condition evaluation ---------------------------------------------

    /// <summary>
    /// Bounds <c>@container</c> condition nesting. Every recursion step consumes at least one
    /// character of the prelude, so no real query comes close to this; the cap exists because a
    /// .NET stack overflow cannot be caught and kills the process outright, so a future grammar gap
    /// must degrade to "query unknown" (the rule is dropped) rather than take the host down.
    /// </summary>
    internal const int MaxContainerConditionDepth = 32;

    /// <summary>
    /// Whether an <c>@container</c> prelude is valid, which takes every member of its list to be in the grammar.
    /// Without that the rule applies to no element.
    /// </summary>
    internal static bool IsValidContainerPrelude(string prelude) =>
        CssSyntax.SplitTopLevel(prelude, ',').All(IsInGrammar);

    /// <summary>
    /// Whether one member of an <c>@container</c> prelude's list is in the grammar: a name, a condition, or
    /// both. A condition the engine cannot judge, such as <c>(foo: 1)</c>, is in it all the same.
    /// </summary>
    internal static bool IsInGrammar(string member)
    {
        var (name, condition) = SplitContainerName(member);
        if (name is not null && !IsContainerName(name))
            return false;

        return (name is not null && condition.Length == 0) || IsInGrammar(TokenizeContainerCondition(condition));
    }

    /// <summary>
    /// Whether the tokens of a condition are in the grammar, which is <c>not &lt;query-in-parens&gt;</c>, or
    /// <c>&lt;query-in-parens&gt;</c> joined by only <c>and</c> or only <c>or</c>.
    /// </summary>
    internal static bool IsInGrammar(List<string> tokens)
    {
        if (tokens.Count == 2)
            return CssKeywords.IsKeyword(tokens[0], "not") && IsQueryInParens(tokens[1]);

        // The queries have the even places, the last one included, and one and the same operator has
        // the places between them.
        if (tokens.Count % 2 == 0)
            return false;

        var op = tokens.Count > 1 && CssKeywords.IsKeyword(tokens[1], "or") ? "or" : "and";
        for (var i = 0; i < tokens.Count; i++)
        {
            if (i % 2 == 0 ? !IsQueryInParens(tokens[i]) : !CssKeywords.IsKeyword(tokens[i], op))
                return false;
        }

        return true;
    }

    /// <summary>
    /// Whether a branch of an <c>if()</c> can have this <paramref name="condition"/>: <c>else</c>, or one that is put
    /// together like that of an <c>@container</c>.
    /// </summary>
    internal static bool IsBranchCondition(string condition)
    {
        var tokens = TokenizeContainerCondition(condition);
        return (tokens.Count == 1 && CssKeywords.IsKeyword(ReadIdentifier(tokens[0]), "else")) || IsInGrammar(tokens);
    }

    /// <summary>
    /// Whether a token of <see cref="TokenizeContainerCondition"/> is a <c>&lt;query-in-parens&gt;</c>:
    /// a group in parentheses or a function token, whatever is asked in it. A word is none, not even
    /// the name of a feature: a condition with one, such as that of
    /// <c>(width > 5px and height > 5px)</c>, is outside the grammar.
    /// </summary>
    private static bool IsQueryInParens(string token) => token.StartsWith('(') || IsFunctionToken(token);

    /// <summary>Splits a condition into top-level tokens: parenthesised groups (nesting respected),
    /// function tokens, and the <c>and</c>/<c>or</c>/<c>not</c> keywords between them, in which an escape
    /// is resolved. A token with a parenthesis ends where that is closed; there are no tokens at all if one
    /// never is.</summary>
    internal static List<string> TokenizeContainerCondition(string s)
    {
        var tokens = new List<string>();
        var i = 0;
        while (i < s.Length)
        {
            if (char.IsWhiteSpace(s[i]))
            {
                i++;
                continue;
            }

            var start = i;
            i = EndOfWord(s, i);

            // Parentheses are a group of their own, or right behind a word the argument list of a
            // function token. Splitting `style` from its `(...)` would leave the argument looking like
            // a nested condition.
            if (i < s.Length && s[i] == '(')
            {
                i = MatchParen(s, i);
                if (i < 0)
                    return [];
            }

            var token = s[start..i];
            tokens.Add(IsCombinator(token) ? RendererStyleQueries.UnescapeIdentifier(token) : token);
        }

        return tokens;
    }

    /// <summary>
    /// Distinguishes a nested <c>&lt;container-condition&gt;</c> from a single
    /// <c>&lt;size-feature&gt;</c>, given a <c>&lt;query-in-parens&gt;</c> whose wrapping
    /// parentheses have been removed. A condition either opens another group or joins groups with a
    /// top-level <c>and</c>/<c>or</c>/<c>not</c>; a size feature does neither. Testing for a bare
    /// <c>(</c> instead misread the value function in <c>width = calc(100px + 10rem)</c> as
    /// nesting, and re-tokenizing that produced the same token at every level — an unbounded
    /// recursion that took the process down with it.
    /// </summary>
    internal static bool IsNestedCondition(string inner)
    {
        // A leading '(' that never closes is malformed, not nesting. Recursing on it would hand the
        // same unbalanced text back to the tokenizer unchanged; treating it as a size feature makes
        // the query unknown, which is how every other unparsable prelude already behaves.
        if (inner.StartsWith('(') && MatchParen(inner, 0) > 0)
            return true;

        foreach (var token in TokenizeContainerCondition(inner))
        {
            if (IsCombinator(token))
                return true;
        }

        return false;
    }

    /// <summary>Whether a word is an operator, which can be written with an escape. Escaped white space is
    /// part of the word, so that <c>not\ </c> is none.</summary>
    private static bool IsCombinator(string token) =>
        ReadIdentifier(token) is { } word &&
        (word.Equals("and", StringComparison.OrdinalIgnoreCase) ||
         word.Equals("or", StringComparison.OrdinalIgnoreCase) ||
         word.Equals("not", StringComparison.OrdinalIgnoreCase));

    /// <summary>Strips the parentheses of a <c>( … )</c> group, or reports false when
    /// <paramref name="text"/> is not one — including when a leading <c>(</c> is closed before the
    /// end, as in <c>(width) and (height)</c>, where stripping both ends would splice two groups
    /// into one malformed condition.</summary>
    internal static bool TryUnwrapGroup(string text, out string inner)
    {
        inner = string.Empty;
        if (text.Length == 0 || text[0] != '(' || MatchParen(text, 0) != text.Length)
            return false;

        inner = text[1..^1].Trim();
        return true;
    }

    /// <summary>True when <paramref name="text"/> is exactly one function token — an identifier
    /// followed by a parenthesised argument list that closes at the end of the string.</summary>
    internal static bool IsFunctionToken(string text) => TryReadFunction(text, out _, out _);

    /// <summary>Reads a whole-string <c>name(args)</c> function token, and resolves the escapes in the
    /// name. The parenthesis comes right behind the name: <c>not (width)</c> and <c>style (--flag: on)</c>
    /// are a word and a group, and <c>not(width)</c> is a function that happens to be named like the
    /// operator.</summary>
    private static bool TryReadFunction(string text, out string name, out string arguments)
    {
        name = string.Empty;
        arguments = string.Empty;

        var open = EndOfWord(text, 0);
        if (open == text.Length || text[open] != '(' || ReadIdentifier(text[..open]) is not { } identifier ||
            MatchParen(text, open) != text.Length)
            return false;

        name = identifier;
        arguments = text[(open + 1)..^1].Trim();
        return true;
    }

    /// <summary>
    /// Reads a word as an identifier: what it stands for, with its escapes resolved, or null if it is no
    /// identifier.
    /// </summary>
    internal static string? ReadIdentifier(string word)
    {
        if (!word.Contains('\\'))
            return CssMediaQueries.IsMediaIdent(word) ? word : null;

        // An escape counts as a letter, whatever it stands for: `\35 main` is an identifier, `5main` is not.
        var letters = new StringBuilder(word.Length);
        for (var i = 0; i < word.Length; i = SkipCharacter(word, i))
            letters.Append(CssSyntax.IsValidEscape(word, i) ? 'x' : word[i]);

        return CssMediaQueries.IsMediaIdent(letters.ToString()) ? RendererStyleQueries.UnescapeIdentifier(word) : null;
    }

    /// <summary>Returns the index just past the <c>)</c> closing the <c>(</c> at
    /// <paramref name="open"/>, or <c>-1</c> when the parentheses never balance. A parenthesis in a
    /// string does not count: a condition cut there would not fit the grammar.</summary>
    private static int MatchParen(string text, int open)
    {
        var close = CssSyntax.FindMatching(text, open, '(', ')');
        return close < 0 ? -1 : close + 1;
    }

    /// <summary>Reads the body of a <c>style(...)</c> query, or reports false when
    /// <paramref name="group"/> is not one.</summary>
    internal static bool TryReadStyleFeature(string group, out string feature)
    {
        feature = string.Empty;
        if (!TryReadFunction(group, out var name, out var arguments) ||
            !name.Equals("style", StringComparison.OrdinalIgnoreCase))
            return false;

        feature = arguments;
        return feature.Length > 0;
    }

    /// <summary>Collapses internal whitespace and lower-cases, so <c>rgb(255, 255, 255)</c> and
    /// <c>rgb(255 255 255)</c>-style spacing differences do not defeat the comparison.</summary>
    internal static string NormalizeStyleQueryValue(string value)
    {
        var sb = new StringBuilder(value.Length);
        var lastWasSpace = false;
        foreach (var ch in value.Trim())
        {
            if (char.IsWhiteSpace(ch))
            {
                lastWasSpace = true;
                continue;
            }

            if (lastWasSpace && sb.Length > 0 && ch != ',' && ch != ')')
                sb.Append(' ');
            lastWasSpace = false;
            sb.Append(char.ToLowerInvariant(ch));
        }

        return sb.ToString();
    }
}
