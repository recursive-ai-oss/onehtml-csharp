using System.Text;
using RecursiveAI.OneHtml.Css;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Style;

/// <summary>How the winning declaration specified a property (<see cref="ComputedStyle.GetSpecified(string)"/>), for forced-colors handling.</summary>
public class SpecifiedValueTests
{
    private static ComputedStyle Style(string html, string id)
    {
        Document doc = Document.Parse(Encoding.UTF8.GetBytes("<!doctype html>" + html));
        return DocumentStyles.Create(doc, StyleContext.Default).GetStyle(doc.GetElementById(id));
    }

    private static SpecifiedValue Color(string css, string prop = "color", string tag = "<a id=t href=/x>x</a>") =>
        Style("<style>" + css + "</style>" + tag, "t").GetSpecified(prop);

    [Fact]
    public void System_color_keyword_is_reported_with_its_canonical_name()
    {
        SpecifiedValue v = Color("a { color: canvastext }");
        Assert.Equal(SpecifiedKind.SystemColor, v.Kind);
        Assert.Equal("CanvasText", v.SystemColor);
        Assert.Equal(StyleOrigin.Author, v.Origin);
        Assert.Equal(CssWideKeyword.None, v.Keyword);
    }

    [Theory]
    [InlineData("inherit", CssWideKeyword.Inherit)]
    [InlineData("initial", CssWideKeyword.Initial)]
    [InlineData("unset", CssWideKeyword.Unset)]
    [InlineData("revert", CssWideKeyword.Revert)]
    [InlineData("revert-layer", CssWideKeyword.RevertLayer)]
    public void Css_wide_keywords_are_reported(string keyword, CssWideKeyword expected)
    {
        SpecifiedValue v = Color("a { color: " + keyword + " }");
        Assert.Equal(SpecifiedKind.CssWide, v.Kind);
        Assert.Equal(expected, v.Keyword);
        Assert.Equal(StyleOrigin.Author, v.Origin);
        Assert.Null(v.SystemColor);
    }

    [Fact]
    public void Revert_with_nothing_to_fall_back_to_is_still_reported_and_computes_as_unset()
    {
        ComputedStyle s = Style("<style>div { color: green } #t { color: revert }</style><div><p id=t>x</p></div>", "t");
        Assert.Equal(CssWideKeyword.Revert, s.GetSpecified("color").Keyword);
        Assert.Equal("rgb(0, 128, 0)", s.GetComputedValue("color"));
    }

    [Fact]
    public void Revert_falls_back_to_the_user_agent_value_and_elements_share_the_style()
    {
        const string h = "<style>a { color: revert }</style><a id=t href=/x>x</a><a id=u href=/y>y</a>";
        Document doc = Document.Parse(Encoding.UTF8.GetBytes("<!doctype html>" + h));
        DocumentStyles st = DocumentStyles.Create(doc, StyleContext.Default);
        ComputedStyle t = st.GetStyle(doc.GetElementById("t"));
        Assert.Equal("rgb(0, 0, 238)", t.GetComputedValue("color"));
        Assert.Equal(CssWideKeyword.Revert, t.GetSpecified("color").Keyword);
        Assert.Same(t, st.GetStyle(doc.GetElementById("u")));
    }

    [Fact]
    public void Author_hex_user_agent_value_and_no_declaration()
    {
        SpecifiedValue hex = Color("a { color: #f00 }");
        Assert.Equal(SpecifiedKind.Value, hex.Kind);
        Assert.Equal(StyleOrigin.Author, hex.Origin);
        Assert.False(hex.IsImportant);

        SpecifiedValue ua = Color("");
        Assert.Equal(SpecifiedKind.Value, ua.Kind);
        Assert.Equal(StyleOrigin.UserAgent, ua.Origin);

        Assert.Equal(default, Color("", "color", "<p id=t>x</p>"));
        Assert.Equal(default, Color("", "background-color"));
    }

    [Fact]
    public void Important_wins_and_is_flagged()
    {
        SpecifiedValue v = Color("a { color: CanvasText !important } #t { color: red }");
        Assert.Equal(SpecifiedKind.SystemColor, v.Kind);
        Assert.True(v.IsImportant);

        SpecifiedValue w = Color("a { color: LinkText } #t { color: red !important }");
        Assert.Equal(SpecifiedKind.Value, w.Kind);
        Assert.True(w.IsImportant);
    }

    [Fact]
    public void Shorthand_reports_each_longhand_and_the_last_declaration_wins()
    {
        ComputedStyle s = Style("<style>#t { border: 1px solid; border-color: CanvasText red; border-bottom-color: inherit }</style><p id=t>x</p>", "t");
        Assert.Equal("CanvasText", s.GetSpecified("border-top-color").SystemColor);
        Assert.Equal(SpecifiedKind.Value, s.GetSpecified("border-right-color").Kind);
        Assert.Equal(CssWideKeyword.Inherit, s.GetSpecified("border-bottom-color").Keyword);
        Assert.Equal(SpecifiedKind.Value, s.GetSpecified("border-left-color").Kind);

        ComputedStyle w = Style("<style>#t { border-color: inherit; outline: 1px solid; background: CanvasText }</style><p id=t>x</p>", "t");
        Assert.Equal(CssWideKeyword.Inherit, w.GetSpecified("border-top-color").Keyword);
        Assert.Equal(SpecifiedKind.SystemColor, w.GetSpecified("background-color").Kind);
        Assert.Equal(SpecifiedKind.Value, w.GetSpecified("outline-style").Kind);
    }

    [Fact]
    public void Var_reports_what_it_substituted_to_and_other_properties_work()
    {
        SpecifiedValue v = Color("a { --c: ButtonText; color: var(--c); text-decoration-color: inherit; fill: Canvas }");
        Assert.Equal("ButtonText", v.SystemColor);

        ComputedStyle s = Style("<style>a { text-decoration-color: inherit; caret-color: Field; accent-color: initial }</style><a id=t href=/x>x</a>", "t");
        Assert.Equal(CssWideKeyword.Inherit, s.GetSpecified("text-decoration-color").Keyword);
        Assert.Equal("Field", s.GetSpecified("caret-color").SystemColor);
        Assert.Equal(CssWideKeyword.Initial, s.GetSpecified("accent-color").Keyword);
        Assert.Equal(default, s.GetSpecified("nonsense"));
        Assert.Equal(default, s.GetSpecified("border-color"));
    }

    [Fact]
    public void Logical_properties_report_through_the_writing_mode()
    {
        ComputedStyle s = Style("<style>#t { border-inline-start-color: CanvasText }</style><p id=t>x</p>", "t");
        Assert.Equal("CanvasText", s.GetSpecified("border-inline-start-color").SystemColor);
        Assert.Equal("CanvasText", s.GetSpecified("border-left-color").SystemColor);
    }
}
