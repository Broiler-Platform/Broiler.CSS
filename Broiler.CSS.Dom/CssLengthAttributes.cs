using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using Broiler.Dom;

namespace Broiler.CSS.Dom;

/// <summary>Replaces an <c>attr()</c> with a length by the value of the attribute.</summary>
internal static partial class CssLengthAttributes
{
    private static readonly Regex LengthAttrFunctionPattern = LengthAttrRegex();

    internal static void ResolveLengthAttrFunctions(IDictionary<string, string> computed, DomElement element,
        ConcurrentDictionary<string, bool>? read)
    {
        foreach (var (key, value) in CssPropertyMaps.SnapshotWhere(computed, static (_, value) =>
            UsesLengthAttr(value)))
        {
            computed[key] = ResolveLengthAttrFunctions(value, element, read);
        }
    }

    internal static bool UsesLengthAttr(string value) =>
        value is not null && value.Contains("attr(", StringComparison.OrdinalIgnoreCase);

    internal static string ResolveLengthAttrFunctions(string value, DomElement element, ConcurrentDictionary<string, bool>? read) =>
        LengthAttrFunctionPattern.Replace(
            value,
            match =>
            {
                var attrName = match.Groups["name"].Value;
                var fallback = match.Groups["fallback"].Success
                    ? match.Groups["fallback"].Value.Trim()
                    : string.Empty;
                read?.TryAdd(attrName, true); // Before the value is read, so that a write after that finds it.
                var attributeValue = CssMarkup.Attr(element, attrName)?.Trim() ?? string.Empty;

                if (!string.IsNullOrEmpty(attributeValue) && IsRecognizedLengthValue(attributeValue))
                    return attributeValue;

                if (!string.IsNullOrEmpty(fallback) && IsRecognizedLengthValue(fallback))
                    return fallback;

                return string.Empty;
            });

    private static bool IsRecognizedLengthValue(string value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return false;

        var trimmed = value.Trim();
        return trimmed == "0" || !double.IsNaN(CssLengthParser.ParseToPixels(trimmed));
    }

    [GeneratedRegex(@"attr\(\s*(?<name>[A-Za-z_][A-Za-z0-9_-]*)\s+type\(\s*<length>\s*\)\s*(?:,\s*(?<fallback>[^)]+?))?\s*\)", RegexOptions.IgnoreCase | RegexOptions.Compiled)]
    private static partial Regex LengthAttrRegex();
}
