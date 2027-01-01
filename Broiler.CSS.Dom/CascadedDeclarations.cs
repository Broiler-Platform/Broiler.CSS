using System.Collections.Generic;

namespace Broiler.CSS.Dom;

/// <summary>
/// A flow-relative longhand that an element declares, and the physical one that it stands for there. The
/// cascade has only that.
/// </summary>
/// <param name="IsForRenderer">Whether the renderer gets it by this name: see <see cref="CssLogicalNames.NameForRenderer"/>.</param>
internal readonly record struct LogicalName(string Name, string Physical, bool IsForRenderer);

/// <summary>
/// The cascade-winning declared values of an element or a pseudo-element.
/// </summary>
/// <param name="Values">
/// The values as they are declared, with white space between their parts, and keywords and units in lower case. That of
/// a <paramref name="Pending"/> longhand is empty, as the shorthand's text does not say yet what it gets.
/// </param>
/// <param name="Pending">
/// The properties whose values wait for the <c>var()</c> of a shorthand, each with that shorthand. Null
/// if there are none.
/// </param>
/// <param name="Slots">
/// The slots of the values that need more than their text when their functions are substituted. One may come
/// to a revert keyword, and what is below it counts then (<see cref="CascadeSlot.MayRevert"/>). Another is
/// declared by a flow-relative name, by which it is checked and is found in a shorthand, or by <c>all</c>.
/// Null if there are none.
/// </param>
/// <param name="Logical">
/// The flow-relative longhands that are declared. The others have them by the names of the physical ones
/// they stand for. Null if there are none.
/// </param>
/// <param name="DeclaresAll">
/// Whether <c>all</c> is among them. The properties that have other declarations too have its value where it wins.
/// The rest are not there: see <see cref="NameFor"/>.
/// </param>
internal sealed record CascadedDeclarations(
    IReadOnlyDictionary<string, string> Values,
    IReadOnlyDictionary<string, PendingShorthand>? Pending,
    IReadOnlyDictionary<string, CascadeSlot>? Slots,
    IReadOnlyList<LogicalName>? Logical,
    bool DeclaresAll)
{
    /// <summary>Which of the <see cref="CssPropertyDefaults.RareInitialValues"/> are declared. Most elements have none.</summary>
    public IReadOnlyList<string> RareNames { get; init; } = [];

    /// <summary>
    /// The name by which <paramref name="property"/> has its value: its own, or <c>all</c> if nothing else sets it.
    /// </summary>
    public string NameFor(string property) =>
        DeclaresAll && !Values.ContainsKey(property) && CssAllShorthand.IsSetByAll(property) ? CssAllShorthand.All : property;

    /// <summary>
    /// The size container that the declarations make of the element, or null if no container query has
    /// found it to be one yet.
    /// </summary>
    /// <remarks>
    /// Every container rule an element may match asks about the same container again. Kept with the
    /// cascade, which the search has at hand, the container costs no look-up of its own, and is forgotten
    /// when the cascade is. Any thread may set it, to one that is the same as any other's.
    /// </remarks>
    public ContainerBox? Container { get; set; }
}
