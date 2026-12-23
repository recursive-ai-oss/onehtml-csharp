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
