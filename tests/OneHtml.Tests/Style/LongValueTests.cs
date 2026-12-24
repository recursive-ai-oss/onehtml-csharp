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
}
