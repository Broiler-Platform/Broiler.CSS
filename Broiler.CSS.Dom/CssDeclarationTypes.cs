namespace Broiler.CSS.Dom;

/// <summary>
/// A shorthand that is declared with a <c>var()</c> or an <c>env()</c>. Which part of the value each
/// longhand gets shows only when that is substituted. The cascade comes first, so in it the longhands
/// are pending (CSS Variables 1 §3.2). They used to get their part of the unsubstituted text, and
/// <c>border: var(--w) solid var(--c)</c> had the width for its color.
/// </summary>
internal sealed class PendingShorthand(string property, string value)
{
    public string Property => property;

    public string Value => value;

    /// <summary>
    /// The last value it was substituted to. The elements that share the declaration mostly come to the
    /// same one, which is then checked once. Any thread may set it, as it is replaced as a whole.
    /// </summary>
    public CheckedValue? Last { get; set; }
}

/// <summary>
/// The value a shorthand was substituted to, as <paramref name="Text"/>, and what it comes to in the
/// document mode it was checked in: <paramref name="Value"/>, or null if it is invalid.
/// </summary>
internal sealed record CheckedValue(string Text, bool QuirksMode, string? Value);

/// <summary>A declaration with what follows from it alone, whichever element it is for.</summary>
/// <param name="Value">
/// Its value with white space between any two parts, as layout splits it there, and with its keywords and units in lower
/// case. That of a custom property is as it is written.
/// </param>
/// <param name="IsValid">Whether its value is one for its property. If not, it does not count.</param>
/// <param name="Others">
/// What it sets besides its own property: the longhands of a shorthand, and the property by its other name, such
/// as that without a vendor prefix.
/// </param>
internal readonly record struct CheckedDeclaration(CssDeclaration Declaration, string Value, bool IsValid, Longhand[] Others);

/// <summary>What a declaration of a shorthand gives one of its longhands.</summary>
/// <param name="Value">Its part of the shorthand's text, or empty while it is pending.</param>
/// <param name="Shorthand">The shorthand it is pending on, or null.</param>
internal readonly record struct Longhand(string Name, string Value, PendingShorthand? Shorthand);
