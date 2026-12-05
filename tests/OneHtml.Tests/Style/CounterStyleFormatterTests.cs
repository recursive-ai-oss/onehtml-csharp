using System;
using System.Text;
using RecursiveAI.OneHtml.Css;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Style;

/// <summary>
/// Counter styles evaluated (CSS Counter Styles 3 sections 2.2 and 3): each system, the descriptors around it, fallbacks and cycles, extends,
/// tree scoping, and the checks of the web-platform-tests files for <c>@counter-style</c> that do not need rendering (the expected text is the one
/// their reference pages show).
/// </summary>
public class CounterStyleFormatterTests
{
    private static Document Page(string css, string body = "<p id=p>") => Document.Parse(Encoding.UTF8.GetBytes("<!doctype html><meta charset=utf-8><style>" + css + "</style>" + body));

    private static CounterStyleFormatter Formatter(string css, out Document doc, string body = "<p id=p>")
    {
        doc = Page(css, body);
        return CounterStyleFormatter.Create(DocumentStyles.Create(doc));
    }

    private static string[] Run(CounterStyleFormatter f, string style, params long[] values)
    {
        var r = new string[values.Length];
        for (int i = 0; i < values.Length; i++)
        {
            r[i] = f.Format(style, values[i]);
        }

        return r;
    }

    [Fact]
    public void Predefined_styles_format_as_the_library_always_did()
    {
        CounterStyleFormatter f = CounterStyleFormatter.Predefined;
        Assert.Equal(["-5", "0", "42"], Run(f, "decimal", -5, 0, 42));
        Assert.Equal(["05", "-05", "12", "123", "00"], Run(f, "decimal-leading-zero", 5, -5, 12, 123, 0));
        Assert.Equal(["iv", "mmmcmxcix", "4000", "0", "-3"], Run(f, "lower-roman", 4, 3999, 4000, 0, -3));
        Assert.Equal(["MCMXCIV"], Run(f, "upper-roman", 1994));
        Assert.Equal(["a", "z", "aa", "az", "ba", "0", "-1"], Run(f, "lower-alpha", 1, 26, 27, 52, 53, 0, -1));
        Assert.Equal(["C"], Run(f, "upper-latin", 3));
        Assert.Equal(["c"], Run(f, "lower-latin", 3));
        Assert.Equal(["\u2022", "\u25E6", "\u25AA"], [f.Format("disc", 7), f.Format("circle", 7), f.Format("square", 7)]);
        Assert.Equal(string.Empty, f.Format("none", 3));
        Assert.Equal("5", f.Format("no-such-style", 5));
        Assert.Equal("iv", f.Format("Lower-ROMAN", 4));
        Assert.Equal("-9223372036854775808", f.Format("decimal", long.MinValue));
    }

    [Fact]
    public void A_marker_adds_the_prefix_and_suffix_of_the_style()
    {
        CounterStyleFormatter f = CounterStyleFormatter.Predefined;
        Assert.Equal("3. ", f.FormatMarker("decimal", 3));
        Assert.Equal("\u2022 ", f.FormatMarker("disc", 1));
        Assert.Equal("iv. ", f.FormatMarker("lower-roman", 4));
        Assert.Equal(string.Empty, f.FormatMarker("none", 4));
        Assert.Equal("7. ", f.FormatMarker("no-such-style", 7));
    }

    private const string Systems = """
        @counter-style tri { system: cyclic; symbols: '‣'; suffix: ' ' }
        @counter-style ab { system: cyclic; symbols: A B }
        @counter-style box { system: fixed; symbols: '◰' '◳' '◲' '◱'; suffix: ': ' }
        @counter-style box3 { system: fixed 3; symbols: p q }
        @counter-style foot { system: symbolic; symbols: '*' '⁑' '†' '‡' }
        @counter-style go { system: alphabetic; symbols: a b }
        @counter-style trin { system: numeric; symbols: '0' '1' '2' }
        @counter-style dice { system: additive; additive-symbols: 6 '⚅', 5 '⚄', 4 '⚃', 3 '⚂', 2 '⚁', 1 '⚀'; suffix: ' ' }
        @counter-style z { system: additive; additive-symbols: 2 b, 1 a, 0 z }
        @counter-style odd { system: additive; additive-symbols: 3 a, 2 b }
        @counter-style img { system: cyclic; symbols: url(x.png) }
        """;

    [Fact]
    public void Each_system_builds_its_representation()
    {
        CounterStyleFormatter f = Formatter(Systems, out _);
        Assert.Equal(["‣", "‣", "‣", "‣"], Run(f, "tri", -1, 0, 1, 5));
        Assert.Equal(["A", "B", "A", "B", "A", "B"], Run(f, "ab", 1, 2, 3, 0, -1, -2));
        Assert.Equal(["◰", "◳", "◲", "◱", "5", "0", "-1"], Run(f, "box", 1, 2, 3, 4, 5, 0, -1));
        Assert.Equal(["2", "p", "q", "5"], Run(f, "box3", 2, 3, 4, 5));
        Assert.Equal(["*", "⁑", "†", "‡", "**", "⁑⁑", "‡‡", "0", "-1"], Run(f, "foot", 1, 2, 3, 4, 5, 6, 8, 0, -1));
        Assert.Equal(["a", "b", "aa", "ab", "ba", "bb", "aaa", "0"], Run(f, "go", 1, 2, 3, 4, 5, 6, 7, 0));
        Assert.Equal(["0", "1", "2", "10", "11", "20", "-11"], Run(f, "trin", 0, 1, 2, 3, 4, 6, -4));
        Assert.Equal(["⚀", "⚁", "⚅", "⚅⚄", "⚅⚅", "⚅⚅⚀", "0", "-2"], Run(f, "dice", 1, 2, 6, 11, 12, 13, 0, -2));
        Assert.Equal(["z", "ba"], Run(f, "z", 0, 3));
        Assert.Equal(["a", "4", "ab"], [f.Format("odd", 3), f.Format("odd", 4), f.Format("odd", 5)]);
        Assert.Equal(string.Empty, f.Format("img", 1));
    }

    [Fact]
    public void Markers_use_the_suffix_of_the_style_and_a_fallback_does_not_change_it()
    {
        CounterStyleFormatter f = Formatter(Systems, out _);
        Assert.Equal("◳: ", f.FormatMarker("box", 2));
        Assert.Equal("5: ", f.FormatMarker("box", 5));
        Assert.Equal("‣ ", f.FormatMarker("tri", 9));
    }

    private const string Descriptors = """
        @counter-style paren { system: extends decimal; negative: '(' ')' }
        @counter-style cyc { system: cyclic; symbols: x y; negative: 'N' }
        @counter-style pre { system: extends decimal; prefix: '['; suffix: '] ' }
        @counter-style pad3 { system: extends decimal; pad: 3 '0' }
        @counter-style bin { system: numeric; symbols: '0' '1'; pad: 6 '*' }
        @counter-style rng { system: extends decimal; range: 2 4, 10 infinite; fallback: fb }
        @counter-style fb { system: extends lower-roman; suffix: ')' }
        @counter-style wide { system: symbolic; symbols: A B; range: infinite infinite }
        """;

    [Fact]
    public void Negative_pad_range_and_fallback_follow_the_algorithm_of_section_2_2()
    {
        CounterStyleFormatter f = Formatter(Descriptors, out _);
        Assert.Equal(["(2)", "3"], [f.Format("paren", -2), f.Format("paren", 3)]);
        Assert.Equal(["x", "y"], [f.Format("cyc", -1), f.Format("cyc", -2)]);
        Assert.Equal(["[3] ", "[-3] "], [f.FormatMarker("pre", 3), f.FormatMarker("pre", -3)]);
        Assert.Equal(["001", "020", "300", "4000", "-05"], Run(f, "pad3", 1, 20, 300, 4000, -5));
        Assert.Equal(["***101"], Run(f, "bin", 5));
        // Outside 2-4 and 10-infinite the fallback, lower-roman with its own range, makes the text; the marker keeps the first style's suffix.
        Assert.Equal(["i", "2", "4", "v", "ix", "10", "1000000", "0"], Run(f, "rng", 1, 2, 4, 5, 9, 10, 1000000, 0));
        Assert.Equal("v. ", f.FormatMarker("rng", 5));
        // A symbolic style over all integers uses its negative sign on the absolute value.
        Assert.Equal(["-A", "A", "B"], [f.Format("wide", -1), f.Format("wide", 1), f.Format("wide", 2)]);
        Assert.Equal("0", f.Format("wide", 0));
    }

    [Fact]
    public void Fallback_loops_and_unknown_fallbacks_end_in_decimal()
    {
        CounterStyleFormatter f = Formatter("""
            @counter-style a { system: cyclic; symbols: A; range: 1 1; fallback: b }
            @counter-style b { system: cyclic; symbols: B; range: 2 2; fallback: a }
            @counter-style u { system: cyclic; symbols: U; range: 1 1; fallback: nosuch }
            @counter-style s { system: cyclic; symbols: S; range: 1 1; fallback: s }
            """, out _);
        Assert.Equal(["A", "B", "3"], Run(f, "a", 1, 2, 3));
        Assert.Equal(["U", "2"], Run(f, "u", 1, 2));
        Assert.Equal(["S", "2"], Run(f, "s", 1, 2));
    }

    [Fact]
    public void Extends_takes_what_it_does_not_say_from_the_extended_style()
    {
        CounterStyleFormatter f = Formatter("""
            @counter-style er { system: extends upper-roman }
            @counter-style ef { system: extends box3; suffix: '!' }
            @counter-style e2 { system: extends ab; range: 1 2 }
            @counter-style box3 { system: fixed 3; symbols: p q }
            @counter-style ab { system: cyclic; symbols: A B }
            @counter-style chain { system: extends er; prefix: '<' }
            """, out _);
        Assert.Equal(["IV", "4000"], [f.Format("er", 4), f.Format("er", 4000)]);
        Assert.Equal(["p", "q", "5"], [f.Format("ef", 3), f.Format("ef", 4), f.Format("ef", 5)]);
        Assert.Equal("p!", f.FormatMarker("ef", 3));
        Assert.Equal(["A", "B", "3"], Run(f, "e2", 1, 2, 3));
        Assert.Equal("<XII. ", f.FormatMarker("chain", 12));
    }

    [Fact]
    public void Styles_that_extend_each_other_in_a_cycle_extend_decimal_as_in_the_reference_page()
    {
        // WPT css-counter-styles/counter-style-at-rule/system-extends-invalid.html and its reference: a1b, 2b, c3., d4., e5., then decimal markers.
        CounterStyleFormatter f = Formatter("""
            @counter-style a { system: extends b; prefix: a }
            @counter-style b { system: extends c; suffix: b }
            @counter-style c { system: extends b; pad: 2 c }
            @counter-style d { system: extends d; prefix: d }
            @counter-style e { system: extends unknown; prefix: e }
            @counter-style f { system: extends decimal; symbols: a }
            @counter-style g { system: extends decimal; additive-symbols: 1 a }
            """, out _);
        Assert.Equal("a1b", f.FormatMarker("a", 1));
        Assert.Equal("2b", f.FormatMarker("b", 2));
        Assert.Equal("c3. ", f.FormatMarker("c", 3));
        Assert.Equal("d4. ", f.FormatMarker("d", 4));
        Assert.Equal("e5. ", f.FormatMarker("e", 5));
        Assert.Equal("6. ", f.FormatMarker("f", 6));
        Assert.Equal("7. ", f.FormatMarker("g", 7));
    }

    [Fact]
    public void A_rule_may_redefine_a_predefined_name_except_the_ones_the_specification_protects()
    {
        // WPT redefine-builtin.html: decimal, disc, circle, square and none cannot be redefined.
        CounterStyleFormatter f = Formatter("""
            @counter-style none { system: extends lower-roman }
            @counter-style decimal { system: extends upper-roman }
            @counter-style disc { system: extends decimal }
            @counter-style lower-roman { system: cyclic; symbols: X }
            """, out _);
        Assert.Equal(string.Empty, f.Format("none", 3));
        Assert.Equal("4", f.Format("decimal", 4));
        Assert.Equal("\u2022", f.Format("disc", 4));
        Assert.Equal("X", f.Format("lower-roman", 4));
        Assert.Equal("X", f.Format("lower-roman", 400));
    }

    [Fact]
    public void Counter_style_names_are_case_sensitive_and_predefined_names_are_not()
    {
        CounterStyleFormatter f = Formatter("@counter-style Foo { system: cyclic; symbols: F }", out _);
        Assert.Equal("F", f.Format("Foo", 1));
        Assert.Equal("1", f.Format("foo", 1));
        Assert.Equal("1", f.Format("FOO", 1));
        Assert.Equal("iii", f.Format("LOWER-ROMAN", 3));
    }

    [Fact]
    public void Math_functions_in_descriptors_are_evaluated_as_in_descriptor_calc()
    {
        // WPT descriptor-calc.html: 100em - 1px is positive, so sign() is 1.
        CounterStyleFormatter f = Formatter("""
            @counter-style a { system: extends upper-roman; range: calc(2 - sign(100em - 1px)) calc(5 + sign(100em - 1px)); pad: calc(3 + sign(100em - 1px)) '*' }
            @counter-style b { system: fixed calc(1 + sign(100em - 1px)); symbols: g h }
            @counter-style c { system: additive; additive-symbols: calc(2 + sign(100em - 1px)) c, 2 b, 1 a }
            """, out _);
        Assert.Equal(["0", "***I", "**II", "*III", "**IV", "***V", "**VI", "7"], Run(f, "a", 0, 1, 2, 3, 4, 5, 6, 7));
        Assert.Equal(["1", "g", "h", "4"], Run(f, "b", 1, 2, 3, 4));
        Assert.Equal(["a", "b", "c", "ca", "cb", "cc", "cca"], Run(f, "c", 1, 2, 3, 4, 5, 6, 7));
    }

    [Fact]
    public void Counter_styles_are_tree_scoped_and_a_rule_resolves_its_own_names_in_its_own_tree()
    {
        // WPT access-from-shadow-dom.html, override-in-shadow-dom.html and fallbacks-in-shadow-dom.html.
        const string Doc = "<style>@counter-style foo { system: cyclic; symbols: A B C } @counter-style bar { system: fixed 4; symbols: D E F; fallback: foo }"
            + " @counter-style only { system: fixed; symbols: P Q R }</style>"
            + "<div id=host><template shadowrootmode=open><style>@counter-style foo { system: cyclic; symbols: X Y Z } @counter-style baz { system: fixed 4; symbols: G H I; fallback: foo }</style><p id=in></p></template></div>";
        Document doc = Document.Parse(Encoding.UTF8.GetBytes("<!doctype html><meta charset=utf-8>" + Doc));
        CounterStyleFormatter f = CounterStyleFormatter.Create(DocumentStyles.Create(doc));
        Node inner = doc.GetElementById("host").ShadowRoot.GetElementById("in");

        // A style defined in the document is reachable from the shadow tree.
        Assert.Equal(["P", "Q", "R"], [f.Format("only", 1, inner), f.Format("only", 2, inner), f.Format("only", 3, inner)]);
        // The shadow tree's own foo wins inside it and does not leak out.
        Assert.Equal(["X.", "Y.", "Z."], Array.ConvertAll(new long[] { 1, 2, 3 }, v => f.FormatMarker("foo", v, inner).TrimEnd()));
        Assert.Equal(["A.", "B.", "C."], Array.ConvertAll(new long[] { 1, 2, 3 }, v => f.FormatMarker("foo", v).TrimEnd()));
        // bar is the document's, used from the shadow tree: its fallback foo is the document's foo.
        Assert.Equal(["A", "B", "C"], [f.Format("bar", 1, inner), f.Format("bar", 2, inner), f.Format("bar", 3, inner)]);
        // baz is the shadow tree's: its fallback foo is the shadow tree's foo.
        Assert.Equal(["X", "Y", "Z"], [f.Format("baz", 1, inner), f.Format("baz", 2, inner), f.Format("baz", 3, inner)]);
        // baz is unknown in the document tree.
        Assert.Equal("1", f.Format("baz", 1));
    }

    [Fact]
    public void Live_styles_give_the_same_text()
    {
        Document doc = Page("@counter-style foo { system: cyclic; symbols: A B }");
        LiveDocumentStyles live = LiveDocumentStyles.Create(DocumentStyles.Create(doc));
        CounterStyleFormatter f = CounterStyleFormatter.Create(live);
        Assert.Equal(["A", "B", "A"], Run(f, "foo", 1, 2, 3));
    }

    [Fact]
    public void Hostile_values_are_bounded_and_fall_back()
    {
        CounterStyleFormatter f = Formatter("""
            @counter-style sym { system: symbolic; symbols: x }
            @counter-style add { system: additive; additive-symbols: 1 x }
            @counter-style big { system: extends decimal; pad: 2000000000 '0' }
            @counter-style alp { system: alphabetic; symbols: a b }
            @counter-style empty { system: symbolic; symbols: '' }
            """, out _);
        Assert.Equal("1000000000000", f.Format("sym", 1_000_000_000_000));
        Assert.Equal("x", f.Format("sym", 1));
        Assert.Equal("9000000000000000000", f.Format("add", 9_000_000_000_000_000_000));
        Assert.Equal("5", f.Format("big", 5));
        Assert.Equal(string.Empty, f.Format("empty", 1_000_000_000_000_000));
        string alpha = f.Format("alp", long.MaxValue);
        Assert.True(alpha.Length is > 50 and < 70, alpha.Length.ToString());
        Assert.Equal("-9223372036854775808", f.Format("alp", long.MinValue));
    }
}
