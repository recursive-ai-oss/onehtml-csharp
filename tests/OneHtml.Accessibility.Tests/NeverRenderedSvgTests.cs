using System.Collections.Generic;
using System.Linq;
using RecursiveAI.OneHtml.Css;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace RecursiveAI.OneHtml.Accessibility.Tests;

/// <summary>
/// SVG and MathML content that is never rendered (profile entry <c>svg-unrendered-elements</c>). The expectations are what Chrome 156
/// reported for pages of the same markup.
/// </summary>
public sealed class NeverRenderedSvgTests
{
    private static (Document Doc, AccessibilityTree Tree) Build(string html)
    {
        Document doc = Document.Parse(html);
        return (doc, AccessibilityTree.Build(doc, DocumentStyles.Create(doc)));
    }

    private static AxNode Find(Document doc, AccessibilityTree tree, string selector) => tree.Find(doc.Root.QuerySelector(selector))!;

    private static string[] Texts(AccessibilityTree tree) =>
        tree.Nodes.Where(n => n.Kind == AxNodeKind.Text).Select(n => n.Name.Value).ToArray();

    [Theory]
    [InlineData("<style>.a{fill:red}</style>")]
    [InlineData("<script>var x</script>")]
    [InlineData("<defs><style>.a{fill:red}</style><script>var x</script></defs>")]
    [InlineData("<g><style style='display:block'>.a{fill:red}</style></g>")]
    [InlineData("<metadata>work by someone</metadata>")]
    [InlineData("<desc>a long account</desc>")]
    public void Unrendered_content_is_in_no_node_name_or_view(string content)
    {
        (Document doc, AccessibilityTree tree) = Build("<a href=#x><svg>" + content + "<rect/></svg>go</a>");
        Assert.Equal(["go"], Texts(tree));
        Assert.Equal("go", Find(doc, tree, "a").Name.Value);
        Assert.Equal("go", Assert.Single(NavigationLists.Create(tree).Links).Name);
        Assert.DoesNotContain(ReadingView.Create(tree).Items, i => i.Text.Contains("fill") || i.Text.Contains("var x") || i.Text.Contains("work by") || i.Text.Contains("long account"));
    }

    [Fact]
    public void Computed_display_is_not_changed_and_the_hidden_reason_is_display()
    {
        (Document doc, AccessibilityTree tree) = Build("<svg><style>.a{}</style><script></script></svg><math><style>.b{}</style><script></script><mi>x</mi></math>");
        DocumentStyles styles = DocumentStyles.Create(doc);
        foreach (string selector in new[] { "svg style", "svg script", "math style", "math script" })
        {
            Node element = doc.Root.QuerySelector(selector);
            Assert.NotEqual("none", styles.GetStyle(element).GetComputedValue("display"));
            Assert.Equal(HiddenReasons.DisplayNone, tree.GetHidden(element).Reasons);
            Assert.Null(tree.Find(element));
        }

        Assert.Equal(["x"], Texts(tree).Select(t => t == "x" || t == "\U0001D465" ? "x" : t).ToArray());
    }

    [Theory]
    [InlineData("linearGradient")]
    [InlineData("radialGradient")]
    [InlineData("filter")]
    public void Gradients_and_filters_have_no_contents_in_the_tree(string container)
    {
        (Document doc, AccessibilityTree tree) = Build($"<a href=#x><svg><{container}><text>T</text><a href=#y><text>L</text></a><foreignObject><button>B</button></foreignObject></{container}></svg>go</a><p>p</p>");
        Assert.Equal(["go", "p"], Texts(tree));
        Assert.Null(tree.Find(doc.Root.QuerySelector("button")));
        Assert.Single(NavigationLists.Create(tree).Links);
    }

    [Theory]
    [InlineData("defs")]
    [InlineData("symbol")]
    [InlineData("clipPath")]
    [InlineData("mask")]
    [InlineData("marker")]
    [InlineData("pattern")]
    public void Referenced_only_containers_keep_their_text_elements_but_no_foreign_content_or_stray_text(string container)
    {
        (Document doc, AccessibilityTree tree) = Build($"<svg><{container}>stray<text>T</text><g><foreignObject><button>B</button></foreignObject></g></{container}></svg>");
        Assert.Equal(["T"], Texts(tree));
        Assert.Null(tree.Find(doc.Root.QuerySelector("button")));
    }

    [Fact]
    public void Foreign_content_outside_those_containers_is_in_the_tree()
    {
        (_, AccessibilityTree tree) = Build("<svg><g><foreignObject><button>B</button></foreignObject></g></svg>");
        Assert.Equal(["B"], Texts(tree));
    }

    [Fact]
    public void Title_still_names_and_a_reference_reads_desc_but_not_style_script_or_metadata()
    {
        (Document doc, AccessibilityTree tree) = Build("<a href=#x><svg><title>Home</title><style>.a{}</style></svg></a><button aria-labelledby=s></button>"
            + "<svg id=s><style>.a{}</style><script>var x</script><desc>D</desc><metadata>M</metadata><text>T</text></svg>"
            + "<button id=direct aria-labelledby=m></button><svg><metadata id=m>M2</metadata></svg>");
        Assert.Equal("Home", Find(doc, tree, "a").Name.Value);
        Assert.Equal("DT", Find(doc, tree, "button").Name.Value);
        Assert.Equal("M2", Find(doc, tree, "#direct").Name.Value);
    }

    [Fact]
    public void A_hidden_referenced_sprite_does_not_read_its_css()
    {
        (Document doc, AccessibilityTree tree) = Build("<button aria-labelledby=s></button><svg id=s style='display:none'><style>.a{}</style><metadata>M</metadata><text>T</text></svg>");
        Assert.Equal("T", Find(doc, tree, "button").Name.Value);
    }

    [Fact]
    public void An_updated_tree_equals_a_fresh_build()
    {
        var run = PatchedUpdateTests.Run.Start("<!DOCTYPE html><a href=#x><svg><g></g><defs></defs><linearGradient></linearGradient></svg>go</a><math><mi>x</mi></math>");
        MutableNode body = run.Doc.DocumentElement.LastChild;
        MutableNode svg = body.FirstChild.FirstChild;
        MutableNode g = svg.FirstChild;
        MutableNode defs = g.NextSibling;
        MutableNode gradient = defs.NextSibling;

        foreach (string name in new[] { "style", "script", "metadata", "desc" })
        {
            MutableNode e = run.Doc.CreateElementNS("http://www.w3.org/2000/svg", name);
            e.SetTextContent(".a{}");
            svg.AppendChild(e);
            run.Step(name + " added");
            e.SetTextContent(".b{}");
            run.Step(name + " text");
            g.AppendChild(e);
            run.Step(name + " moved");
            e.Remove();
            run.Step(name + " removed");
        }

        MutableNode text = run.Doc.CreateElementNS("http://www.w3.org/2000/svg", "text");
        text.SetTextContent("T");
        gradient.AppendChild(text);
        run.Step("text in gradient");
        text.SetTextContent("U");
        run.Step("text in gradient changed");
        defs.AppendChild(text);
        run.Step("text to defs");
        defs.AppendChild(run.Doc.CreateTextNode("stray"));
        run.Step("stray text");

        MutableNode foreign = run.Doc.CreateElementNS("http://www.w3.org/2000/svg", "foreignObject");
        MutableNode button = run.Doc.CreateElement("button");
        button.SetTextContent("B");
        foreign.AppendChild(button);
        g.AppendChild(foreign);
        run.Step("foreign content in g");
        defs.AppendChild(foreign);
        run.Step("foreign content to defs");
        button.SetTextContent("C");
        run.Step("foreign content changed");
        g.AppendChild(foreign);
        run.Step("foreign content back");

        MutableNode mathStyle = run.Doc.CreateElementNS("http://www.w3.org/1998/Math/MathML", "style");
        mathStyle.SetTextContent(".a{}");
        body.LastChild.AppendChild(mathStyle);
        run.Step("math style");
    }
}
