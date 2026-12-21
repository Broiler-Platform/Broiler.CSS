using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace Broiler.CSS.Dom;

// Shorthand expansion: fills in the longhands a shorthand stands for, on a map of property names
// and values, and leaves a longhand that is already there as it is.
public sealed partial class CssStyleEngine
{
    // ---- Shorthand expansion ----------------------------------------------

    /// <summary>
    /// Public entry point to the CSS shorthand-expansion pass. Given a property map, fills in
    /// longhand properties for any shorthands present (font, margin/padding/border families, the
    /// CSS-logical box shorthands, inset, background, and outline). Additive and idempotent: it
    /// never removes the shorthand key and never overwrites a longhand that is already present.
    /// This is the single canonical implementation — <c>Broiler.HtmlBridge</c> routes its
    /// computed/declared style maps through it instead of a bridge-private copy that could drift
    /// (HtmlBridge DOM/CSS promotion roadmap, Phase 2).
    /// </summary>
    public static void ExpandShorthands(IDictionary<string, string> declarations) =>
        ExpandCssShorthands(declarations);

    private static void ExpandCssShorthands(IDictionary<string, string> computed)
    {
        if (computed.TryGetValue("font", out var fontVal))
            ExpandFontShorthand(computed, fontVal);

        if (computed.TryGetValue("margin", out var marginVal))
            ExpandBoxShorthand(computed, marginVal, "margin-top", "margin-right", "margin-bottom", "margin-left");

        if (computed.TryGetValue("padding", out var paddingVal))
            ExpandBoxShorthand(computed, paddingVal, "padding-top", "padding-right", "padding-bottom", "padding-left");

        if (computed.TryGetValue("border-width", out var bwVal))
            ExpandBoxShorthand(computed, bwVal, "border-top-width", "border-right-width", "border-bottom-width", "border-left-width");

        if (computed.TryGetValue("border-style", out var bsVal))
            ExpandBoxShorthand(computed, bsVal, "border-top-style", "border-right-style", "border-bottom-style", "border-left-style");

        if (computed.TryGetValue("border-color", out var bcVal))
            ExpandBoxShorthand(computed, bcVal, "border-top-color", "border-right-color", "border-bottom-color", "border-left-color");

        if (computed.TryGetValue("border", out var borderVal))
            ExpandBorderShorthand(computed, borderVal);

        if (computed.TryGetValue("outline", out var outlineVal))
            ExpandOutlineShorthand(computed, outlineVal);

        if (computed.TryGetValue("border-left", out var borderLeftVal))
            ExpandBorderSideShorthand(computed, borderLeftVal, "left");
        if (computed.TryGetValue("border-top", out var borderTopVal))
            ExpandBorderSideShorthand(computed, borderTopVal, "top");
        if (computed.TryGetValue("border-right", out var borderRightVal))
            ExpandBorderSideShorthand(computed, borderRightVal, "right");
        if (computed.TryGetValue("border-bottom", out var borderBottomVal))
            ExpandBorderSideShorthand(computed, borderBottomVal, "bottom");

        if (computed.TryGetValue("border-inline", out var biVal))
        {
            if (!computed.ContainsKey("border-left")) computed["border-left"] = biVal;
            if (!computed.ContainsKey("border-right")) computed["border-right"] = biVal;
            ExpandBorderSideShorthand(computed, biVal, "left");
            ExpandBorderSideShorthand(computed, biVal, "right");
        }

        if (computed.TryGetValue("border-block", out var bbVal))
        {
            if (!computed.ContainsKey("border-top")) computed["border-top"] = bbVal;
            if (!computed.ContainsKey("border-bottom")) computed["border-bottom"] = bbVal;
            ExpandBorderSideShorthand(computed, bbVal, "top");
            ExpandBorderSideShorthand(computed, bbVal, "bottom");
        }

        if (computed.TryGetValue("margin-block", out var mbVal))
        {
            var parts = SplitCssValues(mbVal);
            if (parts.Length >= 1)
            {
                if (!computed.ContainsKey("margin-top")) computed["margin-top"] = parts[0];
                if (!computed.ContainsKey("margin-bottom")) computed["margin-bottom"] = parts.Length > 1 ? parts[1] : parts[0];
            }
        }

        if (computed.TryGetValue("margin-inline", out var miVal))
        {
            var parts = SplitCssValues(miVal);
            if (parts.Length >= 1)
            {
                if (!computed.ContainsKey("margin-left")) computed["margin-left"] = parts[0];
                if (!computed.ContainsKey("margin-right")) computed["margin-right"] = parts.Length > 1 ? parts[1] : parts[0];
            }
        }

        if (computed.TryGetValue("padding-block", out var pbVal))
        {
            var parts = SplitCssValues(pbVal);
            if (parts.Length >= 1)
            {
                if (!computed.ContainsKey("padding-top")) computed["padding-top"] = parts[0];
                if (!computed.ContainsKey("padding-bottom")) computed["padding-bottom"] = parts.Length > 1 ? parts[1] : parts[0];
            }
        }

        if (computed.TryGetValue("padding-inline", out var piVal))
        {
            var parts = SplitCssValues(piVal);
            if (parts.Length >= 1)
            {
                if (!computed.ContainsKey("padding-left")) computed["padding-left"] = parts[0];
                if (!computed.ContainsKey("padding-right")) computed["padding-right"] = parts.Length > 1 ? parts[1] : parts[0];
            }
        }

        if (computed.TryGetValue("inset", out var insetVal))
        {
            var insetParts = SplitCssValues(insetVal);
            if (insetParts.Length > 0)
            {
                string iTop = insetParts[0];
                string iRight = insetParts.Length > 1 ? insetParts[1] : iTop;
                string iBottom = insetParts.Length > 2 ? insetParts[2] : iTop;
                string iLeft = insetParts.Length > 3 ? insetParts[3] : iRight;

                if (!computed.ContainsKey("top")) computed["top"] = iTop;
                if (!computed.ContainsKey("right")) computed["right"] = iRight;
                if (!computed.ContainsKey("bottom")) computed["bottom"] = iBottom;
                if (!computed.ContainsKey("left")) computed["left"] = iLeft;
            }
        }

        if (computed.TryGetValue("background", out var bgVal))
            ExpandBackgroundShorthand(computed, bgVal);
    }

    private static void ExpandFontShorthand(IDictionary<string, string> computed, string value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return;

        var whole = value.Trim().ToLowerInvariant();
        if (whole is "inherit" or "initial" or "unset" or "revert" or "revert-layer")
        {
            if (!computed.ContainsKey("font-style")) computed["font-style"] = whole;
            if (!computed.ContainsKey("font-variant")) computed["font-variant"] = whole;
            if (!computed.ContainsKey("font-weight")) computed["font-weight"] = whole;
            if (!computed.ContainsKey("font-size")) computed["font-size"] = whole;
            if (!computed.ContainsKey("line-height")) computed["line-height"] = whole;
            if (!computed.ContainsKey("font-family")) computed["font-family"] = whole;
            return;
        }

        var tokens = SplitCssValues(value);
        if (tokens.Length == 0)
            return;

        // The `<size> [ / <line-height> ]?` component may carry white space around
        // the slash (`50px / 1`, `50px /1`, `50px/ 1`). SplitCssValues then yields
        // the slash as its own token (or glued to only one side), which the size
        // classifier below cannot recognise — it would treat `50px` as a size with
        // no line-height and fold `/ 1 <family>` into the font-family, dropping the
        // real family. Glue the slash back onto the size token so the canonical
        // `size/line-height` form reaches the classifier regardless of spacing. A
        // bare `/` token is unambiguous here: an unquoted family cannot contain one,
        // and a quoted family is a single token from SplitCssValues.
        tokens = NormalizeFontSlashTokens(tokens);

        string fontStyle = "normal";
        string fontVariant = "normal";
        string fontWeight = "normal";
        string? fontSize = null;
        string? lineHeight = null;
        int fontSizeIndex = -1;

        for (int i = 0; i < tokens.Length; i++)
        {
            var token = tokens[i];
            var lower = token.ToLowerInvariant();

            // CSS Fonts `font` shorthand grammar:
            //   [ <style> || <variant> || <weight> ]? <size> [ / <line-height> ]? <family>
            // Any style/variant/weight keywords always PRECEDE the font-size, so
            // classify them FIRST. Otherwise a bare numeric weight (100..900) is
            // mistaken for a unitless font-size length — the value that gates
            // WPT floats-143 (`font:900 2em/1`), background-root-006
            // (`font:900 1.75em`) and c527-font-10 (`font:italic small-caps 100
            // 150%/300%`): the weight was consumed as `font-size:900`/`100`,
            // producing gigantic text. A unitless number before the size can
            // only be a weight.
            if (lower is "normal" or "italic" or "oblique")
            {
                fontStyle = lower;
                continue;
            }
            if (lower == "small-caps")
            {
                fontVariant = lower;
                continue;
            }
            if (lower is "bold" or "bolder" or "lighter" or "100" or "200" or "300" or "400" or "500" or "600" or "700" or "800" or "900")
            {
                fontWeight = lower;
                continue;
            }

            if (TryParseFontSizeAndLineHeight(lower, token, out var parsedFontSize, out var parsedLineHeight))
            {
                fontSize = parsedFontSize;
                lineHeight = parsedLineHeight;
                fontSizeIndex = i;
                break;
            }
        }

        if (fontSizeIndex < 0 || fontSizeIndex >= tokens.Length - 1 || string.IsNullOrWhiteSpace(fontSize))
            return;

        var fontFamily = string.Join(" ", tokens[(fontSizeIndex + 1)..]).Trim();
        if (string.IsNullOrWhiteSpace(fontFamily))
            return;

        bool hasNonEmptyFamily = fontFamily
            .Split(',', StringSplitOptions.TrimEntries)
            .Any(part => !string.IsNullOrWhiteSpace(part.Trim('"', '\'', ' ')));
        if (!hasNonEmptyFamily)
            return;

        if (!computed.ContainsKey("font-style")) computed["font-style"] = fontStyle;
        if (!computed.ContainsKey("font-variant")) computed["font-variant"] = fontVariant;
        if (!computed.ContainsKey("font-weight")) computed["font-weight"] = fontWeight;
        if (!computed.ContainsKey("font-size")) computed["font-size"] = fontSize;
        var resolvedLineHeight = !string.IsNullOrWhiteSpace(lineHeight) ? lineHeight : "normal";
        if (!computed.ContainsKey("line-height")) computed["line-height"] = resolvedLineHeight;
        if (!computed.ContainsKey("font-family")) computed["font-family"] = fontFamily;
    }

    /// <summary>
    /// Collapses white space around the <c>size / line-height</c> slash in a
    /// tokenized <c>font</c> shorthand so the size/line-height pair is a single
    /// token. Handles the slash split off as its own token (<c>50px / 1</c>),
    /// glued to the size (<c>50px/ 1</c>), or glued to the line-height
    /// (<c>50px /1</c>). Tokens that already contain the slash (<c>50px/1</c>)
    /// pass through unchanged.
    /// </summary>
    private static string[] NormalizeFontSlashTokens(string[] tokens)
    {
        if (Array.TrueForAll(tokens, t => t.IndexOf('/', StringComparison.Ordinal) < 0))
            return tokens;

        var result = new List<string>(tokens.Length);
        for (int i = 0; i < tokens.Length; i++)
        {
            string t = tokens[i];

            if (t == "/")
            {
                // `size / line-height` — glue onto the preceding size token and
                // absorb the following line-height token.
                if (result.Count > 0)
                {
                    string next = i + 1 < tokens.Length ? tokens[i + 1] : string.Empty;
                    result[^1] = result[^1] + "/" + next;
                    if (i + 1 < tokens.Length) i++;
                    continue;
                }
            }
            else if (t.StartsWith('/') && result.Count > 0)
            {
                // `size /line-height` — the slash+line-height glued together.
                result[^1] = result[^1] + t;
                continue;
            }
            else if (t.EndsWith('/') && i + 1 < tokens.Length)
            {
                // `size/ line-height` — the size+slash glued together.
                result.Add(t + tokens[i + 1]);
                i++;
                continue;
            }

            result.Add(t);
        }

        return [.. result];
    }

    private static bool TryParseFontSizeAndLineHeight(string lowerToken, string originalToken, out string fontSize, out string lineHeight)
    {
        fontSize = string.Empty;
        lineHeight = string.Empty;

        string sizeToken = lowerToken;
        string? lineHeightToken = null;
        int slashIndex = lowerToken.IndexOf('/', StringComparison.Ordinal);
        if (slashIndex >= 0)
        {
            sizeToken = lowerToken[..slashIndex];
            lineHeightToken = originalToken[(slashIndex + 1)..];
        }

        if (!IsFontSizeToken(sizeToken))
            return false;

        if (lineHeightToken != null)
        {
            var trimmedLineHeight = lineHeightToken.Trim();
            if (!IsFontLineHeightToken(trimmedLineHeight))
                return false;
            lineHeight = trimmedLineHeight;
        }

        fontSize = originalToken;
        if (slashIndex >= 0)
            fontSize = originalToken[..slashIndex];

        return true;
    }

    private static bool IsFontSizeToken(string token) =>
        token is "xx-small" or "x-small" or "small" or "medium" or "large" or "x-large" or "xx-large" or "larger" or "smaller"
        || IsLengthOrPercentage(token);

    private static bool IsFontLineHeightToken(string token) =>
        token.Equals("normal", StringComparison.OrdinalIgnoreCase)
        || IsLengthOrPercentage(token)
        || double.TryParse(token, NumberStyles.Float, CultureInfo.InvariantCulture, out _);

    private static void ExpandBoxShorthand(IDictionary<string, string> computed, string value,
        string topProp, string rightProp, string bottomProp, string leftProp)
    {
        var parts = SplitCssValues(value);
        if (parts.Length == 0) return;

        var (top, right, bottom, left) = CssBoxShorthand.SelectTrbl(parts);

        if (!computed.ContainsKey(topProp)) computed[topProp] = top;
        if (!computed.ContainsKey(rightProp)) computed[rightProp] = right;
        if (!computed.ContainsKey(bottomProp)) computed[bottomProp] = bottom;
        if (!computed.ContainsKey(leftProp)) computed[leftProp] = left;
    }

    /// <summary>
    /// Splits a <c>border</c> / <c>border-&lt;side&gt;</c> shorthand value into its three
    /// components, resolving any the declaration omits to the value the shorthand resets it to.
    /// </summary>
    /// <remarks>
    /// CSS Backgrounds 3 §4.4: a border shorthand sets <em>all</em> of its longhands, so an
    /// omitted component takes its initial value rather than keeping whatever an earlier
    /// declaration left there. That is what makes <c>border: solid 1em black; border-top: 0</c>
    /// erase the top border entirely — Acid2's nose is written that way, and keeping the 1em
    /// black top border drew a bar straight across the face. The used width of a
    /// <c>none</c>/<c>hidden</c> border is 0 whatever width is specified, so an omitted width
    /// projects as <c>0px</c> there and as the <c>medium</c> initial elsewhere.
    /// </remarks>
    private static (string Width, string Style, string Color) ResolveBorderComponents(string value)
    {
        string? width = null, style = null, color = null;

        foreach (var part in SplitCssValues(value))
        {
            var lower = part.ToLowerInvariant();
            if (lower is "none" or "hidden" or "dotted" or "dashed" or "solid"
                or "double" or "groove" or "ridge" or "inset" or "outset")
            {
                style ??= part;
            }
            else if (lower is "thin" or "medium" or "thick" || IsLengthOrPercentage(lower))
            {
                width ??= part;
            }
            else
            {
                color ??= part;
            }
        }

        style ??= "none";
        width ??= style.Trim().ToLowerInvariant() is "none" or "hidden" ? "0px" : "medium";
        // The engine projects border-*-color's initial `currentcolor` as the computed initial
        // colour, so take it from the same table rather than emitting the keyword — a consumer
        // reading the cascaded map gets one spelling either way it was omitted.
        color ??= CssInitialValues.GetValueOrDefault("border-top-color") ?? "currentcolor";
        return (width, style, color);
    }

    private static void ExpandBorderShorthand(IDictionary<string, string> computed, string value)
    {
        var whole = value.Trim().ToLowerInvariant();
        if (whole is "inherit" or "initial" or "unset" or "revert" or "revert-layer")
        {
            if (!computed.ContainsKey("border-width")) computed["border-width"] = whole;
            if (!computed.ContainsKey("border-style")) computed["border-style"] = whole;
            if (!computed.ContainsKey("border-color")) computed["border-color"] = whole;
            ExpandBoxShorthand(computed, whole, "border-top-width", "border-right-width", "border-bottom-width", "border-left-width");
            ExpandBoxShorthand(computed, whole, "border-top-style", "border-right-style", "border-bottom-style", "border-left-style");
            ExpandBoxShorthand(computed, whole, "border-top-color", "border-right-color", "border-bottom-color", "border-left-color");
            return;
        }

        var (width, style, color) = ResolveBorderComponents(value);

        if (!computed.ContainsKey("border-width")) computed["border-width"] = width;
        if (!computed.ContainsKey("border-style")) computed["border-style"] = style;
        if (!computed.ContainsKey("border-color")) computed["border-color"] = color;

        ExpandBoxShorthand(computed, width, "border-top-width", "border-right-width", "border-bottom-width", "border-left-width");
        ExpandBoxShorthand(computed, style, "border-top-style", "border-right-style", "border-bottom-style", "border-left-style");
        ExpandBoxShorthand(computed, color, "border-top-color", "border-right-color", "border-bottom-color", "border-left-color");
    }

    /// <summary>
    /// CSS UI §2: expands the <c>outline</c> shorthand
    /// (<c>&lt;outline-width&gt; || &lt;outline-style&gt; || &lt;outline-color&gt;</c>)
    /// into its longhands. The <c>auto</c> style keyword (focus-ring) is accepted.
    /// </summary>
    private static void ExpandOutlineShorthand(IDictionary<string, string> computed, string value)
    {
        var whole = value.Trim().ToLowerInvariant();
        if (whole is "inherit" or "initial" or "unset" or "revert" or "revert-layer")
        {
            if (!computed.ContainsKey("outline-width")) computed["outline-width"] = whole;
            if (!computed.ContainsKey("outline-style")) computed["outline-style"] = whole;
            if (!computed.ContainsKey("outline-color")) computed["outline-color"] = whole;
            return;
        }

        var parts = SplitCssValues(value);
        string? width = null, style = null, color = null;

        foreach (var part in parts)
        {
            var lower = part.ToLowerInvariant();
            if (lower is "none" or "hidden" or "dotted" or "dashed" or "solid"
                or "double" or "groove" or "ridge" or "inset" or "outset" or "auto")
                style ??= part;
            else if (lower is "thin" or "medium" or "thick" || IsLengthOrPercentage(lower))
                width ??= part;
            else
                color ??= part;
        }

        if (width != null && !computed.ContainsKey("outline-width")) computed["outline-width"] = width;
        if (style != null && !computed.ContainsKey("outline-style")) computed["outline-style"] = style;
        if (color != null && !computed.ContainsKey("outline-color")) computed["outline-color"] = color;
    }

    private static void ExpandBorderSideShorthand(IDictionary<string, string> computed, string value, string side)
    {
        var whole = value.Trim().ToLowerInvariant();
        if (whole is "inherit" or "initial" or "unset" or "revert" or "revert-layer")
        {
            if (!computed.ContainsKey($"border-{side}-width"))
                computed[$"border-{side}-width"] = whole;
            if (!computed.ContainsKey($"border-{side}-style"))
                computed[$"border-{side}-style"] = whole;
            if (!computed.ContainsKey($"border-{side}-color"))
                computed[$"border-{side}-color"] = whole;
            return;
        }

        var (width, style, color) = ResolveBorderComponents(value);

        if (!computed.ContainsKey($"border-{side}-width"))
            computed[$"border-{side}-width"] = width;
        if (!computed.ContainsKey($"border-{side}-style"))
            computed[$"border-{side}-style"] = style;
        if (!computed.ContainsKey($"border-{side}-color"))
            computed[$"border-{side}-color"] = color;
    }

    // CSS Backgrounds 3 §3.10: the `background` shorthand accepts multiple
    // comma-separated layers. Each layer carries its own image/position/size/
    // repeat/attachment/origin/clip; only the final layer may carry the
    // (single, non-layered) background-color. The renderer's paint walker reads
    // these longhands back as top-level comma-separated lists (one value per
    // layer), so the expansion MUST preserve every layer and emit clean
    // comma-joined values — dropping layers or leaving a trailing comma
    // corrupts background-image and silently discards layers downstream.
    // The longhands the `background` shorthand sets (CSS Backgrounds 3 §3.10). background-blend-mode
    // is deliberately excluded — it is not a `background` sub-property.
    private static readonly string[] BackgroundLonghandProperties =
    [
        "background-color", "background-image", "background-repeat", "background-attachment",
        "background-position", "background-size", "background-origin", "background-clip",
    ];

    private static void ExpandBackgroundShorthand(IDictionary<string, string> computed, string value)
    {
        // CSS Cascade §7.3: a CSS-wide keyword as the sole shorthand value sets every longhand it
        // controls to that keyword — e.g. `background: inherit` means `background-color: inherit`,
        // `background-image: inherit`, … . The per-layer parser below would otherwise skip the
        // keyword (see the `inherit`/`auto` branch) and leave background-color at its initial
        // `transparent`, so an author `background: inherit` never inherited the parent's colour.
        // Kept verbatim like a longhand CSS-wide keyword; the renderer resolves it against the parent.
        var whole = value.Trim().ToLowerInvariant();
        if (whole is "inherit" or "initial" or "unset" or "revert" or "revert-layer")
        {
            foreach (var longhand in BackgroundLonghandProperties)
                if (!computed.ContainsKey(longhand))
                    computed[longhand] = whole;
            return;
        }

        var layers = SplitOnTopLevelCommas(value);
        if (layers.Count == 0)
            return;

        var images = new List<string>();
        var repeats = new List<string>();
        var attachments = new List<string>();
        var positions = new List<string>();
        var sizes = new List<string>();
        var origins = new List<string>();
        var clips = new List<string>();
        string? color = null;

        for (int layerIndex = 0; layerIndex < layers.Count; layerIndex++)
        {
            bool isFinalLayer = layerIndex == layers.Count - 1;

            string? image = null;
            string? repeat = null;
            string? attachment = null;
            string? origin = null;
            string? clip = null;
            var positionParts = new List<string>();
            var sizeParts = new List<string>();
            bool inSizeSection = false;

            foreach (var token in SplitCssValues(layers[layerIndex]))
            {
                var lower = token.ToLowerInvariant();

                // '/' switches the remainder of the layer to size values.
                if (lower == "/")
                {
                    inSizeSection = true;
                    continue;
                }

                if (inSizeSection)
                {
                    if (lower is "auto" or "cover" or "contain" || IsLengthOrPercentage(lower))
                    {
                        sizeParts.Add(lower);
                        continue;
                    }
                    inSizeSection = false;
                }

                if (lower.StartsWith("url(") || IsGradientFunction(lower))
                {
                    image ??= token;
                    continue;
                }

                if (lower == "none")
                {
                    image ??= "none";
                    continue;
                }

                if (lower is "scroll" or "fixed" or "local")
                {
                    attachment ??= lower;
                    continue;
                }

                // First <box> value is background-origin, second is background-clip.
                if (lower is "content-box" or "padding-box" or "border-box" or "border-area")
                {
                    if (origin == null)
                        origin = lower;
                    else
                        clip ??= lower;
                    continue;
                }

                if (lower is "repeat" or "repeat-x" or "repeat-y" or "no-repeat" or "space" or "round")
                {
                    repeat ??= lower;
                    continue;
                }

                if (lower is "left" or "right" or "top" or "bottom" or "center")
                {
                    positionParts.Add(lower);
                    continue;
                }

                if (IsLengthOrPercentage(lower))
                {
                    positionParts.Add(token);
                    continue;
                }

                if (lower is "inherit" or "auto")
                    continue;

                // background-color is single-valued and only legal in the final layer.
                if (isFinalLayer)
                    color ??= token;
            }

            images.Add(image ?? "none");
            repeats.Add(repeat ?? "repeat");
            attachments.Add(attachment ?? "scroll");
            positions.Add(positionParts.Count > 0 ? string.Join(" ", positionParts) : "0% 0%");
            sizes.Add(sizeParts.Count > 0 ? string.Join(" ", sizeParts) : "auto");
            origins.Add(origin ?? "padding-box");
            // CSS Backgrounds 3 §3.10: a single <box> value sets both origin and clip.
            clips.Add(clip ?? origin ?? "border-box");
        }

        if (!computed.ContainsKey("background-color"))
            computed["background-color"] = color ?? "transparent";
        if (!computed.ContainsKey("background-image"))
            computed["background-image"] = string.Join(", ", images);
        if (!computed.ContainsKey("background-repeat"))
            computed["background-repeat"] = string.Join(", ", repeats);
        if (!computed.ContainsKey("background-attachment"))
            computed["background-attachment"] = string.Join(", ", attachments);
        if (!computed.ContainsKey("background-position"))
            computed["background-position"] = string.Join(", ", positions);
        if (!computed.ContainsKey("background-size"))
            computed["background-size"] = string.Join(", ", sizes);
        if (!computed.ContainsKey("background-origin"))
            computed["background-origin"] = string.Join(", ", origins);
        if (!computed.ContainsKey("background-clip"))
            computed["background-clip"] = string.Join(", ", clips);
    }

    private static bool IsGradientFunction(string lowerToken) =>
        lowerToken.StartsWith("linear-gradient(") ||
        lowerToken.StartsWith("radial-gradient(") ||
        lowerToken.StartsWith("conic-gradient(") ||
        lowerToken.StartsWith("repeating-linear-gradient(") ||
        lowerToken.StartsWith("repeating-radial-gradient(") ||
        lowerToken.StartsWith("repeating-conic-gradient(");

    /// <summary>
    /// Splits a CSS value on top-level commas (those outside any parenthesised
    /// group), preserving commas nested inside functions such as
    /// <c>rgba(…)</c> or <c>linear-gradient(…)</c>. Empty segments are dropped so
    /// a stray trailing comma never yields a phantom layer.
    /// </summary>
    private static List<string> SplitOnTopLevelCommas(string value)
    {
        var parts = new List<string>();
        if (string.IsNullOrWhiteSpace(value))
            return parts;

        var sb = new StringBuilder(value.Length);
        int depth = 0;
        foreach (char c in value)
        {
            if (c == '(') depth++;
            else if (c == ')' && depth > 0) depth--;

            if (c == ',' && depth == 0)
            {
                var segment = sb.ToString().Trim();
                if (segment.Length > 0)
                    parts.Add(segment);
                sb.Clear();
            }
            else
            {
                sb.Append(c);
            }
        }

        var last = sb.ToString().Trim();
        if (last.Length > 0)
            parts.Add(last);

        return parts;
    }

    private static string[] SplitCssValues(string value)
    {
        var parts = new List<string>();
        var sb = new StringBuilder();
        int depth = 0;
        foreach (char c in value)
        {
            if (c == '(') depth++;
            else if (c == ')' && depth > 0) depth--;

            if (char.IsWhiteSpace(c) && depth == 0 && sb.Length > 0)
            {
                parts.Add(sb.ToString());
                sb.Clear();
            }
            else if (!char.IsWhiteSpace(c) || depth > 0)
            {
                sb.Append(c);
            }
        }
        if (sb.Length > 0) parts.Add(sb.ToString());
        return [.. parts];
    }
}
