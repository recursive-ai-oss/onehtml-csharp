using RecursiveAI.OneHtml.Css;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Style;

/// <summary>The system colors (CSS Color 4 section 6.2), deprecated names included, compute to the values Chrome 156 gives in each color scheme.</summary>
public class SystemColorTests
{
    [Theory]
    [InlineData("AccentColor", "rgb(0, 117, 255)", "rgb(0, 117, 255)")]
    [InlineData("AccentColorText", "rgb(255, 255, 255)", "rgb(255, 255, 255)")]
    [InlineData("ActiveText", "rgb(255, 0, 0)", "rgb(255, 0, 0)")]
    [InlineData("ButtonBorder", "rgb(0, 0, 0)", "rgb(255, 255, 255)")]
    [InlineData("ButtonFace", "rgb(239, 239, 239)", "rgb(107, 107, 107)")]
    [InlineData("ButtonText", "rgb(0, 0, 0)", "rgb(255, 255, 255)")]
    [InlineData("Canvas", "rgb(255, 255, 255)", "rgb(18, 18, 18)")]
    [InlineData("CanvasText", "rgb(0, 0, 0)", "rgb(255, 255, 255)")]
    [InlineData("Field", "rgb(255, 255, 255)", "rgb(59, 59, 59)")]
    [InlineData("FieldText", "rgb(0, 0, 0)", "rgb(255, 255, 255)")]
    [InlineData("GrayText", "rgb(128, 128, 128)", "rgb(128, 128, 128)")]
    [InlineData("Highlight", "rgba(0, 65, 198, 0.8)", "rgba(0, 65, 198, 0.8)")]
    [InlineData("HighlightText", "rgb(255, 255, 255)", "rgb(255, 255, 255)")]
    [InlineData("LinkText", "rgb(0, 0, 238)", "rgb(158, 158, 255)")]
    [InlineData("Mark", "rgb(255, 255, 0)", "rgb(255, 255, 0)")]
    [InlineData("MarkText", "rgb(0, 0, 0)", "rgb(0, 0, 0)")]
    [InlineData("SelectedItem", "rgb(25, 103, 210)", "rgb(153, 200, 255)")]
    [InlineData("SelectedItemText", "rgb(255, 255, 255)", "rgb(59, 59, 59)")]
    [InlineData("VisitedText", "rgb(85, 26, 139)", "rgb(208, 173, 240)")]
    [InlineData("ActiveBorder", "rgb(0, 0, 0)", "rgb(255, 255, 255)")]
    [InlineData("ActiveCaption", "rgb(255, 255, 255)", "rgb(18, 18, 18)")]
    [InlineData("AppWorkspace", "rgb(255, 255, 255)", "rgb(18, 18, 18)")]
    [InlineData("Background", "rgb(255, 255, 255)", "rgb(18, 18, 18)")]
    [InlineData("ButtonHighlight", "rgb(239, 239, 239)", "rgb(107, 107, 107)")]
    [InlineData("ButtonShadow", "rgb(239, 239, 239)", "rgb(107, 107, 107)")]
    [InlineData("CaptionText", "rgb(0, 0, 0)", "rgb(255, 255, 255)")]
    [InlineData("InactiveBorder", "rgb(0, 0, 0)", "rgb(255, 255, 255)")]
    [InlineData("InactiveCaption", "rgb(255, 255, 255)", "rgb(18, 18, 18)")]
    [InlineData("InactiveCaptionText", "rgb(128, 128, 128)", "rgb(128, 128, 128)")]
    [InlineData("InfoBackground", "rgb(255, 255, 255)", "rgb(18, 18, 18)")]
    [InlineData("InfoText", "rgb(0, 0, 0)", "rgb(255, 255, 255)")]
    [InlineData("Menu", "rgb(255, 255, 255)", "rgb(18, 18, 18)")]
    [InlineData("MenuText", "rgb(0, 0, 0)", "rgb(255, 255, 255)")]
    [InlineData("Scrollbar", "rgb(255, 255, 255)", "rgb(18, 18, 18)")]
    [InlineData("ThreeDDarkShadow", "rgb(0, 0, 0)", "rgb(255, 255, 255)")]
    [InlineData("ThreeDFace", "rgb(239, 239, 239)", "rgb(107, 107, 107)")]
    [InlineData("ThreeDHighlight", "rgb(0, 0, 0)", "rgb(255, 255, 255)")]
    [InlineData("ThreeDLightShadow", "rgb(0, 0, 0)", "rgb(255, 255, 255)")]
    [InlineData("ThreeDShadow", "rgb(0, 0, 0)", "rgb(255, 255, 255)")]
    [InlineData("Window", "rgb(255, 255, 255)", "rgb(18, 18, 18)")]
    [InlineData("WindowFrame", "rgb(0, 0, 0)", "rgb(255, 255, 255)")]
    [InlineData("WindowText", "rgb(0, 0, 0)", "rgb(255, 255, 255)")]
    public void A_system_color_computes_as_in_Chrome(string name, string light, string dark)
    {
        foreach ((string scheme, string expected) in new[] { ("light", light), ("dark", dark) })
        {
            DocumentStyles s = CascadeTests.Styles("<div id=t style=\"color-scheme:" + scheme + ";color:" + name + ";background-color:" + name + ";border:1px solid " + name + "\">");
            ComputedStyle t = s.GetStyle(s.Document.GetElementById("t"));
            Assert.Equal(expected, t.GetComputedValue("color"));
            Assert.Equal(expected, t.GetComputedValue("background-color"));
            Assert.Equal(expected, t.GetComputedValue("border-top-color"));
        }
    }
}
