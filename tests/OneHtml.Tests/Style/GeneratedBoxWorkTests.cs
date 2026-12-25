using System.Collections.Generic;
using System.Linq;
using System.Text;
using RecursiveAI.OneHtml.Css;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Style;

/// <summary>An element that no rule declaring <c>content</c> can reach costs <c>HasGeneratedContent</c> no selector matching.</summary>
public class GeneratedBoxWorkTests
{
    private const string Reset = "*, ::before, ::after { box-sizing: border-box; --x: 0 } li::before { color: red }";

    [Theory]
    [InlineData("<!DOCTYPE html>")]
    [InlineData("")]
    public void Only_elements_a_content_rule_can_reach_are_matched(string doctype)
    {
        Document doc = Document.Parse(doctype + "<style>" + Reset + " .note::after{content:'a'} #Top::after{content:'b'} q::after{content:'c'} [data-tip]::after{all:inherit}"
            + " p.quiet::after{content:none}</style><body>" + Body());
        List<Node> elements = Enumerable.Range(0, doc.NodeCount).Select(doc.GetNode).Where(n => n.IsElement).ToList();
        DocumentStyles styles = DocumentStyles.Create(doc);
        DocumentStyles whole = DocumentStyles.Create(doc);
        LiveDocumentStyles live = LiveDocumentStyles.Create(DocumentStyles.Create(doc));
        styles.ComputeAll();

        RestyleWork.PseudoMatched = 0;
        List<bool> answers = elements.Select(e => styles.HasGeneratedContent(e, PseudoElementKind.After)).ToList();
        // .note, #Top, q, [data-tip] and p.quiet: one of each in a block, and nothing else.
        Assert.Equal(5 * 40, RestyleWork.PseudoMatched);

        Assert.Equal(elements.Select(e => whole.GetPseudoStyle(e, PseudoElementKind.After)?.Content is { IsNone: false, IsNormal: false }), answers);
        Assert.Equal(answers, elements.Select(e => live.HasGeneratedContent(e, PseudoElementKind.After)));
        Assert.Contains(true, answers);
    }

    private static string Body()
    {
        var html = new StringBuilder();
        for (int i = 0; i < 40; i++)
        {
            html.Append("<div><span class=note>x</span><span id=Top>x</span><q>x</q><b data-tip>x</b><p class=quiet>x</p><p>x</p><ul><li>x</ul></div>");
        }

        return html.ToString();
    }
}
