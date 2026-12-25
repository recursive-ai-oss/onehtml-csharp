using System.Collections.Generic;
using System;

namespace RecursiveAI.OneHtml.Dom;

/// <summary>
/// The flat columns of a document: one slot per node in each node column, one per attribute in each attribute column.
/// Index 0 is the root. Indices are never reused, and what a finished arena holds is never written again. A later snapshot of a mutable
/// document may share its attribute columns and write past <see cref="AttrTotal"/>.
/// </summary>
internal sealed class Arena
{
    // Per-node columns.
    public int Count;
    public byte[] Kind;
    public byte[] Ns;
    public ushort[] Flags;
    public int[] Name;
    public int[] Parent;
    public int[] First;
    public int[] Last;
    public int[] Next;
    public int[] Prev;
    public int[] AttrStart;
    public int[] AttrCount;
    public int[] SrcStart;
    public int[] SrcEnd;
    public int[] EndStart;
    public int[] EndEnd;
    public int[] DataOff;
    public int[] DataLen;

    // Elements: the content fragment of a template, or -1. Text: the end of the side-store space reserved for it.
    public int[] Aux;

    // Per-attribute columns.
    public int AttrTotal;

    // Rows the parser left behind when it moved an element's attributes to the end of the table, and rows it keeps free after them.
    // Neither counts against the limit. A snapshot of a mutable document also leaves behind the rows of elements that changed or left.
    public int MovedAttributeRows;
    public int[] AName;
    public byte[] AFlags;
    public int[] ANameStart;
    public int[] ANameEnd;
    public int[] AValStart;
    public int[] AValEnd;
    public int[] AValOff;
    public int[] AValLen;

    // Namespaces beyond HTML, SVG and MathML, present only in snapshots of a mutable document that used createElementNS or friends.
    // Uris[0] is null (no namespace). NodeUri holds an index into Uris for elements of ElementNamespace.Other; NodePrefix and AttrPrefix
    // hold a name atom plus one (0 for none); AttrUri holds an index into Uris for attributes flagged AF.Ext.
    public string?[]? Uris;
    public int[]? NodeUri;
    public int[]? NodePrefix;
    public int[]? AttrUri;
    public int[]? AttrPrefix;

    // Text the source does not hold verbatim: decoded character references, replaced characters, merged runs.
    public char[] Side = [];
    public int SideLen;

    // Shadow roots: the reference target (the shadowrootreferencetarget attribute, ShadowRoot.referenceTarget) of each root that has one,
    // by root index. A present but empty value is the empty string; a root without one is not in the table.
    public Dictionary<int, string>? RefTargets;

    /// <summary>The reference target of a shadow root, or null.</summary>
    public string? RefTargetOf(int root) => RefTargets is not null && RefTargets.TryGetValue(root, out string? v) ? v : null;

    /// <summary>Sets or (with null) clears the reference target of a root. Only used while the arena is being built.</summary>
    public void SetRefTarget(int root, string? value)
    {
        if (value is null)
        {
            RefTargets?.Remove(root);
            return;
        }

        (RefTargets ??= [])[root] = value;
    }

    // Shadow roots: the raw value of the shadowrootadoptedstylesheets attribute of the template that made the root, by root index. A present but empty
    // value is the empty string; a root made without the attribute is not in the table.
    public Dictionary<int, string>? AdoptedSpecs;

    /// <summary>The raw shadowrootadoptedstylesheets value of a shadow root, or null.</summary>
    public string? AdoptedSpecsOf(int root) => AdoptedSpecs is not null && AdoptedSpecs.TryGetValue(root, out string? v) ? v : null;

    /// <summary>Sets or (with null) clears the adopted style sheet specifiers of a root. Only used while the arena is being built.</summary>
    public void SetAdoptedSpecs(int root, string? value)
    {
        if (value is null)
        {
            AdoptedSpecs?.Remove(root);
            return;
        }

        (AdoptedSpecs ??= [])[root] = value;
    }

    private int _maxNodes;
    private int _maxAttributes;

    /// <summary>
    /// An arena with no storage of its own. The mutable layer points its columns at the arrays of its working tree so the selector
    /// matcher and the node read API can run on the tree as it is, between commits.
    /// </summary>
    internal Arena()
    {
        _maxNodes = int.MaxValue;
        _maxAttributes = int.MaxValue;
        Kind = [];
        Ns = [];
        Flags = [];
        Name = [];
        Parent = [];
        First = [];
        Last = [];
        Next = [];
        Prev = [];
        AttrStart = [];
        AttrCount = [];
        SrcStart = [];
        SrcEnd = [];
        EndStart = [];
        EndEnd = [];
        DataOff = [];
        DataLen = [];
        Aux = [];
        AName = [];
        AFlags = [];
        ANameStart = [];
        ANameEnd = [];
        AValStart = [];
        AValEnd = [];
        AValOff = [];
        AValLen = [];
    }

    /// <summary>
    /// A new arena that shares every column of this one. A finished arena is never written again, so an edit that changes only a few columns
    /// (character data, attribute values) replaces those with copies and keeps the rest, which costs the size of what changed.
    /// </summary>
    public Arena ShareColumns()
    {
        var a = new Arena
        {
            Count = Count, MovedAttributeRows = MovedAttributeRows, Kind = Kind, Ns = Ns, Flags = Flags, Name = Name, Parent = Parent, First = First, Last = Last, Next = Next, Prev = Prev,
            AttrStart = AttrStart, AttrCount = AttrCount, SrcStart = SrcStart, SrcEnd = SrcEnd, EndStart = EndStart, EndEnd = EndEnd,
            DataOff = DataOff, DataLen = DataLen, Aux = Aux, AttrTotal = AttrTotal, AName = AName, AFlags = AFlags, ANameStart = ANameStart,
            ANameEnd = ANameEnd, AValStart = AValStart, AValEnd = AValEnd, AValOff = AValOff, AValLen = AValLen, Uris = Uris, NodeUri = NodeUri,
            NodePrefix = NodePrefix, AttrUri = AttrUri, AttrPrefix = AttrPrefix, Side = Side, SideLen = SideLen, RefTargets = RefTargets,
            AdoptedSpecs = AdoptedSpecs,
        };
        return a;
    }

    public Arena(int nodeCapacity, int attributeCapacity, int maxNodes, int maxAttributes)
    {
        _maxNodes = maxNodes;
        _maxAttributes = maxAttributes;
        nodeCapacity = Math.Max(nodeCapacity, 8);
        attributeCapacity = Math.Max(attributeCapacity, 8);
        Kind = new byte[nodeCapacity];
        Ns = new byte[nodeCapacity];
        Flags = new ushort[nodeCapacity];
        Name = new int[nodeCapacity];
        Parent = new int[nodeCapacity];
        First = new int[nodeCapacity];
        Last = new int[nodeCapacity];
        Next = new int[nodeCapacity];
        Prev = new int[nodeCapacity];
        AttrStart = new int[nodeCapacity];
        AttrCount = new int[nodeCapacity];
        SrcStart = new int[nodeCapacity];
        SrcEnd = new int[nodeCapacity];
        EndStart = new int[nodeCapacity];
        EndEnd = new int[nodeCapacity];
        DataOff = new int[nodeCapacity];
        DataLen = new int[nodeCapacity];
        Aux = new int[nodeCapacity];
        AName = new int[attributeCapacity];
        AFlags = new byte[attributeCapacity];
        ANameStart = new int[attributeCapacity];
        ANameEnd = new int[attributeCapacity];
        AValStart = new int[attributeCapacity];
        AValEnd = new int[attributeCapacity];
        AValOff = new int[attributeCapacity];
        AValLen = new int[attributeCapacity];
    }

    // Makes a tree builder's arena empty again for another parse. The columns keep their size: AddNode and AddAttribute write every column of
    // the rows they hand out. The namespace columns are never written by a parser.
    internal void Reset(int maxNodes, int maxAttributes)
    {
        _maxNodes = maxNodes;
        _maxAttributes = maxAttributes;
        Count = 0;
        AttrTotal = 0;
        MovedAttributeRows = 0;
        SideLen = 0;
        RefTargets = null;
        AdoptedSpecs = null;
    }

    /// <summary>Adds a detached node and returns its index.</summary>
    public int AddNode(NodeKind kind, byte ns, int name)
    {
        int n = Count;
        if (n >= _maxNodes)
        {
            throw new HtmlLimitExceededException(nameof(ParseLimits.MaxNodes), _maxNodes, (long)n + 1);
        }

        if (n == Kind.Length)
        {
            GrowNodes();
        }

        Kind[n] = (byte)kind;
        Ns[n] = ns;
        Flags[n] = 0;
        Name[n] = name;
        Parent[n] = -1;
        First[n] = -1;
        Last[n] = -1;
        Next[n] = -1;
        Prev[n] = -1;
        AttrStart[n] = 0;
        AttrCount[n] = 0;
        SrcStart[n] = -1;
        SrcEnd[n] = -1;
        EndStart[n] = -1;
        EndEnd[n] = -1;
        DataOff[n] = 0;
        DataLen[n] = 0;
        Aux[n] = -1;
        Count = n + 1;
        return n;
    }

    /// <summary>Adds an attribute row and returns its index. The caller fills in the value.</summary>
    public int AddAttribute(int name, byte flags, int nameStart, int nameEnd)
    {
        int a = AttrTotal;
        if (a - MovedAttributeRows >= _maxAttributes)
        {
            throw new HtmlLimitExceededException(nameof(ParseLimits.MaxTotalAttributes), _maxAttributes, (long)(a - MovedAttributeRows) + 1);
        }

        if (a == AName.Length)
        {
            GrowAttributes();
        }

        AName[a] = name;
        AFlags[a] = flags;
        ANameStart[a] = nameStart;
        ANameEnd[a] = nameEnd;
        AValStart[a] = nameEnd;
        AValEnd[a] = nameEnd;
        AValOff[a] = 0;
        AValLen[a] = 0;
        AttrTotal = a + 1;
        return a;
    }

    /// <summary>
    /// Moves an element's <paramref name="count"/> attribute rows to the end of the table, leaves as many rows free after them and
    /// returns where they now start.
    /// </summary>
    public int MoveAttributes(int start, int count)
    {
        int moved = AttrTotal;
        MovedAttributeRows += count;
        for (int i = 0; i < count; i++)
        {
            int from = start + i;
            int row = AddAttribute(AName[from], AFlags[from], ANameStart[from], ANameEnd[from]);
            AValStart[row] = AValStart[from];
            AValEnd[row] = AValEnd[from];
            AValOff[row] = AValOff[from];
            AValLen[row] = AValLen[from];
        }

        for (int i = 0; i < count; i++)
        {
            MovedAttributeRows++;
            AddAttribute(0, 0, -1, -1);
        }

        return moved;
    }

    /// <summary>Appends text to the side store and returns its offset.</summary>
    public int AppendSide(ReadOnlySpan<char> text)
    {
        int off = SideLen;
        EnsureSide(text.Length);
        text.CopyTo(Side.AsSpan(off));
        SideLen = off + text.Length;
        return off;
    }

    /// <summary>Reserves <paramref name="length"/> chars at the end of the side store and returns their offset.</summary>
    public int ReserveSide(int length)
    {
        int off = SideLen;
        EnsureSide(length);
        SideLen = off + length;
        return off;
    }

    private void EnsureSide(int extra)
    {
        long need = (long)SideLen + extra;
        if (need > Array.MaxLength)
        {
            throw new HtmlLimitExceededException(nameof(ParseLimits.MaxInputLength), Array.MaxLength, need);
        }

        if (need > Side.Length)
        {
            long cap = Math.Max(Math.Max(need, (long)Side.Length * 2), 256);
            Array.Resize(ref Side, (int)Math.Min(cap, Array.MaxLength));
        }
    }

    private void GrowNodes()
    {
        int cap = (int)Math.Min((long)Kind.Length * 2, Array.MaxLength);
        Array.Resize(ref Kind, cap);
        Array.Resize(ref Ns, cap);
        Array.Resize(ref Flags, cap);
        Array.Resize(ref Name, cap);
        Array.Resize(ref Parent, cap);
        Array.Resize(ref First, cap);
        Array.Resize(ref Last, cap);
        Array.Resize(ref Next, cap);
        Array.Resize(ref Prev, cap);
        Array.Resize(ref AttrStart, cap);
        Array.Resize(ref AttrCount, cap);
        Array.Resize(ref SrcStart, cap);
        Array.Resize(ref SrcEnd, cap);
        Array.Resize(ref EndStart, cap);
        Array.Resize(ref EndEnd, cap);
        Array.Resize(ref DataOff, cap);
        Array.Resize(ref DataLen, cap);
        Array.Resize(ref Aux, cap);
    }

    private void GrowAttributes()
    {
        int cap = (int)Math.Min((long)AName.Length * 2, Array.MaxLength);
        Array.Resize(ref AName, cap);
        Array.Resize(ref AFlags, cap);
        Array.Resize(ref ANameStart, cap);
        Array.Resize(ref ANameEnd, cap);
        Array.Resize(ref AValStart, cap);
        Array.Resize(ref AValEnd, cap);
        Array.Resize(ref AValOff, cap);
        Array.Resize(ref AValLen, cap);
    }

    // ---- Tree linking ----

    /// <summary>Inserts a detached <paramref name="node"/> under <paramref name="parent"/> before <paramref name="before"/> (-1 appends).</summary>
    public void Insert(int parent, int before, int node)
    {
        Parent[node] = parent;
        if (before < 0)
        {
            int last = Last[parent];
            Prev[node] = last;
            Next[node] = -1;
            if (last >= 0)
            {
                Next[last] = node;
            }
            else
            {
                First[parent] = node;
            }

            Last[parent] = node;
        }
        else
        {
            int prev = Prev[before];
            Prev[node] = prev;
            Next[node] = before;
            Prev[before] = node;
            if (prev >= 0)
            {
                Next[prev] = node;
            }
            else
            {
                First[parent] = node;
            }
        }
    }

    /// <summary>Unlinks <paramref name="node"/> from its parent. It stays in the arena, detached.</summary>
    public void Detach(int node)
    {
        int parent = Parent[node];
        if (parent < 0)
        {
            return;
        }

        int prev = Prev[node];
        int next = Next[node];
        if (prev >= 0)
        {
            Next[prev] = next;
        }
        else
        {
            First[parent] = next;
        }

        if (next >= 0)
        {
            Prev[next] = prev;
        }
        else
        {
            Last[parent] = prev;
        }

        Parent[node] = -1;
        Prev[node] = -1;
        Next[node] = -1;
    }
}
