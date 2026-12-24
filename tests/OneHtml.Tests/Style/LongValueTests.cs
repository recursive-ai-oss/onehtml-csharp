using System;
using System.Linq;
using RecursiveAI.OneHtml.Css;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Style;

/// <summary>A long value that many elements share is written out once, not once per element.</summary>
public class LongValueTests
{
    [Theory]
    [InlineData("background", "url(a),", "url(a)")]
    [InlineData("animation", "a 1s,", "a 1s")]
    [InlineData("width", "1px + 1em + ", "1px")]
    public void Every_element_reads_a_long_shared_value_without_writing_it_again(string property, string unit, string last)
    {
        string value = string.Concat(Enumerable.Repeat(unit, 2000)) + last;
        if (property == "width")
        {
            value = "calc(" + value + ")";
        }

        Document d = Document.Parse("<style>b{" + property + ":" + value + "}</style>" + string.Concat(Enumerable.Repeat("<b></b>", 200)));
        DocumentStyles s = DocumentStyles.Create(d);
        Node[] all = d.DocumentElement.QuerySelectorAll("b").ToArray();
        string first = s.GetStyle(all[0]).GetComputedValue(property);
        foreach (Node b in all)
        {
            s.GetStyle(b);
        }

        long before = GC.GetAllocatedBytesForCurrentThread();
        foreach (Node b in all)
        {
            Assert.Same(first, s.GetStyle(b).GetComputedValue(property));
        }

        Assert.InRange(GC.GetAllocatedBytesForCurrentThread() - before, 0, 1_000_000);
    }

    [Fact(Timeout = 60_000)]
    public async System.Threading.Tasks.Task A_long_declaration_of_a_registered_property_is_not_read_again_for_each_element()
    {
        await System.Threading.Tasks.Task.Run(
            () =>
            {
                string value = string.Concat(Enumerable.Repeat("1px,", 100_000)) + "1px";
                string css = "<style>@property --p{syntax:'<length>#';inherits:false;initial-value:1px}b{--p:" + value + "}</style>";
                Document d = Document.Parse(css + string.Concat(Enumerable.Repeat("<b></b>", 40_000)));
                DocumentStyles s = DocumentStyles.Create(d);
                foreach (Node b in d.DocumentElement.QuerySelectorAll("b"))
                {
                    s.GetStyle(b);
                }
            },
            TestContext.Current.CancellationToken);
    }

    [Fact]
    public void Rem_deep_in_a_tree_reads_the_root_font_size()
    {
        Document d = Document.Parse("<style>html{font-size:20px}b{font-size:2rem}</style>" + string.Concat(Enumerable.Repeat("<div>", 4000)) + "<b></b>");
        DocumentStyles s = DocumentStyles.Create(d);
        Assert.Equal("40px", s.GetStyle(d.DocumentElement.QuerySelectorAll("b").First()).GetComputedValue("font-size"));
    }
}
