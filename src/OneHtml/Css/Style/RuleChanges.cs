using System;
using System.Collections.Generic;

namespace RecursiveAI.OneHtml.Css;

/// <summary>
/// The rules of an old and a new rule list that are not common to both in the same order. The rules that are common (a longest common
/// subsequence, pairing equal rules occurrence by occurrence) keep their order relative to each other, so an element that matches none
/// of the removed and added ones cascades the same declarations in the same order as before. A moved rule is in both lists.
/// </summary>
internal sealed class RuleChanges
{
    public RuleChanges(List<StyleRule> removed, List<StyleRule> added)
    {
        Removed = removed;
        Added = added;
    }

    public List<StyleRule> Removed { get; }

    public List<StyleRule> Added { get; }

    /// <summary>Whether some rule of one list says what a rule of the other says.</summary>
    public static bool ShareARule(List<StyleRule> a, List<StyleRule> b)
    {
        if (a.Count == 0 || b.Count == 0)
        {
            return false;
        }

        (List<StyleRule> few, List<StyleRule> many) = a.Count <= b.Count ? (a, b) : (b, a);
        var seen = new HashSet<StyleRule>(few, SameRule.Instance);
        foreach (StyleRule rule in many)
        {
            if (seen.Contains(rule))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Takes O(n log n) time whatever the lists hold.</summary>
    public static RuleChanges Between(List<StyleRule> a, List<StyleRule> b)
    {
        int pre = 0;
        while (pre < a.Count && pre < b.Count && StyleRule.SaysTheSame(a[pre], b[pre]))
        {
            pre++;
        }

        int suf = 0;
        while (suf < a.Count - pre && suf < b.Count - pre && StyleRule.SaysTheSame(a[a.Count - 1 - suf], b[b.Count - 1 - suf]))
        {
            suf++;
        }

        int na = a.Count - pre - suf, nb = b.Count - pre - suf;
        var keptOld = new bool[na];
        var keptNew = new bool[nb];
        if (na > 0 && nb > 0)
        {
            Keep(a, b, pre, keptOld, keptNew);
        }

        return new RuleChanges(Rest(a, pre, keptOld), Rest(b, pre, keptNew));

        static List<StyleRule> Rest(List<StyleRule> rules, int from, bool[] kept)
        {
            var rest = new List<StyleRule>();
            for (int i = 0; i < kept.Length; i++)
            {
                if (!kept[i])
                {
                    rest.Add(rules[from + i]);
                }
            }

            return rest;
        }
    }

    // Marks a longest common subsequence of the middles of the two lists, among the pairs of the k-th old and k-th new occurrence of a rule.
    private static void Keep(List<StyleRule> a, List<StyleRule> b, int pre, bool[] keptOld, bool[] keptNew)
    {
        int na = keptOld.Length, nb = keptNew.Length;

        // The unpaired old occurrences of each rule: the first one in the map, each naming the next.
        var first = new Dictionary<StyleRule, int>(na, SameRule.Instance);
        var next = new int[na];
        for (int i = na - 1; i >= 0; i--)
        {
            next[i] = first.TryGetValue(a[pre + i], out int later) ? later : -1;
            first[a[pre + i]] = i;
        }

        // Patience sorting over the old positions in new order: ends[l] is the pair ending the best increasing run of length l + 1.
        var oldAt = new int[nb];
        var before = new int[nb];
        var ends = new int[nb];
        int length = 0;
        for (int j = 0; j < nb; j++)
        {
            if (!first.TryGetValue(b[pre + j], out int i) || i < 0)
            {
                continue;
            }

            first[b[pre + j]] = next[i];
            oldAt[j] = i;
            int lo = 0, hi = length;
            while (lo < hi)
            {
                int mid = (lo + hi) >> 1;
                if (oldAt[ends[mid]] < i)
                {
                    lo = mid + 1;
                }
                else
                {
                    hi = mid;
                }
            }

            before[j] = lo > 0 ? ends[lo - 1] : -1;
            ends[lo] = j;
            if (lo == length)
            {
                length++;
            }
        }

        for (int j = length > 0 ? ends[length - 1] : -1; j >= 0; j = before[j])
        {
            keptNew[j] = true;
            keptOld[oldAt[j]] = true;
        }
    }

    private sealed class SameRule : IEqualityComparer<StyleRule>
    {
        public static readonly SameRule Instance = new();

        public bool Equals(StyleRule? x, StyleRule? y) => StyleRule.SaysTheSame(x!, y!);

        // Over everything that tells two rules apart, or rules that differ only in what was left out would share a bucket and make the
        // pairing quadratic: one selector with one declaration can be repeated under any number of conditions and layers.
        public int GetHashCode(StyleRule rule)
        {
            var hash = new HashCode();
            hash.Add(rule.Selectors!.ShapeHash);
            hash.Add(rule.Origin);
            hash.Add(rule.Layers!.PathHash(rule.Layer));
            for (ContainerCondition? c = rule.Container; c is not null; c = c.Outer)
            {
                hash.Add(c.Text, StringComparer.Ordinal);
            }

            foreach (CssNode declaration in rule.DeclNodes)
            {
                hash.Add(string.GetHashCode(declaration.Raw, StringComparison.Ordinal));
            }

            return hash.ToHashCode();
        }
    }
}
