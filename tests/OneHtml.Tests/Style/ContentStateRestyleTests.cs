using RecursiveAI.OneHtml.Css;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Style;

/// <summary>Pseudo-classes that read what an element holds are re-checked after inserts, removals, moves and text edits.</summary>
public class ContentStateRestyleTests
{
    private const string Page = @"<!DOCTYPE html><style>
form:invalid{color:red} fieldset:invalid{width:1px} :default{height:2px} :indeterminate{margin:3px} :valid{padding:1px}
:dir(rtl){text-align:right} textarea:placeholder-shown{opacity:.5} select:invalid{top:4px}</style>
<form id=f><fieldset id=fs><span id=s></span><input type=radio name=g id=r1><button id=b1>b</button></fieldset></form>
<div id=auto dir=auto><p id=p>abc</p></div><div id=out></div><textarea id=t placeholder=x></textarea>
<select id=sel required><option id=o value=''>choose</option></select>";

    [Theory]
    [InlineData("insert-invalid")]
    [InlineData("remove-invalid")]
    [InlineData("insert-radio")]
    [InlineData("insert-button")]
    [InlineData("move-button")]
    [InlineData("text-direction")]
    [InlineData("insert-direction")]
    [InlineData("textarea-text")]
    public void A_change_of_content_restyles_to_what_a_fresh_document_gets(string edit)
    {
        MutableDocument doc = MutableDocument.Parse(Page);
        if (edit == "remove-invalid")
        {
            doc.GetElementById("s").SetInnerHtml("<input required>");
        }

        _ = doc.Commit();
        WorkingSnapshot snap = doc.Snapshot();
        DocumentStyles styles = DocumentStyles.Create(snap.Document);
        styles.ComputeAll();

        switch (edit)
        {
            case "insert-invalid":
                doc.GetElementById("s").SetInnerHtml("<input required>");
                break;
            case "remove-invalid":
                doc.GetElementById("s").SetInnerHtml(string.Empty);
                break;
            case "insert-radio":
                doc.GetElementById("s").SetInnerHtml("<input type=radio name=g checked>");
                break;
            case "insert-button":
                doc.GetElementById("s").SetInnerHtml("<button>first</button>");
                break;
            case "move-button":
                doc.GetElementById("out").AppendChild(doc.GetElementById("b1"));
                break;
            case "text-direction":
                doc.GetElementById("p").SetInnerHtml("\u05D0\u05D1");
                break;
            case "insert-direction":
                doc.GetElementById("auto").InsertBefore(doc.CreateTextNode("\u05D0"), doc.GetElementById("p"));
                break;
            default:
                doc.GetElementById("t").AppendChild(doc.CreateTextNode("typed"));
                break;
        }

        DocumentCommit commit = doc.Commit();
        _ = commit.Snapshot;
        RestyleResult result = styles.Restyle(commit);
        DocumentStyles fresh = DocumentStyles.Create(commit.Snapshot.Document);
        foreach (Node e in commit.Snapshot.Document.Root.DescendantElements)
        {
            string? diff = result.Styles.GetStyle(e).FirstComputedDifference(fresh.GetStyle(e));
            Assert.True(diff is null, $"<{e.LocalName}> #{e.Index} differs in {diff}");
        }
    }
}
