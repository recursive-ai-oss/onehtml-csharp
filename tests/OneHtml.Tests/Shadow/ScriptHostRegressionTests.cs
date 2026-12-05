using System.Collections.Generic;
using System.Linq;
using RecursiveAI.OneHtml.Events;
using RecursiveAI.OneHtml.Tests.Events;
using RecursiveAI.OneHtml.Css;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Shadow;

/// <summary>
/// Changing the light children of a shadow host restyles what <c>:has-slotted</c> reads in its shadow tree (CSS Scoping 1 section 3.4),
/// through the live commit path a script runtime uses, and the result equals a fresh computation.
/// </summary>
public class ScriptHostRegressionTests
{
    private const string Page = "<!doctype html><div id=host><template shadowrootmode=open><style>p{color:rgb(0,255,0)} slot:not(:has-slotted)+p{color:rgb(0,0,255)}</style><slot></slot><p id=t>x</p></template></div>";

    private static MutableNode Find(MutableDocument d, string id)
    {
        var stack = new Stack<MutableNode>();
        stack.Push(d.Root);
        while (stack.Count > 0)
        {
            MutableNode n = stack.Pop();
            if (n.Kind == NodeKind.Element && (n.GetAttribute("id") == id || "\0" + n.LocalName == id))
            {
                return n;
            }

            for (MutableNode c = n.FirstChild; !c.IsNull; c = c.NextSibling)
            {
                stack.Push(c);
            }

            if (n.Kind == NodeKind.Element && !n.ShadowRoot.IsNull)
            {
                stack.Push(n.ShadowRoot);
            }
        }

        return default;
    }

    private static string Color(WorkingSnapshot s, LiveDocumentStyles live)
    {
        Node t = s.Document.GetElementById("host").ShadowRoot.GetElementById("t");
        return live.GetStyle(t).GetPropertyValue("color");
    }

    private static void Step(MutableDocument d, ref WorkingSnapshot from, ref LiveDocumentStyles live, out string fresh)
    {
        DocumentCommit c = d.Commit();
        RestyleResult rr = live.ToSnapshot().Restyle(c);
        RebaseResult rb = LiveDocumentStyles.Rebase(live, rr, from, c.Snapshot);
        live = rb.Styles;
        from = c.Snapshot;
        fresh = DocumentStyles.Create(c.Snapshot.Document, null, d.CreateStyleSourceOptions(c.Snapshot))
            .GetStyle(c.Snapshot.Document.GetElementById("host").ShadowRoot.GetElementById("t")).GetPropertyValue("color");
    }

    private static void Eq(string expected, string actual, string tag) => Assert.True(expected == actual, tag + ": expected " + expected + " but got " + actual);

    [Fact]
    public void Light_children_added_to_and_removed_from_the_host_restyle_has_slotted_dependents()
    {
        MutableDocument d = MutableDocument.Parse(Page);
        WorkingSnapshot from = d.Commit().Snapshot;
        LiveDocumentStyles live = LiveDocumentStyles.Create(DocumentStyles.Create(from.Document, null, d.CreateStyleSourceOptions(from)));
        Eq("rgb(0,0,255)", Color(from, live), "a1");

        MutableNode host = Find(d, "host");
        host.AppendChild(d.CreateElement("div"));
        Step(d, ref from, ref live, out string fresh);
        Eq("rgb(0,255,0)", fresh, "a2");
        Eq(fresh, Color(from, live), "a3");

        host.RemoveChild(host.FirstChild);
        Step(d, ref from, ref live, out fresh);
        Eq("rgb(0,0,255)", fresh, "a4");
        Eq(fresh, Color(from, live), "a5");

        host.AppendChild(d.CreateTextNode(" "));
        Step(d, ref from, ref live, out fresh);
        Eq("rgb(0,255,0)", fresh, "a6");
        Eq(fresh, Color(from, live), "a7");
    }

    // HTML 6.6.4 "focus delegate": a host that delegates focus hands focus to the first focusable area of its flat tree, whatever its own tabindex.
    [Theory]
    [InlineData(" tabindex=-1")]
    [InlineData("")]
    [InlineData(" tabindex=0")]
    public void A_delegating_host_focuses_the_first_focusable_area_whatever_its_own_tabindex(string hostTabindex)
    {
        MutableDocument d = EV.Doc("<div id=h" + hostTabindex + "><template shadowrootmode=open shadowrootdelegatesfocus><div id=above tabindex=0>a</div><slot name=s1></slot><slot name=s2></slot><div id=below tabindex=0>b</div></template>"
            + "<div id=c2 slot=s2 tabindex=0>c2</div><div id=c1 slot=s1 tabindex=0>c1</div></div><div id=outside tabindex=0>o</div>");
        Assert.Equal("above", Focus.FocusDelegate(EV.In(d, "h")).GetAttribute("id"));
        Assert.True(Focus.FocusElement(EV.In(d, "h")));
        Assert.Equal("above", Focus.ActiveElement(EV.RootOf(d, "h")).GetAttribute("id"));
        Assert.Equal("h", Focus.ActiveElement(d.Root).GetAttribute("id"));
    }

    // A label whose for attribute names a host reaches the control its shadow root's reference target designates (HTML reference target), and
    // that control lists the label.
    [Fact]
    public void A_label_for_a_host_with_a_reference_target_labels_the_inner_control()
    {
        Document doc = Document.Parse("<!doctype html><label id=l for=h>L</label><div id=h><template shadowrootmode=open shadowrootreferencetarget=inner><input id=inner></template></div>"u8.ToArray());
        Node inner = doc.GetElementById("h").ShadowRoot.GetElementById("inner");
        Assert.Equal(["l"], inner.Labels.Select(n => n.GetAttribute("id")).ToArray());
    }

    private static MutableNode Body(MutableDocument d) => Find(d, "\0body");

    private static string Ids(IReadOnlyList<MutableNode> nodes) => string.Join(",", nodes.Select(n => n.GetAttribute("id")));

    // DOM 4.2.2 "manually assigned nodes" belong to the slot, not to the document the nodes happen to be in: a node or a slot adopted into another
    // document and back is still assigned (imperative-slot-api.html).
    [Fact]
    public void Manual_assignments_survive_a_round_trip_through_other_documents()
    {
        MutableDocument d = MutableDocument.Parse("<!doctype html><div id=h><p id=c1></p><p id=c2></p></div>");
        MutableNode host = Find(d, "h");
        MutableNode root = host.AttachShadow(new ShadowRootInit(ShadowRootMode.Open) { SlotAssignment = SlotAssignmentMode.Manual });
        MutableNode s1 = d.CreateElement("slot");
        s1.SetAttribute("id", "s1");
        root.AppendChild(s1);
        MutableNode c1 = Find(d, "c1"), c2 = Find(d, "c2");
        s1.Assign(c1, c2);
        Assert.Equal("c1,c2", Ids(s1.GetAssignedNodes()));

        MutableDocument iso1 = MutableDocument.CreateHtmlDocument(""), iso2 = MutableDocument.CreateHtmlDocument("");
        c1 = Body(iso1).AppendChild(c1);
        s1 = Body(iso2).AppendChild(s1);
        Assert.Empty(s1.GetAssignedNodes());
        Assert.True(c1.AssignedSlot.IsNull);
        Assert.True(c2.AssignedSlot.IsNull);

        s1 = root.AppendChild(s1);
        c1 = host.AppendChild(c1);
        Assert.Equal("c1,c2", Ids(s1.GetAssignedNodes()));
        Assert.Equal(s1, c1.AssignedSlot);
        Assert.Equal(s1, c2.AssignedSlot);
    }

    // The slot alone moves (and returns) while its nodes stay put, and the other order: nodes leave first.
    [Fact]
    public void A_slot_or_a_node_leaving_alone_keeps_the_assignment()
    {
        MutableDocument d = MutableDocument.Parse("<!doctype html><div id=h><p id=c1></p><p id=c2></p></div>");
        MutableNode host = Find(d, "h");
        MutableNode root = host.AttachShadow(new ShadowRootInit(ShadowRootMode.Closed) { SlotAssignment = SlotAssignmentMode.Manual });
        MutableNode s = d.CreateElement("slot");
        root.AppendChild(s);
        s.Assign(Find(d, "c2"), Find(d, "c1"));
        MutableDocument other = MutableDocument.CreateHtmlDocument("");
        MutableNode away = Body(other).AppendChild(s);
        Assert.Empty(away.GetAssignedNodes());
        s = root.AppendChild(away);
        Assert.Equal("c2,c1", Ids(s.GetAssignedNodes()));

        MutableNode c2 = Body(other).AppendChild(Find(d, "c2"));
        Assert.Equal("c1", Ids(s.GetAssignedNodes()));
        host.PrependChild(c2);
        Assert.Equal("c2,c1", Ids(s.GetAssignedNodes()));
    }

    // An XHTML document (application/xhtml+xml) is parsed as XML: CDATA in a script is text, and an element with a prefix bound to the XHTML
    // namespace is an HTML element that can host a shadow root (DOM 4.2.14 valid shadow host names are checked on the local name).
    [Fact]
    public void Xhtml_documents_parse_as_xml_and_prefixed_html_elements_host_shadow_roots()
    {
        const string Xhtml = "<!DOCTYPE html><html xmlns=\"http://www.w3.org/1999/xhtml\" xmlns:xhtml=\"http://www.w3.org/1999/xhtml\"><head/><body><div id=\"a\"></div><xhtml:div id=\"b\"></xhtml:div><script><![CDATA[ if (1 < 2) { } ]]></script></body></html>";
        MutableDocument d = MutableDocument.ParseXml(Xhtml, "application/xhtml+xml");
        foreach (string id in new[] { "a", "b" })
        {
            MutableNode host = Find(d, id);
            Assert.False(host.IsNull);
            Assert.True(host.AttachShadow(new ShadowRootInit(ShadowRootMode.Open)).IsShadowRoot);
        }

        Assert.Contains("1 < 2", Find(d, "\0script").TextContent);
    }

    // CSS Scoping 1 section 3.4: a slot with a manually assigned node matches :has-slotted, in live queries too.
    [Fact]
    public void Has_slotted_matches_a_slot_with_a_manually_assigned_node_in_live_queries()
    {
        MutableDocument d = MutableDocument.Parse("<!doctype html><div id=h></div>");
        MutableNode host = Find(d, "h");
        MutableNode root = host.AttachShadow(new ShadowRootInit(ShadowRootMode.Open) { SlotAssignment = SlotAssignmentMode.Manual });
        MutableNode s = d.CreateElement("slot");
        root.AppendChild(s);
        MutableNode child = host.AppendChild(d.CreateElement("div"));
        Assert.False(s.Matches(":has-slotted"));
        s.Assign(child);
        Assert.True(s.Matches(":has-slotted"));
        Assert.Single(root.QuerySelectorAll(":has-slotted"));
        s.Assign();
        Assert.False(s.Matches(":has-slotted"));
    }

    // HTML 4.10.18.3: the form attribute of a control in a shadow tree names a form of that tree, once the tree is connected.
    [Fact]
    public void A_form_attribute_in_a_shadow_tree_applies_only_while_the_tree_is_connected()
    {
        MutableDocument d = MutableDocument.Parse("<!doctype html><div id=tc></div>");
        MutableNode tc = Find(d, "tc");
        MutableNode host = d.CreateElement("div");
        MutableNode root = host.AttachShadow(new ShadowRootInit(ShadowRootMode.Open));
        MutableNode form = root.AppendChild(d.CreateElement("form"));
        form.SetAttribute("id", "f");
        MutableNode input = root.AppendChild(d.CreateElement("input"));
        input.SetAttribute("form", "f");
        Assert.True(BuiltInActivation.FormOwner(input).IsNull);
        host = tc.AppendChild(host);
        Assert.Equal(form, BuiltInActivation.FormOwner(input));
        tc.RemoveChild(host);
        Assert.True(BuiltInActivation.FormOwner(input).IsNull);
    }

    // HTML 4.13.7: the root a parser made from a declarative template is available to the host's element internals, also when the element is
    // upgraded later and takes its internals in the constructor.
    [Fact]
    public void A_declarative_root_is_available_to_the_internals_of_an_upgraded_host()
    {
        MutableDocument d = MutableDocument.Parse("<!doctype html><custom-element id=ce><template shadowrootmode=open></template></custom-element>");
        ElementInternals? internals = null;
        var def = new Mutation.CustomElementTests.Def("custom-element") { OnConstruct = e => internals = d.CustomElements.AttachInternals(e) };
        d.CustomElements.Define(def);
        Assert.NotNull(internals);
        MutableNode host = Find(d, "ce");
        Assert.False(internals!.ShadowRoot.IsNull);
        Assert.Equal(host.ShadowRoot, internals.ShadowRoot);
    }
}
