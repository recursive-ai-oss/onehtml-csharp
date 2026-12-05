using RecursiveAI.OneHtml.Css;
using RecursiveAI.OneHtml.Selectors;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Style;

/// <summary><c>::before::marker</c> and <c>::after::marker</c> (CSS Pseudo-Elements 4 section 4.2): the only pseudo-elements that chain, as WPT css-pseudo/parsing/tree-abiding-pseudo-elements.html lists them.</summary>
public class ChainedMarkerTests
{
    [Theory]
    [InlineData("::before::marker", true)]
    [InlineData("::after::marker", true)]
    [InlineData("foo.bar[baz]::after::marker", true)]
    [InlineData("::marker::marker", false)]
    [InlineData("::placeholder::marker", false)]
    [InlineData("::before::before", false)]
    [InlineData("::after::before", false)]
    [InlineData("::marker::before", false)]
    [InlineData("::placeholder::before", false)]
    [InlineData("::before::after", false)]
    [InlineData("::after::after", false)]
    [InlineData("::marker::after", false)]
    [InlineData("::before::placeholder", false)]
    [InlineData("::after::placeholder", false)]
    [InlineData("::marker::placeholder", false)]
    [InlineData("::before::marker::marker", false)]
    [InlineData("::before:marker", false)]
    [InlineData("::before::marker *", false)]
    [InlineData("::file-selector-button::before", false)]
    public void Only_before_and_after_take_a_marker(string selector, bool valid)
    {
        if (valid)
        {
            Assert.Equal(selector, SelectorList.Parse(selector).ToString());
        }
        else
        {
            Assert.Throws<SelectorSyntaxException>(() => SelectorList.Parse(selector));
        }
    }

    [Fact]
    public void The_marker_of_a_generated_box_is_styled_by_its_own_rules_and_inherits_from_the_box()
    {
        // WPT css/css-content/attr-chained-pseudo-001.html: attr() on the marker reads the originating element's attribute.
        Document d = Document.Parse("<style>div{margin-left:4em} div::after{content:'World';display:list-item;color:green;font-weight:bold} div::after::marker{content:attr(data-mark, 'failed ');color:blue}</style><div id=d data-mark='PASS '>Hello</div>");
        DocumentStyles s = DocumentStyles.Create(d);
        Node div = d.GetElementById("d");
        ComputedStyle marker = s.GetPseudoStyle(div, PseudoElementKind.AfterMarker)!;
        Assert.Equal("blue", marker.GetPropertyValue("color"));
        Assert.Equal("700", marker.GetComputedValue("font-weight"));
        Assert.Contains("attr(data-mark", marker.GetPropertyValue("content"));
        Assert.Equal("green", s.GetPseudoStyle(div, PseudoElementKind.After)!.GetPropertyValue("color"));
        Assert.Null(s.GetPseudoStyle(div, PseudoElementKind.BeforeMarker));
        Assert.Null(s.GetPseudoStyle(div, PseudoElementKind.Marker));
    }

    [Fact]
    public void Plain_marker_rules_do_not_reach_the_nested_marker_and_the_reverse()
    {
        Document d = Document.Parse("<style>li::marker{color:red} li::before{content:'b';display:list-item} li::before::marker{color:blue} li::after{content:'a';display:list-item}</style><ul><li id=i>x</li></ul>");
        DocumentStyles s = DocumentStyles.Create(d);
        Node li = d.GetElementById("i");
        Assert.Equal("red", s.GetPseudoStyle(li, PseudoElementKind.Marker)!.GetPropertyValue("color"));
        Assert.Equal("blue", s.GetPseudoStyle(li, PseudoElementKind.BeforeMarker)!.GetPropertyValue("color"));
        Assert.Null(s.GetPseudoStyle(li, PseudoElementKind.AfterMarker));
    }

    [Fact]
    public void Specificity_counts_both_pseudo_elements_and_the_later_equal_rule_wins()
    {
        Document d = Document.Parse("<style>.x::before{content:'b'} .x::before::marker{color:red} div.x::before::marker{color:blue} .x::before::marker{color:green}</style><div class=x id=d></div>");
        DocumentStyles s = DocumentStyles.Create(d);
        Assert.Equal("blue", s.GetPseudoStyle(d.GetElementById("d"), PseudoElementKind.BeforeMarker)!.GetPropertyValue("color"));
        Assert.Equal(new Specificity(0, 1, 2), SelectorList.Parse(".x::before::marker").GetSpecificity(0));
    }

    [Fact]
    public void A_shadow_trees_slotted_element_has_a_nested_marker()
    {
        Document d = Document.Parse("<div id=h><template shadowrootmode=open><style>::slotted(*)::before{content:'b';display:list-item} ::slotted(*)::before::marker{color:red}</style><slot></slot></template><p id=p>x</p></div>");
        DocumentStyles s = DocumentStyles.Create(d);
        Assert.Equal("red", s.GetPseudoStyle(d.GetElementById("p"), PseudoElementKind.BeforeMarker)!.GetPropertyValue("color"));
    }

    [Fact]
    public void A_live_style_serves_the_nested_marker_and_follows_state()
    {
        Document d = Document.Parse("<style>#d::before{content:'b';display:list-item} #d::before::marker{color:red} #d:hover::before::marker{color:blue}</style><div id=d>x</div>");
        LiveDocumentStyles live = LiveDocumentStyles.Create(DocumentStyles.Create(d));
        Node div = d.GetElementById("d");
        Assert.Equal("red", live.GetPseudoStyle(div, PseudoElementKind.BeforeMarker)!.GetPropertyValue("color"));
        live.ApplyState(ElementStateChange.Hover(div));
        Assert.Equal("blue", live.GetPseudoStyle(div, PseudoElementKind.BeforeMarker)!.GetPropertyValue("color"));
    }
}
