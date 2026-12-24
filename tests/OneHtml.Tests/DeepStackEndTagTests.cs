using System.Linq;
using Xunit;

namespace RecursiveAI.OneHtml.Tests;

/// <summary>
/// End tags under a deep stack of open elements are matched through an index by name. The tree is the one the walk down the stack
/// gives (HTML 13.2.6.4.7 "any other end tag", 13.2.6.5), so each shape is checked at a depth below and above the index.
/// </summary>
public class DeepStackEndTagTests
{
    [Theory]
    // Matches nothing: ignored.
    [InlineData("<svg>", "g", "</x></X></div-x>", "g")]
    // The HTML element below the foreign ones, reached through the HTML rules.
    [InlineData("<div><svg>", "g", "</div>", "body")]
    // A camel-case SVG name matches a lower-case end tag.
    [InlineData("<svg><foreignObject><svg>", "g", "</foreignobject>", "svg")]
    // In body: a special element stops the walk, a formatting of the same name does not help.
    [InlineData("<x-a><div>", "span", "</x-a></nope>", "span")]
    [InlineData("<div><x-a>", "span", "</x-a>", "div")]
    public void The_text_after_the_end_tags_lands_where_the_walk_puts_it(string prefix, string repeated, string endTags, string parent)
    {
        foreach (int depth in new[] { 3, 200 })
        {
            string html = "<!doctype html><body>" + prefix + string.Concat(Enumerable.Repeat("<" + repeated + ">", depth)) + endTags + "mark";
            Node node = Document.Parse(html).Root;
            while (!(node.Kind == NodeKind.Text && node.TextContent == "mark"))
            {
                node = node.LastChild;
            }

            Assert.Equal(parent, node.Parent.LocalName);
        }
    }
}
