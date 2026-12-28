using System.Text.RegularExpressions;

namespace Broiler.CSS;

/// <summary>Finds a length in a longer text, for Broiler.Layout, which reads a font size that way.</summary>
public static partial class RegexParserUtils
{
    [GeneratedRegex(@"([0-9]+|[0-9]*\.[0-9]+)(em|ex|ch|ic|px|in|cm|mm|pt|pc)", RegexOptions.IgnoreCase | RegexOptions.Singleline)]
    public static partial Regex CssLengthRegex();

    /// <summary>The first match of <paramref name="regex"/> in <paramref name="source"/>, or null if there is none.</summary>
    public static string? Search(Regex regex, string source) =>
        regex.Match(source) is { Success: true } match ? match.Value : null;
}
