using System.Text;
using RecursiveAI.OneHtml.Css;
using RecursiveAI.OneHtml.Selectors;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Style;

/// <summary>The pseudo-element style API for <c>::first-line</c> and <c>::first-letter</c>, explicit <c>inherit</c>, pseudo-element name case, and <c>:lang()</c> sources.</summary>
public class PseudoPartApiTests
{
    private static Document Parse(string html, ParseOptions? o = null) => Document.Parse(Encoding.UTF8.GetBytes(html), o);

    [Fact]
    public void First_line_parent_style_is_the_elements_and_live_styles_follow_state()
    {
        Document doc = Parse("<style>p{color:red;font-size:20px} p:hover::first-line{color:blue} p::first-letter{font-size:2em} p::first-line{font-weight:bold}</style><p id=a>x</p><div id=d>y</div>");
        DocumentStyles st = DocumentStyles.Create(doc);
        Node a = doc.GetElementById("a");
        ComputedStyle line = st.GetPseudoStyle(a, PseudoElementKind.FirstLine)!;
        Assert.Same(st.GetStyle(a), line.Parent);
        Assert.Equal("red", line.GetPropertyValue("color")); // inherited from the element: the hover rule doesn't match yet
        Assert.Equal(40, st.GetPseudoStyle(a, PseudoElementKind.FirstLetter)!.FontSizePx);
        Assert.Null(st.GetPseudoStyle(doc.GetElementById("d"), PseudoElementKind.FirstLine));

        LiveDocumentStyles live = LiveDocumentStyles.Create(st);
        Assert.Equal("red", live.GetPseudoStyle(a, PseudoElementKind.FirstLine)!.GetPropertyValue("color"));
        live.ApplyState(ElementStateChange.Hover(a));
        Assert.Equal("blue", live.GetPseudoStyle(a, PseudoElementKind.FirstLine)!.GetPropertyValue("color"));
        live.ApplyState(ElementStateChange.Hover(default));
        Assert.Equal("red", live.GetPseudoStyle(a, PseudoElementKind.FirstLine)!.GetPropertyValue("color"));
    }

    [Fact]
    public void Pseudo_element_names_match_in_any_ascii_case()
    {
        Document doc = Parse("<style>div:bEfOre{content:'F'} div:aFtEr{content:'T'} p::FIRST-LINE{color:green} p::First-Letter{color:blue} input::-WEBKIT-Slider-Thumb{color:red}</style><div id=d></div><p id=p>x</p><input id=r type=range>");
        DocumentStyles st = DocumentStyles.Create(doc);
        Assert.Contains("F", st.GetPseudoStyle(doc.GetElementById("d"), PseudoElementKind.Before)!.GetPropertyValue("content"));
        Assert.Contains("T", st.GetPseudoStyle(doc.GetElementById("d"), PseudoElementKind.After)!.GetPropertyValue("content"));
        Assert.Equal("green", st.GetPseudoStyle(doc.GetElementById("p"), PseudoElementKind.FirstLine)!.GetPropertyValue("color"));
        Assert.Equal("blue", st.GetPseudoStyle(doc.GetElementById("p"), PseudoElementKind.FirstLetter)!.GetPropertyValue("color"));
        Assert.Equal("red", st.GetPseudoStyle(doc.GetElementById("r"), PseudoElementKind.SliderThumb)!.GetPropertyValue("color"));
        SelectorList list = SelectorList.Parse("p::FIRST-LINE");
        Assert.Equal("p::first-line", list.ToString());
    }

    [Fact]
    public void Explicit_inherit_is_told_apart_from_inheriting_by_default()
    {
        Document doc = Parse(
            "<style>p{color:red;background-color:blue;--k:inherit} #e{color:inherit;background-color:inherit} #u{color:unset} #v{color:var(--k)} " +
            "#a{all:inherit} #s{border:inherit} #l{margin-inline-start:inherit}</style>" +
            "<p><span id=n>n</span><span id=e>e</span><span id=u>u</span><span id=v>v</span><span id=a>a</span><span id=s>s</span><span id=l>l</span></p>");
        DocumentStyles st = DocumentStyles.Create(doc);
        ComputedStyle S(string id) => st.GetStyle(doc.GetElementById(id));

        Assert.False(S("n").IsExplicitInherit("color"));
        Assert.True(S("e").IsExplicitInherit("color"));
        Assert.True(S("e").IsExplicitInherit("BACKGROUND-COLOR")); // non-inherited property, ASCII case-insensitive
        Assert.False(S("e").IsExplicitInherit("font-size"));
        Assert.False(S("u").IsExplicitInherit("color")); // unset is not inherit
        Assert.False(S("v").IsExplicitInherit("color")); // a var() producing a CSS-wide keyword is invalid at computed-value time: unset
        Assert.True(S("a").IsExplicitInherit("color"));
        Assert.True(S("a").IsExplicitInherit("margin-top"));
        Assert.True(S("s").IsExplicitInherit("border-top-color"));
        Assert.False(S("s").IsExplicitInherit("color"));
        Assert.True(S("l").IsExplicitInherit("margin-inline-start"));
        Assert.False(S("l").IsExplicitInherit("margin-inline-end"));
        Assert.False(S("e").IsExplicitInherit("--k"));
        Assert.False(S("e").IsExplicitInherit("no-such-property"));
    }

    [Fact]
    public void Explicit_inherit_in_the_first_line_style()
    {
        Document doc = Parse("<style>p{color:red} p::first-line{color:green} span{color:inherit}</style><p><span id=s>t</span></p>");
        DocumentStyles st = DocumentStyles.Create(doc);
        Assert.True(st.GetStyle(doc.GetElementById("s")).IsExplicitInherit("color"));
        Assert.True(st.GetPseudoStyle(doc.GetElementById("s").Parent, PseudoElementKind.FirstLine)!.IsDeclared("color"));
        Assert.False(st.GetPseudoStyle(doc.GetElementById("s").Parent, PseudoElementKind.FirstLine)!.IsExplicitInherit("color"));
    }

    [Fact]
    public void Lang_uses_the_xml_namespace_attribute_the_pragma_and_the_transport_language()
    {
        // The XML-namespace attribute wins over lang on the same element (HTML 3.2.6.2); an SVG element's xml:lang is in that namespace.
        Document svg = Parse("<style>#t:lang(fr){color:green} #u:lang(en){color:green}</style><svg><text id=t xml:lang=fr lang=en>x</text><text id=u lang=en>y</text></svg>");
        DocumentStyles st = DocumentStyles.Create(svg);
        Assert.Equal("green", st.GetStyle(svg.GetElementById("t")).GetPropertyValue("color"));
        Assert.Equal("green", st.GetStyle(svg.GetElementById("u")).GetPropertyValue("color"));
        Assert.Equal("fr", svg.GetElementById("t").Language);

        // In an HTML document a literal xml:lang attribute does nothing; with an XML content type it is the XML-namespace one.
        const string x = "<div id=d xml:lang=es lang=en>x</div>";
        Assert.Equal("en", Parse(x).GetElementById("d").Language);
        Assert.Equal("es", Parse(x, new ParseOptions { ContentType = "application/xhtml+xml; charset=utf-8" }).GetElementById("d").Language);

        // Pragma, then transport; the pragma wins; a list of languages is no language.
        Document pragma = Parse("<meta http-equiv=content-language content=' de '><p id=p>x</p>", new ParseOptions { ContentLanguage = "fr" });
        Assert.Equal("de", pragma.GetElementById("p").Language);
        Document header = Parse("<style>div:lang(fr){color:green}</style><div id=d>x</div>", new ParseOptions { ContentLanguage = "fr" });
        Assert.Equal("green", DocumentStyles.Create(header).GetStyle(header.GetElementById("d")).GetPropertyValue("color"));
        Assert.Equal(string.Empty, Parse("<p id=p>x</p>", new ParseOptions { ContentLanguage = "fr, en" }).GetElementById("p").Language);
        Assert.Equal(string.Empty, Parse("<p id=p>x</p>").GetElementById("p").Language);
    }
}
