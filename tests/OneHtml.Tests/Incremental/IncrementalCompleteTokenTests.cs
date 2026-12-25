using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using RecursiveAI.OneHtml.Dom;
using RecursiveAI.OneHtml.Encodings;
using RecursiveAI.OneHtml.Parsing;
using RecursiveAI.OneHtml.Tests.Html5lib;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Incremental;

/// <summary>What a complete token brings is in the tree when the call that received its last character or byte returns.</summary>
public class IncrementalCompleteTokenTests
{
    private const string Start = "<!DOCTYPE html>|<html>|<head>|";

    // Tokens separated by '|'. Each document opens head and body itself, so that the end of the input implies nothing and
    // Document.Parse of the tokens so far is the tree the parser must show after them.
    private static readonly string[] Documents =
    [
        Start + "<link rel=stylesheet href=never.css>|\n|<meta name=a content=b>|<!-- x -->|<!---->|<!-->|<base href=/>|<title>|a|&amp;|b|</title>|<style>|a{}|</style>|<script>|1<2|</script>|</head>|<body>|x|<br>|<img src=\"a>b\" alt='>'>|<input>|<hr/>|</p>|<?pi y?>|<!x>|</ >|y|<div>|</div>|<b>|<i>|</b>|z|</i>|<template>|<p>|t|</p>|</template>|<textarea>|\n|a|</textarea>|<pre>|\n|b|</pre>|<svg>|<![CDATA[c]]>|<path/>|</svg>|<math>|<mi>|</mi>|</math>|<select>|<option>|o|</select>|<iframe>|<p>|</iframe>|<plaintext>|p|</x>",
        Start + "</head>|<body>|<p>|&amp<br>|&lt |x|</p>|&zzzz|<br>|&ampzz|<br>|&#38<br>|&#x26<br>|&noti<br>|&notit;|<br>|& |a|&<br>|&#<br>|</div>|a < b|\r\n|c|\r|d",
        Start + "</head>|<body>|<table>|<caption>|c|</caption>|<colgroup>|<col>|<tbody>|<tr>|<td>|<video>|<source>|<track>|</video>|<wbr>|<embed>|<area>|</td>|</tr>|</table>|é|日本|𝄞|<object>|<param>|</object>|<a href=é>|ü|</a>|end",
    ];

    public static IEnumerable<object[]> TextCases() => Enumerable.Range(0, Documents.Length).SelectMany(d => new[] { new object[] { d, false }, [d, true] });

    [Theory]
    [MemberData(nameof(TextCases))]
    public void Text_input_shows_every_complete_token(int document, bool oneAtATime)
    {
        var parser = new IncrementalParser();
        var prefix = new StringBuilder();
        foreach (string token in Documents[document].Split('|'))
        {
            prefix.Append(token);
            foreach (string piece in oneAtATime ? token.Select(c => c.ToString()) : [token])
            {
                Assert.Equal(ParserStatus.NeedMoreInput, Drain(parser, parser.Feed(piece.AsSpan())).Status);
            }

            // A script that stops the parser is resumed once its end tag is in.
            AssertSame(prefix.ToString(), parser);
        }
    }

    private static readonly string[] Encodings = ["utf-8", "utf-16le", "utf-16be", "shift_jis", "gb18030", "euc-kr", "big5", "euc-jp", "iso-2022-jp", "windows-1252"];

    public static IEnumerable<object[]> ByteCases() => Encodings
            .SelectMany(e => new[] { new object[] { e, false }, [e, true] });

    [Theory]
    [MemberData(nameof(ByteCases))]
    public void Byte_input_shows_every_complete_token(string encoding, bool oneAtATime)
    {
        // Bytes of the characters in the encoding under test, as hex, so that no encoder is needed.
        string word = encoding switch
        {
            "utf-8" => "C3A9F09D849E",
            "utf-16le" => "E90034D81EDD",
            "utf-16be" => "00E9D834DD1E",
            "shift_jis" => "93FA967B",
            "gb18030" => "C8D59439DA33",
            "euc-kr" => "C7D1",
            "big5" => "A4A4",
            "euc-jp" => "C6FC8FB0A1",
            "iso-2022-jp" => "1B2442467C1B2842",
            _ => "E9",
        };
        var parser = new IncrementalParser(new IncrementalParserOptions { ContentType = "text/html; charset=" + encoding, PrescanLimit = 1 });
        var all = new List<byte>();
        var prefix = new StringBuilder();
        foreach (string token in "<!DOCTYPE html>|<html>|<head>|<link rel=stylesheet href=never.css>|\n|</head>|<body>|#|<p>|#|</p>|<!--#-->|<br>".Split('|'))
        {
            byte[] bytes = Bytes(token, encoding, Convert.FromHexString(word));
            all.AddRange(bytes);
            prefix.Append(token);
            foreach (byte[] piece in oneAtATime ? bytes.Select(b => new[] { b }) : [bytes])
            {
                parser.Feed(piece);
            }

            parser.Document.Commit();
            Assert.Equal(
                WithoutImplied(prefix.ToString(), Document.Parse(all.ToArray(), new ParseOptions { ContentType = "text/html; charset=" + encoding, ScriptingEnabled = true })),
                TreeConstructionSuite.Dump(parser.Document.Snapshot().Document.Root));
        }
    }

    [Theory]
    [InlineData("<!doctype html><link rel=stylesheet href=never.css>\n")]
    [InlineData("<link rel=stylesheet href=never.css>")]
    [InlineData("<!doctype html><link rel=stylesheet href=never.css><!-- x -->")]
    public void A_link_that_ends_a_piece_of_bytes_is_in_the_tree(string first)
    {
        foreach (int prescan in new[] { 1, 1024 })
        {
            var parser = new IncrementalParser(new IncrementalParserOptions { ContentType = "text/html; charset=utf-8", PrescanLimit = prescan });
            parser.Feed(Encoding.UTF8.GetBytes(first));
            parser.Document.Commit();
            Assert.Contains("<link>", TreeConstructionSuite.Dump(parser.Document.Snapshot().Document.Root));
        }
    }

    [Fact]
    public void A_byte_order_mark_split_between_pieces_is_still_one()
    {
        var parser = new IncrementalParser(new IncrementalParserOptions { PrescanLimit = 1 });
        foreach (byte b in (byte[])[0xEF, 0xBB, 0xBF, (byte)'a'])
        {
            parser.Feed([b]);
        }

        parser.End();
        Assert.Equal("a", parser.Document.DocumentElement.TextContent);
    }

    // Longer than the length from which an unfinished token is not read again for every piece.
    public static IEnumerable<object[]> LongTokens()
    {
        string x = new('x', 6000);
        string[] tokens =
        [
            $"<img src=\"{x}>{x}\" alt='{x}>' data-a = b>",
            $"<img {x}=\"/>\" =\"a /b=> ",
            $"<div {x}/ a='>'/>",
            $"<!--{x}>--{x}-->",
            $"<!--{x}--!>",
            $"<!DOCTYPE {x}>",
            $"<!{x}>",
            $"</ {x}>",
            $"<?{x}?>",
            $"</p {x}='>'>",
            $"</><img alt={x}>",
            $"&#{new string('0', 6000)}38;",
            $"&#x{new string('0', 6000)}26;",
        ];
        return tokens.SelectMany(t => new[] { new object[] { t, 1 }, [t, 7], [t, 512], [t, 5000] });
    }

    [Theory]
    [MemberData(nameof(LongTokens))]
    public void A_long_token_is_in_the_tree_as_soon_as_it_is_complete(string token, int piece)
    {
        const string head = "<!DOCTYPE html><html><head></head><body>";
        var parser = new IncrementalParser();
        parser.Feed(head.AsSpan());
        for (int i = 0; i < token.Length; i += piece)
        {
            parser.Feed(token.AsSpan(i, Math.Min(piece, token.Length - i)));
        }

        AssertSame(head + token, parser);
    }

    [Theory]
    [InlineData("<title>", "</title x='>'>", 1)]
    [InlineData("<title>", "</title x='>'>", 700)]
    public void A_long_end_tag_of_text_content_closes_it_at_once(string open, string end, int piece)
    {
        const string head = "<!DOCTYPE html><html><head>";
        string tag = end.Replace("x=", new string('x', 6000) + "=", StringComparison.Ordinal);
        var parser = new IncrementalParser();
        parser.Feed((head + open + "a").AsSpan());
        for (int i = 0; i < tag.Length; i += piece)
        {
            parser.Feed(tag.AsSpan(i, Math.Min(piece, tag.Length - i)));
        }

        parser.Feed("<meta>".AsSpan());
        AssertSame(head + open + "a" + tag + "<meta>", parser);
    }

    [Fact]
    public void Written_text_that_completes_a_long_token_is_parsed_at_once()
    {
        var parser = new IncrementalParser();
        ParserResult r = parser.Feed("<!DOCTYPE html><html><head><script></script>".AsSpan());
        Assert.Equal(ParserStatus.ScriptReady, r.Status);
        parser.Write("<!--" + new string('x', 5000));
        for (int i = 0; i < 100; i++)
        {
            parser.Write("y");
        }

        parser.Write("-->");
        parser.Document.Commit();
        Assert.Contains("yyy -->", TreeConstructionSuite.Dump(parser.Document.Snapshot().Document.Root));
    }

    // The decoders keep what a piece ends inside of, so any bytes cut anywhere must give the characters the whole gives.
    [Theory]
    [InlineData("utf-8")]
    [InlineData("utf-16le")]
    [InlineData("utf-16be")]
    [InlineData("shift_jis")]
    [InlineData("gb18030")]
    [InlineData("euc-kr")]
    [InlineData("big5")]
    [InlineData("euc-jp")]
    [InlineData("iso-2022-jp")]
    [InlineData("iso-2022-kr")]
    [InlineData("windows-1252")]
    public void Any_bytes_cut_anywhere_decode_as_the_whole_does(string encoding)
    {
        // Lead bytes, trail bytes, surrogate halves, escape sequences and line breaks, so that cuts fall inside them.
        byte[] alphabet = [0x0A, 0x0D, 0x1B, 0x24, 0x28, 0x30, 0x35, 0x40, 0x42, 0x49, 0x61, 0x80, 0x81, 0x8E, 0x8F, 0x90, 0x9F, 0xA0, 0xA1, 0xB0, 0xBF, 0xC3, 0xD8, 0xDC, 0xE0, 0xED, 0xF0, 0xF4, 0xFE, 0xFF, 0x00];
        var options = new ParseOptions { ContentType = "text/html; charset=" + encoding, ScriptingEnabled = true };
        var random = new Random(1);
        for (int round = 0; round < 1500; round++)
        {
            var all = new List<byte>(Bytes("<plaintext>", encoding, []));
            for (int i = random.Next(40); i > 0; i--)
            {
                all.Add(alphabet[random.Next(alphabet.Length)]);
            }

            byte[] bytes = [.. all];
            var parser = new IncrementalParser(new IncrementalParserOptions { ContentType = options.ContentType, PrescanLimit = 1 });
            for (int at = 0; at < bytes.Length;)
            {
                int n = Math.Min(random.Next(1, 6), bytes.Length - at);
                parser.Feed(bytes.AsSpan(at, n));
                at += n;
            }

            parser.End();
            parser.Document.Commit();
            string expected = TreeConstructionSuite.Dump(Document.Parse(bytes, options).Root);
            string actual = TreeConstructionSuite.Dump(parser.Document.Snapshot().Document.Root);
            Assert.True(expected == actual, $"{Convert.ToHexString(bytes)}\n{expected}\n{actual}");
        }
    }

    // A character reference without its ";" waits while a longer name could still follow, and no longer.
    [Theory]
    [InlineData("&zzzz", "&zzzz")]
    [InlineData("&ampzz", "&zz")]
    [InlineData("a &notit", "a \u00ACit")]
    [InlineData("a &amp ", "a & ")]
    [InlineData("a &amp", "a ")]
    [InlineData("a &no", "a ")]
    public void A_character_reference_waits_only_while_it_could_still_change(string input, string shown)
    {
        var parser = new IncrementalParser();
        parser.Feed(("<body>" + input).AsSpan());
        Assert.Equal(shown, parser.Document.DocumentElement.TextContent);
    }

    // Text in a table waits for the next token that is not text: only then does the standard know whether all of it is
    // white space (HTML 13.2.6.4.10).
    [Fact]
    public void Text_in_a_table_waits_for_the_token_after_it()
    {
        var parser = new IncrementalParser();
        parser.Feed("<table> a".AsSpan());
        Assert.Equal(string.Empty, parser.Document.DocumentElement.TextContent);
        parser.Feed("<!---->".AsSpan());
        Assert.Equal(" a", parser.Document.DocumentElement.TextContent);
    }

    // The end of the input makes Document.Parse add the elements no token has opened yet.
    private static string WithoutImplied(string prefix, Document parsed)
    {
        string dump = TreeConstructionSuite.Dump(parsed.Root);
        foreach ((string tag, string line) in new[] { ("<body", "\n|   <body>"), ("<head", "\n|   <head>"), ("<html", "\n| <html>") })
        {
            if (!prefix.Contains(tag, StringComparison.Ordinal) && dump.EndsWith(line, StringComparison.Ordinal))
            {
                dump = dump[..^line.Length];
            }
        }

        return dump;
    }

    private static byte[] Bytes(string token, string encoding, byte[] word)
    {
        var bytes = new List<byte>();
        foreach (char c in token)
        {
            if (c == '#')
            {
                bytes.AddRange(word);
                continue;
            }

            if (encoding == "utf-16be")
            {
                bytes.Add(0);
            }

            bytes.Add((byte)c);
            if (encoding == "utf-16le")
            {
                bytes.Add(0);
            }
        }

        return [.. bytes];
    }

    private static ParserResult Drain(IncrementalParser parser, ParserResult r) => ParserDriver.Handle(parser, r, null);

    private static void AssertSame(string prefix, IncrementalParser parser)
    {
        parser.Document.Commit();
        Assert.Equal(WithoutImplied(prefix, Document.Parse(prefix, new ParseOptions { ScriptingEnabled = true })), TreeConstructionSuite.Dump(parser.Document.Snapshot().Document.Root));
    }
}
