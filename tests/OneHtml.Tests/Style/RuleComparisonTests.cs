using System;
using System.Linq;
using System.Text;
using RecursiveAI.OneHtml.Css;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Style;

/// <summary>A sheet change compares the rules of two gathers in place to find the ones that differ.</summary>
public class RuleComparisonTests
{
    private static readonly string[] Selectors = ["p", ".a", "div > p", "p::before"];
    private static readonly string[] Declarations = ["color:red", "color:blue", "--x: 1", "margin:0", "color : red"];

    [Fact]
    public void Comparing_in_place_agrees_with_comparing_the_written_form_of_each_rule()
    {
        var random = new Random(11);
        int same = 0, different = 0;
        for (int round = 0; round < 200; round++)
        {
            var a = Rules(Sheet(random));
            var b = Rules(Sheet(random));
            foreach (StyleRule x in a)
            {
                foreach (StyleRule y in b)
                {
                    bool expected = Written(x) == Written(y);
                    Assert.Equal(expected, StyleRule.SaysTheSame(x, y));
                    _ = expected ? same++ : different++;
                }
            }
        }

        Assert.True(same > 0 && different > 100, same + " " + different);
    }

    [Fact]
    public void Changed_rules_are_those_outside_a_common_order()
    {
        var random = new Random(12);
        for (int round = 0; round < 500; round++)
        {
            StyleRule[] a = Rules(Sheet(random) + Sheet(random)), b = Rules(Sheet(random) + Sheet(random));
            RuleChanges changes = RuleChanges.Between([.. a], [.. b]);

            // What is left of the two lists is one list, so nothing that stayed changed its place.
            Assert.Equal(a.Except(changes.Removed).Select(Written), b.Except(changes.Added).Select(Written));
        }
    }

    [Theory]
    [InlineData("a{top:0} p{top:0} b{top:0} s{top:0}", "i{top:0} a{top:0} p{top:0} u{top:0} b{top:0} s{top:0}", 0, 2)]
    [InlineData("p{color:red} div{color:red} .a{color:red}", "q{color:red} p{color:red} div{color:red} .a{color:red} s{color:red}", 0, 2)]
    [InlineData("i{color:red} p{color:red} div{color:red} .a{color:red}", "p{color:red} div{color:red} .a{color:red} i{color:red}", 1, 1)]
    [InlineData("p{color:red}", "p{color:red} p{color:red}", 0, 1)]
    public void Separate_insertions_count_only_what_was_inserted_and_a_moved_rule_counts(string before, string after, int removed, int added)
    {
        RuleChanges changes = RuleChanges.Between([.. Rules(before)], [.. Rules(after)]);
        Assert.Equal((removed, added), (changes.Removed.Count, changes.Added.Count));
    }

    [Theory]
    [InlineData("@container (min-width:1px){p{color:red}}", "p{color:red}")]
    [InlineData("@container (min-width:1px){p{color:red}}", "@container (min-width:2px){p{color:red}}")]
    [InlineData("@namespace url(http://www.w3.org/1999/xhtml); p{color:red}", "@namespace url(http://www.w3.org/2000/svg); p{color:red}")]
    public void A_rule_under_another_condition_or_namespace_is_another_rule(string before, string after) =>
        Assert.False(StyleRule.SaysTheSame(Rules(before).Single(), Rules(after).Single()));

    private static string Sheet(Random random)
    {
        var css = new StringBuilder();
        for (int i = random.Next(1, 5); i > 0; i--)
        {
            int layer = random.Next(3) == 0 ? random.Next(1, 5) : 0;
            css.Append(layer switch { 1 => "@layer a{", 2 => "@layer b{", 3 => "@layer a.b{", 4 => "@layer a{@layer b{", _ => string.Empty });
            css.Append(Selectors[random.Next(Selectors.Length)]).Append('{');
            css.AppendJoin(';', Enumerable.Range(0, random.Next(3) == 0 ? 2 : 1).Select(_ => Declarations[random.Next(Declarations.Length)]));
            css.Append('}').Append(layer == 0 ? string.Empty : layer == 4 ? "}}" : "}");
        }

        return css.ToString();
    }

    private static StyleRule[] Rules(string css) =>
        [.. DocumentStyles.Create(Document.Parse("<style>" + css + "</style><p>")).Engine.Db.Rules.Where(r => r.Origin == StyleOrigin.Author)];

    private static string Written(StyleRule r) =>
        (int)r.Origin + "|" + r.Layers!.PathOf(r.Layer) + "|" + r.SelectorText + "|" + string.Concat(r.DeclNodes.Select(d => d.Raw.ToString() + ";"));
}
