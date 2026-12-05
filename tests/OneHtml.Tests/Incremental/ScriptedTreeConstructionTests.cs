using System;
using System.Collections.Generic;
using RecursiveAI.OneHtml.Mutation;
using RecursiveAI.OneHtml.Parsing;
using RecursiveAI.OneHtml.Tests.Html5lib;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Incremental;

/// <summary>
/// The tree construction cases that name a script (<c>scripted_*.dat</c>): the expected tree is what the parse gives when the script runs and
/// changes the tree. Each script is translated to the DOM calls it makes, run when the parser stops at it.
/// </summary>
public class ScriptedTreeConstructionTests
{
    private static List<MutableNode> Elements(MutableDocument d)
    {
        var all = new List<MutableNode>();
        var stack = new Stack<MutableNode>();
        stack.Push(d.Root);
        while (stack.Count > 0)
        {
            MutableNode n = stack.Pop();
            if (n.Kind == NodeKind.Element)
            {
                all.Add(n);
            }

            var kids = new List<MutableNode>(n.Children);
            for (int i = kids.Count - 1; i >= 0; i--)
            {
                stack.Push(kids[i]);
            }
        }

        return all;
    }

    private static string Run(string file, int index, string chunking)
    {
        TreeCase c = TreeConstructionSuite.Load(file)[index];
        IncrementalParser p = ParserDriver.Parse(c.Data, chunking, index, new IncrementalParserOptions { ScriptingEnabled = true, DeclarativeShadowRoots = false }, (script, parser) => Translate(script, parser));
        return ParserDriver.Dump(p);
    }

    private static void Translate(MutableNode script, IncrementalParser parser)
    {
        MutableDocument d = parser.Document;
        string text = script.TextContent;
        switch (text)
        {
            case "document.getElementById(\"A\").id = \"B\"":
                Elements(d).Find(e => e.GetAttribute("id") == "A").SetAttribute("id", "B");
                break;
            case "document.getElementsByTagName(\"font\")[2].setAttribute(\"size\", \"5\");":
                Elements(d).FindAll(e => e.LocalName == "font")[2].SetAttribute("size", "5");
                break;
            case "var t=document.querySelector('table');document.documentElement.remove();document.appendChild(t)":
            {
                MutableNode table = Elements(d).Find(e => e.LocalName == "table");
                d.DocumentElement.Remove();
                d.Root.AppendChild(table);
                break;
            }

            default:
                // document.write calls, with their string arguments joined: "a" + "b".
                foreach (string piece in WriteArguments(text))
                {
                    ParserResult r = parser.Write(piece.AsSpan());
                    while (r.Status == ParserStatus.ScriptReady)
                    {
                        Translate(r.Script, parser);
                        r = parser.Resume();
                    }
                }

                break;
        }
    }

    private static IEnumerable<string> WriteArguments(string script)
    {
        var rx = new System.Text.RegularExpressions.Regex(@"document\.write\(((?:""(?:[^""\\]|\\.)*""|'(?:[^'\\]|\\.)*')(?:\s*\+\s*(?:""(?:[^""\\]|\\.)*""|'(?:[^'\\]|\\.)*'))*)\)");
        foreach (System.Text.RegularExpressions.Match m in rx.Matches(script))
        {
            var sb = new System.Text.StringBuilder();
            foreach (System.Text.RegularExpressions.Match lit in System.Text.RegularExpressions.Regex.Matches(m.Groups[1].Value, @"""((?:[^""\\]|\\.)*)""|'((?:[^'\\]|\\.)*)'"))
            {
                sb.Append((lit.Groups[1].Success ? lit.Groups[1].Value : lit.Groups[2].Value).Replace("\\\"", "\"", StringComparison.Ordinal));
            }

            yield return sb.ToString();
        }
    }

    public static IEnumerable<object[]> Cases()
    {
        foreach (string key in TreeConstructionKnownDifferences.Cases.Keys)
        {
            int bar = key.IndexOf('|', StringComparison.Ordinal);
            foreach (string chunking in Chunking.Names)
            {
                yield return [key[..bar], int.Parse(key[(bar + 1)..], System.Globalization.CultureInfo.InvariantCulture), chunking];
            }
        }
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void The_script_changes_the_tree_as_the_case_expects(string file, int index, string chunking)
    {
        TreeCase c = TreeConstructionSuite.Load(file)[index];
        string actual = Run(file, index, chunking);
        Assert.True(c.Expected == actual, $"{file} #{index} ({chunking})\n--- expected\n{c.Expected}\n--- actual\n{actual}");
    }
}
