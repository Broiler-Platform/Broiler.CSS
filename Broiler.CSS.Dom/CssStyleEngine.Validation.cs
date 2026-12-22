using System;
using System.Collections.Frozen;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace Broiler.CSS.Dom;

// Declaration validation: which values the cascade drops, so that an earlier valid declaration
// wins (CSS Syntax error recovery), and what counts as a length, a percentage or a bare number
// for it. CssDeclarationValidator is the public way in.
public sealed partial class CssStyleEngine
{
    // ---- Declaration value validation / error recovery --------------------

    /// <summary>
    /// CSS error recovery: returns <c>false</c> for values that are clearly
    /// invalid for the given property, so an invalid declaration is dropped and a
    /// previously cascaded valid value wins (CSS Syntax §4 / CSS 2.1 §4.1.8). Only
    /// properties with a closed set of keyword values are validated, the sizes with
    /// their limits, the radii of corners, and the flow-relative ones; everything else
    /// accepts nearly any non-empty value, and a custom property an empty one too.
    /// Nothing is valid for <c>-ms-</c>, <c>-moz-</c> and <c>-o-writing-mode</c>, nor
    /// for <c>all</c> and <c>pointer-events</c> with a prefix, and a <c>{}</c> block
    /// (<see cref="CssParser.HasStrayBlock"/>) only for a custom property. A malformed
    /// <c>var()</c> or <c>env()</c> (<see cref="SubstitutionSyntax"/>) is valid for no
    /// property.
    /// The supplied value must already have its <c>!important</c> flag stripped (the
    /// engine tracks importance separately).
    /// </summary>
    /// <remarks>
    /// Exposed to consumers (e.g. the HtmlBridge inline-style ingestion path)
    /// through <see cref="CssDeclarationValidator"/> so they no longer maintain a
    /// parallel, narrower copy of this closed-keyword table.
    /// </remarks>
    internal static bool IsAcceptableDeclarationValue(string property, string value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return value is not null && IsCustomProperty(property);

        // Chromium ignores these names, whatever they are given. Here they would count for writing-mode, as
        // the cascade and its consumers file each prefixed name under the plain one: pages carry
        // `-ms-writing-mode: tb-rl` for old Internet Explorer next to the standard property. And `-webkit-all`
        // would count for `all`, and `-webkit-pointer-events: none` for everything in the element. Every
        // declaration is asked, and few start like that.
        if (property.StartsWith('-') && (IsKeyword(property, "-ms-writing-mode") ||
            IsKeyword(property, "-moz-writing-mode") || IsKeyword(property, "-o-writing-mode") ||
            (!IsCustomProperty(property) && (property.EndsWith("-all", StringComparison.OrdinalIgnoreCase) ||
                property.EndsWith("-pointer-events", StringComparison.OrdinalIgnoreCase)))))
        {
            return false;
        }

        var v = value.Trim().ToLowerInvariant();

        // CSS-wide keywords are always valid.
        if (IsCssWideKeyword(v))
            return true;

        // A malformed var() or env() is invalid here and now, and an earlier declaration counts.
        var substitutions = SubstitutionSyntax.Check(v);
        if (substitutions == Substitutions.Malformed)
            return false;

        // The parser drops such a declaration, but it has not seen what a var() puts together or a script sets. It
        // also keeps a block for the mere text of a var() in it, as in `{ a: "var(--x)" }`.
        if (!IsCustomProperty(property) &&
            (CssParser.HasStrayBlock(v) || (substitutions == Substitutions.None && v.StartsWith('{'))))
        {
            return false;
        }

        // Custom-property references and env() are validated after substitution,
        // not during raw cascade, so keep them for the later resolution step.
        if (substitutions == Substitutions.Valid)
            return true;

        // It takes nothing but these keywords.
        if (IsKeyword(property, All))
            return false;

        if (!IsCustomProperty(property) && !IsLightDarkValid(v))
            return false;

        // A radius is checked in full by all of its names, as they compete for the corners: an invalid `border-radius`
        // would take the place of a valid corner.
        if (IsRadiusProperty(property))
            return IsRadius(property, v);

        // A flow-relative property is checked in full. It wins over a physical one that it comes after, and an invalid
        // `padding-inline-start` would take the place of a valid `padding-left`, which itself still takes nearly any
        // value. In quirks mode, too, it has no length without a unit.
        if (CssFlow.IsLogical(property))
        {
            if (HasUnitlessNonZeroLength(v) || !IsLogicalValue(property, SeparateParts(v)))
                return false;

            // The checks that follow know the physical names only, and are the same for each side.
            property = CssFlow.Initial.PhysicalNameOf(property) ?? property;
        }

        // A width, a height and the limits of both have a grammar of their own, and the checks of other lengths would
        // find nothing more. Acid2 has one of them: its `width: 200` must yield to the earlier `width: 2em`, and
        // honouring the bare number stretched the bottom line of the face nearly three times its width. In quirks
        // mode a unit can be missing.
        if (InitialSizes.TryGetValue(property, out var initial))
            return v == initial || IsSizeValue(v) || (CssDocumentMode.QuirksMode && IsUnitlessSize(v));

        // CSS Values 4 §10 (calc-type-checking): inside a min()/max()/clamp() used
        // in a <length-percentage> context every argument must itself resolve to a
        // <length-percentage>. A bare <number> — including a unitless 0, which is
        // *not* the dimensionless 0 length that is allowed outside a math function —
        // is a type mismatch, so the whole function (and its declaration) is
        // invalid and must be dropped, letting a previously-cascaded valid value
        // win (WPT css-values/max-unitless-zero-invalid: `height: min(0, 100%)`
        // yields to the earlier `height: min(100%)`). calc() is intentionally not
        // checked: a <number> is a valid operand there (e.g. `calc(100% / 3)`), and
        // that number can come from a comparison (e.g. `calc(10px * max(1, 2))`).
        var isLengthPercentage = IsLengthPercentageProperty(property);
        if (isLengthPercentage && ComparisonMathFunctionHasBareNumberArgument(v) &&
            !Array.TrueForAll(SplitCssValues(v), CssLengthParser.IsValidLength))
        {
            return false;
        }

        // CSS2.1 §4.3.2: outside quirks mode the unit identifier may only be omitted for a
        // zero length, so `margin-left: 200` is a parse error and the declaration is dropped.
        // In quirks mode the unitless-length quirk keeps it valid.
        if (isLengthPercentage
            && !CssDocumentMode.QuirksMode
            && HasUnitlessNonZeroLength(v))
        {
            return false;
        }

        // CSS Images 4 §5.4: a <resolution> is non-negative, so `image-set(url(a) -1x, …)` is a
        // parse error — CSS Syntax 3 §9 then drops the whole declaration and the one cascaded under
        // it applies. It has to be refused *here*, in the cascade: only the winning value reaches
        // the renderer, so declining it there leaves the property at its initial value rather than
        // at the previous declaration. `image-set-negative-resolution-rendering-2` puts a green
        // `url()` behind it and expects green.
        if (ImageSetHasNegativeResolution(v))
            return false;

        switch (property.ToLowerInvariant())
        {
            case "white-space":
                return IsWhiteSpaceValue(v);

            case "display":
                if (v is "block" or "inline" or "inline-block" or "none"
                    or "flex" or "inline-flex" or "grid" or "inline-grid"
                    or "table" or "inline-table" or "table-row" or "table-cell"
                    or "table-column" or "table-row-group" or "table-header-group"
                    or "table-footer-group" or "table-column-group"
                    or "table-caption" or "list-item" or "contents"
                    or "run-in" or "flow" or "flow-root"
                    // Internal ruby display types (CSS Display 3). The layout engine
                    // does not model ruby specially yet, but these are valid <display>
                    // keywords — accepting them is strictly better than dropping a
                    // valid declaration and falling back to a stale cascade value.
                    or "ruby" or "ruby-base" or "ruby-text"
                    or "ruby-base-container" or "ruby-text-container"
                    or "math"
                    // The legacy WebKit flexible box. Every engine still
                    // accepts these two keywords, and `-webkit-line-clamp`
                    // is opted into by being one, so dropping them as invalid
                    // left the clamp with no way to tell a legacy box from a
                    // plain block -- the distinction css-overflow/line-clamp
                    // spends most of its webkit-line-clamp tests on.
                    or "-webkit-box" or "-webkit-inline-box")
                    return true;
                // The experimental CSS Grid Level 3 <display-inside> keyword
                // grid-lanes is intentionally NOT accepted: no stable browser
                // ships it unflagged, so treating display:grid-lanes (or the
                // two-value inline grid-lanes) as invalid — dropping the
                // declaration so the element keeps its default display — matches
                // reference browsers. Accepting it and mapping it to a grid
                // formatting context instead diverged from every reference on the
                // css-grid/grid-lanes WPT suite.
                // CSS Display 3 two-value syntax: <display-outside> <display-inside>
                // (e.g. "inline grid", "block flow-root"). Accept a valid pair in
                // either order so the layout engine can normalize it to a legacy
                // single keyword.
                return IsTwoValueDisplay(v);

            case "position":
                return v is "static" or "relative" or "absolute" or "fixed" or "sticky";

            case "float":
            case "css-float":
                return v is "none" or "left" or "right" or "inline-start" or "inline-end";

            case "clear":
                return v is "none" or "left" or "right" or "both" or "inline-start" or "inline-end";

            case "visibility":
                return v is "visible" or "hidden" or "collapse";

            case "overflow":
                // CSS Overflow Level 3: one or two keywords.
                return AreParts(SplitCssValues(v), 2, IsOverflowKeyword);

            case "overflow-x":
            case "overflow-y":
                return IsOverflowKeyword(v);

            case "overscroll-behavior":
                return AreParts(SplitCssValues(v), 2, IsOverscrollBehaviorKeyword);

            case "overscroll-behavior-x":
            case "overscroll-behavior-y":
                return IsOverscrollBehaviorKeyword(v);

            case "text-align":
                // CSS Text 4 §text-align: start | end | left | right | center |
                // justify | match-parent | justify-all.  'justify-all' is the
                // shorthand value that also justifies the last line (text-align-all
                // + text-align-last both justify).  The -webkit-{left,right,center}
                // legacy keywords are non-standard but widely supported and exercised
                // by WPT (css-align): they both align inline content AND provide
                // block-level alignment for in-flow block children (see CssBox
                // justify-self resolution).
                return v is "left" or "right" or "center" or "justify"
                    or "start" or "end" or "match-parent" or "justify-all"
                    or "-webkit-left" or "-webkit-right" or "-webkit-center";

            case "text-align-last":
                // CSS Text 4 §text-align-last: auto | start | end | left | right |
                // center | justify | match-parent.
                return v is "auto" or "start" or "end" or "left" or "right"
                    or "center" or "justify" or "match-parent";

            case "text-decoration-style":
                return v is "solid" or "double" or "dotted" or "dashed" or "wavy";

            case "text-transform":
                return IsTextTransformValue(v);

            case "vertical-align":
                return v is "baseline" or "sub" or "super" or "text-top"
                    or "text-bottom" or "middle" or "top" or "bottom"
                    || CssLengthParser.IsValidLength(v);

            case "box-sizing":
                return v is "content-box" or "border-box";

            case "direction":
                return v is "ltr" or "rtl";

            case "writing-mode":
                return CssWritingMode.Normalize(v) is not null;

            case "-webkit-writing-mode":
                // By this name Chromium takes neither the legacy keywords nor the sideways ones.
                return v is "horizontal-tb" or "vertical-rl" or "vertical-lr";

            case "cursor":
                return v is "auto" or "default" or "none" or "context-menu"
                    or "help" or "pointer" or "progress" or "wait"
                    or "cell" or "crosshair" or "text" or "vertical-text"
                    or "alias" or "copy" or "move" or "no-drop"
                    or "not-allowed" or "grab" or "grabbing"
                    or "e-resize" or "n-resize" or "ne-resize" or "nw-resize"
                    or "s-resize" or "se-resize" or "sw-resize" or "w-resize"
                    or "ew-resize" or "ns-resize" or "nesw-resize" or "nwse-resize"
                    or "col-resize" or "row-resize" or "all-scroll" or "zoom-in" or "zoom-out"
                    || v.StartsWith("url(", StringComparison.Ordinal);

            case "pointer-events":
                return v is "auto" or "none" or "visiblepainted" or "visiblefill"
                    or "visiblestroke" or "visible" or "painted" or "fill"
                    or "stroke" or "all" or "bounding-box";

            case ListStyle:
                return SplitListStyle(v) is not null;

            case "list-style-position":
                return v is "inside" or "outside";

            case "list-style-image":
                return v == "none" || (SplitCssValues(SeparateParts(v)) is [var image] && IsImagePart(image));

            case "border-collapse":
                return v is "collapse" or "separate";

            case "border-spacing":
                return SplitCssValues(SeparateParts(v)) is { Length: 1 or 2 } spacing &&
                    spacing.All(static part => part is not ("thin" or "medium" or "thick") && IsLineWidth(part));

            case "list-style-type":
                return v is "disc" or "circle" or "square" or "decimal"
                    or "decimal-leading-zero" or "lower-roman" or "upper-roman"
                    or "lower-greek" or "lower-latin" or "upper-latin"
                    or "armenian" or "georgian" or "lower-alpha" or "upper-alpha"
                    or "none";

            case "border-style":
                return IsBorderStyleList(v, 4);

            case "border-block-style":
            case "border-inline-style":
                return IsBorderStyleList(v, 2);

            case "border-top-style":
            case "border-right-style":
            case "border-bottom-style":
            case "border-left-style":
            case "outline-style":
                return IsBorderStyleKeyword(v);

            case "font-style":
                return v is "normal" or "italic" or "oblique";

            case "font-weight":
                return v is "normal" or "bold" or "bolder" or "lighter"
                    || (int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out var w) && w is >= 1 and <= 1000)
                    || (CssValueParser.TryCalculate(v, out var weight) && weight.Unit == CssUnit.None);

            case "background":
                return IsAcceptableBackgroundShorthand(v);

            case "color-scheme":
                return IsColorSchemeValue(v);

            case "container":
                return IsContainerShorthand(v);

            case "container-name":
                return IsContainerNameList(RestoreEscapedSpace(v));

            case "container-type":
                return IsContainerTypeValue(v);

            case "color":
            case "background-color":
            case "border-color":
            case "border-block-color":
            case "border-inline-color":
            case "border-top-color":
            case "border-right-color":
            case "border-bottom-color":
            case "border-left-color":
            case "outline-color":
                // Reject unknown vendor-prefixed values (e.g. -acid3-bogus) while
                // accepting named colors, #hex, rgb()/hsl(), transparent, etc.
                return (!v.StartsWith('-')
                    || v.StartsWith("-webkit-", StringComparison.Ordinal)
                    || v.StartsWith("-moz-", StringComparison.Ordinal)
                    || v.StartsWith("-ms-", StringComparison.Ordinal)
                    || v.StartsWith("-o-", StringComparison.Ordinal))
                    && !HasInvalidLegacyColorFunction(v);

            default:
                return true;
        }
    }

    /// <summary>
    /// Whether <paramref name="value"/> carries a legacy, comma-separated <c>rgb()</c>,
    /// <c>rgba()</c>, <c>hsl()</c> or <c>hsla()</c> that the colour parser refuses — CSS Color 4
    /// §5.1/§7.1: the legacy <c>hsl()</c> takes percentages for saturation and lightness, so
    /// <c>hsla(0, 0, 0, 1)</c> is invalid and the declaration is dropped.
    /// </summary>
    /// <remarks>
    /// Acid3 test 28 rests on this: <c>#\  { color: transparent; color: hsla(0, 0, 0, 1); … }</c>
    /// must leave its "FAIL" transparent, and taking the invalid colour painted it black at the
    /// top of the page. Only what <see cref="CssValueParser.TryParseColor"/> and
    /// <see cref="CssColor4.TryParse"/> can judge in full is checked: the legacy comma syntax
    /// with no nested function. The space-separated syntax (which also admits numbers and
    /// <c>none</c>), math functions, relative colours and every other colour function still pass
    /// unchecked; <c>var()</c>/<c>env()</c> never reach here. Each top-level token is checked, so
    /// a <c>border-color</c> list is judged colour by colour.
    /// </remarks>
    private static bool HasInvalidLegacyColorFunction(string value)
    {
        if (value.IndexOf(',') < 0)
            return false;

        foreach (var token in SplitCssValues(value))
        {
            if (!IsLegacyColorFunction(token))
                continue;
            if (!CssValueParser.TryParseColor(token, out _) && !CssColor4.TryParse(token, out _))
                return true;
        }
        return false;
    }

    private static bool IsLegacyColorFunction(string token)
    {
        var open = token.IndexOf('(');
        if (open < 0 || token[^1] != ')' || token.IndexOf('(', open + 1) >= 0)
            return false;

        var name = token.AsSpan(0, open);
        if (!(name.Equals("rgb", StringComparison.OrdinalIgnoreCase)
              || name.Equals("rgba", StringComparison.OrdinalIgnoreCase)
              || name.Equals("hsl", StringComparison.OrdinalIgnoreCase)
              || name.Equals("hsla", StringComparison.OrdinalIgnoreCase)))
        {
            return false;
        }

        return token.IndexOf(',', open) >= 0;
    }

    /// <summary>
    /// CSS Backgrounds 3 §3.10: a <c>background</c> layer takes at most one <c>&lt;color&gt;</c>,
    /// and only the final layer may take one at all — so a second bare colour keyword makes the
    /// whole declaration invalid and it must be dropped.
    /// </summary>
    /// <remarks>
    /// Acid2 rests on this: <c>.parser { background: red pink }</c> has to yield to the earlier
    /// <c>background: yellow</c>, and taking the first colour instead painted a red bar across the
    /// bottom of the face. Only bare tokens are counted — anything with a <c>(</c> is a function
    /// (<c>image-set()</c>, <c>element()</c>, a gradient the classifier below may not name), so a
    /// layer such as <c>red image-set(…)</c> stays valid rather than reading as two colours.
    /// </remarks>
    private static bool IsAcceptableBackgroundShorthand(string value)
    {
        var layers = SplitOnTopLevelCommas(value);

        for (int layerIndex = 0; layerIndex < layers.Count; layerIndex++)
        {
            int bareTokens = 0;

            foreach (var token in SplitCssValues(layers[layerIndex], slash: true))
            {
                var lower = token.ToLowerInvariant();
                if (lower.Contains('(', StringComparison.Ordinal)
                    || lower is "/" or "none" or "scroll" or "fixed" or "local"
                        or "content-box" or "padding-box" or "border-box" or "border-area"
                        or "repeat" or "repeat-x" or "repeat-y" or "no-repeat" or "space" or "round"
                        or "left" or "right" or "top" or "bottom" or "center"
                        or "inherit" or "auto" or "cover" or "contain"
                    || CssLengthParser.IsValidLength(lower))
                {
                    continue;
                }

                bareTokens++;
            }

            bool isFinalLayer = layerIndex == layers.Count - 1;
            if (bareTokens > (isFinalLayer ? 1 : 0))
                return false;
        }

        return true;
    }

    /// <summary>
    /// Whether <paramref name="value"/>, in which white space separates the parts, is one for
    /// <paramref name="property"/>, which is flow-relative. A unit or a function that the engine does not know
    /// passes.
    /// </summary>
    private static bool IsLogicalValue(string property, string value)
    {
        if (CssFlow.LonghandsOf(property) is not null)
            return FitsShorthand(property, value);

        property = property.ToLowerInvariant();
        var isIntrinsic = property.StartsWith("contain-intrinsic-", StringComparison.Ordinal);
        var parts = SplitCssValues(value);

        // [ auto ]? [ none | <length [0,∞]> ]
        if (isIntrinsic && parts is ["auto", _])
            parts = parts[1..];
        if (parts is not [var part])
            return false;

        if (isIntrinsic)
            return part == "none" || (part is not ("thin" or "medium" or "thick") && IsLineWidth(part));

        // The start and the end of an axis take what the shorthand for the two takes once. The others, such as a size
        // or an overflow, have no such shorthand. They are checked in full by their physical names.
        var shorthand = property.Replace("-start", "").Replace("-end", "");
        return CssFlow.LonghandsOf(shorthand) is null || FitsShorthand(shorthand, part);
    }

    /// <summary>
    /// A width, a height and the limits of both, each with its initial value. That is the only keyword in which
    /// their grammars differ, and <see cref="IsSizeValue"/> has the rest.
    /// </summary>
    private static readonly FrozenDictionary<string, string> InitialSizes = new Dictionary<string, string>
    {
        ["width"] = "auto",
        ["height"] = "auto",
        ["min-width"] = "auto",
        ["min-height"] = "auto",
        ["max-width"] = "none",
        ["max-height"] = "none",
    }.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// CSS Sizing 4, without <see cref="InitialSizes"/>: <c>&lt;length-percentage [0,∞]&gt; | min-content |
    /// max-content | fit-content | stretch</c>, and the older names that Chromium has for the last four. The
    /// arguments of <c>calc-size()</c> are not checked.
    /// </summary>
    /// <remarks>
    /// An invalid size has to be dropped here, in the cascade. It would win over the valid one before it, and
    /// layout takes most of those that it cannot read for 0. A box with such a width has none, and neither has one
    /// with such a maximum, whatever its width is. Layout cannot read all of the valid ones either, such as
    /// <c>stretch</c>, but those are up to layout.
    /// </remarks>
    private static bool IsSizeValue(string value) =>
        value is "min-content" or "max-content" or "fit-content" or "stretch"
            or "-webkit-min-content" or "-webkit-max-content" or "-webkit-fit-content" or "-webkit-fill-available" ||
        (CssLengthParser.IsLengthPercentage(value) && !IsBelowZero(value)) ||
        (value.StartsWith("calc-size(", StringComparison.Ordinal) && IsFunctionToken(value));

    /// <summary>
    /// Whether <paramref name="length"/> is written as a number below 0, which <c>-0px</c> is not. A calculation
    /// is brought into range.
    /// </summary>
    private static bool IsBelowZero(string length) =>
        length.StartsWith('-') && length.AsSpan(1).TrimStart("0.") is [>= '1' and <= '9', ..];

    /// <summary>A number by itself, which quirks mode reads as pixels. A calculation is none.</summary>
    private static bool IsUnitlessSize(string value) =>
        CssValueParser.TryParseNumeric(value, out var number) && number is { Unit: CssUnit.None, Number: >= 0 };

    /// <summary>
    /// CSS Conditional 5 §container-shorthand:
    /// <c>&lt;'container-name'&gt; [ / &lt;'container-type'&gt; ]?</c>.
    /// </summary>
    private static bool IsContainerShorthand(string value)
    {
        var (name, type) = SplitContainerShorthand(value);
        return IsContainerNameList(name) && IsContainerTypeValue(type);
    }

    // none | <custom-ident>+
    private static bool IsContainerNameList(string value)
    {
        var words = SplitContainerNames(value);
        if (words is [var word] &&
            RendererStyleQueries.UnescapeIdentifier(word).Equals("none", StringComparison.OrdinalIgnoreCase))
            return true;

        return words.Count > 0 && words.TrueForAll(IsContainerName);
    }

    // normal | [ [ size | inline-size ] || scroll-state || anchored ], the last of which CSS Anchor
    // Positioning 2 adds. No keyword comes twice, and the two sizes count as one.
    private static bool IsContainerTypeValue(string value)
    {
        var keywords = value.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        return keywords is ["normal"] || (keywords.Length > 0
            && keywords.All(static keyword => keyword is "size" or "inline-size" or "scroll-state" or "anchored")
            && keywords.DistinctBy(static keyword => keyword == "inline-size" ? "size" : keyword).Count() == keywords.Length);
    }

    /// <summary>
    /// CSS Display 3 §2.1: validate the two-value <c>display</c> syntax
    /// (<c>&lt;display-outside&gt; &amp;&amp; &lt;display-inside&gt;</c>), e.g.
    /// <c>inline grid</c> or <c>block flow-root</c>. The two keywords may appear
    /// in either order. The experimental <c>grid-lanes</c> &lt;display-inside&gt;
    /// is deliberately excluded so <c>inline grid-lanes</c> is rejected as invalid
    /// (matching reference browsers, which do not ship grid-lanes unflagged).
    /// </summary>
    private static bool IsTwoValueDisplay(string value)
    {
        var parts = value.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length != 2)
            return false;

        static bool IsOutside(string k) => k is "block" or "inline" or "run-in";
        static bool IsInside(string k) => k is "flow" or "flow-root" or "table"
            or "flex" or "grid" or "ruby";

        return (IsOutside(parts[0]) && IsInside(parts[1]))
            || (IsInside(parts[0]) && IsOutside(parts[1]));
    }

    // CSS Text 4 §3: white-space is a shorthand for white-space-collapse and
    // text-wrap-mode. Its value is either a legacy single keyword
    // (normal | pre | nowrap | pre-wrap | pre-line) or the two-longhand form
    // <'white-space-collapse'> || <'text-wrap-mode'> — at most one collapse
    // keyword combined with at most one wrap keyword, in either order. Accepting
    // the full grammar keeps values like "preserve-breaks" (== pre-line) and
    // "break-spaces nowrap" from being dropped as invalid.
    private static bool IsWhiteSpaceValue(string value)
    {
        if (value is "normal" or "nowrap" or "pre" or "pre-wrap" or "pre-line")
            return true;

        bool collapseSeen = false, wrapSeen = false;
        foreach (var token in value.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            switch (token)
            {
                case "collapse":
                case "preserve":
                case "preserve-breaks":
                case "preserve-spaces":
                case "break-spaces":
                    if (collapseSeen) return false;
                    collapseSeen = true;
                    break;
                case "wrap":
                case "nowrap":
                    if (wrapSeen) return false;
                    wrapSeen = true;
                    break;
                default:
                    return false;
            }
        }

        return collapseSeen || wrapSeen;
    }

    // CSS Text 3 §2.1: none | [ [capitalize | uppercase | lowercase] || full-width
    // || full-size-kana ] | math-auto. The case keywords are mutually exclusive; a
    // valid multi-token value combines at most one case keyword with full-width
    // and/or full-size-kana (in any order), each at most once. Accepting the full
    // grammar keeps combinations like "capitalize full-width" and the standalone
    // "full-size-kana"/"math-auto" from being dropped as invalid.
    private static bool IsTextTransformValue(string value)
    {
        if (value is "none" or "math-auto")
            return true;

        bool caseSeen = false, fullWidth = false, fullSizeKana = false;
        foreach (var token in value.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            switch (token)
            {
                case "capitalize":
                case "uppercase":
                case "lowercase":
                    if (caseSeen) return false;
                    caseSeen = true;
                    break;
                case "full-width":
                    if (fullWidth) return false;
                    fullWidth = true;
                    break;
                case "full-size-kana":
                    if (fullSizeKana) return false;
                    fullSizeKana = true;
                    break;
                default:
                    return false;
            }
        }

        return caseSeen || fullWidth || fullSizeKana;
    }

    private static bool IsBorderStyleList(string value, int maximum) =>
        AreParts(SplitCssValues(value), maximum, IsBorderStyleKeyword);

    /// <summary>Whether there are one to <paramref name="maximum"/> <paramref name="parts"/>, all of them valid.</summary>
    private static bool AreParts(string[] parts, int maximum, Predicate<string> isValid) =>
        parts.Length > 0 && parts.Length <= maximum && Array.TrueForAll(parts, isValid);

    private static bool IsBorderStyleKeyword(string value) =>
        value is "none" or "hidden" or "dotted" or "dashed"
            or "solid" or "double" or "groove" or "ridge"
            or "inset" or "outset";

    private static bool IsOverflowKeyword(string value) =>
        value is "visible" or "hidden" or "scroll" or "auto" or "clip" or "overlay";

    private static bool IsOverscrollBehaviorKeyword(string value) =>
        value is "auto" or "contain" or "none" or "chain";

    // ---- Lengths -----------------------------------------------------------

    // Properties whose grammar takes a <length-percentage> (optionally alongside
    // keywords such as auto/none), where a min()/max()/clamp() argument may never
    // be a bare <number>. Kept deliberately conservative — the core inset,
    // margin, padding, gap and text-indent/flex-basis families — so the
    // calc-type-checking rejection in IsAcceptableDeclarationValue can only drop a
    // value that is genuinely invalid, never one the renderer would have honoured. A flow-relative
    // longhand is asked for by its physical name, and InitialSizes are checked in full.
    private static readonly HashSet<string> LengthPercentageProperties = new(StringComparer.OrdinalIgnoreCase)
    {
        "top", "right", "bottom", "left",
        "inset", "inset-block", "inset-inline",
        "margin", "margin-top", "margin-right", "margin-bottom", "margin-left",
        "margin-block", "margin-inline",
        "padding", "padding-top", "padding-right", "padding-bottom", "padding-left",
        "padding-block", "padding-inline",
        "text-indent", "flex-basis",
        "gap", "row-gap", "column-gap",
        "grid-gap", "grid-row-gap", "grid-column-gap",
    };

    private static bool IsLengthPercentageProperty(string property) =>
        LengthPercentageProperties.Contains(property);

    /// <summary>
    /// Whether the value contains an <c>image-set()</c> whose options include a negative
    /// <c>&lt;resolution&gt;</c>, which CSS Images 4 §5.4 makes a parse error.
    /// </summary>
    /// <remarks>
    /// Resolutions are only looked for <em>outside</em> a <c>url()</c> and outside quotes, so a file
    /// genuinely named <c>sprite-1x.png</c> does not invalidate the declaration that loads it. A
    /// zero resolution is deliberately not rejected: it parses and simply selects nothing, which is
    /// a different outcome from the declaration being dropped.
    /// </remarks>
    private static bool ImageSetHasNegativeResolution(string value)
    {
        int at = value.IndexOf("image-set(", StringComparison.Ordinal);
        if (at < 0)
            return false;

        int open = value.IndexOf('(', at);
        int depth = 0, end = -1;
        for (int i = open; i < value.Length; i++)
        {
            if (value[i] == '(') depth++;
            else if (value[i] == ')' && --depth == 0) { end = i; break; }
        }
        if (end < 0)
            return false;

        // Walk the options, ignoring anything inside a nested function or a string.
        int nested = 0;
        char quote = '\0';
        var token = new StringBuilder();
        bool negative = false;

        for (int i = open + 1; i < end; i++)
        {
            char c = value[i];

            if (quote != '\0')
            {
                if (c == quote) quote = '\0';
                continue;
            }

            if (c is '"' or '\'') { quote = c; token.Clear(); continue; }
            if (c == '(') { nested++; token.Clear(); continue; }
            if (c == ')') { if (nested > 0) nested--; token.Clear(); continue; }
            if (nested > 0) continue;

            if (c is ' ' or '\t' or ',')
            {
                if (token.Length > 0 && IsNegativeResolution(token.ToString()))
                    negative = true;
                token.Clear();
            }
            else
            {
                token.Append(c);
            }
        }

        if (token.Length > 0 && IsNegativeResolution(token.ToString()))
            negative = true;

        return negative;
    }

    /// <summary>A <c>&lt;resolution&gt;</c> token whose value is below zero.</summary>
    private static bool IsNegativeResolution(string token)
    {
        if (token.Length < 2 || token[0] != '-')
            return false;

        foreach (var unit in ResolutionUnits)
        {
            if (!token.EndsWith(unit, StringComparison.Ordinal))
                continue;

            var number = token.AsSpan(0, token.Length - unit.Length);
            if (double.TryParse(number, NumberStyles.Float, CultureInfo.InvariantCulture, out double parsed))
                return parsed < 0;
        }

        return false;
    }

    /// <summary>Longest first, so <c>dppx</c> is not read as <c>x</c>.</summary>
    private static readonly string[] ResolutionUnits = ["dppx", "dpcm", "dpi", "x"];

    /// <summary>
    /// Whether any space-separated component of a <c>&lt;length-percentage&gt;</c> value is a bare
    /// non-zero number — <c>width: 200</c>, <c>margin: 0 10</c> — which is only a length in quirks
    /// mode (CSS2.1 §4.3.2 / https://quirks.spec.whatwg.org/#the-unitless-length-quirk).
    /// </summary>
    /// <remarks>
    /// Only plain numeric tokens count. Keywords (<c>auto</c>), percentages, dimensions and
    /// anything containing a <c>(</c> — <c>calc(200px / 2)</c>, <c>min(…)</c>, <c>var(…)</c> —
    /// are left alone, so this can only reject a token that no strict-mode grammar accepts.
    /// </remarks>
    private static bool HasUnitlessNonZeroLength(string value)
    {
        if (value.Contains('(', StringComparison.Ordinal))
            return false;

        foreach (var token in value.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
        {
            if (!double.TryParse(token, NumberStyles.Float, CultureInfo.InvariantCulture, out var number))
                continue;
            if (number != 0)
                return true;
        }

        return false;
    }

    private static readonly string[] ComparisonMathFunctionNames = ["min", "max", "clamp"];

    // True when the value contains a min()/max()/clamp() call that takes a bare
    // <number> (e.g. `min(0, 100%)`) as one of its top-level arguments. Every
    // occurrence is scanned, so a nested `min(0, …)` inside an outer function is
    // caught as well. calc() is not scanned — a <number> is a legal operand there.
    private static bool ComparisonMathFunctionHasBareNumberArgument(string value)
    {
        foreach (var name in ComparisonMathFunctionNames)
        {
            var searchFrom = 0;
            while (true)
            {
                var open = IndexOfFunctionCall(value, name, searchFrom);
                if (open < 0)
                    break;

                var openParen = open + name.Length;
                var closeParen = CssSyntax.FindMatching(value, openParen, '(', ')');
                if (closeParen < 0)
                    break;

                var content = value.Substring(openParen + 1, closeParen - openParen - 1);
                foreach (var arg in CssLengthParser.SplitTopLevelArguments(content))
                {
                    if (IsBareNumberTerm(arg))
                        return true;
                }

                searchFrom = openParen + 1;
            }
        }

        return false;
    }

    // Index of a `name(` function call in <paramref name="value"/> at or after
    // <paramref name="from"/>, requiring the character before the name not to be a
    // CSS identifier char so `max` is not matched inside `minmax(`.
    private static int IndexOfFunctionCall(string value, string name, int from)
    {
        var needle = name + "(";
        var i = from;
        while ((i = value.IndexOf(needle, i, StringComparison.Ordinal)) >= 0)
        {
            if (i == 0 || !IsCssIdentifierChar(value[i - 1]))
                return i;
            i += needle.Length;
        }

        return -1;
    }

    // A bare <number>: a finite numeric literal with no unit and no '%'. A parsed
    // special value (nan/infinity — valid calc() constants) is deliberately not
    // treated as a bare number.
    private static bool IsBareNumberTerm(string arg)
    {
        arg = arg.Trim();
        return arg.Length > 0
            && double.TryParse(arg, NumberStyles.Float, CultureInfo.InvariantCulture, out var n)
            && !double.IsNaN(n)
            && !double.IsInfinity(n);
    }

    private static bool IsCssIdentifierChar(char c) =>
        char.IsLetterOrDigit(c) || c == '-' || c == '_';
}
