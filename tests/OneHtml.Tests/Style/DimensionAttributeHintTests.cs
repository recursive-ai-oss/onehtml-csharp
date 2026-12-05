using RecursiveAI.OneHtml.Css;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Style;

/// <summary>HTML Standard 15.4.3: which elements map width/height to dimension properties and which to aspect-ratio.</summary>
public class DimensionAttributeHintTests
{
    private static string Prop(string html, string property)
    {
        DocumentStyles s = CascadeTests.Styles(html);
        return s.GetStyle(s.Document.GetElementById("x")).GetPropertyValue(property);
    }

    [Fact]
    public void Canvas_gets_only_the_aspect_ratio()
    {
        const string h = "<canvas id=x width=300 height=150></canvas>";
        Assert.Equal("auto 300 / 150", Prop(h, "aspect-ratio"));
        Assert.Equal("auto", Prop(h, "width"));
        Assert.Equal("auto", Prop(h, "height"));
    }

    [Theory]
    [InlineData("<img id=x width=40 height=20>", "40px", "20px", "auto 40 / 20")]
    [InlineData("<video id=x width=40 height=20></video>", "40px", "20px", "auto 40 / 20")]
    [InlineData("<input id=x type=IMAGE width=40 height=20>", "40px", "20px", "auto 40 / 20")]
    [InlineData("<img id=x width=0 height=0>", "0px", "0px", "auto 0 / 0")]
    [InlineData("<img id=x width=1.5 height=2abc>", "1.5px", "2px", "auto 1.5 / 2")]
    [InlineData("<img id=x width=50% height=20>", "50%", "20px", "auto")]
    [InlineData("<img id=x width=40>", "40px", "auto", "auto")]
    [InlineData("<img id=x width=-4 height=20>", "auto", "20px", "auto")]
    [InlineData("<input id=x type=text width=40 height=20>", "auto", "auto", "auto")]
    public void Image_like_elements_map_dimensions_and_ratio(string html, string width, string height, string ratio)
    {
        Assert.Equal(width, Prop(html, "width"));
        Assert.Equal(height, Prop(html, "height"));
        Assert.Equal(ratio, Prop(html, "aspect-ratio"));
    }

    [Theory]
    [InlineData("<iframe id=x width=40 height=20></iframe>")]
    [InlineData("<embed id=x width=40 height=20>")]
    [InlineData("<object id=x width=40 height=20></object>")]
    public void Frames_and_plugins_map_dimensions_but_no_ratio(string html)
    {
        Assert.Equal("40px", Prop(html, "width"));
        Assert.Equal("20px", Prop(html, "height"));
        Assert.Equal("auto", Prop(html, "aspect-ratio"));
    }

    [Theory]
    [InlineData("300", "150", "auto 300 / 150")]
    [InlineData("+3", "0", "auto 3 / 0")]
    [InlineData("-0", "5", "auto 0 / 5")]
    [InlineData("10px", "20.9", "auto 10 / 20")]
    [InlineData("-1", "5", "auto")]
    [InlineData("x", "5", "auto")]
    [InlineData("5", "", "auto")]
    [InlineData("50%", "5", "auto 50 / 5")]
    public void Canvas_values_follow_the_non_negative_integer_rules(string w, string h, string ratio) =>
        Assert.Equal(ratio, Prop("<canvas id=x width='" + w + "' height='" + h + "'></canvas>", "aspect-ratio"));

    [Fact]
    public void Author_rules_beat_the_hint()
    {
        Assert.Equal("1/1", Prop("<style>img{aspect-ratio:1/1}</style><img id=x width=40 height=20>", "aspect-ratio"));
    }
}
