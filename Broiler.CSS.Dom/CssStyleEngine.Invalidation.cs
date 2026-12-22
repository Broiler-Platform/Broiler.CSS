using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using Broiler.Dom;

namespace Broiler.CSS.Dom;

// Cache invalidation for the style engine: what clears the memoized results, on a host's word or on a
// change to a document, and what keeps a result that such a change overtook from being stored.
public sealed partial class CssStyleEngine
{
    /// <summary>
    /// Clears all memoized cascade/computed-style results. The HtmlBridge calls this when
    /// it mutates the inline source supplied via <see cref="SetInlineStyleSource"/> — a
    /// change the engine's DOM-mutation subscription does not observe.
    /// </summary>
    public void InvalidateComputedStyleCaches() => InvalidateAll();

    /// <summary>
    /// Clears the memoized results of <paramref name="elements"/>, and of no other element: for a host
    /// that knows how far a change reaches. Every element whose style can depend on the change must be
    /// in the set — those a selector reaches through it, and those that inherit from them.
    /// </summary>
    /// <remarks>
    /// A pointer that moves from one table row to the next changes the state of a few elements, and a
    /// sheet that styles <c>tr:hover &gt; td</c> restyles them and their descendants. Clearing every
    /// element's results for it made the next query of any element in the document resolve it again.
    /// The generation still moves, so a result being computed while the change happened is not stored.
    /// </remarks>
    public void InvalidateComputedStyleCaches(IReadOnlySet<DomElement> elements)
    {
        ArgumentNullException.ThrowIfNull(elements);
        if (elements.Count == 0)
            return;

        lock (_sync)
        {
            _cacheGeneration++;
            Remove(_cache, elements, static key => key.Element);
            Remove(_sparseCache, elements, static key => key.Element);
            Remove(_declaredCascadeCache, elements, static key => key.Element);
            Remove(_cascadedStyleCache, elements, static key => key.Element);
            Remove(_customPropertyCache, elements, static key => key.Element);
        }

        static void Remove<TKey, TValue>(ConcurrentDictionary<TKey, TValue> cache, IReadOnlySet<DomElement> elements,
            Func<TKey, DomElement> elementOf)
            where TKey : notnull
        {
            foreach (var entry in cache)
            {
                if (elements.Contains(elementOf(entry.Key)))
                    cache.TryRemove(entry.Key, out _);
            }
        }
    }

    // ---- Mutation-driven invalidation -------------------------------------

    private void ObserveDocument(DomElement element)
    {
        if (element.OwnerDocument is not { } document)
            return;

        bool firstObservation;
        lock (_sync)
            firstObservation = _observedDocuments.Add(document);

        // Subscribe outside the lock (event add is itself synchronized); the Add guard ensures
        // exactly one subscription per document even under concurrent first-time observation.
        if (firstObservation)
            MutationRelay.Connect(document, this);
    }

    /// <summary>
    /// Tells an engine of a document's changes without the document keeping the engine alive.
    /// </summary>
    /// <remarks>
    /// Subscribed to the document itself, an engine lived as long as the document did. A renderer builds
    /// a new one for each render tree of a document that changes: each stayed behind with its rule index,
    /// and until the next change with every style it had resolved, and was told of every later change.
    /// </remarks>
    private sealed class MutationRelay(DomDocument document, CssStyleEngine engine)
    {
        private readonly WeakReference<CssStyleEngine> _engine = new(engine);

        public static void Connect(DomDocument document, CssStyleEngine engine) =>
            document.Mutated += new MutationRelay(document, engine).OnMutated;

        private void OnMutated(DomMutationRecord record)
        {
            if (_engine.TryGetTarget(out var target))
                target.OnDocumentMutated(record);
            else
                document.Mutated -= OnMutated;
        }
    }

    private void OnDocumentMutated(DomMutationRecord record) => InvalidateAll();

    private void InvalidateAll()
    {
        // The generation bump and _registrations reset are under _sync (reentrant: callers such as
        // AddStyleSheet already hold it). Bump first, inside the lock, and clear the memos inside
        // it too: the caches are concurrent now and would not need the lock for their own sake,
        // but the generation-guarded stores in GetCascadedStyle / GetCascadedDeclarationMap
        // compare and publish under this same lock, and a clear that slipped between their
        // compare and their store would leave a stale entry behind for good.
        lock (_sync)
        {
            _cacheGeneration++;
            _registrations = null;
            if (!_hasMemoizedResults)
                return;

            _hasMemoizedResults = false;
            _cache.Clear();
            _declaredCascadeCache.Clear();
            _cascadedStyleCache.Clear();
            _sparseCache.Clear();
            _customPropertyCache.Clear();
        }
    }

    // ---- The generation guard ----------------------------------------------

    // The generation guard every memo in this engine publishes through (see the _sync note in the
    // primary partial): capture _cacheGeneration before computing, and store only if no InvalidateAll
    // ran in between. The compare and the store take _sync, the lock InvalidateAll bumps and clears under,
    // so an invalidation lands either before the store (which then rejects the result) or after it
    // (which then clears the entry), never between the two.
    private int CaptureCacheGeneration()
    {
        lock (_sync)
            return _cacheGeneration;
    }

    private void StoreIfCurrent<TKey, TValue>(ConcurrentDictionary<TKey, TValue> cache, TKey key, TValue value, int generation)
        where TKey : notnull
    {
        lock (_sync)
        {
            if (generation != _cacheGeneration)
                return;

            cache[key] = value;
            _hasMemoizedResults = true;
        }
    }
}
