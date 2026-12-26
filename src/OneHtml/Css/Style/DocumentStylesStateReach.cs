using System.Collections.Generic;
using System.Threading;
using RecursiveAI.OneHtml.Dom;
using RecursiveAI.OneHtml.Selectors;

namespace RecursiveAI.OneHtml.Css;

// What a change of the document does to the interaction state, though the context still names the same elements.
public sealed partial class DocumentStyles
{
    // Selectors 4 section 9: :hover, :active, :focus-within and :target-within match an element and its ancestors. A change that moves or
    // removes one of the elements the state names, or one of its ancestors, takes those from elements no attribute or shape change points at
    // (the other descendants of an old ancestor), and gives them to others. So the chains are compared, at a cost of their length. What else
    // decides them is compared too: the labeled control, a top layer element that ends a chain, :focus-visible and the shadow hosts that match :focus.
    private bool StateChainsChanged(DocumentStyles view, int[]? oldToNew)
    {
        if (_match.State is not { } old || !_context.HasInteractionState)
        {
            return false;
        }

        InteractionState? now = view._match.State;
        return ChainChanged(old, old.Hover, now, now?.Hover ?? default, oldToNew)
            || ChainChanged(old, old.HoverControl, now, now?.HoverControl ?? default, oldToNew)
            || ChainChanged(old, old.Active, now, now?.Active ?? default, oldToNew)
            || ChainChanged(old, old.ActiveControl, now, now?.ActiveControl ?? default, oldToNew)
            || ChainChanged(old, old.Focus, now, now?.Focus ?? default, oldToNew)
            || ChainChanged(old, old.Target, now, now?.Target ?? default, oldToNew)
            || (!old.Focus.IsNull && (now is null || old.FocusVisible != now.FocusVisible));
    }

    // :fullscreen reaches the shadow hosts above the element, and a commit can move an element to under other hosts (a move keeps the flag) or
    // take the flag from one it removed and put back. Neither shows in any attribute or shape the rest of the restyle looks at.
    private bool FullscreenReachChanged(DocumentStyles view, int[]? oldToNew)
    {
        FormStateOverrides old = _context.FormState;
        FormStateOverrides now = view._context.FormState;
        if (!old.HasFullscreen && !now.HasFullscreen)
        {
            return false;
        }

        return !SameAfter(old.FullscreenElements, now.FullscreenElements, oldToNew)
            || !SameAfter(old.FullscreenHosts(_doc), now.FullscreenHosts(view._doc), oldToNew);

        static bool SameAfter(IReadOnlyCollection<int>? before, IReadOnlyCollection<int>? after, int[]? oldToNew)
        {
            var mapped = new HashSet<int>();
            foreach (int i in before ?? [])
            {
                int to = oldToNew is null ? i : oldToNew[i];
                if (to >= 0)
                {
                    mapped.Add(to);
                }
            }

            return mapped.SetEquals(after ?? []);
        }
    }

    private static bool ChainChanged(InteractionState oldState, Node from, InteractionState? newState, Node to, int[]? oldToNew)
    {
        if (TreeChainChanged(from, to, oldToNew))
        {
            return true;
        }

        int i = from.IsNull ? -1 : from.Index;
        int j = to.IsNull ? -1 : to.Index;
        for (int guard = 0; (i >= 0 || j >= 0) && guard < 1 << 20; guard++)
        {
            if (i < 0 || j < 0 || (oldToNew is null ? i : oldToNew[i]) != j || InTopLayer(oldState, from.Document!, i) != InTopLayer(newState!, to.Document!, j))
            {
                return true;
            }

            i = ElementAbove(from.Document!, i);
            j = ElementAbove(to.Document!, j);
        }

        return false;

        static bool InTopLayer(InteractionState s, Document doc, int index) =>
            s.FormState is { } f && FormStateOverrides.InTopLayer(f.Get(index));

        static int ElementAbove(Document doc, int index)
        {
            int p = doc.Shadow.HasRoots ? doc.Shadow.FlatParent(doc.Arena, index) : doc.Arena.Parent[index];
            return p >= 0 && doc.Arena.Kind[p] == (byte)NodeKind.Element ? p : -1;
        }
    }

    // With shadow trees the flat tree is not the whole story: :has() and the combinators read the tree itself, and a shadow host matches
    // :focus wherever it is. A slot's fallback element made a light child that fills the slot keeps its flat parent, a light child in no slot
    // has none, and a host above the focused element need not be above it in the flat tree. So parents, and hosts above shadow roots, are
    // compared too. Without shadow trees both chains are the same.
    private static bool TreeChainChanged(Node from, Node to, int[]? oldToNew)
    {
        if (from.IsNull || to.IsNull || (!from.Document!.Shadow.HasRoots && !to.Document!.Shadow.HasRoots))
        {
            return false;
        }

        int i = from.Index;
        int j = to.Index;
        for (int guard = 0; (i >= 0 || j >= 0) && guard < 1 << 20; guard++)
        {
            if (i < 0 || j < 0 || (oldToNew is null ? i : oldToNew[i]) != j)
            {
                return true;
            }

            i = Above(from.Document!.Arena, i);
            j = Above(to.Document!.Arena, j);
        }

        return false;

        static int Above(Arena a, int index)
        {
            int p = a.Parent[index];
            return p >= 0 && a.Kind[p] == (byte)NodeKind.ShadowRoot ? a.Aux[p] : p;
        }
    }

    // Adds the elements whose state rules, or state pseudo-element rules, match differently from before. Every element is compared, as for a
    // state change made with WithContext: a selector can lead from an old or new ancestor to anywhere below or beside it.
    private void AddStateReach(DocumentStyles view, int[]? newToOld, HashSet<int> affected, HashSet<int>? pseudoAffected, CancellationToken ct)
    {
        RuleIndex dynamic = _engine.Db.DynamicIndex;
        var pseudo = pseudoAffected is not null && _engine.Db.PseudoAnyDynamic ? new List<RuleIndex>(_engine.Db.PseudoIndex.Values) : [];
        if (dynamic.Count == 0 && pseudo.Count == 0)
        {
            return;
        }

        var cand = new List<List<RuleSel>>();
        var oldM = new List<RuleSel>();
        var newM = new List<RuleSel>();
        int count = 0;
        foreach (Node e in AllElements(view._doc))
        {
            if ((++count & 255) == 0)
            {
                ct.ThrowIfCancellationRequested();
            }

            int oi = OldIndex(newToOld, e.Index);
            if (oi < 0)
            {
                continue;
            }

            Node oldNode = _doc.GetNode(oi);
            if (dynamic.Count > 0 && !affected.Contains(e.Index))
            {
                StyleEngine.MatchSet(oldNode, dynamic, _match, cand, oldM);
                StyleEngine.MatchSet(e, dynamic, view._match, cand, newM);
                if (!SameMatches(oldM, newM))
                {
                    affected.Add(e.Index);
                }
            }

            for (int i = 0; i < pseudo.Count && !pseudoAffected!.Contains(e.Index); i++)
            {
                StyleEngine.MatchSet(oldNode, pseudo[i], _match, cand, oldM, pseudo: true);
                StyleEngine.MatchSet(e, pseudo[i], view._match, cand, newM, pseudo: true);
                if (!SameMatches(oldM, newM))
                {
                    pseudoAffected.Add(e.Index);
                }
            }
        }
    }
}
