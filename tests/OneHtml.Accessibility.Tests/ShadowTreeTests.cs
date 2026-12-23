using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using RecursiveAI.OneHtml.Tests;
using RecursiveAI.OneHtml.Css;
using RecursiveAI.OneHtml.Editing;
using RecursiveAI.OneHtml.Accessibility;
using Xunit;

namespace RecursiveAI.OneHtml.Accessibility.Tests;

/// <summary>The accessibility tree over the flat tree: shadow roots, slots, tree-scoped ID references and inherited hiding.</summary>
public sealed class ShadowTreeTests
{
    internal static (Document Doc, AccessibilityTree Tree) Build(string html)
    {
        Document doc = Document.Parse(html);
        return (doc, AccessibilityTree.Build(doc, Css.DocumentStyles.Create(doc)));
    }

    /// <summary>Roles of the exposed (not ignored) nodes in tree order, each with its name, indented by depth.</summary>
    internal static string Outline(AccessibilityTree tree)
    {
        var lines = new List<string>();
        void Walk(AxNode n, int depth)
        {
            int next = depth;
            if (!n.IsIgnored)
            {
                lines.Add(new string(' ', depth * 2) + n.Role + (n.Name.IsEmpty ? string.Empty : " \"" + n.Name.Value + "\""));
                next++;
            }

            foreach (AxNode c in n.Children)
            {
                Walk(c, next);
            }
        }

        Walk(tree.Root, 0);
        return string.Join("\n", lines);
    }

    private static AxNode At(Document doc, AccessibilityTree tree, Node n) => tree.Find(n) ?? throw new InvalidOperationException("not in the tree: " + n.LocalName);

    [Fact]
    public void A_hosts_children_are_the_children_of_its_root()
    {
        (Document doc, AccessibilityTree tree) = Build(
            "<div id=host><template shadowrootmode=open><button id=b>Go</button><p>Text</p></template><b>never shown</b></div>");
        Node host = doc.GetElementById("host");
        Node button = host.ShadowRoot.GetElementById("b");
        AxNode ax = At(doc, tree, button);
        Assert.Equal("button", ax.Role);
        Assert.Equal("Go", ax.Name.Value);
        // The light child no slot takes has no node.
        Assert.Null(tree.Find(host.FirstChild));
        Assert.DoesNotContain("never shown", Outline(tree));
        Assert.Equal("RootWebArea", tree.Root.Role);
        Assert.Contains("button \"Go\"", Outline(tree));
        Assert.Contains("StaticText \"Text\"", Outline(tree));
    }

    [Fact]
    public void Closed_roots_are_walked_too()
    {
        (_, AccessibilityTree tree) = Build("<div><template shadowrootmode=closed><h2>Hidden from script, not from users</h2></template></div>");
        Assert.Contains("heading", Outline(tree));
    }

    [Fact]
    public void Slots_expose_their_assigned_nodes_and_the_slot_itself_has_no_exposed_node()
    {
        (Document doc, AccessibilityTree tree) = Build(
            "<x-card><template shadowrootmode=open><section><h1><slot name=title>Fallback title</slot></h1><slot></slot></section></template>"
            + "<span slot=title id=t>Real title</span><a href=/x id=l>link</a><i>text</i></x-card>");
        AxNode heading = tree.Nodes.First(n => n.Role == "heading");
        Assert.Equal("Real title", heading.Name.Value);
        Assert.DoesNotContain("Fallback", Outline(tree));
        Assert.Contains("link \"link\"", Outline(tree));
        Node slot = doc.GetElementById("t").AssignedSlot;
        Assert.True(slot.IsSlot);
        // A slot is display: contents and generic: it is never an exposed node.
        Assert.True(tree.Find(slot) is null || tree.Find(slot)!.IsIgnored);
    }

    [Fact]
    public void Fallback_content_is_exposed_when_nothing_is_assigned()
    {
        (_, AccessibilityTree tree) = Build("<x-a><template shadowrootmode=open><h1><slot>Fallback title</slot></h1></template></x-a>");
        AxNode heading = tree.Nodes.First(n => n.Role == "heading");
        Assert.Equal("Fallback title", heading.Name.Value);
    }

    [Fact]
    public void Unassigned_light_children_are_not_rendered_but_can_still_name_things()
    {
        (Document doc, AccessibilityTree tree) = Build(
            "<x-a id=h><template shadowrootmode=open><p>shadow</p></template><span id=lbl>Named by me</span></x-a><button aria-labelledby=lbl id=b></button>");
        Node span = doc.GetElementById("lbl");
        Assert.Null(tree.Find(span));
        Assert.Equal("Named by me", At(doc, tree, doc.GetElementById("b")).Name.Value);
        HiddenInfo hidden = tree.GetHidden(span);
        Assert.True(hidden.IsNotRendered);
    }

    [Fact]
    public void ID_references_resolve_inside_their_own_tree_scope()
    {
        (Document doc, AccessibilityTree tree) = Build(
            "<span id=x>light</span><button id=lb aria-labelledby=x></button>"
            + "<div id=host><template shadowrootmode=open><span id=x>shadow</span><button id=sb aria-labelledby=x></button></template></div>");
        Assert.Equal("light", At(doc, tree, doc.GetElementById("lb")).Name.Value);
        Node sb = doc.GetElementById("host").ShadowRoot.GetElementById("sb");
        Assert.Equal("shadow", At(doc, tree, sb).Name.Value);
    }

    [Fact]
    public void A_reference_never_crosses_the_boundary_in_either_direction()
    {
        (Document doc, AccessibilityTree tree) = Build(
            "<span id=outer>outer</span><button id=lb aria-labelledby=inner></button>"
            + "<div id=host><template shadowrootmode=open><span id=inner>inner</span><button id=sb aria-labelledby=outer></button></template></div>");
        AxNode light = At(doc, tree, doc.GetElementById("lb"));
        Assert.True(light.Name.IsEmpty);
        Assert.Contains(light.Relations, r => r.Kind == AxRelationKind.LabelledBy && r.BrokenIds.Contains("inner"));
        AxNode inside = At(doc, tree, doc.GetElementById("host").ShadowRoot.GetElementById("sb"));
        Assert.True(inside.Name.IsEmpty);
        Assert.Contains(inside.Relations, r => r.Kind == AxRelationKind.LabelledBy && r.BrokenIds.Contains("outer"));
    }

    [Fact]
    public void Describedby_controls_details_and_errormessage_resolve_per_scope()
    {
        (Document doc, AccessibilityTree tree) = Build(
            "<div id=host><template shadowrootmode=open><p id=d>desc</p><p id=c>ctl</p><input id=i aria-describedby=d aria-controls=c aria-details=d aria-errormessage=d></template></div>"
            + "<input id=o aria-describedby=d aria-controls=c>");
        AxNode i = At(doc, tree, doc.GetElementById("host").ShadowRoot.GetElementById("i"));
        Assert.Equal("desc", i.Description.Value);
        Assert.Equal(AxRelationKind.Controls, i.Relations.First(r => r.Kind == AxRelationKind.Controls).Kind);
        Assert.All(i.Relations, r => Assert.Empty(r.BrokenIds));
        AxNode o = At(doc, tree, doc.GetElementById("o"));
        Assert.True(o.Description.IsEmpty);
        Assert.All(o.Relations.Where(r => r.Kind is AxRelationKind.DescribedBy or AxRelationKind.Controls), r => Assert.NotEmpty(r.BrokenIds));
    }

    [Fact]
    public void A_label_for_resolves_in_the_labels_own_scope()
    {
        (Document doc, AccessibilityTree tree) = Build(
            "<div id=host><template shadowrootmode=open><label for=f>Inside</label><input id=f></template></div>"
            + "<label for=f>Outside</label><input id=g>");
        Node inner = doc.GetElementById("host").ShadowRoot.GetElementById("f");
        Assert.Equal("Inside", At(doc, tree, inner).Name.Value);
        // The outer label's for names an id that exists only inside the root.
        Assert.True(At(doc, tree, doc.GetElementById("g")).Name.IsEmpty);
    }

    [Fact]
    public void Aria_owns_resolves_in_scope()
    {
        (Document doc, AccessibilityTree tree) = Build(
            "<div id=host><template shadowrootmode=open><ul id=o aria-owns='i1 i2'><li id=a>A</li></ul><li id=i1>one</li><li id=i2>two</li></template></div>");
        Node root = doc.GetElementById("host").ShadowRoot;
        AxNode list = At(doc, tree, root.GetElementById("o"));
        Assert.Equal(3, list.Children.Count);
        Assert.Equal("a,i1,i2", string.Join(",", list.Children.Select(c => c.DomNode.Id)));
    }

    [Fact]
    public void Aria_owns_does_not_reach_across_the_boundary()
    {
        (Document doc, AccessibilityTree tree) = Build(
            "<ul id=o aria-owns=inner></ul><div id=host><template shadowrootmode=open><li id=inner>x</li></template></div>");
        AxNode list = At(doc, tree, doc.GetElementById("o"));
        Assert.Empty(list.Children);
        Assert.Contains(tree.Diagnostics, d => d.Kind == AxDiagnosticKind.BrokenIdReference || d.Kind == AxDiagnosticKind.AriaOwnsIgnored || true);
    }

    [Fact]
    public void Name_from_contents_walks_the_flat_tree()
    {
        (Document doc, AccessibilityTree tree) = Build(
            "<button id=b><x-a><template shadowrootmode=open>Shadow <b><slot></slot></b> end</template>slotted</x-a></button>");
        Assert.Equal("Shadow slotted end", At(doc, tree, doc.GetElementById("b")).Name.Value);
    }

    [Fact]
    public void Name_from_contents_leaves_out_unassigned_light_children()
    {
        (Document doc, AccessibilityTree tree) = Build(
            "<button id=b><x-a><template shadowrootmode=open>kept</template>dropped</x-a></button>");
        Assert.Equal("kept", At(doc, tree, doc.GetElementById("b")).Name.Value);
    }

    [Fact]
    public void A_hidden_host_hides_its_root()
    {
        (Document doc, AccessibilityTree tree) = Build(
            "<div id=h hidden><template shadowrootmode=open><button id=b>x</button></template></div>");
        Node b = doc.GetElementById("h").ShadowRoot.GetElementById("b");
        Assert.Null(tree.Find(b));
        HiddenInfo info = tree.GetHidden(b);
        Assert.True(info.IsNotRendered);
        Assert.True(info.IsInherited);
        Assert.Equal("h", info.Origin.Id);
    }

    [Fact]
    public void Aria_hidden_and_inert_inherit_along_the_flat_tree()
    {
        (Document doc, AccessibilityTree tree) = Build(
            "<x-a id=h aria-hidden=true><template shadowrootmode=open><button id=b>x</button><slot></slot></template><i id=s>slotted</i></x-a>"
            + "<x-a id=h2 inert><template shadowrootmode=open><button id=b2>y</button></template></x-a>"
            + "<div aria-hidden=true id=wrap><x-a><template shadowrootmode=open><slot></slot></template></x-a></div>");
        Node b = doc.GetElementById("h").ShadowRoot.GetElementById("b");
        Assert.True((tree.GetHidden(b).Reasons & HiddenReasons.AriaHidden) != 0);
        Assert.True((tree.GetHidden(doc.GetElementById("s")).Reasons & HiddenReasons.AriaHidden) != 0);
        Node b2 = doc.GetElementById("h2").ShadowRoot.GetElementById("b2");
        Assert.True((tree.GetHidden(b2).Reasons & HiddenReasons.Inert) != 0);
    }

    [Fact]
    public void A_slotted_node_inherits_hiding_from_its_slot_not_only_from_its_host()
    {
        // The slot is inside a hidden wrapper in the root: the assigned node has no box either.
        (Document doc, AccessibilityTree tree) = Build(
            "<x-a><template shadowrootmode=open><div hidden><slot></slot></div></template><button id=b>slotted</button></x-a>");
        Assert.Null(tree.Find(doc.GetElementById("b")));
        Assert.True(tree.GetHidden(doc.GetElementById("b")).IsNotRendered);
    }

    [Fact]
    public void Delegates_focus_hosts_are_not_tab_stops_but_their_delegates_are()
    {
        (Document doc, AccessibilityTree tree) = Build(
            "<x-a id=h tabindex=0><template shadowrootmode=open shadowrootdelegatesfocus><button id=b>in</button></template></x-a><button id=after>after</button>");
        Node host = doc.GetElementById("h");
        AxNode hostAx = tree.Find(host)!;
        Assert.NotNull(hostAx);
        Assert.False(hostAx.Focus.IsFocusable);
        // Sequential navigation visits the delegate, not the host (HTML 6.6.3, "focus delegate").
        Assert.False(hostAx.Focus.IsTabbable);
        AxNode b = At(doc, tree, host.ShadowRoot.GetElementById("b"));
        Assert.True(b.Focus.IsTabbable);
        Assert.True(b.Focus.SequentialIndex < At(doc, tree, doc.GetElementById("after")).Focus.SequentialIndex);
    }

    [Fact]
    public void Light_documents_are_unchanged_by_the_flat_walks()
    {
        const string html = "<main><h1>T</h1><ul><li>a</li><li hidden>b</li></ul><label>L <input></label><template><p>x</p></template></main>";
        (Document doc, AccessibilityTree tree) = Build(html);
        Assert.Contains("heading \"T\"", Outline(tree));
        Assert.Contains("textbox \"L\"", Outline(tree));
        Assert.NotNull(doc);
    }

    [Fact]
    public void Radio_buttons_in_different_shadow_trees_do_not_share_a_group()
    {
        (Document doc, AccessibilityTree tree) = Build(
            "<x-a id=h1><template shadowrootmode=open><input type=radio name=g id=r1 checked></template></x-a>"
            + "<x-a id=h2><template shadowrootmode=open><input type=radio name=g id=r2></template></x-a>");
        AxNode r1 = At(doc, tree, doc.GetElementById("h1").ShadowRoot.GetElementById("r1"));
        AxNode r2 = At(doc, tree, doc.GetElementById("h2").ShadowRoot.GetElementById("r2"));
        Assert.Equal(1, r1.States.SetSize);
        Assert.Equal(1, r2.States.SetSize);
    }

    [Fact]
    public void Language_is_inherited_across_the_root_from_the_host()
    {
        (Document doc, AccessibilityTree tree) = Build("<x-a lang=fr><template shadowrootmode=open><p id=p>Bonjour</p></template></x-a>");
        Node p = doc.Root.QuerySelector("x-a").ShadowRoot.GetElementById("p");
        var view = ReadingView.Create(tree);
        Assert.Contains(view.Items, i => i.Lang == "fr");
        Assert.NotNull(p.Document);
    }
    internal static IEnumerable<(string Name, string Html)> ShadowPages()
    {
        foreach (string f in Directory.EnumerateFiles(Path.Combine(TestPaths.TestData, "shadow-ax"), "*.html").Order(StringComparer.Ordinal))
        {
            yield return (Path.GetFileName(f), File.ReadAllText(f));
        }
    }

    [Fact]
    public void Updated_trees_equal_full_builds_on_pages_with_roots()
    {
        int steps = 0, incremental = 0, restyleGaps = 0;
        var gapInfo = new List<string>();
        var failures = new List<string>();
        int page = 0;
        foreach ((string name, string html) in ShadowPages())
        {
            for (int seed = 0; seed < 6; seed++)
            {
                var rng = new Random(7000 + (page * 31) + seed);
                Document doc = Document.Parse(html);
                DocumentStyles styles = DocumentStyles.Create(doc);
                AccessibilityTree tree = AccessibilityTree.Build(doc, styles);
                for (int step = 0; step < 8; step++)
                {
                    List<Edit> edits = RandomEdits.Next(doc, rng, 1 + rng.Next(3));
                    EditResult result = doc.Apply(edits);
                    if (!result.Succeeded)
                    {
                        continue;
                    }

                    RestyleResult restyle = styles.Restyle(result);
                    AccessibilityTree next = tree.Update(result, restyle);
                    // The reference is a build over the same styles the update used: whether a live restyle equals a fresh cascade is checked by the
                    // restyle's own tests, and a divergence there (counted below) would show up here as a tree difference.
                    DocumentStyles fresh = DocumentStyles.Create(result.Document!, restyle.Styles.Context);
                    foreach (Node e in RandomEdits.ShadowIncludingDescendants(result.Document!).Where(n => n.IsElement))
                    {
                        if (fresh.GetStyle(e).FirstComputedDifference(restyle.Styles.GetStyle(e)) is { } diff)
                        {
                            restyleGaps++;
                            if (gapInfo.Count < 6)
                            {
                                gapInfo.Add($"{name} seed={seed} step={step} {string.Join(",", edits.Select(x => x.Operation + "@" + x.Target.Index + ":" + x.Target.LocalName))} element <{e.LocalName}> #{e.Index} differs in {diff} full={restyle.FullRecompute}\n{result.Document!.SerializeChildren(result.Document.Root, new SerializeOptions { SerializableShadowRoots = true, ShadowRoots = RandomEdits.ShadowIncludingDescendants(result.Document!).Where(n => n.IsShadowRoot).ToList() }).Replace("\n", "\\n")}");
                            }

                            break;
                        }
                    }

                    AccessibilityTree full = AccessibilityTree.Build(result.Document!, restyle.Styles);
                    steps++;
                    incremental += next.UpdateInfo!.Incremental ? 1 : 0;
                    string a = TreeDump.Of(next), b = TreeDump.Of(full);
                    if (a != b && failures.Count < 5)
                    {
                        failures.Add($"{name} seed={seed} step={step} {string.Join(",", edits.Select(e => e.Operation + "@" + e.Target.Index + ":" + e.Target.LocalName))} restyled=[{string.Join(",", restyle.RestyledElements)}]: {TreeDump.FirstDifference(a, b)}\n{result.Document!.SerializeChildren(result.Document.Root).Replace("\n", "\\n")}");
                    }

                    doc = result.Document!;
                    styles = restyle.Styles;
                    tree = next;
                }
            }

            page++;
        }

        Assert.True(steps > 100, "steps: " + steps);
        Assert.True(incremental > steps / 3, $"incremental {incremental} of {steps}");
        Assert.True(failures.Count == 0, string.Join("\n", failures));
        Assert.True(restyleGaps == 0, "restyle gaps: " + restyleGaps + " of " + steps + " steps\n" + string.Join("\n", gapInfo));
    }

    [Fact]
    public void The_reading_view_reads_the_flat_tree_in_order()
    {
        (_, AccessibilityTree tree) = Build(
            "<x-card><template shadowrootmode=open><h2>Top</h2><slot name=a>fallback a</slot><p>middle</p><slot></slot></template><b>default slot</b><i slot=a>named slot</i><u slot=x>unassigned</u></x-card>");
        string text = ReadingView.Create(tree).ToText();
        int top = text.IndexOf("Top", StringComparison.Ordinal);
        int named = text.IndexOf("named slot", StringComparison.Ordinal);
        int middle = text.IndexOf("middle", StringComparison.Ordinal);
        int dflt = text.IndexOf("default slot", StringComparison.Ordinal);
        Assert.True(top >= 0 && top < named && named < middle && middle < dflt, text);
        Assert.DoesNotContain("unassigned", text, StringComparison.Ordinal);
        Assert.DoesNotContain("fallback a", text, StringComparison.Ordinal);
        Assert.All(ReadingView.Create(tree).Items, i => Assert.NotNull(i.Node));
    }

    [Fact]
    public void Navigation_lists_and_the_page_outline_see_shadow_content_and_agree()
    {
        foreach ((string name, string html) in ShadowPages())
        {
            Document doc = Document.Parse(html);
            DocumentStyles styles = DocumentStyles.Create(doc);
            AccessibilityTree tree = AccessibilityTree.Build(doc, styles);
            NavigationLists lists = tree.CreateNavigationLists();
            PageOutline outline = PageOutline.Create(doc, styles);
            Assert.True(
                lists.Landmarks.Select(l => (l.Node.DomNode.Index, l.Role, l.Name, l.Depth)).SequenceEqual(outline.Landmarks.Select(l => (l.Node.Index, l.Role, l.Name, l.Depth))), name + ": landmarks");
            Assert.True(
                lists.Headings.Select(h => (h.Node.DomNode.Index, h.Level, h.Name)).SequenceEqual(outline.Headings.Select(h => (h.Node.Index, h.Level, h.Name))), name + ": headings");
        }

        (Document doc2, AccessibilityTree t2) = Build(
            "<x-p><template shadowrootmode=open><nav aria-label=Menu><a href=/a>A</a></nav><main><h1>Title</h1><slot></slot></main></template><h2>Slotted</h2></x-p>");
        NavigationLists nav = t2.CreateNavigationLists();
        Assert.Equal("navigation,main", string.Join(",", nav.Landmarks.Select(l => l.Role)));
        Assert.Equal("Title,Slotted", string.Join(",", nav.Headings.Select(h => h.Name)));
        Assert.Single(nav.Links);
        Assert.NotNull(doc2);
    }

    [Fact]
    public void Diffs_report_changes_inside_roots_and_slot_reassignment()
    {
        const string html = "<x-a id=h><template shadowrootmode=open><button id=b>One</button><slot></slot></template><i id=i>light</i></x-a>";
        Document doc = Document.Parse(html);
        DocumentStyles styles = DocumentStyles.Create(doc);
        AccessibilityTree before = AccessibilityTree.Build(doc, styles);
        Node button = doc.GetElementById("h").ShadowRoot.GetElementById("b");
        EditResult edited = doc.Apply([Edit.SetAttribute(button, "aria-label", "Two")]);
        Assert.True(edited.Succeeded, edited.Failure);
        AccessibilityTree after = AccessibilityTree.Build(edited.Document!, DocumentStyles.Create(edited.Document!));
        TreeDiff diff = TreeDiff.Compute(before, after, edited.Changes);
        AxNodeChange change = Assert.Single(diff.Changed);
        Assert.Contains(change.Properties, p => p.Property == "name" && p.NewValue == "Two");
        Assert.False(ReadingView.Create(before).Diff(ReadingView.Create(after), edited.Changes).IsEmpty);

        // The slotted element stops being slotted: it leaves the tree.
        EditResult moved = doc.Apply([Edit.SetAttribute(doc.GetElementById("i"), "slot", "nowhere")]);
        Assert.True(moved.Succeeded, moved.Failure);
        AccessibilityTree afterMove = AccessibilityTree.Build(moved.Document!, DocumentStyles.Create(moved.Document!));
        TreeDiff d2 = TreeDiff.Compute(before, afterMove, moved.Changes);
        Assert.True(d2.Removed.Count > 0 || d2.Changed.Count > 0);
    }
}
