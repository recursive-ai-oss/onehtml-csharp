using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using RecursiveAI.OneHtml.Css;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Mutation;

/// <summary>Randomized call sequences checked against brute-force references: the change sets, <c>ChangesSince</c>, re-parse of the serialization, and the seeded restyle.</summary>
public class MutationFuzzTests
{
    internal const string StyledPage =
        "<!doctype html><html><head><style>.c0{color:red}.c1+.c2{background-color:blue}li:nth-child(2n){color:green}div:empty{opacity:.5}" +
        "ul:has(>li.c3){display:block}.c1 .c2{color:blue}:first-child{font-size:20px}div>span:last-child{font-size:2em}.c4~.c0{color:blue}" +
        "#v1{color:green}p:only-child{opacity:.2}[data-x=v2]{display:flex}[title]{color:red}.c2:not(.c3) b{color:purple}</style></head>" +
        "<body><div class=c0><ul><li class=c1>a</li><li class=c2>b</li><li class=c3>c</li></ul><span></span><p>t</p></div><section id=s><div class=c4></div><div class=c0 id=v1><i></i></div></section></body></html>";

    private static IEnumerable<string> StartPages()
    {
        yield return StyledPage;
        yield return "<!doctype html><html><head><title>t</title></head><body><ul id=u><li>1</li><li>2</li><li>3</li></ul><table><tr><td>x</td></tr></table><template><b>t</b></template><svg><g><path d=\"M0\"/></g></svg></body></html>";
        yield return "<p>loose <b>text";
        foreach (string dir in new[] { "edit", Path.Combine("axe", "pages") })
        {
            string d = Path.Combine(TestPaths.TestData, dir);
            foreach (string f in Directory.EnumerateFiles(d, "*.html").OrderBy(x => x, StringComparer.Ordinal).Take(6))
            {
                yield return File.ReadAllText(f);
            }
        }
    }

    public static TheoryData<int> Seeds() => [.. Enumerable.Range(1, 12)];

    [Theory]
    [MemberData(nameof(Seeds))]
    public void Commit_changes_equal_the_brute_force_diff_and_ChangesSince_equals_the_diff_of_its_endpoints(int seed)
    {
        int run = 0;
        foreach (string html in StartPages())
        {
            run++;
            var r = new Random(seed * 1000 + run);
            var d = MutableDocument.Create(Document.Parse(html), new MutableDocumentOptions { JournalCommits = 8 });
            var gen = new MutationGen(d, r, false);
            var snaps = new List<WorkingSnapshot> { d.Snapshot() };
            for (int commit = 0; commit < 24; commit++)
            {
                int steps = r.Next(1, 14);
                for (int i = 0; i < steps; i++)
                {
                    gen.Step();
                }

                DocumentCommit c = d.Commit();
                if (c.IsEmpty)
                {
                    continue;
                }

                WorkingSnapshot s = c.Snapshot;
                string label = "seed " + seed + " page " + run + " commit " + commit;
                MutationOracle.Check(snaps[^1], s, c.Changes, label);
                Assert.Same(snaps[^1], c.PreviousSnapshot);
                snaps.Add(s);

                int back = r.Next(1, Math.Min(snaps.Count, 12));
                WorkingSnapshot earlier = snaps[snaps.Count - 1 - back];
                DocumentChanges since = d.ChangesSince(earlier);
                if (since.IsApproximate)
                {
                    Assert.True(s.Version - earlier.Version > 8, label + ": approximate only beyond the journal");
                }
                else
                {
                    MutationOracle.Check(earlier, s, since, label + " since " + earlier.Version);
                }

                // A single commit through the snapshot path equals the commit's own record.
                DocumentChanges one = d.ChangesSince(snaps[^2]);
                MutationOracle.Check(snaps[^2], s, one, label + " one");
                Assert.Equal(c.Changes.Inserted.Select(x => x.Node.Key).OrderBy(x => x), one.Inserted.Select(x => x.Node.Key).OrderBy(x => x));
                Assert.Equal(c.Changes.Removed.Select(x => x.Node.Key).OrderBy(x => x), one.Removed.Select(x => x.Node.Key).OrderBy(x => x));
                Assert.Equal(c.Changes.Attributes.Select(x => x.Element.Key).OrderBy(x => x), one.Attributes.Select(x => x.Element.Key).OrderBy(x => x));
                Assert.Equal(c.Changes.Impact, one.Impact);
            }
        }
    }

    [Theory]
    [MemberData(nameof(Seeds))]
    public void Snapshots_equal_the_reparse_of_their_serialization_where_markup_can_express_the_tree(int seed)
    {
        var r = new Random(seed);
        MutableDocument d = MutableDocument.Parse("<!doctype html><html><head><title>t</title></head><body><div id=a><span>x</span><b>y</b></div><section><i>z</i></section></body></html>");
        var gen = new MutationGen(d, r, true);
        for (int commit = 0; commit < 40; commit++)
        {
            for (int i = r.Next(1, 15); i > 0; i--)
            {
                gen.Step();
            }

            DocumentCommit c = d.Commit();
            WorkingSnapshot s = c.Snapshot;
            string html = d.SerializeChildren(d.Root);
            Assert.Equal(html, s.Document.SerializeChildren(s.Document.Root));
            Document reparsed = Document.Parse(html);
            Assert.Equal(MutationOracle.Dump(reparsed), MutationOracle.Dump(s.Document));
            string outer = d.SerializeNode(d.DocumentElement);
            Assert.Equal(outer, s.Document.SerializeNode(s.Document.DocumentElement));
        }
    }

    private static void AssertStylesEqual(DocumentStyles actual, DocumentStyles expected, string what)
    {
        string[] typed = ["display", "visibility", "color", "background-color", "font-size", "opacity"];
        foreach (Node e in expected.Document.Root.DescendantElements)
        {
            ComputedStyle a = actual.GetStyle(e);
            ComputedStyle b = expected.GetStyle(e);
            string? diff = a.FirstDifference(b);
            Assert.True(diff is null, what + ": <" + e.LocalName + "> #" + e.Index + " differs in " + diff + " (" + a.GetComputedValue(diff ?? "color") + " vs " + b.GetComputedValue(diff ?? "color") + ")\n" + expected.Document.SerializeChildren(expected.Document.Root));
            foreach (string p in typed)
            {
                Assert.True(a.GetComputedValue(p) == b.GetComputedValue(p), what + ": computed " + p + " of <" + e.LocalName + "> #" + e.Index + ": " + a.GetComputedValue(p) + " vs " + b.GetComputedValue(p));
            }
        }
    }

    [Theory]
    [MemberData(nameof(Seeds))]
    public void The_seeded_restyle_equals_a_fresh_create_on_the_new_snapshot(int seed)
    {
        int run = 0;
        int full = 0;
        int steps = 0;
        foreach (string html in StartPages().Take(4))
        {
            run++;
            var r = new Random(seed * 77 + run);
            var d = MutableDocument.Create(Document.Parse(html));
            var gen = new MutationGen(d, r, false);
            DocumentStyles styles = DocumentStyles.Create(d.Snapshot().Document);
            if (r.Next(2) == 0)
            {
                styles.ComputeAll();
            }

            for (int commit = 0; commit < 30; commit++)
            {
                for (int i = r.Next(1, 8); i > 0; i--)
                {
                    gen.Step();
                }

                DocumentCommit c = d.Commit();
                if (c.IsEmpty)
                {
                    continue;
                }

                steps++;
                RestyleResult rr = styles.Restyle(c);
                if (rr.FullRecompute)
                {
                    full++;
                }

                styles = rr.Styles;
                Assert.Same(c.Snapshot.Document, styles.Document);
                AssertStylesEqual(styles, DocumentStyles.Create(c.Snapshot.Document), "seed " + seed + " page " + run + " commit " + commit);
            }
        }

        Assert.True(steps > 0 && full <= steps / 2, full + " full recomputes of " + steps);
    }

    [Fact]
    public void The_seeded_restyle_covers_siblings_nth_empty_has_and_stylesheet_changes()
    {
        MutableDocument d = MutableDocument.Parse(StyledPage);
        DocumentStyles styles = DocumentStyles.Create(d.Snapshot().Document);
        styles.ComputeAll();
        void Step(string what, Action act)
        {
            act();
            DocumentCommit c = d.Commit();
            RestyleResult rr = styles.Restyle(c);
            styles = rr.Styles;
            AssertStylesEqual(styles, DocumentStyles.Create(c.Snapshot.Document), what);
            Assert.False(rr.FullRecompute, what);
        }

        MutableNode first = MutableDocumentTests.Find(d, "s").PreviousSibling.FirstChild.FirstChild;
        MutableNode list = first.Parent;
        Step("append li", () => list.AppendChild(d.CreateElement("li")));
        Step("remove first li (nth, sibling)", () => list.FirstChild.Remove());
        Step("move last li first", () => list.PrependChild(list.LastChild));
        Step("add class (:has)", () => list.FirstChild.AddClass("c3"));
        Step("empty div", () => MutableDocumentTests.Find(d, "s").FirstChild.AppendChild(d.CreateTextNode("x")));
        Step("empty div again", () => MutableDocumentTests.Find(d, "s").FirstChild.FirstChild.Remove());
        Step("sheet text", () => d.DocumentElement.FirstChild.FirstChild.FirstChild.SetData(".c0{color:blue}li{color:red}"));
        MutableNode style = d.CreateElement("style");
        Step("insert style", () =>
        {
            style.AppendChild(d.CreateTextNode("div{opacity:.9}"));
            d.DocumentElement.FirstChild.AppendChild(style);
        });
        Step("remove style", () => style.Remove());
        Step("wrap", () =>
        {
            MutableNode w = d.CreateElement("div");
            MutableNode target = MutableDocumentTests.Find(d, "v1");
            target.Parent.InsertBefore(w, target);
            w.AppendChild(target);
        });
    }
}

public class SeededRestyleRegressionTests
{
    [Fact]
    public void A_node_that_keeps_its_index_but_changes_parent_is_restyled_from_the_new_parent()
    {
        // The last child of the list moves into the previous list item: every pre-order index stays the same.
        MutableDocument d = MutableDocument.Parse("<!doctype html><html><body><ul><li id=l>a</li></ul><section id=s><div id=v></div></section></body></html>");
        DocumentStyles styles = DocumentStyles.Create(d.Snapshot().Document);
        styles.ComputeAll();
        MutableDocumentTests.Find(d, "l").AppendChild(MutableDocumentTests.Find(d, "s"));
        DocumentCommit c = d.Commit();
        RestyleResult rr = styles.Restyle(c);
        DocumentStyles fresh = DocumentStyles.Create(c.Snapshot.Document);
        Assert.False(rr.FullRecompute);
        Assert.NotEmpty(rr.RestyledElements);
        foreach (Node e in c.Snapshot.Document.Root.DescendantElements)
        {
            Assert.Equal(fresh.GetStyle(e).GetComputedValue("text-align"), rr.Styles.GetStyle(e).GetComputedValue("text-align"));
        }
    }
}
