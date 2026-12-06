using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using RecursiveAI.OneHtml.Css;
using RecursiveAI.OneHtml.Tests.Css;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Style;

/// <summary>
/// Replays the web-platform-tests corner-shape pages (<c>testdata/wpt/corner-shape</c>): the <c>test_valid_value</c>, <c>test_invalid_value</c> and
/// <c>test_shorthand_value</c> calls through the generic value runner, and the <c>test_computed_value</c> calls (and the writing-mode variants) through
/// the cascade on an element whose font size is the default 16px. A value that is accepted but whose specified-value text differs is not a failure
/// (the library has no specified-value serializer for these properties); every other failure must be listed in <c>expectations.txt</c> there (file, call, input, reason; tab separated).
/// </summary>
public class WptCornerShapeTests
{
    private static string Root { get; } = Path.GetFullPath(Path.Combine(TestPaths.TestData, "wpt", "corner-shape", "css", "css-borders", "corner-shape"));

    private static readonly Regex ComputedCall = new(
        "test_computed_value\\(\\s*\"(?<p>[^\"]+)\"\\s*,\\s*\"(?<v>[^\"]*)\"\\s*(?:,\\s*\"(?<e>[^\"]*)\"\\s*)?\\)",
        RegexOptions.CultureInvariant | RegexOptions.Singleline);

    private static ComputedStyle Style(string declarations)
    {
        Document doc = Document.Parse(Encoding.UTF8.GetBytes("<!doctype html><div id=t style=\"" + declarations + "\"></div>"));
        return DocumentStyles.Create(doc, StyleContext.Default).GetStyle(doc.GetElementById("t"));
    }

    private static HashSet<string> Expected()
    {
        string path = Path.Combine(Root, "..", "..", "..", "expectations.txt");
        return File.Exists(path)
            ? File.ReadAllLines(path).Where(l => l.Length > 0 && l[0] != '#').Select(l => string.Join('\t', l.Split('\t').Take(3))).ToHashSet(StringComparer.Ordinal)
            : [];
    }

    [Fact]
    public void Parsing_pages_match()
    {
        HashSet<string> expected = Expected();
        var failures = new List<string>();
        int pass = 0;
        foreach (string path in Directory.GetFiles(Root, "*.html").OrderBy(p => p, StringComparer.Ordinal))
        {
            foreach (WptResult r in WptValueRunner.RunFile("css-borders/corner-shape", path, generic: true))
            {
                if (r.Call == "test_computed_value" || r.Outcome == WptOutcome.NotApplicable)
                {
                    continue;
                }

                string key = $"{r.File}\t{r.Call}\t{r.Input}";
                if (r.Outcome == WptOutcome.Pass)
                {
                    pass++;
                }
                else if (!expected.Contains(key))
                {
                    failures.Add($"{key}: {r.Detail}");
                }
            }
        }

        Assert.True(pass > 100, "too few passes: " + pass.ToString(CultureInfo.InvariantCulture));
        Assert.True(failures.Count == 0, string.Join("\n", failures.Take(40)));
    }

    [Fact]
    public void Computed_pages_match()
    {
        var failures = new List<string>();
        int pass = 0;
        foreach (string path in Directory.GetFiles(Root, "*-computed.html").OrderBy(p => p, StringComparer.Ordinal))
        {
            foreach (Match m in ComputedCall.Matches(File.ReadAllText(path)))
            {
                string prop = m.Groups["p"].Value;
                string value = m.Groups["v"].Value;
                string want = m.Groups["e"].Success ? m.Groups["e"].Value : value;
                string got = Style($"{prop}:{value}").GetComputedValue(prop);
                if (got == want)
                {
                    pass++;
                }
                else
                {
                    failures.Add($"{Path.GetFileName(path)} {prop}: {value} -> '{got}', expected '{want}'");
                }
            }
        }

        Assert.True(pass > 70, "too few passes: " + pass.ToString(CultureInfo.InvariantCulture));
        Assert.True(failures.Count == 0, string.Join("\n", failures.Take(40)));
    }

    // corner-block-start-writing-modes.html: runVariant(name, writingMode, direction, property, value, { longhand: expected, ... }).
    [Fact]
    public void Writing_mode_variants_match()
    {
        string text = File.ReadAllText(Path.Combine(Root, "corner-block-start-writing-modes.html"));
        var call = new Regex("runVariant\\('[^']*',\\s*'(?<wm>[^']+)',\\s*'(?<dir>[^']+)',\\s*'(?<p>[^']+)',\\s*'(?<v>[^']+)',\\s*\\{(?<body>[^}]*)\\}", RegexOptions.CultureInvariant | RegexOptions.Singleline);
        int variants = 0;
        foreach (Match m in call.Matches(text))
        {
            ComputedStyle s = Style($"writing-mode:{m.Groups["wm"].Value};direction:{m.Groups["dir"].Value};{m.Groups["p"].Value}:{m.Groups["v"].Value}");
            foreach (Match e in Regex.Matches(m.Groups["body"].Value, "'(?<l>[^']+)':\\s*'(?<x>[^']+)'", RegexOptions.CultureInvariant))
            {
                Assert.Equal(e.Groups["x"].Value, s.GetComputedValue(e.Groups["l"].Value));
            }

            variants++;
        }

        Assert.Equal(5, variants);
    }
}
