using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Shadow;

public class ShadowSerializationTests
{
    private static Document Parse(string html) => ShadowDomModelTests.Parse(html);

    private static Node ById(Document d, string id) => ShadowDomModelTests.ById(d, id);

    private static List<Node> AllRoots(Document d)
    {
        var roots = new List<Node>();
        for (int i = 0; i < d.NodeCount; i++)
        {
            Node n = d.GetNode(i);
            if (n.IsShadowRoot && !n.Host.IsNull)
            {
                roots.Add(n);
            }
        }

        return roots;
    }

    // The whole composed tree, roots included, with every root property.
    private static string Dump(Node n)
    {
        var sb = new StringBuilder();
        DumpInto(n, sb);
        return sb.ToString();
    }

    private static void DumpInto(Node n, StringBuilder sb)
    {
        switch (n.Kind)
        {
            case NodeKind.Text:
                sb.Append('"').Append(n.Data).Append('"');
                return;
            case NodeKind.Comment:
                sb.Append("<!--").Append(n.Data).Append("-->");
                return;
            case NodeKind.Element:
                sb.Append(n.LocalName);
                foreach (Attr a in n.Attributes)
                {
                    sb.Append(' ').Append(a.QualifiedName).Append('=').Append(a.Value);
                }

                break;
            case NodeKind.ShadowRoot:
                sb.Append("#root:").Append(n.ShadowRootMode).Append(n.DelegatesFocus ? ":df" : "").Append(n.Clonable ? ":cl" : "")
                    .Append(n.Serializable ? ":se" : "").Append(n.SlotAssignment == SlotAssignmentMode.Manual ? ":manual" : "");
                break;
            default:
                sb.Append(n.Kind);
                break;
        }

        sb.Append('{');
        if (n.IsShadowHost)
        {
            DumpInto(n.ShadowRoot, sb);
            sb.Append('|');
        }

        foreach (Node c in n.ChildNodes)
        {
            DumpInto(c, sb);
            sb.Append(';');
        }

        if (n.TemplateContent is { IsNull: false } t)
        {
            sb.Append("content:");
            DumpInto(t, sb);
        }

        sb.Append('}');
    }

    [Fact]
    public void A_serializable_root_is_written_as_a_template_with_its_flags_in_spec_order()
    {
        Document d = Parse("<div id=h><template shadowrootmode=open shadowrootclonable shadowrootserializable shadowrootdelegatesfocus><p>x</p></template><i>l</i></div>");
        Node h = ById(d, "h");
        Assert.Equal("<i>l</i>", d.SerializeChildren(h));
        Assert.Equal("<i>l</i>", d.SerializeChildren(h, new SerializeOptions()));
        Assert.Equal(
            "<template shadowrootmode=\"open\" shadowrootdelegatesfocus=\"\" shadowrootserializable=\"\" shadowrootclonable=\"\"><p>x</p></template><i>l</i>",
            d.SerializeChildren(h, new SerializeOptions { SerializableShadowRoots = true }));
        Assert.StartsWith("<div id=\"h\"><template shadowrootmode=\"open\"", d.SerializeNode(h, new SerializeOptions { SerializableShadowRoots = true }), StringComparison.Ordinal);
        Assert.Equal("<div id=\"h\"><i>l</i></div>", d.SerializeNode(h));
    }

    [Fact]
    public void A_root_that_is_not_serializable_is_written_only_when_listed()
    {
        Document d = Parse("<div id=h><template shadowrootmode=closed shadowrootslotassignment=manual><p>x</p></template></div>");
        Node h = ById(d, "h");
        Assert.Equal(string.Empty, d.SerializeChildren(h, new SerializeOptions { SerializableShadowRoots = true }));
        Assert.Equal(
            "<template shadowrootmode=\"closed\" shadowrootslotassignment=\"manual\"><p>x</p></template>",
            d.SerializeChildren(h, new SerializeOptions { ShadowRoots = [h.ShadowRoot] }));

        // A root of another snapshot is not this snapshot's root.
        Document other = Parse("<div id=h><template shadowrootmode=closed><p>x</p></template></div>");
        Assert.Equal(string.Empty, d.SerializeChildren(h, new SerializeOptions { ShadowRoots = [ById(other, "h").ShadowRoot] }));
    }

    [Fact]
    public void Nested_roots_are_written_inside_their_templates()
    {
        Document d = Parse("<div id=a><template shadowrootmode=open shadowrootserializable><section><template shadowrootmode=open shadowrootserializable><b>deep</b></template><i>mid</i></section></template>top</div>");
        string html = d.SerializeChildren(ById(d, "a"), new SerializeOptions { SerializableShadowRoots = true });
        Assert.Equal(
            "<template shadowrootmode=\"open\" shadowrootserializable=\"\"><section><template shadowrootmode=\"open\" shadowrootserializable=\"\"><b>deep</b></template><i>mid</i></section></template>top",
            html);
    }

    [Fact]
    public void Parse_serialize_parse_round_trips_trees_with_roots()
    {
        foreach (string file in new[] { "card.html", "nested.html", "odd.html" })
        {
            Document d = Parse(File.ReadAllText(Path.Combine(TestPaths.TestData, "shadow", file)));
            var options = new SerializeOptions { ShadowRoots = AllRoots(d) };
            string once = d.SerializeNode(d.Root.FirstChild.IsNull ? d.Root : d.Root, options);
            Document d2 = Parse(once);
            Assert.Equal(Dump(d.Root), Dump(d2.Root));
            string twice = d2.SerializeNode(d2.Root, new SerializeOptions { ShadowRoots = AllRoots(d2) });
            Assert.Equal(once, twice);
        }
    }

    [Fact]
    public void The_shadow_pages_round_trip_byte_for_byte_and_find_their_roots()
    {
        int roots = 0;
        foreach (string file in new[] { "card.html", "nested.html", "odd.html" })
        {
            byte[] bytes = File.ReadAllBytes(Path.Combine(TestPaths.TestData, "shadow", file));
            Document d = Document.Parse(bytes);
            Assert.Equal(bytes, d.ToLosslessBytes());
            roots += AllRoots(d).Count;
        }

        Assert.True(roots >= 8, "roots found: " + roots);
        Document card = Document.Parse(File.ReadAllBytes(Path.Combine(TestPaths.TestData, "shadow", "card.html")));
        Node host = ById(card, "c1");
        Assert.True(host.ShadowRoot.Serializable && host.ShadowRoot.DelegatesFocus);
        Assert.Equal("Ada & Grace", ById(card, "c1").FirstElementChild.TextContent);
    }

    [Fact]
    public void Odd_placements_attach_only_where_the_spec_says()
    {
        Document d = Document.Parse(File.ReadAllBytes(Path.Combine(TestPaths.TestData, "shadow", "odd.html")));
        var hosts = new List<string>();
        foreach (Node r in AllRoots(d))
        {
            hosts.Add(r.Host.LocalName);
        }

        hosts.Sort(StringComparer.Ordinal);
        Assert.Equal(["body", "div", "my-td", "p"], hosts);
    }
}
