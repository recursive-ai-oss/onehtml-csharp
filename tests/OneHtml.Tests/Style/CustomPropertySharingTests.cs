using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using RecursiveAI.OneHtml.Css;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Style;

/// <summary>
/// Sets of computed custom properties share what they inherit (CSS Variables 1 section 2), and the answers of nested logical
/// pseudo-classes are remembered compactly. Neither may change a result.
/// </summary>
public class CustomPropertySharingTests
{
    [Fact]
    public void Comparing_two_sets_agrees_with_comparing_their_contents()
    {
        var random = new Random(11);
        for (int run = 0; run < 200; run++)
        {
            // Two roots that may or may not hold the same table, each with its own chain of small changes.
            var roots = new Dictionary<string, string?>(StringComparer.Ordinal);
            for (int i = 0; i < 40; i++)
            {
                roots["--p" + i] = "v" + random.Next(3);
            }

            CustomValues first = CustomValues.Empty.With(roots);
            if (random.Next(3) == 0)
            {
                roots["--p" + random.Next(40)] = "w";
            }

            CustomValues[] sets = [first, random.Next(2) == 0 ? first : CustomValues.Empty.With(roots)];
            for (int step = 0; step < 12; step++)
            {
                int which = random.Next(2);
                string name = "--p" + random.Next(random.Next(2) == 0 ? 3 : 44);
                sets[which] = sets[which].With(new() { [name] = random.Next(4) == 0 ? null : "v" + random.Next(3) });
                bool equal = sets[0].OrderBy(k => k.Key, StringComparer.Ordinal).SequenceEqual(sets[1].OrderBy(k => k.Key, StringComparer.Ordinal));
                Assert.Equal(equal, sets[0].SameAs(sets[1]));
                Assert.Equal(equal, sets[1].SameAs(sets[0]));
            }
        }
    }

    [Fact]
    public void A_derived_set_reads_like_a_copied_dictionary()
    {
        var random = new Random(7);
        for (int run = 0; run < 40; run++)
        {
            var sets = new List<(CustomValues Set, Dictionary<string, string> Model)> { (CustomValues.Empty, new(StringComparer.Ordinal)) };
            int names = 8 << random.Next(6);
            for (int step = 0; step < 60; step++)
            {
                // Mostly a chain, sometimes a sibling of an earlier set.
                (CustomValues parent, Dictionary<string, string> model) = random.Next(4) == 0 ? sets[random.Next(sets.Count)] : sets[^1];
                var expected = new Dictionary<string, string>(model, StringComparer.Ordinal);
                var edits = new Dictionary<string, string?>(StringComparer.Ordinal);
                int size = random.Next(8) == 0 ? names : random.Next(1, 8);
                for (int i = 0; i < size; i++)
                {
                    string name = "--p" + random.Next(names);
                    string? value = random.Next(5) == 0 ? null : "v" + random.Next(3);
                    edits[name] = value;
                }

                foreach ((string name, string? value) in edits)
                {
                    if (value is null)
                    {
                        expected.Remove(name);
                    }
                    else
                    {
                        expected[name] = value;
                    }
                }

                sets.Add((parent.With(edits), expected));
            }

            foreach ((CustomValues set, Dictionary<string, string> model) in sets)
            {
                Assert.Equal(model.Count, set.Count);
                Assert.Equal(model.OrderBy(k => k.Key, StringComparer.Ordinal), set.OrderBy(k => k.Key, StringComparer.Ordinal));
                for (int i = 0; i < names; i++)
                {
                    string name = "--p" + i;
                    Assert.Equal(model.TryGetValue(name, out string? want), set.TryGetValue(name, out string? got));
                    Assert.Equal(want, got);
                }
            }
        }
    }

    [Fact]
    public void Edits_that_change_nothing_return_the_same_set()
    {
        CustomValues set = CustomValues.Empty.With(new() { ["--a"] = "1" });
        Assert.Same(set, set.With(new() { ["--a"] = "1", ["--missing"] = null }));
    }

    [Fact]
    public void Overrides_at_several_depths_leave_ancestors_and_siblings_alone()
    {
        var css = new StringBuilder(":root{");
        for (int i = 0; i < 100; i++)
        {
            css.Append("--c").Append(i).Append(":r").Append(i).Append(';');
        }

        css.Append("}#a{--c1:a;--c2:initial;--new:n}#b{--c1:b;--c2:back}#c{--c1:r1;--new:initial}#bad{--c3:var(--nope)}");
        Document doc = Document.Parse("<!doctype html><style>" + css + "</style><div id=a><div id=b><div id=c></div></div></div><div id=s></div><div id=bad></div>");
        DocumentStyles styles = DocumentStyles.Create(doc);
        ComputedStyle Of(string id) => styles.GetStyle(doc.GetElementById(id));
        string? Read(string id, string name) => Of(id).TryGetCustomProperty(name, out string v) ? v : null;

        Assert.Equal(("a", null, "n", "r5"), (Read("a", "--c1"), Read("a", "--c2"), Read("a", "--new"), Read("a", "--c5")));
        Assert.Equal(("b", "back", "n", "r5"), (Read("b", "--c1"), Read("b", "--c2"), Read("b", "--new"), Read("b", "--c5")));
        Assert.Equal(("r1", "back", null, "r5"), (Read("c", "--c1"), Read("c", "--c2"), Read("c", "--new"), Read("c", "--c5")));
        Assert.Equal(("r1", "r2", null), (Read("s", "--c1"), Read("s", "--c2"), Read("s", "--new")));
        Assert.Null(Read("bad", "--c3"));
        Assert.Equal(101, Of("b").CustomProperties.Count);
        Assert.Equal(100, Of("c").CustomProperties.Count);
        Assert.Equal(99, Of("bad").CustomProperties.Count);
    }

    [Fact]
    public void Nested_logical_selectors_answer_the_same_in_the_cascade_and_one_at_a_time()
    {
        var html = new StringBuilder("<!doctype html><style></style>");
        for (int i = 0; i < 90; i++)
        {
            html.Append("<div class=\"").Append(i % 3 == 0 ? "a" : "b").Append(i % 5 == 0 ? " c" : "").Append("\"><p class=d><i></i></p><p></p></div>");
        }

        string[] selectors =
        [
            ":is(.a .d) i", ":not(.a p) > i", "i:where(:not(:is(.c > .d *)))", ":is(div:has(> .d) p):not(.d)", "p:not(.d, i)",
            "div:not(:first-child):is(.a, .c) > p",
        ];
        for (int s = 0; s < selectors.Length; s++)
        {
            html.Append("<style>").Append(selectors[s]).Append("{--m").Append(s).Append(":1}</style>");
        }

        Document doc = Document.Parse(html.ToString());
        DocumentStyles styles = DocumentStyles.Create(doc);
        foreach (Node element in doc.Root.DescendantElements)
        {
            for (int s = 0; s < selectors.Length; s++)
            {
                bool matches = element.Matches(selectors[s]);
                bool styled = styles.GetStyle(element).TryGetCustomProperty("--m" + s, out _);

                // Custom properties inherit, so a descendant of a match has it too.
                Node up = element.ParentElement;
                while (!matches && !up.IsNull)
                {
                    matches = up.Matches(selectors[s]);
                    up = up.ParentElement;
                }

                Assert.True(matches == styled, $"{selectors[s]} on node {element.Index}: {matches} / {styled}");
            }
        }
    }
}
