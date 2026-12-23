using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text;
using Rgba = (double R, double G, double B, double A);

namespace Broiler.CSS;

/// <summary>
/// CSS Color 4/5 colour functions — <c>hwb()</c>, <c>lab()</c>, <c>lch()</c>, <c>oklab()</c>,
/// <c>oklch()</c>, <c>color()</c> and <c>color-mix()</c> — resolved to the <c>rgba()</c> form
/// <see cref="CssValueParser.TryParseColor"/> already reads, plus the space-separated
/// <c>/ &lt;alpha&gt;</c> spelling of <c>rgb()</c>/<c>hsl()</c>.
/// </summary>
/// <remarks>
/// <para>
/// <b>Why this is a normaliser rather than a parser.</b> A renderer calls this on a declaration
/// value before handing it to <see cref="CssValueParser.TryParseColor"/>, and the rewritten
/// <c>rgba(…)</c> is something that parser already understands. The conversion is not folded into
/// <see cref="CssValueParser.TryParseColor"/> itself because it resolves a <c>color-mix()</c>
/// operand or a relative colour's origin through that same parser: calling this from inside it
/// would recurse, and doing that safely means carrying the supplied <c>currentcolor</c>, the nesting
/// limit and the rounding below into the parser's own contract. That is a separate change; this
/// type keeps the behaviour it had in Broiler.Layout, where it was written.
/// </para>
/// <para>
/// <b>What it was fixing.</b> Only <c>rgb()</c>, <c>hsl()</c>, hex and the named colours parsed.
/// A renderer that folds an unrecognised value to <i>opaque black</i> painted
/// <c>background: oklch(0.6 0.12 200)</c> as a solid black rectangle rather than the colour asked
/// for, and, worse, did the same with any value the parser merely did not know. A colour stop inside
/// a gradient was dropped outright instead, which is how WPT
/// <c>css-images/gradient/gradient-single-stop-none-interpolation</c> came to render blank — and to
/// render blank on <i>both</i> sides, so it passed its own reference at 100% while painting none of
/// what it asks for.
/// </para>
/// <para>
/// <b>What needs the caller.</b> <c>currentcolor</c>, as a <c>color-mix()</c> operand or a relative
/// colour's origin, resolves only against a <c>color</c> the caller passes in; with none, the
/// function is left as written. <c>color-mix()</c> mixes in the rectangular spaces exactly and in the
/// polar ones through their rectangular equivalent with the requested hue arc.
/// </para>
/// </remarks>
public static class CssColor4
{
    /// <summary>
    /// Rewrites every CSS Color 4 colour function inside <paramref name="value"/> to
    /// <c>rgba(r, g, b, a)</c>, leaving everything else — including colours the existing parser
    /// already reads — byte-identical.
    /// </summary>
    /// <remarks>
    /// Works over a whole declaration value rather than a single colour, because the values that
    /// need it most are compound: a gradient's stop list, a <c>box-shadow</c>'s offsets-then-colour,
    /// a multi-layer <c>background</c>. Returns the original string instance when nothing matched,
    /// so the common case allocates nothing.
    /// </remarks>
    public static string NormalizeColorFunctions(string? value) =>
        NormalizeColorFunctions(value, currentColor: null);

    /// <param name="currentColor">
    /// The element's resolved <c>color</c>, as any spelling the base parser reads, so a
    /// <c>color-mix()</c> or relative colour naming <c>currentcolor</c> can be resolved. Null leaves
    /// such a function unconverted rather than guessing — the caller that has no element has no
    /// basis to resolve it against, and inventing black would be worse than leaving it alone.
    /// </param>
    /// <inheritdoc cref="NormalizeColorFunctions(string?)"/>
    public static string NormalizeColorFunctions(string? value, string? currentColor)
    {
        if (string.IsNullOrEmpty(value) || !MayContainColorFunction(value))
            return value ?? string.Empty;

        var previousCurrentColor = _currentColor;
        _currentColor = currentColor;
        try
        {
            return NormalizeCore(value);
        }
        finally
        {
            _currentColor = previousCurrentColor;
        }
    }

    /// <summary>
    /// The <c>currentcolor</c> substitution in force for the conversion running on this thread.
    /// Thread-static because callers resolve styles in parallel (Broiler.Layout's style recalc
    /// does), and passed this way rather than threaded
    /// through five signatures for one operand form that only <c>color-mix()</c> and the relative
    /// syntax admit.
    /// </summary>
    [ThreadStatic]
    private static string? _currentColor;

    private static string NormalizeCore(string value)
    {
        StringBuilder? output = null;
        var copiedTo = 0;
        var index = 0;
        while (index < value.Length)
        {
            if (!TryReadFunctionName(value, index, out var name, out var openParen) ||
                !IsConvertibleFunction(name))
            {
                index++;
                continue;
            }

            if (!TryFindMatchingParen(value, openParen, out var closeParen) ||
                !TryParse(value.AsSpan(index, closeParen - index + 1).ToString(), out var rgba))
            {
                // Not a colour after all (an unsupported colour space, an unreadable component).
                // Leave the text exactly as written and keep scanning past it, so a later colour in
                // the same value is still converted.
                index = closeParen > index ? closeParen + 1 : index + 1;
                continue;
            }

            output ??= new StringBuilder(value.Length + 16);
            output.Append(value, copiedTo, index - copiedTo);
            output.Append(Format(rgba));
            copiedTo = closeParen + 1;
            index = copiedTo;
        }

        if (output is null)
            return value;

        output.Append(value, copiedTo, value.Length - copiedTo);
        return output.ToString();
    }

    /// <summary>
    /// Parses one complete colour function to straight (non-premultiplied) sRGB, with the channels
    /// in 0–255 and alpha in 0–1. Returns false for anything this does not convert, including the
    /// <c>rgb()</c>/<c>hsl()</c>/hex/named forms the existing parser already handles — with the one
    /// exception of the modern <c>/ &lt;alpha&gt;</c> spelling, which it does not.
    /// </summary>
    public static bool TryParse(string? text, out (double R, double G, double B, double A) rgba)
    {
        if (!TryRead(text, out rgba, out var space))
            return false;

        var (r, g, b) = space.Fit(rgba.R, rgba.G, rgba.B);
        rgba = (r, g, b, rgba.A);
        return true;
    }

    /// <summary>
    /// Reads what <see cref="TryParse"/> does, but leaves a colour outside sRGB as it is, with channels below 0 or above
    /// 255. A mix of it or another colour relative to it starts from there, and only the result has to fit.
    /// </summary>
    /// <param name="space">The space that the colour comes from.</param>
    private static bool TryRead(string? text, out Rgba rgba, [NotNullWhen(true)] out CssColorSpace? space)
    {
        rgba = default;
        space = null;
        if (string.IsNullOrWhiteSpace(text))
            return false;

        // A relative colour's origin and a color-mix()'s operands are themselves colours, so both
        // recurse — and the input is arbitrary author CSS, which can nest them as deeply as it
        // likes. A stack overflow cannot be caught in .NET and would take the process with it, so
        // the depth is bounded here rather than trusted. Real content nests one or two deep; the
        // limit only ever refuses a colour, which every caller already handles.
        if (_depth >= MaxNestingDepth)
            return false;

        var input = text.Trim();
        if (!TryReadFunctionName(input, 0, out var name, out var openParen) ||
            !TryFindMatchingParen(input, openParen, out var closeParen) ||
            closeParen != input.Length - 1)
        {
            return false;
        }

        var body = input[(openParen + 1)..closeParen];

        _depth++;
        try
        {
            return name == "color-mix"
                ? TryParseColorMix(body, out rgba, out space)
                : TryParseComponents(name, body, out rgba, out space);
        }
        finally
        {
            _depth--;
        }
    }

    /// <summary>How deeply a colour may nest another colour inside itself before this declines.</summary>
    private const int MaxNestingDepth = 16;

    /// <summary>Nesting depth of the conversion running on this thread; thread-static for the same
    /// reason <see cref="_currentColor"/> is.</summary>
    [ThreadStatic]
    private static int _depth;

    // ---------------------------------------------------------------- a colour by its components

    /// <summary>
    /// A function with the components of a colour in one space, <c>lab(50 20 -30 / 0.5)</c> or
    /// <c>color(display-p3 1 0 0)</c>, or the relative one (CSS Color 5 §4),
    /// <c>lab(from &lt;color&gt; l a b)</c>. There the origin colour is converted into that space and its
    /// channels become keywords the components may name, arithmetic on, or ignore.
    /// </summary>
    /// <remarks>
    /// The origin is resolved with the same machinery as any other colour, so it may itself be a
    /// nested function, a <c>color-mix()</c>, <c>currentcolor</c>, a hex or a name. What the
    /// keywords are bound to depends entirely on the *destination*: <c>color(from red display-p3 r
    /// g b)</c> binds red's display-p3 coordinates, not its sRGB ones, which is the whole point of
    /// the syntax and the part that cannot be faked by string substitution.
    /// </remarks>
    private static bool TryParseComponents(
        string name, string body, out Rgba rgba, [NotNullWhen(true)] out CssColorSpace? space)
    {
        rgba = default;
        space = CssColorSpace.OfFunction(name);

        var (originToken, origin) = (string.Empty, default(Rgba));
        var isRelative = StartsWithKeyword(body, "from");
        if (isRelative)
        {
            if (!TrySplitOriginColor(body.TrimStart()["from".Length..], out originToken, out body) ||
                !TryResolveAnyColor(originToken, out origin))
            {
                return false;
            }
        }
        else if (name is "rgb" or "rgba" or "hsl" or "hsla" && (!body.Contains('/') || body.Contains(',')))
        {
            // The base parser rewrites the slash to a comma and then splits on commas, which turns the
            // three space-separated channels into a single token and fails the arity check — so
            // `rgb(0 128 128 / 50%)` parsed as nothing and painted black. Every other spelling is one that
            // it handles correctly.
            return false;
        }

        if (!TrySplitComponents(body, out var parts, out var alphaToken))
            return false;

        if (name == "color" && parts.Count > 0)
        {
            space = CssColorSpace.OfName(parts[0].ToLowerInvariant());
            parts.RemoveAt(0);
        }

        if (space is null || parts.Count != 3)
            return false;

        var channels = isRelative ? ChannelsOf(space, originToken, origin) : null;
        var components = new double[3];
        for (var index = 0; index < 3; index++)
        {
            if (!TryComponent(parts[index], channels, space.PercentReference(index), out components[index]))
                return false;
        }

        // An omitted alpha is opaque, or that of the origin, which is the one place the syntax defaults to
        // something other than the property's initial value (§4.1).
        var alpha = isRelative ? origin.A : 1;
        if (alphaToken is not null && !TryComponent(alphaToken, channels, percentReference: 1.0, out alpha))
            return false;

        // What is written in rgb(), hsl() and hwb() is held to the range of sRGB, but whiteness and blackness above 100%
        // name the grey of their relation. What comes from another colour is not: `hsl(from color(display-p3 0 1 0) h s l)`
        // has a saturation of 302%, and is that green again.
        if (!isRelative && space.IsSrgb)
        {
            for (var index = 0; index < 3; index++)
            {
                if (space.PercentReference(index) is { } reference)
                    components[index] = Clamp(components[index], 0, name == "hwb" ? double.MaxValue : reference);
            }
        }

        var (r, g, b) = space.ToRgb(components);
        rgba = (r, g, b, Clamp(alpha, 0, 1));
        return true;
    }

    /// <summary>Reads the origin colour off the front of a relative colour's body, keeping a nested
    /// function whole rather than splitting it at its first space.</summary>
    private static bool TrySplitOriginColor(string text, out string origin, out string remainder)
    {
        origin = string.Empty;
        remainder = string.Empty;

        var index = 0;
        while (index < text.Length && char.IsWhiteSpace(text[index]))
            index++;

        var start = index;
        var depth = 0;
        while (index < text.Length)
        {
            var character = text[index];
            if (character == '(')
                depth++;
            else if (character == ')')
                depth--;
            else if (depth == 0 && char.IsWhiteSpace(character))
                break;
            index++;
        }

        if (index == start)
            return false;

        origin = text[start..index];
        remainder = text[index..];
        return true;
    }

    /// <summary>
    /// The origin colour's coordinates in the destination space, keyed by the channel names that
    /// space exposes, plus <c>alpha</c>.
    /// </summary>
    private static Dictionary<string, double> ChannelsOf(CssColorSpace space, string originToken, Rgba origin)
    {
        var components = space.FromRgb(origin.R, origin.G, origin.B);

        // A hue the origin does not have is 0 to the keyword, like any missing component (§4.4).
        if (space.HueIndex >= 0)
            components[space.HueIndex] = HueOf(space, originToken, components) ?? 0;

        var channels = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase) { ["alpha"] = origin.A };
        for (var index = 0; index < 3; index++)
            channels[space.Channels.Substring(index, 1)] = components[index];
        return channels;
    }

    /// <summary>
    /// One component as a number: a number, a percentage, an angle, or <c>none</c>, which reads as 0; and in a
    /// relative colour, a channel keyword, or a math function over those.
    /// </summary>
    /// <param name="channels">What the keywords of a relative colour stand for; null in any other.</param>
    /// <param name="percentReference">What 100% is worth, or null for a hue, which is an angle.</param>
    /// <remarks>
    /// CSS Color 4 §4.4 makes a missing component behave as zero everywhere it is not being interpolated
    /// against a present one, which is exactly what
    /// <c>css-images/gradient/gradient-single-stop-none-interpolation</c> asserts.
    /// </remarks>
    private static bool TryComponent(
        string token, Dictionary<string, double>? channels, double? percentReference, out double value)
    {
        value = 0;
        if (channels is not null)
        {
            if (channels.TryGetValue(token, out value))
                return true;

            if (token.Contains('('))
            {
                var isRead = CssCalculation<ChannelUnits>.TryEvaluateFunction(
                    WithChannels(token, channels), new ChannelUnits(percentReference), out var result);
                value = result.Value;
                return isRead;
            }
        }

        if (token.Equals("none", StringComparison.OrdinalIgnoreCase))
            return true;
        if (percentReference is not { } reference)
            return TryAngle(token, out value);
        if (!token.EndsWith('%'))
            return double.TryParse(token, NumberStyles.Float, CultureInfo.InvariantCulture, out value);
        if (!double.TryParse(token[..^1], NumberStyles.Float, CultureInfo.InvariantCulture, out var percent))
            return false;

        value = percent / 100.0 * reference;
        return true;
    }

    /// <summary>An <c>&lt;angle&gt;</c> or bare number in degrees.</summary>
    private static bool TryAngle(string token, out double degrees)
    {
        degrees = 0;
        var (suffix, perTurn) = token.EndsWith("deg", StringComparison.OrdinalIgnoreCase) ? ("deg", 360.0)
            : token.EndsWith("grad", StringComparison.OrdinalIgnoreCase) ? ("grad", 400.0)
            : token.EndsWith("rad", StringComparison.OrdinalIgnoreCase) ? ("rad", 2 * Math.PI)
            : token.EndsWith("turn", StringComparison.OrdinalIgnoreCase) ? ("turn", 1.0)
            : (string.Empty, 360.0);

        var number = suffix.Length == 0 ? token : token[..^suffix.Length];
        if (!double.TryParse(number, NumberStyles.Float, CultureInfo.InvariantCulture, out var raw))
            return false;

        degrees = raw / perTurn * 360.0;
        return true;
    }

    /// <summary>
    /// <paramref name="calculation"/> with a number in the place of each channel keyword, as in
    /// <c>min(0.63, 0.47)</c> for <c>min(l, 0.47)</c>.
    /// </summary>
    private static string WithChannels(string calculation, Dictionary<string, double> bindings)
    {
        var bound = new StringBuilder(calculation.Length);
        for (var index = 0; index < calculation.Length;)
        {
            var start = index;
            while (index < calculation.Length && CssSyntax.IsNameCharacter(calculation[index]))
                index++;

            var word = calculation[start..index];
            bound.Append(bindings.TryGetValue(word, out var channel) ? channel.ToString(CultureInfo.InvariantCulture) : word);
            if (index < calculation.Length)
                bound.Append(calculation[index++]);
        }

        return bound.ToString();
    }

    /// <summary>
    /// The one unit in the channel of a colour. A percentage is the number that it stands for there, so that
    /// <c>calc(50%)</c> is what <c>50%</c> is, and does not mix with numbers. A hue has none.
    /// </summary>
    private readonly struct ChannelUnits(double? percentReference) : ICssUnits
    {
        public bool TryResolve(double number, ReadOnlySpan<char> unit, out double value)
        {
            value = number / 100.0 * (percentReference ?? 0);
            return unit is "%" && percentReference is not null;
        }
    }

    /// <summary>The canonical <c>rgba()</c> spelling of a resolved colour, as the existing parser
    /// reads it: integer channels, alpha to three decimals, invariant culture.</summary>
    private static string Format(Rgba rgba)
    {
        var r = (int)Math.Round(rgba.R, MidpointRounding.AwayFromZero);
        var g = (int)Math.Round(rgba.G, MidpointRounding.AwayFromZero);
        var b = (int)Math.Round(rgba.B, MidpointRounding.AwayFromZero);
        return string.Create(
            CultureInfo.InvariantCulture,
            $"rgba({r}, {g}, {b}, {rgba.A.ToString("0.###", CultureInfo.InvariantCulture)})");
    }

    // ---------------------------------------------------------------- scanning

    /// <summary>A cheap reject for the overwhelmingly common value that holds no colour function at
    /// all, so the getters this runs behind stay allocation-free.</summary>
    private static bool MayContainColorFunction(string value)
    {
        if (value.IndexOf('(') < 0)
            return false;

        foreach (var marker in FunctionMarkers)
        {
            if (value.Contains(marker, StringComparison.OrdinalIgnoreCase))
                return true;
        }

        // Relative colour syntax turns any of the functions into a convertible one, including the
        // two below that are otherwise the base parser's business.
        if (value.Contains("from", StringComparison.OrdinalIgnoreCase))
            return true;

        // `rgb(… / a)` and `hsl(… / a)` are convertible only in their slash-alpha spelling; a slash
        // inside the value is the cheapest thing that can distinguish them.
        return value.IndexOf('/') >= 0 &&
            (value.Contains("rgb", StringComparison.OrdinalIgnoreCase) ||
                value.Contains("hsl", StringComparison.OrdinalIgnoreCase));
    }

    private static readonly string[] FunctionMarkers =
    {
        "hwb(", "lab(", "lch(", "oklab(", "oklch(", "color(", "color-mix(",
    };

    private static bool IsConvertibleFunction(string name) => name switch
    {
        "hwb" or "lab" or "lch" or "oklab" or "oklch" or "color" or "color-mix" => true,
        // Converted only when the modern slash-alpha form is used; TryParse re-checks and declines
        // the legacy comma form, which the existing parser reads correctly on its own.
        "rgb" or "rgba" or "hsl" or "hsla" => true,
        _ => false,
    };

    /// <summary>Reads the CSS identifier ending at the <c>(</c> that starts at or after
    /// <paramref name="start"/>, rejecting a match that is only the tail of a longer identifier (so
    /// the <c>lab</c> inside <c>oklab</c> is never taken for a function of its own).</summary>
    private static bool TryReadFunctionName(string value, int start, out string name, out int openParen)
    {
        name = string.Empty;
        openParen = -1;

        if (start >= value.Length || !IsIdentStart(value[start]))
            return false;
        if (start > 0 && (IsIdentPart(value[start - 1]) || value[start - 1] == '-'))
            return false;

        var end = start;
        while (end < value.Length && (IsIdentPart(value[end]) || value[end] == '-'))
            end++;
        if (end >= value.Length || value[end] != '(')
            return false;

        name = value[start..end].ToLowerInvariant();
        openParen = end;
        return true;
    }

    private static bool IsIdentStart(char c) => char.IsLetter(c) || c == '_';

    private static bool IsIdentPart(char c) => char.IsLetterOrDigit(c) || c == '_';

    private static bool TryFindMatchingParen(string value, int openParen, out int closeParen)
    {
        var depth = 0;
        for (var index = openParen; index < value.Length; index++)
        {
            if (value[index] == '(')
                depth++;
            else if (value[index] == ')' && --depth == 0)
            {
                closeParen = index;
                return true;
            }
        }

        closeParen = -1;
        return false;
    }

    private static bool StartsWithKeyword(string body, string keyword)
    {
        var trimmed = body.AsSpan().TrimStart();
        return trimmed.StartsWith(keyword, StringComparison.OrdinalIgnoreCase) &&
            (trimmed.Length == keyword.Length || char.IsWhiteSpace(trimmed[keyword.Length]));
    }

    /// <summary>
    /// Splits a function body into its component list and its optional <c>/ &lt;alpha&gt;</c> tail,
    /// tolerating the legacy comma separators as well as the modern whitespace ones and ignoring
    /// separators nested inside a sub-function.
    /// </summary>
    private static bool TrySplitComponents(string body, out List<string> components, out string? alpha)
    {
        components = new List<string>();
        alpha = null;

        var depth = 0;
        var current = new StringBuilder();
        var afterSlash = false;

        void Flush(List<string> into, ref StringBuilder buffer)
        {
            var token = buffer.ToString().Trim();
            if (token.Length > 0)
                into.Add(token);
            buffer = new StringBuilder();
        }

        var alphaParts = new List<string>();
        foreach (var character in body)
        {
            if (character == '(')
                depth++;
            else if (character == ')')
                depth--;

            if (depth == 0 && character == '/')
            {
                if (afterSlash)
                    return false;
                Flush(afterSlash ? alphaParts : components, ref current);
                afterSlash = true;
                continue;
            }

            if (depth == 0 && (character == ',' || char.IsWhiteSpace(character)))
            {
                Flush(afterSlash ? alphaParts : components, ref current);
                continue;
            }

            current.Append(character);
        }

        Flush(afterSlash ? alphaParts : components, ref current);

        if (afterSlash)
        {
            if (alphaParts.Count != 1)
                return false;
            alpha = alphaParts[0];
        }

        return true;
    }

    // ---------------------------------------------------------------- color-mix()

    /// <summary>
    /// <c>color-mix(in &lt;space&gt;[ &lt;hue-method&gt; hue], c1 [p1], c2 [p2])</c>, CSS Color 5 §3.
    /// </summary>
    /// <remarks>
    /// Mixing happens in the named space, so the two colours are converted into it, interpolated
    /// component-wise, and converted back. The polar spaces additionally choose which way round the
    /// hue circle to travel; <c>shorter</c> is the default and the other three are supported because
    /// picking the wrong arc is a visible error, not a rounding one.
    /// </remarks>
    private static bool TryParseColorMix(
        string body, out Rgba rgba, [NotNullWhen(true)] out CssColorSpace? space)
    {
        rgba = default;
        space = null;

        // A mix that names no space is one in oklab.
        var arguments = SplitTopLevel(body, ',');
        if (arguments.Count == 2)
            arguments.Insert(0, "in oklab");
        if (arguments.Count != 3)
            return false;

        var head = arguments[0].Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        if (head.Length < 2 || !head[0].Equals("in", StringComparison.OrdinalIgnoreCase))
            return false;

        space = SpaceToMixIn(head[1].ToLowerInvariant());
        if (space is null)
            return false;

        var hueMethod = "shorter";
        if (head.Length >= 4 && head[3].Equals("hue", StringComparison.OrdinalIgnoreCase))
            hueMethod = head[2].ToLowerInvariant();
        else if (head.Length != 2)
            return false;

        if (!TryMixOperand(arguments[1], out var first) || !TryMixOperand(arguments[2], out var second))
            return false;

        var (firstPercent, secondPercent) = (first.Percent, second.Percent);

        // §3.2: an omitted percentage is whatever the other leaves over; both omitted is 50/50; and
        // a pair summing under 100% scales the result's alpha rather than the colours.
        double p1, p2;
        if (firstPercent is null && secondPercent is null)
        {
            p1 = p2 = 0.5;
        }
        else if (firstPercent is null)
        {
            p2 = secondPercent!.Value / 100.0;
            p1 = 1 - p2;
        }
        else if (secondPercent is null)
        {
            p1 = firstPercent.Value / 100.0;
            p2 = 1 - p1;
        }
        else
        {
            p1 = firstPercent.Value / 100.0;
            p2 = secondPercent.Value / 100.0;
        }

        var total = p1 + p2;
        if (total <= 0)
            return false;

        var alphaScale = Math.Min(total, 1.0);
        p1 /= total;
        p2 /= total;

        rgba = MixInSpace(space, hueMethod, first, second, p1, p2);
        rgba.A = Clamp(rgba.A * alphaScale, 0, 1);
        return true;
    }

    /// <summary>A colour to mix, with its share of the mix if it states one.</summary>
    /// <param name="Written">The colour as it is written, which may spell out a hue (<see cref="HueOf"/>).</param>
    private readonly record struct MixOperand(Rgba Color, string Written, double? Percent);

    /// <summary>One <c>&lt;color&gt; &amp;&amp; &lt;percentage&gt;?</c> operand of a
    /// <c>color-mix()</c>, in either order.</summary>
    private static bool TryMixOperand(string argument, out MixOperand operand)
    {
        operand = default;
        double? percent = null;

        var tokens = SplitTopLevel(argument, ' ');
        var colorTokens = new List<string>();
        foreach (var token in tokens)
        {
            if (token.EndsWith('%') &&
                double.TryParse(
                    token[..^1], NumberStyles.Float, CultureInfo.InvariantCulture, out var parsed))
            {
                if (percent is not null)
                    return false;
                percent = parsed;
                continue;
            }

            colorTokens.Add(token);
        }

        if (colorTokens.Count != 1 || !TryResolveAnyColor(colorTokens[0], out var color))
            return false;

        operand = new MixOperand(color, colorTokens[0], percent);
        return true;
    }

    /// <summary>
    /// Any absolute colour, whether this class converts it or the base parser already did: a
    /// <c>color-mix()</c> operand is much more often <c>red</c> or <c>#0f0</c> than an OKLCH.
    /// </summary>
    private static bool TryResolveAnyColor(string token, out Rgba color)
    {
        // CSS Color 5 §3: `currentcolor` is an ordinary operand of a mix, and the commonest one
        // after a literal. It resolves against the element, which only the caller knows.
        if (token.Equals("currentcolor", StringComparison.OrdinalIgnoreCase))
        {
            if (_currentColor is null)
            {
                color = default;
                return false;
            }

            token = _currentColor;
        }

        if (TryRead(token, out color, out _))
            return true;

        if (CssValueParser.TryParseColor(token, out var parsed))
        {
            color = (parsed.Red, parsed.Green, parsed.Blue, parsed.Alpha / 255.0);
            return true;
        }

        color = default;
        return false;
    }

    /// <summary>The space that a <c>color-mix()</c> knows by that name, in lower case, or null.</summary>
    private static CssColorSpace? SpaceToMixIn(string name) => name switch
    {
        // On the scale of rgb(), where half of 72 and 255 is 163.5, and not a trifle less, which would be rounded down.
        "srgb" => CssColorSpace.OfFunction("rgb"),
        "rgb" or "rgba" or "hsla" => null,
        _ => CssColorSpace.OfName(name) ?? CssColorSpace.OfFunction(name),
    };

    private static Rgba MixInSpace(
        CssColorSpace space, string hueMethod, MixOperand first, MixOperand second, double p1, double p2)
    {
        // CSS Color 4 §12.3: a colour counts for its alpha as well as its percentage, so that mixing in
        // `transparent` fades the other colour and does not blacken it. Channels are premultiplied by
        // their alpha, mixed, and divided by the alpha of the result, which comes to these weights. If
        // that is 0 there is nothing to weigh and nothing to see.
        var alpha = (first.Color.A * p1) + (second.Color.A * p2);
        var w1 = alpha > 0 ? first.Color.A * p1 / alpha : 0;
        var w2 = alpha > 0 ? second.Color.A * p2 / alpha : 0;

        var a = space.FromRgb(first.Color.R, first.Color.G, first.Color.B);
        var b = space.FromRgb(second.Color.R, second.Color.G, second.Color.B);
        var components = new double[3];
        for (var index = 0; index < 3; index++)
            components[index] = (a[index] * w1) + (b[index] * w2);

        if (space.HueIndex >= 0)
        {
            // A hue is an angle and not an amount, so it goes by the percentages alone. A colour
            // without one takes the other's (§12.2), and only then is the arc between them chosen:
            // the longer one from a hue to itself is the whole circle. If neither has a hue, nor
            // does the mix, and a missing component is 0.
            var hueA = HueOf(space, first.Written, a);
            var hueB = HueOf(space, second.Written, b);
            components[space.HueIndex] = (hueA ?? hueB) is { } from && (hueB ?? hueA) is { } to
                ? InterpolateHue(from, to, p2, hueMethod)
                : 0;
        }

        var (red, green, blue) = space.ToRgb(components);
        return (red, green, blue, alpha);
    }

    /// <summary>The least chroma that has a hue, in <c>lch()</c> and <c>oklch()</c> alike. Chromium draws
    /// the line here, so that <c>#6c757d</c> is a grey to the second and slightly blue to the first.</summary>
    private const double LeastChromaWithHue = 0.02;

    /// <summary>
    /// The hue that a colour brings to the polar <paramref name="space"/>, or null when it has none, as
    /// white, black and the greys do not.
    /// </summary>
    /// <param name="written">The colour as it is written, which may spell the hue out.</param>
    /// <param name="converted">Its components in <paramref name="space"/>, from <see cref="CssColorSpace.FromRgb"/>.</param>
    /// <remarks>
    /// <para>
    /// CSS Color 4 §4.4 makes the hue of a colour without chroma powerless, and missing once it is
    /// converted. The conversion itself always yields a number: for a grey it is 0 in <c>hsl()</c> and
    /// <c>hwb()</c>, which is red, and in <c>lch()</c> and <c>oklch()</c> the angle between two rounding
    /// errors. Mixed as if it were the colour's own, it made white and blue in <c>oklch</c> green.
    /// </para>
    /// <para>
    /// A hue that is spelled out is no rounding error, so a grey keeps one that is written for the same
    /// space: the 0 of <c>oklch(1 0 0)</c>, a common way to write white, pulls a mix in <c>oklch</c>
    /// towards pink, as it does in a browser. <c>none</c> is no hue in any space, whatever the chroma.
    /// </para>
    /// <para>
    /// Any other colour has the hue it converts to, which is the one it is written with, if it is in the same space.
    /// </para>
    /// </remarks>
    private static double? HueOf(CssColorSpace space, string written, double[] converted)
    {
        var isWritten = TryReadWrittenHue(written, out var writtenSpace, out var token);
        if (isWritten && token.Equals("none", StringComparison.OrdinalIgnoreCase))
            return null;

        var hasHue = space.Channels switch
        {
            "hsl" => converted[1] > 0,
            "hwb" => converted[1] + converted[2] < 100 * (1 - CssColorSpace.GreyTolerance),
            _ => converted[1] >= LeastChromaWithHue,
        };
        if (hasHue)
            return converted[space.HueIndex];

        return isWritten && writtenSpace == space && TryAngle(token, out var spelledOut)
            ? CssColorSpace.NormalizeDegrees(spelledOut)
            : null;
    }

    /// <summary>The hue in a colour as it is written, and the polar space it is written in: <c>120</c>
    /// and <c>oklch</c> for <c>oklch(0.5 0 120)</c>.</summary>
    private static bool TryReadWrittenHue(string written, [NotNullWhen(true)] out CssColorSpace? space, out string hue)
    {
        (space, hue) = (null, string.Empty);
        if (written.Equals("currentcolor", StringComparison.OrdinalIgnoreCase))
            written = _currentColor?.Trim() ?? string.Empty;

        // Three components, or four with the alpha of a legacy hsla(); a relative colour, whose origin is
        // written among them, has five.
        if (!TryReadFunctionName(written, 0, out var name, out var openParen) || !written.EndsWith(')') ||
            !TrySplitComponents(written[(openParen + 1)..^1], out var parts, out _) || parts.Count is not (3 or 4))
        {
            return false;
        }

        space = CssColorSpace.OfFunction(name);
        if (space is not { HueIndex: >= 0 and var index })
            return false;

        hue = parts[index];
        return true;
    }

    /// <summary>CSS Color 4 §12.4's four hue-interpolation arcs.</summary>
    private static double InterpolateHue(double from, double to, double progress, string method)
    {
        from = CssColorSpace.NormalizeDegrees(from);
        to = CssColorSpace.NormalizeDegrees(to);
        var delta = to - from;

        switch (method)
        {
            case "longer":
                if (delta is > -180 and < 180)
                    delta += delta > 0 ? -360 : 360;
                break;
            case "increasing":
                if (delta < 0)
                    delta += 360;
                break;
            case "decreasing":
                if (delta > 0)
                    delta -= 360;
                break;
            default: // shorter
                if (delta > 180)
                    delta -= 360;
                else if (delta < -180)
                    delta += 360;
                break;
        }

        return from + (delta * progress);
    }

    private static List<string> SplitTopLevel(string value, char separator)
    {
        var parts = new List<string>();
        var depth = 0;
        var current = new StringBuilder();
        foreach (var character in value)
        {
            if (character == '(')
                depth++;
            else if (character == ')')
                depth--;

            var isSeparator = depth == 0 &&
                (separator == ' ' ? char.IsWhiteSpace(character) : character == separator);
            if (isSeparator)
            {
                var token = current.ToString().Trim();
                if (token.Length > 0)
                    parts.Add(token);
                current.Clear();
                continue;
            }

            current.Append(character);
        }

        var last = current.ToString().Trim();
        if (last.Length > 0)
            parts.Add(last);
        return parts;
    }

    private static double Clamp(double value, double min, double max) =>
        double.IsNaN(value) ? min : Math.Min(Math.Max(value, min), max);
}
