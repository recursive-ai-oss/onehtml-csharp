using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Mutation;

/// <summary>The brute-force reference for <see cref="DocumentChanges"/>: it diffs two snapshots node by node under the net-effect rules.</summary>
internal static class MutationOracle
{
    internal sealed class Info
    {
        public ulong Key;
        public ulong Parent;
        public NodeKind Kind;
        public string Name = "";
        public List<(AttributeNamespace Ns, string Local, string Value)> Attrs = [];
        public string Data = "";
        public List<ulong> Children = [];
    }

    public static Dictionary<ulong, Info> Load(WorkingSnapshot s)
    {
        var map = new Dictionary<ulong, Info>();
        var stack = new Stack<Node>();
        stack.Push(s.Document.Root);
        while (stack.Count > 0)
        {
            Node n = stack.Pop();
            ulong key = s.ToMutable(n).Key;
            var info = new Info { Key = key, Kind = n.Kind, Name = n.LocalName, Data = n.Data.ToString() };
            info.Parent = n.Parent.IsNull ? 0 : s.ToMutable(n.Parent).Key;
            foreach (Attr a in n.Attributes)
            {
                info.Attrs.Add((a.Namespace, a.LocalName, a.Value.ToString()));
            }

            for (Node c = n.FirstChild; !c.IsNull; c = c.NextSibling)
            {
                info.Children.Add(s.ToMutable(c).Key);
                stack.Push(c);
            }

            map[key] = info;
        }

        return map;
    }

    private static int Lis(List<int> seq)
    {
        var best = new int[seq.Count];
        int max = 0;
        for (int i = 0; i < seq.Count; i++)
        {
            best[i] = 1;
            for (int j = 0; j < i; j++)
            {
                if (seq[j] < seq[i] && best[j] + 1 > best[i])
                {
                    best[i] = best[j] + 1;
                }
            }

            max = Math.Max(max, best[i]);
        }

        return max;
    }

    private static List<string> Tokens(string? v) => (v ?? "").Split([' ', '\t', '\n', '\f', '\r'], StringSplitOptions.RemoveEmptyEntries).Distinct().ToList();

    public static void Check(WorkingSnapshot a, WorkingSnapshot b, DocumentChanges c, string label)
    {
        Dictionary<ulong, Info> A = Load(a);
        Dictionary<ulong, Info> B = Load(b);
        var removedAll = new HashSet<ulong>(A.Keys.Where(k => !B.ContainsKey(k)));
        var insertedAll = new HashSet<ulong>(B.Keys.Where(k => !A.ContainsKey(k)));

        var expRemoved = removedAll.Where(k => A[k].Parent == 0 || !removedAll.Contains(A[k].Parent)).ToHashSet();
        Assert.True(expRemoved.SetEquals(c.Removed.Select(r => r.Node.Key)), label + ": removed roots");
        foreach (RemovedNode r in c.Removed)
        {
            Info i = A[r.Node.Key];
            Assert.True(r.OldParent.Key == i.Parent, label + ": removed old parent");
            int ix = A[i.Parent].Children.IndexOf(i.Key);
            ulong prev = ix > 0 ? A[i.Parent].Children[ix - 1] : 0;
            ulong next = ix < A[i.Parent].Children.Count - 1 ? A[i.Parent].Children[ix + 1] : 0;
            Assert.True(r.OldPreviousSibling.Key == prev && r.OldNextSibling.Key == next, label + ": removed old siblings");
        }

        var expInserted = insertedAll.Where(k => B[k].Parent == 0 || !insertedAll.Contains(B[k].Parent)).ToHashSet();
        Assert.True(expInserted.SetEquals(c.Inserted.Select(r => r.Node.Key)), label + ": inserted roots");
        foreach (InsertedNode r in c.Inserted)
        {
            Info i = B[r.Node.Key];
            Assert.True(r.Parent.Key == i.Parent, label + ": inserted parent");
            int ix = B[i.Parent].Children.IndexOf(i.Key);
            ulong prev = ix > 0 ? B[i.Parent].Children[ix - 1] : 0;
            ulong next = ix < B[i.Parent].Children.Count - 1 ? B[i.Parent].Children[ix + 1] : 0;
            Assert.True(r.PreviousSibling.Key == prev && r.NextSibling.Key == next, label + ": inserted siblings");
        }

        var survivors = A.Keys.Where(B.ContainsKey).ToList();
        var expMovedParent = survivors.Where(k => A[k].Kind != NodeKind.Document && A[k].Parent != B[k].Parent).ToHashSet();
        var actualMoved = c.Moved.Select(m => m.Node.Key).ToList();
        Assert.Equal(actualMoved.Count, actualMoved.Distinct().Count());
        Assert.True(expMovedParent.IsSubsetOf(actualMoved), label + ": every node that changed parent is moved");
        foreach (MovedNode m in c.Moved)
        {
            Assert.True(A.ContainsKey(m.Node.Key) && B.ContainsKey(m.Node.Key), label + ": moved node attached at both ends");
            Assert.True(m.OldParent.Key == A[m.Node.Key].Parent && m.NewParent.Key == B[m.Node.Key].Parent, label + ": moved parents");
        }

        // Within one parent: what is not listed keeps its relative order, and as few as possible are listed.
        var sameParentMoved = c.Moved.Where(m => m.OldParent.Key == m.NewParent.Key).Select(m => m.Node.Key).ToHashSet();
        foreach (ulong p in survivors.Where(k => A[k].Children.Count > 0 || B[k].Children.Count > 0))
        {
            var bothHere = A[p].Children.Where(k => B.ContainsKey(k) && B[k].Parent == p).ToList();
            var bOrder = B[p].Children.Where(k => A.ContainsKey(k) && A[k].Parent == p).ToList();
            Assert.True(bothHere.Count == bOrder.Count, label + ": same-parent survivors");
            var perm = bOrder.Select(k => bothHere.IndexOf(k)).ToList();
            int lis = Lis(perm);
            int expectedMoves = perm.Count - lis;
            int got = bOrder.Count(sameParentMoved.Contains);
            Assert.True(got == expectedMoves, label + ": same-parent moved count " + got + " vs " + expectedMoves);
            var kept = bOrder.Where(k => !sameParentMoved.Contains(k)).ToList();
            var keptInA = bothHere.Where(kept.Contains).ToList();
            Assert.True(kept.SequenceEqual(keptInA), label + ": the nodes not listed as moved keep their order");
        }

        var expClc = survivors.Where(k => !A[k].Children.SequenceEqual(B[k].Children)).ToHashSet();
        Assert.True(expClc.SetEquals(c.ChildListChanged.Select(n => n.Key)), label + ": child list changes");

        var attrExpected = new Dictionary<ulong, HashSet<(AttributeNamespace, string, string?, string?)>>();
        var classExpected = new Dictionary<ulong, (List<string> Add, List<string> Rem)>();
        var textExpected = new Dictionary<ulong, (string, string)>();
        foreach (ulong k in survivors)
        {
            Info x = A[k];
            Info y = B[k];
            if (x.Kind == NodeKind.Element)
            {
                var set = new HashSet<(AttributeNamespace, string, string?, string?)>();
                foreach (var at in y.Attrs)
                {
                    var o = x.Attrs.FirstOrDefault(q => q.Ns == at.Ns && q.Local == at.Local);
                    if (o.Local is null)
                    {
                        set.Add((at.Ns, at.Local, null, at.Value));
                    }
                    else if (o.Value != at.Value)
                    {
                        set.Add((at.Ns, at.Local, o.Value, at.Value));
                    }
                }

                foreach (var at in x.Attrs)
                {
                    if (!y.Attrs.Any(q => q.Ns == at.Ns && q.Local == at.Local))
                    {
                        set.Add((at.Ns, at.Local, at.Value, null));
                    }
                }

                if (set.Count > 0)
                {
                    attrExpected[k] = set;
                    string? ov = x.Attrs.FirstOrDefault(q => q.Ns == AttributeNamespace.None && q.Local == "class").Value;
                    string? nv = y.Attrs.FirstOrDefault(q => q.Ns == AttributeNamespace.None && q.Local == "class").Value;
                    List<string> ot = Tokens(ov);
                    List<string> nt = Tokens(nv);
                    var add = nt.Where(t => !ot.Contains(t)).ToList();
                    var rem = ot.Where(t => !nt.Contains(t)).ToList();
                    if (add.Count > 0 || rem.Count > 0)
                    {
                        classExpected[k] = (add, rem);
                    }
                }
            }
            else if (x.Kind is NodeKind.Text or NodeKind.Comment or NodeKind.ProcessingInstruction && x.Data != y.Data)
            {
                textExpected[k] = (x.Data, y.Data);
            }
        }

        Assert.True(attrExpected.Keys.ToHashSet().SetEquals(c.Attributes.Select(q => q.Element.Key)), label + ": attribute elements");
        foreach (AttributeChange ac in c.Attributes)
        {
            var got = ac.Deltas.Select(d => (d.Namespace, d.LocalName, d.Old, d.New)).ToHashSet();
            Assert.True(got.SetEquals(attrExpected[ac.Element.Key]), label + ": attribute deltas of " + ac.Element);
            Assert.Equal(got.Count, ac.Deltas.Count);
        }

        Assert.True(classExpected.Keys.ToHashSet().SetEquals(c.Classes.Select(q => q.Element.Key)), label + ": class elements");
        foreach (ClassChange cc in c.Classes)
        {
            Assert.True(cc.Added.SequenceEqual(classExpected[cc.Element.Key].Add) && cc.Removed.SequenceEqual(classExpected[cc.Element.Key].Rem), label + ": class tokens");
        }

        Assert.True(textExpected.Keys.ToHashSet().SetEquals(c.Text.Select(q => q.Node.Key)), label + ": text nodes");
        foreach (TextChange tc in c.Text)
        {
            Assert.True(textExpected[tc.Node.Key] == (tc.Old, tc.New), label + ": text values");
        }

        Assert.Equal(c.Attributes.Count > 0, (c.Impact & StyleImpact.Attributes) != 0);
        Assert.Equal(c.Inserted.Count + c.Removed.Count + c.Moved.Count > 0, (c.Impact & StyleImpact.Structure) != 0);
        Assert.Equal(c.Text.Count > 0, (c.Impact & StyleImpact.Text) != 0);
        bool flagged = (c.Impact & StyleImpact.StyleSheets) != 0;
        bool changedSheets = SheetSignature(a, A) != SheetSignature(b, B);
        Assert.True(!changedSheets || flagged, label + ": the sheet nodes changed but StyleSheets is not set (" + c.Impact + ")");
        if (flagged && !changedSheets)
        {
            // A false positive is allowed only when a sheet-relevant node is involved in the change (a moved or reordered subtree holding one,
            // an edit on one, or a parent that is one); a removed list item must never set the flag.
            bool Sheet(Dictionary<ulong, Info> m, ulong k) => k != 0 && m.TryGetValue(k, out Info? n) && IsSheetInfo(n);
            bool Holds(Dictionary<ulong, Info> m, ulong k)
            {
                var st = new Stack<ulong>();
                st.Push(k);
                while (st.Count > 0)
                {
                    ulong x = st.Pop();
                    if (!m.TryGetValue(x, out Info? n))
                    {
                        continue;
                    }

                    if (Sheet(m, x))
                    {
                        return true;
                    }

                    foreach (ulong ch in n.Children)
                    {
                        st.Push(ch);
                    }
                }

                return false;
            }

            bool involved = c.Removed.Any(r => Holds(A, r.Node.Key) || MutationGen.HoldsSheet(r.Node) || Sheet(A, r.OldParent.Key))
                || c.Inserted.Any(r => Holds(B, r.Node.Key) || Sheet(B, r.Node.Parent.Key))
                || c.Moved.Any(r => Holds(B, r.Node.Key) || Holds(A, r.Node.Key) || Sheet(A, r.OldParent.Key) || Sheet(B, r.Node.Parent.Key))
                || c.Attributes.Any(r => Sheet(A, r.Element.Key) || Sheet(B, r.Element.Key))
                || c.Text.Any(r => Sheet(B, r.Node.Parent.Key));
            Assert.True(involved, label + ": StyleSheets set with no sheet-relevant node involved (" + c.Impact + ") rem " + string.Join(",", c.Removed.Select(r => r.Node.Key + (A.TryGetValue(r.Node.Key, out Info? q) ? q.Name : "?"))) + " ins " + string.Join(",", c.Inserted.Select(r => r.Node.Key + (B.TryGetValue(r.Node.Key, out Info? q) ? q.Name : "?"))) + " mov " + string.Join(",", c.Moved.Select(r => r.Node.Key + (B.TryGetValue(r.Node.Key, out Info? q) ? q.Name : "?"))));
        }
    }

    private static bool IsSheetInfo(Info n) => n.Kind == NodeKind.DocumentType
        || (n.Kind == NodeKind.Element && (n.Name is "style" or "base" || (n.Name == "link" && n.Attrs.Any(a => a.Local == "rel" && IsSheetRel(a.Value)))));

    private static bool IsSheetAttribute(string element, string attribute) => element switch
    {
        "base" => attribute is "href",
        "style" => attribute is "media" or "type" or "disabled" or "title",
        _ => attribute is "rel" or "href" or "media" or "type" or "disabled" or "title" or "charset" or "crossorigin" or "integrity" or "referrerpolicy",
    };

    internal static bool IsSheetRel(string? rel)
    {
        string[] tokens = rel?.Split([' ', '\t', '\n', '\f', '\r'], StringSplitOptions.RemoveEmptyEntries) ?? [];
        return tokens.Contains("stylesheet", StringComparer.OrdinalIgnoreCase) && !tokens.Contains("alternate", StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>The sheet-relevant nodes (style, style sheet link, base, doctype) with their parents, attributes and content, in document order.</summary>
    private static string SheetSignature(WorkingSnapshot s, Dictionary<ulong, Info> map)
    {
        var sb = new StringBuilder();
        var stack = new Stack<ulong>();
        stack.Push(s.ToMutable(s.Document.Root).Key);
        while (stack.Count > 0)
        {
            Info n = map[stack.Pop()];
            if (IsSheetInfo(n))
            {
                sb.Append(n.Key).Append('<').Append(n.Parent).Append(':').Append(n.Name).Append(n.Data);
                // Only what the sheet depends on: the other attributes of a sheet element are no sheet change.
                foreach (var at in n.Attrs.Where(a => IsSheetAttribute(n.Name, a.Local)).OrderBy(a => a.Local, StringComparer.Ordinal))
                {
                    sb.Append(' ').Append(at.Local).Append('=').Append(at.Value);
                }

                foreach (ulong c in n.Children)
                {
                    sb.Append('|').Append(map[c].Data);
                }

                sb.Append('\n');
            }

            for (int i = n.Children.Count - 1; i >= 0; i--)
            {
                stack.Push(n.Children[i]);
            }
        }

        return sb.ToString();
    }

    /// <summary>A normalized dump of the document tree: adjacent text nodes merged, empty ones dropped.</summary>
    public static string Dump(Document doc)
    {
        var sb = new StringBuilder();
        var stack = new Stack<(Node N, int Depth)>();
        stack.Push((doc.Root, 0));
        while (stack.Count > 0)
        {
            (Node n, int depth) = stack.Pop();
            if (n.Kind == NodeKind.Text)
            {
                continue;
            }

            sb.Append(' ', depth).Append((int)n.Kind).Append(' ').Append(n.LocalName);
            foreach (Attr a in n.Attributes)
            {
                sb.Append(' ').Append(a.QualifiedName).Append('=').Append(a.Value);
            }

            if (n.Kind is NodeKind.Comment or NodeKind.ProcessingInstruction)
            {
                sb.Append(" |").Append(n.Data);
            }

            sb.Append('\n');
            var kids = new List<(Node, int)>();
            var text = new StringBuilder();
            for (Node c = n.FirstChild; !c.IsNull; c = c.NextSibling)
            {
                if (c.Kind == NodeKind.Text)
                {
                    text.Append(c.Data);
                    continue;
                }

                if (text.Length > 0)
                {
                    sb.Append(' ', depth + 1).Append("T ").Append(text).Append('\n');
                    text.Clear();
                }

                kids.Add((c, depth + 1));
            }

            if (text.Length > 0 && kids.Count == 0)
            {
                sb.Append(' ', depth + 1).Append("T ").Append(text).Append('\n');
            }

            for (int i = kids.Count - 1; i >= 0; i--)
            {
                stack.Push(kids[i]);
            }
        }

        return sb.ToString();
    }
}

/// <summary>Random edit sequences on a <see cref="MutableDocument"/>.</summary>
internal sealed class MutationGen(MutableDocument doc, Random random, bool safe)
{
    private static readonly string[] Tags = ["div", "span", "p", "ul", "li", "b", "i", "a", "section", "h2", "table", "tr", "td"];
    private static readonly string[] SafeTags = ["div", "span", "b", "i", "section"];
    private static readonly string[] Classes = ["c0", "c1", "c2", "c3", "c4"];
    private static readonly string[] Props = ["color", "background-color", "font-size", "opacity", "display"];
    private static readonly string[] Values = ["red", "blue", "1", "block", "none", "2em", "10px"];
    private static readonly string[] SetNames = ["title", "id", "data-x", "lang"];
    private static readonly string[] RemoveNames = ["title", "id", "data-x", "lang", "class", "style"];
    private readonly List<MutableNode> _extra = [];
    private readonly List<MutableNode> _seen = [];

    public MutableDocument Doc => doc;

    private List<MutableNode> Attached()
    {
        var list = new List<MutableNode>();
        var stack = new Stack<MutableNode>();
        stack.Push(doc.Root);
        while (stack.Count > 0)
        {
            MutableNode n = stack.Pop();
            list.Add(n);
            for (MutableNode c = n.LastChild; !c.IsNull; c = c.PreviousSibling)
            {
                stack.Push(c);
            }
        }

        return list;
    }

    private static MutableNode Need(MutableNode n) => n.IsNull ? throw new NothingToPickException() : n;

    private MutableNode Pick(List<MutableNode> from) => from.Count == 0 ? default : from[random.Next(from.Count)];

    private static bool IsSheetNode(MutableNode n) => n.Kind == NodeKind.DocumentType || (n.Kind == NodeKind.Element && (n.LocalName is "style" or "base" || (n.LocalName == "link" && MutationOracle.IsSheetRel(n.GetAttribute("rel")))));

    /// <summary>The nodes of released subtrees whose own subtree held a sheet-relevant node when they were released (the reference for the flag).</summary>
    [ThreadStatic]
    internal static HashSet<ulong>? ReleasedHeldSheet;

    internal static bool HoldsSheet(MutableNode n)
    {
        if (n.IsNull)
        {
            return false;
        }

        if (n.IsStale)
        {
            return ReleasedHeldSheet?.Contains(n.Key) == true;
        }

        var st = new Stack<MutableNode>();
        st.Push(n);
        while (st.Count > 0)
        {
            MutableNode x = st.Pop();
            if (IsSheetNode(x))
            {
                return true;
            }

            foreach (MutableNode c in x.Children)
            {
                st.Push(c);
            }
        }

        return false;
    }

    private static void RecordReleased(MutableNode root)
    {
        ReleasedHeldSheet ??= [];
        var order = new List<MutableNode>();
        var st = new Stack<MutableNode>();
        st.Push(root);
        while (st.Count > 0)
        {
            MutableNode x = st.Pop();
            order.Add(x);
            foreach (MutableNode c in x.Children)
            {
                st.Push(c);
            }
        }

        var held = new HashSet<ulong>();
        for (int i = order.Count - 1; i >= 0; i--)
        {
            MutableNode x = order[i];
            if (IsSheetNode(x) || held.Contains(x.Key))
            {
                ReleasedHeldSheet.Add(x.Key);
                if (!x.Parent.IsNull)
                {
                    held.Add(x.Parent.Key);
                }
            }
        }
    }

    private static bool UnderStyle(MutableNode n)
    {
        for (MutableNode p = n.Parent; !p.IsNull; p = p.Parent)
        {
            if (p.Kind == NodeKind.Element && p.LocalName == "style")
            {
                return true;
            }
        }

        return false;
    }

    private static bool InBody(MutableNode n)
    {
        for (MutableNode p = n; !p.IsNull; p = p.Parent)
        {
            if (p.Kind == NodeKind.Element && p.LocalName == "body")
            {
                return true;
            }
        }

        return false;
    }

    public void Step()
    {
        List<MutableNode> attached = Attached();
        if (_seen.Count < 4000)
        {
            _seen.AddRange(attached.Where(n => n.Kind == NodeKind.Element && n.Parent.Kind != NodeKind.Document));
        }

        List<MutableNode> pool = [.. attached.Where(n => n.Kind == NodeKind.Element || n.Kind == NodeKind.Text), .. _extra.Where(n => !n.IsStale)];
        if (safe)
        {
            pool = [.. pool.Where(n => (InBody(n) && n.LocalName != "body") || !n.IsConnected)];
        }

        List<MutableNode> parents = [.. attached.Where(n => n.Kind == NodeKind.Element), .. _extra.Where(n => !n.IsStale && n.Kind == NodeKind.Element)];
        if (safe)
        {
            parents = [.. parents.Where(n => InBody(n) || !n.IsConnected)];
        }

        // The classifier looks at a sheet element's direct children only; a style with element descendants (only reachable through DOM
        // calls) is a separate matter, so keep the nodes under a style out of the way.
        pool = [.. pool.Where(n => !UnderStyle(n))];
        parents = [.. parents.Where(n => !UnderStyle(n))];

        int op = random.Next(20);
        try
        {
            switch (op)
            {
                case 0:
                case 1:
                    _extra.Add(doc.CreateElement((safe ? SafeTags : Tags)[random.Next(safe ? SafeTags.Length : Tags.Length)]));
                    break;
                case 2:
                    _extra.Add(doc.CreateTextNode("t" + random.Next(50).ToString(CultureInfo.InvariantCulture)));
                    break;
                case 3:
                case 4:
                case 5:
                case 6:
                    {
                        MutableNode parent = Pick(parents);
                        MutableNode child = Pick(pool);
                        if (parent.IsNull || child.IsNull || child == doc.Root)
                        {
                            break;
                        }

                        MutableNode reference = default;
                        if (random.Next(3) > 0 && !parent.FirstChild.IsNull)
                        {
                            var kids = parent.Children.ToList();
                            reference = kids[random.Next(kids.Count)];
                        }

                        parent.InsertBefore(child, reference);
                        break;
                    }

                case 7:
                case 8:
                    {
                        MutableNode n = Pick(pool);
                        if (!n.IsNull && n != doc.Root)
                        {
                            n.Remove();
                        }

                        break;
                    }

                case 9:
                    Need(Pick(parents)).SetAttribute(SetNames[random.Next(4)], "v" + random.Next(4).ToString(CultureInfo.InvariantCulture));
                    break;
                case 10:
                    Need(Pick(parents)).RemoveAttribute(RemoveNames[random.Next(6)]);
                    break;
                case 11:
                case 12:
                    Need(Pick(parents)).ToggleClass(Classes[random.Next(Classes.Length)]);
                    break;
                case 13:
                    {
                        MutableNode n = Pick(pool.Where(x => x.Kind == NodeKind.Text).ToList());
                        if (!n.IsNull)
                        {
                            n.SetData("d" + random.Next(100).ToString(CultureInfo.InvariantCulture));
                        }

                        break;
                    }

                case 14:
                    {
                        MutableNode n = Pick(parents);
                        if (!n.IsNull && n.LocalName != "style" && n.LocalName != "html" && n.LocalName != "head" && n.LocalName != "body")
                        {
                            n.SetTextContent(random.Next(2) == 0 ? "" : "x" + random.Next(9).ToString(CultureInfo.InvariantCulture));
                        }

                        break;
                    }

                case 15:
                    {
                        MutableNode n = Pick(parents.Where(x => x.LocalName is "div" or "section").ToList());
                        if (!n.IsNull)
                        {
                            n.SetInnerHtml(random.Next(3) switch { 0 => "<span class=c1>a</span><div><b>b</b></div>", 1 => "<i></i>text<i></i>", _ => string.Empty });
                        }

                        break;
                    }

                case 16:
                    {
                        MutableNode parent = Pick(parents);
                        MutableNode old = parent.IsNull ? default : parent.FirstChild;
                        MutableNode repl = Pick(pool);
                        if (!old.IsNull && !repl.IsNull)
                        {
                            parent.ReplaceChild(repl, old);
                        }

                        break;
                    }

                case 17:
                    {
                        // Detached nodes include subtrees that were attached before: releasing a removed subtree before the commit.
                        MutableNode n = Pick([.. _extra.Concat(_seen).Where(x => !x.IsStale && x.Parent.IsNull && x.Kind != NodeKind.Document)]);
                        if (!n.IsNull && random.Next(2) == 0)
                        {
                            RecordReleased(n);
                            doc.Release(n);
                        }

                        break;
                    }

                case 18:
                    if (!safe)
                    {
                        Need(Pick(parents)).SetStyleProperty(Props[random.Next(Props.Length)], Values[random.Next(Values.Length)]);
                    }

                    break;
                default:
                    {
                        MutableNode n = Pick(pool);
                        if (!n.IsNull && n.Kind == NodeKind.Element)
                        {
                            doc.CloneNode(n, random.Next(2) == 0);
                        }

                        break;
                    }
            }
        }
        catch (DomException)
        {
        }
        catch (NothingToPickException)
        {
        }
    }

    public int Pending => doc.HasPendingChanges ? 1 : 0;
}

#pragma warning disable CA1032, CA1064
internal sealed class NothingToPickException : Exception
{
}
