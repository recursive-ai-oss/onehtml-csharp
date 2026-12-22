using System;
using System.Text;
using RecursiveAI.OneHtml.Css;
using RecursiveAI.OneHtml.Selectors;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Style;

/// <summary>
/// <c>::-webkit-scrollbar</c> and its family: non-standard, so what parses and matches here is what Chrome 156 does (which selectors it accepts was
/// asked of <c>CSS.supports('selector(...)')</c>; that the parts inherit from the element was read off a screenshot).
/// </summary>
public class ScrollbarPseudoElementTests
{
    private static Document Parse(string html) => Document.Parse(Encoding.UTF8.GetBytes("<!doctype html>" + html));

    private static string? Value(ComputedStyle? style, string property) => style?.GetPropertyValue(property);

    [Theory]
    [InlineData("::-webkit-scrollbar")]
    [InlineData("::-webkit-scrollbar-thumb:horizontal:hover")]
    [InlineData("::-webkit-scrollbar-track:window-inactive:corner-present")]
    [InlineData("::-webkit-scrollbar-track-piece:start:no-button:increment")]
    [InlineData("::-webkit-scrollbar-button:vertical:decrement:end:double-button:single-button:enabled")]
    [InlineData("::-webkit-scrollbar-corner:active:disabled")]
    [InlineData("::-webkit-resizer:hover")]
    [InlineData("::-webkit-scrollbar-thumb:not(:hover, :vertical)")]
    [InlineData("::-webkit-scrollbar-thumb:where(:horizontal, :hover)")]
    [InlineData("::-webkit-scrollbar-thumb:is(:not(:enabled))")]
    [InlineData("::details-content::-webkit-scrollbar")]
    [InlineData("::part(x)::-webkit-scrollbar-thumb:hover")]
    [InlineData("div:horizontal")]
    [InlineData(":window-inactive")]
    [InlineData("::selection:window-inactive")]
    public void Accepted_selectors(string selector) => Assert.True(SelectorList.IsValid(selector), selector);

    [Theory]
    [InlineData("::-webkit-scrollbar-thumb:focus")]
    [InlineData("::-webkit-scrollbar-thumb:first-child")]
    [InlineData("::-webkit-scrollbar-thumb:checked")]
    [InlineData("::-webkit-scrollbar-thumb:not(div)")]
    [InlineData("::-webkit-scrollbar-thumb:is(div)")]
    [InlineData("::-webkit-scrollbar-thumb:is(:focus)")]
    [InlineData("::-webkit-scrollbar-thumb:where()")]
    [InlineData("::-webkit-scrollbar-thumb:has(a)")]
    [InlineData("::-webkit-scrollbar::before")]
    [InlineData("::-webkit-scrollbar::-webkit-scrollbar-thumb")]
    [InlineData("::-webkit-scrollbar()")]
    [InlineData("::before::-webkit-scrollbar")]
    [InlineData("::slotted(*)::-webkit-scrollbar")]
    [InlineData("::before:horizontal")]
    public void Rejected_selectors(string selector) => Assert.False(SelectorList.IsValid(selector), selector);

    [Fact]
    public void A_rule_styles_the_scrollbar_of_the_elements_it_matches()
    {
        Document doc = Parse("<style>::-webkit-scrollbar{width:8px} #d::-webkit-scrollbar{height:4px;display:none}</style><div id=d></div><div id=e></div>");
        var styles = DocumentStyles.Create(doc);
        ComputedStyle d = styles.GetPseudoStyle(doc.GetElementById("d"), PseudoElementKind.WebkitScrollbar)!;
        Assert.Equal(("8px", "4px", "none"), (Value(d, "width"), Value(d, "height"), Value(d, "display")));
        ComputedStyle e = styles.GetPseudoStyle(doc.GetElementById("e"), PseudoElementKind.WebkitScrollbar)!;
        Assert.Equal(("8px", "auto"), (Value(e, "width"), Value(e, "height")));
        Assert.NotNull(styles.GetPseudoStyle(doc.DocumentElement, PseudoElementKind.WebkitScrollbar));
        Assert.Null(styles.GetPseudoStyle(doc.GetElementById("d"), PseudoElementKind.WebkitScrollbarThumb));
        Assert.Equal("auto", Value(styles.GetStyle(doc.GetElementById("e")), "width"));
    }

    [Fact]
    public void Each_name_has_its_own_kind_and_inherits_from_the_element()
    {
        Document doc = Parse("<style>#d{color:rgb(1, 2, 3)} #d::-webkit-scrollbar{color:yellow;width:1px} #d::-webkit-scrollbar-thumb{width:2px}"
            + "#d::-webkit-scrollbar-track{width:3px} #d::-webkit-scrollbar-track-piece{width:4px} #d::-webkit-scrollbar-button{width:5px}"
            + "#d::-webkit-scrollbar-corner{width:6px} #d::-webkit-resizer{width:7px}</style><div id=d></div>");
        var styles = DocumentStyles.Create(doc);
        Node d = doc.GetElementById("d");
        for (PseudoElementKind kind = PseudoElementKind.WebkitScrollbar; kind <= PseudoElementKind.WebkitResizer; kind++)
        {
            Assert.Equal((kind - PseudoElementKind.WebkitScrollbar + 1) + "px", Value(styles.GetPseudoStyle(d, kind), "width"));
        }

        // The parts inherit from the element, not from the scrollbar.
        Assert.Equal("rgb(1, 2, 3)", styles.GetPseudoStyle(d, PseudoElementKind.WebkitScrollbarThumb)!.GetComputedValue("color"));
    }

    private const string Stateful = "<style>#d::-webkit-scrollbar-thumb{color:black;width:1px} #d::-webkit-scrollbar-thumb:enabled{color:magenta}"
        + "#d::-webkit-scrollbar-thumb:horizontal{color:aqua} #d::-webkit-scrollbar-thumb:vertical:hover{color:red}"
        + "#d::-webkit-scrollbar-thumb:disabled{color:gray} #d::-webkit-scrollbar-thumb:not(:hover, :vertical){height:2px}"
        + "#d::-webkit-scrollbar-button:decrement:start{width:3px} #d:horizontal::-webkit-scrollbar-thumb{width:99px}"
        + "div:not(:horizontal){color:green}</style><div id=d></div>";

    private static void CheckStates(Func<PseudoElementKind, ScrollbarState, ComputedStyle?> read)
    {
        string? Thumb(ScrollbarState state, string property) => Value(read(PseudoElementKind.WebkitScrollbarThumb, state), property);

        Assert.Equal("magenta", Thumb(ScrollbarState.None, "color"));
        Assert.Equal("aqua", Thumb(ScrollbarState.Horizontal, "color"));
        Assert.Equal("magenta", Thumb(ScrollbarState.Vertical, "color"));
        Assert.Equal("red", Thumb(ScrollbarState.Vertical | ScrollbarState.Hover, "color"));
        Assert.Equal("gray", Thumb(ScrollbarState.Disabled, "color"));
        Assert.Equal("2px", Thumb(ScrollbarState.Horizontal, "height"));
        Assert.Equal("auto", Thumb(ScrollbarState.Hover, "height"));
        Assert.Equal("auto", Thumb(ScrollbarState.Vertical, "height"));
        Assert.Equal("2px", Thumb(ScrollbarState.None, "height"));

        // A pseudo-class before the pseudo-element asks about the element, which is never a scrollbar.
        Assert.Equal("1px", Thumb(ScrollbarState.Horizontal, "width"));

        Assert.Null(read(PseudoElementKind.WebkitScrollbarButton, ScrollbarState.None));
        Assert.Null(read(PseudoElementKind.WebkitScrollbarButton, ScrollbarState.Decrement));
        Assert.Equal("3px", Value(read(PseudoElementKind.WebkitScrollbarButton, ScrollbarState.Decrement | ScrollbarState.Start), "width"));
        Assert.Null(read(PseudoElementKind.WebkitResizer, ScrollbarState.Hover));
    }

    [Fact]
    public void The_state_given_with_the_box_decides_the_pseudo_classes()
    {
        Document doc = Parse(Stateful);
        var styles = DocumentStyles.Create(doc);
        Node d = doc.GetElementById("d");
        CheckStates((kind, state) => styles.GetPseudoStyle(d, kind, state));
        CheckStates((kind, state) => styles.GetPseudoStyle(d, kind, state));
        Assert.Equal("green", Value(styles.GetStyle(d), "color"));
        Assert.Throws<ArgumentException>(() => styles.GetPseudoStyle(d, PseudoElementKind.Before, ScrollbarState.Hover));
        Assert.Null(styles.GetPseudoStyle(d, PseudoElementKind.Before, ScrollbarState.None));

        var live = LiveDocumentStyles.Create(styles);
        CheckStates((kind, state) => live.GetPseudoStyle(d, kind, state));
        CheckStates((kind, state) => live.GetPseudoStyle(d, kind, state));
        Assert.Throws<ArgumentException>(() => live.GetPseudoStyle(d, PseudoElementKind.Before, ScrollbarState.Hover));
    }

    [Fact]
    public void The_element_state_before_the_pseudo_element_restyles_the_scrollbar()
    {
        Document doc = Parse("<style>#d::-webkit-scrollbar-thumb{width:1px} #d:hover::-webkit-scrollbar-thumb{width:2px} #d:hover::-webkit-scrollbar-thumb:vertical{width:3px}</style><div id=d></div>");
        Node d = doc.GetElementById("d");
        var styles = DocumentStyles.Create(doc);
        var live = LiveDocumentStyles.Create(styles);
        Assert.Equal("1px", Value(live.GetPseudoStyle(d, PseudoElementKind.WebkitScrollbarThumb, ScrollbarState.Vertical), "width"));
        live.ApplyState(ElementStateChange.Hover(d));
        Assert.Equal("2px", Value(live.GetPseudoStyle(d, PseudoElementKind.WebkitScrollbarThumb), "width"));
        Assert.Equal("3px", Value(live.GetPseudoStyle(d, PseudoElementKind.WebkitScrollbarThumb, ScrollbarState.Vertical), "width"));
        DocumentStyles hovered = styles.WithContext(StyleContext.Default.WithHover(d));
        Assert.Equal("3px", Value(hovered.GetPseudoStyle(d, PseudoElementKind.WebkitScrollbarThumb, ScrollbarState.Vertical), "width"));
    }

    [Fact]
    public void Rules_of_a_shadow_tree_reach_its_elements_and_exported_parts()
    {
        Document doc = Parse("<style>#h::part(p)::-webkit-scrollbar:horizontal{height:5px}</style><div id=h><template shadowrootmode=open>"
            + "<style>div::-webkit-scrollbar:horizontal{width:6px}</style><div part=p id=i></div></template></div>");
        Node inner = doc.GetElementById("h").ShadowRoot.QuerySelector("div");
        var styles = DocumentStyles.Create(doc);
        ComputedStyle s = styles.GetPseudoStyle(inner, PseudoElementKind.WebkitScrollbar, ScrollbarState.Horizontal)!;
        Assert.Equal(("6px", "5px"), (Value(s, "width"), Value(s, "height")));
        Assert.Null(styles.GetPseudoStyle(inner, PseudoElementKind.WebkitScrollbar));
    }
}
