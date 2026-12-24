using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using RecursiveAI.OneHtml.Accessibility.Tree;
using RecursiveAI.OneHtml.Css;
using Xunit;

namespace RecursiveAI.OneHtml.Accessibility.Tests;

// Column and row spans make a table far larger than its markup.
public sealed class TableCostTests
{
    private static AccessibilityTree Build(string html)
    {
        Document doc = Document.Parse(html);
        return AccessibilityTree.Build(doc, DocumentStyles.Create(doc));
    }

    [Fact]
    public void Rows_of_wide_cells_that_span_all_rows_below_are_placed_quickly()
    {
        const int rows = 3000;
        var watch = Stopwatch.StartNew();
        AccessibilityTree tree = Build("<table>" + string.Concat(Enumerable.Repeat("<tr><td colspan=1000 rowspan=65534>x</td><th>a</th></tr>", rows)));
        TableEntry table = Assert.Single(tree.CreateNavigationLists().Tables);
        tree.CreateReadingView();

        // A second or two; a count kept for every column, gone over for every row, took many minutes.
        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(90), "took " + watch.Elapsed);
        Assert.Equal(rows, table.Rows);
        Assert.Equal((rows * 1000) + 1, table.Columns);
    }

    [Fact]
    public void Many_wide_headers_do_not_cost_a_list_for_every_column()
    {
        const int cells = 5000;
        AccessibilityTree tree = Build("<table><tr>" + string.Concat(Enumerable.Repeat("<th colspan=1000>a", cells))
            + "<tr>" + string.Concat(Enumerable.Repeat("<td>b", cells)));
        long before = GC.GetAllocatedBytesForCurrentThread();
        ReadingView view = tree.CreateReadingView();
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        // One entry for each column under each header took hundreds of megabytes.
        Assert.True(allocated < 64 << 20, "allocated " + allocated);
        Assert.Equal(cells, view.Items.Count(i => i.Text == "cell: column header a"));
    }

    [Fact]
    public void The_largest_column_index_there_is_does_not_overflow()
    {
        AccessibilityTree tree = Build("<table><tr><td aria-colindex=2147483647 colspan=2>a</td></tr></table>");
        Assert.Contains(tree.Nodes, n => n.Role == "cell");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void The_header_index_finds_what_a_list_for_every_place_finds(bool stopAtFirst)
    {
        var random = new Random(1);
        for (int round = 0; round < 3000; round++)
        {
            int places = random.Next(1, 40);
            var headers = new List<HeaderIndex.Header>();
            for (int i = random.Next(0, 80); i > 0; i--)
            {
                int start = random.Next(places);
                headers.Add(new HeaderIndex.Header(start, start + random.Next(1, random.Next(2) == 0 ? 3 : 30), random.Next(20)));
            }

            int most = random.Next(1, 8);
            var index = new HeaderIndex(headers, most, stopAtFirst);
            for (int query = 0; query < 20; query++)
            {
                int from = random.Next(places + 5), to = from + random.Next(1, 30), before = random.Next(22);
                var expected = new List<int>();
                for (int place = from; place < to; place++)
                {
                    for (int h = 0; h < headers.Count && expected.Count < most; h++)
                    {
                        if (headers[h].Start > place || headers[h].End <= place)
                        {
                            continue;
                        }

                        if (headers[h].Before >= before)
                        {
                            if (stopAtFirst)
                            {
                                break;
                            }
                        }
                        else if (!expected.Contains(h))
                        {
                            expected.Add(h);
                        }
                    }
                }

                var found = new List<int>();
                index.Find(from, to, before, found);
                Assert.Equal(expected, found);
            }
        }
    }
}
