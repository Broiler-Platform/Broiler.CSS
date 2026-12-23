using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using System.Threading;

namespace Broiler.CSS.Dom;

/// <summary>
/// Keeps what follows from a text alone, so that it is worked out once for all elements and on all threads. With more
/// than <paramref name="limit"/> entries it starts anew, so that a page that generates texts cannot grow it for ever.
/// </summary>
/// <remarks>
/// It counts its entries itself. <see cref="ConcurrentDictionary{TKey, TValue}.Count"/> takes all the locks of the
/// dictionary, up to a thousand of them. With 8,000 entries that took 12 µs for each new one, and everything else about
/// it 0.04 µs. A script that animates an inline style brings a new one with every step.
/// </remarks>
internal sealed class BoundedCache<TKey, TValue>(int limit)
    where TKey : notnull
{
    private readonly ConcurrentDictionary<TKey, TValue> _entries = new();
    private int _count;

    public bool TryGetValue(TKey key, [MaybeNullWhen(false)] out TValue value) => _entries.TryGetValue(key, out value);

    /// <summary>Keeps <paramref name="value"/>, unless another thread was faster.</summary>
    public void Add(TKey key, TValue value)
    {
        if (_entries.TryAdd(key, value) && Interlocked.Increment(ref _count) > limit)
        {
            Interlocked.Exchange(ref _count, 0);
            _entries.Clear();
        }
    }
}
