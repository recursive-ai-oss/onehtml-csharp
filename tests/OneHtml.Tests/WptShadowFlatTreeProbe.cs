#if ONEHTML_SHADOW_API
// Compiled once the Shadow DOM members exist. To switch it on: add <DefineConstants>$(DefineConstants);ONEHTML_SHADOW_API</DefineConstants>
// to tests/OneHtml.Tests/OneHtml.Tests.csproj, build, and record every failing row of the runnable reftests in
// testdata/wpt/shadow/expectations.txt (see WptShadowExpectations); the probe is written against the member names agreed
// for the Shadow DOM model (Node.FlatFirstChild / FlatNextSibling / FlatParent) and DocumentStyles.GetStyle.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using RecursiveAI.OneHtml.Css;
using RecursiveAI.OneHtml.Dom;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Wpt;

public class WptShadowFlatTreeProbe
{
    private static readonly string[] Properties = ["color", "background-color", "display", "font-size", "font-weight", "visibility", "opacity"];

    public static IEnumerable<object[]> ScriptFreeReftests() =>
        WptShadowSuiteTests.Inventory.Where(e => e.Class == "runnable" && e.Kind == "reftest").Select(e => new object[] { e.Path });

    /// <summary>
    /// Text in flat-tree order with the computed style of its parent: what a viewer would see, without layout. A reftest of
    /// styles passes this check when the page and its reference show the same text with the same appearance.
    /// </summary>
    internal static List<string> Probe(Document doc)
    {
        DocumentStyles styles = DocumentStyles.Create(doc);
        var lines = new List<string>();
        var stack = new Stack<Node>();
        stack.Push(doc.Root);
        while (stack.Count > 0)
        {
            Node n = stack.Pop();
            if (n.Kind == NodeKind.Text)
            {
                string text = string.Join(' ', n.Data.ToString().Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
                Node parent = n.FlatParent;
                if (text.Length > 0 && parent.IsElement)
                {
                    ComputedStyle s = styles.GetStyle(parent);
                    if (s.GetPropertyValue("display") != "none")
                    {
                        lines.Add(text + " | " + string.Join(';', Properties.Select(p => s.GetPropertyValue(p))));
                    }
                }
                continue;
            }
            if (n.IsElement && styles.GetStyle(n).GetPropertyValue("display") == "none")
            {
                continue;
            }
            var kids = new List<Node>();
            for (Node c = n.FlatFirstChild; !c.IsNull; c = c.FlatNextSibling)
            {
                kids.Add(c);
            }
            for (int i = kids.Count - 1; i >= 0; i--)
            {
                stack.Push(kids[i]);
            }
        }
        return lines;
    }

    [Theory]
    [MemberData(nameof(ScriptFreeReftests))]
    public void Page_and_reference_show_the_same_styled_text(string path)
    {
        ShadowTestEntry e = WptShadowSuiteTests.Inventory.Single(x => x.Path == path);
        List<string> page = Probe(Document.Parse(File.ReadAllBytes(Path.Combine(WptShadowSuiteTests.Root, path))));
        List<string> reference = Probe(Document.Parse(File.ReadAllBytes(WptShadowSuiteTests.ResolveReference(e))));
        bool same = page.SequenceEqual(reference, StringComparer.Ordinal);
        string? known = WptShadowExpectations.Reason(path);
        if (known is not null)
        {
            Assert.False(same, $"{path} now passes: remove its line from expectations.txt");
            return;
        }
        Assert.True(same, $"{path}\n  page: {string.Join(" / ", page)}\n  ref:  {string.Join(" / ", reference)}");
    }
}

/// <summary>Known failures, one per line in <c>testdata/wpt/shadow/expectations.txt</c>: path, a tab, the reason.</summary>
internal static class WptShadowExpectations
{
    private static readonly Dictionary<string, string> Known = Load();

    private static Dictionary<string, string> Load()
    {
        var d = new Dictionary<string, string>(StringComparer.Ordinal);
        string file = Path.Combine(WptShadowSuiteTests.Root, "expectations.txt");
        if (File.Exists(file))
        {
            foreach (string line in File.ReadAllLines(file).Where(l => l.Length > 0 && l[0] != '#'))
            {
                int tab = line.IndexOf('\t', StringComparison.Ordinal);
                d[line[..tab]] = line[(tab + 1)..];
            }
        }
        return d;
    }

    public static string? Reason(string path) => Known.TryGetValue(path, out string? r) ? r : null;
}
#endif
