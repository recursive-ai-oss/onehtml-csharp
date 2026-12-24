using System;
using System.Linq;
using System.Text;
using RecursiveAI.OneHtml.Css;
using RecursiveAI.OneHtml.Mutation;
using RecursiveAI.OneHtml.Parsing;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Style;

/// <summary>
/// Unitless lengths and hashless hex colours in quirks-mode documents (CSS Values 4 appendix C, CSS Color 4 appendix B). Where the
/// specifications leave room, the expectations are what Chrome 156 does.
/// </summary>
public class QuirkyValueTests
{
    private static DocumentStyles Styles(string html, StyleSourceOptions? options = null) =>
        DocumentStyles.Create(Document.Parse(Encoding.UTF8.GetBytes(html)), options: options);

    private static ComputedStyle Target(string html)
    {
        DocumentStyles s = Styles(html);
        return s.GetStyle(s.Document.GetElementById("t"));
    }

    private static string Value(string declarations, string property, string doctype = "") =>
        Target($"{doctype}<div id=t style=\"position:relative;{declarations}\">x</div>").GetComputedValue(property);

    [Theory]
    [InlineData("top:3", "top", "3px")]
    [InlineData("TOP:+3", "top", "3px")]
    [InlineData("top:1e1", "top", "10px")]
    [InlineData("width:+.5", "width", "0.5px")]
    [InlineData("color:\\31 23", "color", "rgb(17, 34, 51)")]
    [InlineData("top:-3.5", "top", "-3.5px")]
    [InlineData("left:7", "left", "7px")]
    [InlineData("padding:5", "padding-left", "5px")]
    [InlineData("padding-left:5", "padding-left", "5px")]
    [InlineData("font-size:30", "font-size", "30px")]
    [InlineData("margin:10 20", "margin-left", "20px")]
    [InlineData("margin:3-4", "margin-right", "-4px")]
    [InlineData("margin:3/**/4", "margin-right", "4px")]
    [InlineData("width:5!important", "width", "5px")]
    [InlineData("clip:rect(1 2 3 4);position:absolute", "clip", "rect(1px, 2px, 3px, 4px)")]
    [InlineData("color:ff0000", "color", "rgb(255, 0, 0)")]
    [InlineData("color:123", "color", "rgb(0, 1, 35)")]
    [InlineData("color:00f", "color", "rgb(0, 0, 15)")]
    [InlineData("color:1abc", "color", "rgb(0, 26, 188)")]
    [InlineData("color:abc", "color", "rgb(170, 187, 204)")]
    [InlineData("color:0", "color", "rgb(0, 0, 0)")]
    [InlineData("background-color:12ab", "background-color", "rgb(0, 18, 171)")]
    [InlineData("border-style:solid;border-color:fff 123", "border-right-color", "rgb(0, 1, 35)")]
    public void Quirks_documents_read_quirky_values(string declarations, string property, string expected)
    {
        Assert.Equal(expected, Value(declarations, property));
        foreach (string doctype in new[] { "<!doctype html>", "<!DOCTYPE HTML PUBLIC \"-//W3C//DTD HTML 4.01 Transitional//EN\" \"http://www.w3.org/TR/html4/loose.dtd\">" })
        {
            Assert.Equal(Value("", property, doctype), Value(declarations, property, doctype));
        }
    }

    [Theory]
    [InlineData("width:calc(3)", "width")]
    [InlineData("width:calc(1px + 3)", "width")]
    [InlineData("padding:min(3, 4)", "padding-left")]
    [InlineData("border:7 solid;border-style:solid", "border-top-width")]
    [InlineData("border-top:7 solid;border-style:solid", "border-top-width")]
    [InlineData("border:1px solid ff0000", "border-top-color")]
    [InlineData("background:ff0000", "background-color")]
    [InlineData("font:30 serif", "font-size")]
    [InlineData("inset:3", "top")]
    [InlineData("margin-inline-start:3", "margin-left")]
    [InlineData("outline-style:solid;outline-color:ff0000", "outline-color")]
    [InlineData("color:color-mix(in srgb, ff0000, red)", "color")]
    [InlineData("color:light-dark(ff0000, ff0000)", "color")]
    [InlineData("color:1234567", "color")]
    [InlineData("color:-1", "color")]
    [InlineData("color:1.0", "color")]
    [InlineData("color:1e3", "color")]
    [InlineData("color:abcd", "color")]
    [InlineData("padding:-3", "padding-left")]
    [InlineData("--n:3;top:calc(var(--n) * 1)", "top")]
    [InlineData("top:attr(id)", "top")]
    public void Excluded_places_take_none(string declarations, string property) =>
        Assert.Equal(Value(declarations.Contains("-style:solid", StringComparison.Ordinal) ? "border-style:solid;outline-style:solid" : "", property), Value(declarations, property));

    // Chrome 156 parses what var() and the like produce as the property's value in the document's mode.
    [Theory]
    [InlineData("--v:3;top:var(--v)", "top", "3px")]
    [InlineData("top:var(--none, 3)", "top", "3px")]
    [InlineData("--v:3;margin:1px var(--v)", "margin-left", "3px")]
    [InlineData("--c:ff0000;color:var(--c)", "color", "rgb(255, 0, 0)")]
    [InlineData("--c:ff0000;border-style:solid;border-color:var(--c)", "border-top-color", "rgb(255, 0, 0)")]
    [InlineData("top:env(nothing, 3)", "top", "3px")]
    public void Substituted_values_are_quirky_too(string declarations, string property, string expected)
    {
        Assert.Equal(expected, Value(declarations, property));
        Assert.Equal(Value("", property, "<!doctype html>"), Value(declarations, property, "<!doctype html>"));
    }

    [Fact]
    public void Read_back_shows_the_value_with_its_unit_and_hash_and_the_source_keeps_its_text()
    {
        const string html = "<style>#t{top:3;color:ff0000;margin:10 20;--w:3}</style><div id=t>x</div>";
        ComputedStyle s = Target(html);
        Assert.Equal("3px", s.GetPropertyValue("top"));
        Assert.Equal("#ff0000", s.GetPropertyValue("color"));
        Assert.Equal("20px", s.GetPropertyValue("margin-left"));
        Assert.Equal(Target("<!doctype html><style>#t{margin:10px 20px}</style><div id=t>x</div>").GetPropertyValue("margin"), s.GetPropertyValue("margin"));
        Assert.Equal("3", s.GetPropertyValue("--w"));
        Assert.Equal("3px", s.GetValue("top")!.Text);
        Assert.Equal("top:3;", s.GetSource("top")!.Declaration.Raw.ToString());
    }

    [Fact]
    public void Sheets_nested_rules_and_keyframes_take_quirky_values()
    {
        DocumentStyles s = Styles("<style>@media screen{.a{& b{top:3}}} @layer l{#t{left:4}} @keyframes k{from{top:3;color:ff0000;margin:var(--v)}to{width:5}} #t{--v:6;animation-name:k}</style><div id=t class=a><b id=b>x</b></div>");
        Assert.Equal("3px", s.GetStyle(s.Document.GetElementById("b")).GetPropertyValue("top"));
        ComputedStyle t = s.GetStyle(s.Document.GetElementById("t"));
        Assert.Equal("4px", t.GetPropertyValue("left"));
        string frames = string.Join(';', s.GetAnimationKeyframes(t)[0]!.Keyframes.SelectMany(f => f.Values).Select(v => v.Property + ":" + v.Value));
        Assert.Contains("top:3px", frames, StringComparison.Ordinal);
        Assert.Contains("color:#ff0000", frames, StringComparison.Ordinal);
        Assert.Contains("margin-left:6px", frames, StringComparison.Ordinal);
        Assert.Contains("width:5px", frames, StringComparison.Ordinal);
    }

    [Fact]
    public void One_parsed_sheet_answers_each_document_by_its_own_mode()
    {
        var sheet = ConstructedStyleSheet.Create("@supports (top:3){#t{left:1px}} #t{top:3;position:relative}");
        Document quirks = Document.Parse("<div id=t>x</div>"), standard = Document.Parse("<!doctype html><div id=t>x</div>");
        foreach (Document document in new[] { quirks, standard, quirks })
        {
            bool q = ReferenceEquals(document, quirks);
            DocumentStyles s = DocumentStyles.Create(document, options: new StyleSourceOptions { DocumentAdoptedStyleSheets = [sheet] });
            ComputedStyle t = s.GetStyle(document.GetElementById("t"));
            Assert.Equal(q ? "3px" : "auto", t.GetComputedValue("top"));
            Assert.Equal(q ? "1px" : "auto", t.GetComputedValue("left"));
        }
    }

    [Fact]
    public void Presentational_attributes_and_user_agent_rules_are_not_quirky()
    {
        DocumentStyles s = Styles("<svg id=t color=ff0000></svg>");
        Assert.Equal("rgb(0, 0, 0)", s.GetStyle(s.Document.GetElementById("t")).GetComputedValue("color"));
    }

    // What element.style takes and reads back in Chrome 156 (colours written here as the hex that rgb() stands for).
    [Theory]
    [InlineData("top", "3", "3px")]
    [InlineData("top", " 3 ", "3px")]
    [InlineData("top", "+3", "3px")]
    [InlineData("top", ".5", "0.5px")]
    [InlineData("top", "1e1", "10px")]
    [InlineData("top", "3.50", "3.5px")]
    [InlineData("margin", "10 20", "10px 20px")]
    [InlineData("margin", "10 auto", "10px auto")]
    [InlineData("padding", "5", "5px")]
    [InlineData("border-spacing", "3 4", "3px 4px")]
    [InlineData("background-position", "3 4", "3px 4px")]
    [InlineData("font-size", "30", "30px")]
    [InlineData("color", "ff0000", "#ff0000")]
    [InlineData("COLOR", "ff0000", "#ff0000")]
    [InlineData("color", "123", "#123")]
    [InlineData("color", "00f", "#00f")]
    [InlineData("background-color", "1e3", "#1e3")]
    [InlineData("border-top-color", "1ab", "#1ab")]
    [InlineData("color", " 123", "#000123")]
    [InlineData("color", "123 ", "#000123")]
    [InlineData("color", "+123", "#000123")]
    [InlineData("color", "12", "#000012")]
    [InlineData("color", "1234", "#001234")]
    [InlineData("border-color", "123", "#000123")]
    [InlineData("border-color", "ff0000 00ff00", "#ff0000 #00ff00")]
    public void A_setter_in_quirks_mode_takes_a_quirky_value_and_says_what_to_store(string property, string value, string expected)
    {
        ComponentValueList given = CssTree.ParseComponentValueList(value).Values;
        Assert.True(DeclarationSupport.IsSupported(property, given, QuirksMode.Quirks, out ComponentValueList stored));
        Assert.Equal(expected, stored.Raw.ToString().Trim());
        foreach (QuirksMode mode in new[] { QuirksMode.NoQuirks, QuirksMode.LimitedQuirks })
        {
            Assert.False(DeclarationSupport.IsSupported(property, given, mode, out ComponentValueList same));
            Assert.Equal(value, same.Raw.ToString());
        }

        Assert.False(DeclarationSupport.IsSupported(property, given));
    }

    [Theory]
    [InlineData("top", "calc(3)")]
    [InlineData("top", "3 4")]
    [InlineData("top", "abc")]
    [InlineData("top", "3 !important")]
    [InlineData("width", "-5")]
    [InlineData("width", "1.")]
    [InlineData("color", "ff000")]
    [InlineData("color", "-1")]
    [InlineData("color", "1234567")]
    [InlineData("color", "123;")]
    [InlineData("border", "3 solid")]
    [InlineData("border", "1px solid ff0000")]
    [InlineData("background", "ff0000")]
    [InlineData("font", "30 serif")]
    [InlineData("inset", "3")]
    [InlineData("no-such-property", "3")]
    public void A_setter_in_quirks_mode_still_refuses(string property, string value)
    {
        ComponentValueList given = CssTree.ParseComponentValueList(value).Values;
        Assert.False(DeclarationSupport.IsSupported(property, given, QuirksMode.Quirks, out ComponentValueList stored));
        Assert.Equal(value, stored.Raw.ToString());
    }

    [Theory]
    [InlineData("top", "3px")]
    [InlineData("top", "0")]
    [InlineData("top", "inherit")]
    [InlineData("margin", "var(--a) 3")]
    [InlineData("color", "#ff0000")]
    [InlineData("color", "red")]
    [InlineData("--x", "3")]
    public void A_setter_stores_other_values_as_given(string property, string value)
    {
        ComponentValueList given = CssTree.ParseComponentValueList(value).Values;
        foreach (QuirksMode mode in new[] { QuirksMode.Quirks, QuirksMode.NoQuirks })
        {
            Assert.True(DeclarationSupport.IsSupported(property, given, mode, out ComponentValueList stored));
            Assert.Equal(value, stored.Raw.ToString());
        }
    }

    [Theory]
    [InlineData("", "<!doctype html>")]
    [InlineData("<!doctype html>", "")]
    public void Document_open_into_another_mode_restyles_by_the_new_mode(string before, string after)
    {
        const string body = "<style>p{margin-left:3}</style><p style='top:4;position:relative'>x</p>";
        var parser = new IncrementalParser();
        parser.Feed((before + body).AsSpan());
        var input = new DocumentInput(parser);
        parser.End();
        MutableDocument document = input.Document;
        document.Commit();
        WorkingSnapshot from = document.Snapshot();
        DocumentStyles styles = DocumentStyles.Create(from.Document);
        LiveDocumentStyles live = LiveDocumentStyles.Create(styles);
        Check(styles, before.Length == 0);

        Assert.NotNull(input.Open());
        input.Write((after + body).AsSpan());
        input.Close();
        DocumentCommit commit = document.Commit();
        RestyleResult result = live.ToSnapshot().Restyle(commit);
        Assert.True(result.FullRecompute);
        Assert.Equal(FullRecomputeReason.QuirksModeChanged, result.Reason);
        Check(result.Styles, after.Length == 0);
        Check(LiveDocumentStyles.Rebase(live, result, from, commit.Snapshot).Styles.ToSnapshot(), after.Length == 0);

        static void Check(DocumentStyles s, bool quirks)
        {
            Node p = s.Document.Root.QuerySelector("p");
            Assert.Equal(quirks ? "3px" : "0px", s.GetStyle(p).GetComputedValue("margin-left"));
            Assert.Equal(quirks ? "4px" : "auto", s.GetStyle(p).GetComputedValue("top"));
        }
    }
}
