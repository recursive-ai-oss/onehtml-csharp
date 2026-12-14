using System;
using System.Collections.Generic;
using System.Text;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Shadow;

public class FlatTreeTests
{
    private static Document Parse(string html) => ShadowDomModelTests.Parse(html);

    private static Node ById(Document d, string id) => ShadowDomModelTests.ById(d, id);

    private static string Flat(Document d, string id) => ShadowDomModelTests.Flat(ById(d, id));

    private static string Ids(IEnumerable<Node> nodes)
    {
        var parts = new List<string>();
        foreach (Node n in nodes)
        {
            parts.Add(n.IsElement ? (n.GetAttribute("id") ?? n.LocalName) : n.Kind == NodeKind.Text ? "\"" + n.Data.ToString() + "\"" : n.Kind.ToString());
        }

        return string.Join(" ", parts);
    }

    [Fact]
    public void The_default_slot_takes_unnamed_children_and_text_and_skips_comments()
    {
        Document d = Parse("<div id=h><template shadowrootmode=open><section id=s><slot id=sl>fallback</slot></section></template><b id=b>x</b>text<!--c--></div>");
        Assert.Equal("div#h(section#s(slot#sl(b#b(\"x\") \"text\")))", Flat(d, "h"));
        Node sl = ById(d, "sl");
        Assert.True(sl.IsSlot);
        Assert.Equal("b text", string.Join(" ", Ids(sl.AssignedNodes()).Replace("\"", string.Empty).Split(' ')));
        Assert.Equal("b", Ids(sl.AssignedElements()));
        Assert.Equal(sl, ById(d, "b").AssignedSlot);
        Assert.Equal(sl, ById(d, "b").FlatParent);
        Assert.Equal(ById(d, "s"), sl.FlatParent);
        Assert.Equal(ById(d, "h"), ById(d, "s").FlatParent);
        Assert.Equal(d.Root.FirstChild.LastChild, ById(d, "h").FlatParent);

        // The comment is unassigned and not in the flat tree.
        Node comment = ById(d, "h").LastChild;
        Assert.Equal(NodeKind.Comment, comment.Kind);
        Assert.True(comment.FlatParent.IsNull);
        Assert.True(comment.AssignedSlot.IsNull);
    }

    [Fact]
    public void Fallback_content_is_the_slots_flat_children_only_when_nothing_is_assigned()
    {
        Document d = Parse("<div id=h><template shadowrootmode=open><slot id=sl>fb<i id=i></i></slot></template></div>");
        Assert.Equal("div#h(slot#sl(\"fb\" i#i))", Flat(d, "h"));
        Node sl = ById(d, "sl");
        Assert.Empty(sl.AssignedNodes());
        Assert.Equal("\"fb\" i", Ids(sl.AssignedNodes(flatten: true)));
        Assert.Equal("i", Ids(sl.AssignedElements(flatten: true)));
        Assert.Equal(sl, ById(d, "i").FlatParent);

        // With a node assigned, the fallback leaves the flat tree.
        Document d2 = Parse("<div id=h><template shadowrootmode=open><slot id=sl>fb<i id=i></i></slot></template><u id=u></u></div>");
        Assert.Equal("div#h(slot#sl(u#u))", Flat(d2, "h"));
        Assert.True(ById(d2, "i").FlatParent.IsNull);
        Assert.True(ById(d2, "i").FlatNextSibling.IsNull);
        Assert.True(ById(d2, "i").FlatPreviousSibling.IsNull);
        Assert.Equal("u", Ids(ById(d2, "sl").AssignedNodes(flatten: true)));
    }

    [Fact]
    public void Named_slots_take_matching_children_and_only_the_first_slot_of_a_name_counts()
    {
        Document d = Parse("<div id=h><template shadowrootmode=open><slot name=a id=s1></slot><slot name=a id=s2></slot><slot id=dflt></slot></template><p slot=a id=p1></p><p slot=zzz id=p2></p><p id=p3></p><p slot=a id=p4></p></div>");
        Assert.Equal("div#h(slot#s1(p#p1 p#p4) slot#s2 slot#dflt(p#p3))", Flat(d, "h"));
        Assert.True(ById(d, "p2").AssignedSlot.IsNull);
        Assert.True(ById(d, "p2").FlatParent.IsNull);
        Assert.Equal(ById(d, "s1"), ById(d, "p4").AssignedSlot);

        Node p1 = ById(d, "p1");
        Node p4 = ById(d, "p4");
        Assert.Equal(p4, p1.FlatNextSibling);
        Assert.Equal(p1, p4.FlatPreviousSibling);
        Assert.True(p4.FlatNextSibling.IsNull);
        Assert.True(p1.FlatPreviousSibling.IsNull);
        Node s1 = ById(d, "s1");
        Assert.Equal(p1, s1.FlatFirstChild);
        Assert.Equal(p4, s1.FlatLastChild);
        Assert.True(ById(d, "s2").FlatFirstChild.IsNull);
        Assert.Equal(ById(d, "s2"), s1.FlatNextSibling);
        Assert.Equal(ById(d, "s2"), ById(d, "dflt").FlatPreviousSibling);
        Node host = ById(d, "h");
        Assert.Equal(s1, host.FlatFirstChild);
        Assert.Equal(ById(d, "dflt"), host.FlatLastChild);
        Assert.Equal(host, s1.FlatParent);

        // Names compare exactly, so case matters.
        Document c = Parse("<div id=h><template shadowrootmode=open><slot name=A id=s></slot></template><p slot=a id=p></p></div>");
        Assert.True(ById(c, "p").AssignedSlot.IsNull);
    }

    [Fact]
    public void A_slot_assigned_into_another_slot_nests_and_flattening_sees_through_it()
    {
        Document d = Parse(
            "<outer-el id=o><template shadowrootmode=open>" +
            "<inner-el id=i><template shadowrootmode=open><slot id=is name=y><em id=fb></em></slot></template><slot id=os name=x slot=y><b id=osfb></b></slot></inner-el>" +
            "</template><u id=u slot=x></u></outer-el>");
        Assert.Equal("outer-el#o(inner-el#i(slot#is(slot#os(u#u))))", Flat(d, "o"));
        Node inner = ById(d, "is");
        Node outer = ById(d, "os");
        Assert.Equal(outer, inner.FlatFirstChild);
        Assert.Equal(inner, outer.FlatParent);
        Assert.Equal(inner, outer.AssignedSlot);
        Assert.Equal("os", Ids(inner.AssignedNodes()));
        Assert.Equal("u", Ids(inner.AssignedNodes(flatten: true)));
        Assert.Equal("u", Ids(outer.AssignedNodes()));
        Assert.Equal("u", Ids(outer.AssignedElements(flatten: true)));
        Assert.Equal(outer, ById(d, "u").AssignedSlot);
        Assert.Equal(outer, ById(d, "u").FlatParent);

        // When the outer slot has nothing, its fallback shows through the inner one; the inner fallback is not used.
        Document e = Parse(
            "<outer-el id=o><template shadowrootmode=open>" +
            "<inner-el id=i><template shadowrootmode=open><slot id=is name=y><em id=fb></em></slot></template><slot id=os name=x slot=y><b id=osfb></b></slot></inner-el>" +
            "</template></outer-el>");
        Assert.Equal("outer-el#o(inner-el#i(slot#is(slot#os(b#osfb))))", Flat(e, "o"));
        Assert.Equal("osfb", Ids(ById(e, "is").AssignedNodes(flatten: true)));

        // Nothing at all assigned to the inner slot: its own fallback.
        Document f = Parse("<div id=h><template shadowrootmode=open><slot id=a><slot id=b>deep</slot><i id=i></i></slot></template></div>");
        Assert.Equal("\"deep\" i", Ids(ById(f, "a").AssignedNodes(flatten: true)));
        Assert.Equal("i", Ids(ById(f, "a").AssignedElements(flatten: true)));
    }

    [Fact]
    public void Slots_in_the_light_tree_are_not_slots()
    {
        Document d = Parse("<div id=h><slot id=ls><b id=lb>x</b></slot></div><p id=tail></p>");
        Node ls = ById(d, "ls");
        Assert.True(ls.IsSlot);
        Assert.Empty(ls.AssignedNodes());
        Assert.Empty(ls.AssignedNodes(flatten: true));
        Assert.Equal("slot#ls(b#lb(\"x\"))", Flat(d, "ls"));
        Assert.True(ById(d, "lb").AssignedSlot.IsNull);
        Assert.Equal(ls, ById(d, "lb").FlatParent);
        Assert.Equal(ById(d, "tail"), ById(d, "h").FlatNextSibling);

        // A host's light slot child is a slottable like any other node, not a slot of its own.
        Document e = Parse("<div id=h><template shadowrootmode=open><slot id=in></slot></template><slot id=lc>fb</slot></div>");
        Assert.Equal(ById(e, "in"), ById(e, "lc").AssignedSlot);
        Assert.Empty(ById(e, "lc").AssignedNodes());
        Assert.Equal("div#h(slot#in(slot#lc(\"fb\")))", Flat(e, "h"));
    }

    [Fact]
    public void Manual_assignment_mode_assigns_nothing_by_itself()
    {
        Document d = Parse("<div id=h><template shadowrootmode=open shadowrootslotassignment=manual><slot id=s></slot></template><p slot=x id=p></p><u id=u></u></div>");
        Assert.Equal(SlotAssignmentMode.Manual, ById(d, "h").ShadowRoot.SlotAssignment);
        Assert.Empty(ById(d, "s").AssignedNodes());
        Assert.True(ById(d, "u").AssignedSlot.IsNull);
        Assert.Equal("div#h(slot#s)", Flat(d, "h"));
    }

    [Fact]
    public void Whitespace_text_is_a_slottable()
    {
        Document d = Parse("<div id=h><template shadowrootmode=open><slot id=s></slot></template> <b id=b>x</b> </div>");
        Assert.Equal("div#h(slot#s(\" \" b#b(\"x\") \" \"))", Flat(d, "h"));
    }

    [Fact]
    public void Flat_descendants_walk_the_flat_tree_in_preorder()
    {
        Document d = Parse("<div id=h><template shadowrootmode=open><header id=hd><slot name=t id=st></slot></header><slot id=sd></slot></template><p slot=t id=p1><i id=i1></i></p><b id=b></b><u id=hidden slot=nope></u></div><span id=after></span>");
        Assert.Equal("hd st p1 i1 sd b", Ids(ById(d, "h").FlatDescendants));
        Assert.Equal("hd sd", Ids(ById(d, "h").FlatChildren));
        Assert.Equal("p1", Ids(ById(d, "st").FlatChildren));
        Assert.Empty(ById(d, "i1").FlatDescendants);

        // From the root: the document's flat descendants skip the unassigned node.
        string all = Ids(d.Root.FlatDescendants);
        Assert.Contains("hd st p1 i1 sd b", all);
        Assert.DoesNotContain("hidden", all);
        Assert.EndsWith("after", all, StringComparison.Ordinal);
    }

    [Fact]
    public void A_document_without_roots_has_the_plain_tree_as_its_flat_tree()
    {
        Document d = ShadowDomModelTests.Parse("<div id=a><p id=b>x</p><template><i></i></template></div>");
        Assert.Equal("div#a(p#b(\"x\") template)", Flat(d, "a"));
        Node p = ById(d, "b");
        Assert.Equal(ById(d, "a"), p.FlatParent);
        Assert.Equal(p.NextSibling, p.FlatNextSibling);
        Assert.True(p.AssignedSlot.IsNull);
    }

    [Fact]
    public void Flat_traversal_of_a_page_with_shadow_roots_allocates_nothing()
    {
        var sb = new StringBuilder("<body>");
        for (int i = 0; i < 40; i++)
        {
            sb.Append("<card-el id=c").Append(i).Append("><template shadowrootmode=open><header><slot name=t></slot></header><slot></slot></template><h2 slot=t>t</h2><p>x</p>text</card-el>");
        }

        Document d = Parse(sb.ToString());
        Node root = d.Root;
        long Pass()
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            int n = 0;
            for (int k = 0; k < 10; k++)
            {
                foreach (Node x in root.FlatDescendants)
                {
                    n += x.FlatParent.IsNull ? 0 : 1;
                    n += x.FlatFirstChild.IsNull ? 0 : 1;
                    n += x.FlatLastChild.IsNull ? 0 : 1;
                    n += x.FlatNextSibling.IsNull ? 0 : 1;
                    n += x.FlatPreviousSibling.IsNull ? 0 : 1;
                    n += x.AssignedSlot.IsNull ? 0 : 1;
                    if (x.IsSlot)
                    {
                        foreach (Node a in x.AssignedNodes(flatten: true))
                        {
                            n += a.IsNull ? 0 : 1;
                        }

                        foreach (Node a in x.AssignedElements())
                        {
                            n += a.IsNull ? 0 : 1;
                        }
                    }

                    foreach (Node c in x.FlatChildren)
                    {
                        n += c.IsNull ? 0 : 1;
                    }
                }
            }

            s_sink = n;
            return GC.GetAllocatedBytesForCurrentThread() - before;
        }

                Assert.Equal(0, AllocationProbe.Smallest(Pass));
        Assert.True(s_sink > 1000);
    }

    private static int s_sink;
}
