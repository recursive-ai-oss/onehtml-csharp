using System;
using System.Collections.Generic;
using RecursiveAI.OneHtml.Css;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Style;

/// <summary>
/// Random class, id and attribute edits on a page whose light and shadow trees have sheets with every combinator, <c>:has()</c> and position
/// selectors, <c>:host</c>, <c>::slotted()</c> and <c>::part()</c>: a restyle must give what a fresh document gets.
/// </summary>
public class ShadowReachTests
{
    private const string Rules = @"
.a .b{color:red} .a>.c{width:1px} .b+.c{height:2px} .a~.b{margin:3px} .a ~ .c .b{padding:4px} [data-x] .c{top:5px} #i1 .b{left:6px}
.c:has(.a){order:2} .b:has(>.c) .a{z-index:3} .a:has(+.b){opacity:.5} :is(.a .b) .c{orphans:4} .b:not(.a .c){widows:5}
li:nth-child(2 of .a){tab-size:6} .c:empty{flex-grow:1} .a:first-child .b{flex-shrink:2}";

    private const string Page = "<!DOCTYPE html><style>" + Rules + @"#h.a::part(p){color:blue} .b #h::part(p){width:9px}</style>
<div class=a id=top><div id=h><span class=b slot=s>s</span><span>t</span></div><ul><li class=c>1</li><li>2</li><li class=a>3</li></ul></div>
<div class=b><p class=c><i class=a></i></p></div>";

    private const string Shadow = "<style>" + Rules + @":host(.a) .b{color:green} :host([data-x]) .c{color:lime} :host-context(.c) .a{height:7px}
::slotted(.a){width:8px} .a ::slotted(.b){order:9} slot.b::slotted(*){left:1px}</style>
<div class=a><p class=b part=p><em class=c></em></p><slot name=s></slot><slot></slot><p class=c></p></div><div><span></span></div>";

    [Fact]
    public void Random_attribute_edits_restyle_to_what_a_fresh_document_gets()
    {
        string[] classes = ["a", "b", "c"];
        for (int seed = 0; seed < 60; seed++)
        {
            var r = new Random(seed);
            MutableDocument doc = MutableDocument.Parse(Page);
            ShadowRootInit open = new(ShadowRootMode.Open);
            MutableNode root = doc.GetElementById("h").AttachShadow(open);
            root.SetInnerHtml(Shadow);
            _ = doc.Commit();
            var elements = new List<MutableNode>();
            Collect(doc.DocumentElement, elements);
            Collect(root, elements);
            elements.RemoveAll(e => e.LocalName is "style" or "head" or "html");
            WorkingSnapshot snap = doc.Snapshot();
            DocumentStyles styles = DocumentStyles.Create(snap.Document);
            styles.ComputeAll();
            for (int step = 0; step < 30; step++)
            {
                MutableNode n = elements[r.Next(elements.Count)];
                string what;
                switch (r.Next(6))
                {
                    case 0:
                        n.SetAttribute("data-x", "1");
                        what = "data-x";
                        break;
                    case 1:
                        n.RemoveAttribute("data-x");
                        what = "no data-x";
                        break;
                    case 2 when n.GetAttribute("id") is not "h":
                        n.SetAttribute("id", r.Next(2) == 0 ? "i1" : "i2");
                        what = "id";
                        break;
                    default:
                        string c = classes[r.Next(classes.Length)];
                        n.ClassList.Toggle(c);
                        what = "class " + c;
                        break;
                }

                DocumentCommit commit = doc.Commit();
                if (commit.IsEmpty)
                {
                    continue;
                }

                _ = commit.Snapshot;
                RestyleResult result = styles.Restyle(commit);
                Assert.False(result.FullRecompute);
                DocumentStyles fresh = DocumentStyles.Create(commit.Snapshot.Document);
                foreach (Node e in AllElements(commit.Snapshot.Document.Root))
                {
                    string? diff = result.Styles.GetStyle(e).FirstComputedDifference(fresh.GetStyle(e));
                    Assert.True(diff is null, $"seed {seed} step {step} {what} on <{n.LocalName}>: <{e.LocalName}> #{e.Index} differs in {diff}");
                }

                styles = result.Styles;
            }
        }
    }

    private static IEnumerable<Node> AllElements(Node from)
    {
        foreach (Node c in from.ChildNodes)
        {
            if (!c.IsElement)
            {
                continue;
            }

            yield return c;
            if (!c.ShadowRoot.IsNull)
            {
                foreach (Node s in AllElements(c.ShadowRoot))
                {
                    yield return s;
                }
            }

            foreach (Node d in AllElements(c))
            {
                yield return d;
            }
        }
    }

    private static void Collect(MutableNode parent, List<MutableNode> into)
    {
        for (MutableNode c = parent.FirstChild; !c.IsNull; c = c.NextSibling)
        {
            if (c.Kind == NodeKind.Element)
            {
                into.Add(c);
                Collect(c, into);
            }
        }
    }
}
