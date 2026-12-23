using System.Text;
using RecursiveAI.OneHtml.Css;
using RecursiveAI.OneHtml.Editing;
using RecursiveAI.OneHtml.Selectors;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Style;

/// <summary>
/// <c>::file-selector-button</c>, <c>::spelling-error</c>, <c>::grammar-error</c>, <c>::scroll-button()</c> and <c>::scroll-marker-group</c> through
/// <see cref="DocumentStyles.GetPseudoStyle"/> and <see cref="LiveDocumentStyles"/>.
/// </summary>
public class MorePseudoElementTests
{
    private static Document Parse(string html) => Document.Parse(Encoding.UTF8.GetBytes("<!doctype html>" + html));

    private static ComputedStyle? Style(string html, string id, PseudoElementKind kind)
    {
        Document doc = Parse(html);
        return DocumentStyles.Create(doc).GetPseudoStyle(doc.GetElementById(id), kind);
    }

    [Fact]
    public void File_selector_button_exists_only_on_a_file_input_and_inherits_from_it()
    {
        const string h = "<style>input{background-color:green} input::file-selector-button{color:green;background-color:inherit;border-width:3px}</style><input id=f type=file><input id=t><input id=u type=FILE><div id=d></div>";
        ComputedStyle s = Style(h, "f", PseudoElementKind.FileSelectorButton)!;
        Assert.Equal("green", s.GetPropertyValue("color"));
        Assert.Equal("green", s.GetPropertyValue("background-color"));
        Assert.Equal("3px", s.GetPropertyValue("border-top-width"));
        Assert.NotNull(Style(h, "u", PseudoElementKind.FileSelectorButton));
        Assert.Null(Style(h, "t", PseudoElementKind.FileSelectorButton));
        Assert.Null(Style(h, "d", PseudoElementKind.FileSelectorButton));
    }

    [Fact]
    public void File_selector_button_takes_the_user_agent_rule_and_author_rules_win()
    {
        // The user-agent sheet gives it align-content: center (as for a button).
        ComputedStyle ua = Style("<input id=f type=file>", "f", PseudoElementKind.FileSelectorButton)!;
        Assert.Equal("center", ua.GetPropertyValue("align-content"));
        ComputedStyle author = Style("<style>::file-selector-button{align-content:end}</style><input id=f type=file>", "f", PseudoElementKind.FileSelectorButton)!;
        Assert.Equal("end", author.GetPropertyValue("align-content"));
    }

    [Fact]
    public void File_selector_button_is_styled_through_a_part_selector_in_a_shadow_tree()
    {
        Document doc = Parse("<style>#host::part(file-input)::file-selector-button{border-top-width:1px;border-top-style:solid;border-top-color:green}</style><div id=host><template shadowrootmode=open><input id=i type=file part=file-input></template></div>");
        DocumentStyles st = DocumentStyles.Create(doc);
        Node input = doc.GetElementById("host").ShadowRoot.GetElementById("i");
        Assert.Equal("green", st.GetPseudoStyle(input, PseudoElementKind.FileSelectorButton)!.GetPropertyValue("border-top-color"));
    }

    [Theory]
    [InlineData("spelling-error", PseudoElementKind.SpellingError)]
    [InlineData("grammar-error", PseudoElementKind.GrammarError)]
    public void Error_highlights_take_highlight_properties_and_inherit_like_selection(string name, PseudoElementKind kind)
    {
        string h = $"<style>div::{name}{{color:maroon;background-color:yellow;text-decoration:underline dotted fuchsia;margin-top:9px;font-size:50px}} div::selection{{color:blue}}</style><div id=d><p id=p>t <b id=b>x</b></p></div><i id=i>y</i>";
        ComputedStyle d = Style(h, "d", kind)!;
        Assert.Equal("maroon", d.GetPropertyValue("color"));
        Assert.Equal("yellow", d.GetPropertyValue("background-color"));
        Assert.Equal("underline", d.GetPropertyValue("text-decoration-line"));
        Assert.Equal("dotted", d.GetPropertyValue("text-decoration-style"));
        Assert.Equal("0", d.GetPropertyValue("margin-top")); // not a highlight property
        Assert.NotEqual(50, d.FontSizePx);

        // Highlight inheritance: a descendant takes the parent's highlight style, even for non-inherited properties.
        Assert.Equal("yellow", Style(h, "b", kind)!.GetPropertyValue("background-color"));
        Assert.Null(Style(h, "i", kind));

        // The selection highlight is separate.
        Assert.Equal("blue", Style(h, "d", PseudoElementKind.Selection)!.GetPropertyValue("color"));
        Assert.Null(Style(h, "d", kind == PseudoElementKind.SpellingError ? PseudoElementKind.GrammarError : PseudoElementKind.SpellingError));
    }

    [Fact]
    public void Spelling_and_grammar_errors_share_selector_lists_and_stay_separate_styles()
    {
        const string h = "<style>p::spelling-error,p::grammar-error{color:red} p::grammar-error{background-color:yellow}</style><p id=p>t</p>";
        Assert.Equal("red", Style(h, "p", PseudoElementKind.SpellingError)!.GetPropertyValue("color"));
        Assert.Equal("transparent", Style(h, "p", PseudoElementKind.SpellingError)!.GetPropertyValue("background-color"));
        Assert.Equal("yellow", Style(h, "p", PseudoElementKind.GrammarError)!.GetPropertyValue("background-color"));
    }

    [Theory]
    [InlineData("up", PseudoElementKind.ScrollButtonUp)]
    [InlineData("down", PseudoElementKind.ScrollButtonDown)]
    [InlineData("left", PseudoElementKind.ScrollButtonLeft)]
    [InlineData("right", PseudoElementKind.ScrollButtonRight)]
    [InlineData("block-start", PseudoElementKind.ScrollButtonBlockStart)]
    [InlineData("block-end", PseudoElementKind.ScrollButtonBlockEnd)]
    [InlineData("inline-start", PseudoElementKind.ScrollButtonInlineStart)]
    [InlineData("inline-end", PseudoElementKind.ScrollButtonInlineEnd)]
    [InlineData("prev", PseudoElementKind.ScrollButtonPrev)]
    [InlineData("next", PseudoElementKind.ScrollButtonNext)]
    public void A_scroll_button_rule_styles_its_own_direction_only(string direction, PseudoElementKind kind)
    {
        string h = $"<style>div::scroll-button({direction}){{content:'x';color:red}}</style><div id=d></div>";
        ComputedStyle s = Style(h, "d", kind)!;
        Assert.Equal("red", s.GetPropertyValue("color"));
        foreach (PseudoElementKind other in System.Enum.GetValues<PseudoElementKind>())
        {
            if (other is >= PseudoElementKind.ScrollButtonUp and <= PseudoElementKind.ScrollButtonNext && other != kind)
            {
                Assert.Null(Style(h, "d", other));
            }
        }
    }

    [Fact]
    public void The_star_form_styles_every_direction_and_a_specific_rule_can_refine_it()
    {
        const string h = "<style>div::scroll-button(*){content:'';color:red} div::scroll-button(NEXT){color:blue}</style><div id=d></div>";
        Assert.Equal("blue", Style(h, "d", PseudoElementKind.ScrollButtonNext)!.GetPropertyValue("color"));
        Assert.Equal("red", Style(h, "d", PseudoElementKind.ScrollButtonUp)!.GetPropertyValue("color"));
        Assert.Equal("red", Style(h, "d", PseudoElementKind.ScrollButtonInlineEnd)!.GetPropertyValue("color"));
        Assert.Null(Style(h, "d", PseudoElementKind.ScrollMarkerGroup));
    }

    [Theory]
    [InlineData("div::scroll-button()")]
    [InlineData("div::scroll-button(sideways)")]
    [InlineData("div::scroll-button(up down)")]
    [InlineData("div::scroll-button")]
    [InlineData("div::scroll-button(*, up)")]
    public void A_scroll_button_with_a_bad_argument_is_not_a_selector(string selector) => Assert.False(SelectorList.IsValid(selector));

    [Fact]
    public void Scroll_button_arguments_serialize_in_lower_case()
    {
        Assert.Equal("div::scroll-button(block-start)", SelectorList.Parse("div::scroll-button(BLOCK-start)").ToString());
        Assert.Equal("div::scroll-button(*)", SelectorList.Parse("div::scroll-button( * )").ToString());
    }

    [Fact]
    public void A_scroll_marker_group_is_a_regular_generated_box()
    {
        const string h = "<style>.s::scroll-marker-group{content:'';color:green}</style><div id=d class=s></div><div id=e></div>";
        Assert.Equal("green", Style(h, "d", PseudoElementKind.ScrollMarkerGroup)!.GetPropertyValue("color"));
        Assert.Null(Style(h, "e", PseudoElementKind.ScrollMarkerGroup));
    }

    [Fact]
    public void Live_styles_agree_for_the_new_pseudo_elements_and_follow_edits()
    {
        const string h = "<style>input::file-selector-button{color:green} p::spelling-error{color:red} p::grammar-error{color:blue} div::scroll-button(*){content:'';color:red} div::scroll-marker-group{content:'';color:red}</style><input id=f type=file><div id=d><p id=p>t</p></div>";
        Document doc = Parse(h);
        DocumentStyles st = DocumentStyles.Create(doc);
        LiveDocumentStyles live = LiveDocumentStyles.Create(st);
        foreach ((string id, PseudoElementKind kind) in new[]
        {
            ("f", PseudoElementKind.FileSelectorButton), ("p", PseudoElementKind.SpellingError), ("p", PseudoElementKind.GrammarError),
            ("d", PseudoElementKind.ScrollButtonPrev), ("d", PseudoElementKind.ScrollMarkerGroup), ("d", PseudoElementKind.SpellingError),
        })
        {
            ComputedStyle? a = st.GetPseudoStyle(doc.GetElementById(id), kind);
            ComputedStyle? b = live.GetPseudoStyle(doc.GetElementById(id), kind);
            Assert.Equal(a is null, b is null);
            if (a is not null)
            {
                Assert.Null(a.FirstComputedDifference(b!));
            }
        }
    }

    [Fact]
    public void A_restyle_after_an_edit_reports_elements_whose_error_highlight_may_differ()
    {
        Document doc = Parse("<style>.on p::spelling-error{color:red}</style><div id=d><p id=p>t</p></div>");
        DocumentStyles st = DocumentStyles.Create(doc);
        Assert.Null(st.GetPseudoStyle(doc.GetElementById("p"), PseudoElementKind.SpellingError));
        EditResult r = doc.Apply([Edit.SetAttribute(doc.GetElementById("d"), "class", "on")]);
        Assert.True(r.Succeeded, r.Failure);
        RestyleResult rs = st.Restyle(r);
        Node p = r.Document!.GetElementById("p");
        Assert.NotNull(rs.Styles.GetPseudoStyle(p, PseudoElementKind.SpellingError));
        Assert.Contains(p.Index, rs.PseudoElementsMayDiffer!);
    }
}
