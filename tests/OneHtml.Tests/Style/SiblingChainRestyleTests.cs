using System.Linq;
using RecursiveAI.OneHtml.Css;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Style;

/// <summary>
/// A sibling combinator after an element that reads its own place (<c>a + b + c</c>, <c>:first-child + p</c>) reaches further from
/// an inserted or removed element than its neighbours.
/// </summary>
public class SiblingChainRestyleTests
{
    [Theory]
    [InlineData("body :first-child + *", "<i></i><b></b>", "s", 0)]
    [InlineData("i + b + em", "<i></i><b></b><em></em>", "s", 1)]
    [InlineData(":is(i + b) + em", "<i></i><b></b><em></em>", "s", 1)]
    [InlineData("u:first-of-type + b", "<i></i><em></em><u></u><b></b>", "u", 0)]
    [InlineData("u:last-of-type + b", "<u></u><b></b><em></em><s></s>", "u", 4)]
    [InlineData("u:only-of-type + b", "<u></u><b></b><em></em><s></s>", "u", 4)]
    [InlineData("u:last-of-type ~ b", "<u></u><i></i><b></b><em></em><s></s>", "u", 5)]
    [InlineData(":not(u:last-of-type) + b", "<u></u><b></b><em></em><s></s>", "u", 4)]
    public void An_element_inserted_or_removed_away_from_the_subject_equals_fresh_styles(string selector, string content, string tag, int at)
    {
        MutableDocument m = MutableDocument.Parse("<head><style>" + selector + "{color:red}</style></head><body id=body>" + content);
        WorkingSnapshot first = m.Commit().Snapshot;
        DocumentStyles styles = DocumentStyles.Create(first.Document, null, m.CreateStyleSourceOptions(first));
        styles.ComputeAll();
        MutableNode body = m.GetElementById("body");
        MutableNode added = m.CreateElement(tag);
        MutableNode reference = body.FirstChild;
        for (int i = 0; i < at; i++)
        {
            reference = reference.NextSibling;
        }

        body.InsertBefore(added, reference);
        Check();
        added.Remove();
        Check();

        void Check()
        {
            styles = styles.Restyle(m.Commit()).Styles;
            DocumentStyles fresh = DocumentStyles.Create(styles.Document, styles.Context, m.CreateStyleSourceOptions(m.Commit().Snapshot));
            Assert.Equal(Colors(fresh), Colors(styles));
        }

        static string Colors(DocumentStyles s) =>
            string.Join(' ', s.Document.DocumentElement.DescendantElements.Select(e => e.LocalName + "=" + s.GetStyle(e).GetComputedValue("color")));
    }
}
