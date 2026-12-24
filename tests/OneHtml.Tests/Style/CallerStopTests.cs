using System;
using System.Linq;
using System.Text;
using System.Threading;
using RecursiveAI.OneHtml.Css;
using RecursiveAI.OneHtml.Selectors;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Style;

/// <summary>A caller's deadline on the cascade: it stops inside an element's work, and what was computed by then stays right.</summary>
public sealed class CallerStopTests
{
    [Fact]
    public void A_cancelled_walk_stops_and_the_styles_stay_usable()
    {
        // Few elements, each a long time: rules whose :nth-child(of) numbers a long list, over and over.
        var css = new StringBuilder("<!DOCTYPE html><style>");
        for (int i = 0; i < 600; i++)
        {
            css.Append("a:nth-child(2n+").Append(i).Append(" of .c){--r").Append(i % 7).Append(':').Append(i).Append('}');
        }

        Document doc = Document.Parse(css.Append("</style>").Append(string.Concat(Enumerable.Repeat("<a class=c></a>", 600))).ToString());
        DocumentStyles styles = DocumentStyles.Create(doc);
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();
        Assert.ThrowsAny<OperationCanceledException>(() => styles.ComputeAll(cancelled.Token));

        // What ComputeAll does for one element, with the token already set: no race between a timer and the work.
        using (CallerStop.Use(cancelled.Token))
        {
            Assert.ThrowsAny<OperationCanceledException>(() => styles.GetStyle(doc.Root.DescendantElements.Last()));
        }

        styles.ComputeAll();
        DocumentStyles fresh = DocumentStyles.Create(doc);
        foreach (Node e in doc.Root.DescendantElements)
        {
            for (int i = 0; i < 7; i++)
            {
                Assert.Equal(fresh.GetStyle(e).GetPropertyValue("--r" + i), styles.GetStyle(e).GetPropertyValue("--r" + i));
            }
        }
    }
}
