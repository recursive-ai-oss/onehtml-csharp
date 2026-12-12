using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text;
using RecursiveAI.OneHtml;
using RecursiveAI.OneHtml.Accessibility;
using RecursiveAI.OneHtml.Css;
using RecursiveAI.OneHtml.Mutation;

// What a screen reader's first look costs on a large page: building the accessibility tree, reading the root and the first
// rows, and walking everything. Usage: AxBuildCost [rows ...]   (default 1000 20000 100000, then a page of about 400000 nodes)
// AXEAGER=1 builds every tree all at once, for comparison.
AccessibilityOptions Options = Environment.GetEnvironmentVariable("AXEAGER") == "1" ? new AccessibilityOptions { LazyBuildThreshold = int.MaxValue } : new AccessibilityOptions();
int[] sizes = args.Length > 0 ? args.Select(int.Parse).ToArray() : [1000, 20000, 100000];
Console.WriteLine("page            nodes   build  first20  fullwalk (ms, median of 3)   firstEdit lastEdit (ms, update after the first look, then the next)");
foreach (int rows in sizes)
{
    Run(Options, "table " + rows, Table(rows));
}

if (args.Length == 0)
{
    Run(Options, "page ~400k", Table(50_000));
}

static string Table(int rows)
{
    var sb = new StringBuilder("<!DOCTYPE html><html><head><title>Bench</title></head><body><h1>Report</h1><table><caption>Rows</caption><thead><tr><th>Id</th><th>Name</th><th>Link</th></tr></thead><tbody>");
    for (int i = 0; i < rows; i++)
    {
        sb.Append("<tr><td>").Append(i).Append("</td><td").Append(i == rows / 2 ? " id=cell" : "").Append(">Name ").Append(i).Append("</td><td><a href=\"/p/").Append(i).Append("\">Open ").Append(i).Append("</a></td></tr>");
    }

    return sb.Append("</tbody></table></body></html>").ToString();
}

static void Run(AccessibilityOptions Options, string label, string html)
{
    Document doc = Document.Parse(html);
    DocumentStyles styles = DocumentStyles.Create(doc);
    (double firstEdit, double nextEdit) = Edits(Options, html);
    var build = new double[3];
    var first = new double[3];
    var walk = new double[3];
    int count = 0;
    for (int rep = 0; rep < 3; rep++)
    {
        var sw = Stopwatch.StartNew();
        AccessibilityTree tree = AccessibilityTree.Build(doc, styles, null, Options);
        build[rep] = sw.Elapsed.TotalMilliseconds;
        sw.Restart();
        long sink = Touch(tree.Root, 0, 20);
        first[rep] = sw.Elapsed.TotalMilliseconds;
        sw.Restart();
        count = tree.Nodes.Count;
        foreach (AxNode n in tree.Nodes)
        {
            sink += Read(n);
        }

        walk[rep] = sw.Elapsed.TotalMilliseconds;
        GC.KeepAlive(sink);
    }

    Console.WriteLine($"{label,-14} {count,7} {Median(build),7:F0} {Median(first),8:F1} {Median(walk),9:F0}   {firstEdit,9:F1} {nextEdit,8:F1}");
}

// A person edits the page after a first look: the update that follows the first look, and the one after it, each with the changed node read back.
static (double, double) Edits(AccessibilityOptions Options, string html)
{
    MutableDocument doc = MutableDocument.Parse(html);
    WorkingSnapshot snap = doc.Snapshot();
    DocumentStyles styles = DocumentStyles.Create(snap.Document);
    AccessibilityTree tree = AccessibilityTree.Build(snap.Document, styles, null, Options);
    Touch(tree.Root, 0, 20);
    MutableNode cell = doc.GetElementById("cell");
    var t = new double[2];
    for (int i = 0; i < 2; i++)
    {
        cell.FirstChild.SetData("changed " + i);
        DocumentCommit c = doc.Commit();
        var sw = Stopwatch.StartNew();
        RestyleResult rr = styles.Restyle(c);
        AxUpdate u = tree.UpdateWithChanges(c, rr);
        AxNode probe = u.Changes.Changed.Count > 0 ? u.Changes.Changed[^1].After : u.Tree.Root;
        _ = Read(probe);
        t[i] = sw.Elapsed.TotalMilliseconds;
        styles = rr.Styles;
        tree = u.Tree;
    }

    return (t[0], t[1]);
}

// The root, its first levels, and the first rows of the first table: what a client reads on first contact.
static long Touch(AxNode n, int depth, int rows)
{
    long sink = Read(n);
    int shown = 0;
    foreach (AxNode c in n.Children)
    {
        if (n.Role == "rowgroup" && ++shown > rows)
        {
            break;
        }

        sink += Touch(c, depth + 1, rows);
    }

    return sink;
}

static long Read(AxNode n) =>
    n.Role.Length + n.Name.Value.Length + n.Description.Value.Length + (n.IsIgnored ? 1 : 0) + n.Id + (n.States.RowIndex ?? 0) + (n.States.ColIndex ?? 0) + (n.States.RowCount ?? 0) + (n.Focus.IsFocusable ? 1 : 0) + n.Relations.Count;

static double Median(double[] v)
{
    double[] s = [.. v];
    Array.Sort(s);
    return s[s.Length / 2];
}
