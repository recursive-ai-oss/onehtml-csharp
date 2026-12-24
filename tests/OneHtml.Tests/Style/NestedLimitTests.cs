using System;
using System.Linq;
using System.Text;
using RecursiveAI.OneHtml.Css;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Style;

/// <summary><see cref="StyleSourceOptions.MaxNestedSelectorLength"/>.</summary>
public sealed class NestedLimitTests
{
    private static bool Over(DocumentStyles styles) =>
        styles.Diagnostics.Count(d => d.Kind == StyleDiagnosticKind.LimitExceeded && d.Message.Contains("MaxNestedSelectorLength", StringComparison.Ordinal)) == 1;

    [Theory]
    [InlineData("list")]
    [InlineData("compound")]
    [InlineData("ampersands")]
    [InlineData("runs")]
    public void A_small_sheet_cannot_name_gigabytes_of_selectors(string shape)
    {
        string list = string.Join(",", Enumerable.Range(0, 4000).Select(i => "x" + i));
        string css = shape switch
        {
            "list" => list + "{" + string.Concat(Enumerable.Repeat("& y{color:red}", 4000)) + "}",
            "compound" => string.Concat(Enumerable.Range(0, 7000).Select(i => ".c" + i)) + "{" + string.Concat(Enumerable.Repeat("& y{color:red}", 4000)) + "}",
            "ampersands" => "." + new string('a', 30000) + "{" + new string('&', 34000) + "{color:red}}",
            _ => list + "{" + string.Concat(Enumerable.Repeat("@media all{color:red}", 4000)) + "}",
        };
        Document doc = Document.Parse("<!DOCTYPE html><style>" + css + "p{color:blue}</style><p>");

        long before = GC.GetAllocatedBytesForCurrentThread();
        DocumentStyles styles = DocumentStyles.Create(doc);
        Assert.Equal("rgb(0, 0, 255)", styles.GetStyle(doc.DocumentElement.QuerySelector("p")).GetComputedValue("color"));
        Assert.InRange(GC.GetAllocatedBytesForCurrentThread() - before, 0, 1L << 30);
        Assert.Equal(shape != "ampersands", Over(styles));
    }

    [Fact]
    public void A_large_nested_sheet_keeps_every_rule()
    {
        var css = new StringBuilder();
        int blocks = 0;
        while (css.Length < 2_000_000)
        {
            int i = blocks++;
            css.Append($".card-{i} h1, .card-{i} h2, .card-{i} h3, .card-{i} h4, .card-{i} h5, .card-{i} h6 {{ color: red; &:hover {{ color: blue }} & > * {{ margin: 0 }} ")
                .Append("@media (min-width: 1px) { padding: 1px; & .title { gap: 2px; &::after { content: '' } } } & .icon { &:focus { color: green } } }\n");
        }

        Document doc = Document.Parse("<!DOCTYPE html><style>" + css + ".last { & p { color: lime } }</style><div class=last><p>");
        DocumentStyles styles = DocumentStyles.Create(doc);
        Assert.DoesNotContain(styles.Diagnostics, d => d.Kind == StyleDiagnosticKind.LimitExceeded);
        Assert.Equal("rgb(0, 255, 0)", styles.GetStyle(doc.DocumentElement.QuerySelector("p")).GetComputedValue("color"));
    }

    // Sheets come and go around the limit: what a restyle and the live styles of it keep is what a fresh cascade keeps.
    [Fact]
    public void Restyle_leaves_out_the_same_rules_as_a_fresh_cascade()
    {
        static string Sheet(int k) =>
            string.Join(",", Enumerable.Range(0, 200).Select(i => "#a" + i)) + ",div{" + string.Concat(Enumerable.Range(0, 3 + k).Select(j => $"& .n{k}-{j}{{color:rgb({k}, {j}, 0)}}")) + "}";

        var random = new Random(3);
        var options = new StyleSourceOptions { MaxNestedSelectorLength = 6000 };
        string body = string.Concat(Enumerable.Range(0, 6).SelectMany(k => Enumerable.Range(0, 9).Select(j => $"<div><p class=n{k}-{j}>t</p></div>")));
        var d = MutableDocument.Parse("<!DOCTYPE html><head><style>" + Sheet(0) + "</style></head><body>" + body);
        WorkingSnapshot snap = d.Commit().Snapshot;
        DocumentStyles styles = DocumentStyles.Create(snap.Document, null, d.CreateStyleSourceOptions(snap, options));
        styles.ComputeAll();
        LiveDocumentStyles live = LiveDocumentStyles.Create(styles);
        int over = 0;
        for (int step = 0; step < 60; step++)
        {
            MutableNode head = d.DocumentElement.FirstChild;
            int count = 0;
            for (MutableNode c = head.FirstChild; !c.IsNull; c = c.NextSibling)
            {
                count++;
            }

            if (count > 0 && (count > 5 || random.Next(2) == 0))
            {
                (random.Next(2) == 0 ? head.FirstChild : head.LastChild).Remove();
            }
            else
            {
                MutableNode style = d.CreateElement("style");
                style.AppendChild(d.CreateTextNode(Sheet(random.Next(6))));
                if (random.Next(2) == 0 || head.FirstChild.IsNull)
                {
                    head.AppendChild(style);
                }
                else
                {
                    head.InsertBefore(style, head.FirstChild);
                }
            }

            DocumentCommit commit = d.Commit();
            WorkingSnapshot before = snap;
            snap = commit.Snapshot;
            RestyleResult result = styles.Restyle(commit);
            styles = result.Styles;
            live = LiveDocumentStyles.Rebase(live, result, before, snap).Styles;

            DocumentStyles fresh = DocumentStyles.Create(snap.Document, null, d.CreateStyleSourceOptions(snap, options));
            Assert.Equal(fresh.RuleCount, styles.RuleCount);
            Assert.Equal(Over(fresh), Over(styles));
            over += Over(fresh) ? 1 : 0;
            foreach (Node p in snap.Document.DocumentElement.QuerySelectorAll("p"))
            {
                string expected = fresh.GetStyle(p).GetComputedValue("color");
                Assert.Equal(expected, styles.GetStyle(p).GetComputedValue("color"));
                Assert.Equal(expected, live.GetStyle(p).GetComputedValue("color"));
            }
        }

        Assert.InRange(over, 5, 55);
    }
}
