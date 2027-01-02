using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;

namespace Broiler.CSS.Dom;

// The shorthands that a style has as they are written, for the same reasons as border-radius (CssBorderRadius): the
// renderer takes them apart itself, and HtmlBridge writes the properties it finds into the inline styles of a page. So
// they are not in CssStyleEngine.ExpandShorthands either. But the renderer sets one property after the other, and knows
// nothing of the cascade. Where another declaration is for one of the longhands as well, the cascade has to decide
// between the two, and the shorthand competes for each longhand by itself.
internal static class CssWholeShorthands
{
    private static readonly string[] Gaps = ["row-gap", "column-gap"];

    /// <summary>
    /// The shorthands with all that they set, as in Chromium 159, each in the order in which a part of the value is for the
    /// first longhand that takes it.
    /// </summary>
    private static readonly (string Name, string[] Longhands)[] Shorthands =
    [
        ("flex", ["flex-grow", "flex-shrink", "flex-basis"]),
        ("flex-flow", ["flex-direction", "flex-wrap"]),
        ("gap", Gaps),
        ("grid-gap", Gaps),
        ("columns", ["column-count", "column-width", "column-height", "column-wrap"]),
        (TextDecoration, ["text-decoration-line", "text-decoration-thickness", "text-decoration-style", "text-decoration-color"]),
    ];

    internal const string TextDecoration = "text-decoration";

    internal static bool Contains(string property) =>
        Array.Exists(Shorthands, shorthand => CssKeywords.IsKeyword(property, shorthand.Name));

    /// <summary>
    /// Lets each of these shorthands in <paramref name="winners"/> compete for its longhands where something else sets one
    /// of them, too: a declaration for it, the other name of <c>gap</c>, or <c>all</c>. So does one that inherits, as the
    /// parent can have declared the longhands.
    /// </summary>
    /// <remarks>Not inlined for the reason in <see cref="CssAllShorthand.SpreadAll"/>.</remarks>
    [MethodImpl(MethodImplOptions.NoInlining)]
    internal static void FileLonghands(CascadeWinners winners)
    {
        foreach (var (name, longhands) in Shorthands)
        {
            // Once `gap` is filed, `grid-gap` finds its longhands.
            if (winners.TryGetValue(name, out var slot) &&
                (winners.ContainsKey(CssAllShorthand.All) || Array.Exists(longhands, winners.ContainsKey) ||
                    (name == "gap" && winners.ContainsKey("grid-gap")) || MayInherit(slot)))
            {
                CssDeclarationCascade.FileLonghands(winners, name, slot);
            }
        }

        // The keyword can be in the fallback of a var().
        static bool MayInherit(CascadeSlot? slot)
        {
            for (; slot is not null; slot = slot.NextTier)
            {
                if (slot.Value.Contains("inherit", StringComparison.OrdinalIgnoreCase))
                    return true;
            }

            return false;
        }
    }

    /// <summary>
    /// Gives <paramref name="computed"/>, a style whose cascade has the <paramref name="declared"/> values, the longhands of
    /// each of these shorthands that it has. A script can ask for them, and a child can inherit them. The shorthand stays as
    /// it is written.
    /// </summary>
    internal static void CompleteLonghands(Dictionary<string, string> computed, IReadOnlyDictionary<string, string> declared)
    {
        foreach (var (name, longhands) in Shorthands)
        {
            // Every style has the initial `text-decoration`, and finds the longhands of that by itself.
            if (!computed.TryGetValue(name, out var value) || value == CssPropertyDefaults.CssInitialValues.GetValueOrDefault(name))
                continue;

            if (Array.Exists(longhands, declared.ContainsKey))
            {
                // They have competed. One that is not there has been reset.
                foreach (var longhand in longhands)
                    computed.TryAdd(longhand, InitialValueOf(longhand));
            }
            else
            {
                AddLonghands(computed, name, value);
            }
        }
    }

    /// <summary>
    /// Leaves in <paramref name="computed"/>, a style for the renderer whose cascade has the <paramref name="declared"/>
    /// values, either the shorthand or its longhands. If they are there, the renderer would undo one if it came to the
    /// shorthand after it.
    /// </summary>
    internal static void GiveOnce(Dictionary<string, string> computed, IReadOnlyDictionary<string, string> declared)
    {
        foreach (var (name, longhands) in Shorthands)
        {
            // One that is declared may be gone from the style, as it is initial.
            if (computed.ContainsKey(name) &&
                Array.Exists(longhands, longhand => computed.ContainsKey(longhand) || declared.ContainsKey(longhand)))
            {
                computed.Remove(name);
            }
        }

        // What these say is there by the new name, or has lost against that (CssInheritance.OtherNameOf).
        computed.Remove("grid-row-gap");
        computed.Remove("grid-column-gap");
    }

    /// <summary>Replaces <paramref name="name"/>, one of these shorthands, in <paramref name="style"/> by its longhands.</summary>
    internal static void TakeApart(Dictionary<string, string> style, string name)
    {
        if (style.Remove(name, out var value))
            AddLonghands(style, name, value);
    }

    private static void AddLonghands(Dictionary<string, string> style, string name, string value)
    {
        foreach (var (longhand, part, _) in CssDeclarationValues.ShorthandLonghands(name, value))
            style.TryAdd(longhand, part);
    }

    /// <summary>
    /// Adds the longhands of <paramref name="value"/>, which is valid and that of the <paramref name="property"/>, to
    /// <paramref name="map"/>, if this is one of these shorthands. One that is left out has its initial value.
    /// </summary>
    internal static void Split(Dictionary<string, string> map, string property, string value)
    {
        var (name, longhands) = Array.Find(Shorthands, shorthand => CssKeywords.IsKeyword(property, shorthand.Name));
        if (name is null)
            return;

        var parts = CssKeywords.IsCssWideKeyword(value)
            ? [.. longhands.Select(_ => value.Trim().ToLowerInvariant())]
            : SplitValue(name, longhands, value);
        for (var index = 0; index < parts?.Length; index++)
            map.TryAdd(longhands[index], parts[index] ?? InitialValueOf(longhands[index]));
    }

    private static string InitialValueOf(string longhand) => CssPropertyDefaults.InitialValuesOnDemand[longhand].Value;

    /// <summary>What <paramref name="value"/> has for each of the <paramref name="longhands"/>, or null if it cannot be read.</summary>
    private static string?[]? SplitValue(string shorthand, string[] longhands, string value)
    {
        var parts = CssShorthands.SplitCssValues(value, slash: shorthand == "columns");
        switch (shorthand)
        {
            case "gap" or "grid-gap":
                return parts.Length is 1 or 2 ? [parts[0], parts[^1]] : null;

            case "flex":
                // What it leaves out is not initial (CSS Flexbox 1 §7.1.1).
                if (parts is [var only] && CssKeywords.IsKeyword(only, "none"))
                    return ["0", "0", "auto"];
                return Distribute(parts, longhands) is [var grow, var shrink, var basis] ? [grow ?? "1", shrink ?? "1", basis ?? "0%"] : null;

            case "columns":
                // The height is behind a slash (CSS Multi-column 2 §columns). An `auto` before that can be for either of the
                // other two, and is what both are anyway.
                var slash = Array.IndexOf(parts, "/");
                var (size, height) = slash < 0 ? (parts, null) : (parts[..slash], string.Join(' ', parts[(slash + 1)..]));
                if (Distribute(Array.FindAll(size, static part => !CssKeywords.IsKeyword(part, "auto")), longhands) is not { } columns)
                    return null;

                columns[2] = height;
                return columns;

            default:
                return Distribute(parts, longhands);
        }
    }

    /// <summary>
    /// Gives each of the <paramref name="parts"/> to the first of the <paramref name="longhands"/> that takes it, behind what
    /// that has already: <c>underline overline</c> is one value. Null if none takes it.
    /// </summary>
    private static string?[]? Distribute(string[] parts, string[] longhands)
    {
        var values = new string?[longhands.Length];
        foreach (var part in parts)
        {
            var at = 0;
            while (at < longhands.Length && CssPropertyGrammar.Allows(longhands[at], With(values[at], part)) != true)
                at++;

            if (at == longhands.Length)
                return null;

            values[at] = With(values[at], part);
        }

        return values;

        static string With(string? before, string part) => before is null ? part : $"{before} {part}";
    }
}
