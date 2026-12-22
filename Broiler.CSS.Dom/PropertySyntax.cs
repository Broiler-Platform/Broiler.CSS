using System;
using System.Collections.Generic;

namespace Broiler.CSS.Dom;

/// <summary>
/// Reads the syntax of a custom property, which an <c>@property</c> gives as a string (CSS Properties and Values
/// API 1).
/// </summary>
/// <remarks>
/// <para>
/// It is <c>*</c> for anything, or one or more components:
/// <code>
/// &lt;component&gt; [ '|' &lt;component&gt; ]*
/// &lt;component&gt; = [ '&lt;' &lt;type-name&gt; '&gt;' | &lt;ident&gt; ] [ '+' | '#' ]? | '&lt;' transform-list '&gt;'
/// </code>
/// </para>
/// <para>
/// There may be white space around a component, and nowhere else. An identifier starts with no hyphen here, and is
/// neither <c>default</c> nor a CSS-wide keyword.
/// </para>
/// </remarks>
internal static class PropertySyntax
{
    /// <summary>The syntax that allows anything.</summary>
    public const string Universal = "*";

    // This is a list already, and cannot be made one.
    private const string TransformList = "transform-list";

    // Chromium 159 knows no others. Of 900,000 names, among them every word in its binary, it takes these.
    private static readonly HashSet<string> TypeNames = new(StringComparer.Ordinal)
    {
        "angle", "color", "custom-ident", "image", "integer", "length", "length-percentage", "number", "percentage",
        "resolution", "string", "time", "transform-function", TransformList, "url",
    };

    /// <summary>
    /// The syntax that a <c>syntax</c> descriptor with this <paramref name="value"/> gives, without white space around
    /// it, or null if the value is no string or has no valid syntax in it.
    /// </summary>
    public static string? Read(string value)
    {
        if (value is not ['"' or '\'', _, ..] ||
            SubstitutionSyntax.ConsumeString(value, 0, out var isBroken) < value.Length || isBroken)
        {
            return null;
        }

        // An escaped newline stands for nothing (CSS Syntax 3 §4.3.5), and a string that is not broken has no other.
        var text = value[1..^1].Replace("\\\r\n", "").Replace("\\\n", "").Replace("\\\r", "").Replace("\\\f", "");
        var syntax = RendererStyleQueries.UnescapeIdentifier(text).Trim(' ', '\t', '\n', '\r', '\f');
        return IsValid(syntax) ? syntax : null;
    }

    /// <summary>Whether <paramref name="syntax"/>, which is not in quotes, is one.</summary>
    public static bool IsValid(string syntax)
    {
        var index = SubstitutionSyntax.SkipWhitespace(syntax, 0);
        if (syntax.AsSpan(index).TrimEnd(" \t\n\r\f") is Universal)
            return true;

        while (TryReadComponent(syntax, ref index))
        {
            index = SubstitutionSyntax.SkipWhitespace(syntax, index);
            if (index == syntax.Length)
                return true;
            if (syntax[index] != '|')
                return false;

            index = SubstitutionSyntax.SkipWhitespace(syntax, index + 1);
        }

        return false;
    }

    private static bool TryReadComponent(string syntax, ref int index)
    {
        var start = index;
        if (index < syntax.Length && syntax[index] == '<')
        {
            var end = syntax.IndexOf('>', index);
            var name = end < 0 ? string.Empty : syntax[(start + 1)..end];
            if (!TypeNames.Contains(name))
                return false;

            index = end + 1;
            if (name == TransformList)
                return true;
        }
        else
        {
            index = SubstitutionSyntax.ConsumeName(syntax, index);
            if (index == start || !(CssSyntax.IsNameStart(syntax[start]) || syntax[start] == '\\'))
                return false;

            var name = RendererStyleQueries.UnescapeIdentifier(syntax[start..index]);
            if (CssStyleEngine.IsReservedKeyword(name) || name.Equals("default", StringComparison.OrdinalIgnoreCase))
                return false;
        }

        if (index < syntax.Length && syntax[index] is '+' or '#')
            index++;
        return true;
    }
}
