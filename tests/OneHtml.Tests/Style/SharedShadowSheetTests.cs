using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using RecursiveAI.OneHtml.Css;
using RecursiveAI.OneHtml.Dom;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Style;

/// <summary>
/// Shadow trees with equal style sheets share one set of rules. A comment of its own in every sheet keeps them apart and changes nothing
/// else, so a page styled both ways must give the same styles.
/// </summary>
public class SharedShadowSheetTests
{
    private static readonly string[] Rules =
    [
        ":host{color:red}", ":host{color:green !important}", ":host(.a){margin-left:2px}", "div{color:blue}", "div{width:3px !important}",
        "span{color:teal}", ".a{margin-left:4px}", ".a span{width:5px}", "p + p{width:6px}", "div:last-child{margin-left:7px}",
        "::slotted(p){color:olive}", "::slotted(span){width:8px !important}", "x-c::part(q){color:navy}", "x-c::part(q){margin-left:9px !important}",
        ":host, div{order:1}", ":host::part(q){order:2}", ":host(.a) div{order:3}", "@layer one{div{width:1px}} @layer two{div{width:2px}}",
        "@keyframes k{to{opacity:0}} span{animation-name:k}", ":host::before{content:'h'}", "::slotted(p)::before{content:'s'}",
        ":host{--v:1px} div{margin-top:var(--v)}", "div{--v:2px}", "div:has(> span){order:4}",
    ];

    private static readonly string[] Properties = ["color", "margin-left", "margin-top", "width", "order", "animation-name"];

    private sealed class Page
    {
        private int _unique;

        public string Html(int seed, bool unique)
        {
            var random = new Random(seed);
            // A few component kinds, each with its own sheet, used many times and inside one another.
            string[] kinds = [.. Enumerable.Range(0, 3).Select(_ => string.Concat(Enumerable.Range(0, 7).Select(_ => Rules[random.Next(Rules.Length)] + " ")))];
            _unique = 0;
            var html = new StringBuilder("<!DOCTYPE html><style>div{color:black} x-c::part(q){width:11px}</style><body>");
            for (int i = 0; i < 6; i++)
            {
                Component(html, random, kinds, unique, 0);
            }

            return html.ToString();
        }

        private void Component(StringBuilder html, Random random, string[] kinds, bool unique, int depth)
        {
            html.Append(random.Next(2) == 0 ? "<x-c class=a exportparts=q>" : "<x-c exportparts=q>").Append("<template shadowrootmode=open><style>")
                .Append(kinds[random.Next(kinds.Length)]);
            if (unique)
            {
                html.Append("/*").Append(_unique++).Append("*/");
            }

            html.Append("</style><div class=a part=q><span>s</span><slot></slot></div><p part=q>t</p><p>u</p>");
            if (depth < 2 && random.Next(2) == 0)
            {
                Component(html, random, kinds, unique, depth + 1);
            }

            html.Append("</template><p>light</p><span>light</span>");
            if (depth < 2 && random.Next(3) == 0)
            {
                Component(html, random, kinds, unique, depth + 1);
            }

            html.Append("</x-c>");
        }
    }

    private static List<Node> Elements(Document document)
    {
        var all = new List<Node>();
        var stack = new Stack<Node>();
        stack.Push(document.DocumentElement);
        while (stack.Count > 0)
        {
            Node e = stack.Pop();
            all.Add(e);
            foreach (Node child in e.Children.Reverse())
            {
                stack.Push(child);
            }

            if (!e.ShadowRoot.IsNull)
            {
                foreach (Node child in e.ShadowRoot.Children.Reverse())
                {
                    stack.Push(child);
                }
            }
        }

        return all;
    }

    private static List<string> Read(DocumentStyles styles) =>
    [
        .. Elements(styles.Document).Where(e => e.LocalName != "style").Select((e, i) =>
        {
            ComputedStyle style = styles.GetStyle(e);
            string frames = style.GetPropertyValue("animation-name") == "k" ? styles.ResolveKeyframes(style, "k")?.ToString() is null ? "-" : "k" : "";
            return $"{i} {e.LocalName} {string.Join('|', Properties.Select(style.GetPropertyValue))} {styles.GetPseudoStyle(e, PseudoElementKind.Before)?.GetPropertyValue("content")} {frames}";
        }),
    ];

    [Fact]
    public void Shared_sheets_style_as_sheets_of_their_own()
    {
        var page = new Page();
        for (int seed = 0; seed < 300; seed++)
        {
            DocumentStyles shared = DocumentStyles.Create(Document.Parse(page.Html(seed, unique: false)));
            DocumentStyles apart = DocumentStyles.Create(Document.Parse(page.Html(seed, unique: true)));
            Assert.Equal(Read(apart), Read(shared));
        }
    }

    [Fact]
    public void Restyles_of_shared_sheets_equal_a_new_cascade()
    {
        var page = new Page();
        for (int seed = 0; seed < 150; seed++)
        {
            var random = new Random(seed * 31);
            MutableDocument document = MutableDocument.Parse(page.Html(seed, unique: false));
            DocumentStyles styles = DocumentStyles.Create(document.Snapshot().Document);
            styles.ComputeAll();
            for (int step = 0; step < 8; step++)
            {
                var hosts = new List<MutableNode>();
                var stack = new Stack<MutableNode>([document.DocumentElement]);
                while (stack.Count > 0)
                {
                    MutableNode e = stack.Pop();
                    for (MutableNode c = e.FirstChild; !c.IsNull; c = c.NextSibling)
                    {
                        if (c.NodeType == 1)
                        {
                            stack.Push(c);
                        }
                    }

                    if (!e.ShadowRoot.IsNull)
                    {
                        hosts.Add(e);
                        for (MutableNode c = e.ShadowRoot.FirstChild; !c.IsNull; c = c.NextSibling)
                        {
                            if (c.NodeType == 1)
                            {
                                stack.Push(c);
                            }
                        }
                    }
                }

                if (hosts.Count < 2)
                {
                    break;
                }

                MutableNode host = hosts[random.Next(hosts.Count)], other = hosts[random.Next(hosts.Count)];
                MutableNode sheet = host.ShadowRoot.FirstChild;
                switch (random.Next(8))
                {
                    case 0: // takes another component's sheet
                        sheet.SetTextContent(other.ShadowRoot.FirstChild.TextContent);
                        break;
                    case 1: // gets a sheet of its own
                        sheet.SetTextContent(sheet.TextContent + Rules[random.Next(Rules.Length)]);
                        break;
                    case 2: // a component with a known sheet comes
                        MutableNode added = document.CreateElement("x-c");
                        document.Root.QuerySelector("body").AppendChild(added);
                        MutableNode root = added.AttachShadow(new ShadowRootInit(ShadowRootMode.Open));
                        root.SetInnerHtml("<style></style><div part=q><span>s</span></div>");
                        root.FirstChild.SetTextContent(sheet.TextContent);
                        break;
                    case 3: // one goes, perhaps the first of its kind
                        host.Parent.RemoveChild(host);
                        break;
                    case 4: // light children come, to be slotted
                        host.AppendChild(document.CreateElement(random.Next(2) == 0 ? "p" : "span"));
                        break;
                    case 5: // or go
                        if (!host.FirstChild.IsNull)
                        {
                            host.RemoveChild(host.FirstChild);
                        }

                        break;
                    case 6: // a slot comes before the one that was there
                        host.ShadowRoot.InsertBefore(document.CreateElement("slot"), host.ShadowRoot.FirstChild.NextSibling);
                        break;
                    default:
                        host.SetAttribute("class", host.GetAttribute("class") == "a" ? "b" : "a");
                        break;
                }

                DocumentCommit commit = document.Commit();
                if (commit.IsEmpty)
                {
                    continue;
                }

                RestyleResult result = styles.Restyle(commit);
                styles = result.Styles;
                DocumentStyles fresh = DocumentStyles.Create(styles.Document);
                List<string> expected = Read(fresh), actual = Read(styles);
                Assert.True(expected.SequenceEqual(actual), $"seed {seed} step {step}: " + string.Join(" / ", expected.Zip(actual).Where(z => z.First != z.Second).Take(3)));
            }
        }
    }

    // A tree that comes later with a sheet the document has takes its parsed selectors. What a :has() argument matched from inside that tree,
    // where the host is featureless, says nothing about what it matches from the document, where the host is an element like any other.
    [Fact]
    public void A_has_argument_shared_with_a_shadow_tree_sees_the_host_from_the_document()
    {
        // Only a p is matched against :has(), so the hover of the tree's p reaches the host without asking about it first.
        const string Css = "p:has(~ .b){margin-left:1px} p:hover{color:red}";
        MutableDocument document = MutableDocument.Parse("<!DOCTYPE html><style>" + Css + "</style><body><p></p><div class=b></div>");
        WorkingSnapshot first = document.Commit().Snapshot;
        DocumentStyles styles = DocumentStyles.Create(first.Document, null, document.CreateStyleSourceOptions(first));
        styles.ComputeAll();
        document.Root.QuerySelector(".b").AttachShadow(new ShadowRootInit(ShadowRootMode.Open)).SetInnerHtml("<style>" + Css + "</style><p></p>");
        styles = styles.Restyle(document.Commit()).Styles;

        LiveDocumentStyles live = LiveDocumentStyles.Create(styles);
        Node host = styles.Document.Root.QuerySelector(".b"), before = host.PreviousElementSibling;
        live.ApplyState(ElementStateChange.Hover(host.ShadowRoot.LastChild));
        live.ApplyState(ElementStateChange.Hover(before));

        Assert.Equal("1px", live.GetStyle(before).GetPropertyValue("margin-left"));
    }

    private static string Components(int count, Func<int, string> css) =>
        "<!DOCTYPE html>" + string.Concat(Enumerable.Range(0, count).Select(i => "<x-c><template shadowrootmode=open><style>" + css(i) + "</style><p>x</p></template></x-c>"));

    [Fact]
    public void Ten_thousand_components_with_one_sheet_each_are_all_styled()
    {
        DocumentStyles styles = DocumentStyles.Create(Document.Parse(Components(10_000, _ => "p{color:red} :host{display:block}")));

        Assert.Empty(styles.Diagnostics);
        Assert.Equal(10_000, styles.Sheets.Count(s => s.Origin == StyleOrigin.Author));
        Assert.All(Elements(styles.Document).Where(e => e.LocalName == "p"), p => Assert.Equal("red", styles.GetStyle(p).GetPropertyValue("color")));

        // One sheet's rules, whatever the number of trees.
        DocumentStyles one = DocumentStyles.Create(Document.Parse(Components(1, _ => "p{color:red} :host{display:block}")));
        Assert.Equal(one.RuleCount, styles.RuleCount);
    }

    [Fact]
    public void The_sheet_limit_counts_different_sheets()
    {
        var options = new StyleSourceOptions { MaxSheets = 10, IncludeUserAgentSheet = false };
        string html = Components(100, i => "p{width:" + (i % 10) + "px}");
        Assert.Empty(DocumentStyles.Create(Document.Parse(html), null, options).Diagnostics);

        DocumentStyles over = DocumentStyles.Create(Document.Parse(Components(100, i => "p{width:" + (i % 11) + "px}")), null, options);
        Assert.Contains(over.Diagnostics, d => d.Kind == StyleDiagnosticKind.LimitExceeded);

        // The first tree with the eleventh sheet and every later one with it go without; the others keep theirs.
        List<string> widths = [.. Elements(over.Document).Where(e => e.LocalName == "p").Select(p => over.GetStyle(p).GetPropertyValue("width"))];
        Assert.Equal("auto", widths[10]);
        Assert.Equal("0px", widths[11]);
        Assert.Equal(91, widths.Count(w => w != "auto"));
    }

    [Fact]
    public void An_adopted_sheet_shared_by_many_roots_counts_once()
    {
        MutableDocument document = MutableDocument.Parse("<!DOCTYPE html><body>");
        var sheet = ConstructedStyleSheet.Create("p{color:red}");
        for (int i = 0; i < 50; i++)
        {
            MutableNode host = document.CreateElement("div");
            document.Root.QuerySelector("body").AppendChild(host);
            MutableNode root = host.AttachShadow(new ShadowRootInit(ShadowRootMode.Open));
            root.SetInnerHtml("<p>x</p>");
            root.AdoptedStyleSheets = [sheet];
        }

        document.Commit();
        WorkingSnapshot snapshot = document.Snapshot();
        DocumentStyles styles = DocumentStyles.Create(snapshot.Document, null, snapshot.Source.CreateStyleSourceOptions(snapshot, new StyleSourceOptions { MaxSheets = 1, IncludeUserAgentSheet = false }));

        Assert.Empty(styles.Diagnostics);
        Assert.Equal(1, styles.RuleCount);
        Assert.All(Elements(styles.Document).Where(e => e.LocalName == "p"), p => Assert.Equal("red", styles.GetStyle(p).GetPropertyValue("color")));
    }
}
