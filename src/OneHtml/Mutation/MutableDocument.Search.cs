using System;
using System.Collections.Generic;
using RecursiveAI.OneHtml.Dom;
using RecursiveAI.OneHtml.Selectors;

namespace RecursiveAI.OneHtml.Mutation;

// Lookups by class, tag and attribute on a large live document, at the cost of the elements that carry the key instead of the whole tree.
//
// A table (of classes, of element names, or of one attribute's values) is built the second time a large tree is searched for something it
// would answer. From then on it is only appended to: an element is filed when it is created and when an attribute is added or changed.
// Removing and moving nodes and removing attributes cost nothing. A bucket is therefore a superset of the elements that have the key, in no
// particular order: every candidate is checked against the selector and the tree when it is read, entries that lost the key are dropped then,
// and matches are sorted into tree order. A table that has taken more appends than the document has nodes is thrown away and built again if
// it is asked for again, which bounds its memory and keeps the cost of an edit constant.
public sealed partial class MutableDocument
{
    // Walking a tree of up to this many nodes costs a few microseconds, so it never builds or reads a table.
    private const int SmallTree = 256;

    // Candidates beyond this (and beyond a 32nd of the document) are not worth sorting: a walk is as cheap and needs no order.
    private const int FewCandidates = 64;

    private SearchTables? _search;

    // How many lookups the tables have answered, for tests to tell that they were used.
    internal long KeyedLookups;

    private sealed class Bucket
    {
        public int[] Slots = new int[1];
        public int Count;

        // The document's tree version when the bucket was last cleared of repeats and of entries that lost the key.
        public long ClearedAt;

        public void Add(int slot)
        {
            if (Count > 0 && Slots[Count - 1] == slot)
            {
                return;
            }

            if (Count == Slots.Length)
            {
                Array.Resize(ref Slots, Count * 2);
            }

            Slots[Count++] = slot;
        }
    }

    private sealed class Table<TKey>(IEqualityComparer<TKey> comparer)
        where TKey : notnull
    {
        public readonly Dictionary<TKey, Bucket> Buckets = new(comparer);

        // Entries filed since the table was built.
        public int Added;

        public Bucket Of(TKey key)
        {
            if (!Buckets.TryGetValue(key, out Bucket? b))
            {
                Buckets[key] = b = new Bucket();
            }

            return b;
        }
    }

    // One attribute name: its elements by value, and all of them.
    private sealed class AttributeTable
    {
        public readonly Table<string> Values = new(StringComparer.OrdinalIgnoreCase);
        public readonly Bucket All = new();
    }

    private sealed class SearchTables
    {
        // Keys are compared ignoring case, which files more together than quirks mode or the i flag accept, never less.
        public Table<string>? Classes;
        public Table<int>? Tags;
        public Dictionary<int, AttributeTable>? Attributes;

        // What has been asked for once: the next search builds the table.
        public bool ClassesAsked;
        public bool TagsAsked;
        public readonly HashSet<int> AttributesAsked = [];

        public readonly List<Bucket> Picked = [];
        public readonly List<Probe> Probes = [];
        public readonly List<int> Found = [];

        // Sibling positions of one query, for ordering matches that are far apart.
        public int[] Position = [];
        public int[] Stamp = [];
        public int Query;
        public Comparison<int>? Order;
    }

    private enum ProbeKind
    {
        Class,
        Tag,
        AttributeValue,
        Attribute,
    }

    // What a bucket was looked up by, so that entries that no longer have it can be told.
    private readonly record struct Probe(ProbeKind Kind, int Atom, string Value);

    // ---- upkeep ----

    private void SearchElementCreated(int e, int atom)
    {
        SearchTables t = _search!;
        if (t.Tags is { } tags)
        {
            tags.Of(atom).Add(e);
            if (++tags.Added > SearchAllowance)
            {
                t.Tags = null;
                t.TagsAsked = false;
            }
        }
    }

    private void SearchAttributeWritten(int e, int atom, AttributeNamespace ns, ReadOnlySpan<char> value)
    {
        SearchTables t = _search!;
        if (ns != AttributeNamespace.None)
        {
            return;
        }

        if (atom == N.Class && t.Classes is { } classes)
        {
            FileClasses(classes, e, value);
            if (classes.Added > SearchAllowance)
            {
                t.Classes = null;
                t.ClassesAsked = false;
            }
        }

        if (t.Attributes is { } attributes && attributes.TryGetValue(atom, out AttributeTable? table))
        {
            FileValue(table, e, value);
            if (table.Values.Added > SearchAllowance)
            {
                attributes.Remove(atom);
                t.AttributesAsked.Remove(atom);
            }
        }
    }

    private int SearchAllowance => Math.Max(1024, _live);

    private static void FileClasses(Table<string> classes, int e, ReadOnlySpan<char> value)
    {
        Dictionary<string, Bucket>.AlternateLookup<ReadOnlySpan<char>> lookup = classes.Buckets.GetAlternateLookup<ReadOnlySpan<char>>();
        foreach (ReadOnlySpan<char> name in new ClassList(value))
        {
            if (!lookup.TryGetValue(name, out Bucket? b))
            {
                lookup[name] = b = new Bucket();
            }

            b.Add(e);
            classes.Added++;
        }
    }

    private static void FileValue(AttributeTable table, int e, ReadOnlySpan<char> value)
    {
        Dictionary<string, Bucket>.AlternateLookup<ReadOnlySpan<char>> lookup = table.Values.Buckets.GetAlternateLookup<ReadOnlySpan<char>>();
        if (!lookup.TryGetValue(value, out Bucket? b))
        {
            lookup[value] = b = new Bucket();
        }

        b.Add(e);
        table.All.Add(e);
        table.Values.Added++;
    }

    private bool IsElementSlot(int s) => (_flags[s] & FLive) != 0 && _kind[s] == (byte)NodeKind.Element;

    // ---- the tables ----

    private Table<string>? ClassTable()
    {
        SearchTables t = _search ??= new SearchTables();
        if (t.Classes is null)
        {
            if (!t.ClassesAsked)
            {
                t.ClassesAsked = true;
                return null;
            }

            var classes = new Table<string>(StringComparer.OrdinalIgnoreCase);
            for (int s = 0; s < _count; s++)
            {
                if (IsElementSlot(s) && FindAttr(s, AttributeNamespace.None, N.Class) is int i && i >= 0)
                {
                    FileClasses(classes, s, _pool.AsSpan(_aOff[i], _aLen[i]));
                }
            }

            classes.Added = 0;
            t.Classes = classes;
        }

        return t.Classes;
    }

    private Table<int>? TagTable()
    {
        SearchTables t = _search ??= new SearchTables();
        if (t.Tags is null)
        {
            if (!t.TagsAsked)
            {
                t.TagsAsked = true;
                return null;
            }

            var tags = new Table<int>(EqualityComparer<int>.Default);
            for (int s = 0; s < _count; s++)
            {
                if (IsElementSlot(s))
                {
                    tags.Of(_name[s]).Add(s);
                }
            }

            t.Tags = tags;
        }

        return t.Tags;
    }

    private AttributeTable? TableOfAttribute(int atom)
    {
        SearchTables t = _search ??= new SearchTables();
        if (t.Attributes is { } built && built.TryGetValue(atom, out AttributeTable? table))
        {
            return table;
        }

        if (t.AttributesAsked.Add(atom))
        {
            return null;
        }

        table = new AttributeTable();
        for (int s = 0; s < _count; s++)
        {
            if (IsElementSlot(s) && FindAttr(s, AttributeNamespace.None, atom) is int i && i >= 0)
            {
                FileValue(table, s, _pool.AsSpan(_aOff[i], _aLen[i]));
            }
        }

        table.Values.Added = 0;
        (t.Attributes ??= [])[atom] = table;
        return table;
    }

    private void Pick(Bucket b, Probe probe)
    {
        _search!.Picked.Add(b);
        _search.Probes.Add(probe);
    }

    // Each of the three adds the buckets that hold every element with the key, or returns false when the table is not there yet.
    private bool PickClass(string name)
    {
        if (ClassTable() is not { } classes)
        {
            return false;
        }

        if (classes.Buckets.TryGetValue(name, out Bucket? b))
        {
            Pick(b, new Probe(ProbeKind.Class, 0, name));
        }

        return true;
    }

    // An HTML element of an HTML document is matched by the lower-cased name, any other by the name as written, so both are looked up.
    private bool PickTag(string name, string lower)
    {
        if (TagTable() is not { } tags)
        {
            return false;
        }

        int a = _names.Find(lower.AsSpan());
        if (a >= 0 && tags.Buckets.TryGetValue(a, out Bucket? b))
        {
            Pick(b, new Probe(ProbeKind.Tag, a, lower));
        }

        int other = name == lower ? -1 : _names.Find(name.AsSpan());
        if (other >= 0 && tags.Buckets.TryGetValue(other, out b))
        {
            Pick(b, new Probe(ProbeKind.Tag, other, name));
        }

        return true;
    }

    private bool PickAttribute(string name, string lower, string? value)
    {
        bool ready = PickAttributeAtom(_names.Find(lower.AsSpan()), value);
        return name == lower ? ready : PickAttributeAtom(_names.Find(name.AsSpan()), value) && ready;
    }

    private bool PickAttributeAtom(int atom, string? value)
    {
        if (atom < 0)
        {
            return true; // no node of this document has ever had the name
        }

        if (TableOfAttribute(atom) is not { } table)
        {
            return false;
        }

        if (value is null)
        {
            Pick(table.All, new Probe(ProbeKind.Attribute, atom, string.Empty));
        }
        else if (table.Values.Buckets.TryGetValue(value, out Bucket? b))
        {
            Pick(b, new Probe(ProbeKind.AttributeValue, atom, value));
        }

        return true;
    }

    private bool Has(int s, Probe probe)
    {
        if (!IsElementSlot(s))
        {
            return false;
        }

        if (probe.Kind == ProbeKind.Tag)
        {
            return _name[s] == probe.Atom;
        }

        int i = FindAttr(s, AttributeNamespace.None, probe.Kind == ProbeKind.Class ? N.Class : probe.Atom);
        if (i < 0)
        {
            return false;
        }

        ReadOnlySpan<char> value = _pool.AsSpan(_aOff[i], _aLen[i]);
        return probe.Kind switch
        {
            ProbeKind.Class => new ClassList(value).Contains(probe.Value, true),
            ProbeKind.AttributeValue => value.Equals(probe.Value, StringComparison.OrdinalIgnoreCase),
            _ => true,
        };
    }

    // The buckets for what the last compound of each selector of the list requires; false when the tree has to be walked.
    private bool PickFor(SelectorList list)
    {
        // Checking a candidate by itself would repeat work that a walk shares between siblings or subtrees. Positions among siblings are
        // kept per parent and cost a candidate nothing; those "of" a selector are not.
        if ((list.Dependencies & (SelectorDependencies.Has | SelectorDependencies.SiblingCombinator)) != 0
            || ((list.Dependencies & SelectorDependencies.Structural) != 0 && CountsOfSelector(list)))
        {
            return false;
        }

        foreach (ComplexSelector item in list.Items)
        {
            if (item.Invalid || item.HasPseudoElement)
            {
                continue; // matches no element
            }

            Simple? best = null;
            int bestRank = int.MaxValue;
            foreach (Simple p in item.Compounds[^1].Parts)
            {
                // Lower is likelier to name few elements.
                int rank = p.Kind switch
                {
                    SimpleKind.Id => 0,
                    SimpleKind.Attribute when p.Ns is not (NsKind.Unspecified or NsKind.None) || p.LowerName == "style" => int.MaxValue,
                    SimpleKind.Attribute when p.Op == AttrOp.Equals && p.LowerName.StartsWith("data-", StringComparison.Ordinal) => 1,
                    SimpleKind.Class => 2,
                    SimpleKind.Attribute => p.Op == AttrOp.Equals ? 3 : 4,
                    SimpleKind.Type when !p.IsUniversal => 5,
                    _ => int.MaxValue,
                };

                if (rank < bestRank)
                {
                    bestRank = rank;
                    best = p;
                }
            }

            bool ready = best?.Kind switch
            {
                SimpleKind.Id => PickAttribute("id", "id", best.Name),
                SimpleKind.Class => PickClass(best.Name),
                SimpleKind.Attribute => PickAttribute(best.Name, best.LowerName, best.Op == AttrOp.Equals ? best.Value : null),
                SimpleKind.Type => PickTag(best.Name, best.LowerName),
                _ => false,
            };

            if (!ready)
            {
                return false;
            }
        }

        return true;
    }

    // Whether the list has an :nth-*(… of S), at any depth. The parser bounds the depth.
    private static bool CountsOfSelector(SelectorList list)
    {
        foreach (ComplexSelector item in list.Items)
        {
            foreach (Compound compound in item.Compounds)
            {
                foreach (Simple p in compound.Parts)
                {
                    if (p.Sub is { } sub && (p.Kind == SimpleKind.Nth || CountsOfSelector(sub)))
                    {
                        return true;
                    }
                }
            }
        }

        return false;
    }

    private bool IsLargeTree(int root)
    {
        if (_live <= SmallTree)
        {
            return false;
        }

        if (root == 0)
        {
            return true;
        }

        int seen = 0;
        int x = _first[root];
        while (x >= 0)
        {
            if (++seen > SmallTree)
            {
                return true;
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

        return false;
    }

    // Whether the picked buckets are short enough to be read. A long one that has seen as many edits as it has entries is cleared first, so
    // repeats and entries that lost the key cannot keep it long, at a constant cost per edit.
    private bool FewPicked()
    {
        if (Few())
        {
            return true;
        }

        SearchTables t = _search!;
        for (int k = 0; k < t.Picked.Count; k++)
        {
            Bucket b = t.Picked[k];
            if (_treeVersion - b.ClearedAt >= b.Count)
            {
                Clear(b, t.Probes[k]);
            }
        }

        return Few();
    }

    private void Clear(Bucket b, Probe probe)
    {
        int query = NewStamps();
        SearchTables t = _search!;
        int kept = 0;
        for (int i = 0; i < b.Count; i++)
        {
            int s = b.Slots[i];
            if (t.Stamp[s] != query && Has(s, probe))
            {
                t.Stamp[s] = query;
                b.Slots[kept++] = s;
            }
        }

        b.Count = kept;
        b.ClearedAt = _treeVersion;
    }

    // A number no stamp holds yet, with room to stamp and number every slot.
    private int NewStamps()
    {
        SearchTables t = _search!;
        if (t.Position.Length < _count)
        {
            t.Position = new int[_kind.Length];
            t.Stamp = new int[_kind.Length];
        }

        return ++t.Query;
    }

    private bool Few()
    {
        long total = 0;
        foreach (Bucket b in _search!.Picked)
        {
            total += b.Count;
        }

        return total <= Math.Max(FewCandidates, _live / 32);
    }

    // Whether x is in the tree of root, below it, without passing into a shadow tree or template contents.
    private bool IsBelow(int x, int root)
    {
        for (int p = _parent[x]; p >= 0; p = _parent[p])
        {
            if (p == root)
            {
                return true;
            }

            if (_kind[p] != (byte)NodeKind.Element)
            {
                break;
            }
        }

        return false;
    }

    private void ClearPicked()
    {
        _search!.Picked.Clear();
        _search.Probes.Clear();
    }

    // The elements below root that have a picked key, each bucket cleared of entries that lost it.
    private void GatherPicked(int root, List<int> into)
    {
        SearchTables t = _search!;
        for (int k = 0; k < t.Picked.Count; k++)
        {
            Bucket b = t.Picked[k];
            Probe probe = t.Probes[k];
            int kept = 0;
            for (int i = 0; i < b.Count; i++)
            {
                int s = b.Slots[i];
                if (Has(s, probe))
                {
                    b.Slots[kept++] = s;
                    if (IsBelow(s, root))
                    {
                        into.Add(s);
                    }
                }
            }

            b.Count = kept;
        }
    }

    // Sorts into tree order and drops repeats. Buckets are nearly always in order already.
    private void SortByTreeOrder(List<int> found)
    {
        if (found.Count < 2)
        {
            return;
        }

        SearchTables t = _search!;
        NewStamps();
        for (int i = 1; i < found.Count; i++)
        {
            if (CompareInTree(found[i - 1], found[i]) >= 0)
            {
                found.Sort(t.Order ??= CompareInTree);
                int kept = 1;
                for (int k = 1; k < found.Count; k++)
                {
                    if (found[k] != found[kept - 1])
                    {
                        found[kept++] = found[k];
                    }
                }

                found.RemoveRange(kept, found.Count - kept);
                return;
            }
        }
    }

    // Tree order of two elements of one tree. Siblings that are not close are numbered once per query, so sorting stays near linear.
    private int CompareInTree(int a, int b)
    {
        if (a == b)
        {
            return 0;
        }

        int da = 0;
        for (int x = a; _parent[x] >= 0; x = _parent[x])
        {
            da++;
        }

        int db = 0;
        for (int x = b; _parent[x] >= 0; x = _parent[x])
        {
            db++;
        }

        int ua = a;
        int ub = b;
        for (int d = da; d > db; d--)
        {
            ua = _parent[ua];
        }

        for (int d = db; d > da; d--)
        {
            ub = _parent[ub];
        }

        if (ua == ub)
        {
            return da.CompareTo(db); // one holds the other, and comes first
        }

        while (_parent[ua] != _parent[ub])
        {
            ua = _parent[ua];
            ub = _parent[ub];
        }

        int near = _next[ua];
        for (int i = 0; i < 16 && near >= 0; i++, near = _next[near])
        {
            if (near == ub)
            {
                return -1;
            }
        }

        near = _next[ub];
        for (int i = 0; i < 16 && near >= 0; i++, near = _next[near])
        {
            if (near == ua)
            {
                return 1;
            }
        }

        SearchTables t = _search!;
        if (t.Stamp[ua] != t.Query)
        {
            int n = 0;
            for (int x = _first[_parent[ua]]; x >= 0; x = _next[x])
            {
                t.Stamp[x] = t.Query;
                t.Position[x] = n++;
            }
        }

        return t.Position[ua].CompareTo(t.Position[ub]);
    }

    // ---- queries ----

    /// <summary>
    /// The matches of <paramref name="list"/> below <paramref name="context"/> in tree order (only the first when <paramref name="first"/>),
    /// from the tables; null when the tree has to be walked. The returned list is reused by the next call.
    /// </summary>
    internal List<int>? FindByKey(Node context, SelectorList list, SelectorMatchOptions options, bool first)
    {
        int root = context.Index;
        // A small tree is walked faster than anything else, and the id table answers a lone id selector unless several elements share the id.
        if (!IsLargeTree(root)
            || (list.Count == 1 && list.Items[0].Key.Kind == SelectorKeyKind.Id && _mode != QuirksMode.Quirks && LiveIdCandidate(RootOf(root), list.Items[0].Key.Name) != -2))
        {
            return null;
        }

        _search ??= new SearchTables();
        ClearPicked();
        if (!PickFor(list) || !FewPicked())
        {
            ClearPicked();
            return null;
        }

        KeyedLookups++;
        List<int> found = _search.Found;
        found.Clear();
        GatherPicked(root, found);
        ClearPicked();
        Document doc = context.Document!;
        if (first)
        {
            NewStamps();
            int best = -1;
            foreach (int s in found)
            {
                if ((best < 0 || CompareInTree(s, best) < 0) && SelectorMatcher.Matches(new Node(doc, s), list, options))
                {
                    best = s;
                }
            }

            found.Clear();
            if (best >= 0)
            {
                found.Add(best);
            }

            return found;
        }

        int matched = 0;
        for (int i = 0; i < found.Count; i++)
        {
            if (SelectorMatcher.Matches(new Node(doc, found[i]), list, options))
            {
                found[matched++] = found[i];
            }
        }

        found.RemoveRange(matched, found.Count - matched);
        SortByTreeOrder(found);
        return found;
    }

    // Fills a live collection from the tables; false when the tree has to be walked.
    private bool TryCollectByKey(int root, LiveElementCollection into)
    {
        if (!IsLargeTree(root))
        {
            return false;
        }

        _search ??= new SearchTables();
        ClearPicked();
        if (!into.PickCandidates(this) || !FewPicked())
        {
            ClearPicked();
            return false;
        }

        KeyedLookups++;
        List<int> found = _search.Found;
        found.Clear();
        GatherPicked(root, found);
        ClearPicked();
        SortByTreeOrder(found);
        bool quirks = _mode == QuirksMode.Quirks;
        foreach (int s in found)
        {
            if (into.Accepts(s, quirks))
            {
                into.Add(s);
            }
        }

        return true;
    }

    // The buckets that hold every element a live collection with this filter can have; false for a filter no table serves.
    internal bool PickForCollection(LiveElementCollection.Filter filter, string a, string lower, string[]? classes) => filter switch
    {
        LiveElementCollection.Filter.ClassName => PickClass(classes![0]),
        // A qualified name with a colon may be a prefix and a local name.
        LiveElementCollection.Filter.TagName => a != "*" && !a.Contains(':', StringComparison.Ordinal) && PickTag(a, lower),
        LiveElementCollection.Filter.TagNameNS => a != "*" && PickTag(a, a),
        _ => PickAttribute("name", "name", a),
    };
}
