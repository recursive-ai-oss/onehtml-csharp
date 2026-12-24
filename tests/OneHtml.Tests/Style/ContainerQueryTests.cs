using System;
using System.Collections.Generic;
using System.Linq;
using RecursiveAI.OneHtml.Css;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Style;

/// <summary>
/// Container queries (CSS Conditional 5 §5 and §6) and container query length units (§7) evaluated against container sizes that the caller measured,
/// and the restyle after a size changes. There is no layout here, so every size is given.
/// </summary>
public class ContainerQueryTests
{
    private static ContainerSizes Sizes(Document d, params (string Id, double W, double H)[] items)
    {
        var list = new List<KeyValuePair<Node, ContainerSize>>();
        foreach ((string id, double w, double h) in items)
        {
            list.Add(new KeyValuePair<Node, ContainerSize>(d.GetElementById(id), new ContainerSize(w, h)));
        }

        return ContainerSizes.Create(list);
    }

    private static DocumentStyles Styles(Document d, ContainerSizes? sizes = null) =>
        DocumentStyles.Create(d, StyleContext.Default.WithContainerSizes(sizes ?? ContainerSizes.Empty));

    private static string Color(DocumentStyles s, Document d, string id) => s.GetStyle(d.GetElementById(id)).GetPropertyValue("color");

    private const string Prefix = "<style>#c{container-type:inline-size} #t{color:black}";

    [Fact]
    public void A_rule_applies_when_the_container_is_wide_enough_and_never_without_a_size()
    {
        Document d = Document.Parse(Prefix + " @container (width > 400px){#t{color:red}}</style><div id=c><p id=t>x</p></div>");
        Assert.Equal("black", Color(Styles(d), d, "t"));
        Assert.Equal("red", Color(Styles(d, Sizes(d, ("c", 500, 100))), d, "t"));
        Assert.Equal("black", Color(Styles(d, Sizes(d, ("c", 300, 100))), d, "t"));
    }

    [Fact]
    public void The_query_container_is_an_ancestor_and_never_the_element_itself()
    {
        Document d = Document.Parse("<style>#t{container-type:inline-size;color:black} @container (width > 0px){#t{color:red}}</style><p id=t>x</p>");
        Assert.Equal("black", Color(Styles(d, Sizes(d, ("t", 500, 100))), d, "t"));
    }

    [Fact]
    public void An_inline_size_container_answers_for_its_inline_axis_only()
    {
        const string Rules = " @container (height > 10px){#t{color:red}} @container (inline-size > 10px){#u{color:blue}} @container (block-size > 10px){#v{color:green}}";
        Document d = Document.Parse(Prefix + " #u,#v{color:black}" + Rules + "</style><div id=c><p id=t>x</p><p id=u>y</p><p id=v>z</p></div>");
        DocumentStyles s = Styles(d, Sizes(d, ("c", 500, 500)));
        Assert.Equal("black", Color(s, d, "t"));
        Assert.Equal("blue", Color(s, d, "u"));
        Assert.Equal("black", Color(s, d, "v"));
    }

    [Fact]
    public void A_size_container_answers_for_both_axes_and_a_vertical_one_swaps_inline_and_block()
    {
        Document d = Document.Parse("<style>#c{container-type:size} #w{container-type:size;writing-mode:vertical-rl} #t,#u{color:black} @container (height > 100px){#t{color:red}} @container (inline-size > 100px){#u{color:blue}}</style><div id=c><p id=t>x</p></div><div id=w><p id=u>y</p></div>");
        DocumentStyles s = Styles(d, Sizes(d, ("c", 50, 200), ("w", 50, 200)));
        Assert.Equal("red", Color(s, d, "t"));
        Assert.Equal("blue", Color(s, d, "u"));
    }

    [Fact]
    public void Names_pick_the_container_and_the_nearest_unnamed_one_is_skipped()
    {
        Document d = Document.Parse("<style>#a,#b{container-type:inline-size} #a{container-name:outer} #b{container-name:inner} #t{color:black} @container outer (width > 400px){#t{color:red}} @container (width < 100px){#t{color:blue}}</style><div id=a><div id=b><p id=t>x</p></div></div>");
        Assert.Equal("red", Color(Styles(d, Sizes(d, ("a", 500, 10), ("b", 300, 10))), d, "t"));
        Assert.Equal("blue", Color(Styles(d, Sizes(d, ("a", 500, 10), ("b", 50, 10))), d, "t"));
    }

    [Fact]
    public void And_or_not_combine_and_an_unknown_feature_never_applies()
    {
        Document d = Document.Parse(Prefix + " #a,#b,#n,#u{color:black} @container (width > 100px) and (width < 400px){#a{color:red}} @container (width < 100px) or (width > 400px){#b{color:red}} @container not (width > 400px){#n{color:red}} @container (nonsense: 3) or (width > 0px){#u{color:red}}</style><div id=c><p id=a>1</p><p id=b>2</p><p id=n>3</p><p id=u>4</p></div>");
        DocumentStyles s = Styles(d, Sizes(d, ("c", 300, 10)));
        Assert.Equal("red", Color(s, d, "a"));
        Assert.Equal("black", Color(s, d, "b"));
        Assert.Equal("red", Color(s, d, "n"));
        Assert.Equal("black", Color(s, d, "u"));
        // not (unknown) is unknown as well: with no size neither side of the rule applies.
        DocumentStyles none = Styles(d);
        Assert.Equal("black", Color(none, d, "n"));
    }

    [Fact]
    public void Aspect_ratio_and_orientation_need_both_axes()
    {
        Document d = Document.Parse("<style>#c{container-type:inline-size} #s{container-type:size} #t,#u{color:black} @container (orientation: portrait){#t{color:red}} @container (aspect-ratio > 1){#u{color:red}}</style><div id=c><p id=t>x</p></div><div id=s><p id=u>y</p></div>");
        DocumentStyles s = Styles(d, Sizes(d, ("c", 100, 200), ("s", 300, 100)));
        Assert.Equal("black", Color(s, d, "t"));
        Assert.Equal("red", Color(s, d, "u"));
    }

    [Fact]
    public void Relative_units_and_var_use_the_query_containers_computed_values()
    {
        Document d = Document.Parse("<style>#c{container-type:inline-size;font-size:20px;--q:350px} #t,#u{color:black} @container (width > 15em){#t{color:red}} @container (width > var(--q)){#u{color:red}}</style><div id=c><p id=t>x</p><p id=u>y</p></div>");
        DocumentStyles s = Styles(d, Sizes(d, ("c", 320, 10)));
        Assert.Equal("red", Color(s, d, "t"));
        Assert.Equal("black", Color(s, d, "u"));
        s = Styles(d, Sizes(d, ("c", 351, 10)));
        Assert.Equal("red", Color(s, d, "u"));
    }

    [Fact]
    public void Style_queries_read_custom_properties_of_the_nearest_ancestor()
    {
        Document d = Document.Parse("<style>#c{--theme:dark;--n:1} #t,#u,#v{color:black} @container style(--theme: dark){#t{color:red}} @container style(--theme: light){#u{color:red}} @container style(--n) and style(--theme){#v{color:red}} @container style(--missing){#v{color:blue}}</style><div id=c><p id=t>x</p><p id=u>y</p><p id=v>z</p></div>");
        DocumentStyles s = Styles(d);
        Assert.Equal("red", Color(s, d, "t"));
        Assert.Equal("black", Color(s, d, "u"));
        Assert.Equal("red", Color(s, d, "v"));
    }

    [Fact]
    public void A_style_query_does_not_read_the_element_itself()
    {
        Document d = Document.Parse("<style>#t{--on:1;color:black} @container style(--on: 1){#t{color:red}}</style><p id=t>x</p>");
        Assert.Equal("black", Color(Styles(d), d, "t"));
    }

    [Fact]
    public void Container_rules_nest_inside_media_and_each_other()
    {
        Document d = Document.Parse(Prefix + " #t{color:black} @media (min-width: 1px){@container (width > 100px){@container (width < 400px){#t{color:red}}}}</style><div id=c><p id=t>x</p></div>");
        Assert.Equal("red", Color(Styles(d, Sizes(d, ("c", 300, 10))), d, "t"));
        Assert.Equal("black", Color(Styles(d, Sizes(d, ("c", 500, 10))), d, "t"));
    }

    [Fact]
    public void A_container_rule_nests_inside_a_style_rule()
    {
        Document d = Document.Parse(Prefix + " #t{color:black; @container (width > 100px){color:red}}</style><div id=c><p id=t>x</p></div>");
        Assert.Equal("red", Color(Styles(d, Sizes(d, ("c", 300, 10))), d, "t"));
        Assert.Equal("black", Color(Styles(d, Sizes(d, ("c", 50, 10))), d, "t"));
    }

    [Fact]
    public void A_query_list_is_true_when_any_condition_is_true_each_on_its_own_container()
    {
        Document d = Document.Parse("<style>#a{container-type:inline-size;container-name:a} #t{color:black} #g{--on:1} @container a (width > 1000px), style(--on: 1){#t{color:red}}</style><div id=g><div id=a><p id=t>x</p></div></div>");
        Assert.Equal("red", Color(Styles(d, Sizes(d, ("a", 10, 10))), d, "t"));
    }

    [Fact]
    public void An_invalid_condition_drops_the_rule()
    {
        Document d = Document.Parse(Prefix + " #t{color:black} @container (width > 1px) and or (width > 2px){#t{color:red}} @container {#t{color:red}} @container and (width > 0px){#t{color:red}}</style><div id=c><p id=t>x</p></div>");
        Assert.Equal("black", Color(Styles(d, Sizes(d, ("c", 300, 10))), d, "t"));
    }

    [Fact]
    public void A_pseudo_element_can_query_its_originating_element()
    {
        Document d = Document.Parse(Prefix + " #c::before{content:'a';color:black} @container (width > 100px){#c::before{color:red}}</style><div id=c>x</div>");
        DocumentStyles s = Styles(d, Sizes(d, ("c", 300, 10)));
        Assert.Equal("red", s.GetPseudoStyle(d.GetElementById("c"), PseudoElementKind.Before)!.GetPropertyValue("color"));
        s = Styles(d, Sizes(d, ("c", 30, 10)));
        Assert.Equal("black", s.GetPseudoStyle(d.GetElementById("c"), PseudoElementKind.Before)!.GetPropertyValue("color"));
    }

    [Fact]
    public void A_shadow_tree_element_queries_its_host_through_the_flat_tree()
    {
        Document d = Document.Parse("<style>#h{container-type:inline-size}</style><div id=h><template shadowrootmode=open><style>p{color:black} @container (width > 100px){p{color:red}}</style><p id=in>x</p></template></div>");
        Node host = d.GetElementById("h");
        Node inner = host.ShadowRoot.GetElementById("in");
        DocumentStyles s = Styles(d, ContainerSizes.Create([new KeyValuePair<Node, ContainerSize>(host, new ContainerSize(300, 10))]));
        Assert.Equal("red", s.GetStyle(inner).GetPropertyValue("color"));
    }

    [Fact]
    public void Container_units_use_the_nearest_container_per_axis_and_fall_back_to_the_small_viewport()
    {
        Document d = Document.Parse("<style>#c{container-type:inline-size} #s{container-type:size} p{margin-left:10cqw;margin-top:10cqh;margin-right:10cqmin;margin-bottom:10cqi}</style><div id=c><p id=t>x</p><div id=s><p id=u>y</p></div></div><p id=v>z</p>");
        DocumentStyles s = Styles(d, Sizes(d, ("c", 400, 300), ("s", 200, 100)));
        ComputedStyle t = s.GetStyle(d.GetElementById("t"));
        // c is an inline-size container: width axis only; the height axis falls to the viewport (1280x720: cqh = 7.2px).
        Assert.Equal("40px", t.GetComputedValue("margin-left"));
        Assert.Equal("72px", t.GetComputedValue("margin-top"));
        Assert.Equal("40px", t.GetComputedValue("margin-bottom"));
        Assert.Equal("40px", t.GetComputedValue("margin-right"));
        ComputedStyle u = s.GetStyle(d.GetElementById("u"));
        Assert.Equal("20px", u.GetComputedValue("margin-left"));
        Assert.Equal("10px", u.GetComputedValue("margin-top"));
        Assert.Equal("10px", u.GetComputedValue("margin-right"));
        // No container at all: the small viewport (CSS Conditional 5 §7).
        ComputedStyle v = s.GetStyle(d.GetElementById("v"));
        Assert.Equal("128px", v.GetComputedValue("margin-left"));
        Assert.Equal("72px", v.GetComputedValue("margin-top"));
    }

    [Fact]
    public void Siblings_with_the_same_cascade_get_each_their_own_container_units()
    {
        Document d = Document.Parse("<style>.c{container-type:inline-size} p{margin-left:50cqw}</style><div class=c id=a><p id=pa>x</p></div><div class=c id=b><p id=pb>x</p></div>");
        DocumentStyles s = Styles(d, Sizes(d, ("a", 100, 10), ("b", 300, 10)));
        Assert.Equal("50px", s.GetStyle(d.GetElementById("pa")).GetComputedValue("margin-left"));
        Assert.Equal("150px", s.GetStyle(d.GetElementById("pb")).GetComputedValue("margin-left"));
    }

    [Fact]
    public void Container_units_in_font_size_carry_to_descendants_as_computed_values()
    {
        Document d = Document.Parse("<style>#c{container-type:inline-size} #t{font-size:10cqw} #u{margin-left:2em}</style><div id=c><div id=t><p id=u>x</p></div></div>");
        DocumentStyles s = Styles(d, Sizes(d, ("c", 300, 10)));
        Assert.Equal("30px", s.GetStyle(d.GetElementById("t")).GetComputedValue("font-size"));
        Assert.Equal("30px", s.GetStyle(d.GetElementById("u")).GetComputedValue("font-size"));
        Assert.Equal("60px", s.GetStyle(d.GetElementById("u")).GetComputedValue("margin-left"));
    }

    [Fact]
    public void A_size_change_restyles_only_the_containers_descendants_and_equals_a_full_recompute()
    {
        const string Html = "<style>.c{container-type:inline-size} p{color:black;margin-left:1cqw} @container (width > 200px){p{color:red}} @container (width > 400px){.w{color:blue}}</style>"
            + "<div class=c id=a><p id=pa>1</p><p class=w id=wa>2</p></div><div class=c id=b><p id=pb>3</p></div><section><p id=free>4</p></section>";
        Document d = Document.Parse(Html);
        DocumentStyles before = Styles(d, Sizes(d, ("a", 100, 10), ("b", 300, 10)));
        before.ComputeAll();
        ContainerSizes next = Sizes(d, ("a", 500, 10), ("b", 300, 10));
        DocumentStyles after = before.WithContext(before.Context.WithContainerSizes(next));
        DocumentStyles fresh = Styles(d, next);
        var changed = new List<string>();
        foreach (int i in after.ChangedElements)
        {
            changed.Add(new Node(d, i).GetAttribute("id") ?? "?");
        }

        Assert.Equal(["pa", "wa"], changed);
        foreach (Node e in d.Root.DescendantElements)
        {
            ComputedStyle x = after.GetStyle(e), y = fresh.GetStyle(e);
            foreach (string prop in new[] { "color", "margin-left" })
            {
                Assert.Equal(y.GetComputedValue(prop), x.GetComputedValue(prop));
            }
        }

        Assert.Equal("blue", Color(after, d, "wa"));
        Assert.Equal("red", Color(after, d, "pa"));
        Assert.Equal("black", Color(after, d, "free"));
        Assert.Equal("5px", after.GetStyle(d.GetElementById("pa")).GetComputedValue("margin-left"));
    }

    [Fact]
    public void Dropping_a_size_makes_the_queries_unknown_again()
    {
        Document d = Document.Parse(Prefix + " @container (width > 100px){#t{color:red}}</style><div id=c><p id=t>x</p></div>");
        DocumentStyles on = Styles(d, Sizes(d, ("c", 300, 10)));
        DocumentStyles off = on.WithContext(on.Context.WithContainerSizes(ContainerSizes.Empty));
        Assert.Equal("red", Color(on, d, "t"));
        Assert.Equal("black", Color(off, d, "t"));
    }

    [Fact]
    public void A_container_type_change_in_the_document_restyles_the_elements_below()
    {
        Document before = Document.Parse(Prefix + " @container (width > 100px){#t{color:red}}</style><div id=c><p id=t>x</p></div>");
        Document after = Document.Parse(Prefix.Replace("inline-size", "normal", StringComparison.Ordinal) + " @container (width > 100px){#t{color:red}}</style><div id=c><p id=t>x</p></div>");
        Assert.Equal("red", Color(Styles(before, Sizes(before, ("c", 300, 10))), before, "t"));
        Assert.Equal("black", Color(Styles(after, Sizes(after, ("c", 300, 10))), after, "t"));
    }

    [Fact]
    public void Sizes_of_another_document_are_refused()
    {
        Document a = Document.Parse("<div id=x></div>");
        Document b = Document.Parse("<div id=x></div>");
        ContainerSizes sizes = Sizes(a, ("x", 1, 1));
        Assert.Throws<ArgumentException>(() => DocumentStyles.Create(b, StyleContext.Default.WithContainerSizes(sizes)));
        Assert.Throws<ArgumentException>(() => ContainerSizes.Create([new KeyValuePair<Node, ContainerSize>(a.GetElementById("x"), new ContainerSize(-1, 1))]));
        Assert.Throws<ArgumentException>(() => sizes.With(b.GetElementById("x"), new ContainerSize(1, 1)));
    }

    [Fact]
    public void A_live_style_state_keeps_container_rules_through_a_state_change()
    {
        Document d = Document.Parse(Prefix + " #t{color:black} @container (width > 100px){#t:hover{color:red}}</style><div id=c><p id=t>x</p></div>");
        DocumentStyles s = Styles(d, Sizes(d, ("c", 300, 10)));
        LiveDocumentStyles live = LiveDocumentStyles.Create(s);
        live.ApplyState(ElementStateChange.Hover(d.GetElementById("t")));
        Assert.Equal("red", live.GetStyle(d.GetElementById("t")).GetPropertyValue("color"));
        live.ApplyState(ElementStateChange.Hover(default));
        Assert.Equal("black", live.GetStyle(d.GetElementById("t")).GetPropertyValue("color"));
    }

    [Fact]
    public void Elements_under_different_containers_get_their_own_answers()
    {
        const string Css = "<style>.n{container-name:n;--a:1} .m{container-name:m;--a:2} p{color:black} @container n style(--a:1){p{color:red}}"
            + " @container style(--a:2){p{background-color:blue}} @container m style(--a:2){p{color:green}}</style>";
        Document d = Document.Parse(Css + "<div class=n><div><p id=a>x</p><p id=b>y</p></div><div class=m><div><p id=c>z</p></div></div></div><p id=e>w</p>");
        DocumentStyles s = Styles(d);
        Assert.Equal("red", Color(s, d, "a"));
        Assert.Equal("red", Color(s, d, "b"));
        Assert.Equal("green", Color(s, d, "c"));
        Assert.Equal("black", Color(s, d, "e"));
        Assert.Equal("rgb(0, 0, 255)", s.GetStyle(d.GetElementById("c")).GetComputedValue("background-color"));
        Assert.Equal("rgba(0, 0, 0, 0)", s.GetStyle(d.GetElementById("a")).GetComputedValue("background-color"));
    }

    [Fact]
    public void A_live_style_state_asks_a_style_query_again_when_the_container_changes()
    {
        Document d = Document.Parse("<style>#c:hover{--a:1} #t{color:black} @container style(--a:1){#t{color:red}}</style><div id=c><p id=t>x</p></div>");
        LiveDocumentStyles live = LiveDocumentStyles.Create(Styles(d));
        for (int i = 0; i < 2; i++)
        {
            Assert.Equal("black", live.GetStyle(d.GetElementById("t")).GetPropertyValue("color"));
            live.ApplyState(ElementStateChange.Hover(d.GetElementById("c")));
            Assert.Equal("red", live.GetStyle(d.GetElementById("t")).GetPropertyValue("color"));
            live.ApplyState(ElementStateChange.Hover(default));
        }
    }

    [Fact]
    public void Many_container_rules_over_a_deep_tree_are_each_answered_once_per_place_in_the_tree()
    {
        var css = new System.Text.StringBuilder("<style>");
        for (int i = 0; i < 200; i++)
        {
            css.Append("@container n").Append(i).Append(" (width>1px){b{color:red}}@container style(--a:1){b{color:red}}");
        }

        Document d = Document.Parse(css + "</style>" + string.Concat(Enumerable.Repeat("<div>", 500)) + string.Concat(Enumerable.Repeat("<b></b>", 500)));
        DocumentStyles s = Styles(d);
        long before = GC.GetAllocatedBytesForCurrentThread();
        foreach (Node b in d.DocumentElement.QuerySelectorAll("b"))
        {
            s.GetStyle(b);
        }

        // Asking all 400 conditions again for every element would allocate far more than this.
        Assert.InRange(GC.GetAllocatedBytesForCurrentThread() - before, 0, 40_000_000);
    }
}
