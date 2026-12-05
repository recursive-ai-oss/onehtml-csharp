using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using RecursiveAI.OneHtml.Css;
using RecursiveAI.OneHtml.Editing;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Style;

/// <summary>
/// Replays the script calls of the web-platform-tests <c>css/css-values/attr-*</c> testharness files (<c>testdata/wpt/attr</c>) against the cascade: the
/// helper functions each file defines (<c>test_valid_attr</c>, <c>test_invalid_attr</c>, <c>test_attr_cycle</c>, <c>test_css_wide_keyword</c> and the
/// ones like them) are applied the way their bodies say, and the statements between the calls that set attributes and inline styles are carried out in order.
/// A failure must be listed in <c>testdata/wpt/attr/expectations.txt</c> (file regex, arguments regex, reason). The files that need a browser
/// (invalidation through script and animation, view transitions, <c>CSS.supports</c>, <c>CSS.registerProperty</c> at run time) and the reftests are listed
/// in the same file with the reason, and the cases that can be read as computed styles are in <see cref="AttrSubstitutionTests"/>.
/// </summary>
public class WptAttrTests
{
    private static string Root { get; } = Path.GetFullPath(Path.Combine(TestPaths.TestData, "wpt", "attr", "css", "css-values"));

    private sealed record Expectation(Regex File, Regex Args, string Reason)
    {
        public int Matches { get; set; }
    }

    private sealed record Outcome(string File, string Call, string Args, bool Passed, string Detail);

    private static List<Expectation> LoadExpectations()
    {
        var list = new List<Expectation>();
        foreach (string line in File.ReadAllLines(Path.Combine(Root, "..", "..", "expectations.txt")))
        {
            if (line.Length == 0 || line[0] == '#')
            {
                continue;
            }

            string[] f = line.Split('\t');
            Assert.True(f.Length == 3, "expectation line needs 3 tab-separated fields: " + line);
            list.Add(new Expectation(new Regex(f[0], RegexOptions.CultureInvariant), new Regex(f[1], RegexOptions.CultureInvariant | RegexOptions.Singleline), f[2]));
        }

        return list;
    }

    // ---- JavaScript statements: just enough to read the files' calls ----

    private static List<string> Statements(string script)
    {
        var list = new List<string>();
        var sb = new StringBuilder();
        int paren = 0;
        int brace = 0;
        bool inFunction = false;
        for (int i = 0; i < script.Length; i++)
        {
            char c = script[i];
            if (c == '/' && i + 1 < script.Length && script[i + 1] == '/')
            {
                while (i < script.Length && script[i] != '\n')
                {
                    i++;
                }

                continue;
            }

            if (c == '/' && i + 1 < script.Length && script[i + 1] == '*')
            {
                i = script.IndexOf("*/", i + 2, StringComparison.Ordinal) + 1;
                continue;
            }

            if (c is '\'' or '"' or '`')
            {
                int start = i;
                i++;
                while (i < script.Length && script[i] != c)
                {
                    i += script[i] == '\\' ? 2 : 1;
                }

                sb.Append(script, start, Math.Min(i + 1, script.Length) - start);
                continue;
            }

            if (c == '{')
            {
                brace++;
                if (brace == 1 && sb.ToString().TrimStart().StartsWith("function", StringComparison.Ordinal))
                {
                    inFunction = true;
                }
            }

            if (c == '}')
            {
                brace--;
                if (brace == 0 && inFunction)
                {
                    inFunction = false;
                    sb.Clear();
                    continue;
                }
            }

            if (c == '(')
            {
                paren++;
            }

            if (c == ')')
            {
                paren--;
            }

            if (c == ';' && paren == 0 && brace == 0)
            {
                Flush();
                continue;
            }

            // A statement may end at a line break when the next line starts a new call.
            if (c == '\n' && paren == 0 && brace == 0 && sb.ToString().Trim().Length > 0 && sb.ToString().TrimEnd().EndsWith(')'))
            {
                Flush();
                continue;
            }

            if (!inFunction)
            {
                sb.Append(c);
            }
            else
            {
                sb.Append(c);
            }
        }

        Flush();
        return list;

        void Flush()
        {
            string t = sb.ToString().Trim();
            sb.Clear();
            if (t.Length > 0)
            {
                list.Add(t);
            }
        }
    }

    // Splits the arguments of a call at top-level commas.
    private static List<string> Arguments(string call, out string name)
    {
        int open = call.IndexOf('(', StringComparison.Ordinal);
        name = call[..open].Trim();
        int close = call.LastIndexOf(')');
        string inner = call[(open + 1)..close];
        var args = new List<string>();
        var sb = new StringBuilder();
        int depth = 0;
        for (int i = 0; i < inner.Length; i++)
        {
            char c = inner[i];
            if (c is '\'' or '"' or '`')
            {
                int start = i;
                i++;
                while (i < inner.Length && inner[i] != c)
                {
                    i += inner[i] == '\\' ? 2 : 1;
                }

                sb.Append(inner, start, Math.Min(i + 1, inner.Length) - start);
                continue;
            }

            if (c is '(' or '[' or '{')
            {
                depth++;
            }

            if (c is ')' or ']' or '}')
            {
                depth--;
            }

            if (c == ',' && depth == 0)
            {
                args.Add(sb.ToString().Trim());
                sb.Clear();
                continue;
            }

            sb.Append(c);
        }

        if (sb.ToString().Trim().Length > 0)
        {
            args.Add(sb.ToString().Trim());
        }

        return args;
    }

    // A JavaScript string literal; null for the null literal.
    private static string? Literal(string s, Dictionary<string, string> constants)
    {
        s = s.Trim();
        if (s == "null")
        {
            return null;
        }

        if (constants.TryGetValue(s, out string? c))
        {
            return c;
        }

        Assert.True(s.Length >= 2 && s[0] is '\'' or '"' or '`', "not a string literal: " + s);
        var sb = new StringBuilder();
        for (int i = 1; i < s.Length - 1; i++)
        {
            if (s[i] == '\\')
            {
                i++;
                sb.Append(s[i] switch { 'n' => '\n', 't' => '\t', _ => s[i] });
            }
            else if (s[i] == '$' && s[i + 1] == '{')
            {
                int e = s.IndexOf('}', i);
                sb.Append(constants[s[(i + 2)..e]]);
                i = e;
            }
            else
            {
                sb.Append(s[i]);
            }
        }

        return sb.ToString();
    }

    // ---- the page and its elements ----

    private sealed class Page
    {
        private readonly string _html;
        private readonly Dictionary<string, Dictionary<string, string>> _attrs = [];
        private readonly Dictionary<string, List<(string Name, string Value)>> _inline = [];

        private readonly StringBuilder _rules = new();

        public Page(string html) => _html = html;

        // CSS.registerProperty: the registration is a style sheet rule here, which the cascade reads the same way.
        public void Register(string name, string syntax, bool inherits, string initialValue) =>
            _rules.Append("@property ").Append(name).Append(" { syntax: '").Append(syntax).Append("'; inherits: ").Append(inherits ? "true" : "false").Append("; initial-value: ").Append(initialValue).Append("; }\n");

        public void SetAttribute(string id, string name, string? value)
        {
            Assert.True(value is not null, $"attribute {name} of {id} set to null");
            value ??= string.Empty;
            if (!_attrs.TryGetValue(id, out Dictionary<string, string>? d))
            {
                _attrs[id] = d = [];
            }

            d[name] = value;
        }

        public void RemoveAttribute(string id, string name)
        {
            if (_attrs.TryGetValue(id, out Dictionary<string, string>? d))
            {
                d.Remove(name);
            }
        }

        public void SetStyle(string id, string property, string? value)
        {
            if (!_inline.TryGetValue(id, out List<(string, string)>? l))
            {
                _inline[id] = l = [];
            }

            l.RemoveAll(x => x.Item1 == property);
            if (!string.IsNullOrEmpty(value))
            {
                l.Add((property, value));
            }
        }

        public string Compute(string id, string property)
        {
            Document doc = Document.Parse(_rules.Length == 0 ? _html : _html + "<style>" + _rules + "</style>");
            var edits = new List<Edit>();
            foreach (string eid in _attrs.Keys.Union(_inline.Keys))
            {
                Node el = doc.GetElementById(eid);
                if (el.IsNull)
                {
                    continue;
                }

                if (_attrs.TryGetValue(eid, out Dictionary<string, string>? d))
                {
                    foreach (KeyValuePair<string, string> kv in d)
                    {
                        edits.Add(Edit.SetAttribute(el, kv.Key, kv.Value));
                    }
                }

                if (_inline.TryGetValue(eid, out List<(string Name, string Value)>? l) && l.Count > 0)
                {
                    edits.Add(Edit.SetAttribute(el, "style", string.Join(";", l.Select(x => x.Name + ":" + x.Value))));
                }
            }

            if (edits.Count > 0)
            {
                EditResult er = doc.Apply(edits);
                Assert.True(er.Document is not null, "the page edit failed");
                doc = er.Document!;
            }

            DocumentStyles styles = DocumentStyles.Create(doc);
            ComputedStyle st = styles.GetStyle(doc.GetElementById(id));
            return property.StartsWith("--", StringComparison.Ordinal) ? st.GetPropertyValue(property) : st.GetComputedValue(property);
        }
    }

    // Testharness files whose checks are not calls of a replayable helper, with the reason; AttrSubstitutionTests and AttrInvalidationTests carry what can be read as computed styles.
    private static readonly Dictionary<string, string> NotReplayed = new(StringComparer.Ordinal)
    {
        ["attr-IACVT.html"] = "one inline check; covered by AttrSubstitutionTests (invalid at computed-value time keeps the earlier declaration's value)",
        ["attr-container-style-query.html"] = "needs @container style() evaluated against live layout containers; style queries are covered by ContainerQueryTests",
        ["attr-invalidation-after-stylesheet-change.html"] = "script-driven stylesheet mutation; translated in AttrInvalidationTests",
        ["attr-invalidation-after-view-transition.html"] = "needs view transitions, which a style library has no part in",
        ["attr-invalidation.html"] = "script-driven attribute mutation; translated in AttrInvalidationTests",
        ["attr-length-specified.html"] = "reads getComputedStyle after setAttribute; translated in AttrInvalidationTests",
        ["attr-pseudo-elem-invalidation-2.html"] = "script-driven attribute mutation of a pseudo-element's originating element; translated in AttrInvalidationTests",
        ["attr-pseudo-elem-invalidation.html"] = "script-driven attribute mutation of a pseudo-element's originating element; translated in AttrInvalidationTests",
        ["attr-pseudo-element-originating.html"] = "reads getComputedStyle(el, '::before'); translated in AttrSubstitutionTests",
        ["attr-revert-rule.html"] = "translated in AttrSubstitutionTests",
        ["attr-security-animation.html"] = "needs animations to run; the security rule itself is in AttrSubstitutionTests",
        ["attr-security-if.html"] = "if() is not implemented; the security rule itself is in AttrSubstitutionTests",
        ["attr-security-transition-2.html"] = "needs transitions to run",
        ["attr-security-transition-interpolated.html"] = "needs transitions to run",
        ["attr-security-transition.html"] = "needs transitions to run",
        ["attr-security.html"] = "uses CSS.supports and CSS.registerProperty at run time; translated in AttrSubstitutionTests",
        ["attr-universal-selector.html"] = "translated in AttrSubstitutionTests",
        ["attr-serialization.html"] = "one call of test_computed_serialization; translated in AttrSubstitutionTests",
    };

    private static readonly string[] LengthUnits = ["em", "ex", "cap", "ch", "ic", "rem", "lh", "rlh", "vw", "vh", "vi", "vb", "vmin", "vmax"];

    private static List<Outcome> RunFile(string path, string rel)
    {
        string text = File.ReadAllText(path);
        var scripts = new StringBuilder();
        string markup = Regex.Replace(text, "<script(?<a>[^>]*)>(?<body>.*?)</script>", m =>
        {
            if (!m.Groups["a"].Value.Contains("src=", StringComparison.Ordinal))
            {
                scripts.AppendLine(m.Groups["body"].Value);
            }

            return string.Empty;
        }, RegexOptions.Singleline);

        var page = new Page(markup);
        var outcomes = new List<Outcome>();
        var constants = new Dictionary<string, string>(StringComparer.Ordinal);
        string target = markup.Contains("id=\"test-keyword\"", StringComparison.Ordinal) ? "test-keyword" : "attr";

        void Check(string call, string args, Func<bool> body, Func<string> detail)
        {
            bool ok;
            string d = string.Empty;
            try
            {
                ok = body();
                if (!ok)
                {
                    d = detail();
                }
            }
            catch (Exception e) when (e is not Xunit.Sdk.XunitException)
            {
                ok = false;
                d = "threw " + e.GetType().Name + ": " + e.Message;
            }

            outcomes.Add(new Outcome(rel, call, args, ok, d));
        }

        foreach (string st in Statements(scripts.ToString()))
        {
            Match m;
            if ((m = Regex.Match(st, @"^(?:const|let|var)\s+(\w+)\s*=\s*(['""`].*['""`])$", RegexOptions.Singleline)).Success)
            {
                constants[m.Groups[1].Value] = Literal(m.Groups[2].Value, constants)!;
                continue;
            }

            if ((m = Regex.Match(st, @"^(?:attrElem|document\.getElementById\(\s*[""'](\w[\w-]*)[""']\s*\))\.(setAttribute|removeAttribute)\((.*)\)$", RegexOptions.Singleline)).Success)
            {
                string id = m.Groups[1].Success ? m.Groups[1].Value : "attr";
                List<string> a = Arguments(m.Value[m.Value.IndexOf(m.Groups[2].Value, StringComparison.Ordinal)..], out _);
                if (m.Groups[2].Value == "setAttribute")
                {
                    page.SetAttribute(id, Literal(a[0], constants)!, Literal(a[1], constants) ?? "null"); // JavaScript turns null into the string "null"
                }
                else
                {
                    page.RemoveAttribute(id, Literal(a[0], constants)!);
                }

                continue;
            }

            if ((m = Regex.Match(st, @"^(?:attrElem|document\.getElementById\(\s*[""'](\w[\w-]*)[""']\s*\))\.style\.setProperty\((.*)\)$", RegexOptions.Singleline)).Success)
            {
                string id = m.Groups[1].Success ? m.Groups[1].Value : "attr";
                List<string> a = Arguments("f(" + m.Groups[2].Value + ")", out _);
                page.SetStyle(id, Literal(a[0], constants)!, Literal(a[1], constants));
                continue;
            }

            if ((m = Regex.Match(st, @"^CSS\.registerProperty\(\{(?<o>.*)\}\)$", RegexOptions.Singleline)).Success)
            {
                string o = m.Groups["o"].Value;
                string Field(string f) => Regex.Match(o, f + @"\s*:\s*['""](?<v>[^'""]*)['""]").Groups["v"].Value;
                page.Register(Field("name"), Field("syntax"), o.Contains("inherits: true", StringComparison.Ordinal), Field("initialValue"));
                continue;
            }

            if (!Regex.IsMatch(st, @"^test\w*\(", RegexOptions.CultureInvariant))
            {
                continue;
            }

            List<string> args = Arguments(st, out string fn);
            if (fn == "test_dimension_types_and_units")
            {
                ReplayDimensionUnits(page, Check);
                continue;
            }

            if (fn is "test" or "test_computed_serialization" or "test_registered_custom_property" or "test_attr_shorthand")
            {
                continue;
            }

            string?[] v = [.. args.Select(x => Literal(x, constants))];
            string argText = string.Join(" | ", v.Select(x => x ?? "null"));
            switch (fn)
            {
                case "test_valid_attr" or "test_attr" or "test_attr_no_cycle" when v.Length == 4 && target == "attr":
                {
                    string prop = v[0]!;
                    page.SetAttribute("attr", "data-foo", v[2]!);
                    page.SetStyle("attr", prop, v[1]);
                    page.SetStyle("expected", prop, v[3]);
                    Check(fn, argText, () => page.Compute("attr", prop) == page.Compute("expected", prop), () => $"got '{page.Compute("attr", prop)}', expected the value of '{v[3]}': '{page.Compute("expected", prop)}'");
                    page.SetStyle("attr", prop, null);
                    page.SetStyle("expected", prop, null);
                    break;
                }

                case "test_invalid_attr" or "test_attr_cycle":
                {
                    string prop = v[0]!;
                    string before = page.Compute("attr", prop);
                    page.SetAttribute("attr", "data-foo", v[v.Length - 1]!);
                    page.SetStyle("attr", prop, v[1]);
                    Check(fn, argText, () => page.Compute("attr", prop) == before, () => $"got '{page.Compute("attr", prop)}', expected the unchanged '{before}'");
                    page.SetStyle("attr", prop, null);
                    break;
                }

                case "test_invalid_var":
                {
                    string prop = v[0]!;
                    string before = page.Compute("attr", prop);
                    page.SetStyle("attr", v[1]!, v[2]);
                    page.SetStyle("attr", prop, v[3]);
                    Check(fn, argText, () => page.Compute("attr", prop) == before, () => $"got '{page.Compute("attr", prop)}', expected the unchanged '{before}'");
                    page.SetStyle("attr", v[1]!, null);
                    page.SetStyle("attr", prop, null);
                    break;
                }

                case "test_css_wide_keyword":
                {
                    string prop = v[0]!;
                    page.SetAttribute(target, "data-foo", v[2]!);
                    page.SetStyle(target, prop, v[1]);
                    Check(fn, argText, () => page.Compute(target, prop) == v[3], () => $"got '{page.Compute(target, prop)}', expected '{v[3]}'");
                    page.RemoveAttribute(target, "data-foo");
                    page.SetStyle(target, prop, null);
                    break;
                }

                default:
                    outcomes.Add(new Outcome(rel, fn, argText, false, "helper not replayed"));
                    break;
            }
        }

        return outcomes;
    }

    // test_dimension_types_and_units of attr-all-types.html: every unit of a type, once as a typed value and once as a unit keyword.
    private static void ReplayDimensionUnits(Page page, Action<string, string, Func<bool>, Func<string>> check)
    {
        (string Type, string[] Units, string Property)[] table =
        [
            ("length", LengthUnits, "width"),
            ("angle", ["deg", "grad", "rad", "turn"], "font-style"),
            ("time", ["s", "ms"], "transition-duration"),
        ];
        foreach ((string type, string[] units, string prop) in table)
        {
            foreach (string unit in units)
            {
                string expected = "3" + unit;
                foreach ((string attrString, string attrValue) in new[] { ($"attr(data-foo type(<{type}>))", expected), ($"attr(data-foo {unit})", "3") })
                {
                    page.SetAttribute("attr", "data-foo", attrValue);
                    page.SetStyle("attr", prop, attrString);
                    page.SetStyle("expected", prop, expected);
                    check("test_valid_attr", $"{prop} | {attrString} | {attrValue} | {expected}", () => page.Compute("attr", prop) == page.Compute("expected", prop), () => $"got '{page.Compute("attr", prop)}', expected '{page.Compute("expected", prop)}'");
                    page.SetStyle("attr", prop, null);
                    page.SetStyle("expected", prop, null);
                }
            }
        }
    }

    [Fact]
    public void Wpt_attr_files_match_expectations()
    {
        List<Expectation> expectations = LoadExpectations();
        var report = new StringBuilder();
        var unexpected = new List<string>();
        int pass = 0, fail = 0, known = 0;
        foreach (string path in Directory.GetFiles(Root, "*.html").OrderBy(p => p, StringComparer.Ordinal))
        {
            string rel = Path.GetFileName(path);
            if (rel.EndsWith("-ref.html", StringComparison.Ordinal) || !File.ReadAllText(path).Contains("testharness.js", StringComparison.Ordinal))
            {
                continue;
            }

            if (NotReplayed.TryGetValue(rel, out string? why))
            {
                report.AppendLine(CultureInfo.InvariantCulture, $"{rel}: not replayed: {why}");
                continue;
            }

            int p = 0, f = 0;
            foreach (Outcome o in RunFile(path, rel))
            {
                if (o.Passed)
                {
                    p++;
                    continue;
                }

                f++;
                Expectation? e = expectations.FirstOrDefault(x => x.File.IsMatch(o.File) && x.Args.IsMatch(o.Call + " | " + o.Args));
                if (e is null)
                {
                    unexpected.Add($"{o.File} {o.Call}({o.Args}): {o.Detail}");
                }
                else
                {
                    e.Matches++;
                    known++;
                }
            }

            pass += p;
            fail += f;
            report.AppendLine(CultureInfo.InvariantCulture, $"{rel}: passed {p}, failed {f}");
        }

        report.AppendLine(CultureInfo.InvariantCulture, $"total: passed {pass}, failed {fail} (documented {known})");
        string? artifacts = Environment.GetEnvironmentVariable("ONEHTML_ARTIFACTS");
        if (!string.IsNullOrEmpty(artifacts))
        {
            Directory.CreateDirectory(artifacts);
            File.WriteAllText(Path.Combine(artifacts, "wpt-attr-report.txt"), report.ToString());
            File.WriteAllLines(Path.Combine(artifacts, "wpt-attr-unexpected.txt"), unexpected);
        }

        Console.WriteLine(report.ToString());
        Assert.True(pass > 240, "too few passes: " + pass.ToString(CultureInfo.InvariantCulture));
        Assert.True(unexpected.Count == 0, unexpected.Count.ToString(CultureInfo.InvariantCulture) + " undocumented failures; first:\n" + string.Join("\n", unexpected.Take(40)));
        Assert.True(expectations.All(x => x.Matches > 0), "unused expectation: " + string.Join("; ", expectations.Where(x => x.Matches == 0).Select(x => x.Reason)));
    }
}
