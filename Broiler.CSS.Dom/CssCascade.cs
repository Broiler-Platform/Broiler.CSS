using System;
using System.Collections.Generic;
using System.Linq;

namespace Broiler.CSS.Dom;

/// <summary>
/// Cascade origin of a stylesheet, ordered from weakest to strongest for
/// normal (non-important) declarations. Importance reverses the user-agent and
/// author bands per CSS Cascade Level 4 §6.
/// </summary>
public enum CssOrigin
{
    /// <summary>The browser's built-in user-agent stylesheet.</summary>
    UserAgent,

    /// <summary>User-provided styles (for example, an accessibility override sheet).</summary>
    User,

    /// <summary>Author styles from the document's own stylesheets and inline styles.</summary>
    Author,
}

/// <summary>
/// Host-provided environment used to resolve environment-dependent CSS such as
/// media queries and viewport-relative lengths. Parsing never needs this; only
/// computation does, keeping <see cref="Broiler.CSS"/> environment-free.
/// </summary>
public readonly record struct CssEnvironment(int ViewportWidth, int ViewportHeight)
{
    /// <summary>A headless 0×0 environment, matching the bridge's default scope.</summary>
    public static readonly CssEnvironment Headless = new(0, 0);
}

/// <summary>
/// An immutable snapshot of an element's computed style. Property names are
/// stored case-insensitively and values are already cascade-resolved,
/// inheritance-applied, shorthand-expanded, and backfilled with initial values.
/// </summary>
/// <remarks>
/// A flow-relative longhand, such as <c>margin-inline-start</c>, has the value of the physical one that it stands
/// for on the element, whichever of the two is declared, if any.
/// </remarks>
public sealed class CssComputedStyle(IReadOnlyDictionary<string, string> properties)
{
    /// <summary>
    /// The flow of the element, by which the style finds its flow-relative longhands. They are not in the map: there
    /// are 40 of them, every element of a page gets a style, and hardly any is asked for one. Null for a style that
    /// has only those in its map, such as the sparse projection.
    /// </summary>
    internal CssFlow? Flow { get; init; }

    /// <summary>The computed property name/value pairs, each name once.</summary>
    public IEnumerable<KeyValuePair<string, string>> Properties =>
        Flow is null ? properties : properties.Concat(FlowRelativeProperties(Flow));

    /// <summary>
    /// Returns the computed value of <paramref name="propertyName"/>, or the empty
    /// string when it is absent (CSSOM <c>getPropertyValue</c> semantics).
    /// </summary>
    public string GetPropertyValue(string propertyName)
    {
        if (propertyName is null)
            return string.Empty;

        if (properties.TryGetValue(propertyName, out var value))
            return value;

        return Flow?.PhysicalNameOf(propertyName) is { } physical
            ? properties.GetValueOrDefault(physical, string.Empty)
            : string.Empty;
    }

    private IEnumerable<KeyValuePair<string, string>> FlowRelativeProperties(CssFlow flow)
    {
        foreach (var (logical, physical) in flow.Longhands)
        {
            if (properties.TryGetValue(physical, out var value))
                yield return KeyValuePair.Create(logical, value);
        }
    }

    /// <summary>
    /// The map that the style is made of, without what it finds by its <see cref="Flow"/>. A style that inherits from
    /// this one goes by the physical names.
    /// </summary>
    internal IReadOnlyDictionary<string, string> AsMap() => properties;

    /// <summary>The empty computed style, returned for missing or detached elements.</summary>
    public static readonly CssComputedStyle Empty = 
        new(new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase));
}
