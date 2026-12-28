using Broiler.Dom;

namespace Broiler.CSS.Dom;

/// <summary>What a style reads from the markup of an element.</summary>
internal static class CssMarkup
{
    /// <summary>The direction that the <c>dir</c> attribute of <paramref name="element"/> gives it, or null.</summary>
    internal static string? DirectionAttributeOf(DomElement element) =>
        Attr(element, "dir")?.ToLowerInvariant() is ("ltr" or "rtl") and var direction ? direction : null;

    // ---- Element access over the canonical DOM ----------------------------

    internal static string? Attr(DomElement element, string name) =>
        element.GetAttribute(name);

    internal static string TagLower(DomElement element) =>
        element.LocalName.ToLowerInvariant();
}
