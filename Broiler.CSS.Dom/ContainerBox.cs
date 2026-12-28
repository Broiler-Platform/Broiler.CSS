using System;
using Broiler.Dom;

namespace Broiler.CSS.Dom;

/// <summary>
/// The axes that the size features of a query need a container to have. The inline axis is not among
/// them, as every size container has it. It is up to the writing mode of the container which of the two
/// physical axes that is.
/// </summary>
[Flags]
internal enum ContainerAxes
{
    None = 0,
    Width = 1,
    Height = 2,
    Block = 4,
}

/// <summary>
/// An element that is a size container, with its sizes, each null if it needs layout. An
/// <c>inline-size</c> container has no block axis.
/// </summary>
internal sealed record ContainerBox(DomElement Element, double? Width, double? Height, bool HasBlockAxis)
{
    /// <summary>
    /// Which of the two sizes is on its inline axis, or <see cref="ContainerAxes.None"/> while no query
    /// has asked: see <see cref="CssContainerQueries.InlineAxisOf"/>.
    /// </summary>
    public ContainerAxes InlineAxis { get; set; }
}
