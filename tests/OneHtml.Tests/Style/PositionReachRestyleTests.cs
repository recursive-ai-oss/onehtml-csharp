using System.Linq;
using RecursiveAI.OneHtml.Css;
using RecursiveAI.OneHtml.Editing;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Style;

/// <summary>
/// An element added or removed restyles those beside and below it only where a selector that reads positions answers otherwise for them.
/// </summary>
public class PositionReachRestyleTests
{
    // Sheets that read positions on both sides of a list and below it.
    private const string Positional = "li:first-child span{color:red} li:nth-last-child(3) span{color:green} .a ~ .b i{color:blue} div + p b{color:red} "
        + "div:nth-child(2n) em{color:red} :not(:last-child) > u{color:red}";

    private static string Page()
    {
        string items = string.Concat(Enumerable.Repeat("<li><span>s</span><i>i</i></li>", 40));
        return "<!DOCTYPE html><html><head><meta charset=utf-8><style>" + Positional + "</style></head><body><ul>" + items + "</ul></body></html>";
    }

    [Theory]
    [InlineData("head", "style")]
    [InlineData("head", "script")]
    [InlineData("body", "div")]
    [InlineData("body", "style")]
    public void AnElementThatChangesNoMatchLeavesTheOthersAlone(string where, string name)
    {
        var document = MutableDocument.Parse(Page());
        var snapshot = document.Commit().Snapshot;
        DocumentStyles styles = DocumentStyles.Create(snapshot.Document, null, document.CreateStyleSourceOptions(snapshot));
        styles.ComputeAll();
        MutableNode parent = where == "head" ? document.DocumentElement.FirstChild : document.DocumentElement.LastChild;
        MutableNode added = document.CreateElement(name);
        parent.AppendChild(added);
        var commit = document.Commit();
        RestyleResult result = styles.Restyle(commit);
        Assert.False(result.FullRecompute);
        Assert.True(result.RestyledElements.Count <= 6, "restyled " + result.RestyledElements.Count);
        AssertFresh(document, commit.Snapshot, result.Styles);

        added.Remove();
        commit = document.Commit();
        result = result.Styles.Restyle(commit);
        Assert.True(result.RestyledElements.Count <= 6, "restyled " + result.RestyledElements.Count);
        AssertFresh(document, commit.Snapshot, result.Styles);
    }

    // The first change of a parent after a style sheet came: the parent is computed again and nothing of it differs.
    [Fact]
    public void AParentComputedAgainAfterASheetChangeLeavesItsChildrenAlone()
    {
        var document = MutableDocument.Parse(Page());
        var snapshot = document.Commit().Snapshot;
        DocumentStyles styles = DocumentStyles.Create(snapshot.Document, null, document.CreateStyleSourceOptions(snapshot));
        styles.ComputeAll();
        MutableNode sheet = document.CreateElement("style");
        sheet.AppendChild(document.CreateTextNode(".unused{color:red}"));
        document.DocumentElement.FirstChild.AppendChild(sheet);
        var commit = document.Commit();
        styles = styles.Restyle(commit).Styles;
        document.DocumentElement.LastChild.AppendChild(document.CreateElement("div"));
        commit = document.Commit();
        RestyleResult result = styles.Restyle(commit);
        Assert.True(result.RestyledElements.Count <= 6, "restyled " + result.RestyledElements.Count);
        AssertFresh(document, commit.Snapshot, result.Styles);
    }

    // An element that loses its slot keeps its own style here and loses the generated box the slot's tree gave it.
    [Fact]
    public void AnElementThatLosesItsSlotIsReportedForItsPseudoElements()
    {
        var document = MutableDocument.Parse("<!DOCTYPE html><body><div><template shadowrootmode=open><style>::slotted(*)::before{content:'a'}</style>"
            + "<slot></slot></template><p>t</p></div>");
        var snapshot = document.Commit().Snapshot;
        DocumentStyles styles = DocumentStyles.Create(snapshot.Document, null, document.CreateStyleSourceOptions(snapshot));
        styles.ComputeAll();
        MutableNode host = document.DocumentElement.LastChild.FirstChild;
        MutableNode slot = host.ShadowRoot.LastChild;
        slot.Remove();
        var commit = document.Commit();
        RestyleResult result = styles.Restyle(commit);
        Node p = result.Styles.Document.Root.DescendantElements.First(e => e.LocalName == "p");
        Assert.Contains(p.Index, result.PseudoElementsMayDiffer!);
        Assert.Null(result.Styles.GetPseudoStyle(p, PseudoElementKind.Before));
    }

    // A rule of a shadow tree that gives a slotted element a generated box can come and go with its style element.
    [Fact]
    public void ASlottedPseudoElementRuleThatGoesIsReported()
    {
        var document = MutableDocument.Parse("<!DOCTYPE html><body><div><template shadowrootmode=open><style>::slotted(*)::before{content:'a'}</style>"
            + "<slot></slot></template><p>t</p></div>");
        var snapshot = document.Commit().Snapshot;
        DocumentStyles styles = DocumentStyles.Create(snapshot.Document, null, document.CreateStyleSourceOptions(snapshot));
        styles.ComputeAll();
        document.DocumentElement.LastChild.FirstChild.ShadowRoot.FirstChild.Remove();
        var commit = document.Commit();
        RestyleResult result = styles.Restyle(commit);
        Node p = result.Styles.Document.Root.DescendantElements.First(e => e.LocalName == "p");
        Assert.Contains(p.Index, result.PseudoElementsMayDiffer!);
        Assert.Null(result.Styles.GetPseudoStyle(p, PseudoElementKind.Before));
    }

    // HTML 4.10.15: only the first legend of a disabled fieldset keeps its controls enabled.
    [Fact]
    public void ALegendPutFirstTakesTheExemptionFromTheOneBefore()
    {
        var document = MutableDocument.Parse("<!DOCTYPE html><style>li:first-child{color:red} input:disabled{color:green}</style>"
            + "<fieldset disabled><legend><span><input></span></legend></fieldset>");
        var snapshot = document.Commit().Snapshot;
        DocumentStyles styles = DocumentStyles.Create(snapshot.Document, null, document.CreateStyleSourceOptions(snapshot));
        styles.ComputeAll();
        MutableNode fieldset = document.DocumentElement.LastChild.FirstChild;
        fieldset.InsertBefore(document.CreateElement("legend"), fieldset.FirstChild);
        var commit = document.Commit();
        AssertFresh(document, commit.Snapshot, styles.Restyle(commit).Styles);
    }

    // CSS Scoping 1: rules of a shadow tree that read positions below the host, in the tree and among the slotted and part elements.
    [Theory]
    [InlineData(":host > p:first-child{color:red}")]
    [InlineData(":host li:nth-child(2){color:red}")]
    [InlineData(":host(.x) li + li{color:red}")]
    [InlineData(":host(:not(.y)) > :last-child{color:red}")]
    [InlineData("ul > li:first-child{color:red}")]
    [InlineData(":host > ul li:first-child::before{content:'a';color:red}")]
    [InlineData("::slotted(:first-child){color:red}")]
    [InlineData("::slotted(:nth-child(2))::before{content:'a';color:red}")]
    [InlineData("slot:first-child::slotted(*){color:red}")]
    [InlineData(":host(:first-child) p{color:red}")]
    public void PositionRulesOfAShadowTreeFollowTheEdit(string rule)
    {
        string html = "<!DOCTYPE html><body><div id=h class=x><template shadowrootmode=open><style>" + rule
            + "</style><p>p</p><ul><li>a</li><li>b</li></ul><slot></slot></template><i>1</i><b>2</b></div>";
        foreach ((string target, bool first) in new[] { ("body", true), ("host", true), ("host", false), ("root", true), ("root", false), ("list", true), ("list", false) })
        {
            var document = MutableDocument.Parse(html);
            var snapshot = document.Commit().Snapshot;
            DocumentStyles styles = DocumentStyles.Create(snapshot.Document, null, document.CreateStyleSourceOptions(snapshot));
            styles.ComputeAll();
            foreach (Node e in styles.Document.Root.DescendantElements)
            {
                styles.GetPseudoStyle(e, PseudoElementKind.Before);
            }

            MutableNode body = document.DocumentElement.LastChild;
            MutableNode host = body.FirstChild;
            MutableNode root = host.ShadowRoot;
            MutableNode parent = target switch { "body" => body, "host" => host, "root" => root, _ => root.FirstChild.NextSibling.NextSibling };
            MutableNode added = document.CreateElement(target == "list" ? "li" : "p");
            if (first)
            {
                parent.InsertBefore(added, parent.FirstChild);
            }
            else
            {
                parent.AppendChild(added);
            }

            var commit = document.Commit();
            RestyleResult result = styles.Restyle(commit);
            AssertFresh(document, commit.Snapshot, result.Styles);
            added.Remove();
            commit = document.Commit();
            AssertFresh(document, commit.Snapshot, result.Styles.Restyle(commit).Styles);
        }
    }

    private static void AssertFresh(MutableDocument document, WorkingSnapshot snapshot, DocumentStyles styles)
    {
        DocumentStyles fresh = DocumentStyles.Create(styles.Document, styles.Context, document.CreateStyleSourceOptions(snapshot));
        var pending = new System.Collections.Generic.Stack<Node>([styles.Document.DocumentElement]);
        while (pending.TryPop(out Node e))
        {
            Compare(e, fresh.GetStyle(e), styles.GetStyle(e));
            ComputedStyle? wanted = fresh.GetPseudoStyle(e, PseudoElementKind.Before), got = styles.GetPseudoStyle(e, PseudoElementKind.Before);
            Assert.Equal(e.LocalName + " " + (wanted is null), e.LocalName + " " + (got is null));
            if (wanted is not null)
            {
                Compare(e, wanted, got!);
            }

            foreach (Node c in e.Children)
            {
                pending.Push(c);
            }

            if (!e.ShadowRoot.IsNull)
            {
                foreach (Node c in e.ShadowRoot.Children)
                {
                    pending.Push(c);
                }
            }
        }

        static void Compare(Node e, ComputedStyle expected, ComputedStyle actual)
        {
            foreach (string property in new[] { "color", "display", "font-size", "content" })
            {
                Assert.Equal(e.LocalName + " " + expected.GetComputedValue(property), e.LocalName + " " + actual.GetComputedValue(property));
            }
        }
    }
}
