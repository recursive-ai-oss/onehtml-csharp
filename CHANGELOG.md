# Changelog

All notable changes are listed here. The format follows [Keep a Changelog](https://keepachangelog.com/en/1.1.0/) and versions follow [Semantic Versioning](https://semver.org/).

## [Unreleased]

### Added

- `DocumentStyles.CustomPropertiesOnly` names the changed elements of a view with other registered properties that differ in custom properties
  only.
- `IncrementalParser.Encoding` gives the encoding the parser settled on, for `document.characterSet`. It is null until the encoding is decided
  and for input that is text.
- `ComputedStyle.CopySetPropertyIds` lists, without allocating, the ids of the properties that are not at their initial values: a property it
  leaves out is initial, and an inherited one it leaves out is not declared on the element either.
  An engine that translates styles reads some 15 properties of an element instead of all of them.
- `MutableDocument.IsCopying` tells mutation hooks that the attribute change or cloning steps they get are for a copy (`cloneNode`,
  `importNode`, `selectedcontent`), not for a new write.

### Changed

- A text change, or a change away from the focused, hovered or active element, no longer makes a `:has()` with such a state inside compare
  everything below its anchor.
- A restyle after a changed attribute or state, or after nodes are added, moved or removed, compares far fewer elements: those below and beside
  an element are compared only where a part of a selector answers otherwise there.
- Pages with thousands of rules that end in the same element type cascade much faster: a large group of them is split by the class or id
  they require of an ancestor. On a page of 5,000 such rules and 5,000 rows the
  first cascade takes about a tenth of the instructions.
- A restyle after a changed style sheet copies less of the index of the page's rules.
- A page that adds style sheets one at a time no longer has the earlier ones filed again every few changes.
- An element whose `data-*`, `aria-*`, `title` or `tabindex` attributes changed, or whose children came or went, is cascaded again only where a
  selector or an `attr()` reads the change.
- Snapshots after several insertions and removals in one commit, also with attribute and text changes, and after a few commits without a
  snapshot, are made from the last one instead of being built anew. `ChangesSince` and commits that take nodes out of long lists cost less.
- A style sheet that changes the order of `@layer`s, or that removes or changes `@property` rules, restyles in place too.
  `FullRecomputeReason.LayerOrderChanged` and `RegisteredPropertiesChanged` are no longer reported.
- An element that only inherits something new, custom properties for example, gets its new style without its declarations being resolved again,
  and on pages with container queries it is no longer matched again either.
- Replacing the text of an element, one of the most frequent changes on live pages, updates the snapshot in place instead of building it anew.
- After a small change on a large page, a snapshot and a restyle copy only what differs, and maps between two versions cost far less.
- A restyle after a style sheet is added no longer hashes the text of unchanged `style` elements or walks every rule of the page.
- A style sheet that only adds `@property` rules restyles in place: the restyle lists what changed instead of recomputing the whole page.
- Parsing HTML takes about 4% fewer instructions.
- `innerHTML`, `outerHTML` and `insertAdjacentHTML` cost fewer instructions and about 45% less garbage a write: the parsed nodes go straight
  into the document. With mutation hooks registered a write costs about a third less.
- A node no registration of `MutationHooks` names is no longer checked against each of them.
- A snapshot of a `MutableDocument` costs less memory: columns that stay the same are shared with the snapshot before, and changed or added
  attributes are written after its attribute rows.
- Reading an attribute of a `MutableNode` again, or a value another element has too, returns the same string (values up to 512 characters).
- Restyling after an edit makes less garbage: the sets of elements it works with are kept for the next restyle.
- First cascades with many custom properties or many declarations do a little less work.
- First cascades match selectors with less work: up to a quarter fewer instructions on the pages measured.
- On a large live document, `querySelector`, `querySelectorAll` and the `getElementsBy…` lookups by id, class, attribute or tag cost by
  the elements that have it, not by the size of the document.
- A first cascade costs less on pages that repeat themselves: an element whose parent style and matching rules are those of an earlier
  element takes its style without working out which declarations win.
- Parsing a large style sheet makes less garbage: its tokens are gathered in pieces that the next sheet of any length uses again,
  and the table of its nodes is made once, at about its size. Gathering its rules makes less too: a name written many times is
  one string, and each rule keeps its declarations in a list of their number.
- Reading the `TextContent` of an element of a `MutableDocument` allocates the string and nothing beside it.
- Reading the initial duration or delay of transitions and animations no longer parses it as CSS: it allocated about 2 KB a read, which
  renderers pay for every element.
- `SourceText.Decode` of valid UTF-8 without carriage returns makes no working buffer: it allocates the text and its offset map only,
  which about halves what decoding a large script or style sheet costs in memory.
- Since 1.15.0 a program that writes several check reports in a row can peak higher in memory on pages with tens of thousands of findings,
  although the reports allocate less: the collector runs less often. What stays in memory is no more than before.
- Adding or removing style sheets finds the elements their rules match in one pass, for elements and pseudo-elements together: about a fifth
  less work for that step on large pages.
- A restyle under `:has()` rules reads apart only the class attributes that may hold the class name of an anchor: about a third less of that
  work on a large page.
- Reading a computed value that is a keyword or an initial value, of a property whose value is written as it was cascaded, is much cheaper and
  allocates nothing.
- `DocumentStyles.WithContext` with a context that differs only in registered properties (`CSS.registerProperty`) restyles in place: selectors are
  matched again only when a declaration is dropped or restored or a container query names a changed property. About a quarter of the
  instructions on a large page.
- `IncrementalParser` allocates about a tenth less on a document given as a whole, and lets go of its input buffers at the end of the parse.
  The text of a long text node in a live document is the same string for as long as the caller holds it and the text has not changed.

### Fixed

- `AdoptNode` of a template's content, or of a copy of it, gives its elements the global custom element registry, so that they are upgraded
  when they are connected.
- Text inside an element that a script put into a `style` element is no longer read as part of the style sheet.
- A registered custom property may have `currentcolor`, or a color function that holds it, as its initial value; the registration was dropped
  before.
- The first query with `:first-child`, `:last-child`, `:nth-child()` or an `-of-type` selector after a change cost by every node the
  document had ever made; it costs by the siblings it asks about.
- An element the incremental parser is still filling can be adopted into another document; parsing goes on into it. It threw a
  `DomException` (`StaleNode`).
- The incremental parser no longer makes a node its own ancestor when a script moved the place it inserts at inside that node.
- Markup that exceeds a limit of the document no longer leaves some of its nodes behind.
- A shadow host no longer matches `:focus-visible` when an element inside its shadow tree has the focus, as in Chrome: a second focus ring was
  drawn around it. It still matches `:focus`.
- An attribute removed and set again kept its old place in the next snapshot.
- The index of a page's rules no longer keeps the names of rules that are gone, which grew without end on pages that keep replacing rules.
- A snapshot taken after an attribute with a namespace was replaced by one that differs only in namespace or prefix shows the new one.
- A MathML `annotation-xml` element with an HTML `encoding` that `innerHTML` or a script made parses its own `innerHTML` as HTML.
- A document whose styles a thread computed last, and a snapshot that a live page's styles read last, are no longer kept in memory by the
  style caches.

## [1.15.0] - 2026-12-26

### Security

- One `SupportsCondition.Parse` of a condition nested thousands deep, which `CSS.supports` passes on, took memory quadratic in the
  depth: gigabytes at 64 KB of text. It now takes what the text is long, at any depth. `Parse(string)` no longer stops pairing
  brackets at 256 levels, so a deeper condition is evaluated and not reported as unsupported.
- Checking a value in which `var()` or `attr()` hold each other thousands deep took time quadratic in the depth
  (`DeclarationSupport.IsSupported` and computed values: seconds at 32,000 levels).
- Math functions that multiply or add in a long chain, nested or not, took memory quadratic in its length (2 GB at 16,000 factors).
  An expression is now invalid once flattening it has taken 262,144 operand slots.
- Small documents could take gigabytes or many seconds in the parser. Attributes added in turn to `html` and `body` by later tags
  no longer leave a copy of all of them behind each time; copies into many `selectedcontent` elements that would pass `MaxNodes` or
  `MaxTotalAttributes` are refused before the first one is made; the incremental parser fills only the `selectedcontent` it appends,
  so it no longer runs into `MaxNodes` on pages `Document.Parse` accepts; a long element name is read once for any number of
  declarative shadow root templates; and tags under thousands of open elements no longer walk all of them each time.

### Added

- `StyleSourceOptions.MaxNestedSelectorLength` (default 4,194,304) sets the floor of the bound on the selector text that nested style
  rules add up to.
- Quirks-mode documents read unitless lengths (`top: 3`, `padding: 5`) and hashless hex colours (`color: ff0000`) in the properties the
  standards list, and give them back with their unit and `#`.
- `DeclarationSupport.IsSupported(property, value, mode, out stored)` answers for a style declaration setter on an element of a document in
  that mode, and gives the value to store (`style.top = "3"` in quirks mode stores `3px`).
- `EventDispatcher.Dispatch` takes a target override, the DOM Standard's legacy target override flag: a host that fires `load` or `pageshow`
  at a window passes the document, which the listeners then see as the event's target.
- A host can have an element's `style` attribute ignored, as Content Security Policy's `style-src-attr` asks:
  `MutableDocument.SetStyleAttributeIgnored` and `IsStyleAttributeIgnored`, `Node.IsStyleAttributeIgnored` on snapshots and
  `DocumentChanges.StyleAttributeIgnoredChanged`. The cascade, the accessibility tree and the checker leave the attribute out;
  the attribute itself reads, matches and serializes as before.
- `StyleSourceOptions.MaxMatchSteps` limits the work of applying style rules, counted in steps that are the same on every machine and
  number of threads; off by default. Past it, `MatchLimitBehavior.Throw` throws `CssLimitExceededException` (`CssLimit.MatchSteps`),
  and `StopRules` stops applying author and user sheets without throwing. `MatchLimitExceeded` and a `LimitExceeded` diagnostic say
  so; a restyle of styles that passed it recomputes everything (`FullRecomputeReason.MatchLimit`).
- `StyleSourceOptions.MaxImportedLength` bounds what imported sheets add up to (by default a quarter of the CSS input limit, as
  before).
- `MutableNode.DataLength` and `IsDataWhitespace`, and the same on `Node`: the length of character data, and whether it is only ASCII
  whitespace, without making a string.
- `ComputedStyle.GetPropertyValue(int)`, `GetComputedValue(int)`, `GetSource(int)`, `IsDeclared(int)` and `IsExplicitInherit(int)` read by
  property id, as `GetValue(int)` and `GetSpecified(int)` already did: look a name up once with `PropertyTable.IdOf`.
- Reading a computed value costs less: names are found several times as fast (lower-case names most of all), the typed properties and the
  library's own reads look no name up, and the tree reads of `MutableNode` are inlined.
- `Stylesheet.InsertRule`, `DeleteRule`, `ReplaceRule` and `CountRules` (CSSOM `insertRule` and `deleteRule`, also inside `@media`,
  `@supports`, `@layer` and `@container`), the same three changes on `ConstructedStyleSheet`, and `ElementSheet.FromSheet` and
  `StylesheetResource.FromSheet` to give the cascade a parsed sheet. Only the new rule is parsed, instead of the whole sheet's text.
- A host can own a node's event listeners, so that a listener that refers to its node does not keep the host's node object
  alive: `IEventListenerOwner`, `EventListenerList` and `EventHostHooks.GetListenerOwner`.
- `MutableDocumentOptions.JournalBytes` (default 8 MiB) limits what the history behind `ChangesSince` keeps by size as well as by
  number of commits. A snapshot older than the history gets the approximate answer, as before.
- `MutationHooks.Steps` (`MutationSteps`): a hooks object can name the steps it wants; the others are neither run nor prepared for.
- `MutationHooks.CustomElementStateChangeSteps(element, state)` (`MutationSteps.CustomElementStateChange`): an upgrade made an element
  custom or failed.
- `RestyleResult.CustomPropertiesOnly` names the restyled elements whose styles differ at most in custom properties, which a renderer need
  not lay out or paint again for their other properties. That includes the elements restyled only because their parent's style object is
  new, such as everything below a `body` that gets a border. It also does so after a style sheet arrived or changed.

### Changed

- Styling an SVG element with path data costs less: the numbers of its `d` attribute are checked without being converted.
- A first cascade makes less garbage: rejecting descendant selectors by the names above an element lists nothing when the parent is done.
- Setting `OwnSheet` or `AdoptedStyleSheets` on a `MutableDocument` no longer copies what every other element and shadow root
  holds, so many sheets are no longer quadratic.
- `DocumentChanges.Impact` has `StyleImpact.StyleSheets` for an attribute change on a `style`, `link` or `base` element only when the
  attribute can change the sheet or whether it applies. A `data-*` or `class` change there no longer gathers the rules again.
- `ParseLimits.MaxAttributesPerTag` and `MutableDocumentOptions.MaxAttributesPerElement` default to 4,096 instead of 1,024.
- `LiveDocumentStyles.ToSnapshot` costs what changed since the call before and returns the same instance while nothing has
  changed. Before, once form or interaction state differed from the starting styles, every call matched the whole document
  again, which took up to a second on a large page with many state selectors.
- A change of the style sheets costs what the changed sheets cost. A restyle or a change of the context that leaves a sheet
  in place takes over its flattened rules and their index entries instead of building them again, so inserting, removing
  or replacing a few sheets on a page with many is several times faster and allocates a fraction of what it did.
- A restyle after a style sheet change no longer cascades elements that the new or removed rules leave as they were, such as
  rules that repeat `*{box-sizing:border-box}`; finding what a large sheet reaches is many times faster, and elements below a
  changed one only inherit again instead of being matched.
- Inserting, removing or moving an element restyles those beside and below it only where a selector that reads positions
  (`+`, `~`, `:empty`, `:first-child`, `:nth-*`) now answers otherwise for them. Adding a `<style>`, `<link>` or `<div>` to a page
  whose sheets have such selectors could recompute most of its elements and change none.
- After a style sheet change, the first restyle that computes an element again whose winning declarations and values are as
  before keeps its style object. Before, appending to `body` could then list and restyle everything below it.
- A `MutableDocument` ends `FormStateKind.Modal` and `PopoverOpen` when the element or an ancestor is removed, as it does `Fullscreen`; before,
  they stayed and applied again when the element was put back. `MoveBefore` keeps them.
- Restyles and live state changes on pages with `@container` rules keep inherited styles without matching again, unless a query container
  or the root element changed above.
- A restyle after a change of an attribute that no state pseudo-class reads no longer compares every element against the state rules, and
  `value` and similar changes stay near their element on pages with shadow roots too.
- `DocumentStyles.WithContext` with other container sizes computes only the elements a rule inside `@container` selects and those that use
  container units, not everything below the containers, and returns the same view while the context does not change.
- `Restyle` with shadow trees compares the matches of `:host`, `::slotted()` and `::part()` rules only for hosts, slotted elements and
  elements with a part name, looks for new flat-tree parents only among the children of hosts and slots, and matches changed rules
  only against the elements of the trees they apply in.
- Reading styles from several threads no longer queues. A pseudo-element or element style built by a read used to wait for a
  lock shared by all reads whenever a sheet used `:has()`, `:nth-*` or sibling combinators, and `LiveDocumentStyles` also locked
  to hand out a generated box it already had.
- A parsed style sheet gives back the unused part of its arrays: about a tenth of what OneHtml holds for a page with large sheets.
- A flush of a mutable document (snapshot, `ChangesSince`, `Restyle`, `LiveDocumentStyles.Rebase`) allocates far less. On 24,000
  elements an attribute change takes 0.2 MB instead of 4.5 MB, and replaced or inserted content 3.5 to 4.4 MB instead of 8.5 MB; what
  is left mostly is the snapshot's columns. Live styles share their tables with the ones before.
- A change below a `:has()` anchor looks only at anchors that the argument's combinators and the anchor's own id, class or type allow:
  under `.row:has(> .on) span`, a class change no longer matches the whole document.
- A restyle cascades each inserted element once, not twice.
- A change of the style sheets now costs by the rules it brings or takes away. Inserting, removing or editing one rule, adding
  or removing a sheet, and adding or removing a shadow root no longer parse, index and analyse the rules of every other sheet
  and tree again. A gather that finds nothing changed reads a `style` element's text without copying it.
- Restyling after a form control comes, goes or moves, or after form state set through `FormStateOverrides` changes, compares only what that
  control can reach (its form and fieldsets, radio group, select and the default button), not every control or element of the page.
  Rules with `:host` forms, `::slotted()` and `::part()` are followed from the changed elements too.
- A restyle after elements come and go compares only for the `:has()` and position selectors the change can turn, not the whole page
  for each; a shadow root without style sheets comes and goes without the rules being gathered again; and after a change of the rules,
  elements below a changed one inherit on pages with shadow roots too, instead of being cascaded anew.
- A restyle after a style sheet is added to a page that links another sheet twice no longer takes thousands of rules as moved.
- After the style sheets changed, a later change that computes an element again no longer reports it, and everything below
  it, as restyled when no value differs: a change of an attribute of `html` could list the whole page.
- Gathering style sheets no longer reads through the text of every linked sheet the host supplies, which was about half the
  time of a gather that changed nothing on a page with megabytes of CSS.
- A sheet that comes between two runs of the same linked sheets, as when a page swaps its `head`, no longer makes the whole
  second run be flattened and filed again.
- A tree change compares far fewer elements for a `:has()` written inside `:not()`, `:is()` or `:where()`, such as
  `.slot:not(:has(> :not(:empty)))`: its anchor is looked for above the change instead of everywhere below.
- A change of the style sheets allocates less: what a change of a class or of the tree can reach is filed without an object for
  every rule read.
- Inserting many elements on a page with many `:has()` rules takes less time and far less memory: the way up from what was
  inserted is walked once for all the rules, not once for each anchor.
- A node adopted into another document keeps its event listeners, event handlers and registered activation behavior (they were
  lost before).
- `MutableDocument.Release` drops at once what the document kept for the released nodes: event listeners and handlers, activation
  behaviors, adopted style sheets and own sheets (of earlier versions too). `HasListeners` no longer counts listeners of released nodes.
- Computing custom properties and substituting `var()` make less garbage.
- Parsing a large style sheet makes much less garbage: tokens and nodes are built in rented arrays and copied out once, and well-formed
  UTF-8 is decoded without a copy of its bytes.
- A style sheet's selectors are no longer written out as text while its rules are filed: the text is made when something asks for it, which
  takes time and garbage off the first cascade of a page with much CSS.
- `HasGeneratedContent` matches no selector for an element that no `::before` or `::after` rule declaring `content` can reach, so rules such as
  `*, ::before, ::after { box-sizing: border-box }` no longer cost it anything per element.
- Form state no longer costs a walk over the whole document unless a radio group or a default button is asked about. On a page with a
  ticked checkbox, the first selector query after each change of the tree built the form tables of the document again, and so did
  `LiveDocumentStyles.Create` on any page.
- Reading a style sheet makes less garbage: about a third less for each selector, and none for the texts a shorthand fills its other longhands with.
- A commit that only adds or removes attributes, or changes custom element state, also makes its snapshot from the one before it,
  keeping the node numbering: no walk of the document, no new node columns and no restyle remapping. Before, it built the whole
  document again.
- Pages with shadow trees or custom elements make their snapshots the cheap ways too, for changed values and for one inserted or
  removed subtree. Before, every commit on such a page built the whole document.
- A style sheet that arrives on a page costs less: what its rules mean for later changes of classes and attributes is kept with
  the sheet and read when first needed, not copied for the whole page at every change of the sheets.
- A change of the style sheets that brings no rule allocates a fraction of what it did: the list of rules is kept, and media
  queries are not parsed again.
- A restyle after `Stylesheet.InsertRule`, `DeleteRule` or `ReplaceRule` on a large sheet takes less time and memory.
- Editing a `MutableDocument` costs less, above all on nodes that are not in the document: no record of their old state is kept for
  the change set, mutation hooks allocate no list per change, and compaction and `Release` no longer pay for tables and slots they
  do not need. A node made and released within one transaction no longer counts against `JournalBytes`.
- After elements are added, removed or moved, a restyle does far less work on pages whose rules use `:has()` or positions among
  siblings: it starts from what came, went and stands beside, looks inside a moved sibling only when a selector can read its position
  from there, and keeps the indexes of the selectors that the same kind of change asks about.
- **A style rule that is inserted, removed or replaced costs that rule, and a sheet given again as it was costs next to
  nothing.** With `InsertRule`, `DeleteRule` or `ReplaceRule` on a sheet of 8,000 rules a restyle allocated 19 MB, now under
  2 MB; with an equal sheet parsed again 7 MB, now 0.2 MB. The sheet's tree is no longer built for this. The rules that
  stayed report the earlier version of the sheet in `DeclarationSource.Sheet` (`docs/cascade.md`, "Gathering again").
- A restyle no longer makes a `DeclarationSource` for the declarations it compares.
- The same restyle makes less garbage on the way from the change to the elements a `:has()` rule may answer otherwise for.
- A restyle keeps everything below an element whose new style gives the values its old one gave, so
  `RestyledElements` names only that element: on a recorded load of a search results page about 1,000 elements instead of 12,000.
  `ComputedStyle.Parent` of a kept style is the style the parent element had when it was computed: the same values as the
  parent's current style, though which declarations won may be older; read `GetStyle` of the parent element for those.
- A first cascade of a page with many `:has()` rules costs less: their arguments are tried on the elements that have the id, class or
  type name they ask for, and not on every element.
- Threads that ask one `DocumentStyles` for the styles of different parts of a document no longer each cascade the root and the
  other elements above their parts: one does, and the rest wait for it.

### Fixed

- After an element was inserted or removed, elements matched by chains such as `i + b + em` or `u:last-of-type + b` could keep their old
  styles. Affects 1.10.0 to 1.14.1.
- Writing out a check report generates one locator for each element instead of one for each result, which lowers memory use on pages with many
  results.
- Computed math functions inside other values (`transform`, `translate`, `grid-template-columns`, gradients, `filter`, `clip-path`), beside
  a percentage (`calc(50% + 1em)`), in registered `<length-percentage>` properties and in numbers made from lengths (`z-index: calc(sign(1em))`)
  kept relative units or their unsimplified text; their lengths are now absolute pixels.
- On the root element, `rem`, `rex`, `rcap`, `rch`, `ric` and `rlh` outside `font-size` used a 16px font instead of the root's own: under
  `html{font-size:62.5%; line-height:1.5rem}` the line height was `24px`, for the whole page where it is inherited, and is now `15px`.
- A declaration that gives a length property a number without a unit (`width: 3`) in a standards document, or a value `width`, `height`,
  `margin-*` and the border widths do not have (`width: abc`), is dropped as browsers drop it; before, it was kept and replaced the
  declarations before it.
- A click on a `label` whose `for` is empty or names no element threw `ArgumentException`; such a label has no labeled control. A listener
  or host hook that releases an element during a click (the control, its form, the label, the link) no longer makes the activation throw.
- A submit button of a form that is not in the document no longer submits it (HTML "cannot navigate"): there is no `BeforeSubmit`, `submit`
  event or `SubmitForm`, and a `submit` listener that removes the form stops the submission.
- A focus change no longer passes an element that a `blur` or `focusout` listener released to `EventHostHooks.FocusChanged`.
- `writing-mode`, `direction` and `text-orientation` written with `var()` now decide how the element's own logical properties map.
- A change of the `body` element's `link` attribute restyles the links, in restyled and in live styles.
- A restyle now names an element that lost or changed its slot in `PseudoElementsMayDiffer`; one whose own style stayed the same was
  left out, so a `::slotted()::before` box it lost could be kept. So was one whose `::slotted()` or `::part()` pseudo-element rules
  came or went with a shadow tree's style sheet.
- A rule of a shadow tree that reads the host's position, such as `:host(:first-child) p`, was not applied again when an element
  came or went beside the host.
- An element that got a new parent through an edit restyled with `Restyle(EditResult)` could leave the rules of its new ancestors
  unapplied to what is inside it.
- A `legend` added before the first one of a disabled `fieldset` now restyles the controls that lose their exemption.
- A shadow host that moved past a style sheet now takes the sheets of its tree along in restyled styles, which kept the old order of `Sheets`.
- `MutableDocument.GetFormStateOverrides` built its result again on every call (about 150 bytes per element with state). For one snapshot it now
  returns the same instance, without allocating, until the form state changes.
- The accessibility tree no longer shows content an SVG or MathML never renders: the text of `style` and `script` (the CSS of inline icons read as
  page text), the contents of gradients and filters, and SVG `metadata` and `desc` text in names from contents. Computed styles are unchanged.
- `TakeFormStateChanges` gave changes in no useful order, so a host stacked elements that entered the top layer between two calls wrongly. The
  `PopoverOpen`, `Modal` and `Fullscreen` states now come last, in the order they were set; one that was cleared and set again appears as `null`,
  then `true`.
- Listeners for `mousewheel` now run: a `wheel` event is tried under that name on a target that has no `wheel` listener, as
  browsers do, and `EventDispatcher.HasListeners` and `HasNonPassiveListeners` count the legacy names.
- A selector nested deeper than 16 levels (only possible with a raised `SelectorLimits.MaxNesting`) is now checked against the
  remaining stack from the 17th level, not the 33rd: in builds without optimisation, 32 levels overflowed a 128 KB stack.
- Reading generated boxes of `LiveDocumentStyles` on several threads could share working storage between them for selectors that
  nest `:is()` or `:not()` deeply.
- Reading scrollbar styles of `LiveDocumentStyles`, or `::before` and other boxes that `::slotted()` or `::part()` rules style, on several
  threads at once could give wrong styles or throw `InvalidOperationException` when a selector has a `:has()` argument of more than one
  compound.
- A restyle after a shadow host moved compares its shadow tree again, so `:host-context()` rules there follow its new ancestors.
- Shadow trees with the same style sheets share one set of rules. `StyleSourceOptions.MaxSheets` now counts different sheets, so the
  4,097th component with its own copy of a `style` element is styled like the first (before, it and all later ones got no styles).
  Time and memory follow the different sheets: a page of 10,000 such components computed all styles in 42 s before and in under half
  a second now.
- A flush that changes nothing allocates nothing (`Restyle` and `LiveDocumentStyles.Rebase` of a snapshot onto itself, `ChangesSince`,
  `GetElementStateChange`), and form state of controls outside the tree costs `TakeFormStateChanges` nothing until they are inserted.
- Released elements no longer keep their form state (typed values among it) in memory.
- `AdoptNode` keeps the form state of the controls it moves, such as checkedness and typed values.
- Appending a component with its own shadow root no longer matches the :host, ::slotted() and ::part() rules of every other
  component again: with 5,000 of them a restyle takes 7 ms where it took 40 to 80.
- A `:has()` rule that the document and a shadow tree both have, from sheets with the same text, could miss a shadow host when the
  shadow tree was styled first: `p:has(~ .b)` then did not match a `p` before a host of class `b`.
- `LiveDocumentStyles.ApplyFormState` now restyles elements that `:host()`, `::slotted()` and `::part()` rules match otherwise, so
  that ticking a box applies `::slotted(input:checked)`. It compares only the elements those rules can reach from the changed one.
- A change of the form state now reaches rules that read `:playing`, `:paused`, `:muted` and the other media states in
  `DocumentStyles.WithContext`.
- A node released from a `MutableDocument` stayed in the manual assignment list of its slot (`slot.assign()`), so a new node that took
  its place was assigned to that slot.
- A snapshot of a `MutableDocument` could keep the old contents of a `template`: a change inside template contents, which no change
  set lists, was lost when the snapshot was made from the one before it.
- State read inside `:host-context()` through `:has()`, or by `:hover`, `:focus` and the like, restyles the elements of the shadow tree.
  `LiveDocumentStyles` kept the old styles of rules such as `:host-context(div:has(:checked)) p` after a form state or interaction
  change (custom properties, inherited properties and all others), and `DocumentStyles.WithContext` did after a change of focus. Both
  did so in 1.14.1 too.
- `ReplaceChildren` with a shadow root alone, on a `MutableDocument` with a mutation observer or hooks, made the shadow root a child
  node, after which later edits could loop for ever. Its children move, as with any fragment.
- A mutation hook that released a node still to be inserted, or moved the parent of the insertion inside it, could leave the tree with a
  cycle, after which edits looped for ever. Such a node is now not linked.
- After an edit refused for being over a limit, a new node taking the slot of the released one could be missing from the change set.
- A restyle took time quadratic in the length of a list when many of its items changed place and a rule had `:has(+ …)` or `:has(~ …)`.
- `IncrementalParser` shows what a complete token brings as soon as the piece that completes it is fed: an element, comment or text at
  the end of a piece of bytes no longer waits for four more bytes or `End()` (a `<link>` could be seen too late to fetch its sheet);
  a very long tag or comment is no longer seen late; `&amp<br>` and the like no longer hold back what follows; ISO-2022-JP input is
  decoded as it arrives; and with a certain encoding the parser no longer waits for `PrescanLimit` bytes.
- `IncrementalParser` with byte input no longer drops a line feed that follows a CR LF in the next piece, and no longer misses a byte
  order mark split between pieces when `PrescanLimit` is smaller than it.
- Edits of a `MutableDocument` that ran no mutation hooks where the DOM and HTML Standards run steps, so that what a host kept from
  the hooks went stale: `AttachShadow` over a declarative shadow root emptied it silently (no removing steps, children changed steps,
  mutation records or `disconnectedCallback`); replacing character data ran no children changed steps; cloning, importing and
  fragment parsing ran no attribute change steps; cloning skipped the cloning steps in `template` contents and below the first
  level of a shallow clone's shadow tree; nodes moved out of a template's content ran no adopting steps; `ReplaceChild` of a child
  with itself ran nothing and with another node removed the two in the wrong order; and the copies for `selectedcontent` were cloned
  whole and then cut down without a step. `GetElementById` also finds an `id` that a second `html` or `body` tag adds during an
  incremental parse.
- A restyle that found the same declaration in a style sheet at another address, with a `url()` in it or brought in by `var()`,
  kept the older style or found no rule changed, so a relative URL was read against the wrong sheet. Affects 1.0.0 to 1.14.1.

## [1.14.1] - 2026-12-24

### Security

Pages and style sheets of up to 1 MB, some of only a few kilobytes, could keep the library busy for minutes, use gigabytes or make it
throw. The bounds named here are far above any page we know.

- **Selectors:** chains of descendant, child, `+` and `~` combinators that fail late, `~` over long lists of siblings, `:has()` with several
  compounds, and long `:is()` lists take time in proportion to the page instead of exponential or quadratic time.
- **Nested style rules:** each carries its parent's selector list, and nothing summed them, so 64 KB could take 3 GB. The sum is bounded at
  4,194,304 characters, or four times the length of the document's own sheets where that is more; later nested rules are left out with a
  `LimitExceeded` diagnostic.
- **`@import`:** imported sheets, each counted every time it is applied, are bounded together by a quarter of `CssParseOptions.MaxInputLength`
  (4,194,304 characters by default); later imports are left out with a `LimitExceeded` diagnostic.
- **Cascade:** very long `@layer` names, class attributes that repeat a name, many `@container` rules, long values of `background`,
  `animation`, `calc()` and others read from many elements, and long declarations of registered custom properties.
- **Accessibility tree, reading view and outline:** nested headings, tables with many or wide spans, and many references to one long name.
  `AccessibilityOptions.MaxNameWork` now defaults to 4,194,304, or 16 for each node of the document where that is more (it was 32,000,000),
  and also counts one unit for each 64 characters of name text; a value the caller sets is used as it is. The names and descriptions of one
  tree are limited to 33,554,432 characters in all. Past either limit names are cut short or left empty and `LimitReached` is true.
- **Checker:** many results deep in one tree, and many positioned boxes in the contrast rules. Findings, and messages that quote a name,
  carry at most its first 1,024 characters followed by "…". Generated locators no longer anchor on values of more than 1,024 characters, and
  write tag names of more than 128 characters as `*:nth-child(n)`; saved locators still replay.
- **Parser:** end tags that match nothing under thousands of open elements, and options of a select with `selectedcontent` parsed in chunks.
  Repeated `<html>` and `<body>` start tags no longer copy all the element's attributes for each tag; an element merged from several tags is
  held to `MaxAttributesPerTag` (1,024), and a page that goes over it is refused with `HtmlLimitExceededException`, as one oversized tag is.
- `DocumentStyles.ComputeAll` looks at its cancellation token inside the work for one element too, so a caller's deadline holds on a page
  built to be slow. Thousands of rules that are each expensive to test against every element, whether or not they match, still take
  minutes at 1 MB: rules that match everything, `~` over long lists of siblings, `:has()` and `@container` on very deep pages. Use the
  token there.
- **Exceptions and hangs a page could cause:** `GetPseudoStyle` threw `IndexOutOfRangeException` for a rule such as
  `div:hover:is(.a, ::nope)::before`, and `AccessibilityTree.Build` threw for an `aria-colindex` of 2147483647 with a column span.
  A script that moved an `option` or another node around a `selectedcontent` element could break its list of children, and removing them
  later never ended.
- **Stack overflows:** extremely deep selectors on a thread with little stack (256 KB) now throw `InsufficientExecutionStackException`
  instead of ending the process. The same exception comes when selectors nested under raised limits are matched or
  written as text, and for edit targets built in code with a long chain of parents. When the stack runs short, parsing selectors nested
  under raised limits throws `SelectorLimitExceededException`, and custom elements that nest their own creation throw a `DomException`
  (`LimitExceeded`). `repeat()` nested under raised limits is checked without recursion.

### Fixed

- A computed math function whose terms all share a relative unit gave the number as pixels: `padding-top: calc(.75rem + .25rem)` read
  `1px` and now reads `16px`. This affected `calc()`, `min()`, `max()`, `clamp()`, `round()` and others with font, line-height,
  viewport and container units, in `padding`, `margin`, `width`, `gap`, `border-radius`, `letter-spacing`, `text-indent` and more.

## [1.14.0] - 2026-12-24

### Added

- **`:fullscreen`** (and `:-webkit-full-screen`) matches. A host sets the state with `SetFormState(element, FormStateKind.Fullscreen, true)`, or with
  `FormStateChange.Fullscreen` and `FormStateOverrides.WithFullscreen`, on any number of elements; it keeps their order itself. Such an element
  matches `:modal`, is in the top layer and gets the Fullscreen Standard's user-agent styles and `::backdrop`; the shadow hosts above it match
  `:fullscreen`. A `MutableDocument` ends the state when the element or an ancestor is removed; `MoveBefore` keeps it.

### Changed

- `Restyle` no longer matches the rules again for an element that only inherits something new, so a change to one custom property near the
  root costs a small fraction of what it did.

### Fixed

- An element whose own `writing-mode` or `direction` is written with `var()` is restyled correctly when its parent's writing mode changes
  in the live styles.
- A document whose `style` attributes, custom properties or `attr()` attributes keep taking new values no longer grows in memory: styles and
  what they are made of are shared only while in use.
- Elements that compute alike share a style also when a value of theirs was adjusted: the `display` of positioned elements inside SVG, and an
  `attr()` that gives a CSS-wide keyword.
- `AccessibilityTree.Update` no longer keeps an old name when a change outside an element gives its `::before` or `::after` other text, or
  sets it apart as a block.
- **`text-align`** takes `-webkit-center`, `-webkit-left`, `-webkit-right`, `-webkit-auto` and `-webkit-match-parent` in
  `DeclarationSupport.IsSupported` too, and a value it does not know now drops the declaration. `-webkit-auto`, `match-parent` and
  `-webkit-match-parent` compute as in Chrome and CSS Text 3 (`start`, or the parent's side).
- A list item inherits `text-align`, as in Chrome: the user-agent sheet no longer gives `li` `match-parent`. In a list that mixes writing
  directions, an item can therefore start on the other side than before.
- Old value forms give Chrome's computed values: a unitless `-webkit-perspective`, two values in `-webkit-border-radius`, one value in
  `-webkit-background-size`, and `text`, `content`, `padding` and `border` in `-webkit-mask` and `-webkit-mask-clip`. `mask-clip` itself
  drops them.
- `page-break-before`, `-after` and `-inside` are shorthands of `break-before`, `-after` and `-inside`: they set those properties in the
  cascade, and `GetPropertyValue` reads them back. `GetValue` under a `page-break-*` name no longer holds the declaration.

## [1.13.0] - 2026-12-23

### Added

- **Chrome's parts of form controls:** `PseudoElementKind.WebkitColorSwatchWrapper`, `WebkitColorSwatch`, `WebkitInnerSpinButton` and `WebkitSearchCancelButton`, with Chrome's default styles; the swatch's `background-color` is the input's value. `::-webkit-file-upload-button` is `::file-selector-button`.
- `DocumentStyles.HasGeneratedContent` and `LiveDocumentStyles.HasGeneratedContent`: whether an element generates a `::before` or `::after` box. When no matching rule declares `content`, no style is computed to answer, so a renderer can skip the elements a `*, ::before, ::after` rule reaches.
- `MutableNode.ScriptTextPosition` (a `SourcePosition` line and column): where the text of a script the incremental parser inserted starts in the page source, so a host can report error positions in inline scripts without keeping the input.

### Changed

- **Fewer rules are tried against each element.** A selector whose subject is only `:is()` or `:where()` is tried against the elements that have what one of its arguments requires, `:root` against the document element, and `::before` and `::after` rules that need an attribute against the elements that have it. Styles are unchanged.
- The accessibility tree and the contrast rules ask `HasGeneratedContent` before computing a `::before` or `::after` style.
- **Custom properties declared by the same rules are cascaded once.** Elements and pseudo-elements whose custom property declarations come from the same rules, such as the hundred a utility framework declares on `*, ::before, ::after`, no longer each walk and sort all of them. Results are unchanged.
- **`MediaQueryList.Parse(ComponentValueList)` parses a value once.** Later calls for the same values of one tree give the same list without allocating, so a renderer that reads every `@media` prelude on each build pays for each once.
- **Pseudo-element styles carry over from view to view.** The views `Restyle` and `WithContext` make, and `LiveDocumentStyles.Rebase`, no longer cascade `::before`, `::after` and the others again for elements nothing changed for. Elements that a rule with a state pseudo-class or a container query can reach for that pseudo-element, and elements in or beside a shadow tree, are computed again as before. Live styles keep the boxes that no state can change across state changes.

### Fixed

- **Legacy `-webkit-` property names were dropped.** `-webkit-padding-start` and the other logical margin, padding, border and size names, the column names, `-webkit-writing-mode`, `-webkit-clip-path`, `-webkit-opacity`, `-webkit-user-select` and the rest that Chrome takes now stand for their standard properties (`docs/cascade.md`, "Legacy -webkit- names").
- **System colors differed from Chrome.** `ButtonBorder` was `rgb(118, 118, 118)` where Chrome 156 computes black, white in the dark scheme. `AccentColor`, `GrayText`, `Highlight` (now translucent), `SelectedItem`, several dark values and the deprecated names now compute as in Chrome 156 too.
- **`lh` and `rlh` were always 1.2 times the font size.** They are now the computed `line-height` of the element and of the root element, and the parent's in `font-size` and `line-height`; 1.2 times the font size remains for `normal` (CSS Values 4 section 6.1.1).
- `GetComputedValue("line-height")` gave a `calc()` back as written; it is now the length in pixels, and children inherit that.
- `IsExplicitInherit("border-spacing")` was false after `border-spacing: inherit`.
- **A child inherited a relative length as text and resolved it against its own font size.** With `font-size: 10px; letter-spacing: 1em` on a parent, a child with a 40px font read 40px. Inherited `em`, `rem`, `lh`, viewport and container lengths, `line-height` percentages and relative font sizes are now the pixels the parent computed, in `GetComputedValue` and in the tokens (CSS Cascade 5 section 7.1); `ex`, `ch`, `cap` and `ic` stay as written. An explicit `inherit` also writes viewport units and `line-height` percentages as pixels. `ComputedStyle.ValueEquals` and `FirstDifference` compare value text, which their description now says.
- **Memory grew with every document whose style sheets used `revert`, `revert-layer` or `revert-rule`** (since 1.10.0). The copies those keywords make of a user-agent value were kept on that value, which lives as long as the process, together with the declaration that asked for them: about 6 KB a page for `p { display: revert }`, 180 KB for `all: revert`. They now go with the declaration.
- **Event dispatch and `ShadowDom.ComposedPath` kept the last path's nodes**, and so their document, on the calling thread.
- **`StyleContext.WithVisitedLinks(elements)` named other elements after a restyle.** The set now follows its elements to the new document, as hover and focus do.
- **`-webkit-border-horizontal-spacing` and `-webkit-border-vertical-spacing` were dropped.** As in Chrome they are now the longhands of `border-spacing`, which is their shorthand: they cascade with it half by half. `PropertyTable` lists `border-spacing` as a shorthand of the two; `GetValue("border-spacing")` and `GetPropertyValue("border-spacing")` still give the pair. A `calc()` in `border-spacing` computes to pixels (a negative result to 0px) where it was given back as written.
- **Viewport units in media queries counted as 0.** `(min-width: 101vw)` and `(min-width: 200vh)` were true at any size. They now resolve against the viewport the query is evaluated with, in `@media`, `media` attributes, `@import` and `MediaQueryList.Matches`, and a change of viewport evaluates them again.
- The `font` shorthand with a percentage size (`font: 100%/1.5 serif`) was dropped whole: the percentage was read as a `font-stretch`, which the shorthand takes only as a keyword.
- **A link that is no style sheet link no longer counts as a style sheet change.** Inserting, removing, moving or editing a `modulepreload`, `preload`, `icon` or other non-`stylesheet` link no longer sets `StyleImpact.StyleSheets`, so a restyle does not gather the rules again for it.
- **Moving or removing the hovered, active or focused element left old state styles behind.** After a commit moved or removed it, or one of its ancestors, the other elements under its old ancestors (`.a:hover p`) kept the style until a full computation. `Restyle`, and so `LiveDocumentStyles.Rebase`, now restyles them and lists them in `RestyledElements` and `PseudoElementsMayDiffer`. `:target-within` had the same fault. A commit that leaves those ancestors alone costs what it did.
- **State changes in documents with shadow roots missed elements.** `ApplyState`, and `WithContext` for a focus change, followed only the flat tree, so `.host:hover > p` did not reach a host's child that a slot takes, or none does; `ApplyState` and `ApplyFormState` also skipped shadow trees for state pseudo-classes inside `:not()` or `:is()` with a combinator.
- **Container units that arrive by inheritance resolved against the viewport in live styles.** `ApplyState` gave a child whose custom property became a `cqw` length, say, the viewport's size instead of its query container's.

## [1.12.0] - 2026-12-23

### Added

- **`MediaFeatures.Scripting` can be set (Media Queries 5 `scripting`).** A host that runs scripts sets `enabled` or `initial-only`: `@media (scripting: none)` rules then stop applying and `noscript` is not displayed. The default stays `none`. It is separate from `ParseOptions.ScriptingEnabled`.
- **The media feature `-webkit-transform-3d`** (Compatibility Standard): it takes `0` or `1`, and is true.
- **`AccessibilityOptions.NoscriptFollowsStyle`.** For a host that shows a page with scripting off: `noscript` content is in the accessibility tree unless its style hides it. The default still leaves `noscript` out.

### Changed

- A `tr`, `thead`, `tbody`, `tfoot`, `colgroup` or `col` with the `hidden` attribute no longer computes `visibility: collapse`: as in Chrome, only `display: none` (or, for `until-found`, `content-visibility: hidden`) applies.
- Parser text added to a live document costs time and memory in proportion to its length. With a `MutationObserver` active, each word, line or character reference copied the whole text so far (6 GB allocated for a 120 KB script block of short lines), and so did text moved before a table. The incremental parser now holds consecutive characters as pending text, as the HTML Standard says, so an observer gets one record for a run where it got one for each piece; attribute and character data old values are copied only for observers that ask for them.
- **A restyle after a style sheet change parses only what changed.** Linked, imported and host-supplied sheets whose content is as before keep their parsed form, selectors and declaration lists; before, every one was parsed again at every such restyle. The resolver is still asked, and a sheet is reused only for the same URL, encoding labels, parse limits and content. A `StylesheetResource` made from bytes is copied, so writing to the array later is seen.
- **Restyles cost less on pages with many rules and custom properties.** Emptying the per-element set of custom properties no longer zeroes a table sized for the largest element, sorted names are not looked up again, the `:has-slotted` selectors are found once per rule set, and comparing the rules of two gathers builds no strings. Results are unchanged.
- **Styles with `var()` and registered properties allocate less.** A custom property that reads `var()` is no longer tokenized after substitution, and elements whose values come out the same share the parse of a substituted value and the computed form of a registered property, which stay with the styles through style sheet changes. Results are unchanged.
- **`TypedProperties.TryParseFontFamily` parses a value once.** Later calls for the same value give the same `FontFamilyValue` without allocating, so a renderer that asks for every element pays for each declaration once.
- Elements with the same parent custom properties and the same winning custom declarations share one set instead of computing it again, which on pages that declare custom properties on every element saves allocation in proportion. Results are unchanged.
- **Several style sheet changes before one restyle cost about what each costs alone.** Every rule between two changes, for example a sheet added at the start of `head` and one at its end, was matched against every element.
- **A restyle after a style sheet change costs less beside large unchanged sheets.** Media queries are parsed once per sheet instead of at every such restyle, the selectors that class, id and attribute changes need are sorted out only when such a change comes, and the rule indexes start at their earlier sizes (with the reuse above, adding one small `<style>` beside 2.9 MB of linked CSS allocates 21 MB where it allocated 250 MB).
- **A change of media features costs what it changes.** `WithContext` under another viewport or other preferences parsed every sheet and computed every style again. It now parses nothing again, keeps the rules while every media query answers as before, and recomputes only the elements matched by rules the queries added or removed and those that read the viewport's size or the color scheme preference when that changed; `ChangedElements` lists the ones that differ, where it was empty before. A resize that crosses no breakpoint of 2.9 MB of CSS: 302 to under 1 MB allocated.
- `GetPseudoStyle` answers a `::scroll-button()` that only the user-agent sheet styles without matching, also when shadow trees have scoped rules (`:host`, `::part()`) that do not name it.

### Fixed

- A restyle or a change of media could keep a style that reads the same but resolves differently: an element that stopped declaring `font-size:1.5em` and now inherits the same text kept the size it had computed from its own declaration (and likewise `%`, `larger` and `bolder`, and what inherits from it).
- A `:has()` rule of a sheet used by the document and by a shadow tree (or by several shadow trees: an adopted sheet, or one linked in each) could match in only one of them.
- A restyle after a style sheet change missed elements when a rule differed only in its `@container` condition or its sheet's `@namespace` declarations.

## [1.11.0] - 2026-12-23

### Added

- **`::-webkit-scrollbar` and its family are styled.** `PseudoElementKind.WebkitScrollbar`, `WebkitScrollbarThumb`, `WebkitScrollbarTrack`, `WebkitScrollbarTrackPiece`, `WebkitScrollbarButton`, `WebkitScrollbarCorner` and `WebkitResizer` are served by `GetPseudoStyle`, and the new `GetPseudoStyle(element, kind, ScrollbarState)` overload says which box is asked about, so `:horizontal`, `:vertical`, `:hover` and the other scrollbar pseudo-classes match. Selectors such as `::-webkit-scrollbar-thumb:horizontal` no longer make their rule invalid.
- **`RestyleResult.Reason` (`FullRecomputeReason`)** says why a restyle recomputed every style: `NoNodeMap`, `QuirksModeChanged`, `LayerOrderChanged` or `RegisteredPropertiesChanged`.
- **`MutableNode.MoveBefore(node, child)`**, the DOM's state-preserving move (`moveBefore`, DOM 4.2.3 "move"): focus, form control state and host-reported states (open popover, modal dialog) are kept, live ranges and node iterators are adjusted, mutation observers get a removal and an insertion record, and the commit lists the node in `DocumentChanges.Moved`. `MutationHooks.MovingSteps` runs for each node of the moved subtree instead of the removing and insertion steps, and custom elements get `CustomElementDefinition.ConnectedMove` (`CustomElementCallbacks.ConnectedMove`), or disconnected and connected. See `docs/mutable-document.md` and `docs/wpt-move-before.md`.

### Changed

- **User-agent style sheet closer to Chrome.** The HTML Standard rules for `appearance: base-select` no longer apply to every `select`, which had given it `user-select: none`, `field-sizing: content`, a gap, padded flex options and a tint on hover. Options get Chrome's padding, `white-space` and minimum height, `input` buttons are `user-select: none`, and images and other replaced elements are `overflow: clip` to their content box.
- In a document with shadow roots, a class, id or attribute change no longer compares selectors with combinators for every element, only where the combinators lead, as in other documents.
- A restyle after inserting, removing or moving nodes in a document with shadow roots no longer gathers and indexes the style rules again while the sheets and the shadow trees are unchanged. On a page with many rules this was most of the time and allocation of each such restyle.
- **A restyle after a DOM change costs much less on script-heavy pages.** A class, id or attribute change compares only the selectors that read it, only where their combinators lead (invalidation sets; `docs/cascade.md`), and no longer every form-state rule on every element. The rule index copies no candidate lists, class selectors are tested by a vectorized search, universal custom properties are no longer re-sorted and re-hashed by name for every element, `:has()` arguments are walked rather than marked page-wide when few elements ask, and reading a style no longer walks one view per earlier restyle. Results are unchanged.
- **`color-mix()` and relative colors that use `currentcolor` stay functions (CSS Color 5 sections 10.1 and 10.2).** `CssColor.TryParse` returns them with `Kind` `ColorKind.CurrentColorFunction` and the new `DependsOnCurrentColor`; `ToCss()` writes the computed function, and `CssColor.Resolve(currentColor)` computes it per element, so an inherited value mixes each element's own `color`. Before, the operand was mixed at parse time as transparent black unless `ColorParseOptions.CurrentColor` was given (which still resolves while parsing, now for relative colors too). `ComputedStyle` colors stay resolved against the element's `color`.
- **`color-mix()` accepts a left-out interpolation method** (`in oklab`).
- **`contrast-color()` and the `display-p3-linear` color space (CSS Color 5 and Color 4).** `contrast-color(<color>)` gives black or white by the WCAG 2 contrast ratio (white on a tie), and stays a function when its argument uses `currentcolor`. `display-p3-linear` is accepted by `color()`, `color-mix()` and relative colors, as the new `ColorSpace.DisplayP3Linear`. A NaN channel from a calculation in `color()` is now 0.
- **`position-visibility` takes the current keywords (CSS Anchor Positioning 1 section 6.6).** `anchor-valid` and `anchor-visible` are accepted beside `no-overflow`; the computed value lists the keywords in grammar order, and the legacy `anchors-valid` and `anchors-visible` compute to the current names. Before, `anchor-valid` and `anchor-visible` declarations were dropped.
- **Matching costs less on large pages.** The cascade rejects a descendant or child selector without visiting any ancestor when no ancestor has an id, class or type it names, and matching an element or a pseudo-element no longer copies candidate lists or allocates a new backtracking memo each time. Comparing two computed styles with many custom properties compares only what they do not share. Results are unchanged.
- **Computed styles take less memory on pages with many custom properties.** Elements that change a few custom properties share the rest with their parent instead of copying the whole set, and the cascade no longer remembers the answers of `:is()`, `:where()` and `:not()` arguments that are cheap to evaluate again. Computed values are unchanged. `ComputedStyle.CustomProperties` is still a `Dictionary<string, string>`, now built when a style's set is first read, so the saving does not apply to sets that are read this way; it may list names in a different order.

### Fixed

- A restyle after inserting, removing or moving nodes, or editing text, now re-checks form-state pseudo-classes (`form:invalid`, `:default`, `:indeterminate`, `:placeholder-shown` on a `textarea`) and `:dir()` under an automatic direction.
- `stop-color`, `stop-opacity` and `column-width` have their initial values (`black`, `1`, `auto`) and do not inherit, and the placeholder `background-tbd` is no longer listed as a property.
- The user-agent sheet gives the text of form controls its system color (`buttontext` on buttons, `fieldtext` in fields), as Chrome does, instead of the color of the surrounding text.
- Computed styles kept across a restyle no longer keep the earlier style rules and document in memory. A page whose sheets change often, or one with shadow roots that changes its tree, grew by the size of its rule set at every restyle.
- `:valid` and `:invalid` could answer differently for the same `pattern` and value on a loaded machine: a short match that exceeded the wall-clock time limit was taken as if the pattern did not exist. It is now tried again with a longer limit before the pattern is ignored.
- A restyle now sees that a change of `class` or `id` can move an attribute selector such as `[class*=x]`, that a change of `href` moves `:link`, and that a change of a text's data can make its parent `:empty`.
- A restyle after inserting or removing nodes in a document with shadow roots recomputed every style when any shadow tree had `@keyframes`, or when the number of shadow roots changed. It now restyles only what the change reaches. The descendants of a moved element in such a document are restyled too, the old rules of a shadow tree's sheet find their tree at its new place, and a changed `@property` registration recomputes fully.
- A live query on a mutable document (`Matches`, `QuerySelector`) answered `:valid`, `:invalid` and `:indeterminate` for radio buttons from the groups as they were before a structural change, when a checkedness had been set and the tree was queried before and after.
- The form owner of a form-associated custom element with a `form` attribute is the first element with that id, when it is a form; a later form with the same id no longer takes it.

## [1.10.0] - 2026-12-13

### Tests

- **Every selector the style engine accepts is checked through the DOM selector APIs.** `SelectorApiInventoryTests` takes the argument-less pseudo-classes from the parser's own table (so a new one is covered at once) and runs each through `QuerySelector`, `QuerySelectorAll`, `Matches` and `Closest` on the live tree, on its own, inside a compound, in a list, and inside `:is()`, `:where()`, `:has()` and `:not()`, and through the read-only tree. The functional forms (`:nth-*`, `:lang()`, `:dir()`, `:state()`, `:heading()`, `:has()`, `:host()`, `:has-slotted()`) are listed beside them, `:focus`, `:focus-visible`, `:focus-within`, `:hover`, `:active` and the form-state classes are checked against the live state, and bad selectors throw `SyntaxError`. The suite found nothing to fix: a page script's `querySelectorAll(':focus-visible')` is answered from the live focus state.

### Changed

- **A row added to or removed from a 100,000-row list or table costs what the row costs in the accessibility update, and in the snapshot.** `AccessibilityTree.UpdateWithChanges` no longer renumbers the members of the set or table an edit changed: the position in set, set size, row and column positions, counts and spans of nodes that only moved because a sibling came or went are worked out on first read (the first read of any of them works out that set or table once; later reads are lookups) and are no longer reported as changes. `AxChanges` and its records leave out changes of position only, from `UpdateWithChanges` and from `AxChanges.Compute` alike; a node that is itself new or changed is reported with everything that differs. `TreeDiff` is unchanged and still lists every difference. A 100,000-row list update takes about 10 ms (was about 190), a table update about 5 to 10 (was 170 to 220), with a first position read of 10 to 55 ms once per edit. The snapshot of a commit that inserts or removes one subtree under an element is made by copying the earlier snapshot's columns around the gap (3 to 5 ms at 250,000 nodes, was 7 to 13). Parents whose children changed are listed from the added and removed nodes, not by comparing their child lists. `PatchedSnapshotTests` and `AxChangesTests` check the results against whole builds.
- **A commit that changes only text or attribute values makes its snapshot without walking the document.** When a commit changed character data and the values of attributes that were already there (renaming a row's label, toggling a class, setting a `style`), the new snapshot shares the earlier one's node numbering, links, names, slot map and id and sibling tables, and copies only the value columns (a memory copy of two or four arrays) instead of walking the whole document: at 100,000 rows a label rename or class toggle takes about 0.1 ms to snapshot (was 7 to 11 ms). `WorkingSnapshot.MapTo` inside the library, and so `DocumentCommit.ToChangeSet`, `Restyle` and `LiveDocumentStyles.Rebase`, no longer build a node map for such a commit. A commit that adds or removes a node or an attribute, moves a node, or touches a shadow tree or custom element state builds the snapshot whole, as before. Nothing in the public API changes; `PatchedSnapshotTests` compares the result with a whole build column by column after random edit batches.
- **A row, node or text added, removed or moved restyles only what its place can change.** `MutableDocument` commits now say where in each child list elements came, went or moved, and the restyle looks at the new or moved subtree, the neighbours the sheets' `:first-child`/`:last-child`/`:only-child`, `+`, `:first-of-type` family read, every later or earlier sibling only when a `~` combinator or an `:nth-*` pseudo-class is in a sheet, and what an `:empty` flip reaches, instead of every child of the touched parents. At 100k elements the restyle of a row added, removed or moved went from about 60 ms to 2 ms. Styles are equal to a full restyle (random batches of inserts, removals and moves on pages whose sheets read positions).
- **`:hover` and `:active` stop at the top layer.** The chain from the hovered or active element ends at the first element in the top layer (a modal dialog or a popover that is showing), that element included, as in Chrome: its DOM ancestors, and the page behind a dialog, no longer match, `html` and `body` among them. Elements that are not in the top layer, a non-modal dialog for one, keep their whole chain. Matched against a recorded Chrome run over 19 page shapes (`testdata/chrome/top-layer-hover-155.json`, made by `tools/chrome-env/top-layer-hover.mjs`).
- **A form-state change after a hover or focus move compares against the right before-state.** `LiveDocumentStyles.ApplyFormState` read the interaction state from before the last `ApplyState`, so a rule mixing `:hover` or `:focus` with form state (a popover or dialog opening under a hovered element, for one) could keep a stale style until the next interaction.
- **Generated-box styles cost almost nothing on a page whose rules never reach them, and computed styles are shared without a lock.** Whether any rule can style a kind of generated box is now decided once from the rule set instead of per element: a `::scroll-button()` that only the user-agent sheet styles (it never gets a box of its own) answers null before any rule is collected or matched, and the name lookups of `GetPseudoStyle` became an array read. The shared table of computed styles takes no lock to read a hit and publishes a new style with a compare-and-swap, so building styles in one thread no longer pays for a monitor per element. On a 20,000-row list the share of first-frame time in generated-box lookups fell from about 7% to under 0.2%, and in the style cache lock from about 9% to under 0.2%. Computed values are unchanged.
- **Far less memory for generated-box styles.** `DocumentStyles` and `LiveDocumentStyles` held a null style for every (element, pseudo-element) a renderer asked about, 28 or more entries per element. "No style" is now one bit per element and kind (the live view clears an element's bits when its own style object changes, and all of them when state changes under rules that read state), and only present styles are kept as entries. On a generated list page of 5,000 rows (25,005 elements) asking every kind of every element retains 17 bytes per element for the static view (was 793) and 33 for the live view (was 675); at 100,005 elements 17 and 34 (was 1,056 and 726). Lookups are as fast and the live view still allocates nothing in steady state.
- **More properties are checked against their value grammar.** `CSS.supports` and the cascade's parse-time check no longer accept anything for `anchor-name`, `anchor-scope`, `position-anchor` (`match-parent` included), `position-area`, `position-try*`, `position-visibility`, `object-view-box`, `overscroll-behavior*`, `column-span` (zero and negative integers), `container`, the physical border colours and logical border radii, `fill`, `stroke` and the SVG opacities, `stroke-width`, `stroke-miterlimit`, `stroke-dasharray`, `marker*`, `mask-image`, `rotate`, `hyphenate-limit-chars`, `view-transition-class`, `interest-delay`, `appearance` (`base` included, CSS Forms 1) and the gap-decoration properties (`rule*`, `column-rule*`, `row-rule*`, with Chrome's comma-separated lists and `repeat()`); `-webkit-` aliases are checked as their targets. A value Chrome rejects is dropped, as there. `x`, `y`, `cx`, `cy`, `r`, `rx` and `ry` accept a bare number, as Chrome does. Where the current specifications go further than Chrome (`column-span: auto`, `outline-color: auto`) the specification wins.
- **The property table's value types are defined.** The matcher defines the types the table names for `display` (`<display-outside>`, `<display-inside>`, `<display-listitem>`, `<display-internal>`, `<display-box>`, `<display-legacy>`), box alignment, easing and animation, background layers, font values, `<paint>`, anchor positioning, gap decorations and more, so a table-driven consumer no longer has to supply them. Twelve rarely used speech and navigation types stay undefined.
- **Cheaper `SetTextContent`, `SetInnerHtml`, commit and `SerializeChildren` on a `MutableDocument`.** Replacing the single text node of an element (the new node, the same records, ranges and change sets) allocates about 10 bytes per call once warm (was 185), and its commit 500 bytes (was 2,660), which is the change set, the commit object and the journal's keys; a small `SetInnerHtml` with its commit allocates 6.8 KB (was 11.9 KB); `SerializeChildren` and `SerializeNode` read the working tree directly instead of copying the subtree into an arena first, so a 3 KB fragment serializes in 4 us with 3.7 KB (was 14 us and 29 KB). The commit keeps its work lists between calls and builds the change set once; the tree builder keeps its work arrays per thread between parses; the pool of characters is sized so replacing small values does not regrow it after each compaction. No API or behaviour change.

### Added

- **The accessibility tree of a large page is built lazily.** A document of 8,192 nodes or more (`AccessibilityOptions.LazyBuildThreshold`, new) gets its structure, ids, hidden status and focus order when `AccessibilityTree.Build` returns, and each node's role, ignored state, states, relations, name, description and findings the first time they are read, with what each needs from other nodes (parent states, set and table positions, `svg` content, a checkbox's label). Every read equals an eager build's. On a table of 100,000 rows (800,000 nodes) the build plus the first look (the root and its first 20 rows) takes about 0.7 s where a build took 6 s; reading everything costs what an eager build does. Smaller documents, builds with rendered facts and builds whose names could spend `MaxNameWork` are eager as before.
- **A tree update that costs what the edit touched, on pages with references and when rows come and go.** `AccessibilityTree.Update` and `UpdateWithChanges` patch the tree: every node the edit did not reach is carried over, and only the touched nodes, the nodes that read them (parents, `aria-labelledby`/`describedby`/`controls` referrers, labels and their controls) and, when nodes were added, removed or moved, the new nodes, their neighbours and the sets they join or leave are computed again. A typed character, an attribute, class or label-text change on a page of 100,000 elements takes under 4 ms (1.8 s before), a row moved 70 ms and a row added or removed 200 ms for the 50,000 renumbered rows of the one list (2.3 s before); on a page of 1,000 elements 0.1 to 5 ms. The records come from the recomputed nodes alone; positions and the focus order are worked out when first read. `TreeUpdateInfo` gains `Patched` and `PatchDeclined` (why an edit was not patched: `aria-owns`, tables, `details`, `select`, widget roles, attributes the patch does not follow, and so on); declined edits are updated as before. Patched trees equal `Build` on the new snapshot, checked by `PatchedUpdateTests` over random and structural edits of a link list, a labelled form and a table page, and one case for each kind of dependant. `bench/AxEditCost` times each stage of the flush for one edit at a given page size. See `docs/accessibility-tree.md`, "Patching after an edit".
- **Accessibility change records.** `AccessibilityTree.UpdateWithChanges(commit, restyle)` and `ChangesTo(laterTree, changeSet?)` return an `AxChanges`: the nodes added and removed (and the roots of those subtrees), the nodes that moved to another parent, the parents whose children changed (added, removed, reordered) and the nodes whose role, name, description, state, value or text changed, as an assistive-technology bridge applies them one by one. The records equal the comparison of two fresh trees; a test replays them into a model over random edit runs and compares it with the fresh tree after every commit. New public types `AxChanges`, `AxUpdate`, `AxMove`, `AxChildListChange`. See `docs/accessibility-tree.md`.
- **Time, month, week and local date-time inputs have a role and a value in the accessibility tree.** `input type=time` is exposed as Chrome's `InputTime` and `type=month`, `week` and `datetime-local` as `DateTime`, beside the existing `Date` and `ColorWell`: not ignored, named from labels as before, with the valid value as `States.Value` (an invalid string is sanitized to nothing; a local date-time uses `T`). `testdata/chrome/ax-input-types.html` holds a form with every input type and the other form controls, `testdata/chrome/ax-input-types.chrome.json` Chrome's `Accessibility.getFullAXTree` of it, and a test compares roles, names, values and properties of every control against it. `tools/ax-probe/probe.py` writes such a capture.
- **Row and column facts in the accessibility tree.** `AxStates` gains `RowIndex`, `RowCount`, `ColIndex`, `ColCount`, `RowSpan` and `ColSpan`: read from `aria-rowindex`, `aria-rowcount` (`-1` for unknown), `aria-colindex`, `aria-colcount`, `aria-rowspan` and `aria-colspan`, and worked out for native tables and ARIA grids (spans, `thead`/`tbody`/`tfoot`, `rowspan="0"`, rows adopted by `aria-owns`) as HTML-AAM and the table processing model say, with a given value always winning. A grid that shows a window of its rows is numbered by the indexes the rows carry. They show in `TreeDiff` and the recheck comparison; the Chrome-shaped export is unchanged, as Chrome exports none of them. Additive. See `docs/accessibility-tree.md`.
- **Host-set environment variables for `env()`.** `env(safe-area-inset-*)`, `safe-area-max-inset-*`, `keyboard-inset-*`, `titlebar-area-*` and any other name now read `StyleContext.Environment` (new `EnvironmentValues`: `Default`, `With`, `Without`, `Get`, value equality) instead of a fixed table; nothing changes for a context that does not set it. `StyleContext.WithEnvironmentVariable` and `WithEnvironment` make a context with new values; `DocumentStyles.WithContext` and the new `LiveDocumentStyles.ApplyEnvironment` restyle only the elements whose style read `env()` and what inherits from them, and a page that never wrote `env()` does no work. Values match Chrome's with emulated safe-area insets, `calc()`, custom properties and nested fallbacks included; media queries, container queries and `@keyframes` do not read them (Chrome's media queries do not either). Additive. See `docs/cascade.md`.
- **`any-pointer` evaluates against the set of input devices.** `MediaFeatures.AnyPointers` (new `PointerCapabilities` flags: `Coarse`, `Fine`) states every accuracy the host has: with a mouse and a touchscreen both `(any-pointer: fine)` and `(any-pointer: coarse)` match, and `none` matches only when the set is empty (Media Queries 4 section 5.3). `AnyPointer` stays and means a one-element set (reading it gives the most accurate member). `any-hover` already answered for the host as a whole through `AnyHover`, independent of `Hover`; its documentation now says so. Additive.
- **Popover invokers state `expanded` and point at their popover.** A `button` (or an `input` button for `popovertarget`) with `popovertarget`, or with `command` `show-popover`, `hide-popover` or `toggle-popover` and `commandfor`, has `AxStates.Expanded` false or true from the target's host-fed popover state, even for a target without a `popover` attribute and whatever an author's `aria-expanded` says; a disabled button, an id naming nothing and other commands state nothing. While the popover shows, the button has an `AxRelationKind.Details` relation to it unless `aria-details` says otherwise. This is Chromium's accessibility tree for these buttons.
- **Focus events in Chrome's order for a dialog closed by its form, and for listeners that move focus.** `Focus.FocusElementInOrder` and `Focus.UpdateInOrder` take a new `FocusEventOrder`: `Standard` is the usual blur, focusout, focus, focusin; `FocusInOutAfter` fires blur, focus, focusout, focusin, which is what Chrome does when a `<form method="dialog">` submission closes its dialog and focus returns to the opener. Everything else (Tab, click, script, `dialog.close()`, Escape, `blur()`) was already Chrome's order. When a `blur` listener moves focus, `focusout` still fires at the old element, now with no related target (was the element that was to gain focus); when a `focus` listener moves focus, `focusin` is no longer fired at the element it left. Additive.
- **Removing the focused element blurs it.** Taking the focused element, or an ancestor of it, out of a `MutableDocument` first fires `blur` and `focusout` at it with no related target, while it is still in the tree and nothing is focused (Chrome; the HTML focus fixup steps change focus silently). Removing anything else is unchanged. See `docs/events.md`.
- **How a winning declaration specified its value.** `ComputedStyle.GetSpecified(property)` (also by id) returns a `SpecifiedValue`: whether the value came from a CSS-wide keyword (and which, `revert` included), a system color keyword (and which), an ordinary value of the user-agent, user or author origin, or no declaration, with `IsImportant`. A renderer needs it to apply forced colors, which keep an explicit `color: CanvasText` but replace an author color or `color: inherit`. New public types `SpecifiedValue` and `SpecifiedKind`; additive. See `docs/cascade.md`.
- **Chrome's meter part pseudo-elements.** `::-webkit-meter-bar` styles a meter's `::slider-track`; `::-webkit-meter-optimum-value`, `::-webkit-meter-suboptimum-value` and `::-webkit-meter-even-less-good-value` style its `::slider-fill`, each only while the meter is in that region (`:optimum`, `:suboptimum`, `:even-less-good`), with the specificity of a pseudo-element plus a pseudo-class. They match only a `meter`. They parsed as unknown vendor pseudo-elements that matched nothing. `::-webkit-meter-inner-element` has no counterpart and is still unknown.
- **`:visited`.** `StyleContext.VisitedLinks` / `WithVisitedLinks(...)` let the host say which links are visited, and `DocumentStyles.GetVisitedStyle(element)` gives the style a visited link paints with: `:visited` matches the host's visited links, `:link` the others, and a link's descendants inherit its colors. As HTML and Selectors 4 require, `GetStyle` and every selector API answer as if nothing were visited, and a renderer reads only `DocumentStyles.VisitedColorProperties` from the visited style. `:visited` was a valid selector that never matched. Under forced colors a visited link is `VisitedText` there. See `docs/cascade.md`.
- **Live regions on any element.** `AxNode.LiveRegion` (the region a node belongs to, for container-live, -atomic and -relevant) and `AxNode.ContainerBusy`. A role-less `div` or `span` with `aria-live` is a node of its own with `Live`, `Atomic`, `Relevant` and `Busy` stated. See `docs/accessibility-tree.md`.
- **Host-supplied media states and `:open`.** `:playing`, `:paused`, `:seeking`, `:buffering`, `:stalled`, `:muted` and `:volume-locked` match elements the host marks, as `:popover-open` does: new `FormStateKind` members `Playing`, `Paused`, `Seeking`, `Buffering`, `Stalled`, `Muted`, `VolumeLocked` and `Open`, with `FormStateChange` factories and `FormStateOverrides.Get…`/`With…` for each. They were valid selectors that never matched. A change restyles only what reads it: new `SelectorDependencies.HostState`. `:open` matches `details[open]` and `dialog[open]` as before and now also an element the host marked open (a `select` or input picker), and the host value wins over the attribute. See `docs/mutable-document.md`.
- **`forced-color-adjust` and `app-region`.** `ComputedStyle.ForcedColorAdjust` (`ForcedColorAdjustValue`: `Auto`, `None`, `PreserveParentColor`) exposes the computed, inherited value for a renderer's forced-colors pass. `app-region` and `-webkit-app-region` (`none | drag | no-drag`, not inherited, non-standard) are known properties with `ComputedStyle.AppRegion`.
- **Links under forced colors.** With `MediaFeatures.ForcedColors` on, the user-agent sheet colors `:link`, `:visited` and active links `LinkText`, `VisitedText` and `ActiveText`, which follow the used color scheme (CSS Color Adjust 1 section 3).
- **Allocation-free animation ticks for custom-property overrides.** `CustomPropertyOverrides.SetTyped(element, name, in TypedCustomValue, origin)` sets a registered property from a number, a length with its unit, a percentage or a colour (`TypedCustomValue.FromNumber`, `FromLength`, `FromPercentage`, `FromColor`) without text; it means the same as `Set` with `ToCss()` and replacing a value allocates nothing and no longer empties the style cache unless a `GetStyle` read filled it. `DocumentStyles.ResolveInto(element, overrides, StyleScratch)` and `LiveDocumentStyles.ResolveInto` write the changed custom properties and the standard properties that read them through `var()` or inherit them, for the element and its descendants, into a reusable `StyleScratch` (`ResolvedValue`: element, property, typed value or text); with typed overrides of registered properties and `var()`-only readers a call allocates 0 bytes once warm, and every other case falls back to the ordinary cascade with the same answer (`docs/cascade.md`).
- **Scroll buttons: host-fed `:enabled` and `:disabled`, and button defaults.** `::scroll-button(inline-end):enabled` and `::scroll-button(*):disabled` are valid selectors (CSS Overflow 5 section 3.4). `StyleContext.DisabledScrollButtons` and `WithDisabledScrollButtons(pairs)` name the (element, `PseudoElementKind.ScrollButtonUp` to `ScrollButtonNext`) pairs whose scroll container cannot scroll that way; every button is enabled by default. `DocumentStyles.GetPseudoStyle` matches `:disabled` for a pair in the set and `:enabled` for any other. `LiveDocumentStyles.SetDisabledScrollButtons`, `SetScrollButtonDisabled` and `DisabledScrollButtons` move it in place and rebuild only the buttons that changed; `GetContext`, `ToSnapshot` and `Rebase` carry it. The user-agent sheet gives `::scroll-button(*)` the defaults of a `button` (and of `button:disabled` when disabled). See `docs/cascade.md`.
- **Corner shapes in the cascade** (CSS Borders 4). `corner-<corner>-shape` and the logical `corner-start-start-shape` ... join the logical and physical map, so a logical and a physical shape of one corner are ordered by declaration order and follow the writing mode and direction as border radii do. The side radius shorthands (`border-top-radius`, `border-block-start-radius` ...) and the combined shape-and-radius shorthands (`corner`, `corner-top`, `corner-top-left`, `corner-block-start`, `corner-start-start` ...) expand to their longhands (an omitted part resets), `corner-shape` and the side shape shorthands validate their keywords and `superellipse()`, and shapes compute to `superellipse(n)` with the shorthands written in their shortest computed form. See `docs/cascade.md`.

### Fixed

- **Table and grid positions of a long table take linear time.** The pass that numbers rows and cells counted the remaining rows of the row group for each row, which at 100,000 rows was most of the 6 s a tree build took (now about 2 s eager).
- **Form-associated custom elements are labelable** (HTML 4.10.2). A `label` that wraps one, or names it with `for`, now has it as its `Control`, it lists the label in `Labels`, a click on the label activates it, and the accessible name takes the label's text like a native control's (`aria-labelledby`, `aria-label` and the other sources keep their precedence). Added `ParseOptions.FormAssociatedCustomElement` (a `Func<string, bool>` over custom element names, for a parsed document, which has no registry) and `Document.IsFormAssociatedCustomElement(Node)`; a snapshot or live view of a `MutableDocument` answers from the element's definition (`formAssociated`). A parsed document declares none by default, so its behaviour is unchanged until the caller declares names. See `docs/custom-elements.md`.

## [1.9.1] - 2026-12-06

### Changed

- **Cheaper DOM scripting.** A `DomEvent` no longer allocates its dispatch path when it is built: the path exists only during a dispatch and comes from a per-thread spare, so an event costs 152 bytes (was 816) dispatched or not, and a reused event still allocates nothing. A `MutableDocument` transaction keeps its per-node base records in a pool indexed by slot instead of a dictionary of new objects, `Release` and the commit classification reuse their work lists, and `SerializeChildren` sizes its work by the subtree. Per node, indicative: `SetTextContent` 350 to 296 bytes and about 2x faster, `AppendChild` 180 to 116 bytes, create + text + append + commit 1,476 to 1,024 bytes and about 2.7x faster, the commit alone 677 to 375 bytes (see `bench/README.md`). No behaviour change.

### Added

- **Several current scroll targets for `:target-current`**, one per scroll marker group. `StyleContext.TargetCurrentSet` / `WithTargetCurrentSet`, `ElementStateChange.TargetCurrentSet`, `TargetCurrentAdd`, `TargetCurrentRemove` (and `With...` forms), `LiveDocumentStyles.TargetCurrentSet`, `InteractionState.TargetCurrentNodes`, and `MutableDocument.SetTargetCurrent`, `TargetCurrentElements` and `ClearTargetCurrent`. The single-node members are the one-element case and are unchanged. Only elements entering or leaving the set restyle. See `docs/cascade.md`.
- **Scroll markers and column pseudo-elements** (CSS Overflow 5 section 3.3, CSS Multicol 2). `PseudoElementKind.ScrollMarker` (`::scroll-marker`), `Column` (`::column`), `ColumnScrollMarker` (`::column::scroll-marker`) and `ColumnScrollMarkerGroup` (`::column::scroll-marker-group`) are served by `DocumentStyles.GetPseudoStyle` and `LiveDocumentStyles.GetPseudoStyle`, one style per multicol element for the column forms. `:target-current` is host-fed like `:hover`: `StyleContext.TargetCurrent`, `ElementStateChange.TargetCurrent` / `WithTargetCurrent`, `LiveDocumentStyles.TargetCurrent`, `MutableDocument.TargetCurrentElement` and `InteractionContexts.TargetCurrent`; it may follow `::scroll-marker` (`::scroll-marker:target-current`). `:target-before` and `:target-after` are valid and match nothing. `scroll-target-group` and `scroll-marker-group` are typed by their grammars. See `docs/cascade.md`.
- **`Document.IsXmlContent`**: true for a document that is not an HTML document in the DOM's sense (parsed with an XML content type, or a snapshot of a `MutableDocument.ParseXml` document); false for HTML documents.
- **Meter regions and parts.** `:optimum`, `:suboptimum` and `:even-less-good` match an HTML `meter` by the region its value falls in, from `value`, `min`, `max`, `low`, `high` and `optimum` with the HTML defaults and clamping, and never match another element; attribute edits restyle them. `meter::slider-track` and `meter::slider-fill` (and the browsers' aliases) now have a style through `GetPseudoStyle`, with the CSS Forms base-appearance defaults. Range inputs are unchanged.

### Fixed

- **Focus update order.** While `blur` and `focusout` fire, nothing is focused (`Focus.ActiveElement` is the null node, the body in a browser), as in browsers and WPT; the new element is designated just before `focus` and `focusin`. A listener that only clears focus no longer cancels the pending focus; one that moves focus still does. `EventHostHooks.FocusChanged` is called as `(old, null)` then `(null, new)`.
- **CSS2 parser and cascade tail.** An `@import` is honoured after rules that were dropped at parse time: an unknown at-rule, `@media;`/`@page;`/`@keyframes k;` without a block, `@charset`, an `@layer` statement and a style rule with an invalid selector; the style resolver is asked only for honoured imports (CSS Cascade 4 section 2). An unterminated `url(` at the end of a sheet in `@import` applies. A nested rule with an empty selector, as in `div { { color: red } }`, is dropped instead of acting as a rule for `div`. Code points U+0080 to U+009F (and every code point from U+0080 up) are name characters, so identifiers such as counter names containing them tokenize as idents (CSS Syntax 3 section 4.2).
- **`Node.GetAttribute`, `Node.HasAttribute` and `attr()` match attribute names exactly in an XML document** (DOM "get an attribute by name": only an HTML element of an HTML document folds ASCII case). Before, an HTML-namespace element of an XHTML document folded case.
- **`counter()` and `counters()` validate their style argument**: `none`, a string, a number, a CSS-wide keyword, `default`, a malformed `symbols()` and a trailing comma make the `content` declaration invalid at parse time, so an earlier valid declaration wins (CSS Counter Styles 3 section 3.1).
- **`display: math`** alone is `inline math` and serializes as `math` (`block math` stays), and a floated or positioned box blockifies to `block math`.
- **`overflow: overlay`** (and `overflow-x`, `-y`, `-block`, `-inline`) is accepted and computes as `auto`.
- **`font-size: inherit`, `font: inherit` and `all: inherit` give the parent's computed font size.** The inherited value kept the parent's `em`, percentage or keyword size and the child resolved it against the parent's size again, so `div{font:1.25em/1 serif;width:10em} #c{font:inherit}` made the child 25px instead of 20px. The inherited font size is now the parent's computed pixels. Every other CSS-wide keyword on a shorthand (`inherit`, `initial`, `unset`, `revert`) already reached all its longhands, reset-only ones included; tests now pin that against Chrome 156.

## [1.9.0] - 2026-12-06

### Added

- **`StaticRange` and `InputEvent.GetTargetRanges()`** (DOM 5.4, Input Events 2): `StaticRange` is a fixed pair of boundary points over `MutableNode` (`Collapsed`, `Start`, `End`), made from a `StaticRangeInit`; a document type container throws `InvalidNodeTypeError`, offsets are not validated, and it never follows the tree. `InputEvent.TargetRanges` is filled by the host; `GetTargetRanges()` returns it only for a cancelable `beforeinput` and an empty list otherwise. The WPT `dom/ranges/StaticRange-constructor.html` cases are translated.
- **Analogous color components** (CSS Color 4 section 12.2): `CssColor.ConvertTo`, `color-mix()` and relative colors carry a missing (`none`) component into the component of the same role in the target space (red/X, green/Y, blue/Z, lightness, chroma or saturation, hue, the opponent axes), before interpolation. `ColorSpaces.GetComponentRole`, `ColorComponentRole` and `ColorSpaces.CarryMissingComponents` expose the table. Recorded against Chrome 156: 264 of 272 mixes agree.
- **`outline-offset: inset` and `outline-color: auto` are typed** (CSS UI 4 sections 3.4 and 3.5): `TypedProperties.TryParseOutlineOffset(value, out offset, out inset)`, `TypedProperties.TryParseOutlineColor`, `ComputedStyle.OutlineOffsetIsInset` and `ComputedStyle.OutlineColorIsAuto`. `inset` computes to itself and reads as the negative of the used outline width; `auto` computes to `auto` with an `auto` outline style and to `currentcolor` otherwise. `TrySerialize` accepts both.

### Changed

- **Smaller NativeAOT apps that never adopt a style sheet.** The adopted and element style sheet state of a `MutableDocument`, and the code that resolves `shadowrootadoptedstylesheets` specifiers, are now created only by the first call that uses them (adopting a sheet, setting an element sheet, or setting a specifier resolver); parsing, committing and reading styles no longer reach them, and the LINQ collection expression on that path is a plain loop. A linux-x64 app that only calls `MutableDocument.Parse("<p>x</p>")` is 29,248 bytes smaller (2,185,016 to 2,155,768) and one that also computes a style 16,864 bytes smaller; the AOT smoke app is 4,144 bytes smaller. No behaviour change.
- **Every logical property group follows the used direction**, with tests over all writing modes, orientations and directions (CSS Writing Modes 4 section 5.1): margin, padding, inset, scroll-margin, scroll-padding, border width, style and colour, the logical shorthands, the four logical corner radii, `overflow-inline|block` and `contain-intrinsic-inline|block-size`. Under `vertical-rl` or `vertical-lr` with `text-orientation: upright` they map as for `ltr`; the `sideways-*` modes keep the specified direction. `ComputedStyle.IsRightToLeft` documents that it reports the used direction. Headless Chrome 156 maps by the computed direction here; the difference is in `docs/cascade.md`.
- **Focus update steps order** (HTML 6.6.4): the focused element changes before `blur` and `focusout` fire, so those listeners see the old element without `:focus`/`:focus-within` and not as `activeElement`, and `focus`/`focusin` fire after the new element is focused. A blur listener that refocuses elsewhere stops the pending focus.

### Fixed

- **A drop-down `select` computes `block-size: auto` again.** The HTML Standard's `select { block-size: calc(max(24px, 1lh) * attr(size type(<integer>), 4)) }` started to apply once `attr()` was substituted (1.9.0-preview.2), making every select about four rows tall. Only a list box has rows: `select[multiple]` (4 rows, or `size`; `size=0` counts as absent) and `select[size]` other than 1 or 0. A drop-down (no `multiple`, `size` absent, 1 or 0) is `auto`, as in 1.9.0-preview.1.
- **The legacy `attr(<name> url)` is kept inside `target-counter()`, `target-counters()` and `target-text()`** (CSS Generated Content for Paged Media 3 sections 2-3). The typed `attr()` substitution added in 1.9.0-preview.2 made `content: target-counter(attr(href url), page)` invalid at computed-value time, so print tables of contents and page references lost their content. The call now computes as written, for the renderer to resolve; `attr(x url)` anywhere else is still invalid.
- **An explicit `inherit` takes the parent's computed value** (CSS Cascade 4 section 7.2) for every property: lengths in `em`, `ex`, `ch`, `lh`, container units and `calc()` of them are the parent's pixels rather than re-resolved against the child's font size (`outline-width: inherit` under a 10px parent with `1em` is 10px on a 5px child). The value reports `StyleValue.IsInherited`. Live restyle and `revert-layer` reaching an `inherit` follow the same path.

## [1.9.0-preview.2] - 2026-12-05

### Added

- **SVG presentation attributes join the cascade** (SVG 2 section 6.6): on SVG elements `fill="red"`, `font-size="50"`, `text-anchor`, `stroke-width`, `opacity`, `transform` (and `patternTransform`, `gradientTransform`), the geometry attributes of the elements that have them, `d` and the rest of the list in `docs/cascade.md` are hints of zero specificity: author rules and `style=""` win, children inherit, and an invalid value is ignored. Bare numbers are px; `transform` uses the SVG list syntax. Edits to these attributes restyle like any other. HTML elements ignore them. The WPT `svg/styling/presentation-attributes-*` pages pass in full.
- **Form-associated custom elements in constraint validation** (HTML 4.13.7.4, 4.16.3): an element whose definition is `formAssociated` is a candidate for `:valid`/`:invalid` unless disabled (its own attribute or a disabled `fieldset`), `readonly` or inside a `datalist`. It is valid until `ElementInternals.SetValidity` sets a flag; `form` and `fieldset` follow their form-associated descendants, and `SetValidity` restyles through the form-state changes (live and incremental).
- **`PointerEvent.CreateSyntheticClick()`**: the `click` of HTML's "fire a synthetic pointer event" (pointerId -1, empty pointerType, not primary). `Click()` and the click a `label` forwards to its control now dispatch it instead of a plain `MouseEvent`; it is still a `MouseEvent`, so listeners and activation are unchanged.
- **XML routes:** `MutableNode.InsertAdjacentXml` and `MutableDocument.CreateContextualFragment` (XML fragment parsing in an XML document, so `html`, `head` and `body` in the markup stay; the HTML parser elsewhere). Shadow roots already took `SetInnerXml` and `SerializeChildrenToXml`; those are now tested for roots.
- **`GetHighlightStyle(element, name)`** on `DocumentStyles` and `LiveDocumentStyles`: the computed style of `::highlight(name)` for a custom highlight, or of `::selection`, `::spelling-error`, `::grammar-error` and `::target-text` (written with their colons), with highlight inheritance from the parent element's same highlight, the restricted property list of CSS Pseudo-Elements 4 section 3, `var()` and a default style for unused names (`docs/cascade.md`). `::target-text` rules are now indexed.
- **`display: -webkit-box` and `-webkit-inline-box`** are valid values: `DisplayInside.WebkitBox`, serialized as written and blockified like other inline-level boxes (`-webkit-inline-box` to `-webkit-box`). `-webkit-flex` and `-webkit-inline-flex` are accepted as `flex` and `inline-flex`. A box with an integer `-webkit-line-clamp` and a vertical `-webkit-box-orient` computes to `flow-root` as in Chrome 156 (`ComputedStyle.IsLegacyLineClamp`).
- **`-webkit-box-orient`, `-webkit-box-align`, `-webkit-box-pack`, `-webkit-box-flex`, `-webkit-box-ordinal-group` and the new `-webkit-box-direction`** have their grammar and initial values (they were names without definitions, so any value was kept). A value outside their grammar, and `-webkit-line-clamp: 0`, `1.5` or `3 ellipsis`, is now dropped at parse time as in Chrome 156 (Behaviour change).
- `attr()` is substituted at computed-value time in every property, standard or custom, on elements and pseudo-elements (`::part()` rules read the host): `type(<syntax>)`, `raw-string`, `number` and unit keywords, fallbacks, cycles, and the rule that attribute text cannot become a URL. `content: attr()` now computes to the substituted string, so its items are text. A var() naming a custom property that is declared but invalid is now invalid, not empty.

### Fixed

- **`getComputedStyle().overflow` and `text-decoration`** read as their shorthand forms (they were empty or `visible` whatever the longhands were); `overflow` follows CSS Overflow 3 (a visible axis computes to `auto` beside a scrolling one).
- **`::highlight(name)` takes no pseudo-class after it** (`::highlight(foo):hover` is invalid, web-platform-tests `css-highlight-api/highlight-pseudo-parsing.html`); it was accepted.

## [1.9.0-preview.1] - 2026-12-05

### Fixed

- **`@container style()` range queries** (CSS Conditional 5): `style(--x > 10px)`, `style(10 < --n <= 20)`, `style(1px <= 1em)`, with `var()`, `env()`, `attr()` and `calc()` on either side. Types must match (the number 0 is a zero length beside a length); an invalid side makes the range false. All 24 range cases of WPT `query-evaluation-style.html` pass, with the 40 custom-property cases of the same page.
- **`slot.assign()` signals the slot** whenever its manually assigned nodes change, also when none of them is a child of the host and nothing is slotted (Chrome 156 does; DOM only signals when the assigned nodes change).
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

- **Computed values are written as Chrome 156 writes them** (`docs/cascade.md`, "Computed forms as Chrome 156 writes them"; `testdata/chrome/computed-forms-156.tsv` holds the recorded rows). Behaviour changes toward Chrome and the specification:
  - `GetComputedValue` of `margin`, `padding`, `inset`, `scroll-margin`, `scroll-padding`, their `-block` and `-inline` forms, `gap`, `overscroll-behavior`, `contain-intrinsic-size`, `flex`, `flex-flow`, `outline`, `column-rule`, `list-style`, `columns`, `container`, `text-decoration`, `animation`, `transition`, `font` and `background` is built from the computed longhands (these read empty or a wrong text before).
  - Numbers in computed values, colors included, have six significant digits (they were full precision, and six decimals in colors): `1.23457px`, `color(srgb 0.00130719 ...)`, `1.23457e+06px`; an alpha below 1 that rounds to 255 keeps `rgba(..., 1)`.
  - Colors in `border-*-color`, `column-rule-color`, `text-decoration-color`, `caret-color`, `accent-color`, `fill`, `stroke`, `scrollbar-color`, `flood-color`, `stop-color`, `lighting-color`, gradients, shadows and `filter` are computed colors (`red` is `rgb(255, 0, 0)`, `color-mix()` is its result, `lab(50% 20 -30)` is `lab(50 20 -30)`). `box-shadow` and `text-shadow` write color first and every length.
  - `animation-duration` reads `0s` for `auto`; timing functions are canonical (`steps(4)`, `steps(1, start)`, `linear(0 0%, 1 100%)`); `font-stretch` is a percentage; a number or percentage `line-height` is px of the font size; `outline-offset`, `border-spacing`, `column-width` and `column-rule-width` are px; `background-*` longhands have one value per image layer with keyword positions as percentages; `aspect-ratio` writes both terms; `text-decoration-line` has a fixed keyword order.
- **A NativeAOT program that only parses is about 70 KB smaller** (1,970,672 B against 2,041,040 B for `MutableDocument.Parse("<p>x</p>")` on linux-x64): attributes of parser-created elements no longer go through the checkedness hook, which is a no-op for an element that is not yet in a tree, so the radio-group and form-state code is no longer reachable from `Parse`. No behaviour change.
- **`@container` rules were skipped with a diagnostic; they are now evaluated.** Documents with no `@container` rule and no supplied sizes are unaffected.
- The `container` shorthand expands to `container-name` and `container-type`.
- `::before::marker` and `::after::marker` are valid selectors; other chains after `::before` / `::after` stay invalid.

### Added

- **`anchor()` and `anchor-size()` in the inset properties** (CSS Anchor Positioning 1 sections 3.2 and 4.1): `top`, `right`, `bottom`, `left`, the logical insets and the `inset` shorthands accept them alone, inside `calc()`, `min()`, `max()` and `clamp()`, with a fallback, and through `var()`; `anchor-size()` is also accepted in sizes and margins, and both are invalid in other properties and when malformed. `LengthPercentageOrAuto.NeedsAnchorResolution` and `AnchorText` tell the caller that the value needs anchors resolved (`Value` is NaN px); `GetComputedValue` keeps the text as written. Before, such declarations were dropped at parse time.
- **Custom properties in resolved keyframes**: `ResolvedKeyframe.CustomValues` and `ResolvedKeyframes.AnimatedCustomProperties`. A keyframe's custom property declarations are computed for the element: registered properties against their syntax (em and `calc()` resolved, colors resolved, `var()` substituted, invalid at computed-value time giving the registered initial value with a flag), unregistered ones as tokens after `var()` substitution. The values go straight into `CustomPropertyOverrides.Set` (`docs/cascade.md`). `KeyframesRule.Blocks` and `AnimatedProperties` are unchanged.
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
