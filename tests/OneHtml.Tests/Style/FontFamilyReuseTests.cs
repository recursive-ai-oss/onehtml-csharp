using System;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using RecursiveAI.OneHtml.Css;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Style;

/// <summary>A tree remembers the font family lists already parsed from it; the answers must be those of a first parse.</summary>
public class FontFamilyReuseTests
{
    private static readonly string[] Parts =
        ["Arial", "Noto", "Sans", "serif", "SERIF", "system-ui", "\"Segoe UI\"", "'q\"'", "inherit", "default", "-apple-system", ",", ",", ",", " ", " ", "/**/", "12px", "(", ")", "\\41"];

    private static string Text(Random r)
    {
        var sb = new StringBuilder();
        for (int n = r.Next(0, 9); n > 0; n--)
        {
            sb.Append(Parts[r.Next(Parts.Length)]).Append(r.Next(2) == 0 ? " " : "");
        }

        return sb.ToString();
    }

    private static string Parse(ComponentValueList value) =>
        TypedProperties.TryParseFontFamily(value, out FontFamilyValue? f)
            ? string.Join('|', f!.Names) + " " + string.Join('|', f.IsGeneric)
            : "invalid";

    [Fact]
    public void A_range_read_again_gives_what_a_new_tree_gives()
    {
        var r = new Random(3);
        for (int i = 0; i < 3000; i++)
        {
            string text = Text(r);
            ComponentValueList shared = CssTree.ParseComponentValueList(text).Values;

            // Two different ranges of one tree: all of it, and it with the space around it cut off.
            foreach (ComponentValueList value in new[] { shared, shared.Trimmed(), shared, shared.Trimmed() })
            {
                Assert.Equal(Parse(CssTree.ParseComponentValueList(text).Values), Parse(value));
            }
        }
    }

    [Fact]
    public void Many_lists_of_one_sheet_read_from_many_threads()
    {
        var r = new Random(5);
        string[] lists = Enumerable.Range(0, 1500).Select(i => "f" + i + ", " + Parts[r.Next(8)]).ToArray();
        CssTree sheet = CssTree.ParseStylesheet(string.Concat(lists.Select(l => "a{font-family:" + l + "}")));
        ComponentValueList[] values = sheet.Root.Children.Select(rule => rule.Children.First().Value).ToArray();
        string[] expected = lists.Select(l => Parse(CssTree.ParseComponentValueList(l).Values)).ToArray();
        Parallel.For(0, 8, _ =>
        {
            for (int i = 0; i < values.Length; i++)
            {
                Assert.Equal(expected[i], Parse(values[i]));
            }
        });
    }
}
