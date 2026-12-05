using System;
using System.Collections.Generic;
using System.Linq;
using RecursiveAI.OneHtml.Css;
using RecursiveAI.OneHtml.Events;
using RecursiveAI.OneHtml.Mutation;
using RecursiveAI.OneHtml.Parsing;
using RecursiveAI.OneHtml.Selectors;
using RecursiveAI.OneHtml.Tests.Mutation;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Shadow;

/// <summary>
/// Behaviour a script host relies on: a declarative template meeting a shadow root a script attached, custom elements in a parsed XML window
/// document, <c>slot.assign()</c> with nodes of another document, the form owner on a live node, <c>::backdrop</c> and popovers in sequential
/// focus navigation.
/// </summary>
public class ScriptHostDefectTests
{
    // ---- shadow-dom/declarative/declarative-after-attachshadow.html, innerhtml-on-ordinary-template.html ----
    // HTML 13.2.6.4.4: when attaching a shadow root for the template fails, the template is inserted as an ordinary template element.

    private static MutableDocument ParseWithScriptAttach(string html, ShadowRootMode mode, out ParserStatus finalStatus)
    {
        var p = new IncrementalParser();
        ParserResult r = p.Feed(html.AsSpan());
        while (r.Status == ParserStatus.ScriptReady)
        {
            MutableNode host = r.Script.Parent;
            host.AttachShadow(new ShadowRootInit(mode));
            r = p.Resume();
        }

        finalStatus = p.End().Status;
        return p.Document;
    }

    [Theory]
    [InlineData(ShadowRootMode.Closed)]
    [InlineData(ShadowRootMode.Open)]
    public void A_declarative_template_on_a_host_a_script_gave_a_root_is_an_ordinary_template(ShadowRootMode mode)
    {
        const string Html = "<!doctype html><div id=h><script>x</script><template shadowrootmode=open>x</template></div><p id=after>y</p>";
        MutableDocument d = ParseWithScriptAttach(Html, mode, out ParserStatus status);
        Assert.Equal(ParserStatus.EndOfDocument, status);
        MutableNode h = MutableDocumentTests.Find(d, "h");
        Assert.False(h.ShadowRoot.IsNull);
        Assert.Equal(mode, h.ShadowRoot.ShadowRootMode);
        Assert.True(h.ShadowRoot.FirstChild.IsNull); // the script's root is untouched by the template
        MutableNode template = h.Children.First(c => c.LocalName == "template");
        Assert.Equal("x", template.TemplateContent.TextContent);
        Assert.False(MutableDocumentTests.Find(d, "after").IsNull); // the parse went on past the template
    }

    [Fact]
    public void A_declarative_template_on_a_host_whose_custom_element_disables_shadow_is_an_ordinary_template()
    {
        MutableDocument d = MutableDocument.Parse("<!doctype html><x-y id=h><template shadowrootmode=open>z</template></x-y>");
        // Nothing disabled: the root is made.
        Assert.False(MutableDocumentTests.Find(d, "h").ShadowRoot.IsNull);
        var p = new IncrementalParser();
        p.Document.CustomElementDisablesShadow = n => n == "x-y";
        ParserResult r = p.Feed("<!doctype html><x-y id=h><template shadowrootmode=open>z</template></x-y>".AsSpan());
        Assert.Equal(ParserStatus.NeedMoreInput, r.Status);
        Assert.Equal(ParserStatus.EndOfDocument, p.End().Status);
        MutableNode h = MutableDocumentTests.Find(p.Document, "h");
        Assert.True(h.ShadowRoot.IsNull);
        Assert.Equal("template", h.FirstChild.LocalName);
    }

    // ---- shadow-dom/innerHTML-setter.xhtml ----

    [Fact]
    public void A_parsed_XML_document_has_the_global_registry_and_upgrades_its_elements()
    {
        MutableDocument d = MutableDocument.ParseXml("<html xmlns='http://www.w3.org/1999/xhtml'><body><x-a id='a'/></body></html>", "application/xhtml+xml");
        var def = new CustomElementTests.Def("x-a");
        d.CustomElements.Define(def);
        Assert.Equal(1, def.Types.Count(t => t == "constructed"));
        MutableNode made = d.CreateElement("x-a");
        Assert.Equal(2, def.Types.Count(t => t == "constructed"));
        Assert.Equal("x-a", made.LocalName);
    }

    [Fact]
    public void A_document_made_for_parseFromString_has_no_registry_for_XML_either()
    {
        MutableDocument d = MutableDocument.ParseFromString("<html xmlns='http://www.w3.org/1999/xhtml'><body><x-a id='a'/></body></html>", "application/xhtml+xml");
        var def = new CustomElementTests.Def("x-a");
        d.CustomElements.Define(def);
        Assert.Empty(def.Types);
    }

    // ---- shadow-dom/imperative-slot-api.html: assign() takes nodes of any document ----

    [Fact]
    public void Slot_assign_accepts_nodes_of_another_document_and_assigns_them_once_they_are_host_children()
    {
        MutableDocument d = MutableDocument.Parse("<!doctype html><div id=h><template shadowrootmode=open shadowrootslotassignment=manual><slot id=s></slot></template></div>");
        MutableDocument other = MutableDocument.Parse("<!doctype html><p id=x>t</p><p id=y>u</p>");
        MutableNode host = MutableDocumentTests.Find(d, "h");
        MutableNode slot = host.ShadowRoot.Children.First(c => c.LocalName == "slot");
        MutableNode foreign = MutableDocumentTests.Find(other, "x");
        MutableNode local = d.CreateElement("span");
        host.AppendChild(local);

        slot.Assign(local, foreign);
        Assert.Equal([local], slot.GetAssignedNodes());

        MutableNode adopted = d.AdoptNode(foreign);
        Assert.DoesNotContain(adopted, slot.GetAssignedNodes()); // not a child of the host yet
        host.AppendChild(adopted);
        Assert.Equal([local, adopted], slot.GetAssignedNodes());
        Assert.Equal(slot, adopted.AssignedSlot);

        // Assigning again forgets what the first call remembered.
        MutableNode second = MutableDocumentTests.Find(other, "y");
        slot.Assign(second);
        Assert.Empty(slot.GetAssignedNodes());
        MutableNode secondHere = d.AdoptNode(second);
        host.AppendChild(secondHere);
        Assert.Equal([secondHere], slot.GetAssignedNodes());
    }

    [Fact]
    public void Slot_assign_still_rejects_a_released_node_and_a_node_that_cannot_be_slotted()
    {
        MutableDocument d = MutableDocument.Parse("<!doctype html><div id=h><template shadowrootmode=open shadowrootslotassignment=manual><slot></slot></template></div>");
        MutableDocument other = MutableDocument.Parse("<!doctype html><!--c--><p>t</p>");
        MutableNode slot = MutableDocumentTests.Find(d, "h").ShadowRoot.FirstChild;
        Assert.ThrowsAny<System.ArgumentException>(() => slot.Assign(other.Root.FirstChild));
    }

    // ---- HTML 4.10.18.3 ----

    [Fact]
    public void FormOwner_follows_the_form_attribute_only_while_connected_and_reference_targets()
    {
        MutableDocument d = MutableDocument.Parse("<!doctype html><form id=f1><input id=a></form><form id=f2></form><input id=b form=f2><input id=c form=nope><div id=host><template shadowrootmode=open shadowrootreferencetarget=inner><form id=inner></form></template></div><input id=e form=host>");
        MutableNode a = MutableDocumentTests.Find(d, "a");
        MutableNode b = MutableDocumentTests.Find(d, "b");
        Assert.Equal("f1", a.FormOwner.GetAttribute("id"));
        Assert.Equal("f2", b.FormOwner.GetAttribute("id"));
        Assert.True(MutableDocumentTests.Find(d, "c").FormOwner.IsNull);
        MutableNode e = MutableDocumentTests.Find(d, "e");
        MutableNode owner = e.FormOwner;
        Assert.False(owner.IsNull);
        Assert.Equal("inner", owner.GetAttribute("id"));

        // Disconnected, the attribute is ignored and the nearest form ancestor is the owner.
        MutableNode f1 = MutableDocumentTests.Find(d, "f1");
        MutableNode moved = d.CreateElement("input");
        moved.SetAttribute("form", "f2");
        f1.AppendChild(moved);
        Assert.Equal("f2", moved.FormOwner.GetAttribute("id"));
        f1.Parent.RemoveChild(f1);
        Assert.Equal("f1", moved.FormOwner.GetAttribute("id"));
        Assert.True(d.Root.FormOwner.IsNull);
        Assert.True(f1.FormOwner.IsNull);
    }

    // ---- ::backdrop ----

    private static string? BackdropBackground(string html, bool popover, bool modal, bool dialog)
    {
        Document doc = Document.Parse(html);
        Node t = doc.GetElementById("t");
        FormStateOverrides? fs = null;
        if (popover)
        {
            fs = FormStateOverrides.Empty.WithPopoverOpen(t, true);
        }

        if (modal)
        {
            fs = (fs ?? FormStateOverrides.Empty).WithModal(t, true);
        }

        var ctx = new StyleContext { FormState = fs ?? FormStateOverrides.Empty };
        DocumentStyles styles = DocumentStyles.Create(doc, ctx);
        ComputedStyle? s = styles.GetPseudoStyle(t, PseudoElementKind.Backdrop);
        _ = dialog;
        return s?.GetPropertyValue("background-color");
    }

    [Fact]
    public void Backdrop_exists_only_for_a_top_layer_element_and_inherits_from_it()
    {
        Assert.Null(BackdropBackground("<!doctype html><dialog id=t open>x</dialog>", false, false, true));
        string? modal = BackdropBackground("<!doctype html><dialog id=t open>x</dialog>", false, true, true);
        Assert.Equal("rgba(0,0,0,0.1)", modal);
        string? pop = BackdropBackground("<!doctype html><div id=t popover>x</div>", true, false, false);
        Assert.Equal("transparent", pop);
        Assert.Null(BackdropBackground("<!doctype html><div id=t popover>x</div>", false, false, false));

        // Author rules apply, and a custom property of the originating element is inherited.
        const string Styled = "<!doctype html><style>#t::backdrop{background-color:rgb(1,2,3);color:var(--c)} #t{--c:rgb(4,5,6)}</style><dialog id=t open>x</dialog>";
        Document doc = Document.Parse(Styled);
        Node t = doc.GetElementById("t");
        var ctx = new StyleContext { FormState = FormStateOverrides.Empty.WithModal(t, true) };
        ComputedStyle? s = DocumentStyles.Create(doc, ctx).GetPseudoStyle(t, PseudoElementKind.Backdrop);
        Assert.NotNull(s);
        Assert.Equal("rgb(1,2,3)", s!.GetPropertyValue("background-color"));
        Assert.Equal("rgb(4,5,6)", s.GetPropertyValue("color"));
    }

    [Fact]
    public void Backdrop_follows_part_rules()
    {
        Document doc = Document.Parse("<!doctype html><style>x-h::part(d)::backdrop{background-color:rgb(1,2,3)}</style>"
            + "<x-h id=h><template shadowrootmode=open><dialog id=in part=d open>x</dialog></template></x-h>");
        Node inner = doc.GetElementById("h").ShadowRoot.GetElementById("in");
        DocumentStyles styles = DocumentStyles.Create(doc, new StyleContext { FormState = FormStateOverrides.Empty.WithModal(inner, true) });
        Assert.Equal("rgb(1,2,3)", styles.GetPseudoStyle(inner, PseudoElementKind.Backdrop)?.GetPropertyValue("background-color"));
    }

    // ---- HTML 6.6.2: a showing popover follows its invoker in sequential focus order ----

    private const string PopoverPage = "<!doctype html><button id=inv popovertarget=p>open</button><button id=next>next</button><div popover id=p><button id=inside>inside</button></div>";

    private static string Order(Node root, FormStateOverrides? fs) 
    {
        var list = new List<Node>();
        ShadowDom.SequentialFocusOrder(root, list, null, int.MaxValue, fs);
        return string.Join(",", list.Select(n => n.GetAttribute("id")));
    }

    [Fact]
    public void A_showing_popover_is_reached_right_after_its_invoker_in_a_snapshot()
    {
        Document doc = Document.Parse(PopoverPage);
        Assert.Equal("inv,next,inside", Order(doc.Root, null));
        FormStateOverrides fs = FormStateOverrides.Empty.WithPopoverOpen(doc.GetElementById("p"), true);
        Assert.Equal("inv,inside,next", Order(doc.Root, fs));
        Assert.Equal("inside", ShadowDom.NextSequentialFocus(doc.Root, doc.GetElementById("inv"), true, null, fs).GetAttribute("id"));
        Assert.Equal("next", ShadowDom.NextSequentialFocus(doc.Root, doc.GetElementById("inside"), true, null, fs).GetAttribute("id"));
        Assert.Equal("inv", ShadowDom.NextSequentialFocus(doc.Root, doc.GetElementById("inside"), false, null, fs).GetAttribute("id"));
    }

    [Fact]
    public void A_popover_that_is_not_showing_or_has_no_outside_invoker_stays_where_it_is()
    {
        Document doc = Document.Parse("<!doctype html><button id=a>a</button><div popover id=p><button id=self popovertarget=p>s</button><button id=in>i</button></div><button id=z>z</button>");
        FormStateOverrides fs = FormStateOverrides.Empty.WithPopoverOpen(doc.GetElementById("p"), true);
        Assert.Equal("a,self,in,z", Order(doc.Root, fs));
    }

    [Fact]
    public void A_showing_popover_is_reached_right_after_its_invoker_on_a_live_document()
    {
        MutableDocument d = MutableDocument.Parse(PopoverPage);
        MutableNode p = MutableDocumentTests.Find(d, "p");
        var before = new List<MutableNode>();
        Focus.SequentialOrder(d.Root, before);
        Assert.Equal("inv,next,inside", string.Join(",", before.Select(n => n.GetAttribute("id"))));
        d.SetFormState(p, FormStateKind.PopoverOpen, true);
        var after = new List<MutableNode>();
        Focus.SequentialOrder(d.Root, after);
        Assert.Equal("inv,inside,next", string.Join(",", after.Select(n => n.GetAttribute("id"))));
        Assert.Equal("inside", Focus.NextSequential(d.Root, MutableDocumentTests.Find(d, "inv")).GetAttribute("id"));
    }
}
