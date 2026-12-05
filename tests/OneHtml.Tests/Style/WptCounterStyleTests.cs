using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using RecursiveAI.OneHtml.Css;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Style;

/// <summary>
/// The web-platform-tests files for <c>@counter-style</c> (css/css-counter-styles/counter-style-at-rule) that can be checked at the style level.
/// The syntax files call <c>test_valid_*</c> and <c>test_invalid_*</c> with descriptor values; the replay builds the rule the way the files' support
/// script does and compares what <see cref="DocumentStyles.GetCounterStyleRules"/> reports with what the CSSOM serialization is expected to hold.
/// Files that need counter evaluation, list rendering or script are listed in <c>testdata/wpt/counter-styles/expectations.txt</c> with the reason.
/// </summary>
public class WptCounterStyleTests
{
    private static readonly string Root = Path.Combine(TestPaths.TestData, "wpt", "counter-styles", "css", "css-counter-styles");

    private static string CounterDir => Path.Combine(Root, "counter-style-at-rule");

    // File -> the descriptors (or "name") the file's test_valid_* and test_invalid_* functions exercise.
    private static readonly Dictionary<string, string[]> SyntaxFiles = new(StringComparer.Ordinal)
    {
        ["name-syntax.html"] = ["name"],
        ["system-syntax.html"] = ["system"],
        ["negative-syntax.html"] = ["negative"],
        ["prefix-suffix-syntax.html"] = ["prefix", "suffix"],
        ["range-syntax.html"] = ["range"],
        ["pad-syntax.html"] = ["pad"],
        ["symbols-syntax.html"] = ["symbols"],
        ["additive-symbols-syntax.html"] = ["additive-symbols"],
        ["speak-as-syntax.html"] = ["speak-as"],
        ["fallback.html"] = ["fallback"],
    };

    private static readonly Regex Call = new(@"^\s*test_(valid|invalid)_(\w+)\(\s*(?<a>'(?:[^'\\]|\\.)*'|""(?:[^""\\]|\\.)*"")\s*(?:,\s*(?<b>'(?:[^'\\]|\\.)*'|""(?:[^""\\]|\\.)*""))?\s*\)\s*;?\s*(//.*)?$", RegexOptions.CultureInvariant);

    private static string Js(string literal) => Regex.Replace(literal[1..^1], @"\\(.)", "$1", RegexOptions.CultureInvariant);

    private static DocumentStyles Styles(string css, out Document doc)
    {
        doc = Document.Parse(Encoding.UTF8.GetBytes("<!doctype html><style>" + css + "</style><p id=p>"));
        return DocumentStyles.Create(doc);
    }

    // The support script's test_counter_style_descriptor: the descriptor under test plus what the rule needs to define a counter style.
    private static string RuleFor(string descriptor, string value)
    {
        var d = new List<string> { $"{descriptor}: {value}" };
        if (descriptor == "system")
        {
            if (value == "additive")
            {
                d.Add("additive-symbols: 1 \"I\"");
            }
            else if (!value.StartsWith("extends", StringComparison.Ordinal))
            {
                d.Add("symbols: \"X\" \"Y\"");
            }
        }
        else if (descriptor == "symbols")
        {
            d.Add("system: symbolic");
        }
        else if (descriptor == "additive-symbols")
        {
            d.Add("system: additive");
        }
        else
        {
            d.Add("system: symbolic");
            d.Add("symbols: \"X\" \"Y\"");
        }

        return "@counter-style foo { " + string.Join(';', d) + " }";
    }

    [Fact]
    public void Descriptor_and_name_syntax_files_pass()
    {
        int run = 0;
        var failures = new List<string>();
        foreach ((string file, string[] targets) in SyntaxFiles)
        {
            foreach (string line in File.ReadAllLines(Path.Combine(CounterDir, file)))
            {
                Match m = Call.Match(line);
                if (!m.Success)
                {
                    continue;
                }

                bool valid = m.Groups[1].Value == "valid";
                string value = Js(m.Groups["a"].Value);
                string? expected = valid ? (m.Groups["b"].Success ? Js(m.Groups["b"].Value) : value) : null;
                foreach (string descriptor in targets)
                {
                    run++;
                    string? problem = Check(descriptor, value, expected);
                    if (problem is not null)
                    {
                        failures.Add($"{file}: {descriptor}: {value} -> {problem}");
                    }
                }
            }
        }

        Assert.True(run > 100, "too few cases replayed: " + run);
        Assert.True(failures.Count == 0, run + " cases; failures:\n" + string.Join("\n", failures));
    }

    private static string? Check(string descriptor, string value, string? expected)
    {
        if (descriptor == "name")
        {
            DocumentStyles st = Styles($"@counter-style {value} {{ system: symbolic; symbols: 'X' 'Y'; }}", out _);
            IReadOnlyList<CounterStyleRule> rules = st.GetCounterStyleRules();
            if (expected is null)
            {
                return rules.Count == 0 ? null : "accepted";
            }

            return rules.Count == 1 && rules[0].Name == value ? null : "refused";
        }

        DocumentStyles s = Styles(RuleFor(descriptor, value), out _);
        CounterStyleRule? rule = s.FindCounterStyleRule("foo");
        if (rule is null)
        {
            return expected is null ? null : "rule dropped";
        }

        CounterStyleDescriptor? d = rule.GetDescriptor(descriptor);
        if (expected is null)
        {
            return d is null ? null : "accepted as " + d.Value;
        }

        return d is not null && d.Value == expected ? null : "got " + (d?.Value ?? "nothing") + ", expected " + expected;
    }

    private static string Symbols(CounterStyleRule? r) => r?.GetDescriptor("symbols")?.Value ?? "(none)";

    [Fact]
    public void Names_are_case_sensitive_and_a_rule_matches_only_its_own_spelling()
    {
        // name-case-sensitivity.html: the predefined names match ASCII case-insensitively, author names do not.
        DocumentStyles st = Styles("@counter-style custom-style { system: cyclic; symbols: \\2023; } @counter-style decimal-leading-zero { system: extends decimal; pad: 3 '0'; }", out _);
        Assert.NotNull(st.FindCounterStyleRule("custom-style"));
        Assert.Null(st.FindCounterStyleRule("Custom-Style"));
        Assert.NotNull(st.FindCounterStyleRule("decimal-leading-zero"));
        Assert.Null(st.FindCounterStyleRule("Decimal-Leading-Zero"));
    }

    [Fact]
    public void Builtin_names_that_cannot_be_redefined_are_dropped_and_the_others_take_part()
    {
        // redefine-builtin.html
        DocumentStyles st = Styles("@counter-style none{system:extends lower-roman} @counter-style decimal{system:extends upper-roman} @counter-style disc{system:extends decimal} @counter-style hebrew{system:extends cjk-decimal}", out _);
        Assert.Equal(["hebrew"], st.GetCounterStyleRules().Select(r => r.Name).ToArray());
        Assert.Equal("extends cjk-decimal", st.FindCounterStyleRule("hebrew")!.GetDescriptor("system")!.Value);
    }

    [Fact]
    public void Descriptors_with_math_functions_are_kept_as_written()
    {
        // descriptor-calc.html: the integers may be calc() expressions; they are not evaluated here.
        DocumentStyles st = Styles(
            "@counter-style a { system: extends upper-roman; range: calc(2 - sign(100em - 1px)) calc(5 + sign(100em - 1px)); pad: calc(3 + sign(100em - 1px)) '*'; }" +
            "@counter-style b { system: fixed calc(1 + sign(100em - 1px)); symbols: g h; }" +
            "@counter-style c { system: additive; additive-symbols: calc(2 + sign(100em - 1px)) c, 2 b, 1 a; }", out _);
        Assert.Equal(3, st.GetCounterStyleRules().Count);
        Assert.Equal("calc(2 - sign(100em - 1px)) calc(5 + sign(100em - 1px))", st.FindCounterStyleRule("a")!.GetDescriptor("range")!.Value);
        Assert.Equal("fixed calc(1 + sign(100em - 1px))", st.FindCounterStyleRule("b")!.GetDescriptor("system")!.Value);
        Assert.Equal("calc(2 + sign(100em - 1px)) c, 2 b, 1 a", st.FindCounterStyleRule("c")!.GetDescriptor("additive-symbols")!.Value);
    }

    [Fact]
    public void Rules_that_define_no_counter_style_do_not_take_part()
    {
        // system-extends-invalid.html, system-*-invalid.html: the rule is valid but defines nothing.
        DocumentStyles st = Styles(
            "@counter-style a { system: extends decimal; symbols: x y; } @counter-style b { system: numeric; symbols: x; } @counter-style c { system: additive; symbols: x y; }" +
            "@counter-style d { system: cyclic; } @counter-style e { system: alphabetic; symbols: x; } @counter-style f { system: cyclic; symbols: x; }", out _);
        Assert.Equal(["f"], st.GetCounterStyleRules().Select(r => r.Name).ToArray());
    }

    [Fact]
    public void Tree_scoped_names_follow_the_shadow_dom_files()
    {
        // access-from-shadow-dom, override-in-shadow-dom, fallbacks-in-shadow-dom and shadow-dom-part.
        Document doc = Document.Parse(Encoding.UTF8.GetBytes("""
            <!doctype html><style>
            @counter-style foo { system: cyclic; symbols: A B C; }
            @counter-style bar { system: fixed 4; symbols: D E F; fallback: foo; }
            </style>
            <div id=host1><template shadowrootmode=open><style>@counter-style foo { system: cyclic; symbols: X Y Z; } @counter-style baz { system: fixed 4; symbols: G H I; fallback: foo; }</style><ol id=o1></ol></template></div>
            <div id=host2><template shadowrootmode=open><ol id=o2></ol></template></div>
            """));
        DocumentStyles st = DocumentStyles.Create(doc);
        Node s1 = doc.GetElementById("host1").ShadowRoot.GetElementById("o1");
        Node s2 = doc.GetElementById("host2").ShadowRoot.GetElementById("o2");

        Assert.Equal("A B C", Symbols(st.FindCounterStyleRule("foo")));
        Assert.Equal("A B C", Symbols(st.FindCounterStyleRule("foo", doc.GetElementById("host1")))); // the host is in the document tree
        Assert.Equal("X Y Z", Symbols(st.FindCounterStyleRule("foo", s1)));
        Assert.Equal("A B C", Symbols(st.FindCounterStyleRule("foo", s2))); // access from a shadow tree with no rule of its own
        Assert.Equal("D E F", Symbols(st.FindCounterStyleRule("bar", s1)));
        Assert.Null(st.FindCounterStyleRule("baz"));
        Assert.Equal("G H I", Symbols(st.FindCounterStyleRule("baz", s1)));

        // The list for a tree: its own rules replace the same names from outside, listed in cascade order.
        Assert.Equal(["bar", "foo", "baz"], st.GetCounterStyleRules(s1).Select(r => r.Name).ToArray());
        Assert.Equal(["foo", "bar"], st.GetCounterStyleRules().Select(r => r.Name).ToArray());
        Assert.Equal("X Y Z", Symbols(st.GetCounterStyleRules(s1).Single(r => r.Name == "foo")));
        Assert.True(st.GetCounterStyleRules(s1).Single(r => r.Name == "foo").IsInShadowTree);
        Assert.False(st.GetCounterStyleRules()[0].IsInShadowTree);
    }

    [Fact]
    public void Conditional_and_layer_blocks_follow_the_cascade_and_the_last_rule_replaces_the_earlier_entirely()
    {
        const string css = """
            @counter-style a { system: cyclic; symbols: one; prefix: 'p'; suffix: 's'; }
            @counter-style a { system: cyclic; symbols: two; }
            @media (min-width: 5000px) { @counter-style m { system: cyclic; symbols: x; } }
            @media screen { @counter-style n { system: cyclic; symbols: x; } }
            @supports (display: grid) { @counter-style g { system: cyclic; symbols: x; } }
            @supports (nonsense: 1) { @counter-style h { system: cyclic; symbols: x; } }
            @layer base { @counter-style l { system: cyclic; symbols: base; } }
            @counter-style l { system: cyclic; symbols: unlayered; }
            @layer late { @counter-style l { system: cyclic; symbols: late; } }
            """;
        DocumentStyles st = Styles(css, out _);
        Assert.Equal(["a", "n", "g", "l"], st.GetCounterStyleRules().Select(r => r.Name).ToArray());
        CounterStyleRule a = st.FindCounterStyleRule("a")!;
        Assert.Equal("two", Symbols(a));
        Assert.Null(a.GetDescriptor("prefix"));
        Assert.Equal("unlayered", Symbols(st.FindCounterStyleRule("l")));
        Assert.Equal("", st.FindCounterStyleRule("l")!.LayerPath);

        // A viewport that matches the media query brings the rule in.
        DocumentStyles wide = st.WithContext(StyleContext.Default with { Media = StyleContext.Default.Media with { Width = 6000 } });
        Assert.Contains("m", wide.GetCounterStyleRules().Select(r => r.Name));
    }

    [Fact]
    public void Invalid_descriptors_are_dropped_without_dropping_the_rule_and_the_last_valid_value_wins()
    {
        DocumentStyles st = Styles("@counter-style a { system: cyclic; symbols: one two; prefix: 'a'; prefix: 1 2; prefix: 'b'; frobnicate: 3; suffix: 'x' !important; suffix: initial; range: 5 1; }", out _);
        CounterStyleRule r = st.FindCounterStyleRule("a")!;
        Assert.Equal(["system", "prefix", "symbols"], r.Descriptors.Select(d => d.Name).ToArray());
        Assert.Equal("\"b\"", r.GetDescriptor("prefix")!.Value);
        Assert.Equal("one two", r.GetDescriptor("symbols")!.Components.ToString()!.Trim());
    }

    [Fact]
    public void A_rule_nested_in_a_style_rule_is_ignored_and_the_limit_on_rules_is_honoured()
    {
        DocumentStyles st = Styles("div { @counter-style a { system: cyclic; symbols: x; } }", out _);
        Assert.Empty(st.GetCounterStyleRules());
        DocumentStyles limited = DocumentStyles.Create(Document.Parse("<style>" + string.Concat(Enumerable.Range(0, 50).Select(i => $"@counter-style c{i} {{ system: cyclic; symbols: x; }}")) + "</style>"), null, new StyleSourceOptions { MaxRules = 10 });
        Assert.True(limited.GetCounterStyleRules().Count <= 10);
    }

    [Fact]
    public void Hostile_descriptor_text_never_throws_and_only_yields_listed_descriptor_names()
    {
        string[] names = ["system", "negative", "prefix", "suffix", "range", "pad", "fallback", "symbols", "additive-symbols", "speak-as", "bogus"];
        string[] pieces = ["cyclic", "extends", "fixed", "infinite", "auto", "1", "-3", "0", "99999999999999999999", "\"x\"", "'", "(", ")", "calc(", "url(", "url(a)", "linear-gradient(red,blue)", ",", " ", "!important", "foo", "none", "\\", "{", "}", "[", "]", ";", "inherit", "1.5", "x", "default", "/*", "*/"];
        var r = new Random(97);
        int rules = 0;
        for (int i = 0; i < 4000; i++)
        {
            var sb = new StringBuilder("@counter-style c").Append(i % 7).Append(" {");
            for (int d = r.Next(1, 5); d > 0; d--)
            {
                sb.Append(names[r.Next(names.Length)]).Append(':');
                for (int k = r.Next(0, 8); k > 0; k--)
                {
                    sb.Append(pieces[r.Next(pieces.Length)]).Append(' ');
                }

                sb.Append(';');
            }

            sb.Append('}');
            DocumentStyles st = Styles(sb.ToString(), out _);
            foreach (CounterStyleRule rule in st.GetCounterStyleRules())
            {
                rules++;
                foreach (CounterStyleDescriptor d in rule.Descriptors)
                {
                    Assert.Contains(d.Name, names);
                    Assert.NotEqual("bogus", d.Name);
                    Assert.False(string.IsNullOrEmpty(d.Value));
                }
            }
        }

        Assert.True(rules > 30, "the generator should produce some rules that define counter styles: " + rules);
    }

    [Fact]
    public void Live_styles_report_the_same_rules()
    {
        DocumentStyles st = Styles("@counter-style a { system: cyclic; symbols: x; }", out _);
        LiveDocumentStyles live = LiveDocumentStyles.Create(st);
        Assert.Equal("a", live.GetCounterStyleRules().Single().Name);
        Assert.NotNull(live.FindCounterStyleRule("a"));
    }

    [Fact]
    public void Every_vendored_file_is_replayed_or_listed_with_a_reason()
    {
        string dir = Path.Combine(TestPaths.TestData, "wpt", "counter-styles");
        var listed = File.ReadAllLines(Path.Combine(dir, "expectations.txt")).Where(l => l.Length > 0 && l[0] != '#').Select(l => l.Split('\t')).ToDictionary(f => f[0], f => f[1], StringComparer.Ordinal);
        var covered = new HashSet<string>(SyntaxFiles.Keys.Select(k => "css/css-counter-styles/counter-style-at-rule/" + k), StringComparer.Ordinal)
        {
            "css/css-counter-styles/counter-style-at-rule/support/counter-style-testcommon.js",
            "css/css-counter-styles/counter-style-at-rule/name-case-sensitivity.html",
            "css/css-counter-styles/counter-style-at-rule/redefine-builtin.html",
            "css/css-counter-styles/counter-style-at-rule/descriptor-calc.html",
            "css/css-counter-styles/counter-style-at-rule/access-from-shadow-dom.html",
            "css/css-counter-styles/counter-style-at-rule/override-in-shadow-dom.html",
            "css/css-counter-styles/counter-style-at-rule/shadow-dom-part.html",
            "css/css-counter-styles/counter-style-at-rule/fallbacks-in-shadow-dom.html",
            "css/css-counter-styles/counter-style-at-rule/system-extends-invalid.html",
            "css/css-pseudo/file-selector-button-inherit.html",
            "css/css-pseudo/file-selector-button-after-part.html",
        };
        var problems = new List<string>();
        foreach (string file in Directory.EnumerateFiles(Path.Combine(dir, "css"), "*", SearchOption.AllDirectories).Select(f => Path.GetRelativePath(dir, f).Replace('\\', '/')))
        {
            bool isRef = file.EndsWith("-ref.html", StringComparison.Ordinal) || file.EndsWith("-notref.html", StringComparison.Ordinal);
            if (!covered.Contains(file) && !listed.ContainsKey(file) && !isRef)
            {
                problems.Add("neither replayed nor listed: " + file);
            }
        }

        foreach (string key in listed.Keys)
        {
            if (!File.Exists(Path.Combine(dir, key)))
            {
                problems.Add("listed but missing: " + key);
            }
        }

        Assert.True(problems.Count == 0, string.Join("\n", problems));
    }
}
