using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using RecursiveAI.OneHtml.Mutation;
using RecursiveAI.OneHtml.Selectors;
using RecursiveAI.OneHtml.Tests.Selectors;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Mutation;

/// <summary>
/// The data-driven WPT selector suites (dom/nodes selectors.js and Element-closest.html) run through the live mutable tree, in the four
/// contexts of the suite, with an edit pending so that a query that committed would show. The pass counts must equal the snapshot run's.
/// </summary>
public class LiveSelectorWptTests
{
    private static readonly string Root = Path.Combine(TestPaths.TestData, "wpt", "selectors");

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Dom_selectors_on_the_live_tree(bool pendingEdit)
    {
        int snapshotPasses = WptSelectorTests.RunDomSelectors().Count(r => r.Outcome == WptOutcome.Pass);
        (int passes, List<string> failures) = RunLive(pendingEdit);
        Assert.True(failures.Count == 0, string.Join("\n", failures.Take(30)));
        Assert.Equal(snapshotPasses, passes);
        Assert.True(passes >= 2000);
    }

    private static (int Passes, List<string> Failures) RunLive(bool pendingEdit)
    {
        string js = File.ReadAllText(Path.Combine(Root, "dom", "nodes", "selectors.js"));
        List<object?> valid = JsReader.ReadVarArray(js, "validSelectors")!;
        List<object?> invalid = JsReader.ReadVarArray(js, "invalidSelectors")!;
        List<object?> scoped = JsReader.ReadVarArray(js, "scopedSelectors")!;
        string html = File.ReadAllText(Path.Combine(Root, "dom", "nodes", "ParentNode-querySelector-All-content.html"));

        MutableDocument md = MutableDocument.Parse(html);
        MutableNode root = md.GetElementById("root");
        string rootHtml = md.SerializeNode(root);
        MutableNode body = md.DocumentElement.LastChild;
        MutableNode fragment = md.ParseFragment(rootHtml, body);
        MutableNode detached = md.ParseFragment(rootHtml, body).FirstChild;
        detached.Parent.RemoveChild(detached);
        MutableNode target = md.GetElementById("target");
        md.Commit();
        long version = md.Version;
        if (pendingEdit)
        {
            md.DocumentElement.SetAttribute("data-pending", "1");
            Assert.True(md.HasPendingChanges);
        }

        var contexts = new (string Name, string NodeType, MutableNode Node)[]
        {
            ("Document", "document", md.Root),
            ("In-document Element", "element", root),
            ("Detached Element", "detached", detached),
            ("Fragment", "fragment", fragment),
        };

        int passes = 0;
        var failures = new List<string>();

        void Run(string label, Action body)
        {
            try
            {
                body();
                passes++;
            }
            catch (Exception e) when (e is Xunit.Sdk.XunitException or DomException)
            {
                failures.Add(label + " -> " + e.Message.Split('\n')[0]);
            }
        }

        MutableNode Lookup(MutableNode scope, string id)
        {
            if (scope.Kind == NodeKind.Element)
            {
                return scope.GetAttribute("id") == id ? scope : scope.GetElementById(id);
            }

            return scope.GetElementById(id);
        }

        foreach ((string ctxName, _, MutableNode node) in contexts)
        {
            foreach (Dictionary<string, object?> s in invalid.Cast<Dictionary<string, object?>>())
            {
                string q = (string)s["selector"]!;
                Run($"{ctxName}.querySelector invalid: {q}", () =>
                    Assert.Equal(DomExceptionKind.SyntaxError, Assert.Throws<DomException>(() => node.QuerySelector(q)).Kind));
                if (node.Kind == NodeKind.Element)
                {
                    Run($"{ctxName}.matches invalid: {q}", () =>
                        Assert.Equal(DomExceptionKind.SyntaxError, Assert.Throws<DomException>(() => node.Matches(q)).Kind));
                }
            }
        }

        foreach ((string ctxName, string nodeType, MutableNode node) in contexts)
        {
            md.TargetElement = node.IsConnected ? target : default;
            foreach (Dictionary<string, object?> s in valid.Concat(scoped).Cast<Dictionary<string, object?>>())
            {
                string q = (string)s["selector"]!;
                string name = (string)s["name"]!;
                var expect = ((List<object?>)s["expect"]!).Cast<string>().ToList();
                var exclude = s.TryGetValue("exclude", out object? ex) && ex is List<object?> el ? el.Cast<string>().ToList() : [];
                int testType = Flags(((JsExpr)s["testType"]!).Text);
                if (exclude.Contains(nodeType) || exclude.Contains("html"))
                {
                    continue;
                }

                MutableNode scope = ctxName == "Document" || ctxName == "In-document Element" ? md.Root : node;
                bool needsMissing = expect.Any(id => Lookup(scope, id).IsNull) || (q.Contains('|', StringComparison.Ordinal) && expect.Contains("attr-presence-i1"));
                if ((testType & 1) != 0 && !s.ContainsKey("ctx") && !needsMissing)
                {
                    Run($"{ctxName}.querySelectorAll: {name}: {q}", () =>
                    {
                        SelectorList list = SelectorList.Parse(q);
                        var found = new List<MutableNode>();
                        node.QuerySelectorAll(list, found);
                        Assert.Equal(string.Join(",", expect), string.Join(",", found.Select(n => n.GetAttribute("id"))));
                        MutableNode first = node.QuerySelector(list);
                        Assert.Equal(expect.Count > 0 ? expect[0] : null, first.IsNull ? null : first.GetAttribute("id"));
                    });
                }

                if ((testType & 0x10) != 0 && !needsMissing)
                {
                    Run($"{ctxName}.matches: {name}: {q}", () =>
                    {
                        foreach (string id in expect)
                        {
                            Assert.True(Lookup(scope, id).Matches(q), "#" + id + " should match");
                        }

                        if (s.TryGetValue("unexpected", out object? un) && un is List<object?> ul)
                        {
                            foreach (string id in ul.Cast<string>())
                            {
                                Assert.False(Lookup(scope, id).Matches(q), "#" + id + " should not match");
                            }
                        }
                    });
                }
            }
        }

        Assert.Equal(version, md.Version);
        Assert.Equal(pendingEdit, md.HasPendingChanges);
        return (passes, failures);
    }

    private static int Flags(string text)
    {
        int v = 0;
        foreach (string part in text.Split('|', StringSplitOptions.TrimEntries))
        {
            v |= part switch { "TEST_QSA" => 1, "TEST_FIND" => 4, "TEST_MATCH" => 0x10, _ => 0 };
        }

        return v;
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Element_closest_on_the_live_tree(bool pendingEdit)
    {
        string html = File.ReadAllText(Path.Combine(Root, "dom", "nodes", "Element-closest.html"));
        MutableDocument md = MutableDocument.Parse(html);
        if (pendingEdit)
        {
            md.DocumentElement.SetAttribute("data-pending", "1");
        }

        long version = md.Version;
        int n = 0;
        foreach (string script in JsReader.InlineScripts(html))
        {
            foreach (string st in JsReader.Statements(script))
            {
                var call = JsReader.ReadCall(st);
                if (call is not { Name: "do_test" } c)
                {
                    continue;
                }

                string sel = (string)c.Args[0]!;
                string from = (string)c.Args[1]!;
                string want = (string)c.Args[2]!;
                MutableNode found = md.GetElementById(from).Closest(sel);
                Assert.Equal(want, found.IsNull ? string.Empty : found.GetAttribute("id") ?? string.Empty);
                n++;
            }
        }

        Assert.True(n >= 25);
        Assert.Equal(version, md.Version);
        Assert.Equal(pendingEdit, md.HasPendingChanges);
    }
}
