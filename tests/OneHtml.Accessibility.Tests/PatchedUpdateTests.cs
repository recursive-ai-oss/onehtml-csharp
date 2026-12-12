using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using RecursiveAI.OneHtml.Css;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace RecursiveAI.OneHtml.Accessibility.Tests;

/// <summary>
/// An update that patches the tree (carrying every untouched node over) gives exactly the tree and the records a fresh build and a comparison of
/// fresh trees give, and the edits that cannot be patched are declined with a reason and rebuilt.
/// </summary>
public sealed class PatchedUpdateTests
{
    private static string Page()
    {
        var sb = new StringBuilder("<!DOCTYPE html><html lang=en><head><title>Page</title><style>.sel{font-weight:bold}.hide{display:none}.up{text-transform:uppercase}.blk{display:block}</style></head><body>");
        sb.Append("<h1 id=h>Title</h1><div id=ed contenteditable=\"true\">hello</div><nav aria-label=Main><a href=\"/x\">X</a></nav>");
        sb.Append("<ul id=list>");
        for (int i = 0; i < 12; i++)
        {
            sb.Append("<li class=item><a href=\"/p/").Append(i).Append("\">Entry ").Append(i).Append("</a></li>");
        }

        sb.Append("</ul><p>Para <span class=x>text</span> more <b>bold</b></p><button id=b>Go</button><input id=i type=text placeholder=Name>");
        sb.Append("<div class=box><span>a</span> <span>b</span></div><ol><li>one<ul><li>nested</li></ul></li></ol></body></html>");
        return sb.ToString();
    }

    private sealed class Run
    {
        public MutableDocument Doc = null!;
        public WorkingSnapshot Snap = null!;
        public DocumentStyles Styles = null!;
        public AccessibilityTree Tree = null!;
        public Dictionary<AxNode, string> Keys = null!;

        public static Run Start(string html)
        {
            var r = new Run { Doc = MutableDocument.Parse(html) };
            r.Snap = r.Doc.Snapshot();
            r.Styles = DocumentStyles.Create(r.Snap.Document);
            r.Tree = AccessibilityTree.Build(r.Snap.Document, r.Styles);
            r.Keys = AxChangesTests.Keys(r.Tree, r.Snap);
            return r;
        }

        /// <summary>Commits, updates, and checks the tree and the records against fresh builds. Returns the update.</summary>
        public AxUpdate Step(string label)
        {
            DocumentCommit c = Doc.Commit();
            if (c.IsEmpty)
            {
                return new AxUpdate(Tree, AxChanges.Compute(Tree, Tree));
            }

            WorkingSnapshot next = c.Snapshot;
            RestyleResult rr = Styles.Restyle(c);
            AxUpdate update = Tree.UpdateWithChanges(c, rr);
            AccessibilityTree freshBefore = AccessibilityTree.Build(Snap.Document, DocumentStyles.Create(Snap.Document));
            AccessibilityTree freshAfter = AccessibilityTree.Build(next.Document, DocumentStyles.Create(next.Document));
            AxChanges expected = AxChanges.Compute(freshBefore, freshAfter, c.Changes.ToChangeSet(Snap, next));
            var nextKeys = AxChangesTests.Keys(update.Tree, next);
            string want = AxChangesTests.Records(expected, AxChangesTests.Keys(freshBefore, Snap), AxChangesTests.Keys(freshAfter, next));
            string got = AxChangesTests.Records(update.Changes, Keys, nextKeys);
            Assert.True(want == got, label + ": records " + TreeDump.FirstDifference(want, got));
            string a = TreeDump.Of(freshAfter);
            string b = TreeDump.Of(update.Tree);
            Assert.True(a == b, label + ": tree " + TreeDump.FirstDifference(a, b));
            Tree = update.Tree;
            Styles = rr.Styles;
            Snap = next;
            Keys = nextKeys;
            return update;
        }

        public MutableNode Q(string selector) => Doc.DocumentElement.QuerySelector(selector);
    }

    [Fact]
    public void A_typed_character_is_a_patch_that_computes_only_the_text_and_its_ancestors()
    {
        Run r = Run.Start(Page());
        r.Q("#ed").FirstChild.SetData("hello!");
        AxUpdate u = r.Step("type");
        Assert.True(u.Tree.UpdateInfo!.Patched, u.Tree.UpdateInfo.PatchDeclined);
        Assert.True(u.Tree.UpdateInfo.NamesRecomputed <= 6, "recomputed " + u.Tree.UpdateInfo.NamesRecomputed);
        Assert.Single(u.Changes.Changed, c => c.After.Kind == AxNodeKind.Text);
    }

    [Fact]
    public void Attribute_and_class_edits_are_patches()
    {
        Run r = Run.Start(Page());
        r.Q("#list li:nth-child(3)").SetAttribute("data-x", "1");
        Assert.True(r.Step("data").Tree.UpdateInfo!.Patched);
        r.Q("#list li:nth-child(4)").ToggleClass("sel");
        Assert.True(r.Step("class").Tree.UpdateInfo!.Patched);
        r.Q("#list li:nth-child(5) a").SetAttribute("aria-label", "named");
        AxUpdate u = r.Step("label");
        Assert.True(u.Tree.UpdateInfo!.Patched);
        Assert.Contains(u.Changes.Changed, c => c.Properties.Any(p => p.Property == "name"));
        r.Q("#list li:nth-child(5) a").RemoveAttribute("aria-label");
        Assert.True(r.Step("unlabel").Tree.UpdateInfo!.Patched);
        r.Q("#list li:nth-child(6) a").SetAttribute("title", "tip");
        Assert.True(r.Step("title").Tree.UpdateInfo!.Patched);
        r.Q("p").ToggleClass("up");
        Assert.True(r.Step("transform").Tree.UpdateInfo!.Patched);
        r.Q("#b").SetAttribute("aria-pressed", "true");
        Assert.True(r.Step("pressed").Tree.UpdateInfo!.Patched);
    }

    [Fact]
    public void A_link_losing_its_href_changes_role_and_is_declined()
    {
        Run r = Run.Start(Page());
        r.Q("#list li:nth-child(3) a").RemoveAttribute("href");
        AxUpdate u = r.Step("href");
        Assert.False(u.Tree.UpdateInfo!.Patched);
        Assert.NotNull(u.Tree.UpdateInfo.PatchDeclined);
    }

    [Fact]
    public void Hiding_an_element_and_edits_that_change_the_shape_are_declined()
    {
        Run r = Run.Start(Page());
        r.Q("#list li:nth-child(3)").ToggleClass("hide");
        Assert.False(r.Step("hide").Tree.UpdateInfo!.Patched);
        r.Q("#list").AppendChild(r.Doc.CreateElement("li"));
        Assert.False(r.Step("append").Tree.UpdateInfo!.Patched);
        r.Q("#h").SetAttribute("id", "h2");
        Assert.False(r.Step("id").Tree.UpdateInfo!.Patched);
        r.Q("#b").SetAttribute("aria-hidden", "true");
        Assert.False(r.Step("aria-hidden").Tree.UpdateInfo!.Patched);
    }

    [Fact]
    public void A_page_with_references_is_never_patched()
    {
        Run r = Run.Start("<!DOCTYPE html><html><body><h1 id=t>T</h1><button aria-labelledby=t>x</button><p>one</p></body></html>");
        r.Q("p").FirstChild.SetData("two");
        AxUpdate u = r.Step("refs");
        Assert.False(u.Tree.UpdateInfo!.Patched);
        Assert.Contains("references", u.Tree.UpdateInfo.PatchDeclined);
    }

    [Fact]
    public void A_patched_tree_can_be_patched_again_and_read_in_every_way()
    {
        Run r = Run.Start(Page());
        for (int i = 0; i < 70; i++)
        {
            r.Q("#list li:nth-child(" + (1 + i % 12) + ")").ToggleClass("sel");
            r.Q("#ed").FirstChild.SetData("hello" + i);
            AxUpdate u = r.Step("round " + i);
            Assert.True(u.Tree.UpdateInfo!.Patched, "round " + i + ": " + u.Tree.UpdateInfo.PatchDeclined);
        }
    }

    // What a node's accessibility depends on beyond itself, one case each: the update gives the fresh tree and the fresh records, and says
    // whether it was a patch (the ones that read other elements are rebuilt, with the reason).
    public static TheoryData<string, string, string, string, bool> Dependants() => new()
    {
        // The name of an ancestor reads its contents.
        { "name from content (heading)", "<h1><a href=\"#\">Title</a></h1><p>x</p>", "a", "text:Changed title", true },
        { "name from content (button)", "<button><span>Go</span> now</button><p>x</p>", "span", "text:Stop", true },
        // IDs referred to by labelledby, describedby, owns and activedescendant.
        { "labelledby target text", "<h1 id=t>T</h1><button aria-labelledby=t>x</button><p>one</p>", "#t", "text:Other", false },
        { "labelledby target id", "<h1 id=t>T</h1><button aria-labelledby=t>x</button><p>one</p>", "#t", "attr:id=u", false },
        { "describedby target hidden", "<div id=d>Help</div><button aria-describedby=d>x</button><p>one</p>", "#d", "attr:hidden=", false },
        { "owns target text", "<ul id=l aria-owns=o></ul><div id=o><span>item</span></div><p>one</p>", "#o span", "text:moved", false },
        { "activedescendant option", "<div role=listbox aria-activedescendant=o2 tabindex=0><div role=option id=o1>a</div><div role=option id=o2>b</div></div>", "#o2", "attr:class=on", false },
        { "controls target removed id", "<button aria-controls=p>x</button><div id=p>panel</div>", "#p", "attr:id=q", false },
        // Labels.
        { "label text", "<label for=i>Name</label><input id=i><p>one</p>", "label", "text:Full name", false },
        { "label control placeholder", "<label for=i>Name</label><input id=i><p>one</p>", "#i", "attr:placeholder=hint", false },
        { "wrapping label", "<label>Name <input></label><p>one</p>", "label", "text:Other ", false },
        // Positions in sets, tables, grids and lists.
        { "posinset given", "<ul><li>a</li><li>b</li><li>c</li></ul>", "li:nth-child(2)", "attr:aria-posinset=7", false },
        { "listitem class", "<ul><li>a</li><li>b</li><li>c</li></ul>", "li:nth-child(2)", "attr:class=sel", true },
        { "nested list level", "<ul><li>a<ol><li>b</li></ol></li></ul>", "ol li", "text:deeper", true },
        { "table cell text", "<table><tr><th>h</th><th>i</th></tr><tr><td>a</td><td>b</td></tr></table>", "td", "text:changed", false },
        { "table cell span", "<table><tr><th>h</th><th>i</th></tr><tr><td>a</td><td>b</td></tr></table>", "td", "attr:colspan=2", false },
        { "grid role row", "<div role=grid><div role=row><div role=gridcell>a</div><div role=gridcell>b</div></div></div>", "[role=gridcell]", "text:z", false },
        { "tab list", "<div role=tablist><div role=tab>a</div><div role=tab>b</div></div>", "[role=tab]", "text:z", false },
        // Hidden subtrees.
        { "hidden subtree", "<div id=w><p>inside</p></div><p>after</p>", "#w", "attr:hidden=", false },
        { "aria-hidden subtree", "<div id=w><button>inside</button></div><p>after</p>", "#w", "attr:aria-hidden=true", false },
        { "display none by style", "<div id=w><p>inside</p></div><p>after</p>", "#w", "attr:style=display:none", false },
        { "visibility hidden", "<div id=w><p>inside</p></div><p>after</p>", "#w", "attr:style=visibility:hidden", false },
        // Roles that depend on a name.
        { "section name", "<section aria-label=a><p>x</p></section><p>one</p>", "section", "attr:aria-label=", false },
        { "section content", "<section><h2>Head</h2><p>x</p></section>", "h2", "text:Other", false },
        // Focus order and state.
        { "tabindex positive", "<a href=#>a</a><a href=#>b</a><p>one</p>", "a", "attr:tabindex=2", false },
        { "link loses href", "<a href=#>a</a><a href=#>b</a><p>one</p>", "a", "remove:href", false },
        { "contenteditable toggled", "<div contenteditable=true>hello <b>there</b></div><p>x</p>", "div", "attr:contenteditable=false", false },
        { "input value attribute", "<input type=text value=a><p>x</p>", "input", "attr:value=b", true },
        { "details open", "<details><summary>s</summary><p>inner</p></details><p>x</p>", "details", "attr:open=", false },
        { "disabled fieldset", "<fieldset><legend>l</legend><input></fieldset><p>x</p>", "fieldset", "attr:disabled=", false },
    };

    [Theory]
    [MemberData(nameof(Dependants))]
    public void Dependants_of_an_edit_are_followed_or_the_edit_is_declined(string label, string html, string selector, string edit, bool patch)
    {
        Run r = Run.Start("<!DOCTYPE html><html><head><title>t</title><style>.sel{font-weight:bold}</style></head><body>" + html + "<p id=tail>tail</p></body></html>");
        MutableNode target = r.Q(selector);
        Assert.False(target.IsNull, label + ": no " + selector);
        int colon = edit.IndexOf(':', StringComparison.Ordinal);
        string kind = edit[..colon];
        string arg = edit[(colon + 1)..];
        switch (kind)
        {
            case "text":
                MutableNode text = target;
                while (!text.IsNull && text.Kind != NodeKind.Text)
                {
                    text = text.FirstChild;
                }

                text.SetData(arg);
                break;
            case "attr":
                int eq = arg.IndexOf('=', StringComparison.Ordinal);
                target.SetAttribute(arg[..eq], arg[(eq + 1)..]);
                break;
            default:
                target.RemoveAttribute(arg);
                break;
        }

        AxUpdate u = r.Step(label);
        Assert.Equal(patch, u.Tree.UpdateInfo!.Patched);
        if (!patch)
        {
            Assert.NotNull(u.Tree.UpdateInfo.PatchDeclined);
        }

        // The next edit after it, whichever way the tree was made, still gives the fresh tree.
        r.Q("#tail").FirstChild.SetData("again");
        r.Step(label + " then text");
    }

    public static TheoryData<int> Seeds() => [.. Enumerable.Range(1, 16)];

    [Theory]
    [MemberData(nameof(Seeds))]
    public void Random_edits_give_the_fresh_tree_whether_patched_or_not(int seed)
    {
        var rnd = new Random(seed);
        Run r = Run.Start(Page());
        int patched = 0;
        int commits = 0;
        string[] attrs = ["class", "title", "data-k", "aria-label", "href", "aria-pressed", "id", "role", "tabindex", "aria-hidden", "contenteditable", "aria-busy"];
        string[] values = ["sel", "hide", "up", "blk", "x", "true", "0", "-1", "button", "list"];
        for (int step = 0; step < 60; step++)
        {
            for (int k = rnd.Next(1, 4); k > 0; k--)
            {
                List<MutableNode> els = [];
                var stack = new Stack<MutableNode>();
                stack.Push(r.Doc.DocumentElement);
                while (stack.Count > 0)
                {
                    MutableNode n = stack.Pop();
                    if (n.Kind == NodeKind.Element && n.LocalName is not ("html" or "head" or "body" or "style" or "title"))
                    {
                        els.Add(n);
                    }

                    for (MutableNode c = n.FirstChild; !c.IsNull; c = c.NextSibling)
                    {
                        if (c.Kind == NodeKind.Element && c.LocalName is "head")
                        {
                            continue;
                        }

                        stack.Push(c);
                    }
                }

                MutableNode e = els[rnd.Next(els.Count)];
                int what = rnd.Next(12);
                try
                {
                    if (what < 5)
                    {
                        MutableNode t = e.FirstChild;
                        if (!t.IsNull && t.Kind == NodeKind.Text)
                        {
                            t.SetData("w" + rnd.Next(100) + (rnd.Next(4) == 0 ? " " : string.Empty));
                        }
                    }
                    else if (what < 9)
                    {
                        e.ToggleClass(values[rnd.Next(4)]);
                    }
                    else if (what < 11)
                    {
                        e.SetAttribute(attrs[rnd.Next(attrs.Length)], values[rnd.Next(values.Length)]);
                    }
                    else if (rnd.Next(2) == 0)
                    {
                        e.RemoveAttribute(attrs[rnd.Next(attrs.Length)]);
                    }
                    else
                    {
                        e.AppendChild(r.Doc.CreateTextNode("added"));
                    }
                }
                catch (DomException)
                {
                }
            }

            AxUpdate u = r.Step("seed " + seed + " step " + step);
            if (u.Tree.UpdateInfo is null)
            {
                continue;
            }

            commits++;
            if (u.Tree.UpdateInfo.Patched)
            {
                patched++;
            }
        }

        Assert.True(commits > 20 && patched > commits / 8, patched + " patched of " + commits);
    }
}
