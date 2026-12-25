using System;
using System.Collections.Generic;
using RecursiveAI.OneHtml.Dom;

namespace RecursiveAI.OneHtml.Selectors;

/// <summary>
/// The elements of one tree of an immutable snapshot by id, class and type name, in tree order. A compound that asks for one of them is
/// tried on the elements that have it and not on every element. Names are compared ignoring case, which finds more than matching accepts
/// (quirks mode, HTML type names) and never less.
/// </summary>
internal sealed class TreeNames
{
    private readonly Dictionary<string, List<int>> _ids = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, List<int>> _classes = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, List<int>> _types = new(StringComparer.OrdinalIgnoreCase);
    private static readonly List<int> None = [];

    /// <summary>The nodes of the tree below its root: what a walk over it steps on.</summary>
    public readonly int Nodes;

    public TreeNames(Document doc, int root)
    {
        Arena a = doc.Arena;
        var ids = _ids.GetAlternateLookup<ReadOnlySpan<char>>();
        var classes = _classes.GetAlternateLookup<ReadOnlySpan<char>>();

        // By name atom first: a type name is looked up once, not once for each element.
        var atoms = new Dictionary<int, List<int>>();
        for (int x = Node.NextPreorder(a, root, root); x >= 0; x = Node.NextPreorder(a, x, root))
        {
            if ((++Nodes & 1023) == 0)
            {
                CallerStop.Token.ThrowIfCancellationRequested();
            }

            if (a.Kind[x] != (byte)NodeKind.Element)
            {
                continue;
            }

            if (!atoms.TryGetValue(a.Name[x], out List<int>? named))
            {
                atoms[a.Name[x]] = named = [];
            }

            named.Add(x);
            var n = new Node(doc, x);
            if (n.FindAttr(N.Id) is int id && id >= 0)
            {
                Add(ids, n.AttrValue(id), x);
            }

            if (n.FindAttr(N.Class) is int at && at >= 0)
            {
                foreach (ReadOnlySpan<char> name in new ClassList(n.AttrValue(at)))
                {
                    Add(classes, name, x);
                }
            }
        }

        foreach ((int atom, List<int> named) in atoms)
        {
            string name = doc.Names.NameOf(atom);
            if (_types.TryGetValue(name, out List<int>? other))
            {
                // Two spellings of one name (svg keeps case).
                other.AddRange(named);
            }
            else
            {
                _types[name] = named;
            }
        }
    }

    private static void Add(Dictionary<string, List<int>>.AlternateLookup<ReadOnlySpan<char>> to, ReadOnlySpan<char> name, int element)
    {
        if (!to.TryGetValue(name, out List<int>? list))
        {
            to[name] = list = [];
        }

        // A class written twice.
        if (list.Count == 0 || list[^1] != element)
        {
            list.Add(element);
        }
    }

    /// <summary>True when the compound asks for an id, a class or a type name, so that <see cref="For"/> can narrow it.</summary>
    public static bool Keyed(Compound k)
    {
        foreach (Simple s in k.Parts)
        {
            if (s.Kind is SimpleKind.Id or SimpleKind.Class || s.Kind == SimpleKind.Type && !s.IsUniversal)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>The fewest elements among which all matches of a keyed compound are.</summary>
    public List<int> For(Compound k)
    {
        List<int>? least = null;
        foreach (Simple s in k.Parts)
        {
            Dictionary<string, List<int>>? by = s.Kind switch
            {
                SimpleKind.Id => _ids,
                SimpleKind.Class => _classes,
                SimpleKind.Type when !s.IsUniversal => _types,
                _ => null,
            };
            if (by is null)
            {
                continue;
            }

            List<int> found = by.GetValueOrDefault(s.Name) ?? None;
            if (least is null || found.Count < least.Count)
            {
                least = found;
            }
        }

        return least ?? None;
    }
}
