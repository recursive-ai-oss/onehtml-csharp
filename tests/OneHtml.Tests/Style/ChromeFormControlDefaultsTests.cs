using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using RecursiveAI.OneHtml.Css;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Style;

/// <summary>
/// The user-agent style of form controls as Chrome for Testing 156.0.8078.47 computes it (Linux, headless, light colours): the platform control font, the
/// borders, padding, backgrounds and cursors of buttons, fields, selects and range, check and colour controls, enabled, disabled and read-only. The page is
/// <c>testdata/chrome/form-controls.html</c> and the values are what <c>tools/components/computed-dump.py</c> read from Chrome for each element with an id.
/// </summary>
public class ChromeFormControlDefaultsTests
{
    // (element, property) pairs where the library still differs from Chrome, with the reason; everything else listed in the file must be equal.
    private static readonly HashSet<string> Known =
    [
        // A hidden input is not rendered (display: none), so its border colours keep the specified currentcolor; Chrome resolves them to the text colour.
        "hidden border-left-color",
        "hidden border-top-color",
    ];

    private static List<string> Differences()
    {
        string dir = Path.Combine(TestPaths.TestData, "chrome");
        DocumentStyles styles = CascadeTests.Styles(File.ReadAllText(Path.Combine(dir, "form-controls.html")));
        using JsonDocument expected = JsonDocument.Parse(File.ReadAllText(Path.Combine(dir, "form-controls.expected.json")));
        var diffs = new List<string>();
        foreach (JsonProperty el in expected.RootElement.EnumerateObject())
        {
            ComputedStyle style = styles.GetStyle(styles.Document.GetElementById(el.Name));
            foreach (JsonProperty p in el.Value.EnumerateObject())
            {
                string ours = style.GetComputedValue(p.Name);
                if (ours != p.Value.GetString())
                {
                    diffs.Add(el.Name + " " + p.Name + " ours=" + ours + " chrome=" + p.Value.GetString());
                }
            }
        }

        return diffs;
    }

    [Fact]
    public void Form_controls_compute_as_Chrome_does()
    {
        List<string> diffs = Differences().FindAll(d => !Known.Contains(d.Substring(0, d.IndexOf(" ours=", System.StringComparison.Ordinal))));
        Assert.True(diffs.Count == 0, diffs.Count + " differences:\n" + string.Join("\n", diffs));
    }
}
