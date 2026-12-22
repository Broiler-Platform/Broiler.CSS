using System;
using System.Collections.Generic;
using System.Linq;
using Broiler.Dom;

namespace Broiler.CSS.Dom;

// What an element inherits, for the computed styles that scripts and HtmlBridge read. The renderer inherits by itself.
public sealed partial class CssStyleEngine
{
    /// <summary>
    /// Gives <paramref name="computed"/> those of the <see cref="RareInitialValues"/> that it inherits from
    /// <paramref name="parent"/>, a style or null, also for a keyword by which it does. If the parent has none, the
    /// property is absent. The keywords of the shorthands have to be there still: one that inherits lets its longhands
    /// inherit too, and any other value is one for them. Returns which of these properties <paramref name="computed"/>
    /// has then.
    /// </summary>
    /// <remarks>
    /// The hit test of HtmlBridge looks further up by itself where <c>pointer-events</c> is absent. At the top of a
    /// shadow tree it goes on at the host, which this engine does not know as the parent when the sheets came without
    /// their tree. The initial value would end its search.
    /// </remarks>
    /// <param name="declared">Which of them the element declares.</param>
    /// <param name="reset">
    /// Which of them the element does not inherit unless it is told to: see <see cref="ResolveResets"/>, by which these
    /// have a keyword then.
    /// </param>
    /// <param name="leavesAttributes">
    /// Whether an attribute can set the properties too, as in SVG, and who reads the style looks for that where a
    /// property is absent. Then the element has only what it declares.
    /// </param>
    private static IReadOnlyList<string> InheritRareProperties(
        Dictionary<string, string> computed,
        IReadOnlyList<string> declared,
        string[] reset,
        CssComputedStyle? parent,
        bool leavesAttributes)
    {
        List<string>? names = null;
        foreach (var property in reset.Length > 0 ? declared.Union(reset) : declared)
        {
            // One that is reset may not be there. And the style sheets may have changed since the style was started, and
            // have more. It is not kept then.
            if (!computed.TryGetValue(property, out var value))
                continue;

            if (!IsCssWideKeyword(value) || IsKeyword(value, "initial"))
            {
                (names ??= []).Add(property);
                continue;
            }

            // `revert-layer` goes back to the attribute, and `revert` does not.
            computed.Remove(property);
            if (!(leavesAttributes && IsKeyword(value, "revert-layer")))
                Inherit(property);
        }

        if (computed.ContainsKey("direction") && !declared.Contains("direction"))
            (names ??= []).Add("direction"); // from the `dir` attribute

        if (parent is not null && !leavesAttributes)
        {
            foreach (var property in parent.RareNames)
            {
                if (Array.IndexOf(reset, property) < 0 && !IsSetByShorthand(property))
                    Inherit(property);
            }
        }

        return names ?? (IReadOnlyList<string>)[];

        void Inherit(string property)
        {
            if (parent is not null && parent.AsMap().TryGetValue(property, out var value) && computed.TryAdd(property, value))
                (names ??= []).Add(property);
        }

        bool IsSetByShorthand(string property)
        {
            foreach (var shorthand in ShorthandsOf(property))
            {
                if (computed.TryGetValue(shorthand, out var value) && (IsKeyword(value, "initial") || !IsCssWideKeyword(value)))
                    return true;
            }

            return false;
        }
    }

    /// <summary>
    /// The shorthands that set <paramref name="property"/>, which is inherited, and are not taken apart for it. The
    /// engine keeps them as they are written, and of what <c>font</c> resets it has only the longhands that it can set.
    /// </summary>
    private static string[] ShorthandsOf(string property) => property switch
    {
        "font-feature-settings" or "font-kerning" or "font-language-override" or "font-optical-sizing"
            or "font-size-adjust" or "font-stretch" or "font-variation-settings" => ["font"],
        "font-synthesis-small-caps" or "font-synthesis-style" or "font-synthesis-weight" => ["font-synthesis"],
        "font-variant-alternates" or "font-variant-caps" or "font-variant-east-asian" or "font-variant-emoji"
            or "font-variant-ligatures" or "font-variant-numeric" or "font-variant-position" => ["font-variant"],
        "marker-end" or "marker-mid" or "marker-start" => ["marker"],
        "text-emphasis-color" or "text-emphasis-style" => ["text-emphasis"],
        "text-wrap-mode" => ["text-wrap", "white-space"],
        "text-wrap-style" => ["text-wrap"],
        "white-space-collapse" => ["white-space"],
        "-webkit-text-stroke-color" or "-webkit-text-stroke-width" => ["-webkit-text-stroke"],
        _ => [],
    };

    /// <summary>
    /// The other name of <paramref name="property"/>, which is set with it, or null. A name with a vendor prefix counts for
    /// the plain one. Where that is one of the <see cref="RareInitialValues"/> or sets some, it does only if Chromium knows
    /// it for a second name: a <c>-moz-user-select: none</c> would count for everything in the element.
    /// </summary>
    private static string? OtherNameOf(string property)
    {
        switch (property)
        {
            case "overflow-wrap":
                return "word-wrap";
            case "word-wrap":
                return "overflow-wrap";
            case "-webkit-font-feature-settings" or "-webkit-hyphenate-character" or "-webkit-line-break"
                or "-webkit-print-color-adjust" or "-webkit-text-emphasis" or "-webkit-text-emphasis-color"
                or "-webkit-text-emphasis-position" or "-webkit-text-emphasis-style" or "-webkit-text-orientation"
                or "-webkit-text-size-adjust" or "-webkit-user-select":
                return property["-webkit-".Length..];
            default:
                var plain = CssPropertyNames.StripVendorPrefix(property);
                return plain == property || plain == "list-style" || RareInitialValues.ContainsKey(plain) ? null : plain;
        }
    }

    /// <summary>The direction that the <c>dir</c> attribute of <paramref name="element"/> gives it, or null.</summary>
    private static string? DirectionAttributeOf(DomElement element) =>
        Attr(element, "dir")?.ToLowerInvariant() is ("ltr" or "rtl") and var direction ? direction : null;
}
