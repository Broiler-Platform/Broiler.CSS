using System;
using System.Collections.Frozen;
using System.Collections.Generic;
using System.Linq;
using Broiler.Dom;

namespace Broiler.CSS.Dom;

/// <summary>What properties are without a declaration: which are inherited, the initial values of the others, and what the style sheet of every browser sets.</summary>
internal static class CssPropertyDefaults
{
    // ---- What browsers reset -------------------------------------------------

    /// <summary>
    /// The inherited properties that the style sheet of every browser sets on <paramref name="element"/>: how the borders
    /// of a table are drawn, and the markers of a list (HTML, Rendering). It does not take them from its parent, unless
    /// it is told to.
    /// </summary>
    /// <remarks>
    /// A host need not have that style sheet, and HtmlBridge has none. A table in a cell of another one would have the
    /// borders of that, and a list in a menu without markers would have none either. They have the initial value instead.
    /// </remarks>
    internal static string[] ResetByBrowsers(DomElement element) => !CssSelectorMatcher.IsHtmlElement(element) ? [] : CssMarkup.TagLower(element) switch
    {
        "table" => TableResets,
        "ul" or "ol" or "menu" or "dir" => ListResets,
        _ => [],
    };

    private static readonly string[] TableResets = ["border-collapse", "border-spacing"];
    private static readonly string[] ListResets = ["list-style-type"];

    /// <summary>
    /// Has <paramref name="computed"/> say for each of <paramref name="reset"/> whether it is inherited, before <c>all</c>
    /// is gone. A revert keyword goes back to the style sheet of the browser and is no reason to inherit.
    /// </summary>
    internal static void ResolveResets(Dictionary<string, string> computed, string[] reset)
    {
        foreach (var property in reset)
        {
            var keyword = computed.GetValueOrDefault(property) ?? computed.GetValueOrDefault(CssAllShorthand.All);
            if (CssKeywords.IsKeyword(keyword, "inherit") || CssKeywords.IsKeyword(keyword, "unset"))
                computed[property] = keyword!;
            else if (CssKeywords.IsKeyword(keyword, "revert") || CssKeywords.IsKeyword(keyword, "revert-layer"))
                computed.Remove(property);
        }
    }

    // ---- What browsers set ---------------------------------------------------

    /// <summary>
    /// What the style sheet of every browser gives <paramref name="element"/> instead of two of the initial values that are
    /// found on demand (HTML, Rendering): it keeps the text of a block apart from that around it, and names the root for a
    /// view transition. A declaration counts more, but for one that goes back to that style sheet.
    /// </summary>
    /// <remarks>
    /// A host need not have that style sheet, and HtmlBridge has none. It takes a root with the name <c>none</c> for one
    /// that the page leaves out of its view transitions.
    /// </remarks>
    /// <param name="computed">What the element declares. <c>all</c> has to be there still.</param>
    internal static KeyValuePair<string, string>[] SetByBrowsers(DomElement element, Dictionary<string, string> computed)
    {
        if (!CssSelectorMatcher.IsHtmlElement(element))
            return [];

        KeyValuePair<string, string>[] bidi = UnicodeBidiOf(element) is { } value && IsLeftToBrowsers("unicode-bidi")
            ? value == "isolate" ? Isolated : [new("unicode-bidi", value)]
            : [];
        return CssSelectorMatcher.IsRoot(element) && IsLeftToBrowsers("view-transition-name")
            ? [.. bidi, new("view-transition-name", "root")]
            : bidi;

        bool IsLeftToBrowsers(string property)
        {
            var declared = computed.GetValueOrDefault(property) ?? (CssAllShorthand.IsSetByAll(property) ? computed.GetValueOrDefault(CssAllShorthand.All) : null);
            return declared is null || CssKeywords.IsKeyword(declared, "revert") || CssKeywords.IsKeyword(declared, "revert-layer");
        }
    }

    /// <summary>For the many blocks of a page.</summary>
    private static readonly KeyValuePair<string, string>[] Isolated = [new("unicode-bidi", "isolate")];

    private static string? UnicodeBidiOf(DomElement element)
    {
        var tag = CssMarkup.TagLower(element);
        if (tag == "bdo")
            return "isolate-override";

        var direction = CssMarkup.Attr(element, "dir")?.ToLowerInvariant();
        if (direction == "auto" && (tag is "pre" or "textarea" ||
            (tag == "input" && CssMarkup.Attr(element, "type")?.ToLowerInvariant() is "email" or "search" or "tel" or "url")))
        {
            return "plaintext";
        }

        return direction is "auto" or "ltr" or "rtl" || IsolatedElements.Contains(tag) ? "isolate" : null;
    }

    private static readonly FrozenSet<string> IsolatedElements = FrozenSet.Create(
        "address", "article", "aside", "bdi", "blockquote", "caption", "center", "col", "colgroup", "dd", "dir", "div", "dl",
        "dt", "figcaption", "figure", "footer", "form", "h1", "h2", "h3", "h4", "h5", "h6", "header", "hgroup", "hr", "legend",
        "li", "listing", "main", "menu", "nav", "ol", "output", "p", "plaintext", "pre", "search", "section", "summary",
        "table", "tbody", "td", "tfoot", "th", "thead", "tr", "ul", "xmp");

    // ---- Property metadata -------------------------------------------------

    // Canonical initial-value and inherited-property tables live in the shared
    // CssComputedDefaults so the engine and bridge/layout consumers cannot drift.
    // These are the ones that can be in the map of a style. The rest are only found on demand.
    internal static readonly Dictionary<string, string> CssInitialValues = CssComputedDefaults.InitialValues
        .Where(static entry => !CssComputedDefaults.OnDemand.ContainsKey(entry.Key))
        .ToDictionary(static entry => entry.Key, static entry => InitialKeyword(entry.Key, entry.Value), StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// The initial <paramref name="value"/> of <paramref name="property"/> as a style has it. A color that is that of the
    /// text, as of a border, is the keyword for it, as an element inherits that and no color. The shared table has what it
    /// comes to for a text with its initial color. Two colors of SVG are black whatever that is.
    /// </summary>
    private static string InitialKeyword(string property, string value) =>
        value == "rgb(0, 0, 0)" && property.EndsWith("-color", StringComparison.Ordinal) &&
        property is not ("flood-color" or "stop-color")
            ? "currentcolor"
            : value;

    internal static readonly IReadOnlySet<string> CssInheritedProperties = CssComputedDefaults.InheritedProperties;

    /// <summary>
    /// The inherited properties that every computed style has. The renderer also gets what <c>unset</c> comes to for
    /// one of them.
    /// </summary>
    internal static readonly string[] CommonInheritedProperties =
    [
        "color", "cursor", "font-family", "font-size", "font-style", "font-variant", "font-weight", "letter-spacing",
        "line-height", "text-align", "text-align-last", "text-indent", "text-shadow", "text-transform", "visibility",
        "white-space", "word-spacing", "writing-mode",
    ];

    /// <summary>
    /// The initial values of the other inherited properties. A computed style has one of them only if the element or an
    /// ancestor declares it, and reads as the initial value otherwise. The renderer inherits it by itself.
    /// </summary>
    internal static readonly FrozenDictionary<string, string> RareInitialValues = CssInheritedProperties
        .Except(CommonInheritedProperties)
        .ToFrozenDictionary(static property => property, static property => CssInitialValues[property], StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// The initial values that a computed style only finds when it is asked for them. Besides the
    /// <see cref="RareInitialValues"/> and the <see cref="CssComputedDefaults.OnDemand"/> ones these are those of the radii
    /// and of the overscroll behavior, which few elements declare either.
    /// </summary>
    /// <remarks>
    /// Next to a shorthand that is not taken apart, an inherited property has its initial value here all the same: mostly
    /// the shorthand has reset it. The two names of <c>window-drag</c> are the exception.
    /// </remarks>
    internal static readonly FrozenDictionary<string, CssInitialValue> InitialValuesOnDemand = CssInitialValues
        .Where(static entry => RareInitialValues.ContainsKey(entry.Key) || CssBorderRadius.IsRadiusProperty(entry.Key) ||
            entry.Key.StartsWith("overscroll-behavior", StringComparison.Ordinal))
        .Select(static entry => KeyValuePair.Create(entry.Key,
            new CssInitialValue(entry.Value, entry.Key is "app-region" or "window-drag" ? CssInheritance.ShorthandsOf(entry.Key) : [])))
        .Concat(CssComputedDefaults.OnDemand.Select(static entry => KeyValuePair.Create(entry.Key,
            new CssInitialValue(InitialKeyword(entry.Key, entry.Value), CssInheritance.ShorthandsOf(entry.Key)))))
        .ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// The same for an SVG element, without those that an attribute can set there, as in <c>&lt;circle r="5"&gt;</c>. The
    /// engine does not read it, and cannot say that the element has the initial value.
    /// </summary>
    internal static readonly FrozenDictionary<string, CssInitialValue> InitialValuesOnDemandInSvg = InitialValuesOnDemand
        .Where(static entry => entry.Key is not ("alignment-baseline" or "baseline-shift" or "buffered-rendering" or "clip"
            or "clip-path" or "cx" or "cy" or "d" or "flood-color" or "flood-opacity" or "lighting-color" or "mask-type" or "r"
            or "rx" or "ry" or "stop-color" or "stop-opacity" or "text-overflow" or "unicode-bidi" or "vector-effect" or "x"
            or "y"))
        .ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);

    /// <summary>The initial values that every computed style has, unless it has others.</summary>
    internal static readonly KeyValuePair<string, string>[] CommonInitialValues =
        [.. CssInitialValues.Where(static entry => !InitialValuesOnDemand.ContainsKey(entry.Key))];

    internal static bool IsInheritedCssProperty(string property) =>
        CssInheritedProperties.Contains(property);
}
