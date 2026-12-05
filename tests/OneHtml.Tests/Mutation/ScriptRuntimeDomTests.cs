using System.Collections.Generic;
using RecursiveAI.OneHtml.Css;
using RecursiveAI.OneHtml.Dom;
using RecursiveAI.OneHtml.Events;
using RecursiveAI.OneHtml.Mutation;
using RecursiveAI.OneHtml.Selectors;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Mutation;

/// <summary>
/// Form-associated custom elements in constraint validation (HTML 4.13.7.4, 4.16.3), the synthetic pointer click (HTML "fire a synthetic pointer
/// event") and the XML routes of fragment parsing and serialization (HTML 14.3, 14.4; DOM Parsing).
/// </summary>
public sealed class ScriptRuntimeDomTests
{
    private const string Xhtml = "http://www.w3.org/1999/xhtml";

    private static MutableDocument Doc(string body) => MutableDocumentTests.Doc(body);

    private static List<MutableNode> Kids(MutableNode n)
    {
        var l = new List<MutableNode>();
        foreach (MutableNode c in n.Children)
        {
            l.Add(c);
        }

        return l;
    }

    private static MutableNode Find(MutableDocument d, string id) => MutableDocumentTests.Find(d, id);

    private static CustomElementTests.Def InvalidFace(MutableDocument d, string name)
    {
        var def = new CustomElementTests.Def(name, face: true);
        def.OnConstruct = e => d.CustomElements.AttachInternals(e).SetValidity(ValidationProblems.ValueMissing, "req");
        return def;
    }

    // ---- :valid and :invalid ----

    [Fact] // the repro: setValidity in the constructor of a formAssociated element inside a form
    public void A_form_associated_element_that_set_a_validity_flag_matches_invalid_and_so_does_its_form()
    {
        MutableDocument d = Doc("<form id=f><fieldset id=fs><x-f id=a></x-f></fieldset></form>");
        d.CustomElements.Define(InvalidFace(d, "x-f"));
        MutableNode a = Find(d, "a");
        Assert.True(a.Matches(":invalid"));
        Assert.False(a.Matches(":valid"));
        Assert.True(Find(d, "f").Matches(":invalid"));
        Assert.True(Find(d, "fs").Matches(":invalid"));
        Assert.False(Find(d, "f").Matches(":valid"));

        // Parsed after the definition exists: the element is constructed by the parser path, not upgraded.
        MutableNode b = d.CreateElement("x-f");
        Find(d, "fs").AppendChild(b);
        Assert.True(b.Matches(":invalid"));
    }

    [Fact] // clearing the flags makes it valid again, and a form-associated element starts valid
    public void A_form_associated_element_is_valid_until_a_flag_is_set()
    {
        MutableDocument d = Doc("<form id=f><x-ok id=a></x-ok></form>");
        d.CustomElements.Define(new CustomElementTests.Def("x-ok", face: true));
        MutableNode a = Find(d, "a");
        Assert.True(a.Matches(":valid"));
        Assert.False(a.Matches(":invalid"));
        Assert.True(Find(d, "f").Matches(":valid"));

        ElementInternals i = d.CustomElements.AttachInternals(a);
        i.SetValidity(ValidationProblems.CustomError, "bad");
        Assert.True(a.Matches(":invalid"));
        Assert.True(Find(d, "f").Matches(":invalid"));
        i.SetValidity(ValidationProblems.None);
        Assert.True(a.Matches(":valid"));
        Assert.True(Find(d, "f").Matches(":valid"));
    }

    [Fact] // a custom element that is not form-associated is no candidate
    public void A_plain_custom_element_matches_neither()
    {
        MutableDocument d = Doc("<form><x-plain id=a></x-plain></form>");
        d.CustomElements.Define(new CustomElementTests.Def("x-plain"));
        Assert.False(Find(d, "a").Matches(":valid"));
        Assert.False(Find(d, "a").Matches(":invalid"));
    }

    [Fact] // HTML 4.13.7.4: disabled, readonly and a datalist ancestor bar the element from constraint validation
    public void Barred_form_associated_elements_match_neither()
    {
        MutableDocument d = Doc("<form><x-b id=dis disabled></x-b><x-b id=ro readonly></x-b><datalist><x-b id=dl></x-b></datalist>" +
            "<fieldset disabled><x-b id=fsd></x-b></fieldset><x-b id=ok></x-b></form>");
        d.CustomElements.Define(InvalidFace(d, "x-b"));
        foreach (string id in new[] { "dis", "ro", "dl", "fsd" })
        {
            Assert.False(Find(d, id).Matches(":invalid"), id);
            Assert.False(Find(d, id).Matches(":valid"), id);
        }

        Assert.True(Find(d, "ok").Matches(":invalid"));
        Assert.True(Find(d, "ok").Parent.Matches(":invalid"));

        // A barred element does not make its form invalid.
        MutableDocument d2 = Doc("<form id=f><x-b id=dis disabled></x-b></form>");
        d2.CustomElements.Define(InvalidFace(d2, "x-b"));
        Assert.True(Find(d2, "f").Matches(":valid"));

        Find(d, "dis").RemoveAttribute("disabled");
        Assert.True(Find(d, "dis").Matches(":invalid"));
    }

    [Fact] // setValidity reaches the styles through the form-state changes: the element, its fieldset and its form restyle
    public void SetValidity_restyles_the_element_and_its_form()
    {
        MutableDocument d = Doc("<style>x-r:invalid{color:red} x-r:valid{color:green} form:invalid{color:blue} fieldset:invalid{color:orange}</style>" +
            "<form id=f><fieldset id=fs><x-r id=a></x-r></fieldset></form>");
        d.CustomElements.Define(new CustomElementTests.Def("x-r", face: true));
        WorkingSnapshot s = d.Snapshot();
        LiveDocumentStyles live = LiveDocumentStyles.Create(DocumentStyles.Create(s.Document, new StyleContext { FormState = d.GetFormStateOverrides(s) }));
        string C(string id) => live.GetStyle(s.ToNode(Find(d, id))).GetPropertyValue("color");
        Assert.Equal("green", C("a"));
        Assert.NotEqual("blue", C("f"));

        ElementInternals internals = d.CustomElements.AttachInternals(Find(d, "a"));
        internals.SetValidity(ValidationProblems.ValueMissing, "req");
        var changes = new List<FormStateChange>();
        Assert.True(d.TakeFormStateChanges(s, changes) > 0);
        live.ApplyFormState(System.Runtime.InteropServices.CollectionsMarshal.AsSpan(changes));
        Assert.Equal("red", C("a"));
        Assert.Equal("blue", C("f"));
        Assert.Equal("orange", C("fs"));

        // The narrow restyle equals a fresh computation.
        DocumentStyles fresh = DocumentStyles.Create(s.Document, new StyleContext { FormState = d.GetFormStateOverrides(s) });
        foreach (string id in new[] { "a", "f", "fs" })
        {
            Node n = s.ToNode(Find(d, id));
            Assert.Equal(fresh.GetStyle(n).GetPropertyValue("color"), live.GetStyle(n).GetPropertyValue("color"));
        }

        internals.SetValidity(ValidationProblems.None);
        changes.Clear();
        Assert.True(d.TakeFormStateChanges(s, changes) > 0);
        live.ApplyFormState(System.Runtime.InteropServices.CollectionsMarshal.AsSpan(changes));
        Assert.Equal("green", C("a"));
        Assert.NotEqual("blue", C("f"));
    }

    // ---- synthetic click ----

    [Fact] // click() fires a PointerEvent: pointerId -1, empty pointerType, not primary, untrusted
    public void Click_dispatches_a_synthetic_PointerEvent()
    {
        MutableDocument d = Doc("<button id=b>x</button>");
        MutableNode b = Find(d, "b");
        PointerEvent? seen = null;
        bool trusted = true;
        b.AddEventListener("click", e =>
        {
            seen = e as PointerEvent;
            trusted = e.IsTrusted;
        });
        b.Click();
        Assert.NotNull(seen);
        Assert.Equal(-1, seen!.PointerId);
        Assert.Equal(string.Empty, seen.PointerType);
        Assert.False(seen.IsPrimary);
        Assert.True(seen.Bubbles);
        Assert.True(seen.Cancelable);
        Assert.True(seen.Composed);
        Assert.False(trusted);
        Assert.Equal(0, seen.Button);
        Assert.Equal(0, seen.Buttons);
        Assert.Equal(0, seen.ClientX);
        Assert.Equal(0, seen.Pressure);
        Assert.Equal(0, seen.Detail);
        Assert.IsAssignableFrom<MouseEvent>(seen);
    }

    [Fact] // the click a label forwards to its control is a synthetic pointer event too
    public void A_label_forwards_a_PointerEvent_click()
    {
        MutableDocument d = Doc("<label id=l for=c>t</label><input id=c type=checkbox>");
        PointerEvent? seen = null;
        Find(d, "c").AddEventListener("click", e => seen = e as PointerEvent);
        Find(d, "l").DispatchEvent(new MouseEvent("click", bubbles: true, cancelable: true, composed: true));
        Assert.NotNull(seen);
        Assert.Equal(-1, seen!.PointerId);
        Assert.True(Find(d, "c").Checked);
    }

    [Fact] // a host's keyboard activation uses the same factory and still activates
    public void The_synthetic_click_factory_activates_a_checkbox()
    {
        MutableDocument d = Doc("<input id=c type=checkbox>");
        MutableNode c = Find(d, "c");
        PointerEvent e = PointerEvent.CreateSyntheticClick();
        e.IsTrusted = true;
        Assert.Equal("click", e.Type);
        c.DispatchEvent(e);
        Assert.True(c.Checked);
    }

    // ---- XML routes ----

    private static MutableDocument Xml(string body) =>
        MutableDocument.ParseXml("<html xmlns=\"" + Xhtml + "\" xmlns:p=\"urn:p\"><body id=\"b\">" + body + "</body></html>", "application/xhtml+xml");

    [Fact]
    public void A_shadow_root_in_an_XML_document_sets_and_gets_XML()
    {
        MutableDocument d = Xml("<div id=\"h\"/>");
        MutableNode host = d.GetElementById("h");
        MutableNode root = host.AttachShadow(new ShadowRootInit(ShadowRootMode.Open));
        root.SetInnerXml("<p:x xmlns:p=\"urn:p\">a<b>c</b>&amp;</p:x>");
        string xml = root.SerializeChildrenToXml();
        Assert.Contains("c</b>&amp;", xml);
        Assert.StartsWith("<p:x", xml, System.StringComparison.Ordinal);
        Assert.Equal("p:x", root.FirstChild.NodeName);

        // setHTMLUnsafe in an XML document parses XML too: no declarative shadow roots, and malformed text is a SyntaxError that changes nothing.
        root.SetInnerXml("<i/>");
        DomException ex = Assert.Throws<DomException>(() => root.SetInnerXml("<a><b></a>"));
        Assert.Equal(DomExceptionKind.SyntaxError, ex.Kind);
        Assert.Equal("i", root.FirstChild.LocalName);
        Assert.Single(Kids(root));
    }

    [Fact]
    public void InsertAdjacentXml_uses_the_XML_parser_in_the_context_of_the_target()
    {
        MutableDocument d = Xml("<div id=\"h\"><span id=\"s\"/></div>");
        MutableNode h = d.GetElementById("h");
        MutableNode s = d.GetElementById("s");
        s.InsertAdjacentXml(InsertPosition.BeforeBegin, "<a/>t<p:z/>");
        s.InsertAdjacentXml(InsertPosition.AfterEnd, "<e/>");
        h.InsertAdjacentXml(InsertPosition.AfterBegin, "<first/>");
        h.InsertAdjacentXml(InsertPosition.BeforeEnd, "<last/>");
        var names = new List<string>();
        foreach (MutableNode c in h.Children)
        {
            names.Add(c.NodeName);
        }

        Assert.Equal(["first", "a", "#text", "p:z", "span", "e", "last"], names);
        Assert.Equal("urn:p", Kids(h)[3].NamespaceUri);

        // Unlike the HTML parser, markup is not repaired: case is kept and a stray end tag is an error.
        s.InsertAdjacentXml(InsertPosition.BeforeBegin, "<Upper/>");
        Assert.Equal("Upper", s.PreviousSibling.LocalName);
        DomException ex = Assert.Throws<DomException>(() => s.InsertAdjacentXml(InsertPosition.AfterEnd, "<a>"));
        Assert.Equal(DomExceptionKind.SyntaxError, ex.Kind);
        Assert.Equal("e", s.NextSibling.LocalName);

        // No element parent for beforebegin on the document element's parent: the root is not an element.
        DomException ex2 = Assert.Throws<DomException>(() => d.DocumentElement.InsertAdjacentXml(InsertPosition.BeforeBegin, "<a/>"));
        Assert.Equal(DomExceptionKind.HierarchyRequest, ex2.Kind);
    }

    [Fact] // WPT domparsing/createContextualFragment-xhtml.xhtml: html, head and body in the markup are kept
    public void CreateContextualFragment_in_an_XML_document_keeps_html_head_and_body()
    {
        MutableDocument d = Xml("<div id=\"h\"/>");
        MutableNode h = d.GetElementById("h");
        MutableNode frag = d.CreateContextualFragment(h, "<html xmlns=\"" + Xhtml + "\"><head><title>t</title></head><body><p>x</p></body></html>");
        Assert.Single(Kids(frag));
        MutableNode html = frag.FirstChild;
        Assert.Equal("html", html.LocalName);
        Assert.Equal("head", html.FirstChild.LocalName);
        Assert.Equal("body", html.LastChild.LocalName);
        Assert.Equal("p", html.LastChild.FirstChild.LocalName);

        // A text node starts from its parent element; the document node has none, so the context is a body.
        MutableNode text = d.CreateTextNode("x");
        h.AppendChild(text);
        Assert.Single(Kids(d.CreateContextualFragment(text, "<a/>")));
        Assert.Single(Kids(d.CreateContextualFragment(d.Root, "<a/>")));

        DomException ex = Assert.Throws<DomException>(() => d.CreateContextualFragment(h, "<a><b></a>"));
        Assert.Equal(DomExceptionKind.SyntaxError, ex.Kind);
    }

    [Fact] // in an HTML document the HTML parser runs, and the html element's context is a body
    public void CreateContextualFragment_in_an_HTML_document_uses_the_HTML_parser()
    {
        MutableDocument d = Doc("<div id=h></div>");
        MutableNode frag = d.CreateContextualFragment(Find(d, "h"), "<td>a</td><p>b");
        // In a div, a td start tag is ignored: the text and the paragraph remain.
        Assert.Equal("a", frag.FirstChild.TextContent);
        Assert.Equal("p", frag.LastChild.LocalName);
        MutableNode f2 = d.CreateContextualFragment(d.DocumentElement, "<body><i>x</i></body>");
        Assert.Equal("i", f2.FirstChild.LocalName);
    }
}
