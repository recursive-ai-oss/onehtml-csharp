using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using RecursiveAI.OneHtml.Css;
using RecursiveAI.OneHtml.Mutation;
using RecursiveAI.OneHtml.Selectors;
using RecursiveAI.OneHtml.Tests.Events;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Style;

/// <summary>
/// Element state the host supplies: the media resource pseudo-classes (Selectors 4) and <c>:open</c> for pickers, restyled through the live styles; plus
/// <c>forced-color-adjust</c> (CSS Color Adjust 1), the link colors under forced colors, and <c>app-region</c>.
/// </summary>
public class HostStateTests
{
    private static readonly (string Pseudo, FormStateKind Kind)[] Media =
    [
        ("playing", FormStateKind.Playing), ("paused", FormStateKind.Paused), ("seeking", FormStateKind.Seeking), ("buffering", FormStateKind.Buffering),
        ("stalled", FormStateKind.Stalled), ("muted", FormStateKind.Muted), ("volume-locked", FormStateKind.VolumeLocked),
    ];

    [Fact] // each media pseudo-class matches exactly the elements the host marked, and nothing before
    public void Media_pseudo_classes_match_host_marked_elements()
    {
        foreach ((string pseudo, FormStateKind kind) in Media)
        {
            MutableDocument d = EV.Doc("<video id=v></video><video id=w></video>");
            MutableNode v = EV.In(d, "v");
            Assert.False(v.Matches(":" + pseudo));
            d.SetFormState(v, kind, true);
            Assert.True(v.Matches(":" + pseudo), pseudo);
            Assert.False(EV.In(d, "w").Matches(":" + pseudo), pseudo);
            foreach ((string other, _) in Media)
            {
                Assert.Equal(other == pseudo, v.Matches(":" + other));
            }

            d.SetFormState(v, kind, null);
            Assert.False(v.Matches(":" + pseudo));
        }
    }

    [Fact] // the state sits beside the 16 older bits: setting one kind leaves the others alone
    public void Kinds_do_not_disturb_each_other()
    {
        MutableDocument d = EV.Doc("<input id=i type=checkbox><video id=v></video>");
        MutableNode i = EV.In(d, "i");
        d.SetFormState(i, FormStateKind.Modal, true);
        d.SetFormState(i, FormStateKind.Open, true);
        d.SetFormState(i, FormStateKind.VolumeLocked, true);
        d.SetFormState(i, FormStateKind.Checked, true);
        Assert.True(d.GetFormState(i, FormStateKind.Modal));
        Assert.True(d.GetFormState(i, FormStateKind.Open));
        Assert.True(d.GetFormState(i, FormStateKind.VolumeLocked));
        Assert.True(d.GetFormState(i, FormStateKind.Checked));
        Assert.Null(d.GetFormState(i, FormStateKind.Muted));
        d.SetFormState(i, FormStateKind.Open, false);
        Assert.False(d.GetFormState(i, FormStateKind.Open));
        Assert.True(d.GetFormState(i, FormStateKind.VolumeLocked));
    }

    [Fact] // the selector reports the new dependency, and :autofill and friends still never match
    public void Dependencies_name_host_state()
    {
        Assert.NotEqual(SelectorDependencies.None, SelectorList.Parse("video:muted").Dependencies & SelectorDependencies.HostState);
        Assert.NotEqual(SelectorDependencies.None, SelectorList.Parse("select:open").Dependencies & SelectorDependencies.HostState);
        Assert.Equal(SelectorDependencies.None, SelectorList.Parse("div:hover").Dependencies & SelectorDependencies.HostState);
        Assert.NotEqual(SelectorDependencies.None, SelectorList.Parse("a:autofill").Dependencies & SelectorDependencies.NeverMatches);
    }

    private static string Color(LiveDocumentStyles live, WorkingSnapshot s, MutableDocument d, string id) =>
        live.GetStyle(s.ToNode(EV.In(d, id))).GetPropertyValue("color");

    [Fact] // a host state change restyles the element, and only what depends on it
    public void Host_state_change_restyles_live_styles()
    {
        MutableDocument d = EV.Doc("<style>video:muted{color:red} video:playing{color:blue} video:paused{color:green} div{color:black}</style><video id=v></video><video id=w></video><div id=x></div>");
        WorkingSnapshot s = d.Snapshot();
        LiveDocumentStyles live = LiveDocumentStyles.Create(DocumentStyles.Create(s.Document));
        string before = Color(live, s, d, "v");
        Assert.NotEqual("red", before);

        d.SetFormState(EV.In(d, "v"), FormStateKind.Muted, true);
        var changes = new List<FormStateChange>();
        Assert.True(d.TakeFormStateChanges(s, changes) > 0);
        live.ApplyFormState(CollectionsMarshal.AsSpan(changes));
        Assert.Equal("red", Color(live, s, d, "v"));
        Assert.Equal(before, Color(live, s, d, "w"));
        Assert.True(live.ChangedElementCount > 0);
        Assert.True(live.ChangedElementCount <= 2, "only the marked element (and nothing wide) restyles");

        d.SetFormState(EV.In(d, "v"), FormStateKind.Playing, true);
        changes.Clear();
        d.TakeFormStateChanges(s, changes);
        live.ApplyFormState(CollectionsMarshal.AsSpan(changes));
        Assert.Equal("blue", Color(live, s, d, "v")); // :playing is declared after :muted at equal specificity

        DocumentStyles fresh = DocumentStyles.Create(s.Document, new StyleContext { FormState = d.GetFormStateOverrides(s) });
        foreach (string id in new[] { "v", "w", "x" })
        {
            Node n = s.ToNode(EV.In(d, id));
            Assert.Equal(fresh.GetStyle(n).GetPropertyValue("color"), live.GetStyle(n).GetPropertyValue("color"));
        }

        d.SetFormState(EV.In(d, "v"), FormStateKind.Muted, null);
        d.SetFormState(EV.In(d, "v"), FormStateKind.Playing, null);
        changes.Clear();
        d.TakeFormStateChanges(s, changes);
        live.ApplyFormState(CollectionsMarshal.AsSpan(changes));
        Assert.Equal(before, Color(live, s, d, "v"));
    }

    [Fact] // the override carries to a static StyleContext too
    public void Style_context_carries_host_state()
    {
        Document doc = Document.Parse(Encoding.UTF8.GetBytes("<!doctype html><style>audio:muted{color:red}</style><audio id=a></audio>"));
        Node a = doc.GetElementById("a");
        Assert.NotEqual("red", DocumentStyles.Create(doc).GetStyle(a).GetPropertyValue("color"));
        var ctx = new StyleContext { FormState = FormStateOverrides.Empty.WithMuted(a, true) };
        Assert.Equal("red", DocumentStyles.Create(doc, ctx).GetStyle(a).GetPropertyValue("color"));
        Assert.True(FormStateOverrides.Empty.WithMuted(a, true).GetMuted(a));
    }

    [Fact] // :open: the attribute for details and dialog, the host state for a picker, and the host state wins
    public void Open_follows_attributes_and_host_state()
    {
        MutableDocument d = EV.Doc("<details id=a open></details><details id=b></details><dialog id=c open></dialog><select id=s></select><input id=i type=date>");
        Assert.True(EV.In(d, "a").Matches(":open"));
        Assert.False(EV.In(d, "b").Matches(":open"));
        Assert.True(EV.In(d, "c").Matches(":open"));
        Assert.False(EV.In(d, "s").Matches(":open"));
        Assert.False(EV.In(d, "i").Matches(":open"));

        d.SetFormState(EV.In(d, "s"), FormStateKind.Open, true);
        d.SetFormState(EV.In(d, "i"), FormStateKind.Open, true);
        d.SetFormState(EV.In(d, "a"), FormStateKind.Open, false);
        Assert.True(EV.In(d, "s").Matches(":open"));
        Assert.True(EV.In(d, "i").Matches(":open"));
        Assert.False(EV.In(d, "a").Matches(":open"));
        d.SetFormState(EV.In(d, "a"), FormStateKind.Open, null);
        Assert.True(EV.In(d, "a").Matches(":open"));
    }

    [Fact] // a picker opening restyles through the live styles
    public void Open_picker_restyles()
    {
        MutableDocument d = EV.Doc("<style>select{color:black} select:open{color:red}</style><select id=s><option>a</option></select>");
        WorkingSnapshot s = d.Snapshot();
        LiveDocumentStyles live = LiveDocumentStyles.Create(DocumentStyles.Create(s.Document));
        Assert.Equal("black", Color(live, s, d, "s"));
        d.SetFormState(EV.In(d, "s"), FormStateKind.Open, true);
        var changes = new List<FormStateChange>();
        d.TakeFormStateChanges(s, changes);
        live.ApplyFormState(CollectionsMarshal.AsSpan(changes));
        Assert.Equal("red", Color(live, s, d, "s"));
    }

    private static ComputedStyle Style(string html, string id, bool forced = false, bool dark = false)
    {
        Document doc = Document.Parse(Encoding.UTF8.GetBytes("<!doctype html>" + html));
        StyleContext ctx = forced ? StyleContext.Default.WithMedia(MediaFeatures.Default with { ForcedColors = true }) : StyleContext.Default;
        return DocumentStyles.Create(doc, ctx).GetStyle(doc.GetElementById(id));
    }

    [Fact]
    public void Forced_color_adjust_is_parsed_and_inherited()
    {
        ComputedStyle s = Style("<div style='forced-color-adjust:none'><p id=t>x</p></div>", "t");
        Assert.Equal(ForcedColorAdjustValue.None, s.ForcedColorAdjust);
        Assert.Equal("none", s.GetComputedValue("forced-color-adjust"));
        Assert.Equal(ForcedColorAdjustValue.Auto, Style("<p id=t>x</p>", "t").ForcedColorAdjust);
        Assert.Equal(ForcedColorAdjustValue.PreserveParentColor, Style("<p id=t style='forced-color-adjust:preserve-parent-color'>x</p>", "t").ForcedColorAdjust);
        Assert.Equal(ForcedColorAdjustValue.Auto, Style("<div style='forced-color-adjust:none'><p id=t style='forced-color-adjust:auto'>x</p></div>", "t").ForcedColorAdjust);
        // An invalid value is dropped, so the inherited value stands.
        Assert.Equal(ForcedColorAdjustValue.None, Style("<div style='forced-color-adjust:none'><p id=t style='forced-color-adjust:bogus'>x</p></div>", "t").ForcedColorAdjust);
    }

    [Fact]
    public void App_region_is_known_and_not_inherited()
    {
        ComputedStyle s = Style("<div style='app-region:drag'><p id=t>x</p></div>", "t");
        Assert.Equal(AppRegionValue.None, s.AppRegion);
        Assert.Equal(AppRegionValue.Drag, Style("<p id=t style='app-region:drag'>x</p>", "t").AppRegion);
        Assert.Equal(AppRegionValue.NoDrag, Style("<p id=t style='-webkit-app-region:no-drag'>x</p>", "t").AppRegion);
        Assert.Equal(AppRegionValue.None, Style("<p id=t style='app-region:sideways'>x</p>", "t").AppRegion);
        Assert.True(PropertyTable.TryGet("app-region", out PropertyInfo? info));
        Assert.Equal(PropertyInheritance.No, info!.Inherited);
    }

    [Fact] // forced colors: links take the system link color of the used color scheme, not the fixed blue
    public void Links_use_system_colors_under_forced_colors()
    {
        const string Page = "<html style='color-scheme:dark'><body><a id=t href='/x'>x</a></body></html>";
        Assert.Equal("rgb(0, 0, 238)", Style(Page, "t").GetComputedValue("color"));
        Assert.Equal("rgb(158, 158, 255)", Style(Page, "t", forced: true).GetComputedValue("color"));
        Assert.Equal("rgb(0, 0, 238)", Style("<a id=t href='/x'>x</a>", "t", forced: true).GetComputedValue("color"));
    }

    private static (Document Doc, DocumentStyles Styles) Visited(string html, bool forced = false, params string[] visitedIds)
    {
        Document doc = Document.Parse(Encoding.UTF8.GetBytes("<!doctype html>" + html));
        StyleContext ctx = forced ? StyleContext.Default.WithMedia(MediaFeatures.Default with { ForcedColors = true }) : StyleContext.Default;
        ctx = ctx.WithVisitedLinks(visitedIds.Select(id => doc.GetElementById(id)).ToArray());
        return (doc, DocumentStyles.Create(doc, ctx));
    }

    [Fact] // Selectors 4 8.3: :visited paints visited links; the ordinary style and selectors answer as if nothing were visited
    public void Visited_links_paint_with_visited_rules_and_nothing_else_shows_them()
    {
        (Document doc, DocumentStyles st) = Visited("<style>a:link{color:blue} a:visited{color:red;margin-left:9px} a:visited span{color:green}</style><a id=v href=/v><span id=s>x</span></a><a id=u href=/u>y</a>", false, "v");
        Node v = doc.GetElementById("v");
        Node u = doc.GetElementById("u");
        Assert.Equal("rgb(0, 0, 255)", st.GetStyle(v).GetComputedValue("color"));
        Assert.Equal("0px", st.GetStyle(v).GetComputedValue("margin-left"));
        Assert.Equal("rgb(255, 0, 0)", st.GetVisitedStyle(v).GetComputedValue("color"));
        Assert.Equal("rgb(0, 128, 0)", st.GetVisitedStyle(doc.GetElementById("s")).GetComputedValue("color"));
        Assert.Equal("rgb(0, 0, 255)", st.GetVisitedStyle(u).GetComputedValue("color"));
        Assert.False(v.Matches(":visited"));
        Assert.True(v.Matches(":link"));
        Assert.True(v.Matches(":any-link"));
        Assert.True(doc.Root.QuerySelector("a:visited").IsNull);
        Assert.Contains("color", DocumentStyles.VisitedColorProperties);
        Assert.DoesNotContain("margin-left", DocumentStyles.VisitedColorProperties);
    }

    [Fact]
    public void Without_a_visited_function_the_visited_style_is_the_plain_style()
    {
        Document doc = Document.Parse(Encoding.UTF8.GetBytes("<!doctype html><style>a:visited{color:red}</style><a id=v href=/v>x</a>"));
        DocumentStyles st = DocumentStyles.Create(doc);
        Assert.Same(st.GetStyle(doc.GetElementById("v")), st.GetVisitedStyle(doc.GetElementById("v")));
        Assert.Equal("rgb(0, 0, 238)", st.GetVisitedStyle(doc.GetElementById("v")).GetComputedValue("color"));
    }

    [Fact] // forced colors: links take LinkText, visited links VisitedText; an author color on the link wins at this layer
    public void Forced_colors_give_links_link_text_and_visited_text()
    {
        (Document doc, DocumentStyles st) = Visited("<a id=v href=/v>x</a><a id=u href=/u>y</a>", true, "v");
        Node v = doc.GetElementById("v");
        Node u = doc.GetElementById("u");
        Assert.Equal("rgb(0, 0, 238)", st.GetStyle(v).GetComputedValue("color"));
        Assert.Equal("rgb(85, 26, 139)", st.GetVisitedStyle(v).GetComputedValue("color"));
        Assert.Equal("rgb(0, 0, 238)", st.GetVisitedStyle(u).GetComputedValue("color"));
        // A reset such as `a { color: inherit }` is an author rule and beats the user-agent colors in the cascade, so the link takes its parent's
        // text color. Chrome overrides author colors under forced colors; that pass belongs to the renderer, which knows forced-color-adjust.
        (Document d2, DocumentStyles s2) = Visited("<style>a{color:inherit}</style><a id=v href=/v>x</a>", true);
        Assert.Equal(s2.GetStyle(d2.GetElementById("v")).GetComputedValue("color"), s2.GetStyle(d2.Root.QuerySelector("body")).GetComputedValue("color"));
    }
}
