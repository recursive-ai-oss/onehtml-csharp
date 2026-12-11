using RecursiveAI.OneHtml.Css;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Css;

/// <summary>any-pointer and any-hover answer for the set of the host's input devices (Media Queries 4 sections 5.3 and 5.4).</summary>
public sealed class AnyPointerTests
{
    private static bool Matches(string query, MediaFeatures m) => MediaQueryList.Parse(query).Matches(m);

    [Fact]
    public void A_mouse_and_a_touchscreen_match_fine_and_coarse()
    {
        MediaFeatures m = MediaFeatures.Default with { PrimaryPointer = PointerCapability.Coarse, Hover = HoverCapability.None, AnyPointers = PointerCapabilities.Fine | PointerCapabilities.Coarse, AnyHover = HoverCapability.Hover };
        Assert.True(Matches("(any-pointer: fine)", m));
        Assert.True(Matches("(any-pointer: coarse)", m));
        Assert.True(Matches("(any-pointer)", m));
        Assert.False(Matches("(any-pointer: none)", m));
        Assert.True(Matches("(any-hover: hover)", m));
        Assert.False(Matches("(hover: hover)", m));
        Assert.True(Matches("(pointer: coarse)", m));
        Assert.False(Matches("(pointer: fine)", m));
    }

    [Fact]
    public void An_empty_set_matches_only_none()
    {
        MediaFeatures m = MediaFeatures.Default with { AnyPointers = PointerCapabilities.None, AnyHover = HoverCapability.None };
        Assert.True(Matches("(any-pointer: none)", m));
        Assert.False(Matches("(any-pointer: fine)", m));
        Assert.False(Matches("(any-pointer: coarse)", m));
        Assert.False(Matches("(any-pointer)", m));
        Assert.True(Matches("(any-hover: none)", m));
    }

    [Fact]
    public void The_single_value_is_a_one_element_set()
    {
        MediaFeatures coarse = MediaFeatures.Default with { AnyPointer = PointerCapability.Coarse };
        Assert.Equal(PointerCapabilities.Coarse, coarse.AnyPointers);
        Assert.True(Matches("(any-pointer: coarse)", coarse));
        Assert.False(Matches("(any-pointer: fine)", coarse));
        Assert.Equal(PointerCapability.Fine, (MediaFeatures.Default with { AnyPointers = PointerCapabilities.Fine | PointerCapabilities.Coarse }).AnyPointer);
        Assert.True(Matches("(any-pointer: fine)", MediaFeatures.Default));
        Assert.False(Matches("(any-pointer: none)", MediaFeatures.Default with { AnyPointer = PointerCapability.None }));
    }
}
