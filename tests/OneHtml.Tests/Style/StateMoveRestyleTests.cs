using System;
using System.Collections.Generic;
using System.Linq;
using RecursiveAI.OneHtml.Css;
using RecursiveAI.OneHtml.Dom;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Style;

/// <summary>
/// Moving or removing the hovered, active, focused or target element, or one of its ancestors, takes state pseudo-classes from elements no
/// attribute or tree change points at. Restyled and live styles must read what a fresh computation reads.
/// </summary>
public class StateMoveRestyleTests
{
    private static readonly string[] Properties = ["font-size", "color", "width", "margin-left", "content"];

    private static readonly string[] Selectors =
    [
        ".a:hover p", ".a:hover", ".a:focus-within p", ".b:active span", ".a:hover > span::before", ".c:focus-within .b::before", ".b:hover p::after",
        "div:not(:hover) > p", ":has(:hover) > p", ".a:has(> span:hover) p", ":has(~ div:focus-within) span", ".a:has(:active)::before",
        "div:hover + div p", ".a:focus ~ p", ":focus-visible", ".b:focus-visible + span::after", ":target", ".a:target-within p", "label:hover span",
        "input:hover + span", ":not(:focus-within) > .c", ".c:is(.a:hover *)", ":is(.a:hover, .b:focus)::before",
    ];

    private static readonly string[] Declarations = ["font-size:smaller", "font-size:20px", "color:red", "color:blue", "width:3em", "margin-left:2px"];

    private static readonly string[] Classes = ["a", "b", "c", "a b", ""];

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TheOldAncestorsOfAMovedHoveredElementLoseItsState(bool live)
    {
        var d = MutableDocument.Parse("<!doctype html><style>.a:hover p{font-size:smaller}</style><div class=a><p><span>x</span></p><p>y</p></div>");
        WorkingSnapshot from = d.Commit().Snapshot;
        Node span = from.Document.Root.QuerySelector("span");
        DocumentStyles styles = DocumentStyles.Create(from.Document, StyleContext.Default.WithHover(span), d.CreateStyleSourceOptions(from, new StyleSourceOptions()));
        LiveDocumentStyles before = LiveDocumentStyles.Create(styles);
        d.DocumentElement.LastChild.AppendChild(d.DocumentElement.LastChild.FirstChild.FirstChild.FirstChild);
        DocumentCommit commit = d.Commit();
        RestyleResult result = styles.Restyle(commit);
        Node other = result.Styles.Document.Root.QuerySelectorAll("p")[1];
        Assert.Contains(other.Index, result.RestyledElements);
        Assert.Equal("16px", result.Styles.GetStyle(other).GetComputedValue("font-size"));
        if (live)
        {
            LiveDocumentStyles after = LiveDocumentStyles.Rebase(before, result, from, commit.Snapshot).Styles;
            Assert.Equal("16px", after.GetStyle(other).GetComputedValue("font-size"));
            after.ApplyState(ElementStateChange.Hover(default));
            Assert.All(after.Document.Root.QuerySelectorAll("p"), p => Assert.Equal("16px", after.GetStyle(p).GetComputedValue("font-size")));
        }
    }

    [Fact]
    public void ASlotChangeAndAShadowTreeMoveTheHoveredChain()
    {
        var d = MutableDocument.Parse("<!doctype html><div id=h><template shadowrootmode=open><style>.w:hover p{color:red} .w:hover p::before{content:'x'} :host(:hover) i{color:red}</style><div class=w><slot name=one></slot><p>1</p></div><div class=w><slot name=two></slot><p>2</p></div><i>i</i></template><span slot=one>s</span></div><main></main>");
        WorkingSnapshot from = d.Commit().Snapshot;
        Node span = from.Document.Root.QuerySelector("span");
        DocumentStyles styles = DocumentStyles.Create(from.Document, StyleContext.Default.WithHover(span), d.CreateStyleSourceOptions(from, new StyleSourceOptions()));
        MutableNode body = d.DocumentElement.LastChild;
        MutableNode moved = body.FirstChild.FirstChild;
        foreach (Action change in new Action[] { () => moved.SetAttribute("slot", "two"), () => body.LastChild.AppendChild(moved) })
        {
            change();
            DocumentCommit commit = d.Commit();
            styles = styles.Restyle(commit).Styles;
            Document doc = styles.Document;
            DocumentStyles fresh = DocumentStyles.Create(doc, styles.Context, d.CreateStyleSourceOptions(commit.Snapshot, new StyleSourceOptions()));
            Node root = doc.Root.QuerySelector("#h").ShadowRoot;
            foreach (Node e in root.QuerySelectorAll("*"))
            {
                Assert.Equal(fresh.GetStyle(e).GetComputedValue("color"), styles.GetStyle(e).GetComputedValue("color"));
                Assert.Equal(fresh.GetPseudoStyle(e, PseudoElementKind.Before) is null, styles.GetPseudoStyle(e, PseudoElementKind.Before) is null);
            }
        }
    }

    // Combinators follow the node trees, not the flat tree the state follows: a host's light child is its child whether or not a slot takes it.
    [Theory]
    [InlineData(":hover")]
    [InlineData(":focus-within")]
    public void AHostReachesItsLightAndShadowChildrenWhenTheStateMoves(string state)
    {
        var d = MutableDocument.Parse("<!doctype html><style>.h" + state + " > p{color:red} :has(" + state + ") > b{color:red} b:not(.h" + state + " i){font-weight:100}</style>"
            + "<div class=h><template shadowrootmode=open><style>:host(" + state + ") > i{color:red} :has(" + state + ") > u{color:red}</style><slot name=one></slot><i>i</i><div><slot name=two></slot><u>u</u></div></template><span slot=one>s</span><p slot=two>p</p><p>unslotted</p><b>b</b></div>");
        WorkingSnapshot snapshot = d.Commit().Snapshot;
        DocumentStyles styles = DocumentStyles.Create(snapshot.Document, null, d.CreateStyleSourceOptions(snapshot, new StyleSourceOptions()));
        LiveDocumentStyles live = LiveDocumentStyles.Create(styles);
        Node host = snapshot.Document.Root.QuerySelector(".h");
        List<Node> all = [.. host.DescendantElements, .. host.ShadowRoot.QuerySelectorAll("*")];
        foreach (Node target in new[] { host.QuerySelector("span"), default, host.ShadowRoot.QuerySelector("i"), host.QuerySelector("span"), default })
        {
            bool hover = state == ":hover";
            StyleContext context = hover ? styles.Context.WithHover(target) : styles.Context.WithFocus(target);
            styles = styles.WithContext(context);
            live.ApplyState(hover ? ElementStateChange.Hover(target) : ElementStateChange.Focus(target));
            DocumentStyles fresh = DocumentStyles.Create(snapshot.Document, context, d.CreateStyleSourceOptions(snapshot, new StyleSourceOptions()));
            foreach (Node e in all)
            {
                string want = fresh.GetStyle(e).GetComputedValue("color");
                Assert.True(want == styles.GetStyle(e).GetComputedValue("color"), $"context {e.LocalName} {target}");
                Assert.True(want == live.GetStyle(e).GetComputedValue("color"), $"live {e.LocalName} {target}");
            }
        }
    }

    // A child that only inherits can get container units through a custom property, which makes its length its own.
    [Fact]
    public void LiveStylesResolveContainerUnitsThatArriveByInheritance()
    {
        var d = MutableDocument.Parse("<!doctype html><style>div:hover{container-type:size;--l:3cqw} span{text-indent:var(--l,1em)}</style><div><span>s</span></div>");
        WorkingSnapshot snapshot = d.Commit().Snapshot;
        Node div = snapshot.Document.Root.QuerySelector("div");
        Node span = snapshot.Document.Root.QuerySelector("span");
        StyleContext context = StyleContext.Default.WithContainerSizes(ContainerSizes.Create([new KeyValuePair<Node, ContainerSize>(div, new ContainerSize(200, 100))]));
        LiveDocumentStyles live = LiveDocumentStyles.Create(DocumentStyles.Create(snapshot.Document, context, d.CreateStyleSourceOptions(snapshot, new StyleSourceOptions())));
        live.ApplyState(ElementStateChange.Hover(div));
        Assert.Equal("6px", live.GetStyle(span).GetComputedValue("text-indent"));
    }

    [Fact]
    public void RandomMovesAndRemovalsUnderInteractionStateReadAsFresh()
    {
        for (int seed = 0; seed < 600; seed++)
        {
            Run(seed);
        }
    }

    private static void Run(int seed)
    {
        var r = new Random(seed);
        string Pick(string[] from) => from[r.Next(from.Length)];
        string A() => " class='" + Pick(Classes) + "'";
        string css = string.Concat(Enumerable.Range(0, r.Next(2, 7)).Select(_ => Pick(Selectors) + "{" + Pick(Declarations) + ";content:'r'}"));
        var d = MutableDocument.Parse($"<!doctype html><style>{css}</style><body><div{A()}><p{A()}><span{A()}>x</span></p><div{A()}><p{A()}><input{A()}><span>z</span></p></div></div><div{A()}><p id=t{A()}><label><span>l</span></label></p><span{A()}></span></div></body>");
        WorkingSnapshot snapshot = d.Commit().Snapshot;
        DocumentStyles styles = DocumentStyles.Create(snapshot.Document, null, d.CreateStyleSourceOptions(snapshot, new StyleSourceOptions()));
        LiveDocumentStyles live = LiveDocumentStyles.Create(styles);
        var removed = new List<MutableNode>();
        for (int step = 0; step < 14; step++)
        {
            List<Node> all = [.. styles.Document.Root.DescendantElements];
            Node Any() => r.Next(5) == 0 ? default : all[r.Next(all.Count)];
            if (r.Next(2) == 0)
            {
                Node e = Any();
                StyleContext c = styles.Context;
                (StyleContext next, ElementStateChange change) = r.Next(4) switch
                {
                    0 => (c.WithHover(e), ElementStateChange.Hover(e)),
                    1 => (c.WithFocus(e), ElementStateChange.Focus(e)),
                    2 => (c with { Active = e }, ElementStateChange.Active(e)),
                    _ => (c with { Target = e }, ElementStateChange.Target(e)),
                };
                styles = styles.WithContext(next);
                live.ApplyState(change);
            }
            else
            {
                for (int k = r.Next(1, 4); k > 0; k--)
                {
                    var elements = new List<MutableNode>();
                    Walk(d.DocumentElement.LastChild, elements);
                    MutableNode body = elements[0];
                    elements.RemoveAt(0);
                    if (elements.Count == 0)
                    {
                        break;
                    }

                    MutableNode e = elements[r.Next(elements.Count)];
                    MutableNode to = r.Next(3) == 0 ? body : elements[r.Next(elements.Count)];
                    switch (r.Next(6))
                    {
                        case 0: removed.Add(e); e.Remove(); break;
                        case 1: MutableNode parent = e.Parent; e.Remove(); parent.AppendChild(e); break;
                        case 2: e.SetAttribute("class", Pick(Classes)); break;
                        case 3 when removed.Count > 0: MutableNode back = removed[r.Next(removed.Count)]; removed.Remove(back); to.AppendChild(back); break;
                        default:
                            MutableNode up = to;
                            while (!up.IsNull && up != e)
                            {
                                up = up.Parent;
                            }

                            if (up.IsNull)
                            {
                                to.AppendChild(e);
                            }

                            break;
                    }
                }

                DocumentCommit commit = d.Commit();
                if (commit.IsEmpty)
                {
                    continue;
                }

                RestyleResult result = styles.Restyle(commit);
                if (!result.FullRecompute)
                {
                    Listed(styles, result, snapshot, commit.Snapshot, $"seed {seed} step {step}, {css}");
                }

                styles = result.Styles;
                live = LiveDocumentStyles.Rebase(live, result, snapshot, commit.Snapshot).Styles;
                snapshot = commit.Snapshot;
            }

            Document doc = styles.Document;
            DocumentStyles fresh = DocumentStyles.Create(doc, styles.Context, d.CreateStyleSourceOptions(snapshot, new StyleSourceOptions()));
            foreach (Node e in doc.Root.DescendantElements)
            {
                Same(fresh.GetStyle(e), styles.GetStyle(e), "restyled", e);
                Same(fresh.GetStyle(e), live.GetStyle(e), "live", e);
                foreach (PseudoElementKind kind in new[] { PseudoElementKind.Before, PseudoElementKind.After })
                {
                    Same(fresh.GetPseudoStyle(e, kind), styles.GetPseudoStyle(e, kind), "restyled " + kind, e);
                    Same(fresh.GetPseudoStyle(e, kind), live.GetPseudoStyle(e, kind), "live " + kind, e);
                }
            }

            void Same(ComputedStyle? want, ComputedStyle? got, string what, Node e)
            {
                Assert.True(want is null == got is null, $"seed {seed} step {step} {what} {e.LocalName}#{e.Index}: box presence, {css}");
                if (want is null)
                {
                    return;
                }

                foreach (string p in Properties)
                {
                    string x = want.GetComputedValue(p), y = got!.GetComputedValue(p);
                    Assert.True(x == y, $"seed {seed} step {step} {what} {e.LocalName}#{e.Index} {p}: {y}, fresh {x}, {css}");
                }
            }
        }
    }

    // Renderers work from the lists: what reads differently after a restyle is in them.
    private static void Listed(DocumentStyles old, RestyleResult result, WorkingSnapshot from, WorkingSnapshot to, string where)
    {
        var restyled = new HashSet<int>(result.RestyledElements);
        var pseudo = new HashSet<int>(result.PseudoElementsMayDiffer ?? []);
        foreach (Node e in old.Document.Root.DescendantElements)
        {
            Node now = to.ToNode(from.ToMutable(e));
            if (now.IsNull)
            {
                continue;
            }

            ComputedStyle before = old.GetStyle(e), after = result.Styles.GetStyle(now);
            Assert.True(restyled.Contains(now.Index) || Properties.All(p => before.GetComputedValue(p) == after.GetComputedValue(p)), $"{now.LocalName}#{now.Index} not restyled, {where}");
            foreach (PseudoElementKind kind in new[] { PseudoElementKind.Before, PseudoElementKind.After })
            {
                ComputedStyle? was = old.GetPseudoStyle(e, kind), box = result.Styles.GetPseudoStyle(now, kind);
                bool same = was is null ? box is null : box is not null && Properties.All(p => was.GetComputedValue(p) == box.GetComputedValue(p));
                Assert.True(same || pseudo.Contains(now.Index), $"{now.LocalName}#{now.Index}::{kind} not listed, {where}");
            }
        }
    }

    private static void Walk(MutableNode n, List<MutableNode> into)
    {
        into.Add(n);
        for (MutableNode c = n.FirstChild; !c.IsNull; c = c.NextSibling)
        {
            if (c.Kind == NodeKind.Element)
            {
                Walk(c, into);
            }
        }
    }
}
