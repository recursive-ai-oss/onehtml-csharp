using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using RecursiveAI.OneHtml.Dom;
using RecursiveAI.OneHtml.Mutation;
using RecursiveAI.OneHtml.Parsing;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Incremental;

/// <summary>The parser's pending text (HTML 13.2.6.1 "insert a character" and "flush pending text"): what observers, hosts and constructors see, and what it costs.</summary>
public class IncrementalTextTests
{
    private static List<MutationRecord> Parse(bool oldValue, params string[] chunks)
    {
        var p = new IncrementalParser();
        var records = new List<MutationRecord>();
        var o = new MutationObserver((list, _) => records.AddRange(list));
        o.Observe(p.Document.Root, new() { Subtree = true, ChildList = true, CharacterDataOldValue = oldValue ? true : null });
        foreach (string chunk in chunks)
        {
            p.Feed(chunk.AsSpan());
        }

        p.End();
        records.AddRange(o.TakeRecords());
        return records;
    }

    [Fact]
    public void A_run_of_character_tokens_is_one_insertion()
    {
        List<MutationRecord> records = Parse(oldValue: true, "<body>one two\r\nthree &amp; four<br>");

        Assert.DoesNotContain(records, r => r.Type == MutationRecordType.CharacterData);
        MutationRecord text = Assert.Single(records, r => r.AddedNodes is [{ Kind: NodeKind.Text }]);
        Assert.Equal("one two\nthree & four", text.AddedNodes[0].TextContent);
    }

    [Fact]
    public void Each_piece_of_input_that_adds_to_a_text_node_is_one_replace_data()
    {
        List<MutationRecord> records = Parse(oldValue: true, "<body>a b ", "c\nd ", "&lt; e");

        Assert.Equal(["a b ", "a b c\nd "], records.Where(r => r.Type == MutationRecordType.CharacterData).Select(r => r.OldValue!));
    }

    [Fact]
    public void The_tree_shows_all_text_read_whenever_the_parser_returns()
    {
        var p = new IncrementalParser(new IncrementalParserOptions { YieldAfterTokens = 2 });
        ParserResult r = p.Feed("<body>a&amp;b&amp;c".AsSpan());
        Assert.Equal(ParserStatus.Yielded, r.Status);
        r = p.Resume();
        while (r.Status == ParserStatus.Yielded)
        {
            r = p.Resume();
        }

        Assert.Equal(ParserStatus.NeedMoreInput, r.Status);
        Assert.Equal("a&b&c", p.Document.DocumentElement.TextContent);
    }

    [Fact]
    public void A_custom_element_constructor_sees_the_text_before_its_element()
    {
        var p = new IncrementalParser();
        var seen = new List<string>();
        p.Document.CustomElements.Define(new Watching(seen));
        p.Feed("<body>a &amp; b<x-y></x-y>c <b>d<x-y></x-y>".AsSpan());
        p.End();

        Assert.Equal(["a & b", "a & bc d"], seen);
    }

    [Fact]
    public void Text_moved_before_a_table_keeps_growing_without_changing_earlier_snapshots()
    {
        var p = new IncrementalParser();
        var expected = new StringBuilder("ab");
        p.Feed("<body><table>ab<!--c-->".AsSpan());
        var taken = new List<(Document Snapshot, string Text)>();
        for (int i = 0; i < 200; i++)
        {
            p.Feed("de<!--fg-->".AsSpan());
            expected.Append("de");
            if (i % 7 == 0)
            {
                taken.Add((p.Document.Commit().Snapshot.Document, expected.ToString()));
            }
        }

        p.End();
        Assert.Equal(expected.ToString(), p.Document.DocumentElement.TextContent);
        Assert.All(taken, t => Assert.Equal(t.Text, t.Snapshot.DocumentElement.TextContent));
    }

    // Allocated bytes for four times the input must stay near four times: a copy of the text so far at each piece gives sixteen.
    [Theory]
    [InlineData("<body><script type=application/json>", "a\r\n", false)]
    [InlineData("<body><script type=application/json>", "a\r\n", true)]
    [InlineData("<body>", "&amp;", false)]
    [InlineData("<body>", "&amp;", true)]
    [InlineData("<body>", "word ", true)]
    [InlineData("<table>", "x<!--y-->", false)]
    public void Allocation_grows_in_proportion_to_the_text(string open, string unit, bool oldValue)
    {
        long Allocated(int count)
        {
            string page = open + new StringBuilder().Insert(0, unit, count);
            long before = GC.GetAllocatedBytesForCurrentThread();
            var p = new IncrementalParser();
            if (!open.StartsWith("<table", StringComparison.Ordinal))
            {
                var o = new MutationObserver((_, _) => { });
                o.Observe(p.Document.Root, new() { Subtree = true, ChildList = true, CharacterDataOldValue = oldValue ? true : null });
            }

            p.Feed(page.AsSpan());
            p.End();
            return GC.GetAllocatedBytesForCurrentThread() - before;
        }

        Allocated(100);
        long small = Allocated(5_000);
        long large = Allocated(20_000);

        Assert.True(large < 6 * small, $"{small} bytes for 5,000 pieces, {large} for 20,000");
    }

    private sealed class Watching(List<string> seen) : CustomElementDefinition("x-y")
    {
        public override MutableNode Construct(MutableDocument document)
        {
            seen.Add(document.DocumentElement.TextContent);
            return document.CustomElements.ConstructHtmlElement(this);
        }
    }
}
