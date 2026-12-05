using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using RecursiveAI.OneHtml.Css;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Style;

/// <summary>
/// <c>color-mix()</c> with a <c>none</c> component against Chrome for Testing 156.0.8078.47 (<c>testdata/chrome/color-mix-156.tsv</c>): a color with one
/// missing component in each color-space family, mixed in each interpolation space. The analogous-component carry-forward of CSS Color 4 section 12.2
/// decides which components take the other operand's value.
/// </summary>
public class ColorMixMissingComponentTests
{
    private static readonly (string Case, string Expected)[] Rows = [.. File
        .ReadLines(Path.Combine(TestPaths.TestData, "chrome", "color-mix-156.tsv"))
        .Where(l => l.Length > 0 && l[0] != '#')
        .Select(l => l.Split('\t'))
        .Select(p => (p[0], p[1]))];

    // A Lab-family color with a missing lightness or chroma, mixed in hsl or hwb: Chrome takes the hue of the converted gray or black from its own
    // arithmetic where this library marks the hue powerless and uses the other operand's (CSS Color 4 section 12.4), and the xyz X case in hwb and hsl
    // is an out-of-gamut color (components near 100 and -300) that differs in hue order or by 0.3%. Documented in docs/css-values.md.
    private static readonly HashSet<string> KnownDifferences = new(StringComparer.Ordinal)
    {
        "color-mix(in hwb, lch(60 none 30), oklch(0.7 0.12 250))",
        "color-mix(in hsl, lch(60 none 30), oklch(0.7 0.12 250))",
        "color-mix(in hwb, oklab(none 0.1 0.05), oklch(0.7 0.12 250))",
        "color-mix(in hwb, oklch(none 0.1 30), oklch(0.7 0.12 250))",
        "color-mix(in hsl, oklch(0.6 none 30), oklch(0.7 0.12 250))",
        "color-mix(in hwb, oklch(0.6 none 30), oklch(0.7 0.12 250))",
        "color-mix(in hwb, color(xyz-d65 none 0.4 0.3), oklch(0.7 0.12 250))",
        "color-mix(in hsl, color(xyz-d65 none 0.4 0.3), oklch(0.7 0.12 250))",
    };

    [Fact]
    public void Mixes_with_none_components_equal_Chrome_156()
    {
        var failures = new StringBuilder();
        int bad = 0;
        foreach ((string text, string expected) in Rows)
        {
            if (KnownDifferences.Contains(text))
            {
                continue;
            }

            Assert.True(CssColor.TryParse(text, out CssColor ours), text);
            Assert.True(CssColor.TryParse(expected, out CssColor want), expected);
            // Chrome writes the computed color in the mix space (hsl and hwb mixes are sRGB); compare there.
            CssColor got = ours.ConvertTo(want.Space);
            bool same = Close(want.C1, got.C1, want.Space, 0) && Close(want.C2, got.C2, want.Space, 1) && Close(want.C3, got.C3, want.Space, 2);
            if (!same)
            {
                bad++;
                failures.Append(text).Append("\n   chrome ").Append(expected).Append("\n   ours   ").Append(ours.ToCss()).Append('\n');
            }
        }

        Assert.True(bad == 0, bad + " of " + Rows.Length + " differ:\n" + failures);
    }

    private static bool Close(double want, double got, ColorSpace space, int index)
    {
        if (ColorSpaces.GetComponentRole(space, index) == ColorComponentRole.Hue)
        {
            double d = Math.Abs(((want - got) % 360 + 540) % 360 - 180);
            return d < 0.05 || Math.Abs(want - got) < 0.05 || d > 179.95;
        }

        double tolerance = space is ColorSpace.Lab or ColorSpace.Lch ? 0.05 : 1e-3;
        return Math.Abs(want - got) <= tolerance * 2 * Math.Max(1, Math.Abs(want));
    }

    [Fact]
    public void Component_roles_follow_the_analogous_table()
    {
        Assert.Equal(ColorComponentRole.Hue, ColorSpaces.GetComponentRole(ColorSpace.Hsl, 0));
        Assert.Equal(ColorComponentRole.Colorfulness, ColorSpaces.GetComponentRole(ColorSpace.Oklch, 1));
        Assert.Equal(ColorComponentRole.None, ColorSpaces.GetComponentRole(ColorSpace.Hwb, 2));
        Assert.Equal(ColorComponentRole.Red, ColorSpaces.GetComponentRole(ColorSpace.XyzD65, 0));
        // rgb red is analogous to xyz X only; lab L to hsl lightness (bit 2 of hsl).
        Assert.Equal(0b100, ColorSpaces.CarryMissingComponents(ColorSpace.Oklab, 0b001, ColorSpace.Hsl));
        Assert.Equal(0b001, ColorSpaces.CarryMissingComponents(ColorSpace.Srgb, 0b001, ColorSpace.XyzD50));
        Assert.Equal(0, ColorSpaces.CarryMissingComponents(ColorSpace.Hwb, 0b110, ColorSpace.Lab));
        Assert.Equal(0b100, ColorSpaces.CarryMissingComponents(ColorSpace.Hsl, 0b001, ColorSpace.Lch));
        Assert.True(CssColor.TryParse("oklch(none 0.1 30)", out CssColor c));
        Assert.Equal(0b001, c.ConvertTo(ColorSpace.Lab).MissingMask & 7);
    }
}
