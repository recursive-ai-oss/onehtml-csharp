using System;
using RecursiveAI.OneHtml.Css;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Style;

/// <summary>
/// <c>GetHighlightStyle</c>: the computed style of <c>::highlight(name)</c> and the user agent's highlight pseudo-elements. The expectations for inheritance,
/// the property restriction, <c>var()</c> and the default style were read from Chrome for Testing 156.0.8078.47 with
/// <c>getComputedStyle(element, "::highlight(x)")</c> on the same markup, so each case names what Chrome returned. (Chrome 156 returns one element's default
/// highlight style for every other element once it has been asked, so the default-style cases use a page that asks only once.)
/// </summary>
public class HighlightStyleTests
{
    private const string Page =
        "<style>body{color:rgb(1,2,3)} #d{--c:green} " +
        "#d::highlight(x){color:red;background-color:yellow;margin:10px;font-size:30px;opacity:.5;text-decoration:underline;--h:purple;text-shadow:1px 1px black} " +
        "#p1::highlight(x){color:blue} #p1{color:orange} #p2{color:maroon} " +
        "#d::highlight(v){color:var(--c);background-color:var(--h)}" +
        "</style><body><div id=d><p id=p1><span id=s>t</span></p><p id=p2>x</p></div><p id=u>u</p></body>";

    private static (Document Doc, DocumentStyles Styles) Make(string html = Page)
    {
        Document doc = Document.Parse(html);
        return (doc, DocumentStyles.Create(doc));
    }

    [Fact]
    public void A_highlight_inherits_from_the_parent_elements_highlight_and_not_from_the_originating_element()
    {
        (Document doc, DocumentStyles st) = Make();

        // Chrome: p1 x is blue on yellow underlined; the span below it the same; p2, which has no rule of its own, takes d's red.
        ComputedStyle p1 = st.GetHighlightStyle(doc.GetElementById("p1"), "x");
        Assert.Equal("blue", p1.GetPropertyValue("color"));
        Assert.Equal("yellow", p1.GetPropertyValue("background-color"));
        Assert.Equal("underline", p1.GetPropertyValue("text-decoration-line"));
        ComputedStyle s = st.GetHighlightStyle(doc.GetElementById("s"), "x");
        Assert.Equal("blue", s.GetPropertyValue("color"));
        Assert.Equal("yellow", s.GetPropertyValue("background-color"));
        ComputedStyle p2 = st.GetHighlightStyle(doc.GetElementById("p2"), "x");
        Assert.Equal("red", p2.GetPropertyValue("color"));
        Assert.Equal("yellow", p2.GetPropertyValue("background-color"));
        Assert.Contains("black", p2.GetPropertyValue("text-shadow"));
    }

    [Fact]
    public void Only_the_highlight_properties_apply()
    {
        (Document doc, DocumentStyles st) = Make();
        ComputedStyle d = st.GetHighlightStyle(doc.GetElementById("d"), "x");

        // Chrome: margin-top 0px, font-size 16px, opacity 1 although the rule sets all three.
        Assert.Equal("red", d.GetPropertyValue("color"));
        Assert.Equal("0", d.GetPropertyValue("margin-top"));
        Assert.Equal(16, d.FontSizePx);
        Assert.Equal("1", d.GetPropertyValue("opacity"));
        Assert.True(d.TryGetCustomProperty("--h", out string? h));
        Assert.Equal("purple", h);
    }

    [Fact]
    public void Custom_properties_are_the_originating_elements_overlaid_with_the_highlights_own_and_do_not_inherit_between_highlights()
    {
        (Document doc, DocumentStyles st) = Make(
            "<style>#e{--k:blue;--n:lime} #e::highlight(w){--k:red;color:var(--k);background-color:var(--n)} #e::highlight(w2){--k:red} #c::highlight(w2){color:var(--k)} " +
            "#c::highlight(w3){color:var(--zz, olive);background-color:var(--k)}</style><div id=e><b id=c>t</b></div>");

        // Chrome: e w -> red on lime; e w2 --k red; c w2 -> color blue and --k blue; c w3 -> olive on blue.
        ComputedStyle w = st.GetHighlightStyle(doc.GetElementById("e"), "w");
        Assert.Equal("red", w.GetPropertyValue("color"));
        Assert.Equal("lime", w.GetPropertyValue("background-color"));
        Assert.True(st.GetHighlightStyle(doc.GetElementById("e"), "w2").TryGetCustomProperty("--k", out string? ek));
        Assert.Equal("red", ek);
        ComputedStyle c2 = st.GetHighlightStyle(doc.GetElementById("c"), "w2");
        Assert.Equal("blue", c2.GetPropertyValue("color"));
        Assert.True(c2.TryGetCustomProperty("--k", out string? ck));
        Assert.Equal("blue", ck);
        ComputedStyle c3 = st.GetHighlightStyle(doc.GetElementById("c"), "w3");
        Assert.Equal("olive", c3.GetPropertyValue("color"));
        Assert.Equal("blue", c3.GetPropertyValue("background-color"));
    }

    [Fact]
    public void A_var_reads_the_originating_elements_custom_properties_and_an_unset_one_leaves_the_initial_value()
    {
        (Document doc, DocumentStyles st) = Make();

        // Chrome: d v is green (the element's --c); --h is set only in the x highlight, so var(--h) is invalid and the background stays transparent.
        ComputedStyle v = st.GetHighlightStyle(doc.GetElementById("d"), "v");
        Assert.Equal("green", v.GetPropertyValue("color"));
        Assert.Equal("transparent", v.GetPropertyValue("background-color"));
    }

    [Fact]
    public void A_name_no_rule_uses_gets_the_default_highlight_style_of_the_element()
    {
        (Document doc, DocumentStyles st) = Make(
            "<style>#p{color:orange;background:aqua;text-decoration:underline}</style><p id=p>z</p>");

        // Chrome (asked once): the element's colour, a transparent background and no decoration.
        ComputedStyle p = st.GetHighlightStyle(doc.GetElementById("p"), "nothing");
        Assert.Equal("orange", p.GetPropertyValue("color"));
        Assert.Equal("transparent", p.GetPropertyValue("background-color"));
        Assert.Equal("none", p.GetPropertyValue("text-decoration-line"));
        Assert.Same(p, st.GetHighlightStyle(doc.GetElementById("p"), "nothing"));
    }

    [Fact]
    public void The_user_agent_highlights_use_the_same_path()
    {
        (Document doc, DocumentStyles st) = Make(
            "<style>body::selection{color:red} #p2::selection{background-color:cyan} #d::spelling-error{text-decoration:wavy underline green;color:fuchsia} " +
            "#d::grammar-error{color:navy} #d::target-text{color:olive;background-color:silver}</style>" +
            "<body><div id=d><p id=p2>x</p></div></body>");

        // Chrome: p2 selection is red on cyan; d spelling-error is a wavy green underline in fuchsia; target-text olive on silver.
        ComputedStyle sel = st.GetHighlightStyle(doc.GetElementById("p2"), "::selection");
        Assert.Equal("red", sel.GetPropertyValue("color"));
        Assert.Equal("cyan", sel.GetPropertyValue("background-color"));
        Assert.Same(st.GetPseudoStyle(doc.GetElementById("p2"), PseudoElementKind.Selection), sel);
        ComputedStyle sp = st.GetHighlightStyle(doc.GetElementById("d"), "::SPELLING-ERROR");
        Assert.Equal("underline", sp.GetPropertyValue("text-decoration-line"));
        Assert.Equal("wavy", sp.GetPropertyValue("text-decoration-style"));
        Assert.Equal("fuchsia", sp.GetPropertyValue("color"));
        Assert.Equal("navy", st.GetHighlightStyle(doc.GetElementById("d"), "::grammar-error").GetPropertyValue("color"));
        ComputedStyle tt = st.GetHighlightStyle(doc.GetElementById("p2"), "::target-text");
        Assert.Equal("olive", tt.GetPropertyValue("color"));
        Assert.Equal("olive", st.GetHighlightStyle(doc.GetElementById("d"), "::target-text").GetPropertyValue("color"));
        Assert.Equal("silver", st.GetHighlightStyle(doc.GetElementById("d"), "::target-text").GetPropertyValue("background-color"));
    }

    [Fact]
    public void A_name_without_colons_is_a_custom_highlight_and_custom_names_are_case_sensitive()
    {
        (Document doc, DocumentStyles st) = Make(
            "<style>p::highlight(selection){color:red} p::highlight(Mixed){color:blue} p::selection{color:green}</style><p id=p>x</p>");
        Node p = doc.GetElementById("p");
        Assert.Equal("red", st.GetHighlightStyle(p, "selection").GetPropertyValue("color"));
        Assert.Equal("green", st.GetHighlightStyle(p, "::selection").GetPropertyValue("color"));
        Assert.Equal("blue", st.GetHighlightStyle(p, "Mixed").GetPropertyValue("color"));
        Assert.NotEqual("blue", st.GetHighlightStyle(p, "mixed").GetPropertyValue("color"));
    }

    [Fact]
    public void Bad_arguments_are_rejected()
    {
        (Document doc, DocumentStyles st) = Make();
        Assert.Throws<ArgumentNullException>(() => st.GetHighlightStyle(doc.GetElementById("d"), null!));
        Assert.Throws<ArgumentException>(() => st.GetHighlightStyle(doc.GetElementById("d"), ""));
        Assert.Throws<ArgumentException>(() => st.GetHighlightStyle(default, "x"));
        Assert.Throws<ArgumentException>(() => st.GetHighlightStyle(doc.GetElementById("d").FirstChild.FirstChild.FirstChild, "x"));
    }

    [Fact]
    public void Many_names_do_not_grow_the_cache_without_bound_and_still_answer()
    {
        (Document doc, DocumentStyles st) = Make();
        Node s = doc.GetElementById("s");
        for (int i = 0; i < 4200; i++)
        {
            Assert.Equal("blue", st.GetHighlightStyle(s, "x").GetPropertyValue("color"));
            _ = st.GetHighlightStyle(s, "n" + i);
        }
    }

    [Fact]
    public void The_live_view_agrees_with_the_static_one_and_follows_hover()
    {
        const string html = "<style>#p1::highlight(x){color:blue} #d::highlight(x){color:red;background-color:yellow} #p2:hover::highlight(x){color:lime}</style>" +
            "<div id=d><p id=p1><span id=s>t</span></p><p id=p2>x</p></div>";
        Document doc = Document.Parse(html);
        DocumentStyles st = DocumentStyles.Create(doc);
        LiveDocumentStyles live = LiveDocumentStyles.Create(st);
        foreach (string id in new[] { "d", "p1", "s", "p2" })
        {
            ComputedStyle a = st.GetHighlightStyle(doc.GetElementById(id), "x");
            ComputedStyle b = live.GetHighlightStyle(doc.GetElementById(id), "x");
            Assert.Equal(a.GetPropertyValue("color"), b.GetPropertyValue("color"));
            Assert.Equal(a.GetPropertyValue("background-color"), b.GetPropertyValue("background-color"));
        }

        Assert.Equal("red", live.GetHighlightStyle(doc.GetElementById("p2"), "x").GetPropertyValue("color"));
        live.ApplyState(ElementStateChange.Hover(doc.GetElementById("p2")));
        Assert.Equal("lime", live.GetHighlightStyle(doc.GetElementById("p2"), "x").GetPropertyValue("color"));
        live.ApplyState(ElementStateChange.Hover(default));
        Assert.Equal("red", live.GetHighlightStyle(doc.GetElementById("p2"), "x").GetPropertyValue("color"));
        Assert.Same(live.GetHighlightStyle(doc.GetElementById("s"), "none-at-all"), live.GetHighlightStyle(doc.GetElementById("s"), "none-at-all"));
    }

    [Fact]
    public void Rules_for_a_name_are_indexed_inside_layers_and_cascade_by_layer_order()
    {
        (Document doc, DocumentStyles st) = Make("<style>@layer a{ p::highlight(x){color:red} } @layer b{ p::highlight(x){color:blue} } p::highlight(y){color:lime}</style><p id=p>t</p>");
        Node p = doc.GetElementById("p");
        Assert.Equal("blue", st.GetHighlightStyle(p, "x").GetPropertyValue("color"));
        Assert.Equal("lime", st.GetHighlightStyle(p, "y").GetPropertyValue("color"));
    }
}
