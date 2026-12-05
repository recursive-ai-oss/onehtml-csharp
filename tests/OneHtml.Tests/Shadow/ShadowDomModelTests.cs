using System;
using System.Collections.Generic;
using System.Text;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Shadow;

public class ShadowDomModelTests
{
    internal static Document Parse(string html, bool declarative = true) =>
        Document.Parse(html, new ParseOptions { DeclarativeShadowRoots = declarative });

    // The first element with the id in shadow-including tree order.
    internal static Node ById(Document d, string id)
    {
        var stack = new Stack<Node>();
        stack.Push(d.Root);
        while (stack.Count > 0)
        {
            Node n = stack.Pop();
            if (n.IsElement && n.GetAttribute("id") == id)
            {
                return n;
            }

            var kids = new List<Node>();
            foreach (Node c in n.ChildNodes)
            {
                kids.Add(c);
            }

            if (n.IsShadowHost)
            {
                kids.Insert(0, n.ShadowRoot);
            }

            for (int i = kids.Count - 1; i >= 0; i--)
            {
                stack.Push(kids[i]);
            }
        }

        return default;
    }

    // The flat tree as text: an element is name#id, text is "text", children in parentheses.
    internal static string Flat(Node n)
    {
        var sb = new StringBuilder();
        WriteFlat(n, sb);
        return sb.ToString();
    }

    private static void WriteFlat(Node n, StringBuilder sb)
    {
        switch (n.Kind)
        {
            case NodeKind.Text:
                sb.Append('"').Append(n.Data).Append('"');
                return;
            case NodeKind.Comment:
                sb.Append("<!>");
                return;
            case NodeKind.Element:
                sb.Append(n.LocalName);
                string? id = n.GetAttribute("id");
                if (id is not null)
                {
                    sb.Append('#').Append(id);
                }

                break;
            default:
                sb.Append(n.Kind);
                break;
        }

        bool any = false;
        foreach (Node c in n.FlatChildren)
        {
            sb.Append(any ? ' ' : '(');
            any = true;
            WriteFlat(c, sb);
        }

        if (any)
        {
            sb.Append(')');
        }
    }

    [Fact]
    public void A_template_with_shadowrootmode_attaches_a_root_to_its_host()
    {
        Document d = Parse("<div id=h><template shadowrootmode=open><p id=in>hi</p></template><span id=l>light</span></div>");
        Node host = ById(d, "h");
        Node root = host.ShadowRoot;
        Assert.True(host.IsShadowHost);
        Assert.Equal(NodeKind.ShadowRoot, root.Kind);
        Assert.True(root.IsShadowRoot);
        Assert.Equal(host, root.Host);
        Assert.True(root.Parent.IsNull);
        Assert.Equal(ShadowRootMode.Open, root.ShadowRootMode);
        Assert.Equal(SlotAssignmentMode.Named, root.SlotAssignment);
        Assert.False(root.DelegatesFocus || root.Clonable || root.Serializable);
        Assert.True(root.IsDeclarativeShadowRoot);

        // The template is not in the tree; the host's children are only its light children.
        Assert.Equal("span", host.FirstChild.LocalName);
        Assert.True(host.FirstChild.NextSibling.IsNull);
        Assert.Equal("p", root.FirstChild.LocalName);
        Assert.Equal(root, root.FirstChild.Parent);
        Assert.True(ById(d, "l").AssignedSlot.IsNull);
        Assert.Equal(root, ById(d, "in").ContainingShadowRoot);
        Assert.True(ById(d, "in").IsInShadowTree);
        Assert.False(host.IsInShadowTree);
        Assert.Equal(root, ById(d, "in").GetRootNode());
        Assert.Equal(d.Root, ById(d, "in").GetRootNode(composed: true));
        Assert.True(ById(d, "h").IsConnected);

        // Descendants of the document don't enter the root.
        Assert.DoesNotContain(d.Root.Descendants, n => n.IsElement && n.LocalName == "template");
        Assert.DoesNotContain(d.Root.Descendants, n => n.IsElement && n.LocalName == "p");
    }

    [Fact]
    public void The_flags_and_closed_mode_are_read_from_the_template()
    {
        Document d = Parse("<div id=h><template shadowrootmode=CLOSED shadowrootdelegatesfocus shadowrootclonable shadowrootserializable shadowrootslotassignment=manual shadowrootcustomelementregistry></template></div>");
        Node root = ById(d, "h").ShadowRoot;
        Assert.Equal(ShadowRootMode.Closed, root.ShadowRootMode);
        Assert.True(root.DelegatesFocus);
        Assert.True(root.Clonable);
        Assert.True(root.Serializable);
        Assert.Equal(SlotAssignmentMode.Manual, root.SlotAssignment);
    }

    [Theory]
    [InlineData("<div id=h><template shadowrootmode=bogus><p>x</p></template></div>")]
    [InlineData("<div id=h><template shadowrootmode><p>x</p></template></div>")]
    [InlineData("<div id=h><template><p>x</p></template></div>")]
    [InlineData("<a id=h><template shadowrootmode=open><p>x</p></template></a>")]
    [InlineData("<head id=h><template shadowrootmode=open><p>x</p></template></head>")]
    [InlineData("<svg><g id=h><template shadowrootmode=open><p>x</p></template></g></svg>")]
    [InlineData("<xy id=h><template shadowrootmode=open><p>x</p></template></xy>")]
    public void Other_templates_stay_ordinary_template_elements(string html)
    {
        Document d = Parse(html);
        foreach (Node n in d.Root.Descendants)
        {
            Assert.False(n.IsShadowHost);
        }

        Assert.Contains(d.Root.Descendants, n => n.IsElement && n.LocalName == "template");
    }

    [Fact]
    public void A_custom_element_with_a_valid_name_is_a_host()
    {
        Document d = Parse("<my-el id=h><template shadowrootmode=open><i></i></template></my-el>");
        Assert.True(ById(d, "h").IsShadowHost);
    }

    [Fact]
    public void The_flag_off_leaves_the_template_alone()
    {
        Document d = Parse("<div id=h><template shadowrootmode=open><p>x</p></template></div>", declarative: false);
        Assert.False(ById(d, "h").IsShadowHost);
        Node t = ById(d, "h").FirstChild;
        Assert.Equal("template", t.LocalName);
        Assert.Equal("p", t.TemplateContent.FirstChild.LocalName);
    }

    [Fact]
    public void A_host_that_has_a_root_keeps_it_and_the_second_template_stays()
    {
        Document d = Parse("<div id=h><template shadowrootmode=open><b>one</b></template><template shadowrootmode=closed><i>two</i></template></div>");
        Node host = ById(d, "h");
        Assert.Equal("b", host.ShadowRoot.FirstChild.LocalName);
        Assert.Equal(ShadowRootMode.Open, host.ShadowRoot.ShadowRootMode);
        Node second = host.FirstChild;
        Assert.Equal("template", second.LocalName);
        Assert.Equal("i", second.TemplateContent.FirstChild.LocalName);
    }

    [Fact]
    public void Nested_hosts_work_and_each_root_has_its_own_tree()
    {
        Document d = Parse("<div id=a><template shadowrootmode=open><section id=b><template shadowrootmode=closed><p id=c>deep</p></template></section></template></div>");
        Node a = ById(d, "a");
        Node b = a.ShadowRoot.FirstChild;
        Assert.Equal("b", b.GetAttribute("id"));
        Node c = b.ShadowRoot.FirstChild;
        Assert.Equal("deep", c.TextContent);
        Assert.Equal(b.ShadowRoot, c.ContainingShadowRoot);
        Assert.Equal(a.ShadowRoot, b.ContainingShadowRoot);
        Assert.Equal(d.Root, c.GetRootNode(true));
        Assert.Equal(b.ShadowRoot, c.GetRootNode(false));
    }

    [Fact]
    public void A_fragment_parse_follows_the_flag_and_a_top_level_template_never_attaches_to_the_context()
    {
        var ctx = new FragmentContext(ElementNamespace.Html, "div");
        Document on = Document.ParseFragment("<template shadowrootmode=open><p>x</p></template><div id=h><template shadowrootmode=open><p>y</p></template></div>", ctx);
        Assert.Equal("template", on.Root.FirstChild.LocalName);
        Assert.True(ById(on, "h").IsShadowHost);
        Document off = Document.ParseFragment("<div id=h><template shadowrootmode=open><p>y</p></template></div>", ctx, new ParseOptions { DeclarativeShadowRoots = false });
        Assert.False(ById(off, "h").IsShadowHost);
    }

    [Fact]
    public void Source_ranges_of_nodes_inside_a_root_point_into_the_template()
    {
        string html = "<div id=h><template shadowrootmode=open><p id=in>hi <b>there</b></p></template></div>";
        Document d = Parse(html);
        Node root = ById(d, "h").ShadowRoot;
        Node p = root.FirstChild;
        string text = d.Source.Text;
        Assert.Equal("<p id=in>", text[p.Source.Range.Start..p.Source.Range.End]);
        Assert.Equal("</p>", text[p.Source.EndTag.Start..p.Source.EndTag.End]);
        Assert.Equal("hi ", text[p.FirstChild.Source.Range.Start..p.FirstChild.Source.Range.End]);
        Assert.Equal("<template shadowrootmode=open>", text[root.Source.Range.Start..root.Source.Range.End]);
        Assert.Equal("</template>", text[root.Source.EndTag.Start..root.Source.EndTag.End]);
    }

    [Fact]
    public void The_lossless_bytes_are_unchanged_with_roots_attached()
    {
        byte[] bytes = Encoding.UTF8.GetBytes("<!doctype html><html><body><my-card><template shadowrootmode=open>\n<style>:host{color:red}</style><slot></slot></template>caf\u00e9<b>x</b></my-card></body></html>");
        Document d = Document.Parse(bytes);
        Assert.Equal(bytes, d.ToLosslessBytes());
        Assert.True(d.Root.Descendants.GetEnumerator().MoveNext());
        Assert.Contains(d.Root.Descendants, n => n.IsShadowHost);
    }

    [Fact]
    public void Query_selector_does_not_cross_into_roots_and_ids_are_per_tree_scope()
    {
        Document d = Parse("<div id=h><template shadowrootmode=open><p id=x class=k>in</p></template><p id=x class=k>out</p></div>");
        Node host = ById(d, "h");
        Assert.Equal("out", d.Root.QuerySelector(".k").TextContent);
        Assert.Single(d.Root.QuerySelectorAll(".k"));
        Assert.Equal("out", d.GetElementById("x").TextContent);
        Assert.Equal("in", host.ShadowRoot.QuerySelector(".k").TextContent);
        Assert.Equal("in", host.ShadowRoot.GetElementById("x").TextContent);
        Assert.True(host.ShadowRoot.GetElementById("h").IsNull);
        Assert.Equal("in", host.ShadowRoot.TextContent);
        Assert.Equal("in", host.ShadowRoot.FirstChild.Closest("p").TextContent);
        Assert.True(host.ShadowRoot.FirstChild.Closest("div").IsNull);
    }

    [Fact]
    public void Hostile_nesting_of_shadow_roots_hits_the_open_element_limit()
    {
        var sb = new StringBuilder();
        for (int i = 0; i < 3000; i++)
        {
            sb.Append("<div><template shadowrootmode=open>");
        }

        Assert.Throws<HtmlLimitExceededException>(() => Document.Parse(sb.ToString(), new ParseOptions { Limits = new ParseLimits { MaxOpenElements = 4096 } }));
        var ok = new StringBuilder();
        for (int i = 0; i < 1000; i++)
        {
            ok.Append("<div><template shadowrootmode=open>");
        }

        Document d = Parse(ok.ToString());
        int depth = 0;
        for (Node n = d.Root.FirstChild; ; depth++)
        {
            Node div = n.IsNull ? default : (n.LocalName == "html" ? n.LastChild.FirstChild : n);
            if (div.IsNull || !div.IsShadowHost)
            {
                break;
            }

            n = div.ShadowRoot.FirstChild;
        }

        Assert.Equal(1000, depth);
    }
}
