using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using RecursiveAI.OneHtml.Css;
using RecursiveAI.OneHtml.Selectors;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Css;

/// <summary>
/// Replays the table-driven calls of web-platform-tests files for registered custom properties and selector serialization
/// (<c>testdata/wpt/cssom</c>): <c>assert_valid</c> / <c>assert_invalid</c> in <c>register-property-syntax-parsing.html</c> and
/// <c>assert_selector_serializes_to</c> in <c>selectorSerialize.html</c>. A failure must be listed in
/// <c>testdata/wpt/cssom/expectations.txt</c> (kind, regex over the first argument, regex over the second, reason); anything else fails.
/// </summary>
public class WptCssomTests
{
    private static string Root { get; } = Path.GetFullPath(Path.Combine(TestPaths.TestData, "wpt", "cssom", "css"));

    private sealed record Expectation(string Kind, Regex First, Regex Second, string Reason)
    {
        public int Matches { get; set; }
    }

    private static List<Expectation> LoadExpectations()
    {
        var list = new List<Expectation>();
        foreach (string line in File.ReadAllLines(Path.Combine(Root, "..", "expectations.txt")))
        {
            if (line.Length == 0 || line[0] == '#')
            {
                continue;
            }

            string[] f = line.Split('\t');
            Assert.True(f.Length == 4, "expectation line needs 4 tab-separated fields: " + line);
            list.Add(new Expectation(f[0], new Regex(f[1], RegexOptions.CultureInvariant | RegexOptions.Singleline), new Regex(f[2], RegexOptions.CultureInvariant | RegexOptions.Singleline), f[3]));
        }

        return list;
    }

    // The literal string arguments of every call to `name` in the text; a call with any other argument is skipped (and counted).
    private static IEnumerable<string[]?> Calls(string text, string name)
    {
        int at = 0;
        while ((at = text.IndexOf(name + "(", at, StringComparison.Ordinal)) >= 0)
        {
            if (at > 0 && (char.IsAsciiLetterOrDigit(text[at - 1]) || text[at - 1] is '_' or '.'))
            {
                at += name.Length;
                continue;
            }

            int i = at + name.Length + 1;
            var args = new List<string>();
            bool ok = true;
            while (true)
            {
                while (i < text.Length && char.IsWhiteSpace(text[i]))
                {
                    i++;
                }

                if (i >= text.Length || text[i] is not ('\'' or '"'))
                {
                    ok = false;
                    break;
                }

                args.Add(ReadString(text, ref i));
                while (i < text.Length && char.IsWhiteSpace(text[i]))
                {
                    i++;
                }

                if (i < text.Length && text[i] == ',')
                {
                    i++;
                    continue;
                }

                if (i < text.Length && text[i] == ')')
                {
                    break;
                }

                ok = false;
                break;
            }

            at = i;
            yield return ok ? [.. args] : null;
        }
    }

    private static string ReadString(string t, ref int i)
    {
        char q = t[i++];
        var sb = new StringBuilder();
        while (i < t.Length && t[i] != q)
        {
            char c = t[i++];
            if (c != '\\')
            {
                sb.Append(c);
                continue;
            }

            char e = t[i++];
            switch (e)
            {
                case 'n': sb.Append('\n'); break;
                case 't': sb.Append('\t'); break;
                case 'r': sb.Append('\r'); break;
                case 'f': sb.Append('\f'); break;
                case '0': sb.Append('\0'); break;
                case 'u':
                    sb.Append((char)int.Parse(t.AsSpan(i, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture));
                    i += 4;
                    break;
                default: sb.Append(e); break;
            }
        }

        i++;
        return sb.ToString();
    }

    private static void Check(string kind, List<Expectation> expectations, string a, string b, bool passed, List<string> unexpected, ref int pass, ref int known, string note = "")
    {
        if (passed)
        {
            pass++;
            return;
        }

        Expectation? e = expectations.FirstOrDefault(x => x.Kind == kind && x.First.IsMatch(a) && x.Second.IsMatch(b));
        if (e is null)
        {
            unexpected.Add($"{kind}({a}, {b}) {note}");
        }
        else
        {
            e.Matches++;
            known++;
        }
    }

    [Fact]
    public void Register_property_syntax_parsing_matches_expectations()
    {
        string text = File.ReadAllText(Path.Combine(Root, "css-properties-values-api", "register-property-syntax-parsing.html"));
        List<Expectation> expectations = LoadExpectations();
        var unexpected = new List<string>();
        int pass = 0, known = 0, skipped = 0, total = 0;
        foreach (string kind in new[] { "assert_valid", "assert_invalid" })
        {
            foreach (string[]? args in Calls(text, kind))
            {
                if (args is null || args.Length != 2)
                {
                    skipped++;
                    continue;
                }

                total++;
                bool created = RegisteredProperty.TryCreate("--wpt-x", args[0], false, args[1], out _, out _);
                Check(kind, expectations, args[0], args[1], created == (kind == "assert_valid"), unexpected, ref pass, ref known);
            }
        }

        Assert.True(total > 200, "the file should hold more than 200 literal calls, found " + total);
        Assert.True(unexpected.Count == 0, "unexpected failures (" + unexpected.Count + " of " + total + "):\n" + string.Join("\n", unexpected));
        Assert.All(expectations.Where(x => x.Kind.StartsWith("assert_", StringComparison.Ordinal)), x => Assert.True(x.Matches > 0, "unused expectation: " + x.First + " " + x.Second));
        Console.WriteLine($"register-property-syntax-parsing: {pass} pass, {known} known failures, {skipped} calls with non-literal arguments");
    }

    [Fact]
    public void Selector_serialization_matches_expectations()
    {
        string text = File.ReadAllText(Path.Combine(Root, "cssom", "selectorSerialize.html"));
        List<Expectation> expectations = LoadExpectations();
        var unexpected = new List<string>();
        int pass = 0, known = 0, skipped = 0, total = 0;
        foreach (string[]? args in Calls(text, "assert_selector_serializes_to"))
        {
            if (args is null || args.Length != 2)
            {
                skipped++;
                continue;
            }

            total++;
            string actual;
            try
            {
                actual = SelectorList.Parse(args[0]).ToHtmlString();
            }
            catch (SelectorSyntaxException)
            {
                actual = "<invalid>";
            }

            Check("serialize", expectations, args[0], args[1], actual == args[1], unexpected, ref pass, ref known, "got " + actual);
        }

        Assert.True(total > 20, "the file should hold more than 20 literal calls, found " + total);
        Assert.True(unexpected.Count == 0, "unexpected failures (" + unexpected.Count + " of " + total + "):\n" + string.Join("\n", unexpected));
        Assert.All(expectations.Where(x => x.Kind == "serialize"), x => Assert.True(x.Matches > 0, "unused expectation: " + x.First + " " + x.Second));
        Console.WriteLine($"selectorSerialize: {pass} pass, {known} known failures, {skipped} calls skipped");
    }
}
