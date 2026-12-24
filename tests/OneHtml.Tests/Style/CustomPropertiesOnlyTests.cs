using System.Linq;
using System.Text;
using RecursiveAI.OneHtml.Css;
using RecursiveAI.OneHtml.Dom;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Style;

/// <summary><see cref="RestyleResult.CustomPropertiesOnly"/>: the restyled elements whose other properties all stayed.</summary>
public class CustomPropertiesOnlyTests
{
    private static (MutableDocument Doc, DocumentStyles Styles) Page(string html)
    {
        var doc = MutableDocument.Parse(html);
        WorkingSnapshot snapshot = doc.Commit().Snapshot;
        DocumentStyles styles = DocumentStyles.Create(snapshot.Document, null, doc.CreateStyleSourceOptions(snapshot, new StyleSourceOptions()));
        styles.ComputeAll();
        return (doc, styles);
    }

    private static string[] Ids(RestyleResult result) =>
        [.. result.CustomPropertiesOnly.Select(i => result.Styles.Document.GetNode(i).GetAttribute("id")).OfType<string>().Order(System.StringComparer.Ordinal)];

    [Fact]
    public void A_root_variable_few_elements_use_lists_all_the_others()
    {
        var rules = new StringBuilder(":root{--v0:black;--v1:green}[data-mode=dark]{--v0:white}");
        var body = new StringBuilder();
        for (int i = 0; i < 40; i++)
        {
            rules.Append(".c").Append(i).Append(" a span{color:var(--v").Append(i % 2).Append(");margin:").Append(i % 5).Append("px}");
            body.Append("<div class='c").Append(i).Append("'><a href=#>item <span>x</span></a><svg width=8 height=8><path d='M0 0h8v8z'/></svg><button>go</button></div>");
        }

        (MutableDocument doc, DocumentStyles styles) = Page("<!doctype html><html data-mode=light><head><style>" + rules + "</style></head><body>" + body);
        doc.DocumentElement.SetAttribute("data-mode", "dark");
        RestyleResult result = styles.Restyle(doc.Commit());

        // Every element but the 20 spans that show --v0.
        Assert.Equal(result.RestyledElements.Count - 20, result.CustomPropertiesOnly.Count);
        Assert.True(result.CustomPropertiesOnly.Count > 200);
        Assert.Contains(result.Styles.Document.DocumentElement.Index, result.CustomPropertiesOnly);
        Assert.Equal(result.CustomPropertiesOnly.Order(), result.CustomPropertiesOnly);
        Assert.Subset(result.RestyledElements.ToHashSet(), result.CustomPropertiesOnly.ToHashSet());
    }

    [Theory]
    [InlineData("#t{color:var(--v)}")]
    [InlineData("#t{margin:var(--m) 3px}")]
    [InlineData("#t{border:1px solid var(--v)}")]
    [InlineData("#t{font-size:var(--m)}")]
    [InlineData("#t{--a:var(--v);color:var(--a)}")]
    [InlineData("#t{color:var(--none,var(--v))}")]
    [InlineData("#t{color:var(--v);border-top:solid currentcolor}")]
    [InlineData("#t{font-size:var(--m);width:2em}")]
    [InlineData("#t{width:var(--none,var(--m))}")]
    [InlineData("#t{text-indent:var(--m)}")]
    [InlineData("#t{writing-mode:var(--w,horizontal-tb)}")]
    [InlineData("#t{color:var(--gone,inherit);letter-spacing:var(--l)}")]
    public void An_element_that_shows_the_variable_is_not_listed_and_nor_is_what_inherits_from_it(string rule)
    {
        (MutableDocument doc, DocumentStyles styles) = Page("<!doctype html><html id=root><head><style>:root{--v:black;--m:10px}"
            + "[data-mode=b]{--v:red;--m:30px;--w:vertical-rl;--l:2px}" + rule + "</style></head>"
            + "<body id=body><div id=t><i id=child style='width:3em'>x</i></div><p id=beside>y</p>");
        doc.DocumentElement.SetAttribute("data-mode", "b");
        RestyleResult result = styles.Restyle(doc.Commit());

        Assert.Equal(["beside", "body", "root"], Ids(result));
    }

    [Fact]
    public void A_change_of_something_else_lists_nothing()
    {
        (MutableDocument doc, DocumentStyles styles) = Page("<!doctype html><style>:root{--v:1}.on{color:red}</style><body><div><p>x</p></div>");
        doc.DocumentElement.LastChild.SetAttribute("class", "on");
        RestyleResult result = styles.Restyle(doc.Commit());

        Assert.NotEmpty(result.RestyledElements);
        Assert.Empty(result.CustomPropertiesOnly);
    }

    [Fact]
    public void A_new_element_is_not_listed()
    {
        (MutableDocument doc, DocumentStyles styles) = Page("<!doctype html><html><style>:root{--v:1}[data-mode]{--v:2}</style><body id=body><p id=old>x</p>");
        MutableNode added = doc.CreateElement("div");
        added.SetAttribute("id", "added");
        doc.DocumentElement.LastChild.AppendChild(added);
        doc.DocumentElement.SetAttribute("data-mode", "b");
        RestyleResult result = styles.Restyle(doc.Commit());

        Assert.Equal(["body", "old"], Ids(result));
    }

    [Fact]
    public void Sheets_gathered_again_list_nothing()
    {
        (MutableDocument doc, DocumentStyles styles) = Page("<!doctype html><style>:root{--v:1}</style><body><p>x</p>");
        doc.DocumentElement.FirstChild.FirstChild.SetTextContent(":root{--v:2}");
        RestyleResult result = styles.Restyle(doc.Commit());

        Assert.NotEmpty(result.RestyledElements);
        Assert.Empty(result.CustomPropertiesOnly);
    }
}
