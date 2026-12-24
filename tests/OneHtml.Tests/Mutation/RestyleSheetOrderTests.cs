using System.Linq;
using RecursiveAI.OneHtml.Css;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Mutation;

/// <summary>After a restyle the list of sheets, the values and the declarations they come from are those of freshly computed styles.</summary>
public class RestyleSheetOrderTests
{
    private static MutableNode Find(MutableDocument d, string id) => MutableDocumentTests.Find(d, id);

    private static string Sheets(DocumentStyles s) => string.Join("|", s.Sheets.Select(x => x.Url + (x.Owner.IsNull ? "-" : x.Owner.LocalName) + x.Sheet.Text));

    private static string Source(ComputedStyle s, string property) =>
        s.GetSource(property) is { } d ? d.SelectorText + " " + d.Declaration.Raw.ToString() : "";

    private static (DocumentStyles Styles, RestyleResult Result) Step(MutableDocument d, DocumentStyles styles)
    {
        DocumentCommit commit = d.Commit();
        Assert.False(commit.IsEmpty);
        RestyleResult result = styles.Restyle(commit);
        DocumentStyles full = DocumentStyles.Create(commit.Snapshot.Document, null, d.CreateStyleSourceOptions(commit.Snapshot));
        Assert.Equal(Sheets(full), Sheets(result.Styles));
        foreach (Node e in full.Document.Root.DescendantElements)
        {
            Assert.Null(result.Styles.GetStyle(e).FirstComputedDifference(full.GetStyle(e)));
            foreach (string p in new[] { "color", "--c" })
            {
                Assert.Equal(Source(full.GetStyle(e), p), Source(result.Styles.GetStyle(e), p));
            }
        }

        return (result.Styles, result);
    }

    private static (MutableDocument Document, DocumentStyles Styles) Load(string html)
    {
        MutableDocument d = MutableDocument.Parse("<!doctype html>" + html);
        WorkingSnapshot snapshot = d.Commit().Snapshot;
        DocumentStyles styles = DocumentStyles.Create(snapshot.Document, null, d.CreateStyleSourceOptions(snapshot));
        styles.ComputeAll();
        return (d, styles);
    }

    [Theory]
    [InlineData("after")]
    [InlineData("inside")]
    [InlineData("back")]
    public void A_wrapper_of_a_style_sheet_that_moves_reorders_the_sheets(string how)
    {
        (MutableDocument d, DocumentStyles styles) = Load("<body><div id=w><style>p{color:red}</style></div><div id=x><style>p{color:blue}</style></div><p>t</p></body>");
        MutableNode w = Find(d, "w"), x = Find(d, "x"), body = w.Parent;
        w.Remove();
        if (how == "after")
        {
            body.AppendChild(w);
        }
        else if (how == "inside")
        {
            x.AppendChild(w);
        }
        else
        {
            body.InsertBefore(w, Find(d, "x").NextSibling);
        }

        Step(d, styles);
    }

    [Fact]
    public void A_shadow_host_that_moves_past_a_sheet_takes_its_sheets_along()
    {
        (MutableDocument d, DocumentStyles styles) = Load(
            "<body><div id=w><div id=h><template shadowrootmode=open><style>p{color:green}</style><p>s</p></template></div></div>" +
            "<style>p{color:red}</style><p>t</p></body>");
        MutableNode w = Find(d, "w"), body = w.Parent;
        w.Remove();
        body.AppendChild(w);
        Step(d, styles);
    }

    [Fact]
    public void A_shadow_host_with_adopted_sheets_that_moves_past_a_sheet_reorders_the_list()
    {
        (MutableDocument d, DocumentStyles styles) = Load(
            "<body><div id=h><template shadowrootmode=open><p>s</p></template></div><style>p{color:red}</style><p>t</p></body>");
        MutableNode h = Find(d, "h"), body = h.Parent;
        MutableNode root = h.ShadowRoot;
        root.AdoptedStyleSheets = [ConstructedStyleSheet.Create("p{color:green}")];
        (styles, _) = Step(d, styles);
        h.Remove();
        body.AppendChild(h);
        Step(d, styles);
    }

    [Fact]
    public void Another_declaration_with_the_same_value_is_named_without_the_elements_being_reported()
    {
        (MutableDocument d, DocumentStyles styles) = Load(
            "<head><style>div{color:red;--c:1}</style><style id=late>#a{color:red;--c:1}</style></head><body><div id=a><p><span>t</span></p></div></body>");
        Find(d, "late").Remove();
        (_, RestyleResult result) = Step(d, styles);
        Assert.Empty(result.RestyledElements);
        Assert.Empty(result.Styles.ChangedElements);
    }

    [Theory]
    [InlineData("end")]
    [InlineData("middle")]
    public void A_later_sheet_that_restates_a_value_is_named(string where)
    {
        (MutableDocument d, DocumentStyles styles) = Load(
            "<head><style id=base>body{color:red}div{--c:1}</style><style id=next>p{margin:0}</style></head><body><div><p><span>t</span></p></div></body>");
        MutableNode late = d.CreateElement("style");
        late.AppendChild(d.CreateTextNode("body{color:red}div{--c:1}"));
        MutableNode next = Find(d, "next"), head = next.Parent;
        if (where == "end")
        {
            head.AppendChild(late);
        }
        else
        {
            head.InsertBefore(late, next);
        }

        (_, RestyleResult result) = Step(d, styles);
        Assert.DoesNotContain(result.RestyledElements, i => result.Styles.Document.GetNode(i).LocalName is "body" or "div" or "p" or "span");
    }
}
