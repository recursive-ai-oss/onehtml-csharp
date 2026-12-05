using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Mutation;

/// <summary>Inline-style coalescing rules and the hostile-caller limits of the working layer, one named case each.</summary>
[Collection(SerialRun.Name)]
public class MutableStyleAndLimitTests
{
    private static MutableDocument Doc(string body, MutableDocumentOptions? options = null) => MutableDocumentTests.Doc(body, options);

    private static string Entries(DocumentChanges c) =>
        string.Join(";", c.InlineStyles.Select(s => s.Property + ":" + (s.Old ?? "~") + ">" + (s.New ?? "~")));

    // ---- inline styles ----

    [Fact]
    public void A_property_set_on_an_element_without_style_is_one_inline_entry_and_one_attribute_delta()
    {
        MutableDocument d = Doc("<p id=p></p>");
        MutableNode p = MutableDocumentTests.Find(d, "p");
        p.SetStyleProperty("Color", "red");
        DocumentChanges c = d.Commit().Changes;
        Assert.Equal("color:~>red", Entries(c));
        Assert.Contains("red", p.GetAttribute("style"), StringComparison.Ordinal);
        Assert.Single(c.Attributes);
        Assert.Equal("style", c.Attributes[0].Deltas[0].LocalName);
        Assert.Null(c.Attributes[0].Deltas[0].Old);
        Assert.Equal(StyleImpact.Attributes, c.Impact);
    }

    [Fact]
    public void Setting_a_property_twice_keeps_the_first_old_and_the_last_new_value()
    {
        MutableDocument d = Doc("<p id=p style='color:red'></p>");
        MutableNode p = MutableDocumentTests.Find(d, "p");
        p.SetStyleProperty("color", "blue");
        p.SetStyleProperty("color", "green");
        Assert.Equal("color:red>green", Entries(d.Commit().Changes));
    }

    [Fact]
    public void Setting_a_property_and_restoring_it_is_nothing()
    {
        MutableDocument d = Doc("<p id=p style='color:red; margin:1px'></p>");
        MutableNode p = MutableDocumentTests.Find(d, "p");
        string before = p.GetAttribute("style")!;
        p.SetStyleProperty("color", "blue");
        p.SetStyleProperty("color", "red");
        DocumentChanges c = d.Commit().Changes;
        Assert.Empty(c.InlineStyles);
        Assert.Empty(c.Attributes);
        Assert.Equal(before, p.GetAttribute("style"));
        Assert.True(c.IsEmpty);
    }

    [Fact]
    public void Removing_a_property_and_a_missing_one()
    {
        MutableDocument d = Doc("<p id=p style='color:red;margin:1px'></p>");
        MutableNode p = MutableDocumentTests.Find(d, "p");
        p.RemoveStyleProperty("nothing");
        Assert.False(d.HasPendingChanges);
        p.RemoveStyleProperty("COLOR");
        Assert.Equal("color:red>~", Entries(d.Commit().Changes));
        Assert.DoesNotContain("color", p.GetAttribute("style"), StringComparison.Ordinal);
        Assert.Contains("margin:1px", p.GetAttribute("style"), StringComparison.Ordinal);
    }

    [Fact]
    public void Important_is_part_of_the_value_and_changing_only_priority_is_a_change()
    {
        MutableDocument d = Doc("<p id=p style='color:red'></p>");
        MutableNode p = MutableDocumentTests.Find(d, "p");
        p.SetStyleProperty("color", "red", important: true);
        Assert.Equal("color:red>red !important", Entries(d.Commit().Changes));
        p.SetStyleProperty("color", "red");
        Assert.Equal("color:red !important>red", Entries(d.Commit().Changes));
    }

    [Fact]
    public void A_whole_style_attribute_write_is_listed_per_property_and_in_attributes()
    {
        MutableDocument d = Doc("<p id=p style='color:red;margin:1px'></p>");
        MutableNode p = MutableDocumentTests.Find(d, "p");
        p.SetStyleProperty("opacity", "0.5");
        p.SetAttribute("style", "color:red;margin:2px");
        DocumentChanges c = d.Commit().Changes;
        Assert.Equal(["margin:1px>2px"], c.InlineStyles.Select(s => s.Property + ":" + s.Old + ">" + s.New));
        Assert.Single(c.Attributes);
        Assert.Equal("margin:1px>2px", Entries(c));
    }

    [Fact]
    public void A_style_attribute_removed_lists_every_property_as_removed()
    {
        MutableDocument d = Doc("<p id=p style='color:red;margin:1px'></p>");
        MutableDocumentTests.Find(d, "p").RemoveAttribute("style");
        Assert.Equal(["color:red>~", "margin:1px>~"], Entries(d.Commit().Changes).Split(';').Order(StringComparer.Ordinal));
    }

    [Fact]
    public void Style_edits_on_inserted_removed_and_text_nodes_are_not_listed()
    {
        MutableDocument d = Doc("<p id=p></p><b id=b style='color:red'></b>");
        MutableNode n = d.CreateElement("i");
        n.SetStyleProperty("color", "red");
        MutableDocumentTests.Find(d, "p").AppendChild(n);
        MutableNode b = MutableDocumentTests.Find(d, "b");
        b.SetStyleProperty("color", "blue");
        b.Remove();
        DocumentChanges c = d.Commit().Changes;
        Assert.Empty(c.InlineStyles);
        Assert.Single(c.Inserted);
        Assert.Single(c.Removed);
    }

    [Fact]
    public void Style_properties_over_several_commits_merge_with_ChangesSince()
    {
        MutableDocument d = Doc("<p id=p style='color:red'></p>");
        WorkingSnapshot s0 = d.Snapshot();
        MutableNode p = MutableDocumentTests.Find(d, "p");
        p.SetStyleProperty("color", "blue");
        d.Commit();
        p.SetStyleProperty("color", "green");
        p.SetStyleProperty("margin", "1px");
        d.Commit();
        Assert.Equal("color:red>green;margin:~>1px", Entries(d.ChangesSince(s0)));
        WorkingSnapshot s2 = d.Snapshot();
        p.SetStyleProperty("color", "red");
        d.Commit();
        Assert.Equal("margin:~>1px", Entries(d.ChangesSince(s0)));
        Assert.Equal("color:green>red", Entries(d.ChangesSince(s2)));
    }

    // ---- limits ----

    private static void AssertUnchanged(MutableDocument d, int nodes)
    {
        Assert.Equal(nodes, d.NodeCount);
        Assert.True(d.Commit().IsEmpty);
    }

    [Fact]
    public void The_node_limit_counts_detached_nodes_and_Release_gives_slots_back()
    {
        MutableDocument d = Doc("", new MutableDocumentOptions { MaxNodes = 40 });
        var made = new List<MutableNode>();
        DomException ex = Assert.Throws<DomException>(() =>
        {
            for (int i = 0; i < 1000; i++)
            {
                made.Add(d.CreateElement("div"));
            }
        });
        Assert.Equal(DomExceptionKind.LimitExceeded, ex.Kind);
        Assert.Equal(40, d.NodeCount);
        Assert.Throws<DomException>(() => d.CreateTextNode("x"));
        Assert.Throws<DomException>(() => d.CreateElement("p").AppendChild(d.CreateElement("b")));
        Assert.Equal(40, d.NodeCount);
        foreach (MutableNode n in made.Take(10))
        {
            d.Release(n);
        }

        d.Commit();
        Assert.Equal(30, d.NodeCount);
        for (int i = 0; i < 10; i++)
        {
            d.CreateElement("span");
        }

        Assert.Throws<DomException>(() => d.CreateElement("span"));
    }

    [Fact]
    public void Parsing_a_document_larger_than_the_node_limit_fails_cleanly()
    {
        var ex = Assert.Throws<DomException>(() => MutableDocument.Parse("<ul>" + string.Concat(Enumerable.Repeat("<li>x", 100)) + "</ul>", null, new MutableDocumentOptions { MaxNodes = 50 }));
        Assert.Equal(DomExceptionKind.LimitExceeded, ex.Kind);
    }

    [Fact]
    public void Inserting_past_the_depth_limit_fails_and_changes_nothing()
    {
        MutableDocument d = Doc("<div id=a></div><div id=b></div>", new MutableDocumentOptions { MaxDepth = 30 });
        MutableNode top = MutableDocumentTests.Find(d, "a");
        MutableNode cur = top;
        for (int i = 0; i < 15; i++)
        {
            MutableNode c = d.CreateElement("div");
            cur.AppendChild(c);
            cur = c;
        }

        MutableNode other = MutableDocumentTests.Find(d, "b");
        MutableNode deep = other;
        for (int i = 0; i < 15; i++)
        {
            MutableNode c = d.CreateElement("span");
            deep.AppendChild(c);
            deep = c;
        }

        d.Commit();
        int nodes = d.NodeCount;
        // The whole deep subtree of b moved under the deepest node of a would be 4 + 15 + 16 deep.
        DomException ex = Assert.Throws<DomException>(() => cur.AppendChild(other));
        Assert.Equal(DomExceptionKind.LimitExceeded, ex.Kind);
        Assert.Equal(MutableDocumentTests.Find(d, "b").Parent.LocalName, other.Parent.LocalName);
        Assert.False(d.HasPendingChanges);
        AssertUnchanged(d, nodes);
        // A single leaf under the same node is fine.
        cur.AppendChild(d.CreateElement("i"));
        Assert.True(d.HasPendingChanges);
    }

    [Fact]
    public void A_deep_chain_is_built_snapshotted_serialized_cloned_and_moved_without_recursion()
    {
        const int Depth = 100_000;
        var d = MutableDocument.Create(Document.Parse("<!doctype html><html><body><div id=a></div><div id=b></div></body></html>"), new MutableDocumentOptions { MaxDepth = Depth + 100 });
        MutableNode a = MutableDocumentTests.Find(d, "a");
        // Built from the inside out, so the depth check on each insertion is O(1) (it walks up from the new parent).
        MutableNode top = d.CreateElement("div");
        for (int i = 1; i < Depth; i++)
        {
            MutableNode up = d.CreateElement("div");
            up.AppendChild(top);
            top = up;
        }

        a.AppendChild(top);
        DocumentCommit commit = d.Commit();
        WorkingSnapshot s = commit.Snapshot;
        Assert.True(s.Document.NodeCount > Depth);
        string html = d.SerializeNode(a);
        Assert.True(html.Length > Depth * 11);
        Assert.Equal(html, s.Document.SerializeNode(s.Document.GetNode(s.ToNode(a).Index)));
        MutableNode copy = d.CloneNode(a, deep: true);
        Assert.Equal(html, d.SerializeNode(copy));
        MutableNode b = MutableDocumentTests.Find(d, "b");
        b.AppendChild(a);
        d.Commit();
        Assert.Equal(html, d.SerializeNode(a));
        // The clone is detached; dropping it frees its slots without recursion.
        d.Release(copy);
        d.Commit();
        a.Remove();
        d.Commit();
        d.Snapshot();
    }

    [Fact]
    public void The_attribute_limits_fail_before_anything_changes()
    {
        MutableDocument d = Doc("<p id=p a=1 b=2></p>", new MutableDocumentOptions { MaxAttributesPerElement = 4, MaxTotalAttributes = 1000 });
        MutableNode p = MutableDocumentTests.Find(d, "p");
        p.SetAttribute("c", "3");
        Assert.Throws<DomException>(() => p.SetAttribute("d", "4"));
        Assert.Null(p.GetAttribute("d"));
        p.SetAttribute("a", "9");
        Assert.Equal("9", p.GetAttribute("a"));
        Assert.Throws<DomException>(() => p.ToggleAttribute("e"));
        Assert.Equal(4, p.Attributes.Count);
    }

    [Fact]
    public void The_total_attribute_limit_counts_every_element()
    {
        MutableDocument d = Doc("", new MutableDocumentOptions { MaxTotalAttributes = 20 });
        var ex = Assert.Throws<DomException>(() =>
        {
            for (int i = 0; i < 100; i++)
            {
                MutableNode e = d.CreateElement("i");
                e.SetAttribute("x", "1");
            }
        });
        Assert.Equal(DomExceptionKind.LimitExceeded, ex.Kind);
    }

    [Fact]
    public void A_value_longer_than_the_limit_is_refused_and_the_old_value_stays()
    {
        MutableDocument d = Doc("<p id=p title=short></p>", new MutableDocumentOptions { MaxValueLength = 100 });
        MutableNode p = MutableDocumentTests.Find(d, "p");
        Assert.Throws<DomException>(() => p.SetAttribute("title", new string('x', 101)));
        Assert.Equal("short", p.GetAttribute("title"));
        Assert.Throws<DomException>(() => d.CreateTextNode(new string('x', 101)));
        Assert.Throws<DomException>(() => p.SetTextContent(new string('x', 101)));
        Assert.Throws<DomException>(() => p.SetStyleProperty("color", new string('x', 101)));
        p.SetAttribute("title", new string('x', 100));
        Assert.False(MutableDocumentTests.Find(d, "p").IsNull);
    }

    [Fact]
    public void Rewriting_one_attribute_forever_stays_within_the_live_character_limit()
    {
        // 200,000 rewrites of a 1,000-character value would use 200 MB of pool if dead characters were never compacted.
        MutableDocument d = Doc("<p id=p></p>", new MutableDocumentOptions { MaxValueStoreChars = 50_000 });
        MutableNode p = MutableDocumentTests.Find(d, "p");
        string[] values = [new string('a', 1000), new string('b', 1000)];
        long before = GC.GetTotalMemory(true);
        for (int i = 0; i < 200_000; i++)
        {
            p.SetAttribute("data-x", values[i & 1]);
            if (i % 1000 == 0)
            {
                d.Commit();
            }
        }

        d.Commit();
        d.Snapshot();
        long after = GC.GetTotalMemory(true);
        Assert.True(after - before < 20_000_000, "grew by " + (after - before).ToString(CultureInfo.InvariantCulture));
        Assert.Equal(values[1], p.GetAttribute("data-x"));
        // Live characters over the limit are refused.
        MutableDocument e = Doc("<p id=p></p>", new MutableDocumentOptions { MaxValueStoreChars = 3000 });
        MutableNode q = MutableDocumentTests.Find(e, "p");
        q.SetAttribute("a", new string('x', 1000));
        q.SetAttribute("b", new string('x', 1000));
        Assert.Throws<DomException>(() =>
        {
            q.SetAttribute("c", new string('x', 1000));
            q.SetAttribute("d", new string('x', 1000));
        });
    }

    [Fact]
    public void Fragment_markup_is_bounded_by_the_fragment_limits()
    {
        MutableDocument d = Doc("<div id=a></div>", new MutableDocumentOptions { FragmentLimits = new ParseLimits { MaxNodes = 10 } });
        MutableNode a = MutableDocumentTests.Find(d, "a");
        string deep = string.Concat(Enumerable.Repeat("<b>", 50)) ;
        Assert.Throws<HtmlLimitExceededException>(() => a.SetInnerHtml(deep));
        Assert.False(d.HasPendingChanges);
    }

    [Fact]
    public void Template_content_import_clone_and_ReplaceChildren_work_and_are_in_snapshots()
    {
        MutableDocument d = Doc("<template id=t><b>x</b></template><ul id=u><li>1</li></ul>");
        MutableNode t = MutableDocumentTests.Find(d, "t");
        MutableNode u = MutableDocumentTests.Find(d, "u");
        Assert.False(t.TemplateContent.IsNull);
        t.TemplateContent.AppendChild(d.CreateElement("i"));
        MutableNode copy = d.CloneNode(t, deep: true);
        Assert.False(copy.TemplateContent.IsNull);
        Assert.Equal(d.SerializeNode(t), d.SerializeNode(copy));
        MutableNode imported = d.Import(d.Snapshot().Document.GetElementById("u"), deep: true);
        Assert.Equal(d.SerializeNode(u), d.SerializeNode(imported));
        u.ReplaceChildren([d.CreateElement("li"), d.CreateTextNode("z")]);
        DocumentCommit c = d.Commit();
        Assert.Single(c.Changes.ChildListChanged);
        Assert.Single(c.Changes.Removed);
        Assert.Equal(2, c.Changes.Inserted.Count);
        Assert.Equal("<ul id=\"u\"><li></li>z</ul>", d.SerializeNode(u));
        Assert.Equal(d.SerializeNode(t), c.Snapshot.Document.SerializeNode(c.Snapshot.ToNode(t)));
        Assert.Equal(d.SerializeChildren(t.TemplateContent), c.Snapshot.Document.SerializeChildren(c.Snapshot.ToNode(t.TemplateContent)));
    }

    [Fact]
    public void Nodes_of_another_document_and_stale_nodes_are_refused()
    {
        MutableDocument d = Doc("<div id=a></div>");
        MutableDocument e = Doc("<div id=a></div>");
        // A node of another document is adopted, not refused.
        MutableNode foreign = e.CreateElement("p");
        MutableNode adopted = MutableDocumentTests.Find(d, "a").AppendChild(foreign);
        Assert.Same(d, adopted.Document);
        Assert.True(foreign.IsStale);
        // Reads and writes that name a node of another document still refuse it.
        Assert.Equal(DomExceptionKind.WrongDocument, Assert.Throws<DomException>(() => d.SerializeNode(e.Root)).Kind);
        MutableNode n = d.CreateElement("p");
        d.Release(n);
        Assert.True(n.IsStale);
        Assert.Equal(DomExceptionKind.StaleNode, Assert.Throws<DomException>(() => MutableDocumentTests.Find(d, "a").AppendChild(n)).Kind);
        Assert.Equal(DomExceptionKind.StaleNode, Assert.Throws<DomException>(() => n.SetAttribute("x", "y")).Kind);
    }
}
