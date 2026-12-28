using Broiler.Dom;

namespace Broiler.CSS.Dom;

/// <summary>
/// A registered style sheet, its origin, and the root of the tree it belongs to and the element it comes
/// from, if it was given them.
/// </summary>
internal readonly record struct StyleSheetEntry(
    CssStyleSheet Sheet, CssOrigin Origin, DomNode? Tree = null, DomElement? Owner = null);
