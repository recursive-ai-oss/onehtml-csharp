using System.Globalization;
using System.Linq;
using System.Text;
using RecursiveAI.OneHtml.Css;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Selectors;

/// <summary>
/// What a large rule bucket is split into is kept with the list, so only the rule index's own lists may be split: the lists the
/// cascade and a state change gather candidates into are filled again, with other selectors and often just as many.
/// </summary>
public class AncestorSplitReuseTests
{
    private const int Rules = 150;

    private static string Repeat(string rule)
    {
        var b = new StringBuilder();
        for (int i = 0; i < Rules; i++)
        {
            b.Append(rule.Replace("#", i.ToString(CultureInfo.InvariantCulture), System.StringComparison.Ordinal));
        }

        return b.ToString();
    }

    [Fact]
    public void HostRulesOfOneShadowTreeAreNotLeftOutForWhatAnotherRequired()
    {
        // The first host's rules all require a class that no element has; the second's require nothing.
        Document document = Document.Parse(
            "<!DOCTYPE html><body><div id=a><template shadowrootmode=open><style>" + Repeat(".none :host{margin-left:#px}") + "</style></template></div>"
            + "<div id=b><template shadowrootmode=open><style>" + Repeat(":host{margin-left:#px}") + "</style></template></div>");

        // A limit on matching work has a bucket split the first time it is tried.
        DocumentStyles styles = DocumentStyles.Create(document, null, new StyleSourceOptions { MaxMatchSteps = 1_000_000 });
        styles.ComputeAll();

        Assert.Equal("0px", styles.GetStyle(document.Root.QuerySelector("#a")).GetComputedValue("margin-left"));
        Assert.Equal((Rules - 1).ToString(CultureInfo.InvariantCulture) + "px", styles.GetStyle(document.Root.QuerySelector("#b")).GetComputedValue("margin-left"));
    }

    [Fact]
    public void AStateChangeTriesEveryCandidateOfEachElement()
    {
        // A state inside a selector list with a combinator is found by trying every element against such rules. The spans come first
        // and their rules all require a class that no element has; the em's rules require nothing above it.
        var mutable = MutableDocument.Parse(
            "<!DOCTYPE html><style>" + Repeat(".none span:not(.x:hover q){color:red}") + Repeat("em:not(.x:hover em){color:green}") + "</style>"
            + "<div class=x>" + string.Concat(Enumerable.Repeat("<span>s</span>", 40)) + "<em>e</em></div>");
        WorkingSnapshot snapshot = mutable.Commit().Snapshot;
        DocumentStyles styles = DocumentStyles.Create(snapshot.Document, null, mutable.CreateStyleSourceOptions(snapshot, new StyleSourceOptions()));
        LiveDocumentStyles live = LiveDocumentStyles.Create(styles);
        Node em = snapshot.Document.Root.QuerySelector("em");
        Assert.Equal("rgb(0, 128, 0)", live.GetStyle(em).GetComputedValue("color"));

        live.ApplyState(ElementStateChange.Hover(snapshot.Document.Root.QuerySelector("span")));

        Assert.Equal("rgb(0, 0, 0)", live.GetStyle(em).GetComputedValue("color"));
    }
}
