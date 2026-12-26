using RecursiveAI.OneHtml.Css;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Style;

/// <summary>The sheet of a <c>style</c> element is its child text content (HTML, "update a style block").</summary>
public class StyleElementTextTests
{
    [Theory]
    [InlineData("")]
    [InlineData("p { color: red }")]
    public void Text_inside_an_element_in_a_style_element_is_not_part_of_the_sheet(string before)
    {
        MutableDocument document = MutableDocument.Parse("<!doctype html><style id=s></style><p id=p>x</p>");
        MutableNode style = document.GetElementById("s");
        if (before.Length > 0)
        {
            style.AppendChild(document.CreateTextNode(before));
        }

        MutableNode inside = document.CreateElement("b");
        inside.AppendChild(document.CreateTextNode("l"));
        style.AppendChild(inside);
        style.AppendChild(document.CreateTextNode("p { text-indent: 9px }"));

        WorkingSnapshot first = document.Commit().Snapshot;
        DocumentStyles styles = DocumentStyles.Create(first.Document);
        Assert.Equal("9px", Indent(styles, first));

        inside.Remove();
        DocumentCommit commit = document.Commit();
        Assert.Equal("9px", Indent(styles.Restyle(commit).Styles, commit.Snapshot));

        string Indent(DocumentStyles of, WorkingSnapshot snapshot) => of.GetStyle(snapshot.ToNode(document.GetElementById("p"))).GetComputedValue("text-indent");
    }
}
