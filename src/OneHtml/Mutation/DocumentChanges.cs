using System;
using System.Collections.Generic;
using System.Threading;
using RecursiveAI.OneHtml.Editing;

namespace RecursiveAI.OneHtml.Mutation;

/// <summary>What a set of changes means for style: which of the consumers' work lists is non-empty.</summary>
[Flags]
public enum StyleImpact
{
    /// <summary>Nothing that style or layout reads changed.</summary>
    None = 0,

    /// <summary>An element attribute changed.</summary>
    Attributes = 1,

    /// <summary>A subtree was inserted, removed or moved.</summary>
    Structure = 2,

    /// <summary>Character data changed.</summary>
    Text = 4,

    /// <summary>
    /// The style sheets may have changed: a <c>style</c> or <c>base</c> element, the doctype or a style sheet link was inserted, removed or moved (alone or
    /// in a subtree) or had its text or attributes changed, or adopted style sheets were set. A style sheet link is an HTML <c>link</c> whose <c>rel</c> has
    /// the token <c>stylesheet</c> and not <c>alternate</c>, before the change or after it; other links (<c>preload</c>, <c>modulepreload</c>,
    /// <c>icon</c>, no <c>rel</c> and so on) do not set this.
    /// </summary>
    StyleSheets = 8,
}

/// <summary>A subtree that is attached now and was not attached before: the root of it, and its place now.</summary>
/// <param name="Node">The root of the inserted subtree.</param>
/// <param name="Parent">Its parent at the end.</param>
/// <param name="PreviousSibling">Its previous sibling at the end, or the null node.</param>
/// <param name="NextSibling">Its next sibling at the end, or the null node.</param>
public readonly record struct InsertedNode(MutableNode Node, MutableNode Parent, MutableNode PreviousSibling, MutableNode NextSibling);

/// <summary>A subtree that was attached before and is not now: the root of it, and its place before.</summary>
/// <param name="Node">The root of the removed subtree; it stays valid, detached, until released (a released node's handle is stale).</param>
/// <param name="OldParent">Its parent at the start.</param>
/// <param name="OldPreviousSibling">Its previous sibling at the start, or the null node.</param>
/// <param name="OldNextSibling">Its next sibling at the start, or the null node.</param>
public readonly record struct RemovedNode(MutableNode Node, MutableNode OldParent, MutableNode OldPreviousSibling, MutableNode OldNextSibling);

/// <summary>A node that was attached before and now, and whose place among its siblings changed.</summary>
/// <param name="Node">The node.</param>
/// <param name="OldParent">Its parent at the start.</param>
/// <param name="OldPreviousSibling">Its previous sibling at the start, or the null node.</param>
/// <param name="OldNextSibling">Its next sibling at the start, or the null node.</param>
/// <param name="NewParent">Its parent at the end.</param>
/// <param name="NewPreviousSibling">Its previous sibling at the end, or the null node.</param>
/// <param name="NewNextSibling">Its next sibling at the end, or the null node.</param>
public readonly record struct MovedNode(MutableNode Node, MutableNode OldParent, MutableNode OldPreviousSibling, MutableNode OldNextSibling, MutableNode NewParent, MutableNode NewPreviousSibling, MutableNode NewNextSibling);

/// <summary>One attribute that changed.</summary>
/// <param name="Namespace">The attribute namespace.</param>
/// <param name="LocalName">The local name.</param>
/// <param name="Old">The value before, or <see langword="null"/> when it was absent.</param>
/// <param name="New">The value after, or <see langword="null"/> when it is absent.</param>
public readonly record struct AttributeDelta(AttributeNamespace Namespace, string LocalName, string? Old, string? New)
{
    /// <summary>The namespace URI when <see cref="Namespace"/> is <see cref="AttributeNamespace.Other"/>; <see langword="null"/> otherwise (the enum names the namespace then).</summary>
    public string? NamespaceUri { get; init; }
}

/// <summary>An element whose attributes changed.</summary>
/// <param name="Element">The element.</param>
/// <param name="Deltas">The changed attributes.</param>
public readonly record struct AttributeChange(MutableNode Element, IReadOnlyList<AttributeDelta> Deltas);

/// <summary>An element whose class token set changed.</summary>
/// <param name="Element">The element.</param>
/// <param name="Added">The tokens now present and not before, in order of appearance.</param>
/// <param name="Removed">The tokens present before and not now, in order of appearance.</param>
public readonly record struct ClassChange(MutableNode Element, IReadOnlyList<string> Added, IReadOnlyList<string> Removed);

/// <summary>One inline-style property of one element that changed.</summary>
/// <param name="Element">The element.</param>
/// <param name="Property">The property name (ASCII lower case, except custom properties).</param>
/// <param name="Old">The declared value before, with <c> !important</c> appended when it was important; <see langword="null"/> when not declared.</param>
/// <param name="New">The declared value after, in the same form; <see langword="null"/> when not declared.</param>
public readonly record struct InlineStyleChange(MutableNode Element, string Property, string? Old, string? New);

/// <summary>A text, comment or processing-instruction node whose data changed.</summary>
/// <param name="Node">The node.</param>
/// <param name="Old">The data before.</param>
/// <param name="New">The data after.</param>
public readonly record struct TextChange(MutableNode Node, string Old, string New);

/// <summary>
/// The net effect of one or more commits: the tree at the start compared with the tree at the end. It is not a log of calls.
/// Everything in it is immutable and may be read from any thread; node references are identities, so use a
/// <see cref="WorkingSnapshot"/> to see them as <see cref="Node"/>s.
/// </summary>
public sealed class DocumentChanges
{
    internal DocumentChanges(
        long from,
        long to,
        IReadOnlyList<InsertedNode> inserted,
        IReadOnlyList<RemovedNode> removed,
        IReadOnlyList<MovedNode> moved,
        IReadOnlyList<AttributeChange> attributes,
        IReadOnlyList<ClassChange> classes,
        IReadOnlyList<InlineStyleChange> inlineStyles,
        IReadOnlyList<TextChange> text,
        IReadOnlyList<MutableNode> childListChanged,
        StyleImpact impact,
        bool approximate)
    {
        FromVersion = from;
        ToVersion = to;
        Inserted = inserted;
        Removed = removed;
        Moved = moved;
        Attributes = attributes;
        Classes = classes;
        InlineStyles = inlineStyles;
        Text = text;
        ChildListChanged = childListChanged;
        Impact = impact;
        IsApproximate = approximate;
    }

    /// <summary>
    /// Nodes whose children in the flat tree (CSS Scoping 2.2) may have changed, every one that changed included: parents whose child list
    /// changed (a shadow root's changes are reported on its host; light children of a host and fallback content of a filled slot are not in
    /// the flat tree and are not reported), hosts that gained a root, and slots whose assigned nodes changed. A renderer relayouts these
    /// without comparing flat trees. May name a node whose list ended up as it began.
    /// </summary>
    public IReadOnlyList<MutableNode> FlatChildrenChanged { get; internal set; } = [];

    /// <summary>The slots signalled during the commit (DOM "signal a slot change"): their assigned nodes changed, or they are empty and a child was added or removed. The event dispatcher fires <c>slotchange</c> at them; see <see cref="MutableDocument.TakeSlotChanges"/>.</summary>
    public IReadOnlyList<MutableNode> SlotsChanged { get; internal set; } = [];

    /// <summary>The shadow roots attached during the commit (also listed in <see cref="Inserted"/>, with the null node as their parent).</summary>
    public IReadOnlyList<MutableNode> ShadowRootsAttached { get; internal set; } = [];

    /// <summary>
    /// The document node or shadow roots whose <see cref="MutableNode.AdoptedStyleSheets"/> were set during the commit, and the <c>style</c> and <c>link</c>
    /// elements whose <see cref="MutableNode.OwnSheet"/> was set (once each, in the order first set).
    /// A restyle treats the rules of the old and new lists as changed rules. A holder that was removed is not listed.
    /// </summary>
    public IReadOnlyList<MutableNode> AdoptedStyleSheetsChanged { get; internal set; } = [];

    internal DocumentChanges WithAdopted(IReadOnlyList<MutableNode> holders) =>
        new(FromVersion, ToVersion, Inserted, Removed, Moved, Attributes, Classes, InlineStyles, Text, ChildListChanged, Impact | StyleImpact.StyleSheets, IsApproximate)
        {
            FlatChildrenChanged = FlatChildrenChanged,
            SlotsChanged = SlotsChanged,
            ShadowRootsAttached = ShadowRootsAttached,
            AdoptedStyleSheetsChanged = holders,
            CustomElementsChanged = CustomElementsChanged,
            StyleAttributeIgnoredChanged = StyleAttributeIgnoredChanged,
        };

    /// <summary>
    /// Elements whose custom element state or custom state set changed during the commit (an upgrade finished or failed, a state was added to or
    /// removed from <see cref="ElementInternals.States"/>), so <c>:defined</c> and <c>:state()</c> may match differently. A restyle treats each as an
    /// element whose attributes may have changed.
    /// </summary>
    public IReadOnlyList<MutableNode> CustomElementsChanged { get; internal set; } = [];

    /// <summary>
    /// Elements whose style attribute was set to be ignored, or no longer (<see cref="MutableDocument.SetStyleAttributeIgnored"/>). The mark is not
    /// an attribute, so <see cref="Attributes"/> says nothing of it: read each element's state with <see cref="MutableDocument.IsStyleAttributeIgnored"/>.
    /// </summary>
    public IReadOnlyList<MutableNode> StyleAttributeIgnoredChanged { get; internal set; } = [];

    internal DocumentChanges WithStyleAttributeIgnored(IReadOnlyList<MutableNode> elements) =>
        new(FromVersion, ToVersion, Inserted, Removed, Moved, Attributes, Classes, InlineStyles, Text, ChildListChanged, Impact | StyleImpact.Attributes, IsApproximate)
        {
            FlatChildrenChanged = FlatChildrenChanged,
            SlotsChanged = SlotsChanged,
            ShadowRootsAttached = ShadowRootsAttached,
            CustomElementsChanged = CustomElementsChanged,
            AdoptedStyleSheetsChanged = AdoptedStyleSheetsChanged,
            StyleAttributeIgnoredChanged = elements,
        };

    internal static DocumentChanges Empty(long version) => new(version, version, [], [], [], [], [], [], [], [], StyleImpact.None, false);

    internal DocumentChanges WithShadow(IReadOnlyList<MutableNode> flat, IReadOnlyList<MutableNode> slots, IReadOnlyList<MutableNode> roots) =>
        new(FromVersion, ToVersion, Inserted, Removed, Moved, Attributes, Classes, InlineStyles, Text, ChildListChanged, Impact, IsApproximate)
        {
            FlatChildrenChanged = flat,
            SlotsChanged = slots,
            ShadowRootsAttached = roots,
            AdoptedStyleSheetsChanged = AdoptedStyleSheetsChanged,
            CustomElementsChanged = CustomElementsChanged,
            StyleAttributeIgnoredChanged = StyleAttributeIgnoredChanged,
        };

    internal DocumentChanges WithCustomElements(IReadOnlyList<MutableNode> custom) =>
        new(FromVersion, ToVersion, Inserted, Removed, Moved, Attributes, Classes, InlineStyles, Text, ChildListChanged, Impact, IsApproximate)
        {
            FlatChildrenChanged = FlatChildrenChanged,
            SlotsChanged = SlotsChanged,
            ShadowRootsAttached = ShadowRootsAttached,
            CustomElementsChanged = custom,
            StyleAttributeIgnoredChanged = StyleAttributeIgnoredChanged,
            AdoptedStyleSheetsChanged = AdoptedStyleSheetsChanged,
        };

    /// <summary>The version the changes start from.</summary>
    public long FromVersion { get; }

    /// <summary>The version the changes lead to.</summary>
    public long ToVersion { get; }

    /// <summary>True when nothing is listed and <see cref="IsApproximate"/> is false.</summary>
    public bool IsEmpty => !IsApproximate && Inserted.Count == 0 && Removed.Count == 0 && Moved.Count == 0 && Attributes.Count == 0 && Text.Count == 0 && ChildListChanged.Count == 0 && FlatChildrenChanged.Count == 0 && SlotsChanged.Count == 0 && ShadowRootsAttached.Count == 0 && AdoptedStyleSheetsChanged.Count == 0 && CustomElementsChanged.Count == 0 && StyleAttributeIgnoredChanged.Count == 0;

    /// <summary>What the changes mean for style.</summary>
    public StyleImpact Impact { get; internal set; }

    /// <summary>Roots of subtrees attached now and not before. Descendants are not listed. In order of first change.</summary>
    public IReadOnlyList<InsertedNode> Inserted { get; }

    /// <summary>Roots of subtrees attached before and not now. In order of first change.</summary>
    public IReadOnlyList<RemovedNode> Removed { get; }

    /// <summary>Nodes attached before and now whose place changed (another parent, or a different place among the same siblings). In order of first change.</summary>
    public IReadOnlyList<MovedNode> Moved { get; }

    /// <summary>Elements attached before and now, not inserted, whose attributes changed.</summary>
    public IReadOnlyList<AttributeChange> Attributes { get; }

    /// <summary>Elements whose class token set changed; derived from the <c>class</c> attribute change.</summary>
    public IReadOnlyList<ClassChange> Classes { get; }

    /// <summary>Inline-style properties that changed; derived from the <c>style</c> attribute change, however it was written.</summary>
    public IReadOnlyList<InlineStyleChange> InlineStyles { get; }

    /// <summary>Character data attached before and now whose data changed.</summary>
    public IReadOnlyList<TextChange> Text { get; }

    /// <summary>Parents attached before and now whose list of children changed.</summary>
    public IReadOnlyList<MutableNode> ChildListChanged { get; }

    /// <summary>The same information in the editor's <see cref="ChangeSet"/> shape: <c>Added</c> and <c>Removed</c> are the subtree roots, <c>Changed</c> the surviving nodes whose attributes, data, children or parent changed, <c>MapToNew</c> works; <c>Ranges</c> is empty.</summary>
    /// <param name="from">The snapshot the changes start from.</param>
    /// <param name="to">The snapshot they lead to.</param>
    /// <param name="cancellationToken">Cancels the work.</param>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    /// <exception cref="ArgumentException">The snapshots are not the versions these changes lead from and to.</exception>
    public ChangeSet ToChangeSet(WorkingSnapshot from, WorkingSnapshot to, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(from);
        ArgumentNullException.ThrowIfNull(to);
        if (from.Version != FromVersion || to.Version != ToVersion || !ReferenceEquals(from.Source, to.Source))
        {
            throw new ArgumentException("The snapshots are not the versions these changes lead from and to.");
        }

        var added = new List<Node>();
        var removed = new List<Node>();
        foreach (InsertedNode i in Inserted)
        {
            Node n = to.ToNode(i.Node);
            if (!n.IsNull)
            {
                added.Add(n);
            }
        }

        foreach (RemovedNode r in Removed)
        {
            Node n = from.ToNode(r.Node);
            if (!n.IsNull)
            {
                removed.Add(n);
            }
        }

        var flags = new Dictionary<ulong, NodeChanges>();
        var order = new List<ulong>();
        void Add(MutableNode node, NodeChanges c)
        {
            if (!flags.TryGetValue(node.Key, out NodeChanges f))
            {
                order.Add(node.Key);
            }

            flags[node.Key] = f | c;
        }

        if (IsApproximate)
        {
            for (int i = 0; i < to.Document.NodeCount; i++)
            {
                MutableNode m = to.ToMutable(to.Document.GetNode(i));
                if (from.Contains(m))
                {
                    Add(m, NodeChanges.Attributes | NodeChanges.Data | NodeChanges.Children | NodeChanges.Parent);
                }
            }
        }

        foreach (AttributeChange a in Attributes)
        {
            Add(a.Element, NodeChanges.Attributes);
        }

        foreach (MutableNode c in CustomElementsChanged)
        {
            Add(c, NodeChanges.Attributes);
        }

        // What reads the style attribute itself (the checker's text spacing rule) must look again.
        foreach (MutableNode e in StyleAttributeIgnoredChanged)
        {
            Add(e, NodeChanges.Attributes);
        }

        foreach (TextChange t in Text)
        {
            Add(t.Node, NodeChanges.Data);
        }

        foreach (MutableNode p in ChildListChanged)
        {
            Add(p, NodeChanges.Children);
        }

        foreach (MovedNode m in Moved)
        {
            Add(m.Node, NodeChanges.Parent);
        }

        var changed = new List<NodeChange>();
        foreach (ulong k in order)
        {
            cancellationToken.ThrowIfCancellationRequested();
            MutableNode m = from.Source.HandleOfKey(k);
            Node nn = to.ToNode(m);
            Node oo = from.ToNode(m);
            if (!nn.IsNull && !oo.IsNull)
            {
                changed.Add(new NodeChange(nn, oo, flags[k]));
            }
        }

        return new ChangeSet(from.Document, to.Document, added, removed, changed, [], from.MapToShared(to));
    }

    /// <summary>
    /// True when the lists were not computed per node because the journal did not reach back (only from <see cref="MutableDocument.ChangesSince"/>):
    /// treat every surviving node as changed. <see cref="Impact"/> then has every flag set.
    /// </summary>
    public bool IsApproximate { get; }

    // What keeping these changes costs, for the journal's limit: the records with their lists and the characters of the values they hold.
    // Object and array headers are rounded in; a string the tree still holds is counted as if only the record held it.
    internal long ApproximateBytes()
    {
        const int Handle = 16, Record = 32;
        static long Chars(string? s) => s is null ? 0 : (2L * s.Length) + 24;

        long bytes = 256
            + (4L * Handle * (Inserted.Count + Removed.Count))
            + (7L * Handle * Moved.Count)
            + ((long)Handle * (ChildListChanged.Count + FlatChildrenChanged.Count + SlotsChanged.Count + ShadowRootsAttached.Count
                + AdoptedStyleSheetsChanged.Count + CustomElementsChanged.Count + StyleAttributeIgnoredChanged.Count));

        foreach (AttributeChange c in Attributes)
        {
            bytes += Record;
            foreach (AttributeDelta d in c.Deltas)
            {
                bytes += (2 * Record) + Chars(d.Old) + Chars(d.New);
            }
        }

        foreach (ClassChange c in Classes)
        {
            bytes += 3 * Record;
            foreach (string name in c.Added)
            {
                bytes += Chars(name);
            }

            foreach (string name in c.Removed)
            {
                bytes += Chars(name);
            }
        }

        foreach (InlineStyleChange c in InlineStyles)
        {
            bytes += (2 * Record) + Chars(c.Old) + Chars(c.New);
        }

        foreach (TextChange c in Text)
        {
            bytes += Record + Chars(c.Old) + Chars(c.New);
        }

        return bytes;
    }
}

/// <summary>One commit: what changed, and the snapshot it produced.</summary>
/// <remarks>Immutable and free-threaded. <see cref="Snapshot"/> is built on first use and only for the latest version; see <see cref="IsSnapshotAvailable"/>.</remarks>
public sealed class DocumentCommit
{
    private readonly MutableDocument _source;
    private WorkingSnapshot? _snap;
    private WorkingSnapshot? _prev;

    internal DocumentCommit(MutableDocument source, long version, bool isEmpty, DocumentChanges changes)
    {
        _source = source;
        Version = version;
        IsEmpty = isEmpty;
        Changes = changes;
    }

    /// <summary>The document.</summary>
    public MutableDocument Source => _source;

    /// <summary>The version after this commit. An empty commit has the version of the last non-empty one.</summary>
    public long Version { get; }

    /// <summary>True when there were no pending edits; the commit has no changes, runs no observer and shares the last commit's snapshot.</summary>
    public bool IsEmpty { get; }

    /// <summary>What the commit changed.</summary>
    public DocumentChanges Changes { get; }

    /// <summary>True when <see cref="Snapshot"/> can be had: it was built, or this is the latest version and nothing is pending.</summary>
    public bool IsSnapshotAvailable => _snap is not null || _source.CanSnapshot(Version);

    internal void SetPrevious(WorkingSnapshot? previous) => _prev = previous;

    /// <summary>The snapshot of the version before this commit, when it had been built by the time of the commit; <see langword="null"/> otherwise.</summary>
    public WorkingSnapshot? PreviousSnapshot => _prev;

    /// <summary>The snapshot of this version, built on first use.</summary>
    /// <exception cref="InvalidOperationException">A later commit was made before the snapshot of this one was built, or edits are pending.</exception>
    public WorkingSnapshot Snapshot => GetSnapshot(default);

    /// <summary>The snapshot of this version, built on first use.</summary>
    /// <param name="cancellationToken">Cancels the build; the commit stands and the next call retries.</param>
    /// <exception cref="InvalidOperationException">A later commit was made before the snapshot of this one was built, or edits are pending.</exception>
    /// <exception cref="OperationCanceledException">Cancellation was requested.</exception>
    public WorkingSnapshot GetSnapshot(CancellationToken cancellationToken)
    {
        if (_snap is { } built)
        {
            return built;
        }

        WorkingSnapshot snap = _source.SnapshotOf(Version, cancellationToken);
        // Version 0 is the parsed document, whose numbering need not be the order the working document writes its snapshots in.
        if (_prev is { Version: > 0 } before && KeepsIds(Changes))
        {
            snap.Document.InheritIds(before.Document);
        }

        return _snap ??= snap;
    }

    // True when the nodes of the next snapshot are numbered as the earlier one's and no element's id changed: the table of ids stays as it was.
    internal static bool KeepsIds(DocumentChanges c, bool textReplaced = false)
    {
        // With text nodes only put in the place of others, what came and went holds no element and no id.
        if (c.IsApproximate || (!textReplaced && (c.Inserted.Count != 0 || c.Removed.Count != 0 || c.ChildListChanged.Count != 0)) || c.Moved.Count != 0 || c.FlatChildrenChanged.Count != 0
            || c.SlotsChanged.Count != 0 || c.ShadowRootsAttached.Count != 0 || c.CustomElementsChanged.Count != 0)
        {
            return false;
        }

        foreach (AttributeChange a in c.Attributes)
        {
            foreach (AttributeDelta d in a.Deltas)
            {
                if (string.Equals(d.LocalName, "id", StringComparison.OrdinalIgnoreCase))
                {
                    return false;
                }
            }
        }

        return true;
    }

    /// <summary>The same information in the editor's <see cref="ChangeSet"/> shape (<c>Added</c>, <c>Removed</c>, <c>Changed</c>, <c>MapToNew</c>; <c>Ranges</c> is empty).</summary>
    /// <param name="previous">The snapshot before this commit.</param>
    /// <param name="cancellationToken">Cancels the work.</param>
    /// <exception cref="ArgumentNullException"><paramref name="previous"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="previous"/> is not the snapshot of the version before this commit.</exception>
    public ChangeSet ToChangeSet(WorkingSnapshot previous, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(previous);
        if (previous.Version != Changes.FromVersion || !ReferenceEquals(previous.Source, _source))
        {
            throw new ArgumentException("The snapshot is not the one this commit started from.", nameof(previous));
        }

        return Changes.ToChangeSet(previous, GetSnapshot(cancellationToken), cancellationToken);
    }
}
