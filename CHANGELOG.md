# Changelog

All notable changes are listed here. The format follows [Keep a Changelog](https://keepachangelog.com/en/1.1.0/) and versions follow [Semantic Versioning](https://semver.org/).

## [Unreleased]

### Fixed

- **`@container style()` range queries** (CSS Conditional 5): `style(--x > 10px)`, `style(10 < --n <= 20)`, `style(1px <= 1em)`, with `var()`, `env()`, `attr()` and `calc()` on either side. Types must match (the number 0 is a zero length beside a length); an invalid side makes the range false. All 24 range cases of WPT `query-evaluation-style.html` pass, with the 40 custom-property cases of the same page.
- **`slot.assign()` signals the slot** whenever its manually assigned nodes change, also when none of them is a child of the host and nothing is slotted (Chrome 156 does; DOM only signals when the assigned nodes change).

### Changed

- **Computed values are written as Chrome 156 writes them** (`docs/cascade.md`, "Computed forms as Chrome 156 writes them"; `testdata/chrome/computed-forms-156.tsv` holds the recorded rows). Behaviour changes toward Chrome and the specification:
  - `GetComputedValue` of `margin`, `padding`, `inset`, `scroll-margin`, `scroll-padding`, their `-block` and `-inline` forms, `gap`, `overscroll-behavior`, `contain-intrinsic-size`, `flex`, `flex-flow`, `outline`, `column-rule`, `list-style`, `columns`, `container`, `text-decoration`, `animation`, `transition`, `font` and `background` is built from the computed longhands (these read empty or a wrong text before).
  - Numbers in computed values, colors included, have six significant digits (they were full precision, and six decimals in colors): `1.23457px`, `color(srgb 0.00130719 ...)`, `1.23457e+06px`; an alpha below 1 that rounds to 255 keeps `rgba(..., 1)`.
  - Colors in `border-*-color`, `column-rule-color`, `text-decoration-color`, `caret-color`, `accent-color`, `fill`, `stroke`, `scrollbar-color`, `flood-color`, `stop-color`, `lighting-color`, gradients, shadows and `filter` are computed colors (`red` is `rgb(255, 0, 0)`, `color-mix()` is its result, `lab(50% 20 -30)` is `lab(50 20 -30)`). `box-shadow` and `text-shadow` write color first and every length.
  - `animation-duration` reads `0s` for `auto`; timing functions are canonical (`steps(4)`, `steps(1, start)`, `linear(0 0%, 1 100%)`); `font-stretch` is a percentage; a number or percentage `line-height` is px of the font size; `outline-offset`, `border-spacing`, `column-width` and `column-rule-width` are px; `background-*` longhands have one value per image layer with keyword positions as percentages; `aspect-ratio` writes both terms; `text-decoration-line` has a fixed keyword order.

## [1.9.0-preview.1] - 2026-12-05

### Fixed

- **`color-mix()` mixes `currentcolor` with the element's color** (CSS Color 5): `ColorParseOptions.CurrentColor` is the new input, `ComputedStyle` supplies the element's color, and with none a `currentcolor` operand stays transparent black. A math function that computes to a percentage is a mix percentage (`calc(25% + 25%)`), clamped to 0..100%. Dark-scheme system colours inside a mix are covered by tests.
- **`pointer-events: bounding-box`** (SVG 2) is a typed value, `PointerEventsValue.BoundingBox`.
- **`font: caption | icon | menu | message-box | small-caption | status-bar`** computes to 16px Arial, as headless Chrome on Linux reports (it was 13.3333px and the context's default family); the form-control sheet keeps its own 13.3333px.
- **Grid placement keeps identifier escapes** through `grid-area`, `grid-row` and `grid-column` expansion and serialization (`\31 23` stays `\31 23`; the space of the escape is no separator).
- **Media features:** `-webkit-min-device-pixel-ratio` and `-webkit-max-device-pixel-ratio` (Compatibility Standard); `overflow-inline` is `none` in print (Media Queries 4). **`@supports (grid-template-columns: masonry)` is false**: `masonry` was a keyword of an early CSS Grid 3 draft and is no longer a track-list value (Behaviour change: `grid-template-rows|columns: masonry` is now invalid; use `display: grid-lanes`).
- **Logical properties use the used direction**: with `text-orientation: upright` under `vertical-rl` or `vertical-lr` the used `direction` is `ltr` (CSS Writing Modes 4 section 5.1), so `margin-inline-start` maps to the top. The `sideways-*` modes keep the specified direction.
- **Computed calculations are clamped to the property's range** (CSS Values 4 section 10.12): `width: calc(-5px)` computes to `0px`, and a calculation that folds to one value is that value without `calc()` (`animation-delay: calc(1s + 500ms)` is `1.5s`). `animation-duration: calc(-1s)` and `transition-duration: calc(-1s)` are valid and clamp, as in browsers.
- **Animation and transition lists in computed values**: items are joined with `, `, durations and delays are in seconds, and `animation-delay` reads `0s` when unset instead of the empty string.
- **`shape-image-threshold` computes to a number in [0,1]**, a percentage included.
- **`border-radius` expands to its four corner longhands** (it used to stay under its own name, so the corners read `0px` and a later corner declaration did not override it). Behaviour change: the HTML Standard's `select { border-radius: 0.5em }` now reaches the cascade, so the control sheet resets it to `0px`, which is what Chrome computes.

### Changed

- **A NativeAOT program that only parses is about 70 KB smaller** (1,970,672 B against 2,041,040 B for `MutableDocument.Parse("<p>x</p>")` on linux-x64): attributes of parser-created elements no longer go through the checkedness hook, which is a no-op for an element that is not yet in a tree, so the radio-group and form-state code is no longer reachable from `Parse`. No behaviour change.
- **`@container` rules were skipped with a diagnostic; they are now evaluated.** Documents with no `@container` rule and no supplied sizes are unaffected.
- The `container` shorthand expands to `container-name` and `container-type`.
- `::before::marker` and `::after::marker` are valid selectors; other chains after `::before` / `::after` stay invalid.

### Added

- **`CustomPropertyOverrides`** and `GetStyle(Node, CustomPropertyOverrides?)` on `DocumentStyles` and `LiveDocumentStyles`: values for custom properties in the animation or transition origin of the cascade, so a host that animates registered properties gets `var()` in standard properties, registered-property computation (under the element's `color-scheme`), invalid-at-computed-value-time handling and inheritance into descendants right. Reads with no overrides cost nothing (`docs/cascade.md`).
- **`ComputedStyle.Zoom`**, `TypedProperties.TryParseZoom`: `zoom` computes to a number (a percentage converted), is not inherited and starts at 1. Its effect on layout is the renderer's.
- **`ColorParseOptions.CurrentColor`** (additive) and **`PointerEventsValue.BoundingBox`** (additive).
- **Computed values of the border shorthands**: `GetComputedValue` writes `border`, `border-top` and the other sides, `border-width|style|color`, `border-block`, `border-inline`, their logical side, width, style and color forms, `border-image` and `border-radius` from the computed longhands (`docs/cascade.md`).
- **Container queries and container query length units** (CSS Conditional 5 sections 5-7, CSS Containment 3). The library has no layout, so the caller supplies the sizes: `ContainerSize`, `ContainerSizes` and `StyleContext.ContainerSizes` / `WithContainerSizes` give each container's content-box size in CSS pixels. `@container` rules apply when their size features (`width`, `height`, `inline-size`, `block-size`, `aspect-ratio`, `orientation`, range syntax, `and`/`or`/`not`, names) hold and when `style(--custom)` queries hold; `cqw`, `cqh`, `cqi`, `cqb`, `cqmin` and `cqmax` resolve against the nearest eligible container per axis. A container with no supplied size is unknown: its queries do not apply and its units use the small viewport. `DocumentStyles.WithContext` restyles only the descendants of containers whose size changed. See `docs/cascade.md`.
- `PseudoElementKind.BeforeMarker` and `AfterMarker`: styles for `::before::marker` and `::after::marker` (CSS Pseudo-Elements 4 section 4.2), inheriting from the `::before` / `::after` style.

## [1.8.0] - 2026-12-05

### Fixed

- **A declarative `<template shadowrootmode>` on a host that already has a shadow root** (one a script attached during the parse) is an ordinary template, as HTML 13.2.6.4.4 says; the parse used to throw out of the host seam and never finish. The parser also checks the host's custom-element and depth conditions before it attaches, so no exception can leave it.
- **`MutableDocument.ParseXml` documents have the global custom element registry**, as parsed HTML documents do, so `define` upgrades parsed elements and `createElement` constructs. `ParseFromString` keeps the null registry of a document with no browsing context.
- **`slot.assign()` accepts nodes of another document** instead of throwing `WrongDocument`; they are assigned once adopted into the slot's document and children of the host (DOM 4.2.2.4).
- **Behaviour change:** `light-dark()` and system colours follow the element's used `color-scheme`; with `color-scheme: normal` (or none) that is light, as CSS Color Adjust 1 says, even when `prefers-color-scheme` is dark. A list naming both schemes follows the media preference. A registered `<color>` custom property computes `light-dark()` and system colours under that scheme, so `background-color: var(--x)` is green for `color-scheme: dark; --x: light-dark(red, green)`. System colours have a dark palette for the dark scheme.
- Importing a node into another `MutableDocument` keeps the reference target of a clonable shadow root it brings along.

### Changed

- **Manually assigned slot nodes survive adoption.** `slot.assign()` assignments follow a node or slot adopted into another document and back, at their old position in the list (`docs/dom-node-model.md` section 6). A live `matches`/`querySelectorAll` after an `assign` no longer reads a stale list, so `:has-slotted` matches a slot with a manually assigned node.
- **A `form` attribute names a form only while its control is connected** (HTML 4.10.18.3); an unconnected control with the attribute uses its nearest ancestor form.
- **`:has-slotted` rules restyle after a host's light children change.** A live restyle after an insertion, removal or move now compares the rules that mention `:has-slotted` between the old and the new document, so a slot's sibling and descendant rules (`slot:not(:has-slotted) + p`) follow the assignment, as CSS Scoping 1 section 3.4 asks. Before, only the slot itself was marked and its dependents kept the old style until a full recompute.
- **`env()` is substituted** (CSS Environment Variables 1): the safe-area, keyboard-inset and text-scale variables take their desktop values, an unknown name or a name with the wrong indices takes the fallback, and a declaration holding `env()` waits for substitution like one holding `var()` (`docs/cascade.md`).
- **Form controls compute as Chrome's do**: the user-agent sheet gives them Chrome's platform font, borders, padding, backgrounds, cursors and disabled colours, and computed forms follow Chrome 156 for nested `calc()`/`min()`, unitless zero lengths, border and outline widths, `currentcolor` and deprecated system colours in border and outline colours, and `word-spacing: normal`. SVG elements below the outermost `svg` are `position: static`. On the Lit, Shoelace and Material Web pages the values that differ from Chrome fell from 1.74% to 0.02% (`docs/shadow-dom.md`).
- **Accessibility names on component pages**: a name from contents reads the descendants Chrome reads (not `group`, `toolbar`, the landmarks and the like), reads text assigned to a hidden slot that sits inside an element, and an element labelled through a chain that leads back to itself reads its own contents once. Profile entries `name-descendant-roles`, `name-hidden-slot-text` and `name-labelledby-root-content`.
- **`container-name` rejects `and`, `not` and `or`** (CSS Containment 3).
- **Accessibility tree: a slot that an author style gives a box** (`display: block` or `inline-block`, as Shoelace and Material Web do for the slot that holds a label) is the generic container it then is when rendered facts are supplied: exposed when it holds inline content, otherwise ignored, and with no node when nothing is assigned. Without facts, and for a slot with `display: contents`, nothing changes (profile entry `slot-with-box`).
- `GrammarSoundnessTests` also counts the declarations the grammar accepts and the cascade check drops (`ONEHTML_SOUNDNESS_SUMMARY` names a file for the counts and the list).
- Tooling: `OneHtml.Differential components --negative-control` perturbs every 50th Chrome value and fails unless each is reported.
- Tooling: the component parity harness (`tools/components`, `OneHtml.Differential components`) loads Lit, Shoelace and Material Web pages in Chrome and compares computed styles and the accessibility tree per element; the numbers are in `docs/shadow-dom.md` section 11.
- **A focus change on a document with shadow roots takes the narrow path again.** `DocumentStyles.WithContext` walks the flat tree from the focused element (so a host matches `:focus`, and `:focus-within` reaches across roots and `delegatesFocus`), checks only the elements the focus anchors reach, and compares scoped rules (`:host()`, `::slotted()`, `::part()`) on hosts, slotted elements and part carriers rather than on every element. The result is unchanged. A selector that reads focus through a combinator inside a logical argument, or a sideways `:has()`, still takes the scan of every element.

### Added

- **`MutableNode.FormOwner`** (HTML 4.10.18.3): the form owner of a form-associated element on a live tree, with the `form` attribute (connected controls only) and reference targets; the live read API now sees reference targets, so labels and ID references through them work mid-transaction too.
- **`PseudoElementKind.Backdrop`**: `GetPseudoStyle` serves `::backdrop` for an element the form state says is in the top layer (`PopoverOpen` or `Modal`), inheriting from the originating element (`docs/cascade.md`).
- **Popovers in sequential focus order**: a showing popover's focusable contents follow its invoker in `Focus.SequentialOrder` and `Focus.NextSequential`, and in the new `ShadowDom.SequentialFocusOrder` and `NextSequentialFocus` overloads that take `FormStateOverrides` (`docs/events.md` section 6).
- **Declarative shadow roots can adopt style sheets by specifier** (`shadowrootadoptedstylesheets`, a tentative proposal that Chrome 156 does not ship; `docs/shadow-dom.md` section 12). `Node.AdoptedStyleSheetSpecifiers` and `MutableNode.AdoptedStyleSheetSpecifiers` hold the raw value, which parsing, serialization, edits, clones and imports keep. The host resolves specifiers through `MutableDocument.AdoptedSheetSpecifierResolver` (also `MutableDocumentOptions.AdoptedSheetSpecifierResolver`) returning `AdoptedSheetResolution.Ready`, `Pending` or `Unresolvable`; a pending sheet is an empty stand-in (`ConstructedStyleSheet.PendingKey`) that `MutableDocument.CompleteAdoptedSheet` replaces wherever it is adopted.
- **`PseudoElementKind.DetailsContent`**: `GetPseudoStyle` serves `::details-content` of a `details` element, including through `::slotted()` and `::part()`.
- **`CounterStyleFormatter`** (`RecursiveAI.OneHtml.Css`): evaluates counter styles per CSS Counter Styles 3: `Format` for `counter()` text and `FormatMarker` with prefix and suffix. It handles every system (cyclic, numeric, alphabetic, symbolic, additive, fixed, extends), `negative`, `range`, `pad` and `fallback` with loop detection, math functions in integer descriptors, tree-scoped names, and the predefined styles the library formats; create one from `DocumentStyles` or `LiveDocumentStyles`. The accessibility tree's `counter()` and `counters()` use it, so custom `@counter-style` rules show in names. See `docs/cascade.md`.
- **`@counter-style` rules in the cascade** (CSS Counter Styles 3, `docs/cascade.md`): `DocumentStyles.GetCounterStyleRules(scope)` (also on `LiveDocumentStyles`) lists the effective rules of a document or shadow tree in cascade order, and `FindCounterStyleRule(name, scope)` resolves a tree-scoped name. A `CounterStyleRule` carries its `CounterStyleDescriptor`s (`system`, `negative`, `prefix`, `suffix`, `range`, `pad`, `fallback`, `symbols`, `additive-symbols`, `speak-as`) as component values and a normalized value text. The names `none`, `decimal`, the predefined symbolic styles and CSS-wide keywords are refused, an invalid descriptor is dropped alone, a rule that defines no counter style (too few symbols, symbols with `extends`) does not take part, and `@media`, `@supports`, `@layer` and shadow-tree scoping work as for `@keyframes`. Counter values are evaluated by `CounterStyleFormatter`.

## [1.8.0-preview.5] - 2026-12-05

### Changed

- **Images are checked against their Images 4 grammars**: gradients (linear, radial, conic and the repeating forms, with direction, shape, size, position, colour-interpolation method, colour stops and hints), `image(<color>)`, `image-set()`, `cross-fade()` and `light-dark(<image>, <image>)`. `IsSupported`, the typed `background-image` and the shorthands that read an image (`background`, `mask`, `list-style`, `border-image`) now reject a gradient or image function with bad arguments, and accept `light-dark()` of two images. `cursor` accepts `light-dark()` of two images or image sets.
- A range written on a type in a value definition (`<percentage [0,100]>`) now bounds literal numbers and percentages from above too, so `palette-mix()` and `cross-fade()` reject 150%.
- `outline: invert solid` is invalid (`invert` was removed from CSS UI 4), `offset-path: path(nonzero, "...")` is invalid (`path()` takes no fill rule there), and a lone `alphabetic` is a valid `text-box-edge`.
- **`grid-template`, `grid`, `mask` and `offset` now expand to their longhands** (they used to stay under their own name and set no longhand, so a declaration like `grid-template: "a b" / 1fr 1fr` left `grid-template-columns` at its initial value); the shorthand itself now reads back by serialization. `text-box` is a shorthand in the property table (`text-box-trim`, `text-box-edge`). See `docs/cascade.md`.
- The typed `font-weight` and `font-style` accept a math function that reads the environment (`sign()` over container-query units) and `oblique calc(...)`, clamping the result (Fonts 4 section 2.3).
- `slotchange` fired by the notify step is trusted (`IsTrusted` is true), as DOM 4.2.2.5 asks; it was untrusted.
- A customized built-in made by its own constructor (`CustomElementRegistry.ConstructHtmlElement` with an empty construction stack) now has its definition name as its is value, so `CloneNode` of it finds the definition and the copy is the same customized element.
- `:focus` matches a shadow host whenever something in its shadow tree is focused, not only for a root that delegates focus, and no longer matches a host for a focused element assigned to its slot. `:focus` rules on a host restyle when focus moves in or out.
- Inserting a template, or a node that contains it, into its own template contents (or into a descendant of them) throws `HierarchyRequest` (DOM 4.2.3): the host-including ancestor check now steps from template contents to the template element.

### Added

- **Shorthand expansion and serialization for `text-box`, `grid-template` (with the ASCII-art areas form and line names), `grid`, `mask` (multi-layer) and `offset`**, and `background` takes `text` and `border-area` as clip keywords; each writes back through `GetPropertyValue` where its longhands allow one value (`background` too, layer by layer). The WPT CSS parsing replay passes 5,868 calls and lists 9 failures (was 5,786 and 92).
- **`PseudoElementKind` gains** `ScrollMarkerGroup`, `SpellingError`, `GrammarError`, `FileSelectorButton` and ten `ScrollButton*` members (`::scroll-button(up|down|left|right|block-start|block-end|inline-start|inline-end|prev|next)`; a `::scroll-button(*)` rule styles all ten). `::spelling-error` and `::grammar-error` are highlight pseudo-elements like `::selection` (highlight properties only, highlight inheritance). `::file-selector-button` exists on `input type=file`, with the user-agent rule. The pseudo-element cache key is now 6 bits wide.
- **Functional `:has-slotted(<compound-selector>)`** (CSS Scoping 1 section 3.4): matches a slot that has a flattened assigned element matching the argument (a compound, optionally chained with `+` and `~`); its specificity is that of a pseudo-class plus the argument's.
- `CustomElementDefinition.AttributeChangedNs(element, localName, oldValue, newValue, namespaceUri)`: the attribute's namespace as a URI, so any `setAttributeNS` namespace reaches the host. The default calls `AttributeChanged` with the matching `AttributeNamespace`, so existing definitions are unchanged.

## [1.8.0-preview.4] - 2026-12-05

### Changed

- `DeclarationSupport.IsSupported` (and `CSS.supports`, style setters) now rejects invalid values for about 100 properties that used to accept anything their table entry could not decide, from hand-written value definitions: blend modes, `isolation`, background and mask layers, `box-shadow`, `text-shadow`, grid track lists, line names and areas, filters, transforms, `clip-path`/`shape-outside`/`offset-path` shapes, `offset`, counters, `content`, `list-style`, `cursor`, `will-change`, font feature and variation settings, `font-palette`, `aspect-ratio`, `contain-intrinsic-*`, column rules, `scroll-padding`, text-box and text-spacing properties, `animation-range-*`, and more. It also accepts values it refused: `ruby-overhang: none`, `outline-color: auto`, `text-emphasis-position: auto`, `line-clamp` with a continue keyword, `contain-intrinsic-size: auto 1px 1px`, polygon corner rounding. See `docs/cssom-support.md` section 3.
- `Shorthands.Expand` splits `flex`, `flex-flow`, `size`, `animation-range` and `border-image`; `scroll-margin`/`scroll-padding` write a bare zero as `0px`.
- The XML parser (`ParseXml`, `SetInnerXml`, `ParseXmlFragment`) gives an HTML element with a `customelementregistry` attribute, and the elements inside it, a null custom element registry that stays null, as the HTML parser does.
- `input`, `change`, `submit` and `reset` events made by an activation are trusted when the click that activated the element was, and untrusted after `click()` or a script-made click (HTML 4.10.5.1.15, 4.10.21.3). They were always untrusted. A label's forwarded click stays untrusted, so the events it causes are too. See `docs/events.md` section 4.
- **A document made without a browsing context has a null custom element registry** (DOM 4.5 Document; HTML 4.13.4), as in a browser: `MutableDocument.CreateHtmlDocument`, `ImplementationCreateDocument`, `CreateEmpty`, `ParseFromString` and `CloneDocument` documents (a document made by `Parse` or `Create`, a window's, still has the global registry). Elements and shadow roots made there have a null registry until `CustomElementRegistry.Initialize` is called on them or on the document (which gives the document, and every element of its tree with a null registry, that scoped registry, once); a global registry given to `CreateElement`, `ImportNode` or `AttachShadow` of such a document is `NotSupportedError`, and `Initialize` with it throws. Adopting or importing a node into such a document turns its global registry into null and keeps a scoped one (DOM "effective global custom element registry"); serialization writes `shadowrootcustomelementregistry` by the HTML 13.3 rule for these documents. See `docs/custom-elements.md`.
- A click on a checkbox or radio button changes checkedness and the dirty flag, not the `checked` attribute (HTML 4.10.5.4 keeps checkedness apart from the attribute), so toggling is no longer an attribute edit and does not appear in change sets; hosts feed `MutableDocument.GetFormStateOverrides(snapshot)` to `StyleContext.FormState` or `TakeFormStateChanges` to `LiveDocumentStyles.ApplyFormState`; a disabled form control has no activation behaviour (no toggle, `input`/`change`, submit, reset or label forwarding); a reset button resets checkedness and selectedness; a canceled radio click restores a radio that was already checked. The user-agent sheet's `[popover]:not(:popover-open)` now hides a popover until `PopoverOpen` is fed.
- `DocumentChanges.FlatChildrenChanged` is narrower: a slot whose assigned nodes end a commit as they began (the same nodes assigned again, or nodes moved to another slot and back) is no longer listed, and a slot with assigned nodes is not listed for changes to its fallback content, which is not in the flat tree. Each commit still reports its own changes: an insertion in one commit and its removal in the next are both reported by their commits (only `ChangesSince` nets them out). `SlotsChanged` and slotchange signalling are unchanged.

### Added

- **Input values on the node** (HTML 4.10.5.4 value modes, 4.10.11): `MutableNode.Value` (`input.value`, `textarea.value`) with the dirty value flag (`ValueIsDirty`), per-type value sanitization, reset by `ResetFormState`. `FormStateKind.Value`, `FormStateChange.InputValue` / `Text`, `FormStateOverrides.GetValue` / `WithValue`: `:placeholder-shown`, `:in-range`, `:out-of-range`, `:valid`, `:invalid` and the accessibility tree read the value a user or script set, and `TakeFormStateChanges` / `LiveDocumentStyles.ApplyFormState` carry it. These selectors are now state-dependent rules (`SelectorDependencies.ScriptFormState`), matched for each element's cascade. `FormStateOverrides.GetDifferences` lists the elements whose state differs between two overrides. See `docs/mutable-document.md` section 15.
- **The accessibility tree and the checker follow form state everywhere**: a required `select`'s validity, options' selectedness and disabledness, disabled controls and fieldsets (also focusability), values (`value` state, `aria-valuenow`, embedded control text in names, the inner editor) read `StyleContext.FormState` instead of attributes; the `aria-conditional-attr`, autocomplete and native-background checks read the context's checkedness and disabled state.
- `AccessibilityTree.WithFormState(FormStateOverrides)` and `Checker.Recheck(CheckReport, AccessibilityTree)`: a form-state-only change (no edit, so no change set) updates the tree and re-checks incrementally, equal to a fresh build and check. `WithContext` seeds the name recomputation with the controls whose state differs.
- **Shorthand expansion for `place-content`, `place-items`, `place-self`, `columns`, `grid-area`, `grid-row`, `grid-column`, `font-variant`, `font-synthesis` and the system-font form of `font`** (`caption`, `icon`, `menu`, `message-box`, `small-caption`, `status-bar`: normal style, weight, stretch and line height, `13.3333px`, and the context's default family). They set their longhands, take CSS-wide keywords and `var()`, and `GetPropertyValue` writes them back from the longhands; `grid-row-start` and its siblings validate against the `<grid-line>` grammar, and the `font-variant-*` sub-properties against their own keyword sets. `font-synthesis` also sets `font-synthesis-position`. Previously these shorthands stayed under their own name and set no longhands (`docs/cascade.md`).
- `MutableDocument.EraseAllEventListeners(includeWindow)` (HTML 8.4.3 "erase all event listeners and handlers"): removes every listener and handler of the document and its shadow-including descendants, and optionally of `EventWindow`. `DocumentOpenHost.EraseEventListeners` calls it by default, so `document.open()` erases them (it did nothing before).
- **XML documents** (`docs/xml.md`): `MutableDocument.ParseXml(text, contentType, options)` parses XML 1.0 with Namespaces in XML as HTML 14.2 asks (namespaces and prefixes, CDATA, comments, processing instructions, the doctype, internal-subset entities, the HTML named character references under the eleven XHTML public identifiers, nothing fetched), and gives the `parsererror` document for text that is not well-formed, with `XmlError`, `ParserErrorNamespace` and `XmlSource`. `ParseFromString` routes `text/xml`, `application/xml`, `application/xhtml+xml` and `image/svg+xml` to it (it threw `NotSupportedError` before). `MutableNode.SerializeToXml(requireWellFormed)` and `SerializeChildrenToXml` are the DOM Parsing XML serialization with prefix generation; `MutableNode.SetInnerXml` and `MutableDocument.ParseXmlFragment` are the XML fragment parsing (HTML 14.4), and the existing HTML-named members stay the HTML algorithms. New limits `MutableDocumentOptions.MaxXmlInputLength`, `MaxEntityExpansionChars` and `MaxEntityNesting`. Selectors match names case-sensitively in XML documents. An XML snapshot has no source map, so `Document.Apply` refuses it.
- **Form control state on the node** (`docs/mutable-document.md` section 15): `MutableNode.Checked` (checkedness of an `input`, selectedness of an `option`) with the dirty flag (`CheckednessIsDirty`, `ResetFormState()`); the `checked`/`selected` attributes drive it only while the flag is clear; radio groups and single-choice selects give way. `MutableDocument.GetFormState`/`SetFormState(node, FormStateKind, bool?)`, `GetFormStateOverrides(snapshot)` for `StyleContext.FormState`, and `TakeFormStateChanges(snapshot, list)` for `LiveDocumentStyles.ApplyFormState`. The accessibility tree reads checkedness and selectedness from `StyleContext.FormState`.
- **Host-fed form state**: `FormStateKind.Valid`, `UserInteracted`, `PopoverOpen` and `Modal`, with `FormStateChange` and `FormStateOverrides` members, drive `:valid`/`:invalid` (a host-computed validity), `:user-valid`, `:user-invalid`, `:popover-open` and `:modal`; a change restyles the element and its dependents only.
- **Event hooks**: `EventHostHooks.BeforeSubmit(form, submitter)` (return false to stop the submission), `FocusLabeledControl(label, control)` and `FocusChanged(oldFocus, newFocus)`.
- **Focus source**: `MutableDocument.FocusSource`, `Focus.UpdateWithSource`, `Focus.FocusElementWithSource` and `MutableDocument.GetElementStateChange(snapshot)` carry focus, hover, active and target (with how focus arrived) to `LiveDocumentStyles.ApplyState`.
- **Style sheets set directly on elements** (CSSOM 6.1): `MutableNode.OwnSheet` (`ElementSheet`, with `ElementSheet.FromText`, a `Disabled` flag and a null resource meaning "the element's own") replaces a `style` element's sheet or supplies the sheet that arrived for a `link`, without rewriting the element's text or attributes and without a resolver. A commit reports it in `DocumentChanges.AdoptedStyleSheetsChanged`, and a restyle re-matches only what the old and new rules reach. `StyleSourceOptions.ElementSheets` does the same for immutable documents. See `docs/cssom-support.md`.
- `SelectorList.ToHtmlString()`: `selectorText` as a browser reports it in an HTML document (`A.B>C` is `a.B > c`).
- `DeclarationSupport.IsSupported` matches values against the property's full value definition (sequences, groups, functions, repetition), so `width: x` and `calc(1px+2px)` are not supported. The cascade's own parse-time check is unchanged.
- `SpecifiedValueText.Serialize` writes a value with its math functions simplified (`calc(1px + 2PX)` is `calc(3px)`); `GetComputedValue` resolves a length-valued math function to px.
- System colors compute to sRGB in `GetComputedValue` (the initial `color` is `rgb(0, 0, 0)`), and `StyleContext.DefaultFontFamily` (`"Times New Roman"` by default) is the computed `font-family` when none is declared.
- **Registered custom properties** (CSS Properties and Values API 1): `StyleContext.WithRegisteredProperties(...)`, `StyleContext.RegisteredProperties`, `RegisteredProperty` and `@property` rules. Registered properties compute typed values, inherit only when told to, start from their initial values and fall back to `unset` when a value does not match.
- A declaration of a registered custom property whose value does not match the syntax (and has no `var()`) is dropped at parse time, so an earlier valid declaration stands (Properties and Values API 1 section 2.2); `var()` of a registered property reads its computed value (`--a: 2em` as `<length>` is `20px` in `var(--a)`).
- Fuzz target `registered` (registration syntax, `@property`, value-definition matching, `var()` between registered properties).

### Fixed

- The cascade drops, at parse time, a value that is not in the grammar of `align-items`, `justify-items`, `align-self`, `justify-self`, `align-content` or `justify-content`. `anchor-center` is a value of the `*-self` properties only (CSS Anchor Positioning 1 §3.3), so `align-items: anchor-center` no longer reaches the computed value, while `align-self` and `justify-self` keep it. The same grammars now accept what the current CSS Box Alignment 3 allows and the property table's older text left out: `flow-start`/`flow-end`, and `safe`/`unsafe` before `normal` for the items and self properties. The WPT computed-value pages of `css-align/parsing`, `css-anchor-position/parsing`, `css-page/parsing` and `css-text/parsing` now run; the computed forms that still differ are listed with reasons in `testdata/css/wpt-style-expectations.txt`.
- `DeclarationSupport.IsSupported` (`CSS.supports`, `@supports`) no longer rejects valid declarations that its value-definition matcher could not decide. A `<'property'>` reference stands for the property's whole definition (`border-image: linear-gradient(...) 1 1`, `container: name / inline-size`), `<custom-ident>`, `<dashed-ident>` and `<ident>` match identifiers (`container-name: foo`, `scroll-timeline: --foo inline`), `calc-size()`, `anchor()`, `anchor-size()` and the other functions the type checks do not model are "unknown" where a type refuses them, and a value containing `attr()`, `env()`, `if()` or another arbitrary substitution function anywhere is supported when it is well formed.

## [1.8.0-preview.3] - 2026-12-05

### Changed

- **Inserting a node of another `MutableDocument` adopts it** (`AppendChild`, `PrependChild`, `InsertBefore`, `ReplaceChild`, `ReplaceChildren`); it was a `WrongDocument` error. The call returns the node's new handle (the old one is stale); a refused insertion leaves the node in its document. See `docs/dom-node-model.md`.
- `GetAttribute`, `HasAttribute`, `RemoveAttribute`, `ToggleAttribute` and `SetAttribute` find an attribute by its qualified name whatever its namespace (`getAttribute("xlink:href")` finds the XLink attribute), and a name is valid when it is a DOM "valid attribute local name" (not empty, no ASCII whitespace, NUL, `/`, `=` or `>`; `<` is allowed). `ToggleAttribute` validates the name like `SetAttribute`.
- `ElementNamespace.Other` and `AttributeNamespace.Other` are new enum members for namespaces beyond HTML, SVG and MathML (and XLink, XML, XMLNS); parsed documents never contain them. Code that switches over `ElementNamespace` with a default arm should check for `Other`.
- `DomException` has a public constructor, `DomException(DomExceptionKind, string)`.
- `:lang()` and the accessibility tree's language read the XML-namespace `lang` before `lang`, the `content-language` pragma and the transport language as the last fallback; with an XML `ParseOptions.ContentType` a plain `xml:lang` attribute counts. `lang` in no namespace is ignored on MathML elements. Pseudo-element names are covered by tests for any ASCII case.

### Added

- Adopting or importing a node between `MutableDocument`s keeps its scoped custom element registry and a kept-null registry, and gives a global registry the new document's (DOM 4.5 "adopt"; `docs/custom-elements.md`). `ImportNode(node, deep, registry)` is one method: `deep` is now false by default, as in `importNode`, and the optional `registry` is the fallback registry for copies that have none.
- **A complete node model for a script runtime** (`docs/dom-node-model.md`):
  - Cross-document operations: `MutableDocument.AdoptNode`, `ImportNode` (for nodes and attribute nodes), `CloneDocument`, `MutableNode.CloneNode()`, and adoption by insertion. A moved subtree keeps its shadow roots, template content, attributes, attribute nodes, namespaces and custom element state; the custom element `adoptedCallback` runs; `MutationHooks.NodeAdopted(old, new)` and `AttributeAdopted` say which new handle replaces which old one and `AdoptingSteps` is now called. `MutableDocument.TemplateContentsOwnerDocument` and `NodeDocumentOf`.
  - Documents: `MutableDocument.CreateHtmlDocument(title)`, `ImplementationCreateDocument(ns, qualifiedName, doctype)`, `CreateEmpty()`, `ParseFromString(html, mimeType)`, `IsXmlDocument`, `ContentType`, `CompatMode`, `CreateElementDom` (`createElement` for HTML and XML documents).
  - Namespaces: `CreateElementNS` with the DOM's "validate and extract"; `NamespaceUri`, `Prefix`, `QualifiedName`, `TagName` on `MutableNode`; `SetAttributeNS`, `GetAttributeNS`, `HasAttributeNS`, `RemoveAttributeNS`; `LookupNamespaceUri`, `LookupPrefix`, `IsDefaultNamespace`. Elements and attributes in any namespace are carried through snapshots (`Node.Prefix`, `Node.QualifiedName`, `Attr.NamespaceUri`, `Attr.Prefix`) and serialized as HTML 13.3 says; documents that never use them pay nothing.
  - Attribute nodes: `MutableAttrNode` (`GetAttributeNode`, `GetAttributeNodeNS`, `AttributeNodeAt`, `SetAttributeNode`, `RemoveAttributeNode`, `CreateAttribute`, `CreateAttributeNS`, `ReleaseAttribute`) with a stable identity while the attribute exists, `InUseAttributeError`, `Value`, `OwnerElement` and `MutationHooks.AttributeChangeStepsNs`.
  - Node types: `CreateDocumentType` and `Doctype` (with public and system identifiers), `CreateProcessingInstruction`, `CreateCDataSection` (XML documents), `NodeType`, `NodeName`, `NodeValue`, `IsEqualNode`, `IsSameNode`, `CompareDocumentPosition` (nodes and attributes, disconnected trees), `Contains`; `Normalize` leaves CDATA sections alone.
  - `MutableNode.ClassList` and `MutableNode.Part` (`MutableTokenList`: `Add`, `Remove`, `Toggle`, `Replace`, `Contains`, `Item`, `Count`, `Value`).
- **CSS Grid Lanes in the cascade** (CSS Grid Layout 3). `display: grid-lanes`, `inline-grid-lanes` and the two-keyword forms parse and compute, with `DisplayInside.GridLanes` (blockified for floats and absolutely positioned boxes like `grid`). The property table gains `fit-tolerance` (from the editor's draft) and `flow-tolerance` (its former name, an alias), `grid-lanes-direction`, `grid-lanes-pack` and the `grid-lanes` shorthand (the last three follow the web-platform-tests tentative tests, since the draft leaves them open). Values are validated at parse time, `fit-tolerance` computes to px, and `grid-lanes-direction` serializes canonically. Behaviour: `docs/cascade.md`, "Grid lanes".
- `ComputedStyle.IsExplicitInherit(property)`: whether the winning declaration is `inherit` (as opposed to inheriting by default), through shorthands and `all`; a `var()` producing a keyword is not. `Node.Language` and `ParseOptions.ContentLanguage`.
- `IncrementalParser`: an HTML parser that reads input as it arrives and builds into a `MutableDocument` (HTML 13.2 with scripting, 8.4.3 `document.write`). `Feed(bytes)` sniffs the encoding (byte order mark, `IncrementalParserOptions.ContentType`, the `<meta>` prescan) and decodes as bytes come; `Feed(chars)`, `End()`, `Resume()`, `Write` and `Writeln`. Results (`ParserResult`, `ParserStatus`): `NeedMoreInput`, `Yielded` (a token or time budget), `ScriptReady` (the script element, popped and before it is prepared), `EndOfDocument` and `EncodingChange` (a `<meta>` named an encoding the bytes read so far cannot be switched to). The parser tracks the script nesting level, keeps the insertion point for `Write` (no cost in proportion to the input after it), has limits for script nesting and written characters, attaches declarative shadow roots while streaming, and never commits. Parser-made nodes fire the mutation hooks and produce mutation records. Custom elements are constructed through `CustomElementRegistry.CreateElementForToken`, inside the element queue the standard asks for. The tokenizer reads from a growing buffer and waits for more input when a token or a decision is cut off, so tokens do not depend on how the input is split. `docs/incremental-parser.md`.
- `DocumentInput` and `DocumentOpenHost`: `document.open()`, `document.close()`, `document.write()` and `writeln()` when there may be no active parser (HTML 8.4): the document open steps (the children go through the ordinary removal steps, no-quirks mode, a new script-created parser), the close steps, the implicit open of a write with no insertion point, "active parser was aborted", the unload and ignore-destructive-writes counters, and the throw-on-dynamic-markup-insertion counter of the custom element registry. The browsing-context parts (XML, origin, navigation, event listeners, URL and history, readiness) are overridable steps of `DocumentOpenHost`. `IncrementalParser.Abort()`, `IsAborted`, `IsScriptCreated`, `IsEnded`; `MutableDocument.Mode` (compatibility mode).
- `selectedcontent` is filled by DOM steps in the mutable layer (inserting, removing and changing `option`, `select` and `selectedcontent` elements, and the parser popping an option), so a script's edits and the incremental parser agree with the batch parser on the html5lib cases. `select multiple` is not given clones of its options.
- **Scoped custom element registries** (HTML 4.13.4 and 4.13.6, DOM 4.5 and 4.9): `MutableDocument.CreateScopedCustomElementRegistry()`, `CustomElementRegistry.IsScoped`, `Initialize(root)` and `ResolveConstructor(identity)`, `MutableNode.CustomElementRegistry`, `MutableDocument.GetCustomElementRegistry`, `CreateElement(name, ns, isValue, registry)`, `MutableDocument.ImportNode(node, deep, registry)`, `ShadowRootInit.CustomElementRegistry` and `CustomElementRegistryIsSet`, `CreateElementForToken(..., registryParent, forFragment)`. The parser's `customelementregistry` attribute and the `shadowrootcustomelementregistry` template attribute make null registries; elements and shadow roots have their own registry through creation, cloning, parsing, `attachShadow`, template content and adoption out of it; serialization writes `is`, `customelementregistry` and `shadowrootcustomelementregistry`. See `docs/custom-elements.md` section 11.
- `ElementInternals.ShadowRoot` (HTML 4.13.7).
- `PseudoElementKind.FirstLine` and `FirstLetter`: `GetPseudoStyle` on `DocumentStyles` and `LiveDocumentStyles` serves `::first-line` and `::first-letter` with the properties that apply to them. See `docs/cascade.md`.
- A live query on the mutable tree answers `:defined` and `:state()` from the document's own custom element state when the host has set no `CustomElementStates`, so it agrees with the same query on a snapshot. The streaming parser gives the elements it creates the same custom element registries as a whole-page parse, and reads `shadowrootreferencetarget` into the live tree.
- **Live ranges and node iterators on the mutable layer** (DOM Standard 5.5 and 6.1, the mutation-time half): `MutableDocument.LiveRanges` (`LiveRangeSet`) registers `LiveRange` handles (`Register(start, end)`, readable `Start`/`End` as `BoundaryPoint`, `Set`, `SetStart`, `SetEnd`, `Unregister`) and `LiveNodeIterator` records (`RegisterIterator(root, reference, pointerBeforeReference)`, candidate reference). Insert, remove (including the NodeIterator pre-remove steps), replace, replace all, replace data and `setData`, split text and normalize adjust registered points as the DOM Standard says, in any tree including detached and shadow trees; with nothing registered the edit paths do no extra work and allocate nothing. Adds `MutableNode.SplitText(offset)` and `MutableDocumentOptions.MaxLiveRanges`. See `docs/live-ranges.md`.
- **Shadow root reference targets** (the `shadowrootreferencetarget` attribute, `ShadowRootInit.ReferenceTarget`, `MutableNode.ReferenceTarget` and `SetReferenceTarget`): an ID reference to a host resolves to the element its root names. `Node.ReferenceTarget`, `ResolveReferenceTarget()`, `GetReferencedElement(id)`, `Control`, `Labels` and `FormOwner`. The accessibility tree (names, relations, label controls, form owners, broken-reference diagnostics) and the checker's label and ID-reference rules follow them; documents that use reference targets are rebuilt in full by `AccessibilityTree.Update` and re-checked in full by `Recheck`, with the reason reported. `aria-owns` is not followed. See `docs/shadow-dom.md` section 9.

### Fixed

- Presentational hints for `width` and `height` follow HTML 15.4.3: `canvas` no longer gets a `width`/`height` hint, only `aspect-ratio: auto W / H`; `img`, `video` and `input type=image` get `aspect-ratio: auto W / H` as well (dimension rules: both valid, neither a percentage), and `input type=image` gets the dimension hints.
- A subtree copied by `CloneNode` or `Import` had its heights recorded too small (it is built top-down), so the `MaxDepth` check of a later insertion could let a copy deeper than the limit in. The heights of a copy are now recomputed bottom-up.
- `GetElementsByTagName` and `GetElementsByTagNameNS` live collections match by qualified name and by any namespace URI (an element made with `createElementNS` in no namespace matches `null`).

## [1.8.0-preview.2] - 2026-12-05

### Changed

- **Declarative shadow roots are on by default.** `ParseOptions.DeclarativeShadowRoots` is true unless set otherwise, as the HTML Standard says for a document the browser navigates to. A `<template shadowrootmode=open|closed>` inside an element that can host a shadow root now becomes that element's shadow root, and the template element is not in the tree. Before, the template stayed an ordinary template whose content was template content. Set the option to false to parse as `innerHTML` does. The mutable layer's `innerHTML`, `outerHTML` and `insertAdjacentHTML` keep the old behaviour.
- `NotSupportedError` is now thrown for attaching a shadow root to an element that cannot host one, to a host that has one, and for cloning or importing a shadow root.
- `AddClass`, `RemoveClass` and `ToggleClass` with an empty token throw `SyntaxError` (they threw `InvalidCharacter`); whitespace in a token is still `InvalidCharacter`.
- `CreateElement` accepts exactly the DOM's valid element local names (a name that starts with a digit, `-` or `.` is `InvalidCharacter`; names with `<` or `}` inside are accepted).
- A reference child, replaced child or removed child that belongs to another document is `NotFound` (it was `WrongDocument`).
- `ReplaceChild` checks the parent type and ancestry before whether the child is a child, as the DOM orders them.

### Added

- **Selector matching and element queries on the live mutable tree**, with edits pending and no commit or snapshot: `MutableNode.Matches`, `Closest`, `QuerySelector` and `QuerySelectorAll` (string or compiled `SelectorList`), `GetElementsByTagName`, `GetElementsByTagNameNS` and `GetElementsByClassName` returning a live `LiveElementCollection` (cached by structure and attribute counters, 0 B per read while nothing it depends on changed), `MutableDocument.GetElementsByName` and `GetElementById`, and `GetElementById` on a document, fragment or shadow root answered from an id table the layer keeps current. They work on attached trees, detached subtrees, document fragments, template content and shadow roots (`:host` forms see the host from inside a root). A bad selector is `DomExceptionKind.SyntaxError`. Host-fed state: `HoverElement`, `ActiveElement`, `TargetElement`, `FocusVisible` (focus comes from `Focus`), `SetCheckedOverride`, `SetDisabledOverride`, `SetIndeterminateOverride`, `ClearFormStateOverrides`, and `CustomElementStates` (`ICustomElementStates`) for `:defined` and `:state()`. Behaviour: `docs/live-queries.md`.

- **DOM events** (`RecursiveAI.OneHtml.Events`): `DomEvent` and its UI Events payload classes (`MouseEvent`, `PointerEvent`, `KeyboardEvent`, `WheelEvent`, `InputEvent`, `CompositionEvent`, `FocusEvent`, `TouchEvent`, `CustomEvent`, `SubmitEvent`); listeners on nodes of a `MutableDocument` and on `HostEventTarget`s (capture, once, passive with the DOM defaults, abort-signal removal, `ListenerToken`, event handler attributes that keep their place); `EventDispatcher.Dispatch` with DOM 2.9 paths, shadow retargeting, closed-tree hiding in `ComposedPath`, related and touch targets, activation behaviour (checkbox and radio toggling with revert, label forwarding, summary, submit and reset, host callbacks through `EventHostHooks`) and a listener-exception report; `HasListeners` and `HasNonPassiveListeners` for events nobody wants; `slotchange` fired from `NotifyMutationObservers`. Reusable events dispatch with no allocation.
- `ShadowDom.GetTheParent`, `Retarget` and `ComposedPath` over snapshot nodes, and the focus helpers: `ShadowDom.FocusDelegate` and `SequentialFocusOrder` over snapshots, and `Focus` over live nodes (`FocusDelegate`, `SequentialOrder`, `FocusElement`, `Unfocus`, `Update` with the blur, focusout, focus, focusin sequence, `ActiveElement`). See `docs/events.md`.
- **The scoped cascade for shadow trees.** `DocumentStyles` and `LiveDocumentStyles` give every element in a shadow tree the style a browser gives it: a root's `<style>`, `<link>` and adopted sheets apply to that tree only; `:host`, `:host()` and `:host-context()` style the host from its root (the host is featureless); `::slotted()` styles the flattened assigned nodes, with `::before` and the other tree-abiding pseudo-elements; `::part()` follows `part` and `exportparts` through nested hosts; the cascade order of CSS Cascade 5 §6.1 across trees (outer context wins for normal declarations, inner for `!important`); `@layer` names per tree; values inherit along the flat tree; hover, `:focus-within` and `:focus` (for a `delegatesFocus` host) cross the boundary; `:has-slotted`. A document without roots is unchanged. Restyle after a commit or an edit, `WithContext` and `LiveDocumentStyles.ApplyState`/`ApplyFormState` restyle only dependents in documents with roots: the changed elements, what the rules that read the change reach, scoped rules that match differently, flat-parent changes, and what inherits below. `@keyframes` are tree-scoped. See `docs/cascade.md`.
- `ConstructedStyleSheet` (`Create`, `ReplaceSync`, `WithMedia`, `WithDisabled`; `@import` refused), `StyleSourceOptions.DocumentAdoptedStyleSheets` and `StyleSourceOptions.ShadowAdoptedStyleSheets`, and on the mutable layer `MutableNode.AdoptedStyleSheets` with `MutableDocument.CreateStyleSourceOptions(snapshot)` and `DocumentChanges.AdoptedStyleSheetsChanged`: setting adopted sheets is a mutation that makes the commit non-empty, and `Restyle(commit)` and `Rebase` apply it.
- `SelectorList.GetScope(index)` and `SelectorScope`: whether a selector has a host form, whether its compound is a featureless host, whether it has `::slotted()`, and its `::part()` names.
- Shadow DOM in the document model, in the same arena and index space as the host: `NodeKind.ShadowRoot`, `ShadowRootMode`, `SlotAssignmentMode`, and on `Node` `ShadowRoot`, `IsShadowHost`, `IsSlot`, `IsShadowRoot`, `Host`, `ShadowRootMode`, `DelegatesFocus`, `SlotAssignment`, `Clonable`, `Serializable`, `IsDeclarativeShadowRoot`, `ContainingShadowRoot`, `IsInShadowTree`, `GetRootNode(composed)` and `GetElementById`.
- Named slot assignment (DOM 4.2.2), `AssignedSlot`, `AssignedNodes(flatten)` and `AssignedElements(flatten)`, and the flat tree of CSS Scoping 2.2: `FlatParent`, `FlatFirstChild`, `FlatLastChild`, `FlatNextSibling`, `FlatPreviousSibling`, `FlatChildren` and `FlatDescendants`. All of them are O(1) per step and allocate nothing.
- `SerializeOptions` and the `Document.SerializeChildren` and `Document.SerializeNode` overloads that write serializable (or listed) shadow roots as `<template shadowrootmode>`, as `getHTML` does.
- Lossless edits inside shadow roots and on the light children of hosts. Saved edits for a node in a shadow tree carry an optional `scope` array (the locator of each host from the document inward, then the node's locator in its own root) in place of `locator`; the format stays version 1. `LocatorGenerator.TryGenerateScoped` generates the path, and a locator inside a root may start at a child of the root.
- `docs/shadow-dom.md`.
- Shadow DOM in the mutable layer: `MutableNode.AttachShadow(ShadowRootInit)`, `ShadowRootInit` (with `ShadowRootInit.Of(root)`), `ShadowRoot`, `Host`, `IsShadowHost`, `IsShadowRoot`, `IsSlot`, `ShadowRootMode`, `DelegatesFocus`, `SlotAssignment`, `Clonable`, `Serializable`, `IsDeclarativeShadowRoot`, `ContainingShadowRoot`, `GetRootNode(composed)`, `AssignedSlot`, `GetAssignedSlot(openOnly)`, `GetAssignedNodes(flatten)`, `GetAssignedElements(flatten)`, `Assign(params nodes)`, `SetHtmlUnsafe`, `GetHtml(serializableShadowRoots, shadowRoots)`, and a tree-scoped `GetElementById`. Slot assignment is live (named and manual); `MutableDocument.PendingSlotChanges` and `TakeSlotChanges()` hold the signal list; `NotifyMutationObservers` runs `MutationHooks.SlotChangeSteps(slot)` for it; `MutableDocument.ParseFragment(html, context, declarativeShadowRoots)` and `MutableDocument.CustomElementDisablesShadow` (with `ParseOptions.CustomElementDisablesShadow`) are the parser seams; `DocumentChanges.FlatChildrenChanged`, `SlotsChanged` and `ShadowRootsAttached` list what a commit changed. See `docs/shadow-dom.md` section 8.
- `MutationObserver` over the mutable layer (DOM Standard 4.3): `MutationObserver`, `MutationObserverInit`, `MutationRecord`, transient registered observers, and a host-driven delivery entry point, `MutableDocument.NotifyMutationObservers()`, with `HasPendingMutationObservers`, `MutationObserverMicrotaskRequested` and `MutationObserverExceptionReporter`. A document with no observer allocates nothing extra per edit. `MutableDocumentOptions.MaxQueuedMutationRecords` bounds queued records. See `docs/mutation-observer.md`.
- `MutableNode.AppendData`, `InsertData`, `DeleteData`, `ReplaceData` and `Normalize`.
- Synchronous mutation hooks at the DOM Standard's insertion, post-connection, removing, children changed, cloning and attribute change steps (and a reserved adopting step): `MutationHooks` and `MutableDocument.AddMutationHooks`, filtered by element local name and namespace. A document with no hooks allocates nothing extra per edit.
- `MutableDocument.TreeVersion` and `GetAttributeVersion(name)`: cheap monotonic change counters, readable mid-transaction.
- `DomExceptionKind` members for every DOM exception name (`HierarchyRequestError`, `NotFoundError`, `InvalidCharacterError`, `WrongDocumentError` as aliases of the existing members, and new `IndexSizeError`, `SyntaxError`, `NamespaceError`, `InvalidStateError`, `NotSupportedError`, `InUseAttributeError`, `InvalidNodeTypeError`, `NotAllowedError`, `TypeError`), and `DomException.Name`. See `docs/mutation-hooks.md`, which also lists the exception each mutating method throws and the order of its checks.

- **Custom elements** over the mutable layer (HTML Standard 4.13): `MutableDocument.CustomElements` (`CustomElementRegistry`: `Define`, `Get`, `GetName`, `Upgrade`, element states, `:defined`), `CustomElementDefinition` (the host's class: observed attributes, callbacks, `disabledFeatures`, `formAssociated`, `Construct`), the custom element reactions stack with the backup element queue and its host microtask hook, synchronous construction for `CreateElement(name, ns, isValue)` and the parser's "create an element for a token" (`CreateElementForToken`), the HTML element constructor steps (`ConstructHtmlElement`), upgrades with the construction stack, customized built-ins (`is`), form-associated callbacks, and `ElementInternals` with `CustomStateSet`, validity and form value. `:state(name)` now matches in snapshots of a mutable document, and `:defined` follows the element's state there. `MutableDocument.CustomElementDisablesShadow` is joined by the registry's own `disabledFeatures` check in `AttachShadow`. A document with no definitions allocates nothing extra per edit. See `docs/custom-elements.md`.
- Upgrades and custom state changes are part of the commit's change set (`DocumentChanges.CustomElementsChanged`), so restyle, `Rebase` and `AccessibilityTree.Update` follow `:defined` and `:state()`. `SelectorDependencies.CustomState`. `ElementInternals` ARIA defaults (`role`, `aria-*`) are the default semantics in the accessibility tree; `Document.GetElementInternalsAriaDefault` and `HasElementInternalsAria` read them from a snapshot.
- A highlight pseudo-element after `::part()` (`::part(x)::selection`) now sees the scoped rules.
- `MutableDocumentOptions.MaxCustomElementNesting` bounds nested reaction scopes and constructors.

### Fixed

- `a-` is a valid custom element name (the production allows an empty tail); it was refused as a declarative shadow host and by `:defined`.
- A control's `form` attribute and its radio group are resolved in the control's own tree, so a form, default button or radio group inside a shadow root is found (they were looked up in the document only).
- Inserting a shadow root as a node inserts its children, as for a document fragment (it was `HierarchyRequestError`).
- Assigning a node to a slot that is in another tree runs slot assignment again for the tree of the slot that lost the node.

- Inserting an element or fragment with one element into a document with a doctype and no element, with no reference child, was refused as if a doctype followed the reference.

## [1.7.0] - 2026-11-30

The stable release of 1.7.0-preview.3, with no changes since it. Compared with 1.6.0:

### Added

- A mutable working layer in `RecursiveAI.OneHtml.Mutation`: `MutableDocument` and `MutableNode` apply the DOM Standard's mutation methods with node handles that keep their identity across commits; `Commit()` returns the net-effect `DocumentChanges`; `WorkingSnapshot` gives an immutable `Document` per committed version without re-parsing; `ChangesSince` merges several commits. See `docs/mutable-document.md`.
- `DocumentStyles.Restyle` from a commit, seeded by its change set; `LiveDocumentStyles.Rebase` and `RestyleResult.ClearedContexts`; `AccessibilityTree.Update` after one commit or several.

### Fixed

- `DocumentStyles.Restyle` restyles a node that moved to another parent but kept its index.
- Value handles keep their array index out of the low half of a by-value register pair, so 64-bit ARM code generation cannot address out of range.

The preview sections below give the detail.

## [1.7.0-preview.3] - 2026-11-30

### Fixed

- `MutableNode`, `ComponentValue`, `ComponentValueList`, `TokenRange` and `AttributeList` declare their array index after their other int field. Passed by value on 64-bit ARM, a handle's two ints share one register, and a code generator has been seen to check the index in the low half but address with the whole register, so a non-zero generation or bound could read or write out of range. Public members and behaviour are unchanged.

## [1.7.0-preview.2] - 2026-11-30

### Added

- `LiveDocumentStyles.Rebase` carries live styles, interaction state and form state over from one snapshot of a `MutableDocument` to the next, without re-running the cascade for unchanged elements. The result equals `LiveDocumentStyles.Create` plus the re-applied state. `RebaseResult.ClearedContexts` reports which of focus, hover, active and target pointed at a removed node.
- `RestyleResult.ClearedContexts`, set by every restyle.
- `AccessibilityTree.Update(DocumentCommit, RestyleResult)` and `Update(DocumentChanges, WorkingSnapshot, WorkingSnapshot, RestyleResult)` update the tree after one commit or several merged with `ChangesSince`. The result equals `Build` on the new snapshot. The update runs only when called, so a program that never asks for the tree pays nothing per commit.

### Changed

- A commit that moves or removes nodes in a very deep tree no longer re-walks ancestors for every touched node (a commit on a 100,000-deep chain went from about 46 s to 0.25 s).

### Fixed

- A commit no longer reports `StyleImpact.StyleSheets` (and so no longer forces a full restyle) when a removed subtree with no `style`, `link`, `base` or doctype inside it was released before the commit. Reordering the children of a `style` element is now reported as a sheet change.

## [1.7.0-preview.1] - 2026-11-30

### Added

- A mutable working layer in `RecursiveAI.OneHtml.Mutation`, for programs that change a live DOM many times a second. `MutableDocument.Create(document)` or `MutableDocument.Parse(html)` starts it. `MutableNode` handles take the DOM Standard's mutation methods (append, insert, replace and remove children, moves by re-inserting an attached node, attributes, the class list, text and character data, `SetInnerHtml`, `InsertAdjacentHtml`, `SetStyleProperty`/`RemoveStyleProperty`), with every check made before anything changes (`DomException`). A handle keeps its identity for the node's whole life, across commits, until a detached subtree is released.
- `MutableDocument.Commit()` closes one transaction and returns a `DocumentCommit` with the net-effect `DocumentChanges`: inserted, removed and moved subtree roots with their parent and sibling anchors, attribute, class-token, inline-style and text changes with old and new values, the parents whose children changed, and the kind of style impact. A commit with nothing pending allocates nothing and returns the previous snapshot. `Observe` delivers each commit in order, and `ChangesSince` merges the changes from an earlier snapshot.
- `WorkingSnapshot` gives an immutable `Document` for a committed version, built without re-parsing, with constant-time maps between snapshot nodes and stable handles (`ToNode`, `ToMutable`, `Contains`, `MapTo`).
- `DocumentStyles.Restyle(commit)` and `Restyle(changes, from, to)` restyle from a commit, seeded by its change set instead of comparing the trees. The result equals computing the styles of the new snapshot afresh.
- Still to come in a later preview: `LiveDocumentStyles.Rebase` and accessibility-tree updates from a commit. See `docs/mutable-document.md`.

### Fixed

- `DocumentStyles.Restyle` restyles a node that moved to another parent but kept its index, such as the last child moved into the previous list item. It used to take that for an unchanged tree.

## [1.6.0] - 2026-11-07

### Added

- `PageOutline.Create(document, styles)` in `RecursiveAI.OneHtml.Accessibility` returns the landmarks and headings of a page without building the accessibility tree: the same elements, in the same order, with the same roles, levels, depths, languages and names as `NavigationLists` over `AccessibilityTree.Build`. Entries are `OutlineLandmark` and `OutlineHeading` and point at document elements. `includeHeadingNames: false` skips the headings' name computation. On an 8 KB page with 236 elements, after parsing and creating the styles, finding the landmarks and headings took about 120–160 µs and 160 KB (the first read of the styles included), against about 360–400 µs and 520–540 KB for building the tree and its navigation lists (best of seven rounds on a loaded machine, indicative). See `docs/reading-view.md`.

### Changed

- Computing styles for the first time is about twice as fast. The rule index now files selectors that have no id, class or type under an attribute they need (`[hidden]`, `:link`, `p[align=left]`) or under the types of a `:heading`, `:is()` or `:where()` list, and leaves out selectors that can never match (`:visited`), so an element is tested against about 5 candidate selectors instead of 35 on a page with only the user-agent rules; an element with no `writing-mode` or `direction` of its own takes its parent's without parsing them; the per-element lookup of the inline-style table and the list allocated for each cold element are gone. On an 8 KB page with 236 elements, computing the style of every element once went from about 355 to about 140 µs, and parsing, creating the styles, building the tree with its navigation lists and reading the style of every element went from about 720–840 µs to about 520–565 µs (best of seven rounds on a loaded machine, indicative). Computed styles are unchanged: every element of 17,291 crawled pages and 2,500 test pages has the same value for every property as before.
- `AccessibilityTree.Build` makes the first role pass only when a section, form or aside needs a name to decide its role, and the hidden-node map reads `content-visibility` by property id instead of by name for every node.
- `DocumentStyles.Create` no longer rebuilds the user-agent rules for every document. They are flattened, indexed and summarised once per compatibility mode, are immutable, and every document and thread shares them; a document adds only its own rules on top. On an 8 KB page with 236 elements, `Create` went from about 480–520 µs and 1.4 MB to about 5–50 µs and 14–26 KB (the rest is the page's own style sheet), and creating the styles and reading the `display` of every element from about 830–900 µs and 1.5 MB to about 295–330 µs and 107–127 KB (best of seven rounds on a loaded machine, indicative). Computed styles are unchanged. A rule limit smaller than the user-agent sheet (`StyleSourceOptions.MaxRules`, `MaxSheets`) still applies as before.
- `AccessibilityTree.Build` allocates about 45% less and runs about 20% faster. Every node used to create an empty `AxStates` that was thrown away when the real one was computed, state building allocated closures and delegates per element, the owned-element check rebuilt its role table and allocated an array per node, and text nodes collapsed their white space twice through a `StringBuilder`. On the 8 KB page with 236 elements it went from about 770 KB and 305 µs to about 430 KB and 245 µs per build once warmed up. The tree, names, roles, states, diagnostics and exports are unchanged.

### Fixed

- `font-size: 0` (a unitless zero) is accepted, as CSS Values 4 §6.1 says a zero `<length>` needs no unit. Before, the declaration was dropped and the element kept its inherited size, so `ComputedStyle.FontSizePx` and `GetComputedValue("font-size")` were not `0` / `0px`. The `font` shorthand already accepted it. Other length properties already accepted a unitless zero.

## [1.5.1] - 2026-10-28

### Fixed

- `LiveDocumentStyles.GetPseudoStyle` no longer throws away every cached generated-box style on each state change. A box is kept while the style it inherits from (the element's, the track's for the slider thumb and fill, the highlight style above for `::selection`) and, when a rule for generated boxes reads interaction state, the state are unchanged, and is otherwise rebuilt on its next read from the shared style table. A state change followed by reads of the boxes now allocates nothing in steady state (before, about 800 bytes per pointer move over a range input with `input:hover::-webkit-slider-thumb` on the page). Computed values are unchanged.

## [1.5.0] - 2026-10-27

### Added

- `PseudoElementKind.SliderThumb`, `SliderTrack` and `SliderFill`: `GetPseudoStyle` on `DocumentStyles` and `LiveDocumentStyles` serves the parts of an `input type=range`. Names: `::slider-thumb`, `::slider-track`, `::slider-fill`, `::-webkit-slider-thumb`, `::-webkit-slider-runnable-track`, `::-moz-range-thumb`, `::-moz-range-track`, `::-moz-range-progress`. Other elements get `null`. The thumb and the fill inherit from the track, the track from the input; the user-agent sheet carries the defaults Chrome 156 reports for the thumb and track; the input's `:hover`, `:active`, `:focus`, `:focus-visible` and `:disabled` before the pseudo-element follow the context, form state and live changes. A state pseudo-class on the part itself is not supported. See `docs/cascade.md`.

### Fixed

- A generated box read from `LiveDocumentStyles.GetPseudoStyle` is recomputed after a state change that restyled elements, so it no longer keeps values inherited from the element's style before the change when no rule for the box reads state.

## [1.4.0] - 2026-10-27

### Added

- `FormStateOverrides`, `FormStateChange`, `FormStateKind`, `StyleContext.FormState` / `WithFormState`, `InteractionState.FormState` and `LiveDocumentStyles.ApplyFormState`: checkedness, disabledness and the `indeterminate` state that a user or script changed, for any number of elements, on both the snapshot path (`DocumentStyles.Create` / `WithContext`) and the live path. `:checked` (and an option's selectedness), `:disabled`, `:enabled`, `:indeterminate`, `:read-only` and `:read-write` read them, with what follows from them (a disabled `fieldset` or `optgroup`, a named radio group). The live path restyles in place with no allocation in steady state and fills `ChangedElementIndices` as for interaction state. Without overrides every value is as before. See `docs/cascade.md`.
- `SelectorDependencies.ScriptFormState`: set on selectors that read form state a script can change.
- `PseudoElementKind.Selection` and `PseudoElementKind.Placeholder`: `GetPseudoStyle` on `DocumentStyles` and `LiveDocumentStyles` now serves `::selection` (highlight properties only, with highlight inheritance from the parent element) and `::placeholder` (text controls with a `placeholder`, with Chrome's user-agent defaults; `::-webkit-input-placeholder` is the same). `RestyleResult.PseudoElementsMayDiffer` covers both. See `docs/cascade.md`.
- `@keyframes` rules in the cascade. `DocumentStyles` and `LiveDocumentStyles` gain `GetKeyframesRule(name)` and `KeyframesRules` (the winning `KeyframesRule` per name, with its blocks, origin and layer), `ResolveKeyframes(style, name, animationIndex)` and `GetAnimationKeyframes(style)` (the keyframes of an element's animations with `var()` substituted from its custom properties, flow-relative properties mapped to physical ones, same-offset blocks merged and ordered and the element's own values added at 0% and 100%, as Chrome's `getKeyframes()` reports them; computed once per style, allocation-free to read again). `RestyleResult.ChangedKeyframes` names the rules a sheet or `style` edit changed. The library runs no clock and interpolates nothing. New types: `KeyframesRule`, `KeyframeBlock`, `KeyframeDeclaration`, `ResolvedKeyframes`, `ResolvedKeyframe`, `KeyframeValue`. See `docs/cascade.md`.
- `position: running(<custom-ident>)` (CSS GCPM 3) is kept as a typed value: `PositionValue.Running` and `ComputedStyle.RunningName`. The accessibility tree and the checker treat a running element as Chrome renders it, in flow.

### Changed

- Rules with `:checked`, `:disabled`, `:enabled`, `:indeterminate`, `:read-only` or `:read-write` are matched again for each element's cascade instead of being cached once per document, so they can follow form state. Their values are unchanged.
- `transition` and `animation` follow Chrome 156: a CSS-wide keyword as an item of a list invalidates the declaration (`transition: initial 1s`, `animation-name: x, inherit`); a negative time is the delay, not the duration (`animation: x -1s`); `default` is not a name; `auto` is the `animation` duration; `none` is valid in `transition` only for a single layer; `steps()`, `cubic-bezier()` and `linear()` arguments are checked. The list longhands of both are checked item by item, so a bad item drops the declaration and an earlier one stands.
- A declaration `position: running(name)` that used to be dropped now wins the cascade (`PositionValue` gains a last member, `Running`).

### Fixed

- A cascade that rolls declarations back (`revert`, `revert-layer`, `revert-rule`) reuses its working lists instead of allocating them for every element, so live restyles on such pages stay allocation-free.

## [1.3.0] - 2026-10-27

### Added

- `LiveDocumentStyles`, `ElementStateChange`: interaction state that moves in place for a renderer that changes hover, active, focus (with its source) or `:target` many times a second. `LiveDocumentStyles.Create(DocumentStyles)` owns its buffers and leaves the snapshot and its views untouched; `ApplyState` restyles only what the change reaches and allocates nothing in steady state; `ChangedElementIndices` and `ChangedElementsInto(Span<int>)` list the elements whose style changed; `GetStyle(int)` and `GetValue(elementIndex, propertyId)` read by element index. The result equals `DocumentStyles.Create` for the equivalent `StyleContext`. See `docs/cascade.md`.
- `PropertyTable.IdOf` and `ComputedStyle.GetValue(int)`: read a property by id without a name lookup.

### Changed

- `Node.HasAttribute(string)` no longer allocates the attribute's value.

## [1.2.0] - 2026-10-27

### Added

- `LengthContext.RootExRatio`, `RootCapRatio`, `RootChRatio` and `RootIcRatio`: the root element's font metrics for `rex`, `rcap`, `rch` and `ric` (CSS Values 4 section 6.1.1). 0 means unset and the element's ratio stands in, so existing callers see no change.
- `border-block` and `border-inline` expand to their start and end longhands, in every writing mode and direction, with `var()`, CSS-wide keywords and `!important`. Before, they set nothing.
- `white-space` and `text-wrap` expand to `white-space-collapse`, `text-wrap-mode` and `text-wrap-style`, and `GetPropertyValue`/`GetComputedValue` serialize the shorthands from them, as Chrome does.
- `RenderedFactsBuilder` (with `BoxInput`, `GeneratedBoxInput`, `RenderedFactsLimits` and `RenderedFactsLimitException`) in `RecursiveAI.OneHtml.Accessibility.Rendered`: builds `RenderedFacts` directly from per-node layout data keyed by a `Document`'s nodes, with the adapter's validation, per-count limits and no input-size cap. For a caller that already has boxes, paint order, text boxes and samples in memory and would otherwise serialize a `DOMSnapshot` only to parse it back. The `DOMSnapshot` path is unchanged. See `docs/rendered-facts.md`.

### Changed

- `white-space` and `text-wrap` inherit (through their longhands), as CSS Text 4 defines and Chrome does. A child of `white-space: pre` reads `pre` instead of `normal`; `white-space: nowrap` now sets `text-wrap-mode: nowrap`, and `white-space: pre` sets `white-space-collapse: preserve`. Across a 336-page corpus sample, 12,234 of 272,922 elements read differently for these properties. The accessibility tree and the checker's results are unchanged on the same pages.

### Fixed

- `rex`, `rcap`, `rch` and `ric` resolved against the element's font metrics instead of the root's when a caller supplied different ones; see `LengthContext.RootExRatio`.

## [1.1.1] - 2026-10-27

### Added

- `TokenRange.ToList()`: the same tokens as a `ComponentValueList`, with nothing copied.

### Fixed

- A shorthand whose value holds `var()` set nothing when it expanded to flow-relative longhands. `padding-inline: calc(var(--spacing) * 4)` (what Tailwind CSS 4 emits for `px-`, `py-` and `mx-`), `padding-block`, `margin-inline`, `margin-block`, `inset-inline`, `inset-block`, `scroll-padding-*`, `scroll-margin-*`, `border-inline-width`, `border-block-style`, `border-inline-start` and the other logical pairs now give the same values as Chrome, in every writing mode and direction. The substituted longhand was looked up by the physical property it maps to instead of the one the declaration set.
- The same lookup dropped a longhand under an alias name: `font: var(--x)` whose value holds a width keyword (`font-stretch`, now `font-width`) lost it.
- A CSS-wide keyword on a shorthand that has no expansion grammar was applied to its longhands only, so the shorthand itself read as its initial value: `vertical-align: inherit` (the user-agent rule for `tr`, `td` and `th`, so every table cell read `baseline` instead of its row's value), `text-align: initial`, `white-space: inherit`, `font-variant: initial`, `border-radius: inherit`, `place-items: inherit` and similar. `all` now sets those shorthands too.

## [1.1.0] - 2026-10-27

### Added

- `StyleSourceOptions.DeclarationValidator`: a caller-supplied grammar check consulted when author and user declarations enter the cascade, for properties the library does not type. A rejected declaration is dropped like one that failed to parse, so an earlier declaration stands (`width: 100%; width: -webkit-fill-available`). Without a validator nothing changes. See `docs/cascade.md`.
- `TokenRange` is public: the token cursor the library's value parsers use, now usable for a validator or any property grammar, with `TokenRange.Parse(text)` to make one from text.

## [1.0.0] - 2026-10-26

First release. All three packages share one version.

### Added

- `RecursiveAI.OneHtml`: the WHATWG HTML parser (encoding sniffing, tokenizer, every insertion mode, foreign content, templates, fragment parsing), passing the html5lib tokenizer and tree-construction tests; the DOM as immutable arena snapshots with a byte-level source map; Selectors Level 4 and unique locator generation; CSS Syntax Level 3 parsing of `<style>`, `style=""` and caller-supplied stylesheets; the cascade for every known property, with typed computed values for the accessibility-relevant set, under a `StyleContext` (viewport, media features, focus, hover, target, active) with incremental restyle; lossless editing of HTML, inline styles, `<style>` and linked stylesheets, where untouched bytes stay identical and every result is re-parsed and verified; and a versioned JSON edit format with replay that resolves, goes stale or reports ambiguity, but never picks the wrong element. See `docs/edit-format.md`.
- `RecursiveAI.OneHtml.Accessibility`: the accessibility tree (WAI-ARIA 1.2, HTML-AAM, AccName 1.2, Core-AAM, SVG-AAM) with each role, name and hidden state traced to its source, Chromium's choices listed in `docs/accessibility-chromium-profile.md`, incremental recompute after edits, a reading view, navigation lists, tree and reading-view diffs, an export in Chrome's AX-tree shape, and `RenderedFacts` from a Chrome `DOMSnapshot` supplied by the caller.
- `RecursiveAI.OneHtml.Accessibility.Validation`: one rule catalogue covering axe-core's WCAG and best-practice rules (the two with no counterpart are explained in `docs/axe-differential.md`) and every W3C-approved ACT rule, labelled by WCAG version, level and criterion; profiles for WCAG 2.0 AA, 2.1 AA, 2.2 AA and everything; contrast that never guesses a background; incremental re-check after an edit; suggested edits for the rules that have exactly one correct fix; native JSON, axe-compatible JSON and SARIF 2.1.0 output. Coverage per criterion is in `docs/coverage.md`.

[1.6.0]: https://github.com/recursive-ai-oss/onehtml-csharp/releases/tag/v1.6.0
[1.5.1]: https://github.com/recursive-ai-oss/onehtml-csharp/releases/tag/v1.5.1
[1.5.0]: https://github.com/recursive-ai-oss/onehtml-csharp/releases/tag/v1.5.0
[1.4.0]: https://github.com/recursive-ai-oss/onehtml-csharp/releases/tag/v1.4.0
[1.3.0]: https://github.com/recursive-ai-oss/onehtml-csharp/releases/tag/v1.3.0
[1.2.0]: https://github.com/recursive-ai-oss/onehtml-csharp/releases/tag/v1.2.0
[1.1.1]: https://github.com/recursive-ai-oss/onehtml-csharp/releases/tag/v1.1.1
[1.1.0]: https://github.com/recursive-ai-oss/onehtml-csharp/releases/tag/v1.1.0
[1.0.0]: https://github.com/recursive-ai-oss/onehtml-csharp/releases/tag/v1.0.0
