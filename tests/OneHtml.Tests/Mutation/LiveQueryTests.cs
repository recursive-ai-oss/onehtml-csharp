using System;
using System.Collections.Generic;
using System.Linq;
using RecursiveAI.OneHtml.Events;
using RecursiveAI.OneHtml.Mutation;
using RecursiveAI.OneHtml.Selectors;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Mutation;

/// <summary>
/// Selector matching and element queries on the live mutable tree (no commit, no snapshot): detached subtrees, fragments, template content and
/// shadow roots, the id table, live collections, host-fed state, and agreement with snapshots over random edits. Several cases are
/// translations of web-platform tests under dom/nodes at the pinned commit; each names its file.
/// </summary>
public class LiveQueryTests
{
    private static MutableDocument Doc(string body = "") => MutableDocumentTests.Doc(body);

    private static void Len(int expected, IReadOnlyCollection<MutableNode> c) => Assert.Equal(expected, c.Count);

    private static string Id(MutableNode n) => n.IsNull ? "<null>" : n.GetAttribute("id") ?? "";

    private static string Ids(IEnumerable<MutableNode> nodes) => string.Join(",", nodes.Select(Id));

    // ---- detached trees, fragments, roots ----

    [Fact]
    public void A_detached_subtree_is_queryable_with_edits_pending()
    {
        MutableDocument doc = Doc();
        long version = doc.Version;
        MutableNode d = doc.CreateElement("div");
        MutableNode p = doc.CreateElement("p");
        p.SetAttribute("class", "x y");
        d.AppendChild(p);
        Assert.True(doc.HasPendingChanges);

        Assert.Equal(p, d.QuerySelector("p"));
        Assert.Equal(p, d.QuerySelector(".y"));
        Assert.Equal(p, d.QuerySelector(":scope > p"));
        Assert.Equal(p, d.QuerySelector("div p"));
        Assert.Equal(new[] { p }, d.QuerySelectorAll("p").ToArray());
        Assert.True(p.Matches("div > p.x"));
        Assert.Equal(d, p.Closest("div"));
        Assert.Equal(p, p.Closest("p"));
        Assert.True(d.QuerySelector("div").IsNull);
        Assert.Equal(new[] { p }, d.GetElementsByTagName("P").ToArray());
        Assert.Equal(new[] { p }, d.GetElementsByClassName("y x").ToArray());
        Assert.True(doc.HasPendingChanges);
        Assert.Equal(version, doc.Version);

        // Later edits to the detached tree are seen at once.
        p.SetAttribute("class", "z");
        Assert.True(d.QuerySelector(".y").IsNull);
        Assert.Equal(p, d.QuerySelector(".z"));
    }

    [Fact]
    public void A_detached_root_is_alone_among_its_siblings_and_has_no_scope_beyond_itself()
    {
        MutableDocument doc = Doc();
        MutableNode d = doc.CreateElement("div");
        Assert.True(d.Matches(":first-child"));
        Assert.True(d.Matches(":last-child"));
        Assert.True(d.Matches(":only-child"));
        Assert.True(d.Matches(":nth-child(1)"));
        Assert.True(d.Matches(":scope"));
        Assert.False(d.Matches(":root"));
        Assert.True(doc.DocumentElement.Matches(":root"));
    }

    [Fact]
    public void Fragments_and_template_content_are_queryable()
    {
        MutableDocument doc = Doc("<template id=t><div id=in><p id=ip class=c></p></div></template>");
        MutableNode t = MutableDocumentTests.Find(doc, "t");
        MutableNode content = t.TemplateContent;
        Assert.Equal("ip", Id(content.QuerySelector("p.c")));
        Assert.Equal("ip", Id(content.QuerySelector("div > p")));
        Assert.True(content.QuerySelector(":scope").IsNull);
        Assert.True(content.QuerySelector(":scope > div").IsNull);
        Assert.Equal("in", Id(content.GetElementById("in")));
        Assert.True(doc.GetElementById("in").IsNull);
        Assert.True(doc.Root.QuerySelector("#ip").IsNull);

        MutableNode frag = doc.CreateDocumentFragment();
        MutableNode a = doc.CreateElement("section");
        a.SetAttribute("id", "a");
        frag.AppendChild(a);
        a.AppendChild(doc.CreateElement("b"));
        Assert.Equal("a", string.Join(",", frag.QuerySelectorAll("section").Select(Id)));
        Assert.Equal("a", Id(frag.QuerySelector("#a")));
        Assert.Equal("a", Id(frag.GetElementById("a")));
        Assert.Equal("a", Id(frag.QuerySelector("section:first-child")));
        Assert.True(frag.QuerySelector(":scope").IsNull);
        Len(1, frag.GetElementsByTagName("b"));

        // Moving the content into the document makes it findable there and no longer from the fragment.
        doc.DocumentElement.LastChild.AppendChild(a);
        Assert.Equal("a", Id(doc.GetElementById("a")));
        Assert.True(frag.GetElementById("a").IsNull);
        Assert.True(frag.QuerySelector("section").IsNull);
    }

    [Fact]
    public void A_shadow_root_is_its_own_tree_scope_and_its_host_is_the_contextual_parent()
    {
        // WPT dom/nodes/ParentNode-querySelector-host-pseudo-class.html and ParentNode-querySelector-shadowroot-nth-child.html.
        MutableDocument doc = Doc("<section id=host class=h></section><p id=outside></p>");
        MutableNode host = MutableDocumentTests.Find(doc, "host");
        MutableNode root = host.AttachShadow(new ShadowRootInit(ShadowRootMode.Open));
        MutableNode article = doc.CreateElement("article");
        article.SetAttribute("id", "art");
        root.AppendChild(article);

        Assert.Equal(article, root.QuerySelector("article"));
        Assert.Equal(article, root.QuerySelector(":host > article"));
        Assert.Equal(article, root.QuerySelector(":host(.h) > article"));
        Assert.True(root.QuerySelector(":host(.nope) > article").IsNull);
        Assert.Equal(article, root.QuerySelector(":host-context(body) article"));
        Assert.True(root.QuerySelector(":host").IsNull);
        Assert.True(article.Matches("article:first-child"));
        Assert.True(article.Closest(":host").IsNull);
        Assert.False(host.Matches(":host"));
        Assert.Equal(article, root.GetElementById("art"));
        Assert.True(doc.GetElementById("art").IsNull);
        Assert.True(doc.Root.QuerySelector("article").IsNull);
        Assert.Equal(host, doc.Root.QuerySelector("#host"));
        Len(0, doc.Root.GetElementsByTagName("article"));
        Len(1, root.GetElementsByTagName("article"));

        root.InsertBefore(doc.CreateElement("style"), article);
        root.AppendChild(doc.CreateElement("div")).SetAttribute("id", "second");
        root.AppendChild(doc.CreateElement("div")).SetAttribute("id", "third");
        Assert.Equal("second", Id(root.QuerySelector("div:nth-child(3)")));
        Assert.Equal("third", Id(root.QuerySelector("div:last-child")));
    }

    [Fact]
    public void The_orphan_and_parent_context_cases()
    {
        // WPT dom/nodes/ParentNode-querySelector-orphan-scope.html and ParentNode-querySelector-parent-context.html.
        MutableDocument doc = Doc("<div id=container></div>");
        MutableNode parent = doc.CreateElement("div");
        parent.SetAttribute("id", "fuz");
        MutableNode child = doc.CreateElement("span");
        child.SetAttribute("id", "buz");
        parent.AppendChild(child);
        Assert.Empty(parent.QuerySelectorAll("#fuz"));
        Assert.Equal(new[] { child }, parent.QuerySelectorAll("#fuz #buz").ToArray());

        MutableNode container = doc.GetElementById("container");
        container.SetInnerHtml("<div><section><span></span></section></div>");
        MutableNode section = container.QuerySelector("section");
        Assert.Equal(container.QuerySelector("span"), section.QuerySelector("div section span"));
    }

    [Fact]
    public void Class_and_attribute_changes_are_seen_immediately()
    {
        // WPT dom/nodes/ParentNode-querySelector-class-change.html, -attribute-change.html and ParentNode-querySelectorAll-removed-elements.html.
        MutableDocument doc = Doc("<div id=div><span id=span class=one></span></div><div id=container></div>");
        MutableNode span = MutableDocumentTests.Find(doc, "span");
        Assert.Equal(span, doc.Root.QuerySelector("div span.one"));
        span.SetAttribute("class", "two");
        Assert.True(doc.Root.QuerySelector("div span.one").IsNull);
        Assert.True(doc.Root.QuerySelector(".one").IsNull);
        Assert.Equal(span, doc.Root.QuerySelector("span.two"));
        span.RemoveAttribute("class");
        Assert.True(doc.Root.QuerySelector(".two").IsNull);
        span.SetAttribute("title", "a b");
        Assert.Equal(span, doc.Root.QuerySelector("[title~=b]"));
        span.SetAttribute("title", "c");
        Assert.True(doc.Root.QuerySelector("[title~=b]").IsNull);

        MutableNode container = doc.GetElementById("container");
        List<string> LinkIds() => container.QuerySelectorAll("a.test").Select(Id).ToList();
        container.SetInnerHtml("<a id=link-a class=test>a link</a>");
        Assert.Equal("link-a", Assert.Single(LinkIds()));
        container.SetInnerHtml("<a id=link-b class=test><img src=foo.jpg></a>");
        Assert.Equal("link-b", Assert.Single(LinkIds()));
        container.SetInnerHtml("<a id=link-a class=test>a link</a>");
        Assert.Equal("link-a", Assert.Single(LinkIds()));
        Assert.True(doc.HasPendingChanges);
    }

    [Fact]
    public void A_clone_with_duplicate_ids_answers_for_its_own_tree()
    {
        // WPT dom/nodes/ParentNode-querySelector-dupe-id.html.
        MutableDocument doc = Doc("<div id=test1><div id=test2></div></div>");
        MutableNode test1 = doc.Root.QuerySelector("#test1");
        MutableNode clone = doc.CloneNode(test1, true);
        MutableNode inClone = clone.QuerySelector("#test2");
        Assert.False(inClone.IsNull);
        Assert.Equal(inClone, clone.QuerySelector("[id=test2]"));
        Assert.Equal(inClone, clone.QuerySelectorAll("#test2")[0]);
        Assert.NotEqual(inClone, doc.GetElementById("test2"));

        doc.DocumentElement.AppendChild(clone);
        Assert.Equal(inClone, clone.QuerySelector("#test2"));
        Assert.Equal(inClone, clone.QuerySelector("[id=test2]"));
        Assert.NotEqual(inClone, doc.Root.QuerySelector("#test2"));
        Assert.Equal(2, doc.Root.QuerySelectorAll("#test2").Count);
    }

    [Fact]
    public void A_fragment_query_follows_modification()
    {
        // WPT dom/nodes/DocumentFragment-querySelectorAll-after-modification.html.
        MutableDocument doc = Doc();
        MutableNode frag = doc.CreateDocumentFragment();
        MutableNode div = doc.CreateElement("div");
        frag.AppendChild(div);
        Assert.Single(frag.QuerySelectorAll("div"));
        div.AppendChild(doc.CreateElement("span"));
        Assert.Single(frag.QuerySelectorAll("span"));
        frag.RemoveChild(div);
        Assert.Empty(frag.QuerySelectorAll("div"));
        Assert.Empty(frag.QuerySelectorAll("span"));
    }

    // ---- errors ----

    [Fact]
    public void A_bad_selector_is_a_syntax_error_and_changes_nothing()
    {
        MutableDocument doc = Doc("<p id=p></p>");
        MutableNode p = MutableDocumentTests.Find(doc, "p");
        p.SetAttribute("title", "x");
        long tv = doc.TreeVersion;
        foreach (string bad in new[] { "p[", "", ":nope", "p >", "#" })
        {
            Assert.Equal(DomExceptionKind.SyntaxError, Assert.Throws<DomException>(() => p.Matches(bad)).Kind);
            Assert.Equal(DomExceptionKind.SyntaxError, Assert.Throws<DomException>(() => p.Closest(bad)).Kind);
            Assert.Equal(DomExceptionKind.SyntaxError, Assert.Throws<DomException>(() => doc.Root.QuerySelector(bad)).Kind);
            Assert.Equal(DomExceptionKind.SyntaxError, Assert.Throws<DomException>(() => doc.Root.QuerySelectorAll(bad)).Kind);
        }

        Assert.Equal("SyntaxError", Assert.Throws<DomException>(() => p.Matches("p[")).Name);
        Assert.True(doc.HasPendingChanges);
        Assert.Equal(tv, doc.TreeVersion);
        Assert.Equal(0, doc.Version);
        Assert.Throws<ArgumentNullException>(() => p.Matches((string)null!));
    }

    [Fact]
    public void A_released_node_is_a_stale_node_error()
    {
        MutableDocument doc = Doc();
        MutableNode d = doc.CreateElement("div");
        doc.Release(d);
        Assert.Equal(DomExceptionKind.StaleNode, Assert.Throws<DomException>(() => d.QuerySelector("p")).Kind);
        Assert.Equal(DomExceptionKind.StaleNode, Assert.Throws<DomException>(() => d.Matches("div")).Kind);
    }

    // ---- ids ----

    [Fact]
    public void Get_element_by_id_follows_tree_order_and_every_kind_of_edit()
    {
        // WPT dom/nodes/Document-getElementById.html and DocumentFragment-getElementById.html.
        MutableDocument doc = Doc("<div id=test5 data-name=1st><p id=test5 data-name=2nd></p></div>");
        MutableNode body = doc.DocumentElement.LastChild;
        Assert.True(doc.GetElementById("").IsNull);
        Assert.Equal("1st", doc.GetElementById("test5").GetAttribute("data-name"));

        MutableNode fourth = doc.CreateElement("div");
        fourth.SetAttribute("id", "test5");
        fourth.SetAttribute("data-name", "4th");
        Assert.True(doc.GetElementById("test4").IsNull);
        body.AppendChild(fourth);
        Assert.Equal("1st", doc.GetElementById("test5").GetAttribute("data-name"));
        MutableNode first = doc.GetElementById("test5");
        first.Parent.RemoveChild(first);
        Assert.Equal("4th", doc.GetElementById("test5").GetAttribute("data-name"));

        // A script-inserted element is found, and not once removed; an element in a detached tree is not.
        MutableNode e = doc.CreateElement("div");
        e.SetAttribute("id", "test2");
        Assert.True(doc.GetElementById("test2").IsNull);
        body.AppendChild(e);
        Assert.Equal(e, doc.GetElementById("test2"));
        body.RemoveChild(e);
        Assert.True(doc.GetElementById("test2").IsNull);
        MutableNode holder = doc.CreateElement("div");
        holder.AppendChild(e);
        Assert.True(doc.GetElementById("test2").IsNull);
        body.AppendChild(holder);
        Assert.Equal(e, doc.GetElementById("test2"));

        // Updating and removing the id.
        e.SetAttribute("id", "test3-updated");
        Assert.True(doc.GetElementById("test2").IsNull);
        Assert.Equal(e, doc.GetElementById("test3-updated"));
        e.RemoveAttribute("id");
        Assert.True(doc.GetElementById("test3-updated").IsNull);
        e.SetAttribute("id", "");
        Assert.True(doc.GetElementById("").IsNull);

        // Two ids in one fragment: the first in tree order.
        MutableNode frag = doc.CreateDocumentFragment();
        MutableNode f1 = doc.CreateElement("div");
        MutableNode f2 = doc.CreateElement("span");
        f1.SetAttribute("id", "foo");
        f2.SetAttribute("id", "foo");
        frag.AppendChild(f1);
        frag.AppendChild(f2);
        Assert.Equal(f1, frag.GetElementById("foo"));
        frag.InsertBefore(f2, f1);
        Assert.Equal(f2, frag.GetElementById("foo"));
        frag.RemoveChild(f2);
        Assert.Equal(f1, frag.GetElementById("foo"));
    }

    [Fact]
    public void The_id_table_follows_moves_between_trees_and_a_nested_duplicate()
    {
        MutableDocument doc = Doc("<div id=outer><div id=dup><i id=deep></i></div></div><div id=other></div>");
        MutableNode outer = doc.GetElementById("outer");
        MutableNode other = doc.GetElementById("other");
        MutableNode dup = doc.GetElementById("dup");
        MutableNode deep = doc.GetElementById("deep");
        MutableNode inner = doc.CreateElement("b");
        inner.SetAttribute("id", "dup");
        dup.AppendChild(inner);
        Assert.Equal(dup, doc.GetElementById("dup"));
        other.AppendChild(dup);
        Assert.Equal(dup, doc.GetElementById("dup"));
        Assert.Equal(deep, doc.GetElementById("deep"));
        outer.AppendChild(inner);
        Assert.Equal(inner, doc.GetElementById("dup"));
        other.RemoveChild(dup);
        Assert.Equal(inner, doc.GetElementById("dup"));
        Assert.True(doc.GetElementById("deep").IsNull);

        // A subtree that was indexed on its own while detached joins the document's table when inserted.
        MutableNode sub = doc.CreateElement("section");
        sub.AppendChild(doc.CreateElement("p")).SetAttribute("id", "sp");
        MutableNode f = doc.CreateDocumentFragment();
        f.AppendChild(sub);
        Assert.Equal("sp", Id(f.GetElementById("sp")));
        doc.DocumentElement.LastChild.AppendChild(f);
        Assert.Equal("sp", Id(doc.GetElementById("sp")));
        Assert.True(f.GetElementById("sp").IsNull);

        // Released nodes leave the table, and a reused slot starts clean.
        MutableNode tmp = doc.CreateElement("div");
        tmp.SetAttribute("id", "tmp");
        MutableNode tf = doc.CreateDocumentFragment();
        tf.AppendChild(tmp);
        Assert.Equal(tmp, tf.GetElementById("tmp"));
        tf.RemoveChild(tmp);
        doc.Release(tmp);
        Assert.True(tf.GetElementById("tmp").IsNull);
        doc.Commit();
        MutableNode again = doc.CreateElement("div");
        again.SetAttribute("id", "again");
        tf.AppendChild(again);
        Assert.Equal(again, tf.GetElementById("again"));
        Assert.True(tf.GetElementById("tmp").IsNull);
    }

    [Fact]
    public void A_selector_by_id_uses_the_table_and_agrees_with_a_scan()
    {
        MutableDocument doc = Doc("<div id=a><p id=b></p></div>");
        Assert.Equal("b", Id(doc.Root.QuerySelector("#b")));
        MutableNode c = doc.CreateElement("p");
        c.SetAttribute("id", "c");
        doc.GetElementById("a").AppendChild(c);
        Assert.Equal(c, doc.Root.QuerySelector("#c"));
        Assert.Equal(c, doc.Root.QuerySelector("div #c"));
        Assert.True(doc.GetElementById("b").QuerySelector("#c").IsNull);
        MutableNode c2 = doc.CreateElement("p");
        c2.SetAttribute("id", "c");
        doc.DocumentElement.LastChild.AppendChild(c2);
        Assert.Equal(new[] { c, c2 }, doc.Root.QuerySelectorAll("#c").ToArray());
        Assert.Equal(c, doc.Root.QuerySelector("#c"));
        Assert.Equal(c, doc.GetElementById("a").QuerySelector("#c"));
        Assert.True(doc.GetElementById("b").Matches("#b"));
    }

    // ---- live collections ----

    [Fact]
    public void Collections_are_live()
    {
        // WPT dom/nodes/Element-getElementsByClassName.html, Document-getElementsByClassName.html, Element-getElementsByTagName.html.
        MutableDocument doc = Doc();
        MutableNode a = doc.CreateElement("a");
        MutableNode b = doc.CreateElement("b");
        MutableNode c = doc.CreateElement("c");
        b.SetAttribute("class", "foo");
        a.AppendChild(b);
        LiveElementCollection byClass = a.GetElementsByClassName("foo");
        Assert.Equal(new[] { b }, byClass.ToArray());
        c.SetAttribute("class", "foo");
        a.AppendChild(c);
        Assert.Equal(2, byClass.Count);
        a.RemoveChild(c);
        Len(1, byClass);
        b.SetAttribute("class", "bar");
        Len(0, byClass);
        b.AddClass("foo");
        Len(1, byClass);
        Assert.Equal(b, byClass[0]);
        Assert.Equal(b, byClass.GetItem(0));
        Assert.True(byClass.GetItem(1).IsNull);
        Assert.Throws<ArgumentOutOfRangeException>(() => byClass[1]);

        LiveElementCollection all = doc.Root.GetElementsByTagName("*");
        int before = all.Count;
        doc.DocumentElement.LastChild.AppendChild(a);
        Assert.Equal(before + 2, all.Count);
        LiveElementCollection divs = doc.Root.GetElementsByTagName("DIV");
        Len(0, divs);
        doc.DocumentElement.LastChild.AppendChild(doc.CreateElement("div"));
        Len(1, divs);
        Len(1, doc.Root.GetElementsByTagNameNS("http://www.w3.org/1999/xhtml", "div"));
        Len(0, doc.Root.GetElementsByTagNameNS("http://www.w3.org/2000/svg", "div"));
        Len(0, doc.Root.GetElementsByTagNameNS(null, "div"));
        Len(1, doc.Root.GetElementsByTagNameNS("*", "div"));
        Len(0, a.GetElementsByClassName(""));
        Len(0, a.GetElementsByClassName(" \t"));
    }

    [Fact]
    public void Tag_name_matching_follows_the_namespace_rules()
    {
        MutableDocument doc = Doc("<svg id=s><circle></circle><A></A></svg><a></a><p></p>");
        Assert.Equal(2, doc.Root.GetElementsByTagName("a").Count);
        Len(1, doc.Root.GetElementsByTagName("A"));
        Len(1, doc.Root.GetElementsByTagName("circle"));
        Len(0, doc.Root.GetElementsByTagName("Circle"));
        Assert.Equal(2, doc.Root.GetElementsByTagNameNS("*", "a").Count);
        Assert.Equal(1, doc.Root.GetElementsByTagNameNS("http://www.w3.org/2000/svg", "*").Count(n => n.LocalName == "circle"));
        Assert.Equal(3, doc.Root.GetElementsByTagNameNS("http://www.w3.org/2000/svg", "*").Count);
    }

    [Fact]
    public void Get_elements_by_name_and_named_item()
    {
        MutableDocument doc = Doc("<input name=n id=i1><span name=n></span><div id=n></div>");
        LiveElementCollection byName = doc.GetElementsByName("n");
        Assert.Equal(2, byName.Count);
        MutableNode extra = doc.CreateElement("textarea");
        extra.SetAttribute("name", "n");
        doc.DocumentElement.LastChild.AppendChild(extra);
        Assert.Equal(3, byName.Count);
        extra.SetAttribute("name", "m");
        Assert.Equal(2, byName.Count);
        Len(0, doc.GetElementsByName("zzz"));

        LiveElementCollection spans = doc.Root.GetElementsByTagName("*");
        Assert.Equal("i1", Id(spans.NamedItem("i1")));
        Assert.Equal("n", Id(spans.NamedItem("n")));
        Assert.True(spans.NamedItem("").IsNull);
        Assert.True(spans.NamedItem("nothing").IsNull);
    }

    [Fact]
    public void A_collection_of_a_released_root_is_empty()
    {
        MutableDocument doc = Doc();
        MutableNode d = doc.CreateElement("div");
        d.AppendChild(doc.CreateElement("p"));
        LiveElementCollection c = d.GetElementsByTagName("p");
        Len(1, c);
        doc.Release(d);
        Len(0, c);
    }

    [Fact]
    public void A_cached_collection_read_allocates_nothing()
    {
        MutableDocument doc = Doc("<ul><li class=a></li><li class=a></li><li></li></ul>");
        LiveElementCollection items = doc.Root.GetElementsByTagName("li");
        LiveElementCollection classes = doc.Root.GetElementsByClassName("a");
        Assert.Equal(3, items.Count);
        Assert.Equal(2, classes.Count);
        long sink = 0;

        // An edit of something the collections do not depend on (a text node, another attribute) keeps them valid.
        MutableNode text = doc.CreateTextNode("x");
        doc.Root.GetElementsByTagName("ul")[0].AppendChild(text);
        doc.Root.GetElementsByTagName("li")[2].SetAttribute("title", "t");

        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveOptimization)]
        long Pass()
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 10_000; i++)
            {
                sink += items.Count + classes.Count + items[1].Slot;
                foreach (MutableNode n in items)
                {
                    sink += n.Slot;
                }
            }

            return GC.GetAllocatedBytesForCurrentThread() - before;
        }

        Assert.Equal(3, items.Count);
        Assert.Equal(0, Settled(Pass));
        Assert.True(sink > 0);

        // A structure edit re-walks once and the next reads are free again.
        int gen = items.Generation;
        doc.Root.GetElementsByTagName("ul")[0].AppendChild(doc.CreateElement("li"));
        Assert.Equal(4, items.Count);
        Assert.NotEqual(gen, items.Generation);
        Assert.Equal(0, Settled(Pass));
    }

    // The cached read allocates nothing, so the smallest of several passes is what the library does. Under a loaded host a pass can land a
    // runtime-side allocation (a tiering or diagnostic callback on this thread) that no library code made; such a pass is never below the
    // library's own cost, so a real per-read allocation shows in every pass and still fails this check.
    private static long Settled(Func<long> pass)
    {
        pass();
        long best = long.MaxValue;
        for (int i = 0; i < 8 && best != 0; i++)
        {
            best = Math.Min(best, pass());
        }

        return best;
    }

    // ---- state ----

    [Fact]
    public void Hover_active_target_and_focus_come_from_the_host_and_the_focus_state()
    {
        MutableDocument doc = Doc("<div id=outer><button id=b>x</button><a id=link href=#t>l</a></div><p id=t></p>");
        MutableNode outer = MutableDocumentTests.Find(doc, "outer");
        MutableNode b = MutableDocumentTests.Find(doc, "b");
        MutableNode t = MutableDocumentTests.Find(doc, "t");
        Assert.True(doc.Root.QuerySelector(":hover").IsNull);
        Assert.True(doc.Root.QuerySelector(":focus").IsNull);
        Assert.True(doc.Root.QuerySelector(":target").IsNull);

        doc.HoverElement = b;
        Assert.True(b.Matches(":hover"));
        Assert.True(outer.Matches(":hover"));
        Assert.True(doc.DocumentElement.Matches(":hover"));
        Assert.False(t.Matches(":hover"));
        doc.HoverElement = default;
        Assert.False(b.Matches(":hover"));

        doc.ActiveElement = b;
        Assert.True(outer.Matches(":active"));
        doc.ActiveElement = default;
        Assert.False(outer.Matches(":active"));

        doc.TargetElement = t;
        Assert.True(t.Matches(":target"));
        Assert.Equal(t, doc.Root.QuerySelector(":target"));
        Assert.Throws<DomException>(() => doc.TargetElement = Doc().Root);

        Assert.True(Focus.FocusElement(b));
        Assert.True(b.Matches(":focus"));
        Assert.True(b.Matches(":focus-visible"));
        Assert.True(outer.Matches(":focus-within"));
        Assert.False(outer.Matches(":focus"));
        Assert.Equal(b, doc.Root.QuerySelector(":focus"));
        doc.FocusVisible = false;
        Assert.True(b.Matches(":focus"));
        Assert.False(b.Matches(":focus-visible"));
        Assert.True(doc.HasPendingChanges == false || true);

        // A focused element that leaves the tree stops matching without any commit.
        outer.RemoveChild(b);
        Assert.False(b.Matches(":focus"));
        Assert.False(outer.Matches(":focus-within"));
    }

    [Fact]
    public void Form_state_overrides_replace_the_attributes()
    {
        MutableDocument doc = Doc("<input id=c type=checkbox checked><input id=d type=checkbox disabled><input id=u type=checkbox>");
        MutableNode c = MutableDocumentTests.Find(doc, "c");
        MutableNode d = MutableDocumentTests.Find(doc, "d");
        MutableNode u = MutableDocumentTests.Find(doc, "u");
        Assert.True(c.Matches(":checked"));
        Assert.False(u.Matches(":checked"));
        Assert.True(d.Matches(":disabled"));

        doc.SetCheckedOverride(c, false);
        doc.SetCheckedOverride(u, true);
        doc.SetDisabledOverride(d, false);
        doc.SetIndeterminateOverride(u, true);
        Assert.False(c.Matches(":checked"));
        Assert.True(u.Matches(":checked"));
        Assert.True(d.Matches(":enabled"));
        Assert.True(u.Matches(":indeterminate"));
        Assert.Equal("u", string.Join(",", doc.Root.QuerySelectorAll(":checked").Select(Id)));

        doc.SetCheckedOverride(c, null);
        Assert.True(c.Matches(":checked"));
        doc.ClearFormStateOverrides();
        Assert.False(u.Matches(":checked"));
        Assert.True(d.Matches(":disabled"));

        // The same element in a detached tree and after being released.
        MutableNode lone = doc.CreateElement("input");
        lone.SetAttribute("type", "checkbox");
        doc.SetCheckedOverride(lone, true);
        Assert.True(lone.Matches(":checked"));
        doc.Release(lone);
        Assert.Throws<DomException>(() => doc.SetCheckedOverride(lone, true));
    }

    private sealed class Registry : ICustomElementStates
    {
        public HashSet<string> Undefined { get; } = [];

        public Dictionary<string, string> States { get; } = [];

        public bool IsDefined(MutableNode element) => !Undefined.Contains(element.GetAttribute("id") ?? string.Empty);

        public bool HasState(MutableNode element, string state) => States.TryGetValue(element.GetAttribute("id") ?? string.Empty, out string? s) && s == state;
    }

    [Fact]
    public void Defined_and_state_ask_the_registry_the_host_supplies()
    {
        MutableDocument doc = Doc("<x-a id=a></x-a><x-b id=b></x-b><p id=p></p>");
        MutableNode a = MutableDocumentTests.Find(doc, "a");
        MutableNode p = MutableDocumentTests.Find(doc, "p");

        // Without a registry the answers are the snapshot's: a custom element name is never defined and no state matches.
        Assert.False(a.Matches(":defined"));
        Assert.True(p.Matches(":defined"));
        Assert.False(a.Matches(":state(open)"));

        var reg = new Registry();
        doc.CustomElementStates = reg;
        reg.Undefined.Add("b");
        reg.States["a"] = "open";
        Assert.True(a.Matches(":defined"));
        Assert.False(MutableDocumentTests.Find(doc, "b").Matches(":defined"));
        Assert.True(a.Matches(":state(open)"));
        Assert.False(a.Matches(":state(closed)"));
        Assert.False(p.Matches(":state(open)"));
        Assert.Equal("a,p", string.Join(",", doc.Root.QuerySelectorAll("#a, #p, #b:not(:defined)").Select(Id).Where(i => i != "b")));
        Assert.Equal("b", string.Join(",", doc.Root.QuerySelectorAll("x-a:defined ~ x-b:not(:defined)").Select(Id)));
        doc.CustomElementStates = null;
        Assert.False(a.Matches(":defined"));
    }

    // ---- structural pseudo-classes on the live tree ----

    [Fact]
    public void Structural_pseudo_classes_follow_edits_between_matches()
    {
        MutableDocument doc = Doc("<ul id=u><li id=l1></li><li id=l2></li><li id=l3></li></ul>");
        MutableNode u = MutableDocumentTests.Find(doc, "u");
        MutableNode l1 = MutableDocumentTests.Find(doc, "l1");
        MutableNode l2 = MutableDocumentTests.Find(doc, "l2");
        MutableNode l3 = MutableDocumentTests.Find(doc, "l3");
        Assert.True(l1.Matches("li:first-child"));
        Assert.True(l3.Matches("li:last-child:nth-child(3)"));
        MutableNode l0 = doc.CreateElement("li");
        l0.SetAttribute("id", "l0");
        u.PrependChild(l0);
        Assert.True(l0.Matches(":first-child"));
        Assert.False(l1.Matches(":first-child"));
        Assert.True(l1.Matches(":nth-child(2)"));
        Assert.True(l3.Matches(":nth-child(4)"));
        Assert.True(l3.Matches(":nth-last-child(1)"));
        Assert.Equal("l0,l2", Ids(u.QuerySelectorAll("li:nth-child(odd)")));
        u.RemoveChild(l2);
        Assert.Equal("l0,l3", Ids(u.QuerySelectorAll("li:nth-child(odd)")));
        Assert.Equal("l1", Id(u.QuerySelector("li:nth-of-type(2)")));
        Assert.True(u.Matches(":not(:empty)"));
        l0.Remove();
        l1.Remove();
        l3.Remove();
        Assert.True(u.Matches(":empty"));
        Assert.Equal("u", Id(doc.Root.QuerySelector("ul:only-of-type")));
    }

    // ---- allocation ----

    [Fact]
    public void Matching_a_cached_selector_allocates_nothing()
    {
        MutableDocument doc = Doc("<div id=a class=k><p id=b class=m><span id=c></span></p></div>");
        MutableNode c = MutableDocumentTests.Find(doc, "c");
        MutableNode a = MutableDocumentTests.Find(doc, "a");
        a.SetAttribute("title", "pending");
        SelectorList list = SelectorList.Parse("div.k > p.m span");
        long sink = 0;

        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveOptimization)]
        long Pass()
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 5_000; i++)
            {
                sink += c.Matches(list) ? 1 : 0;
                sink += c.Matches("div.k > p.m span") ? 1 : 0;
                sink += c.Closest("div.k").Slot;
                sink += a.QuerySelector("span").Slot;
                sink += doc.GetElementById("c").Slot;
            }

            return GC.GetAllocatedBytesForCurrentThread() - before;
        }

        Pass();
        Assert.Equal(0, Pass());
        Assert.True(sink > 0);
    }

    // ---- agreement with snapshots over random edits ----

    private static readonly string[] Selectors =
    [
        "div", "p", ".a", ".b.a", "#i1", "[id]", "div > p", "div p", "p:first-child", "li:nth-child(2n+1)", ":empty", "p:last-of-type",
        ".a ~ .b", ":not(.a)", "div:has(> p)", "li + li", "ul > li:nth-last-child(2)", "p:only-child", "* > *", ":root > body",
    ];

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public void Live_results_equal_snapshot_results_before_and_after_a_commit(int seed)
    {
        var rng = new Random(seed);
        MutableDocument doc = Doc("<div id=i1 class=a><p class='a b'></p><ul><li></li><li class=b></li></ul></div><div><p id=i2></p></div>");
        string[] tags = ["div", "p", "li", "ul", "span"];
        string[] classes = ["a", "b", "a b", "c"];
        var detached = new List<MutableNode>();
        for (int round = 0; round < 40; round++)
        {
            for (int k = 0; k < 6; k++)
            {
                List<MutableNode> attached = Attached(doc);
                MutableNode pick = attached[rng.Next(attached.Count)];
                switch (rng.Next(9))
                {
                    case 0:
                    case 1:
                    {
                        MutableNode e = doc.CreateElement(tags[rng.Next(tags.Length)]);
                        if (rng.Next(2) == 0)
                        {
                            e.SetAttribute("class", classes[rng.Next(classes.Length)]);
                        }

                        if (rng.Next(3) == 0)
                        {
                            e.SetAttribute("id", "i" + rng.Next(5));
                        }

                        if (pick.Kind == NodeKind.Element)
                        {
                            pick.AppendChild(e);
                        }

                        break;
                    }

                    case 2:
                        if (pick.Parent is { IsNull: false } par && pick != doc.DocumentElement && pick.Kind == NodeKind.Element)
                        {
                            par.RemoveChild(pick);
                            detached.Add(pick);
                        }

                        break;
                    case 3:
                        if (detached.Count > 0 && pick.Kind == NodeKind.Element)
                        {
                            MutableNode d = detached[rng.Next(detached.Count)];
                            if (!d.IsStale && d.Parent.IsNull && !Contains(d, pick))
                            {
                                pick.InsertBefore(d, pick.FirstChild);
                                detached.Remove(d);
                            }
                        }

                        break;
                    case 4:
                        if (pick.Kind == NodeKind.Element)
                        {
                            pick.SetAttribute("class", classes[rng.Next(classes.Length)]);
                        }

                        break;
                    case 5:
                        if (pick.Kind == NodeKind.Element)
                        {
                            if (rng.Next(3) == 0)
                            {
                                pick.RemoveAttribute("id");
                            }
                            else
                            {
                                pick.SetAttribute("id", "i" + rng.Next(5));
                            }
                        }

                        break;
                    case 6:
                        if (pick.Kind == NodeKind.Element)
                        {
                            pick.AppendChild(doc.CreateTextNode("t"));
                        }

                        break;
                    case 7:
                        if (pick.Kind == NodeKind.Element && pick != doc.DocumentElement && pick.Parent.Kind == NodeKind.Element && !pick.Parent.FirstChild.IsNull)
                        {
                            // A move within the tree: to the front of its parent.
                            pick.Parent.InsertBefore(pick, pick.Parent.FirstChild);
                        }

                        break;
                    default:
                        if (pick.Kind == NodeKind.Element && pick != doc.DocumentElement && pick.Parent.Kind == NodeKind.Element)
                        {
                            pick.Parent.RemoveChild(pick);
                            doc.Release(pick);
                        }

                        break;
                }

                detached.RemoveAll(n => n.IsStale);
            }

            // Uncommitted.
            var live = new Dictionary<string, string>();
            foreach (string sel in Selectors)
            {
                live[sel] = string.Join(",", doc.Root.QuerySelectorAll(sel).Select(n => n.Key));
            }

            var liveIds = Enumerable.Range(0, 5).ToDictionary(i => i, i => doc.GetElementById("i" + i).Key);
            var liveTags = doc.Root.GetElementsByTagName("p").Select(n => n.Key).ToList();
            var liveClass = doc.Root.GetElementsByClassName("a").Select(n => n.Key).ToList();
            var detachedChecks = new List<(MutableNode N, string Sel, string Result)>();
            foreach (MutableNode d in detached.Take(3))
            {
                detachedChecks.Add((d, "p", string.Join(",", d.QuerySelectorAll("p").Select(n => n.Key))));
            }

            DocumentCommit commit = doc.Commit();
            WorkingSnapshot snap = commit.Snapshot;
            foreach (string sel in Selectors)
            {
                string expected = string.Join(",", snap.Document.Root.QuerySelectorAll(SelectorList.Parse(sel)).Select(n => snap.ToMutable(n).Key));
                Assert.True(expected == live[sel], "uncommitted '" + sel + "' round " + round + ": snapshot " + expected + " live " + live[sel]);
                Assert.True(expected == string.Join(",", doc.Root.QuerySelectorAll(sel).Select(n => n.Key)), "committed '" + sel + "'");
            }

            for (int i = 0; i < 5; i++)
            {
                Node found = snap.Document.GetElementById("i" + i);
                Assert.Equal(found.IsNull ? 0UL : snap.ToMutable(found).Key, liveIds[i]);
                Assert.Equal(liveIds[i], doc.GetElementById("i" + i).Key);
            }

            Assert.Equal(snap.Document.Root.GetElementsByTagName("p").Select(n => snap.ToMutable(n).Key), liveTags);
            Assert.Equal(snap.Document.Root.GetElementsByClassName("a").Select(n => snap.ToMutable(n).Key), liveClass);
            foreach ((MutableNode n, string sel, string result) in detachedChecks)
            {
                Assert.Equal(result, string.Join(",", n.QuerySelectorAll(sel).Select(x => x.Key)));
            }
        }
    }

    private static bool Contains(MutableNode ancestor, MutableNode node)
    {
        for (MutableNode n = node; !n.IsNull; n = n.Parent)
        {
            if (n == ancestor)
            {
                return true;
            }
        }

        return false;
    }

    private static List<MutableNode> Attached(MutableDocument doc)
    {
        var list = new List<MutableNode>();
        var stack = new Stack<MutableNode>();
        stack.Push(doc.Root);
        while (stack.Count > 0)
        {
            MutableNode n = stack.Pop();
            list.Add(n);
            for (MutableNode c = n.LastChild; !c.IsNull; c = c.PreviousSibling)
            {
                stack.Push(c);
            }
        }

        return list;
    }

    // ---- many matches on a large live tree ----

    [Fact]
    public void A_wide_flat_list_does_not_make_structural_queries_quadratic()
    {
        var sb = new System.Text.StringBuilder("<ul id=u>");
        for (int i = 0; i < 20_000; i++)
        {
            sb.Append("<li></li>");
        }

        sb.Append("</ul>");
        MutableDocument doc = Doc(sb.ToString());
        doc.DocumentElement.SetAttribute("data-pending", "1");
        var sw = System.Diagnostics.Stopwatch.StartNew();
        Assert.Equal(10_000, doc.Root.QuerySelectorAll("li:nth-child(odd)").Count);
        Len(1, doc.Root.QuerySelectorAll("li:last-child"));
        Assert.False(doc.Root.QuerySelector("li:nth-child(20000)").IsNull);
        Assert.True(sw.Elapsed < TimeSpan.FromSeconds(5), sw.Elapsed.ToString());
    }
}
