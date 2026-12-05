using System.Collections.Generic;
using System.Linq;
using RecursiveAI.OneHtml.Mutation;
using Xunit;
using static RecursiveAI.OneHtml.Tests.Shadow.Wpt.WptTree;

namespace RecursiveAI.OneHtml.Tests.Shadow.Wpt;

/// <summary>shadow-dom/slots.html, slots-fallback*.html, HTMLSlotElement-interface.html, Slottable-mixin.html and relatives, translated.</summary>
public class WptShadowSlotTests
{
    [Fact]
    [WptShadow("shadow-dom/slots.html")]
    public void Slots_html()
    {
        // Basic, open and closed
        WptTree n = Create("<div id=test_basic><div id=host><template data-mode=open><slot id=s1 name=slot1></slot></template><div id=c1 slot=slot1></div></div></div>");
        Assert.Equal(n["s1"], n["c1"].GetAssignedSlot(true));
        Eq(n["s1"].GetAssignedNodes(), n["c1"]);
        Eq(n["s1"].GetAssignedElements(), n["c1"]);

        n = Create("<div id=test_basic_closed><div id=host><template data-mode=closed><slot id=s1 name=slot1></slot></template><div id=c1 slot=slot1></div></div></div>");
        Assert.True(AssignedSlot(n["c1"]).IsNull);
        Eq(n["s1"].GetAssignedNodes(), n["c1"]);
        Eq(n["s1"].GetAssignedElements(), n["c1"]);

        // Slots not in a shadow tree
        n = Create("<div id=test_slot_not_in_shadow><slot id=s1></slot></div>");
        Eq(n["s1"].GetAssignedNodes());
        Eq(n["s1"].GetAssignedElements());
        n = Create("<div id=t><slot id=s1><div id=c1></div></slot><slot id=s2><div id=c2></div><slot id=s3><div id=c3_1></div><div id=c3_2></div></slot></slot></div>");
        foreach (string c in new[] { "c1", "c2", "c3_1", "c3_2" })
        {
            Assert.True(AssignedSlot(n[c]).IsNull);
        }

        foreach (string s in new[] { "s1", "s2", "s3" })
        {
            Eq(n[s].GetAssignedNodes());
            Eq(n[s].GetAssignedNodes(true));
        }

        // Name matching, no direct host child, default slot, slot in slot
        n = Create("<div id=t><div id=host><template data-mode=open><slot id=s1 name=slot1></slot><slot id=s2 name=slot2></slot><slot id=s3 name=xxx></slot></template><div id=c1 slot=slot1></div><div id=c2 slot=slot2></div><div id=c3 slot=yyy></div></div></div>");
        Assert.Equal(n["s1"], AssignedSlot(n["c1"]));
        Assert.Equal(n["s2"], AssignedSlot(n["c2"]));
        Assert.True(AssignedSlot(n["c3"]).IsNull);

        n = Create("<div id=t><div id=host><template data-mode=open><slot id=s1 name=slot1></slot><slot id=s2 name=slot1></slot></template><div id=c1 slot=slot1></div><div id=c2 slot=slot1></div><div><div id=c3 slot=slot1></div></div></div></div>");
        Assert.Equal(n["s1"], AssignedSlot(n["c1"]));
        Assert.Equal(n["s1"], AssignedSlot(n["c2"]));
        Assert.True(AssignedSlot(n["c3"]).IsNull);
        Eq(n["s1"].GetAssignedNodes(), n["c1"], n["c2"]);

        n = Create("<div id=t><div id=host><template data-mode=open><slot id=s1 name=slot1></slot><slot id=s2></slot><slot id=s3></slot></template><div id=c1></div><div id=c2 slot=''></div><div id=c3 slot=foo></div></div></div>");
        Assert.Equal(n["s2"], AssignedSlot(n["c1"]));
        Assert.Equal(n["s2"], AssignedSlot(n["c2"]));
        Assert.True(AssignedSlot(n["c3"]).IsNull);

        n = Create("<div id=t><div id=host><template data-mode=open><slot id=s1 name=slot1><slot id=s2 name=slot2></slot></slot></template><div id=c1 slot=slot2></div><div id=c2 slot=slot1></div></div></div>");
        Assert.Equal(n["s2"], AssignedSlot(n["c1"]));
        Assert.Equal(n["s1"], AssignedSlot(n["c2"]));

        // A slot assigned to a slot: open > open, open > closed, closed > closed, closed > open
        foreach ((string outer, string inner) in new[] { ("open", "open"), ("open", "closed"), ("closed", "closed"), ("closed", "open") })
        {
            n = Create($"<div id=t><div id=host1><template data-mode={outer}><div id=host2><template data-mode={inner}><slot id=s2 name=slot2></slot></template><slot id=s1 name=slot1 slot=slot2></slot></div></template><div id=c1 slot=slot1></div></div></div>");
            Assert.Equal(outer == "open" ? n["s1"] : default, AssignedSlot(n["c1"]));
            Assert.Equal(inner == "open" ? n["s2"] : default, AssignedSlot(n["s1"]));
            Assert.Equal(n["s2"], n["s1"].AssignedSlot);
            Eq(n["s1"].GetAssignedNodes(), n["c1"]);
            Eq(n["s2"].GetAssignedNodes(), n["s1"]);
            Eq(n["s1"].GetAssignedNodes(true), n["c1"]);
            Eq(n["s2"].GetAssignedNodes(true), n["c1"]);
        }
    }

    private const string Complex =
        "<div id=test_complex><div id=host1><template data-mode=open><div id=host2><template data-mode=open>" +
        "<slot id=s5 name=slot5></slot><slot id=s6 name=slot6></slot><slot id=s7></slot><slot id=s8 name=slot8></slot></template>" +
        "<slot id=s1 name=slot1 slot=slot5></slot><slot id=s2 name=slot2 slot=slot6></slot><slot id=s3></slot><slot id=s4 name=slot4 slot=slot-none></slot>" +
        "<div id=c5 slot=slot5></div><div id=c6 slot=slot6></div><div id=c7></div><div id=c8 slot=slot-none></div></div></template>" +
        "<div id=c1 slot=slot1></div><div id=c2 slot=slot2></div><div id=c3></div><div id=c4 slot=slot-none></div></div></div>";

    [Fact]
    [WptShadow("shadow-dom/slots.html")]
    public void Slots_html_complex_case_and_mutations()
    {
        WptTree n = Create(Complex);
        Assert.Equal(n["s1"], AssignedSlot(n["c1"]));
        Assert.Equal(n["s2"], AssignedSlot(n["c2"]));
        Assert.Equal(n["s3"], AssignedSlot(n["c3"]));
        Assert.True(AssignedSlot(n["c4"]).IsNull);
        Assert.Equal(n["s5"], AssignedSlot(n["s1"]));
        Assert.Equal(n["s6"], AssignedSlot(n["s2"]));
        Assert.Equal(n["s7"], AssignedSlot(n["s3"]));
        Assert.True(AssignedSlot(n["s4"]).IsNull);
        Assert.Equal(n["s5"], AssignedSlot(n["c5"]));
        Assert.Equal(n["s6"], AssignedSlot(n["c6"]));
        Assert.Equal(n["s7"], AssignedSlot(n["c7"]));
        Assert.True(AssignedSlot(n["c8"]).IsNull);
        Eq(n["s1"].GetAssignedNodes(), n["c1"]);
        Eq(n["s2"].GetAssignedNodes(), n["c2"]);
        Eq(n["s3"].GetAssignedNodes(), n["c3"]);
        Eq(n["s4"].GetAssignedNodes());
        Eq(n["s5"].GetAssignedNodes(), n["s1"], n["c5"]);
        Eq(n["s6"].GetAssignedNodes(), n["s2"], n["c6"]);
        Eq(n["s7"].GetAssignedNodes(), n["s3"], n["c7"]);
        Eq(n["s8"].GetAssignedNodes());
        Eq(n["s1"].GetAssignedNodes(true), n["c1"]);
        Eq(n["s2"].GetAssignedNodes(true), n["c2"]);
        Eq(n["s3"].GetAssignedNodes(true), n["c3"]);
        Eq(n["s4"].GetAssignedNodes(true));
        Eq(n["s5"].GetAssignedNodes(true), n["c1"], n["c5"]);
        Eq(n["s6"].GetAssignedNodes(true), n["c2"], n["c6"]);
        Eq(n["s7"].GetAssignedNodes(true), n["c3"], n["c7"]);
        Eq(n["s8"].GetAssignedNodes(true));

        // appendChild
        n = Create(Complex);
        MutableNode d1 = n.El("div", ("slot", "slot1"));
        n["host1"].AppendChild(d1);
        Eq(n["s1"].GetAssignedNodes(), n["c1"], d1);
        Assert.Equal(n["s1"], AssignedSlot(d1));
        Eq(n["s5"].GetAssignedNodes(true), n["c1"], d1, n["c5"]);

        // Change slot= attribute 1, 2, 3
        n = Create(Complex);
        n["c1"].SetAttribute("slot", "slot-none");
        Eq(n["s1"].GetAssignedNodes());
        Assert.True(AssignedSlot(n["c1"]).IsNull);
        Eq(n["s5"].GetAssignedNodes(true), n["c5"]);
        n = Create(Complex);
        n["c1"].SetAttribute("slot", "slot2");
        Eq(n["s1"].GetAssignedNodes());
        Eq(n["s2"].GetAssignedNodes(), n["c1"], n["c2"]);
        Assert.Equal(n["s2"], AssignedSlot(n["c1"]));
        Eq(n["s5"].GetAssignedNodes(true), n["c5"]);
        Eq(n["s6"].GetAssignedNodes(true), n["c1"], n["c2"], n["c6"]);
        n = Create(Complex);
        n["c4"].SetAttribute("slot", "slot1");
        Eq(n["s1"].GetAssignedNodes(), n["c1"], n["c4"]);
        Assert.Equal(n["s1"], AssignedSlot(n["c4"]));
        Eq(n["s5"].GetAssignedNodes(true), n["c1"], n["c4"], n["c5"]);

        // Remove a child
        n = Create(Complex);
        n["c1"].Remove();
        Eq(n["s1"].GetAssignedNodes());
        Assert.True(AssignedSlot(n["c1"]).IsNull);
        Eq(n["s5"].GetAssignedNodes(true), n["c5"]);

        // Add a slot: after, before
        n = Create(Complex);
        MutableNode slot = n.El("slot", ("name", "slot1"));
        n["host2"].AppendChild(slot);
        Eq(slot.GetAssignedNodes());
        n = Create(Complex);
        slot = n.El("slot", ("name", "slot1"));
        n["host2"].InsertBefore(slot, n["s1"]);
        Eq(slot.GetAssignedNodes(), n["c1"]);
        Assert.Equal(slot, AssignedSlot(n["c1"]));
        Eq(n["s7"].GetAssignedNodes(), slot, n["s3"], n["c7"]);
        Eq(n["s7"].GetAssignedNodes(true), n["c1"], n["c3"], n["c7"]);

        // Remove a slot
        n = Create(Complex);
        n["s1"].Remove();
        Eq(n["s1"].GetAssignedNodes());
        Assert.True(AssignedSlot(n["c1"]).IsNull);
        Eq(n["s5"].GetAssignedNodes(), n["c5"]);
        Eq(n["s5"].GetAssignedNodes(true), n["c5"]);

        // Change slot name= attribute, and a slot's own slot= attribute
        n = Create(Complex);
        n["s1"].SetAttribute("name", "slot2");
        Eq(n["s1"].GetAssignedNodes(), n["c2"]);
        Assert.True(AssignedSlot(n["c1"]).IsNull);
        Assert.Equal(n["s1"], AssignedSlot(n["c2"]));
        Eq(n["s5"].GetAssignedNodes(), n["s1"], n["c5"]);
        Eq(n["s5"].GetAssignedNodes(true), n["c2"], n["c5"]);
        n = Create(Complex);
        n["s1"].SetAttribute("slot", "slot6");
        Eq(n["s1"].GetAssignedNodes(), n["c1"]);
        Eq(n["s5"].GetAssignedNodes(), n["c5"]);
        Eq(n["s6"].GetAssignedNodes(), n["s1"], n["s2"], n["c6"]);
        Eq(n["s6"].GetAssignedNodes(true), n["c1"], n["c2"], n["c6"]);
    }

    [Fact]
    [WptShadow("shadow-dom/slots-fallback.html")]
    public void Slots_fallback_html()
    {
        WptTree n = Create("<div id=test1><div id=host><template data-mode=open><slot id=s1 name=slot1><div id=f1></div></slot></template></div></div>");
        Assert.True(AssignedSlot(n["f1"]).IsNull);
        Eq(n["s1"].GetAssignedNodes());
        Eq(n["s1"].GetAssignedNodes(true), n["f1"]);
        Eq(n["s1"].GetAssignedElements());
        Eq(n["s1"].GetAssignedElements(true), n["f1"]);

        const string nested = "<slot id=s1 name=slot1><slot id=s2 name=slot2><div id=f1></div></slot></slot>";
        n = Create("<div id=test2><div id=host><template data-mode=open>" + nested + "</template></div></div>");
        Assert.True(AssignedSlot(n["f1"]).IsNull);
        Eq(n["s1"].GetAssignedNodes());
        Eq(n["s2"].GetAssignedNodes());
        Eq(n["s1"].GetAssignedNodes(true), n["f1"]);
        Eq(n["s2"].GetAssignedNodes(true), n["f1"]);
        Eq(n["s1"].GetAssignedElements(true), n["f1"]);
        Eq(n["s2"].GetAssignedElements(true), n["f1"]);

        n = Create("<div id=test3><div id=host><template data-mode=open>" + nested + "</template><div id=c1 slot=slot1></div></div></div>");
        Assert.Equal(n["s1"], AssignedSlot(n["c1"]));
        Assert.True(AssignedSlot(n["f1"]).IsNull);
        Eq(n["s1"].GetAssignedNodes(), n["c1"]);
        Eq(n["s2"].GetAssignedNodes());
        Eq(n["s1"].GetAssignedNodes(true), n["c1"]);
        Eq(n["s2"].GetAssignedNodes(true), n["f1"]);

        n = Create("<div id=test4><div id=host><template data-mode=open>" + nested + "</template><div id=c1 slot=slot2></div></div></div>");
        Assert.Equal(n["s2"], AssignedSlot(n["c1"]));
        Eq(n["s1"].GetAssignedNodes());
        Eq(n["s2"].GetAssignedNodes(), n["c1"]);
        Eq(n["s1"].GetAssignedNodes(true), n["c1"]);
        Eq(n["s2"].GetAssignedNodes(true), n["c1"]);

        const string test5 = "<div id=test5><div id=host1><template data-mode=open><div id=host2><template data-mode=open>" +
            "<slot id=s4 name=slot4><slot id=s3 name=slot3><div id=f3></div></slot><div id=f4></div></slot></template>" +
            "<slot id=s2 name=slot2 slot=slot3><slot id=s1 name=slot1><div id=f1></div></slot><div id=f2></div></slot></div></template>" +
            "<div id=c1 slot=slot1></div></div></div>";
        n = Create(test5);
        Eq(n["s1"].GetAssignedNodes(), n["c1"]);
        Eq(n["s2"].GetAssignedNodes());
        Eq(n["s3"].GetAssignedNodes(), n["s2"]);
        Eq(n["s4"].GetAssignedNodes());
        Eq(n["s1"].GetAssignedNodes(true), n["c1"]);
        Eq(n["s2"].GetAssignedNodes(true), n["c1"], n["f2"]);
        Eq(n["s3"].GetAssignedNodes(true), n["c1"], n["f2"]);
        Eq(n["s4"].GetAssignedNodes(true), n["c1"], n["f2"], n["f4"]);
        Eq(n["s1"].GetAssignedElements(), n["c1"]);
        Eq(n["s3"].GetAssignedElements(), n["s2"]);
        Eq(n["s4"].GetAssignedElements(true), n["c1"], n["f2"], n["f4"]);

        n = Create(test5);
        MutableNode d1 = n.El("div");
        n["s2"].AppendChild(d1);
        Eq(n["s1"].GetAssignedNodes(true), n["c1"]);
        Eq(n["s2"].GetAssignedNodes(true), n["c1"], n["f2"], d1);
        Eq(n["s3"].GetAssignedNodes(true), n["c1"], n["f2"], d1);
        Eq(n["s4"].GetAssignedNodes(true), n["c1"], n["f2"], d1, n["f4"]);

        n = Create(test5);
        n["f2"].Remove();
        Eq(n["s1"].GetAssignedNodes(true), n["c1"]);
        Eq(n["s2"].GetAssignedNodes(true), n["c1"]);
        Eq(n["s3"].GetAssignedNodes(true), n["c1"]);
        Eq(n["s4"].GetAssignedNodes(true), n["c1"], n["f4"]);

        n = Create(test5);
        MutableNode d2 = n.El("div", ("slot", "slot2"));
        n["host1"].AppendChild(d2);
        Eq(n["s2"].GetAssignedNodes(), d2);
        Eq(n["s2"].GetAssignedNodes(true), d2);
        Eq(n["s3"].GetAssignedNodes(true), d2);
        Eq(n["s4"].GetAssignedNodes(true), d2, n["f4"]);

        n = Create(test5);
        n["c1"].Remove();
        Eq(n["s1"].GetAssignedNodes());
        Eq(n["s1"].GetAssignedNodes(true), n["f1"]);
        Eq(n["s2"].GetAssignedNodes(true), n["f1"], n["f2"]);
        Eq(n["s3"].GetAssignedNodes(true), n["f1"], n["f2"]);
        Eq(n["s4"].GetAssignedNodes(true), n["f1"], n["f2"], n["f4"]);

        n = Create(test5);
        n["s1"].Remove();
        Eq(n["s1"].GetAssignedNodes());
        Eq(n["s1"].GetAssignedNodes(true));
        Eq(n["s2"].GetAssignedNodes(true), n["f2"]);
        Eq(n["s3"].GetAssignedNodes(true), n["f2"]);
        Eq(n["s4"].GetAssignedNodes(true), n["f2"], n["f4"]);
    }

    [Fact]
    [WptShadow("shadow-dom/slots-fallback-in-document.html")]
    public void Slots_fallback_in_document_html()
    {
        WptTree n = Create("<div id=test1><div id=host><template data-mode=open><slot id=innerSlot></slot></template><slot id=slot><div id=fallback>This is fallback content</div></slot></div></div>");
        Eq(n["innerSlot"].GetAssignedNodes(), n["slot"]);
        Eq(n["innerSlot"].GetAssignedNodes(true), n["slot"]);

        n = Create("<div id=test2><div id=host><template data-mode=open><div id=innerHost><template data-mode=open><slot id=innerSlot></slot></template><slot id=slot><div id=fallback>This is fallback content</div></slot></div></template></div></div>");
        Eq(n["innerSlot"].GetAssignedNodes(), n["slot"]);
        Eq(n["innerSlot"].GetAssignedNodes(true), n["fallback"]);
    }

    [Fact]
    [WptShadow("shadow-dom/slots-outside-shadow-dom.html")]
    public void Slots_outside_shadow_dom_html()
    {
        MutableDocument d = MutableDocument.Parse("<!doctype html><body><div id=host1><slot>foo</slot></div>");
        MutableNode host1 = d.DocumentElement.LastChild.FirstChild;
        MutableNode sr = host1.AttachShadow(new ShadowRootInit(ShadowRootMode.Open));
        sr.SetInnerHtml("<slot></slot>");
        Eq(sr.FirstChild.GetAssignedNodes(true), host1.FirstChild);
    }

    [Fact]
    [WptShadow("shadow-dom/slot-reconciliation-at-node-removal.html")]
    public void Slot_reconciliation_at_node_removal_html()
    {
        WptTree n = Create("<div id=t><div id=host><template data-mode=closed><div id=container><slot id=s1 name=foo></slot></div></template><div id=content slot=foo>This is some Text</div></div></div>");
        Eq(n["s1"].GetAssignedNodes(), n["content"]);
        n["container"].Remove();
        Eq(n["s1"].GetAssignedNodes());
    }

    [Fact]
    [WptShadow("shadow-dom/HTMLSlotElement-interface.html")]
    public void HTMLSlotElement_interface_html()
    {
        WptTree t = Create("<div id=t></div>");
        MutableNode slot = t.El("slot");
        Assert.True(slot.IsSlot);
        Assert.Null(slot.GetAttribute("name"));
        slot.SetAttribute("name", "bar");
        Assert.Equal("bar", slot.GetAttribute("name"));

        // outside a shadow tree
        slot = t.El("slot");
        Eq(slot.GetAssignedNodes());
        Eq(slot.GetAssignedNodes(true));
        t.Body.AppendChild(slot);
        Eq(slot.GetAssignedNodes());
        Eq(slot.GetAssignedNodes(true));

        foreach (bool flatten in new[] { false, true })
        {
            // single level of slotting
            MutableNode host = t.El("div");
            MutableNode child = t.El("p");
            MutableNode root = host.AttachShadow(new ShadowRootInit(ShadowRootMode.Open));
            MutableNode s = t.El("slot");
            root.AppendChild(s);
            Eq(s.GetAssignedNodes(flatten));
            host.AppendChild(child);
            Eq(s.GetAssignedNodes(flatten), child);
            child.SetAttribute("slot", "foo");
            Eq(s.GetAssignedNodes(flatten));
            child.SetAttribute("slot", string.Empty);
            Eq(s.GetAssignedNodes(flatten), child);
            s.SetAttribute("name", "foo");
            Eq(s.GetAssignedNodes(flatten));
            s.SetAttribute("name", string.Empty);
            Eq(s.GetAssignedNodes(flatten), child);

            // slot and name attributes
            host = t.El("div");
            MutableNode p = t.El("p");
            MutableNode b = t.El("b");
            host.AppendChild(p);
            host.AppendChild(b);
            root = host.AttachShadow(new ShadowRootInit(ShadowRootMode.Open));
            s = t.El("slot");
            root.AppendChild(s);
            Eq(s.GetAssignedNodes(flatten), p, b);
            s.SetAttribute("name", "foo");
            Eq(s.GetAssignedNodes(flatten));
            b.SetAttribute("slot", "foo");
            Eq(s.GetAssignedNodes(flatten), b);
            p.SetAttribute("slot", "foo");
            Eq(s.GetAssignedNodes(flatten), p, b);
            s.RemoveAttribute("name");
            Eq(s.GetAssignedNodes(flatten));

            // a default slot introduced by a rename
            host = t.El("div");
            child = t.El("span");
            host.AppendChild(child);
            root = host.AttachShadow(new ShadowRootInit(ShadowRootMode.Open));
            s = t.El("slot", ("name", "foo"));
            root.AppendChild(s);
            Eq(s.GetAssignedNodes(flatten));
            s.RemoveAttribute("name");
            Eq(s.GetAssignedNodes(flatten), child);

            // inserting and removing slots; comments are not slottable, empty text is
            host = t.El("div");
            p = t.El("p");
            MutableNode text = t.Text(string.Empty);
            MutableNode comment = t.Doc.CreateComment(string.Empty);
            b = t.El("b");
            host.AppendChild(p);
            host.AppendChild(text);
            host.AppendChild(comment);
            host.AppendChild(b);
            root = host.AttachShadow(new ShadowRootInit(ShadowRootMode.Open));
            MutableNode first = t.El("slot");
            MutableNode second = t.El("slot");
            root.AppendChild(first);
            root.AppendChild(second);
            Eq(first.GetAssignedNodes(flatten), p, text, b);
            Eq(second.GetAssignedNodes(flatten));
            root.RemoveChild(first);
            Eq(first.GetAssignedNodes(flatten));
            Eq(second.GetAssignedNodes(flatten), p, text, b);
            root.RemoveChild(second);
            root.AppendChild(second);
            Eq(first.GetAssignedNodes(flatten));
            Eq(second.GetAssignedNodes(flatten), p, text, b);
            root.InsertBefore(first, second);
            Eq(first.GetAssignedNodes(flatten), p, text, b);
            Eq(second.GetAssignedNodes(flatten));
        }

        // nested slotting
        MutableNode outerHost = t.El("div");
        MutableNode outerChild = t.El("span");
        outerHost.AppendChild(outerChild);
        MutableNode outerShadow = outerHost.AttachShadow(new ShadowRootInit(ShadowRootMode.Closed));
        MutableNode innerHost = t.El("div");
        MutableNode outerSlot = t.El("slot");
        MutableNode innerChild = t.El("b");
        outerShadow.AppendChild(innerHost);
        innerHost.AppendChild(outerSlot);
        innerHost.AppendChild(innerChild);
        MutableNode innerShadow = innerHost.AttachShadow(new ShadowRootInit(ShadowRootMode.Closed));
        MutableNode innerSlot = t.El("slot");
        innerShadow.AppendChild(innerSlot);
        Eq(outerSlot.GetAssignedNodes(), outerChild);
        Eq(outerSlot.GetAssignedNodes(true), outerChild);
        Eq(innerSlot.GetAssignedNodes(), outerSlot, innerChild);
        Eq(innerSlot.GetAssignedNodes(true), outerChild, innerChild);
        outerSlot.SetAttribute("name", "foo");
        Eq(outerSlot.GetAssignedNodes());
        Eq(innerSlot.GetAssignedNodes(), outerSlot, innerChild);
        Eq(innerSlot.GetAssignedNodes(true), innerChild);
        outerChild.SetAttribute("slot", "foo");
        Eq(outerSlot.GetAssignedNodes(), outerChild);
        Eq(innerSlot.GetAssignedNodes(true), outerChild, innerChild);
        MutableNode newInnerSlot = t.El("slot");
        innerShadow.InsertBefore(newInnerSlot, innerSlot);
        Eq(newInnerSlot.GetAssignedNodes(), outerSlot, innerChild);
        Eq(newInnerSlot.GetAssignedNodes(true), outerChild, innerChild);
        Eq(innerSlot.GetAssignedNodes());
        Eq(innerSlot.GetAssignedNodes(true));
        innerShadow.RemoveChild(newInnerSlot);
        Eq(newInnerSlot.GetAssignedNodes());
        Eq(newInnerSlot.GetAssignedNodes(true));
        Eq(innerSlot.GetAssignedNodes(), outerSlot, innerChild);
        Eq(innerSlot.GetAssignedNodes(true), outerChild, innerChild);
    }

    [Fact]
    [WptShadow("shadow-dom/Slottable-mixin.html")]
    public void Slottable_mixin_html()
    {
        WptTree t = Create("<div id=t></div>");
        Assert.True(t.El("div").AssignedSlot.IsNull);
        MutableNode host = t.El("div");
        MutableNode root = host.AttachShadow(new ShadowRootInit(ShadowRootMode.Open));
        MutableNode childElement = t.El("b");
        host.AppendChild(childElement);
        MutableNode childText = t.Text(string.Empty);
        host.AppendChild(childText);
        Assert.True(childElement.AssignedSlot.IsNull);
        Assert.True(childText.AssignedSlot.IsNull);
        MutableNode slot = t.El("slot", ("name", "foo"));
        root.AppendChild(slot);
        Assert.True(childElement.AssignedSlot.IsNull);
        Assert.True(childText.AssignedSlot.IsNull);

        host = t.El("div");
        childElement = t.El("b");
        host.AppendChild(childElement);
        childText = t.Text(string.Empty);
        host.AppendChild(childText);
        root = host.AttachShadow(new ShadowRootInit(ShadowRootMode.Open));
        slot = t.El("slot");
        root.AppendChild(slot);
        Assert.Equal(slot, childElement.AssignedSlot);
        Assert.Equal(slot, childText.AssignedSlot);
        slot.SetAttribute("name", "foo");
        Assert.True(childElement.AssignedSlot.IsNull);
        Assert.True(childText.AssignedSlot.IsNull);
        childElement.SetAttribute("slot", "foo");
        Assert.Equal(slot, childElement.AssignedSlot);
        slot.RemoveAttribute("name");
        Assert.Equal(slot, childText.AssignedSlot);

        host = t.El("div");
        childElement = t.El("b");
        host.AppendChild(childElement);
        childText = t.Text(string.Empty);
        host.AppendChild(childText);
        root = host.AttachShadow(new ShadowRootInit(ShadowRootMode.Closed));
        root.AppendChild(t.El("slot"));
        Assert.True(AssignedSlot(childElement).IsNull);
        Assert.True(AssignedSlot(childText).IsNull);
    }
}
