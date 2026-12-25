using System;
using RecursiveAI.OneHtml.Css;
using RecursiveAI.OneHtml.Selectors;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Css;

/// <summary>A page's style sheets hold tens of thousands of selectors: reading one allocates what stays of it and little else.</summary>
public class SheetGarbageTests
{
    [Fact]
    public void A_selector_costs_the_bytes_it_keeps()
    {
        ComponentValueList selector = CssTree.ParseComponentValueList(".a .b > .c ~ .d + .e .f, .g .h .i:hover, ul > li.j a.k").Values;
        SelectorList.Parse(selector);
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 1000; i++)
        {
            SelectorList.Parse(selector);
        }

        long each = (GC.GetAllocatedBytesForCurrentThread() - before) / 1000;
        Assert.True(each < 5200, each + " bytes");
    }
}
