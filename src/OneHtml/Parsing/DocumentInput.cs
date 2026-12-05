using System;
using System.Threading;
using RecursiveAI.OneHtml.Mutation;

namespace RecursiveAI.OneHtml.Parsing;

/// <summary>
/// The parts of the HTML Standard's "document open steps" (8.4.2) that belong to a browsing context rather than to a parser. A host
/// overrides what it has; every member does nothing, or says "no", by default. <see cref="DocumentInput"/> calls them in the order of the standard.
/// </summary>
public class DocumentOpenHost
{
    /// <summary>Whether the document is an XML document (steps 1 of open, close and write): then they throw <c>InvalidStateError</c>. Default false.</summary>
    /// <param name="document">The document.</param>
    public virtual bool IsXmlDocument(MutableDocument document) => false;

    /// <summary>
    /// Step 3 and 4 of open: the entry settings object's document must have the same origin as <paramref name="document"/>. The host throws
    /// its <c>SecurityError</c> from here when it does not. Default: nothing.
    /// </summary>
    /// <param name="document">The document being opened.</param>
    public virtual void CheckSameOrigin(MutableDocument document)
    {
    }

    /// <summary>Step 8: stop loading the node navigable when it has an ongoing navigation. Default: nothing.</summary>
    /// <param name="document">The document being opened.</param>
    public virtual void StopLoading(MutableDocument document)
    {
    }

    /// <summary>
    /// Steps 9 and 10: erase all event listeners and handlers of every shadow-including inclusive descendant of the document and, when the
    /// document is the window's document, of the window. Runs before the document's children are replaced. Default:
    /// <see cref="MutableDocument.EraseAllEventListeners"/> for the document and its <see cref="MutableDocument.EventWindow"/>.
    /// </summary>
    /// <param name="document">The document being opened.</param>
    public virtual void EraseEventListeners(MutableDocument document) => document.EraseAllEventListeners(includeWindow: true);

    /// <summary>Step 11, after the active parser was aborted: the host's part of "abort a parser" (readiness "interactive", then "complete"). Default: nothing.</summary>
    /// <param name="document">The document being opened.</param>
    /// <param name="aborted">The parser that was aborted.</param>
    public virtual void ParserAborted(MutableDocument document, IncrementalParser aborted)
    {
    }

    /// <summary>Step 13: when the document is fully active, run the URL and history update steps with the entry document's URL. Default: nothing.</summary>
    /// <param name="document">The document being opened.</param>
    public virtual void UpdateUrlAndHistory(MutableDocument document)
    {
    }

    /// <summary>Steps 14 and 15: set "is initial about:blank" to false, and the iframe's "mute iframe load" flag if its load is in progress. Default: nothing.</summary>
    /// <param name="document">The document being opened.</param>
    public virtual void ClearInitialAboutBlank(MutableDocument document)
    {
    }

    /// <summary>Step 19, with the new parser in place: update the current document readiness to "loading". Default: nothing.</summary>
    /// <param name="document">The document that was opened.</param>
    /// <param name="parser">The script-created parser that now belongs to it.</param>
    public virtual void Opened(MutableDocument document, IncrementalParser parser)
    {
    }
}

/// <summary>
/// The document-level state and algorithms of HTML 8.4: <c>document.open()</c>, <c>document.close()</c>, <c>document.write()</c> and
/// <c>document.writeln()</c> when there may be no active parser. One instance belongs to one <see cref="MutableDocument"/>.
/// </summary>
/// <remarks>
/// <para>It holds what the standard keeps on the Document: the active parser, "active parser was aborted", the unload counter (the
/// standard's current name for what its tests call "ignore-opens-during-unload"), the ignore-destructive-writes counter, and, through the
/// document's custom element registry, the throw-on-dynamic-markup-insertion counter. The URL, history, navigation, readiness, event listener
/// and origin parts are the host's: <see cref="DocumentOpenHost"/>. See <c>docs/incremental-parser.md</c> for the list.</para>
/// <para>Replacing the document's children uses the ordinary removal steps, so hooks, mutation records and live range updates see the removals.
/// The parser it creates is a script-created parser: it takes <see cref="IncrementalParser.Write(ReadOnlySpan{char}, CancellationToken)"/> at once, and
/// finishes when <see cref="Close"/> is called.</para>
/// </remarks>
public sealed class DocumentInput
{
    private readonly IncrementalParserOptions _options;
    private readonly DocumentOpenHost _host;
    private IncrementalParser? _active;

    /// <summary>Starts the document-level state for a document that has no parser yet (an <c>about:blank</c> document, for instance).</summary>
    /// <param name="document">The document. Its root must be a document node.</param>
    /// <param name="options">Options for the parsers <see cref="Open"/> creates (only the parse flags and limits matter); <see langword="null"/> for the defaults.</param>
    /// <param name="host">The host's steps; <see langword="null"/> for none.</param>
    /// <exception cref="ArgumentNullException"><paramref name="document"/> is null.</exception>
    public DocumentInput(MutableDocument document, IncrementalParserOptions? options = null, DocumentOpenHost? host = null)
    {
        ArgumentNullException.ThrowIfNull(document);
        Document = document;
        _options = options ?? new IncrementalParserOptions();
        _host = host ?? new DocumentOpenHost();
    }

    /// <summary>Starts the state for the document a navigation parser builds; <paramref name="parser"/> becomes the active parser (and is not script-created).</summary>
    /// <param name="parser">The parser of the navigation.</param>
    /// <param name="options">Options for the parsers <see cref="Open"/> creates; <see langword="null"/> for the defaults.</param>
    /// <param name="host">The host's steps; <see langword="null"/> for none.</param>
    /// <exception cref="ArgumentNullException"><paramref name="parser"/> is null.</exception>
    public DocumentInput(IncrementalParser parser, IncrementalParserOptions? options = null, DocumentOpenHost? host = null)
        : this((parser ?? throw new ArgumentNullException(nameof(parser))).Document, options, host) => _active = parser;

    /// <summary>The document.</summary>
    public MutableDocument Document { get; }

    /// <summary>
    /// The document's active parser, or <see langword="null"/> when it has none (it ended, was aborted or was never made). A parser that
    /// has read its last token is no longer active.
    /// </summary>
    public IncrementalParser? ActiveParser => _active is { IsFinished: false } ? _active : null;

    /// <summary>The standard's "active parser was aborted": true after <see cref="AbortDocument"/> aborted a parser. While true, open and write do nothing. Initially false.</summary>
    public bool ActiveParserWasAborted { get; set; }

    /// <summary>The standard's "unload counter" (the name WPT uses is "ignore-opens-during-unload counter"): while above zero, open and write do nothing. The host raises it around the unload events. Initially 0.</summary>
    public int IgnoreOpensDuringUnloadCounter { get; set; }

    /// <summary>The standard's "ignore-destructive-writes counter": while above zero a write with no insertion point does nothing (the host raises it around the script of a parser-blocking external script being fetched in a particular case). Initially 0.</summary>
    public int IgnoreDestructiveWritesCounter { get; set; }

    /// <summary>The document's throw-on-dynamic-markup-insertion counter, which the custom element registry raises around a constructor the parser runs. While above zero open, close and write throw <c>InvalidStateError</c>.</summary>
    public int ThrowOnDynamicMarkupInsertionCounter
    {
        get => Document.CustomElements.ThrowOnDynamicMarkupInsertionCounter;
        set => Document.CustomElements.ThrowOnDynamicMarkupInsertionCounter = value;
    }

    /// <summary>
    /// Whether the insertion point is defined (HTML 13.2.4): the active parser is running a script, or is a script-created parser whose input has not been closed.
    /// </summary>
    public bool InsertionPointDefined => ActiveParser is { } p && (p.ScriptNestingLevel > 0 || (p.IsScriptCreated && !p.IsEnded));

    /// <summary>Makes <paramref name="parser"/> the active parser (for a navigation: the parser that builds this document). The previous one is dropped, not aborted.</summary>
    /// <param name="parser">A parser whose <see cref="IncrementalParser.Document"/> is this document.</param>
    /// <exception cref="ArgumentException">The parser builds another document.</exception>
    public void Attach(IncrementalParser parser)
    {
        ArgumentNullException.ThrowIfNull(parser);
        if (!ReferenceEquals(parser.Document, Document))
        {
            throw new ArgumentException("The parser builds another document.", nameof(parser));
        }

        _active = parser;
    }

    /// <summary>
    /// "Abort a document" for the parser part (HTML 7.4.3): sets "active parser was aborted" and aborts the active parser, if any. The rest
    /// (unloading, readiness, stopping loads) is the host's.
    /// </summary>
    public void AbortDocument()
    {
        if (ActiveParser is { } p)
        {
            ActiveParserWasAborted = true;
            p.Abort();
        }
    }

    /// <summary>
    /// The document open steps (HTML 8.4.2). Returns the new script-created parser, or <see langword="null"/> when a step says "return document" and
    /// nothing changed: the active parser is running a script, the unload counter is above zero, or the active parser was aborted.
    /// </summary>
    /// <returns>The new parser, which is also <see cref="ActiveParser"/>.</returns>
    /// <exception cref="DomException"><c>InvalidStateError</c> for an XML document or while the throw-on-dynamic-markup-insertion counter is above zero; whatever <see cref="DocumentOpenHost.CheckSameOrigin"/> throws.</exception>
    public IncrementalParser? Open()
    {
        if (_host.IsXmlDocument(Document))
        {
            throw new DomException(DomExceptionKind.InvalidStateError, "document.open() on an XML document.");
        }

        if (ThrowOnDynamicMarkupInsertionCounter > 0)
        {
            throw new DomException(DomExceptionKind.InvalidStateError, "document.open() while the parser runs a custom element constructor.");
        }

        _host.CheckSameOrigin(Document);
        if (ActiveParser is { ScriptNestingLevel: > 0 } || IgnoreOpensDuringUnloadCounter > 0 || ActiveParserWasAborted)
        {
            return null;
        }

        _host.StopLoading(Document);
        _host.EraseEventListeners(Document);
        if (ActiveParser is { } old)
        {
            old.Abort();
            _host.ParserAborted(Document, old);
        }

        Document.ParserReplaceAllWithNull();
        _host.UpdateUrlAndHistory(Document);
        _host.ClearInitialAboutBlank(Document);
        Document.ParserSetDoctype(QuirksMode.NoQuirks, string.Empty, string.Empty);
        var parser = new IncrementalParser(_options, Document, scriptCreated: true);
        _active = parser;
        _host.Opened(Document, parser);
        return parser;
    }

    /// <summary>
    /// The document close steps (HTML 8.4.3): ends the script-created parser's input and runs it to the end, or until a script. Does nothing and
    /// returns <see cref="ParserStatus.NeedMoreInput"/> when the document has no script-created parser. A <see cref="ParserStatus.ScriptReady"/> result is handled as for <see cref="IncrementalParser.End"/>.
    /// </summary>
    /// <param name="cancellationToken">Checked once per token.</param>
    /// <exception cref="DomException"><c>InvalidStateError</c> for an XML document or while the throw-on-dynamic-markup-insertion counter is above zero.</exception>
    public ParserResult Close(CancellationToken cancellationToken = default)
    {
        if (_host.IsXmlDocument(Document))
        {
            throw new DomException(DomExceptionKind.InvalidStateError, "document.close() on an XML document.");
        }

        if (ThrowOnDynamicMarkupInsertionCounter > 0)
        {
            throw new DomException(DomExceptionKind.InvalidStateError, "document.close() while the parser runs a custom element constructor.");
        }

        if (ActiveParser is not { IsScriptCreated: true } p)
        {
            return default;
        }

        // The explicit end of input goes in; with a pending parsing-blocking script the parser does not run until the host resumes it.
        return p.PendingParsingBlockingScript ? p.MarkEnded() : p.End(cancellationToken);
    }

    /// <summary>The document write steps (HTML 8.4.3) for <c>document.write()</c>.</summary>
    /// <param name="text">The strings the script passed, joined.</param>
    /// <param name="cancellationToken">Checked once per token.</param>
    /// <returns>The parser's result; <see cref="ParserStatus.NeedMoreInput"/> with a null script when the write was ignored or only inserted.</returns>
    /// <exception cref="DomException"><c>InvalidStateError</c> for an XML document or while the throw-on-dynamic-markup-insertion counter is above zero.</exception>
    public ParserResult Write(ReadOnlySpan<char> text, CancellationToken cancellationToken = default) => WriteCore(text, false, cancellationToken);

    /// <summary>The document write steps for <c>document.writeln()</c>: the text and a line feed.</summary>
    /// <param name="text">The strings the script passed, joined.</param>
    /// <param name="cancellationToken">Checked once per token.</param>
    /// <returns>As for <see cref="Write"/>.</returns>
    /// <exception cref="DomException"><c>InvalidStateError</c> for an XML document or while the throw-on-dynamic-markup-insertion counter is above zero.</exception>
    public ParserResult Writeln(ReadOnlySpan<char> text, CancellationToken cancellationToken = default) => WriteCore(text, true, cancellationToken);

    private ParserResult WriteCore(ReadOnlySpan<char> text, bool lineFeed, CancellationToken cancellationToken)
    {
        if (_host.IsXmlDocument(Document))
        {
            throw new DomException(DomExceptionKind.InvalidStateError, "document.write() on an XML document.");
        }

        if (ThrowOnDynamicMarkupInsertionCounter > 0)
        {
            throw new DomException(DomExceptionKind.InvalidStateError, "document.write() while the parser runs a custom element constructor.");
        }

        if (ActiveParserWasAborted)
        {
            return default;
        }

        if (!InsertionPointDefined)
        {
            if (IgnoreOpensDuringUnloadCounter > 0 || IgnoreDestructiveWritesCounter > 0)
            {
                return default;
            }

            if (Open() is null)
            {
                return default;
            }
        }

        IncrementalParser parser = ActiveParser!;
        return lineFeed ? parser.Writeln(text, cancellationToken) : parser.Write(text, cancellationToken);
    }
}
