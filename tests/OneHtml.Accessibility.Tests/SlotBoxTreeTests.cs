using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text.Json;
using RecursiveAI.OneHtml.Accessibility.Rendered;
using RecursiveAI.OneHtml.Css;
using Xunit;

namespace RecursiveAI.OneHtml.Accessibility.Tests;

/// <summary>
/// A slot that an author style gave a box (<c>display: block</c> or <c>inline-block</c>) is a generic container for the layout rules
/// (profile entry slot-with-box). The page is <c>testdata/rendered/pages/slotbox.html</c>, kept with Chrome's own tree.
/// </summary>
public sealed class SlotBoxTreeTests
{
    private static readonly string Dir = Path.Combine(TestPaths.TestData, "rendered", "captures", "slotbox");

    private static byte[] ReadGz(string name)
    {
        using FileStream f = File.OpenRead(Path.Combine(Dir, name + ".json.gz"));
        using var z = new GZipStream(f, CompressionMode.Decompress);
        using var ms = new MemoryStream();
        z.CopyTo(ms);
        return ms.ToArray();
    }

    private static (Document Doc, DocumentStyles Styles, RenderedFacts Facts) Load()
    {
        using JsonDocument dom = JsonDocument.Parse(ReadGz("dom"));
        string outer = dom.RootElement.GetProperty("outerHTML").GetString()!;
        string doctype = dom.RootElement.TryGetProperty("doctype", out JsonElement dt) && dt.ValueKind == JsonValueKind.String ? dt.GetString()! : string.Empty;
        Document doc = Document.Parse(doctype + outer);
        StyleContext context = StyleContext.Default.WithMedia(MediaFeatures.Default with { Width = 1280, Height = 800 });
        DocumentStyles styles = DocumentStyles.Create(doc, context, new StyleSourceOptions());
        DomSnapshotMapResult map = DomSnapshotAdapter.Map(DomSnapshot.Parse(ReadGz("snapshot")), doc, new DomSnapshotMapOptions { ViewportWidth = 1280, ViewportHeight = 800, Context = context });
        Assert.True(map.Succeeded, map.Refusal?.ToString());
        return (doc, styles, map.Facts!);
    }

    private static List<string> Outline(AxNode root)
    {
        var lines = new List<string>();
        var stack = new Stack<(AxNode Node, int Depth)>();
        stack.Push((root, 0));
        while (stack.Count > 0)
        {
            (AxNode n, int depth) = stack.Pop();
            if (!n.IsIgnored)
            {
                lines.Add(new string(' ', depth) + (n.InternalRole ?? n.Role));
            }

            for (int i = n.Children.Count - 1; i >= 0; i--)
            {
                stack.Push((n.Children[i], depth + (n.IsIgnored ? 0 : 1)));
            }
        }

        return lines;
    }

    private static List<string> ChromeOutline()
    {
        using JsonDocument ax = JsonDocument.Parse(ReadGz("ax"));
        JsonElement nodes = ax.RootElement.GetProperty("frames")[0].GetProperty("nodes");
        var byId = nodes.EnumerateArray().ToDictionary(n => n.GetProperty("nodeId").GetString()!, n => n, StringComparer.Ordinal);
        var lines = new List<string>();
        var stack = new Stack<(JsonElement Node, int Depth)>();
        stack.Push((nodes[0], 0));
        while (stack.Count > 0)
        {
            (JsonElement n, int depth) = stack.Pop();
            string role = n.GetProperty("role").GetProperty("value").GetString()!;
            if (role == "InlineTextBox")
            {
                continue;
            }

            bool ignored = n.TryGetProperty("ignored", out JsonElement ig) && ig.GetBoolean();
            if (!ignored)
            {
                lines.Add(new string(' ', depth) + role);
            }

            JsonElement[] kids = [.. n.GetProperty("childIds").EnumerateArray().Select(c => byId[c.GetString()!])];
            for (int i = kids.Length - 1; i >= 0; i--)
            {
                stack.Push((kids[i], depth + (ignored ? 0 : 1)));
            }
        }

        return lines;
    }

    [Fact]
    public void The_exposed_structure_with_facts_equals_Chromes()
    {
        (Document doc, DocumentStyles styles, RenderedFacts facts) = Load();
        AccessibilityTree tree = AccessibilityTree.Build(doc, styles, null, new AccessibilityOptions { Facts = facts });
        Assert.Equal(ChromeOutline(), Outline(tree.Root));
    }

    [Fact]
    public void A_slot_with_a_box_and_assigned_text_is_exposed_and_an_empty_one_has_no_node()
    {
        (Document doc, DocumentStyles styles, RenderedFacts facts) = Load();
        AccessibilityTree tree = AccessibilityTree.Build(doc, styles, null, new AccessibilityOptions { Facts = facts });
        var slots = new List<AxNode>();
        var stack = new Stack<AxNode>();
        stack.Push(tree.Root);
        while (stack.Count > 0)
        {
            AxNode n = stack.Pop();
            if (n.DomNode is { IsNull: false, IsElement: true } d && d.LocalName == "slot")
            {
                slots.Add(n);
            }

            foreach (AxNode c in n.Children)
            {
                stack.Push(c);
            }
        }

        // Of the six slots only the two that hold text and have a box are exposed generics; the empty ones with a box have no node, and the
        // slot with no box of its own (display: contents) is an ignored node.
        Assert.Equal(2, slots.Count(s => !s.IsIgnored && s.Role == "generic"));
        Assert.Equal(1, slots.Count(s => s.IsIgnored));
        Assert.Equal(3, slots.Count);
    }

    [Fact]
    public void Without_facts_a_slot_is_never_a_node_of_its_own()
    {
        (Document doc, DocumentStyles styles, _) = Load();
        AccessibilityTree tree = AccessibilityTree.Build(doc, styles);
        var stack = new Stack<AxNode>();
        stack.Push(tree.Root);
        while (stack.Count > 0)
        {
            AxNode n = stack.Pop();
            if (n.DomNode is { IsNull: false, IsElement: true } d && d.LocalName == "slot")
            {
                Assert.True(n.IsIgnored, "a slot is ignored when no facts say it has a box");
            }

            foreach (AxNode c in n.Children)
            {
                stack.Push(c);
            }
        }
    }
}
