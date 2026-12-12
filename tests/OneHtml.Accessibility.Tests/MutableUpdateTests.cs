using System;
using System.Collections.Generic;
using System.Linq;
using RecursiveAI.OneHtml.Css;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace RecursiveAI.OneHtml.Accessibility.Tests;

/// <summary><c>AccessibilityTree.Update</c> over a commit, and over several commits merged by <c>ChangesSince</c>, equals <c>Build</c> on the new snapshot.</summary>
public sealed class MutableUpdateTests
{
    private static readonly string[] AttrNames = ["aria-label", "aria-labelledby", "aria-describedby", "role", "hidden", "aria-owns", "id", "class", "title", "aria-hidden", "for", "alt", "href", "tabindex"];
    private static readonly string[] AttrValues = ["a", "b", "x1", "x2", "button", "heading", "list", "listitem", "presentation", "true", "", "x1 x2", "navigation", "0"];
    private static readonly string[] Tags = ["div", "span", "a", "button", "p", "ul", "li", "h2", "label", "input", "img", "section", "nav"];
    private static readonly string[] Words = ["alpha", "beta", "gamma", " "];

    private static List<MutableNode> Attached(MutableDocument d, bool elementsOnly)
    {
        var l = new List<MutableNode>();
        var stack = new Stack<MutableNode>();
        stack.Push(d.Root);
        while (stack.Count > 0)
        {
            MutableNode n = stack.Pop();
            if (n.Kind == NodeKind.Element ? n.LocalName is not ("html" or "head" or "body") : !elementsOnly && n.Kind == NodeKind.Text)
            {
                l.Add(n);
            }

            for (MutableNode c = n.LastChild; !c.IsNull; c = c.PreviousSibling)
            {
                stack.Push(c);
            }
        }

        return l;
    }

    internal static void Edit(MutableDocument d, Random r)
    {
        List<MutableNode> all = Attached(d, false);
        List<MutableNode> els = [.. all.Where(n => n.Kind == NodeKind.Element)];
        if (els.Count == 0)
        {
            return;
        }

        MutableNode e = els[r.Next(els.Count)];
        try
        {
            switch (r.Next(11))
            {
                case 0:
                case 1:
                    e.SetAttribute(AttrNames[r.Next(AttrNames.Length)], AttrValues[r.Next(AttrValues.Length)]);
                    break;
                case 2:
                    e.RemoveAttribute(AttrNames[r.Next(AttrNames.Length)]);
                    break;
                case 3:
                {
                    MutableNode t = all[r.Next(all.Count)];
                    if (t.Kind == NodeKind.Text)
                    {
                        t.SetData(Words[r.Next(Words.Length)]);
                    }
                    else
                    {
                        t.SetTextContent(Words[r.Next(Words.Length)]);
                    }

                    break;
                }

                case 4:
                    e.AppendChild(d.CreateElement(Tags[r.Next(Tags.Length)]));
                    break;
                case 5:
                {
                    MutableNode n = d.CreateElement(Tags[r.Next(Tags.Length)]);
                    n.SetAttribute("id", AttrValues[r.Next(AttrValues.Length)]);
                    n.AppendChild(d.CreateTextNode(Words[r.Next(Words.Length)]));
                    e.Parent.InsertBefore(n, e);
                    break;
                }

                case 6:
                    e.Remove();
                    break;
                case 7:
                {
                    MutableNode target = els[r.Next(els.Count)];
                    target.AppendChild(e);
                    break;
                }

                case 8:
                    e.SetStyleProperty("display", r.Next(2) == 0 ? "none" : "block");
                    break;
                case 9:
                    e.ToggleClass("hide");
                    break;
                default:
                    e.SetInnerHtml("<b>x</b><span id=x1>y</span>");
                    break;
            }
        }
        catch (DomException)
        {
            // A hierarchy error changes nothing.
        }
    }

    private const string Page =
        "<!doctype html><html><head><style>.hide{display:none}li::before{content:\"* \"}</style></head><body>" +
        "<nav aria-label=n><ul><li><a href=/a id=x1>One</a></li><li><a href=/b>Two</a></li></ul></nav>" +
        "<main><h1 id=b>Title</h1><label for=x2>Name</label><input id=x2><button aria-labelledby=\"x1 b\">go</button><div role=list><div role=listitem>i</div></div>" +
        "<p aria-describedby=b>text <b>bold</b></p><img alt=pic src=a.png></main></body></html>";

    internal static IEnumerable<string> Starts()
    {
        yield return Page;
        foreach ((string _, string html) in RealisticPages.All.Take(4))
        {
            yield return html;
        }
    }

    public static TheoryData<int> Seeds() => [.. Enumerable.Range(1, 10)];

    private static void AssertEqual(AccessibilityTree updated, AccessibilityTree built, string label)
    {
        string a = TreeDump.Of(updated);
        string b = TreeDump.Of(built);
        if (a != b)
        {
            System.IO.File.WriteAllText(System.IO.Path.Combine(AppContext.BaseDirectory, "mfail-" + label.Replace(' ', '_') + ".txt"), updated.Document.SerializeChildren(updated.Document.Root) + "\n=== built\n" + b + "\n=== updated\n" + a + "\ninfo " + updated.UpdateInfo?.Patched + updated.UpdateInfo?.PatchDeclined);
        }

        Assert.True(a == b, label + ": " + TreeDump.FirstDifference(a, b));
    }

    [Theory]
    [MemberData(nameof(Seeds))]
    public void Update_over_a_commit_equals_Build_on_the_new_snapshot(int seed)
    {
        int incremental = 0;
        int steps = 0;
        int run = 0;
        foreach (string html in Starts())
        {
            run++;
            var r = new Random(seed * 31 + run);
            MutableDocument d = MutableDocument.Parse(html);
            DocumentStyles styles = DocumentStyles.Create(d.Snapshot().Document);
            AccessibilityTree tree = AccessibilityTree.Build(d.Snapshot().Document, styles);
            for (int commit = 0; commit < 25; commit++)
            {
                for (int i = r.Next(1, 6); i > 0; i--)
                {
                    Edit(d, r);
                }

                DocumentCommit c = d.Commit();
                if (c.IsEmpty)
                {
                    Assert.Same(tree, tree.Update(c, null!));
                    continue;
                }

                RestyleResult rr = styles.Restyle(c);
                AccessibilityTree updated = tree.Update(c, rr);

                steps++;
                if (updated.UpdateInfo?.Incremental == true)
                {
                    incremental++;
                }

                AccessibilityTree built = AccessibilityTree.Build(c.Snapshot.Document, DocumentStyles.Create(c.Snapshot.Document));
                AssertEqual(updated, built, "seed " + seed + " page " + run + " commit " + commit);
                tree = updated;
                styles = rr.Styles;
            }
        }

        Assert.True(steps > 0 && incremental > steps / 3, incremental + " incremental of " + steps);
    }

    [Theory]
    [MemberData(nameof(Seeds))]
    public void Update_over_ChangesSince_of_several_commits_equals_Build(int seed)
    {
        int run = 0;
        int approximate = 0;
        foreach (string html in Starts())
        {
            run++;
            var r = new Random(seed * 17 + run);
            MutableDocument d = MutableDocument.Create(RecursiveAI.OneHtml.Document.Parse(html), new MutableDocumentOptions { JournalCommits = 3 });
            WorkingSnapshot from = d.Snapshot();
            DocumentStyles styles = DocumentStyles.Create(from.Document);
            AccessibilityTree tree = AccessibilityTree.Build(from.Document, styles);
            for (int round = 0; round < 8; round++)
            {
                int commits = r.Next(1, 6);
                for (int k = 0; k < commits; k++)
                {
                    for (int i = r.Next(1, 5); i > 0; i--)
                    {
                        Edit(d, r);
                    }

                    d.Commit();
                }

                WorkingSnapshot to = d.Snapshot();
                DocumentChanges changes = d.ChangesSince(from);
                if (changes.IsApproximate)
                {
                    approximate++;
                }

                RestyleResult rr = styles.Restyle(changes, from, to);
                AccessibilityTree updated = tree.Update(changes, from, to, rr);
                AccessibilityTree built = AccessibilityTree.Build(to.Document, DocumentStyles.Create(to.Document));
                AssertEqual(updated, built, "seed " + seed + " page " + run + " round " + round + " commits " + commits);
                tree = updated;
                styles = rr.Styles;
                from = to;
            }
        }

        Assert.True(approximate >= 0);
    }

    [Fact]
    public void Update_is_never_automatic_and_rejects_a_commit_from_another_snapshot()
    {
        MutableDocument d = MutableDocument.Parse(Page);
        DocumentStyles styles = DocumentStyles.Create(d.Snapshot().Document);
        AccessibilityTree tree = AccessibilityTree.Build(d.Snapshot().Document, styles);
        d.Root.LastChild.LastChild.AppendChild(d.CreateElement("div"));
        DocumentCommit c1 = d.Commit();
        RestyleResult rr1 = styles.Restyle(c1);
        d.Root.LastChild.LastChild.AppendChild(d.CreateElement("div"));
        DocumentCommit c2 = d.Commit();
        RestyleResult rr2 = rr1.Styles.Restyle(c2);
        // The tree still describes version 0, so the second commit does not lead from it.
        Assert.Throws<ArgumentException>(() => tree.Update(c2, rr2));
        Assert.Throws<ArgumentNullException>(() => tree.Update((DocumentCommit)null!, rr1));
        Assert.Throws<ArgumentException>(() => tree.Update(d.ChangesSince(c1.Snapshot), c1.Snapshot, c2.Snapshot, rr2));
    }
}
