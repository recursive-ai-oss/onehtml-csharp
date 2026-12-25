using System;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Mutation;

/// <summary>A node that was not in the document when the transaction began has nothing to be compared with at commit, so changing it records nothing.</summary>
public sealed class MutationTrackingCostTests
{
    [Fact]
    public void Changing_detached_nodes_copies_nothing_for_the_change_set()
    {
        MutableDocument d = MutableDocument.Create(Document.Parse("<body></body>"));
        var elements = new MutableNode[200];
        var texts = new MutableNode[200];
        for (int i = 0; i < elements.Length; i++)
        {
            elements[i] = d.CreateElement("div");
            elements[i].SetAttribute("class", "a");
            elements[i].SetAttribute("title", "t");
            texts[i] = d.CreateTextNode("a");
            elements[i].AppendChild(texts[i]);
        }

        d.Commit();
        int pass = 0;
        long bytes = AllocationProbe.Smallest(
            () =>
            {
                string value = (++pass & 1) == 0 ? "a" : "b";
                long before = GC.GetAllocatedBytesForCurrentThread();
                for (int i = 0; i < elements.Length; i++)
                {
                    elements[i].SetAttribute("class", value);
                    texts[i].SetData(value);
                }

                long used = GC.GetAllocatedBytesForCurrentThread() - before;
                d.Commit();
                return used;
            },
            passes: 20);
        Assert.Equal(0, bytes);
    }
}
