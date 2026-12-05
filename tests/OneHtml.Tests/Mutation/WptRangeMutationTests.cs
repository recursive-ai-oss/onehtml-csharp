using System;
using System.Collections.Generic;
using System.Linq;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Mutation;

/// <summary>
/// web-platform-tests <c>dom/ranges/Range-mutations-*.html</c>, <c>Range-adopt-test.html</c> (its DOM-level part) and
/// <c>dom/traversal/NodeIterator-removal.html</c>, at commit ffc4686d117de150daf1287809302e3edea82dc6. The pages' oracle functions
/// are ported as they are; the range under test is a <see cref="LiveRange"/> from the registry, and every test builds the pages'
/// nodes afresh. What is left out, and why, is in <c>docs/live-ranges.md</c>.
/// </summary>
public class WptRangeMutationTests
{
    private static readonly Dictionary<string, int> s_counts = new();

    private static bool NeedsOtherDocument(object[] row) =>
        row.Any(v => v is string s && (s.Contains("foreignDoc.", StringComparison.Ordinal) || s.StartsWith("foreignDoc", StringComparison.Ordinal) && !s.StartsWith("foreignDocfrag", StringComparison.Ordinal) || s.StartsWith("xmlDoc", StringComparison.Ordinal) && !s.StartsWith("xmlDocfrag", StringComparison.Ordinal)));

    private readonly record struct Pt(MutableNode N, int O);

    private static (LiveRange Range, Pt S, Pt E) Setup(WptRangeFixture fx, object sc, object so, object ec, object eo)
    {
        var s = new Pt(fx.Nd((string)sc), fx.Num(so));
        var e = new Pt(fx.Nd((string)ec), fx.Num(eo));
        LiveRange r = fx.D.LiveRanges.Register(new BoundaryPoint(s.N, s.O), new BoundaryPoint(e.N, e.O));
        return (r, s, e);
    }

    private static void AssertRange(LiveRange r, Pt s, Pt e, string what)
    {
        Assert.True(r.StartNode == s.N, what + ": wrong start container");
        Assert.True(r.StartOffset == s.O, what + ": wrong start offset " + r.StartOffset + " expected " + s.O);
        Assert.True(r.EndNode == e.N, what + ": wrong end container");
        Assert.True(r.EndOffset == e.O, what + ": wrong end offset " + r.EndOffset + " expected " + e.O);
    }

    // ---- the page's modifyForRemove / modifyForInsert ----

    private static Pt ModifyForRemove(MutableNode removed, Pt p)
    {
        MutableNode oldParent = removed.Parent;
        int oldIndex = WptRangeFixture.IndexOf(removed);
        if (oldParent.IsNull)
        {
            return p;
        }

        if (p.N == removed || WptRangeFixture.IsDescendant(p.N, removed))
        {
            return new Pt(oldParent, oldIndex);
        }

        if (p.N == oldParent && p.O > oldIndex)
        {
            return new Pt(p.N, p.O - 1);
        }

        return p;
    }

    private static Pt ModifyForInsert(MutableNode inserted, Pt p)
    {
        if (p.N == inserted.Parent && p.O > WptRangeFixture.IndexOf(inserted))
        {
            return new Pt(p.N, p.O + 1);
        }

        return p;
    }

    private static void Try(Action a, out bool threw)
    {
        threw = false;
        try
        {
            a();
        }
        catch (DomException)
        {
            threw = true;
        }
    }

    private static int Run(string name, object[][] rows, Func<WptRangeFixture, object[], string?> one)
    {
        var failures = new List<string>();
        int run = 0;
        foreach (object[] row in rows)
        {
            if (NeedsOtherDocument(row))
            {
                continue;
            }

            run++;
            try
            {
                string? err = one(new WptRangeFixture(), row);
                if (err is not null)
                {
                    failures.Add(string.Join(", ", row) + ": " + err);
                }
            }
            catch (Xunit.Sdk.XunitException ex)
            {
                failures.Add(string.Join(", ", row) + ": " + ex.Message);
            }
        }

        s_counts[name] = run;
        Assert.True(failures.Count == 0, name + ": " + failures.Count + " of " + run + " failed:\n" + string.Join("\n", failures.Take(10)));
        return run;
    }

    // ---- Range-mutations-insertBefore / appendChild / replaceChild / removeChild ----

    [Fact]
    public void InsertBefore()
    {
        int n = Run("insertBefore", WptRangeMutationData.InsertBefore, (fx, row) =>
        {
            MutableNode parent = fx.Nd((string)row[0]);
            MutableNode affected = fx.Nd((string)row[1]);
            MutableNode reference = fx.Nd((string)row[2]);
            var (r, s, e) = Setup(fx, row[3], row[4], row[5], row[6]);
            Pt es = ModifyForRemove(affected, s);
            Pt ee = ModifyForRemove(affected, e);
            Try(() => parent.InsertBefore(affected, reference), out bool threw);
            if (threw)
            {
                es = s;
                ee = e;
            }
            else
            {
                es = ModifyForInsert(affected, es);
                ee = ModifyForInsert(affected, ee);
            }

            AssertRange(r, es, ee, "insertBefore");
            return null;
        });
        Assert.True(n >= 20, n.ToString());
    }

    [Fact]
    public void AppendChild()
    {
        int n = Run("appendChild", WptRangeMutationData.AppendChild, (fx, row) =>
        {
            MutableNode parent = fx.Nd((string)row[0]);
            MutableNode affected = fx.Nd((string)row[1]);
            var (r, s, e) = Setup(fx, row[2], row[3], row[4], row[5]);
            Pt es = ModifyForRemove(affected, s);
            Pt ee = ModifyForRemove(affected, e);
            Try(() => parent.AppendChild(affected), out bool threw);
            if (threw)
            {
                es = s;
                ee = e;
            }
            else
            {
                es = ModifyForInsert(affected, es);
                ee = ModifyForInsert(affected, ee);
            }

            AssertRange(r, es, ee, "appendChild");
            return null;
        });
        Assert.True(n >= 25);
    }

    [Fact]
    public void ReplaceChild()
    {
        int n = Run("replaceChild", WptRangeMutationData.ReplaceChild, (fx, row) =>
        {
            MutableNode parent = fx.Nd((string)row[0]);
            MutableNode newChild = fx.Nd((string)row[1]);
            MutableNode oldChild = fx.Nd((string)row[2]);
            var (r, s, e) = Setup(fx, row[3], row[4], row[5], row[6]);
            Pt es = ModifyForRemove(oldChild, s);
            Pt ee = ModifyForRemove(oldChild, e);
            if (newChild != oldChild)
            {
                es = ModifyForRemove(newChild, es);
                ee = ModifyForRemove(newChild, ee);
            }

            Try(() => parent.ReplaceChild(newChild, oldChild), out bool threw);
            if (threw)
            {
                es = s;
                ee = e;
            }
            else
            {
                es = ModifyForInsert(newChild, es);
                ee = ModifyForInsert(newChild, ee);
            }

            AssertRange(r, es, ee, "replaceChild");
            return null;
        });
        Assert.True(n >= 20);
    }

    [Fact]
    public void RemoveChild()
    {
        int n = Run("removeChild", WptRangeMutationData.RemoveChild, (fx, row) =>
        {
            MutableNode affected = fx.Nd((string)row[0]);
            var (r, s, e) = Setup(fx, row[1], row[2], row[3], row[4]);
            Pt es = ModifyForRemove(affected, s);
            Pt ee = ModifyForRemove(affected, e);
            affected.Parent.RemoveChild(affected);
            AssertRange(r, es, ee, "removeChild");
            return null;
        });
        Assert.True(n >= 9);
    }

    // ---- the character-data pages (the loops of Range-mutations.js) ----

    private const string P0Text = "paras[0].firstChild";

    private static readonly string[] s_textNodes =
    [
        P0Text, "paras[1].firstChild", "foreignTextNode", "xmlTextNode", "detachedTextNode", "detachedForeignTextNode", "detachedXmlTextNode",
    ];

    private static readonly string[] s_commentNodes = ["comment", "foreignComment", "xmlComment", "detachedComment", "detachedForeignComment", "detachedXmlComment"];

    private static IEnumerable<string> CharacterData => s_textNodes.Concat(s_commentNodes);

    private static string Len(string node) => node + ".length";

    private sealed record DataCase(string Node, object Offset, int Count, string Data, object[] Range, Action<MutableNode, int, int, string> Call);

    // testReplaceDataAlgorithm: the call changes the data as "replace data" says, and the points follow.
    private static void ReplaceDataCase(DataCase c)
    {
        var fx = new WptRangeFixture();
        MutableNode node = fx.Nd(c.Node);
        int offset = fx.Num(c.Offset);
        int count = c.Count;
        var (r, s, e) = Setup(fx, c.Range[0], c.Range[1], c.Range[2], c.Range[3]);
        string original = node.Data;
        MutableNode originalParent = node.Parent;
        Try(() => c.Call(node, offset, count, c.Data), out bool threw);
        Assert.True(node.Parent == originalParent, "changing data changed the parent");
        if (threw)
        {
            Assert.Equal(original, node.Data);
        }
        else
        {
            int from = Math.Min(offset, original.Length);
            int tail = (int)Math.Min((long)offset + count, original.Length);
            Assert.Equal(original[..from] + c.Data + original[tail..], node.Data);
        }

        Pt es = s;
        Pt ee = e;
        if (!threw)
        {
            // "replace data" for node, offset, count, data; the page applies the two clauses one after the other.
            es = Adjust(s, node, offset, count, c.Data.Length);
            ee = Adjust(e, node, offset, count, c.Data.Length);
        }

        AssertRange(r, es, ee, "replace data");
    }

    private static Pt Adjust(Pt p, MutableNode node, int offset, int count, int dataLength)
    {
        if (p.N != node)
        {
            return p;
        }

        int o = p.O;
        if (o > offset && o <= offset + count)
        {
            o = offset;
        }

        if (p.O > offset + count)
        {
            o += dataLength - count;
        }

        return p with { O = o };
    }

    private static readonly object[][] s_pairs =
    [
        // (offset, range) on paras[0].firstChild with ranges that name its parent
        [1, "paras[0]", 0, "paras[0]", 0],
        [1, "paras[0]", 0, "paras[0]", 1],
        [1, "paras[0]", 1, "paras[0]", 1],
        [1, P0Text, 1, "paras[0]", 1],
        [2, P0Text, 1, "paras[0]", 1],
        [3, P0Text, 1, "paras[0]", 1],
        [1, "paras[0]", 0, P0Text, 3],
        [2, "paras[0]", 0, P0Text, 3],
        [3, "paras[0]", 0, P0Text, 3],
    ];

    private static IEnumerable<DataCase> Cases(Action<MutableNode, int, int, string> call, int[] counts, string[] datas, bool withExtras)
    {
        foreach (string node in CharacterData)
        {
            (object Offset, object[] Range)[] seven =
            [
                (376, [node, 0, node, 1]),
                (0, [node, 0, node, 0]),
                (1, [node, 1, node, 1]),
                (Len(node), [node, Len(node), node, Len(node)]),
                (1, [node, 1, node, 3]),
                (2, [node, 1, node, 3]),
                (3, [node, 1, node, 3]),
            ];
            foreach (int count in counts)
            {
                foreach (string data in datas)
                {
                    foreach (var (offset, range) in seven)
                    {
                        yield return new DataCase(node, offset, count, data, range, call);
                    }
                }
            }
        }

        if (withExtras)
        {
            foreach (int count in counts)
            {
                foreach (object[] pair in s_pairs)
                {
                    yield return new DataCase(P0Text, pair[0], count, datas[0], [pair[1], pair[2], pair[3], pair[4]], call);
                }
            }
        }
    }

    private static int RunData(string name, IEnumerable<DataCase> cases)
    {
        var failures = new List<string>();
        int run = 0;
        foreach (DataCase c in cases)
        {
            run++;
            try
            {
                ReplaceDataCase(c);
            }
            catch (Xunit.Sdk.XunitException ex)
            {
                failures.Add(c.Node + " " + c.Offset + "," + c.Count + ",'" + c.Data + "' " + string.Join("/", c.Range) + ": " + ex.Message);
            }
        }

        s_counts[name] = run;
        Assert.True(failures.Count == 0, name + ": " + failures.Count + " of " + run + " failed:\n" + string.Join("\n", failures.Take(10)));
        return run;
    }

    [Fact]
    public void InsertData() =>
        Assert.True(RunData("insertData", Cases((n, o, _, d) => n.InsertData(o, d), [0], ["foo", ""], true)) >= 190);

    [Fact]
    public void DeleteData() =>
        Assert.True(RunData("deleteData", Cases((n, o, c, _) => n.DeleteData(o, c), [2, 0, 631], [""], true)) >= 300);

    [Fact]
    public void ReplaceData() =>
        Assert.True(RunData("replaceData", Cases((n, o, c, d) => n.ReplaceData(o, c, d), [0, 1, 47], ["foo", ""], true)) >= 570);

    [Fact]
    public void AppendData()
    {
        // appendData is "replace data" at the length with count 0: the offset is the node's own length.
        var cases = new List<DataCase>();
        foreach (string node in CharacterData)
        {
            object[][] ranges =
            [
                [node, 0, node, 1], [node, 0, node, 0], [node, 1, node, 1], [node, 0, node, Len(node)], [node, 1, node, Len(node)], [node, Len(node), node, Len(node)], [node, 1, node, 3],
            ];
            foreach (string data in new[] { "foo", string.Empty })
            {
                foreach (object[] range in ranges)
                {
                    cases.Add(new DataCase(node, Len(node), 0, data, range, (n, _, _, d) => n.AppendData(d)));
                }
            }
        }

        foreach (string data in new[] { string.Empty, "foo" })
        {
            foreach (object[] range in new object[][] { ["paras[0]", 0, "paras[0]", 0], ["paras[0]", 0, "paras[0]", 1], ["paras[0]", 1, "paras[0]", 1], [P0Text, 1, "paras[0]", 1], ["paras[0]", 0, P0Text, 3] })
            {
                cases.Add(new DataCase(P0Text, Len(P0Text), 0, data, range, (n, _, _, d) => n.AppendData(d)));
            }
        }

        Assert.True(RunData("appendData", cases) > 180);
    }

    // Range-mutations-dataChange: data, textContent and nodeValue all do "replace data" over the whole data (a set of 0..length).
    [Fact]
    public void DataChange()
    {
        var cases = new List<DataCase>();
        string[] attrs = ["data", "textContent", "nodeValue"];
        foreach (string node in CharacterData)
        {
            object[][] ranges =
            [
                [node, 0, node, 0], [node, 0, node, 1], [node, 1, node, 1], [node, 0, node, Len(node)], [node, 1, node, Len(node)], [node, Len(node), node, Len(node)],
            ];
            foreach (object[] range in ranges)
            {
                foreach (string attr in attrs)
                {
                    // op "=" with "", "foo" and the node's own value; op "+=" with the same three.
                    foreach (bool append in new[] { false, true })
                    {
                        foreach (string rval in new[] { string.Empty, "foo", null! })
                        {
                            cases.Add(new DataCase(node, 0, -1, rval, range, (n, _, _, r) =>
                            {
                                string value = (append ? n.Data : string.Empty) + (r ?? n.Data);
                                if (attr == "textContent")
                                {
                                    n.SetTextContent(value);
                                }
                                else
                                {
                                    n.SetData(value);
                                }
                            }));
                        }
                    }
                }
            }
        }

        // count -1 and a null rval stand for "whole data" and "the node's own value": resolved here per case.
        var failures = new List<string>();
        foreach (DataCase c in cases)
        {
            try
            {
                var fx = new WptRangeFixture();
                MutableNode node = fx.Nd(c.Node);
                var (r, s, e) = Setup(fx, c.Range[0], c.Range[1], c.Range[2], c.Range[3]);
                int length = node.Data.Length;
                c.Call(node, 0, length, c.Data);
                Pt es = Adjust(s, node, 0, length, 0);
                Pt ee = Adjust(e, node, 0, length, 0);
                // the data length of the new value matters only for points past the end, which "replace data" over the whole data cannot have
                AssertRange(r, es, ee, "dataChange");
            }
            catch (Xunit.Sdk.XunitException ex)
            {
                failures.Add(c.Node + " " + string.Join("/", c.Range) + ": " + ex.Message);
            }
        }

        s_counts["dataChange"] = cases.Count;
        Assert.True(failures.Count == 0, failures.Count + " of " + cases.Count + " failed:\n" + string.Join("\n", failures.Take(10)));
        Assert.True(cases.Count > 700);
    }

    // ---- Range-mutations-splitText ----

    private static Pt SplitExpected(MutableNode oldNode, MutableNode newNode, int offset, int originalLength, Pt p)
    {
        // "replace data" first, then the insertion of the new node, then the split's own steps, as the page orders them.
        int originalOffset = p.O;
        MutableNode container = p.N;
        int o = p.O;
        if (container == oldNode && o > offset && o <= originalLength)
        {
            o = offset;
        }

        if (container == oldNode.Parent && o > 1 + WptRangeFixture.IndexOf(oldNode))
        {
            o++;
        }

        if (!oldNode.Parent.IsNull)
        {
            if (p.N == oldNode && originalOffset > offset)
            {
                container = newNode;
                o = originalOffset - offset;
            }

            if (container == oldNode.Parent && o == 1 + WptRangeFixture.IndexOf(oldNode))
            {
                o++;
            }
        }

        return new Pt(container, o);
    }

    [Fact]
    public void SplitText()
    {
        var failures = new List<string>();
        int run = 0;
        var rows = new List<(string Node, object Offset, object[] Range)>();
        foreach (string node in s_textNodes)
        {
            rows.Add((node, 376, [node, 0, node, 1]));
            rows.Add((node, 0, [node, 0, node, 0]));
            rows.Add((node, 1, [node, 1, node, 1]));
            rows.Add((node, Len(node), [node, Len(node), node, Len(node)]));
            rows.Add((node, 1, [node, 1, node, 3]));
            rows.Add((node, 2, [node, 1, node, 3]));
            rows.Add((node, 3, [node, 1, node, 3]));
        }

        rows.Add((P0Text, 1, ["paras[0]", 0, "paras[0]", 0]));
        rows.Add((P0Text, 1, ["paras[0]", 0, "paras[0]", 1]));
        rows.Add((P0Text, 1, ["paras[0]", 1, "paras[0]", 1]));
        rows.Add((P0Text, 1, [P0Text, 1, "paras[0]", 1]));
        rows.Add((P0Text, 2, [P0Text, 1, "paras[0]", 1]));
        rows.Add((P0Text, 3, [P0Text, 1, "paras[0]", 1]));
        rows.Add((P0Text, 1, ["paras[0]", 0, P0Text, 3]));
        rows.Add((P0Text, 2, ["paras[0]", 0, P0Text, 3]));
        rows.Add((P0Text, 3, ["paras[0]", 0, P0Text, 3]));
        foreach (var (nodeExpr, offsetV, range) in rows)
        {
            run++;
            try
            {
                var fx = new WptRangeFixture();
                MutableNode oldNode = fx.Nd(nodeExpr);
                int offset = fx.Num(offsetV);
                var (r, s, e) = Setup(fx, range[0], range[1], range[2], range[3]);
                int originalLength = oldNode.Data.Length;
                MutableNode newNode = default;
                bool threw = false;
                try
                {
                    newNode = oldNode.SplitText(offset);
                }
                catch (DomException)
                {
                    threw = true;
                }

                Pt es = s;
                Pt ee = e;
                if (!threw)
                {
                    es = SplitExpected(oldNode, newNode, offset, originalLength, s);
                    ee = SplitExpected(oldNode, newNode, offset, originalLength, e);
                }

                AssertRange(r, es, ee, "splitText");
            }
            catch (Xunit.Sdk.XunitException ex)
            {
                failures.Add(nodeExpr + " " + offsetV + " " + string.Join("/", range) + ": " + ex.Message);
            }
        }

        s_counts["splitText"] = run;
        Assert.True(failures.Count == 0, failures.Count + " of " + run + " failed:\n" + string.Join("\n", failures.Take(10)));
    }

    // ---- Range-mutations-normalize ----

    private static (MutableDocument D, MutableNode Parent) NormalizeTree()
    {
        var fx = new WptRangeFixture();
        MutableNode parent = fx.D.CreateElement("div");
        parent.AppendChild(fx.D.CreateElement("span"));
        foreach (string t in new[] { "A", "BB", "CCC", "DDDD" })
        {
            parent.AppendChild(fx.D.CreateTextNode(t));
        }

        parent.AppendChild(fx.D.CreateElement("span"));
        fx.Node("testDiv").AppendChild(parent);
        return (fx.D, parent);
    }

    private static MutableNode Kid(MutableNode p, int i)
    {
        MutableNode c = p.FirstChild;
        for (; i > 0; i--)
        {
            c = c.NextSibling;
        }

        return c;
    }

    private static void NormalizeTestNode(MutableNode p)
    {
        p.Normalize();
        Assert.Equal(3, WptRangeFixture.LengthOf(p));
        Assert.Equal("ABBCCCDDDD", Kid(p, 1).Data);
    }

    [Fact]
    public void Normalize_boundaries_span_multiple_merged_text_nodes()
    {
        (MutableDocument d, MutableNode p) = NormalizeTree();
        LiveRange r = d.LiveRanges.Register(new BoundaryPoint(Kid(p, 1), 0), new BoundaryPoint(Kid(p, 4), 4));
        NormalizeTestNode(p);
        Assert.True(r.StartNode == Kid(p, 1) && r.StartOffset == 0 && r.EndNode == Kid(p, 1) && r.EndOffset == 10);
    }

    [Fact]
    public void Normalize_collapsed_into_one_merged_text_node()
    {
        (MutableDocument d, MutableNode p) = NormalizeTree();
        LiveRange r = d.LiveRanges.Register(new BoundaryPoint(Kid(p, 3), 2));
        NormalizeTestNode(p);
        Assert.True(r.StartNode == Kid(p, 1) && r.StartOffset == 5 && r.EndNode == Kid(p, 1) && r.EndOffset == 5);
    }

    [Fact]
    public void Normalize_boundaries_are_indices_to_merged_nodes()
    {
        (MutableDocument d, MutableNode p) = NormalizeTree();
        LiveRange r = d.LiveRanges.Register(new BoundaryPoint(p, 3), new BoundaryPoint(p, 4));
        NormalizeTestNode(p);
        Assert.True(r.StartNode == Kid(p, 1) && r.StartOffset == 3 && r.EndNode == Kid(p, 1) && r.EndOffset == 6);
    }

    [Fact]
    public void Normalize_text_nodes_merged_before_and_after_the_points()
    {
        (MutableDocument d, MutableNode p) = NormalizeTree();
        LiveRange r1 = d.LiveRanges.Register(new BoundaryPoint(p, 0));
        LiveRange r2 = d.LiveRanges.Register(new BoundaryPoint(p, 5));
        NormalizeTestNode(p);
        Assert.True(r1.StartNode == p && r1.StartOffset == 0 && r1.EndNode == p && r1.EndOffset == 0);
        Assert.True(r2.StartNode == p && r2.StartOffset == 2 && r2.EndNode == p && r2.EndOffset == 2);
    }

    // ---- Range-adopt-test, the part that is DOM-level inside one document ----

    [Fact]
    public void Removing_the_only_element_in_the_range_collapses_it()
    {
        var fx = new WptRangeFixture();
        MutableNode container = fx.D.CreateElement("container");
        MutableNode element = fx.D.CreateElement("element");
        container.AppendChild(element);
        // selectNode(element): (container, 0) to (container, 1)
        LiveRange r = fx.D.LiveRanges.Register(new BoundaryPoint(container, 0), new BoundaryPoint(container, 1));
        container.RemoveChild(container.FirstChild);
        Assert.Equal(0, r.EndOffset);
    }

    [Fact]
    public void Nesting_the_range_container_in_an_outer_element_leaves_the_range_alone()
    {
        var fx = new WptRangeFixture();
        MutableNode container = fx.D.CreateElement("container");
        container.AppendChild(fx.D.CreateElement("element"));
        LiveRange r = fx.D.LiveRanges.Register(new BoundaryPoint(container, 0), new BoundaryPoint(container, 1));
        fx.D.CreateElement("outer").AppendChild(container);
        Assert.Equal(1, r.EndOffset);
        container.RemoveChild(container.FirstChild);
        Assert.Equal(0, r.EndOffset);
    }

    // ---- NodeIterator-removal ----

    // A test-side NodeIterator over a registered record: createNodeIterator(root) with every node shown and no filter (DOM 6.1 "traverse").
    private sealed class TestIterator
    {
        public readonly LiveNodeIterator Record;

        public TestIterator(MutableDocument d, MutableNode root) => Record = d.LiveRanges.RegisterIterator(root, root, true);

        public MutableNode NextNode() => Traverse(next: true);

        public MutableNode PreviousNode() => Traverse(next: false);

        private MutableNode Traverse(bool next)
        {
            MutableNode node = Record.Reference;
            bool before = Record.PointerBeforeReference;
            if (next)
            {
                if (!before)
                {
                    node = Following(node, Record.RootNode);
                    if (node.IsNull)
                    {
                        return default;
                    }
                }
                else
                {
                    before = false;
                }
            }
            else
            {
                if (before)
                {
                    node = Preceding(node, Record.RootNode);
                    if (node.IsNull)
                    {
                        return default;
                    }
                }
                else
                {
                    before = true;
                }
            }

            Record.Set(node, before);
            return node;
        }
    }

    internal static MutableNode Following(MutableNode node, MutableNode root)
    {
        if (!node.FirstChild.IsNull)
        {
            return node.FirstChild;
        }

        for (MutableNode x = node; !x.IsNull && x != root; x = x.Parent)
        {
            if (!x.NextSibling.IsNull)
            {
                return x.NextSibling;
            }
        }

        return default;
    }

    internal static MutableNode Preceding(MutableNode node, MutableNode root)
    {
        if (node == root)
        {
            return default;
        }

        MutableNode prev = node.PreviousSibling;
        if (prev.IsNull)
        {
            return node.Parent;
        }

        while (!prev.LastChild.IsNull)
        {
            prev = prev.LastChild;
        }

        return prev;
    }

    private static MutableNode PreviousNodeOf(MutableNode node)
    {
        if (!node.PreviousSibling.IsNull)
        {
            MutableNode n = node.PreviousSibling;
            while (!n.LastChild.IsNull)
            {
                n = n.LastChild;
            }

            return n;
        }

        return node.Parent;
    }

    private static MutableNode NextNodeDescendants(MutableNode node)
    {
        while (!node.IsNull && node.NextSibling.IsNull)
        {
            node = node.Parent;
        }

        return node.IsNull ? default : node.NextSibling;
    }

    private static bool IsInclusiveAncestor(MutableNode ancestor, MutableNode descendant) => ancestor == descendant || WptRangeFixture.IsDescendant(descendant, ancestor);

    private static readonly string[] s_testNodes =
    [
        "paras[0]", "paras[0].firstChild", "paras[1].firstChild", "paras[5].firstChild", "foreignPara1", "foreignPara1.firstChild", "detachedPara1", "detachedPara1.firstChild",
        "document", "detachedDiv", "foreignPara2", "xmlElement", "detachedTextNode", "foreignTextNode", "comment", "detachedComment", "docfrag", "doctype",
        "paras[1]", "detachedPara2", "detachedPara2.firstChild", "testDiv", "detachedXmlElement", "detachedForeignTextNode", "xmlTextNode", "detachedXmlTextNode",
        "xmlComment", "foreignComment", "detachedForeignComment", "detachedXmlComment", "foreignDocfrag", "xmlDocfrag",
    ];

    [Fact]
    public void NodeIterator_removal_updates_every_iterator_as_the_page_expects()
    {
        var failures = new List<string>();
        int removedNodes = 0;
        int iteratorsChecked = 0;
        foreach (string nodeExpr in s_testNodes)
        {
            var fx = new WptRangeFixture();
            MutableNode node = fx.Nd(nodeExpr);
            if (node.Parent.IsNull)
            {
                continue;
            }

            removedNodes++;
            var iters = new List<TestIterator>();
            var descs = new List<string>();
            var expectedRef = new List<MutableNode>();
            var expectedPtr = new List<bool>();
            foreach (string rootExpr in s_testNodes)
            {
                MutableNode root = fx.Nd(rootExpr);
                for (int k = 0; ; k++)
                {
                    var it = new TestIterator(fx.D, root);
                    for (int l = 0; l < k; l++)
                    {
                        it.NextNode();
                    }

                    if (k > 0 && it.Record.Reference == iters[^1].Record.Reference && it.Record.PointerBeforeReference == iters[^1].Record.PointerBeforeReference)
                    {
                        it.Record.Unregister();
                        break;
                    }

                    iters.Add(it);
                    descs.Add("createNodeIterator(" + rootExpr + ") advanced " + k + " times");
                    expectedRef.Add(it.Record.Reference);
                    expectedPtr.Add(it.Record.PointerBeforeReference);
                    int idx = iters.Count - 1;
                    if (IsInclusiveAncestor(node, root) || !IsInclusiveAncestor(node, it.Record.Reference))
                    {
                        continue;
                    }

                    if (!it.Record.PointerBeforeReference)
                    {
                        expectedRef[idx] = PreviousNodeOf(node);
                        continue;
                    }

                    MutableNode next = NextNodeDescendants(node);
                    if (!next.IsNull)
                    {
                        expectedRef[idx] = next;
                        continue;
                    }

                    expectedRef[idx] = PreviousNodeOf(node);
                    expectedPtr[idx] = false;
                }
            }

            MutableNode oldParent = node.Parent;
            MutableNode oldSibling = node.NextSibling;
            oldParent.RemoveChild(node);
            for (int j = 0; j < iters.Count; j++)
            {
                iteratorsChecked++;
                if (iters[j].Record.Reference != expectedRef[j])
                {
                    failures.Add("removing " + nodeExpr + ": .referenceNode of " + descs[j]);
                }

                if (iters[j].Record.PointerBeforeReference != expectedPtr[j])
                {
                    failures.Add("removing " + nodeExpr + ": .pointerBeforeReferenceNode of " + descs[j]);
                }
            }

            oldParent.InsertBefore(node, oldSibling);
        }

        Assert.True(failures.Count == 0, failures.Count + " failed:\n" + string.Join("\n", failures.Take(10)));
        Assert.True(removedNodes >= 20 && iteratorsChecked > 500, removedNodes + " nodes, " + iteratorsChecked + " iterators");
    }

    private static (MutableDocument D, Dictionary<string, MutableNode> N, MutableNode Root) ScratchTree(string structure)
    {
        var fx = new WptRangeFixture();
        var nodes = new Dictionary<string, MutableNode>();
        int i = 0;
        MutableNode Parse(MutableNode parent)
        {
            int start = i;
            while (i < structure.Length && char.IsLetterOrDigit(structure[i]))
            {
                i++;
            }

            MutableNode el = fx.D.CreateElement(structure[start..i]);
            nodes[structure[start..i]] = el;
            if (!parent.IsNull)
            {
                parent.AppendChild(el);
            }

            if (i < structure.Length && structure[i] == '[')
            {
                i++;
                while (structure[i] != ']')
                {
                    Parse(el);
                    if (structure[i] == ',')
                    {
                        i++;
                    }
                }

                i++;
            }

            return el;
        }

        MutableNode root = Parse(default);
        fx.Node("testDiv").AppendChild(root);
        return (fx.D, nodes, root);
    }

    [Fact]
    public void NodeIterator_removal_pointer_before_reference_with_a_following_node_in_root()
    {
        (MutableDocument d, Dictionary<string, MutableNode> n, MutableNode root) = ScratchTree("root[a[a1],b[b1],c]");
        var iter = new TestIterator(d, root);
        for (int i = 0; i < 5; i++)
        {
            iter.NextNode();
        }

        Assert.True(iter.Record.Reference == n["b1"] && !iter.Record.PointerBeforeReference);
        iter.PreviousNode();
        Assert.True(iter.Record.Reference == n["b1"] && iter.Record.PointerBeforeReference);
        n["b"].Remove();
        Assert.True(iter.Record.Reference == n["c"]);
        Assert.True(iter.Record.PointerBeforeReference);
    }

    [Fact]
    public void NodeIterator_removal_pointer_before_reference_with_no_following_node_in_root()
    {
        (MutableDocument d, Dictionary<string, MutableNode> n, MutableNode root) = ScratchTree("root[a[a1],b[b1]]");
        var iter = new TestIterator(d, root);
        for (int i = 0; i < 5; i++)
        {
            iter.NextNode();
        }

        iter.PreviousNode();
        Assert.True(iter.Record.Reference == n["b1"] && iter.Record.PointerBeforeReference);
        n["b"].Remove();
        Assert.True(iter.Record.Reference == n["a1"]);
        Assert.False(iter.Record.PointerBeforeReference);
    }
}
