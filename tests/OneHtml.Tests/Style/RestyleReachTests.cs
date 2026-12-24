using System.Linq;
using RecursiveAI.OneHtml.Css;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Style;

/// <summary>How many elements a restyle looks at on a large page with shadow trees: as many as the change can reach, not as many as there are.</summary>
public class RestyleReachTests
{
    private const int Fillers = 500;
    private const int Hosts = 10;

    private sealed class Page
    {
        public readonly MutableDocument Doc = MutableDocument.Parse(
            "<!DOCTYPE html><html><head><style>.filler { color: black } x-c::part(t) { color: gray } .on x-c::part(t) { color: navy }</style></head><body>"
            + string.Concat(Enumerable.Repeat("<div class=filler><p>filler</p></div>", Fillers))
            + string.Concat(Enumerable.Repeat(
                "<x-c><template shadowrootmode=open><style>:host { display: block } :host(.hot) p { margin-top: 3px } ::slotted(.s) { color: teal }</style>"
                + "<p part=t>p</p><slot></slot></template><span class=s>s</span></x-c>", Hosts))
            + "</body></html>");

        private DocumentStyles _styles;

        public Page()
        {
            _styles = DocumentStyles.Create(Doc.Snapshot().Document);
            _styles.ComputeAll();
        }

        public MutableNode Body => Doc.DocumentElement.LastChild;

        public RestyleResult Restyle()
        {
            DocumentCommit commit = Doc.Commit();
            RestyleResult result = _styles.Restyle(commit);
            Assert.False(result.FullRecompute);
            DocumentStyles fresh = DocumentStyles.Create(commit.Snapshot.Document, null, Doc.CreateStyleSourceOptions(commit.Snapshot));
            foreach (Node e in DocumentStyles.AllElements(commit.Snapshot.Document))
            {
                Assert.Null(result.Styles.GetStyle(e).FirstComputedDifference(fresh.GetStyle(e)));
            }

            _styles = result.Styles;
            return result;
        }
    }

    // Hosts, the elements slotted into them and the parts inside them.
    private const int ScopedElements = Hosts * 3;

    [Fact]
    public void ANewComponentLooksAtItsOwnTreeForItsRules()
    {
        var page = new Page();
        MutableNode host = page.Doc.CreateElement("x-new");
        page.Body.AppendChild(host);
        MutableNode root = host.AttachShadow(new ShadowRootInit(ShadowRootMode.Open));
        root.AdoptedStyleSheets = [ConstructedStyleSheet.Create(".n { color: red } :host { margin-top: 1px }")];
        MutableNode p = page.Doc.CreateElement("p");
        p.SetAttribute("class", "n");
        root.AppendChild(p);

        DocumentStyles styles = page.Restyle().Styles;

        // The host and the one element of its tree.
        Assert.InRange(styles.LookedForRules, 1, 2);
        Assert.InRange(styles.LookedForScopedRules, 1, ScopedElements + 1);
        Assert.InRange(styles.LookedForFlatParents, 0, 4 * Hosts);
    }

    [Theory]
    [InlineData("data-z", "1")]
    [InlineData("class", "zz")]
    public void AnAttributeChangeDoesNoWorkForEveryElement(string name, string value)
    {
        var page = new Page();
        page.Body.FirstChild.SetAttribute(name, value);

        DocumentStyles styles = page.Restyle().Styles;

        Assert.Equal(0, styles.LookedForRules);
        Assert.InRange(styles.LookedForScopedRules, 0, ScopedElements);
        Assert.InRange(styles.LookedForFlatParents, 0, 4 * Hosts);
    }

    [Fact]
    public void ScopedRulesStillFollowHostsSlottedElementsAndParts()
    {
        var page = new Page();
        MutableNode host = page.Body.LastChild;
        page.Body.SetAttribute("class", "on");
        Assert.NotEmpty(page.Restyle().RestyledElements);
        host.SetAttribute("class", "hot");
        Assert.NotEmpty(page.Restyle().RestyledElements);
        host.FirstChild.SetAttribute("class", "t");
        Assert.NotEmpty(page.Restyle().RestyledElements);
        host.FirstChild.SetAttribute("slot", "nowhere");
        Assert.NotEmpty(page.Restyle().RestyledElements);
    }
}
