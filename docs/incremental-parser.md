# The incremental parser

`IncrementalParser` (namespace `RecursiveAI.OneHtml.Parsing`) is the HTML parser of HTML 13.2 for a host that runs scripts: it reads input as it arrives, builds into a [`MutableDocument`](mutable-document.md), stops at each script so the host can prepare and run it, and takes `document.write` input at the insertion point (HTML 8.4.3). `Document.Parse` is unchanged and stays the way to parse a complete input.

This page is normative for the behaviour the standard leaves open, so that another implementation can reproduce it.

## 1. Use

```csharp
var parser = new IncrementalParser(new IncrementalParserOptions { ContentType = "text/html; charset=utf-8" });
ParserResult r = parser.Feed(bytes);                  // or Feed(ReadOnlySpan<char>)
while (r.Status is ParserStatus.ScriptReady or ParserStatus.Yielded)
{
    if (r.Status == ParserStatus.ScriptReady) { /* prepare and run r.Script; it may call parser.Write(...) */ }
    r = parser.Resume();
}
r = parser.End();                                      // then the same loop, until EndOfDocument
parser.Document.Commit();                              // the host commits; the parser never does
```

| Member | Meaning |
|---|---|
| `Feed(bytes)`, `Feed(chars)` | Give input. A parser takes bytes or characters, not both. |
| `End()` | The input has ended. |
| `Resume()` | Go on after `Yielded`, or after the script of the last `ScriptReady` has run. |
| `Write(text)`, `Writeln(text)` | `document.write` / `writeln` for a waiting script. |
| `ScriptNestingLevel` | Scripts waiting for `Resume` (HTML 13.2.6.4.8). |
| `PendingParsingBlockingScript` | Set by the host while a prepared script is the document's pending parsing-blocking script. |
| `Document` | The `MutableDocument` being built. |

Results:

- `NeedMoreInput`: everything given is used up. Inside a script, "given" means what the script wrote.
- `Yielded`: a budget ended the call (`YieldAfterTokens`, `YieldAfterTime`, checked every 64 tokens). `Resume()` continues.
- `ScriptReady(script)`: at the end tag of a script element in the "text" insertion mode (HTML 13.2.6.4.8), or of an SVG `script` in foreign content (13.2.6.5), after the element was popped and the insertion mode restored, and before "prepare the script element". The text after the end tag has not been parsed. The host runs the microtask checkpoint the standard asks for (when its JavaScript execution context stack is empty), prepares the script and runs it if it is ready, then calls `Resume()`; if the script is a pending parsing-blocking script, the host sets `PendingParsingBlockingScript` and calls `Resume()` when the script and the style sheets that block scripts are ready.
- `EndOfDocument`: the end of the input was reached and every open element closed. The host runs "the end" steps. A script element still open at the end of the input is popped without being reported, so the host must treat such a script as "already started".
- `EncodingChange(encoding)`: see 4.

A call can throw `HtmlLimitExceededException` (input, nesting, write limits, the parse limits of `ParseLimits`), `DomException` (a limit of the working document), `InvalidOperationException` (a call in a state that cannot take it) and `OperationCanceledException` (the parser stays usable). After any other exception the parser is failed and every later call throws `InvalidOperationException`.

## 2. Script nesting, the insertion point and `Write`

The tokenizer reads from a buffer, `0 .. limit`. With no script waiting the limit is the end of everything given. `ScriptReady` increments the nesting level and pushes the limit, then sets the limit to the tokenizer's position: the **insertion point** is "just before the next input character" and nothing after it is read. `Write` puts the text in front of the insertion point, parses it at once and stops where the written text ends: the result is `NeedMoreInput`, or `ScriptReady` for a script inside the written text, which increments the level again and moves the insertion point to after that script's end tag, so what the nested script writes goes before the rest of the earlier write. `Resume()` pops the level and restores the previous limit ("let the insertion point have the value of the old insertion point"), and parsing goes on with what is left, a half-read token included. Calls to `Feed` while a script waits are held and read after the last `Resume`.

Rules:

- `Write` with no script waiting (nesting level zero) throws `InvalidOperationException`: the insertion point would be undefined, so `document.write` would call `document.open`, which this parser does not do. The same after `EndOfDocument`.
- While `PendingParsingBlockingScript` is true `Write` inserts and does not parse (HTML 8.4.3, `document.write` step 8); `Resume()` clears it.
- Written text is preprocessed like the input (CR LF and CR become LF); a CR that ends one `Write` does not swallow an LF that starts the next (the input stream of `Feed` does swallow it).
- Cost: inserting `k` characters moves only what the tokenizer had read but not used (a half-read token) and the `k` characters, into the space the tokenizer has already read; text after the insertion point is not moved, so a loop of small writes is linear. Reallocation, when the read space is too small, makes room in proportion to the buffer, so it is amortized.
- Limits (all typed `HtmlLimitExceededException`): `MaxScriptNesting` (default 64, checked before `ScriptReady` is returned), `MaxWrittenCharacters` (default 16,777,216, over the whole parse), and `ParseLimits.MaxInputLength` over every character fed or written. Nothing recurses on nesting or markup depth.

## 3. Streaming tokenization

The tokenizer is the batch tokenizer reading from the buffer. When the input is not final, a token, or a decision between tokens, that depends on characters not yet there is **not made**: the tokenizer goes back to where it was and reports that it needs more. So the tokens are the same for every way of splitting the input (tested: the html5lib tokenizer suite at five splittings, tree construction at five splittings). The cases:

- a tag, comment, DOCTYPE, processing instruction or CDATA marker that the buffer ends inside (every case where the batch tokenizer reports end of file);
- a `<` or `</` at the end of the buffer in a text state; the letters of an end tag name that match the "appropriate end tag" so far, with the character after the name still missing; in script data, `<!`, `<!-` and the escape states' look-ahead (HTML 13.2.5.15–13.2.5.31);
- a character reference that the buffer ends inside: `&` at the end; a named reference whose longest match has no semicolon with fewer than 33 characters after the ampersand; an alphanumeric run reaching the end; a numeric reference whose digits (or semicolon) reach the end. (Inside a tag, the tag is incomplete anyway.)
- in a CDATA section, a trailing `]` or `]]`.

Plain text up to the end of the buffer is emitted as it is and does not wait. The tree builder joins adjacent character tokens (they were always joined in the batch parser, which produced one token per reference).

Cost: a token that is still incomplete is read again when more input arrives. For an incomplete token longer than 4096 characters the tokenizer waits until the buffer has grown by one eighth before it looks again (or until the input ends), so a very long comment fed a character at a time costs `O(n log n)`-ish work, not `O(n²)`; the only effect is a later `ScriptReady` when the token is an end tag with a very long attribute list.

## 4. Bytes and encodings

`Feed(bytes)` waits for `PrescanLimit` bytes (default 1024) or `End()`, then sniffs (HTML 13.2.3.2): a byte order mark (certain), `OverrideEncoding` (certain, a byte order mark still wins), the transport `Content-Type` charset (certain), the `<meta>` prescan (tentative), `DefaultEncoding` (windows-1252, tentative). The bytes are then decoded as they come. Every decoder of the Encoding Standard works one character at a time, so the last four bytes are held back (they may be the start of a character) and everything before is decoded from the first byte of a character; ISO-2022-JP and `replacement` are decoded when the input ends. A CR at the end of a decoded piece is the same LF as a CR LF whose LF comes next; that LF is dropped. Newlines are normalized by the decoder as in `Document.Parse`.

"Change the encoding" (HTML 13.2.3.5), when a `<meta>` names an encoding while the encoding is tentative: UTF-16 labels become UTF-8 and x-user-defined becomes windows-1252; the same encoding only makes the confidence certain. If every byte decoded so far was ASCII and both encodings are ASCII-compatible the decoder switches at once (no restart; the standard lets the user agent do this). Otherwise the parser stops and returns `EncodingChange(encoding)`; the host starts a new parse of the same bytes with that encoding as `OverrideEncoding`. Character input has no encoding.

## 5. The tree

- The parser builds the working document's nodes in the order the standard gives and links them through the same steps a script's `insertBefore` goes through, except that the pre-insertion validity checks are not run (the tree construction rules decide the places) and a text node grows in place. So `MutationHooks` fire (insertion steps, post-connection steps, children changed, attribute change for each token attribute before the element is linked) and `MutationObserver` records are queued (child list per insert, character data per added piece of text) exactly as for other changes; the parser itself never commits, never notifies and never releases.
- A parser-made element is created when it is first linked into the tree (HTML "create an element for a token" followed at once by "insert an element"). When the document has custom element definitions the element is made by `CustomElementRegistry.CreateElementForToken` (with "will execute script": the microtask checkpoint hook, the throw-on-dynamic-markup-insertion counter, a synchronous constructor, then the token's attributes), before the element is linked, at the insertion location computed before the constructor ran; the link itself runs inside a pushed and popped custom element reactions queue (13.2.6.1 "insert an element at the adjusted insertion location"), so `connected` and attribute reactions run right after the insert. The parser holds no registry state across `ScriptReady`. `Write` called while the counter is above zero (from inside such a constructor) throws `DomException` `InvalidStateError`, before the insertion point is looked at. Without definitions the parser creates elements directly.
- What scripts did between two calls is what the parser sees: parents, previous siblings and the document's element children are read from the working tree each time. A node a script moved is found where it is; text goes into the text node before the insertion location only if it is really there; an element is not inserted into a document that already has an element child (HTML 13.2.6.1: it is created and pushed but not inserted). Handling of the last-table-or-template foster parent, the adoption agency algorithm and "reconstruct the active formatting elements" use the same rules. The open elements and the active formatting elements keep the attributes the token gave them (the standard says the token), and the "Noah's Ark" comparison uses those too.
- A declarative shadow root (`<template shadowrootmode>`) is attached to the host when the template start tag is read, as in the batch parser, and what follows is inserted into the root. The root's slot assignment is the document's.
- A node the host released while the parser still has it open makes the next call throw `DomException(StaleNode)`.

## 6. Differences from `Document.Parse`

- Not built: source ranges, parse errors, fragment parsing, the lossless writer (a working document has no source).
- `selectedcontent`: the copy of the selected `option` into a `selectedcontent` element is made by the DOM steps of that element (HTML 4.10.17, 4.10.10), not by the tree builder; the batch parser does it inside the builder as a shortcut. The incremental parser does not copy; the tree-construction cases that mention `selectedcontent` are not run through it.
- The scripting flag defaults to true (`IncrementalParserOptions.ScriptingEnabled`), since a host that runs scripts has it on.
- A processing instruction's data keeps U+0000 as the batch parser does.

## 7. Tests

- html5lib tree construction (all non-fragment cases, scripting on and off where the case does not say) through the parser at five splittings (whole, one character, three, two random): 100%, except the `selectedcontent` cases above and the six `scripted_*` cases, which are translated to the DOM calls their scripts make (`ScriptedTreeConstructionTests`) and pass at all five splittings.
- html5lib tokenizer suite through the streaming tokenizer at the same splittings: 100% of the cases the batch run takes.
- web-platform-tests `html/webappapis/dynamic-markup-insertion/document-write/` and `html/syntax/parsing/` at `ffc4686d117de150daf1287809302e3edea82dc6` (fetched by `tools/wpt/fetch_document_write.py`): each page is parsed as a stream, each script is run by a small interpreter of the subset of JavaScript those pages use (`document.write`, assertions, string and loop statements, node properties), and every assertion must hold. 50 pages pass at two splittings; 104 are listed with their reason in `testdata/wpt/document-write/expectations.txt` (external scripts, module scripts, a second browsing context or `document.open`, closures and event handlers). `html5lib_write*.html` of the parsing directory exercise `document.open` and are in that list; the same cases are covered by the tree construction run above at "whole" and "one character" splittings.
- Script stops and ordering, nested write, budgets, encoding changes, declarative shadow roots, hooks and observer records, limits, cancellation, linear cost of loops of small writes and of very long unfinished tokens: `IncrementalScriptTests`.
- A fuzz target (`incremental`) cuts the input at random, runs a host that writes, adds and removes at each script, and checks that the tree does not depend on the cut and equals the batch tree when no script ran.
