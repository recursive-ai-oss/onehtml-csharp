using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Threading;
using RecursiveAI.OneHtml.Css;
using RecursiveAI.OneHtml.Dom;

namespace RecursiveAI.OneHtml.Selectors;

/// <summary>
/// A large bucket of the rule index, split by a class or id each selector requires of an ancestor. A rule index files a selector
/// by its subject, so thousands of selectors ending in <c>span</c> are all candidates for every span; here an element is offered
/// those whose name one of its ancestors has, and those that require none. The names are read from the ancestors themselves, so
/// this holds for a live tree too.
/// </summary>
/// <remarks>
/// Made on first use and kept with the bucket, which no longer changes once something has matched against it. The result is the
/// bucket's order with selectors left out that cannot match.
/// </remarks>
internal sealed class AncestorSplit
{
    /// <summary>The fewest selectors, in a bucket and among those that require a name, for which reading the ancestors pays.</summary>
    internal const int Worthwhile = 128;

    // Past this many ancestors the whole bucket is tried, so that a deep chain costs no more than it did.
    private const int MaxAncestors = 256;

    // Looking a name up costs about what rejecting this many selectors does. An element whose ancestors have more names than the
    // selectors left out could pay for is offered the whole bucket.
    private const int SelectorsPerLookup = 2;

    // Reading a character of a class attribute, or passing over an attribute, costs far less than trying a selector does. Ancestors with
    // more of them than the selectors could pay for, a class attribute of many megabytes among them, are not read through.
    private const int ReadPerSelector = 32;
    private const int ReadPerAttribute = 4;

    private static readonly ConditionalWeakTable<List<RuleSel>, Holder> s_made = [];

    // Taking a bucket apart costs about what trying it on some twenty elements does, so it waits for more than that: a bucket that a change has
    // just made again is often asked about a few elements only.
    private const int TriedBeforeMade = 32;

    private sealed class Holder(int count, bool quirks)
    {
        public readonly int Count = count;
        public readonly bool Quirks = quirks;

        // Counted without a lock: two threads that race only make the split a little later, or twice.
        public int Asked;
        public bool Made;
        public AncestorSplit? Split;
    }

    [ThreadStatic]
    private static List<int>? t_hits;

    [ThreadStatic]
    private static List<RuleSel>? t_picked;

    // Positions in the bucket, ascending: of the selectors that require no name, and of each name's in its stretch of _positions.
    private readonly int[] _rest;
    private readonly int[] _positions;
    private readonly Dictionary<string, (int Start, int Count)> _byClass;
    private readonly Dictionary<string, (int Start, int Count)> _byId;

    private AncestorSplit(int[] rest, int[] positions, Dictionary<string, (int Start, int Count)> byClass, Dictionary<string, (int Start, int Count)> byId)
    {
        _rest = rest;
        _positions = positions;
        _byClass = byClass;
        _byId = byId;
    }

    /// <summary>
    /// The selectors of <paramref name="bucket"/> to try on <paramref name="element"/>: the bucket itself when splitting it does not
    /// pay, else a list of this thread's, good until the next call.
    /// </summary>
    /// <param name="doc">The document of the element.</param>
    /// <param name="element">The element the bucket is tried on.</param>
    /// <param name="bucket">A bucket of at least <see cref="Worthwhile"/> selectors.</param>
    /// <param name="quirks">Whether ids and classes match in any ASCII case.</param>
    /// <param name="work">
    /// What finding the selectors took, in units of one selector tried, and at most the number left out: the ancestors read and the
    /// names looked up.
    /// </param>
    /// <param name="atOnce">
    /// Split on the first request. A match whose work is limited needs it: what is tried on an element must not depend on how many
    /// elements came before it.
    /// </param>
    public static List<RuleSel> Narrow(Document doc, int element, List<RuleSel> bucket, bool quirks, bool atOnce, out int work)
    {
        work = 0;
        if (!s_made.TryGetValue(bucket, out Holder? holder) || holder.Count != bucket.Count || holder.Quirks != quirks)
        {
            holder = new Holder(bucket.Count, quirks);
            s_made.AddOrUpdate(bucket, holder);
        }

        if (!Volatile.Read(ref holder.Made))
        {
            if (!atOnce && ++holder.Asked <= TriedBeforeMade)
            {
                return bucket;
            }

            holder.Split = Make(bucket, quirks);
            Volatile.Write(ref holder.Made, true);
        }

        if (holder.Split?.Pick(doc, element, bucket, out int spent) is not { } picked)
        {
            return bucket;
        }

        work = Math.Min(spent, bucket.Count - picked.Count);
        return picked;
    }

    // The id or class, among those the selector requires of its subject's ancestors, that the fewest selectors of the bucket require;
    // null when it requires none. The compounds left of a child or descendant combinator match ancestors, whatever sibling steps lie
    // between.
    private static Simple? Rarest(ComplexSelector selector, Dictionary<string, int> classes, Dictionary<string, int> ids, bool count)
    {
        Simple? best = null;
        int fewest = int.MaxValue;
        for (int k = selector.Combs.Length - 1; k >= 0; k--)
        {
            if (selector.Combs[k] is not (Combinator.Child or Combinator.Descendant))
            {
                continue;
            }

            foreach (Simple part in selector.Compounds[k].Parts)
            {
                if (part.Kind is not (SimpleKind.Id or SimpleKind.Class))
                {
                    continue;
                }

                Dictionary<string, int> counts = part.Kind == SimpleKind.Id ? ids : classes;
                int n = counts.GetValueOrDefault(part.Name);
                if (count)
                {
                    counts[part.Name] = n + 1;
                }
                else if (n < fewest)
                {
                    (best, fewest) = (part, n);
                }
            }
        }

        return best;
    }

    private static AncestorSplit? Make(List<RuleSel> bucket, bool quirks)
    {
        // Quirks mode matches ids and classes in any ASCII case; this comparer folds more, which only offers more.
        StringComparer comparer = quirks ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;
        var classes = new Dictionary<string, int>(comparer);
        var ids = new Dictionary<string, int>(comparer);
        foreach (RuleSel rs in bucket)
        {
            Rarest(rs.Rule.Selectors!.Items[rs.Sel], classes, ids, count: true);
        }

        var key = new Simple?[bucket.Count];
        int keyed = 0;
        for (int i = 0; i < bucket.Count; i++)
        {
            key[i] = Rarest(bucket[i].Rule.Selectors!.Items[bucket[i].Sel], classes, ids, count: false);
            keyed += key[i] is null ? 0 : 1;
        }

        if (keyed < Worthwhile)
        {
            return null;
        }

        // One array holds every name's positions: a sheet of component rules has thousands of names with a selector or two each.
        var byClass = new Dictionary<string, (int Start, int Count)>(comparer);
        var byId = new Dictionary<string, (int Start, int Count)>(comparer);
        foreach (Simple? part in key)
        {
            if (part is not null)
            {
                Dictionary<string, (int Start, int Count)> into = part.Kind == SimpleKind.Id ? byId : byClass;
                into[part.Name] = (0, into.GetValueOrDefault(part.Name).Count + 1);
            }
        }

        int start = 0;
        Place(byClass, ref start);
        Place(byId, ref start);
        var positions = new int[keyed];
        var rest = new int[bucket.Count - keyed];
        for (int i = 0, r = 0; i < bucket.Count; i++)
        {
            if (key[i] is not { } part)
            {
                rest[r++] = i;
                continue;
            }

            Dictionary<string, (int Start, int Count)> into = part.Kind == SimpleKind.Id ? byId : byClass;
            (int from, int count) = into[part.Name];
            positions[from + count] = i;
            into[part.Name] = (from, count + 1);
        }

        return new AncestorSplit(rest, positions, byClass, byId);
    }

    // Gives each name its stretch, empty as yet.
    private static void Place(Dictionary<string, (int Start, int Count)> names, ref int start)
    {
        foreach (string name in new List<string>(names.Keys))
        {
            int count = names[name].Count;
            names[name] = (start, 0);
            start += count;
        }
    }

    private List<RuleSel>? Pick(Document doc, int element, List<RuleSel> bucket, out int spent)
    {
        spent = 0;
        List<int> hits = t_hits ??= [];
        hits.Clear();
        Arena a = doc.Arena;
        var byClass = _byClass.GetAlternateLookup<ReadOnlySpan<char>>();
        var byId = _byId.GetAlternateLookup<ReadOnlySpan<char>>();
        int lookups = _positions.Length / SelectorsPerLookup;
        int above = 0;
        int read = _positions.Length * ReadPerSelector;
        for (int p = AncestorFilter.ParentOf(a, element); p >= 0; p = AncestorFilter.ParentOf(a, p))
        {
            if (++above > MaxAncestors || (read -= a.AttrCount[p] * ReadPerAttribute) < 0)
            {
                return null;
            }

            var node = new Node(doc, p);
            if (_byId.Count > 0 && node.FindAttr(N.Id) is int id and >= 0)
            {
                lookups--;
                if (byId.TryGetValue(node.AttrValue(id), out (int Start, int Count) found))
                {
                    Add(hits, found);

                    // A name that many ancestors repeat brings its selectors once for each: stop when that outgrows the bucket.
                    if (hits.Count > bucket.Count)
                    {
                        return null;
                    }
                }
            }

            if (_byClass.Count == 0 || node.FindAttr(N.Class) is not (int at and >= 0))
            {
                continue;
            }

            ReadOnlySpan<char> value = node.AttrValue(at);
            if ((read -= value.Length) < 0)
            {
                return null;
            }

            int i = 0;
            while (i < value.Length)
            {
                while (i < value.Length && IsSpace(value[i]))
                {
                    i++;
                }

                int start = i;
                while (i < value.Length && !IsSpace(value[i]))
                {
                    i++;
                }

                if (i == start)
                {
                    continue;
                }

                if (--lookups < 0)
                {
                    return null;
                }

                if (byClass.TryGetValue(value[start..i], out (int Start, int Count) found))
                {
                    Add(hits, found);

                    if (hits.Count > bucket.Count)
                    {
                        return null;
                    }
                }
            }
        }

        spent = above + (_positions.Length / SelectorsPerLookup - lookups);

        hits.Sort();
        List<RuleSel> picked = t_picked ??= [];
        picked.Clear();

        // The two ascending lists merged, each position once.
        int r = 0;
        int previous = -1;
        foreach (int hit in hits)
        {
            if (hit == previous)
            {
                continue;
            }

            previous = hit;
            while (r < _rest.Length && _rest[r] < hit)
            {
                picked.Add(bucket[_rest[r++]]);
            }

            picked.Add(bucket[hit]);
        }

        while (r < _rest.Length)
        {
            picked.Add(bucket[_rest[r++]]);
        }

        return picked;
    }

    private void Add(List<int> hits, (int Start, int Count) stretch)
    {
        for (int i = stretch.Start, end = i + stretch.Count; i < end; i++)
        {
            hits.Add(_positions[i]);
        }
    }

    private static bool IsSpace(char c) => c is ' ' or '\t' or '\n' or '\r' or '\f';
}
