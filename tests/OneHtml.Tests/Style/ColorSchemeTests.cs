using System.Text;
using RecursiveAI.OneHtml.Css;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Style;

/// <summary>
/// <c>light-dark()</c> and the system colors follow the element's used color scheme (CSS Color Adjust 1 section 2, CSS Color 5 section 4), including
/// in the computed value of a registered <c>&lt;color&gt;</c> custom property (CSS Properties and Values API 1, "calculation of computed values").
/// The first four cases follow the WPT files registered-property-computation-color-001/002/003 and registered-property-light-dark.
/// </summary>
public class ColorSchemeTests
{
    private const string Green = "rgb(0, 128, 0)";
    private const string Red = "rgb(255, 0, 0)";

    private static ComputedStyle Style(string html, bool mediaDark = false, string id = "t")
    {
        Document doc = Document.Parse(Encoding.UTF8.GetBytes("<!doctype html>" + html));
        StyleContext ctx = mediaDark ? StyleContext.Default.WithMedia(MediaFeatures.Default with { ColorScheme = PrefersColorScheme.Dark }) : StyleContext.Default;
        return DocumentStyles.Create(doc, ctx).GetStyle(doc.GetElementById(id));
    }

    private const string Reg = "@property --x{syntax:'<color>';inherits:true;initial-value:black}";

    [Fact]
    public void Registered_color_resolves_light_dark_in_the_elements_dark_scheme()
    {
        ComputedStyle s = Style($"<style>{Reg} div{{color-scheme:dark;--x:light-dark(red,green);background-color:var(--x)}}</style><div id=t></div>");
        Assert.Equal(Green, s.GetComputedValue("background-color"));
        Assert.Equal(Green, s.GetPropertyValue("--x"));
    }

    [Fact]
    public void Registered_color_through_a_second_custom_property()
    {
        ComputedStyle s = Style($"<style>{Reg} div{{color-scheme:dark;--x:light-dark(red,green);--y:var(--x);background-color:var(--y)}}</style><div id=t></div>");
        Assert.Equal(Green, s.GetComputedValue("background-color"));
    }

    [Fact]
    public void Registered_color_system_color_uses_the_dark_palette()
    {
        ComputedStyle dark = Style($"<style>{Reg} div{{color-scheme:dark;--x:Canvas;background-color:var(--x)}}</style><div id=t></div>");
        ComputedStyle direct = Style("<style>div{color-scheme:dark;background-color:Canvas}</style><div id=t></div>");
        Assert.Equal(direct.GetComputedValue("background-color"), dark.GetComputedValue("background-color"));
        Assert.Equal("rgb(18, 18, 18)", dark.GetComputedValue("background-color"));
    }

    [Fact]
    public void Registered_color_whose_light_value_equals_the_initial_value()
    {
        ComputedStyle s = Style("<style>@property --c{syntax:'<color>';inherits:true;initial-value:red}div{color-scheme:dark;--c:light-dark(red,green);background-color:var(--c)}</style><div id=t></div>");
        Assert.Equal(Green, s.GetComputedValue("background-color"));
    }

    [Theory]
    [InlineData("light", false, Red)]
    [InlineData("dark", false, Green)]
    [InlineData("light dark", false, Red)]
    [InlineData("light dark", true, Green)]
    [InlineData("dark light", true, Green)]
    [InlineData("normal", false, Red)]
    [InlineData("normal", true, Green)]
    [InlineData("light only", true, Red)]
    [InlineData("dark only", false, Green)]
    public void Used_scheme_for_each_color_scheme_and_preference(string scheme, bool mediaDark, string expected)
    {
        foreach (bool inherits in new[] { true, false })
        {
            string reg = $"@property --x{{syntax:'<color>';inherits:{(inherits ? "true" : "false")};initial-value:black}}";
            ComputedStyle s = Style($"<style>{reg} div{{color-scheme:{scheme};--x:light-dark(red,green);background-color:var(--x);color:light-dark(red,green)}}</style><div id=t></div>", mediaDark);
            Assert.Equal(expected, s.GetComputedValue("background-color"));
            Assert.Equal(expected, s.GetComputedValue("color"));
        }
    }

    [Fact]
    public void An_inherited_registered_color_keeps_the_scheme_it_was_computed_under()
    {
        // The parent's computed value is inherited as is (PVAPI): the child's own scheme does not recompute it.
        ComputedStyle s = Style($"<style>{Reg} p{{color-scheme:dark;--x:light-dark(red,green)}} span{{color-scheme:light;background-color:var(--x)}}</style><p><span id=t></span></p>");
        Assert.Equal(Green, s.GetComputedValue("background-color"));
    }

    [Fact]
    public void The_scheme_is_inherited_and_unregistered_properties_follow_it()
    {
        ComputedStyle s = Style("<style>p{color-scheme:dark} span{--u:light-dark(red,green);background-color:light-dark(red,green)}</style><p><span id=t></span></p>");
        Assert.Equal(Green, s.GetComputedValue("background-color"));
    }

    [Fact]
    public void Unset_registered_color_takes_its_initial_value_and_currentcolor_is_kept()
    {
        ComputedStyle s = Style($"<style>{Reg} div{{color-scheme:dark;background-color:var(--x)}}</style><div id=t></div>");
        Assert.Equal("rgb(0, 0, 0)", s.GetComputedValue("background-color"));
        ComputedStyle c = Style($"<style>{Reg} div{{color-scheme:dark;color:blue;--x:currentcolor;background-color:var(--x)}}</style><div id=t></div>");
        Assert.Equal("rgb(0, 0, 255)", c.GetComputedValue("background-color"));
    }
}
