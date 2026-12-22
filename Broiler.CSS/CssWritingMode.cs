namespace Broiler.CSS;

/// <summary>
/// Classification helpers for the CSS <c>writing-mode</c> property.
/// </summary>
/// <remarks>
/// Promoted from the HtmlBridge glue layer, where the vertical-mode predicate was
/// duplicated across the anchor resolver, hit testing, scrolling metrics, and
/// serialization. Pure CSS keyword classification with no DOM/JS coupling.
/// </remarks>
public static class CssWritingMode
{
    /// <summary>
    /// The keyword that <paramref name="writingMode"/> computes to, or <see langword="null"/>
    /// if it is not one of the property's own keywords; <c>inherit</c> and the other CSS-wide
    /// ones are not. The legacy keywords of SVG 1.1 compute to current ones: <c>lr</c>,
    /// <c>lr-tb</c>, <c>rl</c> and <c>rl-tb</c> to <c>horizontal-tb</c>, <c>tb</c> and
    /// <c>tb-rl</c> to <c>vertical-rl</c> (CSS Writing Modes 4). Whitespace and case are ignored.
    /// </summary>
    public static string? Normalize(string? writingMode) => writingMode?.Trim().ToLowerInvariant() switch
    {
        "horizontal-tb" or "lr" or "lr-tb" or "rl" or "rl-tb" => "horizontal-tb",
        "vertical-rl" or "tb" or "tb-rl" => "vertical-rl",
        "vertical-lr" => "vertical-lr",
        "sideways-rl" => "sideways-rl",
        "sideways-lr" => "sideways-lr",
        _ => null,
    };

    /// <summary>
    /// Whether <paramref name="writingMode"/> is a vertical writing mode
    /// (<c>vertical-rl</c>, <c>vertical-lr</c>, <c>sideways-rl</c>, <c>sideways-lr</c>, or
    /// one of the legacy keywords <c>tb</c> and <c>tb-rl</c>). Whitespace and case are
    /// ignored; <see langword="null"/> / empty (the default <c>horizontal-tb</c>) is not
    /// vertical, and neither is a value that is no writing mode: <see cref="Normalize"/>
    /// tells that apart from a horizontal one.
    /// </summary>
    public static bool IsVertical(string? writingMode) => Normalize(writingMode) is not (null or "horizontal-tb");
}
