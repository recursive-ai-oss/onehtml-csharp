using System;
using System.Collections.Generic;
using RecursiveAI.OneHtml.Accessibility.Tree;
using RecursiveAI.OneHtml.Editing;

namespace RecursiveAI.OneHtml.Accessibility;

/// <summary>A node that kept its identity but now has another parent in the tree (it moved, or its owner changed).</summary>
/// <param name="Before">The node in the earlier tree.</param>
/// <param name="After">The node in the later tree.</param>
/// <param name="OldParent">Its parent in the earlier tree, <see langword="null"/> for the document node.</param>
/// <param name="NewParent">Its parent in the later tree, <see langword="null"/> for the document node.</param>
public readonly record struct AxMove(AxNode Before, AxNode After, AxNode? OldParent, AxNode? NewParent);

/// <summary>
/// A node present in both trees whose list of children differs: a child was added, removed, moved in or out, or the children were
/// put in another order.
/// </summary>
/// <param name="Before">The parent in the earlier tree.</param>
/// <param name="After">The parent in the later tree.</param>
/// <param name="Added">The later tree's children of <paramref name="After"/> that were not its children before (new nodes and nodes that came from another parent), in order.</param>
/// <param name="Removed">The earlier tree's children of <paramref name="Before"/> that are not its children now (removed nodes and nodes that went to another parent), in order.</param>
/// <param name="Reordered">True when the children both trees have in common are in another order.</param>
public sealed record AxChildListChange(AxNode Before, AxNode After, IReadOnlyList<AxNode> Added, IReadOnlyList<AxNode> Removed, bool Reordered);

/// <summary>
/// What changed in an accessibility tree between two snapshots of a document, as records an assistive-technology bridge can apply one
/// by one: nodes added and removed, nodes that moved to another parent, parents whose children changed, and nodes whose role, name,
/// description, state, value or text changed. The records are what comparing two fresh trees of the two snapshots finds, as <see cref="TreeDiff"/> reports it
/// with the structure spelled out, except that a change of position only is left out: when a row or item comes or goes, the <see cref="AxStates.PosInSet"/>,
/// <see cref="AxStates.SetSize"/>, <see cref="AxStates.RowIndex"/>, <see cref="AxStates.RowCount"/>, <see cref="AxStates.ColIndex"/>, <see cref="AxStates.ColCount"/>,
/// <see cref="AxStates.RowSpan"/> and <see cref="AxStates.ColSpan"/> of the nodes after it change without a record, and are read live: a node's states give the number
/// for the tree it belongs to, worked out for its set or table the first time any of them is read. A node whose own content, role or other state changed is
/// reported with all that differs, positions included. The tree is the full tree, ignored nodes included; a consumer that exposes
/// only the pruned tree lifts the children of ignored nodes itself.
/// </summary>
public sealed class AxChanges
{
    private readonly TreeDiff _diff;

    internal AxChanges(TreeDiff diff, IReadOnlyList<AxNode> addedRoots, IReadOnlyList<AxNode> removedRoots, IReadOnlyList<AxMove> moved, IReadOnlyList<AxChildListChange> childLists)
    {
        _diff = diff;
        AddedRoots = addedRoots;
        RemovedRoots = removedRoots;
        Moved = moved;
        ChildLists = childLists;
    }

    /// <summary>The earlier tree.</summary>
    public AccessibilityTree Before => _diff.Before;

    /// <summary>The later tree.</summary>
    public AccessibilityTree After => _diff.After;

    /// <summary>Every node of the later tree with no counterpart in the earlier one, in tree order.</summary>
    public IReadOnlyList<AxNode> Added => _diff.Added;

    /// <summary>The added nodes whose parent is not itself added: the roots of the added subtrees, in tree order.</summary>
    public IReadOnlyList<AxNode> AddedRoots { get; }

    /// <summary>Every node of the earlier tree with no counterpart in the later one, in tree order.</summary>
    public IReadOnlyList<AxNode> Removed => _diff.Removed;

    /// <summary>The removed nodes whose parent is not itself removed: the roots of the removed subtrees, in tree order.</summary>
    public IReadOnlyList<AxNode> RemovedRoots { get; }

    /// <summary>Nodes that kept their identity and changed parent, in the later tree's order.</summary>
    public IReadOnlyList<AxMove> Moved { get; }

    /// <summary>Parents present in both trees whose children differ, in the later tree's order.</summary>
    public IReadOnlyList<AxChildListChange> ChildLists { get; }

    /// <summary>Nodes present in both trees whose role, name, description, hidden status, focusability, relations or states differ, in the later tree's order.</summary>
    public IReadOnlyList<AxNodeChange> Changed => _diff.Changed;

    /// <summary>True when the trees do not differ.</summary>
    public bool IsEmpty => _diff.IsEmpty && ChildLists.Count == 0 && Moved.Count == 0;

    /// <summary>The node of the later tree that an earlier node became, or <see langword="null"/> when it was removed.</summary>
    public AxNode? Counterpart(AxNode before) => _diff.Counterpart(before);

    /// <summary>The node of the earlier tree that a later node was, or <see langword="null"/> when it is new.</summary>
    public AxNode? Origin(AxNode after) => _diff.PairBackward is not null ? _diff.PairBackward(after) : _diff.Pairing.Backward.GetValueOrDefault(after);

    /// <summary>How many nodes were looked at to produce the records (both trees' nodes, once each): what a consumer pays for them.</summary>
    public int Examined { get; internal set; }

    /// <summary>How the later tree was got: <see langword="true"/> when it was updated incrementally from the earlier one, <see langword="false"/> when it was built afresh.</summary>
    public bool Incremental { get; internal set; }

    /// <summary>
    /// The records of a patch: only the nodes the patch computed again, the nodes it added, the nodes it removed and the parents whose children
    /// changed can differ, and each is compared with its counterpart. Equal to comparing two fresh trees.
    /// </summary>
    internal static AxChanges FromPatch(AccessibilityTree before, AccessibilityTree after, PatchResult r)
    {
        var seen = new HashSet<AxNode>();
        var pairs = new List<(AxNode Before, AxNode After)>(r.Pairs.Count);
        foreach ((AxNode b, AxNode a) in r.Pairs)
        {
            if (seen.Add(a))
            {
                pairs.Add((b, a));
            }
        }

        pairs.Sort((x, y) => x.After.DomNode.Index.CompareTo(y.After.DomNode.Index));
        var changed = new List<AxNodeChange>();
        foreach ((AxNode b, AxNode a) in pairs)
        {
            List<AxPropertyChange> props = TreeDiff.Compare(b, a, false);
            if (props.Count > 0)
            {
                changed.Add(new AxNodeChange(b, a, props));
            }
        }

        var added = new List<AxNode>(r.Added);
        added.Sort((x, y) => x.DomNode.Index.CompareTo(y.DomNode.Index));
        var removed = new List<AxNode>(r.Removed);
        removed.Sort((x, y) => x.DomNode.Index.CompareTo(y.DomNode.Index));
        var addedRoots = new List<AxNode>();
        foreach (AxNode a in added)
        {
            if (a.Parent is null || r.Backward(a.Parent) is not null)
            {
                addedRoots.Add(a);
            }
        }

        var removedRoots = new List<AxNode>();
        foreach (AxNode b in removed)
        {
            if (b.Parent is null || r.Forward(b.Parent) is not null)
            {
                removedRoots.Add(b);
            }
        }

        var moved = new List<AxMove>();
        var parents = new SortedDictionary<int, AxNode>();
        void Parent(AxNode? p)
        {
            if (p is not null)
            {
                parents.TryAdd(p.DomNode.Index, p);
            }
        }

        foreach ((AxNode b, AxNode a) in pairs)
        {
            AxNode? oldParentNow = b.Parent is null ? null : r.Forward(b.Parent);
            if (!ReferenceEquals(oldParentNow, a.Parent) && (b.Parent is not null || a.Parent is not null))
            {
                moved.Add(new AxMove(b, a, b.Parent, a.Parent));
                Parent(a.Parent);
                Parent(oldParentNow);
            }
        }

        foreach (AxNode m in r.MovedRoots)
        {
            // A node moved within its parent changes the order of the children.
            Parent(m.Parent);
            Parent(r.Backward(m) is { Parent: { } op } ? r.Forward(op) : null);
        }

        foreach (AxNode a in added)
        {
            Parent(a.Parent);
        }

        foreach (AxNode g in removed)
        {
            Parent(g.Parent is null ? null : r.Forward(g.Parent));
        }

        // When nothing changed parent or order, a parent's children changed by exactly the nodes added under it and removed from it, so a parent with
        // fifty thousand children costs what changed, not a pass over its children.
        bool plain = moved.Count == 0 && r.MovedRoots.Count == 0;
        Dictionary<AxNode, List<AxNode>>? addedBy = null;
        Dictionary<AxNode, List<AxNode>>? removedBy = null;
        if (plain)
        {
            addedBy = [];
            foreach (AxNode a in added)
            {
                if (a.Parent is { } ap)
                {
                    if (!addedBy.TryGetValue(ap, out List<AxNode>? l))
                    {
                        addedBy[ap] = l = [];
                    }

                    l.Add(a);
                }
            }

            removedBy = [];
            foreach (AxNode g in removed)
            {
                if (g.Parent is { } gp && r.Forward(gp) is { } now)
                {
                    if (!removedBy.TryGetValue(now, out List<AxNode>? l))
                    {
                        removedBy[now] = l = [];
                    }

                    l.Add(g);
                }
            }
        }

        var lists = new List<AxChildListChange>();
        foreach (AxNode p in parents.Values)
        {
            if (r.Backward(p) is not { } b)
            {
                continue;
            }

            if (plain)
            {
                List<AxNode>? ad = addedBy!.GetValueOrDefault(p);
                List<AxNode>? rm = removedBy!.GetValueOrDefault(p);
                if (ad is not null || rm is not null)
                {
                    lists.Add(new AxChildListChange(b, p, ad ?? [], rm ?? [], false));
                }

                continue;
            }

            if (ChildListChange(b, p, r.Forward, r.Backward) is { } list)
            {
                lists.Add(list);
            }
        }

        var diff = new TreeDiff(before, after, added, removed, changed) { PairForward = r.Forward, PairBackward = r.Backward };
        return new AxChanges(diff, addedRoots, removedRoots, moved, lists) { Examined = pairs.Count + added.Count + removed.Count };
    }

    /// <summary>The records between two trees. Equal to <see cref="TreeDiff"/> of the two trees with the structure added, without the changes of position only (see the class remarks).</summary>
    /// <param name="before">The earlier tree.</param>
    /// <param name="after">The later tree.</param>
    /// <param name="changes">The change set from the earlier tree's snapshot to the later one's; <see langword="null"/> when both are of the same document (two style contexts).</param>
    /// <exception cref="ArgumentNullException">A tree is null.</exception>
    /// <exception cref="ArgumentException">The trees and the change set do not belong together, as for <see cref="TreeDiff"/>.</exception>
    public static AxChanges Compute(AccessibilityTree before, AccessibilityTree after, ChangeSet? changes = null)
    {
        TreeDiff diff = TreeDiff.Compute(before, after, changes, false);
        NodePairing pair = diff.Pairing;

        var addedRoots = new List<AxNode>();
        foreach (AxNode a in diff.Added)
        {
            if (a.Parent is null || pair.Backward.ContainsKey(a.Parent))
            {
                addedRoots.Add(a);
            }
        }

        var removedRoots = new List<AxNode>();
        foreach (AxNode b in diff.Removed)
        {
            if (b.Parent is null || pair.Forward.ContainsKey(b.Parent))
            {
                removedRoots.Add(b);
            }
        }

        var moved = new List<AxMove>();
        var lists = new List<AxChildListChange>();
        foreach (AxNode a in after.Nodes)
        {
            if (!pair.Backward.TryGetValue(a, out AxNode? b))
            {
                continue;
            }

            AxNode? oldParentNow = b.Parent is null ? null : pair.Forward.GetValueOrDefault(b.Parent);
            if (!ReferenceEquals(oldParentNow, a.Parent) && (b.Parent is not null || a.Parent is not null))
            {
                moved.Add(new AxMove(b, a, b.Parent, a.Parent));
            }

            if (ChildListChange(b, a, x => pair.Forward.GetValueOrDefault(x), x => pair.Backward.GetValueOrDefault(x)) is { } list)
            {
                lists.Add(list);
            }
        }

        return new AxChanges(diff, addedRoots, removedRoots, moved, lists) { Examined = before.Nodes.Count + after.Nodes.Count };
    }

    private static AxChildListChange? ChildListChange(AxNode before, AxNode after, Func<AxNode, AxNode?> forward, Func<AxNode, AxNode?> backward)
    {
        IReadOnlyList<AxNode> oldKids = before.Children;
        IReadOnlyList<AxNode> newKids = after.Children;
        if (oldKids.Count == 0 && newKids.Count == 0)
        {
            return null;
        }

        // The later children that were children of `before` (mapped), and the earlier ones that are still children of `after`.
        List<AxNode>? added = null;
        List<AxNode>? removed = null;
        var keptOld = new List<AxNode>();
        var keptNew = new List<AxNode>();
        foreach (AxNode k in newKids)
        {
            if (backward(k) is { } o && ReferenceEquals(o.Parent, before))
            {
                keptNew.Add(o);
            }
            else
            {
                (added ??= []).Add(k);
            }
        }

        foreach (AxNode k in oldKids)
        {
            if (forward(k) is { } n && ReferenceEquals(n.Parent, after))
            {
                keptOld.Add(k);
            }
            else
            {
                (removed ??= []).Add(k);
            }
        }

        bool reordered = false;
        for (int i = 0; i < keptOld.Count; i++)
        {
            if (!ReferenceEquals(keptOld[i], keptNew[i]))
            {
                reordered = true;
                break;
            }
        }

        return added is null && removed is null && !reordered ? null : new AxChildListChange(before, after, added ?? [], removed ?? [], reordered);
    }
}

/// <summary>A tree updated after an edit, with the records of what the edit changed in it.</summary>
/// <param name="Tree">The tree of the new snapshot.</param>
/// <param name="Changes">What differs from the tree it was updated from.</param>
public readonly record struct AxUpdate(AccessibilityTree Tree, AxChanges Changes);
