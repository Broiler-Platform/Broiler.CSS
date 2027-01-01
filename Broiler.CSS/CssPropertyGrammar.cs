using System;
using System.Buffers;
using System.Collections.Frozen;
using System.Collections.Generic;
using System.Text;

namespace Broiler.CSS;

/// <summary>Tells which values a property takes, and which words in one are keywords.</summary>
public static partial class CssPropertyGrammar
{
    private static readonly FrozenDictionary<string, Lazy<CssValueGrammar>> Grammars = ReadDefinitions();

    private static readonly SearchValues<char> CapitalsAndEscapes = SearchValues.Create(@"ABCDEFGHIJKLMNOPQRSTUVWXYZ\");

    /// <summary>The names that have a definition: those of properties, and those of types in angle brackets.</summary>
    internal static IEnumerable<string> Names => Grammars.Keys;

    /// <summary>The definition of <paramref name="name"/>, which is one of <see cref="Names"/>.</summary>
    internal static CssValueGrammar Find(string name) => Grammars[name].Value;

    /// <summary>
    /// Whether <paramref name="property"/> takes <paramref name="value"/>, or null if the property is not known here. What
    /// every property takes, such as <c>inherit</c>, is left to the caller.
    /// </summary>
    /// <remarks>
    /// What a function such as <c>attr()</c> stands for shows only later, so a value with one in it passes. It does not where
    /// a property takes nothing but words: who reads one compares it with those that they know, and does better with a valid
    /// value that is declared before it.
    /// </remarks>
    public static bool? Allows(string property, string value)
    {
        ArgumentNullException.ThrowIfNull(property);
        ArgumentNullException.ThrowIfNull(value);

        if (GrammarOf(property) is not { } grammar)
            return null;

        return CssValuePart.Read(value) is { } parts ? grammar.Matches(parts) : !grammar.HasOnlyWords;
    }

    /// <summary>
    /// <paramref name="value"/>, which is one that <paramref name="property"/> takes, with its keywords and units in lower
    /// case and without escapes. They are the same in any case (CSS Values 4 §4.1), and who reads one can compare it then.
    /// </summary>
    /// <remarks>
    /// All else stays as it is written: strings, addresses, calculations, the names of functions, and the names that a page
    /// chooses, such as those of animations, fonts, counters and grid lines. The value of a property that is not known here
    /// stays as a whole, and so does one with a function such as <c>var()</c>, which has to be substituted first. What every
    /// property takes, such as <c>inherit</c>, is left to the caller.
    /// </remarks>
    public static string LowerKeywords(string property, string value)
    {
        ArgumentNullException.ThrowIfNull(property);
        ArgumentNullException.ThrowIfNull(value);

        // Every declaration is asked, and few have anything to change.
        if (!value.AsSpan().ContainsAny(CapitalsAndEscapes) || GrammarOf(property) is not { } grammar ||
            CssValuePart.Read(value) is not { } parts)
        {
            return value;
        }

        StringBuilder? lowered = null;
        var copied = 0;
        foreach (var part in grammar.FindKeywordsAndUnits(parts))
        {
            if (value.AsSpan()[part.Start..part.End].SequenceEqual(part.Text))
                continue;

            (lowered ??= new StringBuilder(value.Length)).Append(value, copied, part.Start - copied).Append(part.Text);
            copied = part.End;
        }

        return lowered is null ? value : lowered.Append(value, copied, value.Length - copied).ToString();
    }

    /// <summary>
    /// The definition of <paramref name="property"/>, or null if it has none. One with a vendor prefix takes what the plain
    /// one does, unless it has a definition of its own.
    /// </summary>
    private static CssValueGrammar? GrammarOf(string property) =>
        !property.StartsWith('<') && (Grammars.TryGetValue(property, out var grammar) ||
            Grammars.TryGetValue(CssPropertyNames.StripVendorPrefix(property), out grammar)) ? grammar.Value : null;

    private static FrozenDictionary<string, Lazy<CssValueGrammar>> ReadDefinitions()
    {
        var grammars = new Dictionary<string, Lazy<CssValueGrammar>>(StringComparer.OrdinalIgnoreCase);
        var lines = Definitions.ReplaceLineEndings("\n").Replace("\n ", " ").Split('\n', StringSplitOptions.RemoveEmptyEntries);
        foreach (var definition in lines)
        {
            if (definition.StartsWith("//", StringComparison.Ordinal))
                continue;

            var colon = definition.IndexOf(':');
            var text = definition[(colon + 1)..].Trim();
            var grammar = new Lazy<CssValueGrammar>(() => CssValueGrammar.Read(text, Find));
            foreach (var name in definition[..colon].Split(','))
                grammars.Add(name.Trim(), grammar);
        }

        return grammars.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);
    }
}
