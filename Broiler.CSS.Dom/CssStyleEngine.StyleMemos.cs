using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Threading;
using Broiler.Dom;

namespace Broiler.CSS.Dom;

public sealed partial class CssStyleEngine
{
    private readonly record struct StyleCacheMode(bool QuirksMode, bool VisitedLinks);

    private const int PrintStyleCacheCapacity = 8;
    private readonly StyleMemos _screenStyleMemos = new();
    private readonly Dictionary<PrintPageSize, LinkedListNode<StyleMemos>> _printStyleMemos = [];
    private readonly LinkedList<StyleMemos> _printStyleRecency = new();
    private StyleMemos? _mostRecentPrintStyleMemos;

    private StyleMemos StyleMemosFor(RenderMode mode)
    {
        if (mode.PrintSize is not { } size)
            return _screenStyleMemos;

        // A render normally issues many consecutive queries at the same size. Finding the
        // latest group here is already a recency hit, without a lock or linked-list update.
        var latest = Volatile.Read(ref _mostRecentPrintStyleMemos);
        if (latest?.Size == size)
            return latest;

        lock (_sync)
        {
            if (_printStyleMemos.TryGetValue(size, out var node))
            {
                _printStyleRecency.Remove(node);
                _printStyleRecency.AddFirst(node);
            }
            else
            {
                if (_printStyleRecency.Count == PrintStyleCacheCapacity)
                {
                    var oldest = _printStyleRecency.Last!.Value;
                    oldest.Evicted = true;
                    _printStyleMemos.Remove(oldest.Size!.Value);
                    _printStyleRecency.RemoveLast();
                }

                node = _printStyleRecency.AddFirst(new StyleMemos(size));
                _printStyleMemos.Add(size, node);
            }

            Volatile.Write(ref _mostRecentPrintStyleMemos, node.Value);
            return node.Value;
        }
    }

    private sealed class StyleMemos(PrintPageSize? size = null)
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
        public readonly Dictionary<bool, Dictionary<string, CustomPropertyRegistration>> Registrations = [];
        public int RegistrationsGeneration { get; set; } = -1;

        private static ConcurrentDictionary<TKey, TValue> NewMemo<TKey, TValue>(PrintPageSize? size) where TKey : notnull =>
            // Writes already take _sync. Short-lived print groups can use a single internal lock.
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
}
