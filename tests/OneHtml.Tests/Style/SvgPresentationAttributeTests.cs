using System.Linq;
using RecursiveAI.OneHtml.Css;
using RecursiveAI.OneHtml.Editing;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Style;

/// <summary>SVG presentation attributes join the cascade as zero-specificity author declarations (SVG 2 section 6.6, CSS Cascade 5 section 6.3).</summary>
public class SvgPresentationAttributeTests
{
    private static DocumentStyles Of(string html) => CascadeTests.Styles(html);

    private static string Prop(string html, string id, string property)
    {
        DocumentStyles s = Of(html);
        return s.GetStyle(s.Document.GetElementById(id)).GetPropertyValue(property);
    }

    // The computed value the same declaration gives when written in CSS: the attribute must equal it, and differ from the default when asked.
    private static void SameAsCss(string tag, string attribute, string value, string property, string? cssValue = null)
    {
        string viaAttribute = Prop($"<svg><{tag} id=x {attribute}=\"{value}\"></{tag}></svg>", "x", property);
        string viaCss = Prop($"<svg><{tag} id=x style=\"{property}:{cssValue ?? value}\"></{tag}></svg>", "x", property);
        Assert.Equal(viaCss, viaAttribute);
    }

    private static string Default(string tag, string property) => Prop($"<svg><{tag} id=x></{tag}></svg>", "x", property);

    [Fact]
    public void Fill_attribute_computes_like_the_property()
    {
        const string h = "<svg><rect id=x fill=red width=10 height=10></rect></svg>";
        Assert.Equal(Prop("<svg><rect id=x style='fill:red'></rect></svg>", "x", "fill"), Prop(h, "x", "fill"));
        Assert.NotEqual(Default("rect", "fill"), Prop(h, "x", "fill"));
        Assert.Equal("10px", Prop(h, "x", "width"));
        Assert.Equal("10px", Prop(h, "x", "height"));
    }

    [Fact]
    public void Text_anchor_and_font_size_attributes_apply()
    {
        const string h = "<svg><text id=x text-anchor=middle font-size=50>t</text></svg>";
        Assert.Equal("middle", Prop(h, "x", "text-anchor"));
        Assert.Equal("50px", Prop(h, "x", "font-size"));
    }

    [Fact]
    public void Presentation_attributes_inherit_through_groups()
    {
        const string h = "<svg><g id=g fill=red stroke=blue opacity=0.5 font-size=30><rect id=r></rect><text id=t>x</text></g></svg>";
        DocumentStyles s = Of(h);
        string red = Prop("<svg><rect id=x style='fill:red'></rect></svg>", "x", "fill");
        Assert.Equal(red, s.GetStyle(s.Document.GetElementById("r")).GetPropertyValue("fill"));
        Assert.Equal("30px", s.GetStyle(s.Document.GetElementById("t")).GetPropertyValue("font-size"));
        // opacity is not inherited.
        Assert.Equal("1", s.GetStyle(s.Document.GetElementById("r")).GetPropertyValue("opacity"));
        Assert.Equal("0.5", s.GetStyle(s.Document.GetElementById("g")).GetPropertyValue("opacity"));
    }

    [Fact]
    public void Stylesheet_rules_and_the_style_attribute_beat_the_attribute()
    {
        string green = Prop("<svg><rect id=x style='fill:green'></rect></svg>", "x", "fill");
        string blue = Prop("<svg><rect id=x style='fill:blue'></rect></svg>", "x", "fill");
        // A type selector of specificity (0,0,1) is stronger than the attribute's zero.
        Assert.Equal(green, Prop("<style>rect{fill:green}</style><svg><rect id=x fill=red></rect></svg>", "x", "fill"));
        Assert.Equal(green, Prop("<style>*{fill:green}</style><svg><rect id=x fill=red></rect></svg>", "x", "fill"));
        Assert.Equal(blue, Prop("<style>rect{fill:green}</style><svg><rect id=x fill=red style='fill:blue'></rect></svg>", "x", "fill"));
        Assert.Equal(blue, Prop("<svg><rect id=x fill=red style='fill:blue'></rect></svg>", "x", "fill"));
        // A rule on an ancestor sets the inherited value, but the element's own attribute is a declaration on the element and wins over inheritance.
        Assert.Equal(Prop("<svg><rect id=x style='fill:red'></rect></svg>", "x", "fill"), Prop("<style>g{fill:green}</style><svg><g><rect id=x fill=red></rect></g></svg>", "x", "fill"));
    }

    [Fact]
    public void Attributes_are_declarations_of_the_author_origin_not_the_user_agent()
    {
        // The attribute beats a user-agent rule for the same property.
        Assert.Equal("none", Prop("<svg><rect id=x display=none></rect></svg>", "x", "display"));
        Assert.Equal("block", Prop("<svg><g id=x display=block></g></svg>", "x", "display"));
    }

    [Theory]
    [InlineData("rect", "fill", "bogus")]
    [InlineData("rect", "fill", "red !important")]
    [InlineData("rect", "fill", "red;stroke:blue")]
    [InlineData("rect", "fill", "")]
    [InlineData("rect", "stroke-width", "-1")]
    [InlineData("rect", "stroke-width", "abc")]
    [InlineData("rect", "stroke-width", "2 3")]
    [InlineData("rect", "stroke-width", "calc(1+2)")]
    [InlineData("rect", "stroke-miterlimit", "x")]
    [InlineData("rect", "opacity", "bogus")]
    [InlineData("rect", "fill-rule", "bogus")]
    [InlineData("text", "font-size", "-5")]
    [InlineData("text", "text-anchor", "bogus")]
    [InlineData("g", "transform", "bogus")]
    [InlineData("g", "transform", "scale(2px)")]
    [InlineData("g", "transform", "scale(2")]
    [InlineData("g", "color", "bogus")]
    [InlineData("path", "d", "bogus")]
    [InlineData("path", "d", "L 1 1")]
    [InlineData("path", "d", "M 1e999 0")]
    [InlineData("path", "d", "M . 0")]
    [InlineData("path", "d", "M + 0")]
    [InlineData("path", "d", "M 1e+ 0")]
    [InlineData("path", "d", "M 0 0 a 1 1 0 2 0 1 1")]
    [InlineData("circle", "r", "abc")]
    public void Invalid_values_are_ignored(string tag, string attribute, string value)
    {
        string property = attribute == "d" ? "d" : attribute;
        Assert.Equal(Default(tag, property), Prop($"<svg><{tag} id=x {attribute}=\"{value}\"></{tag}></svg>", "x", property));
    }

    // Numbers are checked without being converted, except where they could be too large to hold.
    [Fact]
    public void Path_numbers_too_large_to_hold_are_rejected_however_they_are_written()
    {
        Assert.Equal("none", Prop($"<svg><path id=x d='M {new string('9', 400)} 0'></path></svg>", "x", "d"));
        Assert.NotEqual("none", Prop($"<svg><path id=x d='M {new string('9', 301)} 1. -.5 +2e-3 1E2 0'></path></svg>", "x", "d"));
    }

    [Fact]
    public void An_invalid_attribute_does_not_hide_the_attributes_around_it()
    {
        const string h = "<svg><rect id=x fill=\"url(a\" stroke=blue stroke-width=3></rect></svg>";
        Assert.Equal(Prop("<svg><rect id=x style='stroke:blue'></rect></svg>", "x", "stroke"), Prop(h, "x", "stroke"));
        Assert.Equal("3px", Prop(h, "x", "stroke-width"));
        Assert.Equal(Default("rect", "fill"), Prop(h, "x", "fill"));
    }

    [Theory]
    [InlineData("rect", "stroke-width", "2", "2px")]
    [InlineData("rect", "stroke-width", " 3 ", "3px")]
    [InlineData("rect", "stroke-width", "1e1", "10px")]
    [InlineData("rect", "stroke-width", ".5", "0.5px")]
    [InlineData("rect", "stroke-width", "+2", "2px")]
    [InlineData("rect", "stroke-width", "2px", "2px")]
    [InlineData("rect", "stroke-dashoffset", "1", "1px")]
    [InlineData("text", "font-size", "50", "50px")]
    [InlineData("text", "font-size", "0", "0px")]
    [InlineData("text", "letter-spacing", "1", "1px")]
    [InlineData("text", "word-spacing", "1", "1px")]
    [InlineData("circle", "cx", "-20", "-20px")]
    [InlineData("circle", "cy", "5", "5px")]
    [InlineData("circle", "r", "1", "1px")]
    [InlineData("rect", "x", "1", "1px")]
    [InlineData("rect", "y", "1", "1px")]
    [InlineData("rect", "width", "10", "10px")]
    [InlineData("rect", "height", "10", "10px")]
    [InlineData("rect", "rx", "2", "2px")]
    [InlineData("ellipse", "ry", "2", "2px")]
    public void Unitless_numbers_are_user_units_in_px(string tag, string attribute, string value, string expected) =>
        Assert.Equal(expected, Prop($"<svg><{tag} id=x {attribute}=\"{value}\"></{tag}></svg>", "x", attribute));

    [Fact]
    public void Unitless_numbers_in_lists()
    {
        Assert.Equal(Prop("<svg><rect id=x style='stroke-dasharray:1px 2px'></rect></svg>", "x", "stroke-dasharray"), Prop("<svg><rect id=x stroke-dasharray='1 2'></rect></svg>", "x", "stroke-dasharray"));
        Assert.Equal(Prop("<svg><rect id=x style='stroke-dasharray:1px,2px 3%'></rect></svg>", "x", "stroke-dasharray"), Prop("<svg><rect id=x stroke-dasharray='1,2 3%'></rect></svg>", "x", "stroke-dasharray"));
        Assert.Equal(Prop("<svg><g id=x style='transform-origin:1px 2px'></g></svg>", "x", "transform-origin"), Prop("<svg><g id=x transform-origin='1 2'></g></svg>", "x", "transform-origin"));
    }

    [Fact]
    public void Percentages_and_units_pass_through()
    {
        Assert.Equal("50%", Prop("<svg><rect id=x stroke-width='50%'></rect></svg>", "x", "stroke-width"));
        Assert.Equal(Prop("<svg><text id=x style='font-size:2em'>t</text></svg>", "x", "font-size"), Prop("<svg><text id=x font-size='2em'>t</text></svg>", "x", "font-size"));
    }

    [Theory]
    [InlineData("scale(2)", "scale(2, 2)")]
    [InlineData("scale(2 3)", "scale(2, 3)")]
    [InlineData("translate(10,20)", "translate(10px, 20px)")]
    [InlineData("translate(10)", "translate(10px, 0px)")]
    [InlineData("translate(10 20) rotate(45)", "translate(10px, 20px) rotate(45deg)")]
    [InlineData("translate(10 20),rotate(45)", "translate(10px, 20px) rotate(45deg)")]
    [InlineData("rotate(45 10 10)", "translate(10px, 10px) rotate(45deg) translate(-10px, -10px)")]
    [InlineData("matrix(1 0 0 1 5 5)", "matrix(1, 0, 0, 1, 5, 5)")]
    [InlineData("skewX(30) skewY(10)", "skewX(30deg) skewY(10deg)")]
    [InlineData("  scale( 2 )  ", "scale(2, 2)")]
    [InlineData("scale(1e1)", "scale(10, 10)")]
    [InlineData("none", "none")]
    public void Transform_uses_the_svg_list_syntax(string attribute, string css)
    {
        string viaAttribute = Prop($"<svg><g id=x transform=\"{attribute}\"></g></svg>", "x", "transform");
        string viaCss = Prop($"<svg><g id=x style=\"transform:{css}\"></g></svg>", "x", "transform");
        Assert.Equal(viaCss, viaAttribute);
    }

    [Fact]
    public void Transform_attributes_have_their_own_spelling_per_element()
    {
        string scaled = Prop("<svg><g id=x transform=scale(2)></g></svg>", "x", "transform");
        Assert.NotEqual("none", scaled);
        Assert.Equal(scaled, Prop("<svg><rect id=x transform=scale(2)></rect></svg>", "x", "transform"));
        Assert.Equal(scaled, Prop("<svg><pattern id=x patternTransform=scale(2)></pattern></svg>", "x", "transform"));
        Assert.Equal(scaled, Prop("<svg><linearGradient id=x gradientTransform=scale(2)></linearGradient></svg>", "x", "transform"));
        Assert.Equal(scaled, Prop("<svg><radialGradient id=x gradientTransform=scale(2)></radialGradient></svg>", "x", "transform"));
        Assert.Equal("none", Prop("<svg><pattern id=x transform=scale(2)></pattern></svg>", "x", "transform"));
        Assert.Equal("none", Prop("<svg><linearGradient id=x transform=scale(2)></linearGradient></svg>", "x", "transform"));
        Assert.Equal("none", Prop("<svg><g id=x patternTransform=scale(2)></g></svg>", "x", "transform"));
        Assert.Equal("none", Prop("<svg><pattern id=x gradientTransform=scale(2)></pattern></svg>", "x", "transform"));
    }

    [Fact]
    public void Geometry_attributes_apply_only_to_their_elements()
    {
        void Ignored(string tag, string attribute) =>
            Assert.Equal(Default(tag, attribute), Prop($"<svg><{tag} id=x {attribute}=1></{tag}></svg>", "x", attribute));

        void Applied(string tag, string attribute) =>
            Assert.Equal("1px", Prop($"<svg><{tag} id=x {attribute}=1></{tag}></svg>", "x", attribute));

        Ignored("g", "cx");
        Ignored("rect", "cx");
        Applied("ellipse", "cx");
        Ignored("g", "r");
        Ignored("ellipse", "r");
        Ignored("g", "rx");
        Applied("ellipse", "rx");
        Ignored("g", "width");
        Ignored("svg", "width");
        Applied("image", "width");
        Applied("foreignObject", "width");
        Ignored("text", "x");
        // An outer svg element's width attribute is not a presentation attribute either.
        Assert.Equal(Default("svg", "width"), Prop("<svg id=x width=100 height=50></svg>", "x", "width"));
    }

    [Fact]
    public void The_d_attribute_is_a_path_on_path_elements()
    {
        Assert.NotEqual("none", Prop("<svg><path id=x d='M0,0 L1,1'></path></svg>", "x", "d"));
        Assert.NotEqual("none", Prop("<svg><path id=x d='M10 10h5v5z m1 1 2 2c1 2 3 4 5 6 7-8 9 1 2 3a1 1 0 0110 10'></path></svg>", "x", "d"));
        Assert.Equal("none", Prop("<svg><g id=x d='M0,0 L1,1'></g></svg>", "x", "d"));
    }

    [Fact]
    public void Fill_is_not_a_presentation_attribute_of_animation_elements()
    {
        foreach (string tag in new[] { "animate", "animateMotion", "animateTransform", "set" })
        {
            Assert.Equal(Default(tag, "fill"), Prop($"<svg><{tag} id=x fill=blue></{tag}></svg>", "x", "fill"));
        }

        Assert.NotEqual(Default("image", "fill"), Prop("<svg><image id=x fill=blue></image></svg>", "x", "fill"));
        Assert.NotEqual(Default("unknown", "fill"), Prop("<svg><unknown id=x fill=blue></unknown></svg>", "x", "fill"));
    }

    [Fact]
    public void Html_elements_ignore_the_attributes()
    {
        Assert.Equal(Prop("<div id=x></div>", "x", "fill"), Prop("<div id=x fill=red></div>", "x", "fill"));
        Assert.Equal("1px", Prop("<div id=x stroke-width=5></div>", "x", "stroke-width"));
        Assert.Equal("1", Prop("<div id=x opacity=0.5></div>", "x", "opacity"));
        Assert.Equal("block", Prop("<div id=x display=none></div>", "x", "display"));
        Assert.Equal("none", Prop("<div id=x transform='scale(2)'></div>", "x", "transform"));
        Assert.Equal(Prop("<span id=x></span>", "x", "font-size"), Prop("<span id=x font-size=50></span>", "x", "font-size"));
        // Nor does an HTML element inside foreignObject.
        Assert.Equal(Prop("<div id=x></div>", "x", "fill"), Prop("<svg><foreignObject><div id=x fill=red></div></foreignObject></svg>", "x", "fill"));
    }

    [Fact]
    public void Var_in_an_attribute_is_substituted()
    {
        Assert.Equal("10px", Prop("<svg><rect id=x stroke-width='var(--w)' style='--w:10px'></rect></svg>", "x", "stroke-width"));
        Assert.Equal("5px", Prop("<style>svg{--w:5px}</style><svg><rect id=x stroke-width='var(--w)'></rect></svg>", "x", "stroke-width"));
    }

    [Fact]
    public void Attribute_names_are_matched_exactly_and_without_a_namespace()
    {
        // In an HTML document the parser lowercases attribute names; a name in another case is a different, unknown attribute in XML.
        Assert.Equal(Default("rect", "fill"), Prop("<svg><rect id=x xlink:fill=red></rect></svg>", "x", "fill"));
        MutableDocument m = MutableDocument.ParseXml("<svg xmlns='http://www.w3.org/2000/svg'><rect id='x' FILL='red'/><rect id='y' fill='red'/></svg>", "image/svg+xml");
        DocumentCommit c = m.Commit();
        Document xml = c.Snapshot.Document;
        DocumentStyles s = DocumentStyles.Create(xml, null, m.CreateStyleSourceOptions(c.Snapshot));
        Assert.NotEqual(s.GetStyle(xml.GetElementById("y")).GetPropertyValue("fill"), s.GetStyle(xml.GetElementById("x")).GetPropertyValue("fill"));
    }

    // ---- the attribute changing ----

    [Fact]
    public void Editing_the_attribute_restyles_the_element_and_its_descendants()
    {
        Document doc = Document.Parse("<svg><g id=g fill=red><rect id=r></rect></g><rect id=o></rect></svg>");
        DocumentStyles styles = DocumentStyles.Create(doc);
        styles.ComputeAll();
        string red = styles.GetStyle(doc.GetElementById("r")).GetPropertyValue("fill");
        string initial = styles.GetStyle(doc.GetElementById("o")).GetPropertyValue("fill");
        Assert.NotEqual(initial, red);

        EditResult er = doc.Apply([Edit.SetAttribute(doc.GetElementById("g"), "fill", "blue")]);
        RestyleResult res = styles.Restyle(er);
        Document d2 = res.Styles.Document;
        string blue = Prop("<svg><rect id=x style='fill:blue'></rect></svg>", "x", "fill");
        Assert.Equal(blue, res.Styles.GetStyle(d2.GetElementById("g")).GetPropertyValue("fill"));
        Assert.Equal(blue, res.Styles.GetStyle(d2.GetElementById("r")).GetPropertyValue("fill"));
        Assert.Equal(initial, res.Styles.GetStyle(d2.GetElementById("o")).GetPropertyValue("fill"));
        Assert.Equal(DocumentStyles.Create(d2).GetStyle(d2.GetElementById("r")).GetPropertyValue("fill"), blue);

        EditResult er2 = d2.Apply([Edit.RemoveAttribute(d2.GetElementById("g"), "fill")]);
        RestyleResult res2 = res.Styles.Restyle(er2);
        Assert.Equal(initial, res2.Styles.GetStyle(res2.Styles.Document.GetElementById("r")).GetPropertyValue("fill"));
    }

    [Fact]
    public void A_mutable_document_restyles_when_the_attribute_changes()
    {
        MutableDocument d = MutableDocument.Parse("<!doctype html><body><svg><g id=g><text id=t>x</text></g></svg><p id=p>y</p>");
        DocumentCommit c0 = d.Commit();
        DocumentStyles st = DocumentStyles.Create(c0.Snapshot.Document, null, d.CreateStyleSourceOptions(c0.Snapshot));
        string initial = st.GetStyle(c0.Snapshot.Document.GetElementById("t")).GetPropertyValue("font-size");

        MutableNode g = d.GetElementById("g");
        g.SetAttribute("font-size", "40");
        DocumentCommit c1 = d.Commit();
        RestyleResult r1 = st.Restyle(c1);
        Assert.Equal("40px", r1.Styles.GetStyle(c1.Snapshot.Document.GetElementById("t")).GetPropertyValue("font-size"));

        g.SetAttribute("font-size", "bogus");
        DocumentCommit c2 = d.Commit();
        RestyleResult r2 = r1.Styles.Restyle(c2);
        Assert.Equal(initial, r2.Styles.GetStyle(c2.Snapshot.Document.GetElementById("t")).GetPropertyValue("font-size"));

        g.SetAttribute("font-size", "20");
        d.GetElementById("p").SetAttribute("font-size", "99");
        DocumentCommit c3 = d.Commit();
        RestyleResult r3 = r2.Styles.Restyle(c3);
        Assert.Equal("20px", r3.Styles.GetStyle(c3.Snapshot.Document.GetElementById("t")).GetPropertyValue("font-size"));
        Assert.Equal(initial, r3.Styles.GetStyle(c3.Snapshot.Document.GetElementById("p")).GetPropertyValue("font-size"));

        g.RemoveAttribute("font-size");
        DocumentCommit c4 = d.Commit();
        RestyleResult r4 = r3.Styles.Restyle(c4);
        Assert.Equal(initial, r4.Styles.GetStyle(c4.Snapshot.Document.GetElementById("t")).GetPropertyValue("font-size"));
    }

    [Fact]
    public void Live_styles_follow_the_attribute()
    {
        MutableDocument d = MutableDocument.Parse("<!doctype html><style>g:hover{fill:green}</style><body><svg><g id=g fill=red><rect id=r></rect></g></svg>");
        DocumentCommit c0 = d.Commit();
        LiveDocumentStyles live = LiveDocumentStyles.Create(DocumentStyles.Create(c0.Snapshot.Document, null, d.CreateStyleSourceOptions(c0.Snapshot)));
        string red = Prop("<svg><rect id=x style='fill:red'></rect></svg>", "x", "fill");
        Assert.Equal(red, live.GetStyle(c0.Snapshot.Document.GetElementById("r")).GetPropertyValue("fill"));

        d.GetElementById("g").SetAttribute("fill", "blue");
        DocumentCommit c1 = d.Commit();
        RebaseResult rb = LiveDocumentStyles.Rebase(live, live.ToSnapshot().Restyle(c1), c0.Snapshot, c1.Snapshot);
        Assert.Equal(Prop("<svg><rect id=x style='fill:blue'></rect></svg>", "x", "fill"), rb.Styles.GetStyle(c1.Snapshot.Document.GetElementById("r")).GetPropertyValue("fill"));
    }
}
