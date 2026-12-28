using System;

namespace Broiler.CSS.Dom;

/// <summary>What a value or the name of a property is, as far as one word tells.</summary>
internal static class CssKeywords
{
    internal static bool IsCustomProperty(string name) => name.StartsWith("--", StringComparison.Ordinal);

    internal static bool IsCssWideKeyword(string? value) =>
        IsKeyword(value, "initial") || IsKeyword(value, "inherit") || IsKeyword(value, "unset") ||
        IsKeyword(value, "revert") || IsKeyword(value, "revert-layer");

    internal static bool IsKeyword(string? value, string keyword) =>
        value.AsSpan().Trim().Equals(keyword, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Whether an identifier, with its escapes resolved, is a CSS-wide keyword, so that it can be no name. White space
    /// is part of it: <c>\ initial</c> is none, where <see cref="IsCssWideKeyword"/> would trim. And
    /// <c>revert-rule</c> is one, which the engine does not support as a value.
    /// </summary>
    internal static bool IsReservedKeyword(string identifier) =>
        identifier.ToLowerInvariant() is "initial" or "inherit" or "unset" or "revert" or "revert-layer" or "revert-rule";
}
