using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using RecursiveAI.OneHtml.Css;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Style;

/// <summary>
/// <c>HasGeneratedContent</c> must say what the <c>content</c> of the pseudo-element's style says, and custom properties taken from an
/// earlier element with the same declarations must be the ones a cascade of its own gives. Both are compared with a fresh document that
/// keeps no repeated work.
/// </summary>
public class HasGeneratedContentTests
{
    private static readonly PseudoElementKind[] Kinds = [PseudoElementKind.Before, PseudoElementKind.After];
    private static readonly StyleSourceOptions Uncached = new() { ValueCacheCapacity = 0 };

    private static bool Box(ComputedStyle? style) => style?.Content is { IsNone: false, IsNormal: false };

    private static List<Node> Elements(Document doc) => Enumerable.Range(0, doc.NodeCount).Select(doc.GetNode).Where(n => n.IsElement).ToList();

    [Theory]
    [InlineData("p::before{color:red}", false)]
    [InlineData("p::before{content:'x'}", true)]
    [InlineData("p::before{content:''}", true)]
    [InlineData("p::before{content:'x';display:none}", true)]
    [InlineData("p::before{content:none}", false)]
    [InlineData("p::before{content:normal}", false)]
    [InlineData("p::before{content:var(--c)} p{--c:'x'}", true)]
    [InlineData("p::before{content:var(--c)}", false)]
    [InlineData("p::before{content:var(--c, none)}", false)]
    [InlineData("p::before{content:attr(data-k)}", true)]
    [InlineData("p::before{content:attr(data-none, none)}", false)]
    [InlineData("p::before{content:inherit}", false)]
    [InlineData("p{content:'x'} p::before{content:inherit}", true)]
    [InlineData("p::before{content:'x'} p::before{content:initial}", false)]
    [InlineData("p::before{content:'x'} p::before{content:revert}", false)]
    [InlineData("p::before{content:none!important} p::before{content:'x'}", false)]
    [InlineData("@layer a, b; @layer a{p::before{content:'x'}} @layer b{p::before{content:revert-layer}}", true)]
    [InlineData("@layer a{p::before{content:'x'!important}} p::before{content:none!important}", true)]
    [InlineData("p::before{content:'x'} p::before{all:unset}", false)]
    [InlineData("div{container-type:inline-size} @container (min-width:1px){p::before{content:'x'}}", false)]
    public void The_answer_is_the_content_of_the_style(string css, bool expected)
    {
        Document doc = Document.Parse("<!DOCTYPE html><style>" + css + "</style><div><p data-k=v>a</p></div>");
        Node p = doc.Root.QuerySelector("p");
        DocumentStyles styles = DocumentStyles.Create(doc);
        Assert.Equal(expected, styles.HasGeneratedContent(p, PseudoElementKind.Before));
        Assert.Equal(expected, styles.HasGeneratedContent(p, PseudoElementKind.Before));
        Assert.Equal(expected, Box(styles.GetPseudoStyle(p, PseudoElementKind.Before)));
        Assert.Equal(expected, styles.HasGeneratedContent(p, PseudoElementKind.Before));
        Assert.False(styles.HasGeneratedContent(p, PseudoElementKind.After));

        LiveDocumentStyles live = LiveDocumentStyles.Create(DocumentStyles.Create(doc));
        Assert.Equal(expected, live.HasGeneratedContent(p, PseudoElementKind.Before));
        Assert.Equal(expected, Box(live.GetPseudoStyle(p, PseudoElementKind.Before)));
        Assert.Equal(expected, live.HasGeneratedContent(p, PseudoElementKind.Before));
    }

    [Fact]
    public void Container_sizes_decide_a_box_in_a_container_query()
    {
        Document doc = Document.Parse("<!DOCTYPE html><style>div{container-type:inline-size} @container (min-width:100px){p::before{content:'x'}}</style><div><p>a</p></div>");
        Node p = doc.Root.QuerySelector("p");
        DocumentStyles styles = DocumentStyles.Create(doc);
        Assert.False(styles.HasGeneratedContent(p, PseudoElementKind.Before));
        StyleContext wide = styles.Context.WithContainerSizes(ContainerSizes.Create([new(doc.Root.QuerySelector("div"), new ContainerSize(200, 10))]));
        Assert.True(styles.WithContext(wide).HasGeneratedContent(p, PseudoElementKind.Before));
    }

    [Fact]
    public void A_box_in_a_shadow_tree_and_on_its_host_is_found()
    {
        Document doc = Document.Parse("<!DOCTYPE html><style>p::before{color:red}</style><div id=h><template shadowrootmode=open>"
            + "<style>::slotted(p)::before{content:'s'} :host::after{content:'h'} i::before{content:'i'}</style><i></i><slot></slot></template><p>a</p></div>");
        DocumentStyles styles = DocumentStyles.Create(doc);
        Assert.All(Elements(doc), e => Assert.All(Kinds, k => Assert.Equal(Box(DocumentStyles.Create(doc).GetPseudoStyle(e, k)), styles.HasGeneratedContent(e, k))));
        Assert.Equal(3, Elements(doc).Sum(e => Kinds.Count(k => styles.HasGeneratedContent(e, k))));
    }

    [Theory]
    [InlineData(PseudoElementKind.Marker)]
    [InlineData(PseudoElementKind.Selection)]
    public void Only_before_and_after_are_asked_about(PseudoElementKind kind)
    {
        Document doc = Document.Parse("<p>a</p>");
        Node p = doc.Root.QuerySelector("p");
        DocumentStyles styles = DocumentStyles.Create(doc);
        Assert.Throws<ArgumentOutOfRangeException>(() => styles.HasGeneratedContent(p, kind));
        Assert.Throws<ArgumentOutOfRangeException>(() => LiveDocumentStyles.Create(styles).HasGeneratedContent(p, kind));
        Assert.Throws<ArgumentException>(() => styles.HasGeneratedContent(default, PseudoElementKind.Before));
    }

    private static readonly string[] Classes = ["a", "b", "c", "d"];
    private static readonly string[] Selectors = [".a", ".b", ".c .d", ".a:hover", ".b:hover .c", ".d:focus-within > .a", "[data-k]", "li", ".a + .b", "div:has(.c)", ".c.d", ":root", ":is(.a:hover, .b:focus)", ":where(.c, [data-k], li.d)", ":is(.c .d, :root)"];
    private static readonly string[] Pseudos = ["", "::before", "::before", "::after", "::after"];
    private static readonly string[] Declarations =
    [
        "color:red", "color:var(--t1)", "width:1px", "--t2:x", "--t3:y!important", "--t4:var(--t2)", "--t5:revert", "--t6:revert-layer", "--t7:initial",
        "--t8:inherit", "--t9:attr(data-k)", "--c:'z'", "--c:none", "content:'x'", "content:none", "content:var(--c)", "content:var(--c, 'f')",
        "content:inherit", "content:initial", "content:revert", "content:revert-layer", "content:none!important", "content:attr(data-k)", "all:unset",
    ];

    private static string Pick(Random r, string[] from) => from[r.Next(from.Length)];

    private static MutableDocument Page(Random r)
    {
        var css = new StringBuilder("@layer low, high;*,::before,::after{");
        for (int i = 0; i < 12; i++)
        {
            css.Append("--t").Append(i).Append(':').Append(i).Append(';');
        }

        css.Append('}');
        for (int i = 0; i < 14; i++)
        {
            string rule = Pick(r, Selectors) + Pick(r, Pseudos) + "{" + Pick(r, Declarations) + ";" + Pick(r, Declarations) + "}";
            css.Append(r.Next(4) switch { 0 => "@layer low{" + rule + "}", 1 => "@layer high{" + rule + "}", _ => rule });
        }

        var body = new StringBuilder();
        for (int i = 0; i < 5; i++)
        {
            Markup(r, body, 0);
        }

        return MutableDocument.Parse("<!DOCTYPE html><style>" + css + "</style><body>" + body);
    }

    private static void Markup(Random r, StringBuilder into, int depth)
    {
        string tag = depth == 2 ? "li" : "div";
        into.Append('<').Append(tag).Append(" class=\"").Append(Pick(r, Classes)).Append(r.Next(3) == 0 ? " " + Pick(r, Classes) : "").Append('"');
        if (r.Next(4) == 0)
        {
            into.Append(" data-k=").Append(r.Next(2));
        }

        if (r.Next(8) == 0)
        {
            into.Append(" style=\"--t1:").Append(r.Next(3)).Append('"');
        }

        into.Append('>');
        for (int i = depth < 2 ? r.Next(4) : 0; i > 0; i--)
        {
            Markup(r, into, depth + 1);
        }

        into.Append("</").Append(tag).Append('>');
    }

    // Asks about a random part of the elements, so that later views start with some answers known and others not.
    private static void Check(Random r, Document doc, StyleContext context, Func<Node, PseudoElementKind, bool> has, Func<Node, PseudoElementKind, ComputedStyle?> pseudo,
        Func<Node, ComputedStyle> own, string what)
    {
        DocumentStyles fresh = DocumentStyles.Create(doc, context, Uncached);
        foreach (Node e in Elements(doc))
        {
            if (r.Next(3) == 0)
            {
                continue;
            }

            SameCustom(fresh.GetStyle(e), own(e), $"{what}: #{e.Index}");
            foreach (PseudoElementKind kind in Kinds)
            {
                ComputedStyle? expected = fresh.GetPseudoStyle(e, kind);
                Assert.True(Box(expected) == has(e, kind), $"{what}: #{e.Index} <{e.LocalName} class='{e.GetAttribute("class")}'> {kind} has a box: {Box(expected)}");
                if (r.Next(3) == 0)
                {
                    ComputedStyle? mine = pseudo(e, kind);
                    Assert.True((expected is null) == (mine is null) && expected?.GetPropertyValue("content") == mine?.GetPropertyValue("content"), $"{what}: #{e.Index} {kind} style");
                    if (expected is not null)
                    {
                        SameCustom(expected, mine!, $"{what}: #{e.Index} {kind}");
                    }
                }
            }
        }
    }

    // Names, values and the order they are listed in.
    private static void SameCustom(ComputedStyle expected, ComputedStyle actual, string what) =>
        Assert.True(expected.CustomProperties.SequenceEqual(actual.CustomProperties),
            $"{what}: {string.Join(";", actual.CustomProperties)} for {string.Join(";", expected.CustomProperties)}");

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void After_random_changes_it_agrees_with_a_fresh_document(int block)
    {
        for (int seed = block * 40; seed < (block + 1) * 40; seed++)
        {
            var r = new Random(seed);
            MutableDocument doc = Page(r);
            WorkingSnapshot snapshot = doc.Snapshot();
            DocumentStyles styles = DocumentStyles.Create(snapshot.Document);
            LiveDocumentStyles live = LiveDocumentStyles.Create(DocumentStyles.Create(snapshot.Document));
            Node hover = default, focus = default;
            for (int step = 0; step < 12; step++)
            {
                if (r.Next(2) == 0)
                {
                    // A class on an element near the top, so that it is an ancestor of others.
                    List<Node> before = Elements(snapshot.Document);
                    MutableNode body = doc.DocumentElement.LastChild;
                    MutableNode target = body.FirstChild;
                    for (int i = r.Next(12); i > 0 && !target.IsNull; i--)
                    {
                        MutableNode next = r.Next(2) == 0 && !target.FirstChild.IsNull ? target.FirstChild : target.NextSibling;
                        target = next.IsNull ? target : next;
                    }

                    if (target.IsNull)
                    {
                        continue;
                    }

                    target.ClassList.Toggle(Pick(r, Classes));
                    DocumentCommit commit = doc.Commit();
                    if (commit.IsEmpty)
                    {
                        continue;
                    }

                    WorkingSnapshot next2 = commit.Snapshot;
                    styles = styles.Restyle(commit).Styles;
                    live = LiveDocumentStyles.Rebase(live, live.ToSnapshot().Restyle(commit), snapshot, next2).Styles;
                    snapshot = next2;
                    hover = default;
                    focus = default;
                    styles = styles.WithContext(styles.Context.WithHover(default).WithFocus(default));
                    live.ApplyState(ElementStateChange.Hover(default));
                    live.ApplyState(ElementStateChange.Focus(default));
                }
                else
                {
                    List<Node> all = Elements(snapshot.Document);
                    Node any = all[r.Next(all.Count)];
                    if (r.Next(2) == 0)
                    {
                        hover = any;
                        styles = styles.WithContext(styles.Context.WithHover(hover));
                        live.ApplyState(ElementStateChange.Hover(hover));
                    }
                    else
                    {
                        focus = any;
                        styles = styles.WithContext(styles.Context.WithFocus(focus));
                        live.ApplyState(ElementStateChange.Focus(focus));
                    }
                }

                string what = $"seed {seed} step {step}";
                Check(r, styles.Document, styles.Context, styles.HasGeneratedContent, styles.GetPseudoStyle, styles.GetStyle, what);
                Check(r, live.Document, live.GetContext(), live.HasGeneratedContent, live.GetPseudoStyle, live.GetStyle, what + " live");
            }
        }
    }
}
