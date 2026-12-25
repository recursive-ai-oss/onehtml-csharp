using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using RecursiveAI.OneHtml.Dom;
using RecursiveAI.OneHtml.Mutation;
using RecursiveAI.OneHtml.Selectors;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Mutation;

/// <summary>
/// Lookups on a large live document are answered from tables of classes, names and attribute values. Every answer is compared with a plain
/// walk that asks each element in turn, while the document is edited in every way that files an element or leaves a stale entry behind.
/// </summary>
public class KeyedLookupTests
{
    private static readonly string[] Tags = ["div", "span", "li", "p", "input"];
    private static readonly string[] Classes = ["a", "b", "B", "todo", "done"];
    private static readonly string[] Values = ["1", "2", "x", "X", "a b", "i7"];
    private static readonly string[] Attributes = ["class", "class", "class", "data-id", "id", "name", "type", "viewBox", "data-x"];

    private static readonly string[] Selectors =
    [
        ".a", ".b", ".B", ".todo", ".done", ".a.b", "div.a", ".todo, .done", "#i7", "#x, #X", "#i7.a", "[data-id]", "[data-id=\"x\"]",
        "[data-id=\"X\" i]", "[data-id=\"x\" s]", "[data-id^=\"a\"]", "[type=\"X\"]", "[name=\"2\"]", "[viewBox]", "[viewBox=\"1\"]",
        "[class=\"a b\"]", "[class~=\"todo\"]", "li", "span", "foreignObject", "foreignobject", "DIV", "div > .a", "ul li", ".a .b",
        "li:not(.done)", "input:checked", ".todo:is(div, li)", "svg [data-x]", "[data-x], .a, p", "body li.todo[data-id]",
        "li:first-child", "li:last-child .a", "li:nth-child(odd)", "ul li:nth-child(2) span", ".a:nth-last-child(3)", "span:only-child",
        "li:nth-of-type(3n)", ".b:last-of-type", "div:first-of-type .a", "li:not(:nth-child(2n+1))",
        // Answered by the walk, and here to see that asking for them changes nothing.
        ".a + .b", ".a ~ li", "div:has(.a)", "*", ":not(.a)", "li:nth-child(2 of .a)",
    ];

    private static readonly string[] ClassNames = ["a", "b", "B", "todo", "a b", "nothing"];
    private static readonly string[] TagNames = ["li", "LI", "span", "foreignObject", "foreignobject", "div"];

    [Theory]
    [InlineData(1, false)]
    [InlineData(2, false)]
    [InlineData(3, false)]
    [InlineData(4, true)]
    [InlineData(5, true)]
    [InlineData(6, false)]
    public void Lookups_equal_a_plain_walk_across_random_edits(int seed, bool quirks)
    {
        var random = new Random(seed);
        var source = new StringBuilder(quirks ? "<body>" : "<!DOCTYPE html><body>");
        source.Append("<template><div class=a></div></template><svg viewBox=1><foreignObject data-x=1><p class=a></p></foreignObject></svg><ul>");
        for (int i = 0; i < 150; i++)
        {
            source.Append("<li class=\"").Append(Pick(random, Classes)).Append("\" data-id=i").Append(i).Append("><span class=a></span></li>");
        }

        MutableDocument doc = MutableDocument.Parse(source.Append("</ul>").ToString());
        MutableDocument other = MutableDocument.Parse("<div class=\"a todo\" data-id=x id=i7><li class=b></li></div>");
        MutableNode body = doc.Root.QuerySelector("body");

        // Every node made or met, attached or not; released ones are skipped.
        var nodes = new List<MutableNode>();
        Add(doc.Root);
        MutableNode shadowHost = doc.CreateElement("div");
        body.AppendChild(shadowHost);
        MutableNode shadow = shadowHost.AttachShadow(new ShadowRootInit(ShadowRootMode.Open));
        shadow.SetInnerHtml("<ul><li class='a todo' data-id=x></li></ul>");
        nodes.Add(shadow);
        Add(shadow);
        MutableNode fragment = doc.CreateDocumentFragment();
        nodes.Add(fragment);

        var live = new List<(LiveElementCollection Collection, MutableNode Root, Func<MutableNode, bool> Wanted)>();
        for (int step = 0; step < 700; step++)
        {
            for (int edits = random.Next(1, 5); edits > 0; edits--)
            {
                Edit();
            }

            MutableNode context = random.Next(3) == 0 ? Parent() : doc.Root;
            string selector = Pick(random, Selectors);
            List<MutableNode> expected = Walk(context, e => e.Matches(selector));
            Assert.Equal(expected, context.QuerySelectorAll(selector));
            Assert.Equal(expected.Count == 0 ? default : expected[0], context.QuerySelector(selector));

            // A snapshot numbers the whole document at once; the live tree one parent at a time.
            if (step % 50 == 0)
            {
                Snapshot(doc);
            }

            if (random.Next(10) == 0 || live.Count == 0)
            {
                live.Add(Collection(context));
            }

            (LiveElementCollection collection, MutableNode root, Func<MutableNode, bool> wanted) = live[random.Next(live.Count)];
            if (!root.IsStale)
            {
                Assert.Equal(Walk(root, wanted), collection.ToList());
            }
        }

        Assert.True(doc.KeyedLookups > 100, "the tables answered only " + doc.KeyedLookups + " lookups");

        void Add(MutableNode root)
        {
            foreach (MutableNode n in Walk(root, _ => true))
            {
                nodes.Add(n);
                if (!n.TemplateContent.IsNull)
                {
                    nodes.Add(n.TemplateContent);
                    Add(n.TemplateContent);
                }
            }
        }

        MutableNode Any()
        {
            while (true)
            {
                int i = random.Next(nodes.Count);
                if (!nodes[i].IsStale)
                {
                    return nodes[i];
                }

                nodes.RemoveAt(i);
            }
        }

        MutableNode Element()
        {
            MutableNode n;
            do
            {
                n = Any();
            }
            while (n.Kind != NodeKind.Element);

            return n;
        }

        MutableNode Parent()
        {
            MutableNode n;
            do
            {
                n = random.Next(20) == 0 ? (random.Next(2) == 0 ? shadow : fragment) : Any();
            }
            while (n.Kind is not (NodeKind.Element or NodeKind.DocumentFragment or NodeKind.ShadowRoot));

            return n;
        }

        MutableNode Create()
        {
            MutableNode e = random.Next(8) == 0
                ? doc.CreateElementNS("http://www.w3.org/2000/svg", random.Next(2) == 0 ? "foreignObject" : "g")
                : doc.CreateElement(Pick(random, Tags));
            for (int i = random.Next(3); i > 0; i--)
            {
                Write(e);
            }

            return e;
        }

        void Write(MutableNode e)
        {
            string name = Pick(random, Attributes);
            string value = name == "class" ? Pick(random, Classes) + (random.Next(3) == 0 ? " " + Pick(random, Classes) : string.Empty)
                : name == "data-id" && random.Next(3) == 0 ? "i" + random.Next(150) : Pick(random, Values);
            if (random.Next(15) == 0)
            {
                e.SetAttributeNS("urn:x", "x:" + name, value);
            }
            else
            {
                e.SetAttribute(name, value);
            }
        }

        void Edit()
        {
            try
            {
                switch (random.Next(14))
                {
                    case 0:
                        MutableNode created = Create();
                        nodes.Add(created);
                        Parent().AppendChild(created);
                        break;
                    case 1:
                        MutableNode parent = Parent();
                        parent.InsertBefore(random.Next(2) == 0 ? Element() : Create(), parent.FirstChild);
                        break;
                    case 2:
                        Parent().AppendChild(Element());
                        break;
                    case 3 or 4 or 5:
                        Write(Element());
                        break;
                    case 6:
                        Element().RemoveAttribute(Pick(random, Attributes));
                        break;
                    case 7:
                        MutableNode gone = Element();
                        if (gone != body && gone != shadowHost && Walk(gone, _ => true).Count < 10 && gone.QuerySelector("body") == default)
                        {
                            gone.Remove();
                            if (random.Next(2) == 0)
                            {
                                doc.Release(gone);
                            }
                        }

                        break;
                    case 8:
                        MutableNode holder = Element();
                        if (Walk(holder, _ => true).Count < 4 && holder != shadowHost)
                        {
                            holder.SetInnerHtml("<li class='todo b' data-id=x><span class=a name=2></span></li><svg viewbox=1></svg>");
                            Add(holder);
                        }

                        break;
                    case 9:
                        MutableNode original = Element();
                        if (Walk(original, _ => true).Count < 10)
                        {
                            MutableNode copy = original.CloneNode(true);
                            nodes.Add(copy);
                            Add(copy);
                            Parent().AppendChild(copy);
                        }

                        break;
                    case 10:
                        MutableNode adopted = doc.AdoptNode(other.Root.QuerySelector("body").CloneNode(true));
                        nodes.Add(adopted);
                        Add(adopted);
                        Parent().AppendChild(adopted);
                        break;
                    case 11:
                        doc.Commit();
                        break;
                    default:
                        MutableNode box = Element();
                        box.SetAttribute("class", box.GetAttribute("class") == "todo" ? "todo done" : "todo");
                        break;
                }
            }
            catch (DomException e) when (e.Kind == DomExceptionKind.HierarchyRequest)
            {
            }
        }

        (LiveElementCollection, MutableNode, Func<MutableNode, bool>) Collection(MutableNode root)
        {
            switch (random.Next(3))
            {
                case 0:
                    string classes = Pick(random, ClassNames);
                    string compound = "." + classes.Replace(" ", ".", StringComparison.Ordinal);
                    return (root.GetElementsByClassName(classes), root, e => e.Matches(compound));
                case 1:
                    string tag = Pick(random, TagNames);
                    return (root.GetElementsByTagName(tag), root, e => e.NodeName == (e.NamespaceUri == "http://www.w3.org/1999/xhtml" ? tag.ToUpperInvariant() : tag));
                default:
                    string value = Pick(random, Values);
                    return (doc.GetElementsByName(value), doc.Root, e => e.NamespaceUri == "http://www.w3.org/1999/xhtml" && e.GetAttribute("name") == value);
            }
        }
    }

    [Fact]
    public void A_document_that_edits_far_more_than_it_searches_drops_its_tables()
    {
        MutableDocument doc = MutableDocument.Parse("<!DOCTYPE html>" + string.Concat(Enumerable.Repeat("<div></div>", 400)) + "<p class=a></p>");
        for (int i = 0; i < 3; i++)
        {
            Assert.Single(doc.Root.QuerySelectorAll(".a"));
        }

        MutableNode p = doc.Root.QuerySelector("p");
        for (int i = 0; i < 5000; i++)
        {
            p.SetAttribute("class", "v" + i + " a");
        }

        long answered = doc.KeyedLookups;
        Assert.Single(doc.Root.QuerySelectorAll(".a"));
        Assert.Equal(answered, doc.KeyedLookups);
        Assert.Single(doc.Root.QuerySelectorAll(".v4999"));
        Assert.Equal(answered + 1, doc.KeyedLookups);
    }

    // Every positional answer of the live tree against the same tree parsed afresh.
    private static void Snapshot(MutableDocument doc)
    {
        foreach (string selector in Selectors.Where(s => s.Contains(":nth", StringComparison.Ordinal) || s.Contains("-child", StringComparison.Ordinal) || s.Contains("-type", StringComparison.Ordinal)))
        {
            List<MutableNode> live = doc.Root.QuerySelectorAll(selector);
            doc.Commit();
            WorkingSnapshot snapshot = doc.Snapshot();
            List<MutableNode> parsed = snapshot.Document.Root.QuerySelectorAll(selector).ConvertAll(snapshot.ToMutable);
            Assert.True(parsed.SequenceEqual(live), selector + ": snapshot " + string.Join(" ", parsed) + " / live " + string.Join(" ", live));
        }
    }

    private static string Pick(Random random, string[] from) => from[random.Next(from.Length)];

    private static List<MutableNode> Walk(MutableNode root, Func<MutableNode, bool> wanted)
    {
        var found = new List<MutableNode>();
        var rest = new Stack<MutableNode>();
        for (MutableNode c = root.LastChild; !c.IsNull; c = c.PreviousSibling)
        {
            rest.Push(c);
        }

        while (rest.Count > 0)
        {
            MutableNode n = rest.Pop();
            if (n.Kind == NodeKind.Element && wanted(n))
            {
                found.Add(n);
            }

            for (MutableNode c = n.LastChild; !c.IsNull; c = c.PreviousSibling)
            {
                rest.Push(c);
            }
        }

        return found;
    }
}
