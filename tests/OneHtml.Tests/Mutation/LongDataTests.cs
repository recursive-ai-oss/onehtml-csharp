using System;
using System.Runtime.CompilerServices;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Mutation;

/// <summary>The text of a long node is one string while a caller holds it and the text is the same.</summary>
public class LongDataTests
{
    private static readonly string Css = string.Concat(System.Linq.Enumerable.Repeat(".a{color:red}", 200));

    [Fact]
    public void TheSameTextReadAgainIsTheSameString()
    {
        MutableDocument d = MutableDocument.Parse("<style>" + Css + "</style><p>x");
        MutableNode style = d.Root.QuerySelector("style");
        string first = style.TextContent;
        d.Root.QuerySelector("p").SetAttribute("class", "a");
        Assert.Same(first, style.TextContent);
        Assert.Same(first, style.FirstChild.Data);

        style.FirstChild.SetData(Css + ".b{}");
        Assert.Equal(Css + ".b{}", style.TextContent);
        style.FirstChild.SetData(Css.Replace("red", "tan", StringComparison.Ordinal));
        Assert.Equal(Css.Replace("red", "tan", StringComparison.Ordinal), style.TextContent);
        Assert.Equal(Css, first);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference Read(MutableDocument d) => new(d.Root.QuerySelector("style").TextContent);

    [Fact]
    public void TheDocumentDoesNotKeepTheString()
    {
        MutableDocument d = MutableDocument.Parse("<style>" + Css + "</style>");
        WeakReference read = Read(d);
        GC.Collect();
        Assert.False(read.IsAlive);
        GC.KeepAlive(d);
    }
}
