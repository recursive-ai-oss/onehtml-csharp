using System.Text;
using RecursiveAI.OneHtml.Css;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Style;

/// <summary>
/// The defaults of <c>select</c>, its options, button inputs and replaced elements as Chrome 156 computes them. The rendering section's rules for
/// the base appearance apply only to <c>appearance: base-select</c>, so an ordinary <c>select</c> takes none of them.
/// </summary>
public class ControlAndReplacedDefaultsTests
{
    private const string Page = "<!doctype html><select id=se><option id=op>o</option><optgroup label=g><option id=grouped>p</option></optgroup></select>"
        + "<select multiple><option id=off disabled>o</option></select>"
        + "<input id=sub type=submit><input id=res type=reset><input id=inb type=button><input id=txt><input id=cb type=checkbox><button id=bt>b</button>"
        + "<img id=img><video id=video></video><canvas id=canvas></canvas><iframe id=frame></iframe><embed id=embed><object id=object></object><audio id=audio controls></audio>"
        + "<img id=shown style='overflow:visible'>";

    private static string Computed(DocumentStyles styles, string id, string property) =>
        styles.GetStyle(styles.Document.GetElementById(id)).GetComputedValue(property);

    private static DocumentStyles Styles(StyleContext? context = null) => DocumentStyles.Create(Document.Parse(Encoding.UTF8.GetBytes(Page)), context);

    [Theory]
    [InlineData("user-select", "auto")]
    [InlineData("field-sizing", "fixed")]
    [InlineData("column-gap", "normal")]
    [InlineData("row-gap", "normal")]
    [InlineData("padding-left", "0px")]
    [InlineData("display", "inline-block")]
    public void A_select_has_its_native_look(string property, string value) => Assert.Equal(value, Computed(Styles(), "se", property));

    [Fact]
    public void Hovering_a_select_does_not_tint_it()
    {
        DocumentStyles styles = Styles();
        DocumentStyles hovered = styles.WithContext(StyleContext.Default.WithHover(styles.Document.GetElementById("se")));
        Assert.Equal("rgb(239, 239, 239)", Computed(hovered, "se", "background-color"));
    }

    [Theory]
    [InlineData("op", "display", "block")]
    [InlineData("op", "padding-top", "0px")]
    [InlineData("op", "padding-left", "2px")]
    [InlineData("op", "padding-bottom", "1px")]
    [InlineData("op", "white-space", "nowrap")]
    [InlineData("grouped", "font-weight", "400")]
    [InlineData("off", "color", "rgb(128, 128, 128)")]
    [InlineData("off", "min-height", "1.2em")]
    public void Options_look_as_in_Chrome(string id, string property, string value) => Assert.Equal(value, Computed(Styles(), id, property));

    [Theory]
    [InlineData("sub", "none")]
    [InlineData("res", "none")]
    [InlineData("inb", "none")]
    [InlineData("txt", "auto")]
    [InlineData("cb", "auto")]
    [InlineData("bt", "auto")]
    public void Only_button_inputs_are_unselectable(string id, string value) => Assert.Equal(value, Computed(Styles(), id, "user-select"));

    [Theory]
    [InlineData("img", "clip", "content-box")]
    [InlineData("video", "clip", "content-box")]
    [InlineData("canvas", "clip", "content-box")]
    [InlineData("frame", "clip", "content-box")]
    [InlineData("embed", "clip", "content-box")]
    [InlineData("object", "clip", "content-box")]
    [InlineData("audio", "visible", "0px")]
    [InlineData("shown", "visible", "content-box")]
    public void Replaced_content_is_clipped_to_its_content_box(string id, string overflow, string margin)
    {
        DocumentStyles styles = Styles();
        Assert.Equal((overflow, margin), (Computed(styles, id, "overflow-x"), Computed(styles, id, "overflow-clip-margin")));
    }
}
