using System;
using System.Collections.Generic;
using Broiler.Dom;

namespace Broiler.CSS.Dom;

public sealed partial class CssStyleEngine
{
    // At most two idle maps per thread: the unvisited cascade can hold one while computing
    // visited colours in another. Removing a map from the pool gives reentrant cascades a
    // separate working map.
    [ThreadStatic]
    private static Dictionary<string, string>? _rendererScratch;

    [ThreadStatic]
    private static Dictionary<string, string>? _spareRendererScratch;

    private const int MaxRendererScratchCapacity = 128;

    private IReadOnlyDictionary<string, string> CreateRendererSnapshot(
        DomElement element, string? pseudoElement, bool includeInlineStyle)
    {
        Dictionary<string, string>? scratch = RentRendererScratch();
        try
        {
            ComputeCascadedStyle(element, pseudoElement, [], includeInlineStyle, scratch);
            if (!CssVisitedLinkMatching.Active && IsInsideVisitedLink(element))
                ApplyVisitedStyle(element, pseudoElement, includeInlineStyle, scratch);

            if (scratch.Count <= SmallPropertyMap.MaxCount)
                return SmallPropertyMap.Snapshot(scratch);

            // Large snapshots keep their dictionary for fast lookup. Ownership passes to the result.
            var result = scratch;
            scratch = null;
            return result;
        }
        finally
        {
            if (scratch is not null)
                ReturnRendererScratch(scratch);
        }
    }

    private void ApplyVisitedStyle(DomElement element, string? pseudoElement, bool includeInlineStyle,
        Dictionary<string, string> unvisited)
    {
        var visited = RentRendererScratch();
        try
        {
            using (CssVisitedLinkMatching.Enter())
                ComputeCascadedStyle(element, pseudoElement, [], includeInlineStyle, visited);

            CssVisitedColors.TakeVisitedColors(unvisited, visited);
        }
        finally
        {
            ReturnRendererScratch(visited);
        }
    }

    private static Dictionary<string, string> RentRendererScratch()
    {
        var scratch = _rendererScratch;
        _rendererScratch = _spareRendererScratch;
        _spareRendererScratch = null;
        return scratch ?? new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
    }

    private static void ReturnRendererScratch(Dictionary<string, string> scratch)
    {
        if (scratch.Capacity > MaxRendererScratchCapacity)
            return;

        scratch.Clear();
        if (_rendererScratch is null)
            _rendererScratch = scratch;
        else
            _spareRendererScratch ??= scratch;
    }
}
