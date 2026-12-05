using System.Linq;
using System.Text;
using RecursiveAI.OneHtml.Css;
using RecursiveAI.OneHtml.Editing;
using RecursiveAI.OneHtml.Selectors;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Style;

/// <summary>The functional <c>:has-slotted(&lt;compound-selector&gt;)</c> (CSS Scoping 1 section 3.4): parsing, serialization, specificity and matching over flattened assigned nodes.</summary>
public class HasSlottedFunctionalTests
{
    private static Document Page(string html) => Document.Parse(Encoding.UTF8.GetBytes("<!doctype html>" + html));

    [Theory]
    [InlineData(":has-slotted(bar)")]
    [InlineData(":has-slotted([attr=\"foo\"])")]
    [InlineData(":has-slotted(*)")]
    [InlineData(":has-slotted(.class)")]
    [InlineData(":has-slotted(#id)")]
    [InlineData(":has-slotted(:not(foo))")]
    [InlineData(":has-slotted(:first-child)")]
    [InlineData(":has-slotted(foo):hover")]
    [InlineData(":has-slotted(div:has(> span))")]
    [InlineData(":not(:has-slotted(foo))")]
    [InlineData(":has-slotted")]
    [InlineData(":has-slotted(div + div)")]
    [InlineData(":has-slotted(a ~ b.c)")]
    public void Valid_forms_round_trip(string selector) => Assert.Equal(selector, SelectorList.Parse(selector).ToString());

    [Theory]
    [InlineData("::has-slotted(foo)")]
    [InlineData(":has-slotted()")]
    [InlineData(":has-slotted(0)")]
    [InlineData(":has-slotted(div > span)")]
    [InlineData(":has-slotted(div span)")]
    [InlineData(":has-slotted(a, b)")]
    public void Invalid_forms_are_refused(string selector) => Assert.False(SelectorList.IsValid(selector));

    [Fact]
    public void Specificity_adds_the_argument_to_the_pseudo_class()
    {
        Specificity plain = SelectorList.Parse(":has-slotted").MaxSpecificity;
        Specificity withId = SelectorList.Parse(":has-slotted(#a)").MaxSpecificity;
        Assert.Equal((0, 1, 0), (plain.A, plain.B, plain.C));
        Assert.Equal((1, 1, 0), (withId.A, withId.B, withId.C));
    }

    private static string SlotBackground(string slotted, string css)
    {
        Document doc = Page($"<div id=host><template shadowrootmode=open><style>slot{{display:block;background:red}} {css}</style><slot id=s></slot></template>{slotted}</div>");
        DocumentStyles st = DocumentStyles.Create(doc);
        return st.GetStyle(doc.GetElementById("host").ShadowRoot.GetElementById("s")).GetPropertyValue("background-color");
    }

    [Fact]
    public void The_argument_must_match_an_assigned_element()
    {
        Assert.Equal("green", SlotBackground("<span></span>", ":has-slotted(span){background:green}"));
        Assert.Equal("red", SlotBackground("<div></div>", ":has-slotted(span){background:green}"));
        Assert.Equal("green", SlotBackground("<div></div><span class=x></span>", ":has-slotted(.x){background:green}"));
        Assert.Equal("green", SlotBackground("<div></div>", ":has-slotted(*){background:green}"));
    }

    [Fact]
    public void A_sibling_combinator_in_the_argument_looks_at_the_light_tree_siblings()
    {
        // has-slotted-functional-007: the second div is a sibling of the first in the light tree, though it is assigned to another slot.
        Document doc = Page("<div id=host><template shadowrootmode=open><style>slot{display:block;background:red} :has-slotted(div + div){background:green}</style><slot id=a></slot><slot id=b name=after></slot></template><div></div><div slot=after></div></div>");
        DocumentStyles st = DocumentStyles.Create(doc);
        Node root = doc.GetElementById("host").ShadowRoot;
        Assert.Equal("red", st.GetStyle(root.GetElementById("a")).GetPropertyValue("background-color"));
        Assert.Equal("green", st.GetStyle(root.GetElementById("b")).GetPropertyValue("background-color"));
    }

    [Fact]
    public void Text_and_whitespace_do_not_match_a_universal_argument()
    {
        Assert.Equal("red", SlotBackground("  text ", ":has-slotted(*){background:green}"));
        Assert.Equal("green", SlotBackground("  text ", ":has-slotted{background:green}"));
    }

    [Fact]
    public void The_functional_form_beats_the_plain_one_by_specificity_and_negates_with_not()
    {
        Assert.Equal("green", SlotBackground("<span id=a></span>", ":has-slotted(#a){background:green} :has-slotted(span){background:blue}"));
        Assert.Equal("green", SlotBackground("<div></div>", "slot:not(:has-slotted(span)){background:green}"));
    }

    [Fact]
    public void Assigned_elements_are_flattened_through_nested_slots()
    {
        Document doc = Page("""
            <div id=outer><template shadowrootmode=open>
              <div id=inner><template shadowrootmode=open><style>slot{display:block;background:red} :has-slotted(em){background:green}</style><slot id=s></slot></template><slot id=fwd></slot></div>
            </template><em></em></div>
            """);
        DocumentStyles st = DocumentStyles.Create(doc);
        Node s = doc.GetElementById("outer").ShadowRoot.GetElementById("inner").ShadowRoot.GetElementById("s");
        Assert.Equal("green", st.GetStyle(s).GetPropertyValue("background-color"));
    }

    [Fact]
    public void Matches_works_through_the_query_api()
    {
        Document doc = Page("<div id=host><template shadowrootmode=open><slot id=a></slot><slot id=b name=n></slot></template><i></i><u slot=n class=k></u></div>");
        Node root = doc.GetElementById("host").ShadowRoot;
        Assert.Equal(["a"], root.QuerySelectorAll(":has-slotted(i)").Select(n => n.Id).ToArray());
        Assert.Equal(["b"], root.QuerySelectorAll(":has-slotted(.k)").Select(n => n.Id).ToArray());
        Assert.Equal(["a", "b"], root.QuerySelectorAll(":has-slotted").Select(n => n.Id).ToArray());
    }

    [Fact]
    public void A_restyle_after_an_edit_of_a_slotted_element_updates_the_slot()
    {
        Document doc = Page("<div id=host><template shadowrootmode=open><style>slot{display:block;background:red} :has-slotted(.x){background:green}</style><slot id=s></slot></template><span id=a></span></div>");
        DocumentStyles st = DocumentStyles.Create(doc);
        Assert.Equal("red", st.GetStyle(doc.GetElementById("host").ShadowRoot.GetElementById("s")).GetPropertyValue("background-color"));
        EditResult r = doc.Apply([Edit.SetAttribute(doc.GetElementById("a"), "class", "x")]);
        Assert.True(r.Succeeded, r.Failure);
        RestyleResult rs = st.Restyle(r);
        Document next = r.Document!;
        Node slot = next.GetElementById("host").ShadowRoot.GetElementById("s");
        Assert.Equal("green", rs.Styles.GetStyle(slot).GetPropertyValue("background-color"));
        Assert.Equal("green", DocumentStyles.Create(next).GetStyle(slot).GetPropertyValue("background-color"));
    }
}
