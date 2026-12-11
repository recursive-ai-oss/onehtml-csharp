# Conformance

Every number below comes from a test or a gate run in this repository; the document named in the last column holds the method, the pinned versions and every known failure with its reason. The test data is vendored under `testdata/` with its licence (see [THIRD-PARTY-NOTICES.md](../THIRD-PARTY-NOTICES.md)); crawled pages are never redistributed.

| What | Result | Where |
|---|---|---|
| html5lib-tests, tokenizer and encoding | all cases run; deliberate exceptions listed with reasons | `tests/OneHtml.Tests/Html5lib/KnownDifferences.cs` |
| WPT HTML parsing (tree construction) | all cases run; deliberate exceptions listed with reasons | `tests/OneHtml.Tests/Html5lib/TreeConstructionKnownDifferences.cs` |
| WPT selectors (`dom/nodes`, `css/selectors/parsing`, pseudo-classes) | 2,537 pass, 43 known failures (tentative proposals), 96 not applicable | [docs/selectors.md](selectors.md) |
| WPT cascade, variables, nesting, specificity, computed values | 554 pass, 28 known failures, 587 not applicable (script- or layout-dependent) | [docs/cascade.md](cascade.md) |
| WPT accessible names (`accname/`, `html-aam/`) | 1,297 pass, 29 known failures | [docs/accessibility-tree.md](accessibility-tree.md) |
| WPT ARIA roles (`html-aam/`, `wai-aria/role/`) | 536 pass, 18 known failures (tentative pages), 5 not applicable | [docs/accessibility-roles.md](accessibility-roles.md) |
| ACT Rules test cases | all 37 approved rules implemented, 0 failing cases; 36 of 50 proposed rules implemented, the rest documented as not automatable | [docs/act-coverage.md](act-coverage.md) |
| Round trip, no edits | byte-identical on 18,330 of 18,330 corpus pages and stylesheets | `tools/OneHtml.Differential` (`roundtrip`) |
| AngleSharp tree differential | 12,469 of 13,857 pages (89.98%) identical; every difference in the rest has a documented cause tied to the standard | [docs/anglesharp-differential.md](anglesharp-differential.md) |
| Chrome accessibility-tree differential | mismatch rate per field, with every class fixed or documented | [docs/chrome-ax-differential.md](chrome-ax-differential.md) |
| WCAG coverage | the coverage matrix of every criterion, with the rules that check it and whether it is automatable | [docs/coverage.md](coverage.md) |

The corpus is 300 school and university sites crawled under robots.txt with a crawl delay, plus a Common Crawl sample (13,857 pages and 4,473 stylesheets reach the gates).
