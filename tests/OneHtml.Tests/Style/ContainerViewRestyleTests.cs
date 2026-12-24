using System.Collections.Generic;
using System.Linq;
using RecursiveAI.OneHtml.Css;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Style;

/// <summary>A view for other container sizes recomputes only what a container query or unit reads, and equals one built from nothing.</summary>
public class ContainerViewRestyleTests
{
    private const string Page = """
        <style>
          #c { container-type: inline-size; color: black }
          @container (width > 400px) { .q { color: red } .b::before { content: "wide" } .n { container-type: inline-size; font-size: 20px } }
          @container (width > 30em) { .em { color: green } }
          .u { width: 10cqw }
          #c::selection { color: blue }
        </style>
        <div id=c><div id=w><p id=q class=q><span id=in>a</span></p><p id=b class=b>b</p><p id=u class=u>c</p><p id=plain>d<i id=deep>e</i></p>
          <div id=n class=n><p id=em class=em>f</p></div></div></div>
        """;

    private static readonly string[] Ids = ["c", "w", "q", "in", "b", "u", "plain", "deep", "n", "em"];

    private static StyleContext Width(Document d, double width, double inner = 700) =>
        StyleContext.Default.WithContainerSizes(ContainerSizes.Create(
        [
            new KeyValuePair<Node, ContainerSize>(d.GetElementById("c"), new ContainerSize(width, 100)),
            new KeyValuePair<Node, ContainerSize>(d.GetElementById("n"), new ContainerSize(inner, 100)),
        ]));

    private static string Describe(DocumentStyles styles, Document d, string id)
    {
        Node e = d.GetElementById(id);
        ComputedStyle s = styles.GetStyle(e);
        return id + " " + s.GetComputedValue("color") + " " + s.GetComputedValue("width") + " " + s.GetComputedValue("font-size")
            + " " + styles.GetPseudoStyle(e, PseudoElementKind.Before)?.GetPropertyValue("content")
            + " " + styles.GetHighlightStyle(e, "selection").GetPropertyValue("color");
    }

    [Theory]
    [InlineData(300, 500)]
    [InlineData(500, 300)]
    [InlineData(500, 800)]
    [InlineData(300, 320)]
    public void A_view_for_new_sizes_equals_fresh_styles(double first, double second)
    {
        Document d = Document.Parse(Page);
        DocumentStyles plain = DocumentStyles.Create(d);
        foreach (double width in new[] { first, second, first })
        {
            foreach (DocumentStyles from in new[] { plain, plain.WithContext(Width(d, first)) })
            {
                DocumentStyles view = from.WithContext(Width(d, width));
                DocumentStyles fresh = DocumentStyles.Create(d, Width(d, width));
                Assert.Equal(Ids.Select(i => Describe(fresh, d, i)), Ids.Select(i => Describe(view, d, i)));
            }
        }
    }

    [Fact]
    public void What_no_query_reads_keeps_its_style_and_equal_sizes_give_the_same_view()
    {
        Document d = Document.Parse(Page);
        DocumentStyles plain = DocumentStyles.Create(d);
        plain.ComputeAll();
        DocumentStyles view = plain.WithContext(Width(d, 300));
        Assert.Same(plain.GetStyle(d.GetElementById("plain")), view.GetStyle(d.GetElementById("plain")));
        Assert.Same(plain.GetStyle(d.GetElementById("deep")), view.GetStyle(d.GetElementById("deep")));
        Assert.Same(view, plain.WithContext(Width(d, 300)));
        Assert.NotSame(view, plain.WithContext(Width(d, 301)));
    }

    // A change above a query container, on it or on the root reaches the queries below, although what lies between only inherits.
    [Theory]
    [InlineData("w", "tint")]
    [InlineData("w", "big")]
    [InlineData("c", "big")]
    [InlineData("c", "off")]
    [InlineData("root", "big")]
    [InlineData("w", "contain")]
    public void Restyle_under_container_rules_equals_fresh_styles(string target, string name)
    {
        const string Sheet = ".tint{color:teal}.big{font-size:40px}.off{container-type:normal}.contain{container-type:inline-size}";
        MutableDocument m = MutableDocument.Parse(Page.Replace("<style>", "<style>" + Sheet, System.StringComparison.Ordinal).Replace("(width > 400px)", "(width > 20rem)", System.StringComparison.Ordinal));
        WorkingSnapshot first = m.Commit().Snapshot;
        DocumentStyles styles = DocumentStyles.Create(first.Document, Width(first.Document, 500), m.CreateStyleSourceOptions(first));
        styles.ComputeAll();
        MutableNode element = target == "root" ? m.DocumentElement : m.GetElementById(target);
        foreach (string value in new[] { name, string.Empty })
        {
            element.SetAttribute("class", value);
            RestyleResult result = styles.Restyle(m.Commit());
            styles = result.Styles;
            Document d = styles.Document;
            DocumentStyles fresh = DocumentStyles.Create(d, styles.Context, m.CreateStyleSourceOptions(m.Commit().Snapshot));
            Assert.Equal(Ids.Select(x => Describe(fresh, d, x)), Ids.Select(x => Describe(styles, d, x)));
        }
    }
}
