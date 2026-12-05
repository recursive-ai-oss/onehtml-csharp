using System.Linq;
using RecursiveAI.OneHtml.Selectors;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Selectors;

/// <summary>:host, :host(), :host-context(), ::slotted() and ::part(): parsing, serialization, specificity and the model for the cascade.</summary>
public class ScopingSelectorTests
{
    [Theory]
    [InlineData(":host", 0, 1, 0)]
    [InlineData(":host(#a)", 1, 1, 0)]
    [InlineData(":host(div.a)", 0, 2, 1)]
    [InlineData(":host-context(div.a)", 0, 2, 1)]
    [InlineData(":host-context(*)", 0, 1, 0)]
    [InlineData(":host(:is(.a, #b))", 1, 1, 0)]
    [InlineData(":host(:where(#a))", 0, 1, 0)]
    [InlineData(":host(:not(.a, #b))", 1, 1, 0)]
    [InlineData("::slotted(*)", 0, 0, 1)]
    [InlineData("::slotted(.a)", 0, 1, 1)]
    [InlineData("::slotted(#a:hover)", 1, 1, 1)]
    [InlineData(":host ::slotted(*)", 0, 1, 1)]
    [InlineData("::part(a b)", 0, 0, 1)]
    [InlineData("div::part(a):hover", 0, 1, 2)]
    [InlineData(":host(.a)::part(x)", 0, 2, 1)]
    public void Specificity(string selector, int a, int b, int c)
    {
        Assert.Equal(new Specificity(a, b, c), SelectorList.Parse(selector).GetSpecificity(0));
    }

    [Fact]
    public void Model_tells_host_slotted_and_part()
    {
        SelectorScope plain = SelectorList.Parse("div.a").GetScope(0);
        Assert.False(plain.HasHostForm || plain.IsFeaturelessHost || plain.HasSlotted);
        Assert.Empty(plain.PartNames);

        Assert.True(SelectorList.Parse(":host").GetScope(0).IsFeaturelessHost);
        Assert.True(SelectorList.Parse(":host(.a) .b").GetScope(0).IsFeaturelessHost);
        Assert.True(SelectorList.Parse(":host:host-context(.a)").GetScope(0).IsFeaturelessHost);

        SelectorScope withFeatures = SelectorList.Parse("div:host").GetScope(0);
        Assert.True(withFeatures.HasHostForm);
        Assert.False(withFeatures.IsFeaturelessHost);
        Assert.False(SelectorList.Parse(":host:hover").GetScope(0).IsFeaturelessHost);
        Assert.False(SelectorList.Parse(".a").GetScope(0).HasHostForm);

        SelectorScope slotted = SelectorList.Parse(":host > ::slotted(p)").GetScope(0);
        Assert.True(slotted.HasSlotted);
        Assert.True(slotted.HasHostForm);

        SelectorScope part = SelectorList.Parse("x-a::part(one two)::before").GetScope(0);
        Assert.Equal(["one", "two"], part.PartNames.ToArray());
        Assert.False(part.HasSlotted);

        SelectorList list = SelectorList.Parse(":host, ::part(p), b");
        Assert.True(list.GetScope(0).IsFeaturelessHost);
        Assert.Equal(["p"], list.GetScope(1).PartNames.ToArray());
        Assert.False(list.GetScope(2).HasHostForm);
    }

    [Theory]
    [InlineData("::part(\\(foo)", "::part(\\(foo)")]
    [InlineData("::part(   bar\\    )", "::part(bar\\ )")]
    [InlineData("::part( -foo  bar    )", "::part(-foo bar)")]
    [InlineData(":host( .a )", ":host(.a)")]
    [InlineData(":HOST-context( DIV )", ":host-context(DIV)")]
    [InlineData("::SLOTTED( p )", "::slotted(p)")]
    [InlineData("::slotted(:not(.a, #b))", "::slotted(:not(.a, #b))")]
    [InlineData("::part(x):is(:hover, :focus)", "::part(x):is(:hover, :focus)")]
    [InlineData("::part(x):not(:hover)", "::part(x):not(:hover)")]
    [InlineData("::part(x)::before:hover", "::part(x)::before:hover")]
    [InlineData(":host(:is(div .foo))", ":host(:is(div .foo))")]
    [InlineData(":host(:where(.a, .b+.c))", ":host(:where(.a, .b+.c))")]
    public void Serializes(string input, string expected)
    {
        Assert.Equal(expected, SelectorList.Parse(input).ToString());
    }

    [Theory]
    [InlineData(":host()")]
    [InlineData(":host(.a, .b)")]
    [InlineData(":host(.a b)")]
    [InlineData(":host(.a > b)")]
    [InlineData(":host(::before)")]
    [InlineData(":host(:not(a b))")]
    [InlineData(":host-context")]
    [InlineData(":host-context()")]
    [InlineData(":host-context(a, b)")]
    [InlineData("::slotted")]
    [InlineData("::slotted(a b)")]
    [InlineData("::slotted(a, b)")]
    [InlineData("::slotted(*).a")]
    [InlineData("::slotted(*)#a")]
    [InlineData("::slotted(*):hover")]
    [InlineData("::slotted(*):not(.a)")]
    [InlineData("::slotted(*)::first-line")]
    [InlineData("::slotted(*)::slotted(*)")]
    [InlineData("::part")]
    [InlineData("::part()")]
    [InlineData("::part(a, b)")]
    [InlineData("::part(1a)")]
    [InlineData("::part(a)::part(b)")]
    [InlineData("::part(a)::slotted(b)")]
    [InlineData("::part(a).b")]
    [InlineData("::part(a)[b]")]
    [InlineData("::part(a):first-child")]
    [InlineData("::part(a):empty")]
    [InlineData("::part(a):nth-child(2)")]
    [InlineData("::part(a):not(:first-child)")]
    [InlineData("::part(a):is(.b):has(c)")]
    [InlineData("::part(a) b")]
    public void Rejects(string selector)
    {
        Assert.False(SelectorList.TryParse(selector, out _), selector);
    }

    [Theory]
    [InlineData("::part(a):is(.b)")]
    [InlineData("::part(a):is(:hover, .b)")]
    [InlineData("::slotted(*):is(.b)")]
    public void Forgiving_items_after_part_and_slotted_are_kept_as_written_and_never_valid_as_a_complex_selector(string selector)
    {
        Assert.Equal(selector, SelectorList.Parse(selector).ToString());
        Assert.True(SelectorList.Parse(selector).Count == 1);
        Assert.False(SelectorList.IsValidComplexSelector(selector));
    }

    [Fact]
    public void Scoping_selectors_match_nothing_without_shadow_roots()
    {
        Document doc = Document.Parse("<!DOCTYPE html><div id=a class=b part=p><p slot=s>x</p></div>");
        foreach (string s in new[] { ":host", ":host(div)", ":host(*)", ":host-context(body)", ":host-context(*)", "::slotted(p)", "::slotted(*)", "::part(p)", "div::part(p)", ":is(:host)", ":not(:host)" + ":host" })
        {
            Assert.Empty(doc.Root.QuerySelectorAll(s));
        }

        // :not(:host) is an ordinary negation: :host never matches in the light tree, so everything satisfies it.
        Assert.Equal(doc.Root.QuerySelectorAll("*").Count, doc.Root.QuerySelectorAll(":not(:host)").Count);
        Assert.Empty(doc.Root.QuerySelectorAll(":host.b"));
    }

    [Fact]
    public void Nesting_limit_holds_inside_host_and_slotted()
    {
        string open = string.Concat(Enumerable.Repeat(":is(", 200));
        string close = new string(')', 200);
        Assert.Throws<SelectorLimitExceededException>(() => SelectorList.Parse(":host(" + open + "a" + close + ")"));
        Assert.Throws<SelectorLimitExceededException>(() => SelectorList.Parse("::slotted(" + open + "a" + close + ")"));
    }

    [Fact]
    public void Unmatched_closer_in_a_forgiving_item_makes_the_selector_invalid()
    {
        Assert.False(SelectorList.TryParse(":is(a [b) c])", out _));
        Assert.False(SelectorList.TryParse(":is(# x%=[y0)", out _));
        Assert.Equal(":is(, , , )", SelectorList.Parse(":is(,,,)").ToString());
        Assert.Equal(":is()", SelectorList.Parse(":is( )").ToString());
    }
}
