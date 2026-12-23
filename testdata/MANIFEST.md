# Test data manifest

Files here are copied unchanged from their sources. `SHA256SUMS` lists the hash of every file.

| Path | Source | Licence | Version |
|---|---|---|---|
| `html5lib-tests/tokenizer/`, `html5lib-tests/encoding/`, `html5lib-tests/LICENSE` | <https://github.com/html5lib/html5lib-tests> | MIT | commit `c777c408b61078ea2eb4acefc2535f54dbc8b28a` (2026-09-29) |
| `whatwg/encodings.json`, `whatwg/indexes.json` | <https://encoding.spec.whatwg.org/encodings.json>, <https://encoding.spec.whatwg.org/indexes.json> | CC BY 4.0 | retrieved 2026-10-25 |
| `wpt/html-syntax-parsing/`, `wpt/LICENSE.md` | <https://github.com/web-platform-tests/wpt> (`html/syntax/parsing/resources/`) | BSD-3-Clause | commit `68d964a5f292bc4b2c2eba2f21e2b916190b6ad2` |
| `wpt/selectors/` (`dom/nodes/`, `css/selectors/parsing/`, `html/semantics/selectors/pseudo-classes/`, WPT-relative paths) | <https://github.com/web-platform-tests/wpt> | BSD-3-Clause | commit `68d964a5f292bc4b2c2eba2f21e2b916190b6ad2` |
| `wpt/scoping/` (`css/css-shadow/host-parsing.html`, `host-context-parsing.html`, `slotted-parsing.html`, `part/pseudo-classes-after-part.html`, `part/pseudo-elements-after-part.html`, `part/serialization.html`; WPT-relative paths. The scoping and shadow-parts tests live under `css/css-shadow/` at this commit) | <https://github.com/web-platform-tests/wpt> | BSD-3-Clause | commit `ffc4686d117de150daf1287809302e3edea82dc6` |
| `wpt/accname/` (`accname/`, `html-aam/accname-computation-by-element/`, name pages of `html-aam/`, `wai-aria/` checked, pressed, heading and subtree; WPT-relative paths) | <https://github.com/web-platform-tests/wpt> | BSD-3-Clause | commit `68d964a5f292bc4b2c2eba2f21e2b916190b6ad2` |
| `wpt/shadow/` (`shadow-dom/`, `css/css-shadow/` and three shared pages in `css/reference/`, WPT-relative paths, 649 files; `inventory.tsv` and `expectations.txt` are ours) | <https://github.com/web-platform-tests/wpt> | BSD-3-Clause | commit `ffc4686d117de150daf1287809302e3edea82dc6`; fetched by `tools/wpt/fetch_shadow.py`; hashes in `wpt/shadow/SHA256SUMS`; classification in `docs/wpt-shadow-dom.md` |
| `wpt/grid-lanes/` (`css/css-grid/grid-lanes/tentative/parsing/*.html` and `css/css-display/parsing/tentative/*.html`, WPT-relative paths, 16 files; `expectations.txt` is ours) | <https://github.com/web-platform-tests/wpt> | BSD-3-Clause | commit `ffc4686d117de150daf1287809302e3edea82dc6`; fetched by `tools/wpt/fetch_grid_lanes.py`; hashes in `wpt/grid-lanes/SHA256SUMS` |
| `wpt/css-parsing/` (the `*valid*.html` and `*shorthand*.html` files of the `parsing/` directories of 43 `css/` modules and three support scripts, WPT-relative paths; `expectations.txt` is ours) | <https://github.com/web-platform-tests/wpt> | BSD-3-Clause | commit `ffc4686d117de150daf1287809302e3edea82dc6`; fetched by `tools/wpt/fetch_css_parsing.py`; hashes in `wpt/css-parsing/SHA256SUMS` |
| `wpt/corner-shape/` (the valid, invalid, computed and writing-mode pages of `css/css-borders/corner-shape/`, WPT-relative paths, 16 files; `expectations.txt` is ours) | <https://github.com/web-platform-tests/wpt> | BSD-3-Clause | commit `4133f2862ac3bf248188a864cbdbbeaa05f0460d`; fetched by `tools/wpt/fetch_corner_shape.py`; hashes in `wpt/corner-shape/SHA256SUMS` |
| `wpt/custom-elements/` (`custom-elements/`, WPT-relative paths, 213 files; `ledger.tsv` is ours) | <https://github.com/web-platform-tests/wpt> | BSD-3-Clause | commit `ffc4686d117de150daf1287809302e3edea82dc6`; fetched by `tools/wpt/fetch_custom_elements.py`; hashes in `wpt/custom-elements/SHA256SUMS`; ledger in `docs/wpt-custom-elements.md` |
| `wpt/attr/` (the `attr-*`, `html-attr-case-insensitivity*`, `svg-attr-case-sensitivity*` and `if-range-with-attr-crash` files of `css/css-values/`, WPT-relative paths; `expectations.txt` is ours) | <https://github.com/web-platform-tests/wpt> | BSD-3-Clause | commit `ffc4686d117de150daf1287809302e3edea82dc6`; fetched by `tools/wpt/fetch_attr.py`; hashes in `wpt/attr/SHA256SUMS` |
| `act/` (`testcases.json` and `testcases/<rule>/<case>.*`, 1134 case files) | <https://act-rules.github.io/testcases.json> and the files it lists; site built from <https://github.com/act-rules/act-rules.github.io> | W3C Software and Document Notice and License | index sha256 `a805d865d61ae2418e56a6a9d303fe60c85089c792b897eb9472ea5513156293` (retrieved 2026-10-25); repository commit `622e612066a7b17727c3755d041930f8e108f35b`; fetched by `tools/catalogue/sources.py --act-testcases`; files unchanged |
| `sarif/sarif-schema-2.1.0.json`, `sarif/NOTICE.txt` | <https://docs.oasis-open.org/sarif/sarif/v2.1.0/errata01/os/schemas/sarif-schema-2.1.0.json> | OASIS document notice (copy and distribute in whole or in part with the copyright notice and notice section included; `NOTICE.txt` carries them) | SARIF 2.1.0 Errata 01 (OASIS Standard); schema sha256 `c3b4bb2d6093897483348925aaa73af03b3e3f4bd4ca38cef26dcb4212a2682e`; retrieved 2026-10-25; file unchanged |

The tokenizer and encoding suites are run by `tests/OneHtml.Tests`. Cases that are deliberately not run are listed,
with the reason, in `tests/OneHtml.Tests/Html5lib/KnownDifferences.cs`. The tree construction suite is run by
`tests/OneHtml.Tests/Html5lib/TreeConstructionTests.cs`.

The ACT test cases refer to media and other assets under `test-assets/` in the repository named above; those assets are not copied.

`axe/` holds pages written for this repository (`pages/`, `probes/`) and `expectations.tsv`, the axe-core 4.14.0 outcomes recorded by running those pages in Chrome for Testing 156.0.8078.47 (`docs/axe-differential.md`). They are ours and carry the repository licence; they are not listed in `SHA256SUMS`, which covers files copied from elsewhere.

`css/legacy-values.json` is ours: what Chrome for Testing 156.0.8078.47 does with the old `-webkit-` value forms, the legacy `text-align` keywords and `page-break-*`, recorded by `tools/chrome-supports/legacy-values.mjs`.

`shadow/` holds pages written for this repository: declarative shadow DOM pages for the round trip and shadow tree tests. They carry the repository licence and are not listed in `SHA256SUMS`.

`chrome/computed-forms-156.tsv` holds `getComputedStyle` values recorded from Chrome for Testing 156.0.8078.47 for declarations written for this repository (`tools/capture/computed_forms_cases.py` writes them). It is ours and carries the repository licence; it is not listed in `SHA256SUMS`.

`chrome/inherit-156.tsv` holds `getComputedStyle` values from the same Chrome build for an explicit `inherit` on properties that do not inherit (`tools/capture/inherit_cases.py` writes the cases). It is ours and carries the repository licence; it is not listed in `SHA256SUMS`.

`chrome/shorthand-keyword-156.tsv` holds `getComputedStyle` values from the same Chrome build for CSS-wide keywords on shorthands (`tools/capture/shorthand_keyword_probe.html` records them). It is ours and carries the repository licence; it is not listed in `SHA256SUMS`.

`chrome/top-layer-hover-155.json` holds which elements match `:hover` and `:active` while the pointer is over each box of 19 pages that put dialogs and popovers in the top layer, recorded from Chrome 155.0.8059.84 over the DevTools protocol (`tools/chrome-env/top-layer-hover.mjs` writes it). It is ours and carries the repository licence; it is not listed in `SHA256SUMS`.
