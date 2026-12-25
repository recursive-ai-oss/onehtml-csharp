using System;
using System.Linq;
using RecursiveAI.OneHtml.Css;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Style;

/// <summary>
/// A tree change on a large page compares only for the selectors it can turn, and a shadow root without a style sheet comes and goes
/// without the rules being gathered again. Every restyle equals fresh styles.
/// </summary>
public class ShapeReachTests
{
    private const int Fillers = 500;

    private const string Sheet =
        "div { color: black } .list > :last-child { color: red } .list > :first-child p { color: blue } li + li { margin-top: 1px } "
        + ".x ~ .y { color: green } .menu:has(.open) p { color: teal } .card:has(> .flag) { color: olive } .e:empty + p { color: navy } "
        + ".form:has(input:disabled) p { color: gray } .box:has(+ .tail) { color: plum } .z:nth-last-child(2) { color: tan } "
        + ".o:not(:only-child) { color: pink } .wrap > .t:first-of-type span { color: lime } x-t { display: block } "
        + "x-part::part(a) { color: aqua }";

    private sealed class Page
    {
        public readonly MutableDocument Doc;
        public DocumentStyles Styles;

        public Page(string body, string sheet = Sheet)
        {
            Doc = MutableDocument.Parse(
                "<!DOCTYPE html><html><head><style>" + sheet + "</style></head><body>"
                + string.Concat(Enumerable.Repeat("<div class=filler><p>filler</p></div>", Fillers)) + body + "</body></html>");
            Styles = DocumentStyles.Create(Doc.Snapshot().Document);
            Styles.ComputeAll();
        }

        public MutableNode Body => Doc.DocumentElement.LastChild;

        public MutableNode Find(string name)
        {
            var stack = new System.Collections.Generic.Stack<MutableNode>([Body]);
            while (stack.TryPop(out MutableNode n))
            {
                if (n.Kind == NodeKind.Element && n.GetAttribute("id") == name)
                {
                    return n;
                }

                for (MutableNode c = n.FirstChild; !c.IsNull; c = c.NextSibling)
                {
                    stack.Push(c);
                }
            }

            throw new InvalidOperationException(name);
        }

        public DocumentStyles Restyle()
        {
            DocumentCommit commit = Doc.Commit();
            RestyleResult result = Styles.Restyle(commit);
            Assert.False(result.FullRecompute);
            DocumentStyles fresh = DocumentStyles.Create(commit.Snapshot.Document, null, Doc.CreateStyleSourceOptions(commit.Snapshot));
            foreach (Node e in DocumentStyles.AllElements(commit.Snapshot.Document))
            {
                Assert.Null(result.Styles.GetStyle(e).FirstComputedDifference(fresh.GetStyle(e)));
            }

            return Styles = result.Styles;
        }
    }

    [Fact]
    public void RemovingAPlainElementComparesAlmostNothing()
    {
        var page = new Page("<div id=gone></div>");
        page.Find("gone").Remove();

        RestyleWork.Compared = 0;
        page.Restyle();

        Assert.InRange(RestyleWork.Compared, 0, 10);
    }

    [Theory]
    [InlineData("<div class=list><p>a</p><p>b</p><p id=t>c</p></div>", "t")]
    [InlineData("<div class=list><div id=t></div><div><p>b</p></div></div>", "t")]
    [InlineData("<ul><li id=t>a</li><li>b</li></ul>", "t")]
    [InlineData("<div class=x id=t></div><div class=y>y</div>", "t")]
    [InlineData("<div class=menu><div><i class=open id=t></i></div><p>p</p></div>", "t")]
    [InlineData("<div class=card><i class=flag id=t></i></div>", "t")]
    [InlineData("<div class=e><i id=t></i></div><p>p</p>", "t")]
    [InlineData("<fieldset disabled class=form><legend id=t></legend><input><p>p</p></fieldset>", "t")]
    [InlineData("<div class=box>b</div><div id=t></div><div class=tail></div>", "t")]
    [InlineData("<div><div class=z>z</div><div></div><div id=t></div></div>", "t")]
    [InlineData("<div><div class=o>o</div><div id=t></div></div>", "t")]
    [InlineData("<div class=wrap><div class=t id=t></div><div class=t><span>s</span></div></div>", "t")]
    public void ARemovalThatTurnsASelectorIsSeen(string body, string id)
    {
        var page = new Page(body);
        page.Find(id).Remove();

        page.Restyle();
    }

    [Theory]
    [InlineData("<div class=menu id=t><p>p</p></div>", "i", "open")]
    [InlineData("<div class=card id=t></div>", "i", "flag")]
    [InlineData("<div class=list id=t><p>a</p></div>", "p", "")]
    [InlineData("<div><div id=t></div><div class=y>y</div></div>", "div", "x")]
    [InlineData("<div class=form id=t><p>p</p></div>", "input", "")]
    public void AnInsertionThatTurnsASelectorIsSeen(string body, string tag, string className)
    {
        var page = new Page(body);
        MutableNode target = page.Find("t");
        MutableNode added = page.Doc.CreateElement(tag);
        added.SetAttribute("class", className);
        if (tag == "input")
        {
            added.SetAttribute("disabled", string.Empty);
        }

        if (className == "x")
        {
            target.Parent.InsertBefore(added, target);
        }
        else
        {
            target.AppendChild(added);
        }

        page.Restyle();
    }

    // :has() inside :not(), :where() or :is() has the element of the compound around it for its anchor.
    private const string NestedHas =
        ".slot:not(:has(> div)) p { color: red } .head:where(:has(div)) p { color: blue } "
        + ":is(.river:not(:has(> div)) .visual) p { color: teal } :is(.tree .item):has(div) p { color: olive } "
        + ".list:is(:has(> div)) p { color: navy }";

    [Theory]
    [InlineData("<div class=slot id=t><p>p</p></div>")]
    [InlineData("<div class=head id=t><p>p</p></div>")]
    [InlineData("<div class=river id=t><section class=visual><p>p</p></section></div>")]
    [InlineData("<div class=tree><section class=item id=t><p>p</p></section></div>")]
    [InlineData("<div class=list id=t><p>p</p></div>")]
    public void AHasInsideAnotherPseudoClassIsFollowedFromItsAnchor(string body)
    {
        var page = new Page(body, NestedHas);
        page.Body.AppendChild(page.Doc.CreateElement("div"));

        RestyleWork.Compared = 0;
        page.Restyle();
        Assert.InRange(RestyleWork.Compared, 0, 10);

        MutableNode added = page.Doc.CreateElement("div");
        MutableNode target = page.Find("t");
        target.AppendChild(added);
        page.Restyle();
        added.Remove();
        page.Restyle();
    }

    // Every anchor is a reach of its own. The elements a change starts from, and the way up from them, are read once for all of them,
    // so many anchors cost little more than one.
    [Fact]
    public void ManyHasAnchorsDoNotEachWalkUpFromEverythingInserted()
    {
        static long Allocated(int anchors)
        {
            string sheet = string.Concat(Enumerable.Range(0, anchors).Select(i => $".a{i}:has(> div) p {{ color: red }} "));
            var page = new Page("<div class=a0 id=t></div>", sheet);
            long most = long.MaxValue;
            for (int round = 0; round < 3; round++)
            {
                MutableNode added = page.Find("t").AppendChild(page.Doc.CreateElement("section"));
                for (int i = 0; i < 1000; i++)
                {
                    added.AppendChild(page.Doc.CreateElement("div"));
                }

                DocumentCommit commit = page.Doc.Commit();
                _ = commit.Snapshot.Document;
                long before = GC.GetAllocatedBytesForCurrentThread();
                page.Styles = page.Styles.Restyle(commit).Styles;
                most = Math.Min(most, GC.GetAllocatedBytesForCurrentThread() - before);
                added.Remove();
                page.Restyle();
            }

            return most;
        }

        Assert.InRange(Allocated(200) - Allocated(1), long.MinValue, 4_000_000);
    }

    [Fact]
    public void ShadowRootsWithoutSheetsComeAndGoWithoutAGather()
    {
        var page = new Page("<x-t id=first></x-t><x-part id=part></x-part><div id=hosts></div>");
        MutableNode first = page.Find("first").AttachShadow(new ShadowRootInit(ShadowRootMode.Open));
        first.SetInnerHtml("<span>1</span>");
        page.Restyle();
        RuleDatabase db = page.Styles.Database;

        MutableNode hosts = page.Find("hosts");
        for (int i = 0; i < 3; i++)
        {
            MutableNode host = page.Doc.CreateElement("x-t");
            hosts.AppendChild(host);
            MutableNode root = host.AttachShadow(new ShadowRootInit(ShadowRootMode.Open));
            root.SetInnerHtml("<span style='margin-top: 2px'>t</span><slot></slot>");
            Assert.Same(db, page.Restyle().Database);
        }

        MutableNode part = page.Find("part").AttachShadow(new ShadowRootInit(ShadowRootMode.Open));
        part.SetInnerHtml("<span part=a style='color: black'>a</span><span part=a>b</span>");
        Assert.Same(db, page.Restyle().Database);

        hosts.FirstChild.Remove();
        Assert.Same(db, page.Restyle().Database);
        page.Find("first").Remove();
        Assert.Same(db, page.Restyle().Database);

        // A gather after trees were taken in keeps their numbers apart from new ones.
        MutableNode styled = page.Doc.CreateElement("x-t");
        hosts.AppendChild(styled);
        MutableNode shadow = styled.AttachShadow(new ShadowRootInit(ShadowRootMode.Open));
        shadow.SetInnerHtml("<style>:host { color: red } span { color: blue }</style><span>s</span>");
        Assert.NotSame(db, page.Restyle().Database);

        hosts.FirstChild.Remove();
        page.Restyle();
        styled.Remove();
        page.Restyle();
    }

    [Fact]
    public void ANewRuleIsInheritedRatherThanCascadedBesideShadowRoots()
    {
        var page = new Page("<x-t id=first></x-t><div id=rest></div>");
        page.Find("first").AttachShadow(new ShadowRootInit(ShadowRootMode.Open)).SetInnerHtml("<span>1</span><slot></slot>");
        page.Restyle();

        MutableNode style = page.Doc.CreateElement("style");
        style.SetTextContent("body { letter-spacing: 1px }");
        page.Body.AppendChild(style);

        RestyleWork.FromNothing = 0;
        page.Restyle();

        Assert.InRange(RestyleWork.FromNothing, 1, 10);
    }

    [Fact]
    public void ATreeTakenInWithoutAGatherThatThenGetsSheetsOtherTreesHaveIsRestyled()
    {
        const string Component = "<style>:host { color: red } span { color: blue }</style><span>s</span>";
        var page = new Page("<x-t id=styled></x-t><x-t id=bare></x-t>");
        page.Find("styled").AttachShadow(new ShadowRootInit(ShadowRootMode.Open)).SetInnerHtml(Component);
        page.Restyle();

        MutableNode root = page.Find("bare").AttachShadow(new ShadowRootInit(ShadowRootMode.Open));
        root.SetInnerHtml("<span>s</span>");
        page.Restyle();

        MutableNode style = page.Doc.CreateElement("style");
        style.SetTextContent(":host { color: red } span { color: blue }");
        root.InsertBefore(style, root.FirstChild);
        page.Restyle();
    }

    [Fact]
    public void ASheetInsertedBetweenTwoLinksOfOneSheetRestylesOnlyWhatItsRulesReach()
    {
        const string Repeated = "<style>.filler { color: red } .filler p { margin-top: 1px }</style>";
        var page = new Page(Repeated + "<i id=here></i>" + Repeated + "<style id=last>.none { color: blue }</style><x-t id=host></x-t>");
        // With a shadow root on the page, a removed rule that matches is always taken to matter.
        page.Find("host").AttachShadow(new ShadowRootInit(ShadowRootMode.Open)).SetInnerHtml("<span>1</span>");
        page.Restyle();

        // The same sheet as the last one, before the second copy of the repeated one: the last is taken over at the new place, and the
        // copy it passed comes and goes unless the whole lists are compared.
        MutableNode style = page.Doc.CreateElement("style");
        style.SetTextContent(".none { color: blue }");
        page.Body.InsertBefore(style, page.Find("here"));
        RestyleWork.Cascaded = 0;
        page.Restyle();

        Assert.InRange(RestyleWork.Cascaded, 0, 20);
    }
}
