using System;
using System.Collections.Generic;
using System.Text;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Mutation;

/// <summary>A snapshot that follows a commit that changed no id and no structure reuses the earlier table of ids; every other commit builds a new one. Lookups must always agree with a scan.</summary>
public class SnapshotIdTableTests
{
    [Fact]
    public void Id_lookups_agree_with_a_scan_after_random_commits()
    {
        for (int seed = 0; seed < 30; seed++)
        {
            var r = new Random(seed);
            var html = new StringBuilder("<!DOCTYPE html><html><body>");
            for (int i = 0; i < 20; i++)
            {
                html.Append("<div id=a").Append(i % 8).Append(" class=c>x").Append(i).Append("</div>");
            }

            MutableDocument doc = MutableDocument.Parse(html.Append("</body></html>").ToString());
            WorkingSnapshot snap = doc.Snapshot();
            _ = snap.Document.GetElementById("a1");
            for (int step = 0; step < 40; step++)
            {
                var divs = new List<MutableNode>();
                for (MutableNode c = doc.DocumentElement.LastChild.FirstChild; !c.IsNull; c = c.NextSibling)
                {
                    divs.Add(c);
                }

                MutableNode d = divs[r.Next(divs.Count)];
                switch (r.Next(6))
                {
                    case 0:
                        d.SetAttribute("id", "a" + r.Next(10));
                        break;
                    case 1:
                        d.RemoveAttribute("id");
                        break;
                    case 2:
                        d.ToggleClass("k");
                        break;
                    case 3:
                        if (!d.FirstChild.IsNull)
                        {
                            d.FirstChild.SetData("t" + step);
                        }

                        break;
                    case 4:
                        MutableNode n = doc.CreateElement("div");
                        n.SetAttribute("id", "a" + r.Next(10));
                        d.Parent.InsertBefore(n, d);
                        break;
                    default:
                        d.SetAttribute("data-x", step.ToString(System.Globalization.CultureInfo.InvariantCulture));
                        break;
                }

                DocumentCommit commit = doc.Commit();
                if (commit.IsEmpty)
                {
                    continue;
                }

                WorkingSnapshot next = commit.Snapshot;
                for (int k = 0; k < 10; k++)
                {
                    string id = "a" + k;
                    Node want = default;
                    foreach (Node e in next.Document.Root.DescendantElements)
                    {
                        if (e.GetAttribute("id") == id)
                        {
                            want = e;
                            break;
                        }
                    }

                    Node got = next.Document.GetElementById(id);
                    Assert.True(want.Index == got.Index || (want.IsNull && got.IsNull), $"seed {seed} step {step} id {id}: {want.Index} vs {got.Index}");
                }

                snap = next;
            }
        }
    }
}
