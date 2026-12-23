using System;
using System.Collections.Generic;
using System.Text;
using RecursiveAI.OneHtml.Css;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Style;

/// <summary>
/// Elements and text inserted, removed and moved among siblings, alone and in batches, on pages whose sheets read positions (first/last/only, nth-*,
/// the sibling combinators, :empty, :has()): the styles of the restyle must equal those of a fresh document, and a list whose sheet reads no position
/// beyond its ends must restyle only what the edit touches.
/// </summary>
public class StructuralGapRestyleTests
{
    private static readonly string[] Rules =
    [
        "li:first-child{color:red}", "li:last-child{background-color:blue}", "li:only-child{opacity:.5}", ":first-child{margin-left:3px}", ":last-child{margin-right:4px}",
        "li:nth-child(2n){color:green}", "li:nth-child(3){font-size:20px}", "li:nth-last-child(2){font-weight:bold}", "p:nth-of-type(odd){color:blue}",
        "span:nth-last-of-type(1){color:red}", "b:first-of-type{color:green}", "i:last-of-type{color:blue}", "p:only-of-type{opacity:.4}",
        ".a + .b{color:red}", ".a ~ .c{color:green}", "li + li{margin-top:2px}", "div:empty{background-color:red}", "ul:empty ~ p{color:blue}",
        "li:last-child a{color:red}", "li:first-child > a{color:blue}", "ul li:nth-child(2n+1) span{color:green}", ".box:not(:empty) > b{color:red}",
        ".a:nth-child(2) ~ .b a{color:red}", ":is(li, p):first-child{color:green}", "li:not(:last-child){border-bottom-width:1px}",
        "div > :nth-child(2 of .a){color:red}", "ul a{color:red}", "div > li{color:blue}", ".box b{color:green}", "ul > .b span{color:red}", ".b{font-size:2em} .b > span{font-size:.5em}",
    ];

    private static readonly string[] HasRules =
    [
        "ul:has(li:last-child.a){color:red}", ".box:has(> b + i){color:green}", "li:has(+ .b){color:blue}", "ul:has(li:nth-child(3)){opacity:.6}", ".c:has(~ .a){color:red}",
        "div:has(p:only-child){color:green}",
    ];

    private static readonly string[] Fragments =
    [
        "<li class=a><a href=/1>1</a></li>", "<li class=b><span>s</span></li>", "<li>plain</li>", "<p class=c>p</p>", "<b>b</b>", "<i>i</i>", "<span class=a>x</span>",
        "<div class=box><b>1</b><i>2</i></div>", "<div></div>", "<ul></ul>",
    ];

    private static string Page(Random r, bool has)
    {
        string[] pool = has ? [.. Rules, .. HasRules] : Rules;
        var sb = new StringBuilder("<!DOCTYPE html><html><head><style>");
        for (int i = 0, n = 4 + r.Next(8); i < n; i++)
        {
            sb.Append(pool[r.Next(pool.Length)]).Append('\n');
        }

        sb.Append("</style></head><body>");
        for (int g = 0, groups = 2 + r.Next(2); g < groups; g++)
        {
            sb.Append(g % 2 == 0 ? "<ul>" : "<div class=box>");
            for (int i = 0, n = r.Next(7); i < n; i++)
            {
                sb.Append(Fragments[r.Next(Fragments.Length)]);
                if (r.Next(4) == 0)
                {
                    sb.Append(r.Next(2) == 0 ? " " : "<!--c-->");
                }
            }

            sb.Append(g % 2 == 0 ? "</ul>" : "</div>");
            if (r.Next(2) == 0)
            {
                sb.Append("<p class=c>tail</p>");
            }
        }

        return sb.Append("</body></html>").ToString();
    }

    private static void Collect(MutableNode parent, List<MutableNode> into)
    {
        for (MutableNode c = parent.FirstChild; !c.IsNull; c = c.NextSibling)
        {
            into.Add(c);
            Collect(c, into);
        }
    }

    private static bool Inside(MutableNode n, MutableNode ancestor)
    {
        for (MutableNode p = n; !p.IsNull; p = p.Parent)
        {
            if (p.Key == ancestor.Key)
            {
                return true;
            }
        }

        return false;
    }

    private static MutableNode Fragment(MutableDocument doc, Random r)
    {
        switch (r.Next(6))
        {
            case 0:
                return doc.CreateTextNode(r.Next(2) == 0 ? "t" : "");
            case 1:
                return doc.CreateComment("k");
            default:
            {
                MutableNode holder = doc.CreateElement("div");
                holder.SetInnerHtml(Fragments[r.Next(Fragments.Length)]);
                MutableNode n = holder.FirstChild;
                holder.RemoveChild(n);
                return n;
            }
        }
    }

    private static void Edit(MutableDocument doc, Random r)
    {
        var all = new List<MutableNode>();
        Collect(doc.DocumentElement.LastChild, all);
        var elements = all.FindAll(n => n.Kind == NodeKind.Element);
        elements.Add(doc.DocumentElement.LastChild);
        switch (r.Next(4))
        {
            case 0:
            case 1:
            {
                MutableNode parent = elements[r.Next(elements.Count)];
                MutableNode n = Fragment(doc, r);
                var kids = new List<MutableNode>();
                for (MutableNode c = parent.FirstChild; !c.IsNull; c = c.NextSibling)
                {
                    kids.Add(c);
                }

                int at = r.Next(kids.Count + 1);
                if (at == kids.Count)
                {
                    parent.AppendChild(n);
                }
                else
                {
                    parent.InsertBefore(n, kids[at]);
                }

                break;
            }

            case 2:
            {
                if (all.Count > 0)
                {
                    all[r.Next(all.Count)].Remove();
                }

                break;
            }

            default:
            {
                if (all.Count == 0)
                {
                    break;
                }

                MutableNode n = all[r.Next(all.Count)];
                MutableNode parent = elements[r.Next(elements.Count)];
                if (Inside(parent, n))
                {
                    break;
                }

                var kids = new List<MutableNode>();
                for (MutableNode c = parent.FirstChild; !c.IsNull; c = c.NextSibling)
                {
                    if (c.Key != n.Key)
                    {
                        kids.Add(c);
                    }
                }

                int at = r.Next(kids.Count + 1);
                if (at == kids.Count)
                {
                    parent.AppendChild(n);
                }
                else
                {
                    parent.InsertBefore(n, kids[at]);
                }

                break;
            }
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Random_structural_edits_restyle_to_what_a_fresh_document_gets(bool has)
    {
        int incremental = 0, steps = 0;
        for (int seed = 0; seed < 150; seed++)
        {
            var r = new Random(seed * 2 + (has ? 1 : 0));
            string html = Page(r, has);
            MutableDocument doc = MutableDocument.Parse(html);
            WorkingSnapshot snap = doc.Snapshot();
            DocumentStyles styles = DocumentStyles.Create(snap.Document);
            styles.ComputeAll();
            for (int step = 0; step < 25; step++)
            {
                for (int k = 0, n = 1 + r.Next(3); k < n; k++)
                {
                    Edit(doc, r);
                }

                DocumentCommit commit = doc.Commit();
                if (commit.IsEmpty)
                {
                    continue;
                }

                _ = commit.Snapshot;
                RestyleResult rr = styles.Restyle(commit);
                steps++;
                if (!rr.FullRecompute)
                {
                    incremental++;
                }

                DocumentStyles fresh = DocumentStyles.Create(commit.Snapshot.Document);
                foreach (Node e in commit.Snapshot.Document.Root.DescendantElements)
                {
                    string? diff = rr.Styles.GetStyle(e).FirstComputedDifference(fresh.GetStyle(e));
                    Assert.True(diff is null, $"seed {seed} step {step}: <{e.LocalName}> #{e.Index} differs in {diff}\n{html}\n{commit.Snapshot.Document.Source.Text}");
                }

                styles = rr.Styles;
            }
        }

        Assert.True(incremental > steps / 2, $"incremental {incremental} of {steps}");
    }

    [Fact]
    public void A_row_added_to_a_list_that_reads_only_its_ends_restyles_the_row_and_its_neighbours()
    {
        var sb = new StringBuilder("<style>li:first-child{color:red} li:last-child{color:blue} li{margin:1px}</style><ul id=u>");
        for (int i = 0; i < 2000; i++)
        {
            sb.Append("<li>").Append(i).Append("</li>");
        }

        MutableDocument doc = MutableDocument.Parse(sb.Append("</ul>").ToString());
        DocumentStyles styles = DocumentStyles.Create(doc.Snapshot().Document);
        styles.ComputeAll();
        MutableNode ul = doc.GetElementById("u");
        MutableNode li = doc.CreateElement("li");
        li.AppendChild(doc.CreateTextNode("new"));
        ul.InsertBefore(li, ul.FirstChild.NextSibling.NextSibling);
        DocumentCommit commit = doc.Commit();
        _ = commit.Snapshot;
        RestyleResult rr = styles.Restyle(commit);
        Assert.False(rr.FullRecompute);
        Assert.True(rr.RestyledElements.Count <= 6, "restyled " + rr.RestyledElements.Count);

        ul.LastChild.Remove();
        commit = doc.Commit();
        _ = commit.Snapshot;
        RestyleResult rr2 = rr.Styles.Restyle(commit);
        Assert.True(rr2.RestyledElements.Count <= 6, "restyled " + rr2.RestyledElements.Count);

        ul.AppendChild(doc.CreateTextNode("text"));
        commit = doc.Commit();
        _ = commit.Snapshot;
        RestyleResult rr3 = rr2.Styles.Restyle(commit);
        Assert.True(rr3.RestyledElements.Count <= 2, "restyled " + rr3.RestyledElements.Count);
    }
}
