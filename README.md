# OneHtml

[Website](https://recursiveai.org/onehtml/) · [Docs](https://recursiveai.org/onehtml/docs/) · [Cookbook](https://recursiveai.org/onehtml/cookbook/)

**A spec-compliant HTML parser, DOM, CSS parser and cascade for .NET: selectors, computed styles, a mutable live DOM and an accessibility tree.** Pure C# with no dependency beyond .NET itself, and tested against html5lib-tests and the web-platform-tests.

[![CI](https://github.com/recursive-ai-oss/onehtml-csharp/actions/workflows/ci.yml/badge.svg)](https://github.com/recursive-ai-oss/onehtml-csharp/actions/workflows/ci.yml)
[![.NET 10](https://img.shields.io/badge/.NET-10.0-512BD4)](#install)
[![License](https://img.shields.io/badge/license-MIT%20OR%20Apache--2.0-blue)](#license)

Use it where you would reach for AngleSharp, HtmlAgilityPack or ExCSS: scraping and transforming HTML, extracting text, sanitising, checking or rewriting pages and stylesheets, and anything that needs to know which CSS rule wins on an element without a browser.

This example needs `RecursiveAI.OneHtml` and `RecursiveAI.OneHtml.Accessibility`:

```csharp
using RecursiveAI.OneHtml;
using RecursiveAI.OneHtml.Css;
using RecursiveAI.OneHtml.Accessibility;

Document doc = Document.Parse("""
    <style>
      .note { color: #b00; font-size: 1.25em }
      p { margin: 0 0 1em }
    </style>
    <main><p class="note">Hello <a href="/docs">docs</a></p><button>Save</button></main>
    """);

Node note = doc.Root.QuerySelector("main > p.note");       // selectors, Level 4
DocumentStyles styles = DocumentStyles.Create(doc);        // the cascade
ComputedStyle style = styles.GetStyle(note);
Console.WriteLine(style.GetPropertyValue("color"));          // #b00
Console.WriteLine(style.GetPropertyValue("margin-bottom"));  // 1em

AccessibilityTree tree = AccessibilityTree.Build(doc, styles);
foreach (AxNode node in tree.Nodes.Where(n => !n.IsIgnored && n.Role != "StaticText"))
    Console.WriteLine($"{node.Role} \"{node.Name.Value}\"");  // RootWebArea, main, paragraph, link "docs", button "Save"
```

## Why OneHtml

- **It parses the way browsers do.** The WHATWG tokenizer and every insertion mode, with encoding sniffing, `<template>`, foreign content and fragment parsing. It passes html5lib-tests and the web-platform-tests parsing tests, and builds the same tree as AngleSharp on 12,469 of 13,857 crawled pages (about 90%), with every difference traced to a cause ([method and results](docs/anglesharp-differential.md)).
- **Fast.** About 3× AngleSharp's and 2.5× HtmlAgilityPack's speed parsing 100 real pages (36 MB) from bytes, with less memory allocated ([hardware, method and numbers](docs/performance.md)).
- **CSS that resolves like a browser's.** A CSS parser and the cascade for every known property: layers, `!important`, `var()`, shorthands, nesting, media and supports conditions, pseudo-classes under a viewport, focus and hover context. Selectors Level 4, with 2,537 web-platform-tests selector tests passing and 43 known failures listed ([selectors](docs/selectors.md); cascade results in [cascade](docs/cascade.md)).
- **Edit without reformatting.** `doc.Apply(edits)` changes only the bytes an edit touches, re-parses to verify the result, and returns a new document; the rest of your markup and CSS stays exactly as written ([editing](docs/editing.md)).
- **A mutable live DOM.** `MutableDocument` takes the DOM Standard's mutation methods, keeps node handles stable and reports what changed on each commit, so styles and the accessibility tree update incrementally ([mutable DOM](docs/mutable-document.md)).
- **The accessibility tree, and checks on it.** Roles, names and states from WAI-ARIA 1.2, HTML-AAM and AccName 1.2 with Chromium's choices written down, plus a WCAG rule catalogue with axe-compatible and SARIF output, all without a browser ([tree](docs/accessibility-tree.md), [checker](docs/checker.md)).
- **Safe on hostile input.** Bounds-checked managed code with no `unsafe`, and limits on depth, size and complexity checked before the work they guard. NativeAOT- and trim-compatible.

When AngleSharp or HtmlAgilityPack is the better fit: HtmlAgilityPack is lenient and keeps malformed markup as written rather than repairing it as a browser would, and AngleSharp has a larger ecosystem and optional script and rendering extensions. OneHtml runs no script and does no layout.

## Install

```
dotnet add package RecursiveAI.OneHtml
dotnet add package RecursiveAI.OneHtml.Accessibility              # accessibility tree
dotnet add package RecursiveAI.OneHtml.Accessibility.Validation   # WCAG checks
```

Targets `net10.0`. Runtime dependencies: the .NET base class library only.

## Packages

| Package | What it is |
|---|---|
| [`RecursiveAI.OneHtml`](src/OneHtml/README.md) | Parser, DOM, selectors, CSS parser and cascade, editing that leaves untouched text exact, the mutable DOM. |
| [`RecursiveAI.OneHtml.Accessibility`](src/OneHtml.Accessibility/README.md) | The accessibility tree, reading view, navigation lists and diffs. |
| [`RecursiveAI.OneHtml.Accessibility.Validation`](src/OneHtml.Accessibility.Validation/README.md) | WCAG and best-practice rule catalogue with native, axe and SARIF results. |

## Edit and check

Change a document without reformatting it, then check it for accessibility problems. The first example needs `RecursiveAI.OneHtml`, the second `RecursiveAI.OneHtml.Accessibility.Validation`.

An edit changes only the bytes it touches, and the original document stays valid:

```csharp
using RecursiveAI.OneHtml;
using RecursiveAI.OneHtml.Editing;
Document doc = Document.Parse("<p>Hello <a href=/x>world</a>");
Node link = doc.Root.QuerySelector("a[href]");
EditResult edit = doc.Apply(new[] { Edit.SetAttribute(link, "title", "A link") });
byte[] output = edit.Document!.ToLosslessBytes();   // the edited page as bytes; everything else is unchanged
```

Check a page and export the results:

```csharp
using RecursiveAI.OneHtml.Accessibility.Validation;
Document doc = Document.Parse("<html lang=en><title>t</title><img src=a.png><button></button>");
CheckReport report = new Checker().Check(doc);
foreach (RuleResult result in report.WithOutcome(Outcome.Failed))
{
    Console.WriteLine($"{result.RuleId}: {result.Message}");
}
string sarif = report.ToSarifJson();
```

## Limits

- No layout and no painting; results that depend on layout need layout data you capture from a browser and pass in ([details](docs/rendered-facts.md)).
- No script (scripts are inert text) and no fetching: linked stylesheets are supplied by the caller.
- The checker decides what markup, the cascade and supplied facts can decide, and reports `needs-review` or `needs-render` for the rest.

## Documentation

[Conformance results](docs/conformance.md), [performance](docs/performance.md), [building and testing](docs/building.md), and the behaviour documents in [docs/](docs): the [Chromium accessibility profile](docs/accessibility-chromium-profile.md), [rule catalogue](docs/checker.md), [edit format](docs/edit-format.md) and [result formats](docs/results.md).

## License

Either of [MIT](LICENSE-MIT) or [Apache-2.0](LICENSE-APACHE), at your option. Copyright Recursive AI, LLC. Third-party material is listed in [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).
