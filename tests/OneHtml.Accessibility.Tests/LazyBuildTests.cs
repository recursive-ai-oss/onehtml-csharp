using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using RecursiveAI.OneHtml.Css;
using RecursiveAI.OneHtml.Editing;
using Xunit;

namespace RecursiveAI.OneHtml.Accessibility.Tests;

/// <summary>
/// A tree built lazily (each node's role, name, states and findings worked out when first read) says exactly what an eager build says for every
/// read: in any order, in part, from several threads, and after edits that patch it.
/// </summary>
public sealed class LazyBuildTests
{
    private static readonly AccessibilityOptions Eager = new() { LazyBuildThreshold = int.MaxValue };
    private static readonly AccessibilityOptions Lazy = new() { LazyBuildThreshold = 0 };

    private static AccessibilityTree Build(Document doc, DocumentStyles styles, AccessibilityOptions options) =>
        AccessibilityTree.Build(doc, styles, null, options);

    // The extra fixtures: the features a lazy build has to get right across nodes.
    private static readonly string[] Fixtures =
    [
        "<ul><li>a<li aria-posinset=7>b<li>c</ul><ol><li>x<li aria-setsize=40>y</ol><div role=listbox><div role=option>o1</div><div role=option aria-setsize=-1>o2</div></div>",
        "<form><input type=radio name=r id=r1><input type=radio name=r id=r2 checked><input type=radio name=q></form><input type=radio name=r><div role=radiogroup><div role=radio>a</div><div role=radio>b</div></div>",
        "<label for=c1>First <b>one</b></label><input id=c1 type=checkbox><label>Second <input id=c2 type=checkbox> two</label><label for=c3>Third</label><input id=c3 type=radio><label for=t1>Text</label><input id=t1>",
        "<table><caption>c</caption><thead><tr><th>a<th colspan=2>b</thead><tbody><tr><td rowspan=2>1<td>2<td>3<tr><td>4<td>5</tbody><tfoot><tr><td>f</tfoot></table><div role=grid aria-rowcount=50><div role=row aria-rowindex=7><div role=gridcell>x</div><div role=gridcell aria-colindex=4>y</div></div><div role=row><div role=gridcell>z</div></div></div>",
        "<table><tr><td><table><tr><td>in<td>side</table><td>after</table><table role=none><tr><td>layout</table>",
        "<svg id=s1><g><path d='l1 1'/></g></svg><svg id=s2 aria-label=named></svg><svg id=s3><text>hi</text></svg><svg><svg><title>t</title></svg></svg>",
        "<select><option>a<option selected>b<optgroup label=g><option>c</optgroup></select><select multiple><option>1<option selected>2</select><div role=combobox aria-expanded=false><div role=option>z</div></div>",
        "<div role=tree><div role=treeitem aria-expanded=true>a<div role=group><div role=treeitem>b<div role=group><div role=treeitem>c</div></div></div></div></div></div>",
        "<div role=tablist><button role=tab>1</button><button role=tab aria-selected=true>2</button></div><div role=feed><article>a</article><article>b</article></div><div role=menu><div role=menuitem>m<div role=group><div role=menuitem>n</div></div></div></div>",
        "<div id=o aria-owns='z y'><span>own</span></div><ul id=p><li id=y>y<li id=z>z</ul><div aria-owns=nothere></div><div role=list></div><div role=table></div>",
        "<fieldset disabled><legend>L</legend><input id=a><button>b</button><fieldset><input id=c></fieldset></fieldset><div aria-disabled=true><a href=/x>l</a><span tabindex=0>t</span></div>",
        "<input autofocus id=a1 disabled><button autofocus id=a2>second</button><input autofocus id=a3><div autofocus tabindex=0>d</div>",
        "<style>li::before{content:counter(item) '. ';counter-increment:item} ul{counter-reset:item} p::after{content:' end'} .u{text-transform:uppercase}</style><ul><li>one<li>two</ul><p>para</p><a class=u href=/x>up</a>",
        "<div hidden>hidden<a href=/x>l</a></div><div aria-hidden=true><button>b</button><input id=ah></div><p style='display:none'>x</p><span style='visibility:hidden'>v</span><div inert><button>i</button></div><details><summary>s</summary>body</details>",
        "<a href=/x><svg><title>icon</title></svg>link</a><button><img alt=pic src=a.png>go</button><h2><span>head</span><b>ing</b></h2><div title=ttl>generic</div><div aria-label=lbl>lab</div><aside>unnamed</aside><section><aside>n</aside></section><aside aria-label=a>named</aside>",
    ];

    // ---- a page of random markup ----

    private static readonly string[] Tags =
    [
        "div", "div", "span", "span", "p", "a", "button", "ul", "ol", "li", "li", "li", "table", "thead", "tbody", "tfoot", "tr", "tr", "td", "td", "th",
        "h1", "h3", "label", "input", "input", "select", "option", "optgroup", "textarea", "fieldset", "legend", "details", "summary", "nav", "main", "aside",
        "section", "article", "form", "svg", "g", "path", "title", "img", "dl", "dt", "dd", "b", "i", "br", "dialog", "figure", "figcaption", "caption", "datalist",
    ];

    private static readonly string[] Roles =
    [
        "list", "listitem", "option", "listbox", "tab", "tablist", "treeitem", "tree", "group", "radio", "radiogroup", "row", "cell", "gridcell", "grid", "rowgroup",
        "menu", "menuitem", "feed", "article", "none", "presentation", "checkbox", "button", "link", "heading", "region", "img", "combobox", "status", "alert", "table",
        "columnheader", "rowheader", "treegrid", "menubar", "toolbar", "separator", "slider", "textbox", "generic", "banner", "complementary",
    ];

    private static readonly string[] InputTypes = ["text", "checkbox", "radio", "radio", "submit", "search", "number", "password", "range", "hidden", "button", "file", "date"];

    private static string RandomPage(Random rng, int budget)
    {
        var sb = new StringBuilder("<!DOCTYPE html><html><head><title>Random</title><style>");
        sb.Append("p::before{content:'<< '} div.c1::before{content:attr(title)} .c2{display:none} .c3{visibility:hidden} .u{text-transform:uppercase} span.blk{display:block}");
        if (rng.Next(3) == 0)
        {
            sb.Append(" li::before{content:counter(item) '. ';counter-increment:item} ul{counter-reset:item}");
        }

        sb.Append("</style></head><body>");
        int ids = Math.Max(4, budget / 3);
        int remaining = budget;
        while (remaining > 0)
        {
            Element(sb, rng, ids, 0, ref remaining);
        }

        return sb.Append("</body></html>").ToString();
    }

    private static void Element(StringBuilder sb, Random rng, int ids, int depth, ref int remaining)
    {
        remaining--;
        if (rng.Next(7) == 0)
        {
            sb.Append(Words[rng.Next(Words.Length)]).Append(' ');
            return;
        }

        string tag = Tags[rng.Next(Tags.Length)];
        sb.Append('<').Append(tag);
        if (rng.Next(3) == 0)
        {
            sb.Append(" id=n").Append(rng.Next(ids));
        }

        if (rng.Next(4) == 0)
        {
            sb.Append(" role=").Append(Roles[rng.Next(Roles.Length)]);
        }

        if (tag == "input")
        {
            sb.Append(" type=").Append(InputTypes[rng.Next(InputTypes.Length)]);
            if (rng.Next(3) == 0)
            {
                sb.Append(" name=g").Append(rng.Next(3));
            }
        }

        if ((tag is "label" or "input" or "button" or "a") && rng.Next(3) == 0)
        {
            sb.Append(rng.Next(2) == 0 ? " for=n" : " aria-labelledby=n").Append(rng.Next(ids));
        }

        if (rng.Next(9) == 0)
        {
            sb.Append(" aria-describedby=n").Append(rng.Next(ids)).Append(" aria-controls=n").Append(rng.Next(ids));
        }

        if (rng.Next(30) == 0)
        {
            sb.Append(" aria-owns=\"n").Append(rng.Next(ids)).Append(" n").Append(rng.Next(ids)).Append('"');
        }

        switch (rng.Next(22))
        {
            case 0: sb.Append(" aria-label=lbl").Append(rng.Next(9)); break;
            case 1: sb.Append(" aria-hidden=true"); break;
            case 2: sb.Append(" hidden"); break;
            case 3: sb.Append(" class=c2"); break;
            case 4: sb.Append(" class=c3"); break;
            case 5: sb.Append(" aria-posinset=").Append(rng.Next(1, 9)).Append(" aria-setsize=").Append(rng.Next(-1, 30)); break;
            case 6: sb.Append(" aria-level=").Append(rng.Next(1, 5)); break;
            case 7: sb.Append(" disabled aria-disabled=true"); break;
            case 8: sb.Append(" tabindex=").Append(rng.Next(-1, 3)); break;
            case 9: sb.Append(" autofocus"); break;
            case 10: sb.Append(" title=ttl").Append(rng.Next(5)); break;
            case 11: sb.Append(" aria-rowindex=").Append(rng.Next(1, 20)).Append(" aria-colindex=").Append(rng.Next(1, 5)); break;
            case 12: sb.Append(" colspan=").Append(rng.Next(0, 4)).Append(" rowspan=").Append(rng.Next(0, 4)); break;
            case 13: sb.Append(" aria-rowcount=").Append(rng.Next(-1, 99)).Append(" aria-colcount=").Append(rng.Next(-1, 9)); break;
            case 14: sb.Append(" aria-live=polite aria-busy=").Append(rng.Next(2) == 0 ? "true" : "false"); break;
            case 15: sb.Append(" contenteditable"); break;
            case 16: sb.Append(" aria-expanded=true aria-selected=true aria-checked=mixed"); break;
            case 17: sb.Append(" class=c1 title=pseudo"); break;
            case 18: sb.Append(" class=u"); break;
            case 19: sb.Append(" inert"); break;
            default: break;
        }

        sb.Append('>');
        if (tag is "br" or "img" or "input" or "path")
        {
            return;
        }

        int kids = depth > 7 ? 0 : rng.Next(0, 5);
        for (int k = 0; k < kids && remaining > 0; k++)
        {
            Element(sb, rng, ids, depth + 1, ref remaining);
        }

        sb.Append("</").Append(tag).Append('>');
    }

    private static readonly string[] Words = ["alpha", "beta", "x", "Name", "  ", "gamma delta", "1", "Go"];

    // ---- reads ----

    private static readonly Func<AxNode, string>[] Reads =
    [
        n => n.Role + "/" + n.AriaRole?.Name + "/" + n.RoleOrigin + "/" + n.InternalRole,
        n => n.IsIgnored + "[" + string.Join(",", n.IgnoredReasons) + "]",
        n => n.Name.Value + "/" + n.Name.Source + "/" + n.Name.Attribute,
        n => n.Description.Value + "/" + n.Description.Source,
        n => n.States.PosInSet + "/" + n.States.SetSize + "/" + n.States.Level + "/" + n.States.Disabled + "/" + n.States.Editable + "/" + n.States.Checked + "/" + n.States.Selected,
        n => n.States.RowIndex + "/" + n.States.ColIndex + "/" + n.States.RowCount + "/" + n.States.ColCount + "/" + n.States.RowSpan + "/" + n.States.ColSpan,
        n => string.Join(";", n.Relations.Select(r => r.Kind + "=" + string.Join(",", r.Targets.Select(t => t.Id)) + "!" + string.Join(",", r.BrokenIds))),
        n => n.Focus.IsFocusable + "/" + n.Focus.TabIndex + "/" + n.Focus.SequentialIndex,
        n => string.Join(";", n.Diagnostics.Select(d => d.Kind + "/" + d.Message)),
        n => n.Parent?.Id + "/" + string.Join(",", n.Children.Select(c => c.Id)),
        n => n.LiveRegion?.Id + "/" + n.ContainerBusy,
        n => n.Hidden.Reasons + "/" + n.Id + "/" + n.Kind,
    ];

    private static void Compare(AccessibilityTree eager, AccessibilityTree lazy, Random rng, int reads, string what)
    {
        IReadOnlyList<AxNode> e = eager.Nodes;
        IReadOnlyList<AxNode> l = lazy.Nodes;
        Assert.Equal(e.Count, l.Count);
        for (int i = 0; i < reads; i++)
        {
            int at = rng.Next(e.Count);
            Func<AxNode, string> read = Reads[rng.Next(Reads.Length)];
            Assert.True(read(e[at]) == read(l[at]), what + ": node " + at + " read " + Array.IndexOf(Reads, read) + ": eager " + read(e[at]) + " lazy " + read(l[at]));
        }
    }

    private static void Same(AccessibilityTree eager, AccessibilityTree lazy, string what)
    {
        string a = TreeDump.Of(eager);
        string b = TreeDump.Of(lazy);
        Assert.True(a == b, what + ": " + TreeDump.FirstDifference(a, b));
    }

    // ---- tests ----

    [Fact]
    public void Fixtures_read_the_same_whole()
    {
        foreach ((string name, string html) in RealisticPages.All.Concat(Fixtures.Select((f, i) => ("fixture" + i, f))))
        {
            Document doc = Document.Parse(html);
            DocumentStyles styles = DocumentStyles.Create(doc);
            Same(Build(doc, styles, Eager), Build(doc, styles, Lazy), name);
        }
    }

    [Fact]
    public void Fixtures_read_the_same_in_any_order_and_in_part()
    {
        foreach ((string name, string html) in RealisticPages.All.Concat(Fixtures.Select((f, i) => ("fixture" + i, f))))
        {
            Document doc = Document.Parse(html);
            DocumentStyles styles = DocumentStyles.Create(doc);
            AccessibilityTree eager = Build(doc, styles, Eager);
            for (int seed = 0; seed < 6; seed++)
            {
                var rng = new Random(seed * 31 + name.Length);
                AccessibilityTree lazy = Build(doc, styles, Lazy);
                Compare(eager, lazy, rng, 5 + rng.Next(60), name + " seed " + seed);
                if (seed % 2 == 0)
                {
                    // The diagnostics of the whole tree and the whole dump after some of it was read.
                    Assert.Equal(eager.Diagnostics.Count, lazy.Diagnostics.Count);
                    Same(eager, lazy, name + " seed " + seed + " after partial reads");
                }
            }
        }
    }

    [Fact]
    public void Random_pages_read_the_same()
    {
        for (int seed = 0; seed < 120; seed++)
        {
            var rng = new Random(seed);
            string html = RandomPage(rng, 60 + rng.Next(300));
            Document doc = Document.Parse(html);
            DocumentStyles styles = DocumentStyles.Create(doc);
            AccessibilityTree eager = Build(doc, styles, Eager);
            AccessibilityTree partial = Build(doc, styles, Lazy);
            Compare(eager, partial, rng, 80, "seed " + seed + " partial");
            Same(eager, partial, "seed " + seed + " partial then whole");
            Same(eager, Build(doc, styles, Lazy), "seed " + seed);
        }
    }

    [Fact]
    public void Random_pages_read_the_same_from_several_threads()
    {
        for (int seed = 200; seed < 215; seed++)
        {
            var rng = new Random(seed);
            Document doc = Document.Parse(RandomPage(rng, 300));
            DocumentStyles styles = DocumentStyles.Create(doc);
            AccessibilityTree eager = Build(doc, styles, Eager);
            AccessibilityTree lazy = Build(doc, styles, Lazy);
            Parallel.For(0, 8, new ParallelOptions { MaxDegreeOfParallelism = 8 }, t =>
            {
                var r = new Random(seed * 100 + t);
                Compare(eager, lazy, r, 400, "thread " + t);
            });
            Same(eager, lazy, "seed " + seed + " threads");
        }
    }

    [Fact]
    public void Random_edits_to_a_partly_read_lazy_tree_give_the_eager_tree()
    {
        for (int seed = 300; seed < 330; seed++)
        {
            var rng = new Random(seed);
            Document doc = Document.Parse(RandomPage(rng, 200 + rng.Next(200)));
            DocumentStyles styles = DocumentStyles.Create(doc);
            AccessibilityTree eager = Build(doc, styles, Eager);
            AccessibilityTree lazy = Build(doc, styles, Lazy);
            for (int step = 0; step < 14; step++)
            {
                Compare(eager, lazy, rng, 1 + rng.Next(40), "seed " + seed + " step " + step + " before the edit");
                List<Edit> edits = RandomEdits.Next(doc, rng, 1 + rng.Next(3));
                EditResult result = doc.Apply(edits);
                if (!result.Succeeded)
                {
                    continue;
                }

                RestyleResult restyle = styles.Restyle(result);
                AccessibilityTree nextEager = eager.Update(result, restyle);
                AccessibilityTree nextLazy = lazy.Update(result, restyle);
                doc = result.Document!;
                styles = restyle.Styles;
                eager = nextEager;
                lazy = nextLazy;
                Compare(eager, lazy, rng, 30, "seed " + seed + " step " + step + " after the edit");
                if (step % 5 == 4)
                {
                    Same(eager, lazy, "seed " + seed + " step " + step);
                }
            }

            Same(eager, lazy, "seed " + seed + " end");
        }
    }

    [Fact]
    public void A_build_that_could_spend_the_name_budget_is_eager_so_the_limit_falls_where_it_did()
    {
        var rng = new Random(5);
        Document doc = Document.Parse(RandomPage(rng, 400));
        DocumentStyles styles = DocumentStyles.Create(doc);
        var small = new AccessibilityOptions { LazyBuildThreshold = 0, MaxNameWork = 3000 };
        var smallEager = new AccessibilityOptions { LazyBuildThreshold = int.MaxValue, MaxNameWork = 3000 };
        Same(Build(doc, styles, smallEager), Build(doc, styles, small), "limit");
    }

    [Fact]
    public void A_big_table_reads_the_same_and_its_first_rows_do_not_need_the_rest()
    {
        var sb = new StringBuilder("<!DOCTYPE html><html><head><title>t</title></head><body><table><caption>Rows</caption><thead><tr><th>Id<th>Name</thead><tbody>");
        for (int i = 0; i < 4000; i++)
        {
            sb.Append("<tr><td>").Append(i).Append("<td><a href=/p/").Append(i).Append(">Open ").Append(i).Append("</a>");
        }

        sb.Append("</tbody></table><ul>");
        for (int i = 0; i < 2000; i++)
        {
            sb.Append("<li>item ").Append(i);
        }

        sb.Append("</ul></body></html>");
        Document doc = Document.Parse(sb.ToString());
        DocumentStyles styles = DocumentStyles.Create(doc);
        AccessibilityTree eager = Build(doc, styles, Eager);
        AccessibilityTree lazy = AccessibilityTree.Build(doc, styles);
        Assert.Equal(eager.Nodes.Count, lazy.Nodes.Count);
        Compare(eager, lazy, new Random(1), 500, "big table");
        Same(eager, lazy, "big table whole");
    }
}
