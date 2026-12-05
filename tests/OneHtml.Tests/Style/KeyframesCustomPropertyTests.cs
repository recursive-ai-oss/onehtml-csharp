using System.Collections.Generic;
using System.Linq;
using RecursiveAI.OneHtml.Css;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Style;

/// <summary>Custom properties in resolved keyframes (CSS Animations 1 section 3, CSS Variables 1, CSS Properties and Values API 1 section 2.4).</summary>
public class KeyframesCustomPropertyTests
{
    private const string Props = "@property --len { syntax: '<length>'; inherits: false; initial-value: 7px } @property --col { syntax: '<color>'; inherits: false; initial-value: black } @property --num { syntax: '<number>'; inherits: false; initial-value: 3 } ";

    private static ResolvedKeyframes Resolve(string rules, string elementStyle, out DocumentStyles ds, out Node el)
    {
        (ds, el) = KeyframesChromeTests.Page([Props + rules], elementStyle, "", "k");
        return ds.GetAnimationKeyframes(ds.GetStyle(el))[0]!;
    }

    private static string[] Custom(ResolvedKeyframe f) => [.. f.CustomValues.Select(v => v.Property + "=" + v.Value + (v.InvalidAtComputedValueTime ? "!" : ""))];

    [Fact]
    public void A_registered_length_is_computed_with_the_elements_font_size_and_calc_is_folded()
    {
        ResolvedKeyframes k = Resolve("@keyframes k { from { --len: 2em } to { --len: calc(1em + 3px) } }", "font-size: 10px", out _, out _);
        Assert.Equal(["--len=20px"], Custom(k.Keyframes[0]));
        Assert.Equal(["--len=13px"], Custom(k.Keyframes[1]));
        Assert.Equal(["--len"], k.AnimatedCustomProperties);
        Assert.DoesNotContain("--len", k.AnimatedProperties);
    }

    [Fact]
    public void A_registered_color_and_number_are_typed_and_var_is_substituted()
    {
        ResolvedKeyframes k = Resolve("@keyframes k { from { --col: red; --num: calc(1 + 1) } to { --col: var(--c); --num: var(--n, 9) } }", "--c: rgb(0 0 255)", out _, out _);
        Assert.Equal(["--col=rgb(255, 0, 0)", "--num=2"], Custom(k.Keyframes[0]));
        Assert.Equal(["--col=rgb(0, 0, 255)", "--num=9"], Custom(k.Keyframes[1]));
    }

    [Fact]
    public void An_unregistered_property_keeps_its_tokens_after_substitution()
    {
        ResolvedKeyframes k = Resolve("@keyframes k { from { --u: 1em var(--a) } to { --u: calc(1em + 2px) } }", "font-size: 10px; --a: z", out _, out _);
        Assert.Equal(["--u=1em z"], Custom(k.Keyframes[0]));
        Assert.Equal(["--u=calc(1em + 2px)"], Custom(k.Keyframes[1]));
    }

    [Fact]
    public void An_invalid_value_gives_the_initial_value_and_is_flagged()
    {
        ResolvedKeyframes k = Resolve("@keyframes k { from { --len: 3deg; --u: var(--missing) } to { --len: var(--nothere); --col: 5 } }", "", out _, out _);
        // A registered length given an angle, and an unregistered property whose var() fails (guaranteed-invalid, written as `initial`).
        // --col is filled into the first keyframe with the element's own (initial) value; the element has no --u, so the last keyframe has none.
        Assert.Equal(["--col=rgb(0, 0, 0)", "--len=7px!", "--u=initial!"], Custom(k.Keyframes[0]));
        Assert.Equal(["--col=rgb(0, 0, 0)!", "--len=7px!"], Custom(k.Keyframes[1]));
    }

    [Fact]
    public void Important_is_ignored_and_a_css_wide_keyword_stays_a_keyword()
    {
        ResolvedKeyframes k = Resolve("@keyframes k { from { --len: 1px !important; --num: inherit } to { --len: 2px } }", "", out _, out _);
        Assert.Equal(["--len=7px", "--num=inherit"], Custom(k.Keyframes[0]));
        Assert.Equal(["--len=2px", "--num=3"], Custom(k.Keyframes[1]));
    }

    [Fact]
    public void Implicit_keyframes_hold_the_elements_own_computed_value()
    {
        ResolvedKeyframes k = Resolve("@keyframes k { 50% { --len: 1px; --u: x } }", "--len: 4px; font-size: 10px", out _, out _);
        Assert.Equal(3, k.Keyframes.Count);
        Assert.True(k.Keyframes[0].IsImplicit);
        // The registered one has the element's value; the unregistered one the element does not have is left out.
        Assert.Equal(["--len=4px"], Custom(k.Keyframes[0]));
        Assert.Equal(["--len=1px", "--u=x"], Custom(k.Keyframes[1]));
        Assert.Equal(["--len=4px"], Custom(k.Keyframes[2]));
    }

    [Fact]
    public void A_value_round_trips_through_custom_property_overrides()
    {
        ResolvedKeyframes k = Resolve("@keyframes k { from { --len: 1em } to { --len: calc(2em + 1px) } }", "font-size: 10px; width: var(--len)", out DocumentStyles ds, out Node el);
        var o = new CustomPropertyOverrides();
        o.Set(el, "--len", k.Keyframes[1].CustomValues[0].Value);
        Assert.Equal("21px", ds.GetStyle(el, o).GetComputedValue("width"));
        o.Set(el, "--len", k.Keyframes[0].CustomValues[0].Value);
        Assert.Equal("10px", ds.GetStyle(el, o).GetComputedValue("width"));
        // The invalid value (the registered initial) feeds back too.
        ResolvedKeyframes bad = Resolve("@keyframes k { from { --len: 1deg } to { --len: 2px } }", "width: var(--len)", out ds, out el);
        o = new CustomPropertyOverrides();
        o.Set(el, "--len", bad.Keyframes[0].CustomValues[0].Value);
        Assert.Equal("7px", ds.GetStyle(el, o).GetComputedValue("width"));
    }

    [Fact]
    public void The_live_styles_give_the_same_values()
    {
        (DocumentStyles ds, Node el) = KeyframesChromeTests.Page([Props + "@keyframes k { from { --len: 2em } to { --len: 1px } }"], "font-size: 5px", "", "k");
        LiveDocumentStyles live = LiveDocumentStyles.Create(ds);
        ResolvedKeyframes k = live.GetAnimationKeyframes(live.GetStyle(el))[0]!;
        Assert.Equal(["--len=10px"], Custom(k.Keyframes[0]));
        Assert.Same(ds.GetAnimationKeyframes(ds.GetStyle(el)), ds.GetAnimationKeyframes(ds.GetStyle(el)));
    }
}
