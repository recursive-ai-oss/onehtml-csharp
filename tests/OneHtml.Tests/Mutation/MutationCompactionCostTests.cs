using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Mutation;

/// <summary>Compacting the value store walks every node, so it must be rare when there are many nodes, however small their values are.</summary>
public sealed class MutationCompactionCostTests
{
    [Fact]
    public void Replacing_values_among_many_nodes_compacts_in_proportion_to_their_number()
    {
        MutableDocument d = MutableDocument.Create(Document.Parse("<body></body>"));
        const int Nodes = 20_000;
        for (int i = 0; i < Nodes; i++)
        {
            d.CreateTextNode("");
        }

        MutableNode text = d.CreateTextNode("");
        const int Writes = 100_000;
        // Two values in turn: writing the value a node already has stores nothing.
        string[] values = ["abcdefgh", "ABCDEFGH"];
        for (int i = 0; i < Writes; i++)
        {
            text.SetData(values[i & 1]);
        }

        // Nodes walked per character written stays below a small constant.
        Assert.True((long)d.PoolCompactions * Nodes <= 2L * Writes * values[0].Length, $"{d.PoolCompactions} compactions");
        Assert.Equal(values[1], text.TextContent);
    }
}
