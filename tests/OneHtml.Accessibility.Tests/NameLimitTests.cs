using System.Linq;
using RecursiveAI.OneHtml.Accessibility.Tree;
using RecursiveAI.OneHtml.Css;
using Xunit;

namespace RecursiveAI.OneHtml.Accessibility.Tests;

// Many elements can be named from the same content, so the names of a tree together are bounded, not only each of them.
public sealed class NameLimitTests
{
    private static string Repeat(string s, int n) => string.Concat(Enumerable.Repeat(s, n));

    private static AccessibilityTree Build(string html, AccessibilityOptions? options = null)
    {
        Document doc = Document.Parse(html);
        return AccessibilityTree.Build(doc, DocumentStyles.Create(doc), options: options);
    }

    private static long Total(AccessibilityTree tree) => tree.Nodes.Where(n => n.DomNode.IsElement).Sum(n => (long)n.Name.Value.Length + n.Description.Value.Length);

    [Theory]
    [InlineData("aria-labelledby")]
    [InlineData("aria-describedby")]
    public void The_names_of_a_tree_have_a_total_and_a_shorter_one_may_still_fit(string attribute)
    {
        string page = "<div id=t>" + new string('x', 65_000) + "</div>" + Repeat("<button " + attribute + "=t></button>", 600) + "<button>last</button>";
        AccessibilityTree tree = Build(page);

        Assert.True(tree.LimitReached);
        Assert.Contains(tree.Diagnostics, d => d.Kind == AxDiagnosticKind.LimitExceeded);
        Assert.InRange(Total(tree), (32 << 20) - 65536, 32 << 20);
        Assert.Equal("last", tree.Nodes.Last(n => n.Role == "button").Name.Value);
    }

    [Theory]
    [InlineData(3, 600, 200_000)]
    [InlineData(6000, 3000, 0)]
    public void A_lazy_tree_stops_at_the_same_names_as_an_eager_one(int targetElements, int buttons, int text)
    {
        string page = "<div id=t>" + Repeat("<i>x</i>", targetElements) + new string('y', text) + "</div>" + Repeat("<button aria-labelledby=t></button>", buttons);
        AccessibilityTree eager = Build(page, new AccessibilityOptions { LazyBuildThreshold = int.MaxValue });
        AccessibilityTree lazy = Build(page, new AccessibilityOptions { LazyBuildThreshold = 0 });
        foreach ((AxNode e, AxNode l) in eager.Nodes.Zip(lazy.Nodes).Reverse())
        {
            Assert.Equal(e.Name.Value, l.Name.Value);
        }

        Assert.True(eager.LimitReached);
        Assert.True(lazy.LimitReached);
    }

    [Fact]
    public void A_work_limit_that_is_set_is_used_as_it_is_and_the_default_grows_with_the_document()
    {
        Assert.Equal(4_194_304, new AccessibilityOptions().MaxNameWork);
        Assert.Equal(4_194_304, new AccessibilityOptions().NameWorkLimit(1000));
        Assert.Equal(16_000_000, new AccessibilityOptions().NameWorkLimit(1_000_000));
        Assert.Equal(4_194_304, new AccessibilityOptions { MaxNameWork = 4_194_304 }.NameWorkLimit(1_000_000));
        Assert.Equal(100, new AccessibilityOptions { MaxNameWork = 100 }.WithFacts(null).NameWorkLimit(1_000_000));

        string page = Repeat("<button>b</button>", 100);
        Assert.True(Build(page, new AccessibilityOptions { MaxNameWork = 50 }).LimitReached);
        Assert.False(Build(page).LimitReached);
    }
}
