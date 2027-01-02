using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace Broiler.CSS.Dom;

// Shorthand expansion: fills in the longhands a shorthand stands for, on a map of property names
// and values, and leaves a longhand that is already there as it is.
internal static class CssShorthands
{
    // ---- Shorthand expansion ----------------------------------------------

    /// <inheritdoc cref="CssStyleEngine.ExpandShorthands"/>
    internal static void ExpandShorthands(IDictionary<string, string> declarations)
    {
        if (!declarations.Values.Any(IsImportant))
        {
            ExpandCssShorthands(declarations);
            return;
        }

        // ExpandCssShorthands would split a priority with the value. So the important declarations are expanded without it,
        // and apart from the normal ones, whose longhands do not get it.
        var important = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var normal = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (name, value) in declarations)
        {
            if (IsImportant(value))
                important[name] = CssPriority.Strip(value);
            else
                normal[name] = value;
        }

        ExpandCssShorthands(important);
        ExpandCssShorthands(normal);

        // The first to add a longhand wins.
        foreach (var (name, value) in important)
            declarations.TryAdd(name, CssPriority.Apply(value, "important"));
        foreach (var (name, value) in normal)
            declarations.TryAdd(name, value);

        static bool IsImportant(string value) => CssPriority.Parse(value).Length > 0;
    }

    /// <summary>
    /// Adds the longhands of the shorthands in <paramref name="computed"/> to it. Its values have no priority.
    /// </summary>
    internal static void ExpandCssShorthands(IDictionary<string, string> computed)
    {
        ExpandPhysicalShorthands(computed);
        ExpandLogicalShorthands(computed);
    }

    internal static void ExpandPhysicalShorthands(IDictionary<string, string> computed)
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

        if (computed.TryGetValue("inset", out var insetVal))
            ExpandBoxShorthand(computed, insetVal, "top", "right", "bottom", "left");

        if (computed.TryGetValue("overflow", out var overflowVal))
            ExpandPairShorthand(computed, overflowVal, "overflow-x", "overflow-y");

        if (computed.TryGetValue("overscroll-behavior", out var overscrollVal))
            ExpandPairShorthand(computed, overscrollVal, "overscroll-behavior-x", "overscroll-behavior-y");

        if (computed.TryGetValue("place-content", out var placeContentVal))
            ExpandPlaceShorthand(computed, placeContentVal, "align-content", "justify-content", besideBaseline: "start");

        if (computed.TryGetValue("place-items", out var placeItemsVal))
            ExpandPlaceShorthand(computed, placeItemsVal, "align-items", "justify-items");

        if (computed.TryGetValue("place-self", out var placeSelfVal))
            ExpandPlaceShorthand(computed, placeSelfVal, "align-self", "justify-self");

        if (computed.TryGetValue("background", out var bgVal))
            ExpandBackgroundShorthand(computed, bgVal);

        if (computed.TryGetValue(ListStyle, out var listStyleVal))
            ExpandListStyleShorthand(computed, listStyleVal);

        if (computed.TryGetValue("container", out var containerVal))
            ExpandContainerShorthand(computed, containerVal);

        if (computed.TryGetValue("animation", out var animationVal))
            ExpandListShorthand(computed, animationVal, AnimationLonghands, AnimationResets);

        if (computed.TryGetValue("transition", out var transitionVal))
            ExpandListShorthand(computed, transitionVal, TransitionLonghands);
    }

    /// <summary>
    /// Adds the longhands of the flow-relative shorthands in <paramref name="computed"/>, which are flow-relative
    /// themselves: a map does not say which side of an element they are for.
    /// </summary>
    private static void ExpandLogicalShorthands(IDictionary<string, string> computed)
    {
        // A map has no order, so the shorthand for fewer longhands wins over one that includes it.
        foreach (var (value, longhands) in CssPropertyMaps.SnapshotWhere(computed, static (name, _) => CssFlow.LonghandsOf(name) is not null)
            .Select(static entry => (entry.Value, Longhands: CssFlow.LonghandsOf(entry.Key)!))
            .OrderBy(static entry => entry.Longhands.Length))
        {
            if (longhands.Length == 2)
            {
                ExpandPairShorthand(computed, value, longhands[0], longhands[1]);
                continue;
            }

            var (width, style, color) = ResolveBorderComponents(value);
            for (var side = 0; side < longhands.Length; side += 3)
            {
                computed.TryAdd(longhands[side], width);
                computed.TryAdd(longhands[side + 1], style);
                computed.TryAdd(longhands[side + 2], color);
            }
        }
    }

    /// <summary>
    /// CSS Cascade §7.3: a CSS-wide keyword that is the whole value of a shorthand is the value of each
    /// of its <paramref name="longhands"/>. False when <paramref name="value"/> is anything else.
    /// </summary>
    private static bool TryExpandCssWideKeyword(
        IDictionary<string, string> computed, string value, params ReadOnlySpan<string> longhands)
    {
        if (!CssKeywords.IsCssWideKeyword(value))
            return false;

        var keyword = value.Trim().ToLowerInvariant();
        foreach (var longhand in longhands)
            computed.TryAdd(longhand, keyword);
        return true;
    }

    private static void ExpandFontShorthand(IDictionary<string, string> computed, string value)
    {
        if (string.IsNullOrWhiteSpace(value) || TryExpandCssWideKeyword(computed, value,
                "font-style", "font-variant", "font-weight", "font-size", "line-height", "font-family"))
            return;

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

        computed.TryAdd("font-style", fontStyle);
        computed.TryAdd("font-variant", fontVariant);
        computed.TryAdd("font-weight", fontWeight);
        computed.TryAdd("font-size", fontSize);
        var resolvedLineHeight = !string.IsNullOrWhiteSpace(lineHeight) ? lineHeight : "normal";
        computed.TryAdd("line-height", resolvedLineHeight);
        computed.TryAdd("font-family", fontFamily);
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
        CssFontSizes.KeywordFontSizes.ContainsKey(token) || token is "larger" or "smaller" || CssLengthParser.IsValidLength(token);

    private static bool IsFontLineHeightToken(string token) =>
        token.Equals("normal", StringComparison.OrdinalIgnoreCase)
        || CssLengthParser.IsValidLength(token)
        || double.TryParse(token, NumberStyles.Float, CultureInfo.InvariantCulture, out _)
        || CssValueParser.TryCalculate(token, out _);

    private static void ExpandBoxShorthand(IDictionary<string, string> computed, string value,
        string topProp, string rightProp, string bottomProp, string leftProp)
    {
        // The cascade usually supplies all four longhands before this expansion pass.
        if (computed.ContainsKey(topProp) && computed.ContainsKey(rightProp) &&
            computed.ContainsKey(bottomProp) && computed.ContainsKey(leftProp))
            return;

        var parts = SplitCssValues(value);
        if (parts.Length == 0) return;

        var (top, right, bottom, left) = CssBoxShorthand.SelectTrbl(parts);

        computed.TryAdd(topProp, top);
        computed.TryAdd(rightProp, right);
        computed.TryAdd(bottomProp, bottom);
        computed.TryAdd(leftProp, left);
    }

    /// <summary>The two ends of an axis, or the two axes. A single value stands for both.</summary>
    private static void ExpandPairShorthand(IDictionary<string, string> computed, string value, string first, string second)
    {
        // The cascade has usually set them already.
        if (computed.ContainsKey(first) && computed.ContainsKey(second)) return;

        var parts = SplitCssValues(value);
        if (parts.Length == 0) return;

        computed.TryAdd(first, parts[0]);
        computed.TryAdd(second, parts.Length > 1 ? parts[1] : parts[0]);
    }

    /// <summary>
    /// CSS Box Alignment 3: an alignment for the block axis, which <paramref name="align"/> gets, and then one for the
    /// inline axis, which <paramref name="justify"/> gets. A single one stands for both, unless it is a baseline and
    /// <paramref name="justify"/> takes none: that gets <paramref name="besideBaseline"/> then.
    /// </summary>
    private static void ExpandPlaceShorthand(
        IDictionary<string, string> computed, string value, string align, string justify, string? besideBaseline = null)
    {
        // The cascade has usually set them already.
        if (computed.ContainsKey(align) && computed.ContainsKey(justify)) return;

        var parts = SplitCssValues(value);
        if (parts.Length == 0) return;

        // The first word tells whether the next one belongs to it, as in `first baseline` and `safe center`.
        var word = parts[0].ToLowerInvariant();
        var length = word is "first" or "last" or "safe" or "unsafe" ? Math.Min(2, parts.Length) : 1;
        var first = string.Join(' ', parts[..length]);
        var second = parts.Length > length ? string.Join(' ', parts[length..])
            : word is "first" or "last" or "baseline" ? besideBaseline ?? first
            : first;

        computed.TryAdd(align, first);
        computed.TryAdd(justify, second);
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
    /// projects as <c>0px</c> there and as the <c>medium</c> initial elsewhere: with 0,
    /// <c>border: solid lime</c> would draw nothing (WPT css/CSS2/box-display/root-canvas-001).
    /// </remarks>
    private static (string Width, string Style, string Color) ResolveBorderComponents(string value)
    {
        // A CSS-wide keyword is the value of each component.
        if (CssKeywords.IsCssWideKeyword(value))
        {
            var keyword = value.Trim().ToLowerInvariant();
            return (keyword, keyword, keyword);
        }

        string? width = null, style = null, color = null;

        foreach (var part in SplitCssValues(value))
        {
            var lower = part.ToLowerInvariant();
            if (lower is "none" or "hidden" or "dotted" or "dashed" or "solid"
                or "double" or "groove" or "ridge" or "inset" or "outset")
            {
                style ??= part;
            }
            else if (lower is "thin" or "medium" or "thick" || CssLengthParser.IsValidLength(lower))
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
        color ??= CssPropertyDefaults.CssInitialValues["border-top-color"];
        return (width, style, color);
    }

    private static readonly string[] BorderLonghands =
    [
        "border-width", "border-style", "border-color",
        "border-top-width", "border-right-width", "border-bottom-width", "border-left-width",
        "border-top-style", "border-right-style", "border-bottom-style", "border-left-style",
        "border-top-color", "border-right-color", "border-bottom-color", "border-left-color",
    ];

    private static void ExpandBorderShorthand(IDictionary<string, string> computed, string value)
    {
        // The cascade has usually set them already.
        if (Array.TrueForAll(BorderLonghands, computed.ContainsKey))
            return;

        var (width, style, color) = ResolveBorderComponents(value);

        computed.TryAdd("border-width", width);
        computed.TryAdd("border-style", style);
        computed.TryAdd("border-color", color);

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
        if (TryExpandCssWideKeyword(computed, value, "outline-width", "outline-style", "outline-color"))
            return;

        var parts = SplitCssValues(value);
        string? width = null, style = null, color = null;

        foreach (var part in parts)
        {
            var lower = part.ToLowerInvariant();
            if (lower is "none" or "hidden" or "dotted" or "dashed" or "solid"
                or "double" or "groove" or "ridge" or "inset" or "outset" or "auto")
                style ??= part;
            else if (lower is "thin" or "medium" or "thick" || CssLengthParser.IsValidLength(lower))
                width ??= part;
            else
                color ??= part;
        }

        if (width != null) computed.TryAdd("outline-width", width);
        if (style != null) computed.TryAdd("outline-style", style);
        if (color != null) computed.TryAdd("outline-color", color);
    }

    private static void ExpandBorderSideShorthand(IDictionary<string, string> computed, string value, string side)
    {
        var (width, style, color) = ResolveBorderComponents(value);

        computed.TryAdd($"border-{side}-width", width);
        computed.TryAdd($"border-{side}-style", style);
        computed.TryAdd($"border-{side}-color", color);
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
        if (TryExpandCssWideKeyword(computed, value, BackgroundLonghandProperties))
            return;

        var layers = CssSyntax.TopLevelParts(value, ","); // A stray comma at the end is no layer.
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

            foreach (var token in SplitCssValues(layers[layerIndex], slash: true))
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
                    if (lower is "auto" or "cover" or "contain" || CssLengthParser.IsValidLength(lower))
                    {
                        sizeParts.Add(lower);
                        continue;
                    }
                    inSizeSection = false;
                }

                if (IsImageFunction(lower))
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

                if (CssLengthParser.IsValidLength(lower))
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

        computed.TryAdd("background-color", color ?? "transparent");
        AddLayers("background-image", images);
        AddLayers("background-repeat", repeats);
        AddLayers("background-attachment", attachments);
        AddLayers("background-position", positions);
        AddLayers("background-size", sizes);
        AddLayers("background-origin", origins);
        AddLayers("background-clip", clips);

        // The cascade has usually set the longhands already, so the layers are joined only when needed.
        void AddLayers(string longhand, List<string> values)
        {
            if (!computed.ContainsKey(longhand))
                computed[longhand] = string.Join(", ", values);
        }
    }

    internal const string ListStyle = "list-style";

    /// <summary>
    /// CSS Lists 3 §list-style-property: sets the marker of a list item, its position and its image, and always all
    /// three. What the <paramref name="value"/> leaves out is initial.
    /// </summary>
    private static void ExpandListStyleShorthand(IDictionary<string, string> computed, string value)
    {
        if (TryExpandCssWideKeyword(computed, value, "list-style-type", "list-style-position", "list-style-image") ||
            SplitListStyle(value) is not var (type, position, image))
        {
            return;
        }

        computed.TryAdd("list-style-type", type);
        computed.TryAdd("list-style-position", position);
        computed.TryAdd("list-style-image", image);
    }

    /// <summary>
    /// The parts of a <c>list-style</c>, which can come in any order, or null if it is invalid. A <c>none</c> stands
    /// for the type or for the image, whichever has no other part, and by itself for both.
    /// </summary>
    private static (string Type, string Position, string Image)? SplitListStyle(string value)
    {
        string? type = null, position = null, image = null;
        var parts = SplitCssValues(value);
        var nones = 0;
        foreach (var part in parts)
        {
            if (CssKeywords.IsKeyword(part, "none"))
                nones++;
            else if (position is null && (CssKeywords.IsKeyword(part, "inside") || CssKeywords.IsKeyword(part, "outside")))
                position = part.ToLowerInvariant();
            else if (type is null && IsCounterStyle(part))
                type = CssPropertyGrammar.LowerKeywords("list-style-type", part);
            else if (image is null && part.Contains('('))
                image = part;
            else
                return null;
        }

        if (parts.Length == 0 || nones > (type is null ? 1 : 0) + (image is null ? 1 : 0))
            return null;

        return (type ?? (nones > 0 ? "none" : CssPropertyDefaults.CssInitialValues["list-style-type"]),
            position ?? CssPropertyDefaults.CssInitialValues["list-style-position"],
            image ?? CssPropertyDefaults.CssInitialValues["list-style-image"]);

        // A name can be that of an @counter-style, so any will do, even the `outside` in `inside outside`. It keeps its
        // case, and one that CSS names does not.
        static bool IsCounterStyle(string part) => part[0] is '"' or '\'' ||
            part.StartsWith("symbols(", StringComparison.OrdinalIgnoreCase) || CssContainerQuerySyntax.IsCustomIdentifier(part);
    }

    /// <summary>
    /// CSS Conditional 5 §container-shorthand: sets <c>container-name</c> and <c>container-type</c>, and
    /// always both. Otherwise a type declared earlier would survive <c>container: main</c>.
    /// </summary>
    private static void ExpandContainerShorthand(IDictionary<string, string> computed, string value)
    {
        if (TryExpandCssWideKeyword(computed, value, "container-name", "container-type"))
            return;

        var (name, type) = SplitContainerShorthand(value);
        if (name.Length == 0 || type.Length == 0)
            return;

        computed.TryAdd("container-name", name);
        computed.TryAdd("container-type", type);
    }

    /// <summary>
    /// Splits <c>&lt;'container-name'&gt; [ / &lt;'container-type'&gt; ]?</c> into its parts, which it does
    /// not check. A type that is left out is the initial one. A <c>var()</c> stays in the part it is in, so
    /// one that stands for the slash as well is taken for a name.
    /// </summary>
    private static (string Name, string Type) SplitContainerShorthand(string value)
    {
        // An escaped slash is part of a name.
        var name = CssSyntax.SplitTopLevel(value, '/').First();
        var type = name.Length < value.Length ? value[(name.Length + 1)..].Trim() : "normal";
        return (CssSyntax.TrimPreservingEscapes(name), type);
    }

    /// <summary>The longhands that <c>animation</c> sets, in the order in which each of its parts is for the first that takes it.</summary>
    private static readonly string[] AnimationLonghands =
    [
        "animation-duration", "animation-timing-function", "animation-delay", "animation-iteration-count",
        "animation-direction", "animation-fill-mode", "animation-play-state", "animation-name",
    ];

    /// <summary>The longhands that <c>animation</c> can only reset.</summary>
    private static readonly string[] AnimationResets = ["animation-timeline", "animation-range-start", "animation-range-end"];

    /// <summary>The longhands that <c>transition</c> sets, in the order in which each of its parts is for the first that takes it.</summary>
    private static readonly string[] TransitionLonghands =
    [
        "transition-duration", "transition-timing-function", "transition-delay", "transition-behavior", "transition-property",
    ];

    /// <summary>
    /// CSS Animations 1 §animation and CSS Transitions 2 §transition-shorthand-property: sets all of the <paramref name="longhands"/>,
    /// each to a list with a value for every item of <paramref name="value"/>, and the <paramref name="resets"/>, which it cannot set,
    /// to their initial value. What an item leaves out is initial, too.
    /// </summary>
    private static void ExpandListShorthand(
        IDictionary<string, string> computed, string value, string[] longhands, params string[] resets)
    {
        if (TryExpandCssWideKeyword(computed, value, [.. longhands, .. resets]) || SplitItems(value, longhands) is not { } items)
            return;

        for (var i = 0; i < longhands.Length; i++)
        {
            var longhand = longhands[i];
            computed.TryAdd(longhand, string.Join(", ", items.Select(parts => parts[i] ?? CssComputedDefaults.InitialValues[longhand])));
        }

        foreach (var longhand in resets)
            computed.TryAdd(longhand, CssComputedDefaults.InitialValues[longhand]);
    }

    /// <summary>
    /// What each item of the list <paramref name="value"/> has for the <paramref name="longhands"/>, or null if it is invalid. The first
    /// time is the duration and the second one the delay, and a word is a keyword as long as that has not been given, and the name then.
    /// </summary>
    private static List<string?[]>? SplitItems(string value, string[] longhands)
    {
        var items = new List<string?[]>();
        foreach (var item in CssSyntax.SplitTopLevel(value, ','))
        {
            var parts = new string?[longhands.Length];
            foreach (var part in SplitCssValues(item))
            {
                var at = 0;
                while (at < parts.Length && (parts[at] is not null || CssPropertyGrammar.Allows(longhands[at], part) != true))
                    at++;

                if (at == parts.Length)
                    return null;

                parts[at] = part;
            }

            items.Add(parts);
        }

        return items;
    }

    /// <summary>Whether <paramref name="lowerToken"/> is a url, a gradient, or a <c>light-dark()</c> of two images.</summary>
    private static bool IsImageFunction(string lowerToken)
    {
        // The two arguments of light-dark() are of the same kind, and none is an image there.
        var first = lowerToken.AsSpan();
        while (first.StartsWith("light-dark("))
            first = first["light-dark(".Length..].TrimStart();

        return first.StartsWith("url(") || IsGradientFunction(first) ||
            (first.Length < lowerToken.Length && first.StartsWith("none"));
    }

    private static bool IsGradientFunction(ReadOnlySpan<char> lowerToken) =>
        lowerToken.StartsWith("linear-gradient(") ||
        lowerToken.StartsWith("radial-gradient(") ||
        lowerToken.StartsWith("conic-gradient(") ||
        lowerToken.StartsWith("repeating-linear-gradient(") ||
        lowerToken.StartsWith("repeating-radial-gradient(") ||
        lowerToken.StartsWith("repeating-conic-gradient(");

    /// <summary>
    /// <paramref name="value"/> with white space between any two of its parts (<see cref="EndOfPart"/>). A style sheet
    /// can leave it out in most places, as in <c>calc(1px + 1em)0</c>.
    /// </summary>
    internal static string SeparateParts(string value)
    {
        StringBuilder? separated = null;
        var copied = 0;
        for (var start = 0; start < value.Length;)
        {
            var end = EndOfPart(value, start);
            if (end < value.Length && !char.IsWhiteSpace(value[end]))
            {
                (separated ??= new StringBuilder(value.Length + 8)).Append(value, copied, end - copied).Append(' ');
                copied = end;
            }

            start = Math.Max(end, start + 1);
        }

        return separated is null ? value : separated.Append(value, copied, value.Length - copied).ToString();
    }

    /// <summary>
    /// Splits <paramref name="value"/> into its parts (<see cref="EndOfPart"/>). With <paramref name="slash"/>, a slash
    /// is a part too, with white space around it or not: <c>center/cover</c> is three.
    /// </summary>
    internal static string[] SplitCssValues(string value, bool slash = false)
    {
        var parts = new List<string>();
        for (var start = 0; start < value.Length;)
        {
            var end = slash && value[start] == '/' ? start + 1 : EndOfPart(value, start, slash);
            if (end > start)
                parts.Add(value[start..end]);

            start = Math.Max(end, start + 1);
        }

        return [.. parts];
    }

    /// <summary>
    /// The index behind the part of <paramref name="value"/> that starts at <paramref name="start"/>, or that index
    /// itself if there is white space.
    /// </summary>
    /// <remarks>
    /// A part is a name, a number with its unit, a hash, a string or a function. White space ends it, and so does the
    /// next one where the two cannot be read as one, as in <c>url(a.png)no-repeat</c> and <c>0-100vw</c>. Anything else
    /// holds together what is around it, such as a comma, or a slash without <paramref name="slash"/>:
    /// <c>16px/1.5</c> is one part.
    /// </remarks>
    private static int EndOfPart(string value, int start, bool slash = false)
    {
        var end = start;
        var isComplete = false;
        while (end < value.Length && !char.IsWhiteSpace(value[end]) && !(slash && value[end] == '/'))
        {
            var next = CssSyntax.ConsumeComponentValue(value, end);

            // A plus, a dot and a backslash are none if nothing goes with them.
            var isPart = CssSyntax.IsNameCharacter(value[end]) || value[end] is '#' or '"' or '\'' ||
                (value[end] is '+' or '.' or '\\' && next > end + 1);
            if (isPart && isComplete)
                break;

            isComplete = isPart;
            end = next;
        }

        return end;
    }
}
