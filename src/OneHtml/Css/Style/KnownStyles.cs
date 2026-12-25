using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Threading;

namespace RecursiveAI.OneHtml.Css;

/// <summary>
/// Which style elements of one engine came to, by what is known once their rules are matched: the parent style, the rules that apply with
/// their specificities in the order found, and <c>flags</c> for what else of the element the computation reads. Most elements of a page
/// repeat one already cascaded, and then take its style without finding which declarations win. The caller leaves out what reads the element
/// itself (<c>attr()</c>, rules that count for several trees) or something that changes under the same rules (<c>env()</c>, container units).
/// </summary>
/// <remarks>
/// A cache: one entry to a slot, the newest wins, at most <c>limit</c> slots. An entry holds its styles and rules, so the slots bound what it
/// keeps alive. Safe for any number of threads; an entry never changes once published, and one lost to a race is found again the long way.
/// </remarks>
internal sealed class KnownStyles(int limit)
{
    private const int Initial = 256;

    private sealed class Entry(ComputedStyle parent, (StyleRule Rule, long Spec)[] sources, int flags, int hash, ComputedStyle style)
    {
        public readonly ComputedStyle Parent = parent;
        public readonly (StyleRule Rule, long Spec)[] Sources = sources;
        public readonly int Flags = flags;
        public readonly int Hash = hash;
        public readonly ComputedStyle Style = style;
    }

    // Both a power of two.
    private readonly int _limit = (int)System.Numerics.BitOperations.RoundUpToPowerOf2((uint)Math.Clamp(limit, 1, 4096));
    private Entry?[]? _slots;
    private int _added;

    public static int Hash(ComputedStyle parent, List<(StyleRule Rule, long Spec)> sources, int flags)
    {
        int hash = HashCode.Combine(parent.Id, flags, sources.Count);
        foreach ((StyleRule rule, long spec) in sources)
        {
            hash = HashCode.Combine(hash, RuntimeHelpers.GetHashCode(rule), spec);
        }

        return hash;
    }

    public ComputedStyle? Find(int hash, ComputedStyle parent, List<(StyleRule Rule, long Spec)> sources, int flags)
    {
        Entry?[]? slots = Volatile.Read(ref _slots);
        if (slots is null || Volatile.Read(ref slots[hash & (slots.Length - 1)]) is not { } e
            || e.Hash != hash || !ReferenceEquals(e.Parent, parent) || e.Flags != flags || e.Sources.Length != sources.Count)
        {
            return null;
        }

        for (int i = 0; i < e.Sources.Length; i++)
        {
            if (!ReferenceEquals(e.Sources[i].Rule, sources[i].Rule) || e.Sources[i].Spec != sources[i].Spec)
            {
                return null;
            }
        }

        return e.Style;
    }

    public void Add(int hash, ComputedStyle parent, List<(StyleRule Rule, long Spec)> sources, int flags, ComputedStyle style)
    {
        Entry?[]? slots = Volatile.Read(ref _slots);
        int added = Interlocked.Increment(ref _added);
        if (slots is null || (added > slots.Length && slots.Length < _limit))
        {
            var larger = new Entry?[slots is null ? Math.Min(Initial, _limit) : slots.Length * 2];
            foreach (Entry? old in slots ?? [])
            {
                if (old is not null)
                {
                    larger[old.Hash & (larger.Length - 1)] = old;
                }
            }

            Volatile.Write(ref _slots, slots = larger);
        }

        Volatile.Write(ref slots[hash & (slots.Length - 1)], new Entry(parent, [.. sources], flags, hash, style));
    }
}
