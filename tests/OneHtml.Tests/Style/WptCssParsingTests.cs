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
/// Replays the <c>test_valid_value</c>, <c>test_invalid_value</c> and <c>test_shorthand_value</c> calls of the web-platform-tests parsing files
/// (<c>testdata/wpt/css-parsing</c>) for every module the cascade covers, through <see cref="WptValueRunner"/> in its generic mode. A failure must be
/// listed in <c>testdata/wpt/css-parsing/expectations.txt</c> (file regex, call regex, input regex, reason); anything else fails the test. Values that
/// are accepted but whose specified-value serialization differs from the canonical form the test expects are counted separately (the
/// "serialization" lines of the report) and are not failures: the specified-value canonicalizer is not part of the library.
/// </summary>
public class WptCssParsingTests
{
    private static string Root { get; } = Path.GetFullPath(Path.Combine(TestPaths.TestData, "wpt", "css-parsing", "css"));

    private sealed record Expectation(Regex File, Regex Call, Regex Input, string Reason)
    {
        public int Matches { get; set; }
    }

    private static List<Expectation> LoadExpectations()
    {
        var list = new List<Expectation>();
        foreach (string line in File.ReadAllLines(Path.Combine(Root, "..", "expectations.txt")))
        {
            if (line.Length == 0 || line[0] == '#')
            {
                continue;
            }

            string[] f = line.Split('\t');
            Assert.True(f.Length == 4, "expectation line needs 4 tab-separated fields: " + line);
            list.Add(new Expectation(new Regex(f[0], RegexOptions.CultureInvariant), new Regex(f[1], RegexOptions.CultureInvariant), new Regex(f[2], RegexOptions.CultureInvariant | RegexOptions.Singleline), f[3]));
        }

        return list;
    }

    [Fact]
    public void Wpt_css_parsing_matches_expectations()
    {
        List<Expectation> expectations = LoadExpectations();
        var report = new StringBuilder();
        var detail = new StringBuilder();
        var unexpected = new List<string>();
        int totalPass = 0, totalFail = 0, totalSerial = 0, totalNa = 0, known = 0;
        foreach (string dir in Directory.GetDirectories(Root, "*", SearchOption.AllDirectories).Where(d => Path.GetFileName(d) is "parsing" or "css-anchor-position").OrderBy(d => d, StringComparer.Ordinal))
        {
            string name = Path.GetRelativePath(Root, dir).Replace('\\', '/');
            int pass = 0, fail = 0, serial = 0, na = 0, documented = 0;
            foreach (string path in Directory.GetFiles(dir, "*.html").OrderBy(p => p, StringComparer.Ordinal))
            {
                foreach (WptResult r in WptValueRunner.RunFile(name, path, generic: true))
                {
                    switch (r.Outcome)
                    {
                        case WptOutcome.Pass:
                            pass++;
                            break;
                        case WptOutcome.NotApplicable when r.Detail.StartsWith("serialization:", StringComparison.Ordinal):
                            serial++;
                            detail.AppendLine(CultureInfo.InvariantCulture, $"{name}/{r.File}\t{r.Call}({r.Input})\t{r.Detail}");
                            break;
                        case WptOutcome.NotApplicable:
                            na++;
                            break;
                        default:
                            fail++;
                            Expectation? e = expectations.FirstOrDefault(x => x.File.IsMatch(name + "/" + r.File) && x.Call.IsMatch(r.Call) && x.Input.IsMatch(r.Input));
                            if (e is null)
                            {
                                unexpected.Add($"{name}/{r.File} {r.Call}({r.Input}): {r.Detail}");
                            }
                            else
                            {
                                e.Matches++;
                                documented++;
                            }

                            break;
                    }
                }
            }

            totalPass += pass;
            totalFail += fail;
            totalSerial += serial;
            totalNa += na;
            known += documented;
            report.AppendLine(CultureInfo.InvariantCulture, $"{name}: passed {pass}, failed {fail} (documented {documented}), serialization differs {serial}, not applicable {na}");
        }

        report.AppendLine(CultureInfo.InvariantCulture, $"total: passed {totalPass}, failed {totalFail} (documented {known}), serialization differs {totalSerial}, not applicable {totalNa}");
        foreach (Expectation e in expectations.Where(x => x.Matches == 0))
        {
            report.AppendLine("unused expectation: " + e.Reason);
        }

        string? artifacts = Environment.GetEnvironmentVariable("ONEHTML_ARTIFACTS");
        if (!string.IsNullOrEmpty(artifacts))
        {
            Directory.CreateDirectory(artifacts);
            File.WriteAllText(Path.Combine(artifacts, "wpt-css-parsing-report.txt"), report.ToString());
            File.WriteAllText(Path.Combine(artifacts, "wpt-css-parsing-serialization.txt"), detail.ToString());
            File.WriteAllLines(Path.Combine(artifacts, "wpt-css-parsing-unexpected.txt"), unexpected);
        }

        Console.WriteLine(report.ToString());
        Assert.True(totalPass > 3000, "too few passes: " + totalPass.ToString(CultureInfo.InvariantCulture));
        Assert.True(unexpected.Count == 0, unexpected.Count.ToString(CultureInfo.InvariantCulture) + " undocumented failures; first:\n" + string.Join("\n", unexpected.Take(25)));
        Assert.True(expectations.All(x => x.Matches > 0), "unused expectation: " + string.Join("; ", expectations.Where(x => x.Matches == 0).Select(x => x.Reason)));
    }
}
