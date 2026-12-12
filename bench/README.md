# Benchmarks

BenchmarkDotNet. AngleSharp and HtmlAgilityPack are used here as black boxes for comparison only.

## Parse benchmark

`ParseBenchmarks` parses a fixed sample of pages **from bytes, end to end** with four rows:

| Row | What it measures |
|---|---|
| `OneHtml` (baseline) | `Document.Parse(bytes)` |
| `OneHtmlParseAndWalk` | the same, then a walk of the whole tree reading every node's name, attributes and text length: the read-path check, which should cost little over parse |
| `AngleSharp` | `HtmlParser.ParseDocument(stream)` on a stream over the bytes |
| `HtmlAgilityPack` | `HtmlDocument.Load(stream)` on a stream over the bytes |

One invocation parses the whole sample once. Extra columns: `MB/s` (sample bytes over the mean sweep time) and `Alloc/doc` (allocated bytes per sweep divided by the page count); `Allocated` is per sweep.

**The sample** comes from the directory in `ONEHTML_BENCH_CORPUS` (a corpus version directory, or a directory of HTML files). Pages are taken in SHA-256 order: `ONEHTML_BENCH_SAMPLE_SIZE` pages (default 100), at most `ONEHTML_BENCH_BAND_CAP` from each size band (default no cap; bands are under 16 KiB, 16 to 128 KiB, 128 to 512 KiB, 512 KiB and up). The same corpus and settings always give the same sample; the run prints its size, byte total and first and last sha256. Nothing from the corpus is stored in the repo. Benchmarks run in process (`--inProcess`) because BenchmarkDotNet's separate-process builder needs the project beside the binaries, which the redirected build output does not have.

Locally: `ONEHTML_BENCH_CORPUS=<dir> dotnet run -c Release --project bench/OneHtml.Benchmarks -- --inProcess --job dry --filter '*'` (a dry run proves the setup; its numbers mean nothing).

## Accessibility tree: the first look at a large page

`bench/AxBuildCost` builds the accessibility tree of a table of 1,000, 20,000 and 100,000 rows (and a page of about 400,000 nodes), then reads the root and the first 20 rows, then walks every node, and reports each (median of 3). It then edits a cell after a first look and reports the update that follows the first look and the one after it. `AXEAGER=1` builds every tree all at once, for comparison. Usage: `dotnet run -c Release --project bench/AxBuildCost -- [rows ...]`.

## On the worker

```
bash bench/run-worker.sh ~/onehtml/corpus/<version> ~/onehtml/worker/bench-out/<name>
```

Optional: `ONEHTML_BENCH_SAMPLE_SIZE`, `ONEHTML_BENCH_BAND_CAP`, `ONEHTML_BENCH_MAX_SECONDS` (default 7200), and BenchmarkDotNet arguments after the out dir (for example `--job short`). The script claims `~/WORKER-BENCH.lock` atomically and exits with status 3 at once if it is held, builds in Release, records CPU model, cores, SDK, package versions and the load average before, during (every 30 s) and after, and runs the benchmark under `timeout`. Outputs in the out dir: `environment.txt`, `load.log`, `bench.log`, `bdn/results/*`. A run that overlapped another heavy job is not publishable; check `load.log`.

## Read path of a text extractor

`bench/ReadPath` is a small console harness for the calls a visible-text extractor makes on one page: parse, create the styles, build the tree and its navigation lists (or `PageOutline.Create`), and read the computed style of every element for `display`, `opacity`, `position`, `visibility`, `text-indent`, `white-space`, `unicode-bidi`, `direction` and `FontSizePx`. It builds an 8 KB, 236-element contact page, once with a style sheet and hidden blocks and once with no author styles, and prints growing prefixes of the call sequence (best of seven rounds, time and allocation) so each step is measured in context. `dotnet run -c Release --project bench/ReadPath -- 400`; add `-p:WithLandmarksApi=true` for the `PageOutline` rows (leave it off to time a checkout that lacks the type). Timing runs go through the worker queue.

## Checker against axe-core in Chrome

The same pages, three measurements, ours in process and axe-core 4.14.0 in the pinned Chrome (a black box: its bundle is injected as an opaque string and run, never read; pages are served offline from the corpus with page script off, as in `tools/capture`).

| Measurement | Ours (`CheckBenchmarks`, `CheckPerPage`) | axe-core (`axe-bench/axe_bench.py`) |
|---|---|---|
| Full check | `Checker.Check(document)`: cascade, tree and every rule, from a parsed document | `axe.run` over the document, every rule enabled, all result types, no xpath |
| Re-check after one edit | `Apply` of one `SetAttribute` on the first element in `<body>`, `Restyle`, `AccessibilityTree.Update`, then every rule over the new tree | `setAttribute('data-bench', '1')` on the same element, then a full `axe.run` (axe has no incremental mode) |
| Focus overlays | for each of the first 20 focusable nodes: the tree with that node focused (`StyleContext.WithFocus`) and the `color-contrast` rule re-run | for each of the first 20 focusable elements: `focus()`, then `axe.run` with only `color-contrast` |

Differences to keep in mind when reading the numbers: our side reads the page's own bytes and does not get the linked stylesheets, while Chrome loads them; Chrome's time is measured inside the page around the awaited `axe.run` (`performance.now()`), so it excludes protocol and load time; the focusable sets are each side's own notion of focusable (the counts are printed); and the first edit and focus runs of each side are warm-ups that are not reported.

- `BenchmarkDotNet` rows (time and allocation per sweep of the sample): `--filter '*CheckBenchmarks*'`.
- Per-page timings: `dotnet OneHtml.Benchmarks.dll --check-per-page ours.jsonl` (median of `ONEHTML_BENCH_REPEATS`, default 3, after one warm-up).
- Chrome side and comparison: `python3 bench/axe-bench/axe_bench.py run --corpus <corpus> --ours ours.jsonl --out axe.jsonl`, then `axe_bench.py compare ours.jsonl axe.jsonl`.
- On the worker, all of it under the lock: `bash bench/run-worker.sh checker ~/onehtml/corpus/<version> ~/onehtml/bench-out/<name>` (extra variables: `ONEHTML_BENCH_FOCUS_CAP`, `ONEHTML_BENCH_AXE_LIMIT`, `ONEHTML_BENCH_SKIP_BDN`).

## Incremental re-check

`RecheckBenchmarks` times a full check against `Checker.Recheck` after one attribute edit and after one text edit on a synthetic page of about 35,000 DOM nodes, with the edit, restyle and updated tree prepared in setup so the "Re-check" rows are the checker alone, and "Edit and re-check" rows that include `Apply`, `Restyle` and `AccessibilityTree.Update`. Those rows run every rule but `focus-visible-indicator`, which takes tens of seconds on this page and cannot be narrowed; `RecheckAllRulesBenchmarks` has the whole catalogue in a short job. Filter with `--filter '*Recheck*'` (and set `ONEHTML_BENCH_CORPUS`, which the entry point requires, to any directory of HTML files).


## DOM scripting (events, mutation bookkeeping, innerHTML)

`ScriptingBenchmarks.cs`: `EventBenchmarks` (build and dispatch one event on a target several levels down), `BuildBenchmarks` (10,000 list items in a `MutableDocument`; rows are per node, each iteration starts from a fresh document) and `InnerHtmlBenchmarks` (a 12-card, about 60-element fragment, against AngleSharp). Run with `--inProcess --job short --filter '*EventBenchmarks*' '*BuildBenchmarks*' '*InnerHtmlBenchmarks*'`. The `SetInnerHtml` row includes the commit and the release of the replaced children, which a host does to give the slots back (without them the arena fills up).

Indicative, `--job short` on a shared 4-core node lease (AMD Ryzen 9 7950X3D, machine load 11 to 19 throughout, .NET 10.0.403 SDK, BenchmarkDotNet 0.15.8, AngleSharp 1.8.6); means move by tens of percent between runs, allocation does not. Before = the base commit, after = this change.

| Row | Mean before | Mean after | Allocated before | Allocated after |
|---|---:|---:|---:|---:|
| Construct an event, never dispatched | 125 ns | 8 ns | 816 B | 152 B |
| Construct and dispatch, no listener on the path | 625 ns | 441 ns | 816 B | 152 B |
| Construct and dispatch, listeners on the path | 550 ns | 438 ns | 816 B | 152 B |
| Construct and dispatch, own listener | 367 ns | 298 ns | 816 B | 152 B |
| Reused event, reset and dispatched | 443 ns | 430 ns | 0 B | 0 B |
| `CreateElement`, per node | 120 ns | 108 ns | 144 B | 144 B |
| `SetTextContent`, per node | 507 ns (median) | 277 ns | 350 B | 296 B |
| `AppendChild`, per node | 504 ns (median) | 275 ns (median) | 180 B | 116 B |
| Create + text + append + commit, per node | 2,439 ns | 893 ns | 1,476 B | 1,024 B |
| Append and commit (commit's share), per node | 959 ns | 329 ns | 677 B | 375 B |
| `SetInnerHtml` + commit + release, 3 KB fragment | 44.3 us | 42.1 us | 68.7 KB | 58.5 KB |
| AngleSharp `InnerHtml` set | 77.4 us | 76.9 us | 83.0 KB | 83.0 KB |
| `SerializeChildren`, 3 KB fragment | 14.9 us | 11.2 us | 31.1 KB | 29.1 KB |
| AngleSharp `InnerHtml` get | 15.8 us | 14.5 us | 20.3 KB | 20.3 KB |

What is left in a node's bytes is mostly the arena itself: eighteen node columns that double as the document grows (about 144 B per node, which `CreateElement` shows), plus the change set the commit returns. The dispatch time is the path build and the listener walk over a path of about nine entries, not allocation.


## Custom-property animation ticks

`OverrideTickBenchmarks.cs`: one tick of three registered, inheriting custom properties (a number, a length and a colour) on an element with eight descendants that read them through `var()`, then the resulting `opacity`, `margin-left` and `color` of all nine elements. "Text" is the way before `SetTyped`: `CustomPropertyOverrides.Set` with formatted text, then `GetStyle(element, overrides)` per element. "Typed" is `SetTyped` three times and one `DocumentStyles.ResolveInto` into a reused `StyleScratch`. Run with `--inProcess --job short --filter '*OverrideTickBenchmarks*'`.

Indicative, `--job short` (3 iterations) on a shared 4-core node lease (AMD Ryzen 9 7950X3D, machine load 10 to 12 throughout, .NET SDK 10.0.403, runtime 10.0.14, BenchmarkDotNet 0.15.8); the text row mean moves by tens of percent between runs, the allocation does not.

| Row | Mean | Allocated per tick |
|---|---:|---:|
| `TextSetAndGetStyle` | 74.6 us | 65,619 B |
| `TypedSetAndResolveInto` | 1.41 us | 0 B |


## Small setters on a mutable document

`MarkupSetterBenchmarks.cs`: one call of what a script runtime repeats on small elements. `ReplaceTextAndCommit` is `SetTextContent` on an element with one text node, the release of the replaced node and the commit; `SetSmallInnerHtmlAndCommit` is `SetInnerHtml` of a 29-character fragment, the release of the replaced children and the commit; `SerializeSmall` is `SerializeChildren` of an element holding `<b>x</b>`. The 3 KB `SetInnerHtml` and `SerializeChildren` rows are `InnerHtmlBenchmarks` above. Run with `--inProcess --job short --filter '*MarkupSetterBenchmarks*' '*InnerHtmlBenchmarks*'`.

Indicative, `--job short` on a shared 4-core node lease (AMD Ryzen 9 7950X3D, machine load 19 to 29 throughout, .NET SDK 10.0.403, runtime 10.0.15, BenchmarkDotNet 0.15.8, AngleSharp 1.8.6); means move by tens of percent between runs, allocation does not. Before = the base commit, after = this change.

| Row | Mean before | Mean after | Allocated before | Allocated after |
|---|---:|---:|---:|---:|
| Replace the text of an element, release, commit | 961 ns | 495 ns | 2.76 KB | 515 B |
| `SetInnerHtml` of 29 characters, release, commit | 4.73 us | 3.46 us | 11.34 KB | 6.78 KB |
| `SerializeChildren`, `<b>x</b>` | 565 ns | 78 ns | 2.36 KB | 40 B (the string) |
| `SetInnerHtml` + commit + release, 3 KB fragment | 50.1 us | 46.6 us | 58.5 KB | 48.0 KB |
| `SerializeChildren`, 3 KB fragment | 14.1 us | 4.0 us | 29.1 KB | 3.7 KB (the string) |

What is left of the replace row is the change set the commit returns (an inserted and a removed record, the list of parents whose children changed, the object itself, the candidate keys the journal keeps) and the pool of characters, which makes one array every few hundred replacements. What is left of `SetInnerHtml` is the fragment parse, which builds a document of its own (arena columns, name table, tokenizer buffers, source copy) before its nodes are copied into the working tree.

