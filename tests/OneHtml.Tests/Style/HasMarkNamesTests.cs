using System.Collections.Generic;
using System.Text;
using RecursiveAI.OneHtml.Css;
using RecursiveAI.OneHtml.Dom;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Style;

/// <summary>Marking the matches of <c>:has()</c> arguments from the elements listed by name, in place of walking the tree for each.</summary>
public class HasMarkNamesTests
{
    private static readonly string[] Selectors =
    [
        // The first two are marked by walking; the rest from the names.
        "div:has(> .warm)",
        "div:has(.warmer)",
        "div:has(.a)",
        "div:has(> .A.b)",
        "div:has(+ #Two)",
        "span:has(~ em)",
        "section:has(foreignObject)",
        "section:has(FOREIGNOBJECT)",
        "section:has(EM.b)",
        "div:has(.a span ~ em)",
        "div:has(> .b + [title])",
        "section:has(.missing)",
        "div:has(:is(#two, .c) > em:not(.a))",
        "div:has(*.c)",
    ];

    private const string Body =
        "<section><div id=one><span class='a b a'></span><em class=B></em></div><div id=two class=c><em></em><p class=b></p><p title=t></p></div>"
        + "<div><div class=A><span></span><em></em></div></div></section><section><svg><foreignObject></foreignObject></svg></section>"
        + "<template><em class=a></em></template>";

    [Theory]
    [InlineData("<!doctype html>")]
    [InlineData("")] // quirks mode: classes and ids match ignoring case
    public void Styles_say_what_a_query_of_each_element_says(string doctype)
    {
        var css = new StringBuilder("<style>");
        for (int i = 0; i < Selectors.Length; i++)
        {
            css.Append("@property --r").Append(i).Append(" { syntax: '*'; inherits: false }");
            css.Append(Selectors[i]).Append(" { --r").Append(i).Append(": 1 }");
        }

        Document doc = Document.Parse(doctype + css + "</style>" + Body);
        DocumentStyles styles = DocumentStyles.Create(doc, null);
        var matched = new HashSet<int>();
        foreach (Node e in doc.DocumentElement.QuerySelectorAll("body, body *"))
        {
            ComputedStyle style = styles.GetStyle(e);
            for (int i = 0; i < Selectors.Length; i++)
            {
                bool expected = e.Matches(Selectors[i]);
                Assert.True(expected == style.GetPropertyValue("--r" + i).Length > 0, $"{e.LocalName}#{e.Id} {Selectors[i]}: {expected}");
                if (expected)
                {
                    matched.Add(i);
                }
            }
        }

        Assert.True(matched.Count >= 4, string.Join(",", matched));
    }

    [Fact]
    public void An_argument_is_tried_on_the_elements_it_names()
    {
        const int Items = 1000;
        var html = new StringBuilder("<!doctype html><style>");
        for (int i = 0; i < 20; i++)
        {
            html.Append(".host").Append(":has(.x").Append(i).Append(") { color: red }");
        }

        html.Append("</style><div class=host>");
        for (int i = 0; i < Items; i++)
        {
            html.Append("<p class=item></p>");
        }

        Document doc = Document.Parse(html.Append("</div>").ToString());
        DocumentStyles styles = DocumentStyles.Create(doc, null);
        RestyleWork.MarkTried = 0;
        styles.GetStyle(doc.DocumentElement.QuerySelector(".host"));

        // Two walks of the whole tree, then nothing: no element has the other names.
        Assert.InRange(RestyleWork.MarkTried, Items, 3 * Items);
    }
}
