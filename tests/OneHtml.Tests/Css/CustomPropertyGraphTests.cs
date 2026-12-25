using System;
using System.Collections.Generic;
using System.Linq;
using RecursiveAI.OneHtml.Css;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Css;

/// <summary>Random custom properties that refer to each other, against a plain reading of CSS Variables 1 sections 2 and 3.</summary>
public class CustomPropertyGraphTests
{
    // A value is words and references; a reference has a name and, after a comma, a value of its own.
    private sealed record Part(string? Word, int Name, Part[]? Fallback);

    [Fact]
    public void Random_graphs_resolve_as_the_plain_reading_does()
    {
        var random = new Random(11);
        for (int round = 0; round < 20000; round++)
        {
            int n = 1 + random.Next(7);
            // Names from n on are declared nowhere; some of them are inherited.
            Part[][] values = Enumerable.Range(0, n).Select(_ => Value(random, n, round % 3 == 0 ? 0 : 2)).ToArray();
            var inherited = new Dictionary<string, string>(StringComparer.Ordinal) { ["--p" + n] = "up", ["--p0"] = "old" };
            var specified = new Dictionary<string, ComponentValueList>(StringComparer.Ordinal);
            for (int i = 0; i < n; i++)
            {
                specified["--p" + i] = CssTree.ParseComponentValueList(Text(values[i])).Values;
            }

            // A property that reaches itself through any reference, the ones in fallbacks included, is in a cycle.
            bool[] cyclic = Enumerable.Range(0, n).Select(i => Reaches(values, i, i, new HashSet<int>())).ToArray();
            var memo = new Dictionary<int, string?>();
            var expected = Enumerable.Range(0, n).Select(i => (Name: "--p" + i, Value: Resolve(i))).Where(p => p.Value is not null)
                .ToDictionary(p => p.Name, p => p.Value!);

            Dictionary<string, string> actual = VarSubstitution.ResolveCustomProperties(specified, inherited);

            string Show(Dictionary<string, string> d) => string.Join("; ", d.OrderBy(p => p.Key, StringComparer.Ordinal)
                .Select(p => p.Key + "=" + string.Join(' ', p.Value.Replace("/**/", " ").Split(' ', StringSplitOptions.RemoveEmptyEntries))));
            string all = string.Join("; ", values.Select((v, i) => "--p" + i + ": " + Text(v)));
            Assert.Equal(all + " => " + Show(expected), all + " => " + Show(actual));

            string? Resolve(int i)
            {
                if (i >= n)
                {
                    return inherited.GetValueOrDefault("--p" + i);
                }

                if (!memo.TryGetValue(i, out string? done))
                {
                    memo[i] = done = cyclic[i] ? null : Substituted(values[i]);
                }

                return done;
            }

            string? Substituted(Part[] parts)
            {
                var words = new List<string>();
                foreach (Part part in parts)
                {
                    string? text = part.Word ?? Resolve(part.Name) ?? (part.Fallback is null ? null : Substituted(part.Fallback));
                    if (text is null)
                    {
                        return null;
                    }

                    words.Add(text);
                }

                return string.Join(' ', words.Where(w => w.Length > 0));
            }
        }
    }

    private static Part[] Value(Random random, int n, int depth) => Enumerable.Range(0, 1 + random.Next(3)).Select(_ => random.Next(3) == 0
        ? new Part("w" + random.Next(10), 0, null)
        : new Part(null, random.Next(n + 2), depth > 0 && random.Next(2) == 0 ? Value(random, n, depth - 1) : null)).ToArray();

    private static string Text(Part[] parts) => string.Join(' ', parts.Select(p => p.Word
        ?? "var(--p" + p.Name + (p.Fallback is null ? ")" : ", " + Text(p.Fallback) + ")")));

    private static bool Reaches(Part[][] values, int from, int to, HashSet<int> seen) => References(values[from])
        .Any(t => t == to || (t < values.Length && seen.Add(t) && Reaches(values, t, to, seen)));

    private static IEnumerable<int> References(Part[] parts) => parts.Where(p => p.Word is null)
        .SelectMany(p => References(p.Fallback ?? []).Prepend(p.Name));
}
