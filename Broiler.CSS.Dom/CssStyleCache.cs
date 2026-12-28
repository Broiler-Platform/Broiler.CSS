using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Broiler.Dom;

namespace Broiler.CSS.Dom;

/// <summary>The memoized styles of an engine, and what keeps a result that a change overtook from being stored.</summary>
internal sealed class CssStyleCache
{
    // Guards the fields that are read-modify-written as a unit: those of this cache, and of the engine _sheets,
    // _observedDocuments, _sheetGeneration, and the rule index. They have one lock, because a change of the sheets
    // clears the cache in one step with it. The engine is
    // re-entered concurrently: the HtmlBridge's GetComputedProps routes through this engine's
    // sparse projection, and JS continuations dispatched on ThreadPool threads run that
    // computed-style/geometry work concurrently with the main-thread layout pass — a plain
    // Dictionary/List corrupts under that race and aborts the process ("non-concurrent collections
    // must have exclusive access", WPT #1445; the sibling bridge memo maps were made concurrent for
    // the same reason in #1143). Critical sections are kept tight and NEVER span the cascade
    // computation, which calls back into the host (selector matching → DOM bridge → re-sync of this
    // engine's stylesheets); holding the lock across that re-entrant callback is unnecessary
    // (Monitor is reentrant per-thread) and would widen the critical section for no benefit.
    // Stylesheet snapshots + the cache-store generation guard make the lock-free compute window
    // self-consistent.
    //
    // The style memo lookups are NOT under this lock any more (multithreading item #12,
    // "shard the caches"). They were, and that made every cache probe on the cascade's hot path a
    // Monitor acquire — tolerable when one thread cascades, and the whole cost of the exercise once
    // N threads do, because a probe is the shortest possible critical section and therefore the one
    // with the worst work-to-synchronisation ratio. ConcurrentDictionary is the sharding the
    // roadmap asks for: per-bucket locks on write, lock-free reads. What did NOT change is the
    // generation-guard protocol — a cascade still captures Generation up front and the store
    // still happens under Sync so that "is this result still current" and "publish it" cannot be
    // split by a concurrent InvalidateAll. That guard is what makes the lock-free compute window
    // correct, so it survives the change deliberately rather than by omission.
    internal Lock Sync { get; } = new();

    // Bumped by InvalidateAll; a declared-cascade computation captures it up front and
    // only memoizes its result if it is unchanged at the end, so a mid-cascade
    // stylesheet re-sync (host callback during selector matching, see the _sheets
    // snapshot note in GetCascadedDeclarationMap) can never store a stale entry.
    internal int Generation { get; private set; }

    // Whether a memo has held a result since InvalidateAll last cleared them. It runs for every DOM change,
    // and a run of changes finds nothing to clear after the first. Asking the memos themselves is slow:
    // ConcurrentDictionary.IsEmpty takes every lock of an empty dictionary, and one that has held a
    // document's styles keeps hundreds of them.
    internal bool HasResults { get; private set; }

    // How many results have been stored since InvalidateAll last cleared them, less the elements that
    // InvalidateWithin has gone through since. Guarded by Sync.
    private int _unspentResults;

    private const int PrintStyleCacheCapacity = 8;
    private readonly StyleMemos _screenStyleMemos = new();
    private readonly Dictionary<PrintPageSize, LinkedListNode<StyleMemos>> _printStyleMemos = [];
    private readonly LinkedList<StyleMemos> _printStyleRecency = new();
    private StyleMemos? _mostRecentPrintStyleMemos;

    internal StyleMemos StyleMemosFor(RenderMode mode)
    {
        if (mode.PrintSize is not { } size)
            return _screenStyleMemos;

        // A render normally issues many consecutive queries at the same size. Finding the
        // latest group here is already a recency hit, without a lock or linked-list update.
        var latest = Volatile.Read(ref _mostRecentPrintStyleMemos);
        if (latest?.Size == size)
            return latest;

        lock (Sync)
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

    // ---- The generation guard ----------------------------------------------

    // The generation guard every memo publishes through (see the note at Sync): capture Generation before computing, and store only if no InvalidateAll
    // ran in between. The compare and the store take Sync, the lock InvalidateAll bumps and clears under,
    // so an invalidation lands either before the store (which then rejects the result) or after it
    // (which then clears the entry), never between the two.
    internal int CaptureCacheGeneration()
    {
        lock (Sync)
            return Generation;
    }

    internal void StoreIfCurrent<TValue>(
        StyleMemos memos,
        IDictionary<(DomElement Element, string? Pseudo, StyleCacheMode Mode), TValue> cache,
        (DomElement Element, string? Pseudo, StyleCacheMode Mode) key, TValue value, int generation) =>
        StoreIfCurrent(memos, cache, key, value, generation, key.Element, key.Pseudo, key.Mode);

    internal void StoreIfCurrent<TValue>(
        StyleMemos memos,
        IDictionary<(DomElement Element, string? Pseudo, bool IncludeInline, StyleCacheMode Mode), TValue> cache,
        (DomElement Element, string? Pseudo, bool IncludeInline, StyleCacheMode Mode) key, TValue value, int generation) =>
        StoreIfCurrent(memos, cache, key, value, generation, key.Element, key.Pseudo, key.Mode);

    internal void StoreIfCurrent<TValue>(
        StyleMemos memos,
        IDictionary<(DomElement Element, StyleCacheMode Mode), TValue> cache,
        (DomElement Element, StyleCacheMode Mode) key, TValue value, int generation) =>
        StoreIfCurrent(memos, cache, key, value, generation, key.Element, null, key.Mode);

    private void StoreIfCurrent<TKey, TValue>(StyleMemos memos, IDictionary<TKey, TValue> cache, TKey key, TValue value,
        int generation, DomElement element, string? pseudo, StyleCacheMode mode)
        where TKey : notnull
    {
        lock (Sync)
        {
            if (generation != Generation || memos.Evicted)
                return;

            if (pseudo is not null || mode != default)
            {
                if (!memos.Variants.TryGetValue(element, out var variants))
                    memos.Variants[element] = variants = [];

                variants.Add((pseudo, mode));
            }

            cache[key] = value;
            HasResults = true;
            _unspentResults++;
        }
    }

    internal void InvalidateAll()
    {
        // The generation bump is under Sync (reentrant: callers such as AddStyleSheet already hold
        // it). Bump first, inside the lock, and clear the memos inside it too: the caches are
        // concurrent now and would not need the lock for their own sake, but the generation-guarded
        // stores in GetCascadedStyle / GetCascadedDeclarationMap compare and publish under this same
        // lock, and a clear that slipped between their compare and their store would leave a stale
        // entry behind for good.
        lock (Sync)
        {
            Generation++;
            if (!HasResults)
                return;

            HasResults = false;
            _unspentResults = 0;
            _screenStyleMemos.ClearResults();
            foreach (var node in _printStyleMemos.Values)
                node.Value.ClearResults();
        }
    }

    internal void ForgetResultsOf(IReadOnlyCollection<DomElement> elements)
    {
        lock (Sync)
        {
            Generation++;
            foreach (var element in elements)
            {
                _screenStyleMemos.Invalidate(element);
                foreach (var node in _printStyleMemos.Values)
                    node.Value.Invalidate(element);
            }
        }
    }

    /// <summary>
    /// Clears the memoized results of <paramref name="root"/> and of the elements in it, and returns these. Null, with nothing
    /// cleared, if they are more than the results that have been stored to pay for the search.
    /// </summary>
    /// <remarks>
    /// To clear everything takes the same time however large the document is, and nothing at all when it is repeated.
    /// A script that writes a class and reads one style, in turns, would go through all the siblings each time
    /// instead. So each result that is stored pays for one element: all searches together take no more than what
    /// it took to compute the results that they are there to keep.
    /// </remarks>
    internal IReadOnlyCollection<DomElement>? InvalidateWithin(DomElement root)
    {
        int budget;
        lock (Sync)
            budget = _unspentResults;

        var elements = new List<DomElement> { root };
        for (var index = 0; index < elements.Count; index++)
        {
            if (elements.Count > budget)
                return null;

            foreach (var child in elements[index].ChildNodes)
            {
                if (child is DomElement element)
                    elements.Add(element);
            }
        }

        lock (Sync)
        {
            _unspentResults = Math.Max(0, _unspentResults - elements.Count);
            ForgetResultsOf(elements);
        }

        return elements;
    }

    /// <summary>How many different custom-property maps are memoized: a test's measure of their sharing.</summary>
    internal int DistinctCustomPropertyMapCount
    {
        get
        {
            lock (Sync)
                return _screenStyleMemos.CustomProperties.Values
                    .Concat(_printStyleMemos.Values.SelectMany(static node => node.Value.CustomProperties.Values))
                    .Distinct(ReferenceEqualityComparer.Instance).Count();
        }
    }

    /// <summary>How many computed styles are memoized: a test's measure of which ones a query needed.</summary>
    internal int MemoizedComputedStyleCount
    {
        get
        {
            lock (Sync)
                return _screenStyleMemos.Computed.Count + _printStyleMemos.Values.Sum(static node => node.Value.Computed.Count);
        }
    }
}
