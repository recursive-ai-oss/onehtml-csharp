using System;
using System.Buffers;
using System.Diagnostics;
using System.Threading;
using RecursiveAI.OneHtml.Dom;
using RecursiveAI.OneHtml.Encodings;
using RecursiveAI.OneHtml.Mutation;

namespace RecursiveAI.OneHtml.Parsing;

/// <summary>What <see cref="IncrementalParser"/> stopped for.</summary>
public enum ParserStatus
{
    /// <summary>All the input given so far is used up (or, inside a script, everything the script wrote). Feed more, or call <see cref="IncrementalParser.End"/>.</summary>
    NeedMoreInput,

    /// <summary>The parser used the token or time budget it was given. Call <see cref="IncrementalParser.Resume"/> to go on.</summary>
    Yielded,

    /// <summary>
    /// A script element's end tag was read and the element was popped (HTML 13.2.6.4.8), just before "prepare the script
    /// element". <see cref="ParserResult.Script"/> is the element. The host prepares and runs it, then calls
    /// <see cref="IncrementalParser.Resume"/>.
    /// </summary>
    ScriptReady,

    /// <summary>The end of the document was reached and the stack of open elements is empty. The host runs "the end" steps.</summary>
    EndOfDocument,

    /// <summary>
    /// A <c>&lt;meta&gt;</c> declared an encoding that the bytes read so far cannot be switched to (HTML 13.2.3.5 "change the
    /// encoding"). The parser has stopped; the host starts a new parse of the same bytes with <see cref="ParserResult.Encoding"/>
    /// as <see cref="IncrementalParserOptions.OverrideEncoding"/>.
    /// </summary>
    EncodingChange,
}

/// <summary>The outcome of one call to <see cref="IncrementalParser"/>.</summary>
public readonly struct ParserResult
{
    internal ParserResult(ParserStatus status, MutableNode script, WhatwgEncoding? encoding)
    {
        Status = status;
        Script = script;
        Encoding = encoding;
    }

    /// <summary>Why the parser stopped.</summary>
    public ParserStatus Status { get; }

    /// <summary>
    /// The script element, for <see cref="ParserStatus.ScriptReady"/>; the null node otherwise. When a script moved it into another document
    /// while the parser was still reading it, this is its handle there, and the HTML Standard does not run it: compare its
    /// <see cref="MutableNode.Document"/> with <see cref="IncrementalParser.Document"/>.
    /// </summary>
    public MutableNode Script { get; }

    /// <summary>The declared encoding, for <see cref="ParserStatus.EncodingChange"/>; <see langword="null"/> otherwise.</summary>
    public WhatwgEncoding? Encoding { get; }
}

/// <summary>Options for <see cref="IncrementalParser"/>.</summary>
public sealed class IncrementalParserOptions
{
    /// <summary>The parser's scripting flag: whether <c>noscript</c> is raw text. Default <see langword="true"/>, since this parser exists to run scripts.</summary>
    public bool ScriptingEnabled { get; init; } = true;

    /// <summary>Whether <c>&lt;template shadowrootmode&gt;</c> attaches a shadow root. Default <see langword="true"/>, as for a navigated document.</summary>
    public bool DeclarativeShadowRoots { get; init; } = true;

    /// <summary>Input and tree bounds. Default <see cref="ParseLimits.Default"/>. <see cref="ParseLimits.MaxInputLength"/> counts every character fed or written.</summary>
    public ParseLimits? Limits { get; init; }

    /// <summary>The limits of the working document. Default: its defaults, except that one text node or attribute value may be as long as the input limit allows, since a page can hold a long run of text.</summary>
    public MutableDocumentOptions? DocumentOptions { get; init; }

    /// <summary>The transport <c>Content-Type</c>, for <see cref="IncrementalParser.Feed(ReadOnlySpan{byte}, CancellationToken)"/>.</summary>
    public string? ContentType { get; init; }

    /// <summary>The encoding when nothing else decides. Default windows-1252.</summary>
    public WhatwgEncoding? DefaultEncoding { get; init; }

    /// <summary>An encoding the host insists on; a byte order mark still wins. It makes the encoding certain.</summary>
    public WhatwgEncoding? OverrideEncoding { get; init; }

    /// <summary>
    /// How many bytes the <c>&lt;meta&gt;</c> prescan reads, and the parser waits for, before it chooses an encoding. Default 1024.
    /// It does not wait when a byte order mark, <see cref="OverrideEncoding"/> or the charset of <see cref="ContentType"/> decides.
    /// </summary>
    public int PrescanLimit { get; init; } = EncodingSniffer.DefaultPrescanLimit;

    /// <summary>The most tokens one call processes before it returns <see cref="ParserStatus.Yielded"/>. Zero (the default) means no limit.</summary>
    public int YieldAfterTokens { get; init; }

    /// <summary>The longest one call runs before it returns <see cref="ParserStatus.Yielded"/>, checked every 64 tokens. Zero (the default) means no limit.</summary>
    public TimeSpan YieldAfterTime { get; init; }

    /// <summary>How many scripts may be waiting at once, nested through <see cref="IncrementalParser.Write(ReadOnlySpan{char}, CancellationToken)"/>. Default 64.</summary>
    public int MaxScriptNesting { get; init; } = 64;

    /// <summary>The most characters scripts may write in all. Default 16,777,216.</summary>
    public long MaxWrittenCharacters { get; init; } = 16L * 1024 * 1024;
}

/// <summary>
/// An HTML parser that reads its input as it arrives, builds into a <see cref="MutableDocument"/>, stops at each script
/// and accepts <c>document.write</c> (HTML 13.2 with scripting, 8.4.3 "document.write()").
/// </summary>
/// <remarks>
/// <para>The parser makes the document's nodes the way the standard says a parser does, so the document's mutation hooks run for them and its
/// mutation observers get records, as for any other change. It never commits: the host commits the document when it chooses.
/// What a script did to the tree between two calls is what the next token is built into, which is the point of having the parser stop.</para>
/// <para>Calls are for one thread at a time, like the document. Typical use: <c>Feed</c> bytes as they arrive; on
/// <see cref="ParserStatus.ScriptReady"/> prepare and run the script (it may call <see cref="Write(ReadOnlySpan{char}, CancellationToken)"/>, which can
/// return another <c>ScriptReady</c> that is run first), then <see cref="Resume"/>; call <see cref="End"/> when the input ends.</para>
/// </remarks>
public sealed class IncrementalParser
{
    private readonly IncrementalParserOptions _options;
    private readonly ParseLimits _limits;
    private readonly MutableDocument _doc;
    private readonly HtmlTokenizer _tz;
    private readonly TreeBuilder _tb;
    private StreamDecoder? _decoder;
    private char[] _decoded = new char[1024];
    private bool _ended;
    private bool _finished;
    private bool _faulted;
    private bool _yielded;
    private bool _afterCarriageReturn;
    private int _level;
    private long _written;
    private WhatwgEncoding? _encodingChange;
    private readonly bool _scriptCreated;
    private bool _aborted;

    /// <summary>Starts a parse into a new, empty working document.</summary>
    /// <param name="options">Options; <see langword="null"/> for the defaults.</param>
    public IncrementalParser(IncrementalParserOptions? options = null)
        : this(options ?? new IncrementalParserOptions(), null, false)
    {
    }

    /// <summary>A parser for a document that exists already (the one <see cref="DocumentInput.Open"/> makes): it builds into the document's empty root.</summary>
    internal IncrementalParser(IncrementalParserOptions options, MutableDocument? document, bool scriptCreated)
    {
        _options = options;
        _limits = _options.Limits ?? ParseLimits.Default;
        _scriptCreated = scriptCreated;
        _doc = document ?? MutableDocument.CreateForParser(_options.DocumentOptions ?? new MutableDocumentOptions { MaxValueLength = _limits.MaxInputLength, FragmentLimits = _limits }, _options.ScriptingEnabled);
        _tz = new HtmlTokenizer(_limits) { HasPageSource = !scriptCreated };
        var parse = new ParseOptions { ScriptingEnabled = _options.ScriptingEnabled, DeclarativeShadowRoots = _options.DeclarativeShadowRoots, Limits = _limits };
        _tb = new TreeBuilder(_doc, _tz, parse, _limits)
        {
            OnMetaEncoding = OnMetaEncoding,
        };
    }

    /// <summary>The document being built. It is the same object for the whole parse and is usable (and editable) between calls.</summary>
    public MutableDocument Document => _doc;

    /// <summary>
    /// The encoding the bytes are decoded with (the document's "character set", DOM 4.5), or <see langword="null"/> while there is none.
    /// It is <see langword="null"/> until it is decided: at the first bytes when a byte order mark,
    /// <see cref="IncrementalParserOptions.OverrideEncoding"/> or <see cref="IncrementalParserOptions.ContentType"/> decides, else after
    /// <see cref="IncrementalParserOptions.PrescanLimit"/> bytes or at <see cref="End"/>. A <c>&lt;meta&gt;</c> may change a tentative one while
    /// parsing goes on. After <see cref="ParserStatus.EncodingChange"/> it stays the one the bytes were decoded with; the new one is in
    /// <see cref="ParserResult.Encoding"/>.
    /// </summary>
    /// <remarks>
    /// A parser that was given no bytes (one fed with text, one <see cref="DocumentInput.Open"/> made, or one ended without any
    /// <see cref="Feed(ReadOnlySpan{byte}, CancellationToken)"/>) decides no encoding and stays <see langword="null"/>: the document keeps the one
    /// it has, which is UTF-8 when nothing set it (DOM 4.5).
    /// </remarks>
    public WhatwgEncoding? Encoding => _decoder is { Sniffed: true } decoder ? decoder.Encoding : null;

    /// <summary>How many scripts are waiting for <see cref="Resume"/>: the script nesting level of HTML 13.2.6.4.8.</summary>
    public int ScriptNestingLevel => _level;

    /// <summary>True once <see cref="ParserStatus.EndOfDocument"/> was returned, or the parser was aborted.</summary>
    public bool IsFinished => _finished;

    /// <summary>True for the parser <see cref="DocumentInput.Open"/> creates (HTML 8.4.2 "script-created parser"): it waits for <see cref="End"/> (document.close()) and always has an insertion point at the end of its input.</summary>
    public bool IsScriptCreated => _scriptCreated;

    /// <summary>True after <see cref="Abort"/>.</summary>
    public bool IsAborted => _aborted;

    /// <summary>True once <see cref="End"/> was called: the input has an explicit end.</summary>
    public bool IsEnded => _ended;

    /// <summary>
    /// Set by the host while a script it has prepared is the document's "pending parsing-blocking script": text written meanwhile is
    /// inserted but not parsed until <see cref="Resume"/> (HTML 8.4.3, document.write step 8). <see cref="Resume"/> clears it. Default false.
    /// </summary>
    public bool PendingParsingBlockingScript { get; set; }

    /// <summary>
    /// Gives the parser bytes. The encoding is chosen at once when it is certain, else after
    /// <see cref="IncrementalParserOptions.PrescanLimit"/> bytes or at <see cref="End"/>. Every token whose last byte is here is in the
    /// tree when the call returns, except text in a table, which waits for the token after it (HTML 13.2.6.4.10).
    /// </summary>
    /// <param name="bytes">The next bytes of the document.</param>
    /// <param name="cancellationToken">Checked once per token.</param>
    /// <exception cref="InvalidOperationException">The parser failed earlier, the input was ended, or characters were already fed.</exception>
    /// <exception cref="HtmlLimitExceededException">A limit was exceeded; the parser cannot be used afterwards.</exception>
    public ParserResult Feed(ReadOnlySpan<byte> bytes, CancellationToken cancellationToken = default)
    {
        Check(allowAfterEnd: false);
        try
        {
            return FeedBytes(bytes, final: false, cancellationToken);
        }
        catch (Exception e) when (Fault(e, cancellationToken))
        {
            throw;
        }
    }

    /// <summary>Gives the parser text (already decoded). Newlines are normalized as the standard says.</summary>
    /// <param name="text">The next characters of the document.</param>
    /// <param name="cancellationToken">Checked once per token.</param>
    /// <exception cref="InvalidOperationException">The parser failed earlier, the input was ended, or bytes were already fed.</exception>
    /// <exception cref="HtmlLimitExceededException">A limit was exceeded; the parser cannot be used afterwards.</exception>
    public ParserResult Feed(ReadOnlySpan<char> text, CancellationToken cancellationToken = default)
    {
        Check(allowAfterEnd: false);
        if (_decoder is not null)
        {
            throw new InvalidOperationException("Bytes were fed; feed bytes or characters, not both.");
        }

        try
        {
            AppendNormalized(text);
            return Run(cancellationToken);
        }
        catch (Exception e) when (Fault(e, cancellationToken))
        {
            throw;
        }
    }

    /// <summary>Says that no more input will come. The parser reads what is left as the standard says for the end of the input.</summary>
    /// <param name="cancellationToken">Checked once per token.</param>
    /// <exception cref="InvalidOperationException">The parser failed earlier.</exception>
    public ParserResult End(CancellationToken cancellationToken = default)
    {
        Check(allowAfterEnd: true);
        try
        {
            if (!_ended)
            {
                _ended = true;
                if (_decoder is not null)
                {
                    FeedBytes(default, final: true, cancellationToken);
                    if (_encodingChange is not null)
                    {
                        return Result(ParserStatus.EncodingChange);
                    }
                }
            }

            return Run(cancellationToken);
        }
        catch (Exception e) when (Fault(e, cancellationToken))
        {
            throw;
        }
    }

    /// <summary>
    /// Goes on after <see cref="ParserStatus.Yielded"/>, or after the script of the last <see cref="ParserStatus.ScriptReady"/> has run
    /// (HTML 13.2.6.4.8: the script nesting level goes down by one and the insertion point goes back to where it was).
    /// </summary>
    /// <param name="cancellationToken">Checked once per token.</param>
    /// <exception cref="InvalidOperationException">The parser failed earlier.</exception>
    public ParserResult Resume(CancellationToken cancellationToken = default)
    {
        Check(allowAfterEnd: true);
        try
        {
            if (_yielded)
            {
                _yielded = false;
            }
            else if (_level > 0)
            {
                _level--;
                _tz.PopInsertionPoint();
                PendingParsingBlockingScript = false;
            }

            return Run(cancellationToken);
        }
        catch (Exception e) when (Fault(e, cancellationToken))
        {
            throw;
        }
    }

    /// <summary>
    /// <c>document.write</c> for a script the parser is waiting on: inserts the text at the insertion point and parses it right away
    /// (HTML 8.4.3), stopping where the written text ends. A nested script ends the call with <see cref="ParserStatus.ScriptReady"/>.
    /// </summary>
    /// <param name="text">The markup.</param>
    /// <param name="cancellationToken">Checked once per token.</param>
    /// <exception cref="InvalidOperationException">No script is waiting (the insertion point is undefined, which makes <c>document.write</c> call <c>document.open</c>, which this parser does not do), or the parser failed.</exception>
    /// <exception cref="HtmlLimitExceededException">The write limits were exceeded; the parser cannot be used afterwards.</exception>
    public ParserResult Write(ReadOnlySpan<char> text, CancellationToken cancellationToken = default) => WriteCore(text, newline: false, cancellationToken);

    /// <summary>The same as <see cref="Write(ReadOnlySpan{char}, CancellationToken)"/> followed by a line feed (<c>document.writeln</c>).</summary>
    /// <param name="text">The markup.</param>
    /// <param name="cancellationToken">Checked once per token.</param>
    /// <exception cref="InvalidOperationException">No script is waiting, or the parser failed.</exception>
    /// <exception cref="HtmlLimitExceededException">The write limits were exceeded; the parser cannot be used afterwards.</exception>
    public ParserResult Writeln(ReadOnlySpan<char> text, CancellationToken cancellationToken = default) => WriteCore(text, newline: true, cancellationToken);

    /// <summary>
    /// HTML 13.2.8 "abort a parser": throws away the input that is waiting, discards what would have been added, pops every open element,
    /// and finishes the parser. Later calls do nothing and report <see cref="ParserStatus.EndOfDocument"/>. The "active parser was aborted"
    /// flag, readiness changes and the rest of "abort a document" belong to the host (see <see cref="DocumentInput"/>).
    /// </summary>
    /// <exception cref="InvalidOperationException">The parser failed earlier.</exception>
    public void Abort()
    {
        if (_faulted)
        {
            throw new InvalidOperationException("The parser failed earlier and cannot be used.");
        }

        if (_aborted)
        {
            return;
        }

        _aborted = true;
        _finished = true;
        _level = 0;
        _yielded = false;
        PendingParsingBlockingScript = false;
        _tz.Discard();
        _tb.AbortLive();
        ReleaseInput();
    }

    // The input is all in the tree and a host may keep the parser as long as the document: let go of the buffers that held it.
    private void ReleaseInput()
    {
        _tz.ReleaseBuffer();
        if (_decoded.Length > 1024)
        {
            _decoded = new char[1024];
        }
    }

    /// <summary>The explicit end of the input without running (document.close() with a pending parsing-blocking script).</summary>
    internal ParserResult MarkEnded()
    {
        _ended = true;
        return Result(ParserStatus.NeedMoreInput);
    }

    private ParserResult WriteCore(ReadOnlySpan<char> text, bool newline, CancellationToken cancellationToken)
    {
        Check(allowAfterEnd: true);
        if (_aborted)
        {
            return Result(ParserStatus.EndOfDocument);
        }

        if (_finished)
        {
            throw new InvalidOperationException("The document has ended; writing now would need document.open.");
        }

        if (_doc.ParserDynamicMarkupBlocked)
        {
            // HTML 8.4.3 step 2: a custom element constructor the parser is running may not write.
            throw new DomException(DomExceptionKind.InvalidStateError, "document.write is not allowed while the parser constructs a custom element.");
        }

        if (_level == 0 && !(_scriptCreated && !_ended))
        {
            throw new InvalidOperationException("The insertion point is undefined: no script is waiting and the parser has no open input, so document.write must go through DocumentInput.Write, which opens the document first.");
        }

        long total = _written + text.Length + (newline ? 1 : 0);
        if (total > _options.MaxWrittenCharacters)
        {
            _faulted = true;
            throw new HtmlLimitExceededException(nameof(IncrementalParserOptions.MaxWrittenCharacters), _options.MaxWrittenCharacters, total);
        }

        _written = total;
        if (_level == 0)
        {
            // A script-created parser: the insertion point is the end of its input (HTML 8.4.2, document open step 17).
            try
            {
                AppendNormalized(newline ? string.Concat(text, "\n").AsSpan() : text);
                return PendingParsingBlockingScript ? Result(ParserStatus.NeedMoreInput) : Run(cancellationToken);
            }
            catch (Exception e) when (Fault(e, cancellationToken))
            {
                throw;
            }
        }

        char[] copy = ArrayPool<char>.Shared.Rent(text.Length + 1);
        try
        {
            int n = Normalize(text, copy, carriage: false, out _);
            if (newline)
            {
                copy[n++] = '\n';
            }

            try
            {
                _tz.InsertAtInsertionPoint(copy.AsSpan(0, n));
            }
            catch
            {
                _faulted = true;
                throw;
            }
        }
        finally
        {
            ArrayPool<char>.Shared.Return(copy);
        }

        if (PendingParsingBlockingScript)
        {
            return Result(ParserStatus.NeedMoreInput);
        }

        try
        {
            return Run(cancellationToken);
        }
        catch (Exception e) when (Fault(e, cancellationToken))
        {
            throw;
        }
    }

    private void Check(bool allowAfterEnd)
    {
        if (_faulted)
        {
            throw new InvalidOperationException("The parser failed earlier and cannot be used.");
        }

        if (_ended && !allowAfterEnd)
        {
            throw new InvalidOperationException("The input was ended.");
        }
    }

    // An exception filter: marks the parser failed (a cancelled call leaves it usable) and lets the exception go on.
    private bool Fault(Exception e, CancellationToken cancellationToken)
    {
        if (!(e is OperationCanceledException && cancellationToken.IsCancellationRequested))
        {
            _faulted = true;
        }

        return false;
    }

    private ParserResult FeedBytes(ReadOnlySpan<byte> bytes, bool final, CancellationToken cancellationToken)
    {
        _decoder ??= new StreamDecoder(_options, _limits);
        _decoder.Push(bytes, final, ref _decoded, out int n, cancellationToken);
        _tb.MetaEncodingTentative = !_decoder.Sniffed || _decoder.Confidence == EncodingConfidence.Tentative;
        if (n > 0)
        {
            _tz.AppendInput(_decoded.AsSpan(0, n));
        }

        return final ? Result(ParserStatus.NeedMoreInput) : Run(cancellationToken);
    }

    private void AppendNormalized(ReadOnlySpan<char> text)
    {
        // Text without a carriage return, the usual case, goes to the tokenizer as it is: a copy of a whole document would be a large one.
        if (!_afterCarriageReturn && !text.Contains('\r'))
        {
            try
            {
                _tz.AppendInput(text);
            }
            catch
            {
                _faulted = true;
                throw;
            }

            return;
        }

        char[] copy = ArrayPool<char>.Shared.Rent(text.Length + 1);
        try
        {
            if (_afterCarriageReturn && text.Length > 0)
            {
                // The line feed of a carriage return that ended the previous piece is already in the input.
                if (text[0] == '\n')
                {
                    text = text[1..];
                }

                _afterCarriageReturn = false;
            }

            int n = Normalize(text, copy, carriage: false, out bool endsWithCr);
            _afterCarriageReturn = text.Length > 0 ? endsWithCr : _afterCarriageReturn;

            try
            {
                _tz.AppendInput(copy.AsSpan(0, n));
            }
            catch
            {
                _faulted = true;
                throw;
            }
        }
        finally
        {
            ArrayPool<char>.Shared.Return(copy);
        }
    }

    // HTML 13.2.3.5 "preprocessing the input stream": CR LF and a lone CR become LF.
    private static int Normalize(ReadOnlySpan<char> text, char[] destination, bool carriage, out bool endsWithCr)
    {
        _ = carriage;
        int n = 0;
        endsWithCr = false;
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (c == '\r')
            {
                destination[n++] = '\n';
                if (i + 1 < text.Length && text[i + 1] == '\n')
                {
                    i++;
                }
                else if (i + 1 == text.Length)
                {
                    endsWithCr = true;
                }
            }
            else
            {
                destination[n++] = c;
            }
        }

        return n;
    }

    private void OnMetaEncoding(WhatwgEncoding declared)
    {
        if (_decoder is null)
        {
            return;
        }

        if (!_decoder.TrySwitch(declared))
        {
            _encodingChange = declared.IsUtf16 ? WhatwgEncoding.Utf8 : declared == WhatwgEncoding.XUserDefined ? WhatwgEncoding.Windows1252 : declared;
            _tb.StopLive();
        }

        _tb.MetaEncodingTentative = _decoder.Confidence == EncodingConfidence.Tentative;
    }

    private ParserResult Result(ParserStatus status) => new(status, default, status == ParserStatus.EncodingChange ? _encodingChange : null);

    private ParserResult Run(CancellationToken cancellationToken)
    {
        if (_aborted)
        {
            return Result(ParserStatus.EndOfDocument);
        }

        if (_encodingChange is not null)
        {
            return Result(ParserStatus.EncodingChange);
        }

        if (_finished)
        {
            return Result(ParserStatus.EndOfDocument);
        }

        _tz.Final = _ended && !_tz.HasInsertionPoint;
        int budget = _options.YieldAfterTokens > 0 ? _options.YieldAfterTokens : int.MaxValue;
        long deadline = _options.YieldAfterTime > TimeSpan.Zero ? Stopwatch.GetTimestamp() + (long)(_options.YieldAfterTime.TotalSeconds * Stopwatch.Frequency) : 0;
        LiveStatus status = _tb.Pump(budget, deadline, out MutableNode script, cancellationToken);
        if (_encodingChange is not null)
        {
            return Result(ParserStatus.EncodingChange);
        }

        switch (status)
        {
            case LiveStatus.ScriptReady:
                if (_level + 1 > _options.MaxScriptNesting)
                {
                    _faulted = true;
                    throw new HtmlLimitExceededException(nameof(IncrementalParserOptions.MaxScriptNesting), _options.MaxScriptNesting, (long)_level + 1);
                }

                _level++;
                _tz.PushInsertionPoint();
                return new ParserResult(ParserStatus.ScriptReady, script, null);
            case LiveStatus.Yielded:
                _yielded = true;
                return Result(ParserStatus.Yielded);
            case LiveStatus.EndOfDocument:
                _finished = true;
                ReleaseInput();
                return Result(ParserStatus.EndOfDocument);
            default:
                return Result(ParserStatus.NeedMoreInput);
        }
    }
}
