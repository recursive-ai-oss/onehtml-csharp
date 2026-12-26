using System;
using System.Text;
using RecursiveAI.OneHtml.Encodings;
using RecursiveAI.OneHtml.Mutation;
using RecursiveAI.OneHtml.Parsing;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Incremental;

// IncrementalParser.Encoding: the document's character set while it is being parsed.
public class IncrementalEncodingTests
{
    private static byte[] Ascii(string text) => Encoding.ASCII.GetBytes(text);

    [Theory]
    [InlineData(new byte[] { 0xEF, 0xBB, 0xBF }, "UTF-8")]
    [InlineData(new byte[] { 0xFF, 0xFE }, "UTF-16LE")]
    [InlineData(new byte[] { 0xFE, 0xFF }, "UTF-16BE")]
    public void A_byte_order_mark_decides_at_once(byte[] bom, string name)
    {
        var parser = new IncrementalParser(new IncrementalParserOptions { OverrideEncoding = WhatwgEncoding.Windows1252 });
        Assert.Null(parser.Encoding);
        parser.Feed(bom.AsSpan(0, 1));
        Assert.Null(parser.Encoding);
        parser.Feed(bom.AsSpan(1));
        Assert.Equal(name, parser.Encoding!.Name);
    }

    [Fact]
    public void The_content_type_and_an_override_decide_at_the_first_bytes()
    {
        var typed = new IncrementalParser(new IncrementalParserOptions { ContentType = "text/html; charset=koi8-r" });
        var forced = new IncrementalParser(new IncrementalParserOptions { OverrideEncoding = WhatwgEncoding.Windows874 });
        typed.Feed(ReadOnlySpan<byte>.Empty);
        forced.Feed(ReadOnlySpan<byte>.Empty);
        Assert.Null(typed.Encoding);
        Assert.Null(forced.Encoding);

        typed.Feed(Ascii("<meta charset=utf-8>"));
        forced.Feed(Ascii("<p>"));
        Assert.Equal(WhatwgEncoding.Koi8R, typed.Encoding);
        Assert.Equal(WhatwgEncoding.Windows874, forced.Encoding);
    }

    [Fact]
    public void The_prescan_decides_after_its_bytes()
    {
        var parser = new IncrementalParser(new IncrementalParserOptions { PrescanLimit = 64 });
        parser.Feed(Ascii("<meta charset=windows-1251>"));
        Assert.Null(parser.Encoding);
        parser.Feed(Ascii(new string(' ', 64)));
        Assert.Equal("windows-1251", parser.Encoding!.Name);
    }

    [Fact]
    public void The_default_decides_at_the_end_when_nothing_else_does()
    {
        var parser = new IncrementalParser();
        var chosen = new IncrementalParser(new IncrementalParserOptions { DefaultEncoding = WhatwgEncoding.Utf8 });
        parser.Feed(Ascii("<p>x"));
        chosen.Feed(Ascii("<p>x"));
        Assert.Null(parser.Encoding);

        parser.End();
        chosen.End();
        Assert.Equal(WhatwgEncoding.Windows1252, parser.Encoding);
        Assert.Equal(WhatwgEncoding.Utf8, chosen.Encoding);
    }

    [Fact]
    public void A_later_meta_changes_a_tentative_encoding_while_parsing_goes_on()
    {
        var parser = new IncrementalParser();
        parser.Feed(Ascii("<!--" + new string('x', 1100) + "-->"));
        Assert.Equal(WhatwgEncoding.Windows1252, parser.Encoding);

        ParserResult result = parser.Feed(Ascii("<meta charset=utf-8><p>"));
        Assert.Equal(ParserStatus.NeedMoreInput, result.Status);
        Assert.Equal(WhatwgEncoding.Utf8, parser.Encoding);
    }

    [Fact]
    public void A_change_that_needs_a_new_parse_keeps_the_encoding_the_bytes_were_decoded_with()
    {
        var parser = new IncrementalParser();
        parser.Feed([.. Ascii("<!--" + new string('x', 1100) + "-->"), 0xE9]);
        ParserResult result = parser.Feed(Ascii("<meta charset=windows-1251><p>"));
        Assert.Equal(ParserStatus.EncodingChange, result.Status);
        Assert.Equal("windows-1251", result.Encoding!.Name);
        Assert.Equal(WhatwgEncoding.Windows1252, parser.Encoding);
    }

    [Fact]
    public void Text_input_decides_no_encoding()
    {
        var parser = new IncrementalParser(new IncrementalParserOptions { ContentType = "text/html; charset=koi8-r" });
        parser.Feed("<meta charset=windows-1251><p>x".AsSpan());
        parser.End();
        Assert.Null(parser.Encoding);

        var empty = new IncrementalParser();
        empty.End();
        Assert.Null(empty.Encoding);
    }

    [Fact]
    public void The_parser_of_document_open_decides_no_encoding()
    {
        var input = new DocumentInput(MutableDocument.CreateHtmlDocument());
        IncrementalParser parser = input.Open()!;
        input.Write("<meta charset=windows-1251>x".AsSpan());
        input.Close();
        Assert.Null(parser.Encoding);
    }
}
