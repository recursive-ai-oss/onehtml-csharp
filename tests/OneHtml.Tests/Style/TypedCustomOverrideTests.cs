using System;
using System.Collections.Generic;
using System.Text;
using RecursiveAI.OneHtml.Css;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Style;

/// <summary>
/// <c>CustomPropertyOverrides.SetTyped</c> and <c>DocumentStyles.ResolveInto</c>: the typed path must say what text overrides and <c>GetStyle</c> say, and
/// a changing typed value must cost nothing per tick once the buffers are warm.
/// </summary>
public class TypedCustomOverrideTests
{
    private const string Sheet =
        "@property --n{syntax:'<number>';inherits:true;initial-value:0}" +
        "@property --w{syntax:'<length>';inherits:true;initial-value:1px}" +
        "@property --c{syntax:'<color>';inherits:true;initial-value:black}" +
        "@property --k{syntax:'<percentage>';inherits:false;initial-value:0%}" +
        "@property --lp{syntax:'<length-percentage>';inherits:true;initial-value:0px}" +
        "@property --i{syntax:'<integer>';inherits:true;initial-value:0}" +
        "div,p,span{width:var(--w,7px);opacity:var(--n);color:var(--c);margin-left:var(--k);padding-left:var(--lp);order:var(--i)}" +
        "p{height:calc(var(--w) * 2)}" +
        "#d{--n:3}" +
        "#e{--lp:2px !important}" +
        "#c{border-top-width:var(--w);margin-top:var(--w)}" +
        "#g{margin-left:inherit;color:inherit}";

    private const string Body = "<div id=a><p id=b><span id=c></span></p><p id=d><span id=e></span></p><p id=f><span id=g></span></p></div><div id=h></div>";

    private static Document Parse(string html, string sheet = Sheet) => Document.Parse(Encoding.UTF8.GetBytes("<!doctype html><style>" + sheet + "</style>" + html));

    // The typed path's case: every reader is var() alone in a property that takes any number, length, percentage or colour.
    private const string PlainSheet =
        "@property --n{syntax:'<number>';inherits:true;initial-value:0}" +
        "@property --w{syntax:'<length>';inherits:true;initial-value:1px}" +
        "@property --c{syntax:'<color>';inherits:true;initial-value:black}" +
        "@property --lp{syntax:'<length-percentage>';inherits:true;initial-value:0px}" +
        "div,p,span{opacity:var(--n);color:var(--c);margin-left:var(--w);margin-right:var(--lp)}";

    private static IEnumerable<Node> Subtree(Node top)
    {
        var stack = new Stack<Node>();
        stack.Push(top);
        while (stack.Count > 0)
        {
            Node n = stack.Pop();
            yield return n;
            var kids = new List<Node>();
            foreach (Node c in n.Children)
            {
                kids.Add(c);
            }

            for (int i = kids.Count - 1; i >= 0; i--)
            {
                stack.Push(kids[i]);
            }
        }
    }

    private static readonly string[] AllNames = ["--n", "--w", "--c", "--k", "--lp", "--i"];

    private static TypedCustomValue Random(Random rnd, string name)
    {
        // Mostly values the syntax accepts, sometimes one it does not (invalid at computed-value time).
        bool wrong = rnd.Next(6) == 0;
        switch (name)
        {
            case "--n":
                return wrong ? TypedCustomValue.FromLength(rnd.Next(1, 9), CssUnit.Px) : TypedCustomValue.FromNumber(rnd.Next(-8, 20) / 4.0);
            case "--i":
                return wrong ? TypedCustomValue.FromNumber(rnd.Next(1, 9) + 0.5) : TypedCustomValue.FromNumber(rnd.Next(-3, 9));
            case "--w":
                if (wrong)
                {
                    return rnd.Next(2) == 0 ? TypedCustomValue.FromPercentage(rnd.Next(1, 90)) : TypedCustomValue.FromNumber(rnd.Next(1, 5));
                }

                CssUnit[] units = [CssUnit.Px, CssUnit.Em, CssUnit.Rem, CssUnit.Pt, CssUnit.Vw, CssUnit.Cm];
                return rnd.Next(10) == 0 ? TypedCustomValue.FromNumber(0) : TypedCustomValue.FromLength(rnd.Next(-4, 40) / 2.0, units[rnd.Next(units.Length)]);
            case "--lp":
                return wrong ? TypedCustomValue.FromNumber(rnd.Next(1, 9)) : rnd.Next(2) == 0 ? TypedCustomValue.FromPercentage(rnd.Next(0, 100)) : TypedCustomValue.FromLength(rnd.Next(0, 30), CssUnit.Em);
            case "--k":
                return wrong ? TypedCustomValue.FromLength(3, CssUnit.Px) : TypedCustomValue.FromPercentage(rnd.Next(-20, 100) / 2.0);
            default:
                if (wrong)
                {
                    return TypedCustomValue.FromNumber(1);
                }

                return TypedCustomValue.FromColor(CssColor.FromRgb(rnd.Next(256), rnd.Next(256), rnd.Next(256), rnd.Next(3) == 0 ? 0.5 : 1));
        }
    }

    private static string? Expected(ComputedStyle s, ResolvedValue v) =>
        v.IsCustomProperty ? (s.CustomProperties.TryGetValue(v.Property, out string? t) ? t : null) : s.GetValue(v.Property)?.Text;

    private static void AssertSameAsText(DocumentStyles styles, Node top, CustomPropertyOverrides typed, CustomPropertyOverrides text, StyleScratch scratch, string where)
    {
        styles.ResolveInto(top, typed, scratch);
        var seen = new HashSet<(int, string)>();
        foreach (ResolvedValue v in scratch.Values)
        {
            Assert.True(seen.Add((v.Element.Index, v.Property)), $"{where}: {v.Property} written twice for #{v.Element.GetAttribute("id")}");
            ComputedStyle c = styles.GetStyle(v.Element, text);
            Assert.True(Expected(c, v) == v.ToCss(), $"{where}: #{v.Element.GetAttribute("id")} {v.Property}: expected {Expected(c, v)}, got {v.ToCss()}");

            // The typed overrides give the same style through the ordinary read.
            Assert.Equal(Expected(c, v), Expected(styles.GetStyle(v.Element, typed), v));
        }

        // Nothing the overrides changed is missing.
        foreach (Node el in Subtree(top))
        {
            if (!el.IsElement)
            {
                continue;
            }

            ComputedStyle with = styles.GetStyle(el, text);
            ComputedStyle plain = styles.GetStyle(el);
            foreach (PropertyInfo p in PropertyTable.All)
            {
                if (p.IsShorthand || p.LegacyAliasOf is not null)
                {
                    continue;
                }

                string? a = plain.GetValue(p.Name)?.Text;
                string? b = with.GetValue(p.Name)?.Text;
                if (a != b && !p.IsLogical)
                {
                    Assert.True(seen.Contains((el.Index, p.Name)), $"{where}: #{el.GetAttribute("id")} {p.Name} changed to {b} but is missing");
                }
            }

            foreach (string n in AllNames)
            {
                plain.CustomProperties.TryGetValue(n, out string? a);
                with.CustomProperties.TryGetValue(n, out string? b);
                if (a != b)
                {
                    Assert.True(seen.Contains((el.Index, n)), $"{where}: #{el.GetAttribute("id")} {n} changed to {b} but is missing");
                }
            }
        }
    }

    [Fact]
    public void Randomized_typed_ticks_equal_text_overrides_and_get_style()
    {
        Document doc = Parse(Body);
        DocumentStyles styles = DocumentStyles.Create(doc, new StyleContext { Media = MediaFeatures.Default with { Width = 800, Height = 600 } });
        var rnd = new Random(20261206);
        string[] ids = ["a", "b", "d", "f", "h", "c"];
        var typed = new CustomPropertyOverrides();
        var text = new CustomPropertyOverrides();
        var scratch = new StyleScratch();
        for (int round = 0; round < 400; round++)
        {
            if (round % 40 == 0)
            {
                typed = new CustomPropertyOverrides();
                text = new CustomPropertyOverrides();
            }

            Node top = doc.GetElementById(ids[rnd.Next(ids.Length)]);
            foreach (string name in AllNames)
            {
                CustomPropertyOverrideOrigin o = rnd.Next(6) == 0 ? CustomPropertyOverrideOrigin.Transition : CustomPropertyOverrideOrigin.Animation;
                if (rnd.Next(3) == 0)
                {
                    Assert.Equal(typed.Remove(top, name, o), text.Remove(top, name, o));
                    continue;
                }

                TypedCustomValue v = Random(rnd, name);
                typed.SetTyped(top, name, v, o);
                text.Set(top, name, v.ToCss(), o);
            }

            // Sometimes an override further down, so the path leaves the fast case below it.
            if (rnd.Next(4) == 0)
            {
                Node inner = doc.GetElementById(rnd.Next(2) == 0 ? "c" : "e");
                TypedCustomValue v = Random(rnd, "--w");
                typed.SetTyped(inner, "--w", v);
                text.Set(inner, "--w", v.ToCss());
            }

            AssertSameAsText(styles, top, typed, text, scratch, $"round {round} on #{top.GetAttribute("id")}");
        }
    }

    [Fact]
    public void The_typed_path_writes_typed_values_for_the_overridden_element_and_what_inherits_it()
    {
        Document doc = Parse("<div id=a><p id=b><span id=c></span></p></div>");
        DocumentStyles styles = DocumentStyles.Create(doc);
        var o = new CustomPropertyOverrides();
        Node a = doc.GetElementById("a");
        o.SetTyped(a, "--n", TypedCustomValue.FromNumber(0.25));
        o.SetTyped(a, "--c", TypedCustomValue.FromColor(CssColor.FromRgb(255, 0, 0)));
        var scratch = new StyleScratch();
        styles.ResolveInto(a, o, scratch);
        Assert.False(scratch.IsTruncated);
        Assert.Equal(doc, scratch.Document);
        Assert.All(scratch.Values.ToArray(), v => Assert.True(v.HasTypedValue));
        var byKey = new Dictionary<string, string?>();
        foreach (ResolvedValue v in scratch.Values)
        {
            byKey[v.Element.GetAttribute("id") + "/" + v.Property] = v.ToCss();
        }

        Assert.Equal("0.25", byKey["a/--n"]);
        Assert.Equal("0.25", byKey["a/opacity"]);
        Assert.Equal("0.25", byKey["c/--n"]);
        Assert.Equal("0.25", byKey["c/opacity"]);
        Assert.Equal("rgb(255, 0, 0)", byKey["b/color"]);
        Assert.False(byKey.ContainsKey("a/width"));
    }

    [Fact]
    public void A_value_the_syntax_does_not_accept_is_invalid_at_computed_value_time_as_text_is()
    {
        Document doc = Parse("<div id=a><p id=b></p></div>");
        DocumentStyles styles = DocumentStyles.Create(doc);
        Node a = doc.GetElementById("a");
        var typed = new CustomPropertyOverrides();
        var text = new CustomPropertyOverrides();
        typed.SetTyped(a, "--n", TypedCustomValue.FromLength(5, CssUnit.Px));
        text.Set(a, "--n", "5px");
        var scratch = new StyleScratch();
        AssertSameAsText(styles, a, typed, text, scratch, "mismatch");
        Assert.Equal("0", styles.GetStyle(a, typed).CustomProperties["--n"]);

        // A zero number is a length as the text 0 is.
        typed.SetTyped(a, "--w", TypedCustomValue.FromNumber(0));
        text.Set(a, "--w", "0");
        AssertSameAsText(styles, a, typed, text, scratch, "zero");
        Assert.Equal("0px", styles.GetStyle(a, typed).CustomProperties["--w"]);
    }

    [Fact]
    public void An_important_declaration_beats_the_animation_origin_and_the_transition_origin_beats_it()
    {
        Document doc = Parse("<div id=a style='--n:1 !important'><p id=b></p></div><div id=h></div>");
        DocumentStyles styles = DocumentStyles.Create(doc);
        Node a = doc.GetElementById("a");
        var typed = new CustomPropertyOverrides();
        var text = new CustomPropertyOverrides();
        var scratch = new StyleScratch();
        typed.SetTyped(a, "--n", TypedCustomValue.FromNumber(5));
        text.Set(a, "--n", "5");
        AssertSameAsText(styles, a, typed, text, scratch, "important");
        Assert.Equal(0, scratch.Count);
        typed.SetTyped(a, "--n", TypedCustomValue.FromNumber(6), CustomPropertyOverrideOrigin.Transition);
        text.Set(a, "--n", "6", CustomPropertyOverrideOrigin.Transition);
        AssertSameAsText(styles, a, typed, text, scratch, "transition");
        Assert.Contains(scratch.Values.ToArray(), v => v.Property == "--n" && v.ToCss() == "6");
    }

    [Fact]
    public void An_unregistered_property_and_a_document_with_shadow_roots_take_the_text_path_with_the_same_answer()
    {
        Document doc = Parse("<div id=a><template shadowrootmode=open><p id=in></p><slot></slot></template><span id=s></span></div>");
        DocumentStyles styles = DocumentStyles.Create(doc);
        Node a = doc.GetElementById("a");
        var typed = new CustomPropertyOverrides();
        var text = new CustomPropertyOverrides();
        typed.SetTyped(a, "--n", TypedCustomValue.FromNumber(0.5));
        text.Set(a, "--n", "0.5");
        var scratch = new StyleScratch();
        AssertSameAsText(styles, a, typed, text, scratch, "shadow");
        Assert.Contains(scratch.Values.ToArray(), v => !v.HasTypedValue);

        Document plain = Parse("<div id=a style='margin-left:var(--u)'></div>");
        DocumentStyles ps = DocumentStyles.Create(plain);
        Node pa = plain.GetElementById("a");
        var t2 = new CustomPropertyOverrides();
        var x2 = new CustomPropertyOverrides();
        t2.SetTyped(pa, "--u", TypedCustomValue.FromLength(3, CssUnit.Px));
        x2.Set(pa, "--u", "3px");
        AssertSameAsText(ps, pa, t2, x2, scratch, "unregistered");
        Assert.Contains(scratch.Values.ToArray(), v => v.Property == "margin-left" && v.Text == "3px");
    }

    [Fact]
    public void Typed_values_are_checked_when_they_are_made_or_set()
    {
        Assert.Throws<ArgumentException>(() => TypedCustomValue.FromNumber(double.NaN));
        Assert.Throws<ArgumentException>(() => TypedCustomValue.FromLength(1, CssUnit.Deg));
        Assert.Throws<ArgumentException>(() => TypedCustomValue.FromPercentage(double.PositiveInfinity));
        Document doc = Parse("<div id=a></div>");
        var o = new CustomPropertyOverrides();
        Node a = doc.GetElementById("a");
        Assert.Throws<ArgumentException>(() => o.SetTyped(a, "width", TypedCustomValue.FromNumber(1)));
        Assert.Throws<ArgumentException>(() => o.SetTyped(default, "--n", TypedCustomValue.FromNumber(1)));
        Assert.Throws<ArgumentNullException>(() => o.SetTyped(a, null!, TypedCustomValue.FromNumber(1)));
        Assert.Equal(0, o.Count);
        o.SetTyped(a, "--n", TypedCustomValue.FromNumber(1));
        o.SetTyped(a, "--n", TypedCustomValue.FromNumber(2));
        Assert.Equal(1, o.Count);
        Assert.True(o.Remove(a, "--n"));
        Assert.Equal("2em", TypedCustomValue.FromLength(2, CssUnit.Em).ToCss());
        Assert.Equal("50%", TypedCustomValue.FromPercentage(50).ToCss());
        Assert.Equal(TypedCustomValue.FromNumber(-0.0), TypedCustomValue.FromNumber(0));
        Assert.Throws<ArgumentNullException>(() => DocumentStyles.Create(doc).ResolveInto(a, null!, new StyleScratch()));
        Assert.Throws<ArgumentException>(() => DocumentStyles.Create(doc).ResolveInto(default, new CustomPropertyOverrides(), new StyleScratch()));
    }

    [Fact]
    public void LiveDocumentStyles_resolves_like_DocumentStyles()
    {
        Document doc = Parse("<div id=a><p id=b></p></div>");
        DocumentStyles styles = DocumentStyles.Create(doc);
        LiveDocumentStyles live = LiveDocumentStyles.Create(styles);
        Node a = doc.GetElementById("a");
        var o = new CustomPropertyOverrides();
        o.SetTyped(a, "--n", TypedCustomValue.FromNumber(0.5));
        var s1 = new StyleScratch();
        var s2 = new StyleScratch();
        styles.ResolveInto(a, o, s1);
        live.ResolveInto(a, o, s2);
        Assert.True(s1.Count > 0);
        Assert.Equal(s1.Count, s2.Count);
        for (int i = 0; i < s1.Count; i++)
        {
            Assert.Equal(s1[i].Property, s2[i].Property);
            Assert.Equal(s1[i].ToCss(), s2[i].ToCss());
        }
    }

    [Fact]
    public void A_typed_tick_allocates_nothing_once_warm()
    {
        // opacity, margin-left, padding-left and color are valid for every number, length, percentage and colour, so the typed path takes them.
        Document doc = Parse("<div id=a style='font-size:20px'><p id=b><span id=c></span></p><p id=d><span id=e></span></p></div><div id=h></div>", PlainSheet);
        DocumentStyles styles = DocumentStyles.Create(doc, new StyleContext { Media = MediaFeatures.Default with { Width = 800, Height = 600 } });
        Node a = doc.GetElementById("a");
        var o = new CustomPropertyOverrides();
        var scratch = new StyleScratch();
        TypedCustomValue[] numbers = new TypedCustomValue[64];
        TypedCustomValue[] lengths = new TypedCustomValue[64];
        TypedCustomValue[] percents = new TypedCustomValue[64];
        TypedCustomValue[] colors = new TypedCustomValue[64];
        for (int i = 0; i < 64; i++)
        {
            numbers[i] = TypedCustomValue.FromNumber(i / 64.0);
            lengths[i] = TypedCustomValue.FromLength(i * 0.5, i % 2 == 0 ? CssUnit.Em : CssUnit.Px);
            percents[i] = TypedCustomValue.FromPercentage(i);
            colors[i] = TypedCustomValue.FromColor(CssColor.FromRgb(i * 4, 255 - i * 4, i, 1));
        }

        long sink = 0;
        o.SetTyped(a, "--n", in numbers[5]);
        o.SetTyped(a, "--w", in lengths[5]);
        o.SetTyped(a, "--c", in colors[5]);
        o.SetTyped(a, "--lp", in percents[5]);
        styles.ResolveInto(a, o, scratch);
        foreach (ResolvedValue v in scratch.Values)
        {
            Assert.True(v.HasTypedValue, $"#{v.Element.GetAttribute("id")} {v.Property} came as text");
        }

        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveOptimization)]
        long Pass()
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 640; i++)
            {
                int k = i & 63;
                o.SetTyped(a, "--n", in numbers[k]);
                o.SetTyped(a, "--w", in lengths[k]);
                o.SetTyped(a, "--c", in colors[k]);
                o.SetTyped(a, "--lp", in percents[k]);
                styles.ResolveInto(a, o, scratch);
                ReadOnlySpan<ResolvedValue> values = scratch.Values;
                for (int j = 0; j < values.Length; j++)
                {
                    sink += values[j].Property.Length + (int)values[j].Typed.Kind + values[j].Element.Index;
                }
            }

            return GC.GetAllocatedBytesForCurrentThread() - before;
        }

        Pass();
        Pass();
        long best = long.MaxValue;
        for (int i = 0; i < 8 && best != 0; i++)
        {
            best = Math.Min(best, Pass());
        }

        Assert.Equal(0, best);
        Assert.True(sink > 0);

        // What it wrote is the typed path's result: custom values and var() users on the element and below it, none of them text.
        styles.ResolveInto(a, o, scratch);
        Assert.True(scratch.Count >= 4 * 5, scratch.Count.ToString());
        Assert.All(scratch.Values.ToArray(), v => Assert.True(v.HasTypedValue));
        var text = new CustomPropertyOverrides();
        text.Set(a, "--n", numbers[63].ToCss());
        text.Set(a, "--w", lengths[63].ToCss());
        text.Set(a, "--c", colors[63].ToCss());
        text.Set(a, "--lp", percents[63].ToCss());
        AssertSameAsText(styles, a, o, text, scratch, "after the passes");
    }
}
