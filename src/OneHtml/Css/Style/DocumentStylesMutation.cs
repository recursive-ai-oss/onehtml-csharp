using System;
using RecursiveAI.OneHtml.Dom;
using System.Collections.Generic;
using System.Threading;
using RecursiveAI.OneHtml.Mutation;

namespace RecursiveAI.OneHtml.Css;

/// <summary>From the changes of a <see cref="MutableDocument"/> to the styles of its new snapshot.</summary>
public static class DocumentStylesMutation
{
    /// <summary>
    /// The styles of the snapshot a commit produced, recomputing only what the commit reaches. The restyle is seeded from the change set and
    /// does not compare the two trees (unless <see cref="DocumentChanges.IsApproximate"/>). The result equals <see cref="DocumentStyles.Create"/> on the new snapshot with
    /// the same context and options. Interaction contexts that pointed at a removed node are cleared (<see cref="RestyleResult.ClearedContexts"/>).
    /// </summary>
    /// <param name="styles">The styles of the snapshot before the commit.</param>
    /// <param name="commit">A commit that is not empty.</param>
    /// <param name="cancellationToken">Cancels the work.</param>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    /// <exception cref="ArgumentException">The styles are not of the snapshot the commit started from, or that snapshot was not built when the commit was made (use the overload taking snapshots).</exception>
    public static RestyleResult Restyle(this DocumentStyles styles, DocumentCommit commit, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(styles);
        ArgumentNullException.ThrowIfNull(commit);
        WorkingSnapshot from = commit.PreviousSnapshot ?? throw new ArgumentException("The snapshot before the commit was not built; pass the snapshots explicitly.", nameof(commit));
        return Restyle(styles, commit.Changes, from, commit.GetSnapshot(cancellationToken), cancellationToken);
    }

    /// <summary>
    /// The styles after changes between two snapshots of one document, which may span several commits (<see cref="MutableDocument.ChangesSince"/>).
    /// </summary>
    /// <param name="styles">The styles of <paramref name="from"/>.</param>
    /// <param name="changes">The changes from <paramref name="from"/> to <paramref name="to"/>.</param>
    /// <param name="from">The snapshot the styles were made for.</param>
    /// <param name="to">The snapshot to style.</param>
    /// <param name="cancellationToken">Cancels the work.</param>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    /// <exception cref="ArgumentException">The styles are not of <paramref name="from"/>, or the changes do not lead from it to <paramref name="to"/>.</exception>
    public static RestyleResult Restyle(this DocumentStyles styles, DocumentChanges changes, WorkingSnapshot from, WorkingSnapshot to, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(styles);
        ArgumentNullException.ThrowIfNull(changes);
        ArgumentNullException.ThrowIfNull(from);
        ArgumentNullException.ThrowIfNull(to);
        if (!ReferenceEquals(styles.Document, from.Document))
        {
            throw new ArgumentException("The styles are not of the snapshot the changes start from.", nameof(styles));
        }

        if (!ReferenceEquals(from.Source, to.Source) || changes.FromVersion != from.Version || changes.ToVersion != to.Version)
        {
            throw new ArgumentException("The changes do not lead from the first snapshot to the second.", nameof(changes));
        }

        // Nothing can lie between a snapshot and itself, so these styles are the answer. Not so for styles that ran out of match steps,
        // which are computed again.
        if (ReferenceEquals(from, to) && !styles.MatchLimitExceeded)
        {
            return styles.Unchanged;
        }

        StyleChange change = ToStyleChange(changes, from, to);
        change.EndedStates = to.Source.EndedStatesBetween(from, to);
        RestyleResult result = styles.RestyleWith(to.Document, change, to.Source.CreateStyleSourceOptions(to, styles.SourceOptions), cancellationToken);
        return change.EndedStates is null ? result : result with { EndedStates = change.EndedStates };
    }

    private static readonly string[] s_customName = [DocumentStyles.CustomStateChange];

    // An ignored or restored style attribute restyles like a changed one.
    private static readonly string[] s_styleName = ["style"];

    internal static StyleChange ToStyleChange(DocumentChanges changes, WorkingSnapshot from, WorkingSnapshot to)
    {
        Document doc = to.Document;
        Arena a = doc.Arena;
        int[] oldToNew = from.MapToShared(to);
        bool sheets = (changes.Impact & StyleImpact.StyleSheets) != 0;
        var elements = new List<ElementChange>();
        if (changes.IsApproximate)
        {
            for (int i = 0; i < doc.NodeCount; i++)
            {
                if (a.Kind[i] == (byte)NodeKind.Element)
                {
                    elements.Add(new ElementChange(i));
                }
            }

            return new StyleChange { Elements = elements, OldToNew = oldToNew, SheetsChanged = true };
        }

        int Idx(MutableNode n) => n.IsNull ? -1 : to.IndexOf(n.Key);

        foreach (AttributeChange c in changes.Attributes)
        {
            int i = Idx(c.Element);
            if (i < 0)
            {
                continue;
            }

            List<string>? names = null;
            if (a.Ns[i] == (byte)ElementNamespace.Html)
            {
                names = [];
                foreach (AttributeDelta d in c.Deltas)
                {
                    names.Add(MutableDocumentAscii.Lower(d.LocalName));
                }
            }

            elements.Add(new ElementChange(i, names));
        }

        // :defined and :state() read the custom element state, which is not an attribute: restyle as if any attribute changed.
        foreach (MutableNode c in changes.CustomElementsChanged)
        {
            int i = Idx(c);
            if (i >= 0 && a.Kind[i] == (byte)NodeKind.Element)
            {
                elements.Add(new ElementChange(i, s_customName));
            }
        }

        foreach (MutableNode e in changes.StyleAttributeIgnoredChanged)
        {
            int i = Idx(e);
            if (i >= 0 && a.Kind[i] == (byte)NodeKind.Element)
            {
                elements.Add(new ElementChange(i, s_styleName));
            }
        }

        var parents = new List<int>();
        void Parent(MutableNode n)
        {
            int i = Idx(n);
            if (i >= 0)
            {
                parents.Add(i);
            }
        }

        foreach (TextChange t in changes.Text)
        {
            int i = Idx(t.Node);
            if (i >= 0 && a.Parent[i] >= 0 && a.Kind[a.Parent[i]] == (byte)NodeKind.Element)
            {
                elements.Add(new ElementChange(a.Parent[i], []));
            }
        }

        foreach (MutableNode p in changes.ChildListChanged)
        {
            int i = Idx(p);
            if (i >= 0 && a.Kind[i] == (byte)NodeKind.Element)
            {
                elements.Add(new ElementChange(i, []));
            }

            Parent(p);
        }

        var inserted = new List<int>();
        var moved = new List<int>();
        foreach (InsertedNode n in changes.Inserted)
        {
            int i = Idx(n.Node);
            if (i >= 0)
            {
                inserted.Add(i);
            }

            Parent(n.Parent);
        }

        var removed = new List<int>();
        foreach (RemovedNode n in changes.Removed)
        {
            int i = from.IndexOf(n.Node.Key);
            if (i >= 0)
            {
                removed.Add(i);
            }

            Parent(n.OldParent);
        }

        foreach (MovedNode n in changes.Moved)
        {
            int i = Idx(n.Node);
            if (i >= 0)
            {
                moved.Add(i);
            }

            Parent(n.OldParent);
            Parent(n.NewParent);
        }

        // The flat tree rearranged by attaching a root or assigning slots; adopted sheets count as changed sheets.
        var flat = new List<int>();
        foreach (IReadOnlyList<MutableNode> list in new[] { changes.FlatChildrenChanged, changes.SlotsChanged, changes.ShadowRootsAttached })
        {
            foreach (MutableNode n in list)
            {
                int i = Idx(n);
                if (i >= 0)
                {
                    flat.Add(i);
                }
            }
        }

        return new StyleChange
        {
            Elements = elements,
            OldToNew = oldToNew,
            SheetsChanged = sheets || changes.AdoptedStyleSheetsChanged.Count > 0,
            FlatSeeds = flat.Count > 0 ? flat : null,
            Seed = new ShapeSeed { Inserted = [.. inserted], Moved = [.. moved], Removed = [.. removed], Parents = [.. parents], Gaps = BuildGaps(changes, from, to) },
        };
    }

    // Where in the child lists the elements came, went or moved, with the element siblings now on each side (see ShapeGap). Null when a
    // neighbour cannot be placed in the new document, which makes the restyle look at every child of the touched parents instead.
    private static ShapeGap[]? BuildGaps(DocumentChanges changes, WorkingSnapshot from, WorkingSnapshot to)
    {
        Arena na = to.Document.Arena;
        Arena oa = from.Document.Arena;
        var gaps = new List<ShapeGap>();

        // Siblings at the start of the batch that are gone from their place by its end: an edit's old neighbour may itself have been removed or moved.
        var chain = new Dictionary<ulong, (MutableNode Prev, MutableNode Next)>();
        foreach (RemovedNode n in changes.Removed)
        {
            chain[n.Node.Key] = (n.OldPreviousSibling, n.OldNextSibling);
        }

        foreach (MovedNode n in changes.Moved)
        {
            chain[n.Node.Key] = (n.OldPreviousSibling, n.OldNextSibling);
        }

        int ElemBefore(int i)
        {
            for (; i >= 0; i = na.Prev[i])
            {
                if (na.Kind[i] == (byte)NodeKind.Element)
                {
                    return i;
                }
            }

            return -1;
        }

        int ElemAfter(int i)
        {
            for (; i >= 0; i = na.Next[i])
            {
                if (na.Kind[i] == (byte)NodeKind.Element)
                {
                    return i;
                }
            }

            return -1;
        }

        bool Placed(MutableNode n, out int i)
        {
            i = n.IsNull ? -1 : to.IndexOf(n.Key);
            return i >= 0;
        }

        // The gap left where a node stood: right after its nearest old previous sibling still in place, and right before its nearest old next sibling.
        bool Left(MutableNode oldParent, MutableNode oldPrev, MutableNode oldNext, string? type)
        {
            if (!Placed(oldParent, out int parent))
            {
                return true;
            }

            MutableNode before = oldPrev, after = oldNext;
            for (int guard = 0; !before.IsNull && chain.TryGetValue(before.Key, out var rec); guard++)
            {
                before = rec.Prev;
                if (guard > chain.Count)
                {
                    return false;
                }
            }

            for (int guard = 0; !after.IsNull && chain.TryGetValue(after.Key, out var rec); guard++)
            {
                after = rec.Next;
                if (guard > chain.Count)
                {
                    return false;
                }
            }

            if (before.IsNull)
            {
                gaps.Add(new ShapeGap(-1, ElemAfter(na.First[parent]), type));
            }
            else if (Placed(before, out int bi))
            {
                gaps.Add(new ShapeGap(ElemBefore(bi), ElemAfter(na.Next[bi]), type));
            }
            else
            {
                return false;
            }

            if (after.IsNull)
            {
                gaps.Add(new ShapeGap(ElemBefore(na.Last[parent]), -1, type));
            }
            else if (Placed(after, out int ai))
            {
                gaps.Add(new ShapeGap(ElemBefore(na.Prev[ai]), ElemAfter(ai), type));
            }
            else
            {
                return false;
            }

            return true;
        }

        // The gap of a node now in place.
        void Arrived(int i)
        {
            gaps.Add(new ShapeGap(ElemBefore(na.Prev[i]), ElemAfter(na.Next[i]), new Node(to.Document, i).LocalName));
        }

        // Text and comments take no part in positions among elements; only :empty reads them, and the parents are seeded for that.
        foreach (InsertedNode n in changes.Inserted)
        {
            if (!Placed(n.Node, out int i))
            {
                return null;
            }

            if (na.Kind[i] == (byte)NodeKind.Element)
            {
                Arrived(i);
            }
        }

        foreach (MovedNode n in changes.Moved)
        {
            if (!Placed(n.Node, out int i))
            {
                return null;
            }

            if (na.Kind[i] == (byte)NodeKind.Element)
            {
                Arrived(i);
                if (!Left(n.OldParent, n.OldPreviousSibling, n.OldNextSibling, new Node(to.Document, i).LocalName))
                {
                    return null;
                }
            }
        }

        foreach (RemovedNode n in changes.Removed)
        {
            int oi = from.IndexOf(n.Node.Key);
            if (oi < 0)
            {
                return null;
            }

            if (oa.Kind[oi] == (byte)NodeKind.Element && !Left(n.OldParent, n.OldPreviousSibling, n.OldNextSibling, new Node(from.Document, oi).LocalName))
            {
                return null;
            }
        }

        return [.. gaps];
    }
}

internal static class MutableDocumentAscii
{
    public static string Lower(string s) => MutableDocument.AsciiLowerInternal(s);
}
