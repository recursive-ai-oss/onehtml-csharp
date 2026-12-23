using System.Collections.Generic;
using RecursiveAI.OneHtml.Css;
using RecursiveAI.OneHtml.Editing;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Style;

/// <summary>attr() as an arbitrary substitution function in every property (CSS Values 5 section 8.7), standard or custom, on elements and pseudo-elements.</summary>
public class AttrSubstitutionTests
{
    private static ComputedStyle Style(string html, string id)
    {
        DocumentStyles s = DocumentStyles.Create(Document.Parse(html));
        return s.GetStyle(s.Document.GetElementById(id));
    }

    private static string Value(string css, string attrs, string property)
    {
        ComputedStyle st = Style($"<style>#t{{{css}}}</style><div id=t {attrs}></div>", "t");
        return st.GetComputedValue(property);
    }

    [Theory]
    [InlineData("width:attr(data-x type(<length>))", "data-x=3px", "width", "3px")]
    [InlineData("width:attr(data-x type(<length>))", "data-x=3em", "width", "3em")]
    [InlineData("width:attr(data-x type(<length>))", "data-x=3", "width", "auto")] // a unitless number is not a length: invalid at computed-value time
    [InlineData("width:attr(data-x type(<length>), 7px)", "data-x=3", "width", "7px")]
    [InlineData("width:attr(data-x type(<length>), 7px)", "", "width", "7px")]
    [InlineData("width:attr(data-x type(<length>))", "", "width", "auto")]
    [InlineData("width:attr(data-x type(<percentage>))", "data-x=40%", "width", "40%")]
    [InlineData("width:attr(data-x type(<length-percentage>))", "data-x=40%", "width", "40%")]
    [InlineData("width:attr(data-x px)", "data-x=12", "width", "12px")]
    [InlineData("width:attr(data-x em)", "data-x=2", "width", "2em")]
    [InlineData("width:attr(data-x %)", "data-x=25", "width", "25%")]
    [InlineData("width:attr(data-x px)", "data-x=12px", "width", "auto")] // the attribute already has a unit
    [InlineData("width:attr(data-x px, 9px)", "data-x=abc", "width", "9px")]
    [InlineData("width:attr(data-x nosuchunit, 9px)", "data-x=1", "width", "9px")]
    [InlineData("width:calc(attr(data-x type(<number>)) * 1px)", "data-x=5", "width", "5px")]
    [InlineData("width:calc(2em + attr(data-x type(<length>)))", "data-x=4px", "width", "36px")]
    [InlineData("color:attr(data-c type(<color>))", "data-c=red", "color", "rgb(255, 0, 0)")]
    [InlineData("color:attr(data-c type(<color>), blue)", "data-c=1000px", "color", "rgb(0, 0, 255)")]
    [InlineData("color:attr(data-c type(<color>))", "data-c=#00ff00", "color", "rgb(0, 255, 0)")]
    [InlineData("color:attr(data-c type(<color>))", "data-c=333", "color", "rgb(0, 0, 0)")] // not a colour: invalid, so the inherited black stays
    [InlineData("rotate:attr(data-a type(<angle>))", "data-a=30deg", "rotate", "30deg")]
    [InlineData("rotate:attr(data-a deg)", "data-a=45", "rotate", "45deg")]
    [InlineData("transition-duration:attr(data-t s)", "data-t=2", "transition-duration", "2s")]
    [InlineData("animation-name:attr(data-n type(<custom-ident>))", "data-n=spin", "animation-name", "spin")]
    [InlineData("animation-name:attr(data-n type(<custom-ident>), fallback)", "data-n='\"spin\"'", "animation-name", "fallback")]
    [InlineData("animation-name:attr(data-n type(<custom-ident>), fallback)", "data-n=initial", "animation-name", "fallback")]
    [InlineData("font-weight:attr(data-w type(<number>))", "data-w=700", "font-weight", "700")]
    [InlineData("font-family:attr(data-f)", "data-f=Arial", "font-family", "Arial")]
    [InlineData("font-family:attr(data-f raw-string)", "data-f=Arial", "font-family", "Arial")]
    [InlineData("font-family:attr(data-f type(*))", "data-f=Arial", "font-family", "Arial")]
    [InlineData("margin:attr(data-m type(<length>)) 2px", "data-m=1px", "margin-top", "1px")]
    [InlineData("margin:attr(data-m type(<length>)) 2px", "data-m=1px", "margin-left", "2px")]
    [InlineData("margin:attr(data-m type(<length>)) 2px", "data-m=nope", "margin-top", "0px")] // the whole shorthand is invalid at computed-value time
    public void A_typed_attr_substitutes_in_the_property_that_uses_it(string css, string attrs, string property, string expected)
    {
        Assert.Equal(expected, Value(css, attrs, property));
    }

    [Fact]
    public void Untyped_attr_is_a_string_and_a_missing_attribute_gives_the_empty_string()
    {
        Assert.Equal("\"abc\"", Value("content:attr(data-a)", "data-a=abc", "content"));
        Assert.Equal("\"abc\"", Value("content:attr(data-a raw-string)", "data-a=abc", "content"));
        Assert.Equal("\"\"", Value("content:attr(data-a)", "", "content"));
        Assert.Equal("\"fb\"", Value("content:attr(data-a, \"fb\")", "", "content"));
        Assert.Equal("\"a\\\"b\"", Value("content:attr(data-a)", "data-a='a\"b'", "content"));
        // The text is not parsed at all: it stays a string, whatever it looks like.
        Assert.Equal("\"var(--x)\"", Value("content:attr(data-a)", "data-a='var(--x)'", "content"));
        Assert.Equal("\"attr(\"", Value("content:attr(data-a)", "data-a='attr('", "content"));
    }

    // GCPM 3 sections 2-3: the legacy attr(<name> url) is the URL reference of the target functions and stays as written for the renderer.
    [Theory]
    [InlineData("content:target-counter(attr(href url), page)", "target-counter(attr(href url), page)")]
    [InlineData("content:target-counter(attr(href url), page, upper-roman)", "target-counter(attr(href url), page, upper-roman)")]
    [InlineData("content:target-counters(attr(href url), section, \".\")", "target-counters(attr(href url), section, \".\")")]
    [InlineData("content:target-text(attr(href url), content())", "target-text(attr(href url), content())")]
    [InlineData("content:\"p. \" target-counter(attr(href url), page)", "\"p. \" target-counter(attr(href url), page)")]
    [InlineData("content:target-counter(url(#a), page)", "target-counter(url(#a), page)")]
    [InlineData("content:target-counter(\"#a\", page)", "target-counter(\"#a\", page)")]
    [InlineData("content:target-counter(attr(href), page)", "target-counter(\"#sec\", page)")]
    public void The_legacy_url_attr_is_kept_in_the_target_functions(string css, string expected)
    {
        Assert.Equal(expected, Value(css, "href='#sec'", "content"));
    }

    [Theory]
    [InlineData("content:attr(href url)")]
    [InlineData("content:\"x\" attr(href url)")]
    [InlineData("content:counter(attr(href url))")]
    [InlineData("content:target-counter(attr(href url), page) attr(href url)")]
    [InlineData("content:target-counter(\"#a\", attr(href url))")]
    public void The_url_attr_type_is_invalid_elsewhere(string css)
    {
        Assert.NotEqual(css.Substring("content:".Length), Value(css, "href='#sec'", "content"));
    }

    // HTML 15.5 (rendering of the select element): only a list box has rows. A drop-down keeps its normal height (auto, as before attr() was substituted).
    [Theory]
    [InlineData("", 0)]
    [InlineData("size=1", 0)]
    [InlineData("size=0", 0)]
    [InlineData("size=5", 5)]
    [InlineData("size=2", 2)]
    [InlineData("multiple", 4)]
    [InlineData("multiple size=2", 2)]
    [InlineData("multiple size=0", 4)]
    [InlineData("multiple size=1", 1)]
    public void A_select_is_as_tall_as_its_rows_only_when_it_is_a_list_box(string attrs, int rows)
    {
        string actual = Style($"<select id=s {attrs}><option>a</select>", "s").GetComputedValue("block-size");
        if (rows == 0)
        {
            Assert.Equal("auto", actual);
            return;
        }

        string expected = Style($"<div id=d style='block-size:calc(max(24px, 1lh) * {rows})'></div>", "d").GetComputedValue("block-size");
        Assert.NotEqual("auto", expected);
        Assert.Equal(expected, actual);
    }

    [Fact]
    public void A_pseudo_element_reads_the_attribute_of_its_originating_element()
    {
        DocumentStyles s = DocumentStyles.Create(Document.Parse(
            "<style>p::before{content:attr(data-b);width:attr(data-w type(<length>), 1px)} p::after{content:'x';color:attr(data-c type(<color>), red)}</style><p id=p data-b=hello data-w=5px data-c=blue>t</p>"));
        Node p = s.Document.GetElementById("p");
        ComputedStyle before = s.GetPseudoStyle(p, PseudoElementKind.Before)!;
        Assert.Equal("\"hello\"", before.GetComputedValue("content"));
        Assert.Equal("5px", before.GetComputedValue("width"));
        Assert.Equal("rgb(0, 0, 255)", s.GetPseudoStyle(p, PseudoElementKind.After)!.GetComputedValue("color"));
        Assert.Equal("hello", before.Content!.Items[0].Text);
    }

    [Fact]
    public void A_slotted_rule_reads_the_attribute_of_the_slotted_element()
    {
        DocumentStyles s = DocumentStyles.Create(Document.Parse(
            "<div id=host><template shadowrootmode=open><style>::slotted(*){width:attr(data-w type(<length>), 1px)}</style><slot></slot></template><span id=a data-w=30px></span><span id=b></span></div>"));
        Assert.Equal("30px", s.GetStyle(s.Document.GetElementById("a")).GetComputedValue("width"));
        Assert.Equal("1px", s.GetStyle(s.Document.GetElementById("b")).GetComputedValue("width"));
    }

    [Fact]
    public void Custom_properties_substitute_attr_and_children_inherit_the_result()
    {
        DocumentStyles s = DocumentStyles.Create(Document.Parse(
            "<style>#p{--n:attr(data-n type(<number>), 4);--s:attr(data-s);--bad:attr(data-n type(<color>))} #c{width:calc(var(--n) * 1px)}</style><div id=p data-n=6 data-s=hi><b id=c></b></div>"));
        ComputedStyle p = s.GetStyle(s.Document.GetElementById("p"));
        Assert.Equal("6", p.GetPropertyValue("--n"));
        Assert.Equal("\"hi\"", p.GetPropertyValue("--s"));
        Assert.Equal("", p.GetPropertyValue("--bad"));
        Assert.Equal("6px", s.GetStyle(s.Document.GetElementById("c")).GetComputedValue("width"));
    }

    [Fact]
    public void A_registered_property_computes_the_substituted_value()
    {
        Document d = Document.Parse("<style>@property --len{syntax:'<length>';inherits:false;initial-value:3px} #t{--len:attr(data-l type(<length>));width:var(--len)}</style><div id=t data-l=2em></div>");
        DocumentStyles s = DocumentStyles.Create(d);
        Assert.Equal("32px", s.GetStyle(d.GetElementById("t")).GetComputedValue("width"));
    }

    [Fact]
    public void Attr_chains_through_var_and_through_other_attr()
    {
        // var() in the fallback, attr() in a var() fallback, and attr() whose attribute holds another attr().
        Assert.Equal("7px", Value("--k:7px;width:attr(data-x type(<length>), var(--k))", "", "width"));
        Assert.Equal("9px", Value("width:var(--none, attr(data-x type(<length>)))", "data-x=9px", "width"));
        Assert.Equal("11px", Value("width:attr(data-a type(*))", "data-a='attr(data-b type(<length>))' data-b=11px", "width"));
    }

    [Fact]
    public void A_cycle_makes_the_outermost_attr_take_its_fallback()
    {
        Assert.Equal("11px", Value("width:attr(data-a type(<length>), 11px)", "data-a='attr(data-a type(<length>), 3px)'", "width"));
        Assert.Equal("1px", Value("width:attr(data-a type(*), 1px)", "data-a='attr(data-b type(*), 2px)' data-b='attr(data-c type(*), 3px)' data-c='attr(data-a type(*), 4px)'", "width"));
        Assert.Equal("auto", Value("width:attr(data-a type(<length>))", "data-a='attr(data-a type(<length>))'", "width"));
    }

    [Fact]
    public void A_cycle_through_var_is_invalid()
    {
        // --x reads --y through an attribute value, and --y reads --x: neither has a value.
        DocumentStyles s = DocumentStyles.Create(Document.Parse("<style>#t{--x:attr(data-v type(*));--y:var(--x, 100)}</style><div id=t data-v='var(--y)'></div>"));
        ComputedStyle st = s.GetStyle(s.Document.GetElementById("t"));
        Assert.Equal("", st.GetPropertyValue("--x"));
        Assert.Equal("", st.GetPropertyValue("--y"));
    }

    [Fact]
    public void An_unused_fallback_is_not_a_cycle()
    {
        DocumentStyles s = DocumentStyles.Create(Document.Parse("<style>#t{--y:attr(data-v type(*), var(--x));--x:var(--y)}</style><div id=t data-v=3></div>"));
        ComputedStyle st = s.GetStyle(s.Document.GetElementById("t"));
        Assert.Equal("3", st.GetPropertyValue("--y"));
    }

    [Fact]
    public void A_css_wide_keyword_from_attr_is_that_keyword()
    {
        string h = "<style>#p{color:rgb(0,0,255)} #t{color:attr(data-c type(*))}</style><p id=p><em id=t data-c=%K></em></p>";
        Assert.Equal("rgb(0, 0, 0)", Style(h.Replace("%K", "initial"), "t").GetComputedValue("color"));
        Assert.Equal("rgb(0, 0, 255)", Style(h.Replace("%K", "unset"), "t").GetComputedValue("color"));
        Assert.Equal("rgb(0, 0, 255)", Style(h.Replace("%K", "inherit"), "t").GetComputedValue("color"));
        // revert goes back to the user-agent value: the em's italic comes from there.
        string r = "<style>#p{font-style:normal} #t{font-style:attr(data-c type(*))}</style><p id=p><em id=t data-c=revert></em></p>";
        Assert.Equal("italic", Style(r, "t").GetComputedValue("font-style"));
        Assert.Equal("normal", Style("<style>#p{font-style:normal} #t{font-style:attr(data-c type(*), inherit)}</style><p id=p><em id=t></em></p>", "t").GetComputedValue("font-style"));
    }

    [Fact]
    public void An_attribute_value_cannot_become_a_url()
    {
        const string u = "https://example.test/a.png";
        Assert.Equal("none", Value("background-image:image-set(attr(data-u))", $"data-u={u}", "background-image"));
        Assert.Equal("none", Value("background-image:src(attr(data-u))", $"data-u={u}", "background-image"));
        Assert.Equal("none", Value("background-image:attr(data-u type(*))", $"data-u='url({u})'", "background-image"));
        Assert.Equal("none", Value("background:image-set(attr(data-u))", $"data-u={u}", "background-image"));
        // Custom properties keep the text; only a use as a URL is refused.
        Assert.Equal($"image-set(\"{u}\")", Value("--x:image-set(attr(data-u))", $"data-u={u}", "--x"));
        // A string that is not part of a URL is fine.
        Assert.Equal($"\"{u}\"", Value("content:attr(data-u)", $"data-u={u}", "content"));
    }

    [Fact]
    public void The_name_is_matched_like_an_attribute_selector()
    {
        Assert.Equal("rgb(0, 128, 0)", Value("color:attr(CoLoR-attr type(<color>), red)", "color-attr=green", "color"));
        Assert.Equal("rgb(0, 128, 0)", Value("color:attr(color-attr type(<color>), red)", "COLOR-ATTR=green", "color"));
        Assert.Equal("rgb(0, 128, 0)", Value("color:attr(|color-attr type(<color>), red)", "color-attr=green", "color"));
        // An attribute named with a namespace prefix is not found (the prefix needs the sheet's @namespace rules), so the fallback is used; there is no wildcard prefix.
        Assert.Equal("rgb(255, 0, 0)", Value("color:attr(unknown|color-attr type(<color>), red)", "color-attr=green", "color"));
        Assert.Equal("rgb(0, 0, 0)", Value("color:attr(*|color-attr type(<color>), red)", "color-attr=green", "color"));
    }

    [Fact]
    public void Elements_with_the_same_attribute_values_share_a_style_and_others_do_not()
    {
        DocumentStyles s = DocumentStyles.Create(Document.Parse("<style>b{width:attr(data-w type(<length>), 1px)}</style><i><b id=a data-w=5px></b><b id=b data-w=5px></b><b id=c data-w=6px></b></i>"));
        Document d = s.Document;
        Assert.Same(s.GetStyle(d.GetElementById("a")), s.GetStyle(d.GetElementById("b")));
        Assert.Equal("6px", s.GetStyle(d.GetElementById("c")).GetComputedValue("width"));
    }

    [Fact]
    public void Changing_the_attribute_restyles_the_element_and_its_pseudo_elements()
    {
        Document d = Document.Parse("<style>#t{width:attr(data-w type(<length>), 1px)} #t::before{content:attr(data-w)}</style><div id=t data-w=5px><i id=c></i></div>");
        DocumentStyles before = DocumentStyles.Create(d);
        Assert.Equal("5px", before.GetStyle(d.GetElementById("t")).GetComputedValue("width"));
        EditResult er = d.Apply([Edit.SetAttribute(d.GetElementById("t"), "data-w", "9px")]);
        RestyleResult rr = before.Restyle(er);
        Document nd = er.Document!;
        Node t = nd.GetElementById("t");
        Assert.Equal("9px", rr.Styles.GetStyle(t).GetComputedValue("width"));
        Assert.Equal("\"9px\"", rr.Styles.GetPseudoStyle(t, PseudoElementKind.Before)!.GetComputedValue("content"));
        Assert.Contains(t.Index, rr.RestyledElements);
        DocumentStyles fresh = DocumentStyles.Create(nd);
        foreach (Node e in nd.Root.DescendantElements)
        {
            Assert.Null(rr.Styles.GetStyle(e).FirstComputedDifference(fresh.GetStyle(e)));
        }

        // Removing the attribute takes the fallback.
        EditResult gone = nd.Apply([Edit.RemoveAttribute(t, "data-w")]);
        Assert.Equal("1px", rr.Styles.Restyle(gone).Styles.GetStyle(gone.Document!.GetElementById("t")).GetComputedValue("width"));
    }

    [Fact]
    public void Live_restyle_after_an_attribute_change_equals_a_fresh_computation_including_pseudo_elements_and_slotted_elements()
    {
        var d = RecursiveAI.OneHtml.Mutation.MutableDocument.Parse(
            "<style>#t{width:attr(data-w type(<length>), 1px)} #t::before{content:attr(data-w)} #t>i{height:attr(data-h type(<length>), 2px)}</style>" +
            "<div id=t data-w=5px><i id=c data-h=7px></i></div>" +
            "<div id=host><template shadowrootmode=open><style>::slotted(*){width:attr(data-w type(<length>), 3px)}</style><slot></slot></template><span id=s data-w=30px></span></div>");
        var s0 = d.Snapshot();
        LiveDocumentStyles live = LiveDocumentStyles.Create(DocumentStyles.Create(s0.Document));
        string[] ids = ["t", "c", "s"];
        string[] attrs = ["data-w", "data-h", "data-w"];
        string[] values = ["9px", "11px", "40px"];
        var prev = s0;
        for (int i = 0; i < ids.Length; i++)
        {
            var node = Mutation.MutableDocumentTests.Find(d, ids[i]);
            node.SetAttribute(attrs[i], values[i]);
            var c = d.Commit();
            RestyleResult rr = live.ToSnapshot().Restyle(c);
            RebaseResult rb = LiveDocumentStyles.Rebase(live, rr, prev, c.Snapshot);
            DocumentStyles fresh = DocumentStyles.Create(c.Snapshot.Document);
            foreach (Node e in c.Snapshot.Document.Root.DescendantElements)
            {
                Assert.Null(rb.Styles.GetStyle(e).FirstComputedDifference(fresh.GetStyle(e)));
            }

            Node t = c.Snapshot.Document.GetElementById("t");
            Assert.Equal("\"9px\"", rb.Styles.GetPseudoStyle(t, PseudoElementKind.Before)!.GetPropertyValue("content"));
            Assert.Equal(values[i], rb.Styles.GetStyle(c.Snapshot.Document.GetElementById(ids[i])).GetComputedValue(i == 1 ? "height" : "width"));
            live = rb.Styles;
            prev = c.Snapshot;
        }
    }

    [Fact]
    public void Descendants_inherit_the_substituted_value()
    {
        Document d = Document.Parse("<style>#t{font-size:attr(data-s type(<length>), 10px)}</style><div id=t data-s=20px><i id=c></i></div>");
        DocumentStyles s = DocumentStyles.Create(d);
        Assert.Equal("20px", s.GetStyle(d.GetElementById("c")).GetComputedValue("font-size"));
        Assert.Equal(20d, s.GetStyle(d.GetElementById("c")).FontSizePx);
    }

    [Fact]
    public void Hostile_nesting_stays_bounded()
    {
        // Every attribute holds two attr()s of the next one; a naive expansion is 2^30 steps.
        var attrs = new List<string>();
        for (int i = 0; i < 30; i++)
        {
            attrs.Add($"data-{i}='attr(data-{i + 1} type(*)) attr(data-{i + 1} type(*))'");
        }

        attrs.Add("data-30=1");
        string v = Value("width:attr(data-0 type(*), 2px)", string.Join(' ', attrs), "width");
        Assert.Equal("auto", v);
    }

    [Fact]
    public void A_url_cannot_be_laundered_through_a_custom_property()
    {
        // WPT css/css-values/attr-universal-selector.html: the registered string property inherits a plain value from every element, and the div replaces it with attr().
        const string html = "<!DOCTYPE html><style>@property --s{syntax:'<string>';inherits:true;initial-value:'empty'} *{--s:'https://example.test/a.png'} div{--s:attr(data-u);background-image:image-set(var(--s))}</style><div id=t data-u='https://example.test/a.png'><p id=c style='background-image:image-set(var(--s))'></p></div>";
        Assert.Equal("none", Style(html, "t").GetComputedValue("background-image"));
        // The taint goes on to the children that inherit the property.
        Assert.Equal("none", Style(html, "c").GetComputedValue("background-image"));
        // Without the attribute in the chain the same declaration is a URL.
        Assert.NotEqual("none", Style(html.Replace("attr(data-u)", "'https://example.test/a.png'"), "t").GetComputedValue("background-image"));
    }

    [Fact]
    public void Units_are_written_in_lower_case()
    {
        // WPT css/css-values/attr-length-specified.html.
        ComputedStyle st = Style("<style>div{--foo:attr(data-foo type(<length>));--bar:attr(data-bar type(<length>));--baz:attr(data-baz em);--qux:attr(data-baz EM)}</style><div id=t data-foo=3em data-bar=3EM data-baz=3></div>", "t");
        Assert.Equal("3em", st.GetPropertyValue("--foo"));
        Assert.Equal("3em", st.GetPropertyValue("--bar"));
        Assert.Equal("3em", st.GetPropertyValue("--baz"));
        Assert.Equal("3em", st.GetPropertyValue("--qux"));
    }

    [Fact]
    public void A_revert_rule_in_a_fallback_rolls_back_the_declaration()
    {
        // WPT css/css-values/attr-revert-rule.html.
        ComputedStyle st = Style("<style>:root{#t{color:green} #t{color:red;color:attr(data-unknown, revert-rule)}}</style><div id=t></div>", "t");
        Assert.Equal("rgb(0, 128, 0)", st.GetComputedValue("color"));
    }

    [Fact]
    public void Shadow_parts_and_slotted_elements_read_the_attribute_of_the_element_the_rule_styles()
    {
        // WPT css/css-values/attr-pseudo-element-originating.html: ::part() reads the host's attribute only when the rule matches the host, and for ::slotted() the slotted element is the one styled.
        Document d = Document.Parse(
            "<style>#host::part(label){color:attr(data-color type(<color>), red);font-size:attr(data-size type(<percentage>), 100%)}</style>" +
            "<div id=host data-color=green data-size=200%><template shadowrootmode=open><span id=in part=label></span></template></div>");
        DocumentStyles s = DocumentStyles.Create(d);
        Node inner = d.GetElementById("host").ShadowRoot.GetElementById("in");
        Assert.Equal("rgb(0, 128, 0)", s.GetStyle(inner).GetComputedValue("color"));
        Assert.Equal("32px", s.GetStyle(inner).GetComputedValue("font-size"));
    }

    [Fact]
    public void A_registered_property_in_font_relative_units_that_feeds_font_size_is_a_cycle()
    {
        const string html = "<!DOCTYPE html><style>@property --b{syntax:'<length>';inherits:false;initial-value:4px} #t{--b:3em;font-size:attr(data-f type(*))}</style><div id=t data-f='var(--b)'></div>";
        Assert.Equal("16px", Style(html, "t").GetComputedValue("font-size"));
        // The same attr() whose fallback would be the only reader is not a cycle when the attribute value is used.
        Assert.Equal("5px", Style("<!DOCTYPE html><style>@property --b{syntax:'<length>';inherits:false;initial-value:4px} #t{--b:3em;font-size:attr(data-f type(<length>), var(--b))}</style><div id=t data-f='5px'></div>", "t").GetComputedValue("font-size"));
    }

    [Fact]
    public void Attr_in_a_supports_condition_and_a_computed_value_serialization()
    {
        Assert.Equal("10px", Value("width:attr(data-foo type(<length>))", "data-foo=10px", "width"));
        Assert.Equal("none", Value("background-image:attr(data-b type(<image>))", "data-b='url(a.png)'", "background-image"));
    }

    [Fact]
    public void A_malformed_attr_is_dropped_at_parse_time_and_an_earlier_declaration_stands()
    {
        // Arguments that cannot read as <attr-name> <attr-type>? (a stray token, an invalid syntax) are a parse error, not a computed-value-time one.
        Assert.Equal("5px", Value("width:5px;width:attr(data-x &, 3px)", "data-x=1", "width"));
        Assert.Equal("5px", Value("width:5px;width:attr(data-x type(<invalid>), 3px)", "data-x=1", "width"));
        Assert.Equal("5px", Value("width:5px;width:attr(data-x type(<length> |), 3px)", "data-x=1", "width"));
        Assert.Equal("5px", Value("width:5px;width:attr(data-x type(<url>), 3px)", "data-x=1", "width"));
        // One that only a var() could make well formed waits for computed-value time, where the function takes its fallback.
        Assert.Equal("3px", Value("width:5px;width:attr(var(--none), 3px)", "data-x=1", "width"));
        Assert.Equal("auto", Value("width:5px;width:attr(var(--none))", "data-x=1", "width"));
    }
}
