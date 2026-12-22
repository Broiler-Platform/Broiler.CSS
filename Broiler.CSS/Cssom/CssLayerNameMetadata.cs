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
    // The CSS-wide keywords. `default` is not one of them: only a <custom-ident> excludes it, and the name of
    // a layer is made of <ident>s.
    private static readonly HashSet<string> ReservedKeywords = new(StringComparer.OrdinalIgnoreCase)
    {
        "initial",
        "inherit",
        "unset",
        "revert",
        "revert-layer",
    };

    /// <summary>
    /// Checks whether <paramref name="name"/> represents an anonymous layer (null, empty, or whitespace-only).
    /// </summary>
    public static bool IsAnonymous(string? name) => string.IsNullOrWhiteSpace(name);

    /// <summary>
    /// Checks whether <paramref name="name"/> is a valid CSS Cascade 5 &lt;layer-name&gt;.
    /// A layer name consists of one or more CSS identifiers separated by dots ('.'),
    /// with no whitespace around the dots. None of the identifier segments may be a
    /// CSS-wide keyword.
    /// </summary>
    public static bool IsValidLayerName(string? name)
    {
        if (string.IsNullOrWhiteSpace(name))
            return false;

        var segments = GetSegments(name);
        return segments.Length > 0;
    }

    /// <summary>
    /// Checks whether <paramref name="ident"/> is a valid single layer-name identifier segment.
    /// It must be a valid CSS identifier and not a CSS-wide keyword.
    /// </summary>
    public static bool IsValidSegment(string? ident)
    {
        if (string.IsNullOrEmpty(ident))
            return false;

        var i = 0;
        if (!TryConsumeIdent(ident, ref i))
            return false;

        if (i != ident.Length)
            return false;

        var unescaped = RendererStyleQueries.UnescapeIdentifier(ident);
        return !ReservedKeywords.Contains(unescaped);
    }

    /// <summary>
    /// Splits a dotted layer name (e.g. "base.reset") into its individual identifier segments, each written
    /// with only the escapes it needs: <c>\62 ase</c> gives <c>base</c>, and <c>a\.b</c> is one segment and
    /// keeps its backslash. Two segments are the same name if these texts are equal, case included.
    /// Returns an empty array if <paramref name="name"/> is not a valid layer name.
    /// </summary>
    public static string[] GetSegments(string? name) =>
        TryReadSegments(name, out var segments) && !segments.Exists(ReservedKeywords.Contains) ? [.. segments] : [];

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
    /// One malformed name, or none between two commas, makes the whole statement invalid. A reserved one is
    /// only left out: Chromium 159 takes the CSS-wide keywords for names here, so the others in the statement
    /// have their place there.
    /// </remarks>
    public static string[] ParseStatementLayerNames(string? prelude)
    {
        if (string.IsNullOrWhiteSpace(prelude))
            return [];

        var cleaned = CssSyntax.RemoveComments(prelude.Trim().TrimEnd(';'));
        var result = new List<string>();

        foreach (var part in CssSyntax.SplitTopLevel(cleaned, ','))
        {
            if (!TryReadSegments(part, out var segments))
                return [];

            if (!segments.Exists(ReservedKeywords.Contains))
                result.Add(CssSyntax.TrimPreservingEscapes(part));
        }

        return result.ToArray();
    }

    // Reads identifiers joined by dots, which is the form of a layer name, whether or not one is reserved.
    private static bool TryReadSegments(string? name, out List<string> segments)
    {
        segments = [];
        var text = CssSyntax.TrimPreservingEscapes(name ?? string.Empty);
        var i = 0;
        while (true)
        {
            var start = i;
            if (!TryConsumeIdent(text, ref i))
                return false;

            segments.Add(SerializeIdentifier(RendererStyleQueries.UnescapeIdentifier(text[start..i])));
            if (i == text.Length)
                return true;

            if (text[i++] != '.')
                return false;
        }
    }

    private static bool TryConsumeIdent(string text, ref int i)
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

    private static void ConsumeEscape(string text, ref int i)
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

    private static bool StartsName(string text, int i) =>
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
