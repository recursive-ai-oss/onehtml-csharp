using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using RecursiveAI.OneHtml.Css;
using RecursiveAI.OneHtml.Mutation;
using RecursiveAI.OneHtml.Selectors;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Style;

/// <summary>Style sheets set on elements directly, selector text as an HTML document reports it, declaration validity, calc() simplification, platform defaults and registered custom properties.</summary>
public class CssomSupportTests
{
    private static Document Page(string html) => Document.Parse(Encoding.UTF8.GetBytes("<!doctype html>" + html));

    private static ComponentValueList Values(string text) => CssTree.ParseComponentValueList(text).Values;

    private static MutableNode Find(MutableDocument d, string id)
    {
        var stack = new Stack<MutableNode>();
        stack.Push(d.Root);
        while (stack.Count > 0)
        {
            MutableNode n = stack.Pop();
            if (n.Kind == NodeKind.Element && n.GetAttribute("id") == id)
            {
                return n;
            }

            for (MutableNode c = n.LastChild; !c.IsNull; c = c.PreviousSibling)
            {
                stack.Push(c);
            }
        }

        throw new InvalidOperationException(id);
    }

    // Custom properties as the computed style holds them; other properties as getComputedStyle shows them.
    private static string Prop(DocumentStyles st, Document doc, string id, string property)
    {
        ComputedStyle s = st.GetStyle(doc.GetElementById(id));
        return property.StartsWith("--", StringComparison.Ordinal) ? s.GetPropertyValue(property) : s.GetComputedValue(property);
    }

    // ---- element sheets ----

    [Fact]
    public void A_style_elements_sheet_can_be_replaced_without_touching_its_text_and_restyles_narrowly()
    {
        var sb = new StringBuilder("<!doctype html><style id=s>p{color:red}</style><body><p id=a>x</p>");
        for (int i = 0; i < 200; i++)
        {
            sb.Append("<div><span>t</span></div>");
        }

        MutableDocument d = MutableDocument.Parse(sb.ToString());
        DocumentCommit first = d.Commit();
        DocumentStyles before = DocumentStyles.Create(first.Snapshot.Document, null, d.CreateStyleSourceOptions(first.Snapshot));
        Assert.Equal("rgb(255, 0, 0)", Prop(before, first.Snapshot.Document, "a", "color"));

        MutableNode style = Find(d, "s");
        style.OwnSheet = ElementSheet.FromText("p{color:green} span{color:blue}");
        DocumentCommit c = d.Commit();
        Assert.Equal("p{color:red}", style.TextContent);
        Assert.Empty(c.Changes.Text);
        Assert.Empty(c.Changes.Attributes);
        Assert.Single(c.Changes.AdoptedStyleSheetsChanged);
        RestyleResult rr = before.Restyle(c);
        Assert.Equal("rgb(0, 128, 0)", Prop(rr.Styles, c.Snapshot.Document, "a", "color"));
        DocumentStyles fresh = DocumentStyles.Create(c.Snapshot.Document, null, d.CreateStyleSourceOptions(c.Snapshot));
        Assert.Equal(Prop(fresh, c.Snapshot.Document, "a", "color"), Prop(rr.Styles, c.Snapshot.Document, "a", "color"));
        Assert.False(rr.FullRecompute);

        style.OwnSheet = null;
        DocumentCommit back = d.Commit();
        Assert.Equal("rgb(255, 0, 0)", Prop(rr.Styles.Restyle(back).Styles, back.Snapshot.Document, "a", "color"));
    }

    [Fact]
    public void A_disabled_sheet_does_not_apply_and_adds_no_attribute()
    {
        MutableDocument d = MutableDocument.Parse("<!doctype html><style id=s>p{color:red}</style><body><p id=a>x</p>");
        MutableNode style = Find(d, "s");
        style.OwnSheet = new ElementSheet(null, disabled: true);
        DocumentCommit c = d.Commit();
        Assert.False(style.HasAttribute("disabled"));
        DocumentStyles st = DocumentStyles.Create(c.Snapshot.Document, null, d.CreateStyleSourceOptions(c.Snapshot));
        Assert.NotEqual("rgb(255, 0, 0)", Prop(st, c.Snapshot.Document, "a", "color"));
    }

    [Fact]
    public void A_linked_sheet_that_arrives_later_is_applied_without_a_resolver()
    {
        MutableDocument d = MutableDocument.Parse("<!doctype html><link id=l rel=stylesheet href=a.css><body><p id=a>x</p>");
        DocumentCommit first = d.Commit();
        StyleSourceOptions o0 = d.CreateStyleSourceOptions(first.Snapshot, new StyleSourceOptions { BaseUrl = "https://example.test/dir/" });
        DocumentStyles st0 = DocumentStyles.Create(first.Snapshot.Document, null, o0);
        Assert.Contains(st0.Diagnostics, x => x.Kind == StyleDiagnosticKind.MissingStylesheet);

        Find(d, "l").OwnSheet = ElementSheet.FromText("p{color:green}");
        DocumentCommit c = d.Commit();
        RestyleResult rr = st0.Restyle(c);
        Assert.Equal("rgb(0, 128, 0)", Prop(rr.Styles, c.Snapshot.Document, "a", "color"));
        StyleSheetInfo sheet = Assert.Single(rr.Styles.Sheets, s => s.Origin == StyleOrigin.Author);
        Assert.Equal("https://example.test/dir/a.css", sheet.Url);
        Assert.DoesNotContain(rr.Styles.Diagnostics, x => x.Kind == StyleDiagnosticKind.MissingStylesheet);
    }

    [Fact]
    public void Only_an_element_can_hold_a_sheet()
    {
        MutableDocument d = MutableDocument.Parse("<!doctype html><p id=a>x</p>");
        MutableNode root = d.Root;
        Assert.Throws<InvalidOperationException>(() => root.OwnSheet = ElementSheet.FromText("p{}"));
    }

    // ---- selector text ----

    [Fact]
    public void Selector_text_in_an_html_document_lowercases_names_but_not_classes()
    {
        Assert.Equal("a.B > c, d:hover, e::before, [data-x]", SelectorList.Parse("A.B>C, d:HOVER, e::BEFORE, [DATA-X]").ToHtmlString());
        Assert.Equal("A.B > C", SelectorList.Parse("A.B>C").ToString());
        Assert.Equal("#Id [data=\"V\"]", SelectorList.Parse("#Id [DATA=V]").ToHtmlString());
    }

    // ---- declaration validity ----

    [Theory]
    [InlineData("width", "x", false)]
    [InlineData("width", "calc(1px+2px)", false)]
    [InlineData("width", "calc(1px + 2px)", true)]
    [InlineData("width", "auto", true)]
    [InlineData("width", "50%", true)]
    [InlineData("width", "fit-content(10px)", true)]
    [InlineData("height", "min-content", true)]
    [InlineData("height", "10px 20px", false)]
    [InlineData("border-radius", "1px 2px / 3px", true)]
    [InlineData("border-radius", "1px / / 3px", false)]
    [InlineData("grid-template-columns", "repeat(2, 1fr) 10px", true)]
    [InlineData("aspect-ratio", "16 / 9", true)]
    [InlineData("aspect-ratio", "auto 16 / 9", true)]
    [InlineData("width", "var(--x)", true)]
    [InlineData("width", "initial", true)]
    public void Declaration_support_checks_the_value_against_the_property_syntax(string property, string value, bool expected)
    {
        Assert.Equal(expected, DeclarationSupport.IsSupported(property, Values(value)));
    }

    // ---- calc ----

    [Fact]
    public void Specified_calc_is_simplified_and_relative_terms_are_kept()
    {
        Assert.Equal("calc(3px)", SpecifiedValueText.Serialize(Values("calc(1px + 2PX)")));
        // The terms are written in the order CSS Values 4 section 10.13 gives (by unit), as the serialization of every math function is.
        Assert.Equal("calc(2em + 10px)", SpecifiedValueText.Serialize(Values("calc(10px + 2em)")));
        Assert.Equal("1px solid calc(3px)", SpecifiedValueText.Serialize(Values(" 1px solid calc(1px + 2px) ")));
        Assert.Equal("translate(calc(3px), 4px)", SpecifiedValueText.Serialize(Values("translate(calc(1px + 2px), 4px)")));
        Assert.Equal("calc(1px+2px)", SpecifiedValueText.Serialize(Values("calc(1px+2px)")));
    }

    [Fact]
    public void Computed_calc_resolves_lengths_to_px()
    {
        Document doc = Page("<style>p{width:calc(1px + 2PX);margin-left:calc(1em + 1px);margin-right:calc(50% + 1px);margin-top:calc(1 + 2)}</style><body style=font-size:20px><p id=a>x</p>");
        ComputedStyle s = DocumentStyles.Create(doc).GetStyle(doc.GetElementById("a"));
        Assert.Equal("3px", s.GetComputedValue("width"));
        Assert.Equal("21px", s.GetComputedValue("margin-left"));
        Assert.Equal("calc(50% + 1px)", s.GetComputedValue("margin-right"));
    }

    // ---- platform defaults ----

    [Fact]
    public void The_initial_color_computes_to_rgb_and_the_initial_font_family_is_the_platform_default()
    {
        Document doc = Page("<body><p id=a>x</p>");
        ComputedStyle s = DocumentStyles.Create(doc).GetStyle(doc.GetElementById("a"));
        Assert.Equal("rgb(0, 0, 0)", s.GetComputedValue("color"));
        Assert.Equal("\"Times New Roman\"", s.GetComputedValue("font-family"));

        DocumentStyles other = DocumentStyles.Create(doc, StyleContext.Default with { DefaultFontFamily = "serif" });
        Assert.Equal("serif", other.GetStyle(doc.GetElementById("a")).GetComputedValue("font-family"));
        Document styled = Page("<body style='font-family:Arial,sans-serif'><p id=a>x</p>");
        Assert.Equal("Arial, sans-serif", DocumentStyles.Create(styled).GetStyle(styled.GetElementById("a")).GetComputedValue("font-family"));
    }

    [Fact]
    public void A_system_color_computes_to_rgb()
    {
        Document doc = Page("<body id=a style='color:CanvasText;background-color:Canvas'><p>x</p>");
        ComputedStyle s = DocumentStyles.Create(doc).GetStyle(doc.GetElementById("a"));
        Assert.Equal("rgb(0, 0, 0)", s.GetComputedValue("color"));
        Assert.Equal("rgb(255, 255, 255)", s.GetComputedValue("background-color"));
    }

    // ---- registered custom properties ----

    private static StyleContext Registered(params (string Name, string Syntax, bool Inherits, string? Initial)[] p) => StyleContext.Default.WithRegisteredProperties(p);

    [Fact]
    public void A_registered_property_that_does_not_inherit_starts_from_its_initial_value()
    {
        Document doc = Page("<div style='--x:9px'><span id=c></span></div>");
        DocumentStyles st = DocumentStyles.Create(doc, Registered(("--x", "<length>", false, "4px")));
        Assert.Equal("4px", Prop(st, doc, "c", "--x"));
        Assert.Equal("9px", st.GetStyle(doc.Root.DescendantElements.First(e => e.LocalName == "div")).GetPropertyValue("--x"));
    }

    [Fact]
    public void An_inheriting_registered_length_is_computed_against_the_font_of_the_element_that_sets_it()
    {
        Document doc = Page("<body style=font-size:16px><div id=p style='--x:1em'><span id=c style=font-size:30px></span></div>");
        DocumentStyles st = DocumentStyles.Create(doc, Registered(("--x", "<length>", true, "0px")));
        Assert.Equal("16px", Prop(st, doc, "c", "--x"));
        Assert.Equal("16px", Prop(st, doc, "p", "--x"));
    }

    [Fact]
    public void A_registered_property_takes_its_initial_value_on_the_root_and_when_a_value_does_not_match()
    {
        Document doc = Page("<div id=a style='--x:red'><i id=b style='--n:1; --x:inherit'></i></div><div id=c style='--x:3px'></div>");
        DocumentStyles st = DocumentStyles.Create(doc, Registered(("--x", "<length>", true, "4px"), ("--n", "<number>", false, "7")));
        Assert.Equal("4px", Prop(st, doc, "a", "--x"));
        Assert.Equal("3px", Prop(st, doc, "c", "--x"));
        Assert.Equal("1", Prop(st, doc, "b", "--n"));
        Assert.Equal("7", Prop(st, doc, "a", "--n"));
    }

    [Fact]
    public void A_value_made_invalid_by_var_substitution_is_invalid_at_computed_value_time()
    {
        Document doc = Page("<div id=a style='--x:5px'><i id=b style='--x:var(--none)'></i><u id=c style='--y:var(--missing,7px);--x:var(--y)'></u></div>");
        DocumentStyles st = DocumentStyles.Create(doc, Registered(("--x", "<length>", true, "4px")));
        Assert.Equal("5px", Prop(st, doc, "b", "--x"));
        Assert.Equal("7px", Prop(st, doc, "c", "--x"));
    }

    [Fact]
    public void A_registered_declaration_that_does_not_match_is_dropped_so_an_earlier_one_stands()
    {
        Document doc = Page("<style>#a{--x:5px} #a{--x:bogus} #b{--x:6px} #b{--x:var(--none)} #c{--x:7px} #c{--x:inherit}</style><div id=a></div><div id=b></div><div id=c></div>");
        DocumentStyles st = DocumentStyles.Create(doc, Registered(("--x", "<length>", false, "4px")));
        // A declaration with no var() that does not match never takes part in the cascade; one with var() wins and is invalid at computed-value time.
        Assert.Equal("5px", Prop(st, doc, "a", "--x"));
        Assert.Equal("4px", Prop(st, doc, "b", "--x"));
        Assert.Equal("4px", Prop(st, doc, "c", "--x"));
    }

    [Fact]
    public void A_var_that_names_a_registered_property_reads_its_computed_value()
    {
        Document doc = Page("<div id=a style='font-size:10px;--l:2em;--m:var(--l);--bad:x;--n:var(--bad,fallback)'></div>");
        DocumentStyles st = DocumentStyles.Create(doc, Registered(("--l", "<length>", false, "0px"), ("--bad", "<length>", false, "0px")));
        Assert.Equal("20px", Prop(st, doc, "a", "--m"));
        // --bad does not match, so it is dropped at parse time and --n reads its initial value.
        Assert.Equal("0px", Prop(st, doc, "a", "--bad"));
        Assert.Equal("0px", Prop(st, doc, "a", "--n"));
    }

    [Fact]
    public void Computed_values_follow_the_syntax()
    {
        Document doc = Page("<body style=font-size:10px><div id=a style='--l:2em;--a:0.5turn;--t:500ms;--c:Blue;--list:1px 2em;--csv:1px, 2px;--k:foo'></div>");
        DocumentStyles st = DocumentStyles.Create(doc, Registered(
            ("--l", "<length>", false, "0px"), ("--a", "<angle>", false, "0deg"), ("--t", "<time>", false, "0s"), ("--c", "<color>", false, "red"),
            ("--list", "<length>+", false, "0px"), ("--csv", "<length>#", false, "0px"), ("--k", "foo | bar", false, "bar")));
        Assert.Equal("20px", Prop(st, doc, "a", "--l"));
        Assert.Equal("180deg", Prop(st, doc, "a", "--a"));
        Assert.Equal("0.5s", Prop(st, doc, "a", "--t"));
        Assert.Equal("rgb(0, 0, 255)", Prop(st, doc, "a", "--c"));
        Assert.Equal("1px 20px", Prop(st, doc, "a", "--list"));
        Assert.Equal("1px, 2px", Prop(st, doc, "a", "--csv"));
        Assert.Equal("foo", Prop(st, doc, "a", "--k"));
    }

    [Fact]
    public void An_at_property_rule_registers_like_the_api_and_the_api_wins()
    {
        const string html = "<style>@property --x { syntax:'<length>'; inherits:false; initial-value:4px } @property --bad { syntax:'<length>'; inherits:false }</style><div style='--x:9px;--bad:1px'><span id=c></span></div>";
        Document doc = Page(html);
        DocumentStyles st = DocumentStyles.Create(doc);
        Assert.Equal("4px", Prop(st, doc, "c", "--x"));
        Assert.Equal("1px", st.GetStyle(doc.Root.DescendantElements.First(e => e.LocalName == "div")).GetPropertyValue("--bad"));
        // The rule without an initial value is dropped, so --bad is an ordinary inherited custom property.
        Assert.Equal("1px", Prop(st, doc, "c", "--bad"));
        // A registration made through the API replaces the rule's: it inherits, so the child reads the 9px its parent set.
        Assert.Equal("9px", Prop(DocumentStyles.Create(doc, Registered(("--x", "<length>", true, "1px"))), doc, "c", "--x"));
    }

    [Fact]
    public void A_registered_initial_in_viewport_units_follows_the_viewport()
    {
        Document doc = Page("<span id=c></span>");
        StyleContext wide = Registered(("--w", "<length>", false, "10vw"));
        Assert.Equal("128px", Prop(DocumentStyles.Create(doc, wide), doc, "c", "--w"));
        StyleContext narrow = wide with { Media = wide.Media with { Width = 500 } };
        Assert.Equal("50px", Prop(DocumentStyles.Create(doc, narrow), doc, "c", "--w"));
    }

    [Fact]
    public void Registrations_are_validated()
    {
        Assert.Throws<ArgumentException>(() => Registered(("x", "<length>", false, "1px")));
        Assert.Throws<ArgumentException>(() => Registered(("--x", "<length>", false, null)));
        Assert.Throws<ArgumentException>(() => Registered(("--x", "<length>", false, "1em")));
        Assert.Throws<ArgumentException>(() => Registered(("--x", "<length>", false, "red")));
        Assert.Throws<ArgumentException>(() => Registered(("--x", "<nonsense>", false, "red")));
        Assert.Throws<ArgumentException>(() => Registered(("--x", "<length>", false, "1px"), ("--x", "*", false, null)));
        StyleContext ok = Registered(("--x", "*", true, null));
        Assert.Single(ok.RegisteredProperties);
    }

    [Fact]
    public void Changing_the_registered_properties_of_a_context_recomputes_styles()
    {
        Document doc = Page("<div style='--x:9px'><span id=c></span></div>");
        DocumentStyles plain = DocumentStyles.Create(doc);
        Assert.Equal("9px", Prop(plain, doc, "c", "--x"));
        DocumentStyles reg = plain.WithContext(Registered(("--x", "<length>", false, "4px")));
        Assert.Equal("4px", Prop(reg, doc, "c", "--x"));
    }
}
