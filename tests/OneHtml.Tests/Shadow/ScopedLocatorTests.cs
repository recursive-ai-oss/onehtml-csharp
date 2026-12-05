using System.Collections.Generic;
using System.Linq;
using RecursiveAI.OneHtml.Editing;
using RecursiveAI.OneHtml.Locators;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Shadow;

/// <summary>Saved edits for nodes in shadow trees: scope paths of locators, resolved through the hosts, never matching a node of another tree.</summary>
public class ScopedLocatorTests
{
    private const string Page =
        "<body><div id=h><template shadowrootmode=open><p>one</p><p>two</p><section id=inner><template shadowrootmode=closed><b id=deep>d</b><i>e</i></template></section>" +
        "<div><span>x</span></div></template></div><p>two</p></body>";

    private static Node Find(Document d, System.Func<Node, bool> pred) =>
        ShadowDomModelTests.ById(d, "h") is { IsNull: false } h ? FindIn(h, pred) : default;

    private static Node FindIn(Node start, System.Func<Node, bool> pred)
    {
        var stack = new Stack<Node>();
        stack.Push(start);
        while (stack.Count > 0)
        {
            Node n = stack.Pop();
            if (n.IsElement && pred(n))
            {
                return n;
            }

            var kids = new List<Node>();
            if (n.IsShadowHost)
            {
                kids.Add(n.ShadowRoot);
            }

            foreach (Node c in n.ChildNodes)
            {
                kids.Add(c);
            }

            for (int i = kids.Count - 1; i >= 0; i--)
            {
                stack.Push(kids[i]);
            }
        }

        return default;
    }

    private static EditEnvelope Make(Document d, out string json)
    {
        Node second = FindIn(ShadowDomModelTests.ById(d, "h").ShadowRoot, n => n.LocalName == "p" && n.TextContent == "two");
        Node deep = FindIn(ShadowDomModelTests.ById(d, "h"), n => n.GetAttribute("id") == "deep");
        EditEnvelope e = EditJson.Create(d, [Edit.SetAttribute(second, "title", "T"), Edit.SetAttribute(deep, "title", "D")]);
        json = e.ToJson();
        return EditJson.Parse(json);
    }

    [Fact]
    public void Nodes_in_shadow_trees_get_a_scope_path_and_no_plain_locator()
    {
        Document d = ShadowDomModelTests.Parse(Page);
        EditEnvelope e = Make(d, out string json);
        Assert.Contains("\"scope\":[\"#h\",", json, System.StringComparison.Ordinal);
        Assert.Equal(2, e.Edits[0].Target!.Scope.Count);
        Assert.Equal(3, e.Edits[1].Target!.Scope.Count);
        Assert.All(e.Edits, x => Assert.Null(x.Target!.Locator));
        Assert.Equal("#h", e.Edits[0].Target!.Scope[0]);
        Assert.Equal("#deep", e.Edits[1].Target!.Scope[2]);
    }

    [Fact]
    public void Scoped_generation_matches_each_element_in_its_own_tree_and_the_document_path_is_the_plain_locator()
    {
        Document d = ShadowDomModelTests.Parse(Page);
        var gen = new LocatorGenerator(d);
        var all = new List<Node>();
        var stack = new Stack<Node>();
        stack.Push(d.Root);
        while (stack.Count > 0)
        {
            Node n = stack.Pop();
            if (n.IsElement && n.LocalName != "template")
            {
                all.Add(n);
            }

            var kids = new List<Node>(n.ChildNodes);
            if (n.IsShadowHost)
            {
                kids.Insert(0, n.ShadowRoot);
            }

            for (int i = kids.Count - 1; i >= 0; i--)
            {
                stack.Push(kids[i]);
            }
        }

        Assert.True(all.Count > 8);
        foreach (Node el in all)
        {
            Assert.True(gen.TryGenerateScoped(el, out IReadOnlyList<string>? path), el.LocalName);
            // Walk the path the way replay does: each level run on one tree, exactly one match.
            Node root = d.Root;
            for (int i = 0; i < path!.Count; i++)
            {
                List<Node> m = root.QuerySelectorAll(path[i]);
                Assert.Single(m);
                if (i < path.Count - 1)
                {
                    root = m[0].ShadowRoot;
                    Assert.False(root.IsNull);
                }
                else
                {
                    Assert.Equal(el, m[0]);
                }
            }

            if (!el.IsInShadowTree)
            {
                Assert.Single(path);
                Assert.True(gen.TryGenerate(el, out string? plain));
                Assert.Equal(plain, path[0]);
            }
        }
    }

    [Fact]
    public void Replay_resolves_through_the_hosts_when_the_bytes_moved()
    {
        Document d = ShadowDomModelTests.Parse(Page);
        EditEnvelope e = Make(d, out _);
        // A comment up front moves every byte offset, so only the locators can find the targets.
        Document moved = ShadowDomModelTests.Parse("<!-- moved -->" + Page);
        ReplayResult r = e.Replay(moved);
        Assert.True(r.Succeeded, r.Failure);
        Assert.All(r.Outcomes, o => Assert.False(o.UsedAnchor));
        string text = r.Batch!.Document!.Source.Text;
        Assert.Contains("<p title=\"T\">two</p><section", text, System.StringComparison.Ordinal);
        Assert.Contains("<b id=deep title=\"D\">d</b>", text, System.StringComparison.Ordinal);
        // the light tree's own <p>two</p> is untouched
        Assert.EndsWith("<p>two</p></body>", text, System.StringComparison.Ordinal);
    }

    [Fact]
    public void Replay_never_lands_on_another_tree_or_another_host()
    {
        Document d = ShadowDomModelTests.Parse(Page);
        EditEnvelope e = Make(d, out _);

        // The host lost its root: the light tree has a <p>two</p>, but no shadow target exists.
        Document noRoot = ShadowDomModelTests.Parse("<!-- m --><body><div id=h><p>one</p><p>two</p></div><p>two</p></body>");
        ReplayResult r = e.Replay(noRoot);
        Assert.False(r.Succeeded);
        Assert.All(r.Outcomes, o => Assert.Equal(EditStatus.Stale, o.Status));

        // The host is gone
        Document gone = ShadowDomModelTests.Parse("<!-- m --><body><p>two</p></body>");
        Assert.All(e.Replay(gone).Outcomes, o => Assert.Equal(EditStatus.Stale, o.Status));

        // Two hosts match the first locator
        Document twice = ShadowDomModelTests.Parse("<!-- m -->" + Page.Replace("<body>", "<body><div id=h><template shadowrootmode=open><p>two</p></template></div>", System.StringComparison.Ordinal));
        ReplayResult amb = e.Replay(twice);
        Assert.False(amb.Succeeded);
        Assert.Contains(amb.Outcomes, o => o.Status == EditStatus.Ambiguous);

        // The element at the locator is a different one (text changed): stale by fingerprint
        Document changed = ShadowDomModelTests.Parse("<!-- m -->" + Page.Replace("<p>two</p><section", "<p>three</p><section", System.StringComparison.Ordinal));
        Assert.Contains(e.Replay(changed).Outcomes, o => o.Status == EditStatus.Stale);

        // A reader that ignores scope sees no locator and, with the anchors moved, reports stale instead of using a root-relative selector on the document
        string json = e.ToJson().Replace("\"scope\"", "\"unknownfield\"", System.StringComparison.Ordinal);
        EditEnvelope old = EditJson.Parse(json);
        Document moved = ShadowDomModelTests.Parse("<!-- moved -->" + Page);
        Assert.All(old.Replay(moved).Outcomes, o => Assert.Equal(EditStatus.Stale, o.Status));
    }

    [Fact]
    public void Replay_by_anchor_is_checked_against_the_scope_path()
    {
        Document d = ShadowDomModelTests.Parse(Page);
        EditEnvelope e = Make(d, out _);
        ReplayResult same = e.Replay(ShadowDomModelTests.Parse(Page));
        Assert.True(same.Succeeded, same.Failure);
        Assert.All(same.Outcomes, o => Assert.True(o.UsedAnchor));
    }

    [Fact]
    public void Scope_levels_are_bounded_in_json()
    {
        string levels = string.Join(',', Enumerable.Repeat("\"#a\"", 65));
        string json = "{\"format\":\"onehtml-edits\",\"version\":1,\"edits\":[{\"op\":\"remove\",\"target\":{\"scope\":[" + levels + "],\"fingerprint\":{\"tag\":\"p\",\"text\":\"sha256:00\"}}}]}";
        Assert.Throws<EditJsonException>(() => EditJson.Parse(json));
    }
}
