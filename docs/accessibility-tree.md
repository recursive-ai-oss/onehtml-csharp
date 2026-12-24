# The accessibility tree

`AccessibilityTree.Build(document, styles, context?, options?, cancellationToken)` in `RecursiveAI.OneHtml.Accessibility`
computes the objects a browser exposes to assistive technology, from a parsed document and its cascade. This file is
normative for what the tree contains and how each part is computed; the choices the specifications leave open are in
`accessibility-chromium-profile.md`, and the role layer it builds on is in `accessibility-roles.md`.

## Pipeline

All walks are loops over explicit stacks or cursors; nothing recurses on the depth of the input.

1. **Hidden status** of every element and text node (below).
2. **`aria-owns`** re-parenting (below).
3. **Roles**, twice. The first pass leaves name-dependent roles unresolved (`RoleWhenNamed`) so that a name computation
   can run; the second pass supplies that computation as `RoleOptions.HasAccessibleName`, which decides `section`, `form`,
   `aside` and the `region` and `form` role tokens. The tree's roles are the second pass's.
4. **Nodes** for the document, every element that is rendered and every text node that is kept, in document order, then
   linked into children (own DOM children that were not adopted, then owned elements) and numbered depth first.
5. **Per node:** name and description, states, relations, focus, ignored status.
6. **Whole tree:** sequential focus order, position in set, required context and owned elements, diagnostics.

Cost: linear in the document apart from name computation, which is bounded by `AccessibilityOptions.MaxNameWork`, by the
total length of the names, and by `MaxNameLength` (65,536 characters for one name or description).

- **Work** (`MaxNameWork`), over all names and descriptions of a tree: one unit each time a node is met or entered, and one for each 64
  characters of text put together for a name. Not set, the limit is 4,194,304 (4 Mi), or 16 for each node of the document where that is
  more, so that it grows with a large page; a value a caller sets is used exactly. Past it the remaining names are cut short or left empty.
  The default is that low because many elements can be named from the same content (references to one element, elements named from
  their contents inside each other): at 32 million units, the earlier default, a page under 1 MB took many seconds. The largest page of
  a test set of 18,000 uses about a thirtieth of it.
- **Total length:** the names and descriptions one tree holds may have 33,554,432 (32 Mi) UTF-16 units in all, a string that several
  nodes share counted for each, since what is built from a tree (a reading view, an export) writes it out each time. A name or
  description that would pass the total is left empty; a shorter one later may still fit. Names of text nodes are not counted.

 `aria-owns` ancestor checks are bounded by
`MaxOwnsWork` (16 million steps) and ID lists by `MaxIdReferences` (4,096 per attribute). When a limit is reached the
result is partial for the nodes affected, `AccessibilityTree.LimitReached` is true and a `LimitExceeded` diagnostic is
recorded. The cancellation token is observed every few hundred nodes.

A style context other than the one `styles` was created with is applied with `DocumentStyles.WithContext`, so the tree for
"this menu item focused" is `Build(doc, styles, StyleContext.Default.WithFocus(item))`.

## Hidden status

`AccessibilityTree.GetHidden(node)` gives a `HiddenInfo` for any element or text node, whether or not it has a tree node:
the set of `HiddenReasons`, the element that causes the strongest one (`Origin`) and whether that is an ancestor
(`IsInherited`). The reasons:

| Reason | Source | Effect |
|---|---|---|
| `DisplayNone` | computed `display: none` on the element | no tree node, for it and its subtree |
| `HiddenAttribute` | the `hidden` attribute through the user-agent sheet (HTML 15.3.1); `until-found` is `content-visibility` instead | as above |
| `Template` | a `template` element | as above |
| `DisplayNone` | SVG and MathML `style` and `script`, whatever `display` computes to (SVG 2 and MathML never render them; profile entry `svg-unrendered-elements`, which also says which other SVG contents get no nodes) | as above |
| `ClosedDetails` | any child of a `details` without `open` except its first `summary` | as above |
| `ContentVisibilityHidden` | the parent (or an ancestor) has `content-visibility: hidden` | the element has a node; its contents have none |
| `VisibilityHidden` | computed `visibility: hidden` or `collapse` on the element; a descendant with `visibility: visible` shows again; a text node follows its parent | node present and ignored |
| `AriaHidden` | `aria-hidden="true"` on the element or an ancestor; a descendant cannot undo it | node present and ignored |
| `Inert` | the `inert` attribute on the element or an ancestor | node present, ignored, not focusable |

`Primary` orders them: not-rendered kinds, then `AriaHidden`, `Inert`, `VisibilityHidden`. Hiding that depends on layout
(zero size, clipping, off-screen) is not known without layout: `HiddenInfo.LayoutDependent` is `LayoutHiding.Unknown`. With
rendered facts the only layout-dependent hiding is an element that has no box although its style renders it (profile entry
`layout-hidden`); Chrome does not hide zero-size, clipped or off-screen content.
An `area` inside a `map` is not hidden although the rendering rules give it `display: none`.

## The tree

`Nodes` lists every node in tree order (`AxNode.Id` is the index; `Root` is the document). Each node is one of
`Document`, `Element` (rendered), `Text` or, in a tree built with rendered facts, `Generated` (a node Chromium creates from layout: a list marker or a drop-down select's popup; its `DomNode` is the owning element and `Find` never returns it).

- **`aria-owns`** (WAI-ARIA 1.2 6.6.6, Core-AAM 5.2): owners are processed in document order; the first owner of an element
  wins; an element never owns itself, the root element, or an ancestor of the owner in the tree as built so far (a cycle);
  an owner that is not rendered, `aria-hidden` or `inert` does not resolve `aria-owns`; a target that is not rendered or has
  `visibility: hidden` is skipped. An owned element leaves its DOM parent and is appended, in the order of the attribute,
  after the owner's own children. Every skipped reference is an `AriaOwnsIgnored` diagnostic with the reason.
- **Text** nodes are `StaticText` with their text, white space collapsed. White-space-only text is kept (and ignored) only in
  an inline parent. At the start and end of a block, leading and trailing white space is trimmed.
- **Role** is the Core-AAM computed role name of the role layer (`image`, `none`, `generic`, …), with `Role` empty for an
  element with no role, `RoleOrigin` the derivation and `AriaRole` the record. `RootWebArea` is the document.
  `InternalRole` names the role Chromium gives the elements WAI-ARIA has no role for (`LabelText`, `Legend`, `LineBreak`,
  `Iframe`, `DisclosureTriangle`, `Date`, `ColorWell`) and the SVG and MathML roots and tokens (`SvgRoot`, `MathMLMath`,
  `MathMLIdentifier`, `MathMLOperator`, `MathMLNumber`); an element with one is not ignored as uninteresting. A `textarea`, an `option` and an SVG
  `title`, `desc` or `metadata` element have no child nodes (the name computation still reads their text).
- **Ignored** nodes stay in the tree with `IsIgnored` and `IgnoredReasons`: `notVisible`, `ariaHiddenElement`,
  `ariaHiddenSubtree`, `inertElement`, `inertSubtree`, `presentationalRole` (role `none`/`presentation`, including
  imposed ones), `uninteresting` (the `html`, `body`, `b` and `i` elements; an element with no role and no internal role;
  `tbody` with its implicit role; white-space-only text; every other generic element is exposed, as Chrome does). SVG
  `foreignObject` is `presentationalRole`. The children of an
  ignored node are still its children; a consumer that wants the pruned tree skips ignored nodes and lifts their children.
- **Locator** is generated on demand (`AxNode.Locator`), **source range** is `AxNode.SourceBytes`.

## Building a large page lazily

A tree of a document with at least `AccessibilityOptions.LazyBuildThreshold` nodes (default 8192) is built lazily, so a first look at a page of
hundreds of thousands of nodes costs what is read, not the size of the page. A build makes the structure at once: the nodes, `Parent`,
`Children`, `Id` and `Nodes`, `Hidden`, the focus order and which nodes may take focus. Everything else is worked out the first time it is read,
in four groups: the shape (`Role`, `AriaRole`, `RoleOrigin`, `InternalRole`, `IsIgnored`, `IgnoredReasons`), the properties (`States`,
`Relations`, the labels of a control), the text (`Name`, `Description`) and the findings (`Diagnostics`; `AccessibilityTree.Diagnostics` reads every
node's). What a node's value needs from others is worked out with it: a parent's disabled state, the list ancestors that give a level, the other
members of a set for `PosInSet` and `SetSize`, the rows and cells of a table for the row and column positions and counts, the content of an `svg`
and the text of a label for the roles that depend on them. Every read gives what an eager build gives (`LazyBuildTests` compares them over fixtures,
random pages, reads in any order and from several threads, and after edits that patch the tree), and a lazy tree is patched by `Update` like any other.
Reads are safe from any thread; a first read of a node takes the tree's lock, later reads take none.

A build is eager when the document is smaller than the threshold, when `Facts` are given (generated nodes make the order of the tree depend on layout),
and when the names could reach a limit on name computation (estimated from above from what is named from its contents and what is
referenced, so that a limit falls on the same nodes). A lazy tree decides whether a CSS counter may have taken
part in a name when it is first patched, and then rebuilds if one may have.

## Shadow roots

The tree is built over the **flat tree** (CSS Scoping 2.2; `docs/shadow-dom.md` sections 1 and 3), as a browser builds its tree from the boxes it renders. The choices are in `docs/accessibility-chromium-profile.md` (`flat-tree-structure`, `slot-transparent`, `unslotted-not-rendered`, `id-reference-scope`, `delegates-focus-host`, `shadow-id-uninteresting`, `inert-across-shadow`, `reference-target`).

- **Structure.** The children of a shadow host are the children of its root (the root node is never a tree node). The children of a slot are its assigned nodes, or its own children when none is assigned. A light child that no slot takes, and fallback content of a slot that has assigned nodes, has no box: it is hidden with `DisplayNone` and itself as the origin, has no node, and keeps its hidden status and role so that a name can still be taken from it. A slot is an ordinary generic element (`display: contents`): it has a node, ignored as uninteresting, and what is assigned to it sits under it. Parent lookups that the role and state rules make (an `li` in a `ul`, an `option` in a `select`) follow the flat tree and pass through slots.
- **Hidden status and inertness** are inherited along the flat tree: a slotted node inherits from its slot, which inherits from its own parent in the root, which inherits from the host. `aria-hidden` and `inert` on a host cover its root and what is slotted into it; one on a wrapper inside the root covers the slot and so the slotted nodes. A node's hidden origin can be a node in another tree.
- **ID references** (`aria-labelledby`, `aria-describedby`, `aria-controls`, `aria-owns`, `aria-details`, `aria-errormessage`, `aria-flowto`, `aria-activedescendant`, `label for`, `form`, `list`) resolve in the tree scope of the element that holds them (DOM 4.2.4, HTML 3.2.6): the document's ids for a reference in the document, a root's own ids for a reference inside it. A reference that finds nothing in its scope is broken (`BrokenIds`, a diagnostic), whatever another scope holds. `aria-owns` re-parents only within a scope, so a tree-scoped owner never takes an element from another scope. A `label` without `for` labels its first labelable descendant in its own tree. Radio buttons without a form form a group per tree scope.
- **Names** from contents walk the flat tree: a button that contains a host is named from the host's root and from what is slotted into it, in flat order, and from nothing that no slot takes. `title` and `text-transform` of a node at the top of a root come from the host (inheritance follows the flat tree). The language of a node at the top of a root is the host's; a slotted node keeps its light ancestors' language.
- **Focus.** A host whose root delegates focus is not focusable and not a tab stop; the first focusable element of its root is the delegate and is in the sequence. The sequence is the flat tree order.
- **Derived views.** The reading view, navigation lists and `PageOutline` walk the tree built this way, so they list slotted and shadow content in flat order. Tree and reading-view diffs pair nodes by DOM node, so a slot reassignment shows as a removal and an addition (the node leaves the tree and comes back under another parent), and a change inside a root as a change of the node.
- **Incremental update.** The dependency index covers every tree scope: a node's readers are its flat parent and its DOM parent (the figure rule), the referrers of its id, and, for an id, the first holder in each scope. A change set with a slot reassignment, a root attach or a moved node reaches the readers through the changed flat parent. `Update` equals `Build` on the new snapshot (tested over random edits of pages with roots, and over mutable-layer commits that attach roots, assign slots and move nodes).
- **Rendered facts.** The `DOMSnapshot` adapter maps the nodes of open and closed roots and the nodes slotted into them (`docs/rendered-facts.md`, "Shadow roots"); user-agent trees stay unmapped. A node that is not in the flat tree has no facts.
- **Reference targets** (`docs/shadow-dom.md` section 9). An ID reference to a host whose root has a reference target resolves to the element inside (through nested hosts), for `aria-labelledby`, `aria-describedby`, `aria-controls`, `aria-details`, `aria-errormessage`, `aria-flowto`, `aria-activedescendant`, `label for`, `form` and `list`; a wrapping `label` names the control a host resolves to. An unresolved link is a broken reference. `aria-owns` is not followed (profile entry `reference-target`). A document that uses reference targets is rebuilt by `Update` (`UpdateInfo.FullRebuildReason` says so), because a reader depends on the element inside the host, which the dependency index does not follow.

## Accessible name and description

`AxNode.Name` / `Description` are `AxText`: the text (white space collapsed and trimmed), the step that produced it
(`AxTextSource`), the attribute involved and the elements read. `AccessibilityTree.ComputeName(element)` gives the same
for any element, including one with no node.

The name follows AccName 1.2 section 4.3.2 as a loop over frames. For a node, in order:

1. **2A hidden:** see "Hidden nodes in a name" in the profile. The root and directly referenced nodes are exempt.
2. **2B `aria-labelledby`** (skipped inside another labelledby): referenced elements in order, de-duplicated, joined with
   one space; each is read with 2C–2I as a root. When nothing results, continue.
3. **2C `aria-label`**, unless the node is an embedded control (2E).
4. **2E embedded control** inside a label, a referenced node or contents: textbox value, selected options, range value.
5. **2D native sources** (HTML-AAM section 4, SVG-AAM): label elements, `alt`, `value`, legend, caption, figcaption, `label`
   attribute, SVG `title` child, per element as in the profile entry `native-name-sources`.
6. **2F contents,** when the role allows name from contents, or the node is read as part of another's name: `::before`
   content, the children (DOM children not adopted elsewhere, then owned elements), `::after` content. Text nodes
   contribute their text with `text-transform` applied. A child that is not inline is set off by a space on each side.
7. **2I `title`**, then `placeholder` and `aria-placeholder` for text fields, then the default `Submit`/`Reset`.

A node is read at most once per mode at a time (a cycle contributes nothing), a node used as a labelledby target is not read
again as content, and the element being named is not part of its own label. A role that prohibits naming still gets a name
from `aria-labelledby`, `aria-label` and `title`.

Generated content (profile `generated-content-names`): `content` strings, `attr()` (with fallback), `counter()` and
`counters()` (CSS Lists 3 scoping; the pseudo-element's own `counter-*` properties count; a list item increments
`list-item`; the counter style is evaluated by `CounterStyleFormatter`, so `@counter-style` rules apply, see `cascade.md`), `open-quote`/`close-quote`, and the alternative text after `/`, which replaces the content.

**Description:** `aria-describedby` (as labelledby, with the node as the root), else `aria-description`, else `title` when
the name did not come from `title`.

## States, properties, relations

`AxNode.States` (`AxStates`) holds, when present: expanded, checked, selected, pressed (tristate where ARIA has one),
disabled (own, fieldset, `aria-disabled` of an ancestor), required, invalid, readonly, level, position in set and set size,
value, range (now, min, max, text), live, atomic, relevant, busy, modal, current, haspopup, orientation, multiselectable,
multiline, autocomplete, keyshortcuts, roledescription, url, editable.

**Live regions.** A node with `aria-live` of `polite` or `assertive` (or the implicit one of `alert`, `log`, `status`) states `Live`, `Atomic`
and `Relevant`, whatever its role, and a role-less `div` or `span` is a node of its own (an `aria-*` attribute keeps a generic container in
the tree). `AxNode.LiveRegion` gives the region a node is part of (itself, else the nearest ancestor; null under `aria-live="off"` or outside
one), whose values are WAI-ARIA 1.2's container-live, container-atomic and container-relevant; `AxNode.ContainerBusy` is container-busy.
`aria-atomic`, `aria-relevant` and `aria-busy` alone do not make a region live (ARIA 1.2: `aria-live` defaults to `off`). ARIA attributes count only for roles that support
them (global attributes always), prohibited ones never; the native mapping of HTML-AAM section 3.6 (`HtmlImplicitProperties`)
comes first. Default values are in profile entry `default-states`; heading level defaults to 2.

**Position in set** is the given `aria-posinset`/`aria-setsize` or computed per profile entry `set-position`.

**Grid and table positions** (`AxStates.RowIndex`, `RowCount`, `ColIndex`, `ColCount`, `RowSpan`, `ColSpan`): a value the author gave in `aria-rowindex`, `aria-rowcount`, `aria-colindex`, `aria-colcount`, `aria-rowspan` or `aria-colspan` stays (values below the specification's lower bound count as absent; `-1` is a valid count meaning unknown). The rest is worked out for every `table`, `grid` and `treegrid` as the HTML table processing model places cells: rows in tree order with the footer group's rows last, a row span holding its columns in the rows below and ending at the end of its row group (`rowspan="0"` reaches that end), `colspan` and `rowspan` read from `td` and `th` only. A row or cell without its own index counts on from the one before it that had one, so a window onto a long grid is numbered by the indexes its rows carry. A row adopted by `aria-owns` is a row of the grid at its place in tree order, which is last. Nested tables count separately and a table with a presentational role has none. Chrome's accessibility export carries none of the six, so the export is unchanged.

**Relations** (`AxNode.Relations`): `Owns` (adopted elements only), `Controls` (also the `list` attribute of an input),
`LabelledBy`, `DescribedBy`, `Details`, `ErrorMessage`, `FlowTo`, `ActiveDescendant`. Each lists the elements the valid IDs
name, the tree nodes among them, and the IDs that name nothing.

## Focus

`AxNode.Focus`: `IsFocusable` (focusable by markup per the role layer, rendered, not `visibility: hidden`, not inert, not
disabled), the parsed `TabIndex`, and `SequentialIndex` (position in `AccessibilityTree.FocusOrder`, -1 when not tabbable).
`FocusOrder` is positive `tabindex` ascending (document order breaks ties), then the rest in document order.

## Diagnostics

`AccessibilityTree.Diagnostics` (and `AxNode.Diagnostics`) in tree order:

| Kind | When |
|---|---|
| `Role` | every diagnostic of the role layer (invalid role tokens, prohibited, unsupported or deprecated attributes, invalid values, broken ID references, missing required attributes) |
| `BrokenIdReference` | `aria-controls`, `aria-details`, `aria-errormessage`, `aria-flowto`, `aria-activedescendant` or `list` names an element that is not in the tree (the role layer reports IDs that name nothing) |
| `MissingRequiredContext` | the role needs an ancestor role (WAI-ARIA 1.2 5.2.3) that the final tree lacks, `aria-owns` included |
| `MissingRequiredOwnedElements` | the role needs owned descendants (5.2.4) that are not there; `combobox` and `aria-busy="true"` are exempt |
| `FocusableUnderAriaHidden` | an element that would take focus is hidden by `aria-hidden` |
| `NamelessInteractive` | an included button, link, checkbox, radio, switch, textbox, searchbox, combobox, listbox, slider, spinbutton, menu item, tab, treeitem or option with no name |
| `EmptyNameRequired` | an included node whose role requires a name has none |
| `AriaOwnsIgnored` | an `aria-owns` reference was not honoured (reason in the message) |
| `LimitExceeded` | a limit was reached |

## Rendered facts

`AccessibilityOptions.Facts` takes the `RenderedFacts` of a Chrome `DOMSnapshot.captureSnapshot` of the same document under the
same style context (`docs/rendered-facts.md`). `Build` throws `ArgumentException` for facts of another document (id and node count)
or another context. With facts the tree applies the choices Chromium makes once layout is known, each a profile entry:

| Choice | Entry |
|---|---|
| which generic containers (and empty or block-only paragraphs) are left out as uninteresting; plain inline ones have no node | `layout-generic-pruning` |
| data tables against layout tables (`LayoutTable`, `LayoutTableRow`, `LayoutTableCell` internal roles) | `layout-table` |
| a `ListMarker` node with the marker text (or plain static text for a non-list item) | `list-marker-node` |
| a `MenuListPopup` node between a drop-down select and its options | `layout-select-popup` |
| static text of drawn white space | `layout-white-space` |
| elements with no box that the cascade renders are hidden | `layout-hidden` |

The Chrome-shaped export of such a tree has the extra nodes (without `backendDOMNodeId`). Without facts none of this happens
and the tree is exactly what it is without layout. Chrome's `getFullAXTree` has no bounding box, off-screen state or scrollable
property, so the export has none either. A scroll container is kept as an exposed generic when it has more content than room
(four nodes in the corpus sample; the keyboard-focusable-scroller behaviour is not visible in the `focusable` property).

Facts describe one snapshot, so nothing carries them over: `Update(edit, restyle)` and `WithContext(context)` return a tree with
no facts, built afresh (`UpdateInfo.FullRebuildReason` says so) when the tree had them; `Update(edit, restyle, facts)` and
`WithContext(context, facts)` take facts captured from the edited document or the new context and build afresh with them, equal
to `Build` with those facts. A tree without facts updates incrementally as before.

## Updating after an edit

`tree.Update(editResult, restyleResult)` (and the overload for an `EditBatch` result) returns the tree of the edited
document. It equals `AccessibilityTree.Build` on the new document with the same options and a style context that
`styles.Restyle(editResult)` carried over, field for field and in the same node order. `tree.WithContext(context)` does the
same for another style context of the same document. `UpdateInfo` on the result says what happened.

What is carried over is the accessible name and description of each element (with the elements they read mapped to the new
snapshot through the change set); the rest of the pipeline (hidden status, `aria-owns`, roles, states, relations, focus
order, position in set, diagnostics) is a linear pass and runs again, because it is cheap and because most of it reads
neighbours. The names are the part that walks contents and references, so they are the part that is worth skipping.

An element's name and description are recomputed when any of these holds, and so are the elements that read it:

| Input | Seed |
|---|---|
| its attributes, children or text | the node is in the change set's `Changed` list; it is `Added` (no counterpart in the old snapshot) |
| its style, or its `::before`, `::after` or `::marker` style | the element is in `RestyleResult.RestyledElements` or `PseudoElementsMayDiffer` |
| hidden status of the node (display, visibility, `hidden`, `aria-hidden`, `inert`, closed `details`, `content-visibility`, template) | the hidden reasons differ from the old tree's |
| role, role origin, disabled | the role layer's answer differs from the old tree's |
| its parent, or the element that owns it through `aria-owns` | the new parent or owner is not the old one, mapped |
| a removed node it read | the node was removed; what read it (below) is recomputed |

Readers of a recomputed node, taken as a closure: its parent (name from content, and `legend`, `caption`, `figcaption`
children); the elements that name its ID in `aria-labelledby`, `aria-describedby` or `aria-owns`; for a `label`, the element
its `for` names and the elements inside it; for a child of a `figure`, the figure's other children (an `img` that fills its figure is named by the `figcaption`). The old snapshot's readers of a changed or removed node are included, mapped to
the new snapshot, so a reference that lost its target is recomputed. An ID names the first element that carries it, so an
element that gains, loses or changes an ID also recomputes the element that held the ID before and the one that holds it
now (a label's control is found through the ID in `for`).

The dependency index is the set of ID tokens of `aria-labelledby`, `aria-describedby` and `aria-owns` per document, built on
first use and kept with the tree. Everything else the closure reads comes from the document.

The tree is built afresh instead, and `UpdateInfo.Incremental` is false with the reason, when:

- the restyle recomputed every style (`FullRecompute`);
- the previous tree reached a work limit (the carried-over names could differ from a fresh run's);
- CSS counters took part in a name (a counter value depends on every earlier element);
- a context change has other media features, or a pseudo-element rule reads an interaction state (such a rule's reach is not
  in `ChangedElements`);
- the dependency walk reached its bound (eight visits per node plus 100,000, which nested `label` elements can force).

`UpdateInfo` also gives the number of element nodes whose names were recomputed and reused.

Measured on a page of 35,892 DOM nodes (32,624 tree nodes), one `aria-label` edit, steady state on a shared 32-core
host: restyle 2 ms and update 27 ms (45 MB allocated, 6 of 16,313 element names recomputed), against 58 ms and 52 MB for
a build of the new document. The rest of the update is the linear passes above and the tree's own objects.

## Updating after a form-state change

Checking a box, disabling a control or typing in a field is not an edit, so no change set reports it. `StyleContext.FormState` carries it
(`MutableDocument.GetFormStateOverrides`), and the tree reads it wherever it would read the attribute: `aria-checked` and `aria-selected`, the disabled
state of controls, fieldsets, optgroups and options (also focusability, since a disabled control is not a tab stop), the option a one-row select shows,
constraint validity (a required select, checkbox, radio group), the `value` state of text boxes, pickers and selects, `aria-valuenow` of number and range inputs, the
text an embedded control contributes to a name, and the inner editor text. `tree.WithFormState(form)` (or `WithContext` with a context that has it) returns
the tree under other state, equal to `Build` with that state; the controls whose state differs are the seeds of the name recomputation, with the `select`
an option or optgroup belongs to, and their readers follow as for an edit. The change is incremental whenever `WithContext` is.

## Differences between trees

`tree.Diff(laterTree, changeSet?)` returns a `TreeDiff`. Nodes are matched by identity: for one document (two style
contexts) by DOM node; across an edit through `ChangeSet.MapToNew`, with the document node matching the document node and,
when several text nodes merged into one, the first claiming it. `Added` lists the later tree's unmatched nodes and `Removed`
the earlier tree's, in tree order, every node of an added or removed subtree. `Changed` lists matched nodes whose properties
differ: role, name, description, ignored, hidden reasons, `focusable` and `tabbable`, each relation (the related elements' IDs,
unresolved IDs after them with a leading `?`), and each state by its attribute-style name. A property that exists in only one tree has a null
value in the other. The order of properties is fixed.

`ReadingView.Diff` is the same for reading steps; see `reading-view.md`.

## Patching after an edit

An edit that only changes attributes and text costs, in `Update` and `UpdateWithChanges`, what the edit touched, not the size of the page.
The new tree is made from the old one by carrying every node the edit did not reach over unchanged; only the touched nodes and their
ancestors (a name reads its contents, and a node reads what its ancestors hand down) are computed again, with the same code a whole build
uses. The lists of all nodes, the focus order and the findings of a patched tree are made the first time they are read, and a node of the
earlier tree is wrapped into a node of the new one the first time it is asked for, so reading a few nodes stays cheap too.
`UpdateInfo.Patched` is true and `NamesRecomputed` counts the nodes computed again. The records of `UpdateWithChanges` come from the
recomputed nodes alone (`AxChanges.Examined`). Patched and rebuilt trees are equal to `Build` on the new snapshot; `PatchedUpdateTests`
checks that over random edits and over one case for each kind of dependant (names from contents, `aria-labelledby`, `aria-describedby`,
`aria-owns`, `aria-activedescendant`, `aria-controls`, labels, positions in sets, tables and grids, hidden subtrees, focus order).

What the maps below the tree cost is carried the same way: the hidden status and the roles are kept in chunks, and a patch copies the
table of chunks and the few chunks it writes, so the copy is one reference per 1,024 nodes.

Pages with references and labels are patched too. The tree keeps an index of who refers to which ID (`aria-labelledby`, `aria-describedby`,
`aria-controls`, `aria-details`, `aria-errormessage`, `aria-flowto`, `aria-activedescendant`, `list`, a label's `for`), derived from the earlier one
by each patch. An edit reads again the nodes it touched and the nodes that read them: the parents, the elements that refer to the touched
elements' IDs before and after, a label's control, the controls in a label, and what reads those in turn. A control's labels are found through the
index and the labels around it, not by indexing every label of the page.

An edit that adds, removes or moves nodes renumbers the document, so the hidden and role maps and the slots are copied into the new numbering
(one pass over integers: the one cost that follows the size of the page) and the index of references is renumbered (cost of the references).
What is read again is the new and moved nodes, their parents, their neighbouring text (a text's name reads whether it has a neighbour) and the
readers of what went. The position in set and set size of every member of a set that gained, lost or reordered a member (list items, options, tabs,
articles of a feed), and the row and column positions (`RowIndex`, `ColIndex`, counts and spans) of the rows and cells of a table or grid that did,
are **not** worked out by the patch and **not** reported: a node's `AxStates` read them live. The first read of any of them on a node of the updated tree
works out that set or table once, as a whole build works it out (cost: the size of the set or table, about 10 to 50 ms for 50,000 list items,
nothing for the rest of the page), and every later read in that tree is a lookup. So a row added to a list of n rows costs what the row costs,
not n. A node the edit itself changed (new, or its content, role or other state changed) is reported with everything that differs, positions included.
A hidden or shown member of a set still changes every later member's position; that is a hidden-status flip, which a patch declines.
The position of a node (`AxNode.Id`) and its place in the focus order (`AxNode.Focus`) are worked out the first time they are read, from one pass
over the node slots (a count of the nodes before it), so reading a few nodes after an edit costs a pass over integers and does not wrap or visit the
rest of the page. `Nodes` and `FocusOrder` are the whole lists and cost the page the first time; the change records need none of them.

The patch is declined, and the tree is updated as described above (or built afresh), with the reason in `UpdateInfo.PatchDeclined`, when:

- the page has `aria-owns` anywhere, a shadow tree, a positive `tabindex`, rendered facts, a reached work limit, CSS counters in a name, or a base URL;
- the restyle recomputed every style, or the edit reaches more than 4,096 nodes with the nodes that read them, or what reads them cannot be followed in
  bounded work;
- the edit reaches an element the patch does not follow: `figure`, `slot`, frames, media, SVG and MathML, an element with `autofocus`, or a node
  whose role is a widget role that counts its siblings or contents (list boxes, tabs, trees, menus, tree grids, toolbars and so on);
- an attribute other than a local one changed (`class`, `style`, `title`, `href`, `alt`, `src`, `value`, `placeholder`, `id`, `for`, the ID
  references, most other `aria-*` states, `data-*`; not `role`, `tabindex`, `aria-hidden`, `hidden`, `contenteditable`, `aria-owns`,
  `aria-posinset`, `aria-setsize`);
- after the nodes are read again, the role, the ignored status, the hidden status, whether a node is in the focus order, the existence of a node, or a
  pseudo-element's content on an element that was not read again differs from before (what the rest of the tree reads from a node).

A patched tree keeps pointing at the trees it was patched from until its nodes are wrapped; after 32 patches in a row it wraps them all
(one pass over the page) so the older trees can be collected.

## Change records

`tree.UpdateWithChanges(commit, restyle)` (and the overload over `ChangesSince`) returns the updated tree with an `AxChanges`, and
`tree.ChangesTo(laterTree, changeSet?)` makes one for any two trees. A bridge to an operating system's accessibility service applies
the records one by one instead of reading the whole tree again:

| Record | Meaning |
|---|---|
| `Added`, `AddedRoots` | nodes the later tree has and the earlier one has not; the roots of those subtrees (their parent existed before) |
| `Removed`, `RemovedRoots` | the same for the earlier tree's nodes that are gone |
| `Moved` | a node that kept its identity under another parent (a move in the DOM, or another `aria-owns` owner): `Before`, `After`, `OldParent`, `NewParent` |
| `ChildLists` | a node in both trees whose children differ: the children it gained, the ones it lost, and whether the ones it kept are in another order |
| `Changed` | role, name, description, hidden, ignored, focusability, relations and every state, as in a `TreeDiff` (text of a text node is its name, a text field's value is the `value` state) |

The records are the comparison of two fresh trees of the two snapshots (`TreeDiff` over `Build`), with the structure spelled out, except that a change
of position only (`posinset`, `setsize`, `rowindex`, `rowcount`, `colindex`, `colcount`, `rowspan`, `colspan` of a node that only moved because a sibling
came or went) is left out; a bridge reads those live from `node.States` (the first read works out the node's set or table; see "Updating after an
edit"). A node that is itself in the records carries all its differing properties, positions included. The tree is the full tree, with ignored nodes, and a consumer that
exposes the pruned tree lifts the children of ignored nodes itself.
`AxChangesTests` runs random edit sequences over several pages and checks, after every commit, that the records equal those of two fresh
builds without position-only changes, that a model kept up to date from the records alone equals the fresh tree in everything but positions, and
that every node's positions read from the updated tree equal the fresh tree's. `AxChanges.Examined` is the number of tree nodes the
records were made from and `Incremental` says whether the tree was updated or built afresh (see "Updating after an edit").

## Chrome-shaped export

`AccessibilityTree.ToChromeJson()` writes `{"schema":"onehtml-ax/1","nodes":[…]}`. `nodes` is the array
`Accessibility.getFullAXTree` returns (Chrome DevTools Protocol `AXNode`), one entry per tree node in tree order:

| Field | Value |
|---|---|
| `nodeId` | the tree node's `Id` as a string |
| `ignored`, `ignoredReasons` | `ignored`; reasons as `[{"name":…,"value":{"type":"boolean","value":true}}]` when ignored |
| `role` | `{"type":"role","value":<computed role>}`; ignored nodes are `none`; `{"type":"internalRole",…}` for `RootWebArea`, `StaticText` and every node with an `InternalRole` |
| `name` | not ignored only: `{"type":"computedString","value":…,"sources":[{"type":"attribute"|"relatedElement"|"contents"|"placeholder","value":{…},"attribute"?,"attributeValue"?,"nativeSource"?}]}`; one source, the one that produced the name |
| `description` | present when not empty |
| `value` | `{"type":"string","value":…}` for text fields, selects and ranges |
| `properties` | `[{"name":…,"value":{"type":…,"value":…}}]` for a not ignored node, in this order: busy, disabled, editable, focusable, invalid, keyshortcuts, roledescription, live, atomic, relevant, autocomplete, hasPopup, level, multiselectable, orientation, multiline, readonly, required, valuemin, valuemax, valuetext, checked, expanded, modal, pressed, selected, posinset, setsize, then the relations (activedescendant, controls, describedby, details, errormessage, flowto, labelledby, owns), url. Value types: `boolean`, `booleanOrUndefined`, `tristate` (`"true"`, `"false"`, `"mixed"`), `token`, `tokenList`, `integer`, `number`, `string`, `idref`, `idrefList` (with `relatedNodes`). An ignored node lists only `hidden` when hidden |
| `parentId`, `childIds` | tree ids; an ignored node keeps its children |
| `backendDOMNodeId` | the arena index of the node in the OneHtml document (not Chrome's id); absent for the document |

`posinset` and `setsize` are exported only when the author gave them; a node named by a label, caption or legend gets a
`labelledby` property naming it; `url` is resolved against `AccessibilityOptions.BaseUrl`. Not exported: `InlineTextBox` nodes, `frameId`, `chromeRole`, `focused`, the `hiddenRoot` and `root` properties, name sources
that lost. The export is deterministic. The spellings are profile entries; the Chrome differential
(`chrome-ax-differential.md`) compares the export's content with captures, and a change that alters meaning raises the schema
version.

## Conformance

`tests/OneHtml.Accessibility.Tests/WptAccnameTests.cs` runs the pages in `testdata/wpt/accname/` statically
(web-platform-tests commit `68d964a5f292bc4b2c2eba2f21e2b916190b6ad2`): the expectations in the markup
(`data-expectedlabel`, `data-expecteddescription`, `data-expectedproperties`), an expected subtree in a script call, the JSON
of the manual pages, and, for the html-aam name pages, the markup their script builds (reproduced step by step by the test).
Known failures, each with its reason, are in `testdata/wpt/accname/expectations.tsv`.

| Directory | Pages | Pass | Fail (known) | N/A |
|---|---|---|---|---|
| `accname/` | 2 | 11 | 0 | 0 |
| `accname/name/` | 16 | 463 | 13 | 3 |
| `accname/name/shadowdom/` | 2 | 0 | 0 | 6 |
| `accname/manual/` | 159 | 152 | 7 | 0 |
| `html-aam/accname-computation-by-element/` | 17 | 518 | 6 | 0 |
| `html-aam/` (`names`, `hidden-names`, `figure-name…`) | 3 | 139 | 3 | 0 |
| `html-aam/heading/` | 1 | 14 | 0 | 0 |
| `wai-aria/` `checked`, `pressed`, `subtree` | 3 | 9 | 0 | 0 |
| `wai-aria/heading/` | 2 | 8 | 0 | 6 |
| total | 205 | 1,314 | 29 | 15 |

Not applicable: shadow DOM is built by script (`shadowdom/`, 6), `comp_name_from_content_alt_counter_invalidation.html`
changes style by script (3), and `wai-aria/heading/invalid-nesting.tentative.html` marks its expectations ambiguous (6).
Known failures (29): the tentative `::marker` text in names (8), the tentative naming of dialog and article from a heading
(5), the tentative cell and header pages that name them only from author attributes (4), the tentative page that does not
name a figure from its figcaption (3), a menu inside a label on five manual pages (5), two legacy manual pages that expect
the label's title between its generated content (2), and the image-map area page, whose setup leaves an `alt` in place for
its title and empty cases (2). The reasons are in the expectations file.
