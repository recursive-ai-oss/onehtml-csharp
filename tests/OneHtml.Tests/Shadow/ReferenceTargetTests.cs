using System;
using System.Linq;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Shadow;

/// <summary>
/// Shadow root reference targets: the declarative attribute and the mutable layer's init and setter, serialization, the resolution of ID
/// references through nested hosts, and the label and form associations that follow it. Translated from the WPT files under
/// shadow-dom/reference-target/tentative (reference-target-basics, gethtml-serialization, label-for, label-descendant, label-lifetime,
/// dom-mutation, form and the property-reflection files; the accessibility results are in the Accessibility tests).
/// </summary>
public class ReferenceTargetTests
{
    private static Document Parse(string html) => ShadowDomModelTests.Parse(html);

    private static Node ById(Document d, string id) => ShadowDomModelTests.ById(d, id);

    private static string Ids(System.Collections.Generic.IEnumerable<Node> nodes) => string.Join(",", nodes.Select(n => n.Id));

    // ---- reference-target-basics.html ----

    [Fact]
    public void The_declarative_attribute_is_kept_as_given_and_absent_is_null()
    {
        Document d = Parse("<div id=h1><template shadowrootmode=open></template></div><div id=h2><template shadowrootmode=open shadowrootreferencetarget></template></div><div id=h3><template shadowrootmode=open shadowrootreferencetarget=targetID></template></div>");
        Assert.Null(ById(d, "h1").ShadowRoot.ReferenceTarget);
        Assert.Equal(string.Empty, ById(d, "h2").ShadowRoot.ReferenceTarget);
        Assert.Equal("targetID", ById(d, "h3").ShadowRoot.ReferenceTarget);
        // Only a shadow root has one.
        Assert.Null(ById(d, "h3").ReferenceTarget);
    }

    [Fact]
    public void The_attribute_name_is_case_insensitive_and_the_value_is_case_sensitive()
    {
        Document d = Parse("<div id=h><template shadowRootMode=open shadowRootReferenceTarget=InnerA><span id=InnerA></span></template></div>");
        Assert.Equal("InnerA", ById(d, "h").ShadowRoot.ReferenceTarget);
    }

    [Fact]
    public void An_imperative_root_has_the_init_value_and_none_by_default()
    {
        MutableDocument d = MutableDocument.Parse("<body><div id=a></div><div id=b></div><div id=c></div></body>");
        MutableNode a = d.Root.GetElementById("a").AttachShadow(new ShadowRootInit(ShadowRootMode.Open));
        MutableNode b = d.Root.GetElementById("b").AttachShadow(new ShadowRootInit(ShadowRootMode.Open) { ReferenceTarget = string.Empty });
        MutableNode c = d.Root.GetElementById("c").AttachShadow(new ShadowRootInit(ShadowRootMode.Open) { ReferenceTarget = "targetID" });
        Assert.Null(a.ReferenceTarget);
        Assert.Equal(string.Empty, b.ReferenceTarget);
        Assert.Equal("targetID", c.ReferenceTarget);
        Assert.Equal("targetID", ShadowRootInit.Of(c).ReferenceTarget);
    }

    [Fact]
    public void The_setter_changes_the_value_and_the_next_snapshot_sees_it()
    {
        MutableDocument d = MutableDocument.Parse("<body><div id=h><template shadowrootmode=open shadowrootreferencetarget=x><p id=x>1</p><p id=y>2</p></template></div></body>");
        MutableNode root = d.Root.GetElementById("h").ShadowRoot;
        Document before = d.Commit().Snapshot.Document;
        Assert.Equal("x", ById(before, "h").ShadowRoot.ReferenceTarget);
        root.ReferenceTarget = "y";
        DocumentCommit c = d.Commit();
        Assert.False(c.IsEmpty);
        Assert.Equal("y", ById(c.Snapshot.Document, "h").ShadowRoot.ReferenceTarget);
        // The old snapshot is unchanged.
        Assert.Equal("x", ById(before, "h").ShadowRoot.ReferenceTarget);
        root.ReferenceTarget = null;
        Assert.Null(ById(d.Commit().Snapshot.Document, "h").ShadowRoot.ReferenceTarget);
        root.ReferenceTarget = null;
        Assert.True(d.Commit().IsEmpty);
        Assert.Throws<DomException>(() => d.Root.GetElementById("h").SetReferenceTarget("x"));
    }

    [Fact]
    public void A_clonable_root_keeps_its_reference_target_in_a_clone_and_markup_sets_it()
    {
        MutableDocument d = MutableDocument.Parse("<body><div id=h><template shadowrootmode=open shadowrootclonable shadowrootreferencetarget=t><b id=t>x</b></template></div><div id=m></div></body>");
        MutableNode copy = d.CloneNode(d.Root.GetElementById("h"), deep: true);
        Assert.Equal("t", copy.ShadowRoot.ReferenceTarget);
        d.Root.GetElementById("m").SetHtmlUnsafe("<div id=k><template shadowrootmode=open shadowrootreferencetarget=z><u id=z></u></template></div>");
        Assert.Equal("z", d.Root.GetElementById("k").ShadowRoot.ReferenceTarget);
    }

    // ---- gethtml-serialization.html ----

    [Fact]
    public void The_attribute_is_serialized_after_clonable()
    {
        Document d = Parse("<div id=host><template shadowrootreferencetarget=target shadowrootclonable shadowrootserializable shadowrootdelegatesfocus shadowrootmode=open><span id=target></span></template></div>"
            + "<div id=e><template shadowrootreferencetarget shadowrootclonable shadowrootserializable shadowrootdelegatesfocus shadowrootmode=open><span id=target></span></template></div>");
        var options = new SerializeOptions { SerializableShadowRoots = true };
        Assert.Equal(
            "<template shadowrootmode=\"open\" shadowrootdelegatesfocus=\"\" shadowrootserializable=\"\" shadowrootclonable=\"\" shadowrootreferencetarget=\"target\"><span id=\"target\"></span></template>",
            d.SerializeChildren(ById(d, "host"), options));
        Assert.Equal(
            "<template shadowrootmode=\"open\" shadowrootdelegatesfocus=\"\" shadowrootserializable=\"\" shadowrootclonable=\"\" shadowrootreferencetarget=\"\"><span id=\"target\"></span></template>",
            d.SerializeChildren(ById(d, "e"), options));
    }

    [Fact]
    public void An_imperative_root_is_serialized_with_its_target_and_reparses_to_the_same()
    {
        MutableDocument m = MutableDocument.Parse("<body><div id=h></div></body>");
        MutableNode root = m.Root.GetElementById("h").AttachShadow(new ShadowRootInit(ShadowRootMode.Open) { DelegatesFocus = true, Serializable = true, Clonable = true, ReferenceTarget = "a\"&b" });
        root.AppendChild(m.CreateElement("span"));
        string html = m.Root.GetElementById("h").GetHtml(serializableShadowRoots: true);
        Assert.Equal("<template shadowrootmode=\"open\" shadowrootdelegatesfocus=\"\" shadowrootserializable=\"\" shadowrootclonable=\"\" shadowrootreferencetarget=\"a&quot;&amp;b\"><span></span></template>", html);
        Document back = Parse("<div id=h>" + html + "</div>");
        Assert.Equal("a\"&b", ById(back, "h").ShadowRoot.ReferenceTarget);
    }

    [Fact]
    public void Edits_keep_the_attribute_and_new_markup_can_bring_one()
    {
        Document d = Parse("<div id=h><template shadowrootmode=open shadowrootreferencetarget=t><b id=t>x</b></template></div><section id=p>p</section>");
        RecursiveAI.OneHtml.Editing.EditResult r = d.Apply([RecursiveAI.OneHtml.Editing.Edit.SetAttribute(ById(d, "p"), "title", "k"), RecursiveAI.OneHtml.Editing.Edit.Append(ById(d, "p"), "<div id=q><template shadowrootmode=open shadowrootreferencetarget=z><u id=z></u></template></div>")]);
        Assert.True(r.Succeeded, r.Failure);
        Document after = r.Document!;
        Assert.Equal("t", ById(after, "h").ShadowRoot.ReferenceTarget);
        Assert.Equal("z", ById(after, "q").ShadowRoot.ReferenceTarget);
        Assert.StartsWith("<div id=h><template shadowrootmode=open shadowrootreferencetarget=t><b id=t>x</b></template></div><section id=p title=\"k\">p<div", after.Source.Text, StringComparison.Ordinal);
        Assert.Contains("shadowrootreferencetarget", after.Source.Text[after.Source.Text.IndexOf("<div id", 40, StringComparison.Ordinal)..], StringComparison.Ordinal);
    }

    // ---- resolution ----

    [Fact]
    public void A_reference_to_a_host_stands_for_the_element_its_target_names_through_nested_hosts()
    {
        Document d = Parse("<input id=i aria-labelledby=outer><div id=outer><template shadowrootmode=open shadowrootreferencetarget=middle>"
            + "<div id=middle><template shadowrootmode=open shadowrootreferencetarget=inner><div id=inner><template shadowrootmode=open shadowrootreferencetarget=real1>"
            + "<label id=real1>1</label><label id=real2>2</label></template></div></template></div></template></div>");
        Node input = ById(d, "i");
        Assert.Equal("outer", input.GetElementById("outer").Id);
        Assert.Equal("real1", input.GetReferencedElement("outer").Id);
        Assert.Equal("real1", ById(d, "outer").ResolveReferenceTarget().Id);
        // An element with no root, or a root with no target, stands for itself.
        Assert.Equal("i", input.GetReferencedElement("i").Id);
        Assert.True(input.GetReferencedElement("nope").IsNull);
        Assert.True(input.GetReferencedElement(string.Empty).IsNull);
    }

    [Theory]
    [InlineData("middle", "inner", "real1", "real1")]
    [InlineData("nothere", "inner", "real1", null)]
    [InlineData("middle", "nothere", "real1", null)]
    [InlineData("middle", "inner", "nothere", null)]
    [InlineData("", "inner", "real1", null)]
    [InlineData("middle", "", "real1", null)]
    public void A_missing_or_empty_target_anywhere_in_the_chain_leaves_the_reference_unresolved(string outer, string middle, string inner, string? expected)
    {
        Document d = Parse($"<div id=outer><template shadowrootmode=open shadowrootreferencetarget=\"{outer}\"><div id=middle><template shadowrootmode=open shadowrootreferencetarget=\"{middle}\">"
            + $"<div id=inner><template shadowrootmode=open shadowrootreferencetarget=\"{inner}\"><label id=real1></label></template></div></template></div></template></div>");
        Node r = ById(d, "outer").ResolveReferenceTarget();
        Assert.Equal(expected, r.IsNull ? null : r.Id);
    }

    [Fact]
    public void The_first_element_in_tree_order_with_the_id_is_the_target()
    {
        Document before = Parse("<div id=h><template shadowrootmode=open shadowrootreferencetarget=label1><label id=label1>old</label></template></div>");
        Assert.Equal("old", ById(before, "h").ResolveReferenceTarget().TextContent);
        MutableDocument d = MutableDocument.Parse("<body><div id=h><template shadowrootmode=open shadowrootreferencetarget=label1><span>x</span><label id=label1>Label 1</label></template></div></body>");
        MutableNode root = d.Root.GetElementById("h").ShadowRoot;
        MutableNode prepended = d.CreateElement("label");
        prepended.SetAttribute("id", "label1");
        prepended.SetTextContent("New");
        root.PrependChild(prepended);
        Assert.Equal("New", ById(d.Commit().Snapshot.Document, "h").ResolveReferenceTarget().TextContent);
        // Appended after the existing one, it does not supersede.
        MutableDocument d2 = MutableDocument.Parse("<body><div id=h><template shadowrootmode=open shadowrootreferencetarget=label1><label id=label1>Label 1</label></template></div></body>");
        MutableNode appended = d2.CreateElement("label");
        appended.SetAttribute("id", "label1");
        appended.SetTextContent("New");
        d2.Root.GetElementById("h").ShadowRoot.AppendChild(appended);
        Assert.Equal("Label 1", ById(d2.Commit().Snapshot.Document, "h").ResolveReferenceTarget().TextContent);
    }

    // ---- property-reflection*.html: the id lookup returns the host, the resolution the target ----

    public static TheoryData<string> ElementTypes() =>
        ["button", "input", "meter", "output", "progress", "select", "textarea", "div", "object", "label", "fieldset", "legend", "option", "datalist", "form"];

    [Theory]
    [MemberData(nameof(ElementTypes))]
    public void The_lookup_reflects_the_host_and_the_resolution_the_element_inside(string type)
    {
        Document d = Parse($"<label id=ref for=host-id></label><div id=host-id><template shadowrootmode=open shadowrootreferencetarget=target><{type} id=target></{type}></template></div>");
        Node referencing = ById(d, "ref");
        Assert.Equal("host-id", referencing.GetElementById("host-id").Id);
        Assert.Equal(type, referencing.GetReferencedElement("host-id").LocalName);
        // A reference target that names nothing leaves the lookup (the reflection) on the host and the resolution empty.
        Document bad = Parse($"<label id=ref for=host-id></label><div id=host-id><template shadowrootmode=open shadowrootreferencetarget=invalid-id><{type} id=target></{type}></template></div>");
        Assert.Equal("host-id", ById(bad, "ref").GetElementById("host-id").Id);
        Assert.True(ById(bad, "ref").GetReferencedElement("host-id").IsNull);
    }

    [Theory]
    [MemberData(nameof(ElementTypes))]
    public void The_same_holds_for_a_root_attached_imperatively_and_a_target_set_later(string type)
    {
        MutableDocument m = MutableDocument.Parse("<body><label id=ref for=host-id></label><div id=host-id></div></body>");
        MutableNode host = m.Root.GetElementById("host-id");
        MutableNode root = host.AttachShadow(new ShadowRootInit(ShadowRootMode.Open) { ReferenceTarget = "target" });
        MutableNode target = m.CreateElement(type);
        target.SetAttribute("id", "target");
        root.AppendChild(target);
        Document d = m.Commit().Snapshot.Document;
        Assert.Equal(type, ById(d, "ref").GetReferencedElement("host-id").LocalName);
        root.ReferenceTarget = "invalid";
        Assert.True(ById(m.Commit().Snapshot.Document, "ref").GetReferencedElement("host-id").IsNull);
        root.ReferenceTarget = "target";
        Assert.Equal(type, ById(m.Commit().Snapshot.Document, "ref").GetReferencedElement("host-id").LocalName);
    }

    // ---- label-for.html, label-descendant.html, label-lifetime.html, dom-mutation.html (.labels) ----

    [Fact]
    public void A_label_for_a_host_labels_the_element_its_target_names()
    {
        Document d = Parse("<label id=label1 for=x-input1>Input 1</label><x-input1 id=x-input1><template shadowrootmode=open shadowrootreferencetarget=input1><input id=input1></template></x-input1>");
        Node input = ById(d, "input1");
        Assert.Equal("input1", ById(d, "label1").Control.Id);
        Assert.Equal("label1", Ids(input.Labels));
        // The host is not labelable and has no labels.
        Assert.Empty(ById(d, "x-input1").Labels);
    }

    [Fact]
    public void Labels_through_two_layers_of_roots_are_in_shadow_including_tree_order()
    {
        Document d = Parse("<label id=A for=x-outer>A</label><x-outer id=x-outer><template shadowrootmode=open shadowrootreferencetarget=x-inner>"
            + "<label id=B for=x-inner>B</label><x-inner id=x-inner><template shadowrootmode=open shadowrootreferencetarget=input3><label id=C for=input3>C</label><input id=input3><label id=D for=input3>D</label></template></x-inner>"
            + "<label id=E for=x-inner>E</label></template></x-outer><label id=F for=x-outer>F</label>");
        Assert.Equal("A,B,C,D,E,F", Ids(ById(d, "input3").Labels));
        Document two = Parse("<label for=x-outer2 id=l>Input 2</label><x-outer2 id=x-outer2><template shadowrootmode=open shadowrootreferencetarget=x-inner2><x-inner2 id=x-inner2><template shadowrootmode=open shadowrootreferencetarget=input2><input id=input2></template></x-inner2></template></x-outer2>");
        Assert.Equal("l", Ids(ById(two, "input2").Labels));
    }

    [Fact]
    public void A_label_for_a_host_without_a_target_or_with_an_unlabelable_one_labels_nothing()
    {
        Document d = Parse("<label for=h1 id=l1></label><x-a id=h1><template shadowrootmode=open><input id=in1></template></x-a>"
            + "<label for=h2 id=l2></label><x-a id=h2><template shadowrootmode=open shadowrootreferencetarget=d><div id=d></div></template></x-a>"
            + "<label for=h3 id=l3></label><x-a id=h3><template shadowrootmode=open shadowrootreferencetarget=''><input id=in3></template></x-a>");
        Assert.True(ById(d, "l1").Control.IsNull);
        Assert.True(ById(d, "l2").Control.IsNull);
        Assert.True(ById(d, "l3").Control.IsNull);
        Assert.Empty(ById(d, "in1").Labels);
        Assert.Empty(ById(d, "in3").Labels);
    }

    [Theory]
    [InlineData("button")]
    [InlineData("input")]
    [InlineData("meter")]
    [InlineData("output")]
    [InlineData("progress")]
    [InlineData("select")]
    [InlineData("textarea")]
    public void A_wrapping_label_labels_a_host_that_resolves_to_a_labelable_element(string type)
    {
        Document d = Parse($"<label id=l><fancy-element id=fancy><template shadowrootmode=open shadowrootreferencetarget=target><{type} id=target></{type}></template></fancy-element> fancy custom element inside label</label>");
        Node target = ById(d, "fancy").ShadowRoot.GetElementById("target");
        Assert.Equal("l", Ids(target.Labels));
        Assert.Empty(ById(d, "fancy").Labels);
        Assert.Equal(target.Index, ById(d, "l").Control.Index);
    }

    [Fact]
    public void A_wrapping_label_applies_to_the_first_labelable_host_only()
    {
        Document d = Parse("<label id=label5><fancy-input id=f1><template shadowrootmode=open shadowrootreferencetarget=r1><input id=r1></template></fancy-input>"
            + "<fancy-input id=f2><template shadowrootmode=open shadowrootreferencetarget=r2><input id=r2></template></fancy-input>text</label>");
        Node r1 = ById(d, "f1").ShadowRoot.GetElementById("r1");
        Node r2 = ById(d, "f2").ShadowRoot.GetElementById("r2");
        Assert.Equal("label5", Ids(r1.Labels));
        Assert.Empty(r2.Labels);
    }

    [Fact]
    public void Changing_targets_moves_the_label_as_the_first_labelable_host_changes()
    {
        MutableDocument m = MutableDocument.Parse("<body><label id=label6><fancy-input id=o1><template shadowrootmode=open><fancy-input id=i1><template shadowrootmode=open><input id=real1></template></fancy-input></template></fancy-input>"
            + "<fancy-input id=f2><template shadowrootmode=open><input id=real2></template></fancy-input>text</label></body>");
        MutableNode o1 = m.Root.GetElementById("o1");
        MutableNode i1 = o1.ShadowRoot.GetElementById("i1");
        MutableNode f2 = m.Root.GetElementById("f2");
        o1.ShadowRoot.SetReferenceTarget("i1");
        i1.ShadowRoot.SetReferenceTarget("real1");
        f2.ShadowRoot.SetReferenceTarget("real2");
        string Labels(string host, string id)
        {
            Document d = m.Commit().Snapshot.Document;
            return Ids(ById(d, id).Labels);
        }

        Assert.Equal("label6", Labels("o1", "real1"));
        Assert.Equal(string.Empty, Labels("f2", "real2"));
        // The second host moves first: it labels real2, and real1 loses the label.
        MutableNode label = m.Root.GetElementById("label6");
        label.InsertBefore(f2, o1);
        Assert.Equal(string.Empty, Labels("o1", "real1"));
        Assert.Equal("label6", Labels("f2", "real2"));
        // A host with no target is not labelable and is skipped.
        f2.ShadowRoot.SetReferenceTarget(null);
        Assert.Equal("label6", Labels("o1", "real1"));
        Assert.Equal(string.Empty, Labels("f2", "real2"));
        // A middle host with no target resolves to a host, which is not labelable: the label goes nowhere.
        i1.ShadowRoot.SetReferenceTarget(null);
        Assert.Equal(string.Empty, Labels("o1", "real1"));
        i1.ShadowRoot.SetReferenceTarget("real1");
        Assert.Equal("label6", Labels("o1", "real1"));
    }

    [Fact]
    public void Labels_follow_changes_of_for_id_target_and_wrapper()
    {
        MutableDocument m = MutableDocument.Parse("<body><label id=label2 for=x-input2>Input 2</label><x-input2 id=x-input2><template shadowrootmode=open shadowrootreferencetarget=input2><input id=input2></template></x-input2>"
            + "<label id=A>A<x-input5 id=x-input5><template shadowrootmode=open shadowrootreferencetarget=input5><input id=input5></template></x-input5></label><label id=B></label></body>");
        string Labels(string id) => Ids(ById(m.Commit().Snapshot.Document, id).Labels);
        MutableNode label = m.Root.GetElementById("label2");
        MutableNode host = m.Root.GetElementById("x-input2");
        Assert.Equal("label2", Labels("input2"));
        label.RemoveAttribute("for");
        Assert.Equal(string.Empty, Labels("input2"));
        label.SetAttribute("for", "x-input2");
        Assert.Equal("label2", Labels("input2"));
        label.SetAttribute("for", string.Empty);
        Assert.Equal(string.Empty, Labels("input2"));
        label.SetAttribute("for", "x-input2");
        host.RemoveAttribute("id");
        Assert.Equal(string.Empty, Labels("input2"));
        host.SetAttribute("id", "x-input2");
        Assert.Equal("label2", Labels("input2"));
        host.ShadowRoot.SetReferenceTarget(null);
        Assert.Equal(string.Empty, Labels("input2"));
        host.ShadowRoot.SetReferenceTarget("input2");
        Assert.Equal("label2", Labels("input2"));
        // Moving the wrapped host into another label changes the label.
        Assert.Equal("A", Labels("input5"));
        m.Root.GetElementById("B").AppendChild(m.Root.GetElementById("x-input5"));
        Assert.Equal("B", Labels("input5"));
    }

    [Fact]
    public void Labels_survive_removal_of_an_intermediate_host_and_of_the_tree()
    {
        MutableDocument m = MutableDocument.Parse("<body><div id=root><label id=l><x-outer id=outer><template shadowrootmode=open shadowrootreferencetarget=inner><x-inner id=inner><template shadowrootmode=open shadowrootreferencetarget=input><input id=input></template></x-inner></template></x-outer></label></div></body>");
        Document d = m.Commit().Snapshot.Document;
        Assert.Equal("l", Ids(ById(d, "input").Labels));
        m.Root.GetElementById("outer").ShadowRoot.GetElementById("inner").Remove();
        Document after = m.Commit().Snapshot.Document;
        Assert.Empty(after.Root.QuerySelectorAll("input"));
        // The earlier snapshot still answers.
        Assert.Equal("l", Ids(ById(d, "input").Labels));
    }

    // ---- form.html ----

    [Fact]
    public void A_form_attribute_names_the_form_inside_a_host_in_the_controls_own_scope()
    {
        Document d = Parse("<div id=other><template shadowrootmode=open><button id=button-in-shadow form=fancy-form-1></button></template></div>"
            + "<button id=reset-1 type=reset form=fancy-form-1></button><fancy-form-1 id=fancy-form-1><template shadowrootmode=open shadowrootreferencetarget=real-form><form id=real-form><input id=in></form></template></fancy-form-1>");
        Node form = ById(d, "fancy-form-1").ShadowRoot.GetElementById("real-form");
        Assert.Equal(form.Index, ById(d, "reset-1").FormOwner.Index);
        // A control in another tree scope does not reach the form by id; the input inside the form has it as ancestor.
        Assert.True(ById(d, "button-in-shadow").FormOwner.IsNull);
        Assert.Equal(form.Index, ById(d, "in").FormOwner.Index);
    }

    [Fact]
    public void The_form_owner_follows_the_target_through_nested_hosts_and_its_changes()
    {
        MutableDocument m = MutableDocument.Parse("<body><button id=reset form=fancy5></button><fancy-form id=fancy5><template shadowrootmode=open shadowrootreferencetarget=nested>"
            + "<nested-element id=nested><template shadowrootmode=open shadowrootreferencetarget=real-form><form id=real-form></form></template></nested-element>"
            + "<button id=inside form=nested></button></template></fancy-form></body>");
        Document d = m.Commit().Snapshot.Document;
        Node real = ById(d, "nested").ShadowRoot.GetElementById("real-form");
        Assert.Equal(real.Index, ById(d, "reset").FormOwner.Index);
        // The button in the outer root names the nested host in its own scope.
        Assert.Equal(real.Index, ById(d, "inside").FormOwner.Index);
        m.Root.GetElementById("fancy5").ShadowRoot.SetReferenceTarget("nope");
        Assert.True(ById(m.Commit().Snapshot.Document, "reset").FormOwner.IsNull);
        m.Root.GetElementById("fancy5").ShadowRoot.SetReferenceTarget("nested");
        Assert.Equal("real-form", ById(m.Commit().Snapshot.Document, "reset").FormOwner.Id);
    }

    // ---- commandfor, popovertarget, interestfor, the invoker attributes: the target the host stands for ----

    [Theory]
    [InlineData("commandfor", "button")]
    [InlineData("popovertarget", "button")]
    [InlineData("interestfor", "a")]
    public void An_invoker_attribute_resolves_through_the_reference_target(string attribute, string tag)
    {
        Document d = Parse($"<{tag} id=invoker {attribute}=x-popover-1></{tag}><x-popover-1 id=x-popover-1 popover><template shadowrootmode=open shadowrootreferencetarget=popover><div id=popover popover></div></template></x-popover-1>");
        Node invoker = ById(d, "invoker");
        string id = invoker.GetAttribute(attribute)!;
        Assert.Equal("x-popover-1", invoker.GetElementById(id).Id);
        Assert.Equal("popover", invoker.GetReferencedElement(id).Id);
    }
}
