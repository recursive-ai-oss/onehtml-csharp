# Selectors

Normative behaviour of `RecursiveAI.OneHtml.Selectors` and the `Node` query members. The grammar and matching rules are
those of Selectors Level 4 (with the HTML Standard section 4.16 for the HTML pseudo-classes and DOM for the query
methods); this file records what those texts leave open or what this library adds.

## Parsing

- Input is a string or a CSS Syntax component-value list (so `@supports selector()` can reuse it). Parsing never
  throws from `TryParse`/`IsValid`; `Parse` throws `SelectorSyntaxException`.
- `:is()` and `:where()` take **forgiving** lists: an invalid item is dropped and never matches. The dropped text is kept
  (serialized) so the list serializes stably. `IsValidComplexSelector` (the `selector()` test) is false when anything was
  dropped. `:not()`, `:has()` and top-level lists are not forgiving.
- A `[` or `(` still open at the end of input is closed there, as CSS Syntax says.
- Serialization follows CSSOM. Identifiers also escape non-ASCII code points that are not name code points.
- Namespaces: `SelectorParseOptions.Namespaces` maps prefixes to namespace URIs; an undeclared prefix is a syntax error;
  without a map a named prefix is an error; `*|x` and `|x` are accepted. A map entry for the empty prefix is the default namespace for unprefixed type selectors.
- Pseudo-elements are parsed and reported but never match an element. `:heading(<integer>#)` is parsed.
- Only pseudo-classes may follow a pseudo-element in a compound: a class, id or attribute selector after one is invalid.
- An unmatched `)`, `]` or `}` inside an item of `:is()`/`:where()` makes the whole selector invalid, because the item is
  not `<any-value>` (CSS Syntax 3). A bad string is still forgiven (the item is dropped).
- Empty items of a forgiving list are kept as written when there is a comma: `:is(,,,)` serializes as `:is(, , , )`;
  `:is()` and `:is( )` have no items. Any empty item counts as dropped for `IsValidComplexSelector`.
- An item dropped from a forgiving list is serialized from its tokens as written, keeping single-quoted strings
  (`::part(foo):is([attr='value'])`).

## Shadow-scoping selectors

`:host`, `:host(<compound-selector>)`, `:host-context(<compound-selector>)`, `::slotted(<compound-selector>)` and
`::part(<ident>+)` (CSS Scoping 1 §3.2, §3.3; CSS Shadow Parts 1 §4; these tests live under `css/css-shadow/` in WPT).

- **Arguments.** The argument of `:host()`, `:host-context()` and `::slotted()` is exactly one compound selector: no
  combinator, no list, no pseudo-element. `:is()`/`:where()`/`:not()` inside it may hold only compounds too; in a
  forgiving `:is()`/`:where()` an item with a combinator is kept as written and never matches
  (`:host(:is(div .foo))` is valid in a stylesheet and not as a complex selector), in `:not()` it is invalid. `:has()`,
  `:nth-child(… of S)` and the other functional pseudo-classes take their own selectors, so they are not so limited.
  `::part()` takes one or more identifiers separated by white space; they serialize collapsed and escaped
  (`::part(  bar\   )` → `::part(bar\ )`).
- **After `::part()`.** Any pseudo-element except `::part()` and `::slotted()` (`::part(x)::before`), then the
  pseudo-classes that do not depend on tree position: user action (`:hover`, `:active`, `:focus*`, `:target*`), form and element
  state (`:checked`, `:disabled`, `:required`, `:valid`, `:read-only`, `:open`, `:modal`, `:popover-open`, `:fullscreen`,
  `:user-valid`, `:visited`, `:autofill`, media states, `:active-view-transition[-type()]`, `:xr-overlay`, …), `:lang()`,
  `:dir()`, `:state()`, `:link`, `:any-link`, `:defined`, and `:is()`/`:where()`/`:not()` whose items are single
  compounds of those. Structural and tree-position pseudo-classes (`:empty`, `:first-child`, `:nth-*`, `:root`), type,
  class, id and attribute selectors, `:has()` and `@page` pseudo-classes are invalid; in a forgiving item they drop the item.
- **Chained markers.** `::before::marker` and `::after::marker` (CSS Pseudo-Elements 4 section 4.2) are the only pseudo-element
  chains after `::before`/`::after`. They are served as `PseudoElementKind.BeforeMarker`/`AfterMarker`, only when the
  element has the `::before`/`::after` style, and inherit from it. Any other chain is invalid.
- **After `::slotted()`.** Only the tree-abiding pseudo-elements: `::before`, `::after`, `::marker`, `::placeholder`,
  `::file-selector-button`, `::details-content`, `::picker()`, `::picker-icon`, `::checkmark`, `::scroll-marker`,
  `::scroll-marker-group`, `::scroll-button()`. No pseudo-class follows directly (`::slotted(*):hover` is invalid);
  `:is()` and `:where()` parse but every item is dropped, so the selector is valid in a stylesheet and not as a complex
  selector (WPT `slotted-parsing.html`). A second `::slotted()` is invalid.
- **Specificity (CSS Scoping 1 §3.2.1, §3.3).** `:host` is a pseudo-class, (0,1,0). `:host()` and `:host-context()` are
  (0,1,0) plus the argument's specificity; `::slotted()` is a pseudo-element, (0,0,1), plus the argument's. `::part()` is
  (0,0,1); pseudo-classes after it add as usual. `:is()` inside the argument takes its most specific item and `:where()`
  none, as elsewhere.
- **Model for the cascade.** `SelectorList.GetScope(i)` returns, for one complex selector, whether a compound has a host
  form, whether a compound is a *featureless host* (host forms and nothing else: the shadow host is featureless, so
  `div:host`, `:host:hover` and `:host:not(div)` can never match it, while `:is(:host)` nests and is resolved through the
  nested list), whether it has `::slotted()`, and the `::part()` names in written order. Internally each simple selector
  carries its scoping kind and its argument list (one compound), and each compound its host, slotted and part members.
- **Matching.** `Node.Matches` and the queries never match `:host` forms (the document's tree has no host), and never match
  `::slotted()` and `::part()` (pseudo-elements). The cascade matches them across shadow boundaries; see the shadow section of
  `cascade.md`. `:has-slotted` (CSS Scoping 1 §3.4) matches a slot that has flattened assigned
  nodes, text included, a slot's fallback content standing in for an empty nested slot. The functional form `:has-slotted(<compound-selector>)` matches a slot with a flattened assigned
  element that matches the argument (text never does); the argument is one compound, optionally chained with `+` and `~` (`:has-slotted(div + div)` matches among the light-tree siblings, as the web-platform tests expect; `:has-slotted(div > span)`, a descendant combinator and a selector list are invalid), and the specificity is a pseudo-class's plus the argument's.
  `::scroll-button(<direction> | *)` takes the ten direction keywords of CSS Overflow 5 or `*` and is otherwise invalid.
- The scrollbar pseudo-classes (`:horizontal`, `:window-inactive` and the rest) and what may follow `::-webkit-scrollbar` and its family are
  described in `cascade.md`.
- The column combinator `||` parses and never matches.
- Limits, checked while parsing and before allocating: 65,536 characters; nesting of `:is/:where/:not/:has/:nth-… of`
  16; 128 compounds per complex selector; 4,096 complex selectors per list; 16,384 simple selectors. Exceeding one
  throws `SelectorLimitExceededException` (`TryParse` returns false). Parsing and matching recurse, as deep as the selector nests; a caller who raises the limits cannot
  make that overflow the stack: parsing ends in `SelectorLimitExceededException` when the thread has too little stack left.
- Matching a selector more than 64 compounds deep, nested arguments included, throws `InsufficientExecutionStackException` when
  the thread has too little stack left. Nested style rules add their parent's selector as `:is()`, so a style sheet alone can get
  there within the default limits, on a thread with 256 KB of stack or less. On the usual 1 MB it does not.

## Specificity

Per Selectors 4 §17: `:is/:not/:has` take the most specific argument, `:nth-child(… of S)` adds the most specific `S`
to a pseudo-class, `:where` is zero, pseudo-elements count in C.

## Matching

- Right to left against a compiled list. Each list reports its rightmost-compound keys (id, class, tag) and its
  dependencies (`SelectorDependencies`: ancestor, sibling, `:has`, state) for the cascade to bucket and invalidate.
- Retries that cannot succeed are not made. Past a descendant combinator the nearest ancestor that matches what is left
  is as good as any, and likewise among earlier siblings, so a chain that fails costs no more than its length times the
  elements above and beside the subject. Matching many elements, a `~` that has tried 32 siblings looks up the first
  sibling of the parent that matches its left side, found once. `:has()` marks are computed
  in bulk, `of S` positions are cached per snapshot, and `:is()`/`:where()`/`:not()` answers are kept per (selector,
  element) once evaluations nest, in the cascade at once and in `Matches`, `QuerySelector(All)` and `Closest` after a
  few nested evaluations (2 bits per answer, 32 neighbouring elements to an entry, up to 1M entries), so nested forms cost their size, not depth to the nesting.
  Arguments that are single compounds of at most 16 type, id, class and attribute selectors in all, such as
  `:not([hidden])`, are evaluated again instead of remembered. Deep trees (thousands of levels) use no recursion.
- Names: HTML elements in HTML documents match type selectors and attribute names ASCII-case-insensitively; the HTML
  list of case-insensitive attribute values (`type`, `lang`, …) is honoured. Class and id compare
  case-insensitively in quirks mode.
- `:scope` is the `SelectorMatchOptions.Scope` node, else the document element for queries on the document and the
  element itself for queries on an element.
- `:defined` matches every element that is not a custom element (no script runs, so custom elements are never defined).
- `:link`/`:any-link`: `a` and `area` with an `href`. `:visited` (the host's visited pass in `cascade.md` is the only place it matches), `:local-link` and `:autofill`
  never match.
- `:popover-open`, `:modal` and `:fullscreen` read the state the host feeds (`FormStateOverrides`, see `mutable-document.md`) and match nothing without it.
  `:fullscreen` (Fullscreen Standard section 5.1) matches an element whose fullscreen flag is set, and a shadow host whose shadow tree holds one, at any
  depth; a slotted element is not in its host's shadow tree. The standard asks the second only of the topmost fullscreen element; the order is the host's,
  so a host of any of them matches. `:-webkit-full-screen` is an alias that serializes under its own name; `:-moz-full-screen` and `:-ms-fullscreen` are
  invalid. `:modal` matches modal dialogs and elements whose flag is set (HTML section 4.16.3), not their hosts.
  Chrome 156 (black-box) differs in two places: it matches no shadow host with `:fullscreen`, and matches `:modal` only for the topmost of several
  fullscreen elements.
- `:lang()` matches the language of HTML 3.2.6.2: an element's `lang` in the XML namespace wins over its `lang` in no namespace (which
  counts on HTML and SVG elements); otherwise the parent's (a shadow root's host for the top of a shadow tree); at the top, the
  `<meta http-equiv=content-language>` pragma (a value with a comma names no language), then `ParseOptions.ContentLanguage`, the transport
  `Content-Language` the caller supplies. The HTML parser keeps `xml:lang` on an HTML element as a plain attribute that has no effect, as
  the standard says; when `ParseOptions.ContentType` is an XML type (`application/xhtml+xml`, `application/xml`, `text/xml`, `+xml`) it reads as
  the XML-namespace attribute, so XHTML test pages behave. `Node.Language` gives the same value, and the accessibility tree's language
  uses it. Extended filtering is ASCII case-insensitive; `:lang("")` matches an
  element whose language is the empty string. `:dir()` follows `dir`, with `auto` read from the first strong character
  and otherwise inheriting; it is an approximation of the full bidi algorithm.
- Dynamic pseudo-classes (`:hover`, `:focus`, `:focus-visible`, `:focus-within`, `:active`, `:target`,
  `:target-within`) read `SelectorMatchOptions.State` (`InteractionState`); with none, they match nothing. `:target`
  works only for the connected document. `:target-current` (CSS Overflow 5 section 3.3.1) reads `InteractionState.TargetCurrent`: only that element
  matches, no ancestors; `StyleContext.TargetCurrent` and `ElementStateChange.TargetCurrent` feed it, and `StyleContext.TargetCurrentSet` and `ElementStateChange.TargetCurrentSet` / `TargetCurrentAdd` / `TargetCurrentRemove` feed one element per scroll marker group (`InteractionState.TargetCurrentNodes`). `:target-before` and `:target-after` parse and match nothing.
- Pseudo-elements: `::scroll-marker`, `::scroll-marker-group` and `::column` are plain (no argument); `::column::scroll-marker` and `::column::scroll-marker-group`
  are the only chains with `::column`. After `::scroll-marker` (also after `::column`) the user-action pseudo-classes and `:target-current`, `:target-before` and
  `:target-after` may follow (`a::scroll-marker:target-current`, specificity (0,1,2)); every other pseudo-class after a pseudo-element is still invalid. The pseudo-element
  kinds are served as `PseudoElementKind.ScrollMarker`, `Column`, `ColumnScrollMarker` and `ColumnScrollMarkerGroup` (see `cascade.md`).

### Form and state pseudo-classes from attributes

`:checked`, `:disabled`/`:enabled` (including the fieldset and `legend` rule), `:required`/`:optional`,
`:read-only`/`:read-write` (HTML-namespace elements only), `:placeholder-shown`, `:default`, `:indeterminate`, `:open`,
`:in-range`/`:out-of-range` follow the HTML Standard from attributes alone.

`:optimum`, `:suboptimum` and `:even-less-good` match an HTML `meter` by the region its value falls in (HTML Standard 4.10.14,
"The meter element", the gauge requirements); they never match another element (a `progress`, an `input`, an SVG element named `meter`).
Missing or unparsable `min`, `max`, `value`, `low`, `high` and `optimum` take their defaults (0, 1, 0, the minimum, the maximum and the midpoint),
with the HTML rules for parsing floating-point number values (leading whitespace, a sign, the longest number prefix). `max` below `min` is raised to
`min`, every point is clamped into `[min, max]`, and `high` below `low` is raised to `low`. If the optimum point is between `low` and `high`
(inclusive) the middle is the optimum region and the two outer parts are suboptimal; if it is below `low` the low part is optimum, the middle
suboptimal and the high part even less good; above `high` the mirror. The standard does not say which region a value exactly on `low` or `high`
belongs to; here the boundary belongs to the middle region (the outer regions are open), as it does for the optimum point itself. Exactly one of
the three matches a meter. They have the specificity of a pseudo-class, serialize as written (lower-cased) and are dependent on attributes: any
attribute change restyles the rules that use them. The CSS Forms 1 draft names its own meter pseudo-classes (`:low-value`, `:high-value`,
`:optimal-value`); those are not implemented.

`:valid`/`:invalid` are decided where static: `required`, `email`, `url` (absolute URL parse), `pattern` (the BCL
ECMAScript-mode regex with a 50 ms timeout, tried once more with 500 ms so that a loaded machine cannot change the answer; a pattern that does not compile, is over 4,096 characters or times out twice is ignored, as an invalid pattern is), number/range/date-time `min`/`max`, and
number `step`. There is no custom validity.

The exception is state a user or script changed: `InteractionState.FormState` (a `FormStateOverrides`) replaces what the attributes say for
`:checked`, `:disabled`, `:enabled`, `:indeterminate`, `:read-only` and `:read-write` (checkedness, selectedness, disabled state, the
`indeterminate` property), and the value of an `input` or `textarea` (the dirty value flag, `FormStateKind.Value`) for `:placeholder-shown`,
`:in-range`, `:out-of-range`, `:valid` and `:invalid`. A `required` checkbox, radio group or select reads the same checkedness and selectedness.
See `cascade.md`, "Form state from script". These selectors report `SelectorDependencies.ScriptFormState`.

## Query members

`QuerySelector`, `QuerySelectorAll`, `Matches`, `Closest`, `GetElementsByTagName`, `GetElementsByClassName` are on `Node`.
Navigation and matching against a compiled list allocate nothing; `QuerySelectorAll` into a caller list allocates only
that list. `Children` returns element children (W3C); `ChildNodes` returns all children. Indexes (ids, sibling
positions, form owners) are built on first use per snapshot and are safe to share between threads.

## Conformance (web-platform-tests, pinned commit in the notices file)

| Directory | Pass | Known failure | N/A |
|---|---|---|---|
| `dom/nodes` `selectors.js` (document, element, detached element, fragment contexts; query, queryAll, matches, invalid) | 2140 | 0 | 20 |
| `dom/nodes/Element-closest.html` | 29 | 0 | 0 |
| `css/selectors/parsing` (24 files) | 390 | 43 | 0 |
| `css/css-shadow/` selector parsing: `host-parsing`, `host-context-parsing`, `slotted-parsing`, `part/pseudo-classes-after-part`, `part/pseudo-elements-after-part` | 137 | 0 | 0 |
| `html/semantics/selectors/pseudo-classes` (39 files) | 22 | 0 | 75 |

N/A reasons: 20 expectations are built by script (`createElementNS`, `setAttributeNS`); 75 pseudo-class entries need
a script mutation of element state, user interaction, or reference rendering.
Known failures: 43 assertions in three `*.tentative.html` files for proposals that are not in Selectors 4
(class-prefix `.foo-*` selectors and `:has-slotted`). The specificity files in `css/selectors` (`is/not/has`) compare
cascade winners; they run with the cascade (see `cascade.md`).
