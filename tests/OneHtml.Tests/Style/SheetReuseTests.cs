using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text;
using RecursiveAI.OneHtml.Css;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Style;

/// <summary>A gather that follows an earlier one reuses the sheets that did not change, and ends where a fresh gather does.</summary>
public class SheetReuseTests
{
    private static readonly string[] Urls = ["a.css", "b.css", "c.css", "d.css", "e.css"];

    private static readonly string[] Properties = ["color", "width", "height", "margin-top", "margin-left", "margin-right", "margin-bottom", "outline-width"];

    private static readonly string[] Snippets =
    [
        "p{color:rgb(1,0,0)}", ".x{color:rgb(2,0,0)}", "div > p{color:rgb(3,0,0)}", "@layer low{.x{width:1px}}", "@layer high{.x{width:2px}}",
        "@layer high, low;", "@media (min-width:500px){p{height:3px}}", "@media print{p{height:4px}}", ".y{color:red;& p{width:5px}; height:6px}",
        ".z{& .x{height:7px}}", "q..bad{color:red}", ".y{,& p{color:red}}", "p:unknown-thing{color:red}", "p::before{content:'b'}", ".x::before{content:'x';color:red}", "p.x::before{color:blue}",
        ":first-child{font-size:1.5em}", "div{font-size:1.5em}", "p{font-size:120%;letter-spacing:.1em}", "a{font-weight:bolder}", "body{font-weight:bolder;color:rgb(5,0,0)}",
        ".x{color:inherit}", "p{color:rgb(5,0,0)}", ".y{line-height:1.5em;text-indent:inherit}", "a{margin-top:inherit}",
        "@namespace s url(http://www.w3.org/2000/svg); s|a{color:rgb(4,0,0)}", "@supports selector(p > a){#i{margin-top:8px}}",
        ":root{--t:9px} p{margin-left:var(--t)}", ".empty{}", "@keyframes k{from{width:0}}", "p:has(.x){outline-width:2px;outline-style:solid}",
    ];

    private static readonly string[] Resolved = ["font-size", "font-weight", "color", "line-height", "letter-spacing", "text-indent", "margin-top"];

    private static string Css(Random random, bool imports)
    {
        var css = new StringBuilder();
        if (imports && random.Next(3) == 0)
        {
            css.Append("@import '").Append(Urls[3 + random.Next(2)]).Append('\'').Append(random.Next(2) == 0 ? " layer(low)" : string.Empty).Append(';');
        }

        for (int i = random.Next(5); i >= 0; i--)
        {
            css.Append(Snippets[random.Next(Snippets.Length)]);
        }

        return css.ToString();
    }

    [Theory]
    [InlineData(5, 1)]
    [InlineData(6, 4)]
    [InlineData(7, 4)]
    public void Restyles_after_random_sheet_changes_equal_a_fresh_computation(int seed, int changesPerCommit)
    {
        var random = new Random(seed);
        var files = new Dictionary<string, (byte[] Bytes, bool AsText)>(StringComparer.Ordinal);
        foreach (string url in Urls)
        {
            files[url] = (Encoding.UTF8.GetBytes(Css(random, url[0] < 'd')), random.Next(2) == 0);
        }

        var source = new StyleSourceOptions
        {
            BaseUrl = "https://example.test/",
            Resolver = url => files.TryGetValue(url["https://example.test/".Length..], out (byte[] Bytes, bool AsText) f)
                ? f.AsText ? new StylesheetResource(Encoding.UTF8.GetString(f.Bytes)) : new StylesheetResource(f.Bytes)
                : null,
            DocumentAdoptedStyleSheets = [ConstructedStyleSheet.Create(".x{margin-right:3px} q..bad{color:red}")],
        };

        MutableDocument d = MutableDocument.Parse(
            "<!doctype html><head><link rel=stylesheet href=a.css><style>.y{margin-bottom:2px}</style></head><body><div class='x y'><p id=i class=z>a<a class=x>b</a></p></div>"
            + "<div id=host><template shadowrootmode=open><link rel=stylesheet href=b.css><style>p{margin-top:1px}</style><p class=x><a>s</a></p></template></div></body>");
        WorkingSnapshot from = d.Commit().Snapshot;
        DocumentStyles styles = DocumentStyles.Create(from.Document, null, d.CreateStyleSourceOptions(from, source));
        styles.ComputeAll();
        MutableNode head = d.DocumentElement.FirstChild;
        var added = new List<MutableNode> { head.FirstChild, head.LastChild };
        var seen = State(styles);
        var seenBefore = Before(styles);
        for (int step = 0; step < 300; step++)
        {
            for (int change = changesPerCommit == 1 ? 0 : random.Next(changesPerCommit); change >= 0; change--)
            {
                Change();
            }

            DocumentCommit commit = d.Commit();
            if (commit.Changes.IsEmpty)
            {
                continue;
            }

            Check(commit);
        }

        void Change()
        {
            MutableNode target = added.Count > 0 ? added[random.Next(added.Count)] : default;
            switch (random.Next(changesPerCommit == 1 ? 7 : 11))
            {
                case 0 when added.Count < 6:
                    MutableNode link = d.CreateElement("link");
                    link.SetAttribute("rel", "stylesheet");
                    link.SetAttribute("href", Urls[random.Next(Urls.Length)]);
                    head.AppendChild(link);
                    added.Add(link);
                    break;
                case 1 when added.Count < 6:
                    MutableNode style = d.CreateElement("style");
                    style.AppendChild(d.CreateTextNode(Css(random, true)));
                    head.AppendChild(style);
                    added.Add(style);
                    break;
                case 2 when added.Count > 0:
                    added.Remove(target);
                    target.Remove();
                    break;
                case 3 when added.Count > 0:
                    if (target.HasAttribute("media"))
                    {
                        target.RemoveAttribute("media");
                    }
                    else
                    {
                        target.SetAttribute("media", random.Next(2) == 0 ? "print" : "(min-width:100px)");
                    }

                    break;
                case 4 when added.Count > 0 && target.LocalName == "link":
                    if (target.HasAttribute("disabled"))
                    {
                        target.RemoveAttribute("disabled");
                    }
                    else
                    {
                        target.SetAttribute("disabled", string.Empty);
                    }

                    break;
                // A sheet element moves: the order of its rules changes.
                case 7 when added.Count > 0:
                    head.InsertBefore(target, random.Next(2) == 0 ? head.FirstChild : added[random.Next(added.Count)]);
                    break;
                case 8 when added.Count < 6:
                    MutableNode early = d.CreateElement("style");
                    early.AppendChild(d.CreateTextNode(Css(random, true)));
                    head.InsertBefore(early, head.FirstChild);
                    added.Add(early);
                    break;
                case 9:
                    MutableNode root = d.DocumentElement.LastChild.LastChild.ShadowRoot;
                    var adopted = new List<ConstructedStyleSheet>(root.AdoptedStyleSheets);
                    if (adopted.Count > 2 || (adopted.Count > 0 && random.Next(3) == 0))
                    {
                        adopted.RemoveAt(random.Next(adopted.Count));
                    }
                    else
                    {
                        adopted.Insert(random.Next(adopted.Count + 1), ConstructedStyleSheet.Create(Css(random, false)));
                    }

                    root.AdoptedStyleSheets = adopted;
                    break;
                case 10:
                    MutableNode shadow = d.DocumentElement.LastChild.LastChild.ShadowRoot;
                    MutableNode inner = shadow.FirstChild.NextSibling;
                    if (inner.LocalName == "style" && random.Next(3) == 0)
                    {
                        inner.FirstChild.Remove();
                        inner.AppendChild(d.CreateTextNode(Css(random, true)));
                    }
                    else
                    {
                        MutableNode own = d.CreateElement("style");
                        own.AppendChild(d.CreateTextNode(Css(random, true)));
                        shadow.InsertBefore(own, random.Next(2) == 0 ? shadow.FirstChild : shadow.LastChild);
                    }

                    break;
                default:
                    // The resolver's answer changes, sometimes in the very array an earlier gather was given; a new sheet makes the gather happen.
                    string url = Urls[random.Next(Urls.Length)];
                    byte[] bytes = files[url].Bytes;
                    if (bytes.Length > 0 && random.Next(2) == 0)
                    {
                        bytes[random.Next(bytes.Length)] = (byte)"x{}; ."[random.Next(6)];
                    }
                    else
                    {
                        files[url] = (Encoding.UTF8.GetBytes(Css(random, url[0] < 'd')), random.Next(2) == 0);
                    }

                    MutableNode touch = d.CreateElement("style");
                    head.AppendChild(touch);
                    added.Add(touch);
                    break;
            }
        }

        void Check(DocumentCommit commit)
        {
            RestyleResult result = styles.Restyle(commit);
            styles = result.Styles;
            DocumentStyles fresh = DocumentStyles.Create(commit.Snapshot.Document, null, d.CreateStyleSourceOptions(commit.Snapshot, source));
            Dictionary<MutableNode, string> now = State(fresh);
            Assert.Equal(now, State(styles));
            Assert.Equal(fresh.Diagnostics.Select(x => x.ToString()), styles.Diagnostics.Select(x => x.ToString()));
            Assert.Equal(fresh.Sheets.Select(x => x.Url + "|" + x.Sheet.Text), styles.Sheets.Select(x => x.Url + "|" + x.Sheet.Text));
            if (!result.FullRecompute)
            {
                var listed = result.RestyledElements.ToHashSet();
                foreach ((MutableNode element, string value) in now)
                {
                    if (seen.TryGetValue(element, out string? before) && before != value)
                    {
                        Assert.Contains(commit.Snapshot.ToNode(element).Index, listed);
                    }
                }
            }

            Dictionary<MutableNode, string> nowBefore = Before(fresh);
            Assert.Equal(nowBefore, Before(styles));
            if (!result.FullRecompute)
            {
                var listed = result.PseudoElementsMayDiffer!.ToHashSet();
                foreach ((MutableNode element, string value) in nowBefore)
                {
                    if (seenBefore.TryGetValue(element, out string? before) && before != value)
                    {
                        Assert.Contains(commit.Snapshot.ToNode(element).Index, listed);
                    }
                }
            }

            seen = now;
            seenBefore = nowBefore;
        }

        Dictionary<MutableNode, string> Before(DocumentStyles s)
        {
            WorkingSnapshot snapshot = d.Snapshot();
            return State(s).Keys.ToDictionary(n => n, n => s.GetPseudoStyle(snapshot.ToNode(n), PseudoElementKind.Before) is { } style
                ? style.GetPropertyValue("content") + ';' + style.GetPropertyValue("color") : string.Empty);
        }

        Dictionary<MutableNode, string> State(DocumentStyles s)
        {
            WorkingSnapshot snapshot = d.Snapshot();
            var values = new Dictionary<MutableNode, string>();
            var stack = new Stack<MutableNode>();
            stack.Push(d.DocumentElement);
            while (stack.Count > 0)
            {
                MutableNode n = stack.Pop();
                for (MutableNode c = n.FirstChild; !c.IsNull; c = c.NextSibling)
                {
                    if (c.Kind == NodeKind.Element)
                    {
                        stack.Push(c);
                    }
                }

                if (!n.ShadowRoot.IsNull)
                {
                    for (MutableNode c = n.ShadowRoot.FirstChild; !c.IsNull; c = c.NextSibling)
                    {
                        if (c.Kind == NodeKind.Element)
                        {
                            stack.Push(c);
                        }
                    }
                }

                ComputedStyle style = s.GetStyle(snapshot.ToNode(n));
                values[n] = string.Join(';', Properties.Select(style.GetPropertyValue)) + ";" + string.Join(';', Resolved.Select(p => style.GetComputedValue(p) + "/" + style.GetSpecified(p)));
            }

            return values;
        }
    }

    private const string Linked = "<!doctype html><link rel=stylesheet href=a.css><p class=x>t</p>";

    private static RuleDatabase Gather(Document document, StyleSourceOptions options, RuleDatabase? earlier = null)
    {
        var gatherer = new RuleGatherer(document, StyleContext.Default, options, TestContext.Current.CancellationToken);
        return (earlier is null ? gatherer : gatherer.Follow(earlier, null)).Build();
    }

    private static StyleRule Last(RuleDatabase db) => db.Rules[^1];

    [Fact]
    public void Unchanged_content_keeps_the_sheet_its_selectors_and_declarations_and_changed_content_does_not()
    {
        byte[] bytes = Encoding.UTF8.GetBytes(".x{color:red}");
        var options = new StyleSourceOptions { BaseUrl = "https://example.test/", Resolver = _ => new StylesheetResource((byte[])bytes.Clone()) };
        Document document = Document.Parse(Linked);
        RuleDatabase first = Gather(document, options);
        RuleDatabase second = Gather(document, options, first);
        Assert.Same(Last(first).Sheet, Last(second).Sheet);
        Assert.Same(Last(first).Selectors, Last(second).Selectors);
        Assert.Same(Last(first).DeclNodes, Last(second).DeclNodes);

        bytes = Encoding.UTF8.GetBytes(".x{color:tan}");
        RuleDatabase third = Gather(document, options, second);
        Assert.NotSame(Last(second).Sheet, Last(third).Sheet);
        Assert.Equal(".x{color:tan}", Last(third).Sheet!.Text);

        var limited = new StyleSourceOptions { BaseUrl = options.BaseUrl, Resolver = options.Resolver, ParseOptions = new CssParseOptions { MaxNestingDepth = 7 } };
        Assert.NotSame(Last(third).Sheet, Last(Gather(document, limited, third)).Sheet);
    }

    [Fact]
    public void A_write_to_the_callers_byte_array_is_seen()
    {
        byte[] bytes = Encoding.UTF8.GetBytes(".x{color:red}");
        var options = new StyleSourceOptions { BaseUrl = "https://example.test/", Resolver = _ => new StylesheetResource(bytes) };
        Document document = Document.Parse(Linked);
        RuleDatabase first = Gather(document, options);
        "tan"u8.CopyTo(bytes.AsSpan(9));
        Assert.Equal(".x{color:tan}", Last(Gather(document, options, first)).Sheet!.Text);
    }

    [Fact]
    public void A_sheet_no_longer_used_and_the_earlier_database_are_not_kept()
    {
        var options = new StyleSourceOptions { BaseUrl = "https://example.test/", Resolver = url => new StylesheetResource(url.EndsWith("a.css", StringComparison.Ordinal) ? ".x{color:red} q..bad{} .y{}" : "p{color:red}") };
        (RuleDatabase second, WeakReference database, WeakReference sheet) = Replace(options);
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
        Assert.False(database.IsAlive);
        Assert.False(sheet.IsAlive);
        Assert.Single(second.ParsedResources);
        GC.KeepAlive(second);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static (RuleDatabase, WeakReference, WeakReference) Replace(StyleSourceOptions options)
    {
        RuleDatabase first = Gather(Document.Parse(Linked), options);
        RuleDatabase second = Gather(Document.Parse(Linked.Replace("a.css", "b.css", StringComparison.Ordinal)), options, first);
        return (second, new WeakReference(first), new WeakReference(Last(first).Sheet));
    }

    [Fact]
    public void Gathering_again_after_a_small_style_is_added_does_not_parse_the_large_sheets_again()
    {
        var css = new StringBuilder();
        for (int i = 0; i < 20000; i++)
        {
            css.Append(".component-").Append(i).Append(" > .label:hover, .theme-").Append(i % 7).Append(" .component-").Append(i)
                .Append("{color:var(--fg-").Append(i % 40).Append(");margin:0 4px;padding-inline:8px;border:1px solid transparent}\n");
        }

        string sheet = css.ToString();
        var options = new StyleSourceOptions { BaseUrl = "https://example.test/", Resolver = _ => new StylesheetResource(Encoding.UTF8.GetBytes(sheet)) };
        RuleDatabase first = Gather(Document.Parse(Linked), options);
        Document changed = Document.Parse(Linked + "<style>p{color:blue}</style>");

        long start = GC.GetAllocatedBytesForCurrentThread();
        Gather(changed, options);
        long fresh = GC.GetAllocatedBytesForCurrentThread() - start;
        start = GC.GetAllocatedBytesForCurrentThread();
        Gather(changed, options, first);
        long following = GC.GetAllocatedBytesForCurrentThread() - start;

        // What is left grows with the number of rules (their records and indexes), not with the text: the resolver's copy aside, under 1,600 bytes each.
        long resolver = Encoding.UTF8.GetByteCount(sheet);
        TestContext.Current.TestOutputHelper!.WriteLine($"sheet {sheet.Length} chars; fresh gather {fresh} B; following gather {following} B");
        Assert.True(following - resolver < 1600L * 20000 && following * 4 < fresh, $"fresh {fresh}, following {following}");
    }
}
