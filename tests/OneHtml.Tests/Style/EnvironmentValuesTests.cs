using System.Collections.Generic;
using RecursiveAI.OneHtml.Css;
using RecursiveAI.OneHtml.Dom;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Style;

/// <summary>
/// Values a host gives to <c>env()</c> (CSS Environment Variables 1): they are read by the style computation, a change restyles only the elements that read them
/// (and what inherits from those), and live styles, snapshots and rebasing agree.
/// </summary>
public class EnvironmentValuesTests
{
    private const string Page =
        "<style>#bar{padding-top:env(safe-area-inset-top,0px);padding-left:calc(env(safe-area-inset-left,0px) + 3px)}" +
        "#root{--inset:env(safe-area-inset-bottom,2px)} #foot{padding-bottom:var(--inset)} #kid{color:red}" +
        "#title{margin-top:env(titlebar-area-height,11px);width:env(titlebar-area-width,50px)}</style>" +
        "<div id=bar><p id=inner>x</p></div><div id=root><div id=foot>y</div></div><div id=kid>z</div><div id=title>t</div>";

    private static StyleContext Ctx(params (string Name, string Value)[] values)
    {
        EnvironmentValues e = EnvironmentValues.Default;
        foreach ((string n, string v) in values)
        {
            e = e.With(n, v);
        }

        return StyleContext.Default with { Environment = e };
    }

    private static string Value(DocumentStyles s, string id, string property) => s.GetStyle(s.Document.GetElementById(id)).GetComputedValue(property);

    [Fact]
    public void The_host_values_reach_every_place_env_is_written()
    {
        DocumentStyles s = CascadeTests.Styles(Page, Ctx(("safe-area-inset-top", "24px"), ("safe-area-inset-left", "5px"), ("safe-area-inset-bottom", "9px"), ("titlebar-area-height", "32px")));
        Assert.Equal("24px", Value(s, "bar", "padding-top"));
        Assert.Equal("8px", Value(s, "bar", "padding-left"));
        Assert.Equal("9px", Value(s, "foot", "padding-bottom"));
        Assert.Equal("32px", Value(s, "title", "margin-top"));
        Assert.Equal("50px", Value(s, "title", "width"));
    }

    // Chrome 149 with Emulation.setSafeAreaInsetsOverride top 24, right 11, bottom 13, left 5 (tools/chrome-env/probe.mjs), computed padding-* / margin / --x.
    [Theory]
    [InlineData("padding-top:env(safe-area-inset-top)", "padding-top", "24px")]
    [InlineData("padding-top:env(safe-area-inset-top, 7px)", "padding-top", "24px")]
    [InlineData("padding-right:env(safe-area-inset-right, 7px)", "padding-right", "11px")]
    [InlineData("padding-bottom:env(safe-area-inset-bottom, 7px)", "padding-bottom", "13px")]
    [InlineData("padding-left:env(safe-area-inset-left, 7px)", "padding-left", "5px")]
    [InlineData("padding-left:calc(env(safe-area-inset-left, 0px) + 3px)", "padding-left", "8px")]
    [InlineData("padding-top:max(env(safe-area-inset-top, 0px), 10px)", "padding-top", "24px")]
    [InlineData("padding-top:env(nope, env(safe-area-inset-top, 3px))", "padding-top", "24px")]
    [InlineData("padding-top:env(nope, env(nope2, 3px))", "padding-top", "3px")]
    [InlineData("padding-top:env(titlebar-area-height, 9px)", "padding-top", "9px")]
    [InlineData("padding-top:env(keyboard-inset-top, 9px)", "padding-top", "0px")]
    [InlineData("padding-top:env(safe-area-inset-top 0, 9px)", "padding-top", "9px")]
    [InlineData("padding-top:env(SAFE-AREA-INSET-TOP, 9px)", "padding-top", "9px")]
    [InlineData("margin-top:env(safe-area-inset-top, 1px);margin-right:env(safe-area-inset-right, 2px)", "margin-right", "11px")]
    [InlineData("--x:env(safe-area-inset-top, 4px);padding-top:var(--x)", "padding-top", "24px")]
    public void Matches_Chrome_with_emulated_safe_area_insets(string declarations, string property, string expected)
    {
        DocumentStyles s = CascadeTests.Styles("<div id=a style='" + declarations + "'>x</div>", Ctx(("safe-area-inset-top", "24px"), ("safe-area-inset-right", "11px"), ("safe-area-inset-bottom", "13px"), ("safe-area-inset-left", "5px")));
        Assert.Equal(expected, Value(s, "a", property));
    }

    [Fact]
    public void Defaults_and_fallbacks_hold_without_host_values()
    {
        DocumentStyles s = CascadeTests.Styles(Page);
        Assert.Equal("0px", Value(s, "bar", "padding-top"));
        Assert.Equal("0px", Value(s, "foot", "padding-bottom"));
        Assert.Equal("11px", Value(s, "title", "margin-top"));
    }

    [Fact]
    public void An_inset_is_text_so_a_host_can_give_any_length_or_function()
    {
        DocumentStyles s = CascadeTests.Styles(Page, Ctx(("safe-area-inset-top", "calc(1px + 2px)"), ("titlebar-area-height", "2em")));
        Assert.Equal("3px", Value(s, "bar", "padding-top"));
        Assert.Equal("32px", Value(s, "title", "margin-top"));
    }

    [Fact]
    public void A_variable_the_host_removes_uses_the_fallback_again()
    {
        EnvironmentValues none = EnvironmentValues.Default.Without("safe-area-inset-top");
        DocumentStyles s = CascadeTests.Styles("<div id=a style='padding-top:env(safe-area-inset-top, 6px)'>x</div>", StyleContext.Default with { Environment = none });
        Assert.Equal("6px", Value(s, "a", "padding-top"));
    }

    [Fact]
    public void Indices_address_one_entry_of_an_array_like_variable()
    {
        EnvironmentValues e = EnvironmentValues.Default.With("viewport-segment-width", [0, 0], "300px").With("viewport-segment-width", [1, 0], "200px");
        DocumentStyles s = CascadeTests.Styles("<div id=a style='width:env(viewport-segment-width 1 0, 1px)'>x</div><div id=b style='width:env(viewport-segment-width 0 0, 1px)'>x</div><div id=c style='width:env(viewport-segment-width 5 0, 1px)'>x</div><div id=d style='width:env(viewport-segment-width, 1px)'>x</div>",
            StyleContext.Default with { Environment = e });
        Assert.Equal("200px", Value(s, "a", "width"));
        Assert.Equal("300px", Value(s, "b", "width"));
        Assert.Equal("1px", Value(s, "c", "width"));
        Assert.Equal("1px", Value(s, "d", "width"));
    }

    [Theory]
    [InlineData("", "1px")]
    [InlineData("1bad", "1px")]
    [InlineData("a b", "1px")]
    [InlineData("-1x", "1px")]
    [InlineData("ok", "")]
    [InlineData("ok", "  ")]
    [InlineData("ok", "1px;color:red")]
    [InlineData("ok", "1px !important")]
    [InlineData("ok", ")")]
    [InlineData("ok", "'a\nb'")]
    public void Names_and_values_that_are_not_CSS_are_refused(string name, string value)
    {
        Assert.Throws<System.ArgumentException>(() => EnvironmentValues.Default.With(name, value));
    }

    [Fact]
    public void A_negative_index_and_an_overlong_value_are_refused()
    {
        Assert.Throws<System.ArgumentException>(() => EnvironmentValues.Default.With("a", [-1], "1px"));
        Assert.Throws<System.ArgumentException>(() => EnvironmentValues.Default.With("a", new string('1', EnvironmentValues.MaxValueLength + 1)));
    }

    [Fact]
    public void Values_compare_by_content_and_never_change_in_place()
    {
        EnvironmentValues a = EnvironmentValues.Default.With("safe-area-inset-top", "4px");
        EnvironmentValues b = EnvironmentValues.Default.With("safe-area-inset-top", "4px");
        Assert.Equal(a, b);
        Assert.Equal(a.GetHashCode(), b.GetHashCode());
        Assert.NotEqual(a, EnvironmentValues.Default);
        Assert.Equal("0px", EnvironmentValues.Default.Get("safe-area-inset-top"));
        Assert.Equal("4px", a.Get("safe-area-inset-top"));
        Assert.Null(a.Get("titlebar-area-x"));
    }

    [Fact]
    public void A_context_change_restyles_only_the_elements_that_read_env_and_their_inheritors()
    {
        DocumentStyles before = CascadeTests.Styles(Page, Ctx());
        Document doc = before.Document;
        ComputedStyle kid = before.GetStyle(doc.GetElementById("kid"));
        ComputedStyle inner = before.GetStyle(doc.GetElementById("inner"));
        before.GetStyle(doc.GetElementById("foot"));
        DocumentStyles after = before.WithContext(before.Context.WithEnvironmentVariable("safe-area-inset-top", "24px"));
        Assert.Equal("24px", Value(after, "bar", "padding-top"));
        Assert.Equal("0px", Value(before, "bar", "padding-top"));
        // An element that never read env() keeps the very same style object.
        Assert.Same(kid, after.GetStyle(doc.GetElementById("kid")));
        Assert.Equal("24px", Value(after, "bar", "padding-top"));
        Assert.Equal(inner.GetComputedValue("color"), after.GetStyle(doc.GetElementById("inner")).GetComputedValue("color"));

        // An env() that reads another variable keeps its value (the style is rebuilt but equal).
        DocumentStyles bottom = after.WithContext(after.Context.WithEnvironmentVariable("safe-area-inset-bottom", "7px"));
        Assert.Equal("7px", Value(bottom, "foot", "padding-bottom"));
        Assert.Equal("24px", Value(bottom, "bar", "padding-top"));
    }

    [Fact]
    public void A_custom_property_that_reads_env_reaches_the_elements_that_use_it()
    {
        DocumentStyles s = CascadeTests.Styles(Page, Ctx());
        Assert.Equal("0px", Value(s, "foot", "padding-bottom"));
        DocumentStyles changed = s.WithContext(s.Context.WithEnvironmentVariable("safe-area-inset-bottom", "13px"));
        Assert.Equal("13px", Value(changed, "foot", "padding-bottom"));
    }

    [Fact]
    public void Live_styles_restyle_only_what_depends_on_the_variable()
    {
        DocumentStyles start = CascadeTests.Styles(Page, Ctx());
        Document doc = start.Document;
        LiveDocumentStyles live = LiveDocumentStyles.Create(start);
        int bar = doc.GetElementById("bar").Index;
        int foot = doc.GetElementById("foot").Index;
        int title = doc.GetElementById("title").Index;
        live.ApplyEnvironment(live.GetContext().Environment.With("safe-area-inset-top", "24px"));
        // The element that reads env() and its child, which now hangs below a new parent style.
        Assert.Equal([bar, doc.GetElementById("inner").Index], live.ChangedElementIndices.ToArray());
        Assert.Equal("24px", live.GetStyle(doc.GetElementById("bar")).GetComputedValue("padding-top"));

        live.ApplyEnvironment(live.GetContext().Environment.With("safe-area-inset-bottom", "6px"));
        // The custom property is declared on #root; the one that reads it through var() is #foot.
        Assert.Contains(foot, live.ChangedElementIndices.ToArray());
        Assert.DoesNotContain(bar, live.ChangedElementIndices.ToArray());
        Assert.DoesNotContain(title, live.ChangedElementIndices.ToArray());
        Assert.Equal("6px", live.GetStyle(doc.GetElementById("foot")).GetComputedValue("padding-bottom"));

        // The same values again, or a variable nothing reads, change nothing.
        live.ApplyEnvironment(live.GetContext().Environment);
        Assert.Equal(0, live.ChangedElementCount);
        live.ApplyEnvironment(live.GetContext().Environment.With("keyboard-inset-bottom", "100px"));
        Assert.Equal(0, live.ChangedElementCount);

        // And the result is what styles built with those values give.
        DocumentStyles fresh = DocumentStyles.Create(doc, live.GetContext());
        foreach (string id in new[] { "bar", "foot", "title", "kid", "inner" })
        {
            Assert.Equal(fresh.GetStyle(doc.GetElementById(id)).GetComputedValue("padding-top"), live.GetStyle(doc.GetElementById(id)).GetComputedValue("padding-top"));
            Assert.Equal(fresh.GetStyle(doc.GetElementById(id)).GetComputedValue("padding-bottom"), live.GetStyle(doc.GetElementById(id)).GetComputedValue("padding-bottom"));
        }
    }

    [Fact]
    public void A_page_that_never_writes_env_does_no_work_when_the_values_change()
    {
        DocumentStyles start = CascadeTests.Styles("<style>p{color:red}</style><p id=a>x</p>");
        LiveDocumentStyles live = LiveDocumentStyles.Create(start);
        ComputedStyle a = live.GetStyle(start.Document.GetElementById("a"));
        live.ApplyEnvironment(EnvironmentValues.Default.With("safe-area-inset-top", "9px"));
        Assert.Equal(0, live.ChangedElementCount);
        Assert.Same(a, live.GetStyle(start.Document.GetElementById("a")));
    }

    [Fact]
    public void Live_environment_survives_a_commit_and_rebase()
    {
        MutableDocument d = MutableDocument.Parse(Page);
        WorkingSnapshot s0 = d.Snapshot();
        LiveDocumentStyles live = LiveDocumentStyles.Create(DocumentStyles.Create(s0.Document, Ctx(("safe-area-inset-top", "10px"))));
        live.ApplyEnvironment(live.GetContext().Environment.With("safe-area-inset-top", "20px"));
        Tests.Mutation.MutableDocumentTests.Find(d, "kid").SetAttribute("class", "x");
        DocumentCommit c = d.Commit();
        RestyleResult rr = live.ToSnapshot().Restyle(c);
        RebaseResult rb = LiveDocumentStyles.Rebase(live, rr, s0, c.Snapshot);
        Assert.Equal("20px", rb.Styles.GetStyle(c.Snapshot.Document.GetElementById("bar")).GetComputedValue("padding-top"));
        Assert.Equal("20px", rb.Styles.GetContext().Environment.Get("safe-area-inset-top"));
    }

    [Fact]
    public void Styles_that_read_env_are_not_shared_between_documents_of_one_engine_with_other_values()
    {
        DocumentStyles a = CascadeTests.Styles("<div id=a style='padding-top:env(safe-area-inset-top)'>x</div>", Ctx(("safe-area-inset-top", "5px")));
        DocumentStyles b = a.WithContext(a.Context.WithEnvironmentVariable("safe-area-inset-top", "6px"));
        Assert.Equal("5px", Value(a, "a", "padding-top"));
        Assert.Equal("6px", Value(b, "a", "padding-top"));
    }

    [Fact]
    public void Media_queries_do_not_read_env()
    {
        // Chrome does not substitute env() in a media query: the query does not parse as a feature, so it never matches.
        DocumentStyles s = CascadeTests.Styles("<style>@media (min-width: env(safe-area-inset-top, 100px)) { #a{color:red} }</style><div id=a>x</div>", Ctx(("safe-area-inset-top", "10px")));
        Assert.NotEqual("rgb(255, 0, 0)", Value(s, "a", "color"));
    }
}
