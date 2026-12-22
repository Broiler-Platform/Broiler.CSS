using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;

namespace Broiler.CSS.Dom;

/// <summary>
/// Canonical CSS property metadata shared by the cascade/computed-style engine
/// and by consumers (such as the HtmlBridge layout/anchor projections) that need
/// the same initial values and inherited-property set. Publishing these tables
/// here removes the parallel bridge-local copies that could — and did — drift
/// from <see cref="CssStyleEngine"/>.
/// </summary>
public static class CssComputedDefaults
{
    // The properties that inherit, with their initial values: none can do without, or `initial` would come to the value
    // of the parent. They are those of Chromium 159, but for two that it takes from an attribute (-webkit-locale and
    // -webkit-user-modify) and for some that are two names for one thing, such as writing-mode and
    // -webkit-writing-mode, or window-drag and app-region.
    private static readonly Dictionary<string, string> Inherited = new(StringComparer.OrdinalIgnoreCase)
    {
        ["accent-color"] = "auto",
        ["border-collapse"] = "separate",
        ["border-spacing"] = "0px",
        ["caption-side"] = "top",
        ["caret-animation"] = "auto",
        ["caret-color"] = "rgb(0, 0, 0)",
        ["caret-shape"] = "auto",
        ["clip-rule"] = "nonzero",
        ["color"] = "rgb(0, 0, 0)",
        ["color-interpolation"] = "srgb",
        ["color-interpolation-filters"] = "linearrgb",
        ["color-rendering"] = "auto",
        ["color-scheme"] = "normal",
        ["cursor"] = "auto",
        ["direction"] = "ltr",
        ["dominant-baseline"] = "auto",
        ["dynamic-range-limit"] = "no-limit",
        ["empty-cells"] = "show",
        ["fill"] = "rgb(0, 0, 0)",
        ["fill-opacity"] = "1",
        ["fill-rule"] = "nonzero",
        ["font-family"] = "serif",
        ["font-feature-settings"] = "normal",
        ["font-kerning"] = "auto",
        ["font-language-override"] = "normal",
        ["font-optical-sizing"] = "auto",
        ["font-palette"] = "normal",
        ["font-size"] = "16px",
        ["font-size-adjust"] = "none",
        ["font-stretch"] = "100%",
        ["font-style"] = "normal",
        ["font-synthesis"] = "weight style small-caps",
        ["font-synthesis-small-caps"] = "auto",
        ["font-synthesis-style"] = "auto",
        ["font-synthesis-weight"] = "auto",
        ["font-variant"] = "normal",
        ["font-variant-alternates"] = "normal",
        ["font-variant-caps"] = "normal",
        ["font-variant-east-asian"] = "normal",
        ["font-variant-emoji"] = "normal",
        ["font-variant-ligatures"] = "normal",
        ["font-variant-numeric"] = "normal",
        ["font-variant-position"] = "normal",
        ["font-variation-settings"] = "normal",
        ["font-weight"] = "normal",
        ["forced-color-adjust"] = "auto",
        ["hyphenate-character"] = "auto",
        ["hyphenate-limit-chars"] = "auto",
        ["hyphens"] = "manual",
        ["image-orientation"] = "from-image",
        ["image-rendering"] = "auto",
        ["interactivity"] = "auto",
        ["interpolate-size"] = "numeric-only",
        ["letter-spacing"] = "normal",
        ["line-break"] = "auto",
        ["line-height"] = "normal",
        ["list-style-image"] = "none",
        ["list-style-position"] = "outside",
        ["list-style-type"] = "disc",
        ["marker"] = "none",
        ["marker-end"] = "none",
        ["marker-mid"] = "none",
        ["marker-start"] = "none",
        ["math-depth"] = "0",
        ["math-shift"] = "normal",
        ["math-style"] = "normal",
        ["orphans"] = "2",
        ["overflow-wrap"] = "normal",
        ["paint-order"] = "normal",
        ["pointer-events"] = "auto",
        ["print-color-adjust"] = "economy",
        ["quotes"] = "auto",
        ["ruby-align"] = "space-around",
        ["ruby-overhang"] = "auto",
        ["ruby-position"] = "over",
        ["scrollbar-color"] = "auto",
        ["shape-rendering"] = "auto",
        ["speak"] = "normal",
        ["stroke"] = "none",
        ["stroke-dasharray"] = "none",
        ["stroke-dashoffset"] = "0px",
        ["stroke-linecap"] = "butt",
        ["stroke-linejoin"] = "miter",
        ["stroke-miterlimit"] = "4",
        ["stroke-opacity"] = "1",
        ["stroke-width"] = "1px",
        ["tab-size"] = "8",
        ["text-align"] = "start",
        ["text-align-last"] = "auto",
        ["text-anchor"] = "start",
        ["text-autospace"] = "no-autospace",
        ["text-box-edge"] = "auto",
        ["text-combine-upright"] = "none",
        ["text-decoration-skip-ink"] = "auto",
        ["text-emphasis"] = "none",
        ["text-emphasis-color"] = "rgb(0, 0, 0)",
        ["text-emphasis-position"] = "over",
        ["text-emphasis-style"] = "none",
        ["text-fit"] = "none",
        ["text-indent"] = "0px",
        ["text-justify"] = "auto",
        ["text-orientation"] = "mixed",
        ["text-rendering"] = "auto",
        ["text-shadow"] = "none",
        ["text-size-adjust"] = "auto",
        ["text-spacing-trim"] = "normal",
        ["text-transform"] = "none",
        ["text-underline-offset"] = "auto",
        ["text-underline-position"] = "auto",
        ["text-wrap"] = "wrap",
        ["text-wrap-mode"] = "wrap",
        ["text-wrap-style"] = "auto",
        ["user-select"] = "auto",
        ["visibility"] = "visible",
        ["white-space"] = "normal",
        ["white-space-collapse"] = "collapse",
        ["widows"] = "2",
        ["word-break"] = "normal",
        ["word-spacing"] = "normal",
        ["word-wrap"] = "normal",
        ["writing-mode"] = "horizontal-tb",
        ["-webkit-font-smoothing"] = "auto",
        ["-webkit-tap-highlight-color"] = "rgba(0, 0, 0, 0.18)",
        ["-webkit-text-fill-color"] = "rgb(0, 0, 0)",
        ["-webkit-text-security"] = "none",
        ["-webkit-text-stroke"] = "0px",
        ["-webkit-text-stroke-color"] = "rgb(0, 0, 0)",
        ["-webkit-text-stroke-width"] = "0px",
    };

    /// <summary>
    /// Initial (default) computed values for the properties Broiler models.
    /// <c>getComputedStyle()</c> returns these when no rule, inline style, or
    /// inheritance supplies a value. Some colors are an exception, as those of the
    /// borders and of the caret: they are that of the text, and the ones here are
    /// right for a text with its initial color. So is the font size, which is 13px
    /// where the generic <c>monospace</c> is the only family.
    /// </summary>
    public static IReadOnlyDictionary<string, string> InitialValues { get; } =
        new ReadOnlyDictionary<string, string>(new Dictionary<string, string>(Inherited, StringComparer.OrdinalIgnoreCase)
        {
            ["display"] = "inline",
            ["position"] = "static",
            ["float"] = "none",
            ["overflow"] = "visible",
            ["overflow-x"] = "visible",
            ["overflow-y"] = "visible",
            ["text-decoration"] = "none",
            ["background-color"] = "rgba(0, 0, 0, 0)",
            ["background-image"] = "none",
            ["background-position"] = "0% 0%",
            ["background-repeat"] = "repeat",
            ["margin"] = "0px",
            ["margin-top"] = "0px",
            ["margin-right"] = "0px",
            ["margin-bottom"] = "0px",
            ["margin-left"] = "0px",
            ["padding"] = "0px",
            ["padding-top"] = "0px",
            ["padding-right"] = "0px",
            ["padding-bottom"] = "0px",
            ["padding-left"] = "0px",
            ["border-style"] = "none",
            ["border-width"] = "0px",
            ["border-color"] = "rgb(0, 0, 0)",
            ["border-top-width"] = "0px",
            ["border-right-width"] = "0px",
            ["border-bottom-width"] = "0px",
            ["border-left-width"] = "0px",
            ["border-top-style"] = "none",
            ["border-right-style"] = "none",
            ["border-bottom-style"] = "none",
            ["border-left-style"] = "none",
            ["border-top-color"] = "rgb(0, 0, 0)",
            ["border-right-color"] = "rgb(0, 0, 0)",
            ["border-bottom-color"] = "rgb(0, 0, 0)",
            ["border-left-color"] = "rgb(0, 0, 0)",
            ["opacity"] = "1",
            ["vertical-align"] = "baseline",
            ["clear"] = "none",
            ["z-index"] = "auto",
            ["top"] = "auto",
            ["right"] = "auto",
            ["bottom"] = "auto",
            ["left"] = "auto",
            ["width"] = "auto",
            ["height"] = "auto",
            ["min-width"] = "0px",
            ["min-height"] = "0px",
            ["max-width"] = "none",
            ["max-height"] = "none",
            ["box-sizing"] = "content-box",
            ["content"] = "normal",
            ["transform"] = "none",
            ["mix-blend-mode"] = "normal",
            ["background-blend-mode"] = "normal",
            ["isolation"] = "auto",
            ["filter"] = "none",
            ["zoom"] = "1",
        });

    /// <summary>
    /// The set of properties that inherit by default (CSS cascade §inheritance).
    /// A property absent from a cascade takes its parent's computed value when it
    /// is in this set, and its <see cref="InitialValues"/> entry otherwise. But a table
    /// does not take <c>border-collapse</c> and <c>border-spacing</c> from its parent,
    /// nor does a list take <c>list-style-type</c>: the style sheet of every browser
    /// sets them there.
    /// </summary>
    public static IReadOnlySet<string> InheritedProperties { get; } =
        new HashSet<string>(Inherited.Keys, StringComparer.OrdinalIgnoreCase);
}
