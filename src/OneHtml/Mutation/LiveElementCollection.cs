using System;
using System.Collections;
using System.Collections.Generic;
using RecursiveAI.OneHtml.Dom;

namespace RecursiveAI.OneHtml.Mutation;

/// <summary>
/// A live <c>HTMLCollection</c>/<c>NodeList</c> of the elements under a node that match a name, namespace, class list or <c>name</c> attribute
/// (DOM 4.2.10 and HTML 3.1.5). It always reflects the tree as it is, uncommitted edits included.
/// </summary>
/// <remarks>
/// The collection keeps its result and the tree version it was computed at: structure edits and, for the class and name filters, edits of that
/// one attribute are counted by the document. A read whose version still matches returns the cached result and allocates nothing (the
/// indexer, <see cref="Count"/> and the struct enumerator); a read after a change walks the subtree once and refills the same array.
/// Create one per call site and keep it, or ask again each time at the cost of one small object. For writer-thread use only, like the nodes.
/// </remarks>
public sealed class LiveElementCollection : IReadOnlyList<MutableNode>
{
    internal enum Filter
    {
        TagName,
        TagNameNS,
        ClassName,
        Name,
    }

    private readonly MutableDocument _doc;
    private readonly MutableNode _root;
    private readonly Filter _filter;
    private readonly string _a;
    private readonly string? _b;
    private readonly string _lower;
    private readonly string[]? _classes;
    private readonly int _attrAtom;
    private int[] _slots = [];
    private int _count;
    private long _structSeen = -1;
    private long _attrSeen = -1;
    private int _generation = -1;

    internal LiveElementCollection(MutableNode root, Filter filter, string a, string? b)
    {
        _doc = root.Document!;
        _root = root;
        _filter = filter;
        _a = a;
        _b = b;
        _lower = MutableDocument.AsciiLowerInternal(a);
        if (filter == Filter.ClassName)
        {
            var tokens = new List<string>();
            ClassList.AddTokens(a, tokens);
            _classes = [.. tokens];
        }

        _attrAtom = filter switch
        {
            Filter.ClassName => _doc.AtomOf("class"),
            Filter.Name => _doc.AtomOf("name"),
            _ => -1,
        };
    }

    /// <summary>The node whose descendants the collection holds.</summary>
    public MutableNode Root => _root;

    /// <summary>The number of matching elements now.</summary>
    public int Count
    {
        get
        {
            Refresh();
            return _count;
        }
    }

    /// <summary>The element at an index of the current result.</summary>
    /// <param name="index">From 0 to <see cref="Count"/> - 1.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="index"/> is out of range.</exception>
    public MutableNode this[int index]
    {
        get
        {
            Refresh();
            if ((uint)index >= (uint)_count)
            {
                throw new ArgumentOutOfRangeException(nameof(index));
            }

            return _doc.Make(_slots[index]);
        }
    }

    /// <summary><c>item(index)</c> (named <c>GetItem</c> because <c>Item</c> is the indexer): the element at the index, or the null node when out of range.</summary>
    /// <param name="index">An index.</param>
    public MutableNode GetItem(int index)
    {
        Refresh();
        return (uint)index < (uint)_count ? _doc.Make(_slots[index]) : default;
    }

    /// <summary><c>namedItem(name)</c> (HTML 3.1.5): the first element whose <c>id</c> is <paramref name="name"/>, else the first HTML element whose <c>name</c> is; the empty string matches nothing.</summary>
    /// <param name="name">An id or name.</param>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> is null.</exception>
    public MutableNode NamedItem(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        Refresh();
        if (name.Length == 0)
        {
            return default;
        }

        for (int i = 0; i < _count; i++)
        {
            if (_doc.AttrValue(_slots[i], "id") == name)
            {
                return _doc.Make(_slots[i]);
            }
        }

        for (int i = 0; i < _count; i++)
        {
            if (_doc.NsOf(_slots[i]) == (byte)ElementNamespace.Html && _doc.AttrValue(_slots[i], "name") == name)
            {
                return _doc.Make(_slots[i]);
            }
        }

        return default;
    }

    /// <summary>
    /// A number that changes whenever the result was recomputed to a different set: equal values mean the collection was not re-walked in
    /// between. Lets a caller cache wrappers per result.
    /// </summary>
    public int Generation
    {
        get
        {
            Refresh();
            return _generation;
        }
    }

    /// <summary>An enumerator over the result at the time of each step; allocates nothing.</summary>
    public Enumerator GetEnumerator() => new(this);

    IEnumerator<MutableNode> IEnumerable<MutableNode>.GetEnumerator() => new Enumerator(this);

    IEnumerator IEnumerable.GetEnumerator() => new Enumerator(this);

    private bool Fresh() =>
        _structSeen == _doc.StructVersion && (_attrAtom < 0 || _attrSeen == _doc.AttrVersionOfAtom(_attrAtom));

    private void Refresh()
    {
        if (Fresh())
        {
            return;
        }

        _structSeen = _doc.StructVersion;
        _attrSeen = _attrAtom < 0 ? 0 : _doc.AttrVersionOfAtom(_attrAtom);
        _generation++;
        _count = 0;
        if (_root.IsStale || (_classes is { Length: 0 }))
        {
            return;
        }

        _doc.CollectDescendants(_root.Slot, this);
    }

    internal bool PickCandidates(MutableDocument doc) => doc.PickForCollection(_filter, _a, _lower, _classes);

    internal bool Accepts(int slot, bool quirks)
    {
        switch (_filter)
        {
            case Filter.TagName:
                // DOM 4.2.6: an HTML element of an HTML document is compared with the lower-cased name, any other element with the name as given; both by qualified name.
                return _a == "*" || (_doc.IsHtmlElementInHtmlDocument(slot) ? _doc.ElementQualifiedName(slot) == _lower : _doc.ElementQualifiedName(slot) == _a);
            case Filter.TagNameNS:

                return (_b == "*" || string.Equals(_doc.ElementUriOf(slot), _b, StringComparison.Ordinal)) && (_a == "*" || _doc.LocalNameOf(slot) == _a);
            case Filter.ClassName:
                return _doc.HasAllClasses(slot, _classes!, quirks);
            default:
                return _doc.NsOf(slot) == (byte)ElementNamespace.Html && _doc.AttrValue(slot, "name") == _a;
        }
    }

    internal void Add(int slot)
    {
        if (_count == _slots.Length)
        {
            Array.Resize(ref _slots, Math.Max(8, _slots.Length * 2));
        }

        _slots[_count++] = slot;
    }

    /// <summary>The struct enumerator of <see cref="LiveElementCollection"/>.</summary>
    public struct Enumerator : IEnumerator<MutableNode>
    {
        private readonly LiveElementCollection _c;
        private int _i;

        internal Enumerator(LiveElementCollection c)
        {
            _c = c;
            _i = -1;
        }

        /// <summary>The current element.</summary>
        public readonly MutableNode Current => _c._doc.Make(_c._slots[_i]);

        readonly object IEnumerator.Current => Current;

        /// <summary>Moves to the next element of the result as it is now.</summary>
        public bool MoveNext()
        {
            _c.Refresh();
            return ++_i < _c._count;
        }

        /// <summary>Starts over.</summary>
        public void Reset() => _i = -1;

        /// <summary>Does nothing.</summary>
        public readonly void Dispose()
        {
        }
    }
}

public sealed partial class MutableDocument
{
    internal int AtomOf(string name) => _names.Find(name.AsSpan());

    // Fills the collection with the matching descendant elements of root in tree order, without recursion.
    internal void CollectDescendants(int root, LiveElementCollection into)
    {
        if (TryCollectByKey(root, into))
        {
            return;
        }

        bool quirks = _mode == QuirksMode.Quirks;
        int x = _first[root];
        while (x >= 0)
        {
            if (_kind[x] == (byte)NodeKind.Element && into.Accepts(x, quirks))
            {
                into.Add(x);
            }

            if (_first[x] >= 0)
            {
                x = _first[x];
                continue;
            }

            while (x >= 0 && x != root && _next[x] < 0)
            {
                x = _parent[x];
            }

            x = x < 0 || x == root ? -1 : _next[x];
        }
    }

    internal bool HasAllClasses(int slot, string[] wanted, bool quirks)
    {
        int i = FindAttr(slot, AttributeNamespace.None, N.Class);
        if (i < 0)
        {
            return false;
        }

        var have = new ClassList(_pool.AsSpan(_aOff[i], _aLen[i]));
        foreach (string w in wanted)
        {
            if (!have.Contains(w, quirks))
            {
                return false;
            }
        }

        return true;
    }
}
