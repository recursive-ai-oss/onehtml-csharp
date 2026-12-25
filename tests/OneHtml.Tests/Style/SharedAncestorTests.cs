using System.Text;
using System.Threading;
using RecursiveAI.OneHtml.Css;
using RecursiveAI.OneHtml.Dom;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Style;

/// <summary>Threads that style different parts of one document cascade the elements above their parts once between them.</summary>
public class SharedAncestorTests
{
    [Fact]
    public void The_root_and_body_are_cascaded_once()
    {
        const int Threads = 4;

        // A root that takes long enough to cascade for the threads to meet at it.
        var html = new StringBuilder("<!doctype html><style>:root {");
        for (int i = 0; i < 20000; i++)
        {
            html.Append("--v").Append(i).Append(": var(--v").Append(i + 1).Append(");");
        }

        html.Append("--v20000: 1px }</style>");
        for (int i = 0; i < Threads; i++)
        {
            html.Append("<p></p>");
        }

        Document doc = Document.Parse(html.ToString());
        DocumentStyles styles = DocumentStyles.Create(doc, null);
        Node first = doc.DocumentElement.QuerySelector("p");
        using var start = new Barrier(Threads);
        var computed = new int[Threads];
        var threads = new Thread[Threads];
        Node leaf = first;
        for (int i = 0; i < Threads; i++, leaf = leaf.NextSibling)
        {
            int at = i;
            Node mine = leaf;
            threads[i] = new Thread(() =>
            {
                RestyleWork.Computed = 0;
                start.SignalAndWait();
                styles.GetStyle(mine);
                computed[at] = RestyleWork.Computed;
            });
            threads[i].Start();
        }

        int sum = 0;
        for (int i = 0; i < Threads; i++)
        {
            threads[i].Join();
            sum += computed[i];
        }

        // html, body and one paragraph for each thread.
        Assert.Equal(2 + Threads, sum);
        Assert.Equal("1px", styles.GetStyle(first).GetPropertyValue("--v0"));
    }
}
