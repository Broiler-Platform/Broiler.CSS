using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Linq;

namespace Broiler.CSS.Dom;

public sealed partial class CssStyleEngine
{
    // The element owns its ordinary properties. Its resolved custom properties are immutable after
    // publication and often shared by the entire subtree. The computed projection still exposes an
    // invalid custom property as present with an empty value, while var() uses the original marker.
    private sealed class ComputedStyleMap(
        Dictionary<string, string> properties,
        IReadOnlyDictionary<string, string> customProperties) : IReadOnlyDictionary<string, string>
    {
        public int Count => properties.Count + customProperties.Count;

        public IEnumerable<string> Keys => properties.Keys.Concat(customProperties.Keys);

        public IEnumerable<string> Values =>
            properties.Values.Concat(customProperties.Values.Select(ComputedCustomValue));

        public string this[string key] =>
            IsCustomProperty(key) ? ComputedCustomValue(customProperties[key]) : properties[key];

        public bool ContainsKey(string key) =>
            IsCustomProperty(key) ? customProperties.ContainsKey(key) : properties.ContainsKey(key);

        public bool TryGetValue(string key, [MaybeNullWhen(false)] out string value)
        {
            if (!IsCustomProperty(key))
                return properties.TryGetValue(key, out value);

            if (!customProperties.TryGetValue(key, out value))
                return false;

            value = ComputedCustomValue(value);
            return true;
        }

        public IEnumerator<KeyValuePair<string, string>> GetEnumerator()
        {
            foreach (var entry in properties)
                yield return entry;

            foreach (var (key, value) in customProperties)
                yield return new(key, ComputedCustomValue(value));
        }

        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

        public Dictionary<string, string> Copy()
        {
            var copy = new Dictionary<string, string>(Count, StringComparer.OrdinalIgnoreCase);
            foreach (var (key, value) in this)
                copy.Add(key, value);
            return copy;
        }

        private static string ComputedCustomValue(string value) =>
            value == CustomPropertyInvalidMarker ? string.Empty : value;
    }
}
