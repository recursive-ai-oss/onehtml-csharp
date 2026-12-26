using System;
using System.Threading;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Numerics;

namespace RecursiveAI.OneHtml.Css;

/// <summary>
/// The computed styles of generated boxes and highlights, keyed by <see cref="PseudoNames.Key"/>. Most elements have no style for most
/// pseudo-elements, and a page asks about every kind of every element, so the answer "none" is held as one bit per element and kind
/// instead of a dictionary entry. Present styles stay in a dictionary. A second set of bits holds the answer "no box" for generated boxes
/// whose style was never computed. Safe for concurrent use.
/// </summary>
internal sealed class PseudoStyleCache
{
    private const int KindCount = 64;
    private readonly ConcurrentDictionary<long, ComputedStyle> _present;
    private readonly long[]?[] _absent = new long[]?[KindCount];
    private readonly long[]?[] _boxless = new long[]?[KindCount];

    public PseudoStyleCache() => _present = new();

    // Made at its size: growing a concurrent dictionary takes all its locks and files every entry again.
    private PseudoStyleCache(int styles) => _present = new(-1, styles);

    /// <summary>Whether the key was recorded as generating no box, its style not computed.</summary>
    public bool IsBoxless(long key) => IsSet(_boxless, key);

    /// <summary>Records that the key generates no box. It says nothing about the style, so <see cref="TryGetValue"/> does not answer for it.</summary>
    public void MarkBoxless(long key) => Set(_boxless, key);

    /// <summary>Looks up a key; true when a style or a recorded absence is held, with a null style for the absence.</summary>
    public bool TryGetValue(long key, out ComputedStyle? style)
    {
        if (_present.TryGetValue(key, out ComputedStyle? s))
        {
            style = s;
            return true;
        }

        style = null;
        return IsSet(_absent, key);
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

        Set(_absent, key);
        return null;
    }

    /// <summary>
    /// What a view derived from this one's starts with: the entries of the elements <paramref name="distrust"/> (new indices) does not name,
    /// under the new indices. Only for a cache whose entries depend on nothing but the rules, the document and the element's own style.
    /// </summary>
    /// <param name="oldToNew">Where each old element is now, -1 for one that is gone; null when indices are the same.</param>
    /// <param name="distrust">The elements whose entries are left behind.</param>
    /// <param name="keep">A further test of a new index, or null.</param>
    public PseudoStyleCache Carry(int[]? oldToNew, IEnumerable<int> distrust, Func<int, bool>? keep)
    {
        var carried = new PseudoStyleCache(_present.Count);
        long[] dropped = [];
        foreach (int element in distrust)
        {
            int w = element >> 6;
            if (w >= dropped.Length)
            {
                Array.Resize(ref dropped, Math.Max(w + 1, dropped.Length * 2));
            }

            dropped[w] |= 1L << (element & 63);
        }

        bool Stays(ref long element)
        {
            if (oldToNew is not null)
            {
                element = element < oldToNew.Length ? oldToNew[element] : -1;
            }

            return element >= 0 && ((element >> 6) >= dropped.Length || (dropped[element >> 6] & (1L << (int)(element & 63))) == 0) && (keep is null || keep((int)element));
        }

        foreach ((long key, ComputedStyle style) in _present)
        {
            long element = key >> 6;
            if (Stays(ref element))
            {
                carried._present[(element << 6) | (key & (KindCount - 1))] = style;
            }
        }

        CarryBits(_absent, carried._absent);
        CarryBits(_boxless, carried._boxless);
        return carried;

        void CarryBits(long[]?[] from, long[]?[] to)
        {
            for (int kind = 0; kind < KindCount; kind++)
            {
                long[]? words = Volatile.Read(ref from[kind]);
                if (words is null)
                {
                    continue;
                }

                if (oldToNew is null && keep is null)
                {
                    long[] copy = (long[])words.Clone();
                    for (int w = Math.Min(copy.Length, dropped.Length) - 1; w >= 0; w--)
                    {
                        copy[w] &= ~dropped[w];
                    }

                    to[kind] = copy;
                    continue;
                }

                for (int w = 0; w < words.Length; w++)
                {
                    for (ulong bits = (ulong)Volatile.Read(ref words[w]); bits != 0; bits &= bits - 1)
                    {
                        long element = ((long)w << 6) + BitOperations.TrailingZeroCount(bits);
                        if (Stays(ref element))
                        {
                            Set(to, (element << 6) | (uint)kind);
                        }
                    }
                }
            }
        }
    }

    /// <summary>The styles held, by key.</summary>
    public IEnumerable<KeyValuePair<long, ComputedStyle>> Present => _present;

    /// <summary>The keys held as having no style.</summary>
    public IEnumerable<long> Absent => KeysOf(_absent);

    /// <summary>The keys held as generating no box.</summary>
    public IEnumerable<long> Boxless => KeysOf(_boxless);

    private static IEnumerable<long> KeysOf(long[]?[] sets)
    {
        for (int kind = 0; kind < KindCount; kind++)
        {
            long[]? words = Volatile.Read(ref sets[kind]);
            for (int w = 0; words is not null && w < words.Length; w++)
            {
                for (ulong bits = (ulong)Volatile.Read(ref words[w]); bits != 0; bits &= bits - 1)
                {
                    yield return ((((long)w << 6) + BitOperations.TrailingZeroCount(bits)) << 6) | (uint)kind;
                }
            }
        }
    }

    private static bool IsSet(long[]?[] sets, long key)
    {
        long[]? words = Volatile.Read(ref sets[(int)(key & (KindCount - 1))]);
        long element = key >> 6;
        long w = element >> 6;
        return words is not null && w < words.Length && (Volatile.Read(ref words[w]) & (1L << (int)(element & 63))) != 0;
    }

    private static void Set(long[]?[] sets, long key)
    {
        int kind = (int)(key & (KindCount - 1));
        long element = key >> 6;
        int w = checked((int)(element >> 6));
        while (true)
        {
            long[]? words = Volatile.Read(ref sets[kind]);
            if (words is not null && w < words.Length)
            {
                Interlocked.Or(ref words[w], 1L << (int)(element & 63));
                // A concurrent grow may have copied the array before the bit landed; check the array now current holds it.
                if (ReferenceEquals(Volatile.Read(ref sets[kind]), words))
                {
                    return;
                }

                continue;
            }

            int size = Math.Max(w + 1, words is null ? 16 : words.Length * 2);
            var bigger = new long[size];
            words?.CopyTo(bigger, 0);
            Interlocked.CompareExchange(ref sets[kind], bigger, words);
        }
    }
}
