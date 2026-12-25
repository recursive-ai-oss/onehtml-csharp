using System;
using System.Text;
using RecursiveAI.OneHtml.Css;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Css;

/// <summary>
/// A long text is parsed in rented arrays that hold what an earlier parse left in them. Behind a long comment, random style text
/// must parse to what it parses to on its own.
/// </summary>
public class PooledParseDifferentialTests
{
    private static readonly string[] Pieces =
    [
        "a", " ", "{", "}", "(", ")", "[", "]", ":", ";", ",", "@media", "@font-face", "unicode-range", "U+4??", "u+0-7f", "--x", "!important",
        "!", "&", "\"", "'", "\\", "/*", "*/", "url(", "var(", "#i", ".c", "1px", "50%", "\n", "<!--", "-->", "src",
    ];

    private static readonly Func<string, CssTree>[] Entries =
    [
        s => CssTree.ParseStylesheet(s), s => CssTree.ParseDeclarationList(s), s => CssTree.ParseBlockContents(s), s => CssTree.ParseRule(s),
        s => CssTree.ParseDeclaration(s), s => CssTree.ParseComponentValue(s), s => CssTree.ParseComponentValueList(s), s => CssTree.ParseCommaSeparatedList(s),
    ];

    [Fact]
    public void A_long_text_parses_as_a_short_one()
    {
        // Leaves the pool's arrays full of another sheet's tokens and items.
        var dirt = new StringBuilder();
        for (int i = 0; i < 4000; i++)
        {
            dirt.Append("@media x { a[b]:c(d) { e: f(g) !important } } h { unicode-range: U+1??, U+2 }\n");
        }

        string lead = "/*" + new string('x', 9000) + "*/";
        var random = new Random(7);
        var text = new StringBuilder();
        for (int round = 0; round < 6000; round++)
        {
            text.Clear();
            for (int n = random.Next(40); n > 0; n--)
            {
                text.Append(Pieces[random.Next(Pieces.Length)]);
            }

            if (round % 100 == 0)
            {
                CssTree.ParseStylesheet(dirt.ToString());
            }

            string css = text.ToString();
            Func<string, CssTree> parse = Entries[round % Entries.Length];
            Assert.Equal(Dump(parse(css), 0), Dump(parse(lead + css), lead.Length));
        }
    }

    private static string Dump(CssTree tree, int shift)
    {
        var to = new StringBuilder();
        to.Append(tree.Error).Append('\n');
        Nodes(tree.Root, 0);
        Values(tree.Values);
        return to.ToString();

        void Nodes(CssNode node, int depth)
        {
            to.Append(depth).Append(' ').Append(node.Kind);
            if (depth > 0)
            {
                to.Append(' ').Append(node.Range.Start - shift).Append('+').Append(node.Range.Length);
            }

            if (node.Kind is CssNodeKind.Declaration or CssNodeKind.AtRule)
            {
                to.Append(' ').Append(node.Name);
            }

            to.Append('\n');
            if (node.Kind is CssNodeKind.Declaration)
            {
                Values(node.Value);
            }

            if (node.Kind is CssNodeKind.AtRule or CssNodeKind.QualifiedRule)
            {
                Values(node.Prelude);
            }

            foreach (CssNode child in node.Children)
            {
                Nodes(child, depth + 1);
            }
        }

        void Values(ComponentValueList list)
        {
            foreach (ComponentValue value in list)
            {
                to.Append(' ').Append(value.Kind).Append(':').Append(value.Range.Start - shift).Append('+').Append(value.Range.Length).Append('\n');
            }
        }
    }
}
