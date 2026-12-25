using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Threading;
using RecursiveAI.OneHtml.Dom;
using RecursiveAI.OneHtml.Editing;
using RecursiveAI.OneHtml.Encodings;
using RecursiveAI.OneHtml.Parsing;

namespace RecursiveAI.OneHtml.Mutation;

/// <summary>
/// A mutable DOM over the immutable snapshots: nodes are created, inserted, moved and removed with the DOM Standard's
/// mutation methods, edits batch into transactions that <see cref="Commit"/> closes, and each commit reports its net
/// effect and can produce an immutable <see cref="Document"/> snapshot.
/// </summary>
/// <remarks>
/// <para>Reads through <see cref="MutableNode"/> see pending edits; snapshots show only committed state. The document and its nodes are
/// for one writer thread at a time. Commits, change sets and snapshots are immutable and may be read from any thread.</para>
/// <para>A node keeps its identity (<see cref="MutableNode.Key"/>) from creation until it is released, whatever commits happen.
/// Its index in a snapshot changes from snapshot to snapshot; <see cref="WorkingSnapshot"/> converts between the two.</para>
/// </remarks>
public sealed partial class MutableDocument
{
    private struct AttrRec
    {
        public int Name;
        public AttributeNamespace Ns;
        public int Off;
        public int Len;

        // Zero, or an index into the attribute-extension table: the row has a namespace URI and prefix beyond the parser's three, or an Attr handle was given out for it.
        public int Ext;

        // The namespace URI index and the prefix (name atom plus one) of an attribute in AttributeNamespace.Other.
        public int Uri;
        public int Pfx;
    }

    private AttrRec AttrRecAt(int row) => new() { Name = _aName[row], Ns = AttrNs(row), Off = _aOff[row], Len = _aLen[row], Ext = _aExt is null ? 0 : _aExt[row], Uri = _aExt is null ? 0 : _aUri![row], Pfx = _aExt is null ? 0 : _aPfx![row] };

    // An attribute in a namespace beyond the parser's three has the AF.Ext flag; its URI index and prefix are in the _aUri and _aPfx columns, which exist only once one is made.
    private AttributeNamespace AttrNs(int row) => (_aFlags[row] & AF.Ext) != 0 ? AttributeNamespace.Other : (AttributeNamespace)((_aFlags[row] & AF.NsMask) >> AF.NsShift);

    private void SetAttrRow(int row, int name, AttributeNamespace ns, int off, int len, int uriIdx = 0, int prefixPlus1 = 0)
    {
        _aName[row] = name;
        _aFlags[row] = (byte)(AF.ValueSide | (ns == AttributeNamespace.Other ? AF.Ext : (byte)ns << AF.NsShift) | (byte)AttributeQuote.DoubleQuoted);
        _aOff[row] = off;
        _aLen[row] = len;
        if (_aExt is not null)
        {
            _aExt[row] = 0;
            _aUri![row] = uriIdx;
            _aPfx![row] = prefixPlus1;
        }
        else if (ns == AttributeNamespace.Other)
        {
            EnsureAttrExtColumns();
            _aUri![row] = uriIdx;
            _aPfx![row] = prefixPlus1;
        }
    }

    // The columns of attribute identity and namespaces: allocated with the first need and kept in step with the other attribute columns.
    private void EnsureAttrExtColumns()
    {
        if (_aExt is null)
        {
            _aExt = new int[_aName.Length];
            _aUri = new int[_aName.Length];
            _aPfx = new int[_aName.Length];
        }
    }

    private void CopyAttrRows(int from, int to, int count)
    {
        Array.Copy(_aName, from, _aName, to, count);
        Array.Copy(_aFlags, from, _aFlags, to, count);
        Array.Copy(_aOff, from, _aOff, to, count);
        Array.Copy(_aLen, from, _aLen, to, count);
        if (_aExt is not null)
        {
            Array.Copy(_aExt, from, _aExt, to, count);
            Array.Copy(_aUri!, from, _aUri!, to, count);
            Array.Copy(_aPfx!, from, _aPfx!, to, count);
        }
    }

    private const ushort FLive = 0x4000;
    private const ushort FIntegration = F.IntegrationPoint;

    // A CDATA section is a text node with this flag; the arena's flag bits do not use it.
    private const ushort FCData = 0x1000;

    private readonly MutableDocumentOptions _opt;
    private readonly NameTable _names;
    private QuirksMode _mode;
    private readonly bool _scripting;
    private string _publicId = string.Empty;
    private string _systemId = string.Empty;
    private readonly int _atomStyle;
    private readonly int _atomLink;
    private readonly int _atomBase;

    // Node columns, indexed by slot.
    private byte[] _kind;
    private byte[] _ns;
    private ushort[] _flags;
    private int[] _name;
    private int[] _parent;
    private int[] _first;
    private int[] _last;
    private int[] _next;
    private int[] _prev;
    private int[] _attrStart;
    private int[] _attrCount;
    private int[] _attrCap;
    private int[] _dataOff;
    private int[] _dataLen;
    private int[] _aux;
    private int[] _owner;
    private int[] _gen;
    private int[] _height;
    // The transaction that made the node in the slot (0: it came with the document).
    private int[] _born;
    private int _count;
    private int _live;
    private readonly Stack<int> _free = new();
    private readonly List<int> _pendingFree = [];
    private readonly HashSet<ulong> _releasedWithSheet = [];
    private int _sheetNodes;

    // Attribute rows and the character pool.
    // Attribute rows as columns, in the layout of the arena's attribute columns, so the live query view can read them in place.
    private int[] _aName = new int[16];
    private byte[] _aFlags = new byte[16];
    private int[]? _aExt;
    private int[]? _aUri;
    private int[]? _aPfx;
    private int[] _aOff = new int[16];
    private int[] _aLen = new int[16];
    private int _attrLen;
    private long _attrDead;
    private int _attrLive;
    private char[] _pool = new char[256];
    private int _poolLen;

    // Counts the compactions: after one, the offsets a snapshot holds are not the working tree's.
    private int _poolEpoch;
    private long _liveChars;
    private long _deadChars;

    private static readonly SourceText s_emptySource = SourceText.FromString(string.Empty);

    private MutableDocument(MutableDocumentOptions options, NameTable names, QuirksMode mode, bool scripting, int capacity)
    {
        _opt = options;
        _specifierResolver = options.AdoptedSheetSpecifierResolver;
        _resolveSpecs = options.ResolveSpecs;
        _names = names;
        _mode = mode;
        _scripting = scripting;
        capacity = Math.Max(capacity, 16);
        _kind = new byte[capacity];
        _ns = new byte[capacity];
        _flags = new ushort[capacity];
        _name = new int[capacity];
        _parent = new int[capacity];
        _first = new int[capacity];
        _last = new int[capacity];
        _next = new int[capacity];
        _prev = new int[capacity];
        _attrStart = new int[capacity];
        _attrCount = new int[capacity];
        _attrCap = new int[capacity];
        _dataOff = new int[capacity];
        _dataLen = new int[capacity];
        _aux = new int[capacity];
        _owner = new int[capacity];
        _gen = new int[capacity];
        _height = new int[capacity];
        _born = new int[capacity];
        _atomStyle = names.Intern("style");
        _atomLink = names.Intern("link");
        _atomBase = names.Intern("base");
        _atomSlot = names.Intern("slot");
        _atomNameAttr = names.Intern("name");
        _atomSlotAttr = _atomSlot;
        _atomChecked = names.Intern("checked");
    }

    /// <summary>Starts a working document from a parsed document; node <c>i</c> of <paramref name="source"/> gets the slot <c>i</c>, and version 0 of <see cref="Snapshot"/> is <paramref name="source"/> itself.</summary>
    /// <param name="source">The document to start from. It is not changed.</param>
    /// <param name="options">Limits; <see langword="null"/> for the defaults.</param>
    /// <exception cref="ArgumentNullException"><paramref name="source"/> is null.</exception>
    /// <exception cref="DomException"><paramref name="source"/> is larger than a limit of <paramref name="options"/> (kind <see cref="DomExceptionKind.LimitExceeded"/>).</exception>
    public static MutableDocument Create(Document source, MutableDocumentOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(source);
        options ??= new MutableDocumentOptions();
        Arena a = source.Arena;
        if (a.Count > options.MaxNodes || a.AttrTotal - a.MovedAttributeRows > options.MaxTotalAttributes)
        {
            throw new DomException(DomExceptionKind.LimitExceeded, "The document is larger than MaxNodes or MaxTotalAttributes.");
        }

        var d = new MutableDocument(options, source.Names.Clone(), source.Mode, source.ScriptingEnabled, a.Count + 16);
        d._count = a.Count;
        d._live = a.Count;
        for (int i = 0; i < a.Count; i++)
        {
            d._kind[i] = a.Kind[i];
            d._ns[i] = a.Ns[i];
            d._flags[i] = (ushort)(FLive | (a.Flags[i] & F.IntegrationPoint) | (a.Kind[i] is (byte)NodeKind.Text or (byte)NodeKind.Comment or (byte)NodeKind.ProcessingInstruction ? F.DataSide : 0));
            d._name[i] = a.Name[i];
            d._parent[i] = a.Parent[i];
            d._first[i] = a.First[i];
            d._last[i] = a.Last[i];
            d._next[i] = a.Next[i];
            d._prev[i] = a.Prev[i];
            d._aux[i] = a.Kind[i] is (byte)NodeKind.Element or (byte)NodeKind.ShadowRoot ? a.Aux[i] : -1;
            d._owner[i] = -1;
            d._gen[i] = 1;
            if (a.Kind[i] == (byte)NodeKind.DocumentType)
            {
                (d._doctypeIds ??= [])[i] = (source.DoctypePublicId, source.DoctypeSystemId);
            }
            if (a.Kind[i] == (byte)NodeKind.ShadowRoot)
            {
                d._dataOff[i] = a.DataOff[i];
                d.SetRefTarget(i, a.RefTargetOf(i));
                d.SetAdoptedSpecs(i, a.AdoptedSpecsOf(i));
            }

            if (a.Kind[i] is (byte)NodeKind.Text or (byte)NodeKind.Comment or (byte)NodeKind.ProcessingInstruction)
            {
                ReadOnlySpan<char> data = new Node(source, i).Data;
                d._dataOff[i] = d.PoolAdd(data);
                d._dataLen[i] = data.Length;
            }

            int ac = a.AttrCount[i];
            d._attrStart[i] = d._attrLen;
            d._attrCount[i] = ac;
            d._attrCap[i] = ac;
            d.EnsureAttrs(ac);
            for (int k = 0; k < ac; k++)
            {
                var at = new Attr(source, a.AttrStart[i] + k);
                ReadOnlySpan<char> v = at.Value;
                d.SetAttrRow(d._attrLen++, a.AName[a.AttrStart[i] + k], at.Namespace, d.PoolAdd(v), v.Length);
            }

            d._attrLive += ac;
            if (a.Kind[i] == (byte)NodeKind.DocumentType || (a.Kind[i] == (byte)NodeKind.Element && (a.Name[i] == d._atomStyle || a.Name[i] == d._atomLink || a.Name[i] == d._atomBase)))
            {
                d._sheetNodes++;
            }

            if (a.Kind[i] == (byte)NodeKind.Element && a.Ns[i] == (byte)ElementNamespace.Html && a.Name[i] == N.Selectedcontent)
            {
                d._scEver = true;
            }
        }

        for (int i = 0; i < a.Count; i++)
        {
            if (d._aux[i] >= 0 && a.Kind[i] == (byte)NodeKind.Element)
            {
                d._owner[d._aux[i]] = i;
            }
        }

        d.LoadNamespacesFrom(source);
        d.ComputeHeights();
        d.InitializeShadowState();
        d._latest = WorkingSnapshot.Initial(d, source);
        d._lastNamesClone = null;
        return d;
    }

    /// <summary>The same as <c>Create(Document.Parse(html, parse), options)</c>.</summary>
    /// <param name="html">The markup.</param>
    /// <param name="parse">Parse options, or <see langword="null"/>.</param>
    /// <param name="options">Limits, or <see langword="null"/>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="html"/> is null.</exception>
    public static MutableDocument Parse(string html, ParseOptions? parse = null, MutableDocumentOptions? options = null) => Create(Document.Parse(html, parse), options);

    /// <summary>The options this document was made with.</summary>
    public MutableDocumentOptions Options => _opt;

    /// <summary>The document node, or the document fragment of a fragment document.</summary>
    public MutableNode Root => new(this, 0, _gen[0]);

    /// <summary>The first element child of the root, or the null node.</summary>
    public MutableNode DocumentElement
    {
        get
        {
            for (int c = _first[0]; c >= 0; c = _next[c])
            {
                if (_kind[c] == (byte)NodeKind.Element)
                {
                    return Make(c);
                }
            }

            return default;
        }
    }

    /// <summary>One more than the largest slot ever handed out. Size slot-indexed side arrays to this and grow them when it changes; it only grows.</summary>
    public int SlotCapacity => _count;

    /// <summary>The live slots: attached and detached nodes.</summary>
    public int NodeCount => _live;

    /// <summary>The nodes reachable from <see cref="Root"/>.</summary>
    public int AttachedNodeCount
    {
        get
        {
            int n = 0;
            var stack = new Stack<int>();
            stack.Push(0);
            while (stack.Count > 0)
            {
                int s = stack.Pop();
                n++;
                for (int c = _first[s]; c >= 0; c = _next[c])
                {
                    stack.Push(c);
                }
            }

            return n;
        }
    }

    /// <summary>The number of live nodes with no parent, other than the root and template content (the subtrees <see cref="Release"/> can free).</summary>
    public int DetachedRootCount
    {
        get
        {
            int n = 0;
            for (int i = 1; i < _count; i++)
            {
                if ((_flags[i] & FLive) != 0 && _parent[i] < 0 && _owner[i] < 0)
                {
                    n++;
                }
            }

            return n;
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal MutableNode Make(int slot) => slot < 0 ? default : new MutableNode(this, slot, _gen[slot]);

    internal static ulong Pack(int slot, int gen) => ((ulong)(uint)gen << 32) | (uint)slot;

    internal bool Alive(ulong key)
    {
        int slot = (int)(uint)key;
        return key != 0 && slot < _count && _gen[slot] == (int)(key >> 32) && (_flags[slot] & FLive) != 0;
    }

    internal ulong KeyOf(int slot) => slot < 0 ? 0 : Pack(slot, _gen[slot]);

    // ---- slots ----

    private int NewSlot(NodeKind kind, ElementNamespace ns, int name)
    {
        if ((long)_live + _pendingFree.Count >= _opt.MaxNodes)
        {
            throw new DomException(DomExceptionKind.LimitExceeded, "MaxNodes (" + _opt.MaxNodes + ") would be exceeded.");
        }

        int s;
        if (_free.Count > 0)
        {
            s = _free.Pop();
        }
        else
        {
            s = _count;
            if (s == _kind.Length)
            {
                GrowNodes();
            }

            _count = s + 1;
            _gen[s] = 1;
        }

        _born[s] = _txn;
        _kind[s] = (byte)kind;
        _ns[s] = (byte)ns;
        _flags[s] = (ushort)(FLive | (kind is NodeKind.Text or NodeKind.Comment or NodeKind.ProcessingInstruction ? F.DataSide : 0));
        _name[s] = name;
        _parent[s] = -1;
        _first[s] = -1;
        _last[s] = -1;
        _next[s] = -1;
        _prev[s] = -1;
        _attrStart[s] = 0;
        _attrCount[s] = 0;
        _attrCap[s] = 0;
        _dataOff[s] = 0;
        _dataLen[s] = 0;
        _aux[s] = -1;
        _owner[s] = -1;
        _height[s] = 0;
        if (ns == ElementNamespace.Other && _uriOf is null)
        {
            // "Some other namespace" with no URI given is no namespace (URI index 0), which needs the column.
            EnsureNodeExt();
        }

        if (_uriOf is not null)
        {
            _uriOf[s] = 0;
            _pfxOf![s] = 0;
        }

        // Only a doctype has identifiers, and a slot is used again as whatever comes next.
        if (kind == NodeKind.DocumentType)
        {
            _doctypeIds?.Remove(s);
        }

        if (_refTargets is { Count: > 0 })
        {
            _refTargets.Remove(s);
        }

        if (_adoptedSpecs is { Count: > 0 })
        {
            _adoptedSpecs.Remove(s);
        }

        _live++;
        if (kind == NodeKind.Element && ns == ElementNamespace.Html && name == N.Selectedcontent)
        {
            _scEver = true;
        }

        if (kind == NodeKind.DocumentType || (kind == NodeKind.Element && (name == _atomStyle || name == _atomLink || name == _atomBase)))
        {
            _sheetNodes++;
        }

        if (_search is not null && kind == NodeKind.Element)
        {
            SearchElementCreated(s, name);
        }

        return s;
    }

    private void GrowNodes()
    {
        int cap = (int)Math.Min((long)_kind.Length * 2, Array.MaxLength);
        Array.Resize(ref _kind, cap);
        Array.Resize(ref _ns, cap);
        Array.Resize(ref _flags, cap);
        Array.Resize(ref _name, cap);
        Array.Resize(ref _parent, cap);
        Array.Resize(ref _first, cap);
        Array.Resize(ref _last, cap);
        Array.Resize(ref _next, cap);
        Array.Resize(ref _prev, cap);
        Array.Resize(ref _attrStart, cap);
        Array.Resize(ref _attrCount, cap);
        Array.Resize(ref _attrCap, cap);
        Array.Resize(ref _dataOff, cap);
        Array.Resize(ref _dataLen, cap);
        Array.Resize(ref _aux, cap);
        Array.Resize(ref _owner, cap);
        Array.Resize(ref _gen, cap);
        Array.Resize(ref _height, cap);
        Array.Resize(ref _born, cap);
        if (_uriOf is not null)
        {
            Array.Resize(ref _uriOf, cap);
            Array.Resize(ref _pfxOf, cap);
        }
    }

    private void ComputeHeights()
    {
        var order = new List<int>(_count);
        var stack = new Stack<int>();
        stack.Push(0);
        for (int i = 1; i < _count; i++)
        {
            if (_parent[i] < 0 && _owner[i] < 0)
            {
                stack.Push(i);
            }
        }

        for (int i = 0; i < _count; i++)
        {
            if (_owner[i] >= 0)
            {
                stack.Push(i);
            }
        }

        while (stack.Count > 0)
        {
            int n = stack.Pop();
            order.Add(n);
            for (int c = _first[n]; c >= 0; c = _next[c])
            {
                stack.Push(c);
            }
        }

        for (int i = order.Count - 1; i >= 0; i--)
        {
            int n = order[i];
            int p = _parent[n];
            if (p >= 0 && _height[p] < _height[n] + 1)
            {
                _height[p] = _height[n] + 1;
            }
        }
    }

    // ---- the character pool ----

    private int PoolAdd(ReadOnlySpan<char> text)
    {
        if (_deadChars > _liveChars + PoolSlack)
        {
            CompactPool();
        }

        if (_liveChars + _detachedChars + text.Length > _opt.MaxValueStoreChars)
        {
            throw new DomException(DomExceptionKind.LimitExceeded, "MaxValueStoreChars (" + _opt.MaxValueStoreChars + ") would be exceeded.");
        }

        long need = (long)_poolLen + text.Length;
        if (need > Array.MaxLength)
        {
            CompactPool();
            need = (long)_poolLen + text.Length;
            if (need > Array.MaxLength)
            {
                throw new DomException(DomExceptionKind.LimitExceeded, "The character pool is full.");
            }
        }

        if (need > _pool.Length)
        {
            GrowPool(need);
        }

        int off = _poolLen;
        text.CopyTo(_pool.AsSpan(off));
        _poolLen += text.Length;
        _liveChars += text.Length;
        return off;
    }

    // The one value with room reserved behind it in the pool (see PoolAppend). The room counts as live while it is reserved.
    private int _growSlot = -1;
    private int _growOffset;
    private int _growLength;
    private int _growSpare;
    private int _growEpoch;

    // Appends to a node's character data in amortized constant time per character. A value at the end of the pool is extended
    // in place. One that something was stored after (parser text before a table, with a comment inside the table in between)
    // moves to the end once and takes as much spare room as it is long, so later appends do not copy it again.
    private void PoolAppend(int slot, ReadOnlySpan<char> data)
    {
        int oldLen = _dataLen[slot];
        int newLen = checked(oldLen + data.Length);
        if (_growSlot == slot && _growEpoch == _poolEpoch && _growOffset == _dataOff[slot] && _growLength == oldLen && data.Length <= _growSpare)
        {
            data.CopyTo(_pool.AsSpan(_dataOff[slot] + oldLen));
            _growLength = newLen;
            _growSpare -= data.Length;
            _dataLen[slot] = newLen;
            return;
        }

        if (_dataOff[slot] + oldLen == _poolLen)
        {
            // PoolAdd may compact the pool, which keeps values in slot order, so the new characters may not follow the old ones.
            int off = PoolAdd(data);
            if (off == _dataOff[slot] + oldLen)
            {
                _dataLen[slot] = newLen;
                return;
            }

            PoolKill(data.Length);
        }

        ReleaseSpare();
        if (_deadChars > _liveChars + PoolSlack)
        {
            CompactPool();
        }

        long room = (long)_opt.MaxValueStoreChars - _liveChars - _detachedChars - data.Length;
        if (room < 0)
        {
            throw new DomException(DomExceptionKind.LimitExceeded, "MaxValueStoreChars (" + _opt.MaxValueStoreChars + ") would be exceeded.");
        }

        int spare = (int)Math.Min(Math.Min(newLen, Math.Max(0, room - oldLen)), Array.MaxLength - Math.Min((long)_poolLen + newLen, Array.MaxLength));
        long need = (long)_poolLen + newLen + spare;
        if (need > Array.MaxLength)
        {
            throw new DomException(DomExceptionKind.LimitExceeded, "The character pool is full.");
        }

        if (need > _pool.Length)
        {
            GrowPool(need);
        }

        int moved = _poolLen;
        _pool.AsSpan(_dataOff[slot], oldLen).CopyTo(_pool.AsSpan(moved));
        data.CopyTo(_pool.AsSpan(moved + oldLen));
        _poolLen = moved + newLen + spare;
        _liveChars += data.Length + spare;
        _deadChars += oldLen;
        _dataOff[slot] = moved;
        _dataLen[slot] = newLen;
        _growSlot = slot;
        _growOffset = moved;
        _growLength = newLen;
        _growSpare = spare;
        _growEpoch = _poolEpoch;
    }

    private void ReleaseSpare()
    {
        if (_growSlot >= 0 && _growEpoch == _poolEpoch)
        {
            _liveChars -= _growSpare;
            _deadChars += _growSpare;
        }

        _growSlot = -1;
    }

    private void GrowPool(long need)
    {
        long cap = Math.Min(Math.Max(need, (long)_pool.Length * 2), Array.MaxLength);
        var bigger = new char[cap];
        Array.Copy(_pool, bigger, _poolLen);
        _pool = bigger;
    }

    // How many dead entries a store may hold on top of as many as are live before it is compacted. A compaction walks every slot, so the
    // allowance grows with their number: the walk then costs a constant amount per character or row that died, however small the live part is.
    private long PoolSlack => Math.Max(4096L, _count);

    private long AttrSlack => Math.Max(1024L, _count);

    // How often the character store was compacted; for tests that count the work.
    internal int PoolCompactions => _poolEpoch;

    private void PoolKill(int length)
    {
        _liveChars -= length;
        _deadChars += length;
    }

    // Copies the live values into a fresh array; snapshots keep the old one. The array has room for the dead characters a pool may hold before the
    // next compaction (twice the live ones and the slack PoolAdd allows), so a document that keeps replacing small values does not regrow the pool
    // by doubling after every compaction.
    private void CompactPool()
    {
        var fresh = new char[Math.Max(256, (int)Math.Min(2L * _liveChars + PoolSlack + 512, Array.MaxLength))];
        int len = 0;
        for (int s = 0; s < _count; s++)
        {
            if ((_flags[s] & FLive) == 0)
            {
                continue;
            }

            if (_kind[s] is (byte)NodeKind.Text or (byte)NodeKind.Comment or (byte)NodeKind.ProcessingInstruction)
            {
                Array.Copy(_pool, _dataOff[s], fresh, len, _dataLen[s]);
                _dataOff[s] = len;
                len += _dataLen[s];
            }

            int st = _attrStart[s];
            for (int k = 0; k < _attrCount[s]; k++)
            {
                int row = st + k;
                Array.Copy(_pool, _aOff[row], fresh, len, _aLen[row]);
                _aOff[row] = len;
                len += _aLen[row];
            }
        }

        _pool = fresh;
        _poolEpoch++;
        _poolLen = len;
        _liveChars = len;
        _deadChars = 0;
    }

    // ---- attribute rows ----

    private void EnsureAttrs(int extra)
    {
        long need = (long)_attrLen + extra;
        if (need > _aName.Length)
        {
            int cap = (int)Math.Min(Math.Max(need, (long)_aName.Length * 2), Array.MaxLength);
            Array.Resize(ref _aName, cap);
            Array.Resize(ref _aFlags, cap);
            Array.Resize(ref _aOff, cap);
            Array.Resize(ref _aLen, cap);
            if (_aExt is not null)
            {
                Array.Resize(ref _aExt, cap);
                Array.Resize(ref _aUri, cap);
                Array.Resize(ref _aPfx, cap);
            }
        }
    }

    private void CompactAttrs()
    {
        int freshCap = (int)Math.Min(2L * _attrLive + AttrSlack + 16, Array.MaxLength);
        var freshName = new int[freshCap];
        var freshFlags = new byte[freshCap];
        var freshOff = new int[freshCap];
        var freshLen = new int[freshCap];
        int[]? freshExt = _aExt is null ? null : new int[freshCap];
        int[]? freshUri = _aExt is null ? null : new int[freshCap];
        int[]? freshPfx = _aExt is null ? null : new int[freshCap];
        int len = 0;
        for (int s = 0; s < _count; s++)
        {
            if ((_flags[s] & FLive) == 0 || _attrCount[s] == 0)
            {
                if ((_flags[s] & FLive) != 0)
                {
                    _attrStart[s] = len;
                    _attrCap[s] = 0;
                }

                continue;
            }

            Array.Copy(_aName, _attrStart[s], freshName, len, _attrCount[s]);
            Array.Copy(_aFlags, _attrStart[s], freshFlags, len, _attrCount[s]);
            Array.Copy(_aOff, _attrStart[s], freshOff, len, _attrCount[s]);
            Array.Copy(_aLen, _attrStart[s], freshLen, len, _attrCount[s]);
            if (freshExt is not null)
            {
                Array.Copy(_aExt!, _attrStart[s], freshExt, len, _attrCount[s]);
                Array.Copy(_aUri!, _attrStart[s], freshUri!, len, _attrCount[s]);
                Array.Copy(_aPfx!, _attrStart[s], freshPfx!, len, _attrCount[s]);
            }

            _attrStart[s] = len;
            _attrCap[s] = _attrCount[s];
            len += _attrCount[s];
        }

        _aName = freshName;
        _aFlags = freshFlags;
        _aOff = freshOff;
        _aLen = freshLen;
        _aExt = freshExt;
        _aUri = freshUri;
        _aPfx = freshPfx;
        _attrLen = len;
        _attrDead = 0;
    }

    // ---- names ----

    private int InternName(ReadOnlySpan<char> name)
    {
        int id = _names.Find(name);
        if (id >= 0)
        {
            return id;
        }

        if (_names.DynamicCount >= _opt.MaxNames)
        {
            throw new DomException(DomExceptionKind.LimitExceeded, "MaxNames (" + _opt.MaxNames + ") would be exceeded.");
        }

        return _names.Intern(name);
    }

    // ---- factories ----

    /// <summary>Makes a detached element. In the HTML namespace the name is lower-cased with ASCII case folding, as <c>createElement</c> does in an HTML document.</summary>
    /// <param name="localName">The element name.</param>
    /// <param name="ns">The namespace; HTML by default.</param>
    /// <exception cref="ArgumentNullException"><paramref name="localName"/> is null.</exception>
    /// <exception cref="DomException"><see cref="DomExceptionKind.InvalidCharacter"/> for an empty or malformed name; <see cref="DomExceptionKind.LimitExceeded"/>.</exception>
    public MutableNode CreateElement(string localName, ElementNamespace ns = ElementNamespace.Html)
    {
        ArgumentNullException.ThrowIfNull(localName);
        CheckElementName(localName);
        string n = ns == ElementNamespace.Html && !_xml ? AsciiLower(localName) : localName;
        if (CeActive)
        {
            return CreateElement(n, ns, null);
        }

        int atom = InternName(n);
        int s = NewSlot(NodeKind.Element, ns, atom);
        if (ns == ElementNamespace.Html && atom == N.Template)
        {
            int c = NewSlot(NodeKind.DocumentFragment, ElementNamespace.Html, 0);
            _aux[s] = c;
            _owner[c] = s;
        }

        return Make(s);
    }

    /// <summary>Makes a detached text node.</summary>
    /// <param name="data">The characters.</param>
    /// <exception cref="ArgumentNullException"><paramref name="data"/> is null.</exception>
    /// <exception cref="DomException"><see cref="DomExceptionKind.LimitExceeded"/>.</exception>
    public MutableNode CreateTextNode(string data) => CreateData(NodeKind.Text, data);

    /// <summary>Makes a detached comment.</summary>
    /// <param name="data">The comment's data.</param>
    /// <exception cref="ArgumentNullException"><paramref name="data"/> is null.</exception>
    /// <exception cref="DomException"><see cref="DomExceptionKind.LimitExceeded"/>.</exception>
    public MutableNode CreateComment(string data) => CreateData(NodeKind.Comment, data);

    /// <summary>Makes an empty detached document fragment.</summary>
    /// <exception cref="DomException"><see cref="DomExceptionKind.LimitExceeded"/>.</exception>
    public MutableNode CreateDocumentFragment() => Make(NewSlot(NodeKind.DocumentFragment, ElementNamespace.Html, 0));

    private MutableNode CreateData(NodeKind kind, string data)
    {
        ArgumentNullException.ThrowIfNull(data);
        CheckValue(data.Length);
        int s = NewSlot(kind, ElementNamespace.Html, 0);
        try
        {
            _dataOff[s] = PoolAdd(data);
        }
        catch
        {
            ReleaseSlotNow(s);
            throw;
        }

        _dataLen[s] = data.Length;
        return Make(s);
    }

    // A dead slot reads as an empty comment with no links, so tables the live view builds over every slot never follow stale pointers into
    // slots that have since been reused.
    private void ClearDeadSlot(int s)
    {
        _kind[s] = (byte)NodeKind.Comment;
        _parent[s] = -1;
        _first[s] = -1;
        _last[s] = -1;
        _next[s] = -1;
        _prev[s] = -1;
        _attrCount[s] = 0;
        _dataLen[s] = 0;
        _aux[s] = -1;
        _owner[s] = -1;
        _idIndexes?.Remove(s);
        _scriptPositions?.Remove(s);
        _liveEpoch++;
        _structVersion++;
    }

    private void ReleaseSlotNow(int s)
    {
        ForgetFormSlot(s);
        if (HasShadowSlotState)
        {
            ForgetShadowSlot(s);
        }

        _flags[s] = 0;
        ClearDeadSlot(s);
        _live--;
        _free.Push(s);
    }

    private void CheckValue(int length)
    {
        if (length > _opt.MaxValueLength)
        {
            throw new DomException(DomExceptionKind.LimitExceeded, "MaxValueLength (" + _opt.MaxValueLength + ") would be exceeded.");
        }
    }

    // DOM "valid element local name": not empty; starts with an ASCII letter, ':', '_' or a non-ASCII character; has no ASCII whitespace,
    // U+0000, '/' or '>'. (createElement's InvalidCharacterError.)
    private static void CheckElementName(string name)
    {
        bool ok = name.Length > 0 && (name[0] is (>= 'a' and <= 'z') or (>= 'A' and <= 'Z') or ':' or '_' or >= '\u0080');
        if (ok)
        {
            foreach (char c in name)
            {
                if (c is '\t' or '\n' or '\f' or '\r' or ' ' or '\0' or '/' or '>')
                {
                    ok = false;
                    break;
                }
            }
        }

        if (!ok)
        {
            throw new DomException(DomExceptionKind.InvalidCharacterError, "The string is not a valid element local name.");
        }
    }

    private static void CheckName(string name)
    {
        if (name.Length == 0)
        {
            throw new DomException(DomExceptionKind.InvalidCharacter, "A name must not be empty.");
        }

        foreach (char c in name)
        {
            if (c is '\t' or '\n' or '\f' or '\r' or ' ' or '\0' or '/' or '>' or '=')
            {
                throw new DomException(DomExceptionKind.InvalidCharacter, "The name contains a character a name cannot hold.");
            }
        }
    }

    internal static string AsciiLowerInternal(string s) => AsciiLower(s);

    internal static string AsciiLower(string s)
    {
        for (int i = 0; i < s.Length; i++)
        {
            if (s[i] is >= 'A' and <= 'Z')
            {
                return string.Create(s.Length, s, static (span, src) =>
                {
                    for (int k = 0; k < span.Length; k++)
                    {
                        char ch = src[k];
                        span[k] = ch is >= 'A' and <= 'Z' ? (char)(ch + 0x20) : ch;
                    }
                });
            }
        }

        return s;
    }

    /// <summary>Copies a subtree of a snapshot into detached nodes of this document; the ids are new.</summary>
    /// <param name="source">A node of any <see cref="Document"/> (not a document root; use its children).</param>
    /// <param name="deep">Whether to copy the descendants.</param>
    /// <exception cref="ArgumentException"><paramref name="source"/> is the null node or a document.</exception>
    /// <exception cref="DomException"><see cref="DomExceptionKind.LimitExceeded"/>.</exception>
    public MutableNode Import(Node source, bool deep = true)
    {
        bool own = CeBegin(false);
        bool copying = _copying;
        try
        {
            _copying = true;
            return ImportCore(source, deep, allRoots: false, DocSel);
        }
        finally
        {
            _copying = copying;
            CeEnd(own);
        }
    }

    // DOM importNode copies the roots of clonable hosts; the fragment parser's results keep every root the parser attached.
    private MutableNode ImportCore(Node source, bool deep, bool allRoots, RegSel ctx, bool tplCtx = false)
    {
        if (source.IsNull || source.Kind == NodeKind.Document)
        {
            throw new ArgumentException("The node must be a node of a document and not a document.", nameof(source));
        }

        if (source.Kind == NodeKind.ShadowRoot)
        {
            throw new DomException(DomExceptionKind.NotSupportedError, "A shadow root cannot be imported.");
        }

        int root = ImportShallow(source, ctx, out RegSel rootSel);
        if (deep)
        {
            var stack = new Stack<(Node Src, int Dst, RegSel Sel, bool Tpl)>();
            stack.Push((source, root, rootSel, tplCtx));
            while (stack.Count > 0)
            {
                (Node s, int d, RegSel sel, bool tpl) = stack.Pop();
                if (s.Kind == NodeKind.Element && !s.TemplateContent.IsNull && _aux[d] >= 0)
                {
                    // The content of a template belongs to an inert document, which has no registry.
                    stack.Push((s.TemplateContent, _aux[d], RegSel.Null, true));
                }
                else if (s.Kind == NodeKind.Element && !s.ShadowRoot.IsNull && (allRoots || s.ShadowRoot.Clonable) && _aux[d] < 0)
                {
                    int rd = ImportRoot(s.ShadowRoot, d, tpl, out RegSel rootRegistry);
                    stack.Push((s.ShadowRoot, rd, rootRegistry, tpl));
                }

                for (Node c = s.FirstChild; !c.IsNull; c = c.NextSibling)
                {
                    int cd = ImportShallow(c, sel, out RegSel childSel);
                    AppendRaw(d, cd);
                    stack.Push((c, cd, childSel, tpl));
                }
            }
        }

        RecomputeHeights(root);
        FireAppendedAttributesInTree(root);
        return Make(root);
    }

    // Attaches a root with the properties of an imported one to the detached host and returns it.
    private int ImportRoot(Node root, int host, bool inTemplate, out RegSel registry)
    {
        int r = NewSlot(NodeKind.ShadowRoot, ElementNamespace.Html, 0);
        _dataOff[r] = ShadowBitsOf(root) | (root.Document!.Arena.DataOff[root.Index] & ShadowBits.AvailableToInternals);
        // A declarative root made from a template with shadowrootcustomelementregistry has a null registry and keeps it (HTML 13.2.6.4.4).
        registry = DocSel;
        if (root.Document!.Arena.DataOff[root.Index] is var rb && (rb & ShadowBits.NullRegistry) != 0)
        {
            registry = RegSel.Null;
            CeSetSel(r, registry);
            CeEnsure(r).KeepNull = true;
        }
        else if (inTemplate)
        {
            // A root made inside template content takes the registry of the inert document: none.
            registry = RegSel.Null;
            CeSetSel(r, registry);
        }

        SetRefTarget(r, root.ReferenceTarget);
        SetAdoptedSpecs(r, root.AdoptedStyleSheetSpecifiers);
        _owner[r] = host;
        _aux[host] = r;
        _aux[r] = host;
        _rootCount++;
        return r;
    }

    private static int ShadowBitsOf(Node root)
    {
        int bits = ShadowBits.Declarative & (root.IsDeclarativeShadowRoot ? ~0 : 0);
        if (root.ShadowRootMode == ShadowRootMode.Closed)
        {
            bits |= ShadowBits.Closed;
        }

        if (root.DelegatesFocus)
        {
            bits |= ShadowBits.DelegatesFocus;
        }

        if (root.Clonable)
        {
            bits |= ShadowBits.Clonable;
        }

        if (root.Serializable)
        {
            bits |= ShadowBits.Serializable;
        }

        if (root.SlotAssignment == SlotAssignmentMode.Manual)
        {
            bits |= ShadowBits.Manual;
        }

        return bits;
    }

    private int ImportShallow(Node n, RegSel parentSel, out RegSel sel)
    {
        int s;
        sel = parentSel;
        switch (n.Kind)
        {
            case NodeKind.Element:
                s = Make(CreateElementAtom(n.Namespace, InternName(n.LocalName.AsSpan()))).Slot;
                if (n.Namespace == ElementNamespace.Other || n.Prefix is not null)
                {
                    SetElementNamespace(s, n.NamespaceURI, n.Prefix);
                }

                bool nullMarker = false;
                foreach (Attr a in n.Attributes)
                {
                    if (a.Namespace == AttributeNamespace.Other)
                    {
                        AddAttrCore(s, a.Namespace, InternName(a.LocalName.AsSpan()), a.Value, UriIndex(a.NamespaceUri), a.Prefix is null ? 0 : InternName(a.Prefix.AsSpan()) + 1);
                    }
                    else
                    {
                        AddAttrCore(s, a.Namespace, InternName(a.LocalName.AsSpan()), a.Value);
                    }

                    if (n.Namespace == ElementNamespace.Html && a.Namespace == AttributeNamespace.None && a.LocalName == "customelementregistry")
                    {
                        nullMarker = true;
                    }
                }

                // The parser gives an element with a customelementregistry attribute a null registry, and its descendants inherit it (HTML 4.13.6).
                if (nullMarker)
                {
                    sel = RegSel.Null;
                }

                if (_ceRegistry is not null || !IsDocDefault(sel))
                {
                    CeFinishCreatedFromMarkup(s, n.Namespace == ElementNamespace.Html ? n.GetAttribute("is") : null, sel);
                    if (nullMarker)
                    {
                        CeEnsure(s).KeepNull = true;
                    }
                }

                break;
            case NodeKind.Text:
            case NodeKind.Comment:
            case NodeKind.ProcessingInstruction:
                s = NewSlot(n.Kind, ElementNamespace.Html, n.Kind == NodeKind.ProcessingInstruction ? InternName(n.LocalName.AsSpan()) : 0);
                ReadOnlySpan<char> data = n.Data;
                CheckValue(data.Length);
                _dataOff[s] = PoolAdd(data);
                _dataLen[s] = data.Length;
                break;
            case NodeKind.DocumentType:
                s = NewSlot(NodeKind.DocumentType, ElementNamespace.Html, InternName(n.LocalName.AsSpan()));
                (_doctypeIds ??= [])[s] = (n.PublicId, n.SystemId);
                break;
            default:
                s = NewSlot(NodeKind.DocumentFragment, ElementNamespace.Html, 0);
                break;
        }

        return s;
    }

    private int CreateElementAtom(ElementNamespace ns, int atom)
    {
        int s = NewSlot(NodeKind.Element, ns, atom);
        if (ns == ElementNamespace.Html && atom == N.Template)
        {
            int c = NewSlot(NodeKind.DocumentFragment, ElementNamespace.Html, 0);
            _aux[s] = c;
            _owner[c] = s;
        }

        return s;
    }

    /// <summary>Copies a node of this document into a detached node (DOM <c>cloneNode</c>).</summary>
    /// <param name="node">The node to copy.</param>
    /// <param name="deep">Whether to copy the descendants.</param>
    /// <exception cref="DomException"><see cref="DomExceptionKind.WrongDocument"/>, <see cref="DomExceptionKind.StaleNode"/>, <see cref="DomExceptionKind.LimitExceeded"/>.</exception>
    public MutableNode CloneNode(MutableNode node, bool deep = false)
    {
        bool own = CeBegin(false);
        try
        {
            return CloneNodeCore(node, deep, RegSel.Null);
        }
        finally
        {
            CeEnd(own);
        }
    }

    // forSelectedContent leaves out what the clone of an option's child for a selectedcontent excludes (HTML 4.10.7): such nodes are
    // never made, so no step hears of them.
    private MutableNode CloneNodeCore(MutableNode node, bool deep, RegSel fallback, bool forSelectedContent = false)
    {
        int src = Check(node);
        if (_kind[src] == (byte)NodeKind.ShadowRoot)
        {
            throw new DomException(DomExceptionKind.NotSupportedError, "A shadow root cannot be cloned.");
        }

        int root = CloneShallow(src);
        CeCloneRegistry(src, root, fallback);
        if (TracksTemplateDocument && CeInTemplateContent(src))
        {
            // A copy made inside the template contents owner document stays in it until it is inserted elsewhere.
            CeEnsure(root).TemplateDocument = true;
        }

        var stack = new Stack<(int Src, int Dst, bool Children, RegSel Fallback)>();
        stack.Push((src, root, deep, fallback));
        while (stack.Count > 0)
        {
            (int s, int d, bool children, RegSel fb) = stack.Pop();
            if (_aux[s] >= 0 && _aux[d] >= 0 && _kind[_aux[s]] == (byte)NodeKind.DocumentFragment)
            {
                stack.Push((_aux[s], _aux[d], children, RegSel.Null));
            }

            // DOM 4.5: a shadow host whose root is clonable gets a clonable root with the same properties, and the root's children are cloned
            // whether or not the subtree is (the copy is shallow only for the light tree).
            int sr = RootOfHost(s);
            if (sr >= 0 && (_dataOff[sr] & ShadowBits.Clonable) != 0 && RootOfHost(d) < 0)
            {
                int rd = NewSlot(NodeKind.ShadowRoot, ElementNamespace.Html, 0);
                _dataOff[rd] = _dataOff[sr] | ShadowBits.Clonable;
                SetRefTarget(rd, RefTargetOf(sr));
                SetAdoptedSpecs(rd, AdoptedSpecsOf(sr));
                _owner[rd] = d;
                _aux[d] = rd;
                _aux[rd] = d;
                _rootCount++;
                CeCloneRootRegistry(sr, rd);
                stack.Push((sr, rd, true, RegSel.Null));
            }

            if (!children)
            {
                continue;
            }

            // An element that keeps a null registry stops the fallback for its descendants (DOM 4.5 "clone a node", childFallbackRegistry).
            RegSel childFallback = _kind[s] == (byte)NodeKind.Element && CeGet(s) is { Mode: RegMode.Null, KeepNull: true } ? RegSel.Null : fb;
            for (int c = _first[s]; c >= 0; c = _next[c])
            {
                if (forSelectedContent && ScExcluded(this, c))
                {
                    continue;
                }

                int cd = CloneShallow(c);
                CeCloneRegistry(c, cd, childFallback);
                AppendRaw(d, cd);
                stack.Push((c, cd, true, childFallback));
            }
        }

        // The copy was built top-down, so the heights its parents got while it grew are too small; the depth check relies on upper bounds.
        RecomputeHeights(root);
        if (_hooks is not null)
        {
            FireCloning(src, root, deep, forSelectedContent);
        }

        return Make(root);
    }

    private int CloneShallow(int s)
    {
        int d;
        switch ((NodeKind)_kind[s])
        {
            case NodeKind.Element:
                d = CreateElementAtom((ElementNamespace)_ns[s], _name[s]);
                _flags[d] |= (ushort)(_flags[s] & FIntegration);
                if (_uriOf is not null)
                {
                    _uriOf[d] = _uriOf[s];
                    _pfxOf![d] = _pfxOf[s];
                }

                for (int k = 0; k < _attrCount[s]; k++)
                {
                    AttrRec r = AttrRecAt(_attrStart[s] + k);
                    if (r.Ns == AttributeNamespace.Other)
                    {
                        AddAttrCore(d, r.Ns, r.Name, _pool.AsSpan(r.Off, r.Len), _aUri![_attrStart[s] + k], _aPfx![_attrStart[s] + k]);
                    }
                    else
                    {
                        AddAttrCore(d, r.Ns, r.Name, _pool.AsSpan(r.Off, r.Len));
                    }
                }

                break;
            case NodeKind.Text:
            case NodeKind.Comment:
            case NodeKind.ProcessingInstruction:
                d = NewSlot((NodeKind)_kind[s], ElementNamespace.Html, _name[s]);
                _dataOff[d] = PoolAdd(_pool.AsSpan(_dataOff[s], _dataLen[s]));
                _dataLen[d] = _dataLen[s];
                _flags[d] |= (ushort)(_flags[s] & FCData);
                break;
            case NodeKind.DocumentType:
                d = NewSlot(NodeKind.DocumentType, ElementNamespace.Html, _name[s]);
                (_doctypeIds ??= [])[d] = _doctypeIds.TryGetValue(s, out (string, string) ids) ? ids : (string.Empty, string.Empty);
                break;
            default:
                d = NewSlot(NodeKind.DocumentFragment, ElementNamespace.Html, 0);
                break;
        }

        return d;
    }

    // Appends without validation or change tracking, to a node nothing has seen yet.
    private void AppendRaw(int parent, int child)
    {
        _parent[child] = parent;
        int last = _last[parent];
        _prev[child] = last;
        if (last >= 0)
        {
            _next[last] = child;
        }
        else
        {
            _first[parent] = child;
        }

        _last[parent] = child;
        if (_height[parent] < _height[child] + 1)
        {
            _height[parent] = _height[child] + 1;
        }
    }

    /// <summary>
    /// Parses markup with the HTML fragment parsing algorithm in the context of <paramref name="context"/> and returns a detached
    /// fragment holding the nodes (scripts stay inert text).
    /// </summary>
    /// <param name="html">The markup.</param>
    /// <param name="context">The element the fragment would be the content of.</param>
    /// <exception cref="ArgumentNullException"><paramref name="html"/> is null.</exception>
    /// <exception cref="DomException"><see cref="DomExceptionKind.WrongDocument"/>, <see cref="DomExceptionKind.StaleNode"/>, <see cref="DomExceptionKind.HierarchyRequest"/> when the context is not an element; <see cref="DomExceptionKind.LimitExceeded"/>.</exception>
    /// <exception cref="HtmlLimitExceededException">The markup exceeds <see cref="MutableDocumentOptions.FragmentLimits"/>.</exception>
    public MutableNode ParseFragment(string html, MutableNode context) => ParseFragment(html, context, false);

    /// <summary>
    /// <see cref="ParseFragment(string, MutableNode)"/> with the parser's "allow declarative shadow roots" flag: false for <c>innerHTML</c>
    /// and its relatives, true for <c>setHTMLUnsafe</c> and <c>parseHTMLUnsafe</c> (HTML 13.4, the fragment parsing algorithm). With it set, a
    /// <c>template shadowrootmode</c> below the top level of the fragment becomes a shadow root of the element it sits in.
    /// </summary>
    /// <param name="html">The markup.</param>
    /// <param name="context">The element the fragment would be the content of.</param>
    /// <param name="declarativeShadowRoots">The flag.</param>
    /// <exception cref="ArgumentNullException"><paramref name="html"/> is null.</exception>
    /// <exception cref="DomException">As for <see cref="ParseFragment(string, MutableNode)"/>.</exception>
    public MutableNode ParseFragment(string html, MutableNode context, bool declarativeShadowRoots)
    {
        ArgumentNullException.ThrowIfNull(html);
        int c = Check(context);
        if (_kind[c] != (byte)NodeKind.Element)
        {
            throw new DomException(DomExceptionKind.HierarchyRequest, "The context must be an element.");
        }

        return ParseFragmentCore(html, c, declarativeShadowRoots, CeContextSel(c));
    }

    // The registry the parser gives the new elements: the one looked up for the node the markup goes into (HTML 13.4 step "create an element given ... the result of looking up a custom element registry given target").
    // The content of a template belongs to an inert document, so its elements have a null registry.
    private RegSel CeContextSel(int c) => (_ceData is null && _ceRegistry is null && _ceDocMode == RegMode.Global) ? RegSel.Global : CeIsHtml(c, "template") || CeInTemplateContent(c) ? RegSel.Null : CeSelOf(c);

    private ParseOptions? _fragmentOptions;
    private ParseOptions? _fragmentOptionsDeclarative;

    // For a context element, the element's own attribute decides, however it was made and whatever it was parsed with (HTML 13.2.6, "HTML
    // integration point"). The flag the parser keeps is for the elements on its stack.
    private bool IsAnnotationIntegrationPoint(int c)
    {
        if (_ns[c] != (byte)ElementNamespace.MathMl || _name[c] != N.AnnotationXml)
        {
            return false;
        }

        int atom = _names.Find("encoding");
        int row = atom < 0 ? -1 : FindAttr(c, AttributeNamespace.None, atom);
        if (row < 0)
        {
            return false;
        }

        AttrRec a = AttrRecAt(row);
        return TreeBuilder.IsHtmlEncoding(_pool.AsSpan(a.Off, a.Len));
    }

    private MutableNode ParseFragmentCore(string html, int c, bool declarativeShadowRoots, RegSel registry)
    {
        bool tplCtx = (_ceData is not null || _ceRegistry is not null) && (CeIsHtml(c, "template") || CeInTemplateContent(c));

        bool inForm = false;
        for (int p = c; p >= 0; p = _parent[p])
        {
            if (_kind[p] == (byte)NodeKind.Element && _ns[p] == (byte)ElementNamespace.Html && _name[p] == N.Form)
            {
                inForm = true;
                break;
            }
        }

        var fc = new FragmentContext((ElementNamespace)_ns[c], _names.NameOf(_name[c]), inForm, IsAnnotationIntegrationPoint(c), _mode);
        // The options are the same for every call unless the shadow-host probe was replaced, so they are made once per setting.
        ref ParseOptions? cached = ref declarativeShadowRoots ? ref _fragmentOptionsDeclarative : ref _fragmentOptions;
        if (cached is null || !ReferenceEquals(cached.CustomElementDisablesShadow, CustomElementDisablesShadow))
        {
            cached = new ParseOptions { Limits = _opt.FragmentLimits, ScriptingEnabled = _scripting, DeclarativeShadowRoots = declarativeShadowRoots, CustomElementDisablesShadow = CustomElementDisablesShadow };
        }

        // Parsed markup is not a copy, also when a step of a copy sets it.
        bool copying = _copying;
        _copying = false;
        try
        {
            return TakeFragment(html, fc, cached, registry, tplCtx);
        }
        finally
        {
            _copying = copying;
        }
    }

    // A node named as a child or reference child. One from another document is simply not a child of anything here, so it is a
    // NotFoundError, not a WrongDocumentError (DOM 4.2.3 "pre-remove", "ensure pre-insertion validity" step 3).
    internal int CheckChild(MutableNode node)
    {
        if (!node.IsNull && !ReferenceEquals(node.Document, this))
        {
            throw new DomException(DomExceptionKind.NotFoundError, "The node belongs to another document, so it is not a child of this node.");
        }

        return Check(node);
    }

    internal int Check(MutableNode node) =>
        ReferenceEquals(node.Document, this) && IsLiveSlot(node.RawSlot, node.Generation) ? node.RawSlot : Refuse(node);

    // Whether a slot still holds the node of this generation. The slot of a handle is never negative.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal bool IsLiveSlot(int slot, int generation) => slot < _count && _gen[slot] == generation && (_flags[slot] & FLive) != 0;

    // Kept apart from Check so that the usual case stays small.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private int Refuse(MutableNode node)
    {
        if (node.IsNull)
        {
            throw new ArgumentException("The node is the null node.", nameof(node));
        }

        if (!ReferenceEquals(node.Document, this))
        {
            throw new DomException(DomExceptionKind.WrongDocument, "The node belongs to another MutableDocument; use Import.");
        }

        throw new DomException(DomExceptionKind.StaleNode, "The node was released.");
    }
}
