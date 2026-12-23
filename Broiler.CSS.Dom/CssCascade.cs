using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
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
/// for on the element, whichever of the two is declared, if any. A color that is <c>currentcolor</c>, as that of a
/// border is initially, reads as the color of the element.
/// </remarks>
public sealed class CssComputedStyle(IReadOnlyDictionary<string, string> properties)
{
    /// <summary>
    /// The flow of the element, by which the style finds its flow-relative longhands. They are not in the map: there
    /// are 48 of them, every element of a page gets a style, and hardly any is asked for one. Null for a style that
    /// has only those in its map, such as the sparse projection.
    /// </summary>
    internal CssFlow? Flow { get; init; }

    /// <summary>
    /// The font size of the element, by which its children have theirs. The text in the map does not say what it goes back
    /// to. Not known for the sparse projection that leaves an <c>inherit</c> to who asks for it.
    /// </summary>
    internal CssFontSize FontSize { get; init; } = CssFontSize.Initial;

    /// <summary>
    /// The initial values of properties that the map leaves out if nothing sets them. These are more than a hundred, and
    /// styling took 15 % longer with a copy of them in each style.
    /// </summary>
    internal IReadOnlyDictionary<string, string> InitialValues { private get; init; } =
        ReadOnlyDictionary<string, string>.Empty;

    /// <summary>
    /// Which of these properties the map has, for a child to inherit them. Most styles have none.
    /// </summary>
    internal IReadOnlyList<string> RareNames { get; init; } = [];

    /// <summary>The property names, each once and with the value that <see cref="GetPropertyValue"/> returns.</summary>
    public IEnumerable<KeyValuePair<string, string>> Properties =>
        properties.Concat(InitialValues.Where(entry => !properties.ContainsKey(entry.Key)))
            .Concat(Flow is null ? [] : FlowRelativeProperties(Flow))
            .Select(entry => KeyValuePair.Create(entry.Key, Resolve(properties, entry.Key, entry.Value)));

    /// <summary>
    /// Returns the computed value of <paramref name="propertyName"/>, or the empty
    /// string when it is absent (CSSOM <c>getPropertyValue</c> semantics).
    /// </summary>
    public string GetPropertyValue(string propertyName)
    {
        if (propertyName is null)
            return string.Empty;

        var value = properties.GetValueOrDefault(propertyName) ?? ValueOf(Flow?.PhysicalNameOf(propertyName) ?? propertyName);
        return value is null ? string.Empty : Resolve(properties, propertyName, value);
    }

    /// <summary>What the map has for <paramref name="property"/>, or its initial value.</summary>
    private string? ValueOf(string property) =>
        properties.GetValueOrDefault(property) ?? InitialValues.GetValueOrDefault(property);

    /// <summary>The flow-relative longhands, each with the value of the physical one.</summary>
    private IEnumerable<KeyValuePair<string, string>> FlowRelativeProperties(CssFlow flow)
    {
        foreach (var (logical, physical) in flow.Longhands)
        {
            if (ValueOf(physical) is { } value)
                yield return KeyValuePair.Create(logical, value);
        }
    }

    /// <summary>
    /// The style as an element inherits it. It has each <c>currentcolor</c>: the element that inherits a border takes
    /// its own color for it, and not that of its parent (CSS Color 4). It does not have what this style finds by its
    /// <see cref="Flow"/>, as a side is inherited by its physical name.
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
