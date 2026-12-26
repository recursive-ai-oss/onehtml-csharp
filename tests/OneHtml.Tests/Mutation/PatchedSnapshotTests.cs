using System;
using System.Collections.Generic;
using System.Linq;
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

                // One row added or removed alone, the way a list changes most often, and batches that mix both with value edits take the splice.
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

                // The map between the two versions, made by runs, says what asking for one node after another says.
                int[] map = prev.MapTo(got);
                for (int i = 0; i < map.Length; i++)
                {
                    Assert.Equal(got.IndexOf(prev.KeyAt(i)), map[i]);
                }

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
        Assert.True(spliced > 300, "patched " + patched + ", spliced " + spliced + ", whole " + whole);
        Assert.True(whole == 40, "patched " + patched + ", spliced " + spliced + ", whole " + whole);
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

    [Fact]
    public void A_build_that_keeps_the_numbering_takes_the_equal_columns_from_the_snapshot_before()
    {
        MutableDocument doc = MutableDocument.Parse("<!DOCTYPE html><body><ul id=l><li id=a>one<b></b></li><li id=b>two<b></b></li></ul>");
        doc.GetElementById("l").SetAttribute("data-start", "0");
        Arena before = doc.Commit().Snapshot.Document.Arena;
        for (int step = 0; step < 4; step++)
        {
            // Two like elements change places: the numbering is as it was, the text beside one is not.
            MutableNode row = doc.GetElementById(step % 2 == 0 ? "a" : "b"), other = doc.GetElementById(step % 2 == 0 ? "b" : "a");
            MutableNode gone = row.LastChild;
            row.ReplaceChild(other.LastChild, gone);
            other.AppendChild(gone);
            row.FirstChild.SetData("text " + step);
            int built = doc.SnapshotsBuilt;
            WorkingSnapshot got = doc.Commit().Snapshot;
            Assert.Equal(built + 1, doc.SnapshotsBuilt);
            AssertEqual(doc.BuildWholeSnapshot(), got);
            Arena after = got.Document.Arena;
            Assert.Same(before.Parent, after.Parent);
            Assert.Same(before.Name, after.Name);
            Assert.Same(before.AValOff, after.AValOff);
            Assert.NotSame(before.DataOff, after.DataOff);
            before = after;
        }
    }

    [Fact]
    public void Added_attributes_are_written_after_the_rows_of_the_snapshot_before_which_stays_as_it_was()
    {
        var html = new StringBuilder("<!DOCTYPE html><body><ul id=l>");
        for (int i = 0; i < 100; i++)
        {
            html.Append("<li id=i").Append(i).Append(" class=c>").Append(i);
        }

        MutableDocument doc = MutableDocument.Parse(html.ToString());
        doc.GetElementById("l").SetAttribute("data-start", "0");
        WorkingSnapshot first = doc.Commit().Snapshot;
        string before = Attributes(first.Document);
        var kept = new List<(Document Document, string Attributes)>();
        var arrays = new HashSet<int[]>();
        for (int step = 0; step < 200; step++)
        {
            MutableNode li = doc.GetElementById("i" + (step * 7 % 100));
            if (step % 5 == 4)
            {
                li.RemoveAttribute("class");
            }
            else
            {
                li.SetAttribute("data-s" + (step % 3), "v" + step);
            }

            WorkingSnapshot got = doc.Commit().Snapshot;
            AssertEqual(doc.BuildWholeSnapshot(), got);
            arrays.Add(got.Document.Arena.AName);
            kept.Add((got.Document, Attributes(got.Document)));
        }

        Assert.True(arrays.Count < 40, arrays.Count + " sets of attribute columns for 200 snapshots");
        Assert.Equal(before, Attributes(first.Document));
        foreach ((Document document, string attributes) in kept)
        {
            Assert.Equal(attributes, Attributes(document));
        }

        static string Attributes(Document d)
        {
            var all = new StringBuilder();
            foreach (Node e in d.Root.QuerySelectorAll("*"))
            {
                all.Append(e.LocalName);
                foreach (var a in e.Attributes)
                {
                    all.Append('|').Append(a.LocalName).Append('=').Append(a.Value);
                }
            }

            return all.ToString();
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

    [Fact]
    public void Working_documents_of_one_source_never_write_into_each_others_snapshots()
    {
        // The first change after Create is built whole, where the names of the attributes come out equal to the source's.
        var source = Document.Parse("<!DOCTYPE html><body><p id=a class=b title=c>one</p><p data-x=1 data-y=2 data-z=3 data-n0=0 data-n1=1 data-n2=2 data-n3=3 data-n4=4 data-n5=5 data-n6=6 data-n7=7 data-n8=8 data-n9=9 data-n10=10 data-n11=11 data-n12=12 data-n13=13 data-n14=14 data-n15=15>two</p>");
        MutableDocument first = MutableDocument.Create(source), second = MutableDocument.Create(source);
        MutableDocument third = MutableDocument.Create(ChangeText(first).Document);
        WorkingSnapshot one = AddName(first, "data-first");
        ChangeText(second);
        ChangeText(third);
        AddName(second, "lang");
        AddName(third, "dir");

        Assert.Equal("1", one.Document.GetElementById("a").GetAttribute("data-first"));
        var names = new List<string>();
        foreach (var x in one.Document.GetElementById("a").Attributes)
        {
            names.Add(x.LocalName);
        }

        Assert.Equal(["id", "class", "title", "data-first"], names);
        Assert.Equal("<!DOCTYPE html><html><head></head><body><p id=\"a\" class=\"b\" title=\"c\">one</p><p data-x=\"1\" data-y=\"2\" data-z=\"3\" data-n0=\"0\" data-n1=\"1\" data-n2=\"2\" data-n3=\"3\" data-n4=\"4\" data-n5=\"5\" data-n6=\"6\" data-n7=\"7\" data-n8=\"8\" data-n9=\"9\" data-n10=\"10\" data-n11=\"11\" data-n12=\"12\" data-n13=\"13\" data-n14=\"14\" data-n15=\"15\">two</p></body></html>", source.SerializeChildren(source.Root));

        static WorkingSnapshot ChangeText(MutableDocument doc)
        {
            doc.GetElementById("a").FirstChild.SetData("uno");
            return doc.Commit().Snapshot;
        }

        static WorkingSnapshot AddName(MutableDocument doc, string name)
        {
            doc.GetElementById("a").SetAttribute(name, "1");
            return doc.Commit().Snapshot;
        }
    }

    [Theory]
    [InlineData("urn:b", "p:x", "1")]
    [InlineData("urn:b", "p:x", "2")]
    [InlineData("urn:a", "q:x", "1")]
    [InlineData("urn:a", "q:x", "2")]
    public void An_attribute_replaced_by_one_of_the_same_local_name_takes_its_namespace_and_prefix(string uri, string name, string value)
    {
        MutableDocument doc = MutableDocument.Parse("<!DOCTYPE html><body><ul id=l></ul>");
        MutableNode ul = doc.GetElementById("l");
        ul.SetAttributeNS("urn:a", "p:x", "1");
        doc.Commit();
        _ = doc.Snapshot();
        ul.RemoveAttributeNS("urn:a", "x");
        ul.SetAttributeNS(uri, name, value);
        WorkingSnapshot got = doc.Commit().Snapshot;

        var seen = new List<string>();
        foreach (var a in got.Document.GetElementById("l").Attributes)
        {
            seen.Add($"{a.NamespaceUri} {a.Prefix} {a.LocalName}={a.Value}");
        }

        Assert.Contains($"{uri} {name[..1]} x={value}", seen);
    }

    [Fact]
    public void A_text_node_put_in_anothers_place_is_patched_into_the_snapshot_before()
    {
        var html = new StringBuilder("<!DOCTYPE html><body><ul id=l>");
        for (int i = 0; i < 2000; i++)
        {
            html.Append("<li id=i").Append(i).Append("><b>x</b>tail<i>y</i></li>");
        }

        MutableDocument doc = MutableDocument.Parse(html.Append("</ul>").ToString());
        doc.GetElementById("l").SetAttribute("class", "a");
        doc.Commit();
        _ = doc.Snapshot();
        for (int round = 0; round < 6; round++)
        {
            // Only children, a first and a last child, and a text node between two elements, several in one commit.
            doc.GetElementById("i" + round).FirstChild.SetTextContent("a" + round);
            doc.GetElementById("i1000").LastChild.SetTextContent("b" + round);
            MutableNode row = doc.GetElementById("i1999");
            row.ReplaceChild(doc.CreateTextNode("c" + round), row.FirstChild.NextSibling);
            row.SetAttribute("title", "t" + round);
            int built = doc.SnapshotsBuilt, patched = doc.SnapshotsPatched;
            WorkingSnapshot got = doc.Commit().Snapshot;
            Assert.Equal(built, doc.SnapshotsBuilt);
            Assert.Equal(patched + 1, doc.SnapshotsPatched);
            AssertEqual(doc.BuildWholeSnapshot(), got);
        }

        doc.GetElementById("i7").FirstChild.SetTextContent("z");
        long before = GC.GetAllocatedBytesForCurrentThread();
        WorkingSnapshot next = doc.Commit().Snapshot;
        long bytes = GC.GetAllocatedBytesForCurrentThread() - before;

        // A data column or two, the keys and the slot map: under 24 bytes a node. A whole build takes much more here.
        Assert.True(bytes < 24 * next.Document.NodeCount, bytes + " bytes for " + next.Document.NodeCount + " nodes");
    }

    [Theory]
    [InlineData("two beside each other")]
    [InlineData("an element for the text")]
    [InlineData("text for an element")]
    [InlineData("elsewhere")]
    [InlineData("a comment")]
    public void Other_children_put_in_anothers_place_give_the_whole_builds_snapshot(string change)
    {
        MutableDocument doc = MutableDocument.Parse("<!DOCTYPE html><body><ul id=l><li>one<!--c-->two</li><li><b>x</b></li><li></li></ul>");
        MutableNode l = doc.GetElementById("l");
        l.SetAttribute("class", "a");
        doc.Commit();
        _ = doc.Snapshot();
        MutableNode first = l.FirstChild, second = first.NextSibling;
        switch (change)
        {
            case "two beside each other":
                first.LastChild.Remove();
                first.LastChild.Remove();
                first.AppendChild(doc.CreateTextNode("3"));
                first.AppendChild(doc.CreateTextNode("4"));
                break;
            case "an element for the text":
                first.ReplaceChild(doc.CreateElement("em"), first.FirstChild);
                break;
            case "text for an element":
                second.SetTextContent("t");
                break;
            case "elsewhere":
                first.FirstChild.Remove();
                second.AppendChild(doc.CreateTextNode("moved"));
                break;
            default:
                first.ReplaceChild(doc.CreateComment("d"), first.FirstChild);
                break;
        }

        WorkingSnapshot got = doc.Commit().Snapshot;
        AssertEqual(doc.BuildWholeSnapshot(), got);
    }

    [Fact]
    public void Many_subtrees_inserted_and_removed_at_once_are_spliced_into_the_snapshot_before()
    {
        int spliced = 0, commits = 0;
        for (int seed = 0; seed < 300; seed++)
        {
            var r = new Random(seed);
            MutableDocument doc = MutableDocument.Parse("<!DOCTYPE html><html><head></head><body><div id=a><p>one<b>two</b></p><p></p><ul><li>x</li><li>y<!--c--></li></ul></div><div>z</div></body></html>");
            MutableNode body = doc.GetElementById("a").Parent;
            WorkingSnapshot prev = doc.Snapshot();
            var detached = new List<MutableNode>();
            for (int step = 0; step < 25; step++)
            {
                var elements = new List<MutableNode>();
                var texts = new List<MutableNode>();
                var nodes = new List<MutableNode>();
                var walk = new Stack<MutableNode>();
                walk.Push(body);
                while (walk.Count > 0)
                {
                    MutableNode n = walk.Pop();
                    if (n.Kind == NodeKind.Element)
                    {
                        elements.Add(n);
                    }
                    else if (n.Kind == NodeKind.Text)
                    {
                        texts.Add(n);
                    }

                    for (MutableNode c = n.FirstChild; !c.IsNull; c = c.NextSibling)
                    {
                        nodes.Add(c);
                        walk.Push(c);
                    }
                }

                var gone = new HashSet<MutableNode>();
                int edits = 1 + r.Next(6);
                for (int e = 0; e < edits; e++)
                {
                    // A node taken out, or inside one that was, is left alone: putting it back would be a move.
                    bool Attached(MutableNode n)
                    {
                        for (; !n.IsNull; n = n.Parent)
                        {
                            if (gone.Contains(n))
                            {
                                return false;
                            }
                        }

                        return true;
                    }

                    MutableNode at = elements[r.Next(elements.Count)];
                    if (!Attached(at))
                    {
                        continue;
                    }

                    switch (r.Next(10))
                    {
                        case 0:
                            at.AppendChild(NewRow(doc, step));
                            break;
                        case 1:
                            at.InsertBefore(r.Next(2) == 0 ? doc.CreateTextNode("t" + step) : NewRow(doc, step), at.FirstChild);
                            break;
                        case 2:
                        case 3:
                            if (nodes.Count > 0 && nodes[r.Next(nodes.Count)] is var old && Attached(old) && old.LocalName is not ("body" or "head"))
                            {
                                MutableNode parent = old.Parent;
                                if (r.Next(3) == 0)
                                {
                                    parent.InsertBefore(r.Next(2) == 0 ? doc.CreateTextNode("r" + step) : NewRow(doc, step), old);
                                }

                                old.Remove();
                                gone.Add(old);
                                detached.Add(old);
                            }

                            break;
                        case 4:
                            at.SetAttribute("data-" + r.Next(3), "v" + step);
                            break;
                        case 5:
                            at.ToggleClass("on");
                            break;
                        case 6:
                            if (texts.Count > 0 && texts[r.Next(texts.Count)] is var text && Attached(text))
                            {
                                text.SetData("d" + step);
                            }

                            break;
                        case 7:
                            // Put back what an earlier commit took out, at times changed while it was out.
                            if (detached.Count > 0 && detached[r.Next(detached.Count)] is var back && back.Parent.IsNull && !gone.Contains(back))
                            {
                                if (back.Kind == NodeKind.Element)
                                {
                                    back.SetAttribute("data-back", "b" + step);
                                    if (r.Next(2) == 0 && !back.FirstChild.IsNull)
                                    {
                                        back.AppendChild(back.FirstChild);
                                    }
                                }

                                at.AppendChild(back);
                            }

                            break;
                        default:
                            MutableNode after = at.NextSibling;
                            if (at.LocalName is not ("body" or "head" or "html"))
                            {
                                at.Parent.InsertBefore(NewRow(doc, step), after);
                                at.Parent.InsertBefore(doc.CreateTextNode("s"), after);
                            }

                            break;
                    }
                }

                DocumentCommit commit = doc.Commit();
                // Now and then a snapshot is left unbuilt: the next is made from the one before it, over two commits or more.
                if (commit.IsEmpty || r.Next(3) == 0)
                {
                    continue;
                }

                int before = doc.SnapshotsSpliced;
                WorkingSnapshot got = commit.Snapshot;
                AssertEqual(doc.BuildWholeSnapshot(), got);
                int[] map = prev.MapTo(got);
                for (int i = 0; i < map.Length; i++)
                {
                    Assert.Equal(got.IndexOf(prev.KeyAt(i)), map[i]);
                }

                commits++;
                spliced += doc.SnapshotsSpliced - before;
                prev = got;
            }
        }

        Assert.True(spliced > commits / 2, spliced + " of " + commits);
    }

    [Fact]
    public void An_attribute_removed_and_set_again_takes_its_new_place()
    {
        foreach (int commits in new[] { 1, 2 })
        {
            MutableDocument doc = MutableDocument.Parse("<!DOCTYPE html><body><p>one</p>");
            MutableNode p = doc.GetElementById("none");
            doc.DocumentElement.LastChild.FirstChild.SetAttribute("class", "a");
            p = doc.DocumentElement.LastChild.FirstChild;
            p.SetAttribute("title", "t");
            _ = doc.Commit().Snapshot;
            p.RemoveAttribute("class");
            if (commits == 2)
            {
                doc.Commit();
            }

            p.SetAttribute("class", "a");
            DocumentCommit commit = doc.Commit();
            AssertEqual(doc.BuildWholeSnapshot(), commit.IsEmpty ? doc.Snapshot() : commit.Snapshot);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Changes_name_every_child_that_changed_place(bool oneCommit)
    {
        int moved = 0;
        for (int seed = 0; seed < 2000; seed++)
        {
            var r = new Random(seed);
            MutableDocument doc = MutableDocument.Parse("<!DOCTYPE html><body><ul></ul><ol></ol>");
            MutableNode body = doc.DocumentElement.LastChild, ul = body.FirstChild, ol = body.LastChild;
            var nodes = new List<MutableNode>();
            for (int i = 0; i < 8; i++)
            {
                MutableNode li = doc.CreateElement("li");
                (i < 6 ? ul : ol).AppendChild(li);
                nodes.Add(li);
            }

            doc.Commit();
            WorkingSnapshot earlier = doc.Snapshot();
            for (int commit = oneCommit ? 1 : 1 + r.Next(4); commit > 0; commit--)
            {
                for (int e = 1 + r.Next(oneCommit ? 6 : 3); e > 0; e--)
                {
                    MutableNode n = nodes[r.Next(nodes.Count)], parent = r.Next(4) == 0 ? ol : ul;
                    MutableNode reference = nodes[r.Next(nodes.Count)];
                    switch (r.Next(oneCommit ? 2 : 0, 6))
                    {
                        case 0:
                        case 2 when oneCommit && r.Next(3) == 0:
                            n.Remove();
                            break;
                        case 1:
                            // The list is taken out, changed while it is out, and put back.
                            ul.Remove();
                            doc.Commit();
                            if (!ul.FirstChild.IsNull)
                            {
                                ul.AppendChild(ul.FirstChild);
                            }

                            doc.Commit();
                            body.InsertBefore(ul, ol);
                            break;
                        case 2:
                            MutableNode added = doc.CreateElement("li");
                            parent.InsertBefore(added, parent.FirstChild);
                            nodes.Add(added);
                            break;
                        default:
                            if (reference != n && reference.Parent == parent)
                            {
                                parent.InsertBefore(n, reference);
                            }
                            else
                            {
                                parent.AppendChild(n);
                            }

                            break;
                    }
                }

                if (!oneCommit)
                {
                    doc.Commit();
                }
            }

            // One commit's own change set is made from what the transaction recorded, not from the earlier snapshot.
            DocumentChanges changes = oneCommit ? doc.Commit().Changes : doc.ChangesSince(earlier);
            var listed = new HashSet<MutableNode>();
            foreach (MovedNode m in changes.Moved)
            {
                listed.Add(m.Node);
            }

            moved += listed.Count;
            foreach (MutableNode parent in new[] { ul, ol })
            {
                int was = earlier.IndexOf(parent.Key), last = -1;
                for (MutableNode c = parent.FirstChild; !c.IsNull; c = c.NextSibling)
                {
                    int i = earlier.IndexOf(c.Key);
                    if (i >= 0 && earlier.Document.Arena.Parent[i] == was && !listed.Contains(c))
                    {
                        Assert.True(i > last, "seed " + seed);
                        last = i;
                    }
                }
            }
        }

        Assert.True(moved > 1000, "moved " + moved);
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
        // A patched snapshot may hold its attribute rows in another order, with rows no element has any more between them.
        Assert.Equal(w.AttrTotal - w.MovedAttributeRows, g.AttrTotal - g.MovedAttributeRows);
        for (int i = 0; i < w.Count; i++)
        {
            Assert.True(w.Kind[i] == g.Kind[i] && w.Ns[i] == g.Ns[i] && w.Flags[i] == g.Flags[i] && w.Name[i] == g.Name[i] && w.Parent[i] == g.Parent[i]
                && w.First[i] == g.First[i] && w.Last[i] == g.Last[i] && w.Next[i] == g.Next[i] && w.Prev[i] == g.Prev[i] && w.Aux[i] == g.Aux[i]
                && w.AttrCount[i] == g.AttrCount[i], "node " + i);
            for (int k = 0; w.Kind[i] == (byte)NodeKind.Element && k < w.AttrCount[i]; k++)
            {
                int a = w.AttrStart[i] + k, b = g.AttrStart[i] + k;
                Assert.True(b < g.AttrTotal && w.AName[a] == g.AName[b] && w.AFlags[a] == g.AFlags[b], "attribute " + k + " of node " + i);
                Assert.True(w.Side.AsSpan(w.AValOff[a], w.AValLen[a]).SequenceEqual(g.Side.AsSpan(g.AValOff[b], g.AValLen[b])), "value " + k + " of node " + i);
            }
            if ((w.Flags[i] & F.DataSide) != 0)
            {
                Assert.True(w.Side.AsSpan(w.DataOff[i], w.DataLen[i]).SequenceEqual(g.Side.AsSpan(g.DataOff[i], g.DataLen[i])), "data of node " + i);
            }
        }

        Assert.Equal(want.Keys, got.Keys);
        Assert.Equal(want.SlotMap, got.SlotMap);
        Assert.Equal(want.Document.DocumentElementIndex, got.Document.DocumentElementIndex);
        Assert.Equal(want.Document.SerializeChildren(want.Document.Root), got.Document.SerializeChildren(got.Document.Root));
        Assert.Equal(want.Document.GetElementById("l").Index, got.Document.GetElementById("l").Index);
    }
}
