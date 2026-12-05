using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Wpt;

/// <summary>One row of <c>testdata/wpt/shadow/inventory.tsv</c>.</summary>
public sealed record ShadowTestEntry(string Path, string Kind, string Area, string Class, string Reference, string Note);

/// <summary>
/// The vendored web-platform Shadow DOM (<c>shadow-dom/</c>) and CSS Shadow (<c>css/css-shadow/</c>) suites with their
/// classification. The inventory is checked against the files on disk and their hashes, every page is parsed, and the
/// script-free pages the runner can compare are run (the comparisons that need the Shadow DOM members are in
/// <c>WptShadowFlatTreeProbe.cs</c>, compiled when <c>ONEHTML_SHADOW_API</c> is defined).
/// </summary>
public class WptShadowSuiteTests
{
    internal static readonly string Root = Path.Combine(TestPaths.TestData, "wpt", "shadow");

    internal static IReadOnlyList<ShadowTestEntry> Inventory { get; } = Load();

    private static List<ShadowTestEntry> Load()
    {
        var rows = new List<ShadowTestEntry>();
        foreach (string line in File.ReadAllLines(Path.Combine(Root, "inventory.tsv")).Skip(1))
        {
            string[] f = line.Split('\t');
            rows.Add(new ShadowTestEntry(f[0], f[1], f[2], f[3], f[4], f[5]));
        }
        return rows;
    }

    public static IEnumerable<object[]> RunnableCases() =>
        Inventory.Where(e => e.Class == "runnable").Select(e => new object[] { e.Path });

    [Fact]
    public void Inventory_files_exist_with_known_values()
    {
        string[] classes = ["runnable", "translate", "script"];
        string[] kinds = ["testharness", "reftest", "crashtest"];
        foreach (ShadowTestEntry e in Inventory)
        {
            Assert.True(File.Exists(Path.Combine(Root, e.Path)), e.Path);
            Assert.Contains(e.Class, classes);
            Assert.Contains(e.Kind, kinds);
            if (e.Class == "script")
            {
                Assert.False(string.IsNullOrWhiteSpace(e.Note), $"{e.Path} needs a reason");
            }
            if (e.Reference.Length > 0)
            {
                Assert.True(File.Exists(ResolveReference(e)), $"{e.Path}: reference {e.Reference}");
            }
        }
        Assert.Equal(Inventory.Count, Inventory.Select(e => e.Path).Distinct().Count());
        Assert.True(Inventory.Count(e => e.Class == "script") <= 10, "the script class is a small set");
    }

    [Fact]
    public void Vendored_files_match_their_checksums()
    {
        int n = 0;
        var listed = new HashSet<string>();
        foreach (string line in File.ReadAllLines(Path.Combine(Root, "SHA256SUMS")))
        {
            int sep = line.IndexOf("  ", StringComparison.Ordinal);
            string rel = line[(sep + 2)..];
            listed.Add(rel);
            string actual = Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(Path.Combine(Root, rel))));
            Assert.Equal(line[..sep], actual);
            n++;
        }
        Assert.True(n > 600);
        foreach (ShadowTestEntry e in Inventory)
        {
            Assert.Contains(e.Path, listed);
        }
    }

    [Fact]
    public void Every_vendored_page_parses_and_round_trips_losslessly()
    {
        int pages = 0;
        foreach (string full in Directory.EnumerateFiles(Root, "*", SearchOption.AllDirectories)
                     .Where(p => p.EndsWith(".html", StringComparison.Ordinal) || p.EndsWith(".xhtml", StringComparison.Ordinal))
                     .Order(StringComparer.Ordinal))
        {
            byte[] bytes = File.ReadAllBytes(full);
            Document doc = Document.Parse(bytes);
            Assert.True(doc.NodeCount > 0, full);
            Assert.True(bytes.AsSpan().SequenceEqual(doc.ToLosslessBytes()), $"round trip changed {Path.GetRelativePath(Root, full)}");
            pages++;
        }
        Assert.True(pages > 500);
    }

    [Theory]
    [MemberData(nameof(RunnableCases))]
    public void Runnable_page_loads(string path)
    {
        ShadowTestEntry e = Inventory.Single(x => x.Path == path);
        Document doc = Document.Parse(File.ReadAllBytes(Path.Combine(Root, path)));
        Assert.False(doc.DocumentElement.IsNull);
        if (e.Reference.Length > 0)
        {
            Document refDoc = Document.Parse(File.ReadAllBytes(ResolveReference(e)));
            Assert.False(refDoc.DocumentElement.IsNull);
        }
    }

    [Fact]
    public void Inventory_counts_match_the_published_totals()
    {
        string doc = File.ReadAllText(Path.Combine(TestPaths.TestData, "..", "docs", "wpt-shadow-dom.md"));
        int run = Inventory.Count(e => e.Class == "runnable");
        int tr = Inventory.Count(e => e.Class == "translate");
        int sc = Inventory.Count(e => e.Class == "script");
        Assert.Contains($"Totals: **{Inventory.Count} tests** — {run} runnable, {tr} translate, {sc} script.", doc);
    }

    /// <summary>The reference page of a reftest: its <c>href</c> is relative to the test file, or site-rooted.</summary>
    internal static string ResolveReference(ShadowTestEntry e)
    {
        string href = e.Reference;
        string rel = href.StartsWith('/')
            ? href[1..]
            : Path.GetRelativePath(Root, Path.GetFullPath(Path.Combine(Root, Path.GetDirectoryName(e.Path)!, href)));
        return Path.GetFullPath(Path.Combine(Root, rel));
    }
}
