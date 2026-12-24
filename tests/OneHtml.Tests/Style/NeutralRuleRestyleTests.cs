using System.Linq;
using System.Text;
using RecursiveAI.OneHtml.Css;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Style;

/// <summary>Style sheets that come and go without changing what an element gets: it keeps its style, and every value stays right.</summary>
public class NeutralRuleRestyleTests
{
    private static readonly string[] Read = ["color", "box-sizing", "margin-left", "display", "--a", "border-top-color"];

    private sealed class Page
    {
        public Page(string css, string body)
        {
            Doc = MutableDocument.Parse($"<!DOCTYPE html><html><head><style>{css}</style></head><body>{body}</body></html>");
            DocumentCommit commit = Doc.Commit();
            Styles = DocumentStyles.Create(commit.Snapshot.Document, null, Doc.CreateStyleSourceOptions(commit.Snapshot, new StyleSourceOptions()));
            Styles.ComputeAll();
        }

        public MutableDocument Doc { get; }

        public DocumentStyles Styles { get; private set; }

        private MutableNode Head => Doc.DocumentElement.FirstChild;

        public MutableNode Append(string css)
        {
            MutableNode style = Doc.CreateElement("style");
            style.AppendChild(Doc.CreateTextNode(css));
            Head.AppendChild(style);
            return style;
        }

        public int Restyle()
        {
            DocumentCommit commit = Doc.Commit();
            RestyleResult result = Styles.Restyle(commit);
            Styles = result.Styles;
            DocumentStyles fresh = DocumentStyles.Create(commit.Snapshot.Document, null, Doc.CreateStyleSourceOptions(commit.Snapshot, new StyleSourceOptions()));
            foreach (Node element in commit.Snapshot.Document.Root.DescendantElements)
            {
                foreach (string property in Read)
                {
                    Assert.True(
                        fresh.GetStyle(element).GetPropertyValue(property) == Styles.GetStyle(element).GetPropertyValue(property),
                        $"{element.LocalName}.{element.GetAttribute("class")} {property}: {Styles.GetStyle(element).GetPropertyValue(property)} instead of {fresh.GetStyle(element).GetPropertyValue(property)}");
                }
            }

            return result.RestyledElements.Count;
        }
    }

    private const string Body = "<div class='x'><p class='y'><span>t</span></p><p>u</p></div>";

    [Theory]
    [InlineData("*{box-sizing:border-box}")]
    [InlineData(".x{color:rgb(1,2,3);--a: 1px}")]
    [InlineData("p{margin-left:var(--a)}")]
    public void RepeatedRulesChangeNothingWhenAddedAndWhenRemoved(string repeated)
    {
        var page = new Page("*{box-sizing:border-box}.x{color:rgb(1,2,3);--a: 1px}p{margin-left:var(--a)}", Body);
        MutableNode sheet = page.Append(repeated);
        Assert.Equal(0, page.Restyle());
        sheet.Remove();
        Assert.Equal(0, page.Restyle());
    }

    [Theory]
    [InlineData("p{color:red !important}")]
    [InlineData("p{color:blue}")]
    [InlineData("p{display:block}")]
    [InlineData("span{color:red}")]
    [InlineData("p{--a:2px}")]
    [InlineData("p{margin-inline-start:4px}")]
    public void ADeclarationThatSaysSomethingElseRestyles(string added)
    {
        var page = new Page("p{color:red}", Body);
        MutableNode sheet = page.Append(added);
        Assert.True(page.Restyle() > 0);
        sheet.Remove();
        Assert.True(page.Restyle() > 0);
    }

    // The sheet removed last repeats the first one; what stands between them decides whether that matters.
    [Theory]
    [InlineData("p{color:blue}")]
    [InlineData(".y{color:blue}")]
    [InlineData("p:first-child{color:blue}")]
    [InlineData(":is(p){color:blue}")]
    [InlineData("p{color:blue !important}")]
    [InlineData("p{border-color:blue}")]
    [InlineData("p{color:revert}")]
    [InlineData("p{color:var(--none, blue)}")]
    [InlineData("@media screen{p{color:blue}}")]
    public void ARemovedRepetitionWithAnotherValueBetween(string between)
    {
        var page = new Page("p{color:red;border-top-color:red}", Body);
        page.Append(between);
        page.Restyle();
        MutableNode last = page.Append("p{color:red;border-top-color:red}");
        page.Restyle();
        last.Remove();
        page.Restyle();
    }

    [Theory]
    [InlineData("@layer a, b; @layer a { p { color: red } } @layer b { p { color: revert-layer } }", "@layer b { p { color: red } }")]
    [InlineData("@layer a { p { color: red } } p { color: blue }", "@layer a { p { color: blue } }")]
    [InlineData("p { color: red !important } p { color: blue }", "p { color: blue !important }")]
    [InlineData("p { writing-mode: vertical-rl; margin-top: 1px }", "p { margin-inline-start: 1px }")]
    [InlineData("div { color: red }", "span { color: red }")]
    [InlineData("@layer { p { color: red } } @layer { p { color: blue } }", "@layer { p { color: red } }")]
    public void CascadeCornersAgreeWithFreshStyles(string css, string added)
    {
        var page = new Page(css, Body);
        MutableNode sheet = page.Append(added);
        page.Restyle();
        sheet.Remove();
        page.Restyle();
    }

    [Fact]
    public void ElementsBelowAChangedOneInheritAgain()
    {
        var page = new Page("p{color:red}span{margin-left:1em;border-top-color:currentcolor}", Body);
        MutableNode sheet = page.Append("body{color:blue;font-size:20px;--a:3px}.x{direction:rtl}");
        page.Restyle();
        sheet.Remove();
        page.Restyle();
    }

    // A large sheet for names the page does not show is not tried element by element; once a name arrives, its rules apply.
    [Fact]
    public void RulesForAbsentAncestorsApplyWhenTheNameArrives()
    {
        var css = new StringBuilder();
        for (int i = 0; i < 100; i++)
        {
            css.Append($".ghost{i} span{{color:blue}}#nowhere{i} p{{color:blue}}");
        }

        var page = new Page("p{color:red}", Body);
        page.Append(css.ToString());
        Assert.Equal(0, page.Restyle());
        MutableNode div = page.Doc.DocumentElement.LastChild.FirstChild;
        div.SetAttribute("class", "x ghost7");
        Assert.True(page.Restyle() > 0);
        div.SetAttribute("id", "nowhere3");
        Assert.True(page.Restyle() > 0);
    }
}
