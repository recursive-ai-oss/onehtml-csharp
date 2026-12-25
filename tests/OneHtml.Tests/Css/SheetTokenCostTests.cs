using System;
using System.Linq;
using RecursiveAI.OneHtml.Css;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Css;

/// <summary>Parsing one large sheet after another takes no new working array for the tokens of each length.</summary>
[Collection(SerialRun.Name)]
public class SheetTokenCostTests
{
    // One token for every four characters, in a rule that never opens: next to no tree.
    private static string Sheet(int tokens) => string.Concat(Enumerable.Repeat("aaaaaaa ", tokens / 2));

    [Fact]
    public void ASheetAfterALongerOneCostsItsOwnTokens()
    {
        const int tokens = 90_000;
        string longer = Sheet(4 * tokens), sheet = Sheet(tokens);
        // The first parse of the shorter sheet is what counts: its length has not been asked of the pool before.
        Stylesheet.Parse(longer);
        long before = GC.GetAllocatedBytesForCurrentThread();
        Stylesheet.Parse(sheet);
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        // 16 bytes a token and 4 to pair its brackets, and the rest: a second array for the tokens would be 4 MB more.
        Assert.True(allocated < (20 * tokens) + 1_500_000, $"{allocated} bytes for {tokens} tokens");
    }

    // Minified, spaced with a ";" after every declaration, and with statements: the node table is made at its size each time.
    [Theory]
    [InlineData("a{b:c;d:e}")]
    [InlineData("a {\n  b: c;\n  d: e;\n}\n")]
    [InlineData("@import 'x';@media print{a{b:c}}")]
    public void TheNodesOfALargeSheetAreNotCopiedToGrowOrToShrink(string rules)
    {
        string sheet = string.Concat(Enumerable.Repeat(rules, 20_000));
        CssTree tree = CssTree.ParseStylesheet(sheet);
        Assert.InRange(tree.Items.Length - tree.ItemCount, 0, tree.ItemCount / 8);
    }
}
