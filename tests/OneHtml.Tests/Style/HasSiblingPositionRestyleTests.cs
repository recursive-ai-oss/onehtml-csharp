using System.Linq;
using RecursiveAI.OneHtml.Css;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Style;

/// <summary>
/// An element that comes or goes before the anchor of <c>:has(+ …)</c> or <c>:has(~ …)</c> moves the position of a later sibling,
/// although it is neither below nor after the anchor.
/// </summary>
public class HasSiblingPositionRestyleTests
{
    [Theory]
    [InlineData(":has(+ :only-of-type)")]
    [InlineData(":has(+ b:first-of-type)")]
    [InlineData(":has(~ :only-of-type)")]
    [InlineData(":has(~ b:first-of-type)")]
    [InlineData(":has(+ :not(b:first-of-type))")]
    [InlineData(":has(+ b > i, ~ :is(:only-of-type))")]
    public void A_sibling_inserted_or_removed_before_the_anchor_equals_fresh_styles(string has)
    {
        MutableDocument m = MutableDocument.Parse("<head><style>p" + has + "{color:red}</style></head><body id=body><i></i><em></em><p>anchor</p><b>next</b>");
        WorkingSnapshot first = m.Commit().Snapshot;
        DocumentStyles styles = DocumentStyles.Create(first.Document, null, m.CreateStyleSourceOptions(first));
        styles.ComputeAll();
        MutableNode body = m.GetElementById("body");
        MutableNode far = m.CreateElement("b");

        body.InsertBefore(far, body.FirstChild);
        Check();
        far.Remove();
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
