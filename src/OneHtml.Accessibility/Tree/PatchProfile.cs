using System.Collections.Generic;

namespace RecursiveAI.OneHtml.Accessibility.Tree;

/// <summary>
/// What a tree's builder noticed about its document that decides whether a later edit can be applied as a patch: the features whose effects
/// reach across the tree (references between elements, <c>label</c> elements, <c>aria-owns</c>, shadow trees, a positive <c>tabindex</c>, rendered facts
/// and the work limits) make a patch unsafe, so a tree that has any is rebuilt on every edit.
/// </summary>
internal sealed class PatchProfile
{
    /// <summary>True when none of the cross-tree features is present.</summary>
    public bool Patchable { get; init; }

    /// <summary>True when the document has a <c>label</c> element, so the label index of the names is needed.</summary>
    public bool HasLabels { get; init; }

    /// <summary>True when an element has <c>aria-owns</c>: an edit that changes what is shown, an ID or the structure may change who owns what, and is rebuilt.</summary>
    public bool HasOwns { get; init; }

    /// <summary>The number of element nodes in the tree.</summary>
    public int ElementCount { get; init; }

    /// <summary>How many patches the tree stands on since a tree built or updated in full; a long chain is flattened.</summary>
    public int Depth { get; init; }

    /// <summary>Who refers to which ID, once it has been needed.</summary>
    public DependencyIndex? Refs { get; set; }
}

/// <summary>What a patch computed again, for the records of what changed and for the next patch.</summary>
internal sealed class PatchResult
{
    public AccessibilityTree Old { get; init; } = null!;

    public AccessibilityTree New { get; init; } = null!;

    /// <summary>How the earlier document's nodes became this one's (null: the same), and back.</summary>
    public int[]? OldToNew { get; init; }

    public int[]? NewToOld { get; init; }

    public bool Structural { get; set; }

    /// <summary>Each node of the earlier tree that was computed again, with its later node (and the carried nodes whose position in a set changed).</summary>
    public List<(AxNode Before, AxNode After)> Pairs { get; } = [];

    /// <summary>The nodes of the later tree with no counterpart, in tree order.</summary>
    public List<AxNode> Added { get; } = [];

    /// <summary>The nodes of the earlier tree with no counterpart, in tree order.</summary>
    public List<AxNode> Removed { get; } = [];

    public HashSet<AxNode> AddedSet { get; } = [];

    /// <summary>The nodes of the later tree that were moved within or between parents.</summary>
    public List<AxNode> MovedRoots { get; } = [];

    /// <summary>The nodes of the later tree that were computed (as opposed to carried over).</summary>
    public HashSet<AxNode> Computed { get; } = [];

    /// <summary>The node of the later tree that an earlier node became, or null.</summary>
    public AxNode? Forward(AxNode? before)
    {
        if (before is null)
        {
            return null;
        }

        if (before.Kind == AxNodeKind.Document)
        {
            return New.Root;
        }

        int n = OldToNew is null ? before.DomNode.Index : OldToNew[before.DomNode.Index];
        return n < 0 ? null : New.FindByIndex(n) is { } a && a.Kind == before.Kind ? a : null;
    }

    /// <summary>The node of the earlier tree that a later node was, or null.</summary>
    public AxNode? Backward(AxNode? after)
    {
        if (after is null)
        {
            return null;
        }

        if (after.Kind == AxNodeKind.Document)
        {
            return Old.Root;
        }

        int o = NewToOld is null ? after.DomNode.Index : NewToOld[after.DomNode.Index];
        return o < 0 ? null : Old.FindByIndex(o) is { } b && b.Kind == after.Kind ? b : null;
    }
}
