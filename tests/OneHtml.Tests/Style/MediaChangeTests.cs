using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using RecursiveAI.OneHtml.Css;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Style;

/// <summary>A view under other media features keeps what the change does not reach, and reads as a fresh computation does.</summary>
public class MediaChangeTests
{
    private static readonly string[] Snippets =
    [
        "p{color:rgb(1,0,0)}", ".x{width:10px}", "div > p{margin-top:2px}", "@media (min-width:700px){p{height:3px}}",
        "@media (max-width:900px){.x{color:rgb(2,0,0)}}", "@media (orientation:portrait){div{margin-left:4px}}",
        "@media (prefers-color-scheme:dark){.y{color:rgb(3,0,0)}}", "@media print{p{height:4px}}", "@media (prefers-reduced-motion:reduce){.x{height:6px}}",
        ".y{width:5vw}", ".y{top:5vw}", ".x b{top:var(--g)}", ".z{font-size:4vh}", ".z p{margin-top:1em}", "#i{height:calc(1px + 2vmin)}", ":root{--g:3vw}", ".x p{margin-left:var(--g)}",
        ".y p{width:inherit}", "p::before{content:'b';width:2vw}", "@media (min-width:600px){.x::before{content:'w'}}",
        ".y{color-scheme:light dark}", ".x{color:light-dark(rgb(4,0,0), rgb(5,0,0))}", ".z{color:CanvasText;color-scheme:dark}",
        "p:has(.x){outline-style:solid;outline-width:1cqw}", "@layer low{.x{width:1px}}", "@media (min-width:800px){@layer high{.x{width:2px}}}",
        "@media (min-width:750px){@keyframes k{to{width:1px}}}", "@media (min-width:650px){@property --q{syntax:'<length>';inherits:true;initial-value:2px}}",
        "@media (max-width:1000px){@import 'a.css';}", "@container (width > 50px){p{margin-right:2px}}", "svg{fill:red}",
    ];

    // Rarer ones: each makes a change of size or scheme recompute everything.
    private static readonly string[] Everywhere = ["@keyframes v{to{width:2vw}}", ":host{width:3vw}", "::slotted(p){color:light-dark(red,blue);color-scheme:light dark}"];

    private static readonly string[] Properties = ["color", "width", "height", "margin-top", "margin-left", "margin-right", "outline-width", "font-size", "--q", "--g"];

    private static string Css(Random random)
    {
        var css = new StringBuilder();
        for (int i = random.Next(2, 9); i > 0; i--)
        {
            css.Append(random.Next(25) == 0 ? Everywhere[random.Next(Everywhere.Length)] : Snippets[random.Next(Snippets.Length)]);
        }

        return css.ToString();
    }

    private static MediaFeatures Media(Random random, MediaFeatures m) => random.Next(5) switch
    {
        0 => m with { Width = 500 + random.Next(12) * 50, Height = m.Height },
        1 => m with { Width = 500 + random.Next(12) * 50, Height = 400 + random.Next(8) * 100 },
        2 => m with { ColorScheme = m.ColorScheme == PrefersColorScheme.Dark ? PrefersColorScheme.Light : PrefersColorScheme.Dark },
        3 => m with { ReducedMotion = random.Next(2) == 0 ? PrefersReduced.Reduce : PrefersReduced.NoPreference, DevicePixelRatio = 1 + random.Next(2) },
        _ => m with { Type = random.Next(3) == 0 ? MediaType.Print : MediaType.Screen },
    };

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void Views_under_random_media_features_read_as_fresh_computations(int seed)
    {
        var random = new Random(seed);
        int narrowed = 0;
        for (int round = 0; round < 60; round++)
        {
            string linked = Css(random), imported = Css(random);
            var options = new StyleSourceOptions
            {
                BaseUrl = "https://example.test/",
                Resolver = url => new StylesheetResource(url.EndsWith("a.css", StringComparison.Ordinal) ? imported.Replace("@import 'a.css';", string.Empty, StringComparison.Ordinal) : linked),
            };
            Document document = Document.Parse(
                "<!doctype html><link rel=stylesheet href=l.css media='(min-width:550px)'><style>" + Css(random) + "</style><style media='(max-height:800px)'>" + Css(random) + "</style>"
                + "<div class=x><p id=i class=z>a<b class=x>b</b></p></div><div class=y><p>c</p></div><div class=z><p class=x style='width:" + (random.Next(2) == 0 ? "3vw" : "3px") + "'>d</p></div>"
                + "<svg width=" + (random.Next(2) == 0 ? "2vw" : "2") + "><g class=x></g></svg>"
                + (round % 3 == 0 ? "<div class=y><template shadowrootmode=open><style>" + Css(random) + "</style><p class=z><b class=x>s</b></p><slot></slot></template><p class=x>l</p></div>" : string.Empty));
            var context = new StyleContext();
            DocumentStyles view = DocumentStyles.Create(document, context, options);
            for (int step = 0; step < 6; step++)
            {
                // Some views are read in full before the next change, some not at all.
                if (random.Next(3) != 0)
                {
                    view.ComputeAll(TestContext.Current.CancellationToken);
                }

                context = context with { Media = Media(random, context.Media) };
                DocumentStyles next = view.WithContext(context, TestContext.Current.CancellationToken);
                DocumentStyles fresh = DocumentStyles.Create(document, context, options);
                string expected = Read(fresh), actual = Read(next);
                Assert.True(expected == actual, string.Create(CultureInfo.InvariantCulture, $"round {round} step {step}: {context.Media.Width}x{context.Media.Height} {context.Media.ColorScheme}\nfresh {expected}\nview  {actual}"));
                Assert.Equal(fresh.RuleCount, next.RuleCount);
                narrowed += next.ChangedElements.Count > 0 ? 1 : 0;
                view = next;
            }
        }

        // The views are not all recomputed from nothing.
        Assert.True(narrowed > 20, narrowed.ToString(CultureInfo.InvariantCulture));
    }

    [Fact]
    public void A_resize_that_crosses_no_breakpoint_keeps_the_rules_and_every_style_that_does_not_read_the_viewport()
    {
        Document document = Document.Parse("<style>@media (min-width:700px){p{color:red}} .v{width:10vw}</style><div><p>a</p><p class=v>b<i>c</i></p></div>");
        DocumentStyles before = DocumentStyles.Create(document);
        before.ComputeAll(TestContext.Current.CancellationToken);
        DocumentStyles after = before.WithContext(before.Context with { Media = before.Context.Media with { Width = 1000 } }, TestContext.Current.CancellationToken);

        Assert.Same(before.Engine.Db, after.Engine.Db);
        Node[] p = [.. document.DocumentElement.QuerySelectorAll("p, i")];
        Assert.Same(before.GetStyle(p[0]), after.GetStyle(p[0]));
        Assert.NotSame(before.GetStyle(p[1]), after.GetStyle(p[1]));
        Assert.Equal([p[1].Index, p[2].Index], after.ChangedElements);
    }

    [Theory]
    [InlineData("10vw", true)]
    [InlineData("calc(1px + .5SVMIN)", true)]
    [InlineData("1e3cqi", true)]
    [InlineData("attr(data-w type(<length>))", true)]
    [InlineData("1\\76 w", true)]
    [InlineData("url(a.png) 10px '2vw \\201C' /* 3vh */", false)]
    [InlineData("var(--x2v) 1px 2s 3deg", false)]
    public void Lengths_that_read_the_viewport_are_found(string value, bool expected) =>
        Assert.Equal(expected, MediaDependencies.ReadsSize("width:" + value));

    private static string Read(DocumentStyles styles)
    {
        var text = new StringBuilder();
        var trees = new Stack<Node>();
        trees.Push(styles.Document.DocumentElement);
        while (trees.Count > 0)
        {
            Node root = trees.Pop();
            foreach (Node e in root.IsElement ? [root, .. root.DescendantElements] : root.DescendantElements.ToArray())
            {
                if (!e.ShadowRoot.IsNull)
                {
                    trees.Push(e.ShadowRoot);
                }

                Append(text, styles.GetStyle(e));
                if (styles.GetPseudoStyle(e, PseudoElementKind.Before) is { } before)
                {
                    text.Append("::").Append(before.GetPropertyValue("content"));
                    Append(text, before);
                }

                text.Append('|');
            }
        }

        return text.ToString();

        static void Append(StringBuilder to, ComputedStyle style)
        {
            foreach (string property in Properties)
            {
                to.Append(style.GetPropertyValue(property)).Append(';');
            }

            // What is resolved from the viewport and the scheme when it is read.
            to.Append(style.FontSizePx.ToString(CultureInfo.InvariantCulture)).Append(';').Append(style.Color).Append(';').Append(style.BackgroundColor).Append(';').Append(style.Top);
        }
    }
}
