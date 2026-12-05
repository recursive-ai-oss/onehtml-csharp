using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using RecursiveAI.OneHtml.Tests.Css;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Style;

/// <summary>
/// Replays the web-platform-tests parsing and computed-value files for CSS Grid Lanes (<c>testdata/wpt/grid-lanes</c>): the
/// <c>*-valid</c> and <c>*-invalid</c> files through the value runner, the <c>*-computed</c> files through the style runner. Calls
/// that need script beyond the harness helpers are counted as not applicable. A failure must be listed in
/// <c>testdata/wpt/grid-lanes/expectations.txt</c> (file regex, test regex, reason); anything else fails the test.
/// </summary>
public class GridLanesWptTests
{
    private static string Root { get; } = Path.GetFullPath(Path.Combine(TestPaths.TestData, "wpt", "grid-lanes"));

    private sealed record Expectation(Regex File, Regex Test, string Reason)
    {
        public int Matches { get; set; }
    }

    private static List<Expectation> LoadExpectations()
    {
        var list = new List<Expectation>();
        foreach (string line in File.ReadAllLines(Path.Combine(Root, "expectations.txt")))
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

    [Fact]
    public void Wpt_grid_lanes_parsing_and_computed_values_match_expectations()
    {
        List<Expectation> expectations = LoadExpectations();
        var results = new List<(string Dir, string File, string Test, WptOutcome Outcome, string Detail)>();
        foreach (string path in Directory.EnumerateFiles(Root, "*.html", SearchOption.AllDirectories).OrderBy(p => p, StringComparer.Ordinal))
        {
            string dir = Path.GetRelativePath(Root, Path.GetDirectoryName(path)!).Replace('\\', '/');
            string name = Path.GetFileName(path);
            if (name.Contains("-computed", StringComparison.Ordinal))
            {
                foreach (StyleWptResult r in StyleWptRunner.RunFile(dir, Root, path))
                {
                    results.Add((dir, r.File, r.Test, r.Outcome, r.Detail));
                }
            }

            if (name.Contains("-valid", StringComparison.Ordinal) || name.Contains("-invalid", StringComparison.Ordinal))
            {
                foreach (WptResult r in WptValueRunner.RunFile(dir, path))
                {
                    results.Add((dir, r.File, r.Call + "(" + r.Input + ")", r.Outcome, r.Detail));
                }
            }

            if (name.Contains("-crash", StringComparison.Ordinal) || name.Contains("-serialization", StringComparison.Ordinal))
            {
                results.Add((dir, name, "(file)", WptOutcome.NotApplicable, "script-driven test; mirrored by GridLanesTests"));
            }
        }

        var report = new StringBuilder();
        var unexpected = new List<string>();
        int pass = 0, fail = 0, na = 0, known = 0;
        foreach (var r in results)
        {
            switch (r.Outcome)
            {
                case WptOutcome.Pass:
                    pass++;
                    report.AppendLine(CultureInfo.InvariantCulture, $"PASS\t{r.File}\t{r.Test}");
                    break;
                case WptOutcome.NotApplicable:
                    na++;
                    report.AppendLine(CultureInfo.InvariantCulture, $"N/A\t{r.File}\t{r.Test}\t{r.Detail}");
                    break;
                default:
                    fail++;
                    Expectation? e = expectations.FirstOrDefault(x => x.File.IsMatch(r.File) && x.Test.IsMatch(r.Test));
                    if (e is null)
                    {
                        unexpected.Add($"{r.File} [{r.Test}]: {r.Detail}");
                        report.AppendLine(CultureInfo.InvariantCulture, $"FAIL\t{r.File}\t{r.Test}\t{r.Detail}");
                    }
                    else
                    {
                        e.Matches++;
                        known++;
                        report.AppendLine(CultureInfo.InvariantCulture, $"KNOWN\t{r.File}\t{r.Test}\t{r.Detail}\t{e.Reason}");
                    }

                    break;
            }
        }

        string summary = $"grid-lanes WPT: passed {pass}, failed {fail} (documented {known}), not applicable {na}";
        Console.WriteLine(summary);
        string? artifacts = Environment.GetEnvironmentVariable("ONEHTML_ARTIFACTS");
        if (!string.IsNullOrEmpty(artifacts))
        {
            Directory.CreateDirectory(artifacts);
            File.WriteAllText(Path.Combine(artifacts, "wpt-grid-lanes-results.txt"), summary + "\n" + report);
        }

        Assert.True(pass > 60, summary);
        Assert.True(unexpected.Count == 0, summary + "\n" + string.Join("\n", unexpected.Take(25)));
        Assert.True(expectations.All(x => x.Matches > 0), "unused expectation: " + string.Join("; ", expectations.Where(x => x.Matches == 0).Select(x => x.File + " " + x.Test)));
    }
}
