using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;

namespace Broiler.CSS.Dom;

public sealed partial class CssStyleEngine
{
    // Owns an exact-sized array in cascade order. Small snapshots can scan their keys without
    // retaining a bucket array or spare dictionary capacity for every styled element.
    private sealed class SmallPropertyMap(KeyValuePair<string, string>[] entries) : IReadOnlyDictionary<string, string>
    {
        public const int MaxCount = 16;
        public static readonly SmallPropertyMap Empty = new([]);

        public static SmallPropertyMap Snapshot(Dictionary<string, string> properties)
        {
            if (properties.Count == 0)
                return Empty;

            var entries = new KeyValuePair<string, string>[properties.Count];
            var index = 0;
            foreach (var entry in properties)
                entries[index++] = entry;
            return new SmallPropertyMap(entries);
        }

        public int Count => entries.Length;

        public IEnumerable<string> Keys
        {
            get
            {
                foreach (var entry in entries)
                    yield return entry.Key;
            }
        }

        public IEnumerable<string> Values
        {
            get
            {
                foreach (var entry in entries)
                    yield return entry.Value;
            }
        }

        public string this[string key] =>
            TryGetValue(key, out var value) ? value : throw new KeyNotFoundException();

        public bool ContainsKey(string key) => IndexOf(key) >= 0;

        public bool TryGetValue(string key, [MaybeNullWhen(false)] out string value)
        {
            var index = IndexOf(key);
            value = index >= 0 ? entries[index].Value : null;
            return index >= 0;
        }

        private int IndexOf(string key)
        {
            ArgumentNullException.ThrowIfNull(key);
            for (var i = 0; i < entries.Length; i++)
            {
                if (string.Equals(entries[i].Key, key, StringComparison.OrdinalIgnoreCase))
                    return i;
            }

            return -1;
        }

        public IEnumerator<KeyValuePair<string, string>> GetEnumerator() =>
            ((IEnumerable<KeyValuePair<string, string>>)entries).GetEnumerator();

        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

        public Dictionary<string, string> Copy()
        {
            var copy = new Dictionary<string, string>(entries.Length, StringComparer.OrdinalIgnoreCase);
            foreach (var (key, value) in entries)
                copy.Add(key, value);
            return copy;
        }
    }
}
