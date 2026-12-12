using System.Collections.Generic;
using System.Linq;
using RecursiveAI.OneHtml.Dom;
using RecursiveAI.OneHtml.Events;
using RecursiveAI.OneHtml.Mutation;
using RecursiveAI.OneHtml.Selectors;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Mutation;

/// <summary>
/// Every selector the style engine accepts is accepted by the DOM selector APIs (DOM Standard, ParentNode and Element; Selectors 4), and answered from
/// the live state. The pseudo-class names come from the parser's own table, so a pseudo-class added there is covered here at once.
/// </summary>
public class SelectorApiInventoryTests
{
    private const string Page =
        "<form id=f><input id=i required placeholder=p><input id=c type=checkbox checked><input id=d disabled><textarea id=ta readonly></textarea>" +
        "<select id=s><option>a</option></select><progress id=pr></progress><meter id=m value=1></meter></form>" +
        "<details id=de open><summary>s</summary></details><dialog id=dg></dialog><div id=po popover></div><a id=a href=#t>a</a><p id=t>x</p><x-el id=xe></x-el>" +
        "<video id=v></video><h1 id=h>h</h1>";

    public static IEnumerable<object[]> SimpleNames() => SelectorParser.SimplePseudoClassNames.Select(n => new object[] { n });

    [Theory]
    [MemberData(nameof(SimpleNames))]
    public void Every_simple_pseudo_class_is_accepted_by_all_four_apis(string name)
    {
        MutableDocument doc = MutableDocumentTests.Doc(Page);
        MutableNode i = MutableDocumentTests.Find(doc, "i");
        string sel = ":" + name;
        // Compile with the style engine's parser first: if it takes the selector, the DOM APIs must.
        SelectorList list = SelectorList.Parse(sel);
        Assert.NotNull(list);
        var all = doc.Root.QuerySelectorAll(sel);
        MutableNode first = doc.Root.QuerySelector(sel);
        Assert.Equal(all.Count > 0, !first.IsNull);
        if (name != "scope")
        {
            // :scope is the element the call is made on, so the answers differ by design.
            Assert.Equal(all.Contains(i), i.Matches(sel));
            Assert.Equal(all.Contains(i), i.Closest(sel).Equals(i));
        }

        // Inside a compound, a list and the logical combinators.
        i.Matches("input" + sel);
        i.Matches("body " + sel + ", :not(" + sel + ")");
        doc.Root.QuerySelectorAll(":is(" + sel + ", p):not(" + sel + ")");
        doc.Root.QuerySelectorAll(":where(" + sel + ") :has(" + sel + ")");

        // The read-only tree takes the same selector; with no interaction state the state pseudo-classes simply match nothing.
        Document snapshot = Document.Parse(Page);
        snapshot.Root.QuerySelectorAll(sel);
        snapshot.Root.QuerySelector(sel);
    }

    [Theory]
    [InlineData(":nth-child(2n+1)")]
    [InlineData(":nth-last-child(1 of p)")]
    [InlineData(":nth-of-type(odd)")]
    [InlineData(":nth-last-of-type(2)")]
    [InlineData(":lang(en)")]
    [InlineData(":dir(rtl)")]
    [InlineData(":state(open)")]
    [InlineData(":heading(1)")]
    [InlineData(":heading")]
    [InlineData(":has(> input)")]
    [InlineData(":not(:focus, :hover)")]
    [InlineData(":is(:focus-visible, :active)")]
    [InlineData(":where(:checked)")]
    [InlineData(":host")]
    [InlineData(":host(.a)")]
    [InlineData(":host-context(.a)")]
    [InlineData(":has-slotted(p)")]
    [InlineData("input:user-invalid ~ :placeholder-shown")]
    public void Functional_pseudo_classes_are_accepted(string sel)
    {
        MutableDocument doc = MutableDocumentTests.Doc(Page);
        SelectorList.Parse(sel);
        doc.Root.QuerySelectorAll(sel);
        doc.Root.QuerySelector(sel);
        MutableDocumentTests.Find(doc, "i").Matches(sel);
        MutableDocumentTests.Find(doc, "i").Closest(sel);
    }

    [Fact]
    public void State_pseudo_classes_answer_from_the_live_state()
    {
        MutableDocument doc = MutableDocumentTests.Doc(Page);
        MutableNode i = MutableDocumentTests.Find(doc, "i");
        MutableNode f = MutableDocumentTests.Find(doc, "f");
        MutableNode c = MutableDocumentTests.Find(doc, "c");
        Assert.True(doc.Root.QuerySelector(":focus-visible").IsNull);

        Assert.True(Focus.FocusElement(i));
        Assert.Equal(i, doc.Root.QuerySelector(":focus-visible"));
        Assert.Equal(i, doc.Root.QuerySelector(":focus"));
        Assert.True(i.Matches(":focus-visible"));
        Assert.Equal(i, i.Closest(":focus-visible"));
        Assert.Equal(i, i.Closest(":focus-within"));
        Assert.Equal(f, f.Closest(":focus-within"));
        Assert.Contains(f, doc.Root.QuerySelectorAll(":focus-within"));
        Assert.True(i.Matches(":is(:focus-visible, .none)"));
        Assert.True(f.Matches(":has(:focus-visible)"));
        doc.FocusVisible = false;
        Assert.True(doc.Root.QuerySelector(":focus-visible").IsNull);
        Assert.Equal(i, doc.Root.QuerySelector(":focus"));

        doc.HoverElement = c;
        Assert.True(f.Matches(":hover"));
        doc.ActiveElement = c;
        Assert.Equal(c, c.Closest(":active"));

        Assert.True(c.Matches(":checked"));
        doc.SetCheckedOverride(c, false);
        Assert.False(c.Matches(":checked"));
        doc.SetIndeterminateOverride(c, true);
        Assert.True(c.Matches(":indeterminate"));
        Assert.True(i.Matches(":invalid"));
        Assert.True(i.Matches(":placeholder-shown"));
        Assert.True(MutableDocumentTests.Find(doc, "d").Matches(":disabled"));
        Assert.True(MutableDocumentTests.Find(doc, "ta").Matches(":read-only"));
        Assert.True(MutableDocumentTests.Find(doc, "de").Matches(":open"));
        Assert.False(MutableDocumentTests.Find(doc, "po").Matches(":popover-open"));
        Assert.False(MutableDocumentTests.Find(doc, "dg").Matches(":modal"));
        Assert.False(MutableDocumentTests.Find(doc, "xe").Matches(":defined"));
        Assert.True(MutableDocumentTests.Find(doc, "xe").Matches(":not(:defined)"));
    }

    [Theory]
    [InlineData("")]
    [InlineData(":")]
    [InlineData(":nope")]
    [InlineData(":not()")]
    [InlineData("a >")]
    [InlineData("::")]
    [InlineData(":nth-child(")]
    public void Real_syntax_errors_throw_a_syntax_error(string sel)
    {
        MutableDocument doc = MutableDocumentTests.Doc(Page);
        foreach (System.Action act in new System.Action[]
        {
            () => doc.Root.QuerySelector(sel), () => doc.Root.QuerySelectorAll(sel),
            () => doc.DocumentElement.Matches(sel), () => doc.DocumentElement.Closest(sel),
        })
        {
            DomException e = Assert.Throws<DomException>(act);
            Assert.Equal(DomExceptionKind.SyntaxError, e.Kind);
        }
    }
}
