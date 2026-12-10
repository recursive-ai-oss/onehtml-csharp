using System.Linq;
using RecursiveAI.OneHtml.Css;
using RecursiveAI.OneHtml.Editing;
using RecursiveAI.OneHtml.Selectors;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Style;

/// <summary>
/// The meter region pseudo-classes (<c>:optimum</c>, <c>:suboptimum</c>, <c>:even-less-good</c>), judged from the attributes by the HTML gauge
/// algorithm, and the <c>::slider-track</c> and <c>::slider-fill</c> parts of a meter.
/// </summary>
public class MeterRegionTests
{
    private static readonly string[] NonMeters = ["p", "d", "i", "s"];
    private static readonly string[] Values = ["5", "9"];
    private static readonly string[] Regions = [":optimum", ":suboptimum", ":even-less-good"];

    private static string Region(string meterAttrs)
    {
        Document doc = Document.Parse($"<meter id=m {meterAttrs}></meter>");
        Node m = doc.GetElementById("m");
        string r = "";
        if (m.Matches(":optimum"))
        {
            r += "o";
        }

        if (m.Matches(":suboptimum"))
        {
            r += "s";
        }

        if (m.Matches(":even-less-good"))
        {
            r += "e";
        }

        return r;
    }

    [Theory]
    // Defaults: min 0, max 1, value 0, low = min, high = max, optimum = the midpoint: everything is between low and high.
    [InlineData("", "o")]
    [InlineData("value=0.7", "o")]
    // Optimum between the boundaries: outside them is suboptimal; the boundaries themselves are inside.
    [InlineData("min=0 max=10 low=3 high=7 optimum=5 value=5", "o")]
    [InlineData("min=0 max=10 low=3 high=7 optimum=5 value=3", "o")]
    [InlineData("min=0 max=10 low=3 high=7 optimum=5 value=7", "o")]
    [InlineData("min=0 max=10 low=3 high=7 optimum=5 value=2.9", "s")]
    [InlineData("min=0 max=10 low=3 high=7 optimum=5 value=7.1", "s")]
    // Optimum below low: the low part is optimum, the middle suboptimal, the high part even less good.
    [InlineData("min=0 max=10 low=3 high=7 optimum=1 value=2", "o")]
    [InlineData("min=0 max=10 low=3 high=7 optimum=1 value=5", "s")]
    [InlineData("min=0 max=10 low=3 high=7 optimum=1 value=8", "e")]
    // Optimum above high: mirrored.
    [InlineData("min=0 max=10 low=3 high=7 optimum=9 value=8", "o")]
    [InlineData("min=0 max=10 low=3 high=7 optimum=9 value=5", "s")]
    [InlineData("min=0 max=10 low=3 high=7 optimum=9 value=1", "e")]
    // Only some boundaries given.
    [InlineData("low=0.25 optimum=0 value=0.1", "o")]
    [InlineData("low=0.25 optimum=0 value=0.5", "s")]
    [InlineData("high=0.75 optimum=1 value=0.9", "o")]
    [InlineData("high=0.75 optimum=1 value=0.5", "s")]
    [InlineData("low=0.25 high=0.75 optimum=1 value=0.1", "e")]
    [InlineData("low=0.25 high=0.75 optimum=0 value=0.9", "e")]
    // Out of order and out of range values are clamped.
    [InlineData("min=0 max=10 low=8 high=2 optimum=5 value=9", "e")]
    [InlineData("min=0 max=10 low=8 high=2 optimum=5 value=8", "s")]
    [InlineData("min=0 max=10 low=8 high=2 optimum=5 value=1", "o")]
    [InlineData("min=0 max=10 low=-5 high=50 optimum=5 value=100", "o")]
    [InlineData("min=0 max=10 low=3 high=7 optimum=100 value=100", "o")]
    [InlineData("min=0 max=10 low=3 high=7 optimum=-100 value=100", "e")]
    [InlineData("min=0 max=10 low=3 high=7 optimum=1 value=-4", "o")]
    // max below min is raised to min: a gauge of one point.
    [InlineData("min=5 max=2 value=9", "o")]
    // Unparsable values take the defaults; the number parser takes the longest prefix and skips leading whitespace.
    [InlineData("low=abc high=xyz optimum=?? value=zzz", "o")]
    [InlineData("min=0 max=10 low=3 high=7 optimum=1 value=' 8px'", "e")]
    [InlineData("min=0 max=10 low=3 high=7 optimum=1 value=8e0", "e")]
    [InlineData("min=0 max=10 low=3 high=7 optimum=1 value=1e999", "o")]
    [InlineData("min=0 max=10 low=3 high=7 optimum=1 value=.5", "o")]
    [InlineData("min=0 max=10 low=3 high=7 optimum=1 value=+5", "s")]
    public void The_value_falls_in_the_region_the_gauge_algorithm_gives(string attrs, string expected)
    {
        Assert.Equal(expected, Region(attrs));
    }

    [Fact]
    public void Exactly_one_region_matches_a_meter_and_none_matches_another_element()
    {
        Document doc = Document.Parse("<meter id=m value=0.3 low=0.5 optimum=0.9 high=0.8></meter><progress id=p value=0.3></progress><div id=d value=0.3></div><input id=i value=0.3><svg><meter id=s></meter></svg>");
        foreach (string id in NonMeters)
        {
            Node n = doc.GetElementById(id);
            Assert.False(n.Matches(":optimum") || n.Matches(":suboptimum") || n.Matches(":even-less-good") || n.Matches(":not(:not(:optimum))"));
            Assert.True(n.Matches(":not(:optimum)"));
        }

        Node m = doc.GetElementById("m");
        Assert.Equal(1, Regions.Count(r => m.Matches(r)));
    }

    [Fact]
    public void The_pseudo_classes_serialize_and_weigh_like_other_pseudo_classes()
    {
        SelectorList l = SelectorList.Parse("meter:optimum, meter:suboptimum:even-less-good, :OPTIMUM");
        Assert.Equal(new Specificity(0, 1, 1), l.GetSpecificity(0));
        Assert.Equal(new Specificity(0, 2, 1), l.GetSpecificity(1));
        Assert.Equal("meter:optimum, meter:suboptimum:even-less-good, :optimum", l.ToString());
        Assert.Equal(new Specificity(0, 1, 0), SelectorList.Parse(":is(:suboptimum)").GetSpecificity(0));
    }

    [Fact]
    public void A_rule_on_a_region_styles_the_meters_in_it_and_follows_attribute_edits()
    {
        Document doc = Document.Parse("<style>meter{outline-width:1px}meter:optimum{outline-width:2px}meter:suboptimum{outline-width:3px}meter:even-less-good{outline-width:4px}</style>"
            + "<meter id=a min=0 max=10 low=3 high=7 optimum=1 value=2></meter>");
        DocumentStyles styles = DocumentStyles.Create(doc);
        Assert.Equal("2px", styles.StyleOf(doc.GetElementById("a").Index).GetPropertyValue("outline-width"));
        string[] expect = ["2px", "3px", "4px"];
        int k = 0;
        foreach (string v in Values)
        {
            Node a = doc.GetElementById("a");
            EditResult r = doc.Apply([Edit.SetAttribute(a, "value", v)]);
            Assert.True(r.Succeeded, r.Failure);
            RestyleResult rs = styles.Restyle(r);
            Node na = r.Document!.GetElementById("a");
            Assert.Equal(expect[++k], rs.Styles.StyleOf(na.Index).GetPropertyValue("outline-width"));
            Assert.Equal(expect[k], DocumentStyles.Create(r.Document).StyleOf(na.Index).GetPropertyValue("outline-width"));
            doc = r.Document;
            styles = rs.Styles;
        }

        // Changing the optimum moves the regions without touching the value.
        EditResult r2 = doc.Apply([Edit.SetAttribute(doc.GetElementById("a"), "optimum", "9")]);
        RestyleResult rs2 = styles.Restyle(r2);
        Assert.Equal("2px", rs2.Styles.StyleOf(r2.Document!.GetElementById("a").Index).GetPropertyValue("outline-width"));
    }

    [Fact]
    public void A_meter_has_a_track_and_a_fill_with_the_base_appearance_defaults()
    {
        Document doc = Document.Parse("<meter id=m value=0.5 style=color:red></meter>");
        DocumentStyles styles = DocumentStyles.Create(doc);
        Node m = doc.GetElementById("m");
        ComputedStyle track = styles.GetPseudoStyle(m, PseudoElementKind.SliderTrack)!;
        ComputedStyle fill = styles.GetPseudoStyle(m, PseudoElementKind.SliderFill)!;
        Assert.Equal("block", track.GetPropertyValue("display"));
        Assert.Equal("1em", track.GetPropertyValue("block-size"));
        Assert.Equal("100%", track.GetPropertyValue("inline-size"));
        Assert.Equal("1px", track.GetPropertyValue("border-top-width"));
        Assert.Equal("block", fill.GetPropertyValue("display"));
        Assert.Equal("100%", fill.GetPropertyValue("block-size"));
        Assert.Equal("currentColor", fill.GetPropertyValue("background-color"));
        Assert.Equal(track.GetPropertyValue("color"), fill.GetPropertyValue("color"));
        Assert.Null(styles.GetPseudoStyle(m, PseudoElementKind.SliderThumb));
    }

    [Fact]
    public void Author_rules_style_the_parts_of_a_meter_by_region_and_every_name()
    {
        const string h = "<style>meter::slider-fill{outline-width:2px}meter:suboptimum::slider-fill{outline-width:3px}meter::-moz-range-track{outline-width:5px}</style>"
            + "<meter id=a value=0.5></meter><meter id=b low=0.7 high=0.9 optimum=0.8 value=0.5></meter><div id=c></div><progress id=d></progress>";
        Document doc = Document.Parse(h);
        DocumentStyles styles = DocumentStyles.Create(doc);
        Assert.Equal("2px", styles.GetPseudoStyle(doc.GetElementById("a"), PseudoElementKind.SliderFill)!.GetPropertyValue("outline-width"));
        Assert.Equal("3px", styles.GetPseudoStyle(doc.GetElementById("b"), PseudoElementKind.SliderFill)!.GetPropertyValue("outline-width"));
        Assert.Equal("5px", styles.GetPseudoStyle(doc.GetElementById("b"), PseudoElementKind.SliderTrack)!.GetPropertyValue("outline-width"));
        Assert.Null(styles.GetPseudoStyle(doc.GetElementById("c"), PseudoElementKind.SliderFill));
        Assert.Null(styles.GetPseudoStyle(doc.GetElementById("d"), PseudoElementKind.SliderTrack));
    }

    [Fact]
    public void Chromes_meter_part_names_style_the_track_and_the_fill_in_their_own_region_only()
    {
        const string h = "<style>"
            + "meter::-webkit-meter-bar{outline-width:4px}"
            + "meter::-webkit-meter-optimum-value{outline-width:1px}"
            + "meter::-webkit-meter-suboptimum-value{outline-width:2px}"
            + "meter::-webkit-meter-even-less-good-value{outline-width:3px}"
            + "input::-webkit-meter-optimum-value{outline-width:9px}</style>"
            + "<meter id=o value=0.5></meter>"
            + "<meter id=s low=0.7 high=0.9 optimum=0.8 value=0.5></meter>"
            + "<meter id=e low=3 high=7 optimum=1 min=0 max=10 value=8></meter>"
            + "<input id=r type=range><progress id=p></progress>";
        Document doc = Document.Parse(h);
        DocumentStyles styles = DocumentStyles.Create(doc);
        string? Fill(string id) => styles.GetPseudoStyle(doc.GetElementById(id), PseudoElementKind.SliderFill)?.GetPropertyValue("outline-width");
        Assert.Equal("1px", Fill("o"));
        Assert.Equal("2px", Fill("s"));
        Assert.Equal("3px", Fill("e"));
        Assert.Equal("4px", styles.GetPseudoStyle(doc.GetElementById("e"), PseudoElementKind.SliderTrack)!.GetPropertyValue("outline-width"));
        // Not a meter: no box for the fill, and the track of a range input is not the meter's bar.
        Assert.NotEqual("9px", Fill("r"));
        Assert.Null(styles.GetPseudoStyle(doc.GetElementById("p"), PseudoElementKind.SliderFill));
        Assert.NotEqual("4px", styles.GetPseudoStyle(doc.GetElementById("r"), PseudoElementKind.SliderTrack)!.GetPropertyValue("outline-width"));
    }

    [Fact]
    public void A_meter_value_part_weighs_a_pseudo_element_and_its_state_and_the_inner_element_stays_unknown()
    {
        // (0,1,1) beats a plain (0,0,2) selector, loses to (0,2,1), and the later of two equals wins.
        const string h = "<style>meter.x::slider-fill{outline-width:5px}meter::-webkit-meter-optimum-value{outline-width:1px}"
            + "meter::slider-fill{outline-width:7px}meter:optimum:not(:hover)::slider-fill{outline-width:6px}"
            + "meter::-webkit-meter-inner-element{outline-width:8px}</style><meter id=a class=x value=0.5></meter><meter id=b value=0.5></meter>";
        Document doc = Document.Parse(h);
        DocumentStyles styles = DocumentStyles.Create(doc);
        // a: meter.x::slider-fill is (0,1,2) and wins over the (0,1,1) rule; b: :optimum:not(:hover) is (0,2,1) and wins over everything.
        Assert.Equal("6px", styles.GetPseudoStyle(doc.GetElementById("b"), PseudoElementKind.SliderFill)!.GetPropertyValue("outline-width"));
        Assert.Equal("6px", styles.GetPseudoStyle(doc.GetElementById("a"), PseudoElementKind.SliderFill)!.GetPropertyValue("outline-width"));
        Assert.NotEqual("8px", styles.GetPseudoStyle(doc.GetElementById("a"), PseudoElementKind.SliderTrack)!.GetPropertyValue("outline-width"));

        const string h2 = "<style>meter::-webkit-meter-optimum-value{outline-width:1px}meter::slider-fill{outline-width:7px}</style><meter id=a value=0.5></meter>";
        Document d2 = Document.Parse(h2);
        Assert.Equal("1px", DocumentStyles.Create(d2).GetPseudoStyle(d2.GetElementById("a"), PseudoElementKind.SliderFill)!.GetPropertyValue("outline-width"));
    }

    [Fact]
    public void Range_inputs_keep_their_parts_and_their_defaults()
    {
        Document doc = Document.Parse("<input id=r type=range><input id=t>");
        DocumentStyles styles = DocumentStyles.Create(doc);
        ComputedStyle track = styles.GetPseudoStyle(doc.GetElementById("r"), PseudoElementKind.SliderTrack)!;
        Assert.Equal("1", track.GetPropertyValue("flex-grow"));
        Assert.Equal("none", track.GetPropertyValue("border-top-style"));
        Assert.NotNull(styles.GetPseudoStyle(doc.GetElementById("r"), PseudoElementKind.SliderThumb));
        Assert.Null(styles.GetPseudoStyle(doc.GetElementById("t"), PseudoElementKind.SliderTrack));
        Assert.Null(styles.GetPseudoStyle(doc.GetElementById("t"), PseudoElementKind.SliderFill));
    }
}
