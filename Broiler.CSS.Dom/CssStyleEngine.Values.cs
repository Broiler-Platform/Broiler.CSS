using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace Broiler.CSS.Dom;

// Value resolution for the cascade/computed-style engine: the CSS-wide keywords,
// var() and env() substitution, relative font weights, and writing modes. Like Shorthands,
// Validation and MediaQueries, which hold the other value transforms, these work on
// strings and string dictionaries, never on the DOM, so they are deterministic and
// unit-testable in isolation.
public sealed partial class CssStyleEngine
{
    // How deep the fallback of a var() or an env() may be nested in the fallback of another, and a light-dark() in
    // another one.
    private const int MaxFallbackNesting = 32;

    // CSS Custom Properties: a var() reference is substituted with the
    // referenced property's value, which may itself contain further var()s.
    // Non-cyclic chains where each property references a lower one twice
    // (--p2: var(--p1) var(--p1); --p3: var(--p2) var(--p2); …) expand
    // exponentially — the "billion laughs" pattern — and would exhaust memory
    // (WPT css-variables/variable-exponential-blowup). Browsers cap the
    // substituted length; once a property's resolved value exceeds this bound
    // it computes to the guaranteed-invalid value instead.
    private const int MaxResolvedCustomPropertyValueLength = 100_000;

    // Sentinel for the CSS "guaranteed-invalid value" produced when var()
    // substitution overflows the length bound. Distinct from a legitimately
    // empty custom property (`--x: ;`), which keeps its empty value: a
    // referencing var() with a fallback uses the fallback when the referenced
    // property is guaranteed-invalid, but uses the empty value when it is
    // merely empty. The marker propagates up unchanged (it contains no
    // `var(`) and a child inherits it. No caller sees it: CreateStyleMap makes
    // it empty.
    // Uses U+FFFF/U+FFFE noncharacters so it can never collide with real CSS.
    private const string CustomPropertyInvalidMarker = "￿￾css-guaranteed-invalid￾￿";

    // ---- CSS-wide keywords -------------------------------------------------

    private static void ResolveCssWideKeywordProperties(
        IDictionary<string, string> computed,
        Lazy<IReadOnlyDictionary<string, string>?> parentProps,
        bool forRenderer)
    {
        // "inherit" is preserved here: FoldInheritKeyword folds it to the parent's
        // computed value, which the sparse-inheritance projection leaves to its consumer.
        foreach (var (key, value) in SnapshotWhere(computed, static (key, value) =>
            !IsCustomProperty(key) && IsCssWideKeyword(value) && !IsKeyword(value, "inherit")))
        {
            if (forRenderer && RareInitialValues.TryGetValue(key, out var initial))
            {
                // It inherits what is not there. It can take a `currentcolor` for black, so it gets an initial one only in
                // place of another color.
                if (IsKeyword(value, "initial") && (initial != "currentcolor" || parentProps.Value?.ContainsKey(key) == true))
                    computed[key] = initial;
                else
                    computed.Remove(key);
                continue;
            }

            // `unset` inherits an inherited property; `initial` never does. A revert keyword is still here
            // only if nothing is below its declaration (CascadeSlot.RollBack), and is `unset` then.
            var replacement = !IsKeyword(value, "initial") && IsInheritedCssProperty(key) &&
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
            !IsKeyword(style, "none") && !IsKeyword(style, "hidden") && (!IsCssWideKeyword(style) || IsKeyword(style, "inherit")))
        {
            return "medium";
        }

        return CssInitialValues.GetValueOrDefault(property);
    }

    private static bool IsInheritedCssProperty(string property) =>
        CssInheritedProperties.Contains(property);

    private static bool IsCustomProperty(string name) => name.StartsWith("--", StringComparison.Ordinal);

    private static bool IsCssWideKeyword(string? value) =>
        IsKeyword(value, "initial") || IsKeyword(value, "inherit") || IsKeyword(value, "unset") ||
        IsKeyword(value, "revert") || IsKeyword(value, "revert-layer");

    private static bool IsKeyword(string? value, string keyword) =>
        value.AsSpan().Trim().Equals(keyword, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Whether an identifier, with its escapes resolved, is a CSS-wide keyword, so that it can be no name. White space
    /// is part of it: <c>\ initial</c> is none, where <see cref="IsCssWideKeyword"/> would trim. And
    /// <c>revert-rule</c> is one, which the engine does not support as a value.
    /// </summary>
    internal static bool IsReservedKeyword(string identifier) =>
        identifier.ToLowerInvariant() is "initial" or "inherit" or "unset" or "revert" or "revert-layer" or "revert-rule";

    /// <summary>
    /// The entries of <paramref name="map"/> that pass <paramref name="test"/>, all taken before the
    /// first is returned, so that the caller can change the map. Most maps have none, which costs no list.
    /// </summary>
    private static IEnumerable<KeyValuePair<string, string>> SnapshotWhere(
        IDictionary<string, string> map, Func<string, string, bool> test) =>
        map is Dictionary<string, string> dictionary
            ? CollectMatches(dictionary.GetEnumerator(), test)
            : CollectMatches(map.GetEnumerator(), test);

    // Keep Dictionary's struct enumerator unboxed and still support other dictionary implementations.
    private static IEnumerable<KeyValuePair<string, string>> CollectMatches<TEnumerator>(
        TEnumerator entries, Func<string, string, bool> test)
        where TEnumerator : IEnumerator<KeyValuePair<string, string>>
    {
        List<KeyValuePair<string, string>>? found = null;
        try
        {
            while (entries.MoveNext())
            {
                var entry = entries.Current;
                if (test(entry.Key, entry.Value))
                    (found ??= []).Add(entry);
            }
        }
        finally
        {
            entries.Dispose();
        }

        return found ?? (IEnumerable<KeyValuePair<string, string>>)[];
    }

    // ---- var() resolution --------------------------------------------------

    /// <summary>
    /// <paramref name="value"/> with its <c>var()</c> and <c>env()</c> functions substituted, or
    /// <see cref="CustomPropertyInvalidMarker"/> if that makes it invalid.
    /// </summary>
    /// <param name="valueOf">
    /// The value of a custom property. The marker makes the reference invalid unless it has a fallback.
    /// </param>
    /// <param name="isCustom">
    /// Whether <paramref name="value"/> is that of a custom property. What the end of a sheet left open in
    /// one, as in <c>--p: calc(1px</c>, is still open in the value that refers to it, and takes in what
    /// follows the <c>var()</c>. Only the end of another property's value closes it, as in Chromium.
    /// </param>
    private static string ResolveKnownCustomProperties(
        string value, Func<string, string> valueOf, int depth = 0, bool isCustom = false)
    {
        if (!ContainsSubstitutionFunction(value))
            return value;
        if (depth > MaxFallbackNesting)
            return CustomPropertyInvalidMarker;

        var sb = new StringBuilder(value.Length);
        bool invalid = false;
        // Whether a value that was put in leaves something open. Only the end of a sheet makes one that does.
        bool isOpen = false;
        int position = 0;

        while (position < value.Length)
        {
            if (SubstitutionSyntax.Find(value, position) is not { } function)
            {
                AppendTokens(sb, value.AsSpan(position));
                break;
            }

            AppendTokens(sb, value.AsSpan(position, function.Start - position));

            int end = EndOf(function, value);
            string arguments = value[(function.Open + 1)..end];
            string replacement = function.IsEnv
                ? ResolveEnvFunction(arguments, valueOf, depth + 1)
                : ResolveVarFunction(arguments, valueOf, depth + 1);

            if (replacement == CustomPropertyInvalidMarker)
            {
                // A nested substitution was guaranteed-invalid; the whole value
                // is too. The rest is still read, for the properties it refers to:
                // they may be in a cycle with this one.
                invalid = true;
            }
            else
            {
                AppendTokens(sb, replacement);
                isOpen = isOpen || (depth == 0 && !isCustom &&
                    !ReferenceEquals(CssSyntax.CloseOpenConstructs(replacement), replacement));
            }

            // Guard against exponential blowup of non-cyclic var() chains: once
            // the accumulated substitution exceeds the bound the value is
            // guaranteed-invalid, which the referencing var() fallbacks and the
            // non-custom-property scrub then treat as such.
            if (sb.Length > MaxResolvedCustomPropertyValueLength)
                return CustomPropertyInvalidMarker;

            position = end + 1;
        }

        if (invalid)
            return CustomPropertyInvalidMarker;
        return isOpen ? CssSyntax.CloseOpenConstructs(sb.ToString()) : sb.ToString();
    }

    /// <summary>
    /// Appends what is put in the place of a function, or what is next to one. A function stands for whole tokens. What
    /// touches it, as in <c>var(--a)0</c>, is another one, and white space keeps the two from being read as one. A
    /// calculation is no exception: it can become a number.
    /// </summary>
    private static void AppendTokens(StringBuilder sb, ReadOnlySpan<char> text)
    {
        if (sb.Length > 0 && text.Length > 0 &&
            (CssSyntax.IsNameCharacter(sb[^1]) || sb[^1] is '%' or ')') &&
            (CssSyntax.IsNameCharacter(text[0]) || text[0] is '.' or '+' or '%'))
        {
            sb.Append(' ');
        }

        sb.Append(text);
    }

    /// <summary>
    /// The index of the <c>)</c> that closes <paramref name="function"/>, or that of the end of
    /// <paramref name="value"/>, which closes it otherwise.
    /// </summary>
    private static int EndOf(SubstitutionSyntax.Function function, string value)
    {
        var close = CssSyntax.FindMatching(value, function.Open, '(', ')');
        return close < 0 ? value.Length : close;
    }

    private static string ResolveVarFunction(string inner, Func<string, string> valueOf, int depth)
    {
        var (name, fallback) = SplitFallback(inner);

        // The fallback stands in for a property that is missing or guaranteed-invalid, and not for
        // one that is merely empty.
        var propertyValue = valueOf(SubstitutionSyntax.CustomPropertyNameOf(name));
        return propertyValue == CustomPropertyInvalidMarker && fallback is not null
            ? ResolveKnownCustomProperties(fallback, valueOf, depth)
            : propertyValue;
    }

    /// <summary>
    /// The name in the arguments of a <c>var()</c> or an <c>env()</c>, and the fallback behind it, which is
    /// null if there is none. It can be empty.
    /// </summary>
    private static (string Name, string? Fallback) SplitFallback(string inner)
    {
        int commaIndex = FindTopLevelChar(inner, ',');
        return commaIndex < 0
            ? (inner.Trim(), null)
            : (inner[..commaIndex].Trim(), inner[(commaIndex + 1)..].Trim());
    }

    /// <summary>
    /// A <c>var()</c> for the property <paramref name="Name"/>, and in <paramref name="Next"/> the index of the
    /// first one behind it that is not in its fallback.
    /// </summary>
    internal readonly record struct CustomPropertyReference(string Name, int Next);

    // The references in a value follow from its text alone, and a rule gives the same one to many elements. To look for
    // them each time was a seventh of what it took to style a page with a sheet like Tailwind's, where a rule for `*`
    // declares many custom properties. The limit leaves room for a chain of ten thousand.
    private static readonly BoundedCache<string, CustomPropertyReference[]> ReferenceCache = new(limit: 16384);

    /// <summary>
    /// Every <c>var()</c> in <paramref name="value"/>, in the order in which
    /// <see cref="ResolveKnownCustomProperties"/> comes upon them. Those in a fallback follow the one that it
    /// belongs to, whether it is used or not.
    /// </summary>
    internal static CustomPropertyReference[] ReferencesIn(string value)
    {
        if (ReferenceCache.TryGetValue(value, out var cached))
            return cached;

        var references = new List<CustomPropertyReference>();
        Collect(value, depth: 0);
        cached = [.. references];
        ReferenceCache.Add(value, cached);
        return cached;

        void Collect(string value, int depth)
        {
            if (depth > MaxFallbackNesting)
                return;

            int position = 0;
            while (position < value.Length)
            {
                if (SubstitutionSyntax.Find(value, position) is not { } function)
                    return;

                int end = EndOf(function, value);
                position = end + 1;
                var (name, fallback) = SplitFallback(value[(function.Open + 1)..end]);
                if (function.IsEnv && TryGetUaEnvironmentValue(name, out _))
                    continue;

                int index = references.Count;
                if (!function.IsEnv)
                    references.Add(default);
                if (fallback is not null)
                    Collect(fallback, depth + 1);
                if (!function.IsEnv)
                    references[index] = new CustomPropertyReference(SubstitutionSyntax.CustomPropertyNameOf(name), references.Count);
            }
        }
    }

    // ---- env() resolution --------------------------------------------------

    // True when the value contains a var() or env() substitution function whose
    // resolution has been deferred to computed-value time.
    private static bool ContainsSubstitutionFunction(string? value) =>
        value is not null && SubstitutionSyntax.HasFunction(value);

    // Resolves an env() reference (CSS Environment Variables §env). Broiler models
    // the UA-defined variables that have a fixed value in a headless desktop
    // context (the safe-area insets, which are 0px with no notch); any other name
    // is unknown. An unknown env() substitutes its comma-separated fallback when
    // one is present (which may itself contain var()/env()), and is otherwise
    // invalid at computed-value time — the guaranteed-invalid value, which resets
    // the referencing property to its initial value rather than reviving an
    // earlier cascaded declaration.
    private static string ResolveEnvFunction(string inner, Func<string, string> valueOf, int depth)
    {
        var (name, fallback) = SplitFallback(inner);
        if (TryGetUaEnvironmentValue(name, out var uaValue))
            return uaValue;

        return fallback is null
            ? CustomPropertyInvalidMarker
            : ResolveKnownCustomProperties(fallback, valueOf, depth);
    }

    private static bool TryGetUaEnvironmentValue(string name, out string value)
    {
        // A dimensional env() name may carry integer indices
        // (e.g. env(viewport-segment-width 0 0)); the leading identifier names it.
        int firstWhitespace = name.IndexOfAny([' ', '\t', '\n', '\r', '\f']);
        if (firstWhitespace >= 0)
            name = name[..firstWhitespace];

        switch (name.ToLowerInvariant())
        {
            case "safe-area-inset-top":
            case "safe-area-inset-right":
            case "safe-area-inset-bottom":
            case "safe-area-inset-left":
            case "safe-area-max-inset-top":
            case "safe-area-max-inset-right":
            case "safe-area-max-inset-bottom":
            case "safe-area-max-inset-left":
                value = "0px";
                return true;
            default:
                value = string.Empty;
                return false;
        }
    }

    private static int FindTopLevelChar(string value, char target)
    {
        int depth = 0;
        for (int i = 0; i < value.Length; i++)
        {
            if (value[i] == '\\')
                i++;
            else if (value[i] == '(')
                depth++;
            else if (value[i] == ')')
                depth--;
            else if (value[i] == target && depth == 0)
                return i;
        }

        return -1;
    }

    // ---- Relative font-weight ---------------------------------------------

    private static void ResolveFontWeightKeywords(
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
    private static void ResolveWritingMode(IDictionary<string, string> computed)
    {
        // `inherit` is folded later, and in the sparse-inheritance projection not at all.
        if (!computed.TryGetValue("writing-mode", out var value) || IsKeyword(value, "inherit"))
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
    private static void ResolveOverlayKeyword(Dictionary<string, string> computed)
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
    private static void CompleteOverflow(Dictionary<string, string> computed)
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
}
