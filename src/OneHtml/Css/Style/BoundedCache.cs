using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Threading;

namespace RecursiveAI.OneHtml.Css;

/// <summary>
/// Results of pure computations that a page asks for over and over, such as parsing the same substituted text for every element. Safe for
/// concurrent use. It never holds more than about <see cref="Capacity"/> entries: a full cache is emptied and filled again, so values that
/// stop being asked for (those of an animation, say) do not stay in the way of the ones that are.
/// </summary>
internal sealed class BoundedCache<TKey, TValue>(int capacity, IEqualityComparer<TKey>? comparer = null)
    where TKey : notnull
{
    private readonly ConcurrentDictionary<TKey, TValue> _entries = new(comparer);
    private int _count;

    public int Capacity { get; } = capacity;

    public bool TryGet(TKey key, out TValue value) => _entries.TryGetValue(key, out value!);

    public void Add(TKey key, TValue value)
    {
        if (Capacity == 0 || !_entries.TryAdd(key, value))
        {
            return;
        }

        CountOne();
    }

    /// <summary>Adds the entry, or replaces the value an earlier one for the key holds.</summary>
    public void Set(TKey key, TValue value)
    {
        if (Capacity == 0)
        {
            return;
        }

        if (_entries.TryAdd(key, value))
        {
            CountOne();
        }
        else
        {
            _entries[key] = value;
        }
    }

    private void CountOne()
    {
        if (Interlocked.Increment(ref _count) > Capacity)
        {
            Volatile.Write(ref _count, 0);
            _entries.Clear();
        }
    }
}
