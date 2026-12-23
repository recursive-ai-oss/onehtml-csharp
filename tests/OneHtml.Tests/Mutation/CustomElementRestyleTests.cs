using System.Collections.Generic;
using System.Linq;
using RecursiveAI.OneHtml.Css;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Mutation;

/// <summary>An upgrade or a custom state change is part of the commit's change set, so a restyle from it equals a full recompute.</summary>
public class CustomElementRestyleTests
{
    private const string Page =
        "<!doctype html><html><head><style>" +
        "x-a{color:red}x-a:defined{color:blue}x-a:not(:defined){opacity:.5}x-b:state(on){color:green}x-b:state(on):defined{margin-top:3px}" +
        "x-b:not(:state(on)){color:orange}x-a:state(--hot) + p{color:purple}div:has(x-b:state(on)){padding-left:2px}" +
        "</style></head><body><div id=d><x-a id=a1></x-a><p id=p1>t</p><x-b id=b1></x-b><x-a id=a2></x-a></div><x-b id=b2></x-b></body></html>";

    private static readonly string[] s_statuses = ["translated", "partial", "none", "support"];

    private static MutableNode Find(MutableDocument d, string id) => MutableDocumentTests.Find(d, id);

    private static void AssertSame(DocumentStyles actual, DocumentStyles expected, string what)
    {
        foreach (Node e in expected.Document.Root.DescendantElements)
        {
            string? diff = actual.GetStyle(e).FirstComputedDifference(expected.GetStyle(e));
            Assert.True(diff is null, what + ": <" + e.LocalName + "> #" + e.Index + " differs in " + diff);
        }
    }

    private static DocumentStyles Step(MutableDocument d, ref DocumentStyles styles, string what)
    {
        WorkingSnapshot from = d.Snapshot();
        DocumentCommit commit = d.Commit();
        Assert.False(commit.IsEmpty, what);
        DocumentStyles live = styles.Restyle(commit).Styles;
        DocumentStyles full = DocumentStyles.Create(commit.Snapshot.Document);
        AssertSame(live, full, what);
        Assert.Equal(from.Version + 1, commit.Snapshot.Version);
        styles = live;
        return live;
    }

    [Fact]
    public void Upgrade_and_custom_state_changes_restyle_like_a_full_recompute()
    {
        MutableDocument d = MutableDocument.Parse(Page);
        d.Commit();
        DocumentStyles styles = DocumentStyles.Create(d.Snapshot().Document);
        var defA = new CustomElementTests.Def("x-a");
        var defB = new CustomElementTests.Def("x-b");
        ElementInternals? ib1 = null;
        ElementInternals? ib2 = null;
        ElementInternals? ia1 = null;
        defB.OnConstruct = e =>
        {
            ElementInternals i = d.CustomElements.AttachInternals(e);
            if (e.GetAttribute("id") == "b1")
            {
                ib1 = i;
            }
            else
            {
                ib2 = i;
            }
        };
        defA.OnConstruct = e =>
        {
            if (e.GetAttribute("id") == "a1")
            {
                ia1 = d.CustomElements.AttachInternals(e);
            }
        };

        d.CustomElements.Define(defA);
        Step(d, ref styles, "define x-a");
        Assert.Equal("blue", styles.GetStyle(d.Snapshot().ToNode(Find(d, "a1"))).GetValue("color")!.Text);
        d.CustomElements.Define(defB);
        Step(d, ref styles, "define x-b");

        ib1!.States.Add("on");
        Step(d, ref styles, "state on");
        ia1!.States.Add("--hot");
        Step(d, ref styles, "state hot (sibling combinator)");
        ib2!.States.Add("on");
        Step(d, ref styles, "state on for b2");
        ib1.States.Remove("on");
        Step(d, ref styles, "state off");
        ia1.States.Clear();
        Step(d, ref styles, "clear");

        // An element created and upgraded in one transaction, inserted, then a state added.
        MutableNode a3 = d.CreateElement("x-a");
        Find(d, "d").AppendChild(a3);
        Step(d, ref styles, "insert x-a");
        MutableNode late = d.CreateElement("x-late");
        late.SetAttribute("id", "late");
        Find(d, "d").AppendChild(late);
        Step(d, ref styles, "insert undefined");
        d.CustomElements.Define(new CustomElementTests.Def("x-late"));
        Step(d, ref styles, "define late");
    }

    [Fact]
    public void The_commit_lists_the_elements_whose_custom_state_changed()
    {
        MutableDocument d = MutableDocument.Parse(Page);
        d.Commit();
        var def = new CustomElementTests.Def("x-b");
        d.CustomElements.Define(def);
        DocumentCommit c = d.Commit();
        WorkingSnapshot s1 = c.Snapshot;
        Assert.Equal(["b1", "b2"], c.Changes.CustomElementsChanged.Select(n => n.GetAttribute("id")));
        Assert.False(c.Changes.IsEmpty);
        // The union over several commits keeps the list.
        ElementInternals i = d.CustomElements.AttachInternals(Find(d, "b1"));
        i.States.Add("on");
        d.Commit();
        DocumentChanges since = d.ChangesSince(s1);
        Assert.Equal(["b1"], since.CustomElementsChanged.Select(n => n.GetAttribute("id")));
    }

    // The ledger of the vendored custom-elements/ suite (testdata/wpt/custom-elements/ledger.tsv) names only files that exist and tests that exist.
    [Fact]
    public void The_wpt_ledger_names_existing_files_and_tests()
    {
        string vendor = System.IO.Path.Combine(TestPaths.TestData, "wpt", "custom-elements");
        string[] lines = System.IO.File.ReadAllLines(System.IO.Path.Combine(vendor, "ledger.tsv"));
        Assert.Equal(213, lines.Length - 1);
        var sums = System.IO.File.ReadAllLines(System.IO.Path.Combine(vendor, "SHA256SUMS")).Select(l => l.Split("  ", 2)[1]).ToHashSet();
        Assert.Equal(213, sums.Count);
        var known = new Dictionary<string, System.Type>
        {
            ["CustomElementTests"] = typeof(CustomElementTests),
            ["CustomElementRestyleTests"] = typeof(CustomElementRestyleTests),
            ["ScopedRegistryTests"] = typeof(ScopedRegistryTests),
            ["ScopedRegistryAdoptionTests"] = typeof(ScopedRegistryAdoptionTests),
            ["ScopedRegistryDocumentTests"] = typeof(ScopedRegistryDocumentTests),
            ["ConformanceAskTests"] = typeof(RecursiveAI.OneHtml.Tests.Shadow.ConformanceAskTests),
        };
        int named = 0;
        foreach (string line in lines.Skip(1))
        {
            string[] c = line.Split('\t');
            Assert.Contains("custom-elements/" + c[0], sums);
            Assert.Contains(c[2], s_statuses);
            if (c[3].Length == 0)
            {
                Assert.True(c[2] is "none" or "support", c[0] + " claims coverage but names no test");
                continue;
            }

            Assert.True(c[2] is "translated" or "partial", c[0]);
            foreach (string name in c[3].Split(',', System.StringSplitOptions.TrimEntries))
            {
                string[] parts = name.Split('.');
                if (parts[0] == "ElementInternalsAriaTests")
                {
                    continue; // in the accessibility test assembly
                }

                Assert.True(known.TryGetValue(parts[0], out System.Type? t), name);
                Assert.NotNull(t!.GetMethod(parts[1]));
                named++;
            }
        }

        Assert.True(named > 100);
    }
}
