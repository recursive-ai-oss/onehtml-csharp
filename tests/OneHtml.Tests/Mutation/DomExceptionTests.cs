using System;
using System.Collections.Generic;
using System.Linq;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Mutation;

/// <summary>
/// The kinds of <see cref="DomException"/> the mutating operations throw and the order of the checks, translated from the WPT
/// <c>dom/nodes</c> pages <c>Node-insertBefore</c>, <c>Node-appendChild</c>, <c>Node-replaceChild</c>, <c>Node-removeChild</c>,
/// <c>pre-insertion-validation-notfound.js</c>, <c>pre-insertion-validation-hierarchy.js</c>, <c>Element-setAttribute*</c> and
/// <c>Document-createElement</c> (vendored in <c>testdata/wpt/dom-nodes</c>). The cases that need a second document node, processing
/// instructions, CDATA sections or JavaScript argument coercion are listed in <c>docs/mutation-hooks.md</c>.
/// </summary>
public class DomExceptionTests
{
    private static MutableDocument NewDoc() => MutableDocument.Parse("<!doctype html><html><head></head><body><div id=log></div></body></html>");

    private static MutableNode Div(MutableDocument d) => d.CreateElement("div");

    private static void Throws(DomExceptionKind kind, Action a)
    {
        DomException e = Assert.Throws<DomException>(a);
        Assert.Equal(kind, e.Kind);
    }

    // insertFunc of the pages: insertBefore(node, child) or replaceChild(node, child), the child argument being the second one for both.
    private static void Insert(string method, MutableNode parent, MutableNode node, MutableNode child)
    {
        if (method == "insertBefore")
        {
            parent.InsertBefore(node, child);
        }
        else
        {
            parent.ReplaceChild(node, child);
        }
    }

    private static MutableNode Doctype(MutableDocument d) => d.Root.FirstChild;

    // ---- the names ----

    [Fact]
    public void Every_dom_exception_name_has_a_kind_with_the_same_name_and_the_old_names_keep_their_values()
    {
        Assert.Equal(DomExceptionKind.HierarchyRequest, DomExceptionKind.HierarchyRequestError);
        Assert.Equal(DomExceptionKind.NotFound, DomExceptionKind.NotFoundError);
        Assert.Equal(DomExceptionKind.InvalidCharacter, DomExceptionKind.InvalidCharacterError);
        Assert.Equal(DomExceptionKind.WrongDocument, DomExceptionKind.WrongDocumentError);
        Assert.Equal(0, (int)DomExceptionKind.HierarchyRequest);
        Assert.Equal(1, (int)DomExceptionKind.NotFound);
        Assert.Equal(2, (int)DomExceptionKind.InvalidCharacter);
        Assert.Equal(3, (int)DomExceptionKind.WrongDocument);
        Assert.Equal(4, (int)DomExceptionKind.StaleNode);
        Assert.Equal(5, (int)DomExceptionKind.LimitExceeded);
        foreach (string name in new[] { "NamespaceError", "InvalidStateError", "NotSupportedError", "SyntaxError", "IndexSizeError", "InUseAttributeError", "InvalidNodeTypeError", "NotAllowedError" })
        {
            Assert.True(Enum.IsDefined(typeof(DomExceptionKind), name), name);
        }
    }

    [Fact]
    public void The_exception_name_property_is_the_dom_name()
    {
        MutableDocument d = NewDoc();
        Assert.Equal("HierarchyRequestError", Assert.Throws<DomException>(() => d.Root.AppendChild(d.CreateTextNode("x"))).Name);
        Assert.Equal("NotFoundError", Assert.Throws<DomException>(() => Div(d).RemoveChild(Div(d))).Name);
        Assert.Equal("InvalidCharacterError", Assert.Throws<DomException>(() => d.CreateElement("a b")).Name);
        Assert.Equal("SyntaxError", Assert.Throws<DomException>(() => Div(d).AddClass("")).Name);
        Assert.Equal("IndexSizeError", Assert.Throws<DomException>(() => d.CreateTextNode("a").InsertData(2, "x")).Name);
        Assert.Equal("TypeError", Assert.Throws<DomException>(() => new MutationObserver((_, _) => { }).Observe(d.Root, new())).Name);
    }

    // ---- pre-insertion-validation-notfound.js: the order of the steps ----

    [Theory]
    [InlineData("insertBefore")]
    [InlineData("replaceChild")]
    public void Step_1_the_parent_type_comes_before_step_3_the_child_check(string method)
    {
        MutableDocument d = NewDoc();
        foreach (MutableNode parent in new[] { Doctype(d), d.CreateTextNode("text"), d.CreateComment("comment") })
        {
            Throws(DomExceptionKind.HierarchyRequestError, () => Insert(method, parent, Div(d), Div(d)));
        }
    }

    [Theory]
    [InlineData("insertBefore")]
    [InlineData("replaceChild")]
    public void Step_2_the_ancestor_check_comes_before_step_3(string method)
    {
        MutableDocument d = NewDoc();
        MutableNode parent = Div(d), child = Div(d), node = Div(d);
        node.AppendChild(parent);
        Throws(DomExceptionKind.HierarchyRequestError, () => Insert(method, parent, node, child));
    }

    [Theory]
    [InlineData("insertBefore")]
    [InlineData("replaceChild")]
    public void Step_3_the_child_check_comes_before_steps_5_and_6(string method)
    {
        MutableDocument d = NewDoc();
        MutableNode child = Div(d);

        // before 5: a text node into a document, a doctype into an element or fragment
        Throws(DomExceptionKind.NotFoundError, () => Insert(method, d.Root, d.CreateTextNode(""), child));
        MutableNode doctype = d.CloneNode(Doctype(d));
        Throws(DomExceptionKind.NotFoundError, () => Insert(method, Div(d), doctype, child));
        Throws(DomExceptionKind.NotFoundError, () => Insert(method, d.CreateDocumentFragment(), doctype, child));

        // before 6: what the document's current children allow
        MutableNode fragment = d.CreateDocumentFragment();
        fragment.AppendChild(Div(d));
        fragment.AppendChild(Div(d));
        Throws(DomExceptionKind.NotFoundError, () => Insert(method, d.Root, fragment, child));
        Throws(DomExceptionKind.NotFoundError, () => Insert(method, d.Root, Div(d), child));
        Throws(DomExceptionKind.NotFoundError, () => Insert(method, d.Root, doctype, child));
    }

    // ---- pre-insertion-validation-hierarchy.js (insertBefore with a null child, appendChild) ----

    [Theory]
    [InlineData("insertBefore")]
    [InlineData("appendChild")]
    public void Hierarchy_checks_without_a_child(string method)
    {
        void Insert2(MutableNode parent, MutableNode node)
        {
            if (method == "insertBefore")
            {
                parent.InsertBefore(node, default);
            }
            else
            {
                parent.AppendChild(node);
            }
        }

        // step 2
        MutableDocument d = NewDoc();
        MutableNode body = d.DocumentElement.LastChild;
        Throws(DomExceptionKind.HierarchyRequestError, () => Insert2(body, body));
        Throws(DomExceptionKind.HierarchyRequestError, () => Insert2(body, d.DocumentElement));

        // step 5: text into a document, a doctype into a non-document
        Throws(DomExceptionKind.HierarchyRequestError, () => Insert2(d.Root, d.CreateTextNode("text")));
        Throws(DomExceptionKind.HierarchyRequestError, () => Insert2(d.CreateElement("a"), d.CloneNode(Doctype(d))));

        // step 6: a fragment with two elements, a fragment with an element beside the element, an element beside the element
        MutableDocument d2 = NewDoc();
        d2.DocumentElement.Remove();
        MutableNode two = d2.CreateDocumentFragment();
        two.AppendChild(d2.CreateElement("a"));
        two.AppendChild(d2.CreateElement("b"));
        Throws(DomExceptionKind.HierarchyRequestError, () => Insert2(d2.Root, two));

        MutableDocument d3 = NewDoc();
        MutableNode one = d3.CreateDocumentFragment();
        one.AppendChild(d3.CreateElement("a"));
        Throws(DomExceptionKind.HierarchyRequestError, () => Insert2(d3.Root, one));
        Throws(DomExceptionKind.HierarchyRequestError, () => Insert2(d3.Root, d3.CreateElement("a")));

        // step 6: a doctype beside a doctype, a doctype beside the element
        MutableDocument d4 = NewDoc();
        MutableNode dt = d4.CloneNode(Doctype(d4));
        d4.DocumentElement.Remove();
        Throws(DomExceptionKind.HierarchyRequestError, () => Insert2(d4.Root, dt));
        MutableDocument d5 = NewDoc();
        MutableNode dt5 = d5.CloneNode(Doctype(d5));
        Doctype(d5).Remove();
        Throws(DomExceptionKind.HierarchyRequestError, () => Insert2(d5.Root, dt5));
    }

    // ---- Node-insertBefore.html ----

    [Fact]
    public void InsertBefore_on_a_leaf_node_is_a_hierarchy_error_whatever_the_arguments()
    {
        MutableDocument d = NewDoc();
        foreach (MutableNode leaf in new[] { Doctype(d), d.CreateTextNode("Foo"), d.CreateComment("Foo") })
        {
            Throws(DomExceptionKind.HierarchyRequestError, () => leaf.InsertBefore(d.CreateTextNode("fail"), default));
            Throws(DomExceptionKind.HierarchyRequestError, () => leaf.InsertBefore(leaf, default));
            Throws(DomExceptionKind.HierarchyRequestError, () => leaf.InsertBefore(leaf, d.CreateTextNode("child")));
        }
    }

    [Fact]
    public void InsertBefore_a_reference_that_is_not_a_child_is_not_found()
    {
        MutableDocument d = NewDoc();
        Throws(DomExceptionKind.NotFoundError, () => Div(d).InsertBefore(Div(d), Div(d)));
    }

    [Fact]
    public void InsertBefore_into_a_document_checks_its_children()
    {
        MutableDocument d = NewDoc();
        MutableNode html = d.DocumentElement;
        Throws(DomExceptionKind.HierarchyRequestError, () => d.Root.InsertBefore(d.CreateTextNode("text"), html));

        // a fragment with an element when the document has one, whatever the reference
        MutableNode comment = d.Root.AppendChild(d.CreateComment("foo"));
        MutableNode df = d.CreateDocumentFragment();
        df.AppendChild(d.CreateElement("a"));
        foreach (MutableNode reference in new[] { Doctype(d), html, comment, default })
        {
            Throws(DomExceptionKind.HierarchyRequestError, () => d.Root.InsertBefore(df, reference));
        }
    }

    [Fact]
    public void InsertBefore_a_fragment_with_text_or_two_elements_into_a_document_without_an_element()
    {
        MutableDocument d = NewDoc();
        d.DocumentElement.Remove();
        MutableNode df = d.CreateDocumentFragment();
        df.AppendChild(d.CreateElement("a"));
        df.AppendChild(d.CreateElement("b"));
        Throws(DomExceptionKind.HierarchyRequestError, () => d.Root.InsertBefore(df, d.Root.FirstChild));
        MutableNode t = d.CreateDocumentFragment();
        t.AppendChild(d.CreateTextNode("text"));
        Throws(DomExceptionKind.HierarchyRequestError, () => d.Root.InsertBefore(t, d.Root.FirstChild));
        MutableNode ct = d.CreateDocumentFragment();
        ct.AppendChild(d.CreateComment("comment"));
        ct.AppendChild(d.CreateTextNode("text"));
        Throws(DomExceptionKind.HierarchyRequestError, () => d.Root.InsertBefore(ct, d.Root.FirstChild));
    }

    [Fact]
    public void InsertBefore_an_element_in_front_of_a_doctype_is_a_hierarchy_error()
    {
        MutableDocument d = NewDoc();
        MutableNode doctype = Doctype(d);
        MutableNode comment = d.Root.InsertBefore(d.CreateComment("foo"), doctype);
        d.DocumentElement.Remove();
        Assert.Equal([comment, doctype], d.Root.Children.ToArray());
        MutableNode df = d.CreateDocumentFragment();
        df.AppendChild(d.CreateElement("a"));
        Throws(DomExceptionKind.HierarchyRequestError, () => d.Root.InsertBefore(df, doctype));
        Throws(DomExceptionKind.HierarchyRequestError, () => d.Root.InsertBefore(d.CreateElement("a"), doctype));
    }

    [Fact]
    public void InsertBefore_a_doctype_after_the_document_element_is_a_hierarchy_error()
    {
        MutableDocument d = NewDoc();
        MutableNode comment = d.Root.AppendChild(d.CreateComment("foo"));
        MutableNode oldDoctype = d.CloneNode(Doctype(d));
        Doctype(d).Remove();
        Throws(DomExceptionKind.HierarchyRequestError, () => d.Root.InsertBefore(oldDoctype, comment));
        Throws(DomExceptionKind.HierarchyRequestError, () => d.Root.InsertBefore(oldDoctype, default));
    }

    [Fact]
    public void InsertBefore_a_document_fragment_parent_or_element_parent_takes_no_doctype()
    {
        MutableDocument d = NewDoc();
        MutableNode doctype = d.CloneNode(Doctype(d));
        MutableNode df = d.CreateDocumentFragment();
        MutableNode a = df.AppendChild(d.CreateElement("a"));
        Throws(DomExceptionKind.HierarchyRequestError, () => df.InsertBefore(doctype, a));
        Throws(DomExceptionKind.HierarchyRequestError, () => df.InsertBefore(doctype, default));
        MutableNode el = Div(d);
        MutableNode b = el.AppendChild(d.CreateElement("a"));
        Throws(DomExceptionKind.HierarchyRequestError, () => el.InsertBefore(doctype, b));
    }

    [Fact]
    public void InsertBefore_a_node_before_itself_does_not_move_it()
    {
        MutableDocument d = NewDoc();
        MutableNode a = Div(d), b = Div(d), c = Div(d);
        a.AppendChild(b);
        a.AppendChild(c);
        Assert.Equal(b, a.InsertBefore(b, b));
        Assert.Equal([b, c], a.Children.ToArray());
        Assert.Equal(c, a.InsertBefore(c, c));
        Assert.Equal([b, c], a.Children.ToArray());
    }

    // ---- Node-appendChild.html ----

    [Fact]
    public void AppendChild_to_a_leaf_node_is_a_hierarchy_error()
    {
        MutableDocument d = NewDoc();
        foreach (MutableNode leaf in new[] { d.CreateTextNode("Foo"), d.CreateComment("Foo"), Doctype(d) })
        {
            Throws(DomExceptionKind.HierarchyRequestError, () => leaf.AppendChild(d.CreateTextNode("fail")));
        }
    }

    // ---- Node-replaceChild.html ----

    [Fact]
    public void ReplaceChild_a_child_of_another_parent_is_not_found()
    {
        MutableDocument d = NewDoc();
        MutableNode a = Div(d), b = Div(d), c = Div(d);
        Throws(DomExceptionKind.NotFoundError, () => a.ReplaceChild(b, c));
        Div(d).AppendChild(b);
        Throws(DomExceptionKind.NotFoundError, () => a.ReplaceChild(b, c));
        Throws(DomExceptionKind.NotFoundError, () => a.ReplaceChild(b, a));
    }

    [Fact]
    public void ReplaceChild_with_an_inclusive_ancestor_is_a_hierarchy_error()
    {
        MutableDocument d = NewDoc();
        MutableNode a = Div(d), b = Div(d);
        Throws(DomExceptionKind.HierarchyRequestError, () => a.ReplaceChild(a, a));
        a.AppendChild(b);
        Throws(DomExceptionKind.HierarchyRequestError, () => a.ReplaceChild(a, b));
        MutableNode c = Div(d);
        c.AppendChild(a);
        Throws(DomExceptionKind.HierarchyRequestError, () => a.ReplaceChild(c, b));
    }

    [Fact]
    public void ReplaceChild_in_a_document_checks_its_children()
    {
        MutableDocument d = NewDoc();
        MutableNode html = d.DocumentElement;
        Throws(DomExceptionKind.HierarchyRequestError, () => d.Root.ReplaceChild(d.CreateTextNode("text"), html));

        MutableNode df = d.CreateDocumentFragment();
        df.AppendChild(d.CreateElement("a"));
        df.AppendChild(d.CreateElement("b"));
        Throws(DomExceptionKind.HierarchyRequestError, () => d.Root.ReplaceChild(df, html));
        MutableNode tf = d.CreateDocumentFragment();
        tf.AppendChild(d.CreateTextNode("text"));
        Throws(DomExceptionKind.HierarchyRequestError, () => d.Root.ReplaceChild(tf, html));

        // an element child that is not the one being replaced
        MutableNode comment = d.Root.AppendChild(d.CreateComment("foo"));
        MutableNode one = d.CreateDocumentFragment();
        one.AppendChild(d.CreateElement("a"));
        Throws(DomExceptionKind.HierarchyRequestError, () => d.Root.ReplaceChild(one, comment));
        Throws(DomExceptionKind.HierarchyRequestError, () => d.Root.ReplaceChild(one, Doctype(d)));
        Throws(DomExceptionKind.HierarchyRequestError, () => d.Root.ReplaceChild(d.CreateElement("a"), comment));
        Throws(DomExceptionKind.HierarchyRequestError, () => d.Root.ReplaceChild(d.CreateElement("a"), Doctype(d)));
    }

    [Fact]
    public void ReplaceChild_the_document_element_works_with_an_element_a_fragment_and_comments()
    {
        MutableDocument d = NewDoc();
        MutableNode html = d.DocumentElement;
        MutableNode a = d.CreateElement("a");
        Assert.Equal(html, d.Root.ReplaceChild(a, html));
        Assert.Equal([Doctype(d), a], d.Root.Children.ToArray());

        MutableDocument d2 = NewDoc();
        MutableNode df = d2.CreateDocumentFragment();
        MutableNode c1 = df.AppendChild(d2.CreateComment("a"));
        MutableNode b = df.AppendChild(d2.CreateElement("b"));
        MutableNode c2 = df.AppendChild(d2.CreateComment("c"));
        MutableNode html2 = d2.DocumentElement;
        Assert.Equal(html2, d2.Root.ReplaceChild(df, html2));
        Assert.Equal([Doctype(d2), c1, b, c2], d2.Root.Children.ToArray());
    }

    [Fact]
    public void ReplaceChild_a_doctype_with_another_works()
    {
        MutableDocument d = NewDoc();
        MutableNode doctype = Doctype(d);
        MutableNode other = d.CloneNode(doctype);
        d.Root.ReplaceChild(other, doctype);
        Assert.Equal([other, d.DocumentElement], d.Root.Children.ToArray());
        Assert.True(doctype.Parent.IsNull);
    }

    [Fact]
    public void ReplaceChild_with_itself_does_not_move_the_node()
    {
        MutableDocument d = NewDoc();
        MutableNode a = Div(d), b = Div(d), c = Div(d);
        a.AppendChild(b);
        a.AppendChild(c);
        Assert.Equal(b, a.ReplaceChild(b, b));
        Assert.Equal([b, c], a.Children.ToArray());
        Assert.Equal(c, a.ReplaceChild(c, c));
        Assert.Equal([b, c], a.Children.ToArray());
    }

    // ---- Node-removeChild.html ----

    [Fact]
    public void RemoveChild_of_a_node_that_is_not_a_child_is_not_found_also_from_another_document()
    {
        MutableDocument d = NewDoc();
        MutableDocument other = NewDoc();
        MutableNode body = d.DocumentElement.LastChild;
        MutableNode detached = Div(other);
        Throws(DomExceptionKind.NotFoundError, () => body.RemoveChild(detached));
        Assert.Same(other, detached.Document);
        MutableNode attached = other.DocumentElement.AppendChild(other.CreateElement("b"));
        Throws(DomExceptionKind.NotFoundError, () => body.RemoveChild(attached));
        Assert.Equal(other.DocumentElement, attached.Parent);
        Throws(DomExceptionKind.NotFoundError, () => attached.RemoveChild(other.Root));
        Throws(DomExceptionKind.NotFoundError, () => body.RemoveChild(Div(d)));
    }

    [Fact]
    public void A_node_of_another_document_as_the_node_to_insert_is_adopted_after_the_hierarchy_checks()
    {
        MutableDocument d = NewDoc();
        MutableDocument other = NewDoc();
        // Pre-insertion validity comes before the adoption, so a refused insertion leaves the node in its document.
        MutableNode foreign = Div(other);
        Throws(DomExceptionKind.HierarchyRequestError, () => d.Root.AppendChild(foreign));
        Throws(DomExceptionKind.NotFoundError, () => Div(d).ReplaceChild(Div(other), Div(d)));
        MutableNode text = d.CreateTextNode("x");
        Throws(DomExceptionKind.HierarchyRequestError, () => text.AppendChild(foreign));
        Assert.False(foreign.IsStale);
        // A foreign document node is never insertable.
        Throws(DomExceptionKind.HierarchyRequestError, () => Div(d).AppendChild(other.Root));
        MutableNode released = Div(d);
        d.Release(released);
        Throws(DomExceptionKind.StaleNode, () => text.AppendChild(released));
    }

    // ---- Element-setAttribute*.html and Document-createElement.html ----

    [Fact]
    public void SetAttribute_lowercases_the_name_on_html_elements()
    {
        MutableDocument d = NewDoc();
        MutableNode el = d.CreateElement("p");
        el.SetAttribute("FOO", "bar");
        Assert.Equal("bar", el.GetAttribute("foo"));
        Assert.Equal("bar", el.GetAttribute("FOO"));
        Assert.Equal("foo", Assert.Single(el.Attributes.ToArray()).LocalName);
    }

    [Fact]
    public void SetAttribute_mixed_case_names_are_not_corrupted()
    {
        MutableDocument d = NewDoc();
        MutableNode el = d.CreateElement("div");
        el.SetAttribute("labelXQL", "abc");
        el.SetAttribute("_valueXQL", "def");
        Assert.Equal("abc", el.GetAttribute("labelXQL"));
        Assert.Equal("abc", el.GetAttribute("labelxql"));
        Assert.Equal("def", el.GetAttribute("_valueXQL"));
        Assert.Equal("def", el.GetAttribute("_valuexql"));
    }

    [Theory]
    [InlineData("")]
    [InlineData("a b")]
    [InlineData("a=b")]
    [InlineData("a/b")]
    [InlineData("a>b")]
    public void SetAttribute_with_an_invalid_name_is_an_invalid_character_error_before_anything_changes(string name)
    {
        MutableDocument d = NewDoc();
        MutableNode el = d.CreateElement("p");
        long before = d.TreeVersion;
        Throws(DomExceptionKind.InvalidCharacterError, () => el.SetAttribute(name, "x"));
        Assert.Equal(0, el.Attributes.Count);
        Assert.Equal(before, d.TreeVersion);
    }

    [Theory]
    [InlineData("foo")]
    [InlineData("f1oo")]
    [InlineData(":")]
    [InlineData(":foo")]
    [InlineData("f:oo")]
    [InlineData("foo:")]
    [InlineData("xml:foo")]
    [InlineData("svg")]
    [InlineData("FOO")]
    [InlineData("f<oo")]
    [InlineData("f}oo")]
    [InlineData("\u0300foo")]
    [InlineData("\u0300")]
    [InlineData("\ufffffoo")]
    public void CreateElement_accepts_the_valid_names(string name)
    {
        MutableDocument d = NewDoc();
        MutableNode el = d.CreateElement(name);
        Assert.Equal(name.Length == 0 ? name : AsciiLower(name), el.LocalName);
    }

    private static string AsciiLower(string s) => string.Concat(s.Select(c => c is >= 'A' and <= 'Z' ? (char)(c + 32) : c));

    [Theory]
    [InlineData("")]
    [InlineData("1foo")]
    [InlineData("1:foo")]
    [InlineData("fo o")]
    [InlineData("}foo")]
    [InlineData("<foo")]
    [InlineData("foo>")]
    [InlineData("<foo>")]
    [InlineData("-foo")]
    [InlineData(".foo")]
    public void CreateElement_rejects_the_invalid_names_with_an_invalid_character_error(string name)
    {
        MutableDocument d = NewDoc();
        Throws(DomExceptionKind.InvalidCharacterError, () => d.CreateElement(name));
    }

    [Fact]
    public void Class_tokens_empty_is_a_syntax_error_and_whitespace_an_invalid_character_error()
    {
        MutableDocument d = NewDoc();
        MutableNode el = Div(d);
        Throws(DomExceptionKind.SyntaxError, () => el.AddClass(""));
        Throws(DomExceptionKind.InvalidCharacterError, () => el.AddClass("a b"));
        Throws(DomExceptionKind.SyntaxError, () => el.RemoveClass(""));
        Throws(DomExceptionKind.SyntaxError, () => el.ToggleClass("", null));
        Throws(DomExceptionKind.SyntaxError, () => el.HasClass(""));
    }
}
