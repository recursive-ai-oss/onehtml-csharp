using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading;
using RecursiveAI.OneHtml.Css;
using RecursiveAI.OneHtml.Selectors;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Style;

/// <summary>
/// Reading styles from many threads: a read does not wait for another one, whether the style is already there or is built by the read, and
/// gives what one thread gives.
/// </summary>
public class ConcurrentStyleReadTests
{
    // Every selector here needs the matcher's shared cache: :has(), :nth-child(), sibling combinators, and :is()/:not() over them.
    private const string Sheet =
        "li:nth-child(odd)::before { content: 'a'; color: red }"
        + "li:has(> b.on) ~ li::after { content: 'b' }"
        + "ul:not(:has(.gone)) li:is(.x + li, :nth-of-type(3n))::after { content: 'c'; color: blue }"
        + "li:nth-child(2 of .x)::marker { color: green }"
        + "li:hover ~ li::before { content: 'h' }"
        + "li:nth-child(4n + 1) > b { color: teal }";

    private static (Document Document, List<Node> Elements) Page()
    {
        var html = new StringBuilder("<style>").Append(Sheet).Append("</style><ul>");
        for (int i = 0; i < 600; i++)
        {
            html.Append(i % 3 == 0 ? "<li class=x>" : "<li>").Append(i % 5 == 0 ? "<b class=on>b</b>" : "<b>b</b>").Append("</li>");
        }

        Document document = Document.Parse(html.Append("</ul>").ToString());
        return (document, document.Root.DescendantElements.ToList());
    }

    private static string Describe(ComputedStyle? style) =>
        style is null ? "-" : style.GetValue("content")?.Text + "/" + style.GetValue("color")?.Text;

    private static string Read(Func<Node, ComputedStyle> own, Func<Node, PseudoElementKind, ComputedStyle?> box, Node element) =>
        string.Join(' ', Describe(own(element)), Describe(box(element, PseudoElementKind.Before)), Describe(box(element, PseudoElementKind.After)), Describe(box(element, PseudoElementKind.Marker)));

    private static string[] ReadAll(int threads, List<Node> elements, Func<Node, string> read)
    {
        var results = new string[elements.Count];
        int next = -1;
        var workers = new Thread[threads];
        Exception? failed = null;
        using var go = new ManualResetEventSlim();
        for (int t = 0; t < threads; t++)
        {
            workers[t] = new Thread(() =>
            {
                go.Wait();
                for (int i; (i = Interlocked.Increment(ref next)) < elements.Count;)
                {
                    int at = i;
                    Exception? e = Record.Exception(() => results[at] = read(elements[at]));
                    Interlocked.CompareExchange(ref failed, e, null);
                }
            });
            workers[t].Start();
        }

        go.Set();
        foreach (Thread worker in workers)
        {
            worker.Join();
        }

        Assert.Null(failed);
        return results;
    }

    private static T Field<T>(object of, string name) => (T)of.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(of)!;

    // Runs the reads on another thread while this one holds the lock: a read that waits for it never ends. The limit only turns that into a failure.
    private static void WhileHeld(object gate, Action reads)
    {
        Exception? failed = null;
        var reader = new Thread(() => failed = Record.Exception(reads)) { IsBackground = true };
        lock (gate)
        {
            reader.Start();
            Assert.True(reader.Join(TimeSpan.FromMinutes(1)), "A read waited for a lock another thread holds.");
        }

        Assert.Null(failed);
    }

    [Fact]
    public void Many_threads_read_what_one_reads()
    {
        (Document document, List<Node> elements) = Page();
        DocumentStyles one = DocumentStyles.Create(document);
        string[] expected = ReadAll(1, elements, e => Read(one.GetStyle, one.GetPseudoStyle, e));
        Assert.Contains(expected, r => r.Contains("'b'", StringComparison.Ordinal));

        for (int round = 0; round < 3; round++)
        {
            DocumentStyles many = DocumentStyles.Create(document);
            Assert.Equal(expected, ReadAll(8, elements, e => Read(many.GetStyle, many.GetPseudoStyle, e)));

            LiveDocumentStyles live = LiveDocumentStyles.Create(DocumentStyles.Create(document));
            Assert.Equal(expected, ReadAll(8, elements, e => Read(live.GetStyle, live.GetPseudoStyle, e)));
        }
    }

    [Fact]
    public void Many_threads_read_what_one_reads_after_state_changes()
    {
        (Document document, List<Node> elements) = Page();
        LiveDocumentStyles one = LiveDocumentStyles.Create(DocumentStyles.Create(document));
        LiveDocumentStyles many = LiveDocumentStyles.Create(DocumentStyles.Create(document));
        List<Node> items = elements.Where(e => e.LocalName == "li").ToList();
        foreach (int hovered in new[] { 7, 300, 1 })
        {
            one.ApplyState(ElementStateChange.Hover(items[hovered]));
            many.ApplyState(ElementStateChange.Hover(items[hovered]));
            Assert.Equal(
                ReadAll(1, elements, e => Read(one.GetStyle, one.GetPseudoStyle, e)),
                ReadAll(8, elements, e => Read(many.GetStyle, many.GetPseudoStyle, e)));
        }
    }

    [Fact]
    public void Building_a_box_does_not_wait_for_a_thread_that_is_matching()
    {
        (Document document, List<Node> elements) = Page();
        DocumentStyles expected = DocumentStyles.Create(document);
        DocumentStyles styles = DocumentStyles.Create(document);
        styles.ComputeAll();
        SelectorBulkCache cache = Field<SelectorMatchOptions>(styles, "_match").BulkCache!;
        WhileHeld(cache, () =>
        {
            foreach (Node e in elements)
            {
                Assert.Equal(Read(expected.GetStyle, expected.GetPseudoStyle, e), Read(styles.GetStyle, styles.GetPseudoStyle, e));
            }
        });
    }

    [Fact]
    public void A_spare_cache_does_not_outlive_the_state_it_answered_under()
    {
        (Document document, List<Node> elements) = Page();
        LiveDocumentStyles one = LiveDocumentStyles.Create(DocumentStyles.Create(document));
        LiveDocumentStyles other = LiveDocumentStyles.Create(DocumentStyles.Create(document));
        SelectorBulkCache cache = Field<SelectorBulkCache>(other, "_bulk");
        List<Node> items = elements.Where(e => e.LocalName == "li").ToList();
        foreach (int hovered in new[] { 100, 4 })
        {
            one.ApplyState(ElementStateChange.Hover(items[hovered]));
            other.ApplyState(ElementStateChange.Hover(items[hovered]));
            string[] expected = ReadAll(1, elements, e => Read(one.GetStyle, one.GetPseudoStyle, e));
            WhileHeld(cache, () => Assert.Equal(expected, elements.Select(e => Read(other.GetStyle, other.GetPseudoStyle, e)).ToArray()));
        }
    }

    [Fact]
    public void Reading_a_built_box_of_a_live_view_takes_no_lock()
    {
        (Document document, List<Node> elements) = Page();
        LiveDocumentStyles live = LiveDocumentStyles.Create(DocumentStyles.Create(document));
        live.ApplyState(ElementStateChange.Hover(elements.First(e => e.LocalName == "li")));
        string[] built = ReadAll(1, elements, e => Read(live.GetStyle, live.GetPseudoStyle, e) + live.HasGeneratedContent(e, PseudoElementKind.Before));
        WhileHeld(Field<object>(live, "_pseudoGate"), () =>
            Assert.Equal(built, elements.Select(e => Read(live.GetStyle, live.GetPseudoStyle, e) + live.HasGeneratedContent(e, PseudoElementKind.Before)).ToArray()));
    }

    // Scrollbar boxes and the boxes of ::slotted() and ::part() rules are matched without the shared cache, so each such read walks the tree
    // for its :has() argument, in lists that must be the reading thread's own.
    [Theory]
    [InlineData("scrollbar")]
    [InlineData("slotted")]
    [InlineData("part")]
    public void Threads_walking_for_has_arguments_do_not_share_lists(string kind)
    {
        const int Count = 600;
        var html = new StringBuilder();
        if (kind == "scrollbar")
        {
            html.Append("<style>div:has(> p > b)::-webkit-scrollbar { width: 5px } div:has(> p > i)::-webkit-scrollbar { width: 7px }</style>");
        }
        else if (kind == "part")
        {
            html.Append("<style>x-a:has(> p > b)::part(t)::before { content: 'b' } x-a:has(> p > i)::part(t)::before { content: 'i' }</style>");
        }

        for (int i = 0; i < Count; i++)
        {
            string inside = i % 2 == 0 ? "<p><b></b></p><p></p><p></p>" : "<p></p><p><i></i></p><p></p>";
            html.Append(kind switch
            {
                "scrollbar" => "<div>" + inside + "</div>",
                "part" => "<x-a><template shadowrootmode=open><span part=t></span></template>" + inside + "</x-a>",
                _ => "<x-a><template shadowrootmode=open><style>:host(:has(> p > b)) ::slotted(p)::before { content: 'b' }"
                    + " :host(:has(> p > i)) ::slotted(p)::before { content: 'i' }</style><slot></slot></template>" + inside + "</x-a>",
            });
        }

        Document document = Document.Parse(html.ToString());
        List<Node> elements = kind switch
        {
            "scrollbar" => document.Root.DescendantElements.Where(e => e.LocalName == "div").ToList(),
            "part" => document.Root.DescendantElements.Where(e => e.LocalName == "x-a").Select(e => e.ShadowRoot.DescendantElements.First()).ToList(),
            _ => document.Root.DescendantElements.Where(e => e.LocalName == "p").ToList(),
        };
        DocumentStyles styles = DocumentStyles.Create(document);

        string[] Run(int threads)
        {
            LiveDocumentStyles live = LiveDocumentStyles.Create(styles);
            return ReadAll(threads, elements, e => kind == "scrollbar"
                ? live.GetPseudoStyle(e, PseudoElementKind.WebkitScrollbar, ScrollbarState.Hover)?.GetValue("width")?.Text ?? "-"
                : Describe(live.GetPseudoStyle(e, PseudoElementKind.Before)));
        }

        string[] expected = Run(1);
        Assert.True(expected.Distinct().Count() > 1);
        for (int round = 0; round < 10; round++)
        {
            Assert.Equal(expected, Run(8));
        }
    }

    [Fact]
    public void A_parsed_sheet_keeps_no_large_unused_part_of_its_arrays()
    {
        // Long names, and white space that is one token: far fewer tokens than the length of the text suggests.
        var text = new StringBuilder();
        for (int i = 0; i < 500; i++)
        {
            text.Append(".a-rather-long-class-name-number-").Append(i).Append("                    { background-color: rebeccapurple }\n");
        }

        CssTree tree = CssTree.ParseStylesheet(text.ToString());
        Token[] tokens = Field<Token[]>(tree, "Tokens");
        Assert.InRange(tokens.Length, 1, Field<int>(tree, "MainCount") * 9 / 8 + 16);
        Assert.InRange(Field<Item[]>(tree, "Items").Length, 1, Field<int>(tree, "ItemCount") * 9 / 8 + 4);
    }
}
