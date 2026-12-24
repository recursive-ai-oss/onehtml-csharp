// What one rule inserted into a sheet costs, two ways, alternating in one process: parsing the sheet's new text, as a host without
// InsertRule does, and Stylesheet.InsertRule. Then the same followed by what reads the whole sheet: its tree, and a restyle.
using System;
using System.Diagnostics;
using System.Linq;
using System.Text;
using RecursiveAI.OneHtml.Css;
using RecursiveAI.OneHtml.Mutation;

const string Rule = ".added > a:hover { margin: 0 4px; color: rgb(0, 128, 0) }";

static string Css(int i) => $".c{i} .item > a:hover, #n{i}[data-k] {{ margin: {i % 9}px 2px; color: #333; font-weight: 600 }}";

static (double Ms, double Kb) Once(Action action)
{
    long bytes = GC.GetAllocatedBytesForCurrentThread();
    long start = Stopwatch.GetTimestamp();
    action();
    return (Stopwatch.GetElapsedTime(start).TotalMilliseconds, (GC.GetAllocatedBytesForCurrentThread() - bytes) / 1024.0);
}

static void Row(string name, int runs, Action before, Action after)
{
    var old = new (double Ms, double Kb)[runs];
    var now = new (double Ms, double Kb)[runs];
    for (int i = -3; i < runs; i++)
    {
        (double, double) a = Once(before), b = Once(after);
        if (i >= 0)
        {
            (old[i], now[i]) = (a, b);
        }
    }

    static (double, double) Median((double Ms, double Kb)[] r) => (r.Select(x => x.Ms).Order().ElementAt(r.Length / 2), r.Select(x => x.Kb).Order().ElementAt(r.Length / 2));
    (double oldMs, double oldKb) = Median(old);
    (double nowMs, double nowKb) = Median(now);
    Console.WriteLine($"{name,-34} before {oldMs,9:F3} ms {oldKb,10:F0} KB   after {nowMs,9:F3} ms {nowKb,10:F0} KB");
}

foreach (int count in new[] { 100, 1000, 8000 })
{
    string[] rules = Enumerable.Range(0, count).Select(Css).ToArray();
    string text = string.Join('\n', rules) + "\n";
    Stylesheet parsed = Stylesheet.Parse(text);
    Stylesheet listed = parsed.InsertRule("x{}", count);
    (double firstMs, double firstKb) = Once(() => Stylesheet.Parse(text).InsertRule(Rule, count));
    (double parseMs, _) = Once(() => Stylesheet.Parse(text));
    Console.WriteLine($"{count} rules ({text.Length} characters): first insertion into a parsed sheet, its parse taken off: {firstMs - parseMs:F3} ms");
    foreach ((string where, int index) in new[] { ("end", count), ("start", 0), ("middle", count / 2) })
    {
        int offset = index == count ? text.Length : index == 0 ? 0 : text.IndexOf(rules[index], StringComparison.Ordinal);
        Row($"{count} {where}", 41, () => _ = Stylesheet.Parse(string.Concat(text.AsSpan(0, offset), Rule, "\n", text.AsSpan(offset))), () => _ = listed.InsertRule(Rule, index));
        Row($"{count} {where}, then the tree", 41, () => _ = Stylesheet.Parse(string.Concat(text.AsSpan(0, offset), Rule, "\n", text.AsSpan(offset))).Tree, () => _ = listed.InsertRule(Rule, index).Tree);
    }

    // A restyle after one insertion at the end, on a page of 2,000 elements.
    var html = new StringBuilder("<!doctype html><style id=s></style><body>");
    for (int i = 0; i < 1000; i++)
    {
        html.Append("<div class=item><a>t</a></div>");
    }

    Action Restyler(Func<int, ElementSheet> sheet)
    {
        MutableDocument document = MutableDocument.Parse(html.ToString());
        MutableNode style = document.GetElementById("s");
        style.OwnSheet = sheet(0);
        DocumentCommit commit = document.Commit();
        DocumentStyles styles = DocumentStyles.Create(commit.Snapshot.Document, null, document.CreateStyleSourceOptions(commit.Snapshot));
        styles.ComputeAll();
        int step = 0;
        return () =>
        {
            style.OwnSheet = sheet(++step);
            styles = styles.Restyle(document.Commit()).Styles;
        };
    }

    // The restyle two ways, then with the whole-sheet parse or copy done beforehand, to show what the restyle itself costs.
    var whole = new StringBuilder(text);
    Stylesheet growing = listed;
    Row($"{count} end, then a restyle", 31,
        Restyler(step => ElementSheet.FromText(step == 0 ? whole.ToString() : whole.Append(Rule).Append('\n').ToString())),
        Restyler(step => ElementSheet.FromSheet(step == 0 ? growing : growing = growing.InsertRule(Rule, growing.CountRules()))));

    var longer = new StringBuilder(text);
    var parses = Enumerable.Range(0, 35).Select(step => Stylesheet.Parse(step == 0 ? longer.ToString() : longer.Append(Rule).Append('\n').ToString())).ToArray();
    var mutations = new Stylesheet[35];
    mutations[0] = listed;
    for (int i = 1; i < mutations.Length; i++)
    {
        mutations[i] = mutations[i - 1].InsertRule(Rule, mutations[i - 1].CountRules());
        _ = mutations[i].Tree;
    }

    Row($"{count} restyle alone, parse | mutated", 31, Restyler(step => ElementSheet.FromSheet(parses[step])), Restyler(step => ElementSheet.FromSheet(mutations[step])));
}

string[] thousand = Enumerable.Range(0, 1000).Select(Css).ToArray();
Row("1000 insertions into an empty sheet", 5,
    () =>
    {
        var text = new StringBuilder();
        foreach (string rule in thousand)
        {
            _ = Stylesheet.Parse(text.Append(rule).Append('\n').ToString());
        }
    },
    () =>
    {
        Stylesheet sheet = Stylesheet.Parse(string.Empty);
        for (int i = 0; i < thousand.Length; i++)
        {
            sheet = sheet.InsertRule(thousand[i], i);
        }

        _ = sheet.Tree;
    });
