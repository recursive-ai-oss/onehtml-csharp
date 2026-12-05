using System.Collections.Generic;
using System.Linq;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Shadow;

/// <summary>FlatChildrenChanged names the hosts and slots whose flat-tree children changed in that commit, and nothing more.</summary>
public class FlatChildrenChangeSetTests
{
    private static MutableNode Q(MutableDocument d, string id)
    {
        var stack = new Stack<MutableNode>();
        stack.Push(d.Root);
        while (stack.Count > 0)
        {
            MutableNode n = stack.Pop();
            if (n.Kind == NodeKind.Element && n.GetAttribute("id") == id)
            {
                return n;
            }

            var kids = n.Children.ToList();
            if (n.IsShadowHost)
            {
                kids.Insert(0, n.ShadowRoot);
            }

            for (int i = kids.Count - 1; i >= 0; i--)
            {
                stack.Push(kids[i]);
            }
        }

        return default;
    }

    private static MutableDocument Manual(out MutableNode s1, out MutableNode s2)
    {
        MutableDocument d = MutableDocument.Parse("<!doctype html><body><div id=h><p id=p1></p><p id=p2></p></div>");
        MutableNode root = Q(d, "h").AttachShadow(new ShadowRootInit(ShadowRootMode.Open) { SlotAssignment = SlotAssignmentMode.Manual });
        s1 = d.CreateElement("slot");
        s1.SetAttribute("id", "s1");
        s2 = d.CreateElement("slot");
        s2.SetAttribute("id", "s2");
        root.AppendChild(s1);
        root.AppendChild(s2);
        d.Commit();
        return d;
    }

    [Fact]
    public void Assigning_the_nodes_a_slot_already_has_reports_nothing()
    {
        MutableDocument d = Manual(out MutableNode s1, out _);
        s1.Assign(Q(d, "p1"), Q(d, "p2"));
        DocumentCommit c = d.Commit();
        Assert.Contains(s1, c.Changes.FlatChildrenChanged);

        s1.Assign(Q(d, "p1"), Q(d, "p2"));
        DocumentCommit again = d.Commit();
        Assert.Empty(again.Changes.FlatChildrenChanged);
        Assert.Empty(again.Changes.SlotsChanged);
    }

    [Fact]
    public void A_slot_given_nodes_and_then_its_old_ones_back_in_one_commit_reports_no_flat_change()
    {
        MutableDocument d = Manual(out MutableNode s1, out MutableNode s2);
        s1.Assign(Q(d, "p1"));
        d.Commit();

        s2.Assign(Q(d, "p1"));
        s1.Assign(Q(d, "p1"));
        DocumentCommit c = d.Commit();
        Assert.DoesNotContain(s1, c.Changes.FlatChildrenChanged);
        Assert.DoesNotContain(s2, c.Changes.FlatChildrenChanged);
    }

    [Fact]
    public void Moving_a_node_between_slots_reports_both_slots_and_no_others()
    {
        MutableDocument d = Manual(out MutableNode s1, out MutableNode s2);
        s1.Assign(Q(d, "p1"));
        d.Commit();

        s2.Assign(Q(d, "p1"));
        DocumentCommit c = d.Commit();
        Assert.Equal(2, c.Changes.FlatChildrenChanged.Count);
        Assert.Contains(s1, c.Changes.FlatChildrenChanged);
        Assert.Contains(s2, c.Changes.FlatChildrenChanged);
        Assert.DoesNotContain(Q(d, "h"), c.Changes.FlatChildrenChanged);
    }

    [Fact]
    public void An_insertion_and_its_removal_in_two_commits_are_each_reported_by_their_own_commit()
    {
        MutableDocument d = MutableDocument.Parse("<!doctype html><body><div id=h></div><div id=plain></div>");
        MutableNode h = Q(d, "h");
        MutableNode root = h.AttachShadow(new ShadowRootInit(ShadowRootMode.Open));
        MutableNode slot = d.CreateElement("slot");
        root.AppendChild(slot);
        d.Commit();
        WorkingSnapshot before = d.Snapshot();

        MutableNode x = d.CreateElement("em");
        slot.AppendChild(x);
        DocumentCommit c1 = d.Commit();
        Assert.Contains(x, c1.Changes.Inserted.Select(i => i.Node));
        Assert.Contains(slot, c1.Changes.FlatChildrenChanged);

        x.Remove();
        DocumentCommit c2 = d.Commit();
        Assert.Contains(x, c2.Changes.Removed.Select(r => r.Node));
        Assert.Contains(slot, c2.Changes.FlatChildrenChanged);
        Assert.DoesNotContain(Q(d, "plain"), c2.Changes.FlatChildrenChanged);

        // Only the combined view nets the pair out.
        Assert.Empty(d.ChangesSince(before).Inserted);
    }

    [Fact]
    public void Fallback_content_of_a_filled_slot_is_not_a_flat_tree_change()
    {
        MutableDocument d = MutableDocument.Parse("<!doctype html><body><div id=h><p id=p></p></div>");
        MutableNode root = Q(d, "h").AttachShadow(new ShadowRootInit(ShadowRootMode.Open));
        MutableNode slot = d.CreateElement("slot");
        root.AppendChild(slot);
        d.Commit();

        // Fallback content of a filled slot is not in the flat tree.
        MutableNode fb = d.CreateElement("em");
        slot.AppendChild(fb);
        DocumentCommit c = d.Commit();
        Assert.DoesNotContain(slot, c.Changes.FlatChildrenChanged);
    }
}
