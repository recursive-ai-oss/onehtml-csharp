using System.Collections.Generic;
using RecursiveAI.OneHtml.Css;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Style;

/// <summary>
/// <c>anchor()</c> and <c>anchor-size()</c> in the inset properties (CSS Anchor Positioning 1 sections 3.2 and 4.1). The library has no layout, so a
/// value that uses them is accepted, kept as written and reported as needing anchor resolution; a malformed one, or one in a property that does not
/// take the function, is dropped at parse time. The WPT parsing files drive their combinations with loops the replay does not run, so the loops are
/// written out here with the same lists.
/// </summary>
public class AnchorFunctionTests
{
    private static readonly string[] InsetProperties =
    [
        "left", "right", "top", "bottom", "inset-block-start", "inset-block-end", "inset-inline-start", "inset-inline-end",
    ];

    private static ComponentValueList List(string text) => CssTree.ParseComponentValueList(text).Values;

    private static bool Supported(string property, string value) => DeclarationSupport.IsSupported(property, List(value));

    private static bool Kept(string property, string value)
    {
        // An earlier valid declaration survives when the later one is dropped.
        // A shorthand is read through its first longhand.
        string read = property switch { "inset" => "top", "inset-block" => "inset-block-start", "inset-inline" => "inset-inline-start", "margin" => "margin-top", "margin-block" => "margin-block-start", "margin-inline" => "margin-inline-start", _ => property };
        DocumentStyles s = CascadeTests.Styles("<!doctype html><div id=x style=\"" + property + ":7px;" + property + ":" + value + "\">");
        return !s.GetStyle(s.Document.GetElementById("x")).GetComputedValue(read).Trim().Equals("7px", System.StringComparison.Ordinal);
    }

    private static ComputedStyle Style(string css)
    {
        DocumentStyles s = CascadeTests.Styles("<!doctype html><div id=x style=\"" + css + "\">");
        return s.GetStyle(s.Document.GetElementById("x"));
    }

    [Theory]
    [InlineData("left")]
    [InlineData("right")]
    [InlineData("top")]
    [InlineData("bottom")]
    [InlineData("inset-block-start")]
    [InlineData("inset-block-end")]
    [InlineData("inset-inline-start")]
    [InlineData("inset-inline-end")]
    public void Longhands_keep_anchor_and_anchor_size_as_written(string property)
    {
        foreach (string value in new[] { "anchor(--a right)", "anchor(right --a)", "anchor(left)", "anchor(50%)", "anchor-size(--a width)", "anchor-size(height)" })
        {
            Assert.True(Kept(property, value), property + ": " + value);
            Assert.Equal(value, Style(property + ":" + value).GetComputedValue(property).Trim());
        }
    }

    [Theory]
    [InlineData("inset", "left")]
    [InlineData("inset", "bottom")]
    [InlineData("inset-block", "inset-block-start")]
    [InlineData("inset-block", "inset-block-end")]
    [InlineData("inset-inline", "inset-inline-start")]
    [InlineData("inset-inline", "inset-inline-end")]
    public void Shorthands_expand_anchor_values_into_the_longhands(string shorthand, string longhand)
    {
        Assert.Equal("anchor(--a right)", Style(shorthand + ":anchor(--a right)").GetComputedValue(longhand).Trim());
    }

    [Fact]
    public void Inset_shorthand_mixes_anchor_values_with_lengths()
    {
        ComputedStyle s = Style("inset:anchor(--a top) 4px calc(anchor-size(--a height) / 2) auto");
        Assert.Equal("anchor(--a top)", s.GetComputedValue("top").Trim());
        Assert.Equal("4px", s.GetComputedValue("right").Trim());
        Assert.Equal("calc(anchor-size(--a height) / 2)", s.GetComputedValue("bottom").Trim());
        Assert.Equal("auto", s.GetComputedValue("left").Trim());
        Assert.True(s.Top.NeedsAnchorResolution);
        Assert.False(s.Right.NeedsAnchorResolution);
        Assert.True(s.Bottom.NeedsAnchorResolution);
        Assert.True(s.Left.IsAuto);
    }

    [Fact]
    public void A_typed_read_reports_that_the_value_needs_anchor_resolution()
    {
        ComputedStyle s = Style("left:anchor(--a right, 5px);top:3px;right:auto");
        LengthPercentageOrAuto left = s.Left;
        Assert.True(left.NeedsAnchorResolution);
        Assert.False(left.IsAuto);
        Assert.Equal("anchor(--a right, 5px)", left.AnchorText);
        Assert.Equal("anchor(--a right, 5px)", left.ToCss());
        Assert.True(double.IsNaN(left.Value.Value), "the number must not read as a plausible length");
        Assert.False(s.Top.NeedsAnchorResolution);
        Assert.Null(s.Top.AnchorText);
        Assert.Equal("3px", s.Top.ToCss());
        Assert.False(s.Right.NeedsAnchorResolution);
        Assert.True(s.Right.IsAuto);
    }

    [Theory]
    [InlineData("calc(anchor(--a right) + 5px)")]
    [InlineData("calc(anchor(--a right) * 2)")]
    [InlineData("calc((anchor(--foo top) + anchor(--bar bottom)) / 2)")]
    [InlineData("calc(anchor(--foo left, 1px) + 10%)")]
    [InlineData("min(100px, 10%, anchor(--foo top), anchor(--bar bottom))")]
    [InlineData("max(anchor(--a right), 4px)")]
    [InlineData("clamp(1px, anchor(--a right), anchor-size(--a width))")]
    [InlineData("min(calc(anchor(--a right) + 1px), max(2px, anchor-size(--b inline)))")]
    [InlineData("anchor(--foo top, calc(0.5 * anchor(--bar bottom)))")]
    [InlineData("calc(anchor-size(--a width) - 1px)")]
    public void Math_functions_may_contain_anchor_functions(string value)
    {
        Assert.True(Supported("top", value), value);
        Assert.True(Kept("top", value), value);
        Assert.True(Style("top:" + value).Top.NeedsAnchorResolution);
        Assert.Equal(value, Style("top:" + value).GetComputedValue("top").Trim());
    }

    [Theory]
    [InlineData("anchor(--a right, 5px)")]
    [InlineData("anchor(--a right, 50%)")]
    [InlineData("anchor(--a right, calc(50% + 1px))")]
    [InlineData("anchor(--a right, 0)")]
    [InlineData("anchor(--a right, -3px)")]
    [InlineData("anchor(right, anchor(--bar left))")]
    [InlineData("anchor(--a right, anchor(--b left, anchor(--c top, 1px)))")]
    [InlineData("anchor(--a right, anchor-size(--b width))")]
    [InlineData("anchor-size(--a width, 5px)")]
    [InlineData("anchor-size(--a width, anchor(--b top))")]
    public void Fallbacks_are_length_percentages_or_further_anchor_functions(string value)
    {
        Assert.True(Supported("left", value), value);
        Assert.True(Style("left:" + value).Left.NeedsAnchorResolution, value);
    }

    [Fact]
    public void A_var_that_supplies_an_anchor_function_is_accepted_after_substitution()
    {
        ComputedStyle s = Style("--edge:anchor(--a right);left:var(--edge)");
        Assert.True(s.Left.NeedsAnchorResolution);
        Assert.Equal("anchor(--a right)", s.Left.AnchorText);

        ComputedStyle t = Style("--fb:5px;left:anchor(--a right, var(--fb))");
        Assert.True(t.Left.NeedsAnchorResolution);
        Assert.Contains("anchor(--a right, ", t.Left.AnchorText);

        ComputedStyle u = Style("--n:--a;--s:right;left:anchor(var(--n) var(--s))");
        Assert.True(u.Left.NeedsAnchorResolution);

        ComputedStyle shorthand = Style("--v:anchor(--a bottom);inset:var(--v) 2px");
        Assert.True(shorthand.Top.NeedsAnchorResolution);
        Assert.Equal("2px", shorthand.Right.ToCss());

        // A substituted value that is not valid for the property is invalid at computed-value time: the property falls back to its initial value.
        ComputedStyle bad = Style("--e:anchor(--a nowhere);left:var(--e)");
        Assert.False(bad.Left.NeedsAnchorResolution);
        Assert.True(bad.Left.IsAuto);
    }

    [Theory]
    [InlineData("width")]
    [InlineData("min-width")]
    [InlineData("max-height")]
    [InlineData("block-size")]
    [InlineData("min-inline-size")]
    [InlineData("margin-top")]
    [InlineData("margin-inline-start")]
    [InlineData("margin")]
    [InlineData("margin-block")]
    [InlineData("top")]
    [InlineData("inset")]
    [InlineData("inset-inline")]
    public void Anchor_size_is_accepted_where_the_specification_allows_it(string property)
    {
        foreach (string value in new[] { "anchor-size(--a width)", "anchor-size(height, 5px)", "anchor-size()", "anchor-size(--a)", "anchor-size(10px)", "calc(anchor-size(--a width) / 2)", "min(100px, anchor-size(--a block))" })
        {
            Assert.True(Supported(property, value), property + ": " + value);
            Assert.True(Kept(property, value), property + ": " + value);
        }
    }

    [Theory]
    [InlineData("margin-top", "anchor(--a top)")]
    [InlineData("margin", "anchor(--a top)")]
    [InlineData("width", "anchor(--a top)")]
    [InlineData("height", "calc(anchor(--a top) + 1px)")]
    [InlineData("font-size", "anchor(--a top)")]
    [InlineData("font-size", "anchor-size(--a width)")]
    [InlineData("padding-left", "anchor-size(--a width)")]
    [InlineData("flex-basis", "anchor-size(--a width)")]
    [InlineData("scroll-padding-top", "anchor-size(--a width)")]
    [InlineData("top", "anchor(--foo, top)")]
    [InlineData("top", "anchor(--foo top,)")]
    [InlineData("top", "anchor(--foo top bottom)")]
    [InlineData("top", "anchor(--foo top, 10px 20%)")]
    [InlineData("top", "anchor(--foo top, 10px, 20%)")]
    [InlineData("top", "anchor(2 * 20%)")]
    [InlineData("top", "anchor((2 * 20%))")]
    [InlineData("top", "anchor()")]
    [InlineData("top", "anchor(--foo)")]
    [InlineData("top", "anchor(foo top)")]
    [InlineData("top", "anchor(top foo)")]
    [InlineData("top", "anchor(--foo height)")]
    [InlineData("top", "anchor(--foo 10em)")]
    [InlineData("top", "anchor(--foo 100s)")]
    [InlineData("top", "anchor(--foo top, 1)")]
    [InlineData("top", "anchor(--foo top, 100s)")]
    [InlineData("top", "anchor(--foo top, bottom)")]
    [InlineData("top", "anchor(--foo top, anchor(bar top))")]
    [InlineData("top", "anchor(--foo top, anchor-size(bar height))")]
    [InlineData("top", "calc(anchor(foo top) + 10px + 10%)")]
    [InlineData("top", "calc(10px + 100 * anchor(--foo top, anchor(bar bottom)))")]
    [InlineData("top", "min(anchor(--foo top), anchor(--bar bottom), anchor-size(baz height))")]
    [InlineData("top", "calc(anchor(--foo top, 1) + 1px)")]
    [InlineData("top", "calc(anchor-size(--foo width, 1) + 1px)")]
    [InlineData("top", "anchor(--foo top) 5px")]
    [InlineData("top", "anchor(--a top) auto")]
    [InlineData("top", "anchor(--a top, auto)")]
    [InlineData("top", "anchor(--a top, 5px) anchor(--a top, 5px)")]
    [InlineData("top", "anchor(--a top-left)")]
    [InlineData("top", "anchor(--a --b top)")]
    [InlineData("top", "anchor(--a 50% 10%)")]
    [InlineData("top", "anchor(--a calc(1px + 50%))")]
    [InlineData("top", "anchor-size(--a top)")]
    [InlineData("top", "anchor-size(--a 50%)")]
    [InlineData("top", "anchor-size(, 10px)")]
    [InlineData("top", "anchor-size(--a,)")]
    [InlineData("top", "anchor-size(--a width height)")]
    [InlineData("top", "anchor-size(foo width)")]
    [InlineData("top", "anchor-size(--a width, 1)")]
    [InlineData("top", "anchor-size(10px, 20%)")]
    [InlineData("top", "anchor-size(--a width, height)")]
    [InlineData("inset", "anchor(--a top) anchor(--a nope)")]
    [InlineData("inset", "anchor(--a top) anchor(--a top) anchor(--a top) anchor(--a top) anchor(--a top)")]
    [InlineData("inset-block", "calc(anchor(foo top) + 1px)")]
    [InlineData("width", "anchor-size(--a width, anchor(--b top))")]
    [InlineData("width", "anchor-size(--foo,)")]
    [InlineData("width", "anchor-size(foo width)")]
    [InlineData("width", "min(anchor-size(--a width), anchor-size(--b height), anchor(--c top))")]
    public void Invalid_forms_are_dropped(string property, string value)
    {
        Assert.False(Supported(property, value), property + ": " + value);
        Assert.False(Kept(property, value), property + ": " + value);
    }

    [Fact]
    public void An_unclosed_function_at_the_end_of_the_value_is_invalid()
    {
        Assert.False(Supported("top", "anchor(--foo top, auto"));
        Assert.False(Supported("top", "anchor(--foo top"));
        Assert.False(Supported("width", "anchor-size(--foo width"));
    }

    [Fact]
    public void Function_and_keyword_names_ignore_ASCII_case_but_anchor_names_do_not()
    {
        Assert.True(Supported("top", "ANCHOR(--Foo TOP)"));
        Assert.True(Style("top:Anchor(--Foo Top)").Top.NeedsAnchorResolution);
        Assert.Equal("anchor(--Foo Top)", Style("top:anchor(--Foo Top)").Top.AnchorText);
    }

    [Fact]
    public void Too_many_anchor_functions_in_one_value_make_it_invalid()
    {
        string many = "min(" + string.Join(", ", System.Linq.Enumerable.Repeat("anchor(--a top)", AnchorFunctionLimit)) + ")";
        Assert.True(Supported("top", many));
        string over = "min(" + string.Join(", ", System.Linq.Enumerable.Repeat("anchor(--a top)", AnchorFunctionLimit + 1)) + ")";
        Assert.False(Supported("top", over));

        // Fallbacks nest without recursion: a deep chain is judged, not walked by recursion.
        string deep = "1px";
        for (int i = 0; i < 40; i++)
        {
            deep = "anchor(--a top, " + deep + ")";
        }

        Assert.True(Supported("top", deep));
        string tooDeep = deep;
        for (int i = 0; i < 40; i++)
        {
            tooDeep = "anchor(--a top, " + tooDeep + ")";
        }

        Assert.False(Supported("top", tooDeep));
    }

    private const int AnchorFunctionLimit = 64;

    // ---- the loops of the WPT parsing files (anchor-parse-valid.html, anchor-size-parse-valid.html) ----

    public static IEnumerable<object[]> AnchorCombinations()
    {
        string[] names = ["", "--foo"];
        string[] sides = ["inside", "outside", "left", "right", "top", "bottom", "start", "end", "self-start", "self-end", "center", "50%", "calc(50%)", "min(50%, 100%)"];
        string?[] fallbacks = [null, "1px", "50%", "calc(50% + 1px)", "anchor(left)", "anchor(--bar left)", "anchor(--bar left, anchor(--baz right))"];
        foreach (string name in names)
        {
            foreach (string side in sides)
            {
                foreach (string? fallback in fallbacks)
                {
                    string tail = fallback is null ? string.Empty : ", " + fallback;
                    yield return new object[] { "anchor(" + (name.Length > 0 ? name + " " : string.Empty) + side + tail + ")" };
                    if (name.Length > 0)
                    {
                        yield return new object[] { "anchor(" + side + " " + name + tail + ")" };
                    }
                }
            }
        }
    }

    [Theory]
    [MemberData(nameof(AnchorCombinations))]
    public void Every_wpt_anchor_combination_is_valid_in_every_inset_property(string value)
    {
        foreach (string property in InsetProperties)
        {
            Assert.True(Supported(property, value), property + ": " + value);
            Assert.True(TypedProperties.IsValid(property, List(value)), property + ": " + value);
        }

        Assert.True(Supported("inset", value));
        Assert.True(Supported("inset-block", value));
        Assert.True(Supported("inset-inline", value + " " + value));
    }

    public static IEnumerable<object[]> SizeCombinations()
    {
        string[] names = ["--foo", ""];
        string[] sizes = ["width", "height", "block", "inline", "self-block", "self-inline"];
        string?[] fallbacks = [null, "1px", "50%", "calc(50% + 1px)", "anchor-size(block)", "anchor-size(--bar block)", "anchor-size(--bar block, anchor-size(--baz inline))"];
        foreach (string name in names)
        {
            foreach (string size in sizes)
            {
                foreach (string? fallback in fallbacks)
                {
                    string tail = fallback is null ? string.Empty : ", " + fallback;
                    yield return new object[] { "anchor-size(" + (name.Length > 0 ? name + " " : string.Empty) + size + tail + ")" };
                    if (name.Length > 0)
                    {
                        yield return new object[] { "anchor-size(" + size + " " + name + tail + ")" };
                    }
                }
            }
        }
    }

    [Theory]
    [MemberData(nameof(SizeCombinations))]
    public void Every_wpt_anchor_size_combination_is_valid_in_sizes_insets_and_margins(string value)
    {
        string[] properties =
        [
            "width", "min-width", "max-width", "height", "min-height", "max-height", "block-size", "min-block-size", "max-block-size",
            "inline-size", "min-inline-size", "max-inline-size", "left", "right", "top", "bottom", "inset", "inset-block", "inset-block-start",
            "inset-block-end", "inset-inline", "inset-inline-start", "inset-inline-end", "margin", "margin-left", "margin-right", "margin-top",
            "margin-bottom", "margin-block", "margin-block-start", "margin-block-end", "margin-inline", "margin-inline-start", "margin-inline-end",
        ];
        foreach (string property in properties)
        {
            Assert.True(Supported(property, value), property + ": " + value);
        }
    }
}
