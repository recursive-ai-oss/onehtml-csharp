using System;
using System.Collections.Generic;
using System.Threading;
using RecursiveAI.OneHtml.Dom;
using RecursiveAI.OneHtml.Selectors;

namespace RecursiveAI.OneHtml.Css;

// Which selectors a change can have turned, asked of the elements it altered before anything below or beside them is compared (TurnProbes).
public sealed partial class DocumentStyles
{
    // The lists one comparison of the old and the new document fills again and again.
    private sealed class Matches
    {
        public readonly List<List<RuleSel>> Candidates = [];
        public readonly List<RuleSel> Old = [];
        public readonly List<RuleSel> New = [];
    }

    // Marks the selectors whose probes answer otherwise for the element than before; o is its index in the old document.
    private void Probe(DocumentStyles view, int o, Node e, TurnProbes probes, int spread, bool pseudo, Matches m, ref bool[]? turned, int selectors)
    {
        if (probes.Probes[spread] is not { } set)
        {
            return;
        }

        RestyleWork.Compared++;
        StyleEngine.MatchSet(_doc.GetNode(o), set.Index, _match, m.Candidates, m.Old, pseudo);
        StyleEngine.MatchSet(e, set.Index, view._match, m.Candidates, m.New, pseudo);
        if (SameMatches(m.Old, m.New))
        {
            return;
        }

        turned ??= new bool[selectors];
        foreach (RuleSel probe in m.Old)
        {
            if (!m.New.Contains(probe))
            {
                probes.Turned(probe, turned);
            }
        }

        foreach (RuleSel probe in m.New)
        {
            if (!m.Old.Contains(probe))
            {
                probes.Turned(probe, turned);
            }
        }
    }

    // Narrows one reach of a comparison to the selectors the change turned and the elements it turned them at.
    private IEnumerable<(List<int> Pivots, List<Invalidation> Sets)> Narrow(
        DocumentStyles view, int[]? newToOld, TurnCause cause, Reach reach, List<int> pivots, List<Invalidation> sets, bool pseudo, CancellationToken ct)
    {
        // An argument that reads outside its anchor is not sure to be turned where the walk from the change arrives.
        if (cause == TurnCause.Has && reach.Outside)
        {
            yield return (pivots, sets);
            yield break;
        }

        var matches = new Matches();
        var opaque = new List<Invalidation>();
        var narrowed = new List<Invalidation>();
        var keep = new bool[pivots.Count];
        bool keepAll = false;
        int count = 0;
        foreach (Invalidation set in sets)
        {
            TurnProbes probes = set.Probes(cause);
            if (probes.Opaque is { } blind)
            {
                opaque.Add(blind);
            }

            bool[]? turned = null;
            int selectors = set.Selectors.Count;
            for (int spread = 0; spread < probes.Probes.Length; spread++)
            {
                if (probes.Probes[spread] is null)
                {
                    continue;
                }

                HashSet<int>? seen = spread == TurnProbes.Self ? null : NodeSetPool.Rent();
                for (int i = 0; i < pivots.Count; i++)
                {
                    if ((++count & 255) == 0)
                    {
                        ct.ThrowIfCancellationRequested();
                    }

                    int pivot = pivots[i];
                    if (OldIndex(newToOld, pivot) < 0)
                    {
                        // Nothing is known of how a new element answered. All below it is new too; what stands beside it is not.
                        if (reach.Side != 0)
                        {
                            turned ??= new bool[selectors];
                            foreach (RuleSel probe in probes.Probes[spread]!.Selectors)
                            {
                                probes.Turned(probe, turned);
                            }

                            keep[i] = true;
                        }

                        if (spread == TurnProbes.Self)
                        {
                            continue;
                        }
                    }

                    if (seen is null)
                    {
                        bool[]? here = null;
                        view.ComparedElements++;
                        Probe(view, OldIndex(newToOld, pivot), view._doc.GetNode(pivot), probes, spread, pseudo, matches, ref here, selectors);
                        if (here is not null)
                        {
                            keep[i] = true;
                            Merge(ref turned, here);
                        }

                        continue;
                    }

                    // A run of siblings can match further on than the altered element: which pivot it was is not traced back.
                    foreach (int e in Around(view._doc.Arena, pivot, spread == TurnProbes.All ? int.MaxValue : probes.Next, spread == TurnProbes.All, seen))
                    {
                        int o = OldIndex(newToOld, e);
                        if (o >= 0)
                        {
                            bool[]? here = null;
                            view.ComparedElements++;
                            Probe(view, o, view._doc.GetNode(e), probes, spread, pseudo, matches, ref here, selectors);
                            if (here is not null)
                            {
                                keepAll = true;
                                Merge(ref turned, here);
                            }
                        }
                    }
                }

                NodeSetPool.Return(seen);
            }

            if (turned is not null && probes.Marked(turned) is { } marked)
            {
                narrowed.Add(marked);
            }
        }

        if (opaque.Count > 0)
        {
            yield return (pivots, opaque);
        }

        if (narrowed.Count > 0)
        {
            var kept = pivots;
            if (!keepAll)
            {
                kept = [];
                for (int i = 0; i < pivots.Count; i++)
                {
                    if (keep[i])
                    {
                        kept.Add(pivots[i]);
                    }
                }
            }

            yield return (kept, narrowed);
        }

        static void Merge(ref bool[]? into, bool[] from)
        {
            if (into is null)
            {
                into = from;
                return;
            }

            for (int i = 0; i < from.Length; i++)
            {
                into[i] |= from[i];
            }
        }
    }

    // The element and the element siblings a probe of it can be matched at: its next ones, or with "all" every child of its parent.
    // What an earlier element brought is left out.
    private static IEnumerable<int> Around(Arena a, int element, int next, bool all, HashSet<int> seen)
    {
        int parent = a.Parent[element];
        if (all && parent >= 0)
        {
            if (seen.Contains(element))
            {
                yield break;
            }

            for (int c = a.First[parent]; c >= 0; c = a.Next[c])
            {
                if (a.Kind[c] == (byte)NodeKind.Element && seen.Add(c))
                {
                    yield return c;
                }
            }

            yield break;
        }

        if (seen.Add(element))
        {
            yield return element;
        }
        else if (next == int.MaxValue)
        {
            yield break;
        }

        for (int c = a.Next[element]; c >= 0 && next > 0; c = a.Next[c])
        {
            if (a.Kind[c] != (byte)NodeKind.Element)
            {
                continue;
            }

            if (next != int.MaxValue)
            {
                next--;
            }

            if (seen.Add(c))
            {
                yield return c;
            }
            else if (next == int.MaxValue)
            {
                // Whoever took it went on to the end.
                yield break;
            }
        }
    }
}
