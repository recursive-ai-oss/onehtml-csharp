using System;
using System.Collections.Generic;
using System.Text;
using RecursiveAI.OneHtml.Dom;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Mutation;

/// <summary>
/// A commit that changed only character data and attribute values makes its snapshot from the earlier one. The result must equal a snapshot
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
