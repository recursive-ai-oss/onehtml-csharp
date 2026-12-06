using System;
using System.Collections.Generic;
using RecursiveAI.OneHtml.Css;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Style;

/// <summary>
/// The parser and cascade cases of the CSS2 test suite that were open: <c>@import</c> placement, an unterminated <c>url(</c>, a rule block with no
/// selector, bad-url recovery, C1 control characters in identifiers and an explicit <c>inherit</c> of a relative font size. Each test names its WPT file.
/// </summary>
public class Css2ParserCascadeTailTests
{
    private const string Base = "https://example.test/dir/page.html";

    private static (DocumentStyles Styles, List<string> Requested) WithImports(string html)
    {
        var requested = new List<string>();
        var opts = new StyleSourceOptions
        {
            BaseUrl = Base,
            Resolver = url =>
            {
                requested.Add(url);
                return new StylesheetResource(".import, div { color: green }");
            },
        };
        return (CascadeTests.Styles(html, null, opts), requested);
    }

    // ---- 1. inherit takes the parent's computed value (cascade/inherit-computed-001, -002, fonts/fonts-010) ----

    [Fact]
    public void Inherit_001_larger_font_size_is_not_applied_twice_and_border_is_the_parents()
    {
        DocumentStyles s = CascadeTests.Styles("<style>p{font-size:larger;border:medium solid} span{font-size:inherit} em{color:red;border:inherit}</style>" +
            "<p id=p>This line is all <span id=s>in one font</span> size <em id=e></em> and there is no red.</p>");
        ComputedStyle span = s.GetStyle(s.Document.GetElementById("s"));
        StyleValue v = span.GetValue("font-size")!;
        Assert.True(v.IsInherited);
        Assert.Equal("19.2px", span.GetComputedValue("font-size"));
        Assert.Equal("19.2px", s.GetStyle(s.Document.GetElementById("p")).GetComputedValue("font-size"));

        // The em takes the paragraph's border width. Its border colour stays currentcolor (CSS Color 4: the keyword is its own computed value),
        // so it follows the em's own colour, as in Chrome 156's inherit probe.
        ComputedStyle em = s.GetStyle(s.Document.GetElementById("e"));
        Assert.Equal(s.GetStyle(s.Document.GetElementById("p")).GetComputedValue("border-top-width"), em.GetComputedValue("border-top-width"));
    }

    [Fact]
    public void Inherit_002_border_width_in_em_is_the_parents_pixels()
    {
        DocumentStyles s = CascadeTests.Styles("<style>div{border-width:1em;border-style:solid;padding:.5em} p{font-size:2em;border-width:inherit;border-style:solid}</style>" +
            "<div><p id=p>All borders are the same thickness.</p></div>");
        Assert.Equal("16px", s.GetStyle(s.Document.GetElementById("p")).GetComputedValue("border-top-width"));
    }

    [Fact]
    public void Fonts_010_font_inherit_keeps_the_parents_size_and_family()
    {
        DocumentStyles s = CascadeTests.Styles("<style>div{font:1.25em/1 Ahem;width:2em;height:2em} pre{font:inherit;color:green}</style><div><pre id=t>xx\nxx</pre></div>");
        ComputedStyle pre = s.GetStyle(s.Document.GetElementById("t"));
        Assert.Equal("20px", pre.GetComputedValue("font-size"));
        Assert.Contains("Ahem", pre.GetComputedValue("font-family"), StringComparison.Ordinal);
    }

    // ---- 2. @import placement (syntax/at-rule-008, -009, cascade/at-import-009, -010) ----

    [Theory]
    [InlineData("@badat-rule foo; @import \"a.css\";")]
    [InlineData("1badselector { someprop: someval } @import \"a.css\";")]
    [InlineData("@media; @page; @charset; @import \"a.css\";")]
    [InlineData("# { background: red } :unknownpseudo { background: red } @import \"a.css\";")]
    [InlineData("@layer base; @import \"a.css\";")]
    [InlineData("@unknown { x } @import \"a.css\";")]
    public void Import_after_dropped_rules_is_honoured(string css)
    {
        var (_, requested) = WithImports("<style>" + css + "</style><div>x</div>");
        Assert.Equal(["https://example.test/dir/a.css"], requested);
    }

    [Theory]
    [InlineData("p { color: red } @import \"a.css\";")]
    [InlineData("@media screen { p { color: red } } @import \"a.css\";")]
    [InlineData("@media { } @import \"a.css\";")]
    [InlineData("@font-face { font-family: x } @import \"a.css\";")]
    [InlineData("@page { margin: 1cm } @import \"a.css\";")]
    [InlineData("@keyframes k { } @import \"a.css\";")]
    [InlineData("@layer base { } @import \"a.css\";")]
    public void Import_after_a_valid_rule_is_ignored(string css)
    {
        var (_, requested) = WithImports("<style>" + css + "</style><div>x</div>");
        Assert.Empty(requested);
    }

    [Fact]
    public void At_rule_008_import_after_an_unknown_at_rule_applies_its_rules()
    {
        // The test's reference has green text, which only the imported sheet supplies.
        var (s, _) = WithImports("<style>@badat-rule foo; @import \"a.css\";</style><div id=d>Filler Text</div>");
        Assert.Equal("green", s.GetStyle(s.Document.GetElementById("d")).GetPropertyValue("color"));
    }

    // ---- 3. an unterminated url( at the end of the sheet (syntax/uri-018) ----

    [Fact]
    public void Uri_018_unterminated_url_in_import_is_closed_at_the_end_of_the_sheet()
    {
        var (s, requested) = WithImports("<style>@import url(a.css</style><p class=import id=p>This text should be green.</p>");
        Assert.Equal(["https://example.test/dir/a.css"], requested);
        Assert.Equal("green", s.GetStyle(s.Document.GetElementById("p")).GetPropertyValue("color"));
    }

    [Fact]
    public void Unterminated_url_with_trailing_whitespace_is_closed_too()
    {
        var (_, requested) = WithImports("<style>@import url(a.css   </style>");
        Assert.Equal(["https://example.test/dir/a.css"], requested);
    }

    // ---- 4. blocks and declarations (syntax/blocks-005, declarations-009, uri-013) ----

    [Fact]
    public void Blocks_005_a_block_inside_a_declaration_block_is_not_a_rule_for_the_parent()
    {
        DocumentStyles s = CascadeTests.Styles("<style>div { { color: red; } }</style><div id=d>Filler Text</div>");
        Assert.NotEqual("red", s.GetStyle(s.Document.GetElementById("d")).GetPropertyValue("color"));
    }

    [Fact]
    public void Blocks_005_empty_item_in_a_nested_selector_list_drops_the_rule()
    {
        DocumentStyles s = CascadeTests.Styles("<style>div { &, { color: red; } }</style><div id=d>x</div>");
        Assert.NotEqual("red", s.GetStyle(s.Document.GetElementById("d")).GetPropertyValue("color"));
    }

    [Fact]
    public void Declarations_009_at_rules_inside_declaration_blocks_are_nested_at_rules_not_declarations()
    {
        // Syntax 3 5.4.5: an at-rule in a block's contents is consumed as an at-rule (to its ';' or block). Chrome keeps the older CSS 2.1 reading
        // for #c, where the nested @media swallows the following declaration, and fails the test there; the current text gives red.
        DocumentStyles s = CascadeTests.Styles("<style>" +
            "#a { color: green; @import \"x.css\" color: red; }" +
            "#b { color: red; @import \"x.css\"; color: green; }" +
            "#c { color: green; @media { #c { color: red !important } } color: red; }" +
            "#d { color: red; @media { #c { color: red !important } }; color: green; }" +
            "#e { color: green; @foo [ color: red; } #e { color: red; } ] }" +
            "#f { color: green; color: red @import \"x.css\"; }" +
            "</style><p id=a>a</p><p id=b>b</p><p id=c>c</p><p id=d>d</p><p id=e>e</p><p id=f>f</p>");
        string C(string id) => s.GetStyle(s.Document.GetElementById(id)).GetPropertyValue("color");
        Assert.Equal("green", C("a"));
        Assert.Equal("green", C("b"));
        Assert.Equal("red", C("c"));
        Assert.Equal("green", C("d"));
        Assert.Equal("green", C("e"));
        Assert.Equal("green", C("f"));
    }

    [Theory]
    [InlineData("#one { background: url(foo\"bar\") } #one { background-color: green; }", "one")]
    [InlineData("#foo { background: url(foo\"bar\n) } #two { background-color: green; }", "two")]
    [InlineData("#seven { background: url(()); background-color: green; }", "seven")]
    [InlineData("#eight { background: url([{}]); background-color: green; }", "eight")]
    [InlineData("#nine { background: url([)]); background-color: green; }", "nine")]
    [InlineData("#ten { background: url({) green; }", "ten")]
    [InlineData("#eleven { background: url([) green; }", "eleven")]
    [InlineData("#thirteen { background: url([\"\"); background-color: green; }", "thirteen")]
    public void Uri_013_bad_url_tokens_are_recovered_from(string css, string id)
    {
        // Cases whose CSS 2.1 expectation depends on a string ending at a newline hiding a brace are left out: Syntax 3 5.5.5 gives a different result
        // and Chrome fails the file for them.
        DocumentStyles s = CascadeTests.Styles("<style>div{background-color:red}</style><style>" + css + "</style><div id=" + id + ">x</div>");
        Assert.Equal("rgb(0, 128, 0)", s.GetStyle(s.Document.GetElementById(id)).GetComputedValue("background-color"));
    }

    // ---- 5. U+0080..U+009F are name code points (syntax/characters-0080-009F-001) ----

    [Fact]
    public void Characters_0080_009F_001_c1_controls_are_ident_characters()
    {
        const string Name = "\u0081\u0082\u009f";
        DocumentStyles s = CascadeTests.Styles("<style>div p{counter-increment:" + Name + "} div p::before{content:counter(" + Name + ", lower-latin) \". \"}</style>" +
            "<div><p id=p>Item</p></div>");
        string v = s.GetStyle(s.Document.GetElementById("p")).GetPropertyValue("counter-increment");
        Assert.Contains(Name, v, StringComparison.Ordinal);
        Assert.NotEqual("none", v);
    }
}
