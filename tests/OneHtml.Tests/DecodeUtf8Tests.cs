using System;
using System.Collections.Generic;
using System.Text;
using RecursiveAI.OneHtml.Encodings;
using Xunit;

namespace RecursiveAI.OneHtml.Tests;

/// <summary>
/// UTF-8 that is valid and has no carriage return is decoded without the buffer of the decoder. Text, errors and the map back to
/// bytes must be those of the decoder for that input and for every input near it.
/// </summary>
public class DecodeUtf8Tests
{
    // Whole characters of each length, a byte order mark, carriage returns, and what is not UTF-8: stray and missing
    // continuations, overlong forms, a surrogate, a code point past the last and bytes that never occur.
    private static readonly byte[][] Pieces =
    [
        "a"u8.ToArray(), "xyz "u8.ToArray(), [0], [0x7F], "\n"u8.ToArray(), "é"u8.ToArray(), "߿"u8.ToArray(), "€"u8.ToArray(), "\uFFFD"u8.ToArray(),
        "\U0001F600"u8.ToArray(), [0xEF, 0xBB, 0xBF], [0xF4, 0x8F, 0xBF, 0xBF],
        "\r"u8.ToArray(), "\r\n"u8.ToArray(),
        [0x80], [0xBF], [0xC2], [0xE2, 0x82], [0xF0, 0x9F, 0x98], [0xC0, 0xAF], [0xE0, 0x80, 0x80], [0xED, 0xA0, 0x80],
        [0xF4, 0x90, 0x80, 0x80], [0xF5], [0xFF],
    ];

    [Theory]
    [InlineData(12)] // valid, no carriage return: all of it the short way
    [InlineData(14)] // with carriage returns
    [InlineData(25)] // with invalid and split sequences
    public void TextErrorsAndMapAreThoseOfTheDecoder(int pieces)
    {
        var random = new Random(pieces);
        for (int round = 0; round < 3000; round++)
        {
            var input = new List<byte>();
            for (int i = random.Next(12); i > 0; i--)
            {
                input.AddRange(Pieces[random.Next(pieces)]);
            }

            // Cut anywhere, so that characters are split at both ends.
            byte[] bytes = [.. input];
            if (round % 3 == 0 && bytes.Length > 1)
            {
                int from = random.Next(bytes.Length);
                bytes = bytes[from..random.Next(from, bytes.Length + 1)];
            }

            Check(bytes);
        }
    }

    private static void Check(byte[] bytes)
    {
        SourceText got = SourceText.Decode(bytes, WhatwgEncoding.Utf8, EncodingConfidence.Certain);
        int bom = bytes is [0xEF, 0xBB, 0xBF, ..] ? 3 : 0;
        var map = new OffsetMap(bom, ParseLimits.Default.MaxOffsetMapRuns);
        var sink = new DecodeSink(new char[bytes.Length + 1], map, default);
        Decoders.Decode(WhatwgEncoding.Utf8, bytes.AsSpan(bom), sink);

        Assert.Equal(new string(sink.Chars, 0, sink.Length), got.Text);
        Assert.Equal(sink.ErrorCount, got.DecodeErrorCount);
        for (int i = 0; i <= got.Text.Length; i++)
        {
            Assert.Equal(map.ToByteOffset(i), got.ToByteOffset(i));
        }

        for (int i = 0; i <= bytes.Length; i++)
        {
            Assert.Equal(map.ToTextOffset(i), got.ToTextOffset(i));
        }
    }

    [Fact]
    public void TheLimitOnRunsOfTheMapHolds()
    {
        byte[] bytes = Encoding.UTF8.GetBytes(string.Concat(System.Linq.Enumerable.Repeat("aé", 100)));
        var limits = new ParseLimits { MaxOffsetMapRuns = 8 };
        Assert.Throws<HtmlLimitExceededException>(() => SourceText.Decode(bytes, WhatwgEncoding.Utf8, EncodingConfidence.Certain, limits));
    }

    [Fact]
    public void ValidUtf8CostsItsTextAndNoBufferBesideIt()
    {
        // Larger than any array another test has left in the pool.
        var bytes = new byte[40_000_000];
        bytes.AsSpan().Fill((byte)'a');
        var limits = new ParseLimits { MaxInputLength = bytes.Length };
        long before = GC.GetAllocatedBytesForCurrentThread();
        SourceText text = SourceText.Decode(bytes, WhatwgEncoding.Utf8, EncodingConfidence.Certain, limits);
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.True(allocated < 2L * text.Text.Length + 100_000, $"{allocated} bytes for {text.Text.Length} characters");
    }
}
