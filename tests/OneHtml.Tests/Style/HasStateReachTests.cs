using System.Linq;
using RecursiveAI.OneHtml.Css;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Style;

/// <summary>
/// A <c>:has()</c> that asks for a state inside does not compare the subtree of its anchor for a change the state does not move with.
/// Every restyle equals fresh styles under the same context.
/// </summary>
public class HasStateReachTests
{
    private const int Fillers = 500;

    private sealed class Page
    {
        public readonly MutableDocument Doc;
        public DocumentStyles Styles;

        public Page(string rules, string body, string? state = null, string? on = null)
        {
            Doc = MutableDocument.Parse(
                "<!DOCTYPE html><style>" + rules + "</style><body><div id=a>" + body
                + string.Concat(Enumerable.Repeat("<div class=f></div>", Fillers)) + "</div>");
            WorkingSnapshot first = Doc.Commit().Snapshot;
            StyleContext context = StyleContext.Default;
            if (on is not null)
            {
                // "h/c" names an element in the shadow tree of h.
                Node node = on.Split('/') is [var host, var inner]
                    ? first.Document.GetElementById(host).ShadowRoot.QuerySelector("#" + inner)
                    : first.Document.GetElementById(on);
                context = state switch
                {
                    "hover" => context with { Hover = node },
                    "active" => context with { Active = node },
                    _ => context with { Focus = node },
                };
            }

            Styles = DocumentStyles.Create(first.Document, context, Doc.CreateStyleSourceOptions(first));
            Styles.ComputeAll();
        }

        public MutableNode Find(string id) => All(Doc.DocumentElement).First(n => n.GetAttribute("id") == id);

        private static System.Collections.Generic.IEnumerable<MutableNode> All(MutableNode root)
        {
            if (root.Kind == NodeKind.Element && !root.ShadowRoot.IsNull)
            {
                foreach (MutableNode inner in All(root.ShadowRoot))
                {
                    yield return inner;
                }
            }

            for (MutableNode c = root.FirstChild; !c.IsNull; c = c.NextSibling)
            {
                if (c.Kind == NodeKind.Element)
                {
                    yield return c;
                    foreach (MutableNode inner in All(c))
                    {
                        yield return inner;
                    }
                }
            }
        }

        /// <summary>Restyles, holds the result to fresh styles and returns how many elements were compared.</summary>
        public int Restyle()
        {
            DocumentCommit commit = Doc.Commit();
            RestyleWork.Compared = 0;
            RestyleResult result = Styles.Restyle(commit);
            int compared = RestyleWork.Compared;
            Assert.False(result.FullRecompute);
            DocumentStyles fresh = DocumentStyles.Create(commit.Snapshot.Document, result.Styles.Context, Doc.CreateStyleSourceOptions(commit.Snapshot));
            foreach (Node e in DocumentStyles.AllElements(commit.Snapshot.Document))
            {
                Assert.Null(result.Styles.GetStyle(e).FirstComputedDifference(fresh.GetStyle(e)));
            }

            Styles = result.Styles;
            return compared;
        }
    }

    private const string Body = "<div><span id=t>00</span></div><div id=b><button id=c>x</button></div>";

    [Theory]
    [InlineData("#a:has(#b:active) #b{color:red}")]
    [InlineData("#a:has(#c:hover) .f{color:red}")]
    [InlineData("#a:has(#c:focus) .f{color:red}")]
    [InlineData("#a:has(:focus-visible) .f{color:red}")]
    [InlineData("#a:not(:has(:focus)) .f{color:red}")]
    [InlineData("#a:has(#b:focus-within) .f{color:red}")]
    [InlineData("#a:has(#b):active:not(.n):not(:has(#b:active)) #b{color:red}")]
    [InlineData("#a:has(:hover > span) .f{color:red}")]
    [InlineData("#a:has(+ .z) .f{color:red}")]
    [InlineData("#a:has(:first-child) .f{color:red}")]
    public void ReplacingATextComparesNothing(string rules)
    {
        foreach (string? on in new[] { null, "c" })
        {
            foreach (string state in new[] { "hover", "active", "focus" })
            {
                var page = new Page(rules, Body, state, on);
                page.Find("t").SetTextContent("01");

                Assert.Equal(0, page.Restyle());
            }
        }
    }

    [Theory]
    [InlineData("#a:has(#b:active) #b{color:red}")]
    [InlineData("#a:has(:hover) .f{color:red}")]
    [InlineData("#a:has(.g :focus-visible) .f{color:red}")]
    [InlineData("#a:has(#b):active:not(:has(#b:active)) #b{color:red}")]
    public void AnElementThatCanNotBeInTheStateComparesNothing(string rules)
    {
        foreach (string state in new[] { "hover", "active", "focus" })
        {
            var page = new Page(rules, Body, state, "c");
            page.Find("t").Parent.AppendChild(page.Doc.CreateElement("i"));
            Assert.Equal(0, page.Restyle());

            page.Find("t").Remove();
            Assert.Equal(0, page.Restyle());
        }
    }

    [Theory]
    [InlineData("#a:has(#b:hover) .f{color:red}", "hover")]
    [InlineData("#a:has(#b > :active) .f{color:red}", "active")]
    [InlineData("#a:has(#b :focus) .f{color:red}", "focus")]
    [InlineData("#a:has(#b:focus-within) .f{color:red}", "focus")]
    [InlineData("#a:has(:focus-visible) .f{color:red}", "focus")]
    [InlineData("#a:has(i + button:hover) .f{color:red}", "hover")]
    [InlineData("#a:has(.g > :hover) .f{color:red}", "hover")]
    [InlineData("#a:has(:hover > span) .f{color:red}", "hover")]
    [InlineData("#a:has(:not(:hover):not(div):not(button)) .f{color:red}", "hover")]
    public void AStateThatMovesOrAnElementBesideItIsStillSeen(string rules, string state)
    {
        // Moved out, moved back, wrapped, given a sibling before it, moved within its parent, removed: fresh styles each time.
        var page = new Page(rules, Body + "<div class=g id=g></div>", state, "c");
        MutableNode c = page.Find("c"), b = page.Find("b"), g = page.Find("g");
        g.AppendChild(c);
        page.Restyle();
        b.AppendChild(c);
        page.Restyle();
        c.AppendChild(page.Doc.CreateElement("span"));
        page.Restyle();
        b.InsertBefore(page.Doc.CreateElement("i"), c);
        page.Restyle();
        b.InsertBefore(c, b.FirstChild);
        page.Restyle();
        b.AppendChild(c);
        page.Restyle();
        MutableNode wrap = page.Doc.CreateElement("div");
        wrap.SetAttribute("class", "g");
        b.AppendChild(wrap);
        wrap.AppendChild(c);
        page.Restyle();
        c.Remove();
        page.Restyle();
    }

    [Theory]
    [InlineData("#a:has(#t:empty) .f{color:red}", "")]
    [InlineData("#a:has(:dir(rtl)) .f{color:red}", "\u05d0\u05d1")]
    [InlineData("#a:has(:not(:dir(rtl)):hover) .f{color:red}", "\u05d0\u05d1")]
    public void WhatATextCanChangeIsStillSeen(string rules, string text)
    {
        var page = new Page(rules, "<div dir=auto id=d><span id=t>ab</span></div>", "hover", "d");
        page.Find("t").SetTextContent(text);
        page.Restyle();
        page.Find("t").SetTextContent("ab");
        page.Restyle();
    }

    [Fact]
    public void AHoveredLabelTakesItsStateToAnotherControl()
    {
        var page = new Page("#a:has(#x:hover) .f{color:red}", "<label id=l for=x>l</label><p id=p></p><div id=q><input id=x></div>", "hover", "l");
        page.Find("q").Remove();
        page.Restyle();
        MutableNode input = page.Doc.CreateElement("input");
        input.SetAttribute("id", "x");
        page.Find("p").AppendChild(input);
        page.Restyle();
    }

    [Theory]
    [InlineData("#w:has(#c:hover) ~ .o{color:red}", "hover")]
    [InlineData("#w:has(:active) ~ .o{color:red}", "active")]
    [InlineData(":host(:has(.m:focus)) .o{color:red}", "focus")]
    [InlineData("#w:has(> b > :hover) ~ .o::before{content:'x'}", "hover")]
    public void AStateThatMovesInAShadowTreeIsSeen(string rules, string state)
    {
        const string Tree = "<div id=w><b id=b><span id=c class=m tabindex=0></span></b></div><div id=g></div><p class=o>o</p>";
        var page = new Page("", "<div id=h><template shadowrootmode=open><style>" + rules + "</style>" + Tree + "</template></div>", state, "h/c");
        MutableNode c = page.Find("c"), b = page.Find("b"), g = page.Find("g");
        g.AppendChild(c);
        page.Restyle();
        b.AppendChild(c);
        page.Restyle();
        c.Remove();
        page.Restyle();
    }

    // :hover reads the flat tree: a slot's fallback element made a light child of the host that fills the slot
    // keeps its flat parent, so the chain above it is the same, and yet other elements now hold it among their children.
    [Theory]
    [InlineData("#h:has(> :hover) ~ .f{color:red}", "hover")]
    [InlineData("#h:has(> :active) ~ .f{color:red}", "active")]
    [InlineData("#h:has(> :focus) + div{color:red}", "focus")]
    public void AStateOnAnElementThatChangesItsParentButNotItsFlatParentIsSeen(string rules, string state)
    {
        var page = new Page(rules, "<div id=h><template shadowrootmode=open><slot id=s><span id=c tabindex=0>c</span></slot></template></div>", state, "h/c");
        MutableNode c = page.Find("c"), h = page.Find("h"), slot = page.Find("s");
        h.AppendChild(c);
        page.Restyle();
        slot.AppendChild(c);
        page.Restyle();
    }

    [Theory]
    [InlineData("#h:has(> :hover) ~ .f{color:red}")]
    [InlineData("#k:has(> :hover) ~ .f{color:red}")]
    public void AHoveredLightChildInNoSlotThatGoesToAnotherHostIsSeen(string rules)
    {
        const string Shadow = "<template shadowrootmode=open><p>p</p></template>";
        var page = new Page(rules, "<div id=h>" + Shadow + "<i id=c></i></div><div id=k>" + Shadow + "</div>", "hover", "c");
        MutableNode c = page.Find("c"), h = page.Find("h"), k = page.Find("k");
        k.AppendChild(c);
        page.Restyle();
        h.AppendChild(c);
        page.Restyle();
    }

    // Only a context set by hand names a light child that no slot takes, but the answer must still be that of fresh styles.
    [Theory]
    [InlineData("hover")]
    [InlineData("focus")]
    public void AStateOnAnElementInNoSlotWhoseAncestorMovesIsSeen(string state)
    {
        var page = new Page(
            "#k:has(> .w > :" + state + ") ~ .f{color:red}",
            "<div id=h><template shadowrootmode=open><p>p</p></template><div id=w class=w><i id=c tabindex=0></i></div></div><div id=k></div>",
            state,
            "c");
        MutableNode w = page.Find("w"), h = page.Find("h"), k = page.Find("k");
        k.AppendChild(w);
        page.Restyle();
        h.AppendChild(w);
        page.Restyle();
    }

    [Theory]
    [InlineData("::slotted(:has(.m:hover)){color:red}", "hover")]
    [InlineData(":host(:has(> div > .m:hover)) slot{color:red}", "hover")]
    [InlineData(":host(:has(.m:hover))::before{content:'x'}", "hover")]
    public void ALightElementInAStateThatMovesIsSeenByTheShadowRules(string rules, string state)
    {
        var page = new Page(
            "", "<div id=h><template shadowrootmode=open><style>" + rules + "</style><slot></slot></template><div id=w><i id=c class=m></i></div><div id=g></div></div>", state, "c");
        MutableNode c = page.Find("c"), w = page.Find("w"), g = page.Find("g");
        g.AppendChild(c);
        page.Restyle();
        w.AppendChild(c);
        page.Restyle();
        c.Remove();
        page.Restyle();
    }
}
