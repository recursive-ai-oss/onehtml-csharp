using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using RecursiveAI.OneHtml.Encodings;
using RecursiveAI.OneHtml.Mutation;
using RecursiveAI.OneHtml.Parsing;
using RecursiveAI.OneHtml.Tests.Html5lib;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Incremental;

public class IncrementalScriptTests
{
    private static string Dump(IncrementalParser p) => ParserDriver.Dump(p);

    private static string Body(IncrementalParser p) => p.Document.SerializeChildren(p.Document.DocumentElement.LastChild);

    [Fact]
    public void ScriptReady_comes_after_the_pop_and_before_the_text_that_follows()
    {
        var p = new IncrementalParser();
        ParserResult r = p.Feed("<p>a<script>x</script>b".AsSpan());
        Assert.Equal(ParserStatus.ScriptReady, r.Status);
        Assert.Equal("script", r.Script.LocalName);
        Assert.Equal("x", r.Script.TextContent);
        Assert.Equal("p", r.Script.Parent.LocalName);
        Assert.True(r.Script.IsConnected);
        Assert.True(r.Script.NextSibling.IsNull, "the text after the script is not parsed before the script is prepared");
        Assert.Equal(1, p.ScriptNestingLevel);
        r = p.Resume();
        Assert.Equal(ParserStatus.NeedMoreInput, r.Status);
        Assert.Equal(0, p.ScriptNestingLevel);
        Assert.Equal(ParserStatus.EndOfDocument, p.End().Status);
        Assert.Equal("<p>a<script>x</script>b</p>", Body(p));
    }

    [Fact]
    public void ScriptReady_is_returned_the_moment_the_end_tag_is_complete_whatever_the_chunking()
    {
        foreach (string chunking in new[] { "one", "three", "random1" })
        {
            const string Html = "<body><script>if (a<b && c&d) {}</script>after";
            var p = new IncrementalParser();
            int pos = 0;
            int seenAt = -1;
            foreach (int n in Chunking.Sizes(chunking, Html.Length, 3))
            {
                pos += n;
                ParserResult r = p.Feed(Html.AsSpan(pos - n, n));
                if (r.Status == ParserStatus.ScriptReady)
                {
                    seenAt = pos;
                    break;
                }
            }

            int end = Html.IndexOf("</script>", StringComparison.Ordinal) + "</script>".Length;
            Assert.InRange(seenAt, end, chunking == "one" ? end : end + 8);
        }
    }

    [Fact]
    public void Write_inserts_at_the_insertion_point_and_is_parsed_at_once()
    {
        var p = new IncrementalParser();
        ParserResult r = p.Feed("<body><script>s</script>tail".AsSpan());
        Assert.Equal(ParserStatus.ScriptReady, r.Status);
        r = p.Write("<b>w</b>".AsSpan());
        Assert.Equal(ParserStatus.NeedMoreInput, r.Status);
        Assert.Equal("<script>s</script><b>w</b>", Body(p));
        r = p.Writeln("x".AsSpan());
        Assert.Equal("<script>s</script><b>w</b>x\n", Body(p));
        p.Resume();
        p.End();
        Assert.Equal("<script>s</script><b>w</b>x\ntail", Body(p));
    }

    [Fact]
    public void A_write_can_split_a_token_across_calls()
    {
        var p = new IncrementalParser();
        p.Feed("<body><script>s</script>".AsSpan());
        foreach (string piece in new[] { "<", "i", ">Filler ", "Te", "xt</", "i>" })
        {
            Assert.Equal(ParserStatus.NeedMoreInput, p.Write(piece.AsSpan()).Status);
        }

        Assert.Equal("<script>s</script><i>Filler Text</i>", Body(p));
        p.Resume();
        p.End();
    }

    [Fact]
    public void Nested_scripts_run_in_the_order_the_standard_gives()
    {
        // document.write("<script>A</script>x") from the script S, and the script A writes "<script>B</script>y" and then "z".
        var log = new List<string>();
        var p = new IncrementalParser();
        ParserResult r = p.Feed("<body><script>S</script>tail".AsSpan());
        void Run(ParserResult result)
        {
            while (result.Status == ParserStatus.ScriptReady)
            {
                string name = result.Script.TextContent;
                log.Add(name + "@" + p.ScriptNestingLevel);
                ParserResult inner = default;
                if (name == "S")
                {
                    inner = p.Write("<script>A</script>x".AsSpan());
                }
                else if (name == "A")
                {
                    inner = p.Write("<script>B</script>y".AsSpan());
                    Assert.Equal(ParserStatus.ScriptReady, inner.Status);
                    Run(inner);
                    inner = p.Write("z".AsSpan());
                }

                if (inner.Status == ParserStatus.ScriptReady)
                {
                    Run(inner);
                }

                result = p.Resume();
            }
        }

        Run(r);
        p.End();
        Assert.Equal(["S@1", "A@2", "B@3"], log);
        Assert.Equal("<script>S</script><script>A</script><script>B</script>yzxtail", Body(p));
        Assert.Equal(0, p.ScriptNestingLevel);
    }

    [Fact]
    public void A_pending_parsing_blocking_script_holds_written_text_until_resume()
    {
        var p = new IncrementalParser();
        p.Feed("<body><script>s</script>t".AsSpan());
        p.PendingParsingBlockingScript = true;
        Assert.Equal(ParserStatus.NeedMoreInput, p.Write("<i>w".AsSpan()).Status);
        Assert.Equal("<script>s</script>", Body(p));
        p.Resume();
        p.End();
        Assert.Equal("<script>s</script><i>wt</i>", Body(p));
    }

    [Fact]
    public void Write_without_a_waiting_script_is_refused()
    {
        var p = new IncrementalParser();
        p.Feed("<p>".AsSpan());
        Assert.Throws<InvalidOperationException>(() => p.Write("x".AsSpan()));
        p.End();
        Assert.Throws<InvalidOperationException>(() => p.Write("x".AsSpan()));
    }

    [Fact]
    public void The_script_nesting_and_write_limits_are_typed()
    {
        var p = new IncrementalParser(new IncrementalParserOptions { MaxScriptNesting = 3 });
        ParserResult r = p.Feed("<body><script>0</script>".AsSpan());
        int depth = 0;
        var ex = Assert.Throws<HtmlLimitExceededException>(() =>
        {
            while (r.Status == ParserStatus.ScriptReady)
            {
                r = p.Write(("<script>" + ++depth + "</script>").AsSpan());
            }
        });
        Assert.Equal("MaxScriptNesting", ex.LimitName);
        Assert.Throws<InvalidOperationException>(() => p.Resume());

        var q = new IncrementalParser(new IncrementalParserOptions { MaxWrittenCharacters = 10 });
        q.Feed("<body><script>0</script>".AsSpan());
        Assert.Equal(ParserStatus.NeedMoreInput, q.Write("12345".AsSpan()).Status);
        Assert.Equal("MaxWrittenCharacters", Assert.Throws<HtmlLimitExceededException>(() => q.Write("1234567".AsSpan())).LimitName);

        var big = new IncrementalParser(new IncrementalParserOptions { Limits = new ParseLimits { MaxInputLength = 100 } });
        Assert.Equal("MaxInputLength", Assert.Throws<HtmlLimitExceededException>(() => big.Feed(new string('a', 101).AsSpan())).LimitName);
    }

    [Fact]
    public void A_write_in_a_loop_costs_time_in_proportion_to_what_is_written()
    {
        // The unread input after the script is large and each write is small: writes must not move the rest of the input.
        var p = new IncrementalParser(new IncrementalParserOptions { MaxWrittenCharacters = 100_000_000 });
        string tail = new('t', 2_000_000);
        p.Feed(("<body><script>s</script>" + tail).AsSpan());
        var sw = System.Diagnostics.Stopwatch.StartNew();
        for (int i = 0; i < 20_000; i++)
        {
            p.Write("<b></b>".AsSpan());
        }

        Assert.True(sw.Elapsed < TimeSpan.FromSeconds(20), "writes took " + sw.Elapsed);
        p.Resume();
        p.End();
    }

    [Fact]
    public void Yielded_budgets_split_the_work_without_changing_the_tree()
    {
        const string Html = "<!DOCTYPE html><title>t</title><p>a<b>c<p>d &amp; e<table><tr><td>x</table>";
        string expected = TreeConstructionSuite.Dump(Document.Parse(Html, new ParseOptions { ScriptingEnabled = true }).Root);
        var p = new IncrementalParser(new IncrementalParserOptions { YieldAfterTokens = 2 });
        ParserResult r = p.Feed(Html.AsSpan());
        int yields = 0;
        while (r.Status == ParserStatus.Yielded)
        {
            yields++;
            r = p.Resume();
        }

        Assert.True(yields > 3);
        Assert.Equal(ParserStatus.NeedMoreInput, r.Status);
        r = p.End();
        while (r.Status == ParserStatus.Yielded)
        {
            r = p.Resume();
        }

        Assert.Equal(ParserStatus.EndOfDocument, r.Status);
        Assert.Equal(expected, Dump(p));
    }

    [Fact]
    public void A_time_budget_yields()
    {
        var p = new IncrementalParser(new IncrementalParserOptions { YieldAfterTime = TimeSpan.FromTicks(1) });
        string html = string.Concat(Enumerable.Repeat("<p>x", 5000));
        ParserResult r = p.Feed(html.AsSpan());
        Assert.Equal(ParserStatus.Yielded, r.Status);
        while (r.Status == ParserStatus.Yielded)
        {
            r = p.Resume();
        }

        Assert.Equal(ParserStatus.NeedMoreInput, r.Status);
    }

    [Fact]
    public void Declarative_shadow_roots_attach_while_streaming()
    {
        const string Html = "<div id=h><template shadowrootmode=open shadowrootdelegatesfocus><slot></slot><b>x</b></template><i>light</i></div>";
        foreach (string chunking in new[] { "whole", "one", "three" })
        {
            IncrementalParser p = ParserDriver.Parse(Html, chunking, 5);
            p.Document.Commit();
            Document snapshot = p.Document.Snapshot().Document;
            Node host = snapshot.GetElementById("h");
            Assert.False(host.ShadowRoot.IsNull);
            Assert.Equal("slot", host.ShadowRoot.FirstChild.LocalName);
            Assert.Equal("b", host.ShadowRoot.LastChild.LocalName);
            Assert.Equal("i", host.FirstChild.LocalName);
            Assert.Equal(TreeConstructionSuiteDumpOf(Html), TreeConstructionSuite.Dump(snapshot.Root));
        }

        string TreeConstructionSuiteDumpOf(string html) => TreeConstructionSuite.Dump(Document.Parse(html, new ParseOptions { ScriptingEnabled = true }).Root);
    }

    private sealed class Recorder : MutationHooks
    {
        public readonly List<string> Log = [];

        public override void InsertionSteps(MutableNode inserted) => Log.Add("insert " + Name(inserted));

        public override void PostConnectionSteps(MutableNode connected) => Log.Add("connected " + Name(connected));

        public override void ChildrenChangedSteps(MutableNode parent) => Log.Add("children " + Name(parent));

        public override void AttributeChangeSteps(MutableNode element, string localName, AttributeNamespace ns, string? oldValue, string? value) =>
            Log.Add("attr " + element.LocalName + "." + localName + "=" + value);

        private static string Name(MutableNode n) => n.Kind == NodeKind.Element ? n.LocalName : n.Kind.ToString();
    }

    [Fact]
    public void Parser_inserted_nodes_fire_the_mutation_hooks_in_the_order_the_parser_makes_them()
    {
        var p = new IncrementalParser();
        var rec = new Recorder();
        using IDisposable reg = p.Document.AddMutationHooks(rec);
        p.Feed("<div id=a><p>t".AsSpan());
        p.End();
        int Index(string s) => rec.Log.IndexOf(s);
        Assert.True(Index("attr div.id=a") >= 0);
        Assert.True(Index("attr div.id=a") < Index("insert div"), "attributes are appended when the element is made, before it is linked");
        Assert.True(Index("insert div") < Index("insert p"));
        Assert.True(Index("insert p") < Index("insert Text"));
        Assert.Contains("connected p", rec.Log);
        Assert.Contains("children div", rec.Log);
    }

    [Fact]
    public void Parser_inserted_nodes_produce_mutation_records()
    {
        var p = new IncrementalParser();
        var records = new List<MutationRecord>();
        var mo = new MutationObserver((list, _) => records.AddRange(list));
        mo.Observe(p.Document.Root, new MutationObserverInit { ChildList = true, Subtree = true, CharacterData = true, CharacterDataOldValue = true });
        p.Feed("<p>ab".AsSpan());
        p.Feed("cd".AsSpan());
        p.End();
        IReadOnlyList<MutationRecord> taken = mo.TakeRecords();
        Assert.Contains(taken, r => r.Type == MutationRecordType.ChildList && r.Target.LocalName == "p" && r.AddedNodes.Count == 1);
        Assert.Contains(taken, r => r.Type == MutationRecordType.CharacterData && r.OldValue == "ab");
        _ = records;
    }

    [Fact]
    public void The_parser_never_commits()
    {
        var p = new IncrementalParser();
        p.Feed("<p>x</p>".AsSpan());
        p.End();
        Assert.Equal(0, p.Document.Version);
        Assert.True(p.Document.HasPendingChanges);
    }

    [Fact]
    public void Scripts_that_change_the_tree_change_what_the_parser_builds_into()
    {
        // The script moves the open paragraph's text node elsewhere; text that follows starts a new text node.
        var p = new IncrementalParser();
        ParserResult r = p.Feed("<body><p>a<script>s</script>b".AsSpan());
        Assert.Equal(ParserStatus.ScriptReady, r.Status);
        MutableNode para = r.Script.Parent;
        MutableNode extra = p.Document.CreateElement("hr");
        para.AppendChild(extra);
        p.Resume();
        p.End();
        Assert.Equal("<p>a<script>s</script><hr>b</p>", Body(p));
    }

    private sealed class ParserDef(string name, List<string> log, Func<string>? probe = null) : CustomElementDefinition(name, null)
    {
        public override IReadOnlyCollection<string> ObservedAttributes => ["a"];

        public override CustomElementCallbacks Callbacks => (CustomElementCallbacks)255;

        public override MutableNode Construct(MutableDocument document)
        {
            MutableNode e = document.CustomElements.ConstructHtmlElement(this);
            log.Add("constructed attrs=" + e.Attributes.Count + (probe is null ? string.Empty : " " + probe()));
            return e;
        }

        public override void Connected(MutableNode element) => log.Add("connected " + element.Parent.LocalName);

        public override void AttributeChanged(MutableNode element, string localName, string? oldValue, string? newValue, AttributeNamespace ns) =>
            log.Add("attributeChanged " + localName + "=" + newValue);
    }

    [Fact]
    public void A_custom_element_is_constructed_by_the_registry_when_the_parser_makes_it()
    {
        foreach (string chunking in new[] { "whole", "one", "three" })
        {
            var log = new List<string>();
            var p = new IncrementalParser();
            int checkpoints = 0;
            p.Document.CustomElements.PerformMicrotaskCheckpoint = () => checkpoints++;
            p.Document.CustomElements.Define(new ParserDef("my-el", log, () => "blocked=" + p.Document.CustomElements.ThrowOnDynamicMarkupInsertionCounter));
            const string Html = "<div><my-el a=1 b=2></my-el><p>x</p></div>";
            int pos = 0;
            foreach (int n in Chunking.Sizes(chunking, Html.Length, 3))
            {
                p.Feed(Html.AsSpan(pos, n));
                pos += n;
            }

            p.End();
            // The constructor sees no attributes; they are appended afterwards, then the insertion queues the connected reaction.
            Assert.Equal(["constructed attrs=0 blocked=1", "attributeChanged a=1", "connected div"], log);
            Assert.Equal(1, checkpoints);
            Assert.Equal(0, p.Document.CustomElements.ThrowOnDynamicMarkupInsertionCounter);
            Assert.Equal("<div><my-el a=\"1\" b=\"2\"></my-el><p>x</p></div>", Body(p));
            Assert.True(p.Document.CustomElements.IsDefined(p.Document.DocumentElement.LastChild.FirstChild.FirstChild));
        }
    }

    [Fact]
    public void Write_from_inside_a_constructor_the_parser_runs_is_refused()
    {
        var log = new List<string>();
        var p = new IncrementalParser();
        string? failure = null;
        p.Document.CustomElements.Define(new ParserDef("my-el", log, () =>
        {
            try
            {
                p.Write("x".AsSpan());
            }
            catch (DomException e)
            {
                failure = e.Name;
            }

            return string.Empty;
        }));
        p.Feed("<my-el></my-el>".AsSpan());
        p.End();
        Assert.Equal("InvalidStateError", failure);
    }

    // ---- encodings ----

    [Fact]
    public void Bytes_are_decoded_with_the_sniffed_encoding_whatever_the_chunking()
    {
        byte[] bytes = Encoding.UTF8.GetBytes("<!DOCTYPE html><p>h\u00e9llo \u4e16\u754c \U0001F600 </p>\r\n<p>line</p>");
        string expected = TreeConstructionSuite.Dump(Document.Parse(bytes, new ParseOptions { ContentType = "text/html; charset=utf-8" }).Root);
        foreach (int size in new[] { 1, 2, 3, 5, 100 })
        {
            var p = new IncrementalParser(new IncrementalParserOptions { ContentType = "text/html; charset=utf-8" });
            for (int i = 0; i < bytes.Length; i += size)
            {
                p.Feed(bytes.AsSpan(i, Math.Min(size, bytes.Length - i)));
            }

            p.End();
            Assert.Equal(expected, Dump(p));
        }
    }

    [Fact]
    public void A_crlf_split_between_pieces_is_one_line_feed()
    {
        foreach (bool bytesMode in new[] { false, true })
        {
            var p = new IncrementalParser(new IncrementalParserOptions { ContentType = "text/html; charset=utf-8" });
            if (bytesMode)
            {
                p.Feed("<pre>a\r"u8);
                p.Feed("\nb"u8);
            }
            else
            {
                p.Feed("<pre>a\r".AsSpan());
                p.Feed("\nb".AsSpan());
            }

            p.End();
            Assert.Equal("<pre>a\nb</pre>", Body(p));
        }
    }

    [Fact]
    public void A_lone_line_feed_after_a_split_crlf_is_kept()
    {
        var p = new IncrementalParser();
        p.Feed("<p>a\r".AsSpan());
        p.Feed("\n".AsSpan());
        p.Feed("\nb".AsSpan());
        p.End();
        Assert.Equal("<p>a\n\nb</p>", Body(p));
    }

    [Fact]
    public void A_BOM_wins_and_a_late_meta_is_ignored_when_the_encoding_is_certain()
    {
        byte[] bytes = [.. new byte[] { 0xEF, 0xBB, 0xBF }, .. Encoding.UTF8.GetBytes("<meta charset=windows-1251><p>\u00e9")];
        var p = new IncrementalParser();
        p.Feed(bytes);
        Assert.Equal(ParserStatus.EndOfDocument, p.End().Status);
        Assert.Contains("\u00e9", Body(p));
    }

    [Fact]
    public void A_late_meta_switches_the_decoder_when_the_bytes_so_far_are_ascii()
    {
        // The prescan only looks at the first 1024 bytes, so this meta is found by the parser; nothing before it is non-ASCII.
        byte[] head = Encoding.ASCII.GetBytes("<!DOCTYPE html><!--" + new string('x', 1200) + "--><meta charset=windows-1251><p>");
        byte[] tail = [0xC0, 0xC1];
        var p = new IncrementalParser();
        p.Feed(head);
        p.Feed(tail);
        Assert.Equal(ParserStatus.EndOfDocument, p.End().Status);
        Assert.Contains("\u0410\u0411", Body(p));
    }

    [Fact]
    public void A_late_meta_after_non_ascii_bytes_asks_the_host_to_restart()
    {
        byte[] head = [.. Encoding.ASCII.GetBytes("<!DOCTYPE html><!--" + new string('x', 1200) + "-->"), 0xE9, .. Encoding.ASCII.GetBytes("<meta charset=windows-1251><p>")];
        var p = new IncrementalParser();
        ParserResult r = p.Feed(head);
        if (r.Status != ParserStatus.EncodingChange)
        {
            r = p.End();
        }

        Assert.Equal(ParserStatus.EncodingChange, r.Status);
        Assert.Equal("windows-1251", r.Encoding!.Name);
        Assert.Equal(ParserStatus.EncodingChange, p.Resume().Status);
    }

    [Fact]
    public void A_meta_in_the_first_kilobyte_is_found_by_the_prescan()
    {
        byte[] bytes = [.. Encoding.ASCII.GetBytes("<meta charset=windows-1251><p>"), 0xC0];
        var p = new IncrementalParser();
        p.Feed(bytes);
        p.End();
        Assert.Contains("\u0410", Body(p));
    }

    [Fact]
    public void Characters_and_bytes_cannot_be_mixed()
    {
        var p = new IncrementalParser();
        p.Feed("<p>"u8);
        Assert.Throws<InvalidOperationException>(() => p.Feed("x".AsSpan()));
        var q = new IncrementalParser();
        q.End();
        Assert.Throws<InvalidOperationException>(() => q.Feed("x".AsSpan()));
    }

    [Fact]
    public void Cancellation_leaves_the_parser_usable()
    {
        var p = new IncrementalParser();
        using var cts = new System.Threading.CancellationTokenSource();
        cts.Cancel();
        Assert.Throws<OperationCanceledException>(() => p.Feed("<p>x".AsSpan(), cts.Token));
        Assert.Equal(ParserStatus.EndOfDocument, p.End().Status);
        Assert.Equal("<p>x</p>", Body(p));
    }

    [Fact]
    public void Unbounded_markup_stops_at_the_limits_without_recursion()
    {
        var p = new IncrementalParser(new IncrementalParserOptions { Limits = new ParseLimits { MaxOpenElements = 50 } });
        var ex = Assert.Throws<HtmlLimitExceededException>(() => p.Feed(string.Concat(Enumerable.Repeat("<div>", 100)).AsSpan()));
        Assert.Equal("MaxOpenElements", ex.LimitName);

        var q = new IncrementalParser();
        Assert.Equal("MaxAttributesPerTag", Assert.Throws<HtmlLimitExceededException>(() => q.Feed(("<p " + string.Concat(Enumerable.Range(0, 5000).Select(i => "a" + i + "=1 ")) + ">").AsSpan())).LimitName);
    }

    private static long FeedTicks(string start, int pieces, string end)
    {
        var p = new IncrementalParser();
        p.Feed(start.AsSpan());
        long t0 = System.Diagnostics.Stopwatch.GetTimestamp();
        for (int i = 0; i < pieces; i++)
        {
            p.Feed("x".AsSpan());
        }

        long t1 = System.Diagnostics.Stopwatch.GetTimestamp();
        p.Feed(end.AsSpan());
        p.End();
        return t1 - t0;
    }

    private static long Best(string start, int pieces, string end)
    {
        long best = long.MaxValue;
        for (int k = 0; k < 3; k++)
        {
            best = Math.Min(best, FeedTicks(start, pieces, end));
        }

        return best;
    }

    [Theory]
    [InlineData("<!--", "-->done")]
    [InlineData("<p a=\"", "\">done")]
    [InlineData("<p a='", "'>done")]
    [InlineData("<script>", "</script>done")]
    [InlineData("<style>", "</style>done")]
    [InlineData("<textarea>", "</textarea>done")]
    public void A_huge_unfinished_token_fed_in_tiny_pieces_is_not_quadratic(string start, string end)
    {
        // Scaling, not wall-clock time: 16 times the pieces must cost far less than 256 times as much (linear is 16, quadratic 256). The bound is
        // loose so that a loaded machine does not fail it, and each side is the best of seven alternating runs.
        const int Small = 25_000;
        const int Large = 16 * Small;
        _ = Best(start, 2000, end);
        // Alternating rounds, so a burst of host load slows both sizes rather than one.
        long small = long.MaxValue;
        long large = long.MaxValue;
        for (int k = 0; k < 7; k++)
        {
            small = Math.Min(small, FeedTicks(start, Small, end));
            large = Math.Min(large, FeedTicks(start, Large, end));
        }

        double ratio = (double)large / Math.Max(small, 1);
        Assert.True(ratio < 100, "16 times the pieces cost " + ratio.ToString("F1", System.Globalization.CultureInfo.InvariantCulture) + " times as much");
    }
}
