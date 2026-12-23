using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using RecursiveAI.OneHtml.Css;
using RecursiveAI.OneHtml.Selectors;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Style;

/// <summary>
/// <c>:hover</c> and <c>:active</c> for boxes in the top layer, against a browser's answers recorded over pages with dialogs and popovers
/// shown in different orders (<c>testdata/chrome/top-layer-hover-155.json</c>, made by <c>tools/chrome-env/top-layer-hover.mjs</c>): the
/// chain from the pointer's element ends at the first element in the top layer, and does not reach the page behind it.
/// </summary>
public sealed class TopLayerHoverTests
{
    private const string Sheet = "<style>:hover{outline-offset:3px}:active{outline-offset:5px}</style>";

    private static readonly string Path = System.IO.Path.Combine(TestPaths.TestData, "chrome", "top-layer-hover-155.json");

    public static IEnumerable<object[]> Scenarios()
    {
        using JsonDocument j = JsonDocument.Parse(File.ReadAllText(Path));
        foreach (JsonElement s in j.RootElement.GetProperty("scenarios").EnumerateArray())
        {
            yield return [s.GetProperty("name").GetString()!];
        }
    }

    [Theory]
    [MemberData(nameof(Scenarios))]
    public void Hover_and_active_chains_match_the_recorded_browser(string name)
    {
        using JsonDocument j = JsonDocument.Parse(File.ReadAllText(Path));
        JsonElement s = j.RootElement.GetProperty("scenarios").EnumerateArray().First(e => e.GetProperty("name").GetString() == name);
        string html = s.GetProperty("html").GetString()!.Replace("<html>", "<html><head>" + Sheet + "</head>", StringComparison.Ordinal);
        string[] setup = [.. s.GetProperty("setup").EnumerateArray().Select(e => e.GetString()!)];
        int checkedProbes = 0;
        foreach (JsonElement r in s.GetProperty("result").EnumerateArray())
        {
            // Over a ::backdrop the browser names the dialog as the hit but matches nothing: the host passes no hovered element then.
            string from = r.GetProperty("from").GetString()!;
            if (from is "hidden" || !r.TryGetProperty("hover", out JsonElement h) || h.GetString() is not { Length: > 0 } hover)
            {
                continue;
            }

            string active = r.GetProperty("active").GetString()!;
            foreach (bool hoverFirst in new[] { false, true })
            {
                Document doc = Document.Parse(html);
                LiveDocumentStyles live = LiveDocumentStyles.Create(DocumentStyles.Create(doc));
                Node target = from == "html" ? doc.DocumentElement : doc.GetElementById(from);
                Assert.False(target.IsNull);
                if (hoverFirst)
                {
                    live.ApplyState(ElementStateChange.Hover(target).WithActive(target));
                }

                live.ApplyFormState(Steps(doc, setup));
                if (!hoverFirst)
                {
                    live.ApplyState(ElementStateChange.Hover(target).WithActive(target));
                }

                string where = $"{name} {r.GetProperty("probe").GetString()} hoverFirst={hoverFirst}";
                DocumentStyles fresh = DocumentStyles.Create(doc, live.GetContext());
                foreach (Node e in doc.Root.DescendantElements.Where(e => e.LocalName is "html" or "body" || e.GetAttribute("id") is { Length: > 0 }))
                {
                    string label = e.GetAttribute("id") is { Length: > 0 } id ? id : e.LocalName;
                    string offset = live.GetStyle(e).GetPropertyValue("outline-offset");
                    Assert.True(hover.Split(' ').Contains(label) == (offset is "3px" or "5px"), $"{where}: {label} hover, outline-offset {offset}");
                    Assert.True(active.Split(' ').Contains(label) == (offset == "5px"), $"{where}: {label} active, outline-offset {offset}");
                    Assert.Null(live.GetStyle(e).FirstComputedDifference(fresh.GetStyle(e)));
                }

                checkedProbes++;
            }
        }

        Assert.True(checkedProbes > 0);
    }

    private static FormStateChange[] Steps(Document doc, string[] setup)
    {
        var list = new List<FormStateChange>();
        foreach (string step in setup)
        {
            int c = step.IndexOf(':', StringComparison.Ordinal);
            string verb = step[..c];
            Node n = doc.GetElementById(step[(c + 2)..]);
            switch (verb)
            {
                case "modal": list.Add(FormStateChange.Modal(n, true)); break;
                case "popover": list.Add(FormStateChange.PopoverOpen(n, true)); break;
                case "close": list.Add(FormStateChange.Modal(n, false)); break;
                case "hide": list.Add(FormStateChange.PopoverOpen(n, false)); break;
            }
        }

        return [.. list];
    }
}
