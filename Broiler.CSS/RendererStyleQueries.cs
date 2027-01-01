using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text;

namespace Broiler.CSS;

public static class RendererStyleQueries
{
    public sealed record FontFace(string Family, string Source, string FeatureSettings);

    private sealed record Metadata(
        IReadOnlyList<FontFace> FontFaces,
        IReadOnlyDictionary<string, IReadOnlyDictionary<string, IReadOnlyDictionary<string, int[]>>> FontFeatureValues,
        bool HasBeforeRules,
        bool HasAfterRules);

    private static readonly ConditionalWeakTable<CssStyleSheet, Metadata> Cache = [];

    public static IReadOnlyList<FontFace> GetFontFaces(CssStyleSheet styleSheet) =>
        Cache.GetValue(styleSheet, ParseMetadata).FontFaces;

    /// <summary>
    /// The <c>@font-feature-values</c> blocks in this stylesheet: family → feature type → value
    /// name → the numbers that name stands for. Read-only at every level.
    /// </summary>
    /// <remarks>
    /// The outer map was already an interface, but its values were <see cref="Dictionary{TKey,
    /// TValue}"/> two levels down, so a caller could edit a parsed block. That was worse than an
    /// ordinary mutable-collection leak because <b>this result is cached per stylesheet</b>: the
    /// map handed to one caller is the same instance handed to every later one, so a single edit
    /// would have silently changed what every subsequent query returned.
    /// </remarks>
    public static IReadOnlyDictionary<string, IReadOnlyDictionary<string, IReadOnlyDictionary<string, int[]>>> GetFontFeatureValues(
        CssStyleSheet styleSheet) =>
        Cache.GetValue(styleSheet, ParseMetadata).FontFeatureValues;

    public static bool HasGeneratedPseudoElementRules(CssStyleSheet styleSheet, bool before)
    {
        var metadata = Cache.GetValue(styleSheet, ParseMetadata);
        return before ? metadata.HasBeforeRules : metadata.HasAfterRules;
    }

    public static string UnescapeIdentifier(string value)
    {
        if (string.IsNullOrEmpty(value) || value.IndexOf('\\') < 0)
            return value ?? string.Empty;

        var builder = new StringBuilder(value.Length);
        for (var index = 0; index < value.Length;)
        {
            if (value[index] != '\\')
            {
                builder.Append(value[index++]);
                continue;
            }

            index++;
            if (index >= value.Length)
                break;

            var start = index;
            var count = 0;
            while (index < value.Length && count < 6 && Uri.IsHexDigit(value[index]))
            {
                index++;
                count++;
            }

            if (count == 0)
            {
                builder.Append(value[index++]);
                continue;
            }

            // CSS Syntax 3 §4.3.7: an escape for zero, a surrogate, or a value above U+10FFFF
            // decodes to U+FFFD. ConvertFromUtf32 throws for a surrogate, so none may reach it.
            var codePoint = Convert.ToInt32(value.Substring(start, count), 16);
            if (codePoint == 0 || codePoint is >= 0xD800 and <= 0xDFFF || codePoint > 0x10FFFF)
                builder.Append('�');
            else
                builder.Append(char.ConvertFromUtf32(codePoint));

            // One white space character ends the digits, and CRLF is one. A no-break space is none in CSS: it
            // is the next character of the name.
            if (index < value.Length && CssSyntax.IsWhitespace(value[index]))
                index += value[index] == '\r' && index + 1 < value.Length && value[index + 1] == '\n' ? 2 : 1;
        }

        return builder.ToString();
    }

    private static Metadata ParseMetadata(CssStyleSheet styleSheet)
    {
        var faces = new List<FontFace>();
        var featureValues = new Dictionary<string, Dictionary<string, Dictionary<string, int[]>>>(
            StringComparer.OrdinalIgnoreCase);

        var allRules = EnumerateRules(styleSheet.Rules).ToArray();
        var hasBeforeRules = allRules.OfType<CssStyleRule>().Any(static rule =>
            rule.Selectors.Selectors.Any(static selector =>
                selector.Text.Contains(":before", StringComparison.OrdinalIgnoreCase)));
        var hasAfterRules = allRules.OfType<CssStyleRule>().Any(static rule =>
            rule.Selectors.Selectors.Any(static selector =>
                selector.Text.Contains(":after", StringComparison.OrdinalIgnoreCase)));

        foreach (var atRule in allRules.OfType<CssAtRule>())
        {
            if (atRule.Name == "font-face" && atRule.Declarations is not null)
            {
                var family = Unquote(atRule.Declarations.GetPropertyValue("font-family"));
                var source = ExtractFirstUrl(atRule.Declarations.GetPropertyValue("src"));
                var features = atRule.Declarations.GetPropertyValue("font-feature-settings") ?? string.Empty;
                if (!string.IsNullOrWhiteSpace(family) && !string.IsNullOrWhiteSpace(source))
                    faces.Add(new FontFace(UnescapeIdentifier(family), source, features));
            }
            else if (atRule.Name == "font-feature-values" && !string.IsNullOrWhiteSpace(atRule.BlockText))
            {
                ParseFontFeatureValues(atRule, featureValues);
            }
        }

        return new Metadata(faces, PublishFeatureValues(featureValues), hasBeforeRules, hasAfterRules);
    }

    /// <summary>
    /// Re-declares the parsed nesting through <see cref="IReadOnlyDictionary{TKey, TValue}"/> at
    /// every level, so nothing handed to a caller is typed as editable.
    /// </summary>
    /// <remarks>
    /// The two outer levels are rebuilt because their VALUE type has to change, and each keeps the
    /// comparer it was parsed with: family and feature type are matched case-insensitively, and
    /// only the innermost value-name map is ordinal — a distinction the renderer relies on, and
    /// the one thing a careless rebuild would quietly lose. The innermost map is passed through as
    /// the same object, since a <c>Dictionary</c> already implements the read-only interface and
    /// copying it would cost an allocation to buy nothing. Called once per stylesheet, on the miss
    /// that populates the cache — not once per query.
    /// </remarks>
    private static IReadOnlyDictionary<string, IReadOnlyDictionary<string, IReadOnlyDictionary<string, int[]>>> PublishFeatureValues(
        Dictionary<string, Dictionary<string, Dictionary<string, int[]>>> parsed)
    {
        var families = new Dictionary<string, IReadOnlyDictionary<string, IReadOnlyDictionary<string, int[]>>>(
            StringComparer.OrdinalIgnoreCase);

        foreach (var family in parsed)
        {
            var types = new Dictionary<string, IReadOnlyDictionary<string, int[]>>(
                StringComparer.OrdinalIgnoreCase);
            foreach (var type in family.Value)
                types[type.Key] = type.Value;
            families[family.Key] = types;
        }

        return families;
    }

    private static IEnumerable<CssRule> EnumerateRules(IEnumerable<CssRule> rules)
    {
        foreach (var rule in rules)
        {
            yield return rule;
            if (rule is CssAtRule atRule)
            {
                foreach (var nested in EnumerateRules(atRule.Rules))
                    yield return nested;
            }
        }
    }

    private static void ParseFontFeatureValues(
        CssAtRule atRule,
        Dictionary<string, Dictionary<string, Dictionary<string, int[]>>> destination)
    {
        foreach (var rawFamily in atRule.Prelude.Split(','))
        {
            var family = UnescapeIdentifier(Unquote(rawFamily.Trim()));
            if (family.Length == 0)
                continue;

            if (!destination.TryGetValue(family, out var typeMap))
            {
                typeMap = new Dictionary<string, Dictionary<string, int[]>>(StringComparer.OrdinalIgnoreCase);
                destination[family] = typeMap;
            }

            // An `@` in a comment starts no block, and a comment behind the name of one is no part of it.
            var body = CssSyntax.RemoveCommentsBetweenTokens(atRule.BlockText!);
            for (var index = 0; index < body.Length;)
            {
                var at = body.IndexOf('@', index);
                if (at < 0)
                    break;
                var open = body.IndexOf('{', at);
                if (open < 0)
                    break;
                // The end of the sheet closes a block that is still open.
                var close = CssSyntax.FindMatching(body, open, '{', '}');
                if (close < 0)
                    close = body.Length;

                var type = body.Substring(at + 1, open - at - 1).Trim().ToLowerInvariant();
                if (!typeMap.TryGetValue(type, out var nameMap))
                {
                    nameMap = new Dictionary<string, int[]>(StringComparer.Ordinal);
                    typeMap[type] = nameMap;
                }

                var declarations = new CssParser().ParseDeclarations(body.Substring(open + 1, close - open - 1));
                foreach (var declaration in declarations.Declarations)
                {
                    var values = declaration.Value.Text
                        .Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)
                        .Select(static part => int.TryParse(part, NumberStyles.Integer, CultureInfo.InvariantCulture, out var value) ? (int?)value : null)
                        .Where(static value => value.HasValue)
                        .Select(static value => value!.Value)
                        .ToArray();
                    if (values.Length > 0)
                        nameMap[UnescapeIdentifier(declaration.Name)] = values;
                }

                index = close + 1;
            }
        }
    }

    /// <summary>
    /// The address of the first <c>url(…)</c> in a value, as it is written: without its quotes, and with its
    /// escapes. A quoted one ends at its quote and any other at the <c>)</c>, neither of them escaped.
    /// </summary>
    /// <remarks>
    /// A quoted address may have a <c>)</c> in it, as a font in a percent-encoded <c>data:</c> URL has where
    /// <c>encodeURIComponent</c> wrote it. It was cut off there.
    /// </remarks>
    private static string ExtractFirstUrl(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return string.Empty;
        var start = value.IndexOf("url(", StringComparison.OrdinalIgnoreCase);
        if (start < 0)
            return Unquote(value.Trim());
        start += 4;
        while (start < value.Length && CssSyntax.IsWhitespace(value[start]))
            start++;
        if (start == value.Length)
            return string.Empty;

        var quoted = value[start] is '"' or '\'';
        var closer = quoted ? value[start++] : ')';
        for (var end = start; end < value.Length; end++)
        {
            if (value[end] == '\\')
                end++;
            else if (value[end] == closer)
                return quoted ? value[start..end].Trim() : CssSyntax.TrimPreservingEscapes(value[start..end]);
        }

        return string.Empty;
    }

    private static string Unquote(string? value)
    {
        value = value?.Trim() ?? string.Empty;
        return value.Length >= 2 && ((value[0] == '"' && value[^1] == '"') || (value[0] == '\'' && value[^1] == '\''))
            ? value[1..^1]
            : value;
    }
}
