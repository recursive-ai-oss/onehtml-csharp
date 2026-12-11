using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using RecursiveAI.OneHtml.Css;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Style;

/// <summary>
/// Whether any rule can style a generated box is decided once per kind from the rule set. The answer for every element must stay what
/// asking the rules element by element gives, and the style cache that computed styles are shared through must hold up under threads.
/// </summary>
public class PseudoKindShortcutTests
{
    private const string Sheet = "li::marker{color:red} .k::before{content:'k'} input::placeholder{color:blue} #nobody::after{content:'n'} li:hover::after{content:'h'}";

    private const string Body =
        "<ul><li class=k>a</li><li>b</li></ul><div style='overflow:auto;height:20px'><p>x</p><p>y</p></div><input placeholder=p><input type=range>" +
        "<details open><summary>s</summary>t</details><button>b</button><meter value=1></meter><textarea placeholder=t></textarea><div id=nobody></div>";

    private static readonly PseudoElementKind[] Kinds = Enum.GetValues<PseudoElementKind>();

    private static Document Parse(string sheet) => Document.Parse(Encoding.UTF8.GetBytes("<!doctype html><style>" + sheet + "</style>" + Body));

    private static IEnumerable<Node> Elements(Document doc) => doc.Root.QuerySelectorAll("*").Where(e => e.LocalName != "style");

    private static string Describe(ComputedStyle? s) => s is null ? "none" : s.GetPropertyValue("content") + "|" + s.GetPropertyValue("color") + "|" + s.GetPropertyValue("display");

    [Fact]
    public void A_rule_that_matches_nothing_does_not_change_what_any_element_gets_for_any_kind()
    {
        // The second sheet has a scroll-button rule of its own, so every scroll-button kind takes the full path; the first does not.
        Document fast = Parse(Sheet);
        Document slow = Parse(Sheet + " #nobody-here::scroll-button(*){color:red}");
        DocumentStyles fastStyles = DocumentStyles.Create(fast);
        DocumentStyles slowStyles = DocumentStyles.Create(slow);
        LiveDocumentStyles fastLive = LiveDocumentStyles.Create(fastStyles);
        LiveDocumentStyles slowLive = LiveDocumentStyles.Create(slowStyles);
        List<Node> a = Elements(fast).ToList();
        List<Node> b = Elements(slow).ToList();
        Assert.Equal(a.Count, b.Count);
        int asked = 0;
        for (int i = 0; i < a.Count; i++)
        {
            foreach (PseudoElementKind kind in Kinds)
            {
                Assert.Equal(Describe(slowStyles.GetPseudoStyle(b[i], kind)), Describe(fastStyles.GetPseudoStyle(a[i], kind)));
                Assert.Equal(Describe(slowLive.GetPseudoStyle(b[i], kind)), Describe(fastLive.GetPseudoStyle(a[i], kind)));
                asked++;
            }
        }

        Assert.True(asked > 500);
    }

    [Fact]
    public void An_author_scroll_button_rule_styles_the_elements_it_matches_and_only_those()
    {
        Document doc = Parse("div::scroll-button(up){content:'^'}");
        DocumentStyles styles = DocumentStyles.Create(doc);
        LiveDocumentStyles live = LiveDocumentStyles.Create(styles);
        Node div = doc.Root.QuerySelectorAll("div")[0];
        Node p = doc.Root.QuerySelectorAll("p")[0];
        Assert.Equal("'^'", styles.GetPseudoStyle(div, PseudoElementKind.ScrollButtonUp)!.GetPropertyValue("content"));
        Assert.Equal("'^'", live.GetPseudoStyle(div, PseudoElementKind.ScrollButtonUp)!.GetPropertyValue("content"));
        Assert.Null(styles.GetPseudoStyle(p, PseudoElementKind.ScrollButtonUp));
        Assert.Null(styles.GetPseudoStyle(div, PseudoElementKind.ScrollButtonDown));
        Assert.Null(live.GetPseudoStyle(div, PseudoElementKind.ScrollButtonDown));
    }

    [Fact]
    public void A_scroll_button_nobody_styles_has_no_style_and_a_value_that_is_not_a_kind_still_throws()
    {
        Document doc = Parse(Sheet);
        DocumentStyles styles = DocumentStyles.Create(doc);
        LiveDocumentStyles live = LiveDocumentStyles.Create(styles);
        Node div = doc.Root.QuerySelectorAll("div")[0];
        foreach (PseudoElementKind kind in Kinds.Where(k => k >= PseudoElementKind.ScrollButtonUp && k <= PseudoElementKind.ScrollButtonNext))
        {
            Assert.Null(styles.GetPseudoStyle(div, kind));
            Assert.Null(live.GetPseudoStyle(div, kind));
        }

        Assert.Throws<ArgumentOutOfRangeException>(() => styles.GetPseudoStyle(div, (PseudoElementKind)200));
        Assert.Throws<ArgumentOutOfRangeException>(() => live.GetPseudoStyle(div, (PseudoElementKind)200));
    }

    [Fact]
    public void Styles_asked_for_from_many_threads_equal_the_ones_asked_for_in_order()
    {
        var sb = new StringBuilder("<style>.a{color:red}.b{color:blue;width:10px}.c{margin:3px}</style>");
        for (int i = 0; i < 4000; i++)
        {
            sb.Append("<div class='").Append((char)('a' + (i % 3))).Append("' style='height:").Append(i % 17).Append("px'>x</div>");
        }

        Document one = Document.Parse(Encoding.UTF8.GetBytes(sb.ToString()));
        Document many = Document.Parse(Encoding.UTF8.GetBytes(sb.ToString()));
        DocumentStyles inOrder = DocumentStyles.Create(one);
        DocumentStyles together = DocumentStyles.Create(many);
        Node[] a = one.Root.QuerySelectorAll("div").ToArray();
        Node[] b = many.Root.QuerySelectorAll("div").ToArray();
        string[] expected = a.Select(n => inOrder.GetStyle(n).GetPropertyValue("color") + "|" + inOrder.GetStyle(n).GetPropertyValue("height") + "|" + inOrder.GetStyle(n).GetPropertyValue("width")).ToArray();
        var got = new string[b.Length];
        Parallel.For(0, b.Length, new ParallelOptions { MaxDegreeOfParallelism = 8 }, i =>
        {
            ComputedStyle s = together.GetStyle(b[i]);
            got[i] = s.GetPropertyValue("color") + "|" + s.GetPropertyValue("height") + "|" + s.GetPropertyValue("width");
        });
        Assert.Equal(expected, got);
        // Equal styles are still shared: 3 classes x 17 heights, not one per element.
        Assert.Same(inOrder.GetStyle(a[0]), inOrder.GetStyle(a[51]));
    }
}
