using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Threading;

namespace RecursiveAI.OneHtml.Css;

/// <summary>
/// The computed styles elements share, by what each was built from. A style stays shared for as long as a view or a caller uses it. The
/// latest ones added are also held here, in use or not, so that a state toggled back and forth (hover, a checkbox) finds its styles again
/// without building them; an older one goes with its last user. A document whose <c>style</c> attributes keep taking new values therefore
/// levels off.
/// </summary>
/// <remarks>
/// The styles of one key hash form a chain. Reads take no lock: a chain is published whole and never changes once published, so a read sees a
/// complete chain or the older one. Entries whose style is gone are swept out as styles are added, as in <see cref="WeakCache{TKey,TValue}"/>.
/// </remarks>
internal sealed class SharedStyles(int retained)
{
    private const int MinSweep = 1024;
    private const int Chunk = 64;

    private sealed class Entry(ComputedStyle style, Entry? next) : WeakReference(style)
    {
        public readonly Entry? Next = next;
    }

    private readonly ConcurrentDictionary<int, Entry> _chains = [];
    private int _untilSweep = MinSweep;
    private int _published;

    // The last styles added, as a ring of at most `retained`, in chunks made as they are reached so that a small document pays for one.
    private readonly ComputedStyle?[]?[] _recent = new ComputedStyle?[]?[(retained + Chunk - 1) / Chunk];

    /// <summary>The number of styles added so far, those since gone included.</summary>
    public int Published => _published;

    /// <summary>The style in use that was built from this parent and these winning declarations, or null.</summary>
    public ComputedStyle? Find(int hash, ComputedStyle? parent, ReadOnlySpan<int> ids, ReadOnlySpan<StyleValue> vals, ReadOnlySpan<string> cNames, ReadOnlySpan<StyleValue> cVals, int animationScope)
    {
        _chains.TryGetValue(hash, out Entry? head);
        return Find(head, parent, ids, vals, cNames, cVals, animationScope);
    }

    private static ComputedStyle? Find(Entry? head, ComputedStyle? parent, ReadOnlySpan<int> ids, ReadOnlySpan<StyleValue> vals, ReadOnlySpan<string> cNames, ReadOnlySpan<StyleValue> cVals, int animationScope)
    {
        for (Entry? e = head; e is not null; e = e.Next)
        {
            if (e.Target is ComputedStyle style && style.KeyMatches(parent, ids, vals, cNames, cVals, animationScope))
            {
                return style;
            }
        }

        return null;
    }

    /// <summary>Adds a built style to its hash's chain, or returns the equal one another thread published first.</summary>
    public ComputedStyle Publish(int hash, ComputedStyle built, ComputedStyle? parent, int[] ids, StyleValue[] vals, string[] cNames, StyleValue[] cVals, int animationScope)
    {
        while (true)
        {
            if (!_chains.TryGetValue(hash, out Entry? head))
            {
                if (!_chains.TryAdd(hash, new Entry(built, null)))
                {
                    continue;
                }
            }
            else
            {
                if (Find(head, parent, ids, vals, cNames, cVals, animationScope) is { } held)
                {
                    return held;
                }

                if (!_chains.TryUpdate(hash, new Entry(built, head.IsAlive ? head : head.Next), head))
                {
                    continue;
                }
            }

            Retain(built, (uint)Interlocked.Increment(ref _published) - 1);
            if (Interlocked.Decrement(ref _untilSweep) == 0)
            {
                Sweep();
            }

            return built;
        }
    }

    private void Retain(ComputedStyle style, uint number)
    {
        // A style with an attr() value refers to the document the attribute was read from, which must not outlive its users.
        if (retained == 0 || style.RefersToDocument)
        {
            return;
        }

        int slot = (int)(number % (uint)retained);
        ComputedStyle?[]? chunk = Volatile.Read(ref _recent[slot / Chunk]);
        if (chunk is null)
        {
            chunk = new ComputedStyle?[Chunk];
            chunk = Interlocked.CompareExchange(ref _recent[slot / Chunk], chunk, null) ?? chunk;
        }

        Volatile.Write(ref chunk[slot % Chunk], style);
    }

    private void Sweep()
    {
        foreach (KeyValuePair<int, Entry> chain in _chains)
        {
            bool gone = false;
            for (Entry? e = chain.Value; e is not null; e = e.Next)
            {
                gone |= !e.IsAlive;
            }

            if (!gone)
            {
                continue;
            }

            Entry? kept = null;
            for (Entry? e = chain.Value; e is not null; e = e.Next)
            {
                if (e.Target is ComputedStyle style)
                {
                    kept = new Entry(style, kept);
                }
            }

            // A style published to the chain meanwhile makes either call fail, and the next sweep sees to it.
            if (kept is null)
            {
                _chains.TryRemove(chain);
            }
            else
            {
                _chains.TryUpdate(chain.Key, kept, chain.Value);
            }
        }

        Volatile.Write(ref _untilSweep, Math.Max(MinSweep, _chains.Count));
    }
}
