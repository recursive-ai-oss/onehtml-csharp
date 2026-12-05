# WPT domparsing and XML pages

Pinned at web-platform-tests commit `ffc4686d117de150daf1287809302e3edea82dc6` (the same pin as the other WPT suites here), copied unchanged under the repository's BSD-3-Clause licence (`../LICENSE.md`). Fetch again with a sparse checkout of `/domparsing/` and `/dom/nodes/` at that commit; `SHA256SUMS` lists the copied files.

Translated in `tests/OneHtml.Tests/Mutation/WptDomParsingXmlTests.cs` (the `domparsing/` pages) and `WptXmlNamespaceTests.cs` (the `dom/nodes` XML-file page). The harness is not run: each page's assertions are rewritten as C# tests, the same way the other WPT suites here are.

## Translated

| Page | Tests | Result |
|---|---|---|
| `DOMParser-parseFromString-xml.html` | 4 types x 5 | all pass; the `instanceof XMLDocument` and `URL`/`documentURI`/`baseURI`/`characterSet`/`location` assertions are DOM-binding properties and are not translated |
| `DOMParser-parseFromString-xml-CDATA.html` | 4 types x 2 | pass |
| `DOMParser-parseFromString-xml-doctype.html` | 3 | pass |
| `DOMParser-parseFromString-xml-empty-nodes.html` | 4 types x 2 | pass |
| `DOMParser-parseFromString-xml-internal-subset.html` | 1 | pass |
| `DOMParser-xml-character-entities.html` | 4 types x 2 | pass |
| `DOMParser-parseFromString-xml-parsererror.html` | 17 fragments, 4 content-type tests, 2 lone-surrogate tests | pass |
| `xml-parse-serialize-roundtrip.html` | 2 | pass |
| `Comment-serialization-double-hyphen.html` | 3 | pass (HTML serializer) |
| `XMLSerializer-serializeToString.html` | one test per page test | pass, except the `Attr` serialization case, which is a binding-level check: `serializeToString(attr)` is the empty string, and a `MutableAttrNode` is not a `MutableNode`, so the API cannot be asked |
| `xml-serialization.xhtml` | one theory per page test | pass |
| `innerhtml-01.xhtml`, `innerhtml-03.xhtml`, `innerhtml-05.xhtml` | 2, 8, 1 | pass |
| `dom/nodes/Document-createElement-namespace.html` | the in-page cases and the loaded `.xhtml`/`.svg`/`.xml` files | pass; the `.html` variants belong to the HTML parser |

## Not translated, with the reason

| Page | Reason |
|---|---|
| `DOMParser-parseFromString-html.html`, `-encoding.html`, `-stylesheets.html`, the `-url*` pages, `domparser-spurious-attributes.html`, `parsed-document-origin.window.js` | HTML parsing, window URL and origin, stylesheet loading: no XML parser content, and URL/origin belong to the embedding |
| `DOMParser-parseFromString-xml-scripting-support-disabled.html` | needs script execution to observe that a script did not run; the part that does not need scripts (`script` and `noscript` are plain elements, children parsed) is covered by `ParseFromString_xml` |
| `createContextualFragment*.html/.xhtml`, `Range` pages | Range API; `createContextualFragment` is the Range-based fragment parser, built by the embedding on `ParseFragment` |
| `innerhtml-04.html`, `-06`..`-08`, `innerhtml-empty-document-element.html`, `innerhtml-li-autoclosing.html`, `innerhtml-mxss.sub.html`, `outerhtml-*`, `insert-adjacent*.html`, `insert_adjacent_html*.html`, `positional-*`, `html-insertion-methods-*`, `style_attribute_html.html`, `svg-template.html`, `stream-html-reentrancy.html`, `tentative/` | HTML-document `innerHTML` and relatives: the HTML fragment parser and serializer, covered by the existing translations |
| `insert_adjacent_html-xhtml.xhtml` | `insertAdjacentHTML` in an XML document is the embedding's choice of parser: `InsertAdjacentHtml` stays the HTML parser, and `ParseXmlFragment` gives the XML fragment to insert; the positions are covered by the HTML page's translation |
| `*trusted-types*`, `*external-scripts-async*`, `insert_adjacent_html-001-crash.html`, `createContextualFragment-in-detached-xml-document-crash.html` | Trusted Types, script execution, or a crash test of the binding |
| `xmldomparser.html` | asserts `document.readyState` is `"complete"` on a parsed XML document: a Document-binding property the embedding sets; the library has no `readyState` |
| `dom/nodes` XML pages that load a document with `iframe` and test DOM properties (`*-xhtml.xhtml`, `*.svg`, `MutationObserver-xml-parser.xhtml`) | They test the DOM APIs on documents loaded by a browser; the APIs themselves are covered by the `dom-nodes` translations, and parsing the same markup is covered here |
