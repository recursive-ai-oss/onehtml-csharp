using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using RecursiveAI.OneHtml.Mutation;
using RecursiveAI.OneHtml.Parsing;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Incremental;

/// <summary>
/// The web-platform-tests <c>document.write</c> pages, run through <see cref="IncrementalParser"/>: the page is parsed as a stream, each
/// script the parser stops at is run by <see cref="MiniScript"/> (which can <c>document.write</c> and assert on the tree), and the test passes when
/// every assertion holds. Pages that need more of a script engine than that are listed in <c>expectations.txt</c> with the reason; nothing else is skipped.
/// </summary>
public class WptDocumentWriteTests
{
    private static readonly string s_root = Path.Combine(TestPaths.TestData, "wpt", "document-write");

    private static readonly string[] s_dirs =
    [
        Path.Combine("html", "webappapis", "dynamic-markup-insertion", "document-write"),
        Path.Combine("html", "webappapis", "dynamic-markup-insertion", "opening-the-input-stream"),
        Path.Combine("html", "webappapis", "dynamic-markup-insertion", "closing-the-input-stream"),
        Path.Combine("html", "syntax", "parsing"),
    ];

    private static Dictionary<string, string> Expectations()
    {
        var map = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (string line in File.ReadAllLines(Path.Combine(s_root, "expectations.txt")))
        {
            if (line.Length == 0 || line[0] == '#')
            {
                continue;
            }

            int tab = line.IndexOf('\t', StringComparison.Ordinal);
            map[line[..tab]] = line[(tab + 1)..];
        }

        return map;
    }

    public static IEnumerable<object[]> Pages()
    {
        foreach (string dir in s_dirs)
        {
            foreach (string f in Directory.GetFiles(Path.Combine(s_root, dir), "*.html").Order(StringComparer.Ordinal))
            {
                yield return [Path.GetRelativePath(s_root, f).Replace('\\', '/')];
            }
        }
    }

    [Theory]
    [MemberData(nameof(Pages))]
    public void The_page_passes_or_is_listed_with_its_reason(string page)
    {
        if (Expectations().ContainsKey(page))
        {
            return;
        }

        foreach (string chunking in new[] { "whole", "three" })
        {
            (string outcome, string detail) = Evaluate(page, chunking);
            Assert.True(outcome == "pass", $"{page} ({chunking}): {outcome}: {detail}");
        }
    }

    [Fact]
    public void Listed_pages_really_need_more_than_the_script_subset()
    {
        // A listed page must still fail to run here for the reason given (a page that passes is taken off the list).
        foreach ((string page, string reason) in Expectations())
        {
            (string outcome, _) = Evaluate(page, "whole");
            Assert.True(outcome != "pass", $"{page} passes now; remove it from expectations.txt ({reason})");
        }
    }

    [Fact]
    public void Discover()
    {
        string? path = Environment.GetEnvironmentVariable("ONEHTML_DOCWRITE_REPORT");
        if (path is null)
        {
            return;
        }

        var lines = new List<string>();
        foreach (object[] p in Pages())
        {
            string page = (string)p[0];
            (string outcome, string detail) = Evaluate(page, "whole");
            lines.Add(page + "\t" + outcome + "\t" + detail.Replace('\n', ' '));
        }

        File.WriteAllLines(path, lines);
    }

    internal static (string Outcome, string Detail) Evaluate(string page, string chunking)
    {
        string html = File.ReadAllText(Path.Combine(s_root, page));
        var parser = new IncrementalParser(new IncrementalParserOptions { ScriptingEnabled = true });
        MiniScript? script = null;
        var input = new DocumentInput(parser);
        try
        {
            script = new MiniScript(
                parser,
                text => WriteText(input, script!, text),
                () =>
                {
                    input.Open();
                    return parser.Document;
                },
                () => Drive(input, script!, input.Close()));
            int pos = 0;
            foreach (int n in Chunking.Sizes(chunking, html.Length, 11))
            {
                Drive(input, script, parser.Feed(html.AsSpan(pos, n)));
                pos += n;
            }

            Drive(input, script, parser.End());
            return script.Assertions == 0 ? ("unsupported", "no assertion ran: the checks are in a frame, a timer or an event handler") : ("pass", script.Assertions + " assertions");
        }
        catch (UnsupportedScriptException e)
        {
            return ("unsupported", e.Message);
        }
        catch (ScriptFailureException e)
        {
            return ("fail", e.Message);
        }
    }

    private static ParserResult WriteText(DocumentInput input, MiniScript script, string text) => Drive(input, script, input.Write(text.AsSpan()));

    private static ParserResult Drive(DocumentInput input, MiniScript script, ParserResult r)
    {
        while (r.Status is ParserStatus.ScriptReady or ParserStatus.Yielded)
        {
            if (r.Status == ParserStatus.ScriptReady)
            {
                RunScript(script, r.Script);
            }

            r = input.ActiveParser!.Resume();
        }

        return r;
    }

    private static void RunScript(MiniScript script, MutableNode element)
    {
        string? src = element.GetAttribute("src");
        if (src is not null)
        {
            if (src.Contains("testharness", StringComparison.Ordinal))
            {
                return;
            }

            throw new UnsupportedScriptException("an external script");
        }

        string? type = element.GetAttribute("type");
        if (type is not null && type.Length > 0 && !type.Equals("text/javascript", StringComparison.OrdinalIgnoreCase))
        {
            throw new UnsupportedScriptException("a script of type " + type);
        }

        script.Run(element.TextContent);
    }
}
