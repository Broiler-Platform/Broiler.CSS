using System;
using System.Collections.Generic;

namespace Broiler.CSS.Dom;

/// <summary>What the steps of a computed style do to a map of property names and values in general.</summary>
internal static class CssPropertyMaps
{
    /// <summary>
    /// The entries of <paramref name="map"/> that pass <paramref name="test"/>, all taken before the
    /// first is returned, so that the caller can change the map. Most maps have none, which costs no list.
    /// </summary>
    internal static IEnumerable<KeyValuePair<string, string>> SnapshotWhere(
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

    internal static readonly IReadOnlyDictionary<string, string> EmptyReadOnlyMap =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
}
