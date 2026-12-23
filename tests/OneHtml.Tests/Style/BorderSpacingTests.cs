using System.Linq;
using RecursiveAI.OneHtml.Css;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Style;

/// <summary><c>border-spacing</c> and its halves, <c>-webkit-border-horizontal-spacing</c> and <c>-webkit-border-vertical-spacing</c>; values from Chrome 156.</summary>
public class BorderSpacingTests
{
    private const string H = "-webkit-border-horizontal-spacing";
    private const string V = "-webkit-border-vertical-spacing";

    private static (string Whole, string Horizontal, string Vertical) Read(string html)
    {
        Document doc = Document.Parse("<!doctype html>" + html);
        ComputedStyle style = DocumentStyles.Create(doc).GetStyle(doc.GetElementById("t"));
        return (style.GetComputedValue("border-spacing"), style.GetComputedValue(H), style.GetComputedValue(V));
    }

    [Theory]
    [InlineData("", "0px", "0px", "0px")]
    [InlineData("#t{border-spacing:5px; -webkit-border-horizontal-spacing:9px}", "9px 5px", "9px", "5px")]
    [InlineData("#t{-webkit-border-horizontal-spacing:9px; border-spacing:5px}", "5px", "5px", "5px")]
    [InlineData("#t{-webkit-border-horizontal-spacing:9px !important; border-spacing:5px}", "9px 5px", "9px", "5px")]
    [InlineData("#t{border-spacing:5px !important; -webkit-border-horizontal-spacing:9px}", "5px", "5px", "5px")]
    [InlineData("#t{border-spacing:5px} div{-webkit-border-vertical-spacing:9px}", "5px", "5px", "5px")]
    [InlineData("#p{border-spacing:3px 4px}", "3px 4px", "3px", "4px")]
    [InlineData("#p{-webkit-border-horizontal-spacing:7px}", "7px 0px", "7px", "0px")]
    [InlineData("#p{border-spacing:3px 4px} #t{-webkit-border-horizontal-spacing:initial}", "0px 4px", "0px", "4px")]
    [InlineData("#p{border-spacing:3px 4px} #t{border-spacing:8px; -webkit-border-horizontal-spacing:inherit}", "3px 8px", "3px", "8px")]
    [InlineData("#p{border-spacing:3px 4px} #t{border-spacing:8px; -webkit-border-vertical-spacing:unset}", "8px 4px", "8px", "4px")]
    [InlineData("#p{border-spacing:3px 4px} #t{border-spacing:8px; -webkit-border-vertical-spacing:revert}", "8px 4px", "8px", "4px")]
    [InlineData("#p{border-spacing:3px 4px} #t{border-spacing:initial}", "0px", "0px", "0px")]
    [InlineData("#t{border-spacing:5px; -webkit-border-horizontal-spacing:-1px}", "5px", "5px", "5px")]
    [InlineData("#t{border-spacing:5px; -webkit-border-horizontal-spacing:5%}", "5px", "5px", "5px")]
    [InlineData("#t{border-spacing:5px; -webkit-border-horizontal-spacing:1px 2px}", "5px", "5px", "5px")]
    [InlineData("#t{border-spacing:5px; -webkit-border-horizontal-spacing:3}", "5px", "5px", "5px")]
    [InlineData("#t{-webkit-border-horizontal-spacing:1.5px; -webkit-border-vertical-spacing:0.25px}", "1px 0px", "1px", "0px")]
    [InlineData("#t{font-size:10px; -webkit-border-horizontal-spacing:calc(1em - 20px); -webkit-border-vertical-spacing:2.5em}", "0px 25px", "0px", "25px")]
    [InlineData("#t{--a: 2px 6px; border-spacing:var(--a)}", "2px 6px", "2px", "6px")]
    [InlineData("#t{--a: 2px; -webkit-border-horizontal-spacing:var(--a)}", "2px 0px", "2px", "0px")]
    [InlineData("#p{border-spacing:11px} #t{--a: 2px 6px; -webkit-border-horizontal-spacing:var(--a)}", "11px", "11px", "11px")]
    [InlineData("#p{border-spacing:11px} #t{--a: -2px; border-spacing:var(--a)}", "11px", "11px", "11px")]
    [InlineData("#t{--a: 2px 6px; border-spacing:var(--a); -webkit-border-horizontal-spacing:30px}", "30px 6px", "30px", "6px")]
    [InlineData("@layer x, y; @layer y{#t{-webkit-border-horizontal-spacing:9px}} @layer x{#t{border-spacing:5px}}", "9px 5px", "9px", "5px")]
    [InlineData("@layer x, y; @layer x{#t{border-spacing:5px}} @layer y{#t{-webkit-border-horizontal-spacing:revert-layer}}", "5px", "5px", "5px")]
    [InlineData("#p{border-spacing:3px 4px} #t{border-spacing:8px; all:initial}", "0px", "0px", "0px")]
    public void The_halves_cascade_as_longhands(string css, string whole, string horizontal, string vertical) =>
        Assert.Equal((whole, horizontal, vertical), Read("<style>" + css + "</style><div id=p><div id=t></div></div>"));

    [Theory]
    [InlineData("", "", "2px", "2px", "2px")]
    [InlineData("#p{-webkit-border-horizontal-spacing:9px}", "", "9px 2px", "9px", "2px")]
    [InlineData("#p{-webkit-border-horizontal-spacing:unset}", "<div style=\"border-spacing:13px\">", "13px 2px", "13px", "2px")]
    [InlineData("#p{border-spacing:8px; -webkit-border-horizontal-spacing:revert}", "", "2px 8px", "2px", "8px")]
    public void The_user_agent_rule_for_tables_gives_way_per_half(string css, string wrapper, string whole, string horizontal, string vertical) =>
        Assert.Equal((whole, horizontal, vertical), Read("<style>" + css + "</style>" + wrapper + "<table id=p><tr><td id=t></td></tr></table>"));

    [Fact]
    public void The_shorthand_still_reads_as_one_value_by_name_and_by_id()
    {
        Document doc = Document.Parse("<style>#p{border-spacing:3px 4px} #q{" + H + ":7px;" + V + ":7px}</style><div id=p><div id=c></div></div><div id=q></div><div id=n></div>");
        DocumentStyles styles = DocumentStyles.Create(doc);
        ComputedStyle Of(string id) => styles.GetStyle(doc.GetElementById(id));
        foreach ((string id, string text) in new[] { ("p", "3px 4px"), ("c", "3px 4px"), ("q", "7px"), ("n", "0px 0px") })
        {
            Assert.Equal(text, Of(id).GetPropertyValue("border-spacing"));
            Assert.Equal(text, Of(id).GetValue(PropertyTable.IdOf("border-spacing"))!.Text);
        }

        Assert.True(Of("p").IsDeclared("border-spacing"));
        Assert.True(Of("q").IsDeclared("border-spacing"));
        Assert.False(Of("c").IsDeclared("border-spacing"));
    }

    [Fact]
    public void A_restyle_follows_a_change_of_either_half()
    {
        Document doc = Document.Parse("<style>@media (max-width: 500px){#p{" + H + ":7px}} #p{border-spacing:3px}</style><style media=\"(max-width: 500px)\">#p{" + V + ":8px}</style><div id=p><div id=t></div></div>");
        DocumentStyles styles = DocumentStyles.Create(doc);
        string Of() => styles.GetStyle(doc.GetElementById("t")).GetPropertyValue("border-spacing");
        Assert.Equal("3px", Of());
        styles = styles.WithContext(StyleContext.Default.WithMedia(MediaFeatures.Default with { Width = 400 }));
        Assert.Equal("3px 8px", Of());
        styles = styles.WithContext(StyleContext.Default);
        Assert.Equal("3px", Of());
    }

    [Fact]
    public void The_property_table_makes_it_a_shorthand()
    {
        Assert.True(PropertyTable.TryGet("border-spacing", out PropertyInfo? info));
        Assert.True(info.IsShorthand);
        Assert.Equal([H, V], info.Longhands);
        ShorthandExpansion two = Shorthands.Expand("border-spacing", CssTree.ParseComponentValueList("1px 2px").Values);
        Assert.Equal([(H, "1px"), (V, "2px")], two.Longhands.Select(l => (l.Name, l.Value.Raw.ToString().Trim())));
    }

    [Theory]
    [InlineData("border-spacing", "1px", true)]
    [InlineData("border-spacing", "1px 2px", true)]
    [InlineData("border-spacing", "0", true)]
    [InlineData("border-spacing", "calc(-1px)", true)]
    [InlineData("border-spacing", "inherit", true)]
    [InlineData("border-spacing", "-1px", false)]
    [InlineData("border-spacing", "5%", false)]
    [InlineData("border-spacing", "5", false)]
    [InlineData("border-spacing", "auto", false)]
    [InlineData("border-spacing", "1px 2px 3px", false)]
    [InlineData("border-spacing", "calc(1px + 2%)", false)]
    [InlineData(H, "1px", true)]
    [InlineData(H, "0", true)]
    [InlineData(H, "1em", true)]
    [InlineData(H, "calc(-1px)", true)]
    [InlineData(V, "calc(2px*3)", true)]
    [InlineData(H, "-1px", false)]
    [InlineData(H, "5%", false)]
    [InlineData(H, "5", false)]
    [InlineData(H, "none", false)]
    [InlineData(H, "1px 2px", false)]
    [InlineData(H, "calc(1px + 2%)", false)]
    public void Invalid_values_are_not_supported(string property, string value, bool supported) =>
        Assert.Equal(supported, DeclarationSupport.IsSupported(property, CssTree.ParseComponentValueList(value).Values));

    [Fact]
    public void Keyframes_list_the_pair_under_the_shorthands_name()
    {
        Document doc = Document.Parse("<style>@keyframes k{from{border-spacing:1px}to{border-spacing:2px 3px}} #t{animation:k 1s}</style><table id=t></table>");
        DocumentStyles styles = DocumentStyles.Create(doc);
        ResolvedKeyframes? frames = styles.ResolveKeyframes(styles.GetStyle(doc.GetElementById("t")), "k");
        Assert.NotNull(frames);
        Assert.Equal(["border-spacing"], frames.AnimatedProperties);
        Assert.Equal([("border-spacing", "1px"), ("border-spacing", "2px 3px")], frames.Keyframes.Select(f => (f.Values[0].Property, f.Values[0].Value)));
    }
}
