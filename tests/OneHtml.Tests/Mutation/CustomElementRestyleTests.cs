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

    private static MutableNode Find(MutableDocument d, string id) => MutableDocumentTests.Find(d, id);

    private static void AssertSame(DocumentStyles actual, DocumentStyles expected, string what)
    {
        foreach (Node e in expected.Document.Root.DescendantElements)
        {
            string? diff = actual.GetStyle(e).FirstDifference(expected.GetStyle(e));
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
}
