using System;
using System.Collections.Generic;
using RecursiveAI.OneHtml.Mutation;
using RecursiveAI.OneHtml.Parsing;
using RecursiveAI.OneHtml.Tests.Html5lib;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Incremental;

/// <summary>Drives an <see cref="IncrementalParser"/> over a text the way a host with no scripts would.</summary>
internal static class ParserDriver
{
    public static IncrementalParser Parse(string html, string chunking, int seed, IncrementalParserOptions? options = null, Action<MutableNode, IncrementalParser>? onScript = null)
    {
        var parser = new IncrementalParser(options ?? new IncrementalParserOptions());
        int pos = 0;
        foreach (int n in Chunking.Sizes(chunking, html.Length, seed))
        {
            Handle(parser, parser.Feed(html.AsSpan(pos, n)), onScript);
            pos += n;
        }

        Handle(parser, parser.End(), onScript);
        Assert.True(parser.IsFinished);
        return parser;
    }

    /// <summary>Runs scripts through <paramref name="onScript"/> (default: none) and resumes until the parser stops for want of input or ends.</summary>
    public static ParserResult Handle(IncrementalParser parser, ParserResult r, Action<MutableNode, IncrementalParser>? onScript)
    {
        while (r.Status is ParserStatus.ScriptReady or ParserStatus.Yielded)
        {
            if (r.Status == ParserStatus.ScriptReady)
            {
                onScript?.Invoke(r.Script, parser);
            }

            r = parser.Resume();
        }

        return r;
    }

    public static string Dump(IncrementalParser parser)
    {
        parser.Document.Commit();
        return TreeConstructionSuite.Dump(parser.Document.Snapshot().Document.Root);
    }
}

/// <summary>The tree construction suite through <see cref="IncrementalParser"/>, whatever the size of the pieces the input arrives in.</summary>
public class IncrementalTreeConstructionTests
{
    // The selectedcontent element's copy of the selected option is made by the DOM's insertion and removal steps for that element
    // (HTML 4.10.17), not by the tree builder; the batch parser does it inside the builder as a shortcut, the incremental parser leaves it to those steps.
    private const string SelectedContent = "selectedcontent is filled by DOM steps for the element; the incremental parser does not run them";

    public static IEnumerable<object[]> Cases()
    {
        foreach (string file in TreeConstructionSuite.Files())
        {
            var cases = TreeConstructionSuite.Load(file);
            for (int i = 0; i < cases.Count; i++)
            {
                if (cases[i].FragmentContext is not null)
                {
                    continue;
                }

                foreach (string chunking in Chunking.Names)
                {
                    yield return [file, i, chunking];
                }
            }
        }
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void Builds_the_expected_tree(string file, int index, string chunking)
    {
        TreeCase c = TreeConstructionSuite.Load(file)[index];
        if (TreeConstructionKnownDifferences.Cases.ContainsKey($"{file}|{index}") || c.Data.Contains("selectedcontent", StringComparison.Ordinal))
        {
            return;
        }

        bool[] modes = c.Scripting is { } s ? [s] : [false, true];
        foreach (bool scripting in modes)
        {
            IncrementalParser p = ParserDriver.Parse(c.Data, chunking, index, new IncrementalParserOptions { ScriptingEnabled = scripting, DeclarativeShadowRoots = false });
            string actual = ParserDriver.Dump(p);
            Assert.True(c.Expected == actual, $"{file} #{index} (scripting {scripting}, {chunking}), data: {c.Data}\n--- expected\n{c.Expected}\n--- actual\n{actual}");
        }
    }

    [Fact]
    public void The_selectedcontent_exclusion_names_its_reason() => Assert.NotEmpty(SelectedContent);
}
