using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace Broiler.CSS.Cssom;

/// <summary>
/// Helpers for validating, parsing, and normalizing CSS Cascade 5 &lt;layer-name&gt; syntax.
/// </summary>
public static class CssLayerNameMetadata
{
    /// <summary>
    /// Checks whether <paramref name="name"/> represents an anonymous layer (null, empty, or whitespace-only).
    /// </summary>
    public static bool IsAnonymous(string? name) => string.IsNullOrWhiteSpace(name);

    /// <summary>
    /// Checks whether <paramref name="name"/> is a valid CSS Cascade 5 &lt;layer-name&gt;.
    /// A layer name consists of one or more CSS identifiers separated by dots ('.'),
    /// with no whitespace around the dots. Any identifier will do, <c>default</c> and the
    /// CSS-wide keywords included.
    /// </summary>
    /// <remarks>
    /// CSS Cascade 5 reserves the CSS-wide keywords, and says that a rule with one for a name is
    /// invalid. Chromium 159 takes them for names like any other. So does this, or a page with such
    /// a layer would lose the styles in it.
    /// </remarks>
    public static bool IsValidLayerName(string? name)
    {
        if (string.IsNullOrWhiteSpace(name))
            return false;

        var segments = GetSegments(name);
        return segments.Length > 0;
    }

    /// <summary>
    /// Checks whether <paramref name="ident"/> is a valid single layer-name identifier segment,
    /// which any CSS identifier is.
    /// </summary>
    public static bool IsValidSegment(string? ident)
    {
        if (string.IsNullOrEmpty(ident))
            return false;

        var i = 0;
        return TryConsumeIdent(ident, ref i) && i == ident.Length;
    }

    /// <summary>
    /// Splits a dotted layer name (e.g. "base.reset") into its individual identifier segments, each written
    /// with only the escapes it needs: <c>\62 ase</c> gives <c>base</c>, and <c>a\.b</c> is one segment and
    /// keeps its backslash. Two segments are the same name if these texts are equal, case included.
    /// Returns an empty array if <paramref name="name"/> is not a valid layer name.
    /// </summary>
    public static string[] GetSegments(string? name)
    {
        var segments = new List<string>();
        var text = CssSyntax.TrimPreservingEscapes(name ?? string.Empty);
        var i = 0;
        while (true)
        {
            var start = i;
            if (!TryConsumeIdent(text, ref i))
                return [];

            segments.Add(SerializeIdentifier(RendererStyleQueries.UnescapeIdentifier(text[start..i])));
            if (i == text.Length)
                return [.. segments];

            if (text[i++] != '.')
                return [];
        }
    }

    /// <summary>
    /// Normalizes a layer name by joining its segments, as <see cref="GetSegments"/> writes them, with dots.
    /// Every spelling of a name gives the same text, and different names give different ones: <c>a\.b</c>
    /// is not <c>a.b</c>.
    /// Returns an empty string if the name is anonymous or invalid.
    /// </summary>
    public static string NormalizeLayerName(string? name) => string.Join('.', GetSegments(name));

    /// <summary>
    /// Parses an @layer statement prelude (e.g. "reset, base, framework.grid;") into individual layer names.
    /// Returns them in declaration order, or an empty array if the statement is invalid.
    /// </summary>
    /// <remarks>
    /// One invalid name, or none between two commas, makes the whole statement invalid.
    /// </remarks>
    public static string[] ParseStatementLayerNames(string? prelude)
    {
        if (string.IsNullOrWhiteSpace(prelude))
            return [];

        var cleaned = CssSyntax.RemoveCommentsBetweenTokens(prelude.Trim().TrimEnd(';'));
        var result = new List<string>();

        foreach (var part in CssSyntax.SplitTopLevel(cleaned, ','))
        {
            if (!IsValidLayerName(part))
                return [];

            result.Add(CssSyntax.TrimPreservingEscapes(part));
        }

        return result.ToArray();
    }

    internal static bool TryConsumeIdent(ReadOnlySpan<char> text, ref int i)
    {
        if (i >= text.Length)
            return false;

        var j = i;
        if (text[j] == '-')
        {
            j++;
            if (j < text.Length && text[j] == '-')
                j++;
            else if (!StartsName(text, j))
                return false;
        }
        else if (!StartsName(text, j))
        {
            return false;
        }

        while (j < text.Length)
        {
            if (CssSyntax.IsValidEscape(text, j))
            {
                ConsumeEscape(text, ref j);
            }
            else if (CssSyntax.IsNameCharacter(text[j]))
            {
                j++;
            }
            else
            {
                break;
            }
        }

        if (j == i)
            return false;

        i = j;
        return true;
    }

    private static void ConsumeEscape(ReadOnlySpan<char> text, ref int i)
    {
        i++; // skip '\'
        if (i >= text.Length)
            return;

        if (char.IsAsciiHexDigit(text[i]))
        {
            var end = Math.Min(text.Length, i + 6);
            while (i < end && char.IsAsciiHexDigit(text[i]))
                i++;

            if (i < text.Length && CssSyntax.IsWhitespace(text[i]))
                i += text[i] == '\r' && i + 1 < text.Length && text[i + 1] == '\n' ? 2 : 1;
        }
        else if (text[i] is '\r' or '\n' or '\f')
        {
            i += text[i] == '\r' && i + 1 < text.Length && text[i + 1] == '\n' ? 2 : 1;
        }
        else
        {
            i++;
        }
    }

    private static bool StartsName(ReadOnlySpan<char> text, int i) =>
        i < text.Length && (CssSyntax.IsNameStart(text[i]) || CssSyntax.IsValidEscape(text, i));

    /// <summary>
    /// CSSOM §2.1 "serialize an identifier": writes <paramref name="identifier"/>, which has no escapes, as CSS
    /// text, with an escape for each character that would not be read as part of the identifier without one.
    /// </summary>
    private static string SerializeIdentifier(string identifier)
    {
        var builder = new StringBuilder(identifier.Length);
        for (var i = 0; i < identifier.Length; i++)
        {
            var c = identifier[i];
            var isLeadingDigit = char.IsAsciiDigit(c) && (i == 0 || (i == 1 && identifier[0] == '-'));
            if (c == '\0')
                builder.Append('\uFFFD');
            else if (isLeadingDigit || c is <= '\u001F' or '\u007F')
                builder.Append(CultureInfo.InvariantCulture, $@"\{(int)c:x} ");
            else if (CssSyntax.IsNameCharacter(c) && identifier != "-")
                builder.Append(c);
            else
                builder.Append('\\').Append(c);
        }

        return builder.ToString();
    }
}
