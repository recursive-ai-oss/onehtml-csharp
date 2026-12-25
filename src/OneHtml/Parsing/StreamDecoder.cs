using System;
using System.Buffers;
using System.Threading;
using RecursiveAI.OneHtml.Encodings;

namespace RecursiveAI.OneHtml.Parsing;

// Decodes a byte stream that arrives in pieces (HTML 13.2.3): the encoding is sniffed once enough bytes are here (BOM,
// transport label, <meta> prescan), then the bytes are decoded as they come. Every decoder of the Encoding Standard
// handles one character at a time, so every character whose bytes are all here is decoded at once, and only the bytes of
// one that is cut off are kept for the next piece. ISO-2022-JP has a state that outlives a character, which is kept
// too; the replacement encoding gives its one character for the first byte and nothing after it.
internal sealed class StreamDecoder
{
    private readonly IncrementalParserOptions _options;
    private readonly ParseLimits _limits;
    private byte[] _pending = new byte[1024];
    private int _start;
    private int _length;
    private long _total;
    private bool _sniffed;
    private bool _afterCarriageReturn;
    private bool _allAscii = true;
    private bool _replaced;
    private Decoders.Iso2022JpState _iso2022;
    private WhatwgEncoding _encoding = WhatwgEncoding.Windows1252;

    public StreamDecoder(IncrementalParserOptions options, ParseLimits limits)
    {
        _options = options;
        _limits = limits;
    }

    public EncodingConfidence Confidence { get; private set; } = EncodingConfidence.Tentative;

    public WhatwgEncoding Encoding => _encoding;

    /// <summary>True when every byte decoded so far was ASCII (so the text would be the same in any ASCII-compatible encoding).</summary>
    public bool AllAscii => _allAscii;

    public bool Sniffed => _sniffed;

    /// <summary>Adds bytes and returns the characters that are now decided, with newlines normalized.</summary>
    public void Push(ReadOnlySpan<byte> bytes, bool final, ref char[] output, out int outputLength, CancellationToken cancellationToken)
    {
        outputLength = 0;
        _total += bytes.Length;
        if (_total > _limits.MaxInputLength)
        {
            throw new HtmlLimitExceededException(nameof(ParseLimits.MaxInputLength), _limits.MaxInputLength, _total);
        }

        Append(bytes);
        if (!_sniffed)
        {
            if (!final && !CanSniff(_pending.AsSpan(_start, _length - _start)))
            {
                return;
            }

            Sniff();
        }

        Decode(final, ref output, out outputLength, cancellationToken);
    }

    private void Append(ReadOnlySpan<byte> bytes)
    {
        if (_start > 0 && _start == _length)
        {
            _start = _length = 0;
        }

        long need = (long)_length + bytes.Length;
        if (need > _pending.Length)
        {
            int live = _length - _start;
            long size = Math.Max((long)live + bytes.Length, 1024L);
            if (size * 2 > _pending.Length)
            {
                size *= 2;
            }

            var bigger = new byte[(int)Math.Min(size, Array.MaxLength)];
            Array.Copy(_pending, _start, bigger, 0, live);
            _pending = bigger;
            _start = 0;
            _length = live;
        }

        bytes.CopyTo(_pending.AsSpan(_length));
        _length += bytes.Length;
    }

    // A byte order mark or an encoding the transport or the host names is certain, so nothing that follows can change it.
    // Otherwise the prescan waits for its bytes, as HTML 13.2.3.2 allows.
    private bool CanSniff(ReadOnlySpan<byte> head)
    {
        // The start of a byte order mark decides nothing yet, whatever else is known.
        if (head.IsEmpty || IsStartOfByteOrderMark(head))
        {
            return false;
        }

        return head.Length >= _options.PrescanLimit
            || _options.OverrideEncoding is not null
            || EncodingSniffer.ExtractFromContentType(_options.ContentType) is not null
            || EncodingSniffer.SniffBom(head, out _) is not null;
    }

    private static bool IsStartOfByteOrderMark(ReadOnlySpan<byte> head) =>
        head is [0xEF] or [0xEF, 0xBB] or [0xFE] or [0xFF];

    private void Sniff()
    {
        _sniffed = true;
        ReadOnlySpan<byte> head = _pending.AsSpan(_start, _length - _start);
        EncodingSniffResult result;
        if (_options.OverrideEncoding is { } forced)
        {
            // HTML 13.2.3.2: a byte order mark still wins over an override.
            WhatwgEncoding? bom = EncodingSniffer.SniffBom(head, out int bomLength);
            result = bom is not null
                ? new EncodingSniffResult(bom, EncodingConfidence.Certain, bomLength)
                : new EncodingSniffResult(forced, EncodingConfidence.Certain, 0);
        }
        else
        {
            result = EncodingSniffer.Sniff(head, _options.ContentType, _options.DefaultEncoding, _options.PrescanLimit);
        }

        _encoding = result.Encoding;
        Confidence = result.Confidence;
        _start += result.BomLength;
    }

    private static bool IsAsciiCompatible(WhatwgEncoding e) => !e.IsUtf16 && e.Name is not ("ISO-2022-JP" or "replacement");

    /// <summary>
    /// HTML 13.2.3.5 "change the encoding", when it can be done without a restart: the bytes decoded so far are ASCII and
    /// both encodings are ASCII-compatible, so the characters already produced are the same in either. Returns false when a restart is
    /// needed instead; the caller then tells the host.
    /// </summary>
    public bool TrySwitch(WhatwgEncoding declared)
    {
        if (Confidence == EncodingConfidence.Certain || _encoding.IsUtf16)
        {
            return true;
        }

        if (declared.IsUtf16)
        {
            declared = WhatwgEncoding.Utf8;
        }
        else if (declared == WhatwgEncoding.XUserDefined)
        {
            declared = WhatwgEncoding.Windows1252;
        }

        if (declared == _encoding)
        {
            Confidence = EncodingConfidence.Certain;
            return true;
        }

        if (_allAscii && IsAsciiCompatible(_encoding) && IsAsciiCompatible(declared))
        {
            _encoding = declared;
            Confidence = EncodingConfidence.Certain;
            return true;
        }

        return false;
    }

    private void Decode(bool final, ref char[] output, out int outputLength, CancellationToken cancellationToken)
    {
        outputLength = 0;
        int available = _length - _start;
        if (available == 0)
        {
            return;
        }

        if (_replaced)
        {
            _start = _length;
            return;
        }

        ReadOnlySpan<byte> span = _pending.AsSpan(_start, available);
        char[] buffer = ArrayPool<char>.Shared.Rent(Math.Max(available, 1));
        try
        {
            var map = new OffsetMap(0, _limits.MaxOffsetMapRuns);
            var sink = new DecodeSink(buffer, map, cancellationToken) { Partial = !final, AfterCarriageReturn = _afterCarriageReturn };
            Decoders.Decode(_encoding, span, sink, ref _iso2022);
            int text = sink.Length;
            int consumed = map.ByteLength;
            _replaced = _encoding.Kind == EncodingKind.Replacement;
            for (int i = 0; i < consumed && _allAscii; i++)
            {
                if (span[i] >= 0x80)
                {
                    _allAscii = false;
                }
            }

            _afterCarriageReturn = sink.AfterCarriageReturn;
            if (text > 0)
            {
                if (output.Length < text)
                {
                    output = new char[Math.Max(text, 256)];
                }

                Array.Copy(buffer, output, text);
                outputLength = text;
            }

            _start += consumed;
        }
        finally
        {
            ArrayPool<char>.Shared.Return(buffer);
        }
    }
}
