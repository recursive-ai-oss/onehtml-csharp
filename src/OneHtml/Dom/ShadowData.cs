using System;
using System.Collections.Generic;
using System.Threading;

namespace RecursiveAI.OneHtml.Dom;

/// <summary>Bits of the shadow root properties, kept in the root's <c>DataOff</c> column (a root has no character data).</summary>
internal static class ShadowBits
{
    public const int Closed = 1;
    public const int DelegatesFocus = 2;
    public const int Clonable = 4;
    public const int Serializable = 8;
    public const int Manual = 16;
    public const int Declarative = 32;

    /// <summary>The root has a null custom element registry and keeps it null (the template had <c>shadowrootcustomelementregistry</c>).</summary>
    public const int NullRegistry = 64;

    /// <summary>The root is "available to element internals": a custom element's own <c>attachInternals().shadowRoot</c> returns it even when it is closed (DOM 4.9).</summary>
    public const int AvailableToInternals = 128;
}

/// <summary>
/// The slot assignments of one snapshot (DOM 4.2.2 "assign slottables for a tree", run for every shadow root) and the
/// flat tree navigation built on them (CSS Scoping 2.2). Built from the immutable arena on first use, or when the
/// parse ends with shadow roots in it, and read-only afterwards, so any number of threads can use it. A document
/// without shadow roots gets <see cref="None"/>, whose navigation is the plain tree.
/// </summary>
internal sealed class ShadowData
{
    private const int NotASlot = -2;

    public static readonly ShadowData None = new();

    private readonly Arena? _a;
    private readonly int[] _assigned = [];
    private readonly int[] _next = [];
    private readonly int[] _prev = [];

    // For a slot in a shadow tree: its first and last assigned node, or -1 when it has none. NotASlot for every other node.
    private readonly int[] _head = [];
    private readonly int[] _tail = [];

    private ShadowData()
    {
    }

    private ShadowData(Document doc, IReadOnlyDictionary<int, int[]>? manual)
    {
        Arena a = _a = doc.Arena;
        int n = a.Count;
        _assigned = new int[n];
        _next = new int[n];
        _prev = new int[n];
        _head = new int[n];
        _tail = new int[n];
        Array.Fill(_assigned, -1);
        Array.Fill(_next, -1);
        Array.Fill(_prev, -1);
        Array.Fill(_head, NotASlot);
        Array.Fill(_tail, NotASlot);
        HasRoots = true;

        int slotAtom = doc.Names.Find("slot");
        int slotAttr = doc.Names.Find("slot");
        int nameAttr = doc.Names.Find("name");
        var firstByName = new Dictionary<string, int>(StringComparer.Ordinal);
        int partAttr = doc.Names.Find("part");
        var slots = new List<int>();
        for (int r = 0; r < n; r++)
        {
            if (a.Kind[r] != (byte)NodeKind.ShadowRoot || a.Aux[r] < 0)
            {
                continue;
            }

            int host = a.Aux[r];
            bool manualMode = (a.DataOff[r] & ShadowBits.Manual) != 0;
            firstByName.Clear();
            slots.Clear();
            Hosts.Add(host);

            // Slots are the HTML slot elements among the root's descendants (not those under a nested root, and not
            // inside a template's content: both are other trees).
            for (int i = Node.NextPreorder(a, r, r); i >= 0; i = Node.NextPreorder(a, i, r))
            {
                if (a.Kind[i] == (byte)NodeKind.Element && partAttr >= 0 && a.AName.AsSpan(a.AttrStart[i], a.AttrCount[i]).Contains(partAttr))
                {
                    PartElements.Add(i);
                }

                if (a.Kind[i] == (byte)NodeKind.Element && a.Ns[i] == (byte)ElementNamespace.Html && a.Name[i] == slotAtom && slotAtom >= 0)
                {
                    _head[i] = -1;
                    _tail[i] = -1;
                    slots.Add(i);
                    if (!manualMode)
                    {
                        string name = AttributeText(doc, i, nameAttr);
                        firstByName.TryAdd(name, i);
                    }
                }
            }

            Slots.AddRange(slots);
            if (slots.Count == 0)
            {
                continue;
            }

            if (manualMode)
            {
                if (manual is null)
                {
                    continue;
                }

                foreach (int slot in slots)
                {
                    if (!manual.TryGetValue(slot, out int[]? nodes))
                    {
                        continue;
                    }

                    foreach (int x in nodes)
                    {
                        // Only a child of the host is a slottable, and a node goes to the first slot that holds it.
                        if ((uint)x < (uint)n && a.Parent[x] == host && IsSlottable(a, x) && _assigned[x] < 0)
                        {
                            Append(slot, x);
                        }
                    }
                }

                continue;
            }

            for (int c = a.First[host]; c >= 0; c = a.Next[c])
            {
                if (!IsSlottable(a, c))
                {
                    continue;
                }

                string name = a.Kind[c] == (byte)NodeKind.Element ? AttributeText(doc, c, slotAttr) : string.Empty;
                if (firstByName.TryGetValue(name, out int slot))
                {
                    Append(slot, c);
                }
            }
        }
    }

    /// <summary>True when the snapshot has at least one shadow root.</summary>
    public bool HasRoots { get; }

    // The elements with a shadow root, the slot elements of all shadow trees, and the elements of shadow trees that have a part
    // attribute: what a restyle looks at instead of the whole document.
    public List<int> Hosts { get; } = [];

    public List<int> Slots { get; } = [];

    public List<int> PartElements { get; } = [];

    private static bool IsSlottable(Arena a, int i) => a.Kind[i] is (byte)NodeKind.Element or (byte)NodeKind.Text;

    private static string AttributeText(Document doc, int element, int atom)
    {
        if (atom < 0)
        {
            return string.Empty;
        }

        Arena a = doc.Arena;
        int start = a.AttrStart[element];
        int end = start + a.AttrCount[element];
        for (int i = start; i < end; i++)
        {
            if (a.AName[i] == atom && (a.AFlags[i] & (AF.NsMask | AF.Ext)) == 0)
            {
                return new Attr(doc, i).Value.ToString();
            }
        }

        return string.Empty;
    }

    private void Append(int slot, int node)
    {
        _assigned[node] = slot;
        int tail = _tail[slot];
        if (tail < 0)
        {
            _head[slot] = node;
        }
        else
        {
            _next[tail] = node;
            _prev[node] = tail;
        }

        _tail[slot] = node;
    }

    /// <summary>Builds the data for a document, or <see cref="None"/> when it has no shadow root.</summary>
    public static ShadowData Build(Document doc)
    {
        Arena a = doc.Arena;
        for (int i = 0; i < a.Count; i++)
        {
            if (a.Kind[i] == (byte)NodeKind.ShadowRoot)
            {
                return new ShadowData(doc, doc.ManualSlotAssignments);
            }
        }

        return None;
    }

    // ---- Slotting ----

    /// <summary>The slot a slottable is assigned to, or -1.</summary>
    public int AssignedSlot(int node) => HasRoots ? _assigned[node] : -1;

    /// <summary>True for an HTML slot element in a shadow tree: the only slots that take assigned nodes.</summary>
    public bool IsActiveSlot(int node) => HasRoots && _head[node] != NotASlot;

    public int FirstAssigned(int slot) => HasRoots && _head[slot] >= 0 ? _head[slot] : -1;

    public int NextAssigned(int node) => HasRoots ? _next[node] : -1;

    // ---- The flat tree ----

    private bool IsHost(int i)
    {
        Arena a = _a!;
        if (a.Kind[i] != (byte)NodeKind.Element)
        {
            return false;
        }

        int r = a.Aux[i];
        return r >= 0 && a.Kind[r] == (byte)NodeKind.ShadowRoot;
    }

    /// <summary>The flat tree parent (CSS Scoping 2.2), or -1.</summary>
    public int FlatParent(Arena a, int i)
    {
        if (!HasRoots)
        {
            return a.Parent[i];
        }

        int s = _assigned[i];
        if (s >= 0)
        {
            return s;
        }

        int p = a.Parent[i];
        if (p < 0)
        {
            return -1;
        }

        if (a.Kind[p] == (byte)NodeKind.ShadowRoot)
        {
            return a.Aux[p];
        }

        // A light child of a host that no slot took, or fallback content of a slot that has assigned nodes.
        return IsHost(p) || _head[p] >= 0 ? -1 : p;
    }

    /// <summary>The first flat child, or -1.</summary>
    public int FlatFirstChild(Arena a, int i)
    {
        if (!HasRoots)
        {
            return a.First[i];
        }

        if (a.Kind[i] == (byte)NodeKind.Element)
        {
            int r = a.Aux[i];
            if (r >= 0 && a.Kind[r] == (byte)NodeKind.ShadowRoot)
            {
                return a.First[r];
            }
        }

        int h = _head[i];
        return h >= 0 ? h : a.First[i];
    }

    /// <summary>The last flat child, or -1.</summary>
    public int FlatLastChild(Arena a, int i)
    {
        if (!HasRoots)
        {
            return a.Last[i];
        }

        if (a.Kind[i] == (byte)NodeKind.Element)
        {
            int r = a.Aux[i];
            if (r >= 0 && a.Kind[r] == (byte)NodeKind.ShadowRoot)
            {
                return a.Last[r];
            }
        }

        int t = _tail[i];
        return t >= 0 ? t : a.Last[i];
    }

    /// <summary>The next flat sibling, or -1.</summary>
    public int FlatNextSibling(Arena a, int i)
    {
        if (!HasRoots)
        {
            return a.Next[i];
        }

        if (_assigned[i] >= 0)
        {
            return _next[i];
        }

        return InvisibleLightChild(a, i) ? -1 : a.Next[i];
    }

    /// <summary>The previous flat sibling, or -1.</summary>
    public int FlatPreviousSibling(Arena a, int i)
    {
        if (!HasRoots)
        {
            return a.Prev[i];
        }

        if (_assigned[i] >= 0)
        {
            return _prev[i];
        }

        return InvisibleLightChild(a, i) ? -1 : a.Prev[i];
    }

    // A child that is not in the flat tree: unassigned under a host, or fallback under a slot that has assigned nodes.
    private bool InvisibleLightChild(Arena a, int i)
    {
        int p = a.Parent[i];
        return p >= 0 && a.Kind[p] != (byte)NodeKind.ShadowRoot && (IsHost(p) || _head[p] >= 0);
    }

    /// <summary>The next node in flat tree preorder after <paramref name="i"/>, not entering its subtree when <paramref name="descend"/> is false; stops after <paramref name="scope"/>.</summary>
    public int FlatNextInOrder(Arena a, int i, int scope, bool descend)
    {
        if (descend)
        {
            int c = FlatFirstChild(a, i);
            if (c >= 0)
            {
                return c;
            }
        }

        for (int x = i; x >= 0 && x != scope;)
        {
            int n = FlatNextSibling(a, x);
            if (n >= 0)
            {
                return n;
            }

            x = FlatParent(a, x);
        }

        return -1;
    }
}

