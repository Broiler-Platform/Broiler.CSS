using System;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;

namespace Broiler.CSS.Dom;

/// <summary>Resolves <c>light-dark()</c> and the colors that a dark color scheme changes.</summary>
internal static partial class CssLightDark
{
    /// <summary>
    /// Whether <paramref name="colorScheme"/>, the value of that property, comes to a dark one. If it has both, the
    /// user decides, who prefers a light one, as the media feature <c>prefers-color-scheme</c> says. Null if there is
    /// no value, and for a keyword that stands for the inherited one.
    /// </summary>
    internal static bool? IsDark(string? colorScheme)
    {
        if (colorScheme is null || (CssKeywords.IsCssWideKeyword(colorScheme) && !CssKeywords.IsKeyword(colorScheme, "initial")))
            return null;

        var schemes = CssShorthands.SplitCssValues(colorScheme);
        return Has("dark") && !Has("light");

        bool Has(string scheme) => Array.Exists(schemes, name => CssKeywords.IsKeyword(name, scheme));
    }

    // ---- System colors -----------------------------------------------------

    /// <summary>The system color called <paramref name="name"/> in a dark scheme, or null if there is none.</summary>
    internal static string? DarkColor(string name) =>
        CssSystemColors.TryResolve(name, CssColorScheme.Dark, out var color) ? color.ToCssString() : null;

    /// <summary>
    /// Whether a name in the value of <paramref name="property"/> can be that of a system color. Elsewhere it is one that
    /// the page has chosen, as in <c>grid-area: menu</c>, or that of a property, as in <c>transition: background 1s</c>.
    /// </summary>
    internal static bool TakesColors(string property)
    {
        property = CssPropertyNames.StripVendorPrefix(property);
        return property.EndsWith("color", StringComparison.OrdinalIgnoreCase) || PropertiesWithColors.Contains(property);
    }

    /// <summary>Those whose names do not say it.</summary>
    private static readonly HashSet<string> PropertiesWithColors = new(StringComparer.OrdinalIgnoreCase)
    {
        "backdrop-filter", "background", "background-image", "border", "border-block", "border-block-end",
        "border-block-start", "border-bottom", "border-image", "border-image-source", "border-inline",
        "border-inline-end", "border-inline-start", "border-left", "border-right", "border-top", "box-shadow",
        "column-rule", "fill", "filter", "list-style-image", "mask", "mask-image", "outline", "stroke",
        "text-decoration", "text-emphasis", "text-shadow", "text-stroke",
    };

    // A word by itself, which can be the name of a color. A string and the address of a url come first, so that no word
    // is found in them.
    [GeneratedRegex(@"""(?:[^""\\]|\\.)*""|'(?:[^'\\]|\\.)*'|url\((?!\s*[""'])[^)]*\)|(?<![\w\\#-])[a-z]+(?![\w\\(-])",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Singleline)]
    internal static partial Regex ColorNames();

    // ---- light-dark() ------------------------------------------------------

    /// <summary>
    /// <paramref name="value"/>, which is valid, with one of the two arguments in the place of each <c>light-dark()</c>.
    /// </summary>
    internal static string ResolveLightDark(string value, bool isDark)
    {
        var resolved = new StringBuilder(value.Length);
        Resolve(value);
        return resolved.ToString();

        void Resolve(string text)
        {
            var position = 0;
            while (FindLightDark(text, position) is { } function &&
                   ArgumentsOf(function, text, out var end) is var (light, dark))
            {
                CssSubstitution.AppendTokens(resolved, text.AsSpan(position, function.Start - position));
                Resolve(isDark ? dark : light);
                position = end;
            }

            CssSubstitution.AppendTokens(resolved, text.AsSpan(position));
        }
    }

    internal static SubstitutionSyntax.Function? FindLightDark(string value, int start) =>
        SubstitutionSyntax.Find("light-dark", value, start);

    /// <summary>
    /// The arguments of <paramref name="function"/>, which ends before <paramref name="end"/>, if there are two and
    /// each is one part, a word or a function.
    /// </summary>
    private static (string First, string Second)? ArgumentsOf(
        SubstitutionSyntax.Function function, string value, out int end)
    {
        var close = CssSubstitution.EndOf(function, value);
        end = Math.Min(close + 1, value.Length);

        var position = function.Open;
        var first = NextPart();
        if (position == close || value[position] != ',')
            return null;

        var second = NextPart();
        return position == close && first.Length > 0 && second.Length > 0 ? (first, second) : null;

        // It is behind the parenthesis or the comma at the position, with white space around it.
        string NextPart()
        {
            do
                position++;
            while (position < close && CssSyntax.IsWhitespace(value[position]));

            var start = position;
            while (position < close && !CssSyntax.IsWhitespace(value[position]) && value[position] is not (',' or '('))
                position++;

            if (position < close && value[position] == '(')
            {
                var last = CssSyntax.FindMatching(value, position, '(', ')');
                position = last < 0 ? close : last + 1;
            }

            var part = value[start..position];
            while (position < close && CssSyntax.IsWhitespace(value[position]))
                position++;
            return part;
        }
    }
}
