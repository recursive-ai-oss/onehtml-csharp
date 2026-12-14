using System;
using System.Text;
using RecursiveAI.OneHtml.Css;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Style;

/// <summary>
/// Caller-supplied custom property values in the animation and transition origins (CSS Cascade 5 section 6.4), and the <c>zoom</c> property.
/// The registered-property cases follow what CSS Properties and Values API 1 says about computed values (the WPT animation files of that
/// specification drive the same values through script; here the value is handed in directly).
/// </summary>
public class CustomPropertyOverrideTests
{
    private static Document Parse(string html) => Document.Parse(Encoding.UTF8.GetBytes("<!doctype html>" + html));

    private const string RegLen = "@property --w{syntax:'<length>';inherits:true;initial-value:1px}";

    [Fact]
    public void An_override_reaches_var_on_the_element_and_by_inheritance_its_descendants()
    {
        Document doc = Parse("<style>div,p{width:var(--w,10px)}</style><div id=a><p id=b></p></div><div id=c></div>");
        DocumentStyles styles = DocumentStyles.Create(doc);
        var o = new CustomPropertyOverrides();
        o.Set(doc.GetElementById("a"), "--w", "20px");
        Assert.Equal("20px", styles.GetStyle(doc.GetElementById("a"), o).GetComputedValue("width"));
        Assert.Equal("20px", styles.GetStyle(doc.GetElementById("b"), o).GetComputedValue("width"));
        Assert.Equal("10px", styles.GetStyle(doc.GetElementById("c"), o).GetComputedValue("width"));
        Assert.Equal("10px", styles.GetStyle(doc.GetElementById("a")).GetComputedValue("width"));
    }

    [Fact]
    public void Elements_the_overrides_do_not_reach_return_the_plain_style_object()
    {
        Document doc = Parse("<style>div{width:var(--w,10px)}</style><div id=a><p id=b></p></div><div id=c><p id=d></p></div>");
        DocumentStyles styles = DocumentStyles.Create(doc);
        var o = new CustomPropertyOverrides();
        Assert.Same(styles.GetStyle(doc.GetElementById("a")), styles.GetStyle(doc.GetElementById("a"), o));
        Assert.Same(styles.GetStyle(doc.GetElementById("a")), styles.GetStyle(doc.GetElementById("a"), null));
        o.Set(doc.GetElementById("a"), "--w", "20px");
        Assert.Same(styles.GetStyle(doc.GetElementById("c")), styles.GetStyle(doc.GetElementById("c"), o));
        Assert.Same(styles.GetStyle(doc.GetElementById("d")), styles.GetStyle(doc.GetElementById("d"), o));
        Assert.Same(styles.GetStyle(doc.GetElementById("a")), styles.GetStyle(doc.GetElementById("a"), null));
    }

    [Fact]
    public void Reading_again_gives_the_same_object_and_changing_the_overrides_empties_the_cache()
    {
        Document doc = Parse("<style>div{width:var(--w,10px)}</style><div id=a><p id=b></p></div>");
        DocumentStyles styles = DocumentStyles.Create(doc);
        var o = new CustomPropertyOverrides();
        Node a = doc.GetElementById("a");
        o.Set(a, "--w", "20px");
        ComputedStyle first = styles.GetStyle(a, o);
        Assert.Same(first, styles.GetStyle(a, o));
        o.Set(a, "--w", "30px");
        Assert.Equal("30px", styles.GetStyle(a, o).GetComputedValue("width"));
        Assert.True(o.Remove(a, "--w"));
        Assert.Same(styles.GetStyle(a), styles.GetStyle(a, o));
        Assert.False(o.Remove(a, "--w"));
    }

    [Fact]
    public void A_registered_length_is_computed_with_the_elements_own_font_size_and_inherited_as_computed()
    {
        Document doc = Parse($"<style>{RegLen}div{{font-size:20px;width:var(--w)}}p{{font-size:10px;width:var(--w)}}</style><div id=a><p id=b></p></div>");
        DocumentStyles styles = DocumentStyles.Create(doc);
        var o = new CustomPropertyOverrides();
        o.Set(doc.GetElementById("a"), "--w", "2em");
        Assert.Equal("40px", styles.GetStyle(doc.GetElementById("a"), o).GetComputedValue("width"));
        Assert.Equal("40px", styles.GetStyle(doc.GetElementById("b"), o).GetComputedValue("width"));
        Assert.Equal("40px", styles.GetStyle(doc.GetElementById("b"), o).GetPropertyValue("--w"));
    }

    [Fact]
    public void A_registered_color_follows_the_elements_color_scheme()
    {
        Document doc = Parse("<style>@property --c{syntax:'<color>';inherits:true;initial-value:black}div{color-scheme:dark;background-color:var(--c)}</style><div id=a></div><div id=b style='color-scheme:light'></div>");
        DocumentStyles styles = DocumentStyles.Create(doc);
        var o = new CustomPropertyOverrides();
        o.Set(doc.GetElementById("a"), "--c", "light-dark(red, green)");
        o.Set(doc.GetElementById("b"), "--c", "light-dark(red, green)");
        Assert.Equal("rgb(0, 128, 0)", styles.GetStyle(doc.GetElementById("a"), o).GetComputedValue("background-color"));
        Assert.Equal("rgb(255, 0, 0)", styles.GetStyle(doc.GetElementById("b"), o).GetComputedValue("background-color"));
    }

    [Theory]
    [InlineData("true", "5px")]
    [InlineData("false", "1px")]
    public void A_value_that_does_not_match_the_syntax_is_invalid_at_computed_value_time(string inherits, string expected)
    {
        // Inheriting: unset keeps the parent's value (5px). Not inheriting: unset is the initial value (1px).
        Document doc = Parse($"<style>@property --w{{syntax:'<length>';inherits:{inherits};initial-value:1px}}#a{{--w:5px}}div,p{{width:var(--w)}}</style><div id=a><p id=b></p></div>");
        DocumentStyles styles = DocumentStyles.Create(doc);
        var o = new CustomPropertyOverrides();
        o.Set(doc.GetElementById("b"), "--w", "red");
        Assert.Equal(expected, styles.GetStyle(doc.GetElementById("b"), o).GetComputedValue("width"));
        Assert.Equal(expected, styles.GetStyle(doc.GetElementById("b"), o).GetPropertyValue("--w"));
    }

    [Fact]
    public void An_unregistered_property_takes_any_token_stream_and_a_var_in_an_override_is_substituted()
    {
        Document doc = Parse("<style>div{--k:7px;width:var(--w)}</style><div id=a></div>");
        DocumentStyles styles = DocumentStyles.Create(doc);
        var o = new CustomPropertyOverrides();
        o.Set(doc.GetElementById("a"), "--w", "calc(var(--k) * 2)");
        Assert.Equal("14px", styles.GetStyle(doc.GetElementById("a"), o).GetComputedValue("width"));
    }

    [Fact]
    public void A_cycle_through_an_override_is_invalid()
    {
        Document doc = Parse("<style>div{--w:1px;width:var(--w,9px)}</style><div id=a></div>");
        DocumentStyles styles = DocumentStyles.Create(doc);
        var o = new CustomPropertyOverrides();
        o.Set(doc.GetElementById("a"), "--w", "var(--w)");
        Assert.Equal("9px", styles.GetStyle(doc.GetElementById("a"), o).GetComputedValue("width"));
    }

    [Fact]
    public void The_animation_origin_loses_to_important_and_the_transition_origin_wins()
    {
        Document doc = Parse("<style>div{width:var(--w)}#a{--w:1px !important}#b{--w:2px}</style><div id=a></div><div id=b></div>");
        DocumentStyles styles = DocumentStyles.Create(doc);
        Node a = doc.GetElementById("a");
        Node b = doc.GetElementById("b");
        var o = new CustomPropertyOverrides();
        o.Set(a, "--w", "20px");
        o.Set(b, "--w", "20px");
        Assert.Equal("1px", styles.GetStyle(a, o).GetComputedValue("width"));
        Assert.Equal("20px", styles.GetStyle(b, o).GetComputedValue("width"));
        o.Set(a, "--w", "30px", CustomPropertyOverrideOrigin.Transition);
        o.Set(b, "--w", "30px", CustomPropertyOverrideOrigin.Transition);
        Assert.Equal("30px", styles.GetStyle(a, o).GetComputedValue("width"));
        Assert.Equal("30px", styles.GetStyle(b, o).GetComputedValue("width"));
    }

    [Fact]
    public void A_css_wide_keyword_works_as_in_a_declaration()
    {
        Document doc = Parse("<style>div{--w:3px;width:var(--w,9px)}</style><section style='--w:8px'><div id=a></div></section>");
        DocumentStyles styles = DocumentStyles.Create(doc);
        var o = new CustomPropertyOverrides();
        o.Set(doc.GetElementById("a"), "--w", "inherit");
        Assert.Equal("8px", styles.GetStyle(doc.GetElementById("a"), o).GetComputedValue("width"));
        o.Set(doc.GetElementById("a"), "--w", "initial");
        Assert.Equal("9px", styles.GetStyle(doc.GetElementById("a"), o).GetComputedValue("width"));
    }

    [Fact]
    public void An_override_gives_what_the_same_value_declared_on_the_element_gives()
    {
        // Compare every property of every element: overrides on two elements against a page that declares the same values in style attributes.
        const string Sheet = "<style>" + RegLen + "*{width:var(--w);height:calc(var(--w) * 2);margin-left:var(--w,3px)}section{font-size:30px}</style>";
        Document plain = Parse(Sheet + "<main id=m><section id=s><p id=p><b id=b></b></p><i id=i></i></section><aside id=x></aside></main>");
        Document declared = Parse(Sheet + "<main id=m><section id=s style='--w:2em'><p id=p><b id=b style='--w:7px'></b></p><i id=i></i></section><aside id=x></aside></main>");
        DocumentStyles ps = DocumentStyles.Create(plain);
        DocumentStyles ds = DocumentStyles.Create(declared);
        var o = new CustomPropertyOverrides();
        o.Set(plain.GetElementById("s"), "--w", "2em");
        o.Set(plain.GetElementById("b"), "--w", "7px");
        foreach (string id in new[] { "m", "s", "p", "b", "i", "x" })
        {
            ComputedStyle got = ps.GetStyle(plain.GetElementById(id), o);
            ComputedStyle want = ds.GetStyle(declared.GetElementById(id));
            foreach (string prop in new[] { "width", "height", "margin-left", "font-size", "--w" })
            {
                Assert.True(want.GetComputedValue(prop) == got.GetComputedValue(prop), $"{id} {prop}: {got.GetComputedValue(prop)} vs {want.GetComputedValue(prop)}");
            }
        }
    }

    [Fact]
    public void A_live_view_computes_under_the_current_state_and_recomputes_after_a_state_change()
    {
        Document doc = Parse("<style>div{width:var(--w,10px)}div:hover{--w:50px}</style><div id=a><p id=b></p></div>");
        LiveDocumentStyles live = LiveDocumentStyles.Create(DocumentStyles.Create(doc));
        Node a = doc.GetElementById("a");
        var o = new CustomPropertyOverrides();
        o.Set(doc.GetElementById("b"), "--w", "20px");
        Assert.Equal("20px", live.GetStyle(doc.GetElementById("b"), o).GetPropertyValue("--w"));
        o.Set(a, "--w", "30px");
        Assert.Equal("30px", live.GetStyle(a, o).GetComputedValue("width"));
        Assert.Equal("20px", live.GetStyle(doc.GetElementById("b"), o).GetPropertyValue("--w"));
        o.Remove(doc.GetElementById("b"), "--w");
        Assert.Equal("30px", live.GetStyle(doc.GetElementById("b"), o).GetPropertyValue("--w"));
        live.ApplyState(ElementStateChange.Hover(a));
        // The override is above the author's :hover value, so the plain style changes but the overridden one does not.
        Assert.Equal("50px", live.GetStyle(a).GetPropertyValue("--w"));
        Assert.Equal("30px", live.GetStyle(a, o).GetPropertyValue("--w"));
        o.Clear();
        Assert.Equal("50px", live.GetStyle(a, o).GetPropertyValue("--w"));
    }

    [Fact]
    public void Shadow_trees_inherit_the_override_through_the_flat_tree()
    {
        Document doc = Parse("<div id=h><template shadowrootmode=open><style>span{width:var(--w,4px)}</style><span id=s></span></template></div>");
        DocumentStyles styles = DocumentStyles.Create(doc);
        Node host = doc.GetElementById("h");
        Node span = host.ShadowRoot.GetElementById("s");
        var o = new CustomPropertyOverrides();
        o.Set(host, "--w", "12px");
        Assert.Equal("12px", styles.GetStyle(span, o).GetComputedValue("width"));
    }

    [Fact]
    public void Bad_arguments_are_refused()
    {
        Document doc = Parse("<div id=a></div>");
        Document other = Parse("<div id=a></div>");
        var o = new CustomPropertyOverrides();
        Node a = doc.GetElementById("a");
        Assert.Throws<ArgumentException>(() => o.Set(a, "w", "1px"));
        Assert.Throws<ArgumentException>(() => o.Set(a, "--", "1px"));
        Assert.Throws<ArgumentException>(() => o.Set(a, "--w", "1px; color: red"));
        Assert.Throws<ArgumentException>(() => o.Set(a, "--w", "a)"));
        Assert.Throws<ArgumentException>(() => o.Set(default, "--w", "1px"));
        o.Set(a, "--w", "1px");
        Assert.Throws<ArgumentException>(() => o.Set(other.GetElementById("a"), "--w", "1px"));
        DocumentStyles otherStyles = DocumentStyles.Create(other);
        Assert.Throws<ArgumentException>(() => otherStyles.GetStyle(other.GetElementById("a"), o));
    }

    [Fact]
    public void Reads_without_overrides_allocate_nothing_extra()
    {
        Document doc = Parse("<style>div{width:var(--w,10px)}</style><div id=a></div>");
        DocumentStyles styles = DocumentStyles.Create(doc);
        Node a = doc.GetElementById("a");
        var empty = new CustomPropertyOverrides();
        styles.GetStyle(a, empty);
        Assert.Equal(0, AllocationProbe.Smallest(() =>
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 1000; i++)
            {
                styles.GetStyle(a, empty);
                styles.GetStyle(a, null);
            }

            return GC.GetAllocatedBytesForCurrentThread() - before;
        }));
    }

    [Fact]
    public void Overridden_reads_after_the_first_allocate_nothing()
    {
        Document doc = Parse("<style>div{width:var(--w,10px)}</style><div id=a><p id=b><i id=c></i></p></div>");
        DocumentStyles styles = DocumentStyles.Create(doc);
        Node a = doc.GetElementById("a");
        Node c = doc.GetElementById("c");
        var o = new CustomPropertyOverrides();
        o.Set(a, "--w", "20px");
        styles.GetStyle(c, o);
        Assert.Equal(0, AllocationProbe.Smallest(() =>
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 1000; i++)
            {
                styles.GetStyle(c, o);
            }

            return GC.GetAllocatedBytesForCurrentThread() - before;
        }));
    }

    // ---- css-properties-values-api/animation, the cases about computed style (the interpolated value is what the caller hands in) ----

    private static StyleContext Registered(bool inherits) =>
        StyleContext.Default.WithRegisteredProperties([("--my-length", "<length>", inherits, "0px")]);

    [Fact]
    public void Wpt_custom_property_animation_inherited_used_by_standard_property()
    {
        // An inherited variable animated on the parent shows in a standard property of the child that uses it (a quarter of 100px).
        Document doc = Parse("<div id=container><div id=target style='margin-left:var(--my-length)'></div></div>");
        DocumentStyles styles = DocumentStyles.Create(doc, Registered(true));
        var o = new CustomPropertyOverrides();
        o.Set(doc.GetElementById("container"), "--my-length", "25px");
        Assert.Equal("25px", styles.GetStyle(doc.GetElementById("target"), o).GetComputedValue("margin-left"));
        Assert.Equal("0px", styles.GetStyle(doc.GetElementById("target")).GetComputedValue("margin-left"));
    }

    [Fact]
    public void Wpt_custom_property_animation_non_inherited_used_by_standard_property()
    {
        Document doc = Parse("<div id=target style='margin-left:var(--my-length)'><div id=child style='margin-left:var(--my-length)'></div></div>");
        DocumentStyles styles = DocumentStyles.Create(doc, Registered(false));
        var o = new CustomPropertyOverrides();
        o.Set(doc.GetElementById("target"), "--my-length", "25px");
        Assert.Equal("25px", styles.GetStyle(doc.GetElementById("target"), o).GetComputedValue("margin-left"));
        // A property that does not inherit is not passed down: the child has the initial value.
        Assert.Equal("0px", styles.GetStyle(doc.GetElementById("child"), o).GetComputedValue("margin-left"));
    }

    [Fact]
    public void Wpt_custom_property_transition_used_by_standard_property_uses_the_transition_origin()
    {
        Document doc = Parse("<style>#target{--my-length:80px !important;margin-left:var(--my-length)}</style><div id=target></div>");
        DocumentStyles styles = DocumentStyles.Create(doc, Registered(false));
        var o = new CustomPropertyOverrides();
        o.Set(doc.GetElementById("target"), "--my-length", "40px", CustomPropertyOverrideOrigin.Transition);
        Assert.Equal("40px", styles.GetStyle(doc.GetElementById("target"), o).GetComputedValue("margin-left"));
    }

    [Fact]
    public void Wpt_custom_property_animation_with_zoom_keeps_the_computed_length_unscaled()
    {
        // A zoomed element reports the animated length as handed in; zoom scales boxes at layout, not computed lengths.
        Document doc = Parse("<div id=target style='zoom:1.5'></div>");
        DocumentStyles styles = DocumentStyles.Create(doc, Registered(false));
        var o = new CustomPropertyOverrides();
        o.Set(doc.GetElementById("target"), "--my-length", "150px");
        ComputedStyle s = styles.GetStyle(doc.GetElementById("target"), o);
        Assert.Equal("150px", s.GetPropertyValue("--my-length"));
        Assert.Equal(1.5, s.Zoom);
    }

    // ---- zoom ----

    [Theory]
    [InlineData("zoom:2", "2")]
    [InlineData("zoom:150%", "1.5")]
    [InlineData("zoom:0", "0")]
    [InlineData("zoom:calc(1 + 1)", "2")]
    [InlineData("zoom:0.5;zoom:-1", "0.5")]
    [InlineData("zoom:1;zoom:wide", "1")]
    [InlineData("", "1")]
    public void Zoom_is_a_number_with_a_percentage_converted(string declaration, string expected)
    {
        Document doc = Parse($"<div id=a style='{declaration}'></div>");
        ComputedStyle s = DocumentStyles.Create(doc).GetStyle(doc.GetElementById("a"));
        Assert.Equal(expected, s.GetComputedValue("zoom"));
        Assert.Equal(double.Parse(expected, System.Globalization.CultureInfo.InvariantCulture), s.Zoom);
    }

    [Fact]
    public void Zoom_does_not_inherit_and_has_the_table_row()
    {
        Document doc = Parse("<div id=a style='zoom:2'><p id=b></p></div>");
        DocumentStyles styles = DocumentStyles.Create(doc);
        Assert.Equal(1, styles.GetStyle(doc.GetElementById("b")).Zoom);
        PropertyInfo row = PropertyTable.Find("zoom")!;
        Assert.Equal(PropertyInheritance.No, row.Inherited);
        Assert.Equal("1", row.InitialText);
    }

    [Fact]
    public void Zoom_works_with_var_and_with_a_registered_number_property()
    {
        Document doc = Parse("<style>@property --z{syntax:'<number>';inherits:false;initial-value:1}div{zoom:var(--z)}</style><div id=a></div>");
        DocumentStyles styles = DocumentStyles.Create(doc);
        var o = new CustomPropertyOverrides();
        o.Set(doc.GetElementById("a"), "--z", "1.25");
        Assert.Equal("1.25", styles.GetStyle(doc.GetElementById("a"), o).GetComputedValue("zoom"));
        Assert.Equal("1", styles.GetStyle(doc.GetElementById("a")).GetComputedValue("zoom"));
    }
}
