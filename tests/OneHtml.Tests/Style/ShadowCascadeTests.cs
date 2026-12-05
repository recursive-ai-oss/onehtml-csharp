using System.Text;
using RecursiveAI.OneHtml.Css;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Style;

/// <summary>Scoped cascade over shadow trees: tree-scoped rules, :host, ::slotted(), ::part(), the cascade order across trees and flat-tree inheritance.</summary>
public class ShadowCascadeTests
{
    private static Document Page(string html) => Document.Parse(Encoding.UTF8.GetBytes("<!doctype html>" + html));

    private static string Bg(Document doc, DocumentStyles st, string id) => st.GetStyle(doc.GetElementById(id)).GetPropertyValue("background-color");

    [Fact]
    public void Slotted_rule_with_has_argument_matches_the_slotted_element()
    {
        Document doc = Page("""
            <div id=host><template shadowrootmode=open><style>slot{background:red} ::slotted(:has(:first-child)){background:green}</style><slot></slot></template><div id=s><div></div></div></div>
            """);
        DocumentStyles st = DocumentStyles.Create(doc);
        Assert.Equal("green", Bg(doc, st, "s"));
    }

    [Fact]
    public void Host_child_combinator_with_not()
    {
        Document doc = Page("""
            <my-host id=host><template shadowrootmode=open><style>:host > div{background:red} :host > :not(span){background:green}</style><div id=d></div></template></my-host>
            """);
        DocumentStyles st = DocumentStyles.Create(doc);
        Assert.Equal("green", st.GetStyle(doc.GetElementById("host").ShadowRoot.GetElementById("d")).GetPropertyValue("background-color"));
    }
}
