using System;
using System.Collections.Generic;
using RecursiveAI.OneHtml.Dom;

namespace RecursiveAI.OneHtml.Css;

/// <summary>
/// Which rules each shadow tree of one document reads: rules are filed by scope number (see <see cref="RuleDatabase.ScopeOfTree"/>), which
/// several trees can share.
/// </summary>
internal sealed class ScopeMap(TreeFrame frame, RuleDatabase db)
{
    /// <summary>The scope of the tree rooted at the shadow root <paramref name="root"/>.</summary>
    public int Of(int root) => db.ScopeOf(frame.KeyOf(root));

    /// <summary>Adds the root of every tree of one of the scopes.</summary>
    public void AddRoots(HashSet<int> scopes, HashSet<int> into)
    {
        int[] roots = frame.RootOfKey;
        for (int key = 0; key < roots.Length; key++)
        {
            if (roots[key] >= 0 && scopes.Contains(db.ScopeOf(key)))
            {
                into.Add(roots[key]);
            }
        }
    }
}

/// <summary>
/// Where the shadow trees of a rule database are in one document. A database names a shadow tree by its root's arena index in the document it was
/// gathered from (the tree's key). A later document with the same trees and sheets keeps the database, and this maps its root indices to the keys.
/// </summary>
internal sealed class TreeFrame
{
    private readonly Dictionary<int, int> _keyOfRoot;

    private TreeFrame(int[] rootOfKey, Dictionary<int, int> keyOfRoot)
    {
        RootOfKey = rootOfKey;
        _keyOfRoot = keyOfRoot;
    }

    /// <summary>The root index in the document by key; -1 for an index that is not a key.</summary>
    public int[] RootOfKey { get; }

    /// <summary>The key of the tree rooted at <paramref name="root"/>, or -1 when it is not a shadow root.</summary>
    public int KeyOf(int root) => _keyOfRoot.TryGetValue(root, out int key) ? key : -1;

    /// <summary>The frame of a document whose trees have these roots, by tree number.</summary>
    public static TreeFrame Of(Dictionary<int, int> rootByKey)
    {
        int size = 0;
        foreach (int key in rootByKey.Keys)
        {
            size = Math.Max(size, key + 1);
        }

        var rootOfKey = new int[size];
        Array.Fill(rootOfKey, -1);
        var keyOfRoot = new Dictionary<int, int>(rootByKey.Count);
        foreach ((int key, int root) in rootByKey)
        {
            rootOfKey[key] = root;
            keyOfRoot.Add(root, key);
        }

        return new TreeFrame(rootOfKey, keyOfRoot);
    }

    /// <summary>
    /// Whether the sources of style sheets (style elements, style sheet links, and hosts of shadow trees with adopted sheets) stand in the same
    /// order in <paramref name="now"/> as before. Arena order is shadow-including tree order, the order sheets are gathered in; a host that moved
    /// takes the sheets of its tree with it. A tree's adopted sheets follow its content, but only its host's place among other sources can change.
    /// </summary>
    public static bool KeepsSheetOrder(Document before, Document now, int[]? oldToNew, StyleSourceOptions options)
    {
        if (oldToNew is null)
        {
            return true;
        }

        Arena na = now.Arena;
        var adopted = options.ShadowAdoptedStyleSheets;
        int last = -1;
        for (int o = 0; o < before.Arena.Count; o++)
        {
            int n = before.Arena.Kind[o] == (byte)NodeKind.Element ? oldToNew[o] : -1;
            if (n < 0 || n >= na.Count || na.Kind[n] != (byte)NodeKind.Element || !IsSheetSource(now, n, adopted))
            {
                continue;
            }

            if (n < last)
            {
                return false;
            }

            last = n;
        }

        return true;
    }

    private static bool IsSheetSource(Document doc, int index, IReadOnlyDictionary<Node, IReadOnlyList<ConstructedStyleSheet>>? adopted)
    {
        var e = new Node(doc, index);
        int root = doc.Arena.Aux[index];
        if (adopted is not null && root >= 0 && doc.Arena.Kind[root] == (byte)NodeKind.ShadowRoot && adopted.TryGetValue(new Node(doc, root), out var sheets) && sheets.Count > 0)
        {
            return true;
        }

        string name = e.LocalName;
        return name == "style" || (name == "link" && e.GetAttribute("rel") is { } rel && RuleGatherer.IsStyleSheetRel(rel));
    }

    /// <summary>
    /// The frame of <paramref name="now"/>, or false when the rules must be gathered again: a shadow root with style sheets came or went, a host
    /// moved to another tree, or the trees changed their order (which decides the cascade between them). A tree without a sheet gives a database
    /// no rule, so it comes and goes with the database kept: a removed root leaves the frame, and a new one whose host is in the document tree
    /// takes a key from <see cref="RuleDatabase.NextTreeId"/> on.
    /// </summary>
    /// <param name="before">The document <paramref name="earlier"/> belongs to.</param>
    /// <param name="earlier">Its frame; null when it has none.</param>
    /// <param name="now">The later document.</param>
    /// <param name="oldToNew">The new index of each old node, or -1; null when the indices are the same.</param>
    /// <param name="frame">The frame of the later document; null when its root indices are still the keys.</param>
    /// <param name="db">The database the frame belongs to.</param>
    /// <param name="options">The sources of the later document.</param>
    public static bool TryFollow(Document before, TreeFrame? earlier, Document now, int[]? oldToNew, RuleDatabase db, StyleSourceOptions options, out TreeFrame? frame)
    {
        frame = earlier;
        if (oldToNew is null)
        {
            return true;
        }

        Arena oa = before.Arena;
        Arena na = now.Arena;
        var keys = new List<(int Key, int Root)>();
        var keyOfRoot = new Dictionary<int, int>();
        int next = Math.Max(db.NextTreeId, earlier?.RootOfKey.Length ?? 0);
        int last = -1;
        for (int o = 0; o < oa.Count; o++)
        {
            if (oa.Kind[o] != (byte)NodeKind.ShadowRoot)
            {
                continue;
            }

            // Old roots are visited in index order, so their new indices have to rise too.
            int n = oldToNew[o];
            int key = earlier?.KeyOf(o) ?? -1;
            if (n < 0)
            {
                // Trees share rules by scope; a tree that reads none has scope 0, or none filed under its own number.
                int scope = key < 0 ? 0 : db.ScopeOf(key);
                if (key < 0 || (scope > 0 && db.Segments.Exists(s => s.Key.ScopeTree == scope)))
                {
                    return false;
                }

                continue;
            }

            if (n <= last || na.Kind[n] != (byte)NodeKind.ShadowRoot)
            {
                return false;
            }

            last = n;
            int oldTree = Node.RootIndex(oa, oa.Aux[o]);
            int newTree = Node.RootIndex(na, na.Aux[n]);
            if (oa.Kind[oldTree] != na.Kind[newTree] || (oa.Kind[oldTree] == (byte)NodeKind.ShadowRoot && oldToNew[oldTree] != newTree))
            {
                return false;
            }

            if (key < 0)
            {
                return false;
            }

            keys.Add((key, n));
            keyOfRoot.Add(n, key);
        }

        for (int i = 0; i < na.Count; i++)
        {
            if (na.Kind[i] != (byte)NodeKind.ShadowRoot || keyOfRoot.ContainsKey(i))
            {
                continue;
            }

            if (!CanJoin(now, i, options))
            {
                return false;
            }

            keys.Add((next, i));
            keyOfRoot.Add(i, next++);
        }

        int size = 0;
        foreach ((int key, _) in keys)
        {
            size = Math.Max(size, key + 1);
        }

        var rootOfKey = new int[size];
        Array.Fill(rootOfKey, -1);
        foreach ((int key, int root) in keys)
        {
            rootOfKey[key] = root;
        }

        frame = new TreeFrame(rootOfKey, keyOfRoot);
        return true;
    }

    // Whether a new tree can be taken in without a gather: its host is in the document tree (so the names its styles refer to are looked up
    // there), and it holds no source of a style sheet.
    private static bool CanJoin(Document doc, int root, StyleSourceOptions options)
    {
        Arena a = doc.Arena;
        if (a.Kind[Node.RootIndex(a, a.Aux[root])] == (byte)NodeKind.ShadowRoot
            || (options.ShadowAdoptedStyleSheets is { } adopted && adopted.TryGetValue(new Node(doc, root), out var sheets) && sheets.Count > 0))
        {
            return false;
        }

        for (int i = Node.NextPreorder(a, root, root); i >= 0; i = Node.NextPreorder(a, i, root))
        {
            if (a.Kind[i] == (byte)NodeKind.Element && IsSheetSource(doc, i, null))
            {
                return false;
            }
        }

        return true;
    }
}
