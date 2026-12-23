using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Threading;

namespace RecursiveAI.OneHtml.Css;

/// <summary>
/// Shares one object for one key for as long as someone uses the object: the cache holds it weakly. A lookup answers with the object in use;
/// once nothing else refers to it, a later lookup may make another, which nothing can tell apart from the first. So a document whose values
/// never repeat (those of an animation) does not grow with them. Entries whose object is gone are swept out as entries are added, each sweep
/// waiting for as many additions as it left entries, so the sweeps cost a constant amount per addition. Safe for concurrent use.
/// </summary>
internal sealed class WeakCache<TKey, TValue>(IEqualityComparer<TKey>? comparer = null)
    where TKey : notnull
    where TValue : class
{
    private const int MinSweep = 1024;

    private readonly ConcurrentDictionary<TKey, WeakReference<TValue>> _entries = new(comparer);
    private int _untilSweep = MinSweep;

    public bool TryGet(TKey key, out TValue value)
    {
        if (_entries.TryGetValue(key, out WeakReference<TValue>? held) && held.TryGetTarget(out value!))
        {
            return true;
        }

        value = null!;
        return false;
    }

    /// <summary><see cref="TryGet"/> by another form of the key that the comparer understands, such as the characters of a string.</summary>
    public bool TryGetAlternate<TOther>(TOther key, out TValue value)
        where TOther : notnull, allows ref struct
    {
        if (_entries.GetAlternateLookup<TOther>().TryGetValue(key, out WeakReference<TValue>? held) && held.TryGetTarget(out value!))
        {
            return true;
        }

        value = null!;
        return false;
    }

    /// <summary>The object in use for the key, or <paramref name="value"/>, which is then the one in use.</summary>
    public TValue GetOrAdd(TKey key, TValue value)
    {
        while (true)
        {
            if (_entries.TryGetValue(key, out WeakReference<TValue>? held))
            {
                if (held.TryGetTarget(out TValue? live))
                {
                    return live;
                }

                if (_entries.TryUpdate(key, new WeakReference<TValue>(value), held))
                {
                    return value;
                }
            }
            else if (_entries.TryAdd(key, new WeakReference<TValue>(value)))
            {
                if (Interlocked.Decrement(ref _untilSweep) == 0)
                {
                    Sweep();
                }

                return value;
            }
        }
    }

    private void Sweep()
    {
        foreach (KeyValuePair<TKey, WeakReference<TValue>> entry in _entries)
        {
            if (!entry.Value.TryGetTarget(out _))
            {
                _entries.TryRemove(entry);
            }
        }

        Volatile.Write(ref _untilSweep, Math.Max(MinSweep, _entries.Count));
    }
}
