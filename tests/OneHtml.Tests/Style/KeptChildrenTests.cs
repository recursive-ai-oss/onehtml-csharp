using System.Linq;
using System.Text;
using RecursiveAI.OneHtml.Css;
using RecursiveAI.OneHtml.Dom;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Style;

/// <summary>A restyle keeps what is below a replaced style that gives the same values as before.</summary>
public class KeptChildrenTests
{
    private const string Markup = "<!doctype html><html><head><style>{0}</style></head><body id=body><div id=a><p id=p>x <b id=b>y</b></p></div><p id=q>z</p></body></html>";

    private const string Start = "body{color:black}p{margin:0}";

    // The body declares what it had already, as the initial value: other declarations, the same values.
    private const string SameValues = "body{color:black;float:none}p{margin:0}";

    private static (MutableDocument Doc, DocumentStyles Styles) Page(string sheet)
    {
        var doc = MutableDocument.Parse(Markup.Replace("{0}", sheet, System.StringComparison.Ordinal));
        WorkingSnapshot snapshot = doc.Commit().Snapshot;
        DocumentStyles styles = DocumentStyles.Create(snapshot.Document, null, doc.CreateStyleSourceOptions(snapshot, new StyleSourceOptions()));
        styles.ComputeAll();
        return (doc, styles);
    }

    private static void SetSheet(MutableDocument doc, string sheet) => doc.DocumentElement.FirstChild.FirstChild.SetTextContent(sheet);

    private static ComputedStyle Of(DocumentStyles styles, string id) => styles.GetStyle(styles.Document.GetElementById(id));

    private static string[] Named(RestyleResult result) =>
        [.. result.RestyledElements.Select(i => result.Styles.Document.GetNode(i).GetAttribute("id") ?? result.Styles.Document.GetNode(i).LocalName)];

    // Every element's style computes to what a fresh one does, and so does every style its Parent leads to.
    private static void AssertLikeFresh(DocumentStyles styles)
    {
        DocumentStyles fresh = DocumentStyles.Create(styles.Document, styles.Context);
        foreach (Node element in styles.Document.DocumentElement.DescendantElements)
        {
            ComputedStyle? kept = styles.GetStyle(element);
            for (Node at = element; !at.IsNull && at.IsElement; at = at.Parent)
            {
                Assert.NotNull(kept);
                Assert.Null(kept.FirstComputedDifference(fresh.GetStyle(at)));
                kept = kept.Parent;
            }

            Assert.Null(kept);
        }
    }

    [Fact]
    public void Children_of_an_element_that_only_declares_something_else_are_kept()
    {
        (MutableDocument doc, DocumentStyles styles) = Page(Start);
        ComputedStyle body = Of(styles, "body"), a = Of(styles, "a"), b = Of(styles, "b");
        SetSheet(doc, SameValues);
        RestyleResult result = styles.Restyle(doc.Commit());

        Assert.False(result.FullRecompute);
        Assert.Equal(["body"], Named(result));
        Assert.NotSame(body, Of(result.Styles, "body"));
        Assert.Same(a, Of(result.Styles, "a"));
        Assert.Same(b, Of(result.Styles, "b"));
        Assert.Same(body, Of(result.Styles, "a").Parent);
        AssertLikeFresh(result.Styles);
    }

    [Theory]
    [InlineData("body{color:black;width:40px}p{margin:0}")] // not inherited
    [InlineData("body{color:red}p{margin:0}")]
    [InlineData("body{color:black;--v:1}p{margin:0}")]
    [InlineData("body{color:black;font-size:20px}p{margin:0}")]
    public void A_value_that_differs_replaces_what_is_below(string sheet)
    {
        (MutableDocument doc, DocumentStyles styles) = Page(Start);
        SetSheet(doc, sheet);
        RestyleResult result = styles.Restyle(doc.Commit());

        Assert.Equal(["body", "a", "p", "b", "q"], Named(result));
        AssertLikeFresh(result.Styles);
    }

    [Fact]
    public void Kept_styles_keep_their_parents_through_further_sheets()
    {
        (MutableDocument doc, DocumentStyles styles) = Page(Start);
        ComputedStyle body = Of(styles, "body"), b = Of(styles, "b");
        for (int i = 0; i < 6; i++)
        {
            SetSheet(doc, i % 2 == 0 ? SameValues : Start);
            RestyleResult result = styles.Restyle(doc.Commit());
            Assert.Equal(["body"], Named(result));
            styles = result.Styles;
        }

        Assert.Same(b, Of(styles, "b"));
        Assert.Same(body, Of(styles, "a").Parent);
        AssertLikeFresh(styles);
    }

    [Theory]
    [InlineData("body{color:black;float:none}p{margin:0}b{width:inherit}#a{color:inherit;float:inherit}")]
    [InlineData("body{color:black;float:none}p{margin:0}#p{padding:1em}b{color:green}")]
    [InlineData("body{color:black;float:none}p{margin:0}html{font-size:20px}#b{width:2rem}")]
    [InlineData("body{color:red}p{margin:0}")]
    [InlineData("body{color:black;display:none}p{margin:0}")]
    public void A_later_change_computes_from_a_kept_parent(string later)
    {
        (MutableDocument doc, DocumentStyles styles) = Page(Start);
        SetSheet(doc, SameValues);
        styles = styles.Restyle(doc.Commit()).Styles;
        SetSheet(doc, later);
        RestyleResult result = styles.Restyle(doc.Commit());

        AssertLikeFresh(result.Styles);
    }

    [Fact]
    public void An_element_below_a_kept_one_that_computes_the_same_is_not_named()
    {
        (MutableDocument doc, DocumentStyles styles) = Page(Start);
        SetSheet(doc, SameValues);
        styles = styles.Restyle(doc.Commit()).Styles;
        ComputedStyle b = Of(styles, "b");
        doc.DocumentElement.LastChild.FirstChild.FirstChild.LastChild.SetAttribute("class", "other");
        SetSheet(doc, SameValues + ".other{}");
        RestyleResult result = styles.Restyle(doc.Commit());

        Assert.Empty(Named(result));
        Assert.Same(b, Of(result.Styles, "b"));
    }

    // A relative URL is resolved against its sheet, so the same text from a sheet elsewhere is another value, for who inherits it too.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void The_same_url_from_a_sheet_elsewhere_replaces_what_is_below(bool moved)
    {
        var sheets = new System.Collections.Generic.Dictionary<string, string>
        {
            ["https://t.test/a/s.css"] = "body{list-style-image:url(x.png)}",
            ["https://t.test/b/s.css"] = "body{list-style-image:url(x.png)}",
        };
        var doc = MutableDocument.Parse("<!doctype html><link rel=stylesheet href=a/s.css><body id=body><p id=p>x</p>");
        WorkingSnapshot snapshot = doc.Commit().Snapshot;
        var options = new StyleSourceOptions { BaseUrl = "https://t.test/", Resolver = url => new StylesheetResource(Encoding.UTF8.GetBytes(sheets[url])) };
        DocumentStyles styles = DocumentStyles.Create(snapshot.Document, null, doc.CreateStyleSourceOptions(snapshot, options));
        styles.ComputeAll();
        if (moved)
        {
            doc.DocumentElement.FirstChild.FirstChild.SetAttribute("href", "b/s.css");
        }
        else
        {
            // A second sheet with the same rule comes after the first: its declaration wins now.
            MutableNode link = doc.CreateElement("link");
            link.SetAttribute("rel", "stylesheet");
            link.SetAttribute("href", "b/s.css");
            doc.DocumentElement.FirstChild.AppendChild(link);
        }

        RestyleResult result = styles.Restyle(doc.Commit());

        Assert.Contains(result.Styles.Document.GetElementById("p").Index, result.RestyledElements);
        Assert.Equal("https://t.test/b/s.css", Of(result.Styles, "p").GetSource("list-style-image")!.SheetUrl);
    }

    // A control whose part may differ below a replaced style is listed, as a renderer expects; its siblings are not.
    [Theory]
    [InlineData("<input id=c placeholder=x>", "::placeholder", false)]
    [InlineData("<input id=c placeholder=x>", "::placeholder", true)]
    [InlineData("<textarea id=c placeholder=x></textarea>", "::placeholder", true)]
    [InlineData("<input id=c type=range>", "::-webkit-slider-runnable-track", false)]
    [InlineData("<input id=c type=range>", "::-webkit-slider-runnable-track", true)]
    public void A_control_whose_part_may_differ_below_a_replaced_style_is_listed(string control, string part, bool replaced)
    {
        // The class on the ancestor reaches the part, and with "replaced" also declares on the ancestor what it had.
        string sheet = ".x #c" + part + "{color:red}" + (replaced ? ".x{float:none}" : string.Empty);
        var doc = MutableDocument.Parse("<!doctype html><style>" + sheet + "</style><body><div id=a>" + control + "<p id=p>y</p></div>");
        WorkingSnapshot snapshot = doc.Commit().Snapshot;
        DocumentStyles styles = DocumentStyles.Create(snapshot.Document, null, doc.CreateStyleSourceOptions(snapshot, new StyleSourceOptions()));
        styles.ComputeAll();
        ComputedStyle before = Of(styles, "c"), beside = Of(styles, "p");
        doc.DocumentElement.LastChild.FirstChild.SetAttribute("class", "x");
        RestyleResult result = styles.Restyle(doc.Commit());

        Assert.Equal(replaced ? ["a", "c"] : [], Named(result));
        Assert.Contains(result.Styles.Document.GetElementById("c").Index, result.PseudoElementsMayDiffer!);
        Assert.Equal(!replaced, ReferenceEquals(before, Of(result.Styles, "c")));
        Assert.Same(beside, Of(result.Styles, "p"));
        AssertLikeFresh(result.Styles);
    }
}
