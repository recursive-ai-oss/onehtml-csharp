using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Mutation;

/// <summary>
/// Random edit sequences against registered live ranges and node iterators, compared with an independent reference model: a small
/// tree of plain objects that applies the DOM Standard's range steps in its own words. Ops cover insertion and moves, removal,
/// replacement, replace-all (textContent, replaceChildren), data changes, splitText and normalize, in attached and detached trees.
/// </summary>
public class LiveRangeModelTests
{
    private sealed class MN
    {
        public int Id;
        public bool IsText;
        public MN? Parent;
        public List<MN> Kids = [];
        public string Data = string.Empty;
    }

    private sealed class MR
    {
        public MN SN = null!;
        public int SO;
        public MN EN = null!;
        public int EO;
    }

    private sealed class MI
    {
        public MN Root = null!;
        public MN Ref = null!;
        public bool Before;
    }

    private sealed class Model
    {
        public readonly List<MN> All = [];
        public readonly List<MR> Ranges = [];
        public readonly List<MI> Iters = [];

        public static bool Inside(MN? x, MN anc)
        {
            for (; x is not null; x = x.Parent)
            {
                if (x == anc)
                {
                    return true;
                }
            }

            return false;
        }

        public static int Len(MN n) => n.IsText ? n.Data.Length : n.Kids.Count;

        public static List<MN> Flatten(MN n)
        {
            var l = new List<MN> { n };
            foreach (MN k in n.Kids)
            {
                l.AddRange(Flatten(k));
            }

            return l;
        }

        // DOM 4.2.3 "remove"
        public void Remove(MN node)
        {
            MN parent = node.Parent!;
            int index = parent.Kids.IndexOf(node);
            foreach (MR r in Ranges)
            {
                if (Inside(r.SN, node))
                {
                    r.SN = parent;
                    r.SO = index;
                }

                if (Inside(r.EN, node))
                {
                    r.EN = parent;
                    r.EO = index;
                }

                if (r.SN == parent && r.SO > index)
                {
                    r.SO--;
                }

                if (r.EN == parent && r.EO > index)
                {
                    r.EO--;
                }
            }

            foreach (MI it in Iters)
            {
                if (Inside(it.Ref, node) && !Inside(it.Root, node))
                {
                    if (it.Before)
                    {
                        List<MN> order = Flatten(it.Root);
                        List<MN> sub = Flatten(node);
                        int last = order.IndexOf(sub[^1]);
                        if (last + 1 < order.Count)
                        {
                            it.Ref = order[last + 1];
                            continue;
                        }
                    }

                    int at = parent.Kids.IndexOf(node);
                    it.Ref = at == 0 ? parent : Flatten(parent.Kids[at - 1])[^1];
                    it.Before = false;
                }
            }

            parent.Kids.RemoveAt(index);
            node.Parent = null;
        }

        // DOM 4.2.3 "insert" for one node. The node leaves its old place first, so a move within one parent counts the removal first.
        public void Insert(MN parent, MN node, MN? child)
        {
            if (node.Parent is not null)
            {
                Remove(node);
            }

            if (child is not null)
            {
                int ci = parent.Kids.IndexOf(child);
                foreach (MR r in Ranges)
                {
                    if (r.SN == parent && r.SO > ci)
                    {
                        r.SO++;
                    }

                    if (r.EN == parent && r.EO > ci)
                    {
                        r.EO++;
                    }
                }

                parent.Kids.Insert(ci, node);
            }
            else
            {
                parent.Kids.Add(node);
            }

            node.Parent = parent;
        }

        // DOM 4.10 "replace data"
        public void ReplaceData(MN node, int offset, int count, string data)
        {
            count = Math.Min(count, node.Data.Length - offset);
            node.Data = node.Data[..offset] + data + node.Data[(offset + count)..];
            foreach (MR r in Ranges)
            {
                if (r.SN == node)
                {
                    r.SO = Fix(r.SO, offset, count, data.Length);
                }

                if (r.EN == node)
                {
                    r.EO = Fix(r.EO, offset, count, data.Length);
                }
            }
        }

        private static int Fix(int o, int offset, int count, int n)
        {
            if (o > offset && o <= offset + count)
            {
                return offset;
            }

            return o > offset + count ? o + n - count : o;
        }

        // DOM 4.11 "split a Text node"
        public MN Split(MN node, int offset, Func<string, MN> make)
        {
            int count = node.Data.Length - offset;
            MN created = make(node.Data[offset..]);
            MN? parent = node.Parent;
            if (parent is not null)
            {
                int next = parent.Kids.IndexOf(node) + 1;
                Insert(parent, created, next < parent.Kids.Count ? parent.Kids[next] : null);
                foreach (MR r in Ranges)
                {
                    if (r.SN == node && r.SO > offset)
                    {
                        r.SN = created;
                        r.SO -= offset;
                    }

                    if (r.EN == node && r.EO > offset)
                    {
                        r.EN = created;
                        r.EO -= offset;
                    }

                    if (r.SN == parent && r.SO == next)
                    {
                        r.SO++;
                    }

                    if (r.EN == parent && r.EO == next)
                    {
                        r.EO++;
                    }
                }
            }

            ReplaceData(node, offset, count, string.Empty);
            return created;
        }

        // DOM 4.4 "normalize"
        public void Normalize(MN root)
        {
            List<MN> texts = Flatten(root).Skip(1).Where(n => n.IsText).ToList();
            foreach (MN node in texts)
            {
                if (node.Parent is null)
                {
                    continue;
                }

                int length = node.Data.Length;
                if (length == 0)
                {
                    Remove(node);
                    continue;
                }

                var run = new List<MN>();
                MN p = node.Parent;
                for (int i = p.Kids.IndexOf(node) + 1; i < p.Kids.Count && p.Kids[i].IsText; i++)
                {
                    run.Add(p.Kids[i]);
                }

                ReplaceData(node, length, 0, string.Concat(run.Select(r => r.Data)));
                foreach (MN cur in run)
                {
                    int ci = p.Kids.IndexOf(cur);
                    foreach (MR r in Ranges)
                    {
                        if (r.SN == cur)
                        {
                            r.SN = node;
                            r.SO += length;
                        }
                        else if (r.SN == p && r.SO == ci)
                        {
                            r.SN = node;
                            r.SO = length;
                        }

                        if (r.EN == cur)
                        {
                            r.EN = node;
                            r.EO += length;
                        }
                        else if (r.EN == p && r.EO == ci)
                        {
                            r.EN = node;
                            r.EO = length;
                        }
                    }

                    length += cur.Data.Length;
                }

                foreach (MN cur in run)
                {
                    Remove(cur);
                }
            }
        }

        // DOM 4.2.3 "replace all"
        public void ReplaceAll(MN parent, MN? node)
        {
            if (node?.Parent is not null)
            {
                Remove(node);
            }

            foreach (MN c in parent.Kids.ToList())
            {
                Remove(c);
            }

            if (node is not null)
            {
                Insert(parent, node, null);
            }
        }
    }

    private sealed class Run
    {
        public readonly Model M = new();
        public readonly MutableDocument D;
        public readonly Dictionary<MN, MutableNode> Real = new();
        public readonly List<LiveRange> RRanges = [];
        public readonly List<LiveNodeIterator> RIters = [];
        public readonly Random Rng;
        private int _next;

        // mode bit 0: a mutation observer watches the document; bit 1: mutation hooks are installed. Both switch the edit paths
        // to the ones that queue records and run steps, which must move live ranges the same way.
        public Run(int seed, int mode)
        {
            Rng = new Random(seed);
            D = MutableDocument.Parse("<!doctype html><html><head></head><body></body></html>");
            if ((mode & 1) != 0)
            {
                var mo = new MutationObserver((_, _) => { });
                mo.Observe(D.Root, new MutationObserverInit { ChildList = true, Subtree = true, CharacterData = true, Attributes = true });
            }

            if ((mode & 2) != 0)
            {
                D.AddMutationHooks(new MutationHooks());
            }
        }

        public MN Create(bool text, string? data = null)
        {
            var n = new MN { Id = _next++, IsText = text, Data = data ?? string.Empty };
            M.All.Add(n);
            Real[n] = text ? D.CreateTextNode(n.Data) : D.CreateElement("e");
            return n;
        }

        public MN RandomNode() => M.All[Rng.Next(M.All.Count)];

        // The stand-in for <body> keeps its real parent (outside the model), so it is never moved or removed.
        public MN RandomMovable()
        {
            MN n = RandomNode();
            return n.Id == 99 ? M.All[0] : n;
        }

        public MN RandomElement()
        {
            List<MN> els = M.All.Where(n => !n.IsText).ToList();
            return els[Rng.Next(els.Count)];
        }

        public MN? RandomText()
        {
            List<MN> ts = M.All.Where(n => n.IsText).ToList();
            return ts.Count == 0 ? null : ts[Rng.Next(ts.Count)];
        }

        public string Dump(MN n) => n.IsText ? "\"" + n.Data + "\"" : "e" + n.Id + "(" + string.Concat(n.Kids.Select(Dump)) + ")";

        public string DumpReal(MutableNode n)
        {
            if (n.Kind == NodeKind.Text)
            {
                return "\"" + n.Data + "\"";
            }

            var sb = new StringBuilder();
            foreach (MutableNode c in n.Children)
            {
                sb.Append(DumpReal(c));
            }

            MN? m = Real.FirstOrDefault(kv => kv.Value == n).Key;
            return "e" + m?.Id + "(" + sb + ")";
        }

        public string Name(MutableNode n) => Real.Where(kv => kv.Value == n).Select(kv => kv.Key.Id.ToString(System.Globalization.CultureInfo.InvariantCulture)).FirstOrDefault() ?? ("unmapped " + n + " kind " + n.Kind + " parent " + n.Parent);

        public MN Of(MutableNode n) => Real.First(kv => kv.Value == n).Key;

        public readonly List<string> Log = [];

        public void Check(string op)
        {
            Log.Add(op + " " + string.Join(" | ", M.All.Where(n => n.Parent is null && !n.IsText).Select(Dump)) + "  ranges " + string.Join(" ", M.Ranges.Select((r, i) => "(" + r.SN.Id + "," + r.SO + ")-(" + r.EN.Id + "," + r.EO + ")/real(" + Name(RRanges[i].StartNode) + "," + RRanges[i].StartOffset + ")")));

            foreach (MN n in M.All.Where(n => n.Parent is null && !n.IsText))
            {
                Assert.True(Dump(n) == DumpReal(Real[n]), op + ": tree differs\nmodel " + Dump(n) + "\nreal  " + DumpReal(Real[n]));
            }

            for (int i = 0; i < M.Ranges.Count; i++)
            {
                MR m = M.Ranges[i];
                LiveRange r = RRanges[i];
                if (!(Real[m.SN] == r.StartNode && m.SO == r.StartOffset && Real[m.EN] == r.EndNode && m.EO == r.EndOffset))
                {
                    Assert.Fail(string.Join("\n", Log.TakeLast(3)) + "\n" + op + ": range " + i + " model (" + m.SN.Id + "," + m.SO + ")-(" + m.EN.Id + "," + m.EO + ") real (" + Name(r.StartNode) + "," + r.StartOffset + ")-(" + Name(r.EndNode) + "," + r.EndOffset + ")");
                }
            }

            for (int i = 0; i < M.Iters.Count; i++)
            {
                MI m = M.Iters[i];
                LiveNodeIterator r = RIters[i];
                if (!(Real[m.Ref] == r.Reference && m.Before == r.PointerBeforeReference))
                {
                    Assert.Fail(op + ": iterator " + i + " model (" + m.Ref.Id + "," + m.Before + ") real (" + Name(r.Reference) + "," + r.PointerBeforeReference + ")");
                }
            }
        }
    }

    private static void Step(Run t)
    {
        Random rng = t.Rng;
        Model m = t.M;
        switch (rng.Next(16))
        {
            case 0:
            {
                MN n = t.Create(rng.Next(3) == 0, "abcdefg"[..rng.Next(1, 8)]);
                if (!n.IsText)
                {
                    // give new elements a text child now and then so ranges have data to point into
                    if (rng.Next(2) == 0)
                    {
                        MN c = t.Create(true, "xyz"[..rng.Next(0, 4)]);
                        m.Insert(n, c, null);
                        t.Real[n].AppendChild(t.Real[c]);
                    }
                }

                t.Check("create");
                break;
            }

            case 1:
            case 2:
            case 3:
            {
                // append / insertBefore, including moves and no-op positions
                MN p = t.RandomElement();
                MN n = t.RandomMovable();
                if (Model.Inside(p, n))
                {
                    break;
                }

                MN? child = p.Kids.Count > 0 && rng.Next(3) != 0 ? p.Kids[rng.Next(p.Kids.Count)] : null;
                // pre-insert: a reference equal to the node means its next sibling
                MN? reference = child;
                if (reference == n)
                {
                    int i = p.Kids.IndexOf(n);
                    reference = i + 1 < p.Kids.Count ? p.Kids[i + 1] : null;
                }

                m.Insert(p, n, reference);
                if (child is null)
                {
                    t.Real[p].AppendChild(t.Real[n]);
                }
                else
                {
                    t.Real[p].InsertBefore(t.Real[n], t.Real[child]);
                }

                t.Check("insertBefore");
                break;
            }

            case 4:
            {
                MN n = t.RandomMovable();
                if (n.Parent is null)
                {
                    break;
                }

                m.Remove(n);
                t.Real[n].Remove();
                t.Check("remove");
                break;
            }

            case 5:
            {
                MN p = t.RandomElement();
                if (p.Kids.Count == 0)
                {
                    break;
                }

                MN old = p.Kids[rng.Next(p.Kids.Count)];
                MN n = t.RandomMovable();
                if (Model.Inside(p, n))
                {
                    break;
                }

                int oi = p.Kids.IndexOf(old);
                MN? reference = oi + 1 < p.Kids.Count ? p.Kids[oi + 1] : null;
                if (reference == n)
                {
                    int i = p.Kids.IndexOf(n);
                    reference = i + 1 < p.Kids.Count ? p.Kids[i + 1] : null;
                }

                if (n.Parent is not null)
                {
                    m.Remove(n);
                }

                if (old.Parent == p)
                {
                    m.Remove(old);
                }

                m.Insert(p, n, reference);
                t.Real[p].ReplaceChild(t.Real[n], t.Real[old]);
                t.Check("replaceChild");
                break;
            }

            case 6:
            case 7:
            case 8:
            {
                MN? n = t.RandomText();
                if (n is null)
                {
                    break;
                }

                int len = n.Data.Length;
                int offset = rng.Next(len + 2);
                int count = rng.Next(len + 3);
                string data = new[] { string.Empty, "Q", "QRS" }[rng.Next(3)];
                int kind = rng.Next(4);
                if (offset > len)
                {
                    Assert.Throws<DomException>(() => t.Real[n].ReplaceData(offset, count, data));
                    break;
                }

                switch (kind)
                {
                    case 0: m.ReplaceData(n, offset, count, data); t.Real[n].ReplaceData(offset, count, data); break;
                    case 1: m.ReplaceData(n, offset, 0, data); t.Real[n].InsertData(offset, data); break;
                    case 2: m.ReplaceData(n, offset, count, string.Empty); t.Real[n].DeleteData(offset, count); break;
                    default:
                        m.ReplaceData(n, 0, len, data);
                        t.Real[n].SetData(data);
                        break;
                }

                t.Check("data");
                break;
            }

            case 9:
            case 10:
            {
                MN? n = t.RandomText();
                if (n is null)
                {
                    break;
                }

                int offset = rng.Next(n.Data.Length + 1);
                MN created = m.Split(n, offset, d => t.Create(true, d));
                MutableNode realCreated = t.Real[n].SplitText(offset);
                // the model made its node first (to know the data); the real call made its own: tie them
                t.Real[created] = realCreated;
                t.Check("splitText");
                break;
            }

            case 11:
            {
                MN p = t.RandomElement();
                m.Normalize(p);
                t.Real[p].Normalize();
                t.Check("normalize");
                break;
            }

            case 12:
            {
                MN p = t.RandomElement();
                string text = new[] { string.Empty, "hello", "w" }[rng.Next(3)];
                MN? created = text.Length == 0 ? null : t.Create(true, text);
                m.ReplaceAll(p, created);
                t.Real[p].SetTextContent(text);
                if (created is not null)
                {
                    // the real call made its own text node: adopt it into the map
                    t.Real[created] = t.Real[p].FirstChild;
                }

                t.Check("textContent");
                break;
            }

            case 13:
            {
                MN p = t.RandomElement();
                MN? n = rng.Next(4) == 0 ? null : t.RandomMovable();
                if (n is not null && Model.Inside(p, n))
                {
                    break;
                }

                m.ReplaceAll(p, n);
                t.Real[p].ReplaceChildren(n is null ? [] : [t.Real[n]]);
                t.Check("replaceChildren");
                break;
            }

            case 14:
            {
                // register a range at random valid points of one tree, or move/unregister one
                if (t.M.Ranges.Count > 0 && rng.Next(3) == 0)
                {
                    int i = rng.Next(t.M.Ranges.Count);
                    t.RRanges[i].Unregister();
                    t.RRanges.RemoveAt(i);
                    t.M.Ranges.RemoveAt(i);
                    break;
                }

                MN a = t.RandomNode();
                MN b = rng.Next(2) == 0 ? a : t.RandomNode();
                int ao = rng.Next(Model.Len(a) + 1);
                int bo = rng.Next(Model.Len(b) + 1);
                t.M.Ranges.Add(new MR { SN = a, SO = ao, EN = b, EO = bo });
                t.RRanges.Add(t.D.LiveRanges.Register(new BoundaryPoint(t.Real[a], ao), new BoundaryPoint(t.Real[b], bo)));
                t.Log.Add("register (" + a.Id + "," + ao + ")-(" + b.Id + "," + bo + ")");
                break;
            }

            default:
            {
                if (t.M.Iters.Count > 0 && rng.Next(3) == 0)
                {
                    int i = rng.Next(t.M.Iters.Count);
                    t.RIters[i].Unregister();
                    t.RIters.RemoveAt(i);
                    t.M.Iters.RemoveAt(i);
                    break;
                }

                MN root = t.RandomNode();
                List<MN> sub = Model.Flatten(root);
                MN refNode = sub[rng.Next(sub.Count)];
                bool before = rng.Next(2) == 0;
                t.M.Iters.Add(new MI { Root = root, Ref = refNode, Before = before });
                t.RIters.Add(t.D.LiveRanges.RegisterIterator(t.Real[root], t.Real[refNode], before));
                break;
            }
        }
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void Random_edit_sequences_agree_with_the_model(int mode)
    {
        for (int seed = 1; seed <= 6; seed++)
        {
            for (int round = 0; round < 40; round++)
            {
                var t = new Run(seed * 1000 + round, mode);
                // an attached tree and a few detached nodes
                MN a = t.Create(false);
                MN b = t.Create(false);
                MN x = t.Create(true, "hello");
                MN y = t.Create(true, "world");
                foreach (MN n in new[] { x, y })
                {
                    t.M.Insert(a, n, null);
                    t.Real[a].AppendChild(t.Real[n]);
                }

                t.M.Insert(b, t.Create(true, "tail"), null);
                t.Real[b].AppendChild(t.Real[b.Kids[0]]);
                // the real <body> stands in the model as an ordinary element, so a connected tree is covered too
                MN host = new() { Id = 99, IsText = false };
                t.M.All.Add(host);
                MutableNode body = t.D.Root.LastChild.FirstChild.NextSibling;
                t.Real[host] = body;
                t.M.Insert(host, a, null);
                body.AppendChild(t.Real[a]);
                for (int i = 0; i < 60; i++)
                {
                    Step(t);
                    if ((mode & 1) != 0)
                    {
                        t.D.NotifyMutationObservers();
                    }
                }
            }
        }
    }
}
