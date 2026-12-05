using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using RecursiveAI.OneHtml.Events;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Events;

/// <summary>
/// Runs the tests of the Shadow DOM pages that use <c>createTestTree</c> and <c>dispatchEventWithLog</c>
/// (<c>resources/shadow-dom.js</c>) from the vendored files: the fixture markup becomes a document with declarative shadow
/// roots (a template's id labels its root), each test's dispatch is repeated here, and the log of
/// [currentTarget, target, relatedTarget, composedPath(), phase] must equal the page's expectation.
/// </summary>
public class WptEventLogPageTests
{
    private static readonly string Dir = Path.Combine(TestPaths.TestData, "wpt", "shadow", "shadow-dom");

    private static object? ParseLiteral(string s, ref int i, Dictionary<string, object?> vars)
    {
        while (char.IsWhiteSpace(s[i]))
        {
            i++;
        }

        if (s[i] == '[')
        {
            i++;
            var list = new List<object?>();
            while (true)
            {
                while (char.IsWhiteSpace(s[i]) || s[i] == ',')
                {
                    i++;
                }

                if (s[i] == ']')
                {
                    i++;
                    return list;
                }

                list.Add(ParseLiteral(s, ref i, vars));
            }
        }

        if (s[i] is '\'' or '"')
        {
            char q = s[i++];
            int start = i;
            while (s[i] != q)
            {
                i++;
            }

            return s.Substring(start, i++ - start);
        }

        int st = i;
        while (i < s.Length && (char.IsLetterOrDigit(s[i]) || s[i] == '_'))
        {
            i++;
        }

        string id = s.Substring(st, i - st);
        return id == "null" ? null : vars[id];
    }

    private static string Label(MutableNode n, Dictionary<ulong, string> rootIds)
    {
        if (n.Kind == NodeKind.ShadowRoot)
        {
            return rootIds.TryGetValue(n.Key, out string? r) ? r : string.Empty;
        }

        if (n.Kind == NodeKind.Document)
        {
            return "undefined";
        }

        string? id = n.GetAttribute("id");
        return string.IsNullOrEmpty(id) ? n.LocalName.ToUpperInvariant() : id;
    }

    private static string Label(EventTargetRef t, Dictionary<ulong, string> rootIds) => t.IsHost ? "window" : Label(t.Node, rootIds);

    [Theory]
    [InlineData("event-composed-path.html")]
    [InlineData("event-composed-path-with-related-target.html")]
    [InlineData("event-dispatch-order.tentative.html")]
    public void Logs_match_the_page(string file)
    {
        string path = Path.Combine(Dir, file);
        string source = File.ReadAllText(path);
        string markup = Regex.Replace(source, @"<script\b.*?</script>", string.Empty, RegexOptions.Singleline | RegexOptions.IgnoreCase);
        var templateIds = Regex.Matches(markup, @"<template\b([^>]*)>").Select(m => Regex.Match(m.Groups[1].Value, @"\bid=[""']?([\w-]+)").Groups[1].Value).ToList();
        markup = WptFocusNavigationTests.ConvertTemplates(markup);
        string script = WptFocusNavigationTests.Script(path);
        int tests = 0;
        foreach (Match block in Regex.Matches(script, @"test\(\(\) => \{(.*?)\n\}, ['""`](.*?)['""`]\);", RegexOptions.Singleline))
        {
            string body = block.Groups[1].Value;
            Match call = Regex.Match(body, @"dispatchEventWithLog\((\w+),\s*(\w+)\.(\w+),\s*new (\w+)\('([^']+)',\s*\{([^}]*)\}\)(,\s*\{\s*capture:\s*true\s*\})?\)");
            Match expectAt = Regex.Match(body, @"assert_event_path_equals\(log,\s*");
            if (!call.Success || !expectAt.Success)
            {
                continue;
            }

            // A fresh clone of the page for each test: createTestTree clones the container and attaches its templates.
            MutableDocument d = MutableDocument.Parse(markup);
            var rootIds = new Dictionary<ulong, string>();
            int next = 0;
            WorkingSnapshot snap = d.Snapshot();
            var stack = new Stack<Node>();
            stack.Push(snap.Document.Root);
            while (stack.Count > 0)
            {
                Node n = stack.Pop();
                var kids = new List<Node>();
                if (n.IsElement && !n.ShadowRoot.IsNull)
                {
                    rootIds[snap.ToMutable(n.ShadowRoot).Key] = templateIds[next++];
                    kids.Add(n.ShadowRoot);
                }

                for (Node c = n.FirstChild; !c.IsNull; c = c.NextSibling)
                {
                    kids.Add(c);
                }

                for (int k = kids.Count - 1; k >= 0; k--)
                {
                    stack.Push(kids[k]);
                }
            }

            // The nodes createTestTree returns: every element with an id inside the container, every root with an id, and the container.
            var vars = new Dictionary<string, MutableNode>();
            foreach (Match tree in Regex.Matches(body, @"let (\w+) = createTestTree\((\w+)\);"))
            {
                MutableNode container = EV.In(d, tree.Groups[2].Value);
                var byLabel = new Dictionary<string, MutableNode>();
                var work = new Stack<MutableNode>();
                work.Push(container);
                while (work.Count > 0)
                {
                    MutableNode n = work.Pop();
                    string? id = n.Kind == NodeKind.Element ? n.GetAttribute("id") : null;
                    if (!string.IsNullOrEmpty(id))
                    {
                        byLabel[id] = n;
                    }

                    if (n.Kind == NodeKind.Element && !n.ShadowRoot.IsNull)
                    {
                        MutableNode r = n.ShadowRoot;
                        if (rootIds.TryGetValue(r.Key, out string? rid) && rid.Length > 0)
                        {
                            byLabel[rid] = r;
                        }

                        work.Push(r);
                    }

                    for (MutableNode c = n.FirstChild; !c.IsNull; c = c.NextSibling)
                    {
                        work.Push(c);
                    }
                }

                container.Remove();
                foreach ((string label, MutableNode node) in byLabel)
                {
                    vars[tree.Groups[1].Value + "." + label] = node;
                }
            }

            string nodesVar = call.Groups[1].Value;
            MutableNode target = vars[nodesVar + "." + call.Groups[3].Value];
            bool bubbles = Regex.IsMatch(call.Groups[6].Value, @"bubbles:\s*true");
            bool composed = Regex.IsMatch(call.Groups[6].Value, @"composed:\s*true");
            DomEvent e = call.Groups[4].Value switch
            {
                "Event" => new DomEvent(call.Groups[5].Value, bubbles, false, composed),
                "FocusEvent" => new FocusEvent(call.Groups[5].Value, bubbles, false, composed),
                _ => new MouseEvent(call.Groups[5].Value, bubbles, false, composed),
            };
            Match rel = Regex.Match(call.Groups[6].Value, @"relatedTarget:\s*(\w+)\.(\w+)");
            if (rel.Success)
            {
                e.RelatedTarget = vars[rel.Groups[1].Value + "." + rel.Groups[2].Value];
            }

            // Listeners on every returned node and its ancestors that have an id, as the helper attaches them.
            var log = new List<List<object?>>();
            var attached = new HashSet<ulong>();
            bool capture = call.Groups[7].Success;
            foreach (MutableNode start in vars.Where(kv => kv.Key.StartsWith(nodesVar + ".", StringComparison.Ordinal)).Select(kv => kv.Value))
            {
                for (MutableNode n = start; !n.IsNull; n = n.Parent)
                {
                    string lab = Label(n, rootIds);
                    bool hasId = n.Kind == NodeKind.ShadowRoot ? rootIds.GetValueOrDefault(n.Key, string.Empty).Length > 0 : !string.IsNullOrEmpty(n.GetAttribute("id"));
                    if (!hasId || !attached.Add(n.Key))
                    {
                        continue;
                    }

                    string id = lab;
                    EventCallback Make(string phase) => ev =>
                    {
                        var row = new List<object?>
                        {
                            id,
                            Label(ev.Target, rootIds),
                            ev.RelatedTarget.IsNull ? null : Label(ev.RelatedTarget, rootIds),
                            ev.ComposedPath().Select(x => (object?)Label(x, rootIds)).ToList(),
                        };
                        if (capture)
                        {
                            row.Add(phase);
                        }

                        log.Add(row);
                    };
                    if (capture)
                    {
                        n.AddEventListener(e.Type, Make("capture"), ListenerOptions.ForCapture(true));
                        n.AddEventListener(e.Type, Make("non-capture"));
                    }
                    else
                    {
                        n.AddEventListener(e.Type, Make(string.Empty));
                    }
                }
            }

            target.DispatchEvent(e);

            var lits = new Dictionary<string, object?>();
            foreach (Match v in Regex.Matches(body, @"let (\w+) = (\[[^;]*?\]);"))
            {
                int p = 0;
                lits[v.Groups[1].Value] = ParseLiteral(v.Groups[2].Value, ref p, lits);
            }

            int pos = expectAt.Index + expectAt.Length;
            var expected = (List<object?>)ParseLiteral(body, ref pos, lits)!;
            Assert.Equal(expected.Count, log.Count);
            for (int i = 0; i < expected.Count; i++)
            {
                var exp = (List<object?>)expected[i]!;
                Assert.True(exp.Count == log[i].Count, block.Groups[2].Value + ": row " + i + " width");
                Assert.Equal(exp[0], log[i][0]);
                Assert.Equal(exp[1], log[i][1]);
                Assert.Equal(exp[2], log[i][2]);
                Assert.Equal((List<object?>)exp[3]!, (List<object?>)log[i][3]!);
                if (exp.Count > 4)
                {
                    Assert.Equal(exp[4], log[i][4]);
                }
            }

            tests++;
        }

        Assert.True(tests >= (file.StartsWith("event-dispatch", StringComparison.Ordinal) ? 1 : 8), file + ": " + tests);
    }
}
