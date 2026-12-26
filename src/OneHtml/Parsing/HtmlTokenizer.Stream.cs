using System;
using System.Threading;

namespace RecursiveAI.OneHtml.Parsing;

// Streaming input for the incremental parser. The tokenizer reads text[0.._slen). Input arrives at the end of the
// buffer (_sphys); text written by a script goes in at the insertion point, which is the end of what the tokenizer
// may read (_slen) while a script runs. A token that the buffer ends inside of is not produced: the tokenizer goes
// back to where the token started and waits for more input, so a token never depends on how input was split.
public sealed partial class HtmlTokenizer
{
    private int[] _insertion = [];
    private int _insertionCount;

    // Where the unread input stops being text a script wrote. Written text only ever goes in front of what is left of the
    // page source, so the buffer from _pos is written text up to here and page source after it.
    private int _writtenEnd;

    // Line and column (both from 0) in the page source of the source character at _countedTo, the first one not yet
    // counted. Counting happens when a position is asked for and before read text leaves the buffer, so the source
    // is not kept. _countedTo is never before _writtenEnd, so written text is never counted.
    private int _countedTo;
    private int _line;
    private int _column;

    /// <summary>False when all input comes from a script (a document opened by <c>document.open</c>), which has no positions.</summary>
    internal bool HasPageSource { get; init; } = true;

    /// <summary>
    /// The line and column in the page source (both from 1, the column in UTF-16 code units) of the character at
    /// <paramref name="textStart"/>, for the current token starting at <paramref name="tokenStart"/>; false when a script
    /// wrote the token's start. Calls must not go back in the source.
    /// </summary>
    internal bool TryGetPagePosition(int tokenStart, int textStart, out int line, out int column)
    {
        line = column = 0;
        if (!HasPageSource || tokenStart < _writtenEnd)
        {
            return false;
        }

        CountTo(textStart);
        line = _line + 1;
        column = _column + 1;
        return true;
    }

    // Counts the lines of the page source up to the buffer index `end`. Newlines are already line feeds here.
    private void CountTo(int end)
    {
        if (end <= _countedTo || !HasPageSource)
        {
            return;
        }

        ReadOnlySpan<char> span = _sbuf.AsSpan(_countedTo, end - _countedTo);
        int last = span.LastIndexOf('\n');
        if (last < 0)
        {
            _column += span.Length;
        }
        else
        {
            _line += span[..(last + 1)].Count('\n');
            _column = span.Length - last - 1;
        }

        _countedTo = end;
    }

    private ReadOnlySpan<char> Text => _text is not null ? _text : new ReadOnlySpan<char>(_sbuf, 0, _slen);

    private int TextLength => _text is not null ? _text.Length : _slen;

    /// <summary>Characters the tokenizer may still read, including a partly read token.</summary>
    internal int Pending => _slen - _pos;

    /// <summary>The text the current token's offsets refer to; valid until the next change to the input.</summary>
    internal ReadOnlySpan<char> TextView => Text;

    /// <summary>True when the input has ended: a token cut off by the end of the input is then produced as the standard says.</summary>
    internal bool Final
    {
        get => _final;
        set
        {
            // Run sets this on every call; only a change may end the wait for a long token to grow.
            if (_final != value)
            {
                _final = value;
                ResetBackoff();
            }
        }
    }

    /// <summary>True while a script's insertion point is in force.</summary>
    internal bool HasInsertionPoint => _insertionCount > 0;

    /// <summary>The total characters taken in so far, fed and written.</summary>
    internal long StreamTotal => _streamTotal;

    /// <summary>Throws away everything buffered and every insertion point (HTML "abort a parser"); the tokenizer then reads nothing more.</summary>
    internal void Discard()
    {
        _pos = _slen = _sphys = 0;
        _writtenEnd = _countedTo = 0;
        _insertionCount = 0;
        ResetBackoff();
        _final = true;
        _state = State.Eof;
    }

    /// <summary>Lets go of the input buffer of a tokenizer that reads nothing more.</summary>
    internal void ReleaseBuffer()
    {
        Discard();
        _sbuf = [];
    }

    /// <summary>Adds input after everything already buffered.</summary>
    internal void AppendInput(ReadOnlySpan<char> text)
    {
        if (text.Length == 0)
        {
            return;
        }

        ChargeInput(text.Length);
        EnsureRoom(text.Length);
        text.CopyTo(_sbuf.AsSpan(_sphys));
        _sphys += text.Length;
        if (_insertionCount == 0)
        {
            _slen = _sphys;
        }
    }

    private void ChargeInput(int count)
    {
        long total = _streamTotal + count;
        if (total > _streamMax)
        {
            throw new HtmlLimitExceededException(nameof(ParseLimits.MaxInputLength), _streamMax, total);
        }

        _streamTotal = total;
    }

    // Makes room for `extra` more characters at the end, dropping the text already read when that frees enough.
    private void EnsureRoom(int extra)
    {
        char[] buf = _sbuf!;
        if ((long)_sphys + extra <= buf.Length)
        {
            return;
        }

        int live = _sphys - _pos;
        long needed = (long)live + extra;
        if (needed > Array.MaxLength)
        {
            throw new HtmlLimitExceededException(nameof(ParseLimits.MaxInputLength), Array.MaxLength, needed);
        }

        char[] target = buf;
        if (needed * 2 > buf.Length)
        {
            // An append larger than the whole buffer (a host that has all of the document) gets little more than it needs, not twice as much.
            long size = extra > buf.Length ? needed + (needed / 8) : needed * 2;
            target = new char[(int)Math.Min(Math.Max(size, 256), Array.MaxLength)];
        }

        int shift = _pos;
        CountTo(shift);
        _writtenEnd = Math.Max(0, _writtenEnd - shift);
        _countedTo = Math.Max(0, _countedTo - shift);
        Array.Copy(buf, shift, target, 0, live);
        for (int i = 0; i < _insertionCount; i++)
        {
            _insertion[i] -= shift;
        }

        _slen -= shift;
        _sphys -= shift;
        _pos = 0;
        _sbuf = target;
    }

    /// <summary>
    /// Makes the insertion point the tokenizer's position: what is buffered after it is held back until
    /// <see cref="PopInsertionPoint"/>, and <see cref="InsertAtInsertionPoint"/> puts text there.
    /// </summary>
    internal void PushInsertionPoint()
    {
        if (_insertionCount == _insertion.Length)
        {
            Array.Resize(ref _insertion, Math.Max(4, _insertionCount * 2));
        }

        _insertion[_insertionCount++] = _slen;
        _slen = _pos;
        ResetBackoff();
    }

    /// <summary>Restores the insertion point that was in force before the matching <see cref="PushInsertionPoint"/>.</summary>
    internal void PopInsertionPoint()
    {
        _slen = _insertion[--_insertionCount];
        ResetBackoff();
    }

    /// <summary>
    /// Puts text in front of the insertion point, where the next character to read is. The unread characters before the
    /// insertion point (a token that was cut off) move back into the space the tokenizer has already read, so the cost
    /// is the size of the text written plus that partial token, not the size of what follows.
    /// </summary>
    internal void InsertAtInsertionPoint(ReadOnlySpan<char> text)
    {
        int k = text.Length;
        if (k == 0)
        {
            return;
        }

        ChargeInput(k);
        char[] buf = _sbuf!;

        // The new text may take the place of source already read.
        CountTo(_pos);
        if (_pos >= k)
        {
            Array.Copy(buf, _pos, buf, _pos - k, _slen - _pos);
            text.CopyTo(buf.AsSpan(_slen - k));
            _writtenEnd = Math.Max(_writtenEnd, _slen);
            _pos -= k;
            LookAgainIfUnclassified();
            return;
        }

        int pending = _slen - _pos;
        int rest = _sphys - _slen;
        long total = (long)pending + k + rest;
        long front = Math.Max(k, total / 2 + 16);
        long size = front + total + 16;
        if (size > Array.MaxLength)
        {
            throw new HtmlLimitExceededException(nameof(ParseLimits.MaxInputLength), Array.MaxLength, size);
        }

        var target = new char[(int)size];
        int f = (int)front;
        Array.Copy(buf, _pos, target, f, pending);
        text.CopyTo(target.AsSpan(f + pending));
        Array.Copy(buf, _slen, target, f + pending + k, rest);
        int delta = f + pending + k - _slen;
        for (int i = 0; i < _insertionCount; i++)
        {
            _insertion[i] += delta;
        }

        _writtenEnd = _writtenEnd > _slen ? _writtenEnd + delta : f + pending + k;
        _countedTo = Math.Max(_countedTo + delta, _writtenEnd);
        _pos = f;
        _slen = f + pending + k;
        _sphys = _slen + rest;
        _sbuf = target;
        LookAgainIfUnclassified();
    }

    /// <summary>
    /// Reads the next token of streaming input. Returns false, with the tokenizer where it was, when the buffered
    /// input ends inside the next token (or inside something that decides where it ends) and the input is not final.
    /// </summary>
    internal bool TryNext(CancellationToken cancellationToken)
    {
        if (_final)
        {
            Next(cancellationToken);
            return true;
        }

        int pending = _slen - _pos;
        if (pending < _backoffUntil && !TerminatorArrived())
        {
            return false;
        }

        int pos0 = _pos;
        State state0 = _state;
        _needMore = false;
        Next(cancellationToken);
        if (_needMore || _state == State.Eof)
        {
            _pos = pos0;
            _state = state0;
            _kind = HtmlTokenKind.None;
            _needMore = false;
            BackOff(pending);
            return false;
        }

        ResetBackoff();
        return true;
    }

    // The characters before p are text; the construct at p cannot be decided until more input arrives.
    private bool NeedMoreAt(int runStart, int p)
    {
        if (p > runStart)
        {
            return Flush(runStart, p);
        }

        _needMore = true;
        return true;
    }
}
