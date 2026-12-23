using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using RecursiveAI.OneHtml.Css;
using RecursiveAI.OneHtml.Selectors;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Style;

/// <summary>
/// <c>::scroll-button()</c> with <c>:enabled</c> and <c>:disabled</c>, the host-fed disabled set and the button defaults (CSS Overflow 5 section 3.4).
/// The WPT tests <c>css-overflow/scroll-markers/scroll-buttons-enabled*.html</c>, <c>scroll-buttons-appearance.html</c> and <c>root-scroll-button.html</c>
/// are translated: each one compares the computed style of the scroll button with the style of the <c>button</c> its reference page uses.
/// </summary>
public class ScrollButtonTests
{
    // What a button's look is made of: the properties the user-agent rules for buttons, and the reference pages, set.
    private static readonly string[] ButtonLook =
    [
        "display", "cursor", "box-sizing", "text-align", "appearance", "color", "background-color", "font-family", "font-size", "font-weight", "line-height", "letter-spacing",
        "padding-top", "padding-right", "padding-bottom", "padding-left",
        "border-top-style", "border-right-style", "border-bottom-style", "border-left-style",
        "border-top-width", "border-right-width", "border-bottom-width", "border-left-width",
        "border-top-color", "border-right-color", "border-bottom-color", "border-left-color",
    ];

    private static Document Parse(string html) => Document.Parse(Encoding.UTF8.GetBytes("<!doctype html>" + html));

    private static void AssertLooksLike(ComputedStyle scrollButton, ComputedStyle button, params string[] more)
    {
        foreach (string p in ButtonLook.Concat(more))
        {
            Assert.True(scrollButton.GetPropertyValue(p) == button.GetPropertyValue(p), $"{p}: scroll button '{scrollButton.GetPropertyValue(p)}', button '{button.GetPropertyValue(p)}'");
        }
    }

    [Theory]
    [InlineData("#s::scroll-button(inline-end):enabled", "#s::scroll-button(inline-end):enabled")]
    [InlineData("#s::scroll-button(*):disabled", "#s::scroll-button(*):disabled")]
    [InlineData("::scroll-button(UP):DISABLED", "::scroll-button(up):disabled")]
    [InlineData("button:disabled::scroll-button(next)", "button:disabled::scroll-button(next)")]
    [InlineData("#s::scroll-button(prev):hover", "#s::scroll-button(prev):hover")]
    public void Enabled_and_disabled_may_follow_a_scroll_button(string selector, string expected)
    {
        Assert.True(SelectorList.IsValid(selector));
        Assert.Equal(expected, SelectorList.Parse(selector).ToString());
    }

    [Theory]
    [InlineData("#s::scroll-button(up):checked")]
    [InlineData("#s::scroll-button(up):first-child")]
    [InlineData("#s::scroll-button(up)::before")]
    [InlineData("#s::scroll-marker:disabled")]
    [InlineData("#s::before:enabled")]
    public void Other_pseudo_classes_still_may_not_follow(string selector) => Assert.False(SelectorList.IsValid(selector));

    private const string Styled = "<style>#s::scroll-button(*){content:'x';background:blue} #s::scroll-button(*):enabled{background:gold} #s::scroll-button(*):disabled{background:gray}</style><div id=s></div>";

    [Fact]
    public void Every_button_is_enabled_unless_the_host_says_otherwise()
    {
        Document doc = Parse(Styled);
        Node s = doc.GetElementById("s");
        var styles = DocumentStyles.Create(doc);
        Assert.Equal("gold", styles.GetPseudoStyle(s, PseudoElementKind.ScrollButtonInlineEnd)!.GetPropertyValue("background-color"));

        StyleContext ctx = StyleContext.Default.WithDisabledScrollButtons([(s, PseudoElementKind.ScrollButtonInlineEnd), (s, PseudoElementKind.ScrollButtonInlineEnd)]);
        Assert.Single(ctx.DisabledScrollButtons);
        DocumentStyles disabled = styles.WithContext(ctx);
        Assert.Equal("gray", disabled.GetPseudoStyle(s, PseudoElementKind.ScrollButtonInlineEnd)!.GetPropertyValue("background-color"));
        Assert.Equal("gold", disabled.GetPseudoStyle(s, PseudoElementKind.ScrollButtonInlineStart)!.GetPropertyValue("background-color"));
        Assert.Equal("gold", styles.GetPseudoStyle(s, PseudoElementKind.ScrollButtonInlineEnd)!.GetPropertyValue("background-color"));
        Assert.Equal("gold", DocumentStyles.Create(doc, StyleContext.Default.WithDisabledScrollButtons(null)).GetPseudoStyle(s, PseudoElementKind.ScrollButtonUp)!.GetPropertyValue("background-color"));
    }

    [Fact]
    public void The_set_is_equal_by_value_and_validated()
    {
        Document doc = Parse(Styled);
        Node s = doc.GetElementById("s");
        StyleContext a = StyleContext.Default.WithDisabledScrollButtons([(s, PseudoElementKind.ScrollButtonUp), (s, PseudoElementKind.ScrollButtonDown)]);
        StyleContext b = StyleContext.Default.WithDisabledScrollButtons([(s, PseudoElementKind.ScrollButtonDown), (s, PseudoElementKind.ScrollButtonUp)]);
        Assert.Equal(a, b);
        Assert.NotEqual(a, StyleContext.Default);
        Assert.Equal([PseudoElementKind.ScrollButtonUp, PseudoElementKind.ScrollButtonDown], a.DisabledScrollButtons.Select(p => p.Kind).ToArray());
        Assert.False(a.HasInteractionState);
        Assert.Throws<ArgumentException>(() => StyleContext.Default.WithDisabledScrollButtons([(s, PseudoElementKind.Before)]));
        Document other = Parse(Styled);
        Assert.Throws<ArgumentException>(() => DocumentStyles.Create(other, a));
    }

    [Fact]
    public void A_disabled_originating_element_is_not_a_disabled_button()
    {
        Document doc = Parse("<style>button::scroll-button(*){content:'';color:red} button:disabled::scroll-button(*){color:blue}</style><button id=b disabled></button>");
        Node b = doc.GetElementById("b");
        var styles = DocumentStyles.Create(doc);
        Assert.Equal("blue", styles.GetPseudoStyle(b, PseudoElementKind.ScrollButtonUp)!.GetPropertyValue("color"));
    }

    [Fact]
    public void Only_user_agent_defaults_leave_a_button_without_a_style()
    {
        Document doc = Parse("<div id=s></div>");
        var styles = DocumentStyles.Create(doc);
        Assert.Null(styles.GetPseudoStyle(doc.GetElementById("s"), PseudoElementKind.ScrollButtonNext));
    }

    [Fact]
    public void Live_styles_follow_the_set_and_rebuild_only_the_buttons_that_changed()
    {
        Document doc = Parse(Styled);
        Node s = doc.GetElementById("s");
        LiveDocumentStyles live = LiveDocumentStyles.Create(DocumentStyles.Create(doc));
        ComputedStyle up0 = live.GetPseudoStyle(s, PseudoElementKind.ScrollButtonUp)!;
        ComputedStyle down0 = live.GetPseudoStyle(s, PseudoElementKind.ScrollButtonDown)!;
        Assert.Equal("gold", down0.GetPropertyValue("background-color"));

        live.SetScrollButtonDisabled(s, PseudoElementKind.ScrollButtonDown, true);
        Assert.Equal("gray", live.GetPseudoStyle(s, PseudoElementKind.ScrollButtonDown)!.GetPropertyValue("background-color"));
        Assert.Same(up0, live.GetPseudoStyle(s, PseudoElementKind.ScrollButtonUp));
        Assert.Equal([(s.Index, PseudoElementKind.ScrollButtonDown)], live.DisabledScrollButtons.Select(p => (p.Element.Index, p.Kind)).ToArray());
        Assert.Equal(0, live.ChangedElementCount);

        // The same state again changes nothing; replacing the set moves only the buttons that differ.
        ComputedStyle down1 = live.GetPseudoStyle(s, PseudoElementKind.ScrollButtonDown)!;
        live.SetScrollButtonDisabled(s, PseudoElementKind.ScrollButtonDown, true);
        Assert.Same(down1, live.GetPseudoStyle(s, PseudoElementKind.ScrollButtonDown));
        live.SetDisabledScrollButtons([(s, PseudoElementKind.ScrollButtonDown), (s, PseudoElementKind.ScrollButtonUp)]);
        Assert.Same(down1, live.GetPseudoStyle(s, PseudoElementKind.ScrollButtonDown));
        Assert.Equal("gray", live.GetPseudoStyle(s, PseudoElementKind.ScrollButtonUp)!.GetPropertyValue("background-color"));
        live.SetDisabledScrollButtons(null);
        Assert.Equal("gold", live.GetPseudoStyle(s, PseudoElementKind.ScrollButtonDown)!.GetPropertyValue("background-color"));
        Assert.Empty(live.DisabledScrollButtons);

        // Live and static agree, and the snapshot carries the set.
        live.SetDisabledScrollButtons([(s, PseudoElementKind.ScrollButtonPrev)]);
        DocumentStyles snap = live.ToSnapshot();
        foreach (PseudoElementKind k in Enum.GetValues<PseudoElementKind>().Where(k => k is >= PseudoElementKind.ScrollButtonUp and <= PseudoElementKind.ScrollButtonNext))
        {
            Assert.Null(snap.GetPseudoStyle(s, k)!.FirstComputedDifference(live.GetPseudoStyle(s, k)!));
        }

        Assert.Equal("gray", snap.GetPseudoStyle(s, PseudoElementKind.ScrollButtonPrev)!.GetPropertyValue("background-color"));
        Assert.Throws<ArgumentException>(() => live.SetScrollButtonDisabled(s, PseudoElementKind.After, true));
        Assert.Throws<ArgumentException>(() => live.SetDisabledScrollButtons([(Parse("<p id=q>").GetElementById("q"), PseudoElementKind.ScrollButtonUp)]));
        Assert.Single(live.DisabledScrollButtons);

        // Created from styles that already name disabled buttons, the live styles start with them.
        LiveDocumentStyles started = LiveDocumentStyles.Create(DocumentStyles.Create(doc, StyleContext.Default.WithDisabledScrollButtons([(s, PseudoElementKind.ScrollButtonLeft)])));
        Assert.Equal("gray", started.GetPseudoStyle(s, PseudoElementKind.ScrollButtonLeft)!.GetPropertyValue("background-color"));
        Assert.Equal("gold", started.GetPseudoStyle(s, PseudoElementKind.ScrollButtonRight)!.GetPropertyValue("background-color"));
    }

    // ---- WPT css-overflow/scroll-markers: scroll-buttons-enabled.html, -rtl, -vertical-ltr ----

    private static string EnabledPage(string scrollerExtra) => $$"""
        <style>
          * { margin: 0; font-family: Ahem; }
          #scroller { width: 600px; height: 300px; overflow: auto; scroll-marker-group: after; white-space: nowrap; {{scrollerExtra}} }
          #scroller div { background: green; display: inline-block; width: 600px; height: 270px; }
          #scroller::scroll-marker-group { border: 3px solid black; padding: 5px; display: flex; height: 20px; width: 40px; }
          #scroller::scroll-button(inline-end) { content: "p"; font-family: Ahem; background: blue; display: flex; height: 20px; width: 20px; }
          #scroller::scroll-button(inline-end):enabled { background: gold; }
          #scroller div::scroll-marker { content: ""; width: 10px; height: 10px; background-color: blue; border-radius: 100%; display: inline-block; }
        </style>
        <div id="scroller"><div></div><div></div></div>
        <button id="ref">p</button>
        """;

    // scroll-buttons-enabled-ref.html styles its button with the declarations the ::scroll-button(inline-end):enabled rule gives.
    private const string EnabledRefStyle = "<style>* { margin: 0; font-family: Ahem; } #ref { background: gold; display: flex; height: 20px; width: 20px; }</style>";

    [Theory]
    [InlineData("")]
    [InlineData("direction: rtl;")]
    [InlineData("writing-mode: vertical-lr;")]
    public void A_button_the_host_leaves_enabled_matches_the_enabled_rule_and_looks_like_the_reference_button(string scrollerExtra)
    {
        Document page = Parse(EnabledPage(scrollerExtra));
        Document reference = Parse(EnabledRefStyle + "<button id=ref>p</button>");
        DocumentStyles styles = DocumentStyles.Create(page);
        ComputedStyle button = styles.GetPseudoStyle(page.GetElementById("scroller"), PseudoElementKind.ScrollButtonInlineEnd)!;
        Assert.Equal("gold", button.GetPropertyValue("background-color"));
        AssertLooksLike(button, DocumentStyles.Create(reference).GetStyle(reference.GetElementById("ref")), "width", "height");

        // The host says the container cannot scroll that way: the :enabled rule no longer applies.
        DocumentStyles cannot = styles.WithContext(StyleContext.Default.WithDisabledScrollButtons([(page.GetElementById("scroller"), PseudoElementKind.ScrollButtonInlineEnd)]));
        Assert.Equal("blue", cannot.GetPseudoStyle(page.GetElementById("scroller"), PseudoElementKind.ScrollButtonInlineEnd)!.GetPropertyValue("background-color"));
    }

    // ---- scroll-buttons-appearance.html ----

    [Fact]
    public void Disabled_scroll_buttons_look_like_the_reference_disabled_buttons_with_appearance_auto_and_none()
    {
        Document page = Parse("""
            <style>
              div::scroll-button(block-start) { content: "appearance: auto"; }
              div::scroll-button(block-end) { content: "appearance: none"; appearance: none; }
            </style>
            <p>Test passes if there are two buttons.</p>
            <div id=d></div>
            """);
        Document reference = Parse("""
            <style>.none { appearance: none; }</style>
            <p>Test passes if there are two buttons.</p>
            <div></div>
            <button id=a disabled="true">appearance: auto</button><button id=n disabled="true" class="none">appearance: none</button>
            """);
        Node d = page.GetElementById("d");
        DocumentStyles styles = DocumentStyles.Create(page, StyleContext.Default.WithDisabledScrollButtons([(d, PseudoElementKind.ScrollButtonBlockStart), (d, PseudoElementKind.ScrollButtonBlockEnd)]));
        DocumentStyles refStyles = DocumentStyles.Create(reference);
        ComputedStyle auto = styles.GetPseudoStyle(d, PseudoElementKind.ScrollButtonBlockStart)!;
        ComputedStyle none = styles.GetPseudoStyle(d, PseudoElementKind.ScrollButtonBlockEnd)!;
        AssertLooksLike(auto, refStyles.GetStyle(reference.GetElementById("a")));
        AssertLooksLike(none, refStyles.GetStyle(reference.GetElementById("n")));
        Assert.Equal("auto", auto.GetPropertyValue("appearance"));
        Assert.Equal("none", none.GetPropertyValue("appearance"));
        Assert.Equal("rgba(16, 16, 16, 0.3)", auto.GetPropertyValue("color"));

        // Enabled, the same buttons look like an enabled button.
        ComputedStyle enabled = DocumentStyles.Create(page).GetPseudoStyle(d, PseudoElementKind.ScrollButtonBlockStart)!;
        Document plain = Parse("<button id=b>x</button>");
        AssertLooksLike(enabled, DocumentStyles.Create(plain).GetStyle(plain.GetElementById("b")));
    }

    // ---- root-scroll-button.html ----

    [Fact]
    public void A_scroll_button_of_the_root_element_looks_like_a_button()
    {
        Document page = Parse("""
            <style>
              body { margin: 0; }
              :root::scroll-button(block-end) { content: "down"; position: absolute; top: 0; }
              div { width: 600px; height: 300px; margin-bottom: 20px; background: green; }
            </style>
            <div></div><div></div><div></div>
            """);
        Document reference = Parse("""
            <style>body { margin: 0; }</style>
            <button id=b style="position: absolute;">down</button>
            """);
        ComputedStyle button = DocumentStyles.Create(page).GetPseudoStyle(page.DocumentElement, PseudoElementKind.ScrollButtonBlockEnd)!;
        AssertLooksLike(button, DocumentStyles.Create(reference).GetStyle(reference.GetElementById("b")), "position");
        Assert.Equal("absolute", button.GetPropertyValue("position"));
        Assert.True(button.GetPropertyValue("top") is "0" or "0px");
    }
}
