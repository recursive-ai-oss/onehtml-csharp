using System;
using System.Buffers;
using System.Text;
using System.Threading;

namespace RecursiveAI.OneHtml.Encodings;

/// <summary>
/// Receives the code points a decoder produces, writes them as UTF-16, normalizes newlines and builds the
/// <see cref="OffsetMap"/>. Every decoder reports each unit with the number of input bytes it consumed.
/// </summary>
internal sealed class DecodeSink
{
    // A carriage return, which needs newline handling, and every byte at or above 0x80, which is not ASCII.
    private static readonly SearchValues<byte> s_runEnd = SearchValues.Create(CreateRunEnd());

    private readonly CancellationToken _cancellation;
    private int _ticks;

    public DecodeSink(char[] buffer, OffsetMap map, CancellationToken cancellation)
    {
        Chars = buffer;
        Map = map;
        _cancellation = cancellation;
    }

    public char[] Chars { get; }

    public int Length { get; private set; }

    public OffsetMap Map { get; }

    public int ErrorCount { get; private set; }

    /// <summary>More input may follow, so a character that the input ends inside is left undecoded instead of being an error.</summary>
    public bool Partial { get; init; }

    /// <summary>
    /// The last code point was a carriage return, so a line feed that comes next belongs to it. Set it to what the piece of
    /// input before ended with.
    /// </summary>
    public bool AfterCarriageReturn { get; set; }

    /// <summary>Emits one code point decoded from <paramref name="bytes"/> input bytes.</summary>
    public void Emit(int codePoint, int bytes)
    {
        Tick();

        // HTML 13.2.3.5 "Preprocessing the input stream": CR LF and a lone CR become one LF. The line feed after a
        // carriage return joins the carriage return's unit so the byte map stays exact.
        if (codePoint == '\r')
        {
            Chars[Length++] = '\n';
            Map.Add(bytes, 1, 1);
            AfterCarriageReturn = true;
            return;
        }

        if (codePoint == '\n' && AfterCarriageReturn)
        {
            AfterCarriageReturn = false;
            if (Length == 0)
            {
                // The carriage return was in the piece before.
                Map.Add(bytes, 0, 1);
            }
            else
            {
                Map.ExtendLast(bytes);
            }
            return;
        }

        AfterCarriageReturn = false;
        if (codePoint < 0x10000)
        {
            Chars[Length++] = (char)codePoint;
            Map.Add(bytes, 1, 1);
        }
        else
        {
            Chars[Length++] = (char)(0xD7C0 + (codePoint >> 10));
            Chars[Length++] = (char)(0xDC00 + (codePoint & 0x3FF));
            Map.Add(bytes, 2, 1);
        }
    }

    /// <summary>Emits two code points decoded together from <paramref name="bytes"/> input bytes (a Big5 pointer that maps to a pair).</summary>
    public void EmitPair(int first, int second, int bytes)
    {
        Tick();
        AfterCarriageReturn = false;
        Chars[Length++] = (char)first;
        Chars[Length++] = (char)second;
        Map.Add(bytes, 2, 1);
    }

    /// <summary>Emits U+FFFD for a decoding error that consumed <paramref name="bytes"/> input bytes.</summary>
    public void Error(int bytes)
    {
        Tick();
        ErrorCount++;
        AfterCarriageReturn = false;
        Chars[Length++] = '\uFFFD';
        Map.Add(bytes, 1, 1);
    }

    /// <summary>The input ended inside a character: an error at the end of the input, nothing while more may follow.</summary>
    public void Truncated(int bytes)
    {
        if (!Partial)
        {
            Error(bytes);
        }
    }

    /// <summary>Records input bytes that produce no text (an ISO-2022-JP escape sequence).</summary>
    public void Skip(int bytes) => Map.Add(bytes, 0, 1);

    /// <summary>
    /// Copies the leading run of ASCII bytes that need no newline handling and returns how many were copied.
    /// Stops before a carriage return, which <see cref="Emit"/> must see.
    /// </summary>
    public int AppendAscii(ReadOnlySpan<byte> source)
    {
        if (AfterCarriageReturn || source.IsEmpty)
        {
            return 0;
        }

        Tick();

        // Look only as far as the first byte that ends the run (a carriage return or a non-ASCII byte), so a call
        // costs the length of its run rather than the length of the input behind it. Converting the whole remainder
        // and cutting it at the first carriage return made every call of a CRLF document cost the rest of the file.
        int stop = source.IndexOfAny(s_runEnd);
        ReadOnlySpan<byte> run = stop >= 0 ? source[..stop] : source;
        if (run.IsEmpty)
        {
            return 0;
        }

        Span<char> destination = Chars.AsSpan(Length);
        Ascii.ToUtf16(run, destination, out int written);
        if (written == 0)
        {
            return 0;
        }

        Length += written;
        Map.Add(1, 1, written);
        return written;
    }

    private static byte[] CreateRunEnd()
    {
        var bytes = new byte[129];
        bytes[0] = (byte)'\r';
        for (int i = 0; i < 128; i++)
        {
            bytes[i + 1] = (byte)(0x80 + i);
        }

        return bytes;
    }

    private void Tick()
    {
        if ((++_ticks & 0xFFFF) == 0)
        {
            _cancellation.ThrowIfCancellationRequested();
        }
    }
}
