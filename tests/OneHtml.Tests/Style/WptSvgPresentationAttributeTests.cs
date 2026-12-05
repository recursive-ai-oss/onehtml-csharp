using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using RecursiveAI.OneHtml.Css;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Style;

/// <summary>
/// WPT <c>svg/styling/presentation-attributes-{relevant,irrelevant,unknown,special-cases}.html</c>, run without a browser. The pages are script
/// driven: each test appends an SVG element, reads a property, sets one attribute (and a second attribute, to provoke bugs) and reads the property
/// again. Here the same two reads are two parsed documents. The property table comes from the vendored <c>presentation-attributes.js</c>; a property the
/// library has no table entry for is skipped where the page's <c>CSS.supports(p, "initial")</c> guard would skip it.
/// </summary>
public class WptSvgPresentationAttributeTests(ITestOutputHelper output)
{
    private static string Dir { get; } = Path.Combine(TestPaths.TestData, "wpt", "svg-styling");

    private sealed record Entry(string Property, string[] Values, string Relevant, string? Irrelevant);

    private static readonly Regex EntryPattern = new(
        @"""(?<p>[a-z-]+)"":\s*\{\s*value:\s*(?:\[(?<vs>[^\]]*)\]|""(?<v>[^""]*)""),\s*relevantElement:\s*""(?<r>\w+)"",\s*irrelevantElement:\s*(?:""(?<i>\w+)""|null)",
        RegexOptions.CultureInvariant);

    private static List<Entry> Entries()
    {
        string js = File.ReadAllText(Path.Combine(Dir, "svg", "styling", "presentation-attributes.js"));
        var list = new List<Entry>();
        foreach (Match m in EntryPattern.Matches(js))
        {
            string[] values = m.Groups["vs"].Success
                ? [.. Regex.Matches(m.Groups["vs"].Value, "\"([^\"]*)\"").Select(x => x.Groups[1].Value)]
                : [m.Groups["v"].Value];
            list.Add(new Entry(m.Groups["p"].Value, values, m.Groups["r"].Value, m.Groups["i"].Success ? m.Groups["i"].Value : null));
        }

        return list;
    }

    private static bool Supported(string property) => PropertyIds.Get(property) >= 0;

    // presentationAttributeIsSupported: the property's computed value before and after the attribute (and a second, unrelated one) is set.
    private static bool IsSupported(string element, string attribute, string value, string property)
    {
        string other = attribute == "stroke" ? "fill" : "stroke";
        string before = Read($"<svg><{element} id=t></{element}></svg>", property);
        string after = Read($"<svg><{element} id=t {attribute}=\"{value}\" {other}=red></{element}></svg>", property);
        return before != after;
    }

    private static string Read(string html, string property)
    {
        DocumentStyles s = CascadeTests.Styles(html);
        return s.GetStyle(s.Document.GetElementById("t")).GetPropertyValue(property);
    }

    private static bool AnySupported(string element, string attribute, string[] values, string property) =>
        values.Any(v => IsSupported(element, attribute, v, property));

    // Properties the pages expect to be supported that the library does not apply, with the reason; none at present.
    private static readonly Dictionary<string, string> Documented = new(StringComparer.Ordinal);

    private (int Passed, List<string> Failed) Run(string kind, Func<Entry, string?> elementOf)
    {
        int passed = 0;
        var failed = new List<string>();
        foreach (Entry e in Entries())
        {
            if (!Supported(e.Property) || elementOf(e) is not { } element)
            {
                continue;
            }

            if (AnySupported(element, e.Property, e.Values, e.Property))
            {
                passed++;
            }
            else
            {
                failed.Add(e.Property + " on " + element);
            }
        }

        output.WriteLine($"{kind}: {passed} passed, {failed.Count} failed" + (failed.Count > 0 ? ": " + string.Join(", ", failed) : ""));
        return (passed, failed);
    }

    [Fact]
    public void Properties_are_supported_on_relevant_elements()
    {
        (int passed, List<string> failed) = Run("relevant", e => e.Relevant);
        Assert.Equal(0, failed.Count(f => !Documented.ContainsKey(f)));
        Assert.Equal(70, passed);
    }

    [Fact]
    public void Properties_are_supported_on_irrelevant_elements()
    {
        (int passed, List<string> failed) = Run("irrelevant", e => e.Irrelevant);
        Assert.Equal(0, failed.Count(f => !Documented.ContainsKey(f)));
        Assert.Equal(59, passed);
    }

    [Fact]
    public void Properties_are_supported_on_unknown_svg_elements()
    {
        (int passed, List<string> failed) = Run("unknown", e => e.Irrelevant is null ? null : "unknown");
        Assert.Equal(0, failed.Count(f => !Documented.ContainsKey(f)));
        Assert.Equal(59, passed);
    }

    [Theory]
    [InlineData("circle", "cx cy")]
    [InlineData("ellipse", "cx cy")]
    [InlineData("foreignObject", "x y width height")]
    [InlineData("image", "x y width height")]
    [InlineData("rect", "x y width height")]
    [InlineData("circle", "r")]
    [InlineData("ellipse", "rx ry")]
    [InlineData("rect", "rx ry")]
    public void Geometry_attributes_are_supported_on_their_elements(string element, string attributes)
    {
        foreach (string a in attributes.Split(' '))
        {
            Assert.True(IsSupported(element, a, "1", a), $"{a} on {element}");
        }
    }

    [Fact]
    public void Path_data_is_supported_on_path_and_geometry_attributes_are_not_supported_elsewhere()
    {
        Assert.True(IsSupported("path", "d", "M0,0 L1,1", "d"));
        foreach (string a in new[] { "cx", "cy", "x", "y", "width", "height", "r", "rx", "ry" })
        {
            Assert.False(IsSupported("g", a, "1", a), $"{a} on g");
        }

        Assert.False(IsSupported("g", "d", "M0,0 L1,1", "d"));
        foreach (string a in new[] { "width", "height" })
        {
            Assert.False(IsSupported("svg", a, "1", a), $"{a} on svg");
        }
    }

    [Fact]
    public void Fill_is_not_supported_on_animation_elements()
    {
        foreach (string e in new[] { "animate", "animateMotion", "animateTransform", "set" })
        {
            Assert.False(IsSupported(e, "fill", "blue", "fill"), e);
        }
    }

    [Fact]
    public void Transform_attributes_have_the_spellings_of_their_elements()
    {
        Assert.True(IsSupported("g", "transform", "scale(2)", "transform"));
        Assert.True(IsSupported("pattern", "patternTransform", "scale(2)", "transform"));
        Assert.True(IsSupported("linearGradient", "gradientTransform", "scale(2)", "transform"));
        Assert.True(IsSupported("radialGradient", "gradientTransform", "scale(2)", "transform"));
        foreach (string e in new[] { "pattern", "linearGradient", "radialGradient" })
        {
            Assert.False(IsSupported(e, "transform", "scale(2)", "transform"), e);
        }

        foreach (string e in new[] { "g", "linearGradient", "radialGradient" })
        {
            Assert.False(IsSupported(e, "patternTransform", "scale(2)", "transform"), e);
        }

        foreach (string e in new[] { "g", "pattern" })
        {
            Assert.False(IsSupported(e, "gradientTransform", "scale(2)", "transform"), e);
        }
    }

    // svg/geometry/parsing/negative-presentation-attribute-computed.svg: a negative r, rx or ry in an attribute is invalid and computes to the initial value.
    [Theory]
    [InlineData("<ellipse id=t cx=50 cy=50 rx=-20 ry=30></ellipse>", "rx", "auto")]
    [InlineData("<ellipse id=t cx=50 cy=50 rx=30 ry=-20></ellipse>", "ry", "auto")]
    [InlineData("<circle id=t cx=50 cy=50 r=-20></circle>", "r", "0")]
    [InlineData("<circle id=t cx=-20 cy=50 r=30></circle>", "cx", "-20px")]
    public void Negative_geometry_values(string element, string property, string expected) =>
        Assert.Equal(expected, Read("<svg>" + element + "</svg>", property));

    // css/css-variables/variable-presentation-attribute.html, the three stroke-width cases.
    [Fact]
    public void Var_in_presentation_attributes()
    {
        const string h = "<style>body{--stroke3:5px}</style><body><svg>" +
            "<rect id=box1 stroke-width='var(--stroke1)' style='--stroke1: 10px'></rect>" +
            "<rect id=box2 stroke-width='var(--stroke2)' style='--stroke2: 20px'></rect>" +
            "<rect id=box3 stroke-width='var(--stroke3)'></rect></svg>";
        DocumentStyles s = CascadeTests.Styles(h);
        Assert.Equal("10px", s.GetStyle(s.Document.GetElementById("box1")).GetPropertyValue("stroke-width"));
        Assert.Equal("20px", s.GetStyle(s.Document.GetElementById("box2")).GetPropertyValue("stroke-width"));
        Assert.Equal("5px", s.GetStyle(s.Document.GetElementById("box3")).GetPropertyValue("stroke-width"));
    }
}
