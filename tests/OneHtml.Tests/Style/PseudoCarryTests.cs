using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text;
using RecursiveAI.OneHtml.Css;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Style;

/// <summary>
/// A view made by <c>Restyle</c> or <c>WithContext</c>, and live styles made by <c>Rebase</c>, start with the pseudo-element styles that cannot
/// have changed. Random chains of changes must read, for every element and pseudo-element, what a fresh document reads.
/// </summary>
public class PseudoCarryTests
{
    private static readonly string[] Classes = ["a", "b", "c", "d"];
    private static readonly string[] Ancestors = ["", "", "", ".c ", ".d > ", ".a + ", ".a ~ ", ":hover ", ".b:hover ", ":focus-within > ", "div:has(.a) ", ":lang(fr) ", ":has(> :checked) ", "[data-k] "];
    private static readonly string[] Subjects = [":is(.a:hover, .b:focus, .c .d)", ".a:where(:hover, [data-k])", ":is(div, li):checked", ".a", ".b", "div", "li", "p", "input", "span", "[data-k]", "#x", ".c.d"];
    private static readonly string[] Suffixes = ["", "", "", "", ":hover", ":focus", ":focus-visible", ":checked", ":nth-child(2)", ":empty", ":disabled", ":active"];
    private static readonly string[] Pseudos = ["::before", "::before", "::after", "::after", "::marker", "::first-line", "::first-letter", "::placeholder", "::selection", "::backdrop", "::before::marker", "::file-selector-button"];

    private static readonly string[] Declarations =
    [
        "content:'x'", "content:'y'", "content:attr(data-k)", "font-size:2em", "font-size:calc(1em + 2px)", "font-size:10cqw", "font-size:2vw", "color:rgb(1,2,3)", "color:var(--v, green)",
        "color:light-dark(red, blue)", "width:env(safe-area-inset-top, 3px)", "width:calc(2em + 1rem)", "margin-left:var(--w, 1px)", "display:list-item",
    ];

    private static readonly string[] Computed = ["font-size", "color", "width", "content", "margin-left"];
    private static readonly PseudoElementKind[] Kinds = Enum.GetValues<PseudoElementKind>();

    private static string Pick(Random r, string[] from) => from[r.Next(from.Length)];

    private static string Sheet(Random r)
    {
        var css = new StringBuilder(".c{font-size:20px}.d{--v:navy;--w:3px}.b:hover{font-size:30px}:focus{color:maroon}.q{container-type:inline-size}@media (min-width:900px){.a{--w:9px}}");
        for (int i = 0; i < 30; i++)
        {
            string pseudo = Pick(r, Pseudos);
            string rule = Pick(r, Ancestors) + Pick(r, Subjects) + Pick(r, Suffixes) + pseudo + "{" + Pick(r, Declarations) + ";" + Pick(r, Declarations) + ";content:'r'}";
            css.Append(r.Next(8) == 0 ? "@container (min-width: 200px){" + rule + "}" : rule);
        }

        return css.ToString();
    }

    private static void Markup(Random r, StringBuilder into, int depth, bool shadow)
    {
        string tag = depth < 2 ? Pick(r, ["div", "ul", "div", "div"]) : Pick(r, ["li", "span", "p", "input"]);
        into.Append('<').Append(tag);
        if (r.Next(3) != 0)
        {
            into.Append(" class=\"").Append(Pick(r, Classes)).Append(r.Next(3) == 0 ? " " + Pick(r, Classes) : "").Append(depth == 1 && r.Next(2) == 0 ? " q" : "").Append('"');
        }

        if (r.Next(5) == 0)
        {
            into.Append(" data-k=").Append(r.Next(2));
        }

        if (r.Next(12) == 0)
        {
            into.Append(" id=x");
        }

        if (tag == "input")
        {
            into.Append(' ').Append(Pick(r, ["type=checkbox", "placeholder=p", "type=file", "type=range"])).Append('>');
            return;
        }

        into.Append('>');
        if (shadow && tag == "div" && r.Next(3) == 0)
        {
            into.Append("<template shadowrootmode=open><style>::slotted(.b)::before{content:'s';font-size:2em} ::slotted(*)::after{content:attr(data-k)} :host(:hover)::after{content:'h'} " +
                "span::before{content:'sh';font-size:3em} :host(.c)::before{content:'c'} .a:hover::after{content:'i'}</style><span part=p class=a></span><slot></slot></template>");
        }

        if (depth < 3)
        {
            for (int i = r.Next(4); i > 0; i--)
            {
                Markup(r, into, depth + 1, shadow);
            }
        }
        else
        {
            into.Append(r.Next(2) == 0 ? "t" : "");
        }

        into.Append("</").Append(tag).Append('>');
    }

    private static MutableDocument Page(Random r, bool shadow)
    {
        var body = new StringBuilder();
        for (int i = 0; i < 5; i++)
        {
            Markup(r, body, 0, shadow);
        }

        string part = shadow ? ":host(:hover)::before{content:'n'} :host(:popover-open), :host(:focus)::after{content:'n'} ::part(p)::after{content:attr(data-k);font-size:2em} div::part(p):hover::before{content:'ph'}" : "";
        return MutableDocument.Parse("<!DOCTYPE html><html><head><style>" + Sheet(r) + part + "</style></head><body>" + body + "</body></html>");
    }

    private static List<Node> Elements(Document doc) => Enumerable.Range(0, doc.NodeCount).Select(doc.GetNode).Where(n => n.IsElement).ToList();

    private static List<MutableNode> Body(MutableDocument doc)
    {
        var into = new List<MutableNode>();
        var stack = new Stack<MutableNode>();
        stack.Push(doc.DocumentElement.LastChild);
        while (stack.Count > 0)
        {
            MutableNode n = stack.Pop();
            into.Add(n);
            for (MutableNode c = n.LastChild; !c.IsNull; c = c.PreviousSibling)
            {
                if (c.Kind == NodeKind.Element)
                {
                    stack.Push(c);
                }
            }
        }

        return into;
    }

    private static string Mutate(Random r, MutableDocument doc)
    {
        List<MutableNode> all = Body(doc);
        MutableNode n = all[r.Next(all.Count)];
        switch (r.Next(9))
        {
            case 0 or 1 or 2:
                string c = Pick(r, Classes);
                n.ClassList.Toggle(c);
                return "class " + c;
            case 3:
                string name = Pick(r, ["data-k", "id", "lang", "disabled", "checked", "title"]);
                if (n.HasAttribute(name) && r.Next(2) == 0)
                {
                    n.RemoveAttribute(name);
                }
                else
                {
                    n.SetAttribute(name, name == "lang" ? "fr" : name == "id" ? "x" : r.Next(3).ToString());
                }

                return "attribute " + name;
            case 4:
                n.SetAttribute("style", Pick(r, ["font-size:8px", "font-size:40px", "--v:teal", "container-type:inline-size", "color:olive", ""]));
                return "style";
            case 5:
                if (all.Count > 3 && n != all[0])
                {
                    n.Parent.RemoveChild(n);
                }

                return "remove";
            case 6:
                MutableNode to = all[r.Next(all.Count)];
                if (n != all[0] && to.LocalName != "input" && !Contains(n, to))
                {
                    to.InsertBefore(n, r.Next(2) == 0 ? to.FirstChild : default);
                }

                return "move";
            default:
                if (n.LocalName != "input")
                {
                    MutableNode child = doc.CreateElement(Pick(r, ["li", "span", "div"]));
                    child.SetAttribute("class", Pick(r, Classes));
                    n.InsertBefore(child, r.Next(2) == 0 ? n.FirstChild : default);
                }

                return "insert";
        }
    }

    private static bool Contains(MutableNode ancestor, MutableNode n)
    {
        for (; !n.IsNull; n = n.Parent)
        {
            if (n == ancestor)
            {
                return true;
            }
        }

        return false;
    }

    private static (StyleContext Context, string What) Change(Random r, StyleContext context, Document doc)
    {
        List<Node> all = Elements(doc);
        Node any = all[r.Next(all.Count)];
        List<Node> controls = all.Where(e => e.LocalName == "input").ToList();
        switch (r.Next(10))
        {
            case 0:
                return (context.WithHover(r.Next(4) == 0 ? default : any), "hover");
            case 1:
                return (context.WithFocus(r.Next(4) == 0 ? default : any, r.Next(2) == 0 ? FocusSource.Keyboard : FocusSource.PointingDevice), "focus");
            case 2:
                return (context with { Active = any }, "active");
            case 3 when controls.Count > 0:
                return (context.WithFormState(context.FormState.WithChecked(controls[r.Next(controls.Count)], r.Next(2) == 0)), "checked");
            case 4:
                var sizes = new List<KeyValuePair<Node, ContainerSize>>();
                foreach (Node e in all)
                {
                    if (r.Next(2) == 0)
                    {
                        sizes.Add(new(e, new ContainerSize(100 + (100 * r.Next(4)), 100)));
                    }
                }

                return (context.WithContainerSizes(ContainerSizes.Create(sizes)), "sizes");
            case 5:
                return (context.WithEnvironmentVariable("safe-area-inset-top", r.Next(20) + "px"), "env");
            case 6 when r.Next(2) == 0:
                return (context.WithMedia(context.Media with { Width = 600 + (200 * r.Next(4)) }), "viewport");
            case 6:
                return (context.WithMedia(context.Media with { ColorScheme = r.Next(2) == 0 ? PrefersColorScheme.Dark : PrefersColorScheme.Light }), "scheme");
            default:
                return (context, "same");
        }
    }

    // Reads a random part of the elements, so that later views start with some boxes known and others not.
    private static void Check(Random r, Document doc, Func<Node, PseudoElementKind, ComputedStyle?> mine, DocumentStyles fresh, string what)
    {
        foreach (Node e in Elements(doc))
        {
            if (r.Next(4) == 0)
            {
                continue;
            }

            foreach (PseudoElementKind kind in Kinds)
            {
                ComputedStyle? a = mine(e, kind);
                ComputedStyle? b = fresh.GetPseudoStyle(e, kind);
                string? diff = a is null || b is null ? (a is null && b is null ? null : a is null ? "missing" : "extra")
                    : a.FirstDifference(b) ?? Computed.FirstOrDefault(p => a.GetComputedValue(p) != b.GetComputedValue(p));
                if (diff is not null)
                {
                    Assert.Fail($"{what}: <{e.LocalName} class='{e.GetAttribute("class")}'> #{e.Index} {kind}: {diff} "
                        + (a is null || b is null ? "" : $"'{a.GetComputedValue(diff)}' for '{b.GetComputedValue(diff)}'"));
                }
            }
        }
    }

    [Theory]
    [InlineData(0, false)]
    [InlineData(1, false)]
    [InlineData(2, false)]
    [InlineData(3, false)]
    [InlineData(4, true)]
    [InlineData(5, true)]
    public void Views_after_random_changes_read_what_a_fresh_document_reads(int block, bool shadow)
    {
        for (int seed = block * 25; seed < (block + 1) * 25; seed++)
        {
            var r = new Random(seed);
            MutableDocument doc = Page(r, shadow);
            WorkingSnapshot snapshot = doc.Snapshot();
            DocumentStyles styles = DocumentStyles.Create(snapshot.Document);
            var log = new List<string>();
            for (int step = 0; step < 16; step++)
            {
                if (r.Next(3) == 0)
                {
                    for (int i = r.Next(3); i >= 0; i--)
                    {
                        log.Add(Mutate(r, doc));
                    }

                    if (r.Next(8) == 0)
                    {
                        doc.DocumentElement.FirstChild.FirstChild.SetTextContent(Sheet(r));
                        log.Add("sheet");
                    }

                    DocumentCommit commit = doc.Commit();
                    if (commit.IsEmpty)
                    {
                        continue;
                    }

                    styles = styles.Restyle(commit).Styles;
                }
                else
                {
                    (StyleContext context, string what) = Change(r, styles.Context, styles.Document);
                    log.Add(what);
                    styles = styles.WithContext(context);
                }

                Check(r, styles.Document, styles.GetPseudoStyle, DocumentStyles.Create(styles.Document, styles.Context), $"seed {seed} step {step} [{string.Join("; ", log)}]");
            }
        }
    }

    [Theory]
    [InlineData(0, false)]
    [InlineData(1, false)]
    [InlineData(2, true)]
    public void Live_styles_after_random_changes_read_what_a_fresh_document_reads(int block, bool shadow)
    {
        for (int seed = block * 25; seed < (block + 1) * 25; seed++)
        {
            var r = new Random(1000 + seed);
            MutableDocument doc = Page(r, shadow);
            WorkingSnapshot snapshot = doc.Snapshot();
            DocumentStyles first = DocumentStyles.Create(snapshot.Document);
            Check(r, snapshot.Document, first.GetPseudoStyle, first, "first");
            LiveDocumentStyles live = LiveDocumentStyles.Create(first);
            var log = new List<string>();
            for (int step = 0; step < 16; step++)
            {
                List<Node> all = Elements(live.Document);
                Node any = all[r.Next(all.Count)];
                int op = r.Next(6);
                if (op == 0)
                {
                    log.Add(Mutate(r, doc));
                    DocumentCommit commit = doc.Commit();
                    if (commit.IsEmpty)
                    {
                        continue;
                    }

                    WorkingSnapshot next = commit.Snapshot;
                    RestyleResult result = live.ToSnapshot().Restyle(commit);
                    live = LiveDocumentStyles.Rebase(live, result, snapshot, next).Styles;
                    snapshot = next;
                }
                else if (op == 1)
                {
                    log.Add("env");
                    live.ApplyEnvironment(live.GetContext().Environment.With("safe-area-inset-top", r.Next(20) + "px"));
                }
                else
                {
                    log.Add(op == 2 ? "focus" : op == 3 ? "hover" : "read");
                    if (op == 2)
                    {
                        live.ApplyState(ElementStateChange.Focus(r.Next(3) == 0 ? default : any));
                    }
                    else if (op == 3)
                    {
                        live.ApplyState(ElementStateChange.Hover(r.Next(3) == 0 ? default : any));
                    }
                }

                Check(r, live.Document, live.GetPseudoStyle, DocumentStyles.Create(live.Document, live.GetContext()), $"seed {seed} step {step} [{string.Join("; ", log)}]");
            }
        }
    }

    private const string Page1 = "<!DOCTYPE html><style>p::before{content:'x';font-size:2em} .h:hover::after{content:'h'} .on{color:red}</style><div><p>a</p><p>b</p><p class=h>c</p></div><div id=d></div>";

    [Fact]
    public void Boxes_of_untouched_elements_carry_over_and_those_that_state_reaches_do_not()
    {
        MutableDocument doc = MutableDocument.Parse(Page1);
        DocumentStyles styles = DocumentStyles.Create(doc.Snapshot().Document);
        foreach (Node e in Elements(styles.Document))
        {
            _ = styles.GetPseudoStyle(e, PseudoElementKind.Before);
            _ = styles.GetPseudoStyle(e, PseudoElementKind.After);
        }

        int p = styles.Document.Root.QuerySelector("p").Index;
        long plain = PseudoNames.Key(p, PseudoElementKind.Before);
        long hovered = PseudoNames.Key(styles.Document.Root.QuerySelector(".h").Index, PseudoElementKind.After);
        Assert.Contains(styles.CarriedPseudoStyles.Present, x => x.Key == plain);
        Assert.False(styles.CarriedPseudoStyles.TryGetValue(hovered, out _));

        DocumentStyles focused = styles.WithContext(styles.Context.WithFocus(styles.Document.GetElementById("d")));
        Assert.Contains(focused.CarriedPseudoStyles.Present, x => x.Key == plain);

        doc.GetElementById("d").SetAttribute("class", "on");
        DocumentCommit commit = doc.Commit();
        _ = commit.Snapshot;
        DocumentStyles restyled = styles.Restyle(commit).Styles;
        Assert.Contains(restyled.CarriedPseudoStyles.Present, x => x.Key == plain);
        Assert.True(restyled.CarriedPseudoStyles.TryGetValue(PseudoNames.Key(p, PseudoElementKind.After), out ComputedStyle? none));
        Assert.Null(none);

        // Another viewport can change what any rule or length means, so nothing is taken over.
        DocumentStyles resized = styles.WithContext(styles.Context.WithMedia(styles.Context.Media with { Width = 300 }));
        Assert.Empty(resized.CarriedPseudoStyles.Present);
    }

    // A shadow tree's rules are not among the document's candidates for the element, so nothing about such an element is taken over.
    [Theory]
    [InlineData("<style>:host(:hover)::after{content:'h'}</style><slot></slot>", "#h")]
    [InlineData("<style>::slotted(:hover)::after{content:'h'}</style><slot></slot>", "#c")]
    [InlineData("<style>i:hover::after{content:'h'}</style><i id=i>x</i>", "#i")]
    public void Boxes_that_shadow_rules_reach_follow_the_state(string tree, string selector)
    {
        Document doc = Document.Parse("<!DOCTYPE html><style>p::before{content:'x'}</style><div id=h><template shadowrootmode=open>" + tree + "</template><p id=c>a</p></div>");
        DocumentStyles styles = DocumentStyles.Create(doc);
        Node e = Elements(doc).Single(n => "#" + n.GetAttribute("id") == selector);
        Assert.Null(styles.GetPseudoStyle(e, PseudoElementKind.After));
        DocumentStyles hovered = styles.WithContext(styles.Context.WithHover(e));
        Assert.NotNull(hovered.GetPseudoStyle(e, PseudoElementKind.After));
        Assert.Null(hovered.WithContext(styles.Context).GetPseudoStyle(e, PseudoElementKind.After));
    }

    [Theory]
    [InlineData(":host(.on) i::after{content:'h'}")]
    [InlineData(":host(.on) i::after{content:'h'} :host(.on) i{}")]
    [InlineData(":host-context(.on) i::after{content:'h'}")]
    public void A_change_to_the_host_reaches_the_boxes_its_shadow_rules_style(string css)
    {
        MutableDocument doc = MutableDocument.Parse("<!DOCTYPE html><style>p::before{content:'x'}</style><div id=h><template shadowrootmode=open><style>" + css + "</style><i id=i>x</i></template></div>");
        DocumentStyles styles = DocumentStyles.Create(doc.Snapshot().Document);
        Node Italic(Document d) => Elements(d).Single(n => n.LocalName == "i");
        Assert.Null(styles.GetPseudoStyle(Italic(styles.Document), PseudoElementKind.After));

        doc.GetElementById("h").SetAttribute("class", "on");
        DocumentCommit commit = doc.Commit();
        _ = commit.Snapshot;
        DocumentStyles restyled = styles.Restyle(commit).Styles;
        Assert.NotNull(restyled.GetPseudoStyle(Italic(restyled.Document), PseudoElementKind.After));
    }

    [Fact]
    public void Carried_boxes_do_not_keep_earlier_views_alive()
    {
        MutableDocument doc = MutableDocument.Parse(Page1);
        (DocumentStyles styles, WeakReference first) = Chain(doc);
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
        Assert.False(first.IsAlive);
        Assert.NotEmpty(styles.CarriedPseudoStyles.Present);
    }

    // Not inlined, so that nothing in the caller's frame holds the first view.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static (DocumentStyles Styles, WeakReference First) Chain(MutableDocument doc)
    {
        DocumentStyles first = DocumentStyles.Create(doc.Snapshot().Document);
        _ = first.GetPseudoStyle(first.Document.Root.QuerySelector("p"), PseudoElementKind.Before);
        DocumentStyles styles = first.WithContext(first.Context.WithHover(first.Document.Root.QuerySelector(".h")));
        for (int i = 0; i < 3; i++)
        {
            doc.GetElementById("d").SetAttribute("data-i", i.ToString());
            DocumentCommit commit = doc.Commit();
            _ = commit.Snapshot;
            styles = styles.Restyle(commit).Styles;
        }

        return (styles, new WeakReference(first));
    }
}
