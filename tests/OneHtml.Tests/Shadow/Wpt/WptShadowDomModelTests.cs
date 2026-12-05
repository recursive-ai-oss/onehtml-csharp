using System.Collections.Generic;
using RecursiveAI.OneHtml.Mutation;
using Xunit;
using static RecursiveAI.OneHtml.Tests.Shadow.Wpt.WptDom;
using static RecursiveAI.OneHtml.Tests.Shadow.Wpt.WptTree;

namespace RecursiveAI.OneHtml.Tests.Shadow.Wpt;

/// <summary>shadow-dom model pages (ShadowRoot interface, shadowRoot attribute, clonable, upper-boundary encapsulation, form controls) translated.</summary>
public class WptShadowDomModelTests
{
    [Fact]
    [WptShadow("shadow-dom/Element-interface-shadowRoot-attribute.html")]
    [WptShadow("shadow-dom/untriaged/elements-and-dom-objects/extensions-to-element-interface/attributes/test-006.html")]
    [WptShadow("shadow-dom/untriaged/elements-and-dom-objects/extensions-to-element-interface/methods/test-001.html")]
    public void ShadowRoot_property_returns_open_roots_to_scripts_only()
    {
        // The library is the user agent (it returns closed roots); what a script sees is GetAssignedSlot(openOnly) style: ShadowRootMode says which.
        (MutableDocument d, MutableNode body) = NewDoc();
        MutableNode host = d.CreateElement("div");
        Assert.True(host.ShadowRoot.IsNull);
        MutableNode open = host.AttachShadow(new ShadowRootInit(ShadowRootMode.Open));
        Assert.Equal(open, host.ShadowRoot);
        Assert.Equal(ShadowRootMode.Open, host.ShadowRoot.ShadowRootMode);
        MutableNode closedHost = d.CreateElement("div");
        MutableNode closed = closedHost.AttachShadow(new ShadowRootInit(ShadowRootMode.Closed));
        Assert.Equal(ShadowRootMode.Closed, closed.ShadowRootMode);
        // only elements are hosts
        Assert.True(d.CreateTextNode("").ShadowRoot.IsNull);
        Assert.True(d.CreateComment("").ShadowRoot.IsNull);
        Assert.True(d.Root.ShadowRoot.IsNull);
        MutableNode h2 = d.CreateElement("div");
        body.AppendChild(h2);
        Assert.True(h2.ShadowRoot.IsNull);
        Assert.True(h2.AttachShadow(new ShadowRootInit(ShadowRootMode.Open)).IsShadowRoot);
    }

    [Fact]
    [WptShadow("shadow-dom/ShadowRoot-interface.html")]
    [WptShadow("shadow-dom/untriaged/elements-and-dom-objects/shadowroot-object/shadowroot-attributes/test-009.html")]
    [WptShadow("shadow-dom/untriaged/elements-and-dom-objects/shadowroot-object/shadowroot-attributes/test-010.html")]
    [WptShadow("shadow-dom/untriaged/elements-and-dom-objects/shadowroot-object/shadowroot-attributes/test-012.html")]
    [WptShadow("shadow-dom/untriaged/elements-and-dom-objects/shadowroot-object/shadowroot-attributes/test-013.html")]
    [WptShadow("shadow-dom/untriaged/elements-and-dom-objects/shadowroot-object/shadowroot-methods/test-001.html")]
    [WptShadow("shadow-dom/untriaged/elements-and-dom-objects/shadowroot-object/shadowroot-methods/test-010.html")]
    public void ShadowRoot_host_innerHTML_getElementById_and_clone()
    {
        (MutableDocument d, MutableNode body) = NewDoc();
        foreach (ShadowRootMode mode in new[] { ShadowRootMode.Open, ShadowRootMode.Closed })
        {
            MutableNode host = d.CreateElement("div");
            MutableNode root = host.AttachShadow(new ShadowRootInit(mode));
            Assert.Equal(host, root.Host);
            Assert.Equal(NodeKind.ShadowRoot, root.Kind); // a DocumentFragment (nodeType 11) in the DOM
            Assert.Equal("", root.GetHtml());
            root.AppendChild(d.CreateTextNode("hello"));
            Assert.Equal("hello", root.GetHtml());
            root.AppendChild(d.CreateElement("span"));
            Assert.Equal("hello<span></span>", root.GetHtml());

            root.SetInnerHtml("hello");
            Assert.Single(root.Children);
            Assert.Equal(NodeKind.Text, root.FirstChild.Kind);
            Assert.Equal("hello", root.FirstChild.Data);
            root.SetInnerHtml("<b>hello</b>");
            Assert.Single(root.Children);
            Assert.Equal("b", root.FirstChild.LocalName);
            Assert.Equal("<b>hello</b>", root.GetHtml());
            root.SetInnerHtml("");
            Assert.True(root.FirstChild.IsNull);

            root.SetInnerHtml("<input type=\"text\"><div id=divId>new text</div>");
            Assert.Equal("<input type=\"text\"><div id=\"divId\">new text</div>", root.GetHtml());
            Assert.Equal("divId", Q(root, "#divId").GetAttribute("id"));
            Assert.Equal(root.FirstChild.NextSibling, root.GetElementById("divId"));

            Assert.Equal(DomExceptionKind.NotSupportedError, Throws(() => d.CloneNode(root)));
            Assert.Equal("NotSupportedError", Assert.Throws<DomException>(() => d.CloneNode(root)).Name);
        }

        MutableNode h = d.CreateElement("div");
        body.AppendChild(h);
        MutableNode r = h.AttachShadow(new ShadowRootInit(ShadowRootMode.Open));
        Assert.True(r.GetElementById("span_id").IsNull);
        MutableNode child = r.AppendChild(d.CreateElement("span"));
        child.SetAttribute("id", "span_id");
        Assert.Equal(child, r.GetElementById("span_id"));
    }

    [Fact]
    [WptShadow("shadow-dom/untriaged/shadow-trees/upper-boundary-encapsulation/shadow-root-001.html")]
    [WptShadow("shadow-dom/untriaged/shadow-trees/upper-boundary-encapsulation/ownerdocument-001.html")]
    [WptShadow("shadow-dom/untriaged/shadow-trees/upper-boundary-encapsulation/ownerdocument-002.html")]
    public void A_shadow_root_has_no_parent_and_everything_in_a_root_belongs_to_one_document()
    {
        // Several documents (createHTMLDocument) exist only when adopt/import lands; the single-document parts follow.
        (MutableDocument d, MutableNode body) = NewDoc();
        MutableNode root = body.AttachShadow(new ShadowRootInit(ShadowRootMode.Open));
        Assert.True(root.Parent.IsNull);
        MutableNode div = d.CreateElement("div");
        root.AppendChild(div);
        Assert.Equal(root, div.Parent);
        MutableNode inner = div.AttachShadow(new ShadowRootInit(ShadowRootMode.Open));
        Assert.True(inner.Parent.IsNull);

        // every element of a root that holds every safelisted element is in the root's tree and the document's composed tree
        (MutableDocument e, MutableNode ebody) = NewDoc();
        foreach (string host in new[] { "div", "span", "section", "article" })
        {
            MutableNode element = e.CreateElement(host);
            ebody.AppendChild(element);
            MutableNode sr = element.AttachShadow(new ShadowRootInit(ShadowRootMode.Open));
            foreach (string name in new[] { "article", "aside", "blockquote", "div", "footer", "h1", "header", "main", "nav", "p", "section", "span" })
            {
                MutableNode c = sr.AppendChild(e.CreateElement(name));
                Assert.Equal(sr, c.ContainingShadowRoot);
                Assert.Equal(e.Root, c.GetRootNode(composed: true));
                Assert.True(c.IsConnected);
            }
        }

        // nesting of 16 hosts each with a root
        MutableNode tail = ebody;
        for (int depth = 1; depth <= 16; depth++)
        {
            MutableNode x = e.CreateElement("div");
            x.SetAttribute("id", "depth-" + depth);
            tail.AppendChild(x);
            tail = x;
        }

        for (int depth = 1; depth <= 16; depth++)
        {
            MutableNode host = Q(ebody, "#depth-" + depth);
            if (host.IsNull)
            {
                host = DeepFind(ebody, "depth-" + depth);
            }

            MutableNode sr = host.AttachShadow(new ShadowRootInit(ShadowRootMode.Open));
            Assert.Equal(host, sr.Host);
        }
    }

    private static MutableNode DeepFind(MutableNode root, string id)
    {
        foreach (MutableNode n in Descendants(root))
        {
            if (n.Kind == NodeKind.Element && n.GetAttribute("id") == id)
            {
                return n;
            }
        }

        return default;
    }

    [Fact]
    [WptShadow("shadow-dom/shadow-root-clonable.html")]
    public void Clonable_roots_are_cloned_with_their_host_and_others_are_not()
    {
        (MutableDocument d, _) = NewDoc();
        MutableNode div = d.CreateElement("div");
        MutableNode root = div.AttachShadow(new ShadowRootInit(ShadowRootMode.Open) { Clonable = true });
        root.SetInnerHtml("<input><div><span></span></div>");
        Assert.True(root.Clonable);
        MutableNode clone = d.CloneNode(div, true);
        Assert.True(clone.ShadowRoot.Clonable);
        Assert.Equal(2, ChildElementCount(clone.ShadowRoot));
        Assert.Equal("input", FirstElementChild(clone.ShadowRoot).LocalName);
        Assert.Equal("span", FirstElementChild(LastElementChild(clone.ShadowRoot)).LocalName);
        // a shallow clone still deep-clones the root
        MutableNode shallow = d.CloneNode(div, false);
        Assert.True(shallow.ShadowRoot.Clonable);
        Assert.Equal(2, ChildElementCount(shallow.ShadowRoot));
        Assert.Equal("span", FirstElementChild(LastElementChild(shallow.ShadowRoot)).LocalName);

        foreach (bool clonable in new[] { false })
        {
            MutableNode plain = d.CreateElement("div");
            MutableNode pr = plain.AttachShadow(new ShadowRootInit(ShadowRootMode.Open) { Clonable = clonable });
            pr.AppendChild(d.CreateElement("input"));
            Assert.False(pr.Clonable);
            Assert.True(d.CloneNode(plain, true).ShadowRoot.IsNull);
        }

        MutableNode wrapper = d.CreateElement("div");
        wrapper.SetHtmlUnsafe("<div><template shadowrootmode=open><input></template></div>");
        MutableNode dr = FirstElementChild(wrapper).ShadowRoot;
        Assert.False(dr.IsNull);
        Assert.False(dr.Clonable);
        Assert.True(FirstElementChild(d.CloneNode(wrapper, true)).ShadowRoot.IsNull);

        wrapper.SetHtmlUnsafe("<div><template shadowrootmode=open shadowrootclonable><input></template></div>");
        dr = FirstElementChild(wrapper).ShadowRoot;
        Assert.True(dr.Clonable);
        MutableNode cr = FirstElementChild(d.CloneNode(wrapper, true)).ShadowRoot;
        Assert.False(cr.IsNull);
        Assert.Equal("input", FirstElementChild(cr).LocalName);

        // roots inside template content are not cloned unless clonable
        MutableDocument page = MutableDocument.Parse("<!doctype html><template id=test><div id=host><template shadowrootmode=open><input></template></div></template>");
        MutableNode content = Q(page.Root, "#test").TemplateContent;
        Assert.False(Q(content, "#host").ShadowRoot.IsNull);
        Assert.True(Q(page.CloneNode(content, true), "#host").ShadowRoot.IsNull);
    }

    [Fact]
    [WptShadow("shadow-dom/form-control-form-attribute.html")]
    public void The_form_attribute_resolves_inside_the_controls_own_tree()
    {
        // :default is the default button of a form, found through the form owner (HTML 4.10.18.3).
        Document doc = Document.Parse("<!doctype html><div id=host><template shadowrootmode=open><form id=form></form><button id=b form=form></button></template></div>" +
            "<form id=form></form><button id=lightb form=form></button>");
        Node host = doc.GetElementById("host");
        Node b = host.ShadowRoot.GetElementById("b");
        Assert.False(b.IsNull);
        Assert.True(b.Matches(":default"));
        Assert.True(doc.GetElementById("lightb").Matches(":default"));
        // a control in a root does not find a form of the light tree, and the reverse
        Document other = Document.Parse("<!doctype html><div id=host><template shadowrootmode=open><button id=b form=form></button></template></div><form id=form></form>");
        Assert.False(other.GetElementById("host").ShadowRoot.GetElementById("b").Matches(":default"));
    }

    [Fact]
    [WptShadow("shadow-dom/input-type-radio.html")]
    public void Radio_groups_do_not_cross_the_shadow_boundary()
    {
        Document doc = Document.Parse("<!doctype html><input type=radio name=group id=l1 checked><div id=host><template shadowrootmode=closed><input type=radio name=group id=s1 checked></template></div>");
        Assert.True(doc.GetElementById("l1").Matches(":checked"));
        Assert.True(doc.GetElementById("host").ShadowRoot.GetElementById("s1").Matches(":checked"));
    }

    [Fact]
    [WptShadow("shadow-dom/untriaged/elements-and-dom-objects/shadowroot-object/shadowroot-attributes/test-011.html")]
    public void A_style_element_in_a_root_is_an_element_of_that_root()
    {
        // styleSheets itself is the cascade layer's (the scoped cascade); the tree half is that the style element belongs to the root.
        (MutableDocument d, MutableNode body) = NewDoc();
        MutableNode host = d.CreateElement("div");
        body.AppendChild(host);
        MutableNode s = host.AttachShadow(new ShadowRootInit(ShadowRootMode.Open));
        MutableNode style = s.AppendChild(d.CreateElement("style"));
        Assert.Equal(s, style.ContainingShadowRoot);
        Assert.Equal(new[] { style }, QAll(s, "style"));
    }

    [Fact]
    [WptShadow("shadow-dom/untriaged/html-elements-in-shadow-trees/inert-html-elements/test-002.html")]
    public void A_link_in_a_root_is_not_in_the_light_tree()
    {
        (MutableDocument d, MutableNode body) = NewDoc();
        MutableNode root = d.CreateElement("div");
        body.AppendChild(root);
        MutableNode s = root.AttachShadow(new ShadowRootInit(ShadowRootMode.Open));
        MutableNode link = d.CreateElement("link");
        link.SetAttribute("rel", "stylesheet");
        s.AppendChild(link);
        Assert.Empty(QAll(d.Root, "link"));
        Assert.Equal(new[] { link }, QAll(s, "link"));
    }

    [Fact]
    [WptShadow("shadow-dom/untriaged/user-interaction/editing/inheritance-of-content-editable-001.html")]
    public void A_root_takes_no_contenteditable_of_its_own()
    {
        (MutableDocument d, MutableNode body) = NewDoc();
        MutableNode host = d.CreateElement("div");
        host.SetAttribute("contenteditable", "true");
        body.AppendChild(host);
        MutableNode s = host.AttachShadow(new ShadowRootInit(ShadowRootMode.Open));
        Assert.False(s.HasAttribute("contenteditable"));
        Assert.Equal("true", host.GetAttribute("contenteditable"));
        // the script property (undefined on a root) is a language-level property; the tree has no attribute to inherit on the root.
        _ = new List<int>();
    }
}
