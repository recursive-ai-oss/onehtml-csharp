using System;
using System.Linq;
using System.Threading;
using RecursiveAI.OneHtml.Css;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Css;

// An overflowing stack ends the test process, so a failure here is a crashed run rather than a failed assertion.
public sealed class DeepValueStackTests
{
    [Fact]
    public void Repeat_nested_thousands_deep_is_checked_on_a_small_stack()
    {
        const int Depth = 5_000;
        string text = string.Concat(Enumerable.Repeat("repeat(2, ", Depth)) + "1px" + new string(')', Depth);
        ComponentValueList value = CssTree.ParseComponentValueList(text, new CssParseOptions { MaxNestingDepth = Depth }).Values;
        ComponentValueList flat = CssTree.ParseComponentValueList("repeat(2, 1px)").Values;

        Exception? failure = null;
        var thread = new Thread(() => failure = Record.Exception(() =>
            Assert.Equal(DeclarationSupport.IsSupported("grid-lanes", flat), DeclarationSupport.IsSupported("grid-lanes", value))), 128 * 1024);
        thread.Start();
        thread.Join();
        Assert.Null(failure);
    }
}
