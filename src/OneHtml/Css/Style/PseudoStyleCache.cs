using System;
using System.Threading;
using System.Collections.Concurrent;

namespace RecursiveAI.OneHtml.Css;

/// <summary>
/// The computed styles of generated boxes and highlights, keyed by <see cref="PseudoNames.Key"/>. Most elements have no style for most
/// pseudo-elements, and a page asks about every kind of every element, so the answer "none" is held as one bit per element and kind
/// instead of a dictionary entry. Present styles stay in a dictionary. Safe for concurrent use.
/// </summary>
internal sealed class PseudoStyleCache
{
    private const int KindCount = 64;
    private readonly ConcurrentDictionary<long, ComputedStyle> _present = new();
    private readonly long[]?[] _absent = new long[]?[KindCount];

    /// <summary>Looks up a key; true when a style or a recorded absence is held, with a null style for the absence.</summary>
    public bool TryGetValue(long key, out ComputedStyle? style)
    {
        if (_present.TryGetValue(key, out ComputedStyle? s))
        {
            style = s;
            return true;
        }

        style = null;
        return IsAbsent(key);
    }

    /// <summary>Stores a style (or an absence for null) unless one is already held, and returns what is held.</summary>
    public ComputedStyle? GetOrAdd(long key, ComputedStyle? value)
    {
        if (value is not null)
        {
            return _present.GetOrAdd(key, value);
        }

        if (_present.TryGetValue(key, out ComputedStyle? held))
        {
            return held;
        }

        MarkAbsent(key);
        return null;
    }

    private bool IsAbsent(long key)
    {
        long[]? words = Volatile.Read(ref _absent[(int)(key & (KindCount - 1))]);
        long element = key >> 6;
        long w = element >> 6;
        return words is not null && w < words.Length && (Volatile.Read(ref words[w]) & (1L << (int)(element & 63))) != 0;
    }

    private void MarkAbsent(long key)
    {
        int kind = (int)(key & (KindCount - 1));
        long element = key >> 6;
        int w = checked((int)(element >> 6));
        while (true)
        {
            long[]? words = Volatile.Read(ref _absent[kind]);
            if (words is not null && w < words.Length)
            {
                Interlocked.Or(ref words[w], 1L << (int)(element & 63));
                // A concurrent grow may have copied the array before the bit landed; check the array now current holds it.
                if (ReferenceEquals(Volatile.Read(ref _absent[kind]), words))
                {
                    return;
                }

                continue;
            }

            int size = Math.Max(w + 1, words is null ? 16 : words.Length * 2);
            var bigger = new long[size];
            words?.CopyTo(bigger, 0);
            Interlocked.CompareExchange(ref _absent[kind], bigger, words);
        }
    }
}
