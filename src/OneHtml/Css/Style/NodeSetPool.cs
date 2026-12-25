using System;
using System.Collections.Generic;

namespace RecursiveAI.OneHtml.Css;

/// <summary>
/// The sets of node indexes one restyle works with, kept on the thread for the next: a page is restyled hundreds of times while it loads,
/// and each set would grow from nothing every time. A set that is not given back, because the restyle threw, is simply collected.
/// </summary>
internal static class NodeSetPool
{
    // A larger set is let go of: clearing it for every small restyle would cost more than making one, and a thread would hold it for good.
    private const int LargestKept = 20_000;
    private const int MostKept = 8;

    [ThreadStatic]
    private static Stack<HashSet<int>>? t_sets;

    public static HashSet<int> Rent() => t_sets is { Count: > 0 } sets ? sets.Pop() : [];

    public static void Return(HashSet<int>? set)
    {
        if (set is null || set.Capacity > LargestKept)
        {
            return;
        }

        Stack<HashSet<int>> sets = t_sets ??= new();
        if (sets.Count < MostKept)
        {
            set.Clear();
            sets.Push(set);
        }
    }
}
