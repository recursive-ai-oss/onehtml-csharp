using System.Collections.Generic;
using System.Linq;
using RecursiveAI.OneHtml.Mutation;
using Xunit;
using static RecursiveAI.OneHtml.Tests.Shadow.Wpt.WptDom;
using static RecursiveAI.OneHtml.Tests.Shadow.Wpt.WptTree;

namespace RecursiveAI.OneHtml.Tests.Shadow.Wpt;

/// <summary>shadow-dom pages about attachShadow, imperative slot assignment, ids in roots and mutation crash tests, translated.</summary>
public class WptShadowMutationTests
{
    private static readonly string[] Allowed =
    [
        "article", "aside", "blockquote", "body", "div", "footer", "h1", "h2", "h3", "h4", "h5", "h6", "header", "main", "nav", "p", "section", "span", "my-element",
    ];

    private static readonly string[] Disallowed =
    [
        "a", "abbr", "address", "area", "audio", "b", "base", "bdi", "bdo", "br", "button", "canvas", "caption", "cite", "code", "col", "colgroup", "data", "datalist", "dd",
        "del", "details", "dfn", "dialog", "dl", "dt", "em", "embed", "fieldset", "figcaption", "figure", "form", "head", "hgroup", "hr", "html", "i", "iframe", "img", "input",
        "ins", "kbd", "label", "legend", "li", "link", "map", "mark", "menu", "meta", "meter", "noscript", "object", "ol", "optgroup", "option", "output", "param", "picture", "pre",
        "progress", "q", "rp", "rt", "ruby", "s", "samp", "script", "select", "slot", "small", "source", "strong", "style", "sub", "summary", "sup", "table", "tbody", "td", "template",
        "textarea", "tfoot", "th", "thead", "time", "title", "tr", "track", "u", "ul", "var", "video", "wbr",
    ];

    [Fact]
    [WptShadow("shadow-dom/Element-interface-attachShadow.html")]
    public void AttachShadow_rules()
    {
        (MutableDocument d, _) = NewDoc();
        foreach (ShadowRootMode m in new[] { ShadowRootMode.Open, ShadowRootMode.Closed })
        {
            MutableNode r = d.CreateElement("div").AttachShadow(new ShadowRootInit(m));
            Assert.True(r.IsShadowRoot);
            Assert.Equal(m, r.ShadowRootMode);
        }

        // A second attachShadow throws whatever the modes
        foreach (ShadowRootMode first in new[] { ShadowRootMode.Open, ShadowRootMode.Closed })
        {
            foreach (ShadowRootMode second in new[] { ShadowRootMode.Open, ShadowRootMode.Closed })
            {
                MutableNode div = d.CreateElement("div");
                div.AttachShadow(new ShadowRootInit(first));
                Assert.Equal(DomExceptionKind.NotSupportedError, Throws(() => div.AttachShadow(new ShadowRootInit(second))));
            }
        }

        // Only elements have attachShadow: other node kinds refuse.
        Assert.Equal(DomExceptionKind.NotSupportedError, Throws(() => d.CreateComment("").AttachShadow(new ShadowRootInit(ShadowRootMode.Open))));
        Assert.Equal(DomExceptionKind.NotSupportedError, Throws(() => d.CreateTextNode("").AttachShadow(new ShadowRootInit(ShadowRootMode.Open))));
        Assert.Equal(DomExceptionKind.NotSupportedError, Throws(() => d.Root.AttachShadow(new ShadowRootInit(ShadowRootMode.Open))));
        Assert.Equal(DomExceptionKind.NotSupportedError, Throws(() => d.CreateDocumentFragment().AttachShadow(new ShadowRootInit(ShadowRootMode.Open))));

        foreach (string name in Disallowed)
        {
            foreach (ShadowRootMode m in new[] { ShadowRootMode.Open, ShadowRootMode.Closed })
            {
                Assert.Equal(DomExceptionKind.NotSupportedError, Throws(() => d.CreateElement(name).AttachShadow(new ShadowRootInit(m))));
            }
        }

        foreach (string name in Allowed)
        {
            foreach (ShadowRootMode m in new[] { ShadowRootMode.Open, ShadowRootMode.Closed })
            {
                Assert.True(d.CreateElement(name).AttachShadow(new ShadowRootInit(m)).IsShadowRoot, name);
            }
        }
    }

    [Fact]
    [WptShadow("shadow-dom/attach-shadow-non-html-namespace.html")]
    public void AttachShadow_on_elements_outside_the_html_namespace_throws()
    {
        // The SVG and MathML namespaces are the ones the library has; other namespaces cannot be created, so their rows are untestable here.
        (MutableDocument d, _) = NewDoc();
        foreach (ElementNamespace ns in new[] { ElementNamespace.Svg, ElementNamespace.MathMl })
        {
            foreach (string name in Allowed)
            {
                foreach (ShadowRootMode m in new[] { ShadowRootMode.Open, ShadowRootMode.Closed })
                {
                    MutableNode el = d.CreateElement(name, ns);
                    Assert.Equal(DomExceptionKind.NotSupportedError, Throws(() => el.AttachShadow(new ShadowRootInit(m))));
                }
            }
        }
    }

    [Fact]
    [WptShadow("shadow-dom/attachShadow-with-ShadowRoot.html")]
    public void A_shadow_root_can_stand_for_the_init_dictionary()
    {
        MutableDocument d = MutableDocument.Parse("<!doctype html><div id=elementSource><span><template shadowrootmode=open></template></span></div><div id=elementTarget></div>" +
            "<template id=templateSource><span><template shadowrootmode=open></template></span></template><div id=templateTarget></div>");
        MutableNode source = Q(Q(d.Root, "#elementSource"), "span").ShadowRoot;
        Assert.Equal(ShadowRootMode.Open, source.ShadowRootMode);
        MutableNode target = Q(d.Root, "#elementTarget");
        target.AttachShadow(ShadowRootInit.Of(source));
        Assert.Equal(ShadowRootMode.Open, target.ShadowRoot.ShadowRootMode);

        MutableNode inTemplate = Q(Q(d.Root, "#templateSource").TemplateContent, "span").ShadowRoot;
        Assert.False(inTemplate.IsNull);
        Assert.Equal(ShadowRootMode.Open, inTemplate.ShadowRootMode);
        Q(d.Root, "#templateTarget").AttachShadow(ShadowRootInit.Of(inTemplate));
        Assert.Equal(ShadowRootMode.Open, Q(d.Root, "#templateTarget").ShadowRoot.ShadowRootMode);
    }

    [Fact]
    [WptShadow("shadow-dom/imperative-slot-api.html")]
    public void AttachShadow_takes_slotAssignment()
    {
        WptTree n = Create("<div id=test_basic><div id=host1></div><div id=host2></div></div>");
        MutableNode s1 = n["host1"].AttachShadow(new ShadowRootInit(ShadowRootMode.Open) { SlotAssignment = SlotAssignmentMode.Manual });
        Assert.Equal(SlotAssignmentMode.Manual, s1.SlotAssignment);
        MutableNode s2 = n["host2"].AttachShadow(new ShadowRootInit(ShadowRootMode.Open) { SlotAssignment = SlotAssignmentMode.Named });
        Assert.Equal(SlotAssignmentMode.Named, s2.SlotAssignment);
        // The keyword check ('exceptional' is a TypeError) is WebIDL enum conversion: the C# enum cannot hold another value.
    }

    private const string AssignTree =
        "<div id=test_assign><div id=host><template id=shadow_root data-mode=open data-slot-assignment=manual><slot id=s1></slot><slot id=s2></slot><slot id=s3></slot></template>" +
        "<div id=c1></div><div id=c2></div><div id=c3></div><div id=nested><div id=ns1></div></div></div><div id=c4></div>" +
        "<div id=host4><template id=shadow_root4 data-mode=open data-slot-assignment=manual><slot id=s4 name=s4></slot></template></div></div>";

    [Fact]
    [WptShadow("shadow-dom/imperative-slot-api.html")]
    public void Manual_assignment_basics_order_and_moves()
    {
        WptTree n = Create(AssignTree);
        Eq(n["s2"].GetAssignedElements());
        Assert.True(n["c1"].AssignedSlot.IsNull);
        n["s1"].Assign(n["c1"]);
        Eq(n["s1"].GetAssignedNodes(), n["c1"]);
        Assert.Equal(n["s1"], n["c1"].AssignedSlot);
        n["s2"].Assign(n["c2"], n["c3"]);
        Eq(n["s1"].GetAssignedNodes(), n["c1"]);
        Eq(n["s2"].GetAssignedNodes(), n["c2"], n["c3"]);

        // order preserved
        n = Create(AssignTree);
        n["s1"].Assign(n["c2"], n["c3"], n["c1"]);
        Eq(n["s1"].GetAssignedNodes(), n["c2"], n["c3"], n["c1"]);
        n["s1"].Assign(n["c1"], n["c2"]);
        Eq(n["s1"].GetAssignedNodes(), n["c1"], n["c2"]);
        Assert.True(n["c3"].AssignedSlot.IsNull);
        n["s1"].Assign(n["c3"], n["c2"], n["c1"]);
        Eq(n["s1"].GetAssignedNodes(), n["c3"], n["c2"], n["c1"]);

        // reassigned nodes move
        n = Create(AssignTree);
        n["s1"].Assign(n["c2"], n["c3"], n["c1"]);
        n["s2"].Assign(n["c2"]);
        Eq(n["s1"].GetAssignedNodes(), n["c3"], n["c1"]);
        Eq(n["s2"].GetAssignedNodes(), n["c2"]);
        n["s3"].Assign(n["c3"]);
        Eq(n["s1"].GetAssignedNodes(), n["c1"]);
        Eq(n["s3"].GetAssignedNodes(), n["c3"]);
        Assert.Equal(n["s1"], n["c1"].AssignedSlot);
        Assert.Equal(n["s2"], n["c2"].AssignedSlot);
        Assert.Equal(n["s3"], n["c3"].AssignedSlot);

        // several assignments in a row
        n = Create(AssignTree);
        n["s1"].Assign(n["c1"]);
        n["s2"].Assign(n["c2"], n["c1"]);
        n["s3"].Assign(n["c1"], n["c3"]);
        Eq(n["s1"].GetAssignedNodes());
        Eq(n["s2"].GetAssignedNodes(), n["c2"]);
        Eq(n["s3"].GetAssignedNodes(), n["c1"], n["c3"]);
        Assert.Equal(n["s3"], n["c1"].AssignedSlot);

        // the same node twice: first wins
        n = Create(AssignTree);
        n["s1"].Assign(n["c1"], n["c1"], n["c1"]);
        Eq(n["s1"].GetAssignedNodes(), n["c1"]);
        n["s1"].Assign(n["c1"], n["c1"], n["c2"], n["c2"], n["c1"]);
        Eq(n["s1"].GetAssignedNodes(), n["c1"], n["c2"]);
    }

    [Fact]
    [WptShadow("shadow-dom/imperative-slot-api.html")]
    public void Manual_assignment_of_invalid_nodes_waits_for_them_to_be_host_children()
    {
        WptTree n = Create(AssignTree);
        n["s1"].Assign(n["c1"], n["c4"], n["c2"]);
        Eq(n["s1"].GetAssignedNodes(), n["c1"], n["c2"]);
        Assert.True(n["c4"].AssignedSlot.IsNull);
        n["host"].AppendChild(n["c4"]);
        Eq(n["s1"].GetAssignedNodes(), n["c1"], n["c4"], n["c2"]);
        Assert.Equal(n["s1"], n["c4"].AssignedSlot);
        n["host4"].AppendChild(n["c4"]);
        Eq(n["s1"].GetAssignedNodes(), n["c1"], n["c2"]);
        Assert.True(n["c4"].AssignedSlot.IsNull);
        n["host"].AppendChild(n["c4"]);
        Eq(n["s1"].GetAssignedNodes(), n["c1"], n["c4"], n["c2"]);
        Assert.Equal(n["s1"], n["c4"].AssignedSlot);
    }

    [Fact]
    [WptShadow("shadow-dom/imperative-slot-api.html")]
    public void Manual_assignment_survives_slot_moves_within_a_root_only()
    {
        WptTree n = Create(AssignTree);
        n["s1"].Assign(n["c1"], n["c2"], n["c3"]);
        n["host4"].ShadowRoot.AppendChild(n["s1"]);
        Eq(n["s1"].GetAssignedNodes());

        n = Create(AssignTree);
        n["s1"].Assign(n["c1"], n["c2"], n["c3"]);
        n["shadow_root"].InsertBefore(n["s2"], n["s1"]);
        Eq(n["s1"].GetAssignedNodes(), n["c1"], n["c2"], n["c3"]);
        Eq(n["s2"].GetAssignedNodes());
        n["shadow_root"].InsertBefore(n["s4"], n["s1"]);
        Eq(n["s1"].GetAssignedNodes(), n["c1"], n["c2"], n["c3"]);
        Eq(n["s4"].GetAssignedNodes());
        n["ns1"].AppendChild(n["s1"]);
        Eq(n["s1"].GetAssignedNodes());

        // a slottable moved to another host loses its slot and can be assigned again there
        n = Create(AssignTree);
        n["s1"].Assign(n["c1"], n["c2"], n["c3"]);
        n["host4"].AppendChild(n["c1"]);
        Eq(n["s1"].GetAssignedNodes(), n["c2"], n["c3"]);
        Eq(n["s4"].GetAssignedNodes());
        Assert.True(n["c1"].AssignedSlot.IsNull);
        n["s4"].Assign(n["c1"]);
        Eq(n["s4"].GetAssignedNodes(), n["c1"]);
        Assert.Equal(n["s4"], n["c1"].AssignedSlot);

        // a slot moved to another root loses its nodes; moved back it has them again
        n = Create(AssignTree);
        n["s1"].Assign(n["c1"]);
        n["shadow_root4"].InsertBefore(n["s1"], n["s4"]);
        Eq(n["s1"].GetAssignedNodes());
        Eq(n["s2"].GetAssignedNodes());
        n["shadow_root"].InsertBefore(n["s1"], n["s2"]);
        Eq(n["s1"].GetAssignedNodes(), n["c1"]);

        // removing a slot clears its slottables' slot
        n = Create(AssignTree);
        n["s1"].Assign(n["c1"], n["c2"], n["c3"]);
        n["s1"].Remove();
        Assert.True(n["c1"].AssignedSlot.IsNull);
        Assert.True(n["c2"].AssignedSlot.IsNull);
        Assert.True(n["c3"].AssignedSlot.IsNull);
    }

    [Fact]
    [WptShadow("shadow-dom/imperative-slot-api.html")]
    public void Manual_assignment_works_across_trees_and_rejects_other_node_kinds()
    {
        // The page moves nodes to other documents' bodies; a detached tree is the same situation inside one document.
        WptTree n = Create(AssignTree);
        MutableNode iso1 = n.Doc.CreateElement("body");
        iso1.AppendChild(n["c1"]);
        MutableNode iso2 = n.Doc.CreateElement("body");
        iso2.AppendChild(n["s1"]);
        n["s1"].Assign(n["c1"], n["c2"]);
        Eq(n["s1"].GetAssignedNodes());
        Assert.True(n["c1"].AssignedSlot.IsNull);
        Assert.True(n["c2"].AssignedSlot.IsNull);
        n["shadow_root"].AppendChild(n["s1"]);
        n["host"].AppendChild(n["c1"]);
        Eq(n["s1"].GetAssignedNodes(), n["c1"], n["c2"]);
        Assert.Equal(n["s1"], n["c1"].AssignedSlot);
        Assert.Equal(n["s1"], n["c2"].AssignedSlot);

        // Removing a node from the tree and back keeps the linkage
        n = Create(AssignTree);
        n["s1"].Assign(n["c1"], n["c2"]);
        MutableNode iso = n.Doc.CreateElement("body");
        iso.AppendChild(n["c1"]);
        iso.AppendChild(n["s1"]);
        Eq(n["s1"].GetAssignedNodes());
        n["shadow_root"].AppendChild(n["s1"]);
        n["host"].AppendChild(n["c1"]);
        Eq(n["s1"].GetAssignedNodes(), n["c1"], n["c2"]);

        // Only elements and text are slottable.
        MutableNode slot = n.Doc.CreateElement("slot");
        Assert.Throws<System.ArgumentException>(() => slot.Assign(n.Doc.CreateComment("bar")));
        Assert.Throws<System.ArgumentException>(() => slot.Assign(n.Doc.CreateDocumentFragment()));
        // (Attr and DocumentType nodes are not MutableNode kinds the working layer hands out as children.)
    }

    [Fact]
    [WptShadow("shadow-dom/imperative-slot-api-disconnected.html")]
    public void Assigning_to_a_disconnected_slot_signals_the_previous_slot()
    {
        (MutableDocument d, MutableNode body) = NewDoc();
        MutableNode host = d.CreateElement("div");
        body.AppendChild(host);
        MutableNode sr = host.AttachShadow(new ShadowRootInit(ShadowRootMode.Open) { SlotAssignment = SlotAssignmentMode.Manual });
        MutableNode slot1 = d.CreateElement("slot");
        sr.AppendChild(slot1);
        MutableNode div = d.CreateElement("div");
        host.AppendChild(div);
        slot1.Assign(div);
        Assert.Single(slot1.GetAssignedNodes());
        d.TakeSlotChanges();
        MutableNode slot2 = d.CreateElement("slot");
        slot2.Assign(div);
        Assert.Empty(slot1.GetAssignedNodes());
        Assert.True(div.AssignedSlot.IsNull);
        // slotchange is signalled on the slot that lost its node
        Assert.Contains(slot1, d.TakeSlotChanges());
    }

    [Fact]
    [WptShadow("shadow-dom/assign-slottables-after-removing-shadow-tree-from-document.html")]
    public void Slottables_are_assigned_after_the_host_left_the_document()
    {
        (MutableDocument d, MutableNode body) = NewDoc();
        MutableNode host = d.CreateElement("div");
        body.AppendChild(host);
        MutableNode root = host.AttachShadow(new ShadowRootInit(ShadowRootMode.Closed));
        MutableNode slot = d.CreateElement("slot");
        slot.SetAttribute("name", "foo");
        root.AppendChild(slot);
        host.Remove();
        Eq(slot.GetAssignedNodes());
        MutableNode slottable = d.CreateElement("div");
        slottable.SetAttribute("slot", "foo");
        host.AppendChild(slottable);
        Eq(slot.GetAssignedNodes(), slottable);
    }

    [Fact]
    [WptShadow("shadow-dom/getElementById-dynamic-001.html")]
    [WptShadow("shadow-dom/getElementById-dynamic-002.html")]
    public void GetElementById_in_a_root_follows_removal_and_id_changes()
    {
        (MutableDocument d, MutableNode body) = NewDoc("<div id=host></div>");
        MutableNode host = Q(body, "#host");
        MutableNode root = host.AttachShadow(new ShadowRootInit(ShadowRootMode.Open));
        root.SetInnerHtml("<div id=\"test-id\"></div>");
        MutableNode element = root.GetElementById("test-id");
        Assert.False(element.IsNull);
        host.Remove();
        Assert.Equal(element, root.GetElementById("test-id"));
        element.Remove();
        Assert.True(root.GetElementById("test-id").IsNull);

        // 002: the id changes after the host was removed
        (MutableDocument d2, MutableNode body2) = NewDoc("<div id=host></div>");
        MutableNode host2 = Q(body2, "#host");
        MutableNode root2 = host2.AttachShadow(new ShadowRootInit(ShadowRootMode.Open));
        root2.SetInnerHtml("<div id=\"test-id\"></div>");
        MutableNode el2 = root2.GetElementById("test-id");
        host2.Remove();
        root2.GetElementById("test-id").SetAttribute("id", "new-id");
        Assert.Equal(el2, root2.GetElementById("new-id"));
        Assert.True(root2.GetElementById("test-id").IsNull);
        _ = d;
        _ = d2;
    }

    [Fact]
    [WptShadow("shadow-dom/build-deep-detached-shadow-then-append-text.html")]
    public void Deeply_nested_detached_shadow_trees_attach_without_hanging()
    {
        (MutableDocument d, MutableNode body) = NewDoc("<div id=X></div>");
        MutableNode detachedRoot = d.CreateElement("div");
        MutableNode current = detachedRoot;
        int built = 0;
        try
        {
            for (int i = 0; i < 999; i++)
            {
                MutableNode childHost = d.CreateElement("div");
                MutableNode childShadow = childHost.AttachShadow(new ShadowRootInit(ShadowRootMode.Open));
                current.AppendChild(childHost);
                current = childShadow;
                built++;
            }

            Q(body, "#X").AppendChild(detachedRoot);
            current.AppendChild(d.CreateTextNode("Hello!"));
            Assert.Equal("Hello!", current.TextContent);
        }
        catch (DomException e)
        {
            // Past the depth limit the library refuses cleanly instead of hanging (hostile-input limit); the page's depth is within the default limit.
            Assert.Fail($"depth {built}: {e.Kind} {e.Message}");
        }
    }

    [Fact]
    [WptShadow("shadow-dom/inserting-fragment-under-shadow-host.html")]
    public void Inserting_a_fragment_of_unslotted_nodes_under_a_host_signals_slotchange()
    {
        // The event dispatch belongs to the events unit; the signal list it consumes is what is checked.
        (MutableDocument d, MutableNode body) = NewDoc();
        MutableNode host = d.CreateElement("span");
        body.AppendChild(host);
        MutableNode root = host.AttachShadow(new ShadowRootInit(ShadowRootMode.Closed));
        root.SetInnerHtml("<slot></slot>");
        MutableNode slot = Q(root, "slot");
        d.TakeSlotChanges();
        host.SetInnerHtml("<span slot=unused></span>b<span slot=unused></span>");
        // the text node goes to the default slot
        Assert.Contains(slot, d.TakeSlotChanges());
        Eq(slot.GetAssignedNodes(), host.FirstChild.NextSibling);
    }

    [Fact]
    [WptShadow("shadow-dom/Range-prototype-insertNode.html")]
    public void A_shadow_root_inserted_as_a_node_inserts_its_children()
    {
        // Range.insertNode is a live-range operation; the node it accepts is treated as a fragment, which is what insertion does.
        (MutableDocument d, _) = NewDoc();
        MutableNode container = d.CreateElement("div");
        MutableNode shadowRoot = d.CreateElement("span").AttachShadow(new ShadowRootInit(ShadowRootMode.Open));
        MutableNode h1 = shadowRoot.AppendChild(d.CreateElement("h1"));
        container.AppendChild(shadowRoot);
        Assert.Equal(h1, container.FirstChild);
        Assert.True(shadowRoot.FirstChild.IsNull);
        Assert.True(shadowRoot.IsShadowRoot);
    }

    [Fact]
    [WptShadow("shadow-dom/crashtests/cross-shadow-slot-assign.html")]
    [WptShadow("shadow-dom/crashtests/imperative-slot-api-crash.html")]
    [WptShadow("shadow-dom/imperative-slot-api-crash.html")]
    public void Manual_assignment_crash_patterns()
    {
        (MutableDocument d, MutableNode body) = NewDoc();
        MutableNode hostA = d.CreateElement("div");
        body.AppendChild(hostA);
        MutableNode srA = hostA.AttachShadow(new ShadowRootInit(ShadowRootMode.Open) { SlotAssignment = SlotAssignmentMode.Manual });
        MutableNode slotA = srA.AppendChild(d.CreateElement("slot"));
        MutableNode hostB = d.CreateElement("div");
        body.AppendChild(hostB);
        MutableNode srB = hostB.AttachShadow(new ShadowRootInit(ShadowRootMode.Open) { SlotAssignment = SlotAssignmentMode.Manual });
        MutableNode slotB = srB.AppendChild(d.CreateElement("slot"));
        MutableNode node = d.CreateElement("span");
        node.SetTextContent("test");
        hostA.AppendChild(node);
        slotA.Assign(node);
        slotB.Assign(node);
        // The second assign moves the node's manual assignment to slotB; it is not a child of hostB, so neither slot has it.
        Assert.True(node.AssignedSlot.IsNull);
        Eq(slotA.GetAssignedNodes());
        Eq(slotB.GetAssignedNodes());

        // slot removed, then a new slot assigned the same child
        MutableNode host = d.CreateElement("div");
        body.AppendChild(host);
        MutableNode child1 = host.AppendChild(d.CreateElement("div"));
        MutableNode sr = host.AttachShadow(new ShadowRootInit(ShadowRootMode.Open) { SlotAssignment = SlotAssignmentMode.Manual });
        MutableNode first = sr.AppendChild(d.CreateElement("slot"));
        first.Assign(child1);
        first.Remove();
        MutableNode second = sr.AppendChild(d.CreateElement("slot"));
        second.Assign(child1);
        Assert.Equal(second, child1.AssignedSlot);
    }

    [Fact]
    [WptShadow("shadow-dom/imperative-slot-assign-not-slotable-crash.html")]
    [WptShadow("shadow-dom/crashtests/manual-assignment-beforeattrmodified.html")]
    public void Assigning_unusual_nodes_does_not_crash()
    {
        (MutableDocument d, MutableNode body) = NewDoc("<slot id=slot></slot><object id=object></object>");
        MutableNode slot = Q(body, "#slot");
        MutableNode pi = d.CreateComment("x");
        Assert.Throws<System.ArgumentException>(() => slot.Assign(pi));
        Q(body, "#object").AppendChild(pi);

        MutableNode video = d.CreateElement("video");
        d.DocumentElement.AppendChild(video);
        d.CreateElement("slot").Assign(video);
        video.SetAttribute("width", "165");
        d.CreateElement("slot").Assign(video);
        Assert.True(video.AssignedSlot.IsNull);
    }

    [Fact]
    [WptShadow("shadow-dom/crashtests/slots-in-v0-crash.html")]
    [WptShadow("shadow-dom/crashtests/slot-dir-attribute-crash.html")]
    [WptShadow("shadow-dom/crashtests/slot-dir-auto-unbound.html")]
    [WptShadow("shadow-dom/slot-dir-attach-child-crash.html")]
    [WptShadow("shadow-dom/slot-dir-attach-child-details-crash.html")]
    [WptShadow("shadow-dom/slot-dir-attach-child-meter-crash.html")]
    [WptShadow("shadow-dom/slot-dir-attach-child-progress-crash.html")]
    [WptShadow("shadow-dom/slot-dir-attach-child-textarea-crash.html")]
    [WptShadow("shadow-dom/crashtests/list-item-delete-crash.html")]
    [WptShadow("shadow-dom/crashtests/editing-shadow-overflow-scroll-crash.html")]
    public void Structural_crash_patterns()
    {
        (MutableDocument d, MutableNode body) = NewDoc("<div id=host></div>");
        // slots-in-v0: a slot moved out of the root to the document and a second slot added
        MutableNode host = Q(body, "#host");
        MutableNode root = host.AttachShadow(new ShadowRootInit(ShadowRootMode.Open));
        MutableNode s1 = root.AppendChild(d.CreateElement("slot"));
        body.AppendChild(s1);
        MutableNode s2 = root.AppendChild(d.CreateElement("slot"));
        Assert.Equal(root, s2.ParentOrRoot());

        // slot dir attribute on a detached slot
        MutableNode slot = d.CreateElement("slot");
        slot.SetAttribute("dir", "auto");

        // dir=auto host, two same-named slots, three children, remove the first slot
        MutableNode h = d.CreateElement("div");
        h.SetAttribute("dir", "auto");
        body.AppendChild(h);
        MutableNode shadow = h.AttachShadow(new ShadowRootInit(ShadowRootMode.Open));
        MutableNode a = d.CreateElement("slot");
        a.SetAttribute("dir", "auto");
        MutableNode b = d.CreateElement("slot");
        b.SetAttribute("dir", "auto");
        shadow.AppendChild(a);
        shadow.AppendChild(b);
        for (int i = 0; i < 3; i++)
        {
            MutableNode child = d.CreateElement("span");
            child.SetTextContent("\u0645\u0631\u062D\u0628\u0627");
            h.AppendChild(child);
        }

        Assert.Equal(3, a.GetAssignedNodes().Count);
        shadow.RemoveChild(a);
        Assert.Empty(a.GetAssignedNodes());
        Assert.Equal(3, b.GetAssignedNodes().Count);

        // moving a datalist (with a select, details, meter, progress, textarea inside an option dir=rtl) into an svg tspan
        MutableNode svg = d.CreateElement("svg", ElementNamespace.Svg);
        MutableNode tspan = svg.AppendChild(d.CreateElement("tspan", ElementNamespace.Svg));
        body.AppendChild(svg);
        foreach (string inner in new[] { "<select id=x></select>", "<details id=x><summary>Summary</summary></details>", "<meter id=x></meter>", "<progress id=x></progress>", "<textarea id=x></textarea>" })
        {
            MutableNode datalist = d.CreateElement("datalist");
            datalist.SetInnerHtml($"<option dir=rtl>{inner}</option>");
            body.AppendChild(datalist);
            MutableNode x = Q(datalist, "#x");
            x.AppendChild(d.CreateElement(x.LocalName == "select" ? "ol" : "div"));
            tspan.AppendChild(datalist);
            Assert.Equal(tspan, datalist.Parent);
        }

        // list item: remove a summary holding nested divs
        MutableNode ul = d.CreateElement("ul");
        ul.SetInnerHtml("<summary><div><div style=\"display: list-item;\"></div></div><iframe></iframe><div></div></summary>");
        body.AppendChild(ul);
        Q(ul, "summary").Remove();
        Assert.True(Q(ul, "summary").IsNull);

        // shadow tree under overflow:scroll with contenteditable
        MutableNode eh = d.CreateElement("div");
        body.AppendChild(eh);
        MutableNode er = eh.AttachShadow(new ShadowRootInit(ShadowRootMode.Open));
        er.SetInnerHtml("<div style=\"overflow:scroll\"><div contenteditable></div><slot></slot></div>");
        Assert.False(Q(er, "slot").IsNull);
    }

    [Fact]
    [WptShadow("shadow-dom/crashtests/highlight-api-orphan-node-crash.html")]
    [WptShadow("shadow-dom/crashtests/highlight-api-remove-node-crash.html")]
    public void Nodes_in_a_shadow_tree_stay_readable_after_the_host_is_removed()
    {
        // The Range and Highlight objects are script-side; the tree part is a text node in a detached or removed root.
        (MutableDocument d, MutableNode body) = NewDoc();
        MutableNode host = d.CreateElement("div");
        MutableNode shadow = host.AttachShadow(new ShadowRootInit(ShadowRootMode.Open));
        MutableNode span = shadow.AppendChild(d.CreateElement("span"));
        span.SetTextContent("Hello, world.");
        Assert.Equal("Hello", span.FirstChild.Data[..5]);

        MutableNode host2 = d.CreateElement("div");
        body.AppendChild(host2);
        host2.SetHtmlUnsafe("<div id=h><template shadowrootmode=open><span>0123456789</span></template></div>");
        MutableNode text = Q(Q(host2, "#h").ShadowRoot, "span").FirstChild;
        body.RemoveChild(host2);
        Assert.Equal("23456789", text.Data[2..10]);
        Assert.False(text.IsConnected);
    }
}

internal static class WptParentExtensions
{
    /// <summary>The parent, or the root's own handle when a root holds the node (a stand-in for <c>parentNode</c>).</summary>
    public static MutableNode ParentOrRoot(this MutableNode n) => n.Parent;
}
