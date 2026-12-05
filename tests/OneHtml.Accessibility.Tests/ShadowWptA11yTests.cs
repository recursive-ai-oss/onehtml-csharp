using System;
using System.Linq;
using Xunit;

namespace RecursiveAI.OneHtml.Accessibility.Tests;

/// <summary>
/// The WPT shadow-dom files filed under "accessibility tree and ID references", translated: tree-scoped lookups (the boundary of a
/// shadow tree for ids, labels, form owners and document accessors), and what the accessibility tree builds from them. The pages those
/// files build with script are written here as declarative shadow roots, which parse to the same tree.
/// Not translated: shadow-dom/reference-target/tentative/* (15 files, ARIA reference target: Chrome 156 applies it by default, the
/// library does not model it yet; see profile entry reference-target in docs/accessibility-chromium-profile.md), the window named-property files (a property of the script global object, script-only), and
/// the document.styleSheets and ShadowRoot.styleSheets assertions (the scoped cascade).
/// </summary>
public sealed class ShadowWptA11yTests
{
    private static readonly string[] FormAssociated = ["button", "fieldset", "input", "label", "object", "output", "select", "textarea"];

    private static string Tag(string tag, string attrs) => "<" + tag + " " + attrs + ">" + (tag is "input" ? string.Empty : "</" + tag + ">");

    // shadow-dom/untriaged/html-elements-in-shadow-trees/html-forms/test-001.html (A_08_02_01)
    [Fact]
    public void Form_elements_in_a_shadow_tree_are_not_reachable_from_the_documents_accessors()
    {
        foreach (string tag in FormAssociated)
        {
            string html = "<body><form id=form_id></form><div><template shadowrootmode=open>" + Tag(tag, $"form=form_id id={tag}_id") + "</template></div></body>";
            Document doc = Document.Parse(html);
            Assert.True(doc.Root.QuerySelector("#" + tag + "_id").IsNull, tag);
            Assert.True(doc.GetElementById(tag + "_id").IsNull, tag);

            // A form element ancestor outside the root does not make the control reachable either.
            string inForm = "<body><form><div><template shadowrootmode=open>" + Tag(tag, $"id={tag}_id") + "</template></div></form></body>";
            Assert.True(Document.Parse(inForm).Root.QuerySelector("#" + tag + "_id").IsNull, tag);
        }
    }

    // .../html-forms/test-002.html (A_08_02_02)
    [Fact]
    public void Form_elements_in_a_shadow_tree_are_reachable_from_the_shadow_roots_accessors_but_slotted_ones_are_not()
    {
        foreach (string tag in FormAssociated)
        {
            Document doc = Document.Parse("<body><form id=form_id></form><div id=h><template shadowrootmode=open>" + Tag(tag, $"form=form_id id={tag}_id") + "</template></div></body>");
            Node root = doc.GetElementById("h").ShadowRoot;
            Assert.False(root.QuerySelector("#" + tag + "_id").IsNull, tag);
            Assert.Equal(tag + "_id", root.QuerySelector("#" + tag + "_id").GetAttribute("id"));
            Assert.False(root.GetElementById(tag + "_id").IsNull, tag);

            Document slotted = Document.Parse("<body><form><div id=h><template shadowrootmode=open><slot name=" + tag + "_slot></slot></template>" + Tag(tag, $"id={tag}_id slot={tag}_slot") + "</div></form></body>");
            Assert.True(slotted.GetElementById("h").ShadowRoot.QuerySelector("#" + tag + "_id").IsNull, tag);
            Assert.False(slotted.GetElementById(tag + "_id").IsNull, tag);
        }
    }

    // .../upper-boundary-encapsulation/dom-tree-accessors-001.html: the document's collections hold only host document elements.
    [Fact]
    public void The_documents_element_collections_never_contain_shadow_nodes()
    {
        const string content = "<p class=@></p><a name=test-name class=@></a><a href=# class=@></a><area href=# class=@><img src=# alt='' class=@><embed class=@></embed><form class=@></form><script class=@></script>";
        string html = "<!DOCTYPE html><html><head><title class=host>Host</title><link rel=help href=# class=host></head><body class=host>"
            + content.Replace("@", "host", StringComparison.Ordinal)
            + "<template shadowrootmode=open><title class=shadow>Shadow</title>" + content.Replace("@", "shadow", StringComparison.Ordinal) + "</template></body></html>";
        Document doc = Document.Parse(html);
        foreach (string selector in new[] { "title", "img", "embed", "a[href], area[href]", "a[name]", "form", "script", "p", "*", "link", "body", "head" })
        {
            Node[] found = [.. doc.Root.QuerySelectorAll(selector)];
            Assert.NotEmpty(found);
            Assert.All(found, e => Assert.False(e.IsInShadowTree, selector));
            Assert.All(found, e => Assert.True(e.GetAttribute("class") == "host" || e.LocalName is "html" or "head", selector));
        }

        Assert.Equal("Host", doc.Root.QuerySelector("title").TextContent);
    }

    // .../dom-tree-accessors-002.html: the shadow root's own accessors find its elements.
    [Fact]
    public void A_shadow_roots_accessors_find_its_elements()
    {
        Document doc = Document.Parse("<body><div id=h><template shadowrootmode=open><img><div class=div-class id=div-id></div></template></div></body>");
        Node root = doc.GetElementById("h").ShadowRoot;
        Assert.Single(root.QuerySelectorAll("img"));
        Assert.Single(root.QuerySelectorAll(".div-class"));
        Assert.Equal("div-id", root.GetElementById("div-id").Id);
    }

    // .../test-005.html (A_04_01_05): label.for and form= in the document do not see into a shadow tree.
    [Fact]
    public void A_label_in_the_document_does_not_label_a_control_in_a_shadow_tree()
    {
        Document doc = Document.Parse("<body><div><template shadowrootmode=open><input type=text id=input_id></template></div><label for=input_id>Name</label></body>");
        AccessibilityTree tree = AccessibilityTree.Build(doc, Css.DocumentStyles.Create(doc));
        Node input = doc.Root.QuerySelector("div").ShadowRoot.GetElementById("input_id");
        Assert.Equal(string.Empty, tree.Find(input)!.Name.Value);

        // The form attribute names an id in the control's own tree scope.
        Document d2 = Document.Parse("<body><div><template shadowrootmode=open><form id=form_id></form></template></div><input form=form_id id=x></body>");
        Assert.True(d2.Root.QuerySelector("#x").GetElementById("form_id").IsNull);
    }

    // .../test-007.html (A_04_01_07): inside the tree the label and the control find each other.
    [Fact]
    public void A_label_in_a_shadow_tree_labels_a_control_in_the_same_tree()
    {
        Document doc = Document.Parse("<body><div><template shadowrootmode=open><label for=input_id>Inside</label><input type=text id=input_id><form id=form_id></form><button form=form_id id=b>b</button></template></div></body>");
        AccessibilityTree tree = AccessibilityTree.Build(doc, Css.DocumentStyles.Create(doc));
        Node root = doc.Root.QuerySelector("div").ShadowRoot;
        Assert.Equal("Inside", tree.Find(root.GetElementById("input_id"))!.Name.Value);
        Assert.False(root.GetElementById("b").GetElementById("form_id").IsNull);
    }

    // The p of the WPT page is a span here: the parser would close a p at the nested div, which script-built trees do not.
    private static string Block(string prefix) =>
        $"<div id={prefix}_id1 class=cls><span class=cls test=A_04_01_09 id={prefix}_p1>{{HOST}}<div id={prefix}_id2 class=cls test=A_04_01_09></div></span></div>";

    private static (Document Doc, Node D, Node S1, Node S2) Nested()
    {
        // d (body), s1 (the root of d's p), s2 (the root of s1's p): the same block of markup in each tree.
        string s2 = "<template shadowrootmode=open>" + Block("s2").Replace("{HOST}", string.Empty, StringComparison.Ordinal) + "</template>";
        string s1 = "<template shadowrootmode=open>" + Block("s1").Replace("{HOST}", s2, StringComparison.Ordinal) + "</template>";
        string html = "<body>" + Block("d").Replace("{HOST}", s1, StringComparison.Ordinal) + "</body>";
        Document doc = Document.Parse(html);
        Node dP = doc.GetElementById("d_p1");
        Node r1 = dP.ShadowRoot;
        Node r2 = r1.GetElementById("s1_p1").ShadowRoot;
        return (doc, doc.Root.QuerySelector("body"), r1, r2);
    }

    // .../test-009.html (A_04_01_09): queries from each tree see only that tree.
    [Fact]
    public void Queries_from_nested_trees_see_only_their_own_tree()
    {
        (Document doc, Node d, Node s1, Node s2) = Nested();
        static string Ids(System.Collections.Generic.IEnumerable<Node> nodes) => string.Join(",", nodes.Select(n => n.Id).Order(StringComparer.Ordinal));
        foreach ((Node root, string prefix) in new[] { (d, "d"), (s1, "s1"), (s2, "s2") })
        {
            Assert.Equal($"{prefix}_id1,{prefix}_id2", Ids(root.QuerySelectorAll("div")));
            Assert.Equal($"{prefix}_p1", root.QuerySelector("span").Id);
            Assert.Equal($"{prefix}_id1,{prefix}_id2,{prefix}_p1", Ids(root.QuerySelectorAll(".cls")));
            Assert.Equal($"{prefix}_id2,{prefix}_p1", Ids(root.QuerySelectorAll("[test=A_04_01_09]")));
            Assert.Equal($"{prefix}_id1,{prefix}_id2", Ids(root.QuerySelectorAll("div:first-child")));
            Assert.Equal($"{prefix}_p1", Ids(root.QuerySelectorAll("span:only-child")));
            Assert.Equal($"{prefix}_id2", Ids(root.QuerySelectorAll("div:empty")));
            Assert.Equal($"{prefix}_id2", Ids(root.QuerySelectorAll("span > div")));
        }

        Assert.True(s1.QuerySelector("#d_id1").IsNull);
        Assert.True(s2.QuerySelector("#s1_id1").IsNull);
        Assert.True(d.QuerySelector("#s1_id1").IsNull);
        Assert.Equal("s1_id1", s1.QuerySelector("#s1_id1").Id);
        Assert.True(doc.GetElementById("s2_id1").IsNull);
        Assert.Equal("s2_id1", s2.GetElementById("s2_id1").Id);
    }

    // .../test-011.html and window-named-properties-001..003.html: nothing in a shadow tree is a document-level (or global) lookup result.
    [Fact]
    public void Names_and_ids_in_a_shadow_tree_are_not_document_level_lookups()
    {
        Document doc = Document.Parse("<body><div id=h><template shadowrootmode=open><iframe name=test-name id=f></iframe><embed name=e id=em><object name=o id=ob></object><img name=i id=im><form name=fm id=fo></form><a name=an id=aa></a><link rel=stylesheet id=ln></template></div></body>");
        foreach (string id in new[] { "f", "em", "ob", "im", "fo", "aa", "ln" })
        {
            Assert.True(doc.GetElementById(id).IsNull, id);
            Assert.False(doc.GetElementById("h").ShadowRoot.GetElementById(id).IsNull, id);
        }

        Assert.True(doc.Root.QuerySelector("[name=test-name], link").IsNull);
    }
}
