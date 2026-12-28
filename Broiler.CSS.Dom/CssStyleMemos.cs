using System.Collections.Concurrent;
using System.Collections.Generic;
using Broiler.Dom;

namespace Broiler.CSS.Dom;

internal readonly record struct StyleCacheMode(bool QuirksMode, bool VisitedLinks);

internal sealed class StyleMemos(PrintPageSize? size = null)
{
    public PrintPageSize? Size { get; } = size;

    // An in-flight cascade may still hold an evicted group. StoreIfCurrent leaves it detached.
    public bool Evicted { get; set; }

    public readonly ConcurrentDictionary<(DomElement Element, string? Pseudo, StyleCacheMode Mode), CssComputedStyle> Computed =
        NewMemo<(DomElement, string?, StyleCacheMode), CssComputedStyle>(size);
    public readonly ConcurrentDictionary<(DomElement Element, string? Pseudo, StyleCacheMode Mode), CssComputedStyle> Sparse =
        NewMemo<(DomElement, string?, StyleCacheMode), CssComputedStyle>(size);
    public readonly ConcurrentDictionary<(DomElement Element, string? Pseudo, bool IncludeInline, StyleCacheMode Mode), CascadedDeclarations> Declared =
        NewMemo<(DomElement, string?, bool, StyleCacheMode), CascadedDeclarations>(size);
    public readonly ConcurrentDictionary<(DomElement Element, string? Pseudo, bool IncludeInline, StyleCacheMode Mode), IReadOnlyDictionary<string, string>> Cascaded =
        NewMemo<(DomElement, string?, bool, StyleCacheMode), IReadOnlyDictionary<string, string>>(size);
    public readonly ConcurrentDictionary<(DomElement Element, StyleCacheMode Mode), IReadOnlyDictionary<string, string>> CustomProperties =
        NewMemo<(DomElement, StyleCacheMode), IReadOnlyDictionary<string, string>>(size);
    public readonly ConcurrentDictionary<(DomElement Element, StyleCacheMode Mode), string?> TextColors =
        NewMemo<(DomElement, StyleCacheMode), string?>(size);
    public readonly ConcurrentDictionary<(DomElement Element, StyleCacheMode Mode), bool> DarkSchemes =
        NewMemo<(DomElement, StyleCacheMode), bool>(size);
    public readonly ConcurrentDictionary<(DomElement Element, StyleCacheMode Mode), CssFontSize> FontSizes =
        NewMemo<(DomElement, StyleCacheMode), CssFontSize>(size);

    // These are accessed under the engine lock.
    public readonly Dictionary<(DomElement Element, StyleCacheMode Mode), CssFlow> Flows = [];
    public readonly Dictionary<DomElement, HashSet<(string? Pseudo, StyleCacheMode Mode)>> Variants = [];
    public readonly Dictionary<bool, Dictionary<string, CssCustomProperties.CustomPropertyRegistration>> Registrations = [];
    public int RegistrationsGeneration { get; set; } = -1;

    private static ConcurrentDictionary<TKey, TValue> NewMemo<TKey, TValue>(PrintPageSize? size) where TKey : notnull =>
        // Writes already take CssStyleCache.Sync. Short-lived print groups can use a single internal lock.
        size is null ? new() : new(concurrencyLevel: 1, capacity: 31);

    public void Invalidate(DomElement element)
    {
        Remove(element, pseudo: null, mode: default);
        if (Variants.Remove(element, out var variants))
        {
            foreach (var (pseudo, mode) in variants)
                Remove(element, pseudo, mode);
        }
    }

    private void Remove(DomElement element, string? pseudo, StyleCacheMode mode)
    {
        Computed.TryRemove((element, pseudo, mode), out _);
        Sparse.TryRemove((element, pseudo, mode), out _);
        Declared.TryRemove((element, pseudo, false, mode), out _);
        Declared.TryRemove((element, pseudo, true, mode), out _);
        Cascaded.TryRemove((element, pseudo, false, mode), out _);
        Cascaded.TryRemove((element, pseudo, true, mode), out _);

        if (pseudo is not null)
            return;

        CustomProperties.TryRemove((element, mode), out _);
        TextColors.TryRemove((element, mode), out _);
        DarkSchemes.TryRemove((element, mode), out _);
        FontSizes.TryRemove((element, mode), out _);
        Flows.Remove((element, mode));
    }

    public void ClearResults()
    {
        Computed.Clear();
        Sparse.Clear();
        Declared.Clear();
        Cascaded.Clear();
        CustomProperties.Clear();
        TextColors.Clear();
        DarkSchemes.Clear();
        FontSizes.Clear();
        Flows.Clear();
        Variants.Clear();
    }
}

// The per-thread inputs a cached result depends on. CssDocumentMode.QuirksMode (which
// declarations are valid) and CssPagedMedia (the media type, and the page area the width/height
// features read) are [ThreadStatic] render levers, while every memo and rule index here is shared
// by all threads — so each result is keyed by the mode it was computed under. Keying rather than
// invalidating on a mode change is the point: two threads styling in different modes at once
// would otherwise keep reading each other's results between invalidations.
// A visited link's visited style is a cascade of its own (CssVisitedLinkMatching), keyed apart like
// the others; the rule index does not depend on it, so it is built without it.
internal readonly record struct PrintPageSize(int Width, int Height);

internal readonly record struct RenderMode(bool QuirksMode, int PageWidth, int PageHeight, bool VisitedLinks)
{
    public PrintPageSize? PrintSize => PageWidth > 0 ? new(PageWidth, PageHeight) : null;
    public StyleCacheMode CacheMode => new(QuirksMode, VisitedLinks);

    public static RenderMode Current => CssPagedMedia.Active
        ? new RenderMode(CssDocumentMode.QuirksMode, CssPagedMedia.Width, CssPagedMedia.Height, CssVisitedLinkMatching.Active)
        : new RenderMode(CssDocumentMode.QuirksMode, 0, 0, CssVisitedLinkMatching.Active);
}
