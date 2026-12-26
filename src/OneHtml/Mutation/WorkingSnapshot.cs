using System;
using System.Collections.Generic;
using System.Threading;
using RecursiveAI.OneHtml.Dom;
using RecursiveAI.OneHtml.Editing;
using RecursiveAI.OneHtml.Parsing;

namespace RecursiveAI.OneHtml.Mutation;

/// <summary>
/// One immutable version of a <see cref="MutableDocument"/>: a <see cref="Document"/> and the map between its nodes and the stable identities
/// of the mutable nodes. Safe to read from any number of threads. <see cref="ToNode"/>, <see cref="ToMutable"/> and <see cref="Contains"/> are
/// O(1) and allocate nothing.
/// </summary>
public sealed class WorkingSnapshot
{
    // Version 0 is the parsed document: node i has slot i and generation 1, and both maps are null.
    private readonly int[]? _indexOfSlot;
    private readonly ulong[]? _keys;

    // Which character pool layout the document's offsets follow (see MutableDocument.CompactPool).
    internal int PoolEpoch { get; }

    internal int[]? SlotMap => _indexOfSlot;

    internal ulong[]? Keys => _keys;

    internal WorkingSnapshot(MutableDocument source, long version, Document document, int[]? indexOfSlot, ulong[]? keys, int poolEpoch = 0)
    {
        PoolEpoch = poolEpoch;
        Source = source;
        Version = version;
        Document = document;
        _indexOfSlot = indexOfSlot;
        _keys = keys;
        EndedStates = source.EndedStateCount;
    }

    // How many top layer states removal had ended when this snapshot was made.
    internal int EndedStates { get; }

    // The last overrides MutableDocument.GetFormStateOverrides made for this version, and the document's count of state changes at the time.
    internal Selectors.FormStateOverrides? FormOverrides { get; set; }

    internal long FormOverridesStamp { get; set; }

    internal static WorkingSnapshot Initial(MutableDocument source, Document document) => new(source, 0, document, null, null);

    /// <summary>The working document this is a version of.</summary>
    public MutableDocument Source { get; }

    /// <summary>The version: 0 for the starting document, then one more for each commit that changed something.</summary>
    public long Version { get; }

    /// <summary>The immutable document. Version 0 is the document the working document was made from; later versions carry no source bytes.</summary>
    public Document Document { get; }

    internal int IndexOf(ulong key)
    {
        if (key == 0)
        {
            return -1;
        }

        int slot = (int)(uint)key;
        if (_indexOfSlot is null)
        {
            return (key >> 32) == 1 && slot < Document.NodeCount ? slot : -1;
        }

        if (slot >= _indexOfSlot.Length)
        {
            return -1;
        }

        int i = _indexOfSlot[slot];
        return i >= 0 && _keys![i] == key ? i : -1;
    }

    internal ulong KeyAt(int index) => _keys is null ? MutableDocument.Pack(index, 1) : _keys[index];

    /// <summary>The view of a node at this version, or the null node when the node is not part of this version (it was not attached then).</summary>
    /// <param name="node">A node of <see cref="Source"/>.</param>
    /// <exception cref="ArgumentException">The node belongs to another document.</exception>
    public Node ToNode(MutableNode node)
    {
        if (node.IsNull)
        {
            return default;
        }

        if (!ReferenceEquals(node.Document, Source))
        {
            throw new ArgumentException("The node belongs to another document.", nameof(node));
        }

        int i = IndexOf(node.Key);
        return i < 0 ? default : Document.GetNode(i);
    }

    /// <summary>True when the node is part of this version.</summary>
    /// <param name="node">A node of <see cref="Source"/>.</param>
    public bool Contains(MutableNode node) => !node.IsNull && ReferenceEquals(node.Document, Source) && IndexOf(node.Key) >= 0;

    /// <summary>The identity behind a node of this version's document (stale when the node has been released since).</summary>
    /// <param name="node">A node of <see cref="Document"/>.</param>
    /// <exception cref="ArgumentException">The node belongs to another document.</exception>
    public MutableNode ToMutable(Node node)
    {
        if (node.IsNull)
        {
            return default;
        }

        if (!ReferenceEquals(node.Document, Document))
        {
            throw new ArgumentException("The node belongs to another document.", nameof(node));
        }

        return Source.HandleOfKey(KeyAt(node.Index));
    }

    /// <summary>For each node index of this version, the index of the same node in <paramref name="newer"/>, or -1 when it is not there (the shape <c>StyleChange.OldToNew</c> wants).</summary>
    /// <param name="newer">Another version of the same document.</param>
    /// <exception cref="ArgumentNullException"><paramref name="newer"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="newer"/> is a version of another document.</exception>
    public int[] MapTo(WorkingSnapshot newer)
    {
        ArgumentNullException.ThrowIfNull(newer);
        var map = new int[Document.NodeCount];
        MapTo(newer, map);
        return map;
    }

    /// <summary>
    /// <see cref="MapTo(WorkingSnapshot)"/> for readers inside the library: when the two versions share their node numbering (a commit that
    /// changed only values) the answer is one identity array kept by the working document. The array returned is never to be written to.
    /// </summary>
    internal int[] MapToShared(WorkingSnapshot newer)
    {
        if (_indexOfSlot is not null && ReferenceEquals(_indexOfSlot, newer._indexOfSlot) && ReferenceEquals(_keys, newer._keys) && ReferenceEquals(Source, newer.Source))
        {
            return Source.IdentityMap(Document.NodeCount);
        }

        // A restyle and the live styles after it ask for the same map. It is kept by the newer version, by number: keeping the version itself
        // would let an old snapshot hold every one after it.
        if (newer._mapFrom is { } kept && kept.Older == Version && ReferenceEquals(Source, newer.Source))
        {
            return kept.Map;
        }

        int[] map = MapTo(newer);
        newer._mapFrom = new SharedMap(Version, map);
        return map;
    }

    private sealed record SharedMap(long Older, int[] Map);

    private volatile SharedMap? _mapFrom;

    /// <summary>The same, written into <paramref name="oldToNew"/>; allocates nothing.</summary>
    /// <param name="newer">Another version of the same document.</param>
    /// <param name="oldToNew">A buffer of at least <c>Document.NodeCount</c> entries.</param>
    /// <exception cref="ArgumentNullException"><paramref name="newer"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="newer"/> is a version of another document, or the buffer is too short.</exception>
    public void MapTo(WorkingSnapshot newer, Span<int> oldToNew)
    {
        ArgumentNullException.ThrowIfNull(newer);
        if (!ReferenceEquals(newer.Source, Source))
        {
            throw new ArgumentException("The snapshots are of different documents.", nameof(newer));
        }

        int n = Document.NodeCount;
        if (oldToNew.Length < n)
        {
            throw new ArgumentException("The buffer is shorter than the node count.", nameof(oldToNew));
        }

        // Nodes that stayed together are found once and compared as a block.
        ulong[]? mine = _keys, theirs = newer._keys;
        for (int i = 0; i < n;)
        {
            int at = newer.IndexOf(KeyAt(i));
            if (at < 0 || mine is null || theirs is null)
            {
                oldToNew[i++] = at;
                continue;
            }

            int run = mine.AsSpan(i, n - i).CommonPrefixLength(theirs.AsSpan(at, newer.Document.NodeCount - at));
            IndexRuns.Fill(oldToNew.Slice(i, run), at);
            i += run;
        }
    }
}

public sealed partial class MutableDocument
{
    private WorkingSnapshot? _latest;
    private long _version;
    private DocumentCommit? _emptyCommit;
    private DocumentChanges? _noChanges;
    private TxnBaseline? _txnBaseline;
    private NameTable? _lastNamesClone;
    private int _lastNamesCount = -1;
    private readonly Queue<(long Version, DocumentChanges Changes, ulong[] Candidates, long Bytes)> _journal = new();
    private long _journalBytes;

    private readonly List<Action<DocumentCommit>> _observers = [];
    private Action<DocumentCommit>[]? _observerArray;
    private readonly Queue<DocumentCommit> _deliveries = new();
    private bool _delivering;
    private int _nested;

    /// <summary>The latest committed version; 0 is the starting document.</summary>
    public long Version => _version;

    internal MutableNode HandleOfKey(ulong key) => HandleOf(key);

    // ---- raw reads for MutableNode ----

    internal byte KindOf(int s) => _kind[s];

    internal byte NsOf(int s) => _ns[s];

    internal int ParentOf(int s) => _parent[s];

    internal int FirstOf(int s) => _first[s];

    internal int LastOf(int s) => _last[s];

    internal int NextOf(int s) => _next[s];

    internal int PrevOf(int s) => _prev[s];

    // A template's content root. A shadow host keeps its shadow root in the same column, which is not template content.
    internal int AuxOf(int s) => _kind[s] == (byte)NodeKind.Element && _aux[s] >= 0 && _kind[_aux[s]] == (byte)NodeKind.DocumentFragment ? _aux[s] : -1;

    internal bool IsCharacterData(int s) => _kind[s] is (byte)NodeKind.Text or (byte)NodeKind.Comment or (byte)NodeKind.ProcessingInstruction;

    internal string LocalNameOf(int s) => _kind[s] is (byte)NodeKind.Element or (byte)NodeKind.DocumentType or (byte)NodeKind.ProcessingInstruction ? _names.NameOf(_name[s]) : string.Empty;

    internal int AttrCountOf(int s) => _kind[s] == (byte)NodeKind.Element ? _attrCount[s] : 0;

    internal MutableAttr AttrAt(int s, int index)
    {
        if (index < 0 || index >= AttrCountOf(s))
        {
            throw new ArgumentOutOfRangeException(nameof(index));
        }

        return AttrRecOf(s, index);
    }

    // ---- markup in, markup out ----

    internal void SetInnerHtml(int slot, string html, bool declarative = false, bool xml = false)
    {
        if (_kind[slot] != (byte)NodeKind.Element && !(_kind[slot] == (byte)NodeKind.ShadowRoot && _owner[slot] >= 0))
        {
            throw new DomException(DomExceptionKind.HierarchyRequest, "Only an element or a shadow root has inner HTML.");
        }

        // A shadow root's markup is parsed in the context of its host.
        int context = _kind[slot] == (byte)NodeKind.ShadowRoot ? _owner[slot] : slot;
        MutableNode frag = xml ? ParseXmlFragment(html, context) : ParseFragmentCore(html, context, declarative, CeContextSel(slot));
        int target = AuxOf(slot) >= 0 ? _aux[slot] : slot;
        if (MoOn)
        {
            // Replace all with the fragment itself, as the innerHTML setter does, so the record lists the parsed nodes.
            MoPrecheck();
            ReplaceAllObserved(target, [frag.Slot]);
            ReleaseDetached(frag.Slot);
            return;
        }

        int count = 0;
        for (int c = _first[frag.Slot]; c >= 0; c = _next[c])
        {
            count++;
        }

        // The buffer is taken out while in use: replacing the children can run hooks, and a hook may set inner HTML too.
        int[] kids = _innerKids ?? new int[Math.Max(count, 8)];
        _innerKids = null;
        if (kids.Length < count)
        {
            kids = new int[count];
        }

        int k = 0;
        for (int c = _first[frag.Slot]; c >= 0; c = _next[c])
        {
            kids[k++] = c;
        }

        ReplaceAllChildren(target, kids.AsSpan(0, count));
        ReleaseDetached(frag.Slot);
        if (kids.Length <= 1024)
        {
            _innerKids = kids;
        }
    }

    // The serializer reads the working tree's own columns (the live view), as the selector matcher does, instead of copying the subtree into an
    // arena first. A snapshot differs from the live view only by the custom element facts it carries (is values, registry boundaries), which the
    // serializer writes, so a document with none can be written from the live view; one with some goes through the copy.
    private bool LiveSerializable() => (_ceData is null || _ceData.Count == 0) && _ceDocMode != RegMode.Scoped;

    private int[]? _innerKids;

    private void ReleaseDetached(int slot)
    {
        if (_parent[slot] < 0 && slot != 0)
        {
            Release(Make(slot));
        }
    }

    internal void InsertAdjacentHtml(int slot, InsertPosition position, string html, bool xml = false)
    {
        if (_kind[slot] != (byte)NodeKind.Element)
        {
            throw new DomException(DomExceptionKind.HierarchyRequest, "Only an element can take adjacent HTML.");
        }

        int parent = position is InsertPosition.BeforeBegin or InsertPosition.AfterEnd ? _parent[slot] : slot;
        // A shadow root is not an element: its markup is parsed in the context of its host, with the root's registry (as innerHTML of a root does).
        int context = parent >= 0 && _kind[parent] == (byte)NodeKind.ShadowRoot && _owner[parent] >= 0 ? _owner[parent] : parent;
        if (parent < 0 || _kind[context] != (byte)NodeKind.Element)
        {
            throw new DomException(DomExceptionKind.HierarchyRequest, "There is no element to be the context of the markup.");
        }

        MutableNode frag = xml ? ParseXmlFragment(html, context) : ParseFragmentCore(html, context, false, CeContextSel(parent));
        int reference = position switch
        {
            InsertPosition.BeforeBegin => slot,
            InsertPosition.AfterBegin => _first[slot],
            InsertPosition.BeforeEnd => -1,
            _ => _next[slot],
        };
        InsertNode(parent, frag.Slot, reference);
        ReleaseDetached(frag.Slot);
    }

    /// <summary>The HTML fragment serialization algorithm (HTML Standard 13.3) of the children of <paramref name="node"/>. It is the HTML algorithm in every document, an XML document included; <see cref="MutableNode.SerializeChildrenToXml"/> is the XML one.</summary>
    /// <param name="node">A node of this document.</param>
    /// <param name="scriptingEnabled">Whether <c>noscript</c> content is written as raw text.</param>
    /// <exception cref="DomException">The node belongs to another document or was released.</exception>
    public string SerializeChildren(MutableNode node, bool scriptingEnabled = false)
    {
        int s = Check(node);
        if (LiveSerializable())
        {
            Document live = LiveDocument();
            return live.SerializeChildren(new Node(live, s), scriptingEnabled);
        }

        Document d = BuildArena(s, false, default, out _, out _);
        return d.SerializeChildren(d.GetNode(0), scriptingEnabled);
    }

    /// <summary>
    /// <see cref="SerializeChildren(MutableNode, bool)"/> with shadow roots, as <c>getHTML</c> does (HTML 13.3): a host writes its root as a
    /// <c>template shadowrootmode</c> before its children when the root is serializable and <paramref name="serializableShadowRoots"/> is set,
    /// or the root is listed in <paramref name="shadowRoots"/>.
    /// </summary>
    /// <param name="node">A node of this document.</param>
    /// <param name="serializableShadowRoots">Whether to write roots whose serializable flag is set.</param>
    /// <param name="shadowRoots">Roots of this document to write whatever their flag, or <see langword="null"/>.</param>
    /// <param name="scriptingEnabled">Whether <c>noscript</c> content is written as raw text.</param>
    /// <exception cref="DomException">The node belongs to another document or was released.</exception>
    public string GetHtml(MutableNode node, bool serializableShadowRoots = false, IReadOnlyCollection<MutableNode>? shadowRoots = null, bool scriptingEnabled = false)
    {
        int s = Check(node);
        Document d = BuildArena(s, true, default, out int[]? idx, out _);
        List<Node>? listed = null;
        if (shadowRoots is not null)
        {
            listed = [];
            foreach (MutableNode r in shadowRoots)
            {
                int rs = Check(r);
                if (idx![rs] >= 0)
                {
                    listed.Add(d.GetNode(idx[rs]));
                }
            }
        }

        return d.SerializeChildren(d.GetNode(0), new SerializeOptions { ScriptingEnabled = scriptingEnabled, SerializableShadowRoots = serializableShadowRoots, ShadowRoots = listed });
    }

    /// <summary>The HTML fragment serialization algorithm of <paramref name="node"/> itself (its outer HTML) (the HTML algorithm in every document; <see cref="MutableNode.SerializeToXml"/> is the XML one).</summary>
    /// <param name="node">A node of this document.</param>
    /// <param name="scriptingEnabled">Whether <c>noscript</c> content is written as raw text.</param>
    /// <exception cref="DomException">The node belongs to another document or was released.</exception>
    public string SerializeNode(MutableNode node, bool scriptingEnabled = false)
    {
        int s = Check(node);
        if (LiveSerializable())
        {
            Document live = LiveDocument();
            return live.SerializeNode(new Node(live, s), scriptingEnabled);
        }

        Document d = BuildArena(s, false, default, out _, out _);
        return d.SerializeNode(d.GetNode(0), scriptingEnabled);
    }

    // ---- snapshots ----

    internal bool CanSnapshot(long version) => version == _version && (_latest is not null || !_dirty);

    /// <summary>The snapshot of the latest commit, built on first use. Edits still pending are not in it.</summary>
    /// <param name="cancellationToken">Cancels the build; the commit stands and the next call retries.</param>
    /// <exception cref="InvalidOperationException">Edits are pending and the latest version was never materialized: call <see cref="Commit"/> first.</exception>
    /// <exception cref="OperationCanceledException">Cancellation was requested.</exception>
    public WorkingSnapshot Snapshot(CancellationToken cancellationToken = default) => SnapshotOf(_version, cancellationToken);

    internal WorkingSnapshot SnapshotOf(long version, CancellationToken ct)
    {
        if (version != _version)
        {
            throw new InvalidOperationException("The snapshot of an older version was not built before the next commit.");
        }

        if (_latest is { } cached)
        {
            return cached;
        }

        if (_dirty)
        {
            throw new InvalidOperationException("Edits are pending; commit them before taking a snapshot.");
        }

        // A commit that changed only character data and attribute values makes its snapshot from the one before it, at the cost of what changed.
        if (_patchBasis is { } basis && !TouchedTemplateContent(basis))
        {
            DocumentChanges changes = _patchChanges ?? ChangesSince(basis);
            if ((PatchSnapshot(basis, changes) ?? SpliceSnapshot(basis, changes)) is { } patched)
            {
                _patchBasis = null;
                _patchChanges = null;
                return patched;
            }
        }

        SnapshotsBuilt++;

        Document d = BuildArena(0, true, ct, out int[]? indexOfSlot, out ulong[]? keys, _patchBasis);
        _latest = new WorkingSnapshot(this, _version, d, indexOfSlot, keys, _poolEpoch);
        _patchBasis = null;
        _patchChanges = null;
        return _latest;
    }

    // How snapshots were made, for the tests that check the cheap ways are taken.
    internal int SnapshotsPatched, SnapshotsSpliced, SnapshotsBuilt;

    // The last snapshot built, while commits have left it behind, and what the latest commit changed when that commit is the only one since:
    // what PatchSnapshot and SpliceSnapshot start from.
    private WorkingSnapshot? _patchBasis;
    private DocumentChanges? _patchChanges;

    // More commits than this after the last snapshot and it is let go.
    private const int MostCommitsSinceBasis = 8;

    // Template contents are part of a snapshot but not of the document tree, so no change set lists what happens in them: a commit that touched
    // a node in the contents the earlier snapshot holds is built whole.
    private bool TouchedTemplateContent(WorkingSnapshot previous)
    {
        if (previous.SlotMap is not { } map || previous.Keys is not { } keys)
        {
            return false;
        }

        // What the commits since that snapshot touched. A journal that no longer reaches back gives no change set to build from either.
        foreach ((long version, _, ulong[] touched, _) in _journal)
        {
            if (version <= previous.Version)
            {
                continue;
            }

            foreach (ulong key in touched)
            {
                if (!Alive(key))
                {
                    continue;
                }

                // Up to the root of the tree, through shadow roots to their hosts.
                int root = (int)(uint)key;
                while (_parent[root] >= 0 || (_kind[root] == (byte)NodeKind.ShadowRoot && _owner[root] >= 0))
                {
                    root = _parent[root] >= 0 ? _parent[root] : _owner[root];
                }

                if (root != 0 && _kind[root] == (byte)NodeKind.DocumentFragment && IdxOf(map, keys, root, previous.Document.NodeCount) >= 0)
                {
                    return true;
                }
            }
        }

        return false;
    }

    /// <summary>
    /// The snapshot of the latest version made from the one before it when the commit changed only character data, attributes and custom element
    /// state, or put a text node in another's place: the node numbering, the links and the names are the earlier snapshot's. Changed text and
    /// values copy the value columns; attributes added or removed lay the attribute columns out again. Null when the commit changed anything
    /// else, so the caller builds the snapshot whole.
    /// </summary>
    internal WorkingSnapshot? PatchSnapshot(WorkingSnapshot previous, DocumentChanges ch)
    {
        if (_latest is not null || _dirty || previous.SlotMap is not { } map || previous.Keys is not { } keys || ch.ToVersion != _version
            || ch.FromVersion != previous.Version || previous.PoolEpoch != _poolEpoch || !ReferenceEquals(previous.Source, this))
        {
            return null;
        }

        if (ch.IsApproximate || ch.Moved.Count != 0 || ch.ShadowRootsAttached.Count != 0 || ch.AdoptedStyleSheetsChanged.Count != 0 || ch.StyleAttributeIgnoredChanged.Count != 0
            || (_manualLists is not null && _manualLists.Count != 0))
        {
            return null;
        }

        Document before = previous.Document;
        Arena old = before.Arena;

        // An attribute of a namespace of its own can be replaced by one that differs only in namespace or prefix, which the change set does not
        // list or a value patch would not see. The whole build reads both again.
        if (old.AttrUri is not null)
        {
            return null;
        }

        int count = old.Count;
        List<(int Index, int Slot)>? replaced = null;
        // A child list with nothing listed as come, gone or moved ended up as it began.
        if (ch.Inserted.Count != 0 || ch.Removed.Count != 0)
        {
            replaced = ReplacedText(old, map, keys, ch);
            if (replaced is null)
            {
                return null;
            }
        }

        int[]? dataOff = null, dataLen = null;
        foreach (TextChange t in ch.Text)
        {
            int s = t.Node.Slot;
            int i = IndexIn(map, keys, t.Node.Key, count);
            if (i < 0 || s < 0 || (NodeKind)old.Kind[i] is not (NodeKind.Text or NodeKind.Comment or NodeKind.ProcessingInstruction) || _kind[s] != old.Kind[i])
            {
                return null;
            }

            Write(ref dataOff, old.DataOff, i, _dataOff[s]);
            Write(ref dataLen, old.DataLen, i, _dataLen[s]);
        }

        ulong[] newKeys = keys;
        int[] newMap = map;
        if (replaced is not null)
        {
            // Each new node takes the index of the one it replaces, so only the maps between nodes and indices change.
            newKeys = (ulong[])keys.Clone();
            newMap = new int[Math.Max(map.Length, _count)];
            Array.Copy(map, newMap, map.Length);
            newMap.AsSpan(map.Length).Fill(-1);
            foreach ((int i, _) in replaced)
            {
                newMap[(int)(uint)keys[i]] = -1;
            }

            foreach ((int i, int s) in replaced)
            {
                newMap[s] = i;
                newKeys[i] = Pack(s, _gen[s]);
                Write(ref dataOff, old.DataOff, i, _dataOff[s]);
                Write(ref dataLen, old.DataLen, i, _dataLen[s]);
            }
        }

        // The elements whose attribute rows are to be written again, by index.
        var changed = new List<int>(ch.Attributes.Count + ch.Classes.Count + ch.InlineStyles.Count);
        bool Note(MutableNode element)
        {
            int i = IndexIn(map, keys, element.Key, count);
            if (i < 0 || element.Slot < 0 || old.Kind[i] != (byte)NodeKind.Element || _kind[element.Slot] != (byte)NodeKind.Element)
            {
                return false;
            }

            changed.Add(i);
            return true;
        }

        foreach (AttributeChange c in ch.Attributes)
        {
            if (!Note(c.Element))
            {
                return null;
            }
        }

        foreach (ClassChange c in ch.Classes)
        {
            if (!Note(c.Element))
            {
                return null;
            }
        }

        foreach (InlineStyleChange c in ch.InlineStyles)
        {
            if (!Note(c.Element))
            {
                return null;
            }
        }

        changed.AddRange(LaidOutAnew(old, map, keys, previous.Version));

        Arena a = old.ShareColumns();
        a.DataOff = dataOff ?? a.DataOff;
        a.DataLen = dataLen ?? a.DataLen;

        if (changed.Count != 0 && !PatchAttributes(a, old, keys, changed))
        {
            return null;
        }

        // A reference target changes with no node or attribute changed, so what roots hold beside the columns is read again.
        CopyRootTables(a, newMap, newKeys);

        // What the snapshot knows of custom elements is read from the working tree again: it can differ with no node or attribute changed.
        CustomElementFacts? facts = LiveSerializable() ? null : CustomFactsOf(newKeys, count);

        a.Side = _pool;
        a.SideLen = _poolLen;
        var doc = new Document(a, NamesForSnapshot(), s_emptySource, _mode, before.IsFragment, before.DocumentElementIndex, before.DoctypeIndex, before.DoctypePublicId, before.DoctypeSystemId, [])
        {
            ScriptingEnabled = _scripting,
            IsXmlContent = _xml,
            IsXmlTree = _xml,
            CustomFacts = facts,
        };
        doc.InheritStructure(before);
        if (DocumentCommit.KeepsIds(ch, textReplaced: replaced is not null))
        {
            doc.InheritIds(before);
        }

        _latest = new WorkingSnapshot(this, _version, doc, newMap, newKeys, _poolEpoch);
        SnapshotsPatched++;
        return _latest;
    }

    // A column is copied only for a value that differs: a text is often replaced by one of the same length.
    private static void Write(ref int[]? copy, int[] column, int i, int value)
    {
        if ((copy ?? column)[i] != value)
        {
            copy ??= (int[])column.Clone();
            copy[i] = value;
        }
    }

    // More text nodes than this replaced in one commit are built whole: matching them is not worth it.
    private const int MostTextReplaced = 64;

    // The text nodes a commit put in the place of others, each with the index it takes, when that is all it did to the tree: the same parent
    // and the same neighbours, which were there before. Null otherwise.
    private List<(int Index, int Slot)>? ReplacedText(Arena old, int[] map, ulong[] keys, DocumentChanges ch)
    {
        int n = ch.Inserted.Count, count = old.Count;
        if (n == 0 || n != ch.Removed.Count || n > MostTextReplaced)
        {
            return null;
        }

        var gone = new HashSet<int>(n);
        foreach (RemovedNode r in ch.Removed)
        {
            int i = r.Node.IsNull ? -1 : IndexIn(map, keys, r.Node.Key, count);
            if (i < 0 || old.Kind[i] != (byte)NodeKind.Text || !gone.Add(i))
            {
                return null;
            }
        }

        var replaced = new List<(int, int)>(n);
        foreach (InsertedNode ins in ch.Inserted)
        {
            int s = ins.Node.IsNull ? -1 : ins.Node.Slot;
            if (s < 0 || _kind[s] != (byte)NodeKind.Text || _parent[s] < 0)
            {
                return null;
            }

            int parent = IndexIn(map, keys, Pack(_parent[s], _gen[_parent[s]]), count);
            if (parent < 0 || old.Kind[parent] != (byte)NodeKind.Element)
            {
                return null;
            }

            int prev = _prev[s] < 0 ? -1 : IndexIn(map, keys, Pack(_prev[s], _gen[_prev[s]]), count);
            int next = _next[s] < 0 ? -1 : IndexIn(map, keys, Pack(_next[s], _gen[_next[s]]), count);
            if ((_prev[s] >= 0 && prev < 0) || (_next[s] >= 0 && next < 0))
            {
                return null;
            }

            int at = prev < 0 ? old.First[parent] : old.Next[prev];
            if (at < 0 || old.Parent[at] != parent || old.Next[at] != next || old.Ns[at] != _ns[s] || !gone.Remove(at))
            {
                return null;
            }

            replaced.Add((at, s));
        }

        return replaced;
    }

    // The elements of the earlier snapshot whose attributes now have other names or another order, by index in it. A change set compares
    // attributes by name, so it says nothing of one removed and set again, which moves to the end.
    private List<int> LaidOutAnew(Arena old, int[] map, ulong[] keys, long since)
    {
        var list = new List<int>();
        foreach ((long version, _, ulong[] touched, _) in _journal)
        {
            if (version <= since)
            {
                continue;
            }

            foreach (ulong key in touched)
            {
                int i = IndexIn(map, keys, key, old.Count);
                if (i < 0 || old.Kind[i] != (byte)NodeKind.Element || !Alive(key))
                {
                    continue;
                }

                int s = (int)(uint)key;
                bool same = _attrCount[s] == old.AttrCount[i];
                for (int k = 0; same && k < _attrCount[s]; k++)
                {
                    AttrRec r = AttrRecAt(_attrStart[s] + k);
                    int at = old.AttrStart[i] + k;
                    same = old.AName[at] == r.Name && old.AFlags[at] == SnapshotAttrFlags(r.Ns);
                }

                if (!same)
                {
                    list.Add(i);
                }
            }
        }

        return list;
    }

    private static int IndexIn(int[] map, ulong[] keys, ulong key, int count)
    {
        if (key == 0)
        {
            return -1;
        }

        int slot = (int)(uint)key;
        if (slot >= map.Length)
        {
            return -1;
        }

        int i = map[slot];
        return i >= 0 && i < count && keys[i] == key ? i : -1;
    }

    // The reference targets and adopted sheet specifiers of the shadow roots the snapshot holds, by their index in it.
    private void CopyRootTables(Arena a, int[] map, ulong[] keys)
    {
        a.RefTargets = null;
        a.AdoptedSpecs = null;
        if (_refTargets is not null)
        {
            foreach ((int slot, string value) in _refTargets)
            {
                int i = IdxOf(map, keys, slot, a.Count);
                if (i >= 0)
                {
                    a.SetRefTarget(i, value);
                }
            }
        }

        if (_adoptedSpecs is not null)
        {
            foreach ((int slot, string value) in _adoptedSpecs)
            {
                int i = IdxOf(map, keys, slot, a.Count);
                if (i >= 0)
                {
                    a.SetAdoptedSpecs(i, value);
                }
            }
        }
    }

    // Writes the attribute rows of the changed elements into <paramref name="a"/>. While each keeps its names, only the value columns are
    // copied. Otherwise the attribute columns are laid out again, the rows between the changed elements copied in runs.
    private bool PatchAttributes(Arena a, Arena old, ulong[] keys, List<int> changed)
    {
        Unique(changed);
        int appended = 0, left = 0;
        bool sameRows = true;
        foreach (int i in changed)
        {
            int s = (int)(uint)keys[i];
            appended += _attrCount[s];
            left += old.AttrCount[i];
            sameRows &= _attrCount[s] == old.AttrCount[i];
            for (int k = 0; sameRows && k < _attrCount[s]; k++)
            {
                AttrRec r = AttrRecAt(_attrStart[s] + k);
                int ai = old.AttrStart[i] + k;
                sameRows = old.AName[ai] == r.Name && old.AFlags[ai] == SnapshotAttrFlags(r.Ns);
            }
        }

        if (sameRows)
        {
            a.AValOff = (int[])old.AValOff.Clone();
            a.AValLen = (int[])old.AValLen.Clone();
            foreach (int i in changed)
            {
                int s = (int)(uint)keys[i];
                for (int k = 0; k < _attrCount[s]; k++)
                {
                    AttrRec r = AttrRecAt(_attrStart[s] + k);
                    a.AValOff[old.AttrStart[i] + k] = r.Off;
                    a.AValLen[old.AttrStart[i] + k] = r.Len;
                }
            }

            return true;
        }

        // Attributes of other namespaces have columns of their own, which only the whole build lays out.
        if (old.Uris is not null || old.AttrPrefix is not null)
        {
            return false;
        }

        // The changed elements get new rows at the end, and the rows they had are left behind.
        a.AttrStart = (int[])old.AttrStart.Clone();
        a.AttrCount = (int[])old.AttrCount.Clone();
        foreach (int i in changed)
        {
            a.AttrCount[i] = 0;
        }

        int at = AppendRows(a, old, appended, left);
        foreach (int i in changed)
        {
            int s = (int)(uint)keys[i];
            a.AttrStart[i] = at;
            a.AttrCount[i] = _attrCount[s];
            for (int k = 0; k < _attrCount[s]; k++, at++)
            {
                AttrRec r = AttrRecAt(_attrStart[s] + k);
                if (r.Ns == AttributeNamespace.Other)
                {
                    return false;
                }

                a.AName[at] = r.Name;
                a.AFlags[at] = SnapshotAttrFlags(r.Ns);
                a.AValOff[at] = r.Off;
                a.AValLen[at] = r.Len;
            }
        }

        return true;
    }

    private static void Unique(List<int> indices)
    {
        if (indices.Count < 2)
        {
            return;
        }

        indices.Sort();
        int unique = 1;
        for (int k = 1; k < indices.Count; k++)
        {
            if (indices[k] != indices[unique - 1])
            {
                indices[unique++] = indices[k];
            }
        }

        indices.RemoveRange(unique, indices.Count - unique);
    }

    // The capacity an attribute column of a snapshot is made with: the rows, and some for those later snapshots add.
    private static int RowCapacity(int rows) => checked(rows + (rows >> 3) + 16);

    // Gives <paramref name="a"/> attribute columns for the earlier snapshot's rows and <paramref name="appended"/> more, and returns where the
    // new ones are to be written. <paramref name="left"/> rows of the earlier one belong to no element any more. The elements of
    // <paramref name="a"/> that keep their rows have them in AttrStart and AttrCount; those getting new ones have a count of zero.
    //
    // While there is room, the earlier snapshot's arrays are shared and written only past its AttrTotal, which neither it nor any before
    // it reads. That holds because a snapshot is only made from the latest one, so no other writes there. Once the rows left behind are a
    // quarter of all, or the room is used up, the rows are laid out again, in document order.
    private int AppendRows(Arena a, Arena old, int appended, int left)
    {
        int total = checked(old.AttrTotal + appended), dead = old.MovedAttributeRows + left;
        int room = Math.Min(Math.Min(old.AName.Length, old.AFlags.Length), Math.Min(old.AValOff.Length, old.AValLen.Length));
        int at = old.AttrTotal;
        if (total > room || dead > total >> 2)
        {
            int capacity = RowCapacity(total - dead);
            a.AName = new int[capacity];
            a.AFlags = new byte[capacity];
            a.AValOff = new int[capacity];
            a.AValLen = new int[capacity];

            // Rows that lie together are copied together.
            int from = 0, length = 0;
            at = 0;
            for (int i = 0; i < a.Count; i++)
            {
                if (a.Kind[i] != (byte)NodeKind.Element)
                {
                    continue;
                }

                int start = a.AttrStart[i], n = a.AttrCount[i];
                a.AttrStart[i] = at + length;
                if (n == 0)
                {
                    continue;
                }

                if (start != from + length)
                {
                    CopyRows(old, a, from, at, length);
                    at += length;
                    from = start;
                    length = 0;
                }

                length += n;
            }

            CopyRows(old, a, from, at, length);
            at += length;
            total = at + appended;
            dead = 0;
        }
        else
        {
            a.AName = old.AName;
            a.AFlags = old.AFlags;
            a.AValOff = old.AValOff;
            a.AValLen = old.AValLen;
        }

        a.AttrTotal = total;
        a.MovedAttributeRows = dead;
        a.ANameStart = a.ANameEnd = a.AValStart = a.AValEnd = Zeros(total);
        return at;
    }

    private static void CopyRows(Arena from, Arena to, int start, int dest, int length)
    {
        Array.Copy(from.AName, start, to.AName, dest, length);
        Array.Copy(from.AFlags, start, to.AFlags, dest, length);
        Array.Copy(from.AValOff, start, to.AValOff, dest, length);
        Array.Copy(from.AValLen, start, to.AValLen, dest, length);
    }

    private static byte SnapshotAttrFlags(AttributeNamespace ns) =>
        (byte)(AF.ValueSide | (ns == AttributeNamespace.Other ? AF.Ext : (byte)ns << AF.NsShift) | (byte)AttributeQuote.DoubleQuoted);

    private CustomElementFacts? CustomFactsOf(ulong[] keys, int count)
    {
        List<int> order = Interlocked.Exchange(ref _buildOrder, null) ?? new List<int>(count);
        order.Clear();
        for (int i = 0; i < count; i++)
        {
            order.Add((int)(uint)keys[i]);
        }

        CustomElementFacts? facts = CeBuildFacts(order);
        order.Clear();
        Volatile.Write(ref _buildOrder, order);
        return facts;
    }

    /// <summary>A snapshot of the working tree built whole, not cached: what <see cref="PatchSnapshot"/> must equal.</summary>
    internal WorkingSnapshot BuildWholeSnapshot()
    {
        Document d = BuildArena(0, true, default, out int[]? indexOfSlot, out ulong[]? keys);
        return new WorkingSnapshot(this, _version, d, indexOfSlot, keys, _poolEpoch);
    }

    private int[]? _identityMap;

    internal int[] IdentityMap(int count)
    {
        int[]? m = Volatile.Read(ref _identityMap);
        if (m is null || m.Length != count)
        {
            m = new int[count];
            for (int i = 0; i < m.Length; i++)
            {
                m[i] = i;
            }

            Volatile.Write(ref _identityMap, m);
        }

        return m;
    }

    private NameTable NamesForSnapshot()
    {
        if (_lastNamesClone is null || _lastNamesCount != _names.DynamicCount)
        {
            _lastNamesClone = _names.Clone();
            _lastNamesCount = _names.DynamicCount;
        }

        return _lastNamesClone;
    }

    private List<int>? _buildOrder;

    // Writes the arena columns of the subtree at root in document order (a template's content follows the template element).
    private Document BuildArena(int root, bool wantMaps, CancellationToken ct, out int[]? indexOfSlot, out ulong[]? keys, WorkingSnapshot? previous = null)
    {
        // Sized by what the walk finds, not by the document: serializing a small subtree of a big document must not allocate for the whole of it.
        // The list of a whole document is kept for the next build: a page builds one for nearly every change.
        List<int> order = wantMaps ? Interlocked.Exchange(ref _buildOrder, null) ?? new List<int>(Math.Min(_live, 1 << 16)) : new List<int>(16);
        var stack = new Stack<int>();
        stack.Push(root);
        int attrTotal = 0;
        bool aux = false;
        int[]? idx = wantMaps ? new int[_count] : null;
        Dictionary<int, int>? dict = null;
        if (idx is not null)
        {
            Array.Fill(idx, -1);
        }

        while (stack.Count > 0)
        {
            int n = stack.Pop();
            if (idx is not null)
            {
                idx[n] = order.Count;
            }

            order.Add(n);
            if ((order.Count & 4095) == 0)
            {
                ct.ThrowIfCancellationRequested();
            }

            if (_kind[n] == (byte)NodeKind.Element)
            {
                attrTotal += _attrCount[n];
                aux |= _aux[n] >= 0;
            }
            else if (_kind[n] == (byte)NodeKind.ShadowRoot)
            {
                aux = true;
            }

            for (int c = _last[n]; c >= 0; c = _prev[c])
            {
                stack.Push(c);
            }

            if (_kind[n] == (byte)NodeKind.Element && _aux[n] >= 0)
            {
                stack.Push(_aux[n]);
            }
        }

        int count = order.Count;
        if (idx is null)
        {
            dict = new Dictionary<int, int>(count);
            for (int i = 0; i < count; i++)
            {
                dict[order[i]] = i;
            }
        }

        // What a snapshot of this document never has (places in a source) is one column of -1 or zeros, shared by every snapshot: a finished
        // arena is not written to. The columns that are written are made to size.
        int[] none = MinusOnes(count);
        int rows = Math.Max(attrTotal, 1);
        int[] zeros = Zeros(rows);
        // The snapshot that is kept has room for the rows the ones made from it add.
        int capacity = wantMaps ? RowCapacity(attrTotal) : rows;
        // Text or a small part replaced by one of the same shape leaves the numbering as it was, and most columns with it. A column that
        // comes out equal to the basis's is taken from the basis, and the array written here waits for the next build.
        // Later snapshots write past the rows of an attribute column they share, so the rows are only taken from a snapshot built here. The
        // starting document is the caller's: other working documents made from it would write into the same arrays.
        Arena? basis = previous?.Document.Arena;
        bool sameNodes = basis is not null && basis.Count == count;
        bool sameRows = basis is not null && previous!.SlotMap is not null && basis.AttrTotal == attrTotal;
        SpareColumns? spare = sameNodes || sameRows ? Interlocked.Exchange(ref _spareColumns, null) ?? new SpareColumns() : null;
        var a = new Arena
        {
            Count = count,
            Kind = Column(spare?.Kind, count), Ns = Column(spare?.Ns, count), Flags = Column(spare?.Flags, count), Name = Column(spare?.Name, count),
            Parent = Column(spare?.Parent, count), First = Column(spare?.First, count), Last = Column(spare?.Last, count),
            Next = Column(spare?.Next, count), Prev = Column(spare?.Prev, count),
            AttrStart = Column(spare?.AttrStart, count), AttrCount = Column(spare?.AttrCount, count),
            DataOff = Column(spare?.DataOff, count), DataLen = Column(spare?.DataLen, count),
            SrcStart = none, SrcEnd = none, EndStart = none, EndEnd = none, Aux = none,
            AName = RowColumn(spare?.AName, rows, capacity), AFlags = RowColumn(spare?.AFlags, rows, capacity),
            AValOff = RowColumn(spare?.AValOff, rows, capacity), AValLen = RowColumn(spare?.AValLen, rows, capacity),
            ANameStart = zeros, ANameEnd = zeros, AValStart = zeros, AValEnd = zeros,
        };
        if (aux)
        {
            a.Aux = new int[count];
            Array.Fill(a.Aux, -1);
        }

        int documentElement = -1;
        int doctype = -1;
        for (int i = 0; i < count; i++)
        {
            if ((i & 4095) == 0)
            {
                ct.ThrowIfCancellationRequested();
            }

            int s = order[i];
            NodeKind kind = (NodeKind)_kind[s];
            a.Kind[i] = (byte)kind;
            a.Ns[i] = _ns[s];
            a.Name[i] = kind is NodeKind.Element or NodeKind.DocumentType or NodeKind.ProcessingInstruction ? _name[s] : 0;
            a.Parent[i] = s == root ? -1 : Map(idx, dict, _parent[s]);
            a.First[i] = Map(idx, dict, _first[s]);
            a.Last[i] = Map(idx, dict, _last[s]);
            a.Next[i] = s == root ? -1 : Map(idx, dict, _next[s]);
            a.Prev[i] = s == root ? -1 : Map(idx, dict, _prev[s]);
            var flags = (ushort)(F.Synthesized | (_flags[s] & F.StyleAttributeIgnored));
            if ((_flags[s] & FIntegration) != 0)
            {
                flags |= F.IntegrationPoint;
            }

            if (kind == NodeKind.Element)
            {
                if (_uriOf is not null && (_ns[s] == (byte)ElementNamespace.Other || _pfxOf![s] != 0))
                {
                    a.Uris ??= _uris.ToArray();
                    if (_ns[s] == (byte)ElementNamespace.Other)
                    {
                        a.NodeUri ??= new int[count];
                        a.NodeUri[i] = _uriOf[s];
                    }

                    if (_pfxOf![s] != 0)
                    {
                        a.NodePrefix ??= new int[count];
                        a.NodePrefix[i] = _pfxOf[s];
                    }
                }

                if (_aux[s] >= 0)
                {
                    a.Aux[i] = Map(idx, dict, _aux[s]);
                }
                a.AttrStart[i] = a.AttrTotal;
                a.AttrCount[i] = _attrCount[s];
                for (int k = 0; k < _attrCount[s]; k++)
                {
                    int row = _attrStart[s] + k;
                    AttrRec r = AttrRecAt(row);
                    bool other = r.Ns == AttributeNamespace.Other;
                    int ai = a.AttrTotal++;
                    a.AName[ai] = r.Name;
                    a.AFlags[ai] = SnapshotAttrFlags(r.Ns);
                    a.AValOff[ai] = r.Off;
                    a.AValLen[ai] = r.Len;
                    if (other)
                    {
                        a.Uris ??= _uris.ToArray();
                        a.AttrUri ??= new int[Math.Max(attrTotal, 1)];
                        a.AttrPrefix ??= new int[Math.Max(attrTotal, 1)];
                        a.AttrUri[ai] = r.Uri;
                        a.AttrPrefix[ai] = r.Pfx;
                    }
                }
            }
            else if (kind == NodeKind.ShadowRoot)
            {
                // The root's host is its owner; its properties travel in the column a root has no text for.
                // The host is in the arena unless the root itself is the top of it (serializing a root).
                if (s != root && _owner[s] >= 0)
                {
                    a.Aux[i] = Map(idx, dict, _owner[s]);
                }
                a.DataOff[i] = _dataOff[s];
                a.SetRefTarget(i, RefTargetOf(s));
                a.SetAdoptedSpecs(i, AdoptedSpecsOf(s));
            }
            else if (kind is NodeKind.Text or NodeKind.Comment or NodeKind.ProcessingInstruction)
            {
                flags |= F.DataSide;
                a.DataOff[i] = _dataOff[s];
                a.DataLen[i] = _dataLen[s];
            }

            a.Flags[i] = flags;
            if (root == 0)
            {
                if (_parent[s] == 0 && documentElement < 0 && kind == NodeKind.Element)
                {
                    documentElement = i;
                }

                if (_parent[s] == 0 && doctype < 0 && kind == NodeKind.DocumentType)
                {
                    doctype = i;
                }
            }
        }

        if (spare is not null)
        {
            ShareEqualColumns(a, basis!, spare, sameNodes, sameRows);
            Volatile.Write(ref _spareColumns, spare);
        }

        a.Side = _pool;
        a.SideLen = _poolLen;
        bool isFragment = _kind[root] == (byte)NodeKind.DocumentFragment;
        (string publicId, string systemId) = doctype >= 0 ? DoctypeIdsOf(order[doctype]) : _kind[root] == (byte)NodeKind.DocumentType ? DoctypeIdsOf(root) : (string.Empty, string.Empty);
        var doc = new Document(a, NamesForSnapshot(), s_emptySource, _mode, isFragment, documentElement, doctype, publicId, systemId, [])
        {
            ScriptingEnabled = _scripting,
            ManualSlotAssignments = ManualAssignmentsFor(idx, dict),
            CustomFacts = CeBuildFacts(order),
            IsXmlContent = _xml,
            IsXmlTree = _xml,
        };
        if (wantMaps)
        {
            keys = new ulong[count];
            for (int i = 0; i < count; i++)
            {
                keys[i] = Pack(order[i], _gen[order[i]]);
            }

            indexOfSlot = idx;
        }
        else
        {
            keys = null;
            indexOfSlot = null;
        }

        if (wantMaps && order.Capacity / 4 <= count)
        {
            order.Clear();
            Volatile.Write(ref _buildOrder, order);
        }

        return doc;
    }

    // The arrays of the last build that came out equal to its basis's and were not handed out.
    private sealed class SpareColumns
    {
        public byte[]? Kind, Ns, AFlags;
        public ushort[]? Flags;
        public int[]? Name, Parent, First, Last, Next, Prev, AttrStart, AttrCount, DataOff, DataLen, AName, AValOff, AValLen;
    }

    private SpareColumns? _spareColumns;

    // The spare array if it has the length, cleared, since not every entry of a column is written.
    private static T[] Column<T>(T[]? spare, int length)
    {
        if (spare is null || spare.Length != length)
        {
            return new T[length];
        }

        Array.Clear(spare);
        return spare;
    }

    private static T[] RowColumn<T>(T[]? spare, int rows, int capacity)
    {
        if (spare is null || spare.Length < rows || spare.Length > capacity)
        {
            return new T[capacity];
        }

        Array.Clear(spare);
        return spare;
    }

    // Each spare field is left holding the array that was not used, so that no array is both in a snapshot and spare.
    private static void ShareEqualColumns(Arena a, Arena basis, SpareColumns spare, bool sameNodes, bool sameRows)
    {
        int nodes = a.Count, rows = a.AttrTotal;
        spare.Kind = Share(ref a.Kind, basis.Kind, nodes, sameNodes);
        spare.Ns = Share(ref a.Ns, basis.Ns, nodes, sameNodes);
        spare.Flags = Share(ref a.Flags, basis.Flags, nodes, sameNodes);
        spare.Name = Share(ref a.Name, basis.Name, nodes, sameNodes);
        spare.Parent = Share(ref a.Parent, basis.Parent, nodes, sameNodes);
        spare.First = Share(ref a.First, basis.First, nodes, sameNodes);
        spare.Last = Share(ref a.Last, basis.Last, nodes, sameNodes);
        spare.Next = Share(ref a.Next, basis.Next, nodes, sameNodes);
        spare.Prev = Share(ref a.Prev, basis.Prev, nodes, sameNodes);
        spare.AttrStart = Share(ref a.AttrStart, basis.AttrStart, nodes, sameNodes);
        spare.AttrCount = Share(ref a.AttrCount, basis.AttrCount, nodes, sameNodes);
        spare.DataOff = Share(ref a.DataOff, basis.DataOff, nodes, sameNodes);
        spare.DataLen = Share(ref a.DataLen, basis.DataLen, nodes, sameNodes);
        spare.AName = Share(ref a.AName, basis.AName, rows, sameRows);
        spare.AFlags = Share(ref a.AFlags, basis.AFlags, rows, sameRows);
        spare.AValOff = Share(ref a.AValOff, basis.AValOff, rows, sameRows);
        spare.AValLen = Share(ref a.AValLen, basis.AValLen, rows, sameRows);
    }

    // Takes the basis's array where its first <paramref name="length"/> entries are those written, and gives back the one written.
    private static T[]? Share<T>(ref T[] written, T[] basis, int length, bool possible)
        where T : IEquatable<T>
    {
        if (!possible || basis.Length < length || !basis.AsSpan(0, length).SequenceEqual(written.AsSpan(0, length)))
        {
            return null;
        }

        T[] spare = written;
        written = basis;
        return spare;
    }

    private static int Map(int[]? idx, Dictionary<int, int>? dict, int slot) => slot < 0 ? -1 : idx is not null ? idx[slot] : dict![slot];

    // ---- commit ----

    /// <summary>
    /// Closes the transaction. With edits pending it computes their net effect, bumps <see cref="Version"/> and tells the observers; the commit
    /// cannot fail on the content of the edits (each was checked when it was made). With nothing pending it returns the empty commit: O(1),
    /// no allocation, the same <see cref="DocumentCommit.Snapshot"/> as the last commit, and no observer runs.
    /// </summary>
    /// <returns>The commit.</returns>
    /// <exception cref="DomException">An observer committed more than <see cref="MutableDocumentOptions.MaxObserverNesting"/> times during one delivery (the commit itself is complete).</exception>
    public DocumentCommit Commit()
    {
        if (!_dirty)
        {
            // An edit refused part way (a value over the limit) changes nothing but may have listed its node as touched. The list goes now:
            // kept, it would stand for whatever node uses the slot next, and the next commit would not report that one.
            if (_baseOrder.Count > 0)
            {
                ClearBase();
                ClearOrderSnap();
            }

            FlushPendingFree();
            return _emptyCommit ??= new DocumentCommit(this, _version, true, DocumentChanges.Empty(_version));
        }

        ulong[] keys = TouchedKeys();

        // The classified result is complete before anyone sees it, so the lists the other parts of the commit report are set on it directly.
        DocumentChanges changes = Classify(_txnBaseline ??= new TxnBaseline(this), keys, _version, _version + 1);
        if (_rootCount > 0 || _txnFlat.Count > 0 || changes.ChildListChanged.Count > 0)
        {
            (IReadOnlyList<MutableNode> flat, IReadOnlyList<MutableNode> slots, IReadOnlyList<MutableNode> roots) = TakeShadowTxn(changes.ChildListChanged);
            changes.FlatChildrenChanged = flat;
            changes.SlotsChanged = slots;
            changes.ShadowRootsAttached = roots;
        }

        if (_ceTxnChanged is { Count: > 0 })
        {
            changes.CustomElementsChanged = CeTakeChanged();
        }

        if (_styleIgnoredTxn is { Count: > 0 })
        {
            changes.StyleAttributeIgnoredChanged = TakeStyleIgnoredTxn();
            changes.Impact |= StyleImpact.Attributes;
        }

        WorkingSnapshot? previous = _latest;
        // With no snapshot since the commit before, the last one built stays the basis for a few commits: what changed since it is worked out
        // when the next is built. It is one snapshot, as is held between any two flushes.
        if (previous is not null)
        {
            _patchBasis = previous;
            _patchChanges = changes;
        }
        else
        {
            _patchChanges = null;
            if (_patchBasis is { } older && _version + 1 - older.Version > MostCommitsSinceBasis)
            {
                _patchBasis = null;
            }
        }

        _version++;
        IReadOnlyList<MutableNode> adopted = TakeAdoptedTxn(_version);
        if (adopted.Count > 0)
        {
            changes.AdoptedStyleSheetsChanged = adopted;
            changes.Impact |= StyleImpact.StyleSheets;
        }

        long bytes = changes.ApproximateBytes() + (sizeof(ulong) * (long)keys.Length);
        _journal.Enqueue((_version, changes, keys, bytes));
        _journalBytes += bytes;

        // The newest commit stays whatever it weighs, so that asking for what the last commit changed is always answered precisely.
        while (_journal.Count > 1 && (_journal.Count > _opt.JournalCommits || _journalBytes > _opt.JournalBytes))
        {
            _journalBytes -= _journal.Dequeue().Bytes;
        }

        ClearBase();
        ClearOrderSnap();
        _dirty = false;
        _latest = null;
        _emptyCommit = null;
        FlushPendingFree();
        var commit = new DocumentCommit(this, _version, false, changes);
        commit.SetPrevious(previous);
        Deliver(commit);
        return commit;
    }

    // The touched nodes in the order they were first touched, without those made and released within the transaction: no snapshot, earlier
    // or later, ever holds one of them.
    private ulong[] TouchedKeys()
    {
        int count = 0;
        for (int i = 0; i < _baseKeys.Count; i++)
        {
            ulong key = _baseKeys[i];
            if (_born[(int)(uint)key] != _txn || Alive(key))
            {
                _baseKeys[count++] = key;
            }
        }

        ulong[] keys = new ulong[count];
        _baseKeys.CopyTo(0, keys, 0, count);
        return keys;
    }

    private void FlushPendingFree()
    {
        if (_pendingFree.Count == 0)
        {
            return;
        }

        foreach (int s in _pendingFree)
        {
            ClearDeadSlot(s);
            _free.Push(s);
        }

        _pendingFree.Clear();
    }

    /// <summary>Registers a function called after each non-empty commit, in registration order, on the committing thread.</summary>
    /// <param name="observer">The function. It may read, edit and commit; commits it makes are delivered after the current one, in order.</param>
    /// <returns>An object whose disposal unregisters the observer.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="observer"/> is null.</exception>
    public IDisposable Observe(Action<DocumentCommit> observer)
    {
        ArgumentNullException.ThrowIfNull(observer);
        _observers.Add(observer);
        _observerArray = null;
        return new Registration(this, observer);
    }

    private sealed class Registration(MutableDocument d, Action<DocumentCommit> o) : IDisposable
    {
        public void Dispose()
        {
            d._observers.Remove(o);
            d._observerArray = null;
        }
    }

    private void Deliver(DocumentCommit commit)
    {
        _deliveries.Enqueue(commit);
        if (_delivering)
        {
            if (++_nested > _opt.MaxObserverNesting)
            {
                throw new DomException(DomExceptionKind.LimitExceeded, "More than MaxObserverNesting (" + _opt.MaxObserverNesting + ") commits were made from observers during one delivery.");
            }

            return;
        }

        _delivering = true;
        _nested = 0;
        try
        {
            while (_deliveries.Count > 0)
            {
                DocumentCommit c = _deliveries.Dequeue();
                // The observers as they were when delivery of this commit began: one that registers or unregisters another takes effect from the
                // next commit. The array is kept until the list changes.
                foreach (Action<DocumentCommit> o in _observerArray ??= _observers.ToArray())
                {
                    o(c);
                }
            }
        }
        finally
        {
            _delivering = false;
            _deliveries.Clear();
        }
    }

    /// <summary>
    /// The changes from an earlier snapshot to the latest commit, as one transaction would have made them: first old values, last new values,
    /// and a node inserted and removed in between not listed. Exact while the journal reaches back to <paramref name="earlier"/>
    /// (<see cref="MutableDocumentOptions.JournalCommits"/> commits and <see cref="MutableDocumentOptions.JournalBytes"/>); otherwise <see cref="DocumentChanges.IsApproximate"/> is true.
    /// </summary>
    /// <param name="earlier">A snapshot of this document, made before or at the latest version.</param>
    /// <exception cref="ArgumentNullException"><paramref name="earlier"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="earlier"/> is a snapshot of another document, or of a later version.</exception>
    /// <exception cref="InvalidOperationException">Edits are pending: commit them first.</exception>
    public DocumentChanges ChangesSince(WorkingSnapshot earlier)
    {
        ArgumentNullException.ThrowIfNull(earlier);
        if (!ReferenceEquals(earlier.Source, this) || earlier.Version > _version)
        {
            throw new ArgumentException("The snapshot is not a version of this document up to the latest commit.", nameof(earlier));
        }

        if (_dirty)
        {
            throw new InvalidOperationException("Edits are pending; commit them first.");
        }

        if (earlier.Version == _version)
        {
            // Kept: a host asks at every flush, changed or not.
            return _noChanges?.ToVersion == _version ? _noChanges : _noChanges = DocumentChanges.Empty(_version);
        }

        var candidates = new List<ulong>();
        var flatUnion = new List<MutableNode>();
        var slotUnion = new List<MutableNode>();
        var rootUnion = new List<MutableNode>();
        var customUnion = new List<MutableNode>();
        var styleUnion = new List<MutableNode>();
        var unionSeen = new HashSet<(int, ulong)>();
        var adoptedUnion = new List<MutableNode>();
        long expected = earlier.Version + 1;
        foreach ((long v, DocumentChanges changesOfCommit, ulong[] keys, _) in _journal)
        {
            if (v < expected)
            {
                continue;
            }

            if (v != expected)
            {
                break;
            }

            candidates.AddRange(keys);
            foreach (MutableNode n in changesOfCommit.FlatChildrenChanged)
            {
                if (unionSeen.Add((0, n.Key)) && Alive(n.Key))
                {
                    flatUnion.Add(n);
                }
            }

            foreach (MutableNode n in changesOfCommit.SlotsChanged)
            {
                if (unionSeen.Add((1, n.Key)) && Alive(n.Key))
                {
                    slotUnion.Add(n);
                }
            }

            foreach (MutableNode n in changesOfCommit.AdoptedStyleSheetsChanged)
            {
                if (unionSeen.Add((3, n.Key)) && Alive(n.Key))
                {
                    adoptedUnion.Add(n);
                }
            }

            foreach (MutableNode n in changesOfCommit.CustomElementsChanged)
            {
                if (unionSeen.Add((4, n.Key)) && Alive(n.Key))
                {
                    customUnion.Add(n);
                }
            }

            foreach (MutableNode n in changesOfCommit.StyleAttributeIgnoredChanged)
            {
                if (unionSeen.Add((5, n.Key)) && Alive(n.Key))
                {
                    styleUnion.Add(n);
                }
            }

            foreach (MutableNode n in changesOfCommit.ShadowRootsAttached)
            {
                if (unionSeen.Add((2, n.Key)) && Alive(n.Key))
                {
                    rootUnion.Add(n);
                }
            }

            expected++;
        }

        if (expected != _version + 1)
        {
            const StyleImpact all = StyleImpact.Attributes | StyleImpact.Structure | StyleImpact.Text | StyleImpact.StyleSheets;
            return new DocumentChanges(earlier.Version, _version, [], [], [], [], [], [], [], [], all, true);
        }

        DocumentChanges classified = Classify(new SnapshotBaseline(earlier, candidates), candidates, earlier.Version, _version);
        DocumentChanges result = flatUnion.Count + slotUnion.Count + rootUnion.Count == 0 ? classified : classified.WithShadow(flatUnion, slotUnion, rootUnion);
        if (customUnion.Count > 0)
        {
            result = result.WithCustomElements(customUnion);
        }

        if (styleUnion.Count > 0)
        {
            result = result.WithStyleAttributeIgnored(styleUnion);
        }

        return adoptedUnion.Count == 0 ? result : result.WithAdopted(adoptedUnion);
    }
}
