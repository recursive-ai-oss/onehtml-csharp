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

    internal sealed class Run
    {
        public MutableDocument Doc = null!;
        public WorkingSnapshot Snap = null!;
        public DocumentStyles Styles = null!;
        public AccessibilityTree Tree = null!;
        public Dictionary<AxNode, string> Keys = null!;
        public bool Unordered;

        public static Run Start(string html)
        {
            // With aria-owns the tree's order is not the document's, and a patch lists what it computed in the document's order.
            var r = new Run { Doc = MutableDocument.Parse(html), Unordered = html.Contains("aria-owns", StringComparison.Ordinal) };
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
            // The first reads of a position and of a place in the focus order, before anything asks for the whole list.
            foreach (AxNode f in freshAfter.Nodes)
            {
                AxNode? p = update.Tree.FindByIndex(f.DomNode.Index);
                Assert.True(p is not null && p.Id == f.Id && p.Focus.SequentialIndex == f.Focus.SequentialIndex, label + ": first read of " + f.DomNode.Index + " gave " + p?.Id + "/" + p?.Focus.SequentialIndex + ", fresh " + f.Id + "/" + f.Focus.SequentialIndex);
            }

            var nextKeys = AxChangesTests.Keys(update.Tree, next);
            string want = AxChangesTests.Records(expected, AxChangesTests.Keys(freshBefore, Snap), AxChangesTests.Keys(freshAfter, next));
            string got = AxChangesTests.Records(update.Changes, Keys, nextKeys);
            if (Unordered)
            {
                want = Normalize(want);
                got = Normalize(got);
            }

            string info = " [patched=" + update.Tree.UpdateInfo?.Patched + " " + update.Tree.UpdateInfo?.PatchDeclined + "]before: " + Snap.Document.SerializeChildren(Snap.Document.Root) + " after: " + Doc.DocumentElement.SerializeChildrenToXml(false);
            string who = string.Empty;
            if (want != got)
            {
                foreach (AxNode n in expected.Added)
                {
                    who += " A[" + n.Kind + ":" + (n.DomNode.IsElement ? n.DomNode.LocalName + "#" + n.DomNode.Id : n.DomNode.Kind.ToString()) + " role=" + n.Role + " parent=" + n.Parent?.Role + " ignored=" + n.IsIgnored + "]";
                }

                Dictionary<AxNode, string> beforeKeys = AxChangesTests.Keys(freshBefore, Snap);
                foreach (AxNode n in freshBefore.Nodes)
                {
                    if (n.Kind != AxNodeKind.Document && want.Contains(beforeKeys[n], StringComparison.Ordinal))
                    {
                        who += " B{" + beforeKeys[n] + "=" + n.Kind + ":" + (n.DomNode.IsElement ? n.DomNode.LocalName + "#" + n.DomNode.Id : "text") + " role=" + n.Role + " ignored=" + n.IsIgnored + " focus=" + n.Focus.IsFocusable + "}";
                    }
                }

                Dictionary<AxNode, string> afterKeys = AxChangesTests.Keys(freshAfter, next);
                foreach (AxNode n in freshAfter.Nodes)
                {
                    if (n.Kind != AxNodeKind.Document && want.Contains(afterKeys[n], StringComparison.Ordinal))
                    {
                        who += " {" + afterKeys[n] + "=" + n.Kind + ":" + (n.DomNode.IsElement ? n.DomNode.LocalName + "#" + n.DomNode.Id : "text") + " role=" + n.Role + " ignored=" + n.IsIgnored + "}";
                    }
                }
            }

            Assert.True(want == got, label + ": records " + TreeDump.FirstDifference(want, got) + who + info);
            string a = TreeDump.Of(freshAfter);
            string b = TreeDump.Of(update.Tree);
            if (a != b)
            {
                System.IO.File.WriteAllText(System.IO.Path.Combine(AppContext.BaseDirectory, "fail-" + label.Replace(' ', '_') + ".txt"), info + "\n=== fresh\n" + a + "\n=== patched\n" + b);
            }

            Assert.True(a == b, label + ": tree " + TreeDump.FirstDifference(a, b) + info);
            Tree = update.Tree;
            Styles = rr.Styles;
            Snap = next;
            Keys = nextKeys;
            return update;
        }

        private static string Normalize(string records)
        {
            var lines = new List<string>();
            foreach (string line in records.Split('\n'))
            {
                int space = line.IndexOf(' ', StringComparison.Ordinal);
                if (space > 0 && line[..space] is "added" or "addedRoots" or "removed" or "removedRoots")
                {
                    string[] items = line[(space + 1)..].TrimEnd('\r').Split(',');
                    Array.Sort(items, StringComparer.Ordinal);
                    lines.Add(line[..space] + " " + string.Join(',', items));
                }
                else
                {
                    lines.Add(line);
                }
            }

            lines.Sort(StringComparer.Ordinal);
            return string.Join('\n', lines);
        }

        public MutableNode Q(string selector) => Doc.DocumentElement.QuerySelector(selector);
    }

    [Fact]
    public void Rows_and_cells_added_removed_and_moved_in_a_table_are_patches()
    {
        Run r = Run.Start(TablePage);
        MutableNode body = r.Q("tbody");
        MutableNode row = r.Doc.CreateElement("tr");
        foreach (string text in new[] { "fig", "9" })
        {
            MutableNode td = r.Doc.CreateElement("td");
            td.AppendChild(r.Doc.CreateTextNode(text));
            row.AppendChild(td);
        }

        body.InsertBefore(row, body.FirstChild);
        AxUpdate u = r.Step("row added first");
        Assert.True(u.Tree.UpdateInfo!.Patched, u.Tree.UpdateInfo.PatchDeclined);
        // The rows after the new one are renumbered without a record; their positions are read live and equal a fresh build's (Step checked every node).
        Assert.DoesNotContain(u.Changes.Changed, c => c.Properties.Any(p => p.Property == "rowindex"));
        Assert.Equal(2, u.Tree.Nodes.First(n => n.Role == "row" && n.States.RowIndex == 2).States.RowIndex);

        MutableNode cell = r.Doc.CreateElement("td");
        cell.AppendChild(r.Doc.CreateTextNode("extra"));
        r.Q("tbody tr:nth-child(3)").AppendChild(cell);
        u = r.Step("cell appended");
        Assert.True(u.Tree.UpdateInfo!.Patched, u.Tree.UpdateInfo.PatchDeclined);

        r.Q("tbody tr:nth-child(2)").Remove();
        u = r.Step("row removed");
        Assert.True(u.Tree.UpdateInfo!.Patched, u.Tree.UpdateInfo.PatchDeclined);

        body.AppendChild(r.Q("tbody tr:nth-child(1)"));
        u = r.Step("row moved last");
        Assert.True(u.Tree.UpdateInfo!.Patched, u.Tree.UpdateInfo.PatchDeclined);

        r.Q("tbody tr:nth-child(1) td").Remove();
        u = r.Step("cell removed");
        Assert.True(u.Tree.UpdateInfo!.Patched, u.Tree.UpdateInfo.PatchDeclined);
    }

    [Fact]
    public void Positions_read_after_a_structural_patch_without_the_node_list_are_those_of_a_fresh_tree()
    {
        Run r = Run.Start(Page());
        MutableNode li = r.Doc.CreateElement("li");
        li.AppendChild(r.Doc.CreateTextNode("new"));
        r.Q("#list").InsertBefore(li, r.Q("#list").FirstChild);
        AxUpdate u = r.Step("insert");
        Assert.True(u.Tree.UpdateInfo!.Patched, u.Tree.UpdateInfo.PatchDeclined);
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
    public void Moving_nodes_with_move_before_updates_the_tree_and_records_as_a_fresh_build_would()
    {
        Run r = Run.Start(Page());
        r.Q("body").MoveBefore(r.Q("#list li:nth-child(3)"), default);
        r.Step("out of the list");
        r.Q("#list").MoveBefore(r.Q("#list li:nth-child(5)"), r.Q("#list li:first-child"));
        r.Step("reorder");
        r.Q("nav").MoveBefore(r.Q("#b"), default);
        r.Q("#h").MoveBefore(r.Q("#ed").FirstChild, default);
        r.Step("two places");
        r.Q(".box").MoveBefore(r.Q("#list"), default);
        r.Step("the list itself");
    }

    // web-platform-tests dom/nodes/moveBefore/role-updates-after-move.html
    [Fact]
    public void A_role_that_depends_on_the_ancestors_follows_a_move()
    {
        Run r = Run.Start("<!DOCTYPE html><body><header id=h>x</header><section id=s aria-label=S></section></body>");
        Assert.Contains(r.Tree.Nodes, n => n.Role == "banner");
        r.Q("#s").MoveBefore(r.Q("#h"), default);
        AxUpdate u = r.Step("into a section");
        Assert.Contains("sectionheader", u.Tree.ToChromeJson(), StringComparison.Ordinal);
        Assert.DoesNotContain(u.Tree.Nodes, n => n.Role == "banner");
    }

    [Fact]
    public void Hiding_and_showing_an_element_are_patches_that_take_its_nodes_out_and_put_them_back()
    {
        Run r = Run.Start(Page());
        r.Q("#list li:nth-child(3)").ToggleClass("hide");
        AxUpdate hidden = r.Step("hide");
        Assert.True(hidden.Tree.UpdateInfo!.Patched);
        Assert.NotEmpty(hidden.Changes.Removed);
        r.Q("#list li:nth-child(3)").ToggleClass("hide");
        AxUpdate shown = r.Step("show");
        Assert.True(shown.Tree.UpdateInfo!.Patched);
        Assert.NotEmpty(shown.Changes.Added);
        r.Q("#list").AppendChild(r.Doc.CreateElement("li"));
        Assert.True(r.Step("append").Tree.UpdateInfo!.Patched);
        r.Q("#h").SetAttribute("id", "h2");
        Assert.True(r.Step("id").Tree.UpdateInfo!.Patched);
        r.Q("#b").SetAttribute("aria-hidden", "true");
        Assert.False(r.Step("aria-hidden").Tree.UpdateInfo!.Patched);
    }

    [Fact]
    public void A_page_with_references_is_patched_and_the_readers_of_an_edit_are_read_again()
    {
        Run r = Run.Start("<!DOCTYPE html><html><body><h1 id=t>T</h1><button aria-labelledby=t>x</button><p>one</p></body></html>");
        r.Q("p").FirstChild.SetData("two");
        AxUpdate u = r.Step("refs");
        Assert.True(u.Tree.UpdateInfo!.Patched, u.Tree.UpdateInfo.PatchDeclined);
        r.Q("#t").FirstChild.SetData("Heading");
        u = r.Step("target text");
        Assert.True(u.Tree.UpdateInfo!.Patched, u.Tree.UpdateInfo.PatchDeclined);
        Assert.Contains(u.Changes.Changed, c => c.After.Role == "button" && c.Properties.Any(p => p.Property == "name"));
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
        { "labelledby target text", "<h1 id=t>T</h1><button aria-labelledby=t>x</button><p>one</p>", "#t", "text:Other", true },
        { "labelledby target id", "<h1 id=t>T</h1><button aria-labelledby=t>x</button><p>one</p>", "#t", "attr:id=u", true },
        { "describedby target hidden", "<div id=d>Help</div><button aria-describedby=d>x</button><p>one</p>", "#d", "attr:hidden=", true },
        { "owns target text", "<ul id=l aria-owns=o></ul><div id=o><span>item</span></div><p>one</p>", "#o span", "text:moved", true },
        { "activedescendant option", "<div role=listbox aria-activedescendant=o2 tabindex=0><div role=option id=o1>a</div><div role=option id=o2>b</div></div>", "#o2", "attr:class=on", false },
        { "controls target removed id", "<button aria-controls=p>x</button><div id=p>panel</div>", "#p", "attr:id=q", true },
        // Labels.
        { "label text", "<label for=i>Name</label><input id=i><p>one</p>", "label", "text:Full name", true },
        { "label control placeholder", "<label for=i>Name</label><input id=i><p>one</p>", "#i", "attr:placeholder=hint", true },
        { "wrapping label", "<label>Name <input></label><p>one</p>", "label", "text:Other ", true },
        // Positions in sets, tables, grids and lists.
        { "posinset given", "<ul><li>a</li><li>b</li><li>c</li></ul>", "li:nth-child(2)", "attr:aria-posinset=7", false },
        { "listitem class", "<ul><li>a</li><li>b</li><li>c</li></ul>", "li:nth-child(2)", "attr:class=sel", true },
        { "nested list level", "<ul><li>a<ol><li>b</li></ol></li></ul>", "ol li", "text:deeper", true },
        { "table cell text", "<table><tr><th>h</th><th>i</th></tr><tr><td>a</td><td>b</td></tr></table>", "td", "text:changed", true },
        { "table cell span", "<table><tr><th>h</th><th>i</th></tr><tr><td>a</td><td>b</td></tr></table>", "td", "attr:colspan=2", false },
        { "grid role row", "<div role=grid><div role=row><div role=gridcell>a</div><div role=gridcell>b</div></div></div>", "[role=gridcell]", "text:z", true },
        { "tab list", "<div role=tablist><div role=tab>a</div><div role=tab>b</div></div>", "[role=tab]", "text:z", false },
        // Hidden subtrees.
        { "hidden subtree", "<div id=w><p>inside</p></div><p>after</p>", "#w", "attr:hidden=", true },
        { "aria-hidden subtree", "<div id=w><button>inside</button></div><p>after</p>", "#w", "attr:aria-hidden=true", false },
        { "display none by style", "<div id=w><p>inside</p></div><p>after</p>", "#w", "attr:style=display:none", true },
        { "visibility hidden", "<div id=w><p>inside</p></div><p>after</p>", "#w", "attr:style=visibility:hidden", false },
        // Roles that depend on a name.
        { "section name", "<section aria-label=a><p>x</p></section><p>one</p>", "section", "attr:aria-label=", false },
        { "section content", "<section><h2>Head</h2><p>x</p></section>", "h2", "text:Other", true },
        // Focus order and state.
        { "tabindex positive", "<a href=#>a</a><a href=#>b</a><p>one</p>", "a", "attr:tabindex=2", false },
        { "link loses href", "<a href=#>a</a><a href=#>b</a><p>one</p>", "a", "remove:href", false },
        { "contenteditable toggled", "<div contenteditable=true>hello <b>there</b></div><p>x</p>", "div", "attr:contenteditable=false", false },
        { "input value attribute", "<input type=text value=a><p>x</p>", "input", "attr:value=b", true },
        { "details open", "<details><summary>s</summary><p>inner</p></details><p>x</p>", "details", "attr:open=", true },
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
        Assert.True(patch == u.Tree.UpdateInfo!.Patched, label + ": " + u.Tree.UpdateInfo.PatchDeclined);

        // The next edit after it, whichever way the tree was made, still gives the fresh tree.
        r.Q("#tail").FirstChild.SetData("again");
        r.Step(label + " then text");
    }

    [Fact]
    public void Adding_removing_and_moving_rows_are_patches_that_renumber_their_set()
    {
        Run r = Run.Start(Page());
        MutableNode list = r.Q("#list");
        MutableNode row = r.Doc.CreateElement("li");
        row.SetAttribute("class", "item");
        MutableNode link = r.Doc.CreateElement("a");
        link.SetAttribute("href", "/p/new");
        link.AppendChild(r.Doc.CreateTextNode("Entry new"));
        row.AppendChild(link);
        list.InsertBefore(row, r.Q("#list li:nth-child(4)"));
        AxUpdate u = r.Step("add");
        Assert.True(u.Tree.UpdateInfo!.Patched, u.Tree.UpdateInfo.PatchDeclined);
        Assert.Equal(3, u.Changes.Added.Count);
        // Members after the new one are renumbered without a record; their positions are read live.
        Assert.DoesNotContain(u.Changes.Changed, c => c.Properties.Any(p => p.Property is "setsize" or "posinset"));
        Assert.All(u.Tree.Nodes.Where(n => n.Role == "listitem" && n.DomNode.Parent.GetAttribute("id") == "list"), n => Assert.Equal(13, n.States.SetSize));

        r.Q("#list li:nth-child(2)").Remove();
        u = r.Step("remove");
        Assert.True(u.Tree.UpdateInfo!.Patched, u.Tree.UpdateInfo.PatchDeclined);
        Assert.Equal(3, u.Changes.Removed.Count);

        list.InsertBefore(r.Q("#list li:nth-child(8)"), list.FirstChild);
        u = r.Step("move");
        Assert.True(u.Tree.UpdateInfo!.Patched, u.Tree.UpdateInfo.PatchDeclined);
        Assert.NotEmpty(u.Changes.ChildLists);

        // The tree reads the same whichever way it is walked, and the next edit patches again.
        Assert.Equal(u.Tree.Nodes.Count, u.Tree.Nodes.Select(n => n.Id).Distinct().Count());
        r.Q("#ed").FirstChild.SetData("typed");
        Assert.True(r.Step("type after").Tree.UpdateInfo!.Patched);
    }

    public static TheoryData<int> Seeds() => [.. Enumerable.Range(1, 16)];

    public static TheoryData<int> MoreSeeds() => [.. Enumerable.Range(100, 120)];

    private const string FormPage =
        "<!DOCTYPE html><html lang=en><head><title>Form</title><style>.hide{display:none}.sel{font-weight:bold}.up{text-transform:uppercase}</style></head><body>" +
        "<h1 id=h>Sign up</h1><p id=hint>We never share it.</p>" +
        "<form id=f><label for=n>Name</label><input id=n type=text aria-describedby=hint>" +
        "<label>Email <input id=e type=email placeholder=you@example.com></label>" +
        "<label for=p id=pl>Password</label><input id=p type=password aria-labelledby=\"pl h\">" +
        "<div id=grp><span id=s1>Plan</span> <button id=b1 aria-labelledby=\"b1 s1\">Pro</button><button id=b2 aria-controls=extra>More</button></div>" +
        "<div id=extra><a href=/terms>Terms</a> <a href=/privacy title=Privacy>Privacy</a></div>" +
        "<input id=q type=search aria-label=Search><span id=err role=alert>Oops</span><input id=z aria-describedby=err aria-errormessage=err></form></body></html>";

    private const string TablePage =
        "<!DOCTYPE html><html><head><title>T</title><style>.sel{font-weight:bold}.hide{display:none}</style></head><body>" +
        "<table id=t><caption id=cap>Sales</caption><thead><tr><th id=h1>Item</th><th>Qty</th></tr></thead>" +
        "<tbody><tr><td>apple</td><td>3</td></tr><tr><td>pear</td><td>5</td></tr><tr><td colspan=2>total</td></tr></tbody></table>" +
        "<p id=after>after</p></body></html>";

    private const string ControlsPage =
        "<!DOCTYPE html><html lang=en><head><title>C</title><style>.hide{display:none}.sel{font-weight:bold}.up{text-transform:uppercase}</style></head><body>" +
        "<h1 id=h>Settings</h1><form id=f><fieldset id=fs><legend id=lg>Notify me</legend>" +
        "<label><input type=checkbox id=c1 name=n1 checked> Email</label><label for=c2>SMS</label><input type=checkbox id=c2 name=n2>" +
        "<div role=switch aria-checked=false tabindex=0 id=sw>Dark</div>" +
        "<input type=radio id=r1 name=g value=a checked><label for=r1>A</label><input type=radio id=r2 name=g value=b><label for=r2>B</label><input type=radio id=r3 name=g value=c required>" +
        "</fieldset><fieldset id=fs2 disabled><legend>Off</legend><input id=d1 type=text><button id=d2>x</button></fieldset>" +
        "<select id=s1 name=s><option id=o1 value=1>One</option><option id=o2 value=2 selected>Two</option><optgroup label=Grp id=og><option id=o3>Three</option></optgroup></select>" +
        "<textarea id=ta>hello</textarea><input id=nm type=number min=1 max=5 value=3><progress id=pr value=3 max=10></progress><meter id=mt value=2 max=5></meter>" +
        "<button id=bt type=submit>Save</button></form>" +
        "<details id=dt open><summary id=sm>More</summary><p id=dp>Details text</p></details><details id=dt2><summary>Closed</summary><p>Hidden text</p></details>" +
        "<figure id=fg><img src=a.png alt=pic><figcaption id=fc>Caption</figcaption></figure><p id=after>after</p></body></html>";

    private const string OwnsPage =
        "<!DOCTYPE html><html lang=en><head><title>O</title><style>.hide{display:none}.sel{font-weight:bold}</style></head><body>" +
        "<h1 id=h>Owners</h1><div id=own role=list aria-owns=i2><span role=listitem id=i1>one</span></div><div id=pool><span role=listitem id=i2>two</span><span id=i3 role=listitem>three</span></div>" +
        "<div id=own2 role=group aria-owns=\"i4 i3\"><button id=bn>go</button></div><p id=i4>four</p><p id=tail>tail <b>bold</b></p></body></html>";

    private static string BigTablePage()
    {
        var sb = new StringBuilder("<!DOCTYPE html><html><head><title>T</title><style>.sel{font-weight:bold}.hide{display:none}.b td{border:1px solid red}</style></head><body>");
        sb.Append("<table id=t><caption id=cap>Sales</caption><colgroup><col><col></colgroup><thead><tr><th scope=col>Item</th><th scope=col>Qty</th><th>Price</th></tr></thead><tbody>");
        for (int i = 0; i < 8; i++)
        {
            sb.Append("<tr><th scope=row>row ").Append(i).Append("</th><td>").Append(i).Append("</td><td class=c>").Append(i * 3).Append("</td></tr>");
        }

        sb.Append("<tr><td colspan=2>total</td><td rowspan=1>9</td></tr></tbody><tfoot><tr><td>f1</td><td>f2</td><td>f3</td></tr></tfoot></table>");
        sb.Append("<div role=grid aria-rowcount=100 id=g><div role=row aria-rowindex=5><span role=columnheader>A</span><span role=gridcell aria-colindex=3>B</span></div><div role=row><span role=gridcell>C</span><span role=gridcell>D</span></div></div>");
        sb.Append("<p id=after>after</p></body></html>");
        return sb.ToString();
    }

    private static readonly string[] RandomAttrs = ["class", "title", "data-k", "aria-label", "href", "aria-pressed", "id", "role", "tabindex", "aria-hidden", "contenteditable", "aria-busy", "for", "aria-labelledby", "aria-describedby", "aria-controls", "hidden", "colspan", "aria-live", "value", "disabled", "checked", "required", "open", "selected", "name", "readonly", "multiple", "type", "min", "max", "aria-checked", "aria-expanded", "rowspan", "scope"];
    private static readonly string[] RandomValues = ["sel", "hide", "up", "blk", "x", "true", "0", "-1", "button", "list", "h", "n", "e", "p", "pl", "hint", "err", "extra", "s1", "b1 s1", "pl h", "t", "cap", "polite", "g", "checkbox", "radio", "number", "o1 o2", "list2", "row", "false"];

    private static void RandomEdit(Run r, Random rnd, bool structure)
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

        if (els.Count == 0)
        {
            return;
        }

        MutableNode e = els[rnd.Next(els.Count)];
        int what = rnd.Next(structure ? 16 : 12);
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
            else if (what < 8)
            {
                e.ToggleClass(RandomValues[rnd.Next(4)]);
            }
            else if (what < 11)
            {
                e.SetAttribute(RandomAttrs[rnd.Next(RandomAttrs.Length)], RandomValues[rnd.Next(RandomValues.Length)]);
            }
            else if (what < 12)
            {
                e.RemoveAttribute(RandomAttrs[rnd.Next(RandomAttrs.Length)]);
            }
            else if (what < 13)
            {
                MutableNode li = r.Doc.CreateElement(e.LocalName is "li" ? "li" : "span");
                li.AppendChild(r.Doc.CreateTextNode("new " + rnd.Next(10)));
                e.Parent.InsertBefore(li, rnd.Next(2) == 0 ? e : e.NextSibling);
            }
            else if (what < 14)
            {
                e.Remove();
            }
            else if (what < 15)
            {
                MutableNode target = els[rnd.Next(els.Count)];
                target.Parent.InsertBefore(e, target);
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

    private static void RandomRun(string html, int seed, bool structure, int minPatched)
    {
        var rnd = new Random(seed);
        Run r = Run.Start(html);
        int patched = 0;
        int commits = 0;
        for (int step = 0; step < 60; step++)
        {
            for (int k = rnd.Next(1, 4); k > 0; k--)
            {
                RandomEdit(r, rnd, structure);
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

        Assert.True(commits > 20 && patched >= commits * minPatched / 100, patched + " patched of " + commits);
    }

    [Theory]
    [MemberData(nameof(Seeds))]
    public void Random_edits_give_the_fresh_tree_whether_patched_or_not(int seed) => RandomRun(Page(), seed, false, 12);

    [Theory]
    [MemberData(nameof(Seeds))]
    public void Random_edits_on_a_labelled_form_give_the_fresh_tree(int seed) => RandomRun(FormPage, seed, false, 5);

    [Theory]
    [MemberData(nameof(Seeds))]
    public void Random_edits_on_a_table_page_give_the_fresh_tree(int seed) => RandomRun(TablePage, seed, false, 0);

    [Theory]
    [MemberData(nameof(Seeds))]
    public void Random_edits_on_a_larger_table_and_grid_give_the_fresh_tree(int seed) => RandomRun(BigTablePage(), seed, false, 20);

    [Theory]
    [MemberData(nameof(Seeds))]
    public void Random_structural_edits_on_a_larger_table_and_grid_give_the_fresh_tree(int seed) => RandomRun(BigTablePage(), seed, true, 0);

    [Theory]
    [MemberData(nameof(Seeds))]
    public void Random_edits_on_controls_give_the_fresh_tree(int seed) => RandomRun(ControlsPage, seed, false, 45);

    [Theory]
    [MemberData(nameof(Seeds))]
    public void Random_structural_edits_on_controls_give_the_fresh_tree(int seed) => RandomRun(ControlsPage, seed, true, 0);

    [Theory]
    [MemberData(nameof(MoreSeeds))]
    public void Many_random_edits_on_controls_give_the_fresh_tree(int seed) => RandomRun(ControlsPage, seed, seed % 2 == 0, 0);

    [Theory]
    [MemberData(nameof(MoreSeeds))]
    public void Many_random_edits_on_tables_give_the_fresh_tree(int seed) => RandomRun(BigTablePage(), seed, seed % 2 == 0, 0);

    [Theory]
    [MemberData(nameof(Seeds))]
    public void Random_edits_on_a_page_with_aria_owns_give_the_fresh_tree(int seed) => RandomRun(OwnsPage, seed, false, 4);

    [Theory]
    [MemberData(nameof(Seeds))]
    public void Random_structural_edits_on_a_page_with_aria_owns_give_the_fresh_tree(int seed) => RandomRun(OwnsPage, seed, true, 0);

    [Fact]
    public void A_cell_or_row_edit_in_a_table_is_a_patch_and_keeps_the_positions()
    {
        Run r = Run.Start(BigTablePage());
        r.Q("tbody tr:nth-child(3) td").FirstChild.SetData("changed");
        Assert.True(r.Step("cell text").Tree.UpdateInfo!.Patched);
        r.Q("tbody tr:nth-child(4) td.c").SetAttribute("title", "x");
        Assert.True(r.Step("cell title").Tree.UpdateInfo!.Patched);
        r.Q("#cap").FirstChild.SetData("Totals");
        Assert.True(r.Step("caption").Tree.UpdateInfo!.Patched);
        r.Q("tbody tr:nth-child(2)").ToggleClass("sel");
        Assert.True(r.Step("row class").Tree.UpdateInfo!.Patched);
        r.Q("tbody tr:nth-child(2)").AppendChild(r.Doc.CreateElement("td"));
        AxUpdate u = r.Step("cell added");
        Assert.True(u.Tree.UpdateInfo!.Patched, u.Tree.UpdateInfo.PatchDeclined);
    }

    [Theory]
    [MemberData(nameof(Seeds))]
    public void Random_structural_edits_on_a_link_list_give_the_fresh_tree(int seed) => RandomRun(Page(), seed, true, 0);

    [Theory]
    [MemberData(nameof(Seeds))]
    public void Random_structural_edits_on_a_labelled_form_give_the_fresh_tree(int seed) => RandomRun(FormPage, seed, true, 0);
}
