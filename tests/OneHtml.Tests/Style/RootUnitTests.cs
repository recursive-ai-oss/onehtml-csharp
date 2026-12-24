using System;
using RecursiveAI.OneHtml.Css;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Style;

/// <summary>
/// CSS Values 4 section 6.1.1: the root-relative units are the root element's computed font and line metrics, on the root element too, except in its
/// font-size (and, for <c>rlh</c>, its line-height), which read the initial values. Without font metrics ex, cap, ch and ic are 0.5, 0.7, 0.5 and 1 em.
/// </summary>
public class RootUnitTests
{
    private static string Root(string declarations, string property)
    {
        Document doc = Document.Parse("<!doctype html><style>html{" + declarations + "}</style>");
        return DocumentStyles.Create(doc).GetStyle(doc.DocumentElement!).GetComputedValue(property);
    }

    [Theory]
    [InlineData("padding-top:1rem", "padding-top", "10px")]
    [InlineData("margin-top:calc(1rem + 1rem)", "margin-top", "20px")]
    [InlineData("padding-top:2rex", "padding-top", "10px")]
    [InlineData("padding-top:10rcap", "padding-top", "70px")]
    [InlineData("padding-top:2rch", "padding-top", "10px")]
    [InlineData("padding-top:2ric", "padding-top", "20px")]
    [InlineData("padding-top:calc(1rex + 1rex)", "padding-top", "10px")]
    [InlineData("padding-top:1rlh", "padding-top", "12px")]
    [InlineData("line-height:1.5rem", "line-height", "15px")]
    [InlineData("line-height:calc(1rem + .5rem)", "line-height", "15px")]
    [InlineData("line-height:1.5rem;padding-top:2rlh", "padding-top", "30px")]
    [InlineData("line-height:2rlh", "line-height", "38.4px")]
    [InlineData("--x:2rem;padding-top:var(--x)", "padding-top", "20px")]
    [InlineData("--x:1rem;padding-top:calc(var(--x) + var(--x))", "padding-top", "20px")]
    public void Root_units_on_the_root_element_read_its_own_font(string declarations, string property, string expected) =>
        Assert.Equal(expected, Root("font-size:62.5%;" + declarations, property));

    [Theory]
    [InlineData("font-size:2rem", "32px")]
    [InlineData("font-size:2rlh", "38.4px")]
    [InlineData("font-size:calc(1rem + 1rem)", "32px")]
    public void The_root_font_size_reads_the_initial_values(string declarations, string expected) =>
        Assert.Equal(expected, Root(declarations, "font-size"));

    [Fact]
    public void Other_elements_and_queries_are_as_before()
    {
        Document doc = Document.Parse(
            "<!doctype html><style>html{font-size:10px;line-height:1.5rem;container-type:inline-size}"
            + "@property --l{syntax:'<length>';inherits:false;initial-value:0px}"
            + "div{font-size:30px;padding-top:2rem;--l:1rem}"
            // A media query reads the initial 16px; a container query reads the root element it asks, whose font is 10px.
            + "@media (min-width:80rem){div{margin-top:1px}}@media (min-width:81rem){div{margin-top:2px}}"
            + "@container (min-width:100rem){div{margin-left:1px}}@container (min-width:129rem){div{margin-left:2px}}</style><div id=t></div>");
        DocumentStyles styles = DocumentStyles.Create(
            doc, StyleContext.Default.WithContainerSizes(ContainerSizes.Create([new(doc.DocumentElement!, new ContainerSize(1280, 720))])));
        ComputedStyle div = styles.GetStyle(doc.GetElementById("t"));

        Assert.Equal("15px", div.GetComputedValue("line-height"));
        Assert.Equal("20px", div.GetComputedValue("padding-top"));
        Assert.Equal("10px", div.GetComputedValue("--l"));
        Assert.Equal("1px", div.GetComputedValue("margin-top"));
        Assert.Equal("1px", div.GetComputedValue("margin-left"));
    }

    [Fact]
    public void A_change_of_the_root_font_size_reaches_restyled_and_live_styles()
    {
        MutableDocument d = MutableDocument.Parse(
            "<!doctype html><html id=r><style>html{font-size:10px;line-height:1.5rem;padding-top:1rem}html.big{font-size:20px}"
            + "body{font-size:16px}p{font-size:12px;padding-top:calc(1rem + 1rem);margin-top:1rlh}</style><p id=t>x</p>");
        var first = d.Snapshot();
        LiveDocumentStyles live = LiveDocumentStyles.Create(DocumentStyles.Create(first.Document));
        Check(live.GetStyle, first.Document, "10px", "15px", "20px");

        Mutation.MutableDocumentTests.Find(d, "r").SetAttribute("class", "big");
        var commit = d.Commit();
        RestyleResult restyled = live.ToSnapshot().Restyle(commit);
        Check(restyled.Styles.GetStyle, commit.Snapshot.Document, "20px", "30px", "40px");
        Check(LiveDocumentStyles.Rebase(live, restyled, first, commit.Snapshot).Styles.GetStyle, commit.Snapshot.Document, "20px", "30px", "40px");
    }

    private static void Check(Func<Node, ComputedStyle> styles, Document doc, string root, string line, string twice)
    {
        ComputedStyle html = styles(doc.DocumentElement!);
        ComputedStyle p = styles(doc.GetElementById("t"));
        Assert.Equal(root, html.GetComputedValue("padding-top"));
        Assert.Equal(line, html.GetComputedValue("line-height"));
        Assert.Equal(line, p.GetComputedValue("line-height"));
        Assert.Equal(line, p.GetComputedValue("margin-top"));
        Assert.Equal(twice, p.GetComputedValue("padding-top"));
    }
}
