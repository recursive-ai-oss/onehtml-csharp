using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using RecursiveAI.OneHtml.Css;
using Xunit;

namespace RecursiveAI.OneHtml.Accessibility.Tests;

/// <summary>
/// The role, name, value, states and properties of every input type and the other form controls, against what Chrome's
/// <c>Accessibility.getFullAXTree</c> returned for <c>testdata/chrome/ax-input-types.html</c>
/// (<c>tools/ax-probe/probe.py</c> writes the capture), and per type against the HTML-AAM and HTML mappings.
/// </summary>
public sealed class InputTypeTreeTests
{
    private static readonly string[] ControlRoles =
    [
        "textbox", "searchbox", "spinbutton", "slider", "combobox", "listbox", "checkbox", "radio", "button", "progressbar", "meter",
        "Date", "InputTime", "DateTime", "ColorWell",
    ];

    // Roles whose children are the browser's own parts (the fields of a date, the picker button); they are not page content.
    private static readonly string[] OpaqueRoles = ["Date", "InputTime", "DateTime", "ColorWell", "combobox", "listbox"];

    private static readonly string[] Compared =
    [
        "invalid", "disabled", "checked", "readonly", "required", "multiline", "editable", "valuemin", "valuemax", "valuetext",
        "hasPopup", "autocomplete", "multiselectable", "orientation", "focusable", "expanded",
    ];

    private static (Document Doc, AccessibilityTree Tree) Build(string html)
    {
        Document doc = Document.Parse(html);
        return (doc, AccessibilityTree.Build(doc, DocumentStyles.Create(doc), null, null));
    }

    private static AxNode Find(Document doc, AccessibilityTree tree, string selector) =>
        tree.Find(doc.Root.QuerySelector(selector)) ?? throw new InvalidOperationException("not in the tree: " + selector);

    private static string Page(string name) => File.ReadAllText(Path.Combine(TestPaths.TestData, "chrome", name));

    /// <summary>The controls of a getFullAXTree node list in document order, one line each: role, name, value, then the compared properties.</summary>
    private static List<string> Controls(JsonElement nodes)
    {
        var byId = new Dictionary<string, JsonElement>();
        foreach (JsonElement n in nodes.EnumerateArray())
        {
            byId[n.GetProperty("nodeId").GetString()!] = n;
        }

        var lines = new List<string>();
        void Walk(JsonElement n)
        {
            string role = n.GetProperty("role").GetProperty("value").GetString()!;
            bool ignored = n.TryGetProperty("ignored", out JsonElement ig) && ig.GetBoolean();
            bool control = !ignored && ControlRoles.Contains(role, StringComparer.Ordinal);
            if (control)
            {
                lines.Add(Describe(n, role));
            }

            if (control && OpaqueRoles.Contains(role, StringComparer.Ordinal))
            {
                return;
            }

            if (n.TryGetProperty("childIds", out JsonElement kids))
            {
                foreach (JsonElement c in kids.EnumerateArray())
                {
                    if (byId.TryGetValue(c.GetString()!, out JsonElement child))
                    {
                        Walk(child);
                    }
                }
            }
        }

        Walk(nodes[0]);
        return lines;
    }

    private static string Describe(JsonElement n, string role)
    {
        string name = n.TryGetProperty("name", out JsonElement nm) ? nm.GetProperty("value").GetString() ?? string.Empty : string.Empty;

        // Chrome leaves an empty value out; the export writes it as an empty string, which says the same.
        string value = n.TryGetProperty("value", out JsonElement v) && v.GetProperty("value").ToString() is { Length: > 0 } text ? text : "-";
        var props = new SortedDictionary<string, string>(StringComparer.Ordinal);
        if (n.TryGetProperty("properties", out JsonElement ps))
        {
            foreach (JsonElement p in ps.EnumerateArray())
            {
                string key = p.GetProperty("name").GetString()!;
                if (Compared.Contains(key, StringComparer.Ordinal))
                {
                    string flag = p.GetProperty("value").GetProperty("value").ToString().ToLowerInvariant();

                    // Chrome states these as false; the export leaves a false one out, which says the same.
                    // An empty value text is the same as none.
                    if (flag.Length == 0 || flag == "false" && key is "invalid" or "multiline" or "readonly" or "required")
                    {
                        continue;
                    }

                    props[key] = flag;
                }
            }
        }

        return $"{role} \"{name}\" value={value} " + string.Join(' ', props.Select(kv => kv.Key + "=" + kv.Value));
    }

    [Fact]
    public void Every_input_type_matches_the_Chrome_capture()
    {
        string html = Page("ax-input-types.html");
        (Document _, AccessibilityTree tree) = Build(html);
        using JsonDocument ours = JsonDocument.Parse(tree.ToChromeJson());
        using JsonDocument chrome = JsonDocument.Parse(Page("ax-input-types.chrome.json"));

        List<string> expected = Controls(chrome.RootElement);
        List<string> actual = Controls(ours.RootElement.GetProperty("nodes"));
        Assert.True(expected.Count >= 30);
        Assert.Equal(string.Join('\n', expected), string.Join('\n', actual));
    }

    [Theory]
    [InlineData("time", "13:45", "InputTime", "13:45")]
    [InlineData("time", "13:45:30", "InputTime", "13:45:30")]
    [InlineData("time", "25:00", "InputTime", "")]
    [InlineData("month", "2026-12", "DateTime", "2026-12")]
    [InlineData("month", "2026-13", "DateTime", "")]
    [InlineData("week", "2026-W50", "DateTime", "2026-W50")]
    [InlineData("week", "2026-W54", "DateTime", "")]
    [InlineData("datetime-local", "2026-12-11T13:45", "DateTime", "2026-12-11T13:45")]
    [InlineData("datetime-local", "2026-12-11 13:45", "DateTime", "2026-12-11T13:45")]
    [InlineData("datetime-local", "2026-12-11", "DateTime", "")]
    [InlineData("date", "2026-12-11", "Date", "2026-12-11")]
    [InlineData("date", "2026-02-31", "Date", "")]
    [InlineData("color", "#FF8800", "ColorWell", "#ff8800")]
    public void Date_time_and_colour_inputs_have_their_role_and_state_their_valid_value(string type, string value, string role, string expected)
    {
        (Document doc, AccessibilityTree tree) = Build($"<label for=i>Field</label><input id=i type=\"{type}\" value=\"{value}\">");
        AxNode n = Find(doc, tree, "#i");
        Assert.False(n.IsIgnored);
        Assert.Equal(role, n.InternalRole);
        Assert.Equal("Field", n.Name.Value);
        Assert.Equal(expected, n.States.Value);
        Assert.True(n.Focus.IsFocusable);
    }

    [Theory]
    [InlineData("text", "textbox")]
    [InlineData("search", "searchbox")]
    [InlineData("tel", "textbox")]
    [InlineData("url", "textbox")]
    [InlineData("email", "textbox")]
    [InlineData("password", "textbox")]
    [InlineData("number", "spinbutton")]
    [InlineData("range", "slider")]
    [InlineData("checkbox", "checkbox")]
    [InlineData("radio", "radio")]
    [InlineData("file", "button")]
    [InlineData("submit", "button")]
    [InlineData("reset", "button")]
    [InlineData("button", "button")]
    [InlineData("image", "button")]
    public void Other_input_types_map_to_their_html_aam_role(string type, string role)
    {
        (Document doc, AccessibilityTree tree) = Build($"<input id=i type=\"{type}\" aria-label=\"L\" alt=\"A\">");
        AxNode n = Find(doc, tree, "#i");
        Assert.False(n.IsIgnored);
        Assert.Equal(role, n.Role);
        Assert.Null(n.InternalRole);
    }

    [Fact]
    public void A_hidden_input_is_not_in_the_tree()
    {
        (Document doc, AccessibilityTree tree) = Build("<input id=i type=hidden value=x>");
        Assert.True(tree.Find(doc.Root.QuerySelector("#i")) is null or { IsIgnored: true });
    }

    [Fact]
    public void Number_and_range_state_their_bounds_and_value()
    {
        (Document doc, AccessibilityTree tree) = Build("<input id=n type=number min=1 max=10 value=4 aria-label=N><input id=r type=range min=0 max=20 value=5 aria-label=R>");
        AxStates n = Find(doc, tree, "#n").States;
        Assert.Equal((1d, 10d, 4d), (n.ValueMin, n.ValueMax, n.ValueNow));
        AxStates r = Find(doc, tree, "#r").States;
        Assert.Equal((0d, 20d, 5d), (r.ValueMin, r.ValueMax, r.ValueNow));
    }

    [Fact]
    public void A_required_empty_date_is_invalid_and_does_not_state_required()
    {
        (Document doc, AccessibilityTree tree) = Build("<input id=i type=date required aria-label=D>");
        using JsonDocument export = JsonDocument.Parse(tree.ToChromeJson());
        AxNode n = Find(doc, tree, "#i");
        string? invalid = null;
        bool hasRequired = false;
        foreach (JsonElement p in export.RootElement.GetProperty("nodes")[n.Id].GetProperty("properties").EnumerateArray())
        {
            switch (p.GetProperty("name").GetString())
            {
                case "invalid":
                    invalid = p.GetProperty("value").GetProperty("value").ToString();
                    break;
                case "required":
                    hasRequired = true;
                    break;
            }
        }

        Assert.Equal("true", invalid);
        Assert.False(hasRequired);
    }
}
