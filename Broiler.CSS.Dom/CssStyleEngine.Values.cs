using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace Broiler.CSS.Dom;

// Value resolution for the cascade/computed-style engine: the CSS-wide keywords,
// var() and env() substitution, and relative font weights. Like Shorthands,
// Validation and MediaQueries, which hold the other value transforms, these work on
// strings and string dictionaries, never on the DOM, so they are deterministic and
// unit-testable in isolation.
public sealed partial class CssStyleEngine
{
    private const int MaxCustomPropertyResolutionPasses = 4;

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
    // `var(`) and is scrubbed from any non-custom property before output.
    // Uses U+FFFF/U+FFFE noncharacters so it can never collide with real CSS.
    private const string CustomPropertyInvalidMarker = "￿￾css-guaranteed-invalid￾￿";

    // ---- CSS-wide keywords -------------------------------------------------

    private static void ResolveCssWideKeywordProperties(
        IDictionary<string, string> computed,
        Lazy<IReadOnlyDictionary<string, string>?> parentProps)
    {
        // "inherit" is preserved here: it is folded to the parent's computed value
        // after shorthand expansion (FoldInheritKeyword), which is the only point
        // at which a `font: inherit` has become the longhands it stands for.
        foreach (var (key, value) in SnapshotWhere(computed, static (key, value) =>
            !IsCustomProperty(key) && IsCssWideKeyword(value) && !IsKeyword(value, "inherit")))
        {
            // `unset` and the revert keywords inherit an inherited property; `initial` never does.
            var replacement = !IsKeyword(value, "initial") && IsInheritedCssProperty(key) &&
                parentProps.Value is { } parent && parent.TryGetValue(key, out var inherited)
                ? inherited
                : CssInitialValues.GetValueOrDefault(key);

            if (string.IsNullOrWhiteSpace(replacement))
                computed.Remove(key);
            else
                computed[key] = replacement;
        }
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
    /// The entries of <paramref name="map"/> that pass <paramref name="test"/>, all taken before the
    /// first is returned, so that the caller can change the map. Most maps have none, which costs no list.
    /// </summary>
    private static IEnumerable<KeyValuePair<string, string>> SnapshotWhere(
        IDictionary<string, string> map, Func<string, string, bool> test)
    {
        List<KeyValuePair<string, string>>? found = null;
        foreach (var entry in map)
        {
            if (test(entry.Key, entry.Value))
                (found ??= []).Add(entry);
        }

        return found ?? (IEnumerable<KeyValuePair<string, string>>)[];
    }

    // ---- var() resolution --------------------------------------------------

    private static void ResolveKnownCustomProperties(IDictionary<string, string> computed)
    {
        foreach (var (key, value) in SnapshotWhere(computed, static (key, value) =>
            !IsCustomProperty(key) && ContainsSubstitutionFunction(value)))
        {
            var resolved = ResolveKnownCustomProperties(value, computed);
            // A non-custom property whose value overflowed substitution is
            // guaranteed-invalid; drop it (it never reaches the renderer) so the
            // marker can't leak into output. An empty custom property leaves the space
            // around its reference, which is no part of a value at either end.
            computed[key] = resolved == CustomPropertyInvalidMarker ? string.Empty : resolved.Trim();
        }
    }

    private static string ResolveKnownCustomProperties(
        string value,
        IDictionary<string, string> computed,
        int depth = 0,
        HashSet<string>? visiting = null)
    {
        if (string.IsNullOrEmpty(value)
            || depth >= 8
            || !ContainsSubstitutionFunction(value))
        {
            return value;
        }

        var sb = new StringBuilder(value.Length);
        bool changed = false;
        int position = 0;

        while (position < value.Length)
        {
            int fnIndex = FindNextSubstitutionFunction(value, position, out bool isEnv);
            if (fnIndex < 0)
            {
                sb.Append(value, position, value.Length - position);
                break;
            }

            sb.Append(value, position, fnIndex - position);

            // Both "var(" and "env(" carry a 3-character name before the '('.
            int openParenIndex = fnIndex + 3;
            int closeParenIndex = FindMatchingClosingParen(value, openParenIndex);
            if (closeParenIndex < 0)
            {
                string inner = value[(openParenIndex + 1)..];
                string recovered = isEnv
                    ? ResolveEnvFunction(inner, computed, depth + 1, visiting)
                    : ResolveVarFunction(inner, computed, depth + 1, visiting);
                if (recovered == $"{(isEnv ? "env" : "var")}({inner})")
                {
                    sb.Append(value, fnIndex, value.Length - fnIndex);
                }
                else if (recovered == CustomPropertyInvalidMarker)
                {
                    return CustomPropertyInvalidMarker;
                }
                else
                {
                    sb.Append(recovered);
                    changed = true;
                }
                break;
            }

            string function = value.Substring(fnIndex, closeParenIndex - fnIndex + 1);
            string functionInner =
                value.Substring(openParenIndex + 1, closeParenIndex - openParenIndex - 1);
            string replacement = isEnv
                ? ResolveEnvFunction(functionInner, computed, depth + 1, visiting)
                : ResolveVarFunction(functionInner, computed, depth + 1, visiting);

            if (replacement == function)
            {
                sb.Append(function);
            }
            else if (replacement == CustomPropertyInvalidMarker)
            {
                // A nested substitution was guaranteed-invalid; the whole value
                // is too. Propagate the marker rather than embedding it.
                return CustomPropertyInvalidMarker;
            }
            else
            {
                sb.Append(replacement);
                changed = true;
            }

            // Guard against exponential blowup of non-cyclic var() chains: once
            // the accumulated substitution exceeds the bound the value is
            // guaranteed-invalid, which the referencing var() fallbacks and the
            // non-custom-property scrub then treat as such.
            if (sb.Length > MaxResolvedCustomPropertyValueLength)
                return CustomPropertyInvalidMarker;

            position = closeParenIndex + 1;
        }

        return changed ? sb.ToString() : value;
    }

    private static string ResolveVarFunction(
        string inner,
        IDictionary<string, string> computed,
        int depth,
        HashSet<string>? visiting = null)
    {
        string propertyName = inner.Trim();
        string fallback = string.Empty;
        bool hasFallback = false;

        int commaIndex = FindTopLevelChar(inner, ',');
        if (commaIndex >= 0)
        {
            propertyName = inner[..commaIndex].Trim();
            fallback = inner[(commaIndex + 1)..].Trim();
            hasFallback = true;
        }

        if (!propertyName.StartsWith("--", StringComparison.Ordinal))
            return $"var({inner})";

        if (computed.TryGetValue(propertyName, out var propertyValue))
        {
            // Cycle detection (CSS Custom Properties §3): if this custom property is
            // already being resolved further up the chain, the reference forms a
            // dependency cycle. Every property in the cycle is invalid at
            // computed-value time, so substitute the guaranteed-invalid value
            // (empty) instead of recursing — without this the cyclic value is
            // re-expanded each pass and grows exponentially until the process runs
            // out of memory (WPT css-variables/css-properties-values-api cycles).
            visiting ??= new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (!visiting.Add(propertyName))
                return string.Empty;

            var resolved = ResolveKnownCustomProperties(propertyValue, computed, depth, visiting);
            visiting.Remove(propertyName);

            // A custom property that resolved to the guaranteed-invalid value
            // (empty because it is part of a cycle, or the overflow marker
            // because its substitution blew up) makes the referencing var() fall
            // back to its provided default when one exists (CSS Custom Properties §3).
            bool invalid = string.IsNullOrEmpty(resolved) || resolved == CustomPropertyInvalidMarker;
            if (invalid && hasFallback)
                return ResolveKnownCustomProperties(fallback, computed, depth, visiting);

            return resolved;
        }

        if (hasFallback)
            return ResolveKnownCustomProperties(fallback, computed, depth, visiting);

        return $"var({inner})";
    }

    // ---- env() resolution --------------------------------------------------

    // True when the value contains a var() or env() substitution function whose
    // resolution has been deferred to computed-value time.
    private static bool ContainsSubstitutionFunction(string? value) =>
        value is not null
        && (value.Contains("var(", StringComparison.OrdinalIgnoreCase)
            || value.Contains("env(", StringComparison.OrdinalIgnoreCase));

    // Index of the earliest var()/env() function at or after <paramref name="start"/>,
    // or -1 if neither occurs. <paramref name="isEnv"/> reports which one won.
    private static int FindNextSubstitutionFunction(string value, int start, out bool isEnv)
    {
        int varIndex = value.IndexOf("var(", start, StringComparison.OrdinalIgnoreCase);
        int envIndex = value.IndexOf("env(", start, StringComparison.OrdinalIgnoreCase);

        if (envIndex >= 0 && (varIndex < 0 || envIndex < varIndex))
        {
            isEnv = true;
            return envIndex;
        }

        isEnv = false;
        return varIndex;
    }

    // Resolves an env() reference (CSS Environment Variables §env). Broiler models
    // the UA-defined variables that have a fixed value in a headless desktop
    // context (the safe-area insets, which are 0px with no notch); any other name
    // is unknown. An unknown env() substitutes its comma-separated fallback when
    // one is present (which may itself contain var()/env()), and is otherwise
    // invalid at computed-value time — the guaranteed-invalid value, which resets
    // the referencing property to its initial value rather than reviving an
    // earlier cascaded declaration.
    private static string ResolveEnvFunction(
        string inner,
        IDictionary<string, string> computed,
        int depth,
        HashSet<string>? visiting = null)
    {
        string nameSpec = inner.Trim();
        string fallback = string.Empty;
        bool hasFallback = false;

        int commaIndex = FindTopLevelChar(inner, ',');
        if (commaIndex >= 0)
        {
            nameSpec = inner[..commaIndex].Trim();
            fallback = inner[(commaIndex + 1)..].Trim();
            hasFallback = true;
        }

        // A dimensional env() name may carry integer indices
        // (e.g. env(viewport-segment-width 0 0)); the leading identifier names it.
        string name = nameSpec;
        int firstWhitespace = nameSpec.IndexOfAny([' ', '\t', '\n', '\r', '\f']);
        if (firstWhitespace >= 0)
            name = nameSpec[..firstWhitespace];

        if (TryGetUaEnvironmentValue(name, out var uaValue))
            return uaValue;

        if (hasFallback)
            return ResolveKnownCustomProperties(fallback, computed, depth, visiting);

        return CustomPropertyInvalidMarker;
    }

    private static bool TryGetUaEnvironmentValue(string name, out string value)
    {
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

    private static int FindMatchingClosingParen(string value, int openParenIndex)
    {
        int depth = 0;
        for (int i = openParenIndex; i < value.Length; i++)
        {
            if (value[i] == '(')
                depth++;
            else if (value[i] == ')')
            {
                depth--;
                if (depth == 0)
                    return i;
            }
        }

        return -1;
    }

    private static int FindTopLevelChar(string value, char target)
    {
        int depth = 0;
        for (int i = 0; i < value.Length; i++)
        {
            if (value[i] == '(')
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
}
