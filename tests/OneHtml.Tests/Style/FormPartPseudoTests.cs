using RecursiveAI.OneHtml.Css;
using RecursiveAI.OneHtml.Editing;
using RecursiveAI.OneHtml.Mutation;
using RecursiveAI.OneHtml.Selectors;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Style;

/// <summary>The <c>-webkit-</c> parts of the color, number and search inputs; defaults and selector behaviour from Chrome 156.</summary>
public class FormPartPseudoTests
{
    private const PseudoElementKind Wrapper = PseudoElementKind.WebkitColorSwatchWrapper;
    private const PseudoElementKind Swatch = PseudoElementKind.WebkitColorSwatch;

    private static (Document Doc, DocumentStyles Styles) Load(string css, string html = "<input type=color id=t class=k value='#123456'>")
    {
        Document doc = Document.Parse("<!doctype html><style>" + css + "</style>" + html);
        return (doc, DocumentStyles.Create(doc));
    }

    private static string Read(string css, PseudoElementKind kind, string property, string html = "<input type=color id=t class=k value='#123456'>")
    {
        (Document doc, DocumentStyles styles) = Load(css, html);
        return styles.GetPseudoStyle(doc.GetElementById("t"), kind)!.GetComputedValue(property);
    }

    [Theory]
    [InlineData(Wrapper, "display", "flex")]
    [InlineData(Wrapper, "box-sizing", "border-box")]
    [InlineData(Wrapper, "width", "100%")]
    [InlineData(Wrapper, "height", "100%")]
    [InlineData(Wrapper, "padding-top", "4px")]
    [InlineData(Wrapper, "padding-left", "2px")]
    [InlineData(Swatch, "display", "block")]
    [InlineData(Swatch, "flex-grow", "1")]
    [InlineData(Swatch, "flex-basis", "0%")]
    [InlineData(Swatch, "border-top-width", "1px")]
    [InlineData(Swatch, "border-top-style", "solid")]
    [InlineData(Swatch, "border-top-color", "rgb(119, 119, 119)")]
    [InlineData(Swatch, "background-color", "rgb(18, 52, 86)")]
    public void The_color_parts_have_Chromes_default_styles(PseudoElementKind kind, string property, string expected) =>
        Assert.Equal(expected, Read("", kind, property));

    [Fact]
    public void The_color_input_itself_has_Chromes_size_until_an_author_says_auto()
    {
        (Document doc, DocumentStyles styles) = Load("#u{height:auto}", "<input type=color id=t><input type=color id=u>");
        Assert.Equal(("50px", "27px"), (styles.GetStyle(doc.GetElementById("t")).GetComputedValue("width"), styles.GetStyle(doc.GetElementById("t")).GetComputedValue("height")));
        Assert.Equal("auto", styles.GetStyle(doc.GetElementById("u")).GetComputedValue("height"));
    }

    [Theory]
    [InlineData("::-webkit-color-swatch{background-color:red}", "rgb(18, 52, 86)")]
    [InlineData("::-webkit-color-swatch{background:red}", "rgb(18, 52, 86)")]
    [InlineData("::-webkit-color-swatch{background-color:red !important}", "rgb(255, 0, 0)")]
    public void The_value_paints_the_swatch_over_normal_author_declarations(string css, string expected) =>
        Assert.Equal(expected, Read(css, Swatch, "background-color"));

    [Theory]
    [InlineData("#ABCDEF", "rgb(171, 205, 239)")]
    [InlineData("red", "rgb(255, 0, 0)")]
    [InlineData("#12345678", "rgb(18, 52, 86)")]
    [InlineData(" #123456 ", "rgb(18, 52, 86)")]
    [InlineData("abcdef", "rgb(0, 0, 0)")]
    [InlineData("", "rgb(0, 0, 0)")]
    public void The_swatch_color_reads_the_value_as_a_color(string value, string expected) =>
        Assert.Equal(expected, Read("", Swatch, "background-color", $"<input type=color id=t value='{value}'>"));

    [Theory]
    [InlineData("input.k::-webkit-color-swatch{height:5px} #t::-webkit-color-swatch{height:6px} ::-webkit-color-swatch{height:7px}", "6px")]
    [InlineData("input::-WEBKIT-COLOR-SWATCH{height:5px}", "5px")]
    [InlineData("a, ::-webkit-color-swatch{height:5px}", "5px")]
    [InlineData("input::-webkit-color-swatch{height:5px} ::-webkit-color-swatch:not(.x){height:9px}", "5px")]
    [InlineData("::-webkit-color-swatch:target{height:5px}", "auto")]
    [InlineData("::-webkit-color-swatch:disabled{height:5px}", "auto")]
    [InlineData("::-webkit-color-swatch::before{height:5px}", "auto")]
    [InlineData("::-webkit-color-swatch-wrapper ::-webkit-color-swatch{height:5px}", "auto")]
    [InlineData("::slotted(input)::-webkit-color-swatch{height:5px}", "auto")]
    [InlineData("::-webkit-color-swatch:hover{height:5px}", "auto")]
    [InlineData("*{height:5px}", "auto")]
    [InlineData("input{--h:8px} ::-webkit-color-swatch{height:var(--h)}", "8px")]
    public void Selectors_reach_the_swatch_as_in_Chrome(string css, string height) => Assert.Equal(height, Read(css, Swatch, "height"));

    [Fact]
    public void The_swatch_inherits_from_the_wrapper()
    {
        Assert.Equal("rgb(0, 0, 255)", Read("input{color:red} ::-webkit-color-swatch-wrapper{color:blue}", Swatch, "color"));
        Assert.Equal("rgb(255, 0, 0)", Read("input{color:red}", Swatch, "color"));
    }

    [Theory]
    [InlineData(PseudoElementKind.WebkitInnerSpinButton, "number", "width", "15px")]
    [InlineData(PseudoElementKind.WebkitInnerSpinButton, "number", "opacity", "0")]
    [InlineData(PseudoElementKind.WebkitInnerSpinButton, "number", "align-self", "stretch")]
    [InlineData(PseudoElementKind.WebkitSearchCancelButton, "search", "width", "9px")]
    [InlineData(PseudoElementKind.WebkitSearchCancelButton, "search", "margin-right", "3px")]
    [InlineData(PseudoElementKind.WebkitSearchCancelButton, "search", "pointer-events", "none")]
    public void The_spin_and_cancel_buttons_have_Chromes_default_styles(PseudoElementKind kind, string type, string property, string expected) =>
        Assert.Equal(expected, Read("", kind, property, $"<input type={type} id=t value=1>"));

    [Theory]
    [InlineData("abc", "0.5")]
    [InlineData("", "0")]
    public void An_empty_search_field_hides_its_cancel_button(string value, string opacity) =>
        Assert.Equal(opacity, Read("::-webkit-search-cancel-button{opacity:.5}", PseudoElementKind.WebkitSearchCancelButton, "opacity", $"<input type=search id=t value='{value}'>"));

    [Theory]
    [InlineData(Wrapper)]
    [InlineData(Swatch)]
    [InlineData(PseudoElementKind.WebkitInnerSpinButton)]
    [InlineData(PseudoElementKind.WebkitSearchCancelButton)]
    public void Other_elements_have_no_such_part(PseudoElementKind kind)
    {
        (Document doc, DocumentStyles styles) = Load("*::-webkit-color-swatch{color:red}", "<input id=t><div id=d></div>");
        Assert.Null(styles.GetPseudoStyle(doc.GetElementById("t"), kind));
        Assert.Null(styles.GetPseudoStyle(doc.GetElementById("d"), kind));
    }

    [Fact]
    public void The_old_name_of_the_file_button_is_the_standard_one() =>
        Assert.Equal("7px", Read("::-webkit-file-upload-button{height:7px}", PseudoElementKind.FileSelectorButton, "height", "<input type=file id=t>"));

    [Fact]
    public void A_restyle_and_a_new_context_follow_the_value_and_the_state()
    {
        (Document doc, DocumentStyles styles) = Load("input:focus::-webkit-color-swatch{height:5px} .b::-webkit-color-swatch-wrapper{color:blue}");
        Node input = doc.GetElementById("t");
        Assert.Equal("rgb(18, 52, 86)", styles.GetPseudoStyle(input, Swatch)!.GetComputedValue("background-color"));

        DocumentStyles focused = styles.WithContext(new StyleContext().WithFocus(input));
        Assert.Equal("5px", focused.GetPseudoStyle(input, Swatch)!.GetComputedValue("height"));

        DocumentStyles typed = styles.WithContext(new StyleContext { FormState = FormStateOverrides.Empty.WithValue(input, "#ff0000") });
        Assert.Equal("rgb(255, 0, 0)", typed.GetPseudoStyle(input, Swatch)!.GetComputedValue("background-color"));

        EditResult edit = doc.Apply([Edit.SetAttribute(input, "value", "#00ff00"), Edit.SetAttribute(input, "class", "b")]);
        DocumentStyles after = styles.Restyle(edit).Styles;
        Node now = after.Document.GetElementById("t");
        Assert.Equal("rgb(0, 255, 0)", after.GetPseudoStyle(now, Swatch)!.GetComputedValue("background-color"));
        Assert.Equal("rgb(0, 0, 255)", after.GetPseudoStyle(now, Swatch)!.GetComputedValue("color"));
    }

    [Fact]
    public void Live_styles_follow_a_change_of_the_value()
    {
        MutableDocument doc = MutableDocument.Parse("<!doctype html><input type=color id=t value='#123456'>");
        WorkingSnapshot before = doc.Snapshot();
        LiveDocumentStyles live = LiveDocumentStyles.Create(DocumentStyles.Create(before.Document));
        Assert.Equal("rgb(18, 52, 86)", live.GetPseudoStyle(live.Document.GetElementById("t"), Swatch)!.GetComputedValue("background-color"));

        doc.DocumentElement.QuerySelector("input").SetAttribute("value", "#ff0000");
        DocumentCommit commit = doc.Commit();
        LiveDocumentStyles rebased = LiveDocumentStyles.Rebase(live, live.ToSnapshot().Restyle(commit), before, commit.Snapshot).Styles;
        Assert.Equal("rgb(255, 0, 0)", rebased.GetPseudoStyle(rebased.Document.GetElementById("t"), Swatch)!.GetComputedValue("background-color"));
    }
}
