using System;
using System.Linq;
using RecursiveAI.OneHtml.Css;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Style;

/// <summary>Finding what added and removed rules match walks the page once, for elements and for their pseudo-elements alike.</summary>
public class RuleReachWorkTests
{
    private static readonly string[] Sheets =
    [
        ".a { color: red } .b::before { content: 'x'; color: red }",
        ".b, .c::after { margin-top: 3px } .c::after { content: 'y' }",
        "div .a, div > .b::after { content: 'z'; padding-left: 2px }",
        "p::before, #n1 { content: 'p'; color: blue }",
        "[data-x] { color: green } [data-x]::before { content: 'd'; color: lime }",
        ".none, .nobody .a::before { content: 'n' }",
        "section .c, .a:has(.b)::before { content: 'h'; margin-left: 1px }",
        ".a::before { content: 'x'; color: red }",
    ];

    private static string Page(int copies) =>
        "<!doctype html><html><head><style>p::after { content: '.' } .z { color: teal }</style></head><body>"
        + string.Concat(Enumerable.Range(0, copies).Select(i =>
            $"<div class=a><p class=b id=n{i}>t</p><span class='c a' data-x>s</span></div><section><p class=c><b class=b>u</b></p></section>"))
        + "</body></html>";

    private static DocumentStyles Restyle(MutableDocument doc, DocumentStyles styles)
    {
        DocumentCommit commit = doc.Commit();
        RestyleResult result = styles.Restyle(commit);
        Assert.False(result.FullRecompute);
        DocumentStyles fresh = DocumentStyles.Create(commit.Snapshot.Document, null, doc.CreateStyleSourceOptions(commit.Snapshot));
        foreach (Node e in DocumentStyles.AllElements(commit.Snapshot.Document))
        {
            Assert.Null(result.Styles.GetStyle(e).FirstComputedDifference(fresh.GetStyle(e)));
            foreach (PseudoElementKind kind in new[] { PseudoElementKind.Before, PseudoElementKind.After })
            {
                ComputedStyle? kept = result.Styles.GetPseudoStyle(e, kind), made = fresh.GetPseudoStyle(e, kind);
                Assert.Equal(made is null, kept is null);
                Assert.Null(made is null ? null : kept!.FirstComputedDifference(made));
            }
        }

        return result.Styles;
    }

    private static (MutableDocument Doc, DocumentStyles Styles) Start(int copies)
    {
        MutableDocument doc = MutableDocument.Parse(Page(copies));
        DocumentStyles styles = DocumentStyles.Create(doc.Snapshot().Document);
        styles.ComputeAll();
        foreach (Node e in DocumentStyles.AllElements(styles.Document))
        {
            styles.GetPseudoStyle(e, PseudoElementKind.Before);
            styles.GetPseudoStyle(e, PseudoElementKind.After);
        }

        return (doc, styles);
    }

    private static MutableNode AddSheet(MutableDocument doc, string css)
    {
        MutableNode style = doc.CreateElement("style");
        style.AppendChild(doc.CreateTextNode(css));
        doc.DocumentElement.FirstChild.AppendChild(style);
        return style;
    }

    [Fact]
    public void A_sheet_that_came_or_went_is_looked_for_in_one_walk()
    {
        (MutableDocument doc, DocumentStyles styles) = Start(100);
        int elements = DocumentStyles.AllElements(styles.Document).Count();
        MutableNode sheet = AddSheet(doc, Sheets[0] + Sheets[1]);
        styles = Restyle(doc, styles);
        Assert.InRange(styles.LookedForRules, 1, elements + 2);

        sheet.Remove();
        styles = Restyle(doc, styles);
        Assert.InRange(styles.LookedForRules, 1, elements + 2);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public void Elements_and_pseudo_elements_are_as_computed_afresh(int seed)
    {
        var random = new Random(seed);
        (MutableDocument doc, DocumentStyles styles) = Start(4);
        var added = new System.Collections.Generic.List<MutableNode>();
        for (int step = 0; step < 60; step++)
        {
            int what = random.Next(5);
            if (what < 2 || added.Count == 0)
            {
                added.Add(AddSheet(doc, Sheets[random.Next(Sheets.Length)] + (random.Next(2) == 0 ? Sheets[random.Next(Sheets.Length)] : "")));
            }
            else if (what < 4)
            {
                int at = random.Next(added.Count);
                added[at].Remove();
                added.RemoveAt(at);
            }
            else
            {
                // A sheet moved behind the others: its rules are both removed and added.
                doc.DocumentElement.FirstChild.AppendChild(added[0]);
            }

            if (random.Next(3) == 0)
            {
                MutableNode body = doc.DocumentElement.LastChild;
                body.FirstChild.SetAttribute("class", random.Next(2) == 0 ? "b" : "a c");
            }

            styles = Restyle(doc, styles);
        }
    }
}
