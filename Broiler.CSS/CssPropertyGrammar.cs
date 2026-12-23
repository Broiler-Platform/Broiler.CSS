using System;
using System.Collections.Frozen;
using System.Collections.Generic;

namespace Broiler.CSS;

/// <summary>Tells which values a property takes.</summary>
public static partial class CssPropertyGrammar
{
    private static readonly FrozenDictionary<string, Lazy<CssValueGrammar>> Grammars = ReadDefinitions();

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

        // One with a vendor prefix takes what the plain one does, unless it has a definition of its own.
        if (property.StartsWith('<') || (!Grammars.TryGetValue(property, out var grammar) &&
            !Grammars.TryGetValue(CssPropertyNames.StripVendorPrefix(property), out grammar)))
        {
            return null;
        }

        return CssValuePart.Read(value.ToLowerInvariant()) is { } parts
            ? grammar.Value.Matches(parts)
            : !grammar.Value.HasOnlyWords;
    }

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
