using System;
using System.Collections.Generic;
using System.Globalization;

namespace Broiler.CSS.Dom;

// Media-query evaluation: media types and features, the Media Queries 4 range syntax, and the
// Media Queries 5 @custom-media references. A query is judged against the viewport it is given
// or, in a paged formatting context, against the page area (CssPagedMedia).
internal static class CssMediaQueries
{
    // ---- Media queries -----------------------------------------------------

    // Device characteristics Broiler renders with: a continuous, colour, fine-pointer
    // screen surface at 1× device-pixel-ratio and the light colour scheme.
    private const int DeviceColorDepth = 8;
    private const int DeviceMonochromeDepth = 0;
    private const double DeviceDpi = 96.0;
    private const double DeviceDppx = 1.0;

    /// <summary>
    /// Tri-state outcome of evaluating a media query or one of its terms.
    /// Media Queries 4 distinguishes "does not match" from "does not parse":
    /// a malformed query is replaced by <c>not all</c>, and an unrecognised
    /// feature parses as <c>&lt;general-enclosed&gt;</c> whose value is
    /// <em>unknown</em>. Both must stay false through a leading <c>not</c>, so
    /// they cannot be collapsed into a plain bool — negating them would turn a
    /// query the engine cannot honour into one that matches everything.
    /// </summary>
    internal enum MediaMatch
    {
        NoMatch,
        Match,
        Invalid,
    }

    /// <summary>
    /// The comparison a feature term asks for. <c>Plain</c> is the legacy
    /// <c>(feature: value)</c> equality (and, with no value, the boolean context);
    /// <c>Min</c>/<c>Max</c> are the legacy <c>min-</c>/<c>max-</c> prefixes, which
    /// are inclusive. Media Queries 4 §2.4 adds the strict comparisons, which have
    /// no prefixed spelling — <c>(width &gt; 0px)</c> is not <c>(min-width: 0px)</c>.
    /// </summary>
    internal enum MediaFeatureRange
    {
        Plain,
        Min,
        Max,
        GreaterThan,
        LessThan,
    }

    // Idents the Media Queries grammar excludes from <media-type>. The boolean
    // keywords are excluded so `not`/`and`/`or`/`only` stay unambiguous; `layer`
    // joins them because css-cascade-5 reserves it for `@import … layer`, so
    // `@media layer` and `@media not layer` are malformed rather than a query
    // against an unknown media type (which `not` would otherwise make match).
    private static readonly string[] ReservedMediaTypeIdents =
        ["only", "not", "and", "or", "layer"];

    // Record a dimension read in the evaluator itself, including through @custom-media.
    // If evaluation stops before reading any dimensions, changing them cannot change that path.
    internal sealed class MediaPageSizeDependency
    {
        public bool ReadsDimensions { get; private set; }

        public MediaMatch Record(MediaMatch match)
        {
            ReadsDimensions = true;
            return match;
        }
    }

    internal static bool EvaluateMediaQuery(
        string query,
        int viewportWidth,
        int viewportHeight,
        CustomMediaRegistry? customMedia = null,
        MediaPageSizeDependency? pageSize = null)
    {
        // An empty <media-query-list> is equivalent to `all` and always matches:
        // `@media { … }` (whitespace after the at-keyword is optional) and
        // `<style media="">` apply unconditionally.
        if (string.IsNullOrWhiteSpace(query))
            return true;

        foreach (var q in CssSyntax.SplitTopLevel(query, ','))
        {
            if (EvaluateSingleMediaQuery(q, viewportWidth, viewportHeight, customMedia, resolving: null, pageSize) == MediaMatch.Match)
                return true;
        }
        return false;
    }

    private static MediaMatch EvaluateSingleMediaQuery(
        string query,
        int viewportWidth,
        int viewportHeight,
        CustomMediaRegistry? customMedia,
        HashSet<string>? resolving,
        MediaPageSizeDependency? pageSize)
    {
        var q = query.Trim();

        // In a paged formatting context the `width`/`height` features describe the page area, not
        // whatever surface the renderer allocated — and the *initial* page area, since a `@page`
        // rule may itself sit inside a media query. See CssPagedMedia.
        if (CssPagedMedia.Active)
        {
            viewportWidth = CssPagedMedia.Width;
            viewportHeight = CssPagedMedia.Height;
        }

        // An empty query inside a non-empty list ("screen, ") is malformed; only a
        // wholly empty list means `all`, and that is handled by the caller.
        if (q.Length == 0)
            return MediaMatch.Invalid;

        var negate = false;
        var requireMediaType = false;

        if (TryStripLeadingKeyword(ref q, "not"))
            negate = true;
        else if (TryStripLeadingKeyword(ref q, "only"))
            requireMediaType = true; // `only` may precede a <media-type> and nothing else.

        if (q.Length == 0)
            return MediaMatch.Invalid;

        var parts = SplitMediaQueryParts(q);
        var result = MediaMatch.Match;

        for (var i = 0; i < parts.Count; i++)
        {
            var p = parts[i].Trim();
            if (p.Length == 0)
                return MediaMatch.Invalid; // a dangling or doubled `and`

            MediaMatch term;
            if (p.StartsWith('(') && p.EndsWith(')'))
            {
                if (i == 0 && requireMediaType)
                    return MediaMatch.Invalid;
                term = EvaluateMediaCondition(
                    p[1..^1].Trim(), viewportWidth, viewportHeight, customMedia, resolving, pageSize);
            }
            else if (i == 0)
            {
                term = EvaluateMediaType(p);
            }
            else
            {
                // Only the leading term may be a <media-type>; everything after an
                // `and` has to be a parenthesised <media-condition>.
                return MediaMatch.Invalid;
            }

            // A malformed or unknown term poisons the whole query — keep scanning
            // no further, the answer is `not all` regardless of the other terms.
            if (term == MediaMatch.Invalid)
                return MediaMatch.Invalid;
            if (term == MediaMatch.NoMatch)
                result = MediaMatch.NoMatch;
        }

        if (negate)
            result = result == MediaMatch.Match ? MediaMatch.NoMatch : MediaMatch.Match;
        return result;
    }

    // Strips a leading `not`/`only` keyword when it is a whole word followed by
    // whitespace, so `not screen` is a negation while `nothing` is a media type.
    private static bool TryStripLeadingKeyword(ref string query, string keyword)
    {
        if (query.Length <= keyword.Length ||
            !query.StartsWith(keyword, StringComparison.OrdinalIgnoreCase) ||
            !char.IsWhiteSpace(query[keyword.Length]))
        {
            return false;
        }

        query = query[keyword.Length..].TrimStart();
        return true;
    }

    private static MediaMatch EvaluateMediaType(string type)
    {
        if (!IsMediaIdent(type))
            return MediaMatch.Invalid;

        foreach (var reserved in ReservedMediaTypeIdents)
        {
            if (type.Equals(reserved, StringComparison.OrdinalIgnoreCase))
                return MediaMatch.Invalid;
        }

        // Broiler paints to a continuous screen surface, so `all` and `screen` match — unless the
        // document is being formatted for paged media, where `print` is the one that does and
        // `screen` is the one that does not. Every other well-formed media type (`speech`, and the
        // deprecated `tv`/`handheld`/… set) stays valid without matching, so `not print` is
        // correct on either surface.
        var surface = CssPagedMedia.Active ? "print" : "screen";

        return Matched(
            type.Equals("all", StringComparison.OrdinalIgnoreCase) ||
            type.Equals(surface, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// Splits <paramref name="query"/> at each <c>and</c> outside parentheses. It is a word, with any white space around
    /// it, line breaks included. None has to be between it and the <c>)</c> in front of it, but <c>and(</c> would be a
    /// function.
    /// </summary>
    private static List<string> SplitMediaQueryParts(string query)
    {
        var parts = new List<string>();
        int depth = 0;
        int start = 0;
        for (int i = 0; i < query.Length; i++)
        {
            if (query[i] == '(') depth++;
            else if (query[i] == ')') depth--;
            else if (depth == 0 && i > 0 && i + 3 < query.Length &&
                     (query[i - 1] == ')' || CssSyntax.IsWhitespace(query[i - 1])) &&
                     CssSyntax.IsWhitespace(query[i + 3]) &&
                     query.AsSpan(i, 3).Equals("and", StringComparison.OrdinalIgnoreCase))
            {
                parts.Add(query[start..i]);
                start = i + 3;
                i += 2;
            }
        }
        parts.Add(query[start..]);
        return parts;
    }

    private static MediaMatch EvaluateMediaCondition(
        string condition,
        int viewportWidth,
        int viewportHeight,
        CustomMediaRegistry? customMedia,
        HashSet<string>? resolving,
        MediaPageSizeDependency? pageSize)
    {
        // Media Queries 5 §3: `(--name)` is a <custom-media-query> reference,
        // substituted by the <media-query-list> its `@custom-media` rule stored.
        // Checked before anything else because a custom media name is a valid
        // <ident> and would otherwise fall through to <general-enclosed>.
        var reference = condition.Trim();
        if (reference.StartsWith("--", StringComparison.Ordinal))
            return EvaluateCustomMediaReference(reference, viewportWidth, viewportHeight, customMedia, resolving, pageSize);

        // Media Queries 4 §2.4 range syntax: `(width > 0px)`, `(400px <= width)`,
        // `(400px < width < 800px)`. Tried before the legacy `name: value` split so
        // a `<` / `>` / `=` term is never mistaken for a malformed plain feature.
        if (TryParseRangeCondition(condition, out var rangeName, out var bounds))
        {
            // A comparison was present but did not form a valid <mf-range>.
            if (bounds.Count == 0)
                return MediaMatch.Invalid;

            var result = MediaMatch.Match;
            foreach (var (boundRange, boundValue) in bounds)
            {
                var term = EvaluateMediaFeature(
                    rangeName, boundValue, boundRange, viewportWidth, viewportHeight, pageSize);
                if (term == MediaMatch.Invalid)
                    return MediaMatch.Invalid;
                if (term == MediaMatch.NoMatch)
                    result = MediaMatch.NoMatch;
            }
            return result;
        }

        var colonIdx = condition.IndexOf(':');
        string name;
        string? value = null;
        if (colonIdx >= 0)
        {
            name = condition[..colonIdx].Trim().ToLowerInvariant();
            value = condition[(colonIdx + 1)..].Trim();
            if (value.Length == 0)
                return MediaMatch.Invalid;
        }
        else
        {
            name = condition.Trim().ToLowerInvariant();
        }

        if (!IsMediaIdent(name))
            return MediaMatch.Invalid;

        // `-webkit-device-pixel-ratio` (and its min-/max- forms) is the legacy
        // spelling of `resolution`; no other feature takes the prefix.
        var webkit = name.StartsWith("-webkit-", StringComparison.Ordinal);
        if (webkit)
            name = name["-webkit-".Length..];

        var range = MediaFeatureRange.Plain;
        if (name.StartsWith("min-", StringComparison.Ordinal))
        {
            range = MediaFeatureRange.Min;
            name = name[4..];
        }
        else if (name.StartsWith("max-", StringComparison.Ordinal))
        {
            range = MediaFeatureRange.Max;
            name = name[4..];
        }

        // The min-/max- prefixed forms are ranges: they have no boolean spelling,
        // so `(min-width)` is malformed rather than false.
        if (range != MediaFeatureRange.Plain && value is null)
            return MediaMatch.Invalid;

        if (webkit && name != "device-pixel-ratio")
            return MediaMatch.Invalid;

        return EvaluateMediaFeature(name, value, range, viewportWidth, viewportHeight, pageSize);
    }

    /// <summary>
    /// Evaluates one <c>&lt;mf-name&gt;</c> against the device, with the comparison the
    /// term asked for. Shared by the legacy <c>(name: value)</c> / <c>min-</c> / <c>max-</c>
    /// spellings and by the Media Queries 4 range syntax, so a feature is described in
    /// exactly one place whichever way the query was written.
    /// </summary>
    private static MediaMatch EvaluateMediaFeature(
        string name,
        string? value,
        MediaFeatureRange range,
        int viewportWidth,
        int viewportHeight,
        MediaPageSizeDependency? pageSize)
    {
        var aspectRatio = viewportHeight > 0 ? (double)viewportWidth / viewportHeight : 0;

        return name switch
        {
            // ---- <length> range features ----------------------------------
            "width" or "device-width" => DimensionDependent(CompareLength(value, viewportWidth, range, viewportWidth, viewportHeight)),
            "height" or "device-height" => DimensionDependent(CompareLength(value, viewportHeight, range, viewportWidth, viewportHeight)),
            // ---- <ratio> range features -----------------------------------
            "aspect-ratio" or "device-aspect-ratio" => DimensionDependent(CompareRatio(value, aspectRatio, range)),
            // ---- <integer> range features ---------------------------------
            "color" => CompareInteger(value, DeviceColorDepth, range, booleanIsMatch: true),
            "color-index" => CompareInteger(value, 0, range, booleanIsMatch: false),
            "monochrome" => CompareInteger(value, DeviceMonochromeDepth, range, booleanIsMatch: false),
            "grid" => CompareInteger(value, 0, range, booleanIsMatch: false),// 0 = bitmap device, 1 = grid (terminal) device.
                                                                             // ---- <resolution> range features ------------------------------
            "resolution" => CompareResolution(value, range),
            "device-pixel-ratio" => CompareNumber(value, DeviceDppx, range),
            // ---- Discrete features ----------------------------------------
            "orientation" => DimensionDependent(Discrete(
                                value, range,
                                viewportHeight > viewportWidth ? "portrait" : "landscape",
                                ["portrait", "landscape"],
                                booleanContext: MediaMatch.Match)),
            "scan" => Discrete(value, range, "progressive", ["interlace", "progressive"], MediaMatch.Match),
            "update" => Discrete(value, range, "fast", ["none", "slow", "fast"], MediaMatch.Match),
            "overflow-block" => Discrete(value, range, "scroll", ["none", "scroll", "paged", "optional-paged"], MediaMatch.Match),
            "overflow-inline" => Discrete(value, range, "scroll", ["none", "scroll"], MediaMatch.Match),
            "pointer" or "any-pointer" => Discrete(value, range, "fine", ["none", "coarse", "fine"], MediaMatch.Match),
            "hover" or "any-hover" => Discrete(value, range, "hover", ["none", "hover"], MediaMatch.Match),
            "color-gamut" => Discrete(value, range, "srgb", ["srgb", "p3", "rec2020"], MediaMatch.Match),
            "dynamic-range" or "video-dynamic-range" => Discrete(value, range, "standard", ["standard", "high"], MediaMatch.Match),
            "scripting" => Discrete(value, range, "enabled", ["none", "initial-only", "enabled"], MediaMatch.Match),
            "display-mode" => Discrete(
                                value, range, "browser",
                                ["browser", "standalone", "minimal-ui", "fullscreen", "picture-in-picture"],
                                MediaMatch.Match),
            "forced-colors" => Discrete(value, range, "none", ["none", "active"], MediaMatch.NoMatch),
            "inverted-colors" => Discrete(value, range, "none", ["none", "inverted"], MediaMatch.NoMatch),
            "prefers-color-scheme" => Discrete(value, range, "light", ["light", "dark"], MediaMatch.Match),
            "prefers-contrast" => Discrete(
                                value, range, "no-preference",
                                ["no-preference", "less", "more", "custom"],
                                MediaMatch.NoMatch),
            "prefers-reduced-motion" => Discrete(value, range, "no-preference", ["no-preference", "reduce"], MediaMatch.NoMatch),
            "prefers-reduced-transparency" => Discrete(value, range, "no-preference", ["no-preference", "reduce"], MediaMatch.NoMatch),
            "prefers-reduced-data" => Discrete(value, range, "no-preference", ["no-preference", "reduce"], MediaMatch.NoMatch),
            _ => MediaMatch.Invalid,// <general-enclosed>: parses, but its value is unknown — which is
                                    // false, and stays false under `not`.
        };

        MediaMatch DimensionDependent(MediaMatch match) => pageSize?.Record(match) ?? match;
    }

    private static MediaMatch Matched(bool matches) => matches ? MediaMatch.Match : MediaMatch.NoMatch;

    // ---- Media Queries 4 range syntax --------------------------------------

    /// <summary>
    /// Parses a <c>&lt;mf-range&gt;</c> (Media Queries 4 §2.4), which the size features of a
    /// container query are written in too, into the feature name and the one or two bounds it
    /// asserts. Returns <see langword="false"/> when the condition holds
    /// no top-level comparison operator at all, which means it is a legacy
    /// <c>(name)</c>/<c>(name: value)</c> term for the caller to parse instead.
    /// <para>
    /// A condition that <em>does</em> carry an operator but does not form a valid range —
    /// three operators, a non-ident where the feature name belongs, mismatched directions
    /// in the two-sided form — yields <see langword="true"/> with an empty
    /// <paramref name="bounds"/>: it is malformed, not legacy, and the caller must not fall
    /// back to a parse that would read `width>0px` as the feature name `width>0px`.
    /// </para>
    /// </summary>
    internal static bool TryParseRangeCondition(
        string condition,
        out string name,
        out List<(MediaFeatureRange Range, string Value)> bounds)
    {
        name = string.Empty;
        bounds = [];

        var operators = new List<(int Start, int Length, MediaFeatureRange Range)>();
        for (var i = CssSyntax.FindTopLevelSeparator(condition, "<>=");
             i >= 0;
             i = CssSyntax.FindTopLevelSeparator(condition, "<>=", operators[^1].Start + operators[^1].Length))
        {
            var inclusive = condition[i] != '=' && i + 1 < condition.Length && condition[i + 1] == '=';
            var range = condition[i] switch
            {
                '<' => inclusive ? MediaFeatureRange.Max : MediaFeatureRange.LessThan,
                '>' => inclusive ? MediaFeatureRange.Min : MediaFeatureRange.GreaterThan,
                _ => MediaFeatureRange.Plain,
            };
            operators.Add((i, inclusive ? 2 : 1, range));
        }

        if (operators.Count == 0)
            return false;
        if (operators.Count > 2)
            return true; // malformed, and definitely not a legacy term

        // Split the condition on the operators into 2 or 3 operands.
        var operands = new List<string>();
        var cursor = 0;
        foreach (var (start, length, _) in operators)
        {
            operands.Add(condition[cursor..start].Trim());
            cursor = start + length;
        }
        operands.Add(condition[cursor..].Trim());

        if (operators.Count == 1)
        {
            var (left, right) = (operands[0], operands[1]);
            if (left.Length == 0 || right.Length == 0)
                return true;

            // `<mf-name> <op> <mf-value>` as written; `<mf-value> <op> <mf-name>`
            // asserts the same thing about the feature with the comparison reversed.
            if (IsMediaFeatureName(left))
                bounds.Add((operators[0].Range, right));
            else if (IsMediaFeatureName(right))
                bounds.Add((FlipComparison(operators[0].Range), left));
            else
                return true;

            name = (IsMediaFeatureName(left) ? left : right).ToLowerInvariant();
            return true;
        }

        // Two-sided: `<value> <lt> <name> <lt> <value>` or the `<gt>` form. Both
        // operators must point the same way — `(1px < width > 2px)` is malformed.
        var middle = operands[1];
        if (!IsMediaFeatureName(middle) || operands[0].Length == 0 || operands[2].Length == 0)
            return true;

        bool firstIsLess = operators[0].Range is MediaFeatureRange.LessThan or MediaFeatureRange.Max;
        bool secondIsLess = operators[1].Range is MediaFeatureRange.LessThan or MediaFeatureRange.Max;
        if (firstIsLess != secondIsLess
            || operators[0].Range == MediaFeatureRange.Plain
            || operators[1].Range == MediaFeatureRange.Plain)
        {
            return true;
        }

        name = middle.ToLowerInvariant();
        bounds.Add((FlipComparison(operators[0].Range), operands[0]));
        bounds.Add((operators[1].Range, operands[2]));
        return true;
    }

    /// <summary>
    /// The comparison that asserts the same thing when the feature moves from the right
    /// of the operator to the left: <c>100px &lt; width</c> is <c>width &gt; 100px</c>.
    /// </summary>
    private static MediaFeatureRange FlipComparison(MediaFeatureRange range) => range switch
    {
        MediaFeatureRange.Min => MediaFeatureRange.Max,
        MediaFeatureRange.Max => MediaFeatureRange.Min,
        MediaFeatureRange.GreaterThan => MediaFeatureRange.LessThan,
        MediaFeatureRange.LessThan => MediaFeatureRange.GreaterThan,
        _ => MediaFeatureRange.Plain,
    };

    /// <summary>
    /// Whether an operand is where the feature name goes rather than a value. Range syntax
    /// has no <c>min-</c>/<c>max-</c> spelling (<c>(min-width &gt; 5px)</c> is malformed), so
    /// those prefixes disqualify an operand here — otherwise it would silently become the
    /// feature it prefixes.
    /// </summary>
    private static bool IsMediaFeatureName(string operand) =>
        IsMediaIdent(operand)
        && !operand.StartsWith("min-", StringComparison.OrdinalIgnoreCase)
        && !operand.StartsWith("max-", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Applies the comparison a term asked for. <paramref name="equalityEpsilon"/> is the
    /// tolerance the plain (<c>=</c>) form uses; the ordered comparisons are exact, as they
    /// were before the strict operators existed.
    /// </summary>
    internal static MediaMatch CompareBound(
        double actual, double bound, MediaFeatureRange range, double equalityEpsilon) => range switch
    {
        MediaFeatureRange.Min => Matched(actual >= bound),
        MediaFeatureRange.Max => Matched(actual <= bound),
        MediaFeatureRange.GreaterThan => Matched(actual > bound),
        MediaFeatureRange.LessThan => Matched(actual < bound),
        _ => Matched(Math.Abs(actual - bound) < equalityEpsilon),
    };

    // ---- Media Queries 5 custom media queries ------------------------------

    /// <summary>
    /// The document's <c>@custom-media</c> definitions: name (with its <c>--</c> prefix) to
    /// the <c>&lt;media-query-list&gt;</c> it stands for, or to the <c>true</c>/<c>false</c>
    /// keyword. Custom media queries are document-global rather than order-dependent, so
    /// this is collected from every registered sheet before any query is evaluated, and a
    /// later definition of a name replaces an earlier one.
    /// </summary>
    internal sealed class CustomMediaRegistry
    {
        private readonly Dictionary<string, string> _definitions = new(StringComparer.Ordinal);

        internal static readonly CustomMediaRegistry Empty = new();

        internal int Count => _definitions.Count;

        internal void Define(string prelude)
        {
            // `@custom-media --name <media-query-list>` — the name is the first token.
            var text = prelude.Trim();
            if (!text.StartsWith("--", StringComparison.Ordinal))
                return;

            var split = text.IndexOfAny([' ', '\t', '\r', '\n', '(']);
            if (split <= 2)
                return;

            var name = text[..split].Trim();
            var query = text[split..].Trim();
            if (name.Length <= 2 || query.Length == 0)
                return;

            _definitions[name] = query;
        }

        internal bool TryGet(string name, out string query) => _definitions.TryGetValue(name, out query!);
    }

    /// <summary>
    /// Resolves <c>(--name)</c> to the query its <c>@custom-media</c> rule defined.
    /// An undefined name is unknown, not false — <see cref="MediaMatch.Invalid"/>, so it
    /// stays false under a leading <c>not</c>, exactly as <c>&lt;general-enclosed&gt;</c> does.
    /// A definition that reaches itself (directly or through another name) is a cycle, which
    /// Media Queries 5 §3 also makes invalid.
    /// </summary>
    private static MediaMatch EvaluateCustomMediaReference(
        string name,
        int viewportWidth,
        int viewportHeight,
        CustomMediaRegistry? customMedia,
        HashSet<string>? resolving,
        MediaPageSizeDependency? pageSize)
    {
        if (customMedia is null || !customMedia.TryGet(name, out var query))
            return MediaMatch.Invalid;

        if (query.Equals("true", StringComparison.OrdinalIgnoreCase))
            return MediaMatch.Match;
        if (query.Equals("false", StringComparison.OrdinalIgnoreCase))
            return MediaMatch.NoMatch;

        resolving ??= new HashSet<string>(StringComparer.Ordinal);
        if (!resolving.Add(name))
            return MediaMatch.Invalid;

        try
        {
            foreach (var q in CssSyntax.SplitTopLevel(query, ','))
            {
                if (EvaluateSingleMediaQuery(q, viewportWidth, viewportHeight, customMedia, resolving, pageSize)
                    == MediaMatch.Match)
                {
                    return MediaMatch.Match;
                }
            }
            return MediaMatch.NoMatch;
        }
        finally
        {
            resolving.Remove(name);
        }
    }

    // Boolean context ("(width)") is true when the feature's value is non-zero;
    // the min-/max- forms compare, the plain form is an equality test.
    private static MediaMatch CompareLength(
        string? value,
        double actual,
        MediaFeatureRange range,
        int viewportWidth,
        int viewportHeight)
    {
        if (value is null)
            return Matched(actual != 0);

        var px = CssLengthParser.ParseToPixels(value, viewportWidth, viewportHeight);
        if (double.IsNaN(px))
            return MediaMatch.Invalid;

        px = Math.Max(0, px);
        return CompareBound(actual, px, range, equalityEpsilon: 0.5);
    }

    private static MediaMatch CompareInteger(
        string? value,
        int actual,
        MediaFeatureRange range,
        bool booleanIsMatch)
    {
        if (value is null)
            return Matched(booleanIsMatch);

        if (!int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var bound))
            return MediaMatch.Invalid;

        // Both sides are integers, so |a − b| < 0.5 is exactly a == b.
        return CompareBound(actual, bound, range, equalityEpsilon: 0.5);
    }

    private static MediaMatch CompareNumber(string? value, double actual, MediaFeatureRange range)
    {
        if (value is null)
            return Matched(actual != 0);

        if (!double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var bound))
            return MediaMatch.Invalid;

        return CompareBound(actual, bound, range, equalityEpsilon: 1e-6);
    }

    // <ratio> = <number [0,∞]> [ / <number [0,∞]> ]? — a bare number is "n / 1".
    private static MediaMatch CompareRatio(string? value, double actual, MediaFeatureRange range)
    {
        if (value is null)
            return Matched(actual != 0);

        var slash = value.IndexOf('/');
        double numerator, denominator = 1;
        if (slash >= 0)
        {
            if (!double.TryParse(value[..slash].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out numerator) ||
                !double.TryParse(value[(slash + 1)..].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out denominator))
            {
                return MediaMatch.Invalid;
            }
        }
        else if (!double.TryParse(value.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out numerator))
        {
            return MediaMatch.Invalid;
        }

        if (numerator < 0 || denominator <= 0)
            return MediaMatch.Invalid;

        var bound = numerator / denominator;
        return CompareBound(actual, bound, range, equalityEpsilon: 1e-6);
    }

    // A discrete feature matches when its value equals the device's; a value
    // outside the feature's keyword set is malformed, not merely unmatched.
    private static MediaMatch Discrete(
        string? value,
        MediaFeatureRange range,
        string deviceValue,
        string[] allowed,
        MediaMatch booleanContext)
    {
        // Discrete features have no range form: `(min-orientation: portrait)` is
        // malformed.
        if (range != MediaFeatureRange.Plain)
            return MediaMatch.Invalid;

        if (value is null)
            return booleanContext;

        foreach (var candidate in allowed)
        {
            if (value.Equals(candidate, StringComparison.OrdinalIgnoreCase))
                return Matched(value.Equals(deviceValue, StringComparison.OrdinalIgnoreCase));
        }
        return MediaMatch.Invalid;
    }

    private static MediaMatch CompareResolution(string? value, MediaFeatureRange range)
    {
        if (value is null)
            return Matched(true); // a screen always has a resolution

        var v = value.Trim().ToLowerInvariant();
        double target;
        double actual;

        if (v.EndsWith("dppx", StringComparison.Ordinal) || v.EndsWith('x'))
        {
            var digits = v.EndsWith("dppx", StringComparison.Ordinal) ? v[..^4] : v[..^1];
            if (!double.TryParse(digits, NumberStyles.Float, CultureInfo.InvariantCulture, out target))
                return MediaMatch.Invalid;
            actual = DeviceDppx;
        }
        else if (v.EndsWith("dpcm", StringComparison.Ordinal))
        {
            if (!double.TryParse(v[..^4], NumberStyles.Float, CultureInfo.InvariantCulture, out target))
                return MediaMatch.Invalid;
            actual = DeviceDpi / 2.54;
        }
        else if (v.EndsWith("dpi", StringComparison.Ordinal))
        {
            if (!double.TryParse(v[..^3], NumberStyles.Float, CultureInfo.InvariantCulture, out target))
                return MediaMatch.Invalid;
            actual = DeviceDpi;
        }
        else
        {
            // A <resolution> must carry a unit; a bare number is malformed.
            return MediaMatch.Invalid;
        }

        return CompareBound(actual, target, range, equalityEpsilon: 1e-6);
    }

    // A media type or feature name must be a CSS <ident>: letters, digits,
    // hyphens, underscores and non-ASCII, never starting with a digit, nor with
    // a hyphen and a digit: -5px is a length.
    internal static bool IsMediaIdent(string value)
    {
        var start = value.StartsWith('-') ? 1 : 0;
        if (value.Length == 0 || (value.Length > start && char.IsAsciiDigit(value[start])))
            return false;

        foreach (var c in value)
        {
            if (!CssSyntax.IsNameCharacter(c))
                return false;
        }
        return true;
    }

    /// <summary>
    /// Files every <c>@custom-media</c> rule reachable in <paramref name="rules"/> into
    /// <paramref name="registry"/>, descending through conditional groups so a definition
    /// inside an <c>@media</c>/<c>@supports</c> block is still found. The nesting does not
    /// gate the definition: Media Queries 5 defines <c>@custom-media</c> only at the top
    /// level, so a nested one is already outside the grammar and treating it as global is
    /// the same answer as ignoring the group it sits in.
    /// </summary>
    internal static void CollectCustomMedia(IReadOnlyList<CssRule> rules, CustomMediaRegistry registry)
    {
        foreach (var rule in rules)
        {
            if (rule is not CssAtRule atRule)
                continue;

            if (atRule.Name.Equals("custom-media", StringComparison.OrdinalIgnoreCase))
                registry.Define(atRule.Prelude);
            else if (atRule.Rules is { Count: > 0 } nested)
                CollectCustomMedia(nested, registry);
        }
    }
}
