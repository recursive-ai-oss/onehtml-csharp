using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using RecursiveAI.OneHtml.Css;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Style;

/// <summary>
/// Replays the web-platform-tests of the unitless length quirk and the hashless hex colour quirk (<c>testdata/wpt/quirks</c>):
/// the case lists of the two <c>support/common.js</c> scripts through their own style templates in a quirks, a limited-quirks and a
/// standards document, the excluded-property pages, and <c>supports.html</c>. A case that fails must be listed, with the reason,
/// in <c>expectations.txt</c> there (case and reason, tab separated).
/// </summary>
public class WptQuirksTests
{
    private static string Root { get; } = Path.GetFullPath(Path.Combine(TestPaths.TestData, "wpt", "quirks", "quirks"));

    private static readonly (string Name, string Doctype)[] Modes =
    [
        ("quirks", ""),
        ("limited-quirks", "<!DOCTYPE HTML PUBLIC \"-//W3C//DTD HTML 4.01 Transitional//EN\" \"http://www.w3.org/TR/html4/loose.dtd\">"),
        ("no-quirks", "<!doctype html>"),
    ];

    private static readonly Regex Entry = new(@"\{(?:desc:""[^""]*"",\s*)?input:(?<in>""(?:\\.|[^""\\])*""|'(?:\\.|[^'\\])*')(?<rest>[^}]*)\}", RegexOptions.CultureInvariant);
    private static readonly Regex Property = new(@"\{prop:'(?<p>[^']+)',\s*check:'(?<c>[^']+)'(?:,\s*check_also:\[(?<a>[^\]]*)\])?\}", RegexOptions.CultureInvariant);
    private static readonly Regex Field = new(@"\b(?<k>q|s|svg|prop):(?<v>""(?:\\.|[^""\\])*""|'(?:\\.|[^'\\])*')", RegexOptions.CultureInvariant);

    // The literals in these files use no escape but a quoted character or a doubled backslash.
    private static string Literal(string s) => Regex.Replace(s[1..^1], @"\\(.)", "$1");

    private static DocumentStyles Styles(string html) =>
        DocumentStyles.Create(Document.Parse(Encoding.UTF8.GetBytes(html)), StyleContext.Default);

    private static HashSet<string> Expected() => File.ReadAllLines(Path.Combine(Root, "..", "expectations.txt"))
        .Where(l => l.Length > 0 && l[0] != '#').Select(l => l.Split('\t')[0]).ToHashSet(StringComparer.Ordinal);

    private sealed record Case(string Input, string? Quirks, string? Standard, string? Svg, bool Shorthand, string? Excluded);

    private static (List<Case> Cases, List<(string Prop, string Check, string[]? Also)> Properties) Load(string directory)
    {
        string script = File.ReadAllText(Path.Combine(Root, directory, "support", "common.js"));
        var cases = new List<Case>();
        foreach (Match m in Entry.Matches(script))
        {
            var fields = Field.Matches(m.Groups["rest"].Value).ToDictionary(f => f.Groups["k"].Value, f => Literal(f.Groups["v"].Value), StringComparer.Ordinal);
            cases.Add(new Case(Literal(m.Groups["in"].Value), fields.GetValueOrDefault("q"), fields.GetValueOrDefault("s"), fields.GetValueOrDefault("svg"),
                m.Groups["rest"].Value.Contains("shorthand:true", StringComparison.Ordinal), fields.GetValueOrDefault("prop")));
        }

        var properties = Property.Matches(script)
            .Select(m => (m.Groups["p"].Value, m.Groups["c"].Value,
                m.Groups["a"].Success ? m.Groups["a"].Value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(a => a.Trim('\'')).ToArray() : null))
            .ToList();
        return (cases, properties);
    }

    [Theory]
    [InlineData("unitless-length", 2400, 9)]
    [InlineData("hashless-hex-color", 1500, 8)]
    public void Case_lists_match(string directory, int atLeast, int excluded)
    {
        (List<Case> cases, List<(string Prop, string Check, string[]? Also)> properties) = Load(directory);
        bool lengths = directory == "unitless-length";
        var failures = new List<string>();
        HashSet<string> expected = Expected();
        var counts = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach ((string mode, string doctype) in Modes)
        {
            foreach (Case c in cases.Where(c => c.Excluded is null))
            {
                foreach ((string prop, string check, string[]? also) in properties)
                {
                    if (c.Shorthand && also is null)
                    {
                        continue;
                    }

                    // A missing reference value reads as the word "undefined" in the page, which no property accepts.
                    string reference = (mode == "quirks" ? c.Quirks : c.Standard) ?? "undefined";
                    string css = lengths
                        ? $"#test{{border-style:solid;position:relative;{prop}:{c.Input};}}#ref{{border-style:solid;position:relative;{prop}:{reference};}}"
                        : $"#test{{{prop}:{c.Input};}}#ref{{{prop}:{reference};}}";
                    if (lengths)
                    {
                        css = Regex.Replace(css, "clip:[^;]+", m => "clip:rect(auto, auto, auto, " + m.Value[5..] + ")");
                    }

                    Compare($"{mode}: {prop}: {c.Input}", doctype + "<style>" + css + "</style><div id=test></div><div id=ref></div>", "test", "ref",
                        also is null || !c.Shorthand ? [check] : [check, .. also]);
                }

                if (!lengths)
                {
                    // The page's SVG half: the quirk does not reach presentation attributes.
                    string value = c.Input.Replace("&", "&amp;", StringComparison.Ordinal).Replace("\"", "&quot;", StringComparison.Ordinal);
                    string refFill = c.Svg is null ? string.Empty : $" fill=\"{c.Svg}\"";
                    Compare($"{mode}: svg fill: {c.Input}", $"{doctype}<svg id=test fill=\"{value}\"></svg><svg id=ref{refFill}></svg>", "test", "ref", ["fill"]);
                }
            }
        }

        foreach (Case c in cases.Where(c => c.Excluded is not null))
        {
            string prefix = lengths ? "#test{position:relative;outline-style:solid;" : "#test{";
            string suffix = lengths ? "}#ref{outline-style:solid}" : ";}";
            Compare($"quirks: excluded {c.Input}", "<style>" + prefix + c.Input + suffix + "</style><div id=test></div><div id=ref></div>", "test", "ref", [c.Excluded!]);
        }

        Assert.Equal(excluded, cases.Count(c => c.Excluded is not null));
        int total = counts.Values.Sum();
        Assert.True(total >= atLeast, "too few cases: " + total.ToString(CultureInfo.InvariantCulture));
        Assert.True(failures.Count == 0, failures.Count.ToString(CultureInfo.InvariantCulture) + " of " + total.ToString(CultureInfo.InvariantCulture) + " failed:\n" + string.Join("\n", failures.Take(40)));

        void Compare(string name, string html, string test, string reference, string[] checks)
        {
            DocumentStyles s = Styles(html);
            ComputedStyle a = s.GetStyle(s.Document.GetElementById(test));
            ComputedStyle b = s.GetStyle(s.Document.GetElementById(reference));
            string mode = name[..name.IndexOf(':', StringComparison.Ordinal)];
            counts[mode] = counts.GetValueOrDefault(mode) + 1;
            foreach (string p in checks)
            {
                string got = a.GetComputedValue(p);
                string want = b.GetComputedValue(p);
                if (got != want)
                {
                    if (expected.Contains(name[(mode.Length + 2)..]))
                    {
                        return;
                    }

                    failures.Add($"{name}: {p} is '{got}', expected '{want}'");
                    return;
                }
            }
        }
    }

    private static readonly string[] NotKept = ["1234", "1234px", "1234px auto"];

    private static List<string> PropertyList(string page)
    {
        string text = File.ReadAllText(Path.Combine(Root, "unitless-length", page));
        int from = text.IndexOf("var properties = [", StringComparison.Ordinal);
        string list = text[from..text.IndexOf("];", from, StringComparison.Ordinal)];
        return Regex.Matches(list, "'([^']+)'").Select(m => m.Groups[1].Value).ToList();
    }

    private static ComputedStyle Inline(string declarations)
    {
        DocumentStyles s = Styles("<div id=target style=\"" + declarations + "\"></div>");
        return s.GetStyle(s.Document.GetElementById("target"));
    }

    [Fact]
    public void Properties_outside_the_list_take_no_quirky_length()
    {
        List<string> first = PropertyList("excluded-properties-001.html");
        List<string> second = PropertyList("excluded-properties-002.html");
        Assert.Equal(55, first.Count);
        Assert.Equal(11, second.Count);
        foreach (string p in first)
        {
            Assert.True(Inline($"{p}:567px;{p}:1234").GetPropertyValue(p) == Inline($"{p}:567px").GetPropertyValue(p), p);
        }

        foreach (string p in second)
        {
            // CSS Multi-column 2 section 5.1 gives column-span an integer form, which the library takes.
            if (p == "column-span")
            {
                continue;
            }

            Assert.False(NotKept.Contains(Inline($"{p}:1234").GetPropertyValue(p)), p);
        }
    }

    [Fact]
    public void Inset_takes_no_quirky_length()
    {
        string text = File.ReadAllText(Path.Combine(Root, "unitless-length", "excluded-properties-003.html"));
        int from = text.IndexOf("quirky_values = [", StringComparison.Ordinal);
        var values = Regex.Matches(text[from..text.IndexOf("];", from, StringComparison.Ordinal)], "'([^']+)'").Select(m => m.Groups[1].Value).ToList();
        Assert.Equal(13, values.Count);
        foreach (string value in values)
        {
            ComputedStyle s = Inline($"position:relative;inset:5px 6px 7px 8px;inset:{value}");
            Assert.Equal(("5px", "6px", "7px", "8px"), (s.GetComputedValue("top"), s.GetComputedValue("right"), s.GetComputedValue("bottom"), s.GetComputedValue("left")));
        }
    }

    [Fact]
    public void Supports_rules_take_quirky_values_and_CSS_supports_does_not()
    {
        string page = File.ReadAllText(Path.Combine(Root, "supports.html"));
        DocumentStyles s = Styles(page);
        ComputedStyle a = s.GetStyle(s.Document.GetElementById("a"));
        ComputedStyle b = s.GetStyle(s.Document.GetElementById("b"));
        ComputedStyle c = s.GetStyle(s.Document.GetElementById("c"));
        Assert.NotEqual(c.GetComputedValue("background-color"), a.GetComputedValue("background-color"));
        Assert.Equal(a.GetComputedValue("background-color"), b.GetComputedValue("background-color"));
        Assert.NotEqual(c.GetComputedValue("background-position"), a.GetComputedValue("background-position"));
        Assert.Equal(a.GetComputedValue("background-position"), b.GetComputedValue("background-position"));
        Assert.False(DeclarationSupport.IsSupported("background-color", CssTree.ParseComponentValueList("00ff00").Values));
        Assert.False(DeclarationSupport.IsSupported("background-position", CssTree.ParseComponentValueList("1 1").Values));
    }
}
