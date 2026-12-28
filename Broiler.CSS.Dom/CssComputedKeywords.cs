using System;
using System.Collections.Generic;
using System.Globalization;

namespace Broiler.CSS.Dom;

/// <summary>Replaces the keywords of a style by what they compute to: the CSS-wide ones, and those of a font weight, a writing mode or an overflow.</summary>
internal static class CssComputedKeywords
{
    // ---- CSS-wide keywords -------------------------------------------------

    internal static void ResolveCssWideKeywordProperties(
        IDictionary<string, string> computed,
        Lazy<IReadOnlyDictionary<string, string>?> parentProps,
        bool forRenderer)
    {
        // "inherit" is preserved here: FoldInheritKeyword folds it to the parent's
        // computed value, which the sparse-inheritance projection leaves to its consumer.
        foreach (var (key, value) in CssPropertyMaps.SnapshotWhere(computed, static (key, value) =>
            !CssKeywords.IsCustomProperty(key) && CssKeywords.IsCssWideKeyword(value) && !CssKeywords.IsKeyword(value, "inherit")))
        {
            if (forRenderer && CssPropertyDefaults.RareInitialValues.TryGetValue(key, out var initial))
            {
                // It inherits what is not there. It can take a `currentcolor` for black, so it gets an initial one only in
                // place of another color.
                if (CssKeywords.IsKeyword(value, "initial") && (initial != "currentcolor" || parentProps.Value?.ContainsKey(key) == true))
                    computed[key] = initial;
                else
                    computed.Remove(key);
                continue;
            }

            // `unset` inherits an inherited property; `initial` never does. A revert keyword is still here
            // only if nothing is below its declaration (CascadeSlot.RollBack), and is `unset` then.
            var replacement = !CssKeywords.IsKeyword(value, "initial") && CssPropertyDefaults.IsInheritedCssProperty(key) &&
                parentProps.Value is { } parent && parent.TryGetValue(key, out var inherited)
                ? InheritedValue(key, inherited, forRenderer)
                : InitialValueOf(key, computed);

            if (string.IsNullOrWhiteSpace(replacement))
                computed.Remove(key);
            else
                computed[key] = replacement;
        }
    }

    /// <summary>
    /// The initial value of <paramref name="property"/> in the style <paramref name="computed"/>, or null if the
    /// engine knows none. The width of a border is <c>medium</c>, as where a shorthand leaves it out, if the border
    /// has a style. The table has the <c>0px</c> that this computes to without one.
    /// </summary>
    private static string? InitialValueOf(string property, IDictionary<string, string> computed)
    {
        if (property.StartsWith("border-", StringComparison.OrdinalIgnoreCase) &&
            property.EndsWith("-width", StringComparison.OrdinalIgnoreCase) &&
            computed.TryGetValue(property[..^"width".Length] + "style", out var style) &&
            !CssKeywords.IsKeyword(style, "none") && !CssKeywords.IsKeyword(style, "hidden") && (!CssKeywords.IsCssWideKeyword(style) || CssKeywords.IsKeyword(style, "inherit")))
        {
            return "medium";
        }

        return CssPropertyDefaults.CssInitialValues.GetValueOrDefault(property);
    }

    // ---- Relative font-weight ---------------------------------------------

    internal static void ResolveFontWeightKeywords(
        IDictionary<string, string> computed,
        Lazy<IReadOnlyDictionary<string, string>?> parentProps)
    {
        if (!computed.TryGetValue("font-weight", out var fw) || string.IsNullOrEmpty(fw))
            return;

        if (int.TryParse(fw, NumberStyles.Integer, CultureInfo.InvariantCulture, out _))
            return;

        if (fw.Equals("normal", StringComparison.OrdinalIgnoreCase))
        {
            computed["font-weight"] = "400";
            return;
        }
        if (fw.Equals("bold", StringComparison.OrdinalIgnoreCase))
        {
            computed["font-weight"] = "700";
            return;
        }

        var bolder = fw.Equals("bolder", StringComparison.OrdinalIgnoreCase);
        if (!bolder && !fw.Equals("lighter", StringComparison.OrdinalIgnoreCase))
            return;

        var parentWeight = parentProps.Value is { } parent &&
            parent.TryGetValue("font-weight", out var inherited) &&
            int.TryParse(inherited, NumberStyles.Integer, CultureInfo.InvariantCulture, out var number)
            ? number
            : 400;
        computed["font-weight"] = (bolder ? ResolveBolderWeight(parentWeight) : ResolveLighterWeight(parentWeight))
            .ToString(CultureInfo.InvariantCulture);
    }

    // CSS Fonts 4 §2.2 "Relative Weights": the inherited weight w maps to
    //   w < 100: bolder 400, lighter unchanged    550 ≤ w < 750: bolder 900, lighter 400
    //   100 ≤ w < 350: bolder 400, lighter 100    750 ≤ w < 900: bolder 900, lighter 700
    //   350 ≤ w < 550: bolder 700, lighter 100    900 ≤ w: bolder unchanged, lighter 700
    private static int ResolveBolderWeight(int parentWeight) => parentWeight switch
    {
        < 350 => 400,
        < 550 => 700,
        < 900 => 900,
        _ => parentWeight,
    };

    private static int ResolveLighterWeight(int parentWeight) => parentWeight switch
    {
        < 100 => parentWeight,
        < 550 => 100,
        < 750 => 400,
        _ => 700,
    };

    // ---- Writing mode ------------------------------------------------------

    /// <summary>
    /// Makes a <c>writing-mode</c> the keyword it computes to, which for a legacy one is another.
    /// </summary>
    /// <remarks>
    /// The cascade has dropped every declaration of something else, so what is no writing mode here came
    /// out of a <c>var()</c> or an <c>env()</c>. That is invalid at computed-value time, and the property
    /// inherits as if it were not declared. No earlier declaration comes back for it.
    /// </remarks>
    internal static void ResolveWritingMode(IDictionary<string, string> computed)
    {
        // `inherit` is folded later, and in the sparse-inheritance projection not at all.
        if (!computed.TryGetValue("writing-mode", out var value) || CssKeywords.IsKeyword(value, "inherit"))
            return;

        if (CssWritingMode.Normalize(value) is { } keyword)
            computed["writing-mode"] = keyword;
        else
            computed.Remove("writing-mode");
    }

    // ---- Overflow ----------------------------------------------------------

    private static readonly string[] OverflowProperties = ["overflow", "overflow-x", "overflow-y"];

    /// <summary>
    /// Makes an <c>overlay</c> the <c>auto</c> that it is another word for (CSS Overflow 3 §3.1). Only a declaration
    /// has it as it is written, as in Chromium. The renderer and HtmlBridge do not know it.
    /// </summary>
    internal static void ResolveOverlayKeyword(Dictionary<string, string> computed)
    {
        foreach (var property in OverflowProperties)
        {
            if (computed.TryGetValue(property, out var value) && value.Contains("overlay", StringComparison.OrdinalIgnoreCase))
                computed[property] = value.Replace("overlay", "auto", StringComparison.OrdinalIgnoreCase);
        }
    }

    /// <summary>
    /// Gives <paramref name="computed"/>, a full style, the overflow that its two axes come to together:
    /// <c>visible</c> beside an axis that scrolls is <c>auto</c>, and <c>overflow</c> has what both are.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <c>clip</c> stays <c>clip</c> beside such an axis, as in Chromium. By the specification it is <c>hidden</c>
    /// there (CSS Overflow 3 §3.1).
    /// </para>
    /// <para>
    /// A sparse style has the axes as they are declared. HtmlBridge knows what the style sheet of a browser has for
    /// one that is not, such as the <c>auto</c> of a modal dialog, and that comes before this.
    /// </para>
    /// </remarks>
    internal static void CompleteOverflow(Dictionary<string, string> computed)
    {
        var x = computed["overflow-x"].ToLowerInvariant();
        var y = computed["overflow-y"].ToLowerInvariant();
        if (x == "visible" && Scrolls(y))
            x = "auto";
        else if (y == "visible" && Scrolls(x))
            y = "auto";

        computed["overflow-x"] = x;
        computed["overflow-y"] = y;
        computed["overflow"] = x == y ? x : $"{x} {y}";

        static bool Scrolls(string axis) => axis is "hidden" or "scroll" or "auto";
    }

    /// <summary>
    /// Replaces each <c>inherit</c> in <paramref name="computed"/> by the value of the parent. Returns the properties that the
    /// parent does not have, which are gone then, or null if there are none.
    /// </summary>
    internal static List<string>? FoldInheritKeyword(
        Dictionary<string, string> computed,
        Lazy<IReadOnlyDictionary<string, string>?> parentProps,
        bool forRenderer)
    {
        List<string>? missing = null;
        foreach (var (key, _) in CssPropertyMaps.SnapshotWhere(computed, static (key, value) =>
            !CssKeywords.IsCustomProperty(key) && CssKeywords.IsKeyword(value, "inherit")))
        {
            // The parent may have the initial value here only because another one comes from an attribute, such as the
            // type of a list. The renderer knows that, and inherits these properties by itself.
            if (parentProps.Value is { } parent && parent.TryGetValue(key, out var inherited) && !string.IsNullOrWhiteSpace(inherited) &&
                !(forRenderer && CssPropertyDefaults.RareInitialValues.GetValueOrDefault(key) == inherited))
            {
                computed[key] = InheritedValue(key, inherited, forRenderer);
            }
            else
            {
                computed.Remove(key);
                (missing ??= []).Add(key);
            }
        }

        return missing;
    }

    /// <summary>
    /// What an element gets for a <paramref name="property"/> that it inherits by a keyword: <paramref name="value"/>, which
    /// is the one in the computed style of its parent.
    /// </summary>
    /// <remarks>
    /// A font size that the engine cannot compute, such as <c>calc(1em + 4px)</c>, or <c>2em</c> inside of that, is in the
    /// style as it is written, and would come to 4px more for this element, or to twice as much. Only the renderer can know
    /// it, so it gets the keyword, and takes the size of the parent's box. The others are keywords or in px.
    /// </remarks>
    private static string InheritedValue(string property, string value, bool forRenderer) =>
        forRenderer && property == "font-size" && !CssFontSizes.KeywordFontSizes.ContainsKey(value.Trim()) &&
        !(CssValueParser.TryParseNumeric(value, out var size) && size.Unit == CssUnit.Px) ? "inherit" : value;
}
