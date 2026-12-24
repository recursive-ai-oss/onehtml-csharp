using RecursiveAI.OneHtml.Css;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Style;

/// <summary>
/// An element's flow-relative properties map by its own computed writing mode and direction (CSS Logical Properties 1 section 4), also
/// when those are written with <c>var()</c>.
/// </summary>
public class WritingModeVarTests
{
    [Theory]
    [InlineData("writing-mode:var(--m)", "--m:vertical-rl", "margin-top")]
    [InlineData("writing-mode:var(--missing,vertical-lr)", "", "margin-top")]
    [InlineData("direction:var(--m)", "--m:rtl", "margin-right")]
    [InlineData("writing-mode:vertical-rl;text-orientation:var(--m);direction:rtl", "--m:upright", "margin-top")]
    [InlineData("writing-mode:sideways-lr;direction:var(--m)", "--m:ltr", "margin-bottom")]
    [InlineData("direction:rtl;direction:var(--m)", "--m:initial", "margin-left")]
    public void A_logical_property_maps_by_the_mode_var_gives(string mode, string variables, string physical)
    {
        DocumentStyles s = CascadeTests.Styles("<style>#a{" + variables + "}#a,#a::before{" + mode + ";margin-inline-start:5px}#a::before{content:'x'}</style><p id=a></p>");
        var a = s.Document.GetElementById("a");
        Assert.Equal("5px", s.GetStyle(a).GetComputedValue(physical));
        Assert.Equal("5px", s.GetPseudoStyle(a, PseudoElementKind.Before)!.GetComputedValue(physical));
    }
}
