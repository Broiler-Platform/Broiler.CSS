using System;
using System.Buffers;
using System.Collections.Frozen;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Text;

namespace Broiler.CSS;

/// <summary>Tells which values a property takes.</summary>
public static partial class CssPropertyGrammar
{
    private static readonly FrozenDictionary<string, Lazy<CssValueGrammar>> Grammars = ReadDefinitions();

    /// <summary>Few values have any of these, and only such a value can have a keyword that is not in lower case.</summary>
    private static readonly SearchValues<char> CapitalsAndEscapes = SearchValues.Create("ABCDEFGHIJKLMNOPQRSTUVWXYZ\\");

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
    public static bool? Allows(string property, string value) => Allows(property, value, out _);

    /// <inheritdoc cref="Allows(string, string)"/>
    /// <param name="lowered">
    /// The value with its keywords and units in lower case, as browsers have them. A page can write them in any letter case, and
    /// with escapes, and who reads a style compares them with those that they know. A name that the page gives something, such
    /// as an animation, a counter or a line of a grid, is another one in another letter case, and stays as it is. So do strings,
    /// addresses and the names of functions, which browsers write as <c>translateX</c>. If the property does not take the value
    /// or is not known here, all of it is as it is.
    /// </param>
    public static bool? Allows(string property, string value, out string lowered)
    {
        ArgumentNullException.ThrowIfNull(property);
        ArgumentNullException.ThrowIfNull(value);

        lowered = value;
        if (!TryFind(property, out var grammar))
            return null;

        var places = value.AsSpan().ContainsAny(CapitalsAndEscapes) ? new List<Range>() : null;
        if (CssValuePart.Read(value, places) is not { } parts)
            return !grammar.Value.HasOnlyWords;
        if (!grammar.Value.Matches(parts))
            return false;

        if (places is not null)
            lowered = LowerKeywords(value, parts, places, grammar.Value);
        return true;
    }

    /// <summary>The <paramref name="value"/> with its keywords and units in lower case.</summary>
    /// <param name="parts">The parts of <paramref name="value"/>, which is one of <paramref name="grammar"/>.</param>
    /// <param name="places">Where they are in there.</param>
    private static string LowerKeywords(string value, CssValuePart[] parts, List<Range> places, CssValueGrammar grammar)
    {
        StringBuilder? lowered = null;
        int next = 0, copied = 0;
        var isMarked = false;
        Lower(parts);
        return lowered is null ? value : lowered.Append(value, copied, value.Length - copied).ToString();

        void Lower(CssValuePart[] list)
        {
            for (var index = 0; index < list.Length; index++)
            {
                if (list[index].Arguments is { } arguments)
                    Lower(arguments.Parts);
                if (!list[index].HasPlace)
                    continue;

                var place = places[next++];
                if (value.AsSpan()[place].SequenceEqual(list[index].Text))
                    continue;

                // To tell keywords from names takes some time, and mostly it is a color or an address that has capitals.
                if (list[index].IsWord && !isMarked)
                {
                    grammar.MarkKeywords(parts);
                    isMarked = true;
                }

                if (list[index].Kind == CssValuePartKind.Word)
                    continue;

                (lowered ??= new StringBuilder(value.Length)).Append(value, copied, place.Start.Value - copied).Append(list[index].Text);
                copied = place.End.Value;
            }
        }
    }

    /// <summary>Whether there is a property of that name here.</summary>
    internal static bool IsKnown(string property) => TryFind(property, out _);

    private static bool TryFind(string property, [NotNullWhen(true)] out Lazy<CssValueGrammar>? grammar)
    {
        // One with a vendor prefix takes what the plain one does, unless it has a definition of its own.
        grammar = null;
        return !property.StartsWith('<') && (Grammars.TryGetValue(property, out grammar) ||
            Grammars.TryGetValue(CssPropertyNames.StripVendorPrefix(property), out grammar));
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
