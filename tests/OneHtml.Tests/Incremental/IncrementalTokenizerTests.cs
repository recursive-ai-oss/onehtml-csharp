using System;
using System.Collections.Generic;
using System.Linq;
using RecursiveAI.OneHtml.Encodings;
using RecursiveAI.OneHtml.Parsing;
using RecursiveAI.OneHtml.Tests.Html5lib;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Incremental;

/// <summary>How a test cuts its input into pieces.</summary>
internal static class Chunking
{
    public static readonly string[] Names = ["whole", "one", "three", "random1", "random2"];

    /// <summary>The sizes of the successive pieces of a text of <paramref name="length"/> characters.</summary>
    public static IEnumerable<int> Sizes(string kind, int length, int seed)
    {
        var rng = new Random(seed);
        int left = length;
        while (left > 0)
        {
            int n = kind switch
            {
                "whole" => left,
                "one" => 1,
                "three" => 3,
                "random1" => rng.Next(1, 9),
                _ => rng.Next(1, 40),
            };
            n = Math.Min(n, left);
            left -= n;
            yield return n;
        }
    }
}

/// <summary>The html5lib tokenizer suite, fed to the streaming tokenizer in pieces: the tokens must not depend on where the input is cut.</summary>
public class IncrementalTokenizerTests
{
    public static IEnumerable<object[]> Cases()
    {
        foreach (string file in TokenizerSuite.Files())
        {
            if (KnownDifferences.Files.ContainsKey(file))
            {
                continue;
            }

            foreach (TokenizerCase c in TokenizerSuite.Load(file))
            {
                foreach (string chunking in Chunking.Names)
                {
                    yield return [file, c.Index, chunking];
                }
            }
        }
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void Tokens_do_not_depend_on_how_the_input_is_cut(string file, int index, string chunking)
    {
        TokenizerCase c = TokenizerSuite.Load(file)[index];
        foreach (string stateName in c.InitialStates)
        {
            List<string> tokens = Run(c, stateName, chunking, index);
            string where = $"{file} #{index} ({c.Description}) in {stateName}, {chunking}";
            Assert.True(c.ExpectedTokens.SequenceEqual(tokens), $"{where}\nexpected: {string.Join(" ", c.ExpectedTokens)}\nactual:   {string.Join(" ", tokens)}");
        }
    }

    internal static List<string> Run(TokenizerCase c, string stateName, string chunking, int seed)
    {
        var tz = new HtmlTokenizer(ParseLimits.Default, false);
        tz.SetState(stateName switch
        {
            "Data state" => TokenizerState.Data,
            "PLAINTEXT state" => TokenizerState.Plaintext,
            "RCDATA state" => TokenizerState.Rcdata,
            "RAWTEXT state" => TokenizerState.Rawtext,
            "Script data state" => TokenizerState.ScriptData,
            "CDATA section state" => TokenizerState.CdataSection,
            _ => throw new InvalidOperationException("Unknown state " + stateName),
        });
        tz.LastStartTagName = c.LastStartTag;
        string text = SourceText.NormalizeNewlines(c.Input);
        using IEnumerator<int> sizes = Chunking.Sizes(chunking, text.Length, seed).GetEnumerator();
        int pos = 0;
        var tokens = new List<string>();
        int guard = 0;
        while (true)
        {
            if (sizes.MoveNext())
            {
                tz.AppendInput(text.AsSpan(pos, sizes.Current));
                pos += sizes.Current;
            }
            else
            {
                tz.Final = true;
            }

            while (tz.TryNext(default))
            {
                Assert.True(++guard < 1_000_000, "tokenizer does not finish");
                if (tz.Kind == HtmlTokenKind.EndOfFile)
                {
                    return TokenizerSuite.Coalesce(tokens);
                }

                tokens.Add(Describe(tz));
            }

            Assert.False(tz.Final, "a final tokenizer must always produce a token");
        }
    }

    private static string Describe(HtmlTokenizer tz)
    {
        switch (tz.Kind)
        {
            case HtmlTokenKind.Character:
                return "Character:" + tz.Data.ToString();
            case HtmlTokenKind.Comment:
                return "Comment:" + tz.Data.ToString();
            case HtmlTokenKind.EndTag:
                return "EndTag:" + tz.Name.ToString();
            case HtmlTokenKind.StartTag:
            {
                var attrs = new List<KeyValuePair<string, string>>();
                for (int i = 0; i < tz.Attributes.Count; i++)
                {
                    attrs.Add(new(tz.Attributes[i].Name.ToString(), tz.Attributes[i].Value.ToString()));
                }

                return TokenizerSuite.FormatStartTag(tz.Name.ToString(), attrs, tz.SelfClosing);
            }

            case HtmlTokenKind.Doctype:
                return TokenizerSuite.FormatDoctype(tz.HasDoctypeName ? tz.Name.ToString() : null, tz.PublicId, tz.SystemId, !tz.ForceQuirks);
            case HtmlTokenKind.ProcessingInstruction:
                return "PI:" + tz.Name.ToString() + "|" + tz.Data.ToString();
            default:
                throw new InvalidOperationException("unexpected token kind " + tz.Kind);
        }
    }
}
