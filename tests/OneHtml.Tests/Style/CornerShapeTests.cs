using System.Collections.Generic;
using System.Linq;
using System.Text;
using RecursiveAI.OneHtml.Css;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Style;

/// <summary>
/// Corner shapes (CSS Borders 4 sections 4 and 5): the physical and logical <c>corner-*-shape</c> longhands order against each other by declaration
/// order and follow the writing mode and direction as the border radii do; the side and corner shorthands expand to their shape and radius longhands.
/// </summary>
public class CornerShapeTests
{
    private static readonly string[] Physical = ["top-left", "top-right", "bottom-right", "bottom-left"];

    private static ComputedStyle Style(string declarations)
    {
        Document doc = Document.Parse(Encoding.UTF8.GetBytes("<!doctype html><div id=t style=\"" + declarations + "\"></div>"));
        return DocumentStyles.Create(doc, StyleContext.Default).GetStyle(doc.GetElementById("t"));
    }

    // Longhand name -> text ("initial" for a longhand the shorthand resets), every leaf the shorthand sets.
    private static Dictionary<string, string> Expand(string shorthand, string value)
    {
        ShorthandExpansion e = Shorthands.Expand(shorthand, CssTree.ParseComponentValueList(value).Values);
        Assert.Equal(ShorthandStatus.Expanded, e.Status);
        return e.Longhands.ToDictionary(l => l.Name, l => l.Keyword != CssWideKeyword.None ? CssWideKeywords.ToCss(l.Keyword) : l.Value.Raw.ToString().Trim());
    }

    private static bool Invalid(string shorthand, string value) =>
        Shorthands.Expand(shorthand, CssTree.ParseComponentValueList(value).Values).Status == ShorthandStatus.Invalid;

    // The physical corner of each logical corner (block side, inline side), written out from CSS Logical Properties 1 section 4.3 for each mode.
    public static IEnumerable<object[]> Modes()
    {
        yield return new object[] { "horizontal-tb", "ltr", "top-left", "top-right", "bottom-left", "bottom-right" };
        yield return new object[] { "horizontal-tb", "rtl", "top-right", "top-left", "bottom-right", "bottom-left" };
        yield return new object[] { "vertical-rl", "ltr", "top-right", "bottom-right", "top-left", "bottom-left" };
        yield return new object[] { "vertical-rl", "rtl", "bottom-right", "top-right", "bottom-left", "top-left" };
        yield return new object[] { "vertical-lr", "ltr", "top-left", "bottom-left", "top-right", "bottom-right" };
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public void A_logical_corner_shape_declared_last_overrides_the_physical_one_it_maps_to(string wm, string dir, string ss, string se, string es, string ee)
    {
        string[] logical = ["start-start", "start-end", "end-start", "end-end"];
        string[] expected = [ss, se, es, ee];
        for (int k = 0; k < 4; k++)
        {
            ComputedStyle s = Style($"writing-mode:{wm};direction:{dir};corner-{expected[k]}-shape:bevel;corner-{logical[k]}-shape:scoop");
            foreach (string corner in Physical)
            {
                Assert.Equal(corner == expected[k] ? "superellipse(-1)" : "superellipse(1)", s.GetComputedValue($"corner-{corner}-shape"));
            }

            // The logical name reads the same value.
            Assert.Equal("superellipse(-1)", s.GetComputedValue($"corner-{logical[k]}-shape"));
        }
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public void A_physical_corner_shape_declared_last_overrides_the_logical_one(string wm, string dir, string ss, string se, string es, string ee)
    {
        string[] logical = ["start-start", "start-end", "end-start", "end-end"];
        string[] expected = [ss, se, es, ee];
        for (int k = 0; k < 4; k++)
        {
            ComputedStyle s = Style($"writing-mode:{wm};direction:{dir};corner-{logical[k]}-shape:scoop;corner-{expected[k]}-shape:notch");
            foreach (string corner in Physical)
            {
                Assert.Equal(corner == expected[k] ? "superellipse(-infinity)" : "superellipse(1)", s.GetComputedValue($"corner-{corner}-shape"));
            }
        }
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public void Shapes_land_on_the_same_corners_as_the_radii(string wm, string dir, string ss, string se, string es, string ee)
    {
        string[] logical = ["start-start", "start-end", "end-start", "end-end"];
        string[] expected = [ss, se, es, ee];
        string decls = $"writing-mode:{wm};direction:{dir};";
        for (int k = 0; k < 4; k++)
        {
            decls += $"corner-{logical[k]}-shape:superellipse({k + 3});border-{logical[k]}-radius:{k + 1}px;";
        }

        ComputedStyle s = Style(decls);
        for (int k = 0; k < 4; k++)
        {
            Assert.Equal($"superellipse({k + 3})", s.GetComputedValue($"corner-{expected[k]}-shape"));
            Assert.Equal($"{k + 1}px", s.GetComputedValue($"border-{expected[k]}-radius"));
        }
    }

    [Theory]
    [InlineData("horizontal-tb", "ltr", "corner-block-start", "bevel 10px 20px", "border-top-left-radius:10px;border-top-right-radius:20px;corner-top-left-shape:superellipse(0);corner-top-right-shape:superellipse(0)")]
    [InlineData("horizontal-tb", "rtl", "corner-block-start", "bevel 10px 20px", "border-top-right-radius:10px;border-top-left-radius:20px;corner-top-right-shape:superellipse(0)")]
    [InlineData("vertical-rl", "ltr", "corner-block-start", "bevel 10px 20px", "border-top-right-radius:10px;border-bottom-right-radius:20px;corner-top-right-shape:superellipse(0);corner-bottom-right-shape:superellipse(0)")]
    [InlineData("horizontal-tb", "ltr", "corner-inline-start", "scoop 10px 20px", "border-top-left-radius:10px;border-bottom-left-radius:20px;corner-top-left-shape:superellipse(-1);corner-bottom-left-shape:superellipse(-1)")]
    [InlineData("horizontal-tb", "rtl", "corner-inline-start", "scoop 10px 20px", "border-top-right-radius:10px;border-bottom-right-radius:20px;corner-top-right-shape:superellipse(-1);corner-bottom-right-shape:superellipse(-1)")]
    public void Logical_corner_shorthands_follow_the_writing_mode(string wm, string dir, string property, string value, string expectations)
    {
        ComputedStyle s = Style($"writing-mode:{wm};direction:{dir};{property}:{value}");
        foreach (string e in expectations.Split(';'))
        {
            string[] kv = e.Split(':', 2);
            Assert.Equal(kv[1], s.GetComputedValue(kv[0]));
        }
    }

    [Fact]
    public void Corner_shape_longhand_keywords_compute_to_superellipse_parameters()
    {
        ComputedStyle s = Style("corner-top-left-shape:squircle;corner-top-right-shape:superellipse(calc(0.5 * 4));corner-bottom-right-shape:superellipse( -1);corner-bottom-left-shape:square");
        Assert.Equal("superellipse(2)", s.GetComputedValue("corner-top-left-shape"));
        Assert.Equal("superellipse(2)", s.GetComputedValue("corner-top-right-shape"));
        Assert.Equal("superellipse(-1)", s.GetComputedValue("corner-bottom-right-shape"));
        Assert.Equal("superellipse(infinity)", s.GetComputedValue("corner-bottom-left-shape"));
        Assert.Equal("superellipse(1)", Style(string.Empty).GetComputedValue("corner-start-end-shape"));
    }

    [Theory]
    [InlineData("corner-shape", "bevel notch", "corner-top-left-shape=bevel corner-top-right-shape=notch corner-bottom-right-shape=bevel corner-bottom-left-shape=notch")]
    [InlineData("corner-shape", "scoop", "corner-top-left-shape=scoop corner-top-right-shape=scoop corner-bottom-right-shape=scoop corner-bottom-left-shape=scoop")]
    [InlineData("corner-shape", "round scoop square", "corner-top-left-shape=round corner-top-right-shape=scoop corner-bottom-right-shape=square corner-bottom-left-shape=scoop")]
    [InlineData("corner-top-shape", "superellipse(-2) squircle", "corner-top-left-shape=superellipse(-2) corner-top-right-shape=squircle")]
    [InlineData("corner-left-shape", "bevel", "corner-top-left-shape=bevel corner-bottom-left-shape=bevel")]
    [InlineData("corner-bottom-shape", "bevel notch", "corner-bottom-left-shape=bevel corner-bottom-right-shape=notch")]
    [InlineData("corner-inline-end-shape", "scoop bevel", "corner-start-end-shape=scoop corner-end-end-shape=bevel")]
    [InlineData("corner-block-end-shape", "scoop bevel", "corner-end-start-shape=scoop corner-end-end-shape=bevel")]
    [InlineData("border-top-radius", "5px 7%", "border-top-left-radius=5px border-top-right-radius=7%")]
    [InlineData("border-left-radius", "5px 10px / 1px", "border-top-left-radius=5px 1px border-bottom-left-radius=10px 1px")]
    [InlineData("border-block-end-radius", "3px", "border-end-start-radius=3px border-end-end-radius=3px")]
    public void Shape_and_side_radius_shorthands_expand_to_their_longhands(string shorthand, string value, string expected)
    {
        Dictionary<string, string> leaves = Expand(shorthand, value);
        string[] pairs = expected.Split(' ').Where(x => x.Contains('=')).ToArray();
        // The "5px 1px" values contain a space, so rebuild the pairs: a token without '=' continues the previous value.
        var want = new List<(string Name, string Value)>();
        foreach (string token in expected.Split(' '))
        {
            if (token.Contains('='))
            {
                string[] kv = token.Split('=', 2);
                want.Add((kv[0], kv[1]));
            }
            else
            {
                want[^1] = (want[^1].Name, want[^1].Value + " " + token);
            }
        }

        Assert.NotEmpty(pairs);
        foreach ((string name, string v) in want)
        {
            Assert.Equal(v, leaves[name]);
        }

        Assert.Equal(want.Count, leaves.Count);
    }

    [Fact]
    public void A_corner_shorthand_sets_shape_and_radius_in_either_order_and_resets_what_it_omits()
    {
        Dictionary<string, string> a = Expand("corner-top-left", "notch 20px");
        Dictionary<string, string> b = Expand("corner-top-left", "20px notch");
        Assert.Equal(a, b);
        Assert.Equal("notch", a["corner-top-left-shape"]);
        Assert.Equal("20px", a["border-top-left-radius"]);
        Assert.Equal(2, a.Count);

        Dictionary<string, string> shapeOnly = Expand("corner-top-left", "bevel");
        Assert.Equal("initial", shapeOnly["border-top-left-radius"]);
        Dictionary<string, string> radiusOnly = Expand("corner-top-left", "4px 2%");
        Assert.Equal("initial", radiusOnly["corner-top-left-shape"]);
        Assert.Equal("4px 2%", radiusOnly["border-top-left-radius"]);
        Assert.Equal("10px 5px", Expand("corner-bottom-right", "10px / 5px notch")["border-bottom-right-radius"]);
        Assert.Equal("10px", Expand("corner-bottom-right", "10px / 10px notch")["border-bottom-right-radius"]);
    }

    [Fact]
    public void The_logical_single_corner_shorthands_name_logical_longhands()
    {
        Dictionary<string, string> d = Expand("corner-end-start", "squircle 3px");
        Assert.Equal("squircle", d["corner-end-start-shape"]);
        Assert.Equal("3px", d["border-end-start-radius"]);
        Assert.Equal(2, d.Count);
    }

    [Fact]
    public void The_side_corner_shorthands_split_shapes_and_radii_over_their_two_corners()
    {
        Dictionary<string, string> d = Expand("corner-top", "10px 20px / 5px bevel scoop");
        Assert.Equal("10px 5px", d["border-top-left-radius"]);
        Assert.Equal("20px 5px", d["border-top-right-radius"]);
        Assert.Equal("bevel", d["corner-top-left-shape"]);
        Assert.Equal("scoop", d["corner-top-right-shape"]);

        Dictionary<string, string> inline = Expand("corner-inline-end", "bevel 1px");
        Assert.Equal("bevel", inline["corner-start-end-shape"]);
        Assert.Equal("bevel", inline["corner-end-end-shape"]);
        Assert.Equal("1px", inline["border-start-end-radius"]);
        Assert.Equal("1px", inline["border-end-end-radius"]);

        Dictionary<string, string> radiusOnly = Expand("corner-left", "round");
        Assert.Equal("round", radiusOnly["corner-top-left-shape"]);
        Assert.Equal("initial", radiusOnly["border-bottom-left-radius"]);
    }

    [Fact]
    public void The_corner_shorthand_sets_every_corner()
    {
        Dictionary<string, string> d = Expand("corner", "square bevel bevel square 10px / 50%");
        Assert.Equal(["square", "bevel", "bevel", "square"], new[] { d["corner-top-left-shape"], d["corner-top-right-shape"], d["corner-bottom-right-shape"], d["corner-bottom-left-shape"] });
        Assert.All(Physical, c => Assert.Equal("10px 50%", d[$"border-{c}-radius"]));
        Assert.Equal(8, d.Count);

        Dictionary<string, string> mixed = Expand("corner", "bevel 0 5px 5px 0 / 0 50% 50% 0");
        Assert.Equal("0", mixed["border-top-left-radius"]);
        Assert.Equal("5px 50%", mixed["border-top-right-radius"]);
        Assert.Equal("5px 50%", mixed["border-bottom-right-radius"]);
        Assert.Equal("0", mixed["border-bottom-left-radius"]);

        Dictionary<string, string> radiusOnly = Expand("corner", "10px");
        Assert.All(Physical, c => Assert.Equal("initial", radiusOnly[$"corner-{c}-shape"]));
    }

    [Fact]
    public void A_later_corner_shorthand_resets_a_shape_an_earlier_declaration_set()
    {
        ComputedStyle s = Style("corner-shape:bevel;corner:10px");
        Assert.Equal("superellipse(1)", s.GetComputedValue("corner-top-left-shape"));
        Assert.Equal("10px", s.GetComputedValue("border-top-left-radius"));
        ComputedStyle t = Style("corner-top-left:notch 5px;corner-start-start-shape:scoop");
        Assert.Equal("superellipse(-1)", t.GetComputedValue("corner-top-left-shape"));
        Assert.Equal("5px", t.GetComputedValue("border-top-left-radius"));
    }

    [Theory]
    [InlineData("corner", "auto")]
    [InlineData("corner", "none")]
    [InlineData("corner", "-1px")]
    [InlineData("corner", "round 10px round")]
    [InlineData("corner", "10px round 5px")]
    [InlineData("corner", "round / 10px")]
    [InlineData("corner", "10px / bevel")]
    [InlineData("corner", "4px /")]
    [InlineData("corner", "1px 2px 3px 4px 5px")]
    [InlineData("corner", "round round round round round")]
    [InlineData("corner", "10px round / 20px bevel")]
    [InlineData("corner", "4px angle 2% round")]
    [InlineData("corner", "superellipse(1 abc)")]
    [InlineData("corner-top-left", "round round")]
    [InlineData("corner-top-left", "10px 5px / 3px")]
    [InlineData("corner-top-left", "1px 2px 3px")]
    [InlineData("corner-top-left", "4px / normal")]
    [InlineData("corner-top", "bevel scoop round")]
    [InlineData("corner-top", "10px / 5px / 3px")]
    [InlineData("corner-top", "1px 2px 3px")]
    [InlineData("corner-block-start", "round 10% / 2rem squircle")]
    [InlineData("corner-shape", "round round round round round")]
    [InlineData("corner-shape", "10px")]
    [InlineData("corner-shape", "superellipse(8 8)")]
    [InlineData("corner-shape", "superellipse(1) / bevel")]
    [InlineData("corner-shape", "straight")]
    [InlineData("corner-top-shape", "superellipse(--.3) squircle")]
    [InlineData("corner-inline-start-shape", "none")]
    [InlineData("border-top-radius", "-1px")]
    [InlineData("border-top-radius", "1px 2px 3px")]
    public void Invalid_corner_forms_make_the_declaration_invalid(string shorthand, string value) => Assert.True(Invalid(shorthand, value));

    [Theory]
    [InlineData("corner-top-left-shape", "round")]
    [InlineData("corner-start-end-shape", "superellipse(-infinity)")]
    [InlineData("corner-bottom-right-shape", "superellipse(calc(0.5 * 4))")]
    public void Valid_corner_shapes_are_supported_longhands(string property, string value) =>
        Assert.True(DeclarationSupport.IsSupported(property, CssTree.ParseComponentValueList(value).Values));

    [Theory]
    [InlineData("corner-top-left-shape", "auto")]
    [InlineData("corner-top-left-shape", "none")]
    [InlineData("corner-top-left-shape", "round round")]
    [InlineData("corner-top-left-shape", "superellipse()")]
    [InlineData("corner-top-left-shape", "superellipse(foo)")]
    [InlineData("corner-top-left-shape", "superellipse(1, 2)")]
    [InlineData("corner-start-start-shape", "10px")]
    public void Invalid_corner_shapes_are_not_supported_longhands(string property, string value) =>
        Assert.False(DeclarationSupport.IsSupported(property, CssTree.ParseComponentValueList(value).Values));

    [Theory]
    [InlineData("corner-shape: round", "superellipse(1)")]
    [InlineData("corner-shape: bevel superellipse(0.1) round squircle", "superellipse(0) superellipse(0.1) superellipse(1) superellipse(2)")]
    [InlineData("corner-shape: round round round round", "superellipse(1)")]
    [InlineData("corner-shape: round scoop round scoop", "superellipse(1) superellipse(-1)")]
    [InlineData("corner-shape: superellipse(-1) superellipse(3) square", "superellipse(-1) superellipse(3) superellipse(infinity)")]
    [InlineData("corner-top-shape: round scoop", "superellipse(1) superellipse(-1)")]
    [InlineData("corner-bottom-shape: scoop scoop", "superellipse(-1)")]
    [InlineData("corner-block-end-shape: superellipse(4)", "superellipse(4)")]
    [InlineData("corner-inline-start-shape: superellipse(-1) superellipse(2)", "superellipse(-1) superellipse(2)")]
    public void Computed_corner_shape_shorthands_are_the_shortest_form(string declaration, string expected)
    {
        string name = declaration[..declaration.IndexOf(':')];
        Assert.Equal(expected, Style(declaration).GetComputedValue(name));
    }

    [Theory]
    [InlineData("corner", "0px round", "0px")]
    [InlineData("corner", "round", "0px")]
    [InlineData("corner", "10px", "10px")]
    [InlineData("corner", "bevel", "superellipse(0)")]
    [InlineData("corner", "4px 5% round", "4px 5%")]
    [InlineData("corner", "scoop 100%", "superellipse(-1) 100%")]
    [InlineData("corner", "3% 5rem superellipse(0.4)", "superellipse(0.4) 3% 80px")]
    [InlineData("corner", "round 5px / 3px", "5px / 3px")]
    [InlineData("corner", "1em squircle", "superellipse(2) 16px")]
    [InlineData("corner", "square bevel bevel square 10px / 50%", "superellipse(infinity) superellipse(0) superellipse(0) superellipse(infinity) 10px / 50%")]
    [InlineData("corner", "bevel 0 5px 5px 0 / 0 50% 50% 0", "superellipse(0) 0px 5px 5px 0px / 0px 50% 50% 0px")]
    [InlineData("corner", "bevel scoop 2px", "superellipse(0) superellipse(-1) 2px")]
    [InlineData("corner", "0% bevel", "superellipse(0) 0%")]
    [InlineData("corner-top", "round", "0px")]
    [InlineData("corner-top", "10px bevel", "superellipse(0) 10px")]
    [InlineData("corner-top", "4px 2% squircle", "superellipse(2) 4px 2%")]
    [InlineData("corner-top", "1em scoop", "superellipse(-1) 16px")]
    [InlineData("corner-top", "10px 20px / 5px bevel scoop", "superellipse(0) superellipse(-1) 10px 20px / 5px")]
    [InlineData("corner-block-start", "4px 2% squircle", "superellipse(2) 4px 2%")]
    [InlineData("corner-block-start", "10px 20px / 5px bevel scoop", "superellipse(0) superellipse(-1) 10px 20px / 5px")]
    [InlineData("corner-top-left", "0px round", "0px")]
    [InlineData("corner-top-left", "4px 2% squircle", "superellipse(2) 4px 2%")]
    [InlineData("corner-top-left", "10px / 5px notch", "superellipse(-infinity) 10px 5px")]
    [InlineData("corner-top-left", "10px / 10px notch", "superellipse(-infinity) 10px")]
    [InlineData("corner-top-left", "0% bevel", "superellipse(0) 0%")]
    [InlineData("border-top-radius", "10px 20px / 5px", "10px 20px / 5px")]
    public void Computed_corner_shorthands_leave_out_a_part_at_its_initial_value(string property, string value, string expected) =>
        Assert.Equal(expected, Style($"{property}:{value}").GetComputedValue(property));

    [Fact]
    public void Computed_logical_corner_shorthands_read_their_logical_corners()
    {
        // Under rtl the block-start corners swap sides; the shorthand still lists its start-start corner first.
        ComputedStyle s = Style("direction:rtl;corner-block-start:bevel 10px 20px");
        Assert.Equal("superellipse(0) 10px 20px", s.GetComputedValue("corner-block-start"));
        Assert.Equal("20px", s.GetComputedValue("border-top-left-radius"));
        Assert.Equal("10px", s.GetComputedValue("border-top-right-radius"));
    }
}
