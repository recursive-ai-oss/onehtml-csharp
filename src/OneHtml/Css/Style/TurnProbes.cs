using System;
using System.Collections.Generic;
using System.Threading;
using RecursiveAI.OneHtml.Selectors;

namespace RecursiveAI.OneHtml.Css;

/// <summary>What a change altered, as far as a compound of a selector can read it.</summary>
internal enum TurnCause : byte
{
    /// <summary>A class, id, attribute or state of an element.</summary>
    Feature,

    /// <summary>What an element holds, read by <c>:has()</c>.</summary>
    Has,

    /// <summary>Where an element stands among its siblings.</summary>
    Position,
}

/// <summary>
/// The parts of some selectors through which a change can turn their answer. A complex selector is a chain of compound runs, each held together
/// by sibling combinators and joined to the next by a child or descendant combinator. Whether such a run matches at an element depends on that
/// element and its siblings alone. So where a change leaves the answer of every run as it was at every element it altered, the answer of the
/// whole selector is the same everywhere, and nothing below or beside those elements has to be compared.
/// </summary>
/// <remarks>
/// Each run that can read the change is a probe: a selector of its own, matched in the old and the new document at the elements the change
/// altered. Selectors whose compounds read further than their siblings (a list with a child or descendant combinator inside <c>:is()</c>,
/// shadow forms, <c>:scope</c>) have no probes and are compared wherever they can match, as <see cref="Opaque"/>.
/// </remarks>
internal sealed class TurnProbes
{
    // How far from an altered element a probe is asked: the element itself, its next siblings too, or all its siblings.
    public const int Self = 0, Later = 1, All = 2;

    /// <summary>The probes by how far they are asked, or null where there are none.</summary>
    public readonly Invalidation?[] Probes = new Invalidation?[3];

    /// <summary>With <see cref="Later"/> probes: how many next siblings they read, or <see cref="int.MaxValue"/> when any later one.</summary>
    public int Next;

    /// <summary>The selectors that cannot be asked this way, or null.</summary>
    public Invalidation? Opaque;

    private readonly Invalidation _set;

    // Which of the set's selectors each probe stands for.
    private readonly Dictionary<StyleRule, List<int>> _of = new(ReferenceEqualityComparer.Instance);

    private static int _lastId;

    public TurnProbes(Invalidation set, TurnCause cause, bool quirks)
    {
        _set = set;
        var opaque = new List<RuleSel>();
        var made = new Dictionary<(int, int, string), StyleRule>();
        var runs = new List<(int From, int To)>();
        for (int i = 0; i < set.Selectors.Count; i++)
        {
            RuleSel rs = set.Selectors[i];
            ComplexSelector selector = rs.Rule.Selectors!.Items[rs.Sel];
            runs.Clear();
            if (!Askable(selector, cause))
            {
                opaque.Add(rs);
                continue;
            }

            for (int from = 0, to = 0; to < selector.Compounds.Length; to++)
            {
                if (to == selector.Compounds.Length - 1 || selector.Combs[to] is not (Combinator.NextSibling or Combinator.SubsequentSibling))
                {
                    if (Reads(selector, from, to, cause))
                    {
                        runs.Add((from, to));
                    }

                    from = to + 1;
                }
            }

            // Positions read only inside :has() are followed with the other changes :has() sees, from its anchors.
            if (runs.Count == 0 && cause == TurnCause.Position && HoldsHas(selector))
            {
                continue;
            }

            // Nothing that reads the change: the selector is here for a reason this does not know.
            if (runs.Count == 0)
            {
                opaque.Add(rs);
                continue;
            }

            foreach ((int from, int to) in runs)
            {
                ComplexSelector run = Run(selector, from, to);
                int spread = Self;
                int next = 0;
                // Every element whose place changed is asked about by itself.
                if (cause != TurnCause.Position)
                {
                    Spread(run, ref spread, ref next);
                }
                var list = new SelectorList([run], false);

                // The same run stands in many selectors of a sheet; a namespace prefix means what its own sheet says.
                (int, int, string) key = (rs.Rule.ScopeRoot, (int)rs.Rule.Origin, HasNamespace(run) ? rs.Rule.Id + " " + from + " " + list : list.ToString());
                if (!made.TryGetValue(key, out StyleRule? probe))
                {
                    made[key] = probe = new StyleRule
                    {
                        Selectors = list,
                        Id = rs.Rule.Id,
                        Kind = rs.Rule.Kind,
                        Origin = rs.Rule.Origin,
                        ScopeRoot = rs.Rule.ScopeRoot,
                        Quirks = rs.Rule.Quirks,
                    };
                    (Probes[spread] ??= new Invalidation(set.Reach, quirks)).Selectors.Add(new RuleSel(probe, 0, default));
                    _of[probe] = [];
                    if (spread == Later)
                    {
                        Next = Math.Max(Next, next);
                    }
                }

                _of[probe].Add(i);
            }
        }

        if (opaque.Count == set.Selectors.Count)
        {
            Opaque = set;
        }
        else if (opaque.Count > 0)
        {
            Opaque = set.Part([.. opaque]);
        }
    }

    /// <summary>Marks the selectors the probe stands for.</summary>
    public void Turned(RuleSel probe, bool[] turned)
    {
        foreach (int i in _of[probe.Rule])
        {
            turned[i] = true;
        }
    }

    /// <summary>The marked selectors as a set, or null when none is marked.</summary>
    public Invalidation? Marked(bool[] turned)
    {
        var wanted = new List<RuleSel>();
        for (int i = 0; i < turned.Length; i++)
        {
            if (turned[i])
            {
                wanted.Add(_set.Selectors[i]);
            }
        }

        return wanted.Count == 0 ? null : wanted.Count == turned.Length ? _set : _set.Part([.. wanted]);
    }

    // Whether every compound of the selector reads only its element, what that holds (:has()) and its siblings.
    private static bool Askable(ComplexSelector selector, TurnCause cause)
    {
        if (selector.Invalid || selector.HasHostForm || selector.IsRelative || (selector.Deps & SelectorDependencies.Scope) != 0)
        {
            return false;
        }

        foreach (Combinator c in selector.Combs)
        {
            if (c == Combinator.Column)
            {
                return false;
            }
        }

        foreach (Compound compound in selector.Compounds)
        {
            if (!Askable(compound, cause, false))
            {
                return false;
            }
        }

        return true;
    }

    // Selector nesting is bounded by the parser's limit.
    private static bool Askable(Compound compound, TurnCause cause, bool inHas)
    {
        if (compound.Slotted is not null || compound.Part is not null || compound.HasHostForm)
        {
            return false;
        }

        foreach (Simple part in compound.Parts)
        {
            if (part.Kind == SimpleKind.PseudoClass && part.Pseudo == PseudoKind.HasSlotted)
            {
                return false;
            }

            if (part.Sub is not { } sub)
            {
                continue;
            }

            bool has = part.Kind == SimpleKind.Logical && part.Logical == LogicalKind.Has;

            // What a :has() answers is compared from its anchors (TurnCause.Has), for a sibling that moved too.
            if (has && cause == TurnCause.Position)
            {
                continue;
            }

            if (!has && part.Kind is not (SimpleKind.Logical or SimpleKind.Nth))
            {
                return false;
            }

            foreach (ComplexSelector item in sub.Items)
            {
                if (item.Invalid)
                {
                    continue;
                }

                // Inside :has() the argument may use any combinator, below the element that holds it.
                if (!has)
                {
                    foreach (Combinator c in item.Combs)
                    {
                        if (c is not (Combinator.NextSibling or Combinator.SubsequentSibling))
                        {
                            return false;
                        }
                    }
                }

                foreach (Compound inner in item.Compounds)
                {
                    if (!Askable(inner, cause, inHas || has))
                    {
                        return false;
                    }
                }
            }
        }

        return true;
    }

    private static bool HoldsHas(ComplexSelector selector)
    {
        foreach (Compound compound in selector.Compounds)
        {
            foreach (Simple part in compound.Parts)
            {
                if (part.Kind == SimpleKind.Logical && part.Logical == LogicalKind.Has)
                {
                    return true;
                }

                foreach (ComplexSelector item in part.Sub?.Items ?? [])
                {
                    if (!item.Invalid && HoldsHas(item))
                    {
                        return true;
                    }
                }
            }
        }

        return false;
    }

    private static bool Reads(ComplexSelector selector, int from, int to, TurnCause cause)
    {
        if (to > from && cause != TurnCause.Has)
        {
            return true;
        }

        for (int i = from; i <= to; i++)
        {
            if (Reads(selector.Compounds[i], cause))
            {
                return true;
            }
        }

        return false;
    }

    private static bool Reads(Compound compound, TurnCause cause)
    {
        foreach (Simple part in compound.Parts)
        {
            bool reads = cause switch
            {
                TurnCause.Feature => part.Kind is not (SimpleKind.Type or SimpleKind.PseudoElement),
                TurnCause.Has => part.Kind == SimpleKind.Logical && part.Logical == LogicalKind.Has,
                _ => part.Kind == SimpleKind.Nth || (part.Deps & (SelectorDependencies.Structural | SelectorDependencies.Empty)) != 0 && part.Sub is null,
            };
            if (reads)
            {
                return true;
            }

            if (cause != TurnCause.Feature && part.Sub is { } sub && !(cause == TurnCause.Position && part.Logical == LogicalKind.Has))
            {
                foreach (ComplexSelector item in sub.Items)
                {
                    if (item.Invalid)
                    {
                        continue;
                    }

                    if (cause == TurnCause.Position && item.Combs.Length > 0)
                    {
                        return true;
                    }

                    foreach (Compound inner in item.Compounds)
                    {
                        if (Reads(inner, cause))
                        {
                            return true;
                        }
                    }
                }
            }
        }

        return false;
    }

    // Where, seen from the altered element, the element a run is matched at can be: a sibling combinator puts it after, and the position an
    // :nth-child(… of S) counts puts it anywhere among the siblings. What :has() reads is below or after its element, which the walk to the
    // anchors covers.
    private static void Spread(ComplexSelector selector, ref int spread, ref int next)
    {
        foreach (Combinator c in selector.Combs)
        {
            spread = Math.Max(spread, Later);
            next = c == Combinator.NextSibling && next < int.MaxValue ? next + 1 : int.MaxValue;
        }

        foreach (Compound compound in selector.Compounds)
        {
            foreach (Simple part in compound.Parts)
            {
                if (part.Sub is not { } sub || part.Kind == SimpleKind.Logical && part.Logical == LogicalKind.Has)
                {
                    continue;
                }

                if (part.Kind == SimpleKind.Nth)
                {
                    spread = All;
                }

                foreach (ComplexSelector item in sub.Items)
                {
                    if (!item.Invalid)
                    {
                        Spread(item, ref spread, ref next);
                    }
                }
            }
        }
    }

    private static bool HasNamespace(ComplexSelector selector)
    {
        foreach (Compound compound in selector.Compounds)
        {
            foreach (Simple part in compound.Parts)
            {
                if (part.NsUri is not null || part.Sub is not null)
                {
                    return true;
                }
            }
        }

        return false;
    }

    private static ComplexSelector Run(ComplexSelector selector, int from, int to)
    {
        var run = new ComplexSelector
        {
            Compounds = selector.Compounds[from..(to + 1)],
            Combs = selector.Combs[from..to],
            Leading = selector.Leading,
            HasPseudoElement = selector.HasPseudoElement && to == selector.Compounds.Length - 1,
            Deps = selector.Deps,

            // The matcher remembers answers by this number, so a run cannot share one with a parsed selector.
            Id = Interlocked.Decrement(ref _lastId),
        };
        run.SubjectMentionsHost = false;
        run.Key = SelectorKey.Of(run.Compounds[^1]);
        return run;
    }
}
