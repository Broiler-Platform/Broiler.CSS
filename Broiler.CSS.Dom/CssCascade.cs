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
/// A color that is <c>currentcolor</c>, as that of a border is initially, reads as the color of the element.
/// </remarks>
public sealed class CssComputedStyle(IReadOnlyDictionary<string, string> properties)
{
    /// <summary>The property names, each with the value that <see cref="GetPropertyValue"/> returns.</summary>
    public IEnumerable<KeyValuePair<string, string>> Properties =>
        properties.Select(entry => KeyValuePair.Create(entry.Key, Resolve(properties, entry.Key, entry.Value)));

    /// <summary>
    /// Returns the computed value of <paramref name="propertyName"/>, or the empty
    /// string when it is absent (CSSOM <c>getPropertyValue</c> semantics).
    /// </summary>
    public string GetPropertyValue(string propertyName) =>
        propertyName is not null && properties.TryGetValue(propertyName, out var value)
            ? Resolve(properties, propertyName, value)
            : string.Empty;

    /// <summary>
    /// The style as an element inherits it, with each <c>currentcolor</c>: the element that inherits a border takes
    /// its own color for it, and not that of its parent (CSS Color 4).
    /// </summary>
    internal IReadOnlyDictionary<string, string> AsMap() => properties;

    /// <summary>
    /// The <paramref name="value"/> that <paramref name="property"/> has in <paramref name="style"/>, or the color
    /// there if it is a color and <c>currentcolor</c>.
    /// </summary>
    internal static string Resolve(IReadOnlyDictionary<string, string> style, string property, string value)
    {
        if (!value.Equals("currentcolor", StringComparison.OrdinalIgnoreCase) ||
            property.StartsWith("--", StringComparison.Ordinal) ||
            !(property.EndsWith("color", StringComparison.OrdinalIgnoreCase) ||
                property.Equals("fill", StringComparison.OrdinalIgnoreCase) ||
                property.Equals("stroke", StringComparison.OrdinalIgnoreCase)))
        {
            return value;
        }

        // A sparse style can leave an `inherit` to who asks for it, and has no color to give then.
        var color = style.GetValueOrDefault("color") ?? CssComputedDefaults.InitialValues["color"];
        return color.Equals("inherit", StringComparison.OrdinalIgnoreCase) ? value : color;
    }

    /// <summary>The empty computed style, returned for missing or detached elements.</summary>
    public static readonly CssComputedStyle Empty = 
        new(new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase));
}
