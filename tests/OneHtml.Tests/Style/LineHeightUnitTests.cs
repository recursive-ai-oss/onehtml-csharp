using RecursiveAI.OneHtml.Css;
using RecursiveAI.OneHtml.Dom;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Style;

/// <summary>
/// <c>lh</c> and <c>rlh</c> (CSS Values 4 section 6.1.1) and the computed <c>line-height</c>. The expected values are Chrome 156's, except where a line height
/// is <c>normal</c>: its height is the font's, and 1.2 times the font size stands for it here.
/// </summary>
public class LineHeightUnitTests
{
    private const string Root = "<style>html{font-size:10px;line-height:3}</style>";

    [Theory]
    [InlineData("<div id=t style=font-size:10px;line-height:30px;letter-spacing:2lh>", "letter-spacing", "60px")]
    [InlineData("<div id=t style=font-size:10px;line-height:3;letter-spacing:2lh>", "letter-spacing", "60px")]
    [InlineData("<div id=t style=font-size:10px;line-height:3;letter-spacing:1lh>", "letter-spacing", "30px")]
    [InlineData("<div id=t style=font-size:10px;line-height:250%;letter-spacing:2lh>", "letter-spacing", "50px")]
    [InlineData("<div id=t style=font-size:10px;line-height:2em;letter-spacing:1lh>", "letter-spacing", "20px")]
    [InlineData("<div id=t style=\"font-size:10px;line-height:calc(150% + 1px);letter-spacing:1lh\">", "letter-spacing", "16px")]
    [InlineData("<div id=t style=\"font-size:10px;line-height:calc(1 + 1);letter-spacing:1lh\">", "letter-spacing", "20px")]
    [InlineData("<div style=font-size:10px;line-height:30px><div id=t style=font-size:2lh;line-height:2>", "font-size", "60px")]
    [InlineData("<div style=font-size:10px;line-height:30px><div id=t style=font-size:2lh;line-height:2;letter-spacing:1lh>", "letter-spacing", "120px")]
    [InlineData("<div style=font-size:10px;line-height:30px><div id=t style=font-size:20px;line-height:2lh>", "line-height", "60px")]
    [InlineData("<div style=font-size:10px;line-height:3><div id=t style=\"font-size:20px;line-height:calc(1lh + 1em)\">", "line-height", "50px")]
    [InlineData("<div style=font-size:10px;line-height:3><div id=t style=font-size:20px;letter-spacing:1lh>", "letter-spacing", "60px")]
    [InlineData("<div style=font-size:10px;line-height:2em><div id=t style=font-size:40px;letter-spacing:1lh>", "letter-spacing", "20px")]
    [InlineData("<div style=font-size:10px;line-height:3;letter-spacing:1lh><div id=t style=font-size:40px;line-height:5>", "letter-spacing", "30px")]
    [InlineData("<div id=t style=\"font-size:10px;line-height:30px;margin-top:calc(1lh + 1px)\">", "margin-top", "31px")]
    [InlineData("<div id=t style=--a:2lh;font-size:10px;line-height:30px;letter-spacing:var(--a)>", "letter-spacing", "60px")]
    [InlineData("<style>@property --a{syntax:'<length>';inherits:true;initial-value:0px}</style><div style=font-size:10px;line-height:30px;--a:2lh><div id=t style=font-size:40px;letter-spacing:var(--a)>", "letter-spacing", "60px")]
    [InlineData("<style>@property --a{syntax:'<length>';inherits:true;initial-value:0px}</style><div style=font-size:10px;line-height:30px><div id=t style=line-height:2;--a:2lh;font-size:20px;letter-spacing:var(--a)>", "letter-spacing", "80px")]
    [InlineData(Root + "<div id=t style=font-size:40px;line-height:2;letter-spacing:2rlh>", "letter-spacing", "60px")]
    [InlineData(Root + "<div id=t style=font-size:1rlh;line-height:2>", "font-size", "30px")]
    [InlineData("<style>html{font-size:2lh;line-height:3}</style><div id=t>", "font-size", "38.4px")]
    [InlineData("<style>html{font-size:20px;line-height:2rlh}</style><div id=t>", "line-height", "38.4px")]
    [InlineData("<div id=t style=font-size:100px;letter-spacing:1lh>", "letter-spacing", "120px")]
    [InlineData("<div id=t style=font-size:10px;line-height:0;letter-spacing:1lh>", "letter-spacing", "0px")]
    public void Lh_is_the_computed_line_height(string html, string property, string expected)
    {
        DocumentStyles s = CascadeTests.Styles(html);
        Assert.Equal(expected, s.GetStyle(s.Document.GetElementById("t")).GetComputedValue(property));
    }

    [Theory]
    [InlineData("normal", "normal")]
    [InlineData("1.5", "15px")]
    [InlineData("150%", "15px")]
    [InlineData("2em", "20px")]
    [InlineData("20px", "20px")]
    [InlineData("calc(150% + 1px)", "16px")]
    [InlineData("calc(1em + 2px)", "12px")]
    [InlineData("calc(1.5)", "15px")]
    [InlineData("calc(1 + .5)", "15px")]
    [InlineData("min(2em, 100%)", "10px")]
    [InlineData("calc(100% - 100px)", "0px")]
    public void The_computed_line_height_is_a_length(string declared, string expected)
    {
        DocumentStyles s = CascadeTests.Styles("<div id=t style=\"font-size:10px;line-height:" + declared + "\">");
        Assert.Equal(expected, s.GetStyle(s.Document.GetElementById("t")).GetComputedValue("line-height"));
    }

    [Fact]
    public void A_long_chain_of_lh_line_heights_does_not_recurse()
    {
        DocumentStyles s = CascadeTests.Styles("<style>b{line-height:1lh}</style>" + string.Concat(System.Linq.Enumerable.Repeat("<b>", 500)) + "<i id=t style=letter-spacing:1lh>");
        Assert.Equal("19.2px", s.GetStyle(s.Document.GetElementById("t")).GetComputedValue("letter-spacing"));
    }

    [Fact]
    public void A_change_of_line_height_reaches_what_reads_it()
    {
        MutableDocument d = MutableDocument.Parse("<!doctype html><style>p{letter-spacing:2lh;word-spacing:1rlh}b{font-size:1lh}</style><div id=o style=line-height:30px><p id=t><b id=b>");
        DocumentCommit first = d.Commit();
        var options = new StyleSourceOptions();
        DocumentStyles styles = DocumentStyles.Create(first.Snapshot.Document, null, d.CreateStyleSourceOptions(first.Snapshot, options));
        styles.ComputeAll();
        foreach ((string id, string property, string expected) in new[] { ("o", "line-height:50px", "100px"), ("html", "line-height:40px", "100px") })
        {
            MutableNode target = id == "html" ? d.DocumentElement : d.GetElementById(id);
            target.SetAttribute("style", property);
            DocumentCommit commit = d.Commit();
            styles = styles.Restyle(commit).Styles;
            DocumentStyles fresh = DocumentStyles.Create(commit.Snapshot.Document, null, d.CreateStyleSourceOptions(commit.Snapshot, options));
            Node t = commit.Snapshot.Document.GetElementById("t");
            Assert.Equal(expected, styles.GetStyle(t).GetComputedValue("letter-spacing"));
            foreach (Node e in commit.Snapshot.Document.Root.DescendantElements)
            {
                Assert.Null(styles.GetStyle(e).FirstComputedDifference(fresh.GetStyle(e)));
            }
        }

        Assert.Equal("40px", styles.GetStyle(styles.Document.GetElementById("t")).GetComputedValue("word-spacing"));
    }

    [Theory]
    [InlineData("border-spacing:inherit", true)]
    [InlineData("-webkit-border-horizontal-spacing:inherit;-webkit-border-vertical-spacing:inherit", true)]
    [InlineData("-webkit-border-horizontal-spacing:inherit", false)]
    [InlineData("border-spacing:2px", false)]
    [InlineData("color:red", false)]
    public void Border_spacing_is_explicitly_inherited_when_both_halves_are(string declaration, bool expected)
    {
        DocumentStyles s = CascadeTests.Styles("<div style=\"border-spacing:2px 3px\"><div id=t style=\"" + declaration + "\">");
        Assert.Equal(expected, s.GetStyle(s.Document.GetElementById("t")).IsExplicitInherit("border-spacing"));
    }
}
