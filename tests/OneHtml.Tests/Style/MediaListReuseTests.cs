using System.Collections.Concurrent;
using System.Linq;
using System.Threading.Tasks;
using RecursiveAI.OneHtml.Css;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Style;

public class MediaListReuseTests
{
    private static ComponentValueList[] Preludes(string css) => Stylesheet.Parse(css).Rules.Select(r => r.Prelude).ToArray();

    [Fact]
    public void TheSameValuesOfATreeGiveTheSameList()
    {
        ComponentValueList[] p = Preludes("@media screen and (min-width: 40em) {} @media print {} @media screen and (min-width: 40em) {}");
        MediaQueryList first = MediaQueryList.Parse(p[0]);

        Assert.Same(first, MediaQueryList.Parse(p[0]));
        Assert.Same(first, MediaQueryList.Parse(p[0].Trimmed()));
        Assert.Equal("screen and (min-width: 40em)", first.ToCss());
        Assert.Equal("print", MediaQueryList.Parse(p[1]).ToCss());
        Assert.Equal(first.ToCss(), MediaQueryList.Parse(p[2]).ToCss());
    }

    [Fact]
    public void ARememberedListIsNotParsedAgain()
    {
        ComponentValueList prelude = Preludes("@media screen and (min-width: 40em), print {}")[0];
        MediaQueryList.Parse(prelude);

        long before = System.GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 100; i++)
        {
            MediaQueryList.Parse(prelude);
        }

        Assert.Equal(0, System.GC.GetAllocatedBytesForCurrentThread() - before);
    }

    [Fact]
    public void ConcurrentFirstCallsAgree()
    {
        ComponentValueList prelude = Preludes("@media (orientation: portrait) {}")[0];
        var seen = new ConcurrentBag<MediaQueryList>();
        Parallel.For(0, 64, _ => seen.Add(MediaQueryList.Parse(prelude)));

        Assert.Single(seen.Distinct());
    }
}
