using System;
using System.Collections.Generic;
using System.Linq;
using RecursiveAI.OneHtml.Css;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Style;

/// <summary>
/// A sheet changed by <c>InsertRule</c>, <c>DeleteRule</c> or <c>ReplaceRule</c>, or given again as it was, keeps what the cascade made
/// of the other rules: the styles equal freshly computed ones, and the work does not grow with the sheet.
/// </summary>
public class GatherSpliceTests
{
    private const string Body = "<body><div class='a r1' data-k><span class=a>in</span></div><p class='a b'>x</p><em class=b>y</em></body>";

    private static string Large(int count) =>
        string.Concat(Enumerable.Range(0, count).Select(i => $".r{i} > span:hover, #n{i}[data-k] {{ margin-left: {i % 7}px; color: #333 }}\n"));

    private sealed class Page
    {
        private readonly MutableDocument _document;
        private readonly MutableNode _style;

        public Page(Stylesheet sheet, string body = Body)
        {
            _document = MutableDocument.Parse("<!doctype html><style id=s></style>" + body);
            _style = _document.GetElementById("s");
            _style.OwnSheet = ElementSheet.FromSheet(sheet);
            Sheet = sheet;
            WorkingSnapshot snapshot = _document.Commit().Snapshot;
            Styles = DocumentStyles.Create(snapshot.Document, null, _document.CreateStyleSourceOptions(snapshot));
            Styles.ComputeAll();
        }

        public Stylesheet Sheet { get; private set; }

        public DocumentStyles Styles { get; private set; }

        public long Allocated { get; private set; }

        public DocumentCommit Commit { get; private set; } = null!;

        public RestyleResult Set(Stylesheet sheet)
        {
            Sheet = sheet;
            _style.OwnSheet = ElementSheet.FromSheet(sheet);
            Commit = _document.Commit();
            _ = Commit.Snapshot.Document;
            long before = GC.GetAllocatedBytesForCurrentThread();
            RestyleResult result = Styles.Restyle(Commit);
            Allocated = GC.GetAllocatedBytesForCurrentThread() - before;
            Styles = result.Styles;
            return result;
        }

        public void CheckAgainstFresh()
        {
            DocumentStyles fresh = DocumentStyles.Create(Commit.Snapshot.Document, null, _document.CreateStyleSourceOptions(Commit.Snapshot));
            foreach (Node node in Commit.Snapshot.Document.DocumentElement.QuerySelectorAll("*"))
            {
                Assert.Null(Styles.GetStyle(node).FirstComputedDifference(fresh.GetStyle(node)));
            }
        }

        public Node Query(string selector) => Commit.Snapshot.Document.DocumentElement.QuerySelector(selector);
    }

    [Theory]
    [InlineData("insert at the end")]
    [InlineData("insert at the start")]
    [InlineData("delete")]
    [InlineData("replace")]
    [InlineData("parsed again")]
    public void A_change_of_one_rule_does_not_cost_what_the_sheet_holds(string change)
    {
        const int Count = 4000;
        var page = new Page(Stylesheet.Parse(Large(Count)).InsertRule("x { }", Count));
        Stylesheet Changed(Stylesheet sheet, int i) => change switch
        {
            "insert at the end" => sheet.InsertRule(".a { padding-left: 1px }", sheet.CountRules()),
            "insert at the start" => sheet.InsertRule(".a { padding-left: 1px }", 0),
            "delete" => sheet.DeleteRule(Count / 2),
            "replace" => sheet.ReplaceRule($".r1 {{ padding-left: {i}px }}", Count / 2),
            _ => Stylesheet.Parse(sheet.Text),
        };

        var allocated = new List<long>();
        for (int i = 0; i < 8; i++)
        {
            RestyleResult result = page.Set(Changed(page.Sheet, i));
            allocated.Add(page.Allocated);
            if (change == "parsed again")
            {
                Assert.Empty(result.RestyledElements);
                Assert.Equal((0, 0), (page.Styles.Database.RulesParsed, page.Styles.Database.RulesIndexed));
            }
            else if (i > 0)
            {
                Assert.InRange(page.Styles.Database.RulesParsed + page.Styles.Database.RulesIndexed, 0, 3);
            }
        }

        page.CheckAgainstFresh();

        // The first change may build what later ones take over. A rule costs over a kilobyte when it is flattened again.
        long most = change == "parsed again" ? 100 : 200;
        Assert.All(allocated.Skip(1), bytes => Assert.InRange(bytes, 0, most * Count));
    }

    [Fact]
    public void Only_the_elements_a_changed_rule_reaches_are_listed()
    {
        var page = new Page(Stylesheet.Parse(".a { margin-left: 1px }\nem { padding-top: 1px }\n").InsertRule("x { }", 2));
        Assert.Empty(page.Set(page.Sheet.InsertRule(".nothing { margin-top: 2px }", 0)).RestyledElements);
        Assert.Empty(page.Set(Stylesheet.Parse(page.Sheet.Text)).RestyledElements);
        RestyleResult result = page.Set(page.Sheet.InsertRule("em { margin-top: 9px }", page.Sheet.CountRules()));
        Assert.Equal([page.Query("em").Index], result.RestyledElements);
        Assert.Equal([page.Query("em").Index], page.Set(page.Sheet.DeleteRule(page.Sheet.CountRules() - 1)).RestyledElements);
        page.CheckAgainstFresh();
    }

    [Fact]
    public void Rules_that_come_and_go_keep_their_place_in_the_cascade()
    {
        var random = new Random(212);
        Stylesheet sheet = Stylesheet.Parse(
            "@media screen { .a { margin-top: 1px } }\n.a { margin-left: 1px }\np { margin-left: 2px }\n.a:hover { color: red }\n@keyframes k { to { opacity: 0 } }\n");
        var page = new Page(sheet);
        string[] selectors = [".a", "p", ".b", "div span", ".a:not(.b)", ":is(.a, .b)", ".a::before"];
        string[] properties = ["margin-left", "margin-top", "color", "--v", "content"];
        for (int step = 0; step < 600; step++)
        {
            string value = properties[step % properties.Length] switch
            {
                "color" => $"rgb({step % 250}, 0, 0)",
                "content" => $"'{step}'",
                _ => $"{step}px",
            };
            string rule = $"{selectors[random.Next(selectors.Length)]} {{ {properties[step % properties.Length]}: {value}{(step % 11 == 0 ? " !important" : "")} }}";
            int count = sheet.CountRules();

            // Often at the same place, which uses up the room between two rules.
            int at = step % 3 == 0 ? Math.Min(3, count) : step % 5 == 0 ? 0 : random.Next(count + 1);
            sheet = (step % 7, count) switch
            {
                (6, > 4) => sheet.DeleteRule(random.Next(count)),
                (5, > 4) => sheet.ReplaceRule(rule, random.Next(count)),
                _ => sheet.InsertRule(rule, at),
            };

            // Several changes may come before one restyle.
            if (step % 4 != 1)
            {
                page.Set(sheet);
                if (step % 23 == 0)
                {
                    page.CheckAgainstFresh();
                }
            }
        }

        page.Set(sheet);
        page.CheckAgainstFresh();
    }

    [Fact]
    public void A_source_names_a_sheet_and_the_declaration_in_that_sheets_text()
    {
        var page = new Page(Stylesheet.Parse(".a { margin-left: 1px }\n").InsertRule(".b { margin-top: 2px }", 1));
        page.Set(page.Sheet.InsertRule("p { color: rgb(0, 128, 0); margin-bottom: 3px }", 0));
        page.Set(page.Sheet.InsertRule("em { margin-right: 4px }", 1));
        Assert.Equal(1, page.Styles.Database.RulesParsed);

        foreach ((string element, string property, string written) in new[]
        {
            ("p", "margin-left", "margin-left: 1px"), ("p", "margin-top", "margin-top: 2px"), ("p", "margin-bottom", "margin-bottom: 3px"),
            ("p", "color", "color: rgb(0, 128, 0)"), ("em", "margin-right", "margin-right: 4px"),
        })
        {
            DeclarationSource source = page.Styles.GetStyle(page.Query(element)).GetSource(property)!;
            CssRange range = source.Declaration.Range;
            Assert.StartsWith(written, source.Sheet!.Text[range.Start..range.End], StringComparison.Ordinal);
            Assert.Same(source.Sheet.Tree, source.Rule.Tree);
        }
    }

    [Fact]
    public void A_rule_with_a_selector_that_is_dropped_is_reported_as_in_a_fresh_read()
    {
        var page = new Page(Stylesheet.Parse(".a { margin-left: 1px }\n:-unknown-thing { color: red }\n").InsertRule(".b { margin-top: 2px }", 2));
        page.Set(page.Sheet.InsertRule(".b { color: red }", 0));
        Assert.Single(page.Styles.Database.Diagnostics);
        page.Set(page.Sheet.DeleteRule(2));
        Assert.Empty(page.Styles.Database.Diagnostics);
        page.CheckAgainstFresh();
    }
}
