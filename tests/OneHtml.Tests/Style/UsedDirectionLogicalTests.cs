using System.Collections.Generic;
using System.Text;
using RecursiveAI.OneHtml.Css;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Style;

/// <summary>
/// Every logical property group maps to physical sides by the used direction (CSS Writing Modes 4 section 5.1): under <c>vertical-rl</c> and
/// <c>vertical-lr</c> with <c>text-orientation: upright</c> the used direction is <c>ltr</c> whatever was specified, while the <c>sideways-*</c> modes and
/// horizontal text keep it. The expected sides come from a table written here from CSS Logical Properties 1 sections 3 and 4, not from the library's own.
/// </summary>
public class UsedDirectionLogicalTests
{
    public static IEnumerable<object[]> Modes()
    {
        foreach (string wm in new[] { "horizontal-tb", "vertical-rl", "vertical-lr", "sideways-rl", "sideways-lr" })
        {
            foreach (string orientation in new[] { "mixed", "upright", "sideways" })
            {
                foreach (string dir in new[] { "ltr", "rtl" })
                {
                    yield return new object[] { wm, orientation, dir };
                }
            }
        }
    }

    private static ComputedStyle Style(string declarations)
    {
        Document doc = Document.Parse(Encoding.UTF8.GetBytes("<!doctype html><div id=t style=\"" + declarations + "\"></div>"));
        return DocumentStyles.Create(doc, StyleContext.Default).GetStyle(doc.GetElementById("t"));
    }

    // The four flow-relative sides as physical names.
    private static (string BlockStart, string BlockEnd, string InlineStart, string InlineEnd, bool Horizontal) Sides(string wm, string orientation, string dir)
    {
        bool rtl = dir == "rtl";
        if (wm is "vertical-rl" or "vertical-lr" && orientation == "upright")
        {
            rtl = false;
        }

        switch (wm)
        {
            case "horizontal-tb":
                return ("top", "bottom", rtl ? "right" : "left", rtl ? "left" : "right", true);
            case "vertical-rl":
            case "sideways-rl":
                return ("right", "left", rtl ? "bottom" : "top", rtl ? "top" : "bottom", false);
            case "vertical-lr":
                return ("left", "right", rtl ? "bottom" : "top", rtl ? "top" : "bottom", false);
            default: // sideways-lr: the inline direction runs bottom to top for ltr text
                return ("left", "right", rtl ? "top" : "bottom", rtl ? "bottom" : "top", false);
        }
    }

    private static string Decl(string wm, string orientation, string dir) =>
        $"writing-mode:{wm};text-orientation:{orientation};direction:{dir};border-style:solid;display:block;";

    [Theory]
    [MemberData(nameof(Modes))]
    public void Box_edge_groups_follow_the_used_direction(string wm, string orientation, string dir)
    {
        var (bs, be, ins, ine, _) = Sides(wm, orientation, dir);
        string[] sides = ["block-start", "block-end", "inline-start", "inline-end"];
        string[] physical = [bs, be, ins, ine];
        foreach (string prefix in new[] { "margin", "padding", "scroll-margin", "scroll-padding" })
        {
            var sb = new StringBuilder(Decl(wm, orientation, dir));
            for (int i = 0; i < 4; i++)
            {
                sb.Append($"{prefix}-{sides[i]}:{i + 1}px;");
            }

            ComputedStyle s = Style(sb.ToString());
            for (int i = 0; i < 4; i++)
            {
                Assert.Equal($"{i + 1}px", s.GetComputedValue($"{prefix}-{physical[i]}"));
            }
        }

        // Insets are positioned offsets.
        var inset = new StringBuilder(Decl(wm, orientation, dir) + "position:absolute;");
        for (int i = 0; i < 4; i++)
        {
            inset.Append($"inset-{sides[i]}:{i + 1}px;");
        }

        ComputedStyle si = Style(inset.ToString());
        for (int i = 0; i < 4; i++)
        {
            Assert.Equal($"{i + 1}px", si.GetComputedValue(physical[i]));
        }

        // Border width, style and colour.
        string[] colours = ["red", "blue", "lime", "black"];
        string[] rgb = ["rgb(255, 0, 0)", "rgb(0, 0, 255)", "rgb(0, 255, 0)", "rgb(0, 0, 0)"];
        string[] styles = ["dotted", "dashed", "double", "groove"];
        var b = new StringBuilder(Decl(wm, orientation, dir));
        for (int i = 0; i < 4; i++)
        {
            b.Append($"border-{sides[i]}-width:{i + 2}px;border-{sides[i]}-style:{styles[i]};border-{sides[i]}-color:{colours[i]};");
        }

        ComputedStyle sbd = Style(b.ToString());
        for (int i = 0; i < 4; i++)
        {
            Assert.Equal($"{i + 2}px", sbd.GetComputedValue($"border-{physical[i]}-width"));
            Assert.Equal(styles[i], sbd.GetComputedValue($"border-{physical[i]}-style"));
            Assert.Equal(rgb[i], sbd.GetComputedValue($"border-{physical[i]}-color"));
        }
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public void Logical_shorthands_follow_the_used_direction(string wm, string orientation, string dir)
    {
        var (bs, be, ins, ine, _) = Sides(wm, orientation, dir);
        ComputedStyle s = Style(Decl(wm, orientation, dir)
            + "margin-inline:1px 2px;margin-block:3px 4px;padding-inline:5px 6px;padding-block:7px 8px;"
            + "border-inline-color:red blue;border-block-width:2px 3px;border-inline-start:4px solid lime;border-block-end:5px solid black;");
        Assert.Equal("1px", s.GetComputedValue("margin-" + ins));
        Assert.Equal("2px", s.GetComputedValue("margin-" + ine));
        Assert.Equal("3px", s.GetComputedValue("margin-" + bs));
        Assert.Equal("4px", s.GetComputedValue("margin-" + be));
        Assert.Equal("5px", s.GetComputedValue("padding-" + ins));
        Assert.Equal("6px", s.GetComputedValue("padding-" + ine));
        Assert.Equal("7px", s.GetComputedValue("padding-" + bs));
        Assert.Equal("8px", s.GetComputedValue("padding-" + be));
        // border-inline-start (later) overrides the start half of border-inline-color.
        Assert.Equal("rgb(0, 0, 255)", s.GetComputedValue($"border-{ine}-color"));
        Assert.Equal("2px", s.GetComputedValue($"border-{bs}-width"));
        Assert.Equal("4px", s.GetComputedValue($"border-{ins}-width"));
        Assert.Equal("rgb(0, 255, 0)", s.GetComputedValue($"border-{ins}-color"));
        Assert.Equal("5px", s.GetComputedValue($"border-{be}-width"));
        Assert.Equal("rgb(0, 0, 0)", s.GetComputedValue($"border-{be}-color"));
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public void Sizes_and_axes_follow_the_writing_mode_and_radii_the_used_direction(string wm, string orientation, string dir)
    {
        var (bs, be, ins, ine, horizontal) = Sides(wm, orientation, dir);
        ComputedStyle s = Style(Decl(wm, orientation, dir)
            + "inline-size:11px;block-size:12px;min-inline-size:13px;min-block-size:14px;max-inline-size:15px;max-block-size:16px;"
            + "overflow-inline:scroll;overflow-block:hidden;contain-intrinsic-inline-size:17px;contain-intrinsic-block-size:18px;"
            + "border-start-start-radius:1px;border-start-end-radius:2px;border-end-start-radius:3px;border-end-end-radius:4px;");
        string iAxis = horizontal ? "width" : "height";
        string bAxis = horizontal ? "height" : "width";
        Assert.Equal("11px", s.GetComputedValue(iAxis));
        Assert.Equal("12px", s.GetComputedValue(bAxis));
        Assert.Equal("13px", s.GetComputedValue("min-" + iAxis));
        Assert.Equal("14px", s.GetComputedValue("min-" + bAxis));
        Assert.Equal("15px", s.GetComputedValue("max-" + iAxis));
        Assert.Equal("16px", s.GetComputedValue("max-" + bAxis));
        Assert.Equal("scroll", s.GetComputedValue(horizontal ? "overflow-x" : "overflow-y"));
        Assert.Equal("hidden", s.GetComputedValue(horizontal ? "overflow-y" : "overflow-x"));
        Assert.Equal("17px", s.GetComputedValue("contain-intrinsic-" + iAxis));
        Assert.Equal("18px", s.GetComputedValue("contain-intrinsic-" + bAxis));

        (string Block, string Inline)[] corners = [(bs, ins), (bs, ine), (be, ins), (be, ine)];
        for (int i = 0; i < 4; i++)
        {
            string v = corners[i].Block is "top" or "bottom" ? corners[i].Block : corners[i].Inline;
            string h = corners[i].Block is "top" or "bottom" ? corners[i].Inline : corners[i].Block;
            Assert.Equal($"{i + 1}px", s.GetComputedValue($"border-{v}-{h}-radius"));
        }
    }

    [Fact]
    public void Hover_that_changes_orientation_writing_mode_or_direction_remaps_the_logical_declarations()
    {
        Document doc = Document.Parse(Encoding.UTF8.GetBytes(
            "<!doctype html><style>#o{writing-mode:vertical-rl;direction:rtl;border-inline-start-color:red;margin-inline-start:7px}"
            + "#o:hover{text-orientation:upright} #w{direction:rtl;margin-inline-start:7px} #w:hover{writing-mode:vertical-lr}"
            + "#d{writing-mode:vertical-rl;margin-inline-start:7px} #d:hover{direction:rtl}</style><div id=o><i id=c></i></div><div id=w></div><div id=d></div>"));
        DocumentStyles baseStyles = DocumentStyles.Create(doc, StyleContext.Default);
        Assert.Equal("7px", baseStyles.GetStyle(doc.GetElementById("o")).GetComputedValue("margin-bottom"));
        DocumentStyles hovered = baseStyles.WithContext(StyleContext.Default.WithHover(doc.GetElementById("c")));
        ComputedStyle o = hovered.GetStyle(doc.GetElementById("o"));
        Assert.Equal("7px", o.GetComputedValue("margin-top"));
        Assert.Equal("rgb(255, 0, 0)", o.GetComputedValue("border-top-color"));
        Assert.False(o.IsRightToLeft);
        Assert.Equal("rtl", o.GetComputedValue("direction"));
        Assert.Equal("7px", hovered.WithContext(StyleContext.Default.WithHover(doc.GetElementById("w"))).GetStyle(doc.GetElementById("w")).GetComputedValue("margin-bottom"));
        Assert.Equal("7px", hovered.WithContext(StyleContext.Default.WithHover(doc.GetElementById("d"))).GetStyle(doc.GetElementById("d")).GetComputedValue("margin-bottom"));
        Assert.Equal("7px", baseStyles.GetStyle(doc.GetElementById("w")).GetComputedValue("margin-right"));
    }

    [Fact]
    public void Used_direction_is_recomputed_when_the_mode_declarations_change()
    {
        // The same logical declaration lands on different sides as text-orientation, writing-mode and direction change, also through inheritance.
        Assert.Equal("7px", Style("writing-mode:vertical-rl;text-orientation:upright;direction:rtl;border-inline-start-color:red;margin-inline-start:7px").GetComputedValue("margin-top"));
        ComputedStyle changed = Style("writing-mode:vertical-rl;text-orientation:mixed;direction:rtl;border-inline-start-color:red;margin-inline-start:7px");
        Assert.Equal("7px", changed.GetComputedValue("margin-bottom"));
        Assert.Equal("rgb(255, 0, 0)", changed.GetComputedValue("border-bottom-color"));
    }
}
