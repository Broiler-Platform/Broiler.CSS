using System;
using System.Collections.Generic;
using System.Text;
using Broiler.Dom;

namespace Broiler.CSS.Dom;

// The color scheme of an element (CSS Color Adjust 1 §2), and light-dark(), which has a color for a light one and one
// for a dark one (CSS Color 5). The two can be images as well. Who reads a color does not know which element it is
// for, so a style has only the one that counts there.
public sealed partial class CssStyleEngine
{
    /// <summary>
    /// Puts what counts in the color scheme of the element in the place of each <c>light-dark()</c> in
    /// <paramref name="style"/>, which has what the element, or its pseudo-element, declares. Its custom properties are
    /// not in there, and keep the function: one of them goes by the scheme of the element that uses it.
    /// </summary>
    private void ResolveLightDark(Dictionary<string, string> style, DomElement element, string? pseudoElement)
    {
        bool? isDark = null;
        foreach (var (property, value) in SnapshotWhere(style, static (_, value) => FindLightDark(value, 0) is not null))
        {
            isDark ??= IsDark(style.GetValueOrDefault("color-scheme") ?? style.GetValueOrDefault(All)) ??
                IsDark(InheritanceParent(element, pseudoElement));
            style[property] = ResolveLightDark(value, isDark.Value);
        }
    }

    /// <summary>
    /// Whether <paramref name="element"/> has a dark color scheme, declared or inherited. The initial one is light.
    /// </summary>
    /// <remarks>
    /// It is found in the cascades of the element and its ancestors, up to the nearest one that declares a scheme or is
    /// known, and not in their styles, which may not be needed for anything else.
    /// </remarks>
    private bool IsDark(DomElement? element)
    {
        var mode = RenderMode.Current;
        var generation = CaptureCacheGeneration();
        var isDark = false;
        List<DomElement>? asked = null;
        for (;
             element is not null && !_darkSchemeCache.TryGetValue((element, mode), out isDark);
             element = ParentOf(element))
        {
            (asked ??= []).Add(element);
            var cascade = GetCascadedDeclarationMap(element, null, includeInlineStyle: true);
            if (IsDark(SubstitutedValueOf(element, cascade, "color-scheme")) is { } declared)
            {
                isDark = declared;
                break;
            }
        }

        foreach (var known in asked ?? [])
            StoreIfCurrent(_darkSchemeCache, (known, mode), isDark, generation);

        return isDark;
    }

    /// <summary>
    /// Whether <paramref name="colorScheme"/>, the value of that property, comes to a dark one. If it has both, the
    /// user decides, who prefers a light one, as the media feature <c>prefers-color-scheme</c> says. Null if there is
    /// no value, and for a keyword that stands for the inherited one.
    /// </summary>
    private static bool? IsDark(string? colorScheme)
    {
        if (colorScheme is null || (IsCssWideKeyword(colorScheme) && !IsKeyword(colorScheme, "initial")))
            return null;

        var schemes = SplitCssValues(colorScheme);
        return Has("dark") && !Has("light");

        bool Has(string scheme) => Array.Exists(schemes, name => IsKeyword(name, scheme));
    }

    // normal | [ light | dark | <custom-ident> ]+ && only?
    private static bool IsColorSchemeValue(string value)
    {
        var words = SplitCssValues(value);
        if (words is ["normal"])
            return true;

        var schemes = words is ["only", .. var behind] ? behind : words is [.. var before, "only"] ? before : words;
        return schemes.Length > 0 && Array.TrueForAll(schemes, static name =>
            name == "none" || (IsCustomIdentifier(name) && name is not ("normal" or "only")));
    }

    // ---- light-dark() ------------------------------------------------------

    /// <summary>
    /// Whether every <c>light-dark()</c> in <paramref name="value"/> has two arguments, of which each is a color, or
    /// each is an image or <c>none</c>. The value is invalid otherwise.
    /// </summary>
    private static bool IsLightDarkValid(string value, int depth = 0)
    {
        for (var position = 0; FindLightDark(value, position) is { } function;)
        {
            if (depth == MaxFallbackNesting || ArgumentsOf(function, value, out position) is not var (light, dark) ||
                !IsLightDarkValid(light, depth + 1) || !IsLightDarkValid(dark, depth + 1) ||
                !((IsColorPart(light) && IsColorPart(dark)) || (IsImage(light) && IsImage(dark))))
            {
                return false;
            }
        }

        return true;

        static bool IsImage(string part) => part == "none" || IsImagePart(part);
    }

    /// <summary>
    /// <paramref name="value"/>, which is valid, with one of the two arguments in the place of each <c>light-dark()</c>.
    /// </summary>
    private static string ResolveLightDark(string value, bool isDark)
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
                AppendTokens(resolved, text.AsSpan(position, function.Start - position));
                Resolve(isDark ? dark : light);
                position = end;
            }

            AppendTokens(resolved, text.AsSpan(position));
        }
    }

    private static SubstitutionSyntax.Function? FindLightDark(string value, int start) =>
        SubstitutionSyntax.Find("light-dark", value, start);

    /// <summary>
    /// The arguments of <paramref name="function"/>, which ends before <paramref name="end"/>, if there are two and
    /// each is one part, a word or a function.
    /// </summary>
    private static (string First, string Second)? ArgumentsOf(
        SubstitutionSyntax.Function function, string value, out int end)
    {
        var close = EndOf(function, value);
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
