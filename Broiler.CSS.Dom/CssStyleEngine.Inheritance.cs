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
    /// The shorthands that set <paramref name="property"/> and are not taken apart for it, and other properties that say
    /// something about it, such as an older name. The engine keeps them as they are written, and of what <c>font</c> resets
    /// it has only the longhands that it can set. Where a shorthand can only reset the property, as <c>border</c> does an
    /// image, it is not here unless the property is inherited.
    /// </summary>
    private static string[] ShorthandsOf(string property) => property switch
    {
        // The inherited ones.
        "app-region" => ["window-drag"],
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
        "window-drag" => ["app-region"],
        "-webkit-text-stroke-color" or "-webkit-text-stroke-width" => ["-webkit-text-stroke"],

        // The others.
        "align-content" or "justify-content" => ["place-content"],
        "align-items" or "justify-items" => ["place-items"],
        "align-self" or "justify-self" => ["place-self"],
        "animation-delay" or "animation-direction" or "animation-fill-mode" or "animation-iteration-count"
            or "animation-name" or "animation-play-state" or "animation-timing-function" => ["animation"],
        "animation-duration" => ["animation", "animation-timeline"],
        "animation-range-end" or "animation-range-start" => ["animation-range"],
        "background-origin" or "perspective" => [$"-webkit-{property}"], // Only the old name takes some old values.
        "border-image-outset" or "border-image-repeat" or "border-image-slice" or "border-image-source"
            or "border-image-width" => ["border-image"],
        "break-after" or "break-before" or "break-inside" => [$"page-{property}", $"column-{property}"],
        "column-count" or "column-height" or "column-width" => ["columns"],
        "column-gap" or "row-gap" => ["gap", "grid-gap", $"grid-{property}"],
        "contain-intrinsic-height" or "contain-intrinsic-width" => ["contain-intrinsic-size", "content-visibility"],
        "contain-intrinsic-size" => ["contain-intrinsic-height", "contain-intrinsic-width", "content-visibility"],
        "flex-basis" or "flex-grow" or "flex-shrink" => ["flex"],
        "flex-direction" or "flex-wrap" => ["flex-flow"],
        "grid-auto-columns" or "grid-auto-flow" or "grid-auto-rows" => ["grid"],
        "grid-column-end" or "grid-column-start" => ["grid-area", "grid-column"],
        "grid-row-end" or "grid-row-start" => ["grid-area", "grid-row"],
        "grid-template-areas" or "grid-template-columns" or "grid-template-rows" => ["grid", "grid-template"],
        "interest-delay-end" or "interest-delay-start" => ["interest-delay"],
        "mask-clip" or "mask-origin" => ["mask", $"-webkit-{property}"],
        "mask-composite" or "mask-image" or "mask-mode" or "mask-repeat" or "mask-size" => ["mask"],
        "mask-position" => ["mask", "-webkit-mask-position-x", "-webkit-mask-position-y"],
        "offset-anchor" or "offset-distance" or "offset-path" or "offset-position" or "offset-rotate" => ["offset"],
        "position-try-fallbacks" or "position-try-order" => ["position-try"],
        "scroll-margin-bottom" or "scroll-margin-left" or "scroll-margin-right" or "scroll-margin-top" => ["scroll-margin"],
        "scroll-padding-bottom" or "scroll-padding-left" or "scroll-padding-right" or "scroll-padding-top" => ["scroll-padding"],
        "scroll-timeline-axis" or "scroll-timeline-name" => ["scroll-timeline"],
        "text-box-trim" => ["text-box"],
        "text-decoration-color" or "text-decoration-line" or "text-decoration-style" or "text-decoration-thickness" =>
            ["text-decoration"],
        "timeline-trigger-activation-range-end" or "timeline-trigger-activation-range-start" =>
            ["timeline-trigger", "timeline-trigger-activation-range"],
        "timeline-trigger-active-range-end" or "timeline-trigger-active-range-start" =>
            ["timeline-trigger", "timeline-trigger-active-range"],
        "timeline-trigger-name" or "timeline-trigger-source" => ["timeline-trigger"],
        "transition-behavior" or "transition-delay" or "transition-duration" or "transition-property"
            or "transition-timing-function" => ["transition"],
        "view-timeline-axis" or "view-timeline-inset" or "view-timeline-name" => ["view-timeline"],
        "-webkit-border-image" => ["border-image", "border-image-source"],
        "-webkit-box-decoration-break" => ["box-decoration-break"],
        "-webkit-mask-box-image" => ["-webkit-mask-box-image-source"],
        "-webkit-mask-box-image-outset" or "-webkit-mask-box-image-repeat" or "-webkit-mask-box-image-slice"
            or "-webkit-mask-box-image-source" or "-webkit-mask-box-image-width" => ["-webkit-mask-box-image"],
        "-webkit-mask-position-x" or "-webkit-mask-position-y" => ["mask", "mask-position"],
        _ when property.StartsWith("column-rule-", StringComparison.Ordinal) => ShorthandsOfRule("column-rule", property),
        _ when property.StartsWith("row-rule-", StringComparison.Ordinal) => ShorthandsOfRule("row-rule", property),
        _ when property.StartsWith("corner-", StringComparison.Ordinal) => NamesOfCorners(),
        _ => [],
    };

    /// <summary>
    /// What an element has for the <paramref name="properties"/>, which it inherits by a keyword, and which are not in the map
    /// of its <paramref name="parent"/>: the value that this finds on demand, or an empty one if it does not know it. With
    /// <c>flex: 1</c> on the parent that is so for a <c>flex-grow: inherit</c>. A shorthand that is not taken apart counts for
    /// its longhands.
    /// </summary>
    private static IEnumerable<KeyValuePair<string, string>> InheritedOnDemand(List<string> properties, CssComputedStyle parent)
    {
        foreach (var property in properties)
        {
            if (InitialValuesOnDemand.ContainsKey(property))
            {
                yield return new(property, parent.ValueOf(property) ?? "");
                continue;
            }

            foreach (var (longhand, initial) in InitialValuesOnDemand)
            {
                if (!initial.Setters.Contains(property))
                    continue;

                // Which of the corners it is for does not show.
                var isKnown = !longhand.StartsWith("corner-", StringComparison.Ordinal);
                yield return new(longhand, isKnown ? parent.ValueOf(longhand) ?? "" : "");
            }
        }
    }

    /// <summary>The same for a <paramref name="property"/> of the lines between columns or rows. <c>rule</c> is for both.</summary>
    private static string[] ShorthandsOfRule(string rule, string property)
    {
        var part = property[(rule.Length + 1)..];
        return part.Split('-') switch
        {
            ["color" or "style" or "width"] => [rule, "rule", $"rule-{part}"],
            ["inset", var place, var end] =>
            [
                $"{rule}-inset", $"{rule}-inset-{place}", $"{rule}-inset-{end}",
                "rule-inset", $"rule-inset-{place}", $"rule-inset-{end}",
            ],
            _ => [$"rule-{part}"],
        };
    }

    /// <summary>
    /// The same for the shape of any corner. That has a flow-relative name, too, and the two are not connected
    /// (<see cref="CssFlow"/>). So all names count.
    /// </summary>
    private static string[] NamesOfCorners() =>
    [
        "corner-shape",
        .. new[]
        {
            "top", "right", "bottom", "left", "block-start", "block-end", "inline-start", "inline-end",
            "top-left", "top-right", "bottom-right", "bottom-left", "start-start", "start-end", "end-end", "end-start",
        }.Select(static place => $"corner-{place}-shape"),
    ];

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
            case "-webkit-app-region" or "-webkit-font-feature-settings" or "-webkit-hyphenate-character"
                or "-webkit-line-break" or "-webkit-print-color-adjust" or "-webkit-text-emphasis" or "-webkit-text-emphasis-color"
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
