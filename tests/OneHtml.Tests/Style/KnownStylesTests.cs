using System.Linq;
using System.Text;
using RecursiveAI.OneHtml.Css;
using RecursiveAI.OneHtml.Dom;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Style;

/// <summary>An element whose parent style and rules are those of an earlier one takes its style, and no other element does.</summary>
public class KnownStylesTests
{
    [Fact]
    public void Repeated_elements_take_the_first_style()
    {
        var html = new StringBuilder("<!doctype html><style>li { color: red } .a { width: 1px }</style><ul>");
        for (int i = 0; i < 100; i++)
        {
            html.Append("<li class=a style='height: 2px' data-n=").Append(i).Append("></li>");
        }

        Document doc = Document.Parse(html.Append("</ul>").ToString());
        DocumentStyles styles = DocumentStyles.Create(doc, null);
        RestyleWork.Known = 0;
        foreach (Node li in doc.DocumentElement.QuerySelectorAll("li"))
        {
            Assert.Equal("2px", styles.GetStyle(li).GetPropertyValue("height"));
        }

        Assert.Equal(99, RestyleWork.Known);
    }

    // Alike by parent and tag, and different in what a style can read of an element or of where it is.
    private const string Page =
        "<!doctype html><style>"
        + ":root { --gap: 3px; --w: attr(data-w px, 7px) }"
        + "p { margin-left: var(--gap) }"
        + ".attr { width: attr(data-w px, 9px) }"
        + ".custom { --mine: attr(data-w px, 4px); height: var(--mine) }"
        + ".env { padding-left: env(safe-area-inset-left, 5px) }"
        + ".box { container-type: inline-size; width: 100px } .wide { width: 300px } .cq { width: 10cqw }"
        + "@container (min-width: 200px) { .box p { color: blue } }"
        + "svg * { position: absolute }"
        + ".part { display: contents }"
        + "li:first-child { color: green } li:nth-child(3) { color: olive } li + li { top: 1px } li:has(b) { left: 2px }"
        + ".a.b { z-index: 1 } .b { z-index: 2 } #one { z-index: 3 }"
        + ".rtl { direction: rtl } .logical { margin-inline-start: 8px }"
        + ".back { color: revert-layer; display: revert }"
        + ".var { writing-mode: var(--none, vertical-rl); margin-block-start: 6px }"
        + "</style>"
        + "<p class=attr data-w=1></p><p class=attr data-w=2></p><p class=attr></p>"
        + "<p class=custom data-w=1></p><p class=custom data-w=2></p>"
        + "<p class=env></p><p class=env></p>"
        + "<div class=box><p></p><p class=cq></p></div><div class='box wide'><p></p><p class=cq></p></div>"
        + "<svg><svg></svg><g></g><foreignObject></foreignObject></svg><svg><g></g></svg>"
        + "<ul><li></li><li></li><li></li><li><b></b></li><li></li></ul>"
        + "<p class=a></p><p class=b></p><p class='a b'></p><p id=one></p>"
        + "<div class=rtl><p class=logical></p></div><div><p class=logical></p></div>"
        + "<p class=back></p><span class=back></span>"
        + "<p class=var></p><p class=var></p>"
        + "<p width=5></p><img width=5><img width=5><img width=6><p align=center></p><p align=right></p>"
        + "<p style='color: red'></p><p style='color: red'></p><p style='color: lime'></p>"
        + "<div><template shadowrootmode=open><style>p { color: teal } ::slotted(p) { top: 4px } :host { left: 1px }</style><p></p><p></p><slot></slot></template><p></p><p></p></div>"
        + "<div><template shadowrootmode=open><style>p { color: navy }</style><p></p><slot></slot></template><p></p></div>";

    [Fact]
    public void Styles_equal_those_cascaded_one_by_one()
    {
        Document doc = Document.Parse(Page);
        DocumentStyles styles = DocumentStyles.Create(doc, null);
        DocumentStyles each = DocumentStyles.Create(doc, null, new StyleSourceOptions { ValueCacheCapacity = 0 });
        foreach (Node e in doc.DocumentElement.FlatDescendants)
        {
            if (!e.IsElement)
            {
                continue;
            }

            ComputedStyle expected = each.GetStyle(e), actual = styles.GetStyle(e);
            foreach (string name in PropertyTable.All.Select(p => p.Name).Append("--mine").Append("--gap"))
            {
                string want = expected.GetPropertyValue(name), got = actual.GetPropertyValue(name);
                Assert.True(want == got, $"{e.LocalName} {e.GetAttribute("class")} {name}: {want} but {got}");
            }
        }
    }

    [Fact]
    public void A_tree_with_its_own_keyframes_keeps_its_style_attributes_apart()
    {
        const string item = "<p style='animation-name: move'></p>";
        Document doc = Document.Parse("<!doctype html><style>@keyframes move { to { top: 1px } } p { color: red }</style>" + item + item
            + "<div><template shadowrootmode=open><style>@keyframes move { to { top: 2px } } p { color: red }</style>" + item + item + "</template></div>");
        DocumentStyles styles = DocumentStyles.Create(doc, null);
        DocumentStyles each = DocumentStyles.Create(doc, null, new StyleSourceOptions { ValueCacheCapacity = 0 });
        foreach (Node e in doc.DocumentElement.FlatDescendants)
        {
            if (e.IsElement && e.LocalName == "p")
            {
                Assert.Equal(each.GetStyle(e).AnimationScope, styles.GetStyle(e).AnimationScope);
            }
        }
    }

    [Fact]
    public void Overridden_custom_properties_reach_only_their_element()
    {
        Document doc = Document.Parse("<!doctype html><style>p { width: var(--w, 1px) }</style><p></p><p></p><p></p>");
        DocumentStyles styles = DocumentStyles.Create(doc, null);
        Node first = doc.DocumentElement.QuerySelector("p"), second = first.NextSibling, third = second.NextSibling;
        Assert.Equal("1px", styles.GetStyle(first).GetPropertyValue("width"));
        var overrides = new CustomPropertyOverrides();
        overrides.Set(second, "--w", "5px");
        Assert.Equal("5px", styles.GetStyle(second, overrides).GetPropertyValue("width"));
        Assert.Equal("1px", styles.GetStyle(third).GetPropertyValue("width"));
        Assert.Equal("1px", styles.GetStyle(second).GetPropertyValue("width"));
    }

    // A limit on matching is charged for each element before its style is looked up, so it is passed at the same element.
    [Fact]
    public void A_limit_is_passed_at_the_same_element()
    {
        var html = new StringBuilder("<!doctype html><style>p { color: red; width: 1px }</style>");
        for (int i = 0; i < 50; i++)
        {
            html.Append("<p></p>");
        }

        Document doc = Document.Parse(html.ToString());
        int partial = 0;
        var seen = new StringBuilder();
        for (long limit = 1000; limit <= 64000; limit += 1000)
        {
            var shared = new StyleSourceOptions { MaxMatchSteps = limit, MatchLimitBehavior = MatchLimitBehavior.StopRules };
            var unshared = new StyleSourceOptions { MaxMatchSteps = limit, MatchLimitBehavior = MatchLimitBehavior.StopRules, ValueCacheCapacity = 0 };
            DocumentStyles styles = DocumentStyles.Create(doc, null, shared);
            DocumentStyles each = DocumentStyles.Create(doc, null, unshared);
            int styled = 0, total = 0;
            foreach (Node p in doc.DocumentElement.QuerySelectorAll("p"))
            {
                string width = styles.GetStyle(p).GetPropertyValue("width");
                Assert.Equal(each.GetStyle(p).GetPropertyValue("width"), width);
                styled += width == "1px" ? 1 : 0;
                total++;
            }

            partial += styled > 0 && styled < total ? 1 : 0;
            seen.Append(limit).Append(':').Append(styled).Append('/').Append(total).Append(' ');
        }

        Assert.True(partial > 0, seen.ToString());
    }
}
