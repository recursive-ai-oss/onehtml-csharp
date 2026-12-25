using System;
using System.Collections.Generic;
using System.Text;
using RecursiveAI.OneHtml.Dom;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Mutation;

/// <summary>
/// A commit that changed only character data and attributes makes its snapshot from the earlier one. The result must equal a snapshot
/// built whole from the working tree, column by column, after any mix of edits.
/// </summary>
public class PatchedSnapshotTests
{
    [Fact]
    public void Random_edits_give_snapshots_equal_to_whole_builds_and_value_edits_are_patched()
    {
        int patched = 0, spliced = 0, whole = 0;
        for (int seed = 0; seed < 40; seed++)
        {
            var r = new Random(seed);
            var html = new StringBuilder("<!DOCTYPE html><html><body><ul id=l>");
            for (int i = 0; i < 30; i++)
            {
                html.Append("<li class='item a").Append(i % 3).Append("' title=t").Append(i).Append("><a href=/p/").Append(i).Append(">Entry ").Append(i).Append("</a> tail<!--c").Append(i).Append("--></li>");
            }

            MutableDocument doc = MutableDocument.Parse(html.Append("</ul></body></html>").ToString());
            WorkingSnapshot prev = doc.Snapshot();
            _ = prev.Document.GetElementById("l");
            _ = prev.Document.Index.Siblings;
            int p0 = 0, s0 = 0, b0 = 0;
            for (int step = 0; step < 60; step++)
            {
                MutableNode ul = doc.GetElementById("l");
                var rows = new List<MutableNode>();
                for (MutableNode c = ul.FirstChild; !c.IsNull; c = c.NextSibling)
                {
                    rows.Add(c);
                }

                // One row added or removed alone, the way a list changes most often, takes the splice; the mixed batches take the whole build.
                if (r.Next(5) < 2 && rows.Count > 4)
                {
                    MutableNode at = rows[r.Next(rows.Count)];
                    switch (r.Next(4))
                    {
                        case 0:
                            at.Remove();
                            break;
                        case 1:
                            ul.AppendChild(NewRow(doc, step));
                            break;
                        case 2:
                            ul.InsertBefore(NewRow(doc, step), ul.FirstChild);
                            break;
                        default:
                            at.Parent.InsertBefore(NewRow(doc, step), at);
                            break;
                    }

                    rows.Clear();
                }

                int edits = rows.Count == 0 ? 0 : 1 + r.Next(3);
                for (int e = 0; e < edits && rows.Count > 2; e++)
                {
                    MutableNode row = rows[r.Next(rows.Count)];
                    switch (r.Next(12))
                    {
                        case 0:
                        case 1:
                        case 2:
                            row.FirstChild.FirstChild.SetData("Entry " + step + "-" + new string('x', r.Next(40)));
                            break;
                        case 3:
                            row.ToggleClass("sel");
                            break;
                        case 4:
                            row.SetAttribute("title", "v" + step);
                            break;
                        case 5:
                            row.FirstChild.SetAttribute("href", "/q/" + step);
                            break;
                        case 6:
                            row.SetAttribute("data-new" + r.Next(3), "1");
                            break;
                        case 7:
                            row.RemoveAttribute("title");
                            break;
                        case 8:
                            row.LastChild.SetData("c" + step);
                            break;
                        case 9:
                            row.SetAttribute("style", "height:" + step + "px");
                            break;
                        case 10:
                            if (r.Next(3) == 0)
                            {
                                MutableNode n = doc.CreateElement("li");
                                MutableNode a = doc.CreateElement("a");
                                a.SetAttribute("href", "/n/" + step);
                                a.AppendChild(doc.CreateTextNode("new" + step));
                                n.AppendChild(a);
                                n.AppendChild(doc.CreateComment("c"));
                                ul.InsertBefore(n, row);
                            }
                            else if (r.Next(2) == 0)
                            {
                                row.Remove();
                            }

                            break;
                        default:
                            row.FirstChild.FirstChild.SetData("Entry " + step);
                            row.FirstChild.FirstChild.SetData("Entry " + (step + 1));
                            break;
                    }
                }

                DocumentCommit commit = doc.Commit();
                if (commit.IsEmpty)
                {
                    continue;
                }

                WorkingSnapshot got = commit.Snapshot;
                WorkingSnapshot want = doc.BuildWholeSnapshot();
                AssertEqual(want, got);

                patched += doc.SnapshotsPatched - p0;
                spliced += doc.SnapshotsSpliced - s0;
                whole += doc.SnapshotsBuilt - b0;
                p0 = doc.SnapshotsPatched;
                s0 = doc.SnapshotsSpliced;
                b0 = doc.SnapshotsBuilt;
                prev = got;
                _ = prev.Document.Index.Siblings;
            }
        }

        Assert.True(patched > 200, "patched " + patched + ", spliced " + spliced + ", whole " + whole);
        Assert.True(spliced > 30, "patched " + patched + ", spliced " + spliced + ", whole " + whole);
        Assert.True(whole > 20, "patched " + patched + ", spliced " + spliced + ", whole " + whole);
    }

    [Fact]
    public void A_commit_that_only_adds_or_removes_attributes_builds_no_new_document()
    {
        var def = new CustomElementTests.Def("x-a");
        foreach (bool custom in new[] { false, true })
        {
            MutableDocument doc = MutableDocument.Parse("<!DOCTYPE html><body><ul id=l><li class=a>one<li>two</ul><x-a></x-a>");
            if (custom)
            {
                doc.CustomElements.Define(def);
            }

            // The parsed document is version 0, which nothing is patched from: the first commit builds the snapshot to start with.
            doc.GetElementById("l").SetAttribute("data-start", "0");
            _ = doc.Commit().Snapshot;
            MutableNode li = doc.GetElementById("l").LastChild;
            int built = doc.SnapshotsBuilt, patched = doc.SnapshotsPatched;
            Check(doc, () => li.SetAttribute("data-x", "1"));
            Check(doc, () => li.ToggleClass("sel"));
            Check(doc, () => doc.GetElementById("l").RemoveAttribute("data-absent"), empty: true);
            Check(doc, () => li.RemoveAttribute("data-x"));
            Check(doc, () => li.SetAttribute("style", "color: red"));
            Assert.Equal(built, doc.SnapshotsBuilt);
            Assert.Equal(patched + 4, doc.SnapshotsPatched);
        }

        static void Check(MutableDocument doc, Action edit, bool empty = false)
        {
            edit();
            DocumentCommit commit = doc.Commit();
            Assert.Equal(empty, commit.IsEmpty);
            if (!empty)
            {
                WorkingSnapshot got = commit.Snapshot;
                AssertEqual(doc.BuildWholeSnapshot(), got);
            }
        }
    }

    [Fact]
    public void Random_attribute_and_custom_element_edits_give_snapshots_equal_to_whole_builds()
    {
        int patched = 0, whole = 0;
        string[] names = ["id", "class", "style", "title", "data-a", "data-b", "is", "slot"];
        for (int seed = 0; seed < 40; seed++)
        {
            var r = new Random(seed);
            MutableDocument doc = MutableDocument.Parse("<!DOCTYPE html><body><ul id=l><li class=a>one<x-a id=a1>x</x-a><li><x-b></x-b></ul>"
                + "<template><p class=t>in</p></template><svg><a xlink:href=#x xml:lang=en><g></g></a></svg><p></p><button is=x-btn>b</button>");
            var internals = new List<ElementInternals>();
            var def = new CustomElementTests.Def("x-a");
            def.OnConstruct = e => internals.Add(doc.CustomElements.AttachInternals(e));
            if (seed % 2 == 0)
            {
                doc.CustomElements.Define(def);
                doc.Commit();
            }

            WorkingSnapshot prev = doc.Snapshot();
            int p0 = doc.SnapshotsPatched, b0 = doc.SnapshotsBuilt;
            for (int step = 0; step < 60; step++)
            {
                var elements = new List<MutableNode>();
                Collect(doc.Root, elements);
                for (int e = 1 + r.Next(3); e > 0; e--)
                {
                    MutableNode at = elements[r.Next(elements.Count)];
                    string name = names[r.Next(names.Length)];
                    switch (r.Next(12))
                    {
                        case < 5:
                            at.SetAttribute(name, name == "id" && at.GetAttribute("id") == "l" ? "l" : "v" + r.Next(3));
                            break;
                        case < 8:
                            if (at.GetAttribute("id") != "l")
                            {
                                at.RemoveAttribute(name);
                            }

                            break;
                        case 8:
                            if (internals.Count > 0)
                            {
                                internals[r.Next(internals.Count)].States.Add("s" + r.Next(2));
                            }

                            break;
                        case 9:
                            if (internals.Count > 0)
                            {
                                internals[r.Next(internals.Count)].States.Clear();
                            }

                            break;
                        case 10:
                            if (step == 30 && seed % 2 == 1)
                            {
                                doc.CustomElements.Define(def);
                            }
                            else
                            {
                                at.RemoveAttribute("xlink:href");
                            }

                            break;
                        default:
                            at.SetAttribute("data-c" + r.Next(4), "z");
                            break;
                    }
                }

                DocumentCommit commit = doc.Commit();
                if (commit.IsEmpty)
                {
                    continue;
                }

                WorkingSnapshot got = commit.Snapshot;
                WorkingSnapshot want = doc.BuildWholeSnapshot();
                AssertEqual(want, got);
                for (int i = 0; i < want.Document.NodeCount; i++)
                {
                    CustomElementFacts? w = want.Document.CustomFacts, g = got.Document.CustomFacts;
                    Assert.Equal(w?.IsUndefined(i), g?.IsUndefined(i));
                    Assert.Equal(w?.IsFormAssociated(i), g?.IsFormAssociated(i));
                    Assert.Equal(w?.IsValueOf(i), g?.IsValueOf(i));
                    Assert.Equal(w?.HasState(i, "s0"), g?.HasState(i, "s0"));
                    Assert.Equal(w?.HasState(i, "s1"), g?.HasState(i, "s1"));
                }

                prev = got;
            }

            patched += doc.SnapshotsPatched - p0;
            whole += doc.SnapshotsBuilt - b0;
        }

        Assert.True(patched > 1500, "patched " + patched + ", whole " + whole);

        static void Collect(MutableNode node, List<MutableNode> into)
        {
            for (MutableNode c = node.FirstChild; !c.IsNull; c = c.NextSibling)
            {
                if (c.Kind == NodeKind.Element)
                {
                    into.Add(c);
                    Collect(c, into);
                    if (c.LocalName == "template")
                    {
                        Collect(c.TemplateContent, into);
                    }
                }
            }
        }
    }

    // A page of components: shadow trees, custom elements and slots. Attributes, texts and single subtrees come and go.
    [Fact]
    public void Random_edits_on_pages_with_shadow_trees_give_snapshots_equal_to_whole_builds()
    {
        int patched = 0, spliced = 0, whole = 0;
        string[] names = ["tabindex", "title", "datetime", "class", "slot", "name", "part", "data-a"];
        for (int seed = 0; seed < 60; seed++)
        {
            var r = new Random(seed);
            MutableDocument doc = MutableDocument.Parse("<!DOCTYPE html><body><ul id=l><li>one<li>two</ul><x-card id=c><b slot=h>Head</b><i>body</i><time>t</time></x-card><x-card><p>x</p></x-card>"
                + "<div id=host><span>s</span></div><template><div>in</div></template>");
            var internals = new List<ElementInternals>();
            var def = new CustomElementTests.Def("x-card");
            def.OnConstruct = e =>
            {
                internals.Add(doc.CustomElements.AttachInternals(e));
                e.AttachShadow(new ShadowRootInit(ShadowRootMode.Open)).SetInnerHtml("<header><slot name=h></slot></header><div><slot></slot><x-chip></x-chip></div>");
            };
            doc.CustomElements.Define(def);
            MutableNode host = doc.GetElementById("host").AttachShadow(new ShadowRootInit(ShadowRootMode.Closed));
            host.SetInnerHtml("<em>e</em><slot></slot>");
            doc.Commit();
            WorkingSnapshot prev = doc.Snapshot();
            int p0 = doc.SnapshotsPatched, s0 = doc.SnapshotsSpliced, b0 = doc.SnapshotsBuilt;
            for (int step = 0; step < 60; step++)
            {
                var elements = new List<MutableNode>();
                var texts = new List<MutableNode>();
                var roots = new List<MutableNode>();
                Walk(doc.Root, elements, texts, roots);
                MutableNode at = elements[r.Next(elements.Count)];
                string name = names[r.Next(names.Length)];
                bool keep = at.LocalName is "html" or "head" or "body" || at.GetAttribute("id") is "l" or "host" or "c";
                switch (r.Next(10))
                {
                    case 0:
                    case 1:
                        at.SetAttribute(name, r.Next(2) == 0 ? "h" : "v" + step);
                        break;
                    case 2:
                        at.RemoveAttribute(name);
                        break;
                    case 3:
                        if (texts.Count > 0)
                        {
                            texts[r.Next(texts.Count)].SetData("s" + step);
                        }

                        break;
                    case 4:
                        if (!keep)
                        {
                            at.Remove();
                        }

                        break;
                    case 5:
                        MutableNode made = doc.CreateElement(r.Next(3) == 0 ? "slot" : "u");
                        made.SetAttribute("title", "n");
                        made.AppendChild(doc.CreateTextNode("new"));
                        if (r.Next(2) == 0 || at.FirstChild.IsNull)
                        {
                            at.AppendChild(made);
                        }
                        else
                        {
                            at.InsertBefore(made, at.FirstChild);
                        }

                        break;
                    case 6:
                        roots[r.Next(roots.Count)].SetReferenceTarget(r.Next(3) == 0 ? null : "r" + r.Next(2));
                        break;
                    case 7:
                        if (internals.Count > 0)
                        {
                            internals[r.Next(internals.Count)].States.Add("s" + r.Next(2));
                        }

                        break;
                    case 8:
                        MutableNode template = elements.Find(e => e.LocalName == "template");
                        if (!template.IsNull)
                        {
                            template.TemplateContent.FirstChild.SetAttribute(name, "t" + step);
                        }

                        break;
                    default:
                        at.SetAttribute("tabindex", "0");
                        break;
                }

                DocumentCommit commit = doc.Commit();
                if (commit.IsEmpty)
                {
                    continue;
                }

                WorkingSnapshot got = commit.Snapshot;
                WorkingSnapshot want = doc.BuildWholeSnapshot();
                AssertEqual(want, got);
                AssertShadowEqual(want.Document, got.Document);
                prev = got;
                _ = prev.Document.Shadow;
            }

            patched += doc.SnapshotsPatched - p0;
            spliced += doc.SnapshotsSpliced - s0;
            whole += doc.SnapshotsBuilt - b0;
        }

        Assert.True(patched > 1000 && spliced > 100, "patched " + patched + ", spliced " + spliced + ", whole " + whole);

        static void Walk(MutableNode node, List<MutableNode> elements, List<MutableNode> texts, List<MutableNode> roots)
        {
            for (MutableNode c = node.FirstChild; !c.IsNull; c = c.NextSibling)
            {
                if (c.Kind == NodeKind.Text)
                {
                    texts.Add(c);
                }

                if (c.Kind != NodeKind.Element)
                {
                    continue;
                }

                elements.Add(c);
                if (!c.ShadowRoot.IsNull)
                {
                    roots.Add(c.ShadowRoot);
                    Walk(c.ShadowRoot, elements, texts, roots);
                }

                Walk(c, elements, texts, roots);
            }
        }
    }

    private static void AssertShadowEqual(Document want, Document got)
    {
        for (int i = 0; i < want.NodeCount; i++)
        {
            Assert.Equal(want.Shadow.AssignedSlot(i), got.Shadow.AssignedSlot(i));
            Assert.Equal(want.Arena.RefTargetOf(i), got.Arena.RefTargetOf(i));
            Assert.Equal(want.CustomFacts?.IsUndefined(i), got.CustomFacts?.IsUndefined(i));
            Assert.Equal(want.CustomFacts?.HasState(i, "s0"), got.CustomFacts?.HasState(i, "s0"));
        }
    }

    // Template contents are part of a snapshot, though no change set lists what happens in them: they are not in the document tree.
    [Theory]
    [InlineData("attribute")]
    [InlineData("value")]
    [InlineData("text")]
    [InlineData("insert")]
    [InlineData("remove")]
    [InlineData("nested")]
    public void A_change_inside_template_contents_reaches_the_next_snapshot(string change)
    {
        foreach (bool more in new[] { false, true })
        {
            MutableDocument doc = MutableDocument.Parse("<!DOCTYPE html><body><ul id=l><li>one</ul><template><p class=a>in<b></b></p><template><i>deep</i></template></template>");
            MutableNode ul = doc.GetElementById("l");
            ul.SetAttribute("data-start", "0");
            doc.Commit();
            _ = doc.Snapshot();
            MutableNode p = ul.NextSibling.TemplateContent.FirstChild;
            switch (change)
            {
                case "attribute":
                    p.SetAttribute("data-x", "1");
                    break;
                case "value":
                    p.SetAttribute("class", "b");
                    break;
                case "text":
                    p.FirstChild.SetData("changed");
                    break;
                case "insert":
                    p.AppendChild(doc.CreateElement("em"));
                    break;
                case "remove":
                    p.LastChild.Remove();
                    break;
                default:
                    p.NextSibling.TemplateContent.FirstChild.FirstChild.SetData("deeper");
                    break;
            }

            if (more)
            {
                ul.FirstChild.FirstChild.SetData("two");
            }

            WorkingSnapshot got = doc.Commit().Snapshot;
            AssertEqual(doc.BuildWholeSnapshot(), got);
        }
    }

    private static MutableNode NewRow(MutableDocument doc, int step)
    {
        MutableNode n = doc.CreateElement("li");
        n.SetAttribute("class", "item");
        MutableNode a = doc.CreateElement("a");
        a.SetAttribute("href", "/n/" + step);
        a.AppendChild(doc.CreateTextNode("new" + step));
        n.AppendChild(a);
        n.AppendChild(doc.CreateComment("c"));
        return n;
    }

    private static void AssertEqual(WorkingSnapshot want, WorkingSnapshot got)
    {
        Arena w = want.Document.Arena, g = got.Document.Arena;
        Assert.Equal(w.Count, g.Count);
        Assert.Equal(w.AttrTotal, g.AttrTotal);
        for (int i = 0; i < w.Count; i++)
        {
            Assert.True(w.Kind[i] == g.Kind[i] && w.Ns[i] == g.Ns[i] && w.Flags[i] == g.Flags[i] && w.Name[i] == g.Name[i] && w.Parent[i] == g.Parent[i]
                && w.First[i] == g.First[i] && w.Last[i] == g.Last[i] && w.Next[i] == g.Next[i] && w.Prev[i] == g.Prev[i] && w.Aux[i] == g.Aux[i]
                && w.AttrStart[i] == g.AttrStart[i] && w.AttrCount[i] == g.AttrCount[i], "node " + i);
            if ((w.Flags[i] & F.DataSide) != 0)
            {
                Assert.True(w.Side.AsSpan(w.DataOff[i], w.DataLen[i]).SequenceEqual(g.Side.AsSpan(g.DataOff[i], g.DataLen[i])), "data of node " + i);
            }
        }

        for (int a = 0; a < w.AttrTotal; a++)
        {
            Assert.True(w.AName[a] == g.AName[a] && w.AFlags[a] == g.AFlags[a], "attribute " + a);
            Assert.True(w.Side.AsSpan(w.AValOff[a], w.AValLen[a]).SequenceEqual(g.Side.AsSpan(g.AValOff[a], g.AValLen[a])), "value of attribute " + a);
        }

        Assert.Equal(want.Keys, got.Keys);
        Assert.Equal(want.SlotMap, got.SlotMap);
        Assert.Equal(want.Document.DocumentElementIndex, got.Document.DocumentElementIndex);
        Assert.Equal(want.Document.SerializeChildren(want.Document.Root), got.Document.SerializeChildren(got.Document.Root));
        Assert.Equal(want.Document.GetElementById("l").Index, got.Document.GetElementById("l").Index);
    }
}
