# WPT Shadow DOM and CSS Shadow: inventory

Every test in web-platform-tests `shadow-dom/` (all subdirectories) and `css/css-shadow/` at commit `ffc4686d117de150daf1287809302e3edea82dc6`, with what it exercises and how OneHtml measures it. At this commit the CSS Scoping tests live in `css/css-shadow/`; there is no `css/css-scoping/` directory. `@scope` tests are in `css/css-cascade/` and are not part of this inventory. The files are vendored unchanged under `testdata/wpt/shadow/` (WPT-relative paths) by `tools/wpt/fetch_shadow.py`; `testdata/wpt/shadow/inventory.tsv` is the machine-readable form of the tables below and `tools/wpt/inventory.py` regenerates both. WPT is BSD-3-Clause licensed (`testdata/wpt/LICENSE.md`).

The area and class come from text rules over each file, so a row can be wrong; a unit that translates a file corrects its row in `OVERRIDES` in the script.

## Classes

- **runnable**: a page with no script of its own (declarative shadow DOM, a script-free reftest, a script-free crash test). `tests/OneHtml.Tests/Wpt/ShadowSuiteTests.cs` loads it; reftests compare the flat-tree styles of the page and its reference once the Shadow DOM API exists.
- **translate**: a testharness test, a crash test or a script-built reftest whose behaviour OneHtml builds in C#. Its assertions become C# tests in the owning feature area (lists below). MutationObserver, custom elements, events, focus, `ElementInternals` and imperative `attachShadow`/`assign` are DOM features, not script-only.
- **script**: checks JavaScript-language behaviour itself. Counted, not run, each with its reason.

Totals: **588 tests** — 41 runnable, 541 translate, 6 script. Support files (references, resources, scripts, stylesheets): 62.

## Counts per directory

| Directory | Tests | Runnable | Translate | Script | Support files |
|---|---:|---:|---:|---:|---:|
| `css/css-shadow` | 207 | 37 | 169 | 1 | 23 |
| `shadow-dom (top level)` | 101 | 3 | 98 | 0 | 15 |
| `shadow-dom/crashtests` | 25 | 1 | 24 | 0 | 0 |
| `shadow-dom/declarative` | 57 | 0 | 56 | 1 | 6 |
| `shadow-dom/focus` | 40 | 0 | 40 | 0 | 1 |
| `shadow-dom/focus-navigation` | 79 | 0 | 79 | 0 | 2 |
| `shadow-dom/leaktests` | 4 | 0 | 0 | 4 | 0 |
| `shadow-dom/reference` | 0 | 0 | 0 | 0 | 1 |
| `shadow-dom/reference-target` | 16 | 0 | 16 | 0 | 2 |
| `shadow-dom/resources` | 0 | 0 | 0 | 0 | 4 |
| `shadow-dom/untriaged` | 59 | 0 | 59 | 0 | 8 |
| **Total** | 588 | 41 | 541 | 6 | 62 |

## Translation lists by feature area

Each later unit translates the testharness files listed for its area (full per-file lists in the tables at the end).

| Area | Tests | Class counts | Owner |
|---|---:|---|---|
| DOM model and slots | 33 | translate 33 | model and slots unit |
| Live mutation (attachShadow, assign, insert/remove, slotchange) | 30 | runnable 2, translate 28 | mutable layer unit |
| Events: dispatch, composed path, retargeting, slotchange | 22 | translate 22 | events unit |
| MutationObserver across shadow trees | 1 | translate 1 | mutable layer / events unit |
| Custom elements (registry, upgrade, reactions, :defined, ElementInternals) | 30 | translate 30 | custom elements unit |
| Focus, delegatesFocus and sequential focus navigation | 58 | translate 58 | events and focus unit |
| Selectors and cascade (:host, ::slotted, ::part, scoping, adopted sheets) | 211 | runnable 39, translate 172 | scoped cascade unit |
| Accessibility tree and ID references | 27 | translate 27 | accessibility unit |
| Serialization and cloning (getHTML, innerHTML, cloneNode) | 13 | translate 13 | model unit (serialization) |
| Declarative shadow DOM parsing | 14 | translate 14 | model unit (parsing) |
| Layout, hit testing and rendering (onerender) | 143 | translate 143 | onerender; OneHtml's part is the style and tree build |
| JavaScript-language behaviour | 6 | script 6 | later script runtime |

## Tests marked script, with reasons

- `css/css-shadow/idlharness.html`: IDL interface shape (prototype chains, attribute descriptors, constructors) of the CSS Shadow interfaces
- `shadow-dom/declarative/tentative/shadowrootadoptedstylesheets/shadowrootadoptedstylesheets-idl-feature-detection.html`: feature detection through IDL attribute presence on the JavaScript object
- `shadow-dom/leaktests/get-elements.html`: garbage collection: asserts a detached tree is collected (WeakRef/gc), which needs a JavaScript heap
- `shadow-dom/leaktests/html-collection.html`: garbage collection: asserts a detached tree is collected (WeakRef/gc), which needs a JavaScript heap
- `shadow-dom/leaktests/selection.html`: garbage collection: asserts a detached tree is collected (WeakRef/gc), which needs a JavaScript heap
- `shadow-dom/leaktests/window-frames.html`: garbage collection: asserts a detached tree is collected (WeakRef/gc), which needs a JavaScript heap

## Translation lists, per area

The files each feature unit translates, in path order. Files of class `runnable` are run by the runner and need no translation; they are marked (run).

### DOM model and slots (33)

- `shadow-dom/Document-prototype-currentScript.html`
- `shadow-dom/Element-interface-shadowRoot-attribute.html`
- `shadow-dom/HTMLSlotElement-interface.html`
- `shadow-dom/ShadowRoot-interface.html`
- `shadow-dom/Slottable-mixin.html`
- `shadow-dom/crashtests/slot-dir-auto-unbound.html`
- `shadow-dom/form-control-form-attribute.html`
- `shadow-dom/historical.html`
- `shadow-dom/host-with-namespace.xhtml`
- `shadow-dom/input-element-list.html`
- `shadow-dom/input-type-radio.html`
- `shadow-dom/shadow-root-clonable.html`
- `shadow-dom/slot-reconciliation-at-node-removal.html`
- `shadow-dom/slots-fallback-in-document.html`
- `shadow-dom/slots-fallback.html`
- `shadow-dom/slots-outside-shadow-dom.html`
- `shadow-dom/slots.html`
- `shadow-dom/untriaged/elements-and-dom-objects/extensions-to-element-interface/attributes/test-006.html`
- `shadow-dom/untriaged/elements-and-dom-objects/extensions-to-element-interface/methods/test-001.html`
- `shadow-dom/untriaged/elements-and-dom-objects/shadowroot-object/shadowroot-attributes/test-009.html`
- `shadow-dom/untriaged/elements-and-dom-objects/shadowroot-object/shadowroot-attributes/test-010.html`
- `shadow-dom/untriaged/elements-and-dom-objects/shadowroot-object/shadowroot-attributes/test-011.html`
- `shadow-dom/untriaged/elements-and-dom-objects/shadowroot-object/shadowroot-attributes/test-012.html`
- `shadow-dom/untriaged/elements-and-dom-objects/shadowroot-object/shadowroot-attributes/test-013.html`
- `shadow-dom/untriaged/elements-and-dom-objects/shadowroot-object/shadowroot-methods/test-001.html`
- `shadow-dom/untriaged/elements-and-dom-objects/shadowroot-object/shadowroot-methods/test-010.html`
- `shadow-dom/untriaged/html-elements-in-shadow-trees/html-forms/test-003.html`
- `shadow-dom/untriaged/html-elements-in-shadow-trees/inert-html-elements/test-001.html`
- `shadow-dom/untriaged/html-elements-in-shadow-trees/inert-html-elements/test-002.html`
- `shadow-dom/untriaged/shadow-trees/upper-boundary-encapsulation/ownerdocument-001.html`
- `shadow-dom/untriaged/shadow-trees/upper-boundary-encapsulation/ownerdocument-002.html`
- `shadow-dom/untriaged/shadow-trees/upper-boundary-encapsulation/shadow-root-001.html`
- `shadow-dom/untriaged/user-interaction/editing/inheritance-of-content-editable-001.html`

### Live mutation (attachShadow, assign, insert/remove, slotchange) (30)

- `shadow-dom/Element-interface-attachShadow.html`
- `shadow-dom/Range-prototype-insertNode.html`
- `shadow-dom/assign-slottables-after-removing-shadow-tree-from-document.html`
- `shadow-dom/attach-shadow-non-html-namespace.html`
- `shadow-dom/attachShadow-with-ShadowRoot.html`
- `shadow-dom/build-deep-detached-shadow-then-append-text.html`
- `shadow-dom/crashtests/cross-shadow-slot-assign.html`
- `shadow-dom/crashtests/editing-shadow-overflow-scroll-crash.html`
- `shadow-dom/crashtests/highlight-api-orphan-node-crash.html`
- `shadow-dom/crashtests/highlight-api-remove-node-crash.html`
- `shadow-dom/crashtests/imperative-slot-api-crash.html`
- `shadow-dom/crashtests/list-item-delete-crash.html`
- `shadow-dom/crashtests/manual-assignment-beforeattrmodified.html`
- `shadow-dom/crashtests/move-to-new-tree-1343016.html`
- `shadow-dom/crashtests/slot-dir-attribute-crash.html`
- `shadow-dom/crashtests/slots-in-v0-crash.html`
- `shadow-dom/crashtests/slots-nested-in-document-tree-crash.html` (run)
- `shadow-dom/getElementById-dynamic-001.html`
- `shadow-dom/getElementById-dynamic-002.html`
- `shadow-dom/imperative-slot-api-crash.html`
- `shadow-dom/imperative-slot-api-disconnected.html`
- `shadow-dom/imperative-slot-api.html`
- `shadow-dom/imperative-slot-assign-not-slotable-crash.html`
- `shadow-dom/inserting-fragment-under-shadow-host.html`
- `shadow-dom/slot-dir-attach-child-crash.html`
- `shadow-dom/slot-dir-attach-child-details-crash.html`
- `shadow-dom/slot-dir-attach-child-meter-crash.html`
- `shadow-dom/slot-dir-attach-child-progress-crash.html`
- `shadow-dom/slot-dir-attach-child-textarea-crash.html`
- `shadow-dom/user-agent-shadow-root-crash.html` (run)

### Events: dispatch, composed path, retargeting, slotchange (22)

- `shadow-dom/Extensions-to-Event-Interface.html`
- `shadow-dom/capturing-and-bubbling-event-listeners-across-shadow-trees.html`
- `shadow-dom/dragenter-related-target.html`
- `shadow-dom/dragleave-related-target.html`
- `shadow-dom/event-composed-path-after-dom-mutation.html`
- `shadow-dom/event-composed-path-with-related-target.html`
- `shadow-dom/event-composed-path.html`
- `shadow-dom/event-composed.html`
- `shadow-dom/event-dispatch-order.tentative.html`
- `shadow-dom/event-inside-shadow-tree.html`
- `shadow-dom/event-post-dispatch-listenerless.html`
- `shadow-dom/event-post-dispatch-no-listeners.html`
- `shadow-dom/event-post-dispatch.html`
- `shadow-dom/event-with-related-target.html`
- `shadow-dom/imperative-slot-api-slotchange.html`
- `shadow-dom/slotchange.html`
- `shadow-dom/touch-event-retargeting-leak.html`
- `shadow-dom/untriaged/events/event-dispatch/test-002.html`
- `shadow-dom/untriaged/events/event-dispatch/test-003.html`
- `shadow-dom/untriaged/events/event-retargeting/test-001.html`
- `shadow-dom/untriaged/events/event-retargeting/test-003.html`
- `shadow-dom/untriaged/events/test-001.html`

### MutationObserver across shadow trees (1)

- `shadow-dom/slotchange-event.html`

### Custom elements (registry, upgrade, reactions, :defined, ElementInternals) (30)

- `css/css-shadow/part/all-hosts.html`
- `css/css-shadow/part/chaining-invalid-selector.html`
- `css/css-shadow/part/complex-matching.html`
- `css/css-shadow/part/complex-non-matching.html`
- `css/css-shadow/part/different-host.html`
- `css/css-shadow/part/double-forward.html`
- `css/css-shadow/part/host-stylesheet.html`
- `css/css-shadow/part/inner-host.html`
- `css/css-shadow/part/interaction-with-pseudo-elements.html`
- `css/css-shadow/part/invalidation-change-exportparts-forward.html`
- `css/css-shadow/part/invalidation-change-part-name-forward.html`
- `css/css-shadow/part/invalidation-change-part-name-idl-domtokenlist.html`
- `css/css-shadow/part/invalidation-change-part-name-idl-setter.html`
- `css/css-shadow/part/invalidation-change-part-name.html`
- `css/css-shadow/part/invalidation-complex-selector-forward.html`
- `css/css-shadow/part/invalidation-complex-selector.html`
- `css/css-shadow/part/multiple-parts.html`
- `css/css-shadow/part/part-mutation-pseudo.html`
- `css/css-shadow/part/precedence-part-vs-part.html`
- `css/css-shadow/part/pseudo-classes-after-part.html`
- `css/css-shadow/part/simple-forward-shorthand.html`
- `css/css-shadow/part/simple-forward.html`
- `css/css-shadow/part/simple-important-important.html`
- `css/css-shadow/part/simple-important-inline.html`
- `css/css-shadow/part/simple-important.html`
- `css/css-shadow/part/simple-inline.html`
- `css/css-shadow/part/simple.html`
- `shadow-dom/Element-interface-attachShadow-custom-element.html`
- `shadow-dom/reference-target/tentative/gethtml-serialization.html`
- `shadow-dom/slotchange-customelements.html`

### Focus, delegatesFocus and sequential focus navigation (58)

- `shadow-dom/accesskey.tentative.html`
- `shadow-dom/crashtests/css-focus-recalc.html`
- `shadow-dom/focus-navigation/focus-navigation-slot-fallback-default-tabindex.html`
- `shadow-dom/focus-navigation/focus-navigation-slot-fallback.html`
- `shadow-dom/focus-navigation/focus-navigation-slot-nested-2levels.html`
- `shadow-dom/focus-navigation/focus-navigation-slot-nested-delegatesFocus.html`
- `shadow-dom/focus-navigation/focus-navigation-slot-nested-fallback.html`
- `shadow-dom/focus-navigation/focus-navigation-slot-nested.html`
- `shadow-dom/focus-navigation/focus-navigation-slot-shadow-in-fallback.html`
- `shadow-dom/focus-navigation/focus-navigation-slot-shadow-in-slot.html`
- `shadow-dom/focus-navigation/focus-navigation-slot-with-tabindex.html`
- `shadow-dom/focus-navigation/focus-navigation-slots-in-slot.html`
- `shadow-dom/focus-navigation/focus-navigation-slots.html`
- `shadow-dom/focus-navigation/focus-navigation-web-component-radio.html`
- `shadow-dom/focus-navigation/focus-navigation-with-delegatesFocus.html`
- `shadow-dom/focus-navigation/focus-navigation.html`
- `shadow-dom/focus-navigation/focus-negative-tabindex-at-end-of-shadow-tree.html`
- `shadow-dom/focus-navigation/focus-nested-slots.html`
- `shadow-dom/focus-navigation/focus-reverse-unassignable-slot.html`
- `shadow-dom/focus-navigation/focus-reverse-unassigned-slot.html`
- `shadow-dom/focus-navigation/focus-unassignable-slot.html`
- `shadow-dom/focus-navigation/focus-with-negative-index.html`
- `shadow-dom/focus-within-shadow.html`
- `shadow-dom/focus/DocumentOrShadowRoot-activeElement.html`
- `shadow-dom/focus/ShadowRoot-delegatesFocus.html`
- `shadow-dom/focus/blur-on-shadow-host-delegatesFocus.html`
- `shadow-dom/focus/click-focus-delegatesFocus-click.html`
- `shadow-dom/focus/click-focus-delegatesFocus-tabindex-varies.html`
- `shadow-dom/focus/click-focus-delegatesFocus-tabindex-zero.html`
- `shadow-dom/focus/delegatesFocus-tabindex-change.html`
- `shadow-dom/focus/focus-autofocus.html`
- `shadow-dom/focus/focus-method-delegatesFocus.html`
- `shadow-dom/focus/focus-method-with-delegatesFocus.html`
- `shadow-dom/focus/focus-preserved-on-slot-reorder.html`
- `shadow-dom/focus/focus-tabindex-order-shadow-negative-delegatesFocus.html`
- `shadow-dom/focus/focus-tabindex-order-shadow-negative.html`
- `shadow-dom/focus/focus-tabindex-order-shadow-slot-one.html`
- `shadow-dom/focus/focus-tabindex-order-shadow-varying-delegatesFocus.html`
- `shadow-dom/focus/focus-tabindex-order-shadow-varying-tabindex-2.html`
- `shadow-dom/focus/focus-tabindex-order-shadow-varying-tabindex-3.html`
- `shadow-dom/focus/focus-tabindex-order-shadow-varying-tabindex.html`
- `shadow-dom/focus/focus-tabindex-order-shadow-zero-delegatesFocus.html`
- `shadow-dom/focus/focus-tabindex-order-shadow-zero-host-negative.html`
- `shadow-dom/focus/focus-tabindex-order-shadow-zero-host-not-set-scrollable.html`
- `shadow-dom/focus/focus-tabindex-order-shadow-zero-host-not-set.html`
- `shadow-dom/focus/focus-tabindex-order-shadow-zero-host-one.html`
- `shadow-dom/focus/focus-tabindex-order-shadow-zero-host-scrollable.html`
- `shadow-dom/focus/focus-tabindex-order-shadow-zero.html`
- `shadow-dom/untriaged/elements-and-dom-objects/shadowroot-object/shadowroot-attributes/activeElement-confirm-return-null.html`
- `shadow-dom/untriaged/elements-and-dom-objects/shadowroot-object/shadowroot-attributes/test-007.html`
- `shadow-dom/untriaged/events/retargeting-focus-events/test-001.html`
- `shadow-dom/untriaged/events/retargeting-focus-events/test-002.html`
- `shadow-dom/untriaged/events/retargeting-focus-events/test-003.html`
- `shadow-dom/untriaged/events/retargeting-relatedtarget/test-001.html`
- `shadow-dom/untriaged/events/retargeting-relatedtarget/test-002.html`
- `shadow-dom/untriaged/events/retargeting-relatedtarget/test-003.html`
- `shadow-dom/untriaged/user-interaction/active-element/test-001.html`
- `shadow-dom/untriaged/user-interaction/active-element/test-002.html`

### Selectors and cascade (:host, ::slotted, ::part, scoping, adopted sheets) (211)

- `css/css-shadow/css-scoping-shadow-assigned-node-with-before-after.html`
- `css/css-shadow/css-scoping-shadow-assigned-node-with-rules.html`
- `css/css-shadow/css-scoping-shadow-dynamic-remove-style-detached.html`
- `css/css-shadow/css-scoping-shadow-host-functional-rule.html`
- `css/css-shadow/css-scoping-shadow-host-namespace.html`
- `css/css-shadow/css-scoping-shadow-host-rule.html`
- `css/css-shadow/css-scoping-shadow-host-with-before-after.html`
- `css/css-shadow/css-scoping-shadow-invisible-slot.html`
- `css/css-shadow/css-scoping-shadow-nested-slot-display-override.html`
- `css/css-shadow/css-scoping-shadow-root-hides-children.html`
- `css/css-shadow/css-scoping-shadow-slot-display-override.html`
- `css/css-shadow/css-scoping-shadow-slot-fallback.html`
- `css/css-shadow/css-scoping-shadow-slot-style.html`
- `css/css-shadow/css-scoping-shadow-slot.html`
- `css/css-shadow/css-scoping-shadow-slotted-nested.html`
- `css/css-shadow/css-scoping-shadow-slotted-rule.html`
- `css/css-shadow/css-scoping-shadow-with-outside-rules.html`
- `css/css-shadow/css-scoping-shadow-with-rules-no-style-leak.html`
- `css/css-shadow/css-scoping-shadow-with-rules.html`
- `css/css-shadow/has-slotted-001.html` (run)
- `css/css-shadow/has-slotted-002.html` (run)
- `css/css-shadow/has-slotted-003.html` (run)
- `css/css-shadow/has-slotted-changing-001.html`
- `css/css-shadow/has-slotted-changing-002.html`
- `css/css-shadow/has-slotted-flattened-001.html` (run)
- `css/css-shadow/has-slotted-flattened-002.html` (run)
- `css/css-shadow/has-slotted-flattened-003.html` (run)
- `css/css-shadow/has-slotted-flattened-004.html` (run)
- `css/css-shadow/has-slotted-functional-001.tentative.html` (run)
- `css/css-shadow/has-slotted-functional-002.tentative.html` (run)
- `css/css-shadow/has-slotted-functional-003.tentative.html` (run)
- `css/css-shadow/has-slotted-functional-004.tentative.html` (run)
- `css/css-shadow/has-slotted-functional-005.tentative.html` (run)
- `css/css-shadow/has-slotted-functional-006.tentative.html` (run)
- `css/css-shadow/has-slotted-functional-007.tentative.html` (run)
- `css/css-shadow/has-slotted-functional-changing-001.tentative.html`
- `css/css-shadow/has-slotted-functional-changing-002.tentative.html`
- `css/css-shadow/has-slotted-functional-changing-003.tentative.html`
- `css/css-shadow/has-slotted-functional-changing-004.tentative.html`
- `css/css-shadow/has-slotted-functional-flattened-001.tentative.html` (run)
- `css/css-shadow/has-slotted-functional-flattened-002.tentative.html` (run)
- `css/css-shadow/has-slotted-functional-flattened-003.tentative.html` (run)
- `css/css-shadow/has-slotted-functional-flattened-004.tentative.html` (run)
- `css/css-shadow/has-slotted-functional-flattened-005.tentative.html` (run)
- `css/css-shadow/has-slotted-functional-flattened-006.tentative.html` (run)
- `css/css-shadow/has-slotted-manual-assignment.html`
- `css/css-shadow/has-slotted-query-selector.html`
- `css/css-shadow/host-context-parsing.html`
- `css/css-shadow/host-context-specificity-001.html`
- `css/css-shadow/host-context-specificity-002.html`
- `css/css-shadow/host-context-specificity-003.html`
- `css/css-shadow/host-defined.html`
- `css/css-shadow/host-descendant-001.html`
- `css/css-shadow/host-descendant-002.html`
- `css/css-shadow/host-descendant-003.html`
- `css/css-shadow/host-descendant-invalidation.html`
- `css/css-shadow/host-dom-001.html`
- `css/css-shadow/host-functional-descendant-invalidation.html`
- `css/css-shadow/host-has-001.tentative.html` (run)
- `css/css-shadow/host-has-002.tentative.html` (run)
- `css/css-shadow/host-has-003.tentative.html` (run)
- `css/css-shadow/host-has-internal-001.html` (run)
- `css/css-shadow/host-has-internal-002.html` (run)
- `css/css-shadow/host-has-internal-003.html` (run)
- `css/css-shadow/host-has-internal-004.html` (run)
- `css/css-shadow/host-in-document-descendant.html` (run)
- `css/css-shadow/host-in-host-context-selector.html`
- `css/css-shadow/host-in-host-selector.html`
- `css/css-shadow/host-is-001.html`
- `css/css-shadow/host-is-002.html`
- `css/css-shadow/host-is-003.html`
- `css/css-shadow/host-is-004.html`
- `css/css-shadow/host-is-005.html`
- `css/css-shadow/host-is-006.html` (run)
- `css/css-shadow/host-is-featureless.html`
- `css/css-shadow/host-multiple-001.html`
- `css/css-shadow/host-multiple-002.html`
- `css/css-shadow/host-multiple-003.html`
- `css/css-shadow/host-multiple-004.html`
- `css/css-shadow/host-multiple-005.html`
- `css/css-shadow/host-nested-001.html`
- `css/css-shadow/host-not-001.html`
- `css/css-shadow/host-parsing.html`
- `css/css-shadow/host-slotted-001.html`
- `css/css-shadow/host-specificity-002.html`
- `css/css-shadow/host-specificity-003.html`
- `css/css-shadow/host-specificity.html`
- `css/css-shadow/host-with-default-namespace-001.html`
- `css/css-shadow/hover-invalidates-slotted-descendant.html`
- `css/css-shadow/keyframes-001.html`
- `css/css-shadow/keyframes-002.html`
- `css/css-shadow/keyframes-003.html`
- `css/css-shadow/keyframes-004.html`
- `css/css-shadow/keyframes-005.html`
- `css/css-shadow/keyframes-006.html`
- `css/css-shadow/part/animation-part.html`
- `css/css-shadow/part/both-part-and-exportparts.html`
- `css/css-shadow/part/exportparts-different-scope.html`
- `css/css-shadow/part/exportparts-layered.html` (run)
- `css/css-shadow/part/exportparts-multiple.html`
- `css/css-shadow/part/grouping-with-checked.html`
- `css/css-shadow/part/grouping-with-disabled.html`
- `css/css-shadow/part/host-part-001.html`
- `css/css-shadow/part/host-part-002.html`
- `css/css-shadow/part/host-part-003.html`
- `css/css-shadow/part/host-part-nesting.html`
- `css/css-shadow/part/interaction-with-nested-pseudo-class.html`
- `css/css-shadow/part/interaction-with-placeholder.html`
- `css/css-shadow/part/invalidation-part-pseudo.html`
- `css/css-shadow/part/multiple-scopes.html`
- `css/css-shadow/part/part-after-combinator-invalidation.html`
- `css/css-shadow/part/part-name-idl.html`
- `css/css-shadow/part/part-nested-pseudo.html`
- `css/css-shadow/part/serialization.html`
- `css/css-shadow/part/style-sharing.html`
- `css/css-shadow/reslot-text-inheritance.html`
- `css/css-shadow/same-rules-bug-2044746-crash.html` (run)
- `css/css-shadow/same-rules-bug-2044746.html` (run)
- `css/css-shadow/scope-pseudo-in-shadow.html`
- `css/css-shadow/scoped-reference-animation-001.html` (run)
- `css/css-shadow/scoped-reference-animation-002.html`
- `css/css-shadow/shadow-assign-dynamic-001.html`
- `css/css-shadow/shadow-at-import.html`
- `css/css-shadow/shadow-cascade-order-001.html`
- `css/css-shadow/shadow-directionality-001.tentative.html`
- `css/css-shadow/shadow-directionality-002.tentative.html`
- `css/css-shadow/shadow-disabled-sheet-001.html`
- `css/css-shadow/shadow-fallback-dynamic-001.html`
- `css/css-shadow/shadow-fallback-dynamic-002.html`
- `css/css-shadow/shadow-fallback-dynamic-003.html`
- `css/css-shadow/shadow-fallback-dynamic-004.html`
- `css/css-shadow/shadow-fallback-dynamic-005.html`
- `css/css-shadow/shadow-host-removal-invalidation.html`
- `css/css-shadow/shadow-host-with-before-after.html`
- `css/css-shadow/shadow-link-rel-stylesheet-no-style-leak.html`
- `css/css-shadow/shadow-link-rel-stylesheet.html`
- `css/css-shadow/shadow-multiple-links.html`
- `css/css-shadow/shadow-reassign-dynamic-001.html`
- `css/css-shadow/shadow-reassign-dynamic-002.html`
- `css/css-shadow/shadow-reassign-dynamic-003.html`
- `css/css-shadow/shadow-reassign-dynamic-004.html`
- `css/css-shadow/shadow-reassign-dynamic-006.html`
- `css/css-shadow/shadow-root-insert-into-document.html`
- `css/css-shadow/shadow-shared-style-cache-001.html`
- `css/css-shadow/slot-non-html-display-value.html`
- `css/css-shadow/slotted-details-content.html`
- `css/css-shadow/slotted-file-selector-button.html`
- `css/css-shadow/slotted-has-001.html` (run)
- `css/css-shadow/slotted-has-002.html` (run)
- `css/css-shadow/slotted-has-003.html` (run)
- `css/css-shadow/slotted-has-004.html` (run)
- `css/css-shadow/slotted-invalidation.html`
- `css/css-shadow/slotted-link.html`
- `css/css-shadow/slotted-matches.html`
- `css/css-shadow/slotted-nested.html`
- `css/css-shadow/slotted-parsing.html`
- `css/css-shadow/slotted-placeholder.html`
- `css/css-shadow/slotted-slot.html`
- `css/css-shadow/slotted-specificity-002.html`
- `css/css-shadow/slotted-specificity.html`
- `css/css-shadow/slotted-text-with-flex.html`
- `css/css-shadow/slotted-user-agent-part-invalidation.html`
- `css/css-shadow/slotted-with-pseudo-element.html`
- `css/css-shadow/stylesheet-title-001.html`
- `css/css-shadow/stylesheet-title-002.html`
- `css/css-shadow/whitespace-crash-001.html`
- `shadow-dom/crashtests/modify-style-element-in-disconnected-shadow-crash.html`
- `shadow-dom/crashtests/scrollbar-pseudo-attach-shadow-crash.html`
- `shadow-dom/declarative/tentative/shadowrootadoptedstylesheets/shadowrootadoptedstylesheets-async-fetch-disconnect-iframe.html`
- `shadow-dom/declarative/tentative/shadowrootadoptedstylesheets/shadowrootadoptedstylesheets-async-fetch-disconnect.html`
- `shadow-dom/declarative/tentative/shadowrootadoptedstylesheets/shadowrootadoptedstylesheets-async-fetch-duplicate-bare-specifier.html`
- `shadow-dom/declarative/tentative/shadowrootadoptedstylesheets/shadowrootadoptedstylesheets-async-fetch-duplicate-importmap.html`
- `shadow-dom/declarative/tentative/shadowrootadoptedstylesheets/shadowrootadoptedstylesheets-async-fetch-duplicate.html`
- `shadow-dom/declarative/tentative/shadowrootadoptedstylesheets/shadowrootadoptedstylesheets-async-fetch-failure.html`
- `shadow-dom/declarative/tentative/shadowrootadoptedstylesheets/shadowrootadoptedstylesheets-async-fetch-mutation-clear.html`
- `shadow-dom/declarative/tentative/shadowrootadoptedstylesheets/shadowrootadoptedstylesheets-async-fetch-mutation-insertrule.html`
- `shadow-dom/declarative/tentative/shadowrootadoptedstylesheets/shadowrootadoptedstylesheets-async-fetch-mutation-reinsert-same.html`
- `shadow-dom/declarative/tentative/shadowrootadoptedstylesheets/shadowrootadoptedstylesheets-async-fetch-mutation-reinsert-swap.html`
- `shadow-dom/declarative/tentative/shadowrootadoptedstylesheets/shadowrootadoptedstylesheets-async-fetch-mutation-remove-middle.html`
- `shadow-dom/declarative/tentative/shadowrootadoptedstylesheets/shadowrootadoptedstylesheets-async-fetch-mutation-replacesync.html`
- `shadow-dom/declarative/tentative/shadowrootadoptedstylesheets/shadowrootadoptedstylesheets-async-fetch-ordering.html`
- `shadow-dom/declarative/tentative/shadowrootadoptedstylesheets/shadowrootadoptedstylesheets-async-fetch-shared.html`
- `shadow-dom/declarative/tentative/shadowrootadoptedstylesheets/shadowrootadoptedstylesheets-async-fetch.html`
- `shadow-dom/declarative/tentative/shadowrootadoptedstylesheets/shadowrootadoptedstylesheets-basic.html`
- `shadow-dom/declarative/tentative/shadowrootadoptedstylesheets/shadowrootadoptedstylesheets-document-parse-crash.html`
- `shadow-dom/declarative/tentative/shadowrootadoptedstylesheets/shadowrootadoptedstylesheets-fetched-module.html`
- `shadow-dom/declarative/tentative/shadowrootadoptedstylesheets/shadowrootadoptedstylesheets-idl-absent-and-empty.html`
- `shadow-dom/declarative/tentative/shadowrootadoptedstylesheets/shadowrootadoptedstylesheets-idl-reflection.html`
- `shadow-dom/declarative/tentative/shadowrootadoptedstylesheets/shadowrootadoptedstylesheets-invalid-specifier.html`
- `shadow-dom/declarative/tentative/shadowrootadoptedstylesheets/shadowrootadoptedstylesheets-modulepreload-async.html`
- `shadow-dom/declarative/tentative/shadowrootadoptedstylesheets/shadowrootadoptedstylesheets-modulepreload-basic.html`
- `shadow-dom/declarative/tentative/shadowrootadoptedstylesheets/shadowrootadoptedstylesheets-modulepreload-failure.html`
- `shadow-dom/declarative/tentative/shadowrootadoptedstylesheets/shadowrootadoptedstylesheets-modulepreload-identity.html`
- `shadow-dom/declarative/tentative/shadowrootadoptedstylesheets/shadowrootadoptedstylesheets-modulepreload-nested.html`
- `shadow-dom/declarative/tentative/shadowrootadoptedstylesheets/shadowrootadoptedstylesheets-modulepreload-ordering.html`
- `shadow-dom/declarative/tentative/shadowrootadoptedstylesheets/shadowrootadoptedstylesheets-modulepreload-shared.html`
- `shadow-dom/declarative/tentative/shadowrootadoptedstylesheets/shadowrootadoptedstylesheets-multiple.html`
- `shadow-dom/declarative/tentative/shadowrootadoptedstylesheets/shadowrootadoptedstylesheets-nested-async.html`
- `shadow-dom/declarative/tentative/shadowrootadoptedstylesheets/shadowrootadoptedstylesheets-nested-sync.html`
- `shadow-dom/declarative/tentative/shadowrootadoptedstylesheets/shadowrootadoptedstylesheets-placeholder-identity.html`
- `shadow-dom/declarative/tentative/shadowrootadoptedstylesheets/shadowrootadoptedstylesheets-same-document.html`
- `shadow-dom/directionality-003-crash.html` (run)
- `shadow-dom/event-inside-slotted-node.html`
- `shadow-dom/event-on-pseudo-element-crash.html` (run)
- `shadow-dom/focus/focus-pseudo-matches-on-shadow-host.html`
- `shadow-dom/focus/focus-selector-delegatesFocus.html`
- `shadow-dom/invalidate-shadow-dom-crash.html`
- `shadow-dom/restyle-on-disconnected-child-after-attach-crash.html`
- `shadow-dom/shadow-host-child-restyle-crash.html`
- `shadow-dom/untriaged/shadow-trees/upper-boundary-encapsulation/selectors-api-001.html`
- `shadow-dom/untriaged/shadow-trees/upper-boundary-encapsulation/selectors-api-002.html`

### Accessibility tree and ID references (27)

- `shadow-dom/reference-target/tentative/aria-labelledby.html`
- `shadow-dom/reference-target/tentative/commandfor.html`
- `shadow-dom/reference-target/tentative/dom-mutation.html`
- `shadow-dom/reference-target/tentative/event-path.html`
- `shadow-dom/reference-target/tentative/form.html`
- `shadow-dom/reference-target/tentative/interestfor.tentative.html`
- `shadow-dom/reference-target/tentative/label-descendant.html`
- `shadow-dom/reference-target/tentative/label-for.html`
- `shadow-dom/reference-target/tentative/label-lifetime.html`
- `shadow-dom/reference-target/tentative/popovertarget.html`
- `shadow-dom/reference-target/tentative/property-reflection-idl-setters.html`
- `shadow-dom/reference-target/tentative/property-reflection-imperative-setup.html`
- `shadow-dom/reference-target/tentative/property-reflection.html`
- `shadow-dom/reference-target/tentative/reference-target-basics.html`
- `shadow-dom/reference-target/tentative/shadowrootreferencetarget-idl-reflection.html`
- `shadow-dom/untriaged/html-elements-in-shadow-trees/html-forms/test-001.html`
- `shadow-dom/untriaged/html-elements-in-shadow-trees/html-forms/test-002.html`
- `shadow-dom/untriaged/shadow-trees/upper-boundary-encapsulation/dom-tree-accessors-001.html`
- `shadow-dom/untriaged/shadow-trees/upper-boundary-encapsulation/dom-tree-accessors-002.html`
- `shadow-dom/untriaged/shadow-trees/upper-boundary-encapsulation/test-005.html`
- `shadow-dom/untriaged/shadow-trees/upper-boundary-encapsulation/test-007.html`
- `shadow-dom/untriaged/shadow-trees/upper-boundary-encapsulation/test-009.html`
- `shadow-dom/untriaged/shadow-trees/upper-boundary-encapsulation/test-011.html`
- `shadow-dom/untriaged/shadow-trees/upper-boundary-encapsulation/window-named-properties-001.html`
- `shadow-dom/untriaged/shadow-trees/upper-boundary-encapsulation/window-named-properties-002.html`
- `shadow-dom/untriaged/shadow-trees/upper-boundary-encapsulation/window-named-properties-003.html`
- `shadow-dom/untriaged/styles/test-003.html`

Status of the 27 (accessibility unit, Chrome 156 pin):

| File | Status | Tests |
|---|---|---|
| `untriaged/html-elements-in-shadow-trees/html-forms/test-001.html`, `test-002.html` | translated | `ShadowWptA11yTests` (form elements and the shadow root's own accessors) |
| `untriaged/shadow-trees/upper-boundary-encapsulation/dom-tree-accessors-001.html`, `-002.html`, `test-005.html`, `test-007.html`, `test-009.html` | translated | `ShadowWptA11yTests` (queries per tree, label and form scoping) |
| `.../upper-boundary-encapsulation/test-011.html`, `window-named-properties-001..003.html`, `untriaged/styles/test-003.html` | translated in part | the id lookups are in `ShadowWptA11yTests`; `document.styleSheets`, `ShadowRoot.styleSheets` (the scoped cascade) and the window's named properties (a property of the script global) are not |
| `reference-target/tentative/reference-target-basics.html` | translated | `ReferenceTargetTests` (declarative, init and setter; the string coercions of a script value are not) |
| `.../aria-labelledby.html`, `label-for.html`, `label-descendant.html`, `dom-mutation.html` | translated | `ShadowReferenceTargetTests` (computed labels), `ReferenceTargetTests` (`labels`, `control`, resolution) |
| `.../property-reflection.html`, `-imperative-setup.html`, `-idl-setters.html` | translated in part | the id lookup returns the host and the resolution the element inside, for every labelable and listed element type, declaratively and imperatively, with a valid and an invalid target (`ReferenceTargetTests`); the IDL getters and setters themselves are script bindings |
| `.../form.html` | translated in part | form owner by `form` attribute through nested hosts and target changes (`ReferenceTargetTests`); `form.elements`, `reset` clicks and form-associated custom elements need the host |
| `.../commandfor.html`, `popovertarget.html`, `interestfor.tentative.html` | translated in part | resolution of the invoker attributes (`ReferenceTargetTests`); toggling, `beforetoggle` and the interest events need the host |
| `.../label-lifetime.html` | translated in part | `labels` after the removal of a host or of the tree (`ReferenceTargetTests`); the garbage-collection assertions need a script heap |
| `.../event-path.html` | pending | CommandEvent, ToggleEvent, SubmitEvent and InterestEvent with a `source` and their composed paths belong to the host that dispatches them |
| `.../shadowrootreferencetarget-idl-reflection.html` | pending | IDL reflection of `HTMLTemplateElement.shadowRootReferenceTarget`, a script binding |

### Serialization and cloning (getHTML, innerHTML, cloneNode) (13)

- `shadow-dom/Document-prototype-adoptNode.html`
- `shadow-dom/Document-prototype-importNode.html`
- `shadow-dom/Node-prototype-cloneNode.html`
- `shadow-dom/declarative/declarative-shadow-dom-serialization.html`
- `shadow-dom/declarative/declarative-shadow-dom-slot-assignment-serialization.html`
- `shadow-dom/declarative/gethtml-ordering.html`
- `shadow-dom/declarative/gethtml.html`
- `shadow-dom/declarative/innerhtml-before-closing-tag.html`
- `shadow-dom/declarative/innerhtml-on-ordinary-template.html`
- `shadow-dom/declarative/tentative/shadowrootadoptedstylesheets/shadowrootadoptedstylesheets-clonenode-async-fetch.html`
- `shadow-dom/declarative/tentative/shadowrootadoptedstylesheets/shadowrootadoptedstylesheets-clonenode.html`
- `shadow-dom/declarative/tentative/shadowrootadoptedstylesheets/shadowrootadoptedstylesheets-serialization.html`
- `shadow-dom/innerHTML-setter.xhtml`

### Declarative shadow DOM parsing (14)

- `shadow-dom/declarative/declarative-after-attachshadow.html`
- `shadow-dom/declarative/declarative-parser-interaction.html`
- `shadow-dom/declarative/declarative-shadow-dom-attachment.html`
- `shadow-dom/declarative/declarative-shadow-dom-available-to-element-internals.html`
- `shadow-dom/declarative/declarative-shadow-dom-basic.html`
- `shadow-dom/declarative/declarative-shadow-dom-opt-in.html`
- `shadow-dom/declarative/declarative-shadow-dom-repeats-2.html`
- `shadow-dom/declarative/declarative-shadow-dom-repeats-slot-assignment.html`
- `shadow-dom/declarative/declarative-shadow-dom-repeats.html`
- `shadow-dom/declarative/declarative-shadow-dom-slot-assignment.html`
- `shadow-dom/declarative/declarative-shadow-dom-write-to-iframe.html`
- `shadow-dom/declarative/declarative-with-disabled-shadow.html`
- `shadow-dom/declarative/move-template-before-closing-tag.html`
- `shadow-dom/declarative/script-access.html`

### Layout, hit testing and rendering (onerender) (143)

- `css/css-shadow/chrome-1492368-crash.html`
- `css/css-shadow/font-face-001.html`
- `css/css-shadow/font-face-002.html`
- `css/css-shadow/font-face-003.html`
- `css/css-shadow/font-face-004.html`
- `css/css-shadow/font-face-005.html`
- `css/css-shadow/font-face-006.html`
- `css/css-shadow/font-face-007.html`
- `css/css-shadow/font-face-008.html`
- `css/css-shadow/font-face-009.html`
- `css/css-shadow/part/pseudo-elements-after-part.html`
- `css/css-shadow/shadow-host-style-sharing.html`
- `css/css-shadow/shadow-reassign-dynamic-005-crash.html`
- `shadow-dom/Document-caretPositionFromPoint.tentative.html`
- `shadow-dom/DocumentOrShadowRoot-prototype-elementFromPoint.html`
- `shadow-dom/HighlightRegistry-highlightsFromPoint.html`
- `shadow-dom/MouseEvent-prototype-offsetX-offsetY.html`
- `shadow-dom/crashtests/add-host-child-element-crash.html`
- `shadow-dom/crashtests/add-host-child-text-crash.html`
- `shadow-dom/crashtests/character-data-set-data-crash.html`
- `shadow-dom/crashtests/cyclic-detach-crash.html`
- `shadow-dom/crashtests/cyclic-detach-crash2.html`
- `shadow-dom/crashtests/detach-node-call-recalc-assignment-crash.html`
- `shadow-dom/crashtests/li-layout-after-attachshadow-crash.html`
- `shadow-dom/crashtests/modify-sibling-of-shadowroot-after-attach.html`
- `shadow-dom/crashtests/slot-nested-reattach-crash.html`
- `shadow-dom/crashtests/slots-in-document-tree-crash.html`
- `shadow-dom/cross-shadow-boundary-selection-remove-splittext-crash.html`
- `shadow-dom/cross-shadow-boundary-selection-splittext-crash.html`
- `shadow-dom/directionality-001.tentative.html`
- `shadow-dom/directionality-002.tentative.html`
- `shadow-dom/execcommand-insertList-in-shadow.html`
- `shadow-dom/focus-navigation/delegatesFocus-highlight-sibling.html`
- `shadow-dom/focus-navigation/menu/tentative/focus-menu-elements.html`
- `shadow-dom/focus-navigation/reading-flow/grid-lanes-column-reading-flow-014.html`
- `shadow-dom/focus-navigation/reading-flow/grid-lanes-column-reading-flow-015.html`
- `shadow-dom/focus-navigation/reading-flow/grid-lanes-column-reading-flow-016.html`
- `shadow-dom/focus-navigation/reading-flow/grid-lanes-column-reading-flow-017.html`
- `shadow-dom/focus-navigation/reading-flow/grid-lanes-column-reading-flow-018.html`
- `shadow-dom/focus-navigation/reading-flow/grid-lanes-column-reading-flow-019.html`
- `shadow-dom/focus-navigation/reading-flow/grid-lanes-column-reading-flow-020.html`
- `shadow-dom/focus-navigation/reading-flow/grid-lanes-column-reading-flow-021.html`
- `shadow-dom/focus-navigation/reading-flow/grid-lanes-row-reading-flow-005.html`
- `shadow-dom/focus-navigation/reading-flow/grid-lanes-row-reading-flow-006.html`
- `shadow-dom/focus-navigation/reading-flow/grid-lanes-row-reading-flow-007.html`
- `shadow-dom/focus-navigation/reading-flow/grid-lanes-row-reading-flow-008.html`
- `shadow-dom/focus-navigation/reading-flow/grid-lanes-row-reading-flow-009.html`
- `shadow-dom/focus-navigation/reading-flow/grid-lanes-row-reading-flow-010.html`
- `shadow-dom/focus-navigation/reading-flow/grid-lanes-row-reading-flow-011.html`
- `shadow-dom/focus-navigation/reading-flow/tentative/carousel-grid-order.html`
- `shadow-dom/focus-navigation/reading-flow/tentative/flex-flow.html`
- `shadow-dom/focus-navigation/reading-flow/tentative/flex-visual-fragmentation.html`
- `shadow-dom/focus-navigation/reading-flow/tentative/flex-visual-order.html`
- `shadow-dom/focus-navigation/reading-flow/tentative/flex-visual-wrapped-fragmentation.html`
- `shadow-dom/focus-navigation/reading-flow/tentative/grid-auto-flow-reading-order.html`
- `shadow-dom/focus-navigation/reading-flow/tentative/grid-columns-fragmentation.html`
- `shadow-dom/focus-navigation/reading-flow/tentative/grid-columns.html`
- `shadow-dom/focus-navigation/reading-flow/tentative/grid-lanes-column-reading-flow-001.html`
- `shadow-dom/focus-navigation/reading-flow/tentative/grid-lanes-column-reading-flow-002.html`
- `shadow-dom/focus-navigation/reading-flow/tentative/grid-lanes-column-reading-flow-003.html`
- `shadow-dom/focus-navigation/reading-flow/tentative/grid-lanes-column-reading-flow-004.html`
- `shadow-dom/focus-navigation/reading-flow/tentative/grid-lanes-column-reading-flow-006.html`
- `shadow-dom/focus-navigation/reading-flow/tentative/grid-lanes-column-reading-flow-007.html`
- `shadow-dom/focus-navigation/reading-flow/tentative/grid-lanes-column-reading-flow-008.html`
- `shadow-dom/focus-navigation/reading-flow/tentative/grid-lanes-column-reading-flow-010.html`
- `shadow-dom/focus-navigation/reading-flow/tentative/grid-lanes-column-reading-flow-011.html`
- `shadow-dom/focus-navigation/reading-flow/tentative/grid-lanes-column-reading-flow-012.html`
- `shadow-dom/focus-navigation/reading-flow/tentative/grid-lanes-column-reading-flow-013.html`
- `shadow-dom/focus-navigation/reading-flow/tentative/grid-lanes-row-reading-flow-001.html`
- `shadow-dom/focus-navigation/reading-flow/tentative/grid-lanes-row-reading-flow-002.html`
- `shadow-dom/focus-navigation/reading-flow/tentative/grid-lanes-row-reading-flow-003.html`
- `shadow-dom/focus-navigation/reading-flow/tentative/grid-lanes-row-reading-flow-004.html`
- `shadow-dom/focus-navigation/reading-flow/tentative/grid-order-across-scopes.html`
- `shadow-dom/focus-navigation/reading-flow/tentative/grid-order-on-shadow-host.html`
- `shadow-dom/focus-navigation/reading-flow/tentative/grid-order-pseudo-elements.html`
- `shadow-dom/focus-navigation/reading-flow/tentative/grid-order-with-display-contents.html`
- `shadow-dom/focus-navigation/reading-flow/tentative/grid-order-with-iframe.html`
- `shadow-dom/focus-navigation/reading-flow/tentative/grid-order-with-nested-grids.html`
- `shadow-dom/focus-navigation/reading-flow/tentative/grid-order-with-popover.html`
- `shadow-dom/focus-navigation/reading-flow/tentative/grid-order-with-position-absolute.html`
- `shadow-dom/focus-navigation/reading-flow/tentative/grid-order-with-position-fixed.html`
- `shadow-dom/focus-navigation/reading-flow/tentative/grid-order-with-slots.html`
- `shadow-dom/focus-navigation/reading-flow/tentative/grid-order.html`
- `shadow-dom/focus-navigation/reading-flow/tentative/grid-rows.html`
- `shadow-dom/focus-navigation/reading-flow/tentative/normal.html`
- `shadow-dom/focus-navigation/reading-flow/tentative/source-order-invalid.html`
- `shadow-dom/focus-navigation/reading-flow/tentative/source-order-valid.html`
- `shadow-dom/focus-navigation/tentative/focus-navigation-scroller-delegatesFocus.html`
- `shadow-dom/focus-navigation/tentative/focus-navigation-scroller-interactive-child.html`
- `shadow-dom/focus-navigation/tentative/focus-navigation-scroller-tabindex.html`
- `shadow-dom/focus-navigation/tentative/focus-scroller-layout-update.html`
- `shadow-dom/focus/click-focus-slot-ancestor.html`
- `shadow-dom/focus/focus-click-on-shadow-host.html`
- `shadow-dom/focus/focus-method-delegatesFocus-nested-browsing-context.html`
- `shadow-dom/focus/focus-pseudo-on-shadow-host-1.html`
- `shadow-dom/focus/focus-pseudo-on-shadow-host-2.html`
- `shadow-dom/focus/focus-pseudo-on-shadow-host-3.html`
- `shadow-dom/focus/focus-scroll-under-delegatesFocus.html`
- `shadow-dom/focus/focus-shadowhost-display-none.html`
- `shadow-dom/focus/focus-slot-box-generated-tabindex-0.html`
- `shadow-dom/focus/focus-tab-on-shadow-host.html`
- `shadow-dom/focus/text-selection-with-delegatesFocus-on-slotted-content.html`
- `shadow-dom/focus/text-selection-with-delegatesFocus-text-control.html`
- `shadow-dom/focus/text-selection-with-delegatesFocus.html`
- `shadow-dom/imperative-slot-api-cross-shadow-root.html`
- `shadow-dom/imperative-slot-fallback-clear.html`
- `shadow-dom/imperative-slot-initial-fallback.html`
- `shadow-dom/imperative-slot-layout-invalidation-001.html`
- `shadow-dom/invalidate-sibling-different-slots.html`
- `shadow-dom/layout-slot-no-longer-assigned.html`
- `shadow-dom/layout-slot-no-longer-fallback.html`
- `shadow-dom/manual-slot-assignment-no-wrong-unassign.html`
- `shadow-dom/nested-hover-pseudo-class-removal.html`
- `shadow-dom/nested-slot-remove-crash.html`
- `shadow-dom/offsetParent-across-shadow-boundaries.html`
- `shadow-dom/offsetTop-offsetLeft-across-shadow-boundaries.html`
- `shadow-dom/scroll-restore-shadow.html`
- `shadow-dom/scroll-to-the-fragment-in-shadow-tree.html`
- `shadow-dom/shadow-style-invalidation-vw-units.html`
- `shadow-dom/slot-fallback-content-001.html`
- `shadow-dom/slot-fallback-content-002.html`
- `shadow-dom/slot-fallback-content-003.html`
- `shadow-dom/slot-fallback-content-004.html`
- `shadow-dom/slot-fallback-content-005.html`
- `shadow-dom/slot-fallback-content-006.html`
- `shadow-dom/slot-fallback-content-007.html`
- `shadow-dom/slot-fallback-content-008.html`
- `shadow-dom/slot-with-slottable-slot-in-display-none-subtree-crash.html`
- `shadow-dom/untriaged/elements-and-dom-objects/extensions-to-element-interface/methods/test-002.html`
- `shadow-dom/untriaged/elements-and-dom-objects/shadowroot-object/shadowroot-methods/test-004.html`
- `shadow-dom/untriaged/elements-and-dom-objects/shadowroot-object/shadowroot-methods/test-006.html`
- `shadow-dom/untriaged/elements-and-dom-objects/shadowroot-object/shadowroot-methods/test-007.html`
- `shadow-dom/untriaged/shadow-trees/nested-shadow-trees/nested_tree_reftest.html`
- `shadow-dom/untriaged/shadow-trees/reprojection/reprojection-001.html`
- `shadow-dom/untriaged/shadow-trees/shadow-root-001.html`
- `shadow-dom/untriaged/shadow-trees/shadow-root-002.html`
- `shadow-dom/untriaged/styles/not-apply-in-shadow-root-001.html`
- `shadow-dom/untriaged/styles/test-001.html`
- `shadow-dom/untriaged/styles/test-005.html`
- `shadow-dom/untriaged/styles/test-008.html`
- `shadow-dom/untriaged/user-interaction/ranges-and-selections/test-001.html`
- `shadow-dom/untriaged/user-interaction/ranges-and-selections/test-002.html`
- `shadow-dom/wheel-event-related-target.html`

### JavaScript-language behaviour (6)

- `css/css-shadow/idlharness.html` (script)
- `shadow-dom/declarative/tentative/shadowrootadoptedstylesheets/shadowrootadoptedstylesheets-idl-feature-detection.html` (script)
- `shadow-dom/leaktests/get-elements.html` (script)
- `shadow-dom/leaktests/html-collection.html` (script)
- `shadow-dom/leaktests/selection.html` (script)
- `shadow-dom/leaktests/window-frames.html` (script)

## Every test, by directory

Columns: file, kind (testharness, reftest, crashtest), area, class. A reftest names its reference.

### `css/css-shadow`

| File | Kind | Area | Class |
|---|---|---|---|
| `css/css-shadow/chrome-1492368-crash.html` | crashtest | rendering | translate |
| `css/css-shadow/css-scoping-shadow-assigned-node-with-before-after.html` (ref `reference/green-box.html`) | reftest | cascade | translate |
| `css/css-shadow/css-scoping-shadow-assigned-node-with-rules.html` (ref `reference/green-box.html`) | reftest | cascade | translate |
| `css/css-shadow/css-scoping-shadow-dynamic-remove-style-detached.html` | testharness | cascade | translate |
| `css/css-shadow/css-scoping-shadow-host-functional-rule.html` (ref `reference/green-box.html`) | reftest | cascade | translate |
| `css/css-shadow/css-scoping-shadow-host-namespace.html` (ref `reference/green-box.html`) | reftest | cascade | translate |
| `css/css-shadow/css-scoping-shadow-host-rule.html` (ref `reference/green-box.html`) | reftest | cascade | translate |
| `css/css-shadow/css-scoping-shadow-host-with-before-after.html` (ref `reference/green-box.html`) | reftest | cascade | translate |
| `css/css-shadow/css-scoping-shadow-invisible-slot.html` (ref `reference/green-box.html`) | reftest | cascade | translate |
| `css/css-shadow/css-scoping-shadow-nested-slot-display-override.html` (ref `reference/green-box.html`) | reftest | cascade | translate |
| `css/css-shadow/css-scoping-shadow-root-hides-children.html` (ref `reference/green-box.html`) | reftest | cascade | translate |
| `css/css-shadow/css-scoping-shadow-slot-display-override.html` (ref `reference/green-box.html`) | reftest | cascade | translate |
| `css/css-shadow/css-scoping-shadow-slot-fallback.html` (ref `reference/green-box.html`) | reftest | cascade | translate |
| `css/css-shadow/css-scoping-shadow-slot-style.html` (ref `reference/green-box.html`) | reftest | cascade | translate |
| `css/css-shadow/css-scoping-shadow-slot.html` (ref `reference/green-box.html`) | reftest | cascade | translate |
| `css/css-shadow/css-scoping-shadow-slotted-nested.html` (ref `reference/green-box.html`) | reftest | cascade | translate |
| `css/css-shadow/css-scoping-shadow-slotted-rule.html` (ref `reference/green-box.html`) | reftest | cascade | translate |
| `css/css-shadow/css-scoping-shadow-with-outside-rules.html` (ref `reference/green-box.html`) | reftest | cascade | translate |
| `css/css-shadow/css-scoping-shadow-with-rules-no-style-leak.html` (ref `reference/green-box.html`) | reftest | cascade | translate |
| `css/css-shadow/css-scoping-shadow-with-rules.html` (ref `reference/green-box.html`) | reftest | cascade | translate |
| `css/css-shadow/font-face-001.html` | testharness | rendering | translate |
| `css/css-shadow/font-face-002.html` | testharness | rendering | translate |
| `css/css-shadow/font-face-003.html` | testharness | rendering | translate |
| `css/css-shadow/font-face-004.html` | testharness | rendering | translate |
| `css/css-shadow/font-face-005.html` | testharness | rendering | translate |
| `css/css-shadow/font-face-006.html` | testharness | rendering | translate |
| `css/css-shadow/font-face-007.html` | testharness | rendering | translate |
| `css/css-shadow/font-face-008.html` | testharness | rendering | translate |
| `css/css-shadow/font-face-009.html` | testharness | rendering | translate |
| `css/css-shadow/has-slotted-001.html` (ref `/css/reference/ref-filled-green-100px-square-only.html`) | reftest | cascade | runnable |
| `css/css-shadow/has-slotted-002.html` (ref `/css/reference/ref-filled-green-100px-square-only.html`) | reftest | cascade | runnable |
| `css/css-shadow/has-slotted-003.html` (ref `/css/reference/ref-filled-green-100px-square-only.html`) | reftest | cascade | runnable |
| `css/css-shadow/has-slotted-changing-001.html` | testharness | cascade | translate |
| `css/css-shadow/has-slotted-changing-002.html` | testharness | cascade | translate |
| `css/css-shadow/has-slotted-flattened-001.html` (ref `/css/reference/ref-filled-green-100px-square-only.html`) | reftest | cascade | runnable |
| `css/css-shadow/has-slotted-flattened-002.html` (ref `/css/reference/ref-filled-green-100px-square-only.html`) | reftest | cascade | runnable |
| `css/css-shadow/has-slotted-flattened-003.html` (ref `/css/reference/ref-filled-green-100px-square-only.html`) | reftest | cascade | runnable |
| `css/css-shadow/has-slotted-flattened-004.html` (ref `/css/reference/ref-filled-green-100px-square-only.html`) | reftest | cascade | runnable |
| `css/css-shadow/has-slotted-functional-001.tentative.html` (ref `/css/reference/ref-filled-green-100px-square-only.html`) | reftest | cascade | runnable |
| `css/css-shadow/has-slotted-functional-002.tentative.html` (ref `/css/reference/ref-filled-green-100px-square-only.html`) | reftest | cascade | runnable |
| `css/css-shadow/has-slotted-functional-003.tentative.html` (ref `/css/reference/ref-filled-green-100px-square-only.html`) | reftest | cascade | runnable |
| `css/css-shadow/has-slotted-functional-004.tentative.html` (ref `/css/reference/ref-filled-green-100px-square-only.html`) | reftest | cascade | runnable |
| `css/css-shadow/has-slotted-functional-005.tentative.html` (ref `/css/reference/ref-filled-green-100px-square-only.html`) | reftest | cascade | runnable |
| `css/css-shadow/has-slotted-functional-006.tentative.html` (ref `/css/reference/ref-filled-green-100px-square-only.html`) | reftest | cascade | runnable |
| `css/css-shadow/has-slotted-functional-007.tentative.html` (ref `/css/reference/ref-filled-green-100px-square-only.html`) | reftest | cascade | runnable |
| `css/css-shadow/has-slotted-functional-changing-001.tentative.html` | testharness | cascade | translate |
| `css/css-shadow/has-slotted-functional-changing-002.tentative.html` | testharness | cascade | translate |
| `css/css-shadow/has-slotted-functional-changing-003.tentative.html` | testharness | cascade | translate |
| `css/css-shadow/has-slotted-functional-changing-004.tentative.html` | testharness | cascade | translate |
| `css/css-shadow/has-slotted-functional-flattened-001.tentative.html` (ref `/css/reference/ref-filled-green-100px-square-only.html`) | reftest | cascade | runnable |
| `css/css-shadow/has-slotted-functional-flattened-002.tentative.html` (ref `/css/reference/ref-filled-green-100px-square-only.html`) | reftest | cascade | runnable |
| `css/css-shadow/has-slotted-functional-flattened-003.tentative.html` (ref `/css/reference/ref-filled-green-100px-square-only.html`) | reftest | cascade | runnable |
| `css/css-shadow/has-slotted-functional-flattened-004.tentative.html` (ref `/css/reference/ref-filled-green-100px-square-only.html`) | reftest | cascade | runnable |
| `css/css-shadow/has-slotted-functional-flattened-005.tentative.html` (ref `/css/reference/ref-filled-green-100px-square-only.html`) | reftest | cascade | runnable |
| `css/css-shadow/has-slotted-functional-flattened-006.tentative.html` (ref `/css/reference/ref-filled-green-100px-square-only.html`) | reftest | cascade | runnable |
| `css/css-shadow/has-slotted-manual-assignment.html` | testharness | cascade | translate |
| `css/css-shadow/has-slotted-query-selector.html` | testharness | cascade | translate |
| `css/css-shadow/host-context-parsing.html` | testharness | cascade | translate |
| `css/css-shadow/host-context-specificity-001.html` (ref `reference/green-box.html`) | reftest | cascade | translate |
| `css/css-shadow/host-context-specificity-002.html` (ref `reference/green-box.html`) | reftest | cascade | translate |
| `css/css-shadow/host-context-specificity-003.html` (ref `reference/green-box.html`) | reftest | cascade | translate |
| `css/css-shadow/host-defined.html` (ref `/css/reference/ref-filled-green-100px-square-only.html`) | reftest | cascade | translate |
| `css/css-shadow/host-descendant-001.html` (ref `reference/green-box.html`) | reftest | cascade | translate |
| `css/css-shadow/host-descendant-002.html` (ref `reference/green-box.html`) | reftest | cascade | translate |
| `css/css-shadow/host-descendant-003.html` (ref `/css/reference/ref-filled-green-100px-square-only.html`) | reftest | cascade | translate |
| `css/css-shadow/host-descendant-invalidation.html` | testharness | cascade | translate |
| `css/css-shadow/host-dom-001.html` | testharness | cascade | translate |
| `css/css-shadow/host-functional-descendant-invalidation.html` | testharness | cascade | translate |
| `css/css-shadow/host-has-001.tentative.html` (ref `/css/reference/ref-filled-green-100px-square-only.html`) | reftest | cascade | runnable |
| `css/css-shadow/host-has-002.tentative.html` (ref `/css/reference/ref-filled-green-100px-square-only.html`) | reftest | cascade | runnable |
| `css/css-shadow/host-has-003.tentative.html` (ref `/css/reference/ref-filled-green-100px-square-only.html`) | reftest | cascade | runnable |
| `css/css-shadow/host-has-internal-001.html` (ref `/css/reference/ref-filled-green-100px-square-only.html`) | reftest | cascade | runnable |
| `css/css-shadow/host-has-internal-002.html` (ref `/css/reference/ref-filled-green-100px-square-only.html`) | reftest | cascade | runnable |
| `css/css-shadow/host-has-internal-003.html` (ref `/css/reference/ref-filled-green-100px-square-only.html`) | reftest | cascade | runnable |
| `css/css-shadow/host-has-internal-004.html` (ref `/css/reference/ref-filled-green-100px-square-only.html`) | reftest | cascade | runnable |
| `css/css-shadow/host-in-document-descendant.html` (ref `/css/reference/green.html`) | reftest | cascade | runnable |
| `css/css-shadow/host-in-host-context-selector.html` | testharness | cascade | translate |
| `css/css-shadow/host-in-host-selector.html` | testharness | cascade | translate |
| `css/css-shadow/host-is-001.html` (ref `/css/reference/ref-filled-green-100px-square-only.html`) | reftest | cascade | translate |
| `css/css-shadow/host-is-002.html` (ref `/css/reference/ref-filled-green-100px-square-only.html`) | reftest | cascade | translate |
| `css/css-shadow/host-is-003.html` (ref `/css/reference/ref-filled-green-100px-square-only.html`) | reftest | cascade | translate |
| `css/css-shadow/host-is-004.html` (ref `/css/reference/ref-filled-green-100px-square-only.html`) | reftest | cascade | translate |
| `css/css-shadow/host-is-005.html` (ref `/css/reference/ref-filled-green-100px-square-only.html`) | reftest | cascade | translate |
| `css/css-shadow/host-is-006.html` (ref `/css/reference/ref-filled-green-100px-square-only.html`) | reftest | cascade | runnable |
| `css/css-shadow/host-is-featureless.html` | testharness | cascade | translate |
| `css/css-shadow/host-multiple-001.html` (ref `reference/green-box.html`) | reftest | cascade | translate |
| `css/css-shadow/host-multiple-002.html` (ref `/css/reference/ref-filled-green-100px-square-only.html`) | reftest | cascade | translate |
| `css/css-shadow/host-multiple-003.html` (ref `/css/reference/ref-filled-green-100px-square-only.html`) | reftest | cascade | translate |
| `css/css-shadow/host-multiple-004.html` (ref `/css/reference/ref-filled-green-100px-square-only.html`) | reftest | cascade | translate |
| `css/css-shadow/host-multiple-005.html` (ref `/css/reference/ref-filled-green-100px-square-only.html`) | reftest | cascade | translate |
| `css/css-shadow/host-nested-001.html` (ref `reference/green-box.html`) | reftest | cascade | translate |
| `css/css-shadow/host-not-001.html` (ref `/css/reference/ref-filled-green-100px-square-only.html`) | reftest | cascade | translate |
| `css/css-shadow/host-parsing.html` | testharness | cascade | translate |
| `css/css-shadow/host-slotted-001.html` (ref `reference/green-box.html`) | reftest | cascade | translate |
| `css/css-shadow/host-specificity-002.html` (ref `reference/green-box.html`) | reftest | cascade | translate |
| `css/css-shadow/host-specificity-003.html` (ref `reference/green-box.html`) | reftest | cascade | translate |
| `css/css-shadow/host-specificity.html` (ref `reference/green-box.html`) | reftest | cascade | translate |
| `css/css-shadow/host-with-default-namespace-001.html` (ref `reference/green-box.html`) | reftest | cascade | translate |
| `css/css-shadow/hover-invalidates-slotted-descendant.html` | testharness | cascade | translate |
| `css/css-shadow/idlharness.html` | testharness | js-language | script |
| `css/css-shadow/keyframes-001.html` | testharness | cascade | translate |
| `css/css-shadow/keyframes-002.html` | testharness | cascade | translate |
| `css/css-shadow/keyframes-003.html` | testharness | cascade | translate |
| `css/css-shadow/keyframes-004.html` | testharness | cascade | translate |
| `css/css-shadow/keyframes-005.html` | testharness | cascade | translate |
| `css/css-shadow/keyframes-006.html` | testharness | cascade | translate |
| `css/css-shadow/part/all-hosts.html` | testharness | custom-elements | translate |
| `css/css-shadow/part/animation-part.html` (ref `animation-part-ref.html`) | reftest | cascade | translate |
| `css/css-shadow/part/both-part-and-exportparts.html` | testharness | cascade | translate |
| `css/css-shadow/part/chaining-invalid-selector.html` | testharness | custom-elements | translate |
| `css/css-shadow/part/complex-matching.html` | testharness | custom-elements | translate |
| `css/css-shadow/part/complex-non-matching.html` | testharness | custom-elements | translate |
| `css/css-shadow/part/different-host.html` | testharness | custom-elements | translate |
| `css/css-shadow/part/double-forward.html` | testharness | custom-elements | translate |
| `css/css-shadow/part/exportparts-different-scope.html` (ref `exportparts-different-scope-ref.html`) | reftest | cascade | translate |
| `css/css-shadow/part/exportparts-layered.html` (ref `exportparts-layered.ref.html`) | reftest | cascade | runnable |
| `css/css-shadow/part/exportparts-multiple.html` | testharness | cascade | translate |
| `css/css-shadow/part/grouping-with-checked.html` | testharness | cascade | translate |
| `css/css-shadow/part/grouping-with-disabled.html` | testharness | cascade | translate |
| `css/css-shadow/part/host-part-001.html` | testharness | cascade | translate |
| `css/css-shadow/part/host-part-002.html` | testharness | cascade | translate |
| `css/css-shadow/part/host-part-003.html` | testharness | cascade | translate |
| `css/css-shadow/part/host-part-nesting.html` | testharness | cascade | translate |
| `css/css-shadow/part/host-stylesheet.html` | testharness | custom-elements | translate |
| `css/css-shadow/part/inner-host.html` | testharness | custom-elements | translate |
| `css/css-shadow/part/interaction-with-nested-pseudo-class.html` (ref `interaction-with-nested-pseudo-class-ref.html`) | reftest | cascade | translate |
| `css/css-shadow/part/interaction-with-placeholder.html` (ref `interaction-with-placeholder-ref.html`) | reftest | cascade | translate |
| `css/css-shadow/part/interaction-with-pseudo-elements.html` | testharness | custom-elements | translate |
| `css/css-shadow/part/invalidation-change-exportparts-forward.html` | testharness | custom-elements | translate |
| `css/css-shadow/part/invalidation-change-part-name-forward.html` | testharness | custom-elements | translate |
| `css/css-shadow/part/invalidation-change-part-name-idl-domtokenlist.html` | testharness | custom-elements | translate |
| `css/css-shadow/part/invalidation-change-part-name-idl-setter.html` | testharness | custom-elements | translate |
| `css/css-shadow/part/invalidation-change-part-name.html` | testharness | custom-elements | translate |
| `css/css-shadow/part/invalidation-complex-selector-forward.html` | testharness | custom-elements | translate |
| `css/css-shadow/part/invalidation-complex-selector.html` | testharness | custom-elements | translate |
| `css/css-shadow/part/invalidation-part-pseudo.html` | testharness | cascade | translate |
| `css/css-shadow/part/multiple-parts.html` | testharness | custom-elements | translate |
| `css/css-shadow/part/multiple-scopes.html` | testharness | cascade | translate |
| `css/css-shadow/part/part-after-combinator-invalidation.html` (ref `part-after-combinator-invalidation-ref.html`) | reftest | cascade | translate |
| `css/css-shadow/part/part-mutation-pseudo.html` | testharness | custom-elements | translate |
| `css/css-shadow/part/part-name-idl.html` | testharness | cascade | translate |
| `css/css-shadow/part/part-nested-pseudo.html` (ref `part-nested-pseudo-ref.html`) | reftest | cascade | translate |
| `css/css-shadow/part/precedence-part-vs-part.html` | testharness | custom-elements | translate |
| `css/css-shadow/part/pseudo-classes-after-part.html` | testharness | custom-elements | translate |
| `css/css-shadow/part/pseudo-elements-after-part.html` | testharness | rendering | translate |
| `css/css-shadow/part/serialization.html` | testharness | cascade | translate |
| `css/css-shadow/part/simple-forward-shorthand.html` | testharness | custom-elements | translate |
| `css/css-shadow/part/simple-forward.html` | testharness | custom-elements | translate |
| `css/css-shadow/part/simple-important-important.html` | testharness | custom-elements | translate |
| `css/css-shadow/part/simple-important-inline.html` | testharness | custom-elements | translate |
| `css/css-shadow/part/simple-important.html` | testharness | custom-elements | translate |
| `css/css-shadow/part/simple-inline.html` | testharness | custom-elements | translate |
| `css/css-shadow/part/simple.html` | testharness | custom-elements | translate |
| `css/css-shadow/part/style-sharing.html` | testharness | cascade | translate |
| `css/css-shadow/reslot-text-inheritance.html` (ref `reference/green-text.html`) | reftest | cascade | translate |
| `css/css-shadow/same-rules-bug-2044746-crash.html` | crashtest | cascade | runnable |
| `css/css-shadow/same-rules-bug-2044746.html` (ref `same-rules-bug-2044746-ref.html`) | reftest | cascade | runnable |
| `css/css-shadow/scope-pseudo-in-shadow.html` | testharness | cascade | translate |
| `css/css-shadow/scoped-reference-animation-001.html` (ref `scoped-reference-animation-ref.html`) | reftest | cascade | runnable |
| `css/css-shadow/scoped-reference-animation-002.html` (ref `scoped-reference-animation-ref.html`) | reftest | cascade | translate |
| `css/css-shadow/shadow-assign-dynamic-001.html` (ref `reference/green-box.html`) | reftest | cascade | translate |
| `css/css-shadow/shadow-at-import.html` (ref `reference/green-box.html`) | reftest | cascade | translate |
| `css/css-shadow/shadow-cascade-order-001.html` | testharness | cascade | translate |
| `css/css-shadow/shadow-directionality-001.tentative.html` (ref `reference/green-box.html`) | reftest | cascade | translate |
| `css/css-shadow/shadow-directionality-002.tentative.html` (ref `reference/green-box.html`) | reftest | cascade | translate |
| `css/css-shadow/shadow-disabled-sheet-001.html` (ref `reference/green-box.html`) | reftest | cascade | translate |
| `css/css-shadow/shadow-fallback-dynamic-001.html` (ref `reference/green-box.html`) | reftest | cascade | translate |
| `css/css-shadow/shadow-fallback-dynamic-002.html` (ref `reference/green-box.html`) | reftest | cascade | translate |
| `css/css-shadow/shadow-fallback-dynamic-003.html` (ref `reference/green-box.html`) | reftest | cascade | translate |
| `css/css-shadow/shadow-fallback-dynamic-004.html` (ref `reference/green-box.html`) | reftest | cascade | translate |
| `css/css-shadow/shadow-fallback-dynamic-005.html` (ref `reference/green-box.html`) | reftest | cascade | translate |
| `css/css-shadow/shadow-host-removal-invalidation.html` | testharness | cascade | translate |
| `css/css-shadow/shadow-host-style-sharing.html` | testharness | rendering | translate |
| `css/css-shadow/shadow-host-with-before-after.html` (ref `reference/green-box.html`) | reftest | cascade | translate |
| `css/css-shadow/shadow-link-rel-stylesheet-no-style-leak.html` (ref `reference/green-box.html`) | reftest | cascade | translate |
| `css/css-shadow/shadow-link-rel-stylesheet.html` (ref `reference/green-box.html`) | reftest | cascade | translate |
| `css/css-shadow/shadow-multiple-links.html` | testharness | cascade | translate |
| `css/css-shadow/shadow-reassign-dynamic-001.html` (ref `reference/green-box.html`) | reftest | cascade | translate |
| `css/css-shadow/shadow-reassign-dynamic-002.html` (ref `reference/green-box.html`) | reftest | cascade | translate |
| `css/css-shadow/shadow-reassign-dynamic-003.html` | testharness | cascade | translate |
| `css/css-shadow/shadow-reassign-dynamic-004.html` (ref `reference/green-box.html`) | reftest | cascade | translate |
| `css/css-shadow/shadow-reassign-dynamic-005-crash.html` | crashtest | rendering | translate |
| `css/css-shadow/shadow-reassign-dynamic-006.html` (ref `shadow-reassign-dynamic-006-ref.html`) | reftest | cascade | translate |
| `css/css-shadow/shadow-root-insert-into-document.html` (ref `reference/green-box.html`) | reftest | cascade | translate |
| `css/css-shadow/shadow-shared-style-cache-001.html` | testharness | cascade | translate |
| `css/css-shadow/slot-non-html-display-value.html` | testharness | cascade | translate |
| `css/css-shadow/slotted-details-content.html` (ref `slotted-details-content-ref.html`) | reftest | cascade | translate |
| `css/css-shadow/slotted-file-selector-button.html` (ref `slotted-file-selector-button-ref.html`) | reftest | cascade | translate |
| `css/css-shadow/slotted-has-001.html` (ref `/css/reference/ref-filled-green-100px-square-only.html`) | reftest | cascade | runnable |
| `css/css-shadow/slotted-has-002.html` (ref `/css/reference/ref-filled-green-100px-square-only.html`) | reftest | cascade | runnable |
| `css/css-shadow/slotted-has-003.html` (ref `/css/reference/ref-filled-green-100px-square-only.html`) | reftest | cascade | runnable |
| `css/css-shadow/slotted-has-004.html` (ref `/css/reference/ref-filled-green-100px-square-only.html`) | reftest | cascade | runnable |
| `css/css-shadow/slotted-invalidation.html` | testharness | cascade | translate |
| `css/css-shadow/slotted-link.html` | testharness | cascade | translate |
| `css/css-shadow/slotted-matches.html` | testharness | cascade | translate |
| `css/css-shadow/slotted-nested.html` | testharness | cascade | translate |
| `css/css-shadow/slotted-parsing.html` | testharness | cascade | translate |
| `css/css-shadow/slotted-placeholder.html` (ref `slotted-placeholder-ref.html`) | reftest | cascade | translate |
| `css/css-shadow/slotted-slot.html` | testharness | cascade | translate |
| `css/css-shadow/slotted-specificity-002.html` (ref `reference/green-box.html`) | reftest | cascade | translate |
| `css/css-shadow/slotted-specificity.html` (ref `reference/green-box.html`) | reftest | cascade | translate |
| `css/css-shadow/slotted-text-with-flex.html` (ref `slotted-text-with-flex-ref.html`) | reftest | cascade | translate |
| `css/css-shadow/slotted-user-agent-part-invalidation.html` | testharness | cascade | translate |
| `css/css-shadow/slotted-with-pseudo-element.html` (ref `slotted-with-pseudo-element-ref.html`) | reftest | cascade | translate |
| `css/css-shadow/stylesheet-title-001.html` (ref `reference/green-box.html`) | reftest | cascade | translate |
| `css/css-shadow/stylesheet-title-002.html` | testharness | cascade | translate |
| `css/css-shadow/whitespace-crash-001.html` (ref `reference/green-box.html`) | reftest | cascade | translate |

### `shadow-dom (top level)`

| File | Kind | Area | Class |
|---|---|---|---|
| `shadow-dom/Document-caretPositionFromPoint.tentative.html` | testharness | rendering | translate |
| `shadow-dom/Document-prototype-adoptNode.html` | testharness | serialization | translate |
| `shadow-dom/Document-prototype-currentScript.html` | testharness | dom-model | translate |
| `shadow-dom/Document-prototype-importNode.html` | testharness | serialization | translate |
| `shadow-dom/DocumentOrShadowRoot-prototype-elementFromPoint.html` | testharness | rendering | translate |
| `shadow-dom/Element-interface-attachShadow-custom-element.html` | testharness | custom-elements | translate |
| `shadow-dom/Element-interface-attachShadow.html` | testharness | mutation | translate |
| `shadow-dom/Element-interface-shadowRoot-attribute.html` | testharness | dom-model | translate |
| `shadow-dom/Extensions-to-Event-Interface.html` | testharness | events | translate |
| `shadow-dom/HTMLSlotElement-interface.html` | testharness | dom-model | translate |
| `shadow-dom/HighlightRegistry-highlightsFromPoint.html` | testharness | rendering | translate |
| `shadow-dom/MouseEvent-prototype-offsetX-offsetY.html` | testharness | rendering | translate |
| `shadow-dom/Node-prototype-cloneNode.html` | testharness | serialization | translate |
| `shadow-dom/Range-prototype-insertNode.html` | testharness | mutation | translate |
| `shadow-dom/ShadowRoot-interface.html` | testharness | dom-model | translate |
| `shadow-dom/Slottable-mixin.html` | testharness | dom-model | translate |
| `shadow-dom/accesskey.tentative.html` | testharness | focus | translate |
| `shadow-dom/assign-slottables-after-removing-shadow-tree-from-document.html` | testharness | mutation | translate |
| `shadow-dom/attach-shadow-non-html-namespace.html` | testharness | mutation | translate |
| `shadow-dom/attachShadow-with-ShadowRoot.html` | testharness | mutation | translate |
| `shadow-dom/build-deep-detached-shadow-then-append-text.html` | testharness | mutation | translate |
| `shadow-dom/capturing-and-bubbling-event-listeners-across-shadow-trees.html` | testharness | events | translate |

### `shadow-dom/crashtests`

| File | Kind | Area | Class |
|---|---|---|---|
| `shadow-dom/crashtests/add-host-child-element-crash.html` | crashtest | rendering | translate |
| `shadow-dom/crashtests/add-host-child-text-crash.html` | crashtest | rendering | translate |
| `shadow-dom/crashtests/character-data-set-data-crash.html` | crashtest | rendering | translate |
| `shadow-dom/crashtests/cross-shadow-slot-assign.html` | crashtest | mutation | translate |
| `shadow-dom/crashtests/css-focus-recalc.html` | crashtest | focus | translate |
| `shadow-dom/crashtests/cyclic-detach-crash.html` | crashtest | rendering | translate |
| `shadow-dom/crashtests/cyclic-detach-crash2.html` | crashtest | rendering | translate |
| `shadow-dom/crashtests/detach-node-call-recalc-assignment-crash.html` | crashtest | rendering | translate |
| `shadow-dom/crashtests/editing-shadow-overflow-scroll-crash.html` | crashtest | mutation | translate |
| `shadow-dom/crashtests/highlight-api-orphan-node-crash.html` | crashtest | mutation | translate |
| `shadow-dom/crashtests/highlight-api-remove-node-crash.html` | crashtest | mutation | translate |
| `shadow-dom/crashtests/imperative-slot-api-crash.html` | crashtest | mutation | translate |
| `shadow-dom/crashtests/li-layout-after-attachshadow-crash.html` | crashtest | rendering | translate |
| `shadow-dom/crashtests/list-item-delete-crash.html` | crashtest | mutation | translate |
| `shadow-dom/crashtests/manual-assignment-beforeattrmodified.html` | crashtest | mutation | translate |
| `shadow-dom/crashtests/modify-sibling-of-shadowroot-after-attach.html` | crashtest | rendering | translate |
| `shadow-dom/crashtests/modify-style-element-in-disconnected-shadow-crash.html` | crashtest | cascade | translate |
| `shadow-dom/crashtests/move-to-new-tree-1343016.html` | crashtest | mutation | translate |
| `shadow-dom/crashtests/scrollbar-pseudo-attach-shadow-crash.html` | crashtest | cascade | translate |
| `shadow-dom/crashtests/slot-dir-attribute-crash.html` | crashtest | mutation | translate |
| `shadow-dom/crashtests/slot-dir-auto-unbound.html` | crashtest | dom-model | translate |
| `shadow-dom/crashtests/slot-nested-reattach-crash.html` | crashtest | rendering | translate |
| `shadow-dom/crashtests/slots-in-document-tree-crash.html` | crashtest | rendering | translate |
| `shadow-dom/crashtests/slots-in-v0-crash.html` | crashtest | mutation | translate |
| `shadow-dom/crashtests/slots-nested-in-document-tree-crash.html` | crashtest | mutation | runnable |

### `shadow-dom (top level)`

| File | Kind | Area | Class |
|---|---|---|---|
| `shadow-dom/cross-shadow-boundary-selection-remove-splittext-crash.html` | crashtest | rendering | translate |
| `shadow-dom/cross-shadow-boundary-selection-splittext-crash.html` | crashtest | rendering | translate |

### `shadow-dom/declarative`

| File | Kind | Area | Class |
|---|---|---|---|
| `shadow-dom/declarative/declarative-after-attachshadow.html` | testharness | declarative | translate |
| `shadow-dom/declarative/declarative-parser-interaction.html` | testharness | declarative | translate |
| `shadow-dom/declarative/declarative-shadow-dom-attachment.html` | testharness | declarative | translate |
| `shadow-dom/declarative/declarative-shadow-dom-available-to-element-internals.html` | testharness | declarative | translate |
| `shadow-dom/declarative/declarative-shadow-dom-basic.html` | testharness | declarative | translate |
| `shadow-dom/declarative/declarative-shadow-dom-opt-in.html` | testharness | declarative | translate |
| `shadow-dom/declarative/declarative-shadow-dom-repeats-2.html` | testharness | declarative | translate |
| `shadow-dom/declarative/declarative-shadow-dom-repeats-slot-assignment.html` | testharness | declarative | translate |
| `shadow-dom/declarative/declarative-shadow-dom-repeats.html` | testharness | declarative | translate |
| `shadow-dom/declarative/declarative-shadow-dom-serialization.html` | testharness | serialization | translate |
| `shadow-dom/declarative/declarative-shadow-dom-slot-assignment-serialization.html` | testharness | serialization | translate |
| `shadow-dom/declarative/declarative-shadow-dom-slot-assignment.html` | testharness | declarative | translate |
| `shadow-dom/declarative/declarative-shadow-dom-write-to-iframe.html` | testharness | declarative | translate |
| `shadow-dom/declarative/declarative-with-disabled-shadow.html` | testharness | declarative | translate |
| `shadow-dom/declarative/gethtml-ordering.html` | testharness | serialization | translate |
| `shadow-dom/declarative/gethtml.html` | testharness | serialization | translate |
| `shadow-dom/declarative/innerhtml-before-closing-tag.html` | testharness | serialization | translate |
| `shadow-dom/declarative/innerhtml-on-ordinary-template.html` | testharness | serialization | translate |
| `shadow-dom/declarative/move-template-before-closing-tag.html` | testharness | declarative | translate |
| `shadow-dom/declarative/script-access.html` | testharness | declarative | translate |
| `shadow-dom/declarative/tentative/shadowrootadoptedstylesheets/shadowrootadoptedstylesheets-async-fetch-disconnect-iframe.html` | testharness | cascade | translate |
| `shadow-dom/declarative/tentative/shadowrootadoptedstylesheets/shadowrootadoptedstylesheets-async-fetch-disconnect.html` | testharness | cascade | translate |
| `shadow-dom/declarative/tentative/shadowrootadoptedstylesheets/shadowrootadoptedstylesheets-async-fetch-duplicate-bare-specifier.html` | testharness | cascade | translate |
| `shadow-dom/declarative/tentative/shadowrootadoptedstylesheets/shadowrootadoptedstylesheets-async-fetch-duplicate-importmap.html` | testharness | cascade | translate |
| `shadow-dom/declarative/tentative/shadowrootadoptedstylesheets/shadowrootadoptedstylesheets-async-fetch-duplicate.html` | testharness | cascade | translate |
| `shadow-dom/declarative/tentative/shadowrootadoptedstylesheets/shadowrootadoptedstylesheets-async-fetch-failure.html` | testharness | cascade | translate |
| `shadow-dom/declarative/tentative/shadowrootadoptedstylesheets/shadowrootadoptedstylesheets-async-fetch-mutation-clear.html` | testharness | cascade | translate |
| `shadow-dom/declarative/tentative/shadowrootadoptedstylesheets/shadowrootadoptedstylesheets-async-fetch-mutation-insertrule.html` | testharness | cascade | translate |
| `shadow-dom/declarative/tentative/shadowrootadoptedstylesheets/shadowrootadoptedstylesheets-async-fetch-mutation-reinsert-same.html` | testharness | cascade | translate |
| `shadow-dom/declarative/tentative/shadowrootadoptedstylesheets/shadowrootadoptedstylesheets-async-fetch-mutation-reinsert-swap.html` | testharness | cascade | translate |
| `shadow-dom/declarative/tentative/shadowrootadoptedstylesheets/shadowrootadoptedstylesheets-async-fetch-mutation-remove-middle.html` | testharness | cascade | translate |
| `shadow-dom/declarative/tentative/shadowrootadoptedstylesheets/shadowrootadoptedstylesheets-async-fetch-mutation-replacesync.html` | testharness | cascade | translate |
| `shadow-dom/declarative/tentative/shadowrootadoptedstylesheets/shadowrootadoptedstylesheets-async-fetch-ordering.html` | testharness | cascade | translate |
| `shadow-dom/declarative/tentative/shadowrootadoptedstylesheets/shadowrootadoptedstylesheets-async-fetch-shared.html` | testharness | cascade | translate |
| `shadow-dom/declarative/tentative/shadowrootadoptedstylesheets/shadowrootadoptedstylesheets-async-fetch.html` | testharness | cascade | translate |
| `shadow-dom/declarative/tentative/shadowrootadoptedstylesheets/shadowrootadoptedstylesheets-basic.html` | testharness | cascade | translate |
| `shadow-dom/declarative/tentative/shadowrootadoptedstylesheets/shadowrootadoptedstylesheets-clonenode-async-fetch.html` | testharness | serialization | translate |
| `shadow-dom/declarative/tentative/shadowrootadoptedstylesheets/shadowrootadoptedstylesheets-clonenode.html` | testharness | serialization | translate |
| `shadow-dom/declarative/tentative/shadowrootadoptedstylesheets/shadowrootadoptedstylesheets-document-parse-crash.html` | crashtest | cascade | translate |
| `shadow-dom/declarative/tentative/shadowrootadoptedstylesheets/shadowrootadoptedstylesheets-fetched-module.html` | testharness | cascade | translate |
| `shadow-dom/declarative/tentative/shadowrootadoptedstylesheets/shadowrootadoptedstylesheets-idl-absent-and-empty.html` | testharness | cascade | translate |
| `shadow-dom/declarative/tentative/shadowrootadoptedstylesheets/shadowrootadoptedstylesheets-idl-feature-detection.html` | testharness | js-language | script |
| `shadow-dom/declarative/tentative/shadowrootadoptedstylesheets/shadowrootadoptedstylesheets-idl-reflection.html` | testharness | cascade | translate |
| `shadow-dom/declarative/tentative/shadowrootadoptedstylesheets/shadowrootadoptedstylesheets-invalid-specifier.html` | testharness | cascade | translate |
| `shadow-dom/declarative/tentative/shadowrootadoptedstylesheets/shadowrootadoptedstylesheets-modulepreload-async.html` | testharness | cascade | translate |
| `shadow-dom/declarative/tentative/shadowrootadoptedstylesheets/shadowrootadoptedstylesheets-modulepreload-basic.html` | testharness | cascade | translate |
| `shadow-dom/declarative/tentative/shadowrootadoptedstylesheets/shadowrootadoptedstylesheets-modulepreload-failure.html` | testharness | cascade | translate |
| `shadow-dom/declarative/tentative/shadowrootadoptedstylesheets/shadowrootadoptedstylesheets-modulepreload-identity.html` | testharness | cascade | translate |
| `shadow-dom/declarative/tentative/shadowrootadoptedstylesheets/shadowrootadoptedstylesheets-modulepreload-nested.html` | testharness | cascade | translate |
| `shadow-dom/declarative/tentative/shadowrootadoptedstylesheets/shadowrootadoptedstylesheets-modulepreload-ordering.html` | testharness | cascade | translate |
| `shadow-dom/declarative/tentative/shadowrootadoptedstylesheets/shadowrootadoptedstylesheets-modulepreload-shared.html` | testharness | cascade | translate |
| `shadow-dom/declarative/tentative/shadowrootadoptedstylesheets/shadowrootadoptedstylesheets-multiple.html` | testharness | cascade | translate |
| `shadow-dom/declarative/tentative/shadowrootadoptedstylesheets/shadowrootadoptedstylesheets-nested-async.html` | testharness | cascade | translate |
| `shadow-dom/declarative/tentative/shadowrootadoptedstylesheets/shadowrootadoptedstylesheets-nested-sync.html` | testharness | cascade | translate |
| `shadow-dom/declarative/tentative/shadowrootadoptedstylesheets/shadowrootadoptedstylesheets-placeholder-identity.html` | testharness | cascade | translate |
| `shadow-dom/declarative/tentative/shadowrootadoptedstylesheets/shadowrootadoptedstylesheets-same-document.html` | testharness | cascade | translate |
| `shadow-dom/declarative/tentative/shadowrootadoptedstylesheets/shadowrootadoptedstylesheets-serialization.html` | testharness | serialization | translate |

### `shadow-dom (top level)`

| File | Kind | Area | Class |
|---|---|---|---|
| `shadow-dom/directionality-001.tentative.html` (ref `directionality-001-ref.html`) | reftest | rendering | translate |
| `shadow-dom/directionality-002.tentative.html` (ref `directionality-002-ref.html`) | reftest | rendering | translate |
| `shadow-dom/directionality-003-crash.html` | crashtest | cascade | runnable |
| `shadow-dom/dragenter-related-target.html` | testharness | events | translate |
| `shadow-dom/dragleave-related-target.html` | testharness | events | translate |
| `shadow-dom/event-composed-path-after-dom-mutation.html` | testharness | events | translate |
| `shadow-dom/event-composed-path-with-related-target.html` | testharness | events | translate |
| `shadow-dom/event-composed-path.html` | testharness | events | translate |
| `shadow-dom/event-composed.html` | testharness | events | translate |
| `shadow-dom/event-dispatch-order.tentative.html` | testharness | events | translate |
| `shadow-dom/event-inside-shadow-tree.html` | testharness | events | translate |
| `shadow-dom/event-inside-slotted-node.html` | testharness | cascade | translate |
| `shadow-dom/event-on-pseudo-element-crash.html` | crashtest | cascade | runnable |
| `shadow-dom/event-post-dispatch-listenerless.html` | testharness | events | translate |
| `shadow-dom/event-post-dispatch-no-listeners.html` | testharness | events | translate |
| `shadow-dom/event-post-dispatch.html` | testharness | events | translate |
| `shadow-dom/event-with-related-target.html` | testharness | events | translate |
| `shadow-dom/execcommand-insertList-in-shadow.html` | testharness | rendering | translate |

### `shadow-dom/focus-navigation`

| File | Kind | Area | Class |
|---|---|---|---|
| `shadow-dom/focus-navigation/delegatesFocus-highlight-sibling.html` | testharness | rendering | translate |
| `shadow-dom/focus-navigation/focus-navigation-slot-fallback-default-tabindex.html` | testharness | focus | translate |
| `shadow-dom/focus-navigation/focus-navigation-slot-fallback.html` | testharness | focus | translate |
| `shadow-dom/focus-navigation/focus-navigation-slot-nested-2levels.html` | testharness | focus | translate |
| `shadow-dom/focus-navigation/focus-navigation-slot-nested-delegatesFocus.html` | testharness | focus | translate |
| `shadow-dom/focus-navigation/focus-navigation-slot-nested-fallback.html` | testharness | focus | translate |
| `shadow-dom/focus-navigation/focus-navigation-slot-nested.html` | testharness | focus | translate |
| `shadow-dom/focus-navigation/focus-navigation-slot-shadow-in-fallback.html` | testharness | focus | translate |
| `shadow-dom/focus-navigation/focus-navigation-slot-shadow-in-slot.html` | testharness | focus | translate |
| `shadow-dom/focus-navigation/focus-navigation-slot-with-tabindex.html` | testharness | focus | translate |
| `shadow-dom/focus-navigation/focus-navigation-slots-in-slot.html` | testharness | focus | translate |
| `shadow-dom/focus-navigation/focus-navigation-slots.html` | testharness | focus | translate |
| `shadow-dom/focus-navigation/focus-navigation-web-component-radio.html` | testharness | focus | translate |
| `shadow-dom/focus-navigation/focus-navigation-with-delegatesFocus.html` | testharness | focus | translate |
| `shadow-dom/focus-navigation/focus-navigation.html` | testharness | focus | translate |
| `shadow-dom/focus-navigation/focus-negative-tabindex-at-end-of-shadow-tree.html` | testharness | focus | translate |
| `shadow-dom/focus-navigation/focus-nested-slots.html` | testharness | focus | translate |
| `shadow-dom/focus-navigation/focus-reverse-unassignable-slot.html` | testharness | focus | translate |
| `shadow-dom/focus-navigation/focus-reverse-unassigned-slot.html` | testharness | focus | translate |
| `shadow-dom/focus-navigation/focus-unassignable-slot.html` | testharness | focus | translate |
| `shadow-dom/focus-navigation/focus-with-negative-index.html` | testharness | focus | translate |
| `shadow-dom/focus-navigation/menu/tentative/focus-menu-elements.html` | testharness | rendering | translate |
| `shadow-dom/focus-navigation/reading-flow/grid-lanes-column-reading-flow-014.html` | testharness | rendering | translate |
| `shadow-dom/focus-navigation/reading-flow/grid-lanes-column-reading-flow-015.html` | testharness | rendering | translate |
| `shadow-dom/focus-navigation/reading-flow/grid-lanes-column-reading-flow-016.html` | testharness | rendering | translate |
| `shadow-dom/focus-navigation/reading-flow/grid-lanes-column-reading-flow-017.html` | testharness | rendering | translate |
| `shadow-dom/focus-navigation/reading-flow/grid-lanes-column-reading-flow-018.html` | testharness | rendering | translate |
| `shadow-dom/focus-navigation/reading-flow/grid-lanes-column-reading-flow-019.html` | testharness | rendering | translate |
| `shadow-dom/focus-navigation/reading-flow/grid-lanes-column-reading-flow-020.html` | testharness | rendering | translate |
| `shadow-dom/focus-navigation/reading-flow/grid-lanes-column-reading-flow-021.html` | testharness | rendering | translate |
| `shadow-dom/focus-navigation/reading-flow/grid-lanes-row-reading-flow-005.html` | testharness | rendering | translate |
| `shadow-dom/focus-navigation/reading-flow/grid-lanes-row-reading-flow-006.html` | testharness | rendering | translate |
| `shadow-dom/focus-navigation/reading-flow/grid-lanes-row-reading-flow-007.html` | testharness | rendering | translate |
| `shadow-dom/focus-navigation/reading-flow/grid-lanes-row-reading-flow-008.html` | testharness | rendering | translate |
| `shadow-dom/focus-navigation/reading-flow/grid-lanes-row-reading-flow-009.html` | testharness | rendering | translate |
| `shadow-dom/focus-navigation/reading-flow/grid-lanes-row-reading-flow-010.html` | testharness | rendering | translate |
| `shadow-dom/focus-navigation/reading-flow/grid-lanes-row-reading-flow-011.html` | testharness | rendering | translate |
| `shadow-dom/focus-navigation/reading-flow/tentative/carousel-grid-order.html` | testharness | rendering | translate |
| `shadow-dom/focus-navigation/reading-flow/tentative/flex-flow.html` | testharness | rendering | translate |
| `shadow-dom/focus-navigation/reading-flow/tentative/flex-visual-fragmentation.html` | testharness | rendering | translate |
| `shadow-dom/focus-navigation/reading-flow/tentative/flex-visual-order.html` | testharness | rendering | translate |
| `shadow-dom/focus-navigation/reading-flow/tentative/flex-visual-wrapped-fragmentation.html` | testharness | rendering | translate |
| `shadow-dom/focus-navigation/reading-flow/tentative/grid-auto-flow-reading-order.html` | testharness | rendering | translate |
| `shadow-dom/focus-navigation/reading-flow/tentative/grid-columns-fragmentation.html` | testharness | rendering | translate |
| `shadow-dom/focus-navigation/reading-flow/tentative/grid-columns.html` | testharness | rendering | translate |
| `shadow-dom/focus-navigation/reading-flow/tentative/grid-lanes-column-reading-flow-001.html` | testharness | rendering | translate |
| `shadow-dom/focus-navigation/reading-flow/tentative/grid-lanes-column-reading-flow-002.html` | testharness | rendering | translate |
| `shadow-dom/focus-navigation/reading-flow/tentative/grid-lanes-column-reading-flow-003.html` | testharness | rendering | translate |
| `shadow-dom/focus-navigation/reading-flow/tentative/grid-lanes-column-reading-flow-004.html` | testharness | rendering | translate |
| `shadow-dom/focus-navigation/reading-flow/tentative/grid-lanes-column-reading-flow-006.html` | testharness | rendering | translate |
| `shadow-dom/focus-navigation/reading-flow/tentative/grid-lanes-column-reading-flow-007.html` | testharness | rendering | translate |
| `shadow-dom/focus-navigation/reading-flow/tentative/grid-lanes-column-reading-flow-008.html` | testharness | rendering | translate |
| `shadow-dom/focus-navigation/reading-flow/tentative/grid-lanes-column-reading-flow-010.html` | testharness | rendering | translate |
| `shadow-dom/focus-navigation/reading-flow/tentative/grid-lanes-column-reading-flow-011.html` | testharness | rendering | translate |
| `shadow-dom/focus-navigation/reading-flow/tentative/grid-lanes-column-reading-flow-012.html` | testharness | rendering | translate |
| `shadow-dom/focus-navigation/reading-flow/tentative/grid-lanes-column-reading-flow-013.html` | testharness | rendering | translate |
| `shadow-dom/focus-navigation/reading-flow/tentative/grid-lanes-row-reading-flow-001.html` | testharness | rendering | translate |
| `shadow-dom/focus-navigation/reading-flow/tentative/grid-lanes-row-reading-flow-002.html` | testharness | rendering | translate |
| `shadow-dom/focus-navigation/reading-flow/tentative/grid-lanes-row-reading-flow-003.html` | testharness | rendering | translate |
| `shadow-dom/focus-navigation/reading-flow/tentative/grid-lanes-row-reading-flow-004.html` | testharness | rendering | translate |
| `shadow-dom/focus-navigation/reading-flow/tentative/grid-order-across-scopes.html` | testharness | rendering | translate |
| `shadow-dom/focus-navigation/reading-flow/tentative/grid-order-on-shadow-host.html` | testharness | rendering | translate |
| `shadow-dom/focus-navigation/reading-flow/tentative/grid-order-pseudo-elements.html` | testharness | rendering | translate |
| `shadow-dom/focus-navigation/reading-flow/tentative/grid-order-with-display-contents.html` | testharness | rendering | translate |
| `shadow-dom/focus-navigation/reading-flow/tentative/grid-order-with-iframe.html` | testharness | rendering | translate |
| `shadow-dom/focus-navigation/reading-flow/tentative/grid-order-with-nested-grids.html` | testharness | rendering | translate |
| `shadow-dom/focus-navigation/reading-flow/tentative/grid-order-with-popover.html` | testharness | rendering | translate |
| `shadow-dom/focus-navigation/reading-flow/tentative/grid-order-with-position-absolute.html` | testharness | rendering | translate |
| `shadow-dom/focus-navigation/reading-flow/tentative/grid-order-with-position-fixed.html` | testharness | rendering | translate |
| `shadow-dom/focus-navigation/reading-flow/tentative/grid-order-with-slots.html` | testharness | rendering | translate |
| `shadow-dom/focus-navigation/reading-flow/tentative/grid-order.html` | testharness | rendering | translate |
| `shadow-dom/focus-navigation/reading-flow/tentative/grid-rows.html` | testharness | rendering | translate |
| `shadow-dom/focus-navigation/reading-flow/tentative/normal.html` | testharness | rendering | translate |
| `shadow-dom/focus-navigation/reading-flow/tentative/source-order-invalid.html` | testharness | rendering | translate |
| `shadow-dom/focus-navigation/reading-flow/tentative/source-order-valid.html` | testharness | rendering | translate |
| `shadow-dom/focus-navigation/tentative/focus-navigation-scroller-delegatesFocus.html` | testharness | rendering | translate |
| `shadow-dom/focus-navigation/tentative/focus-navigation-scroller-interactive-child.html` | testharness | rendering | translate |
| `shadow-dom/focus-navigation/tentative/focus-navigation-scroller-tabindex.html` | testharness | rendering | translate |
| `shadow-dom/focus-navigation/tentative/focus-scroller-layout-update.html` | testharness | rendering | translate |

### `shadow-dom (top level)`

| File | Kind | Area | Class |
|---|---|---|---|
| `shadow-dom/focus-within-shadow.html` | testharness | focus | translate |

### `shadow-dom/focus`

| File | Kind | Area | Class |
|---|---|---|---|
| `shadow-dom/focus/DocumentOrShadowRoot-activeElement.html` | testharness | focus | translate |
| `shadow-dom/focus/ShadowRoot-delegatesFocus.html` | testharness | focus | translate |
| `shadow-dom/focus/blur-on-shadow-host-delegatesFocus.html` | testharness | focus | translate |
| `shadow-dom/focus/click-focus-delegatesFocus-click.html` | testharness | focus | translate |
| `shadow-dom/focus/click-focus-delegatesFocus-tabindex-varies.html` | testharness | focus | translate |
| `shadow-dom/focus/click-focus-delegatesFocus-tabindex-zero.html` | testharness | focus | translate |
| `shadow-dom/focus/click-focus-slot-ancestor.html` | testharness | rendering | translate |
| `shadow-dom/focus/delegatesFocus-tabindex-change.html` | testharness | focus | translate |
| `shadow-dom/focus/focus-autofocus.html` | testharness | focus | translate |
| `shadow-dom/focus/focus-click-on-shadow-host.html` | testharness | rendering | translate |
| `shadow-dom/focus/focus-method-delegatesFocus-nested-browsing-context.html` | testharness | rendering | translate |
| `shadow-dom/focus/focus-method-delegatesFocus.html` | testharness | focus | translate |
| `shadow-dom/focus/focus-method-with-delegatesFocus.html` | testharness | focus | translate |
| `shadow-dom/focus/focus-preserved-on-slot-reorder.html` | testharness | focus | translate |
| `shadow-dom/focus/focus-pseudo-matches-on-shadow-host.html` | testharness | cascade | translate |
| `shadow-dom/focus/focus-pseudo-on-shadow-host-1.html` (ref `/css/reference/ref-filled-green-100px-square.xht`) | reftest | rendering | translate |
| `shadow-dom/focus/focus-pseudo-on-shadow-host-2.html` (ref `/css/reference/ref-filled-green-100px-square.xht`) | reftest | rendering | translate |
| `shadow-dom/focus/focus-pseudo-on-shadow-host-3.html` (ref `/css/reference/ref-filled-green-100px-square.xht`) | reftest | rendering | translate |
| `shadow-dom/focus/focus-scroll-under-delegatesFocus.html` | testharness | rendering | translate |
| `shadow-dom/focus/focus-selector-delegatesFocus.html` | testharness | cascade | translate |
| `shadow-dom/focus/focus-shadowhost-display-none.html` | testharness | rendering | translate |
| `shadow-dom/focus/focus-slot-box-generated-tabindex-0.html` | testharness | rendering | translate |
| `shadow-dom/focus/focus-tab-on-shadow-host.html` | testharness | rendering | translate |
| `shadow-dom/focus/focus-tabindex-order-shadow-negative-delegatesFocus.html` | testharness | focus | translate |
| `shadow-dom/focus/focus-tabindex-order-shadow-negative.html` | testharness | focus | translate |
| `shadow-dom/focus/focus-tabindex-order-shadow-slot-one.html` | testharness | focus | translate |
| `shadow-dom/focus/focus-tabindex-order-shadow-varying-delegatesFocus.html` | testharness | focus | translate |
| `shadow-dom/focus/focus-tabindex-order-shadow-varying-tabindex-2.html` | testharness | focus | translate |
| `shadow-dom/focus/focus-tabindex-order-shadow-varying-tabindex-3.html` | testharness | focus | translate |
| `shadow-dom/focus/focus-tabindex-order-shadow-varying-tabindex.html` | testharness | focus | translate |
| `shadow-dom/focus/focus-tabindex-order-shadow-zero-delegatesFocus.html` | testharness | focus | translate |
| `shadow-dom/focus/focus-tabindex-order-shadow-zero-host-negative.html` | testharness | focus | translate |
| `shadow-dom/focus/focus-tabindex-order-shadow-zero-host-not-set-scrollable.html` | testharness | focus | translate |
| `shadow-dom/focus/focus-tabindex-order-shadow-zero-host-not-set.html` | testharness | focus | translate |
| `shadow-dom/focus/focus-tabindex-order-shadow-zero-host-one.html` | testharness | focus | translate |
| `shadow-dom/focus/focus-tabindex-order-shadow-zero-host-scrollable.html` | testharness | focus | translate |
| `shadow-dom/focus/focus-tabindex-order-shadow-zero.html` | testharness | focus | translate |
| `shadow-dom/focus/text-selection-with-delegatesFocus-on-slotted-content.html` | testharness | rendering | translate |
| `shadow-dom/focus/text-selection-with-delegatesFocus-text-control.html` | testharness | rendering | translate |
| `shadow-dom/focus/text-selection-with-delegatesFocus.html` | testharness | rendering | translate |

### `shadow-dom (top level)`

| File | Kind | Area | Class |
|---|---|---|---|
| `shadow-dom/form-control-form-attribute.html` | testharness | dom-model | translate |
| `shadow-dom/getElementById-dynamic-001.html` | testharness | mutation | translate |
| `shadow-dom/getElementById-dynamic-002.html` | testharness | mutation | translate |
| `shadow-dom/historical.html` | testharness | dom-model | translate |
| `shadow-dom/host-with-namespace.xhtml` | testharness | dom-model | translate |
| `shadow-dom/imperative-slot-api-crash.html` | crashtest | mutation | translate |
| `shadow-dom/imperative-slot-api-cross-shadow-root.html` | testharness | rendering | translate |
| `shadow-dom/imperative-slot-api-disconnected.html` | testharness | mutation | translate |
| `shadow-dom/imperative-slot-api-slotchange.html` | testharness | events | translate |
| `shadow-dom/imperative-slot-api.html` | testharness | mutation | translate |
| `shadow-dom/imperative-slot-assign-not-slotable-crash.html` | crashtest | mutation | translate |
| `shadow-dom/imperative-slot-fallback-clear.html` | testharness | rendering | translate |
| `shadow-dom/imperative-slot-initial-fallback.html` | testharness | rendering | translate |
| `shadow-dom/imperative-slot-layout-invalidation-001.html` (ref `imperative-slot-layout-invalidation-001-ref.html`) | reftest | rendering | translate |
| `shadow-dom/innerHTML-setter.xhtml` | testharness | serialization | translate |
| `shadow-dom/input-element-list.html` | testharness | dom-model | translate |
| `shadow-dom/input-type-radio.html` | testharness | dom-model | translate |
| `shadow-dom/inserting-fragment-under-shadow-host.html` | testharness | mutation | translate |
| `shadow-dom/invalidate-shadow-dom-crash.html` | crashtest | cascade | translate |
| `shadow-dom/invalidate-sibling-different-slots.html` (ref `invalidate-sibling-different-slots-ref.html`) | reftest | rendering | translate |
| `shadow-dom/layout-slot-no-longer-assigned.html` (ref `reference/empty.html`) | reftest | rendering | translate |
| `shadow-dom/layout-slot-no-longer-fallback.html` (ref `reference/empty.html`) | reftest | rendering | translate |

### `shadow-dom/leaktests`

| File | Kind | Area | Class |
|---|---|---|---|
| `shadow-dom/leaktests/get-elements.html` | testharness | js-language | script |
| `shadow-dom/leaktests/html-collection.html` | testharness | js-language | script |
| `shadow-dom/leaktests/selection.html` | testharness | js-language | script |
| `shadow-dom/leaktests/window-frames.html` | testharness | js-language | script |

### `shadow-dom (top level)`

| File | Kind | Area | Class |
|---|---|---|---|
| `shadow-dom/manual-slot-assignment-no-wrong-unassign.html` (ref `manual-slot-assignment-no-wrong-unassign-ref.html`) | reftest | rendering | translate |
| `shadow-dom/nested-hover-pseudo-class-removal.html` (ref `/css/reference/ref-filled-green-100px-square.xht`) | reftest | rendering | translate |
| `shadow-dom/nested-slot-remove-crash.html` | crashtest | rendering | translate |
| `shadow-dom/offsetParent-across-shadow-boundaries.html` | testharness | rendering | translate |
| `shadow-dom/offsetTop-offsetLeft-across-shadow-boundaries.html` | testharness | rendering | translate |

### `shadow-dom/reference-target`

| File | Kind | Area | Class |
|---|---|---|---|
| `shadow-dom/reference-target/tentative/aria-labelledby.html` | testharness | a11y | translate |
| `shadow-dom/reference-target/tentative/commandfor.html` | testharness | a11y | translate |
| `shadow-dom/reference-target/tentative/dom-mutation.html` | testharness | a11y | translate |
| `shadow-dom/reference-target/tentative/event-path.html` | testharness | a11y | translate |
| `shadow-dom/reference-target/tentative/form.html` | testharness | a11y | translate |
| `shadow-dom/reference-target/tentative/gethtml-serialization.html` | testharness | custom-elements | translate |
| `shadow-dom/reference-target/tentative/interestfor.tentative.html` | testharness | a11y | translate |
| `shadow-dom/reference-target/tentative/label-descendant.html` | testharness | a11y | translate |
| `shadow-dom/reference-target/tentative/label-for.html` | testharness | a11y | translate |
| `shadow-dom/reference-target/tentative/label-lifetime.html` | testharness | a11y | translate |
| `shadow-dom/reference-target/tentative/popovertarget.html` | testharness | a11y | translate |
| `shadow-dom/reference-target/tentative/property-reflection-idl-setters.html` | testharness | a11y | translate |
| `shadow-dom/reference-target/tentative/property-reflection-imperative-setup.html` | testharness | a11y | translate |
| `shadow-dom/reference-target/tentative/property-reflection.html` | testharness | a11y | translate |
| `shadow-dom/reference-target/tentative/reference-target-basics.html` | testharness | a11y | translate |
| `shadow-dom/reference-target/tentative/shadowrootreferencetarget-idl-reflection.html` | testharness | a11y | translate |

### `shadow-dom (top level)`

| File | Kind | Area | Class |
|---|---|---|---|
| `shadow-dom/restyle-on-disconnected-child-after-attach-crash.html` | crashtest | cascade | translate |
| `shadow-dom/scroll-restore-shadow.html` | testharness | rendering | translate |
| `shadow-dom/scroll-to-the-fragment-in-shadow-tree.html` | testharness | rendering | translate |
| `shadow-dom/shadow-host-child-restyle-crash.html` | crashtest | cascade | translate |
| `shadow-dom/shadow-root-clonable.html` | testharness | dom-model | translate |
| `shadow-dom/shadow-style-invalidation-vw-units.html` (ref `shadow-style-invalidation-vw-units-ref.html`) | reftest | rendering | translate |
| `shadow-dom/slot-dir-attach-child-crash.html` | crashtest | mutation | translate |
| `shadow-dom/slot-dir-attach-child-details-crash.html` | crashtest | mutation | translate |
| `shadow-dom/slot-dir-attach-child-meter-crash.html` | crashtest | mutation | translate |
| `shadow-dom/slot-dir-attach-child-progress-crash.html` | crashtest | mutation | translate |
| `shadow-dom/slot-dir-attach-child-textarea-crash.html` | crashtest | mutation | translate |
| `shadow-dom/slot-fallback-content-001.html` (ref `slot-fallback-content-001-ref.html`) | reftest | rendering | translate |
| `shadow-dom/slot-fallback-content-002.html` (ref `slot-fallback-content-002-ref.html`) | reftest | rendering | translate |
| `shadow-dom/slot-fallback-content-003.html` (ref `slot-fallback-content-003-ref.html`) | reftest | rendering | translate |
| `shadow-dom/slot-fallback-content-004.html` (ref `slot-fallback-content-004-ref.html`) | reftest | rendering | translate |
| `shadow-dom/slot-fallback-content-005.html` (ref `slot-fallback-content-005-ref.html`) | reftest | rendering | translate |
| `shadow-dom/slot-fallback-content-006.html` (ref `slot-fallback-content-006-ref.html`) | reftest | rendering | translate |
| `shadow-dom/slot-fallback-content-007.html` (ref `slot-fallback-content-007-ref.html`) | reftest | rendering | translate |
| `shadow-dom/slot-fallback-content-008.html` (ref `slot-fallback-content-008-ref.html`) | reftest | rendering | translate |
| `shadow-dom/slot-reconciliation-at-node-removal.html` | testharness | dom-model | translate |
| `shadow-dom/slot-with-slottable-slot-in-display-none-subtree-crash.html` | crashtest | rendering | translate |
| `shadow-dom/slotchange-customelements.html` | testharness | custom-elements | translate |
| `shadow-dom/slotchange-event.html` | testharness | mutation-observer | translate |
| `shadow-dom/slotchange.html` | testharness | events | translate |
| `shadow-dom/slots-fallback-in-document.html` | testharness | dom-model | translate |
| `shadow-dom/slots-fallback.html` | testharness | dom-model | translate |
| `shadow-dom/slots-outside-shadow-dom.html` | testharness | dom-model | translate |
| `shadow-dom/slots.html` | testharness | dom-model | translate |
| `shadow-dom/touch-event-retargeting-leak.html` | testharness | events | translate |

### `shadow-dom/untriaged`

| File | Kind | Area | Class |
|---|---|---|---|
| `shadow-dom/untriaged/elements-and-dom-objects/extensions-to-element-interface/attributes/test-006.html` | testharness | dom-model | translate |
| `shadow-dom/untriaged/elements-and-dom-objects/extensions-to-element-interface/methods/test-001.html` | testharness | dom-model | translate |
| `shadow-dom/untriaged/elements-and-dom-objects/extensions-to-element-interface/methods/test-002.html` | testharness | rendering | translate |
| `shadow-dom/untriaged/elements-and-dom-objects/shadowroot-object/shadowroot-attributes/activeElement-confirm-return-null.html` | testharness | focus | translate |
| `shadow-dom/untriaged/elements-and-dom-objects/shadowroot-object/shadowroot-attributes/test-007.html` | testharness | focus | translate |
| `shadow-dom/untriaged/elements-and-dom-objects/shadowroot-object/shadowroot-attributes/test-009.html` | testharness | dom-model | translate |
| `shadow-dom/untriaged/elements-and-dom-objects/shadowroot-object/shadowroot-attributes/test-010.html` | testharness | dom-model | translate |
| `shadow-dom/untriaged/elements-and-dom-objects/shadowroot-object/shadowroot-attributes/test-011.html` | testharness | dom-model | translate |
| `shadow-dom/untriaged/elements-and-dom-objects/shadowroot-object/shadowroot-attributes/test-012.html` | testharness | dom-model | translate |
| `shadow-dom/untriaged/elements-and-dom-objects/shadowroot-object/shadowroot-attributes/test-013.html` | testharness | dom-model | translate |
| `shadow-dom/untriaged/elements-and-dom-objects/shadowroot-object/shadowroot-methods/test-001.html` | testharness | dom-model | translate |
| `shadow-dom/untriaged/elements-and-dom-objects/shadowroot-object/shadowroot-methods/test-004.html` | testharness | rendering | translate |
| `shadow-dom/untriaged/elements-and-dom-objects/shadowroot-object/shadowroot-methods/test-006.html` | testharness | rendering | translate |
| `shadow-dom/untriaged/elements-and-dom-objects/shadowroot-object/shadowroot-methods/test-007.html` | testharness | rendering | translate |
| `shadow-dom/untriaged/elements-and-dom-objects/shadowroot-object/shadowroot-methods/test-010.html` | testharness | dom-model | translate |
| `shadow-dom/untriaged/events/event-dispatch/test-002.html` | testharness | events | translate |
| `shadow-dom/untriaged/events/event-dispatch/test-003.html` | testharness | events | translate |
| `shadow-dom/untriaged/events/event-retargeting/test-001.html` | testharness | events | translate |
| `shadow-dom/untriaged/events/event-retargeting/test-003.html` | testharness | events | translate |
| `shadow-dom/untriaged/events/retargeting-focus-events/test-001.html` | testharness | focus | translate |
| `shadow-dom/untriaged/events/retargeting-focus-events/test-002.html` | testharness | focus | translate |
| `shadow-dom/untriaged/events/retargeting-focus-events/test-003.html` | testharness | focus | translate |
| `shadow-dom/untriaged/events/retargeting-relatedtarget/test-001.html` | testharness | focus | translate |
| `shadow-dom/untriaged/events/retargeting-relatedtarget/test-002.html` | testharness | focus | translate |
| `shadow-dom/untriaged/events/retargeting-relatedtarget/test-003.html` | testharness | focus | translate |
| `shadow-dom/untriaged/events/test-001.html` | testharness | events | translate |
| `shadow-dom/untriaged/html-elements-in-shadow-trees/html-forms/test-001.html` | testharness | a11y | translate |
| `shadow-dom/untriaged/html-elements-in-shadow-trees/html-forms/test-002.html` | testharness | a11y | translate |
| `shadow-dom/untriaged/html-elements-in-shadow-trees/html-forms/test-003.html` | testharness | dom-model | translate |
| `shadow-dom/untriaged/html-elements-in-shadow-trees/inert-html-elements/test-001.html` | testharness | dom-model | translate |
| `shadow-dom/untriaged/html-elements-in-shadow-trees/inert-html-elements/test-002.html` | testharness | dom-model | translate |
| `shadow-dom/untriaged/shadow-trees/nested-shadow-trees/nested_tree_reftest.html` (ref `nested_tree_reftest-ref.html`) | reftest | rendering | translate |
| `shadow-dom/untriaged/shadow-trees/reprojection/reprojection-001.html` (ref `reprojection-001-ref.html`) | reftest | rendering | translate |
| `shadow-dom/untriaged/shadow-trees/shadow-root-001.html` (ref `shadow-root-001-ref.html`) | reftest | rendering | translate |
| `shadow-dom/untriaged/shadow-trees/shadow-root-002.html` (ref `shadow-root-002-ref.html`) | reftest | rendering | translate |
| `shadow-dom/untriaged/shadow-trees/upper-boundary-encapsulation/dom-tree-accessors-001.html` | testharness | a11y | translate |
| `shadow-dom/untriaged/shadow-trees/upper-boundary-encapsulation/dom-tree-accessors-002.html` | testharness | a11y | translate |
| `shadow-dom/untriaged/shadow-trees/upper-boundary-encapsulation/ownerdocument-001.html` | testharness | dom-model | translate |
| `shadow-dom/untriaged/shadow-trees/upper-boundary-encapsulation/ownerdocument-002.html` | testharness | dom-model | translate |
| `shadow-dom/untriaged/shadow-trees/upper-boundary-encapsulation/selectors-api-001.html` | testharness | cascade | translate |
| `shadow-dom/untriaged/shadow-trees/upper-boundary-encapsulation/selectors-api-002.html` | testharness | cascade | translate |
| `shadow-dom/untriaged/shadow-trees/upper-boundary-encapsulation/shadow-root-001.html` | testharness | dom-model | translate |
| `shadow-dom/untriaged/shadow-trees/upper-boundary-encapsulation/test-005.html` | testharness | a11y | translate |
| `shadow-dom/untriaged/shadow-trees/upper-boundary-encapsulation/test-007.html` | testharness | a11y | translate |
| `shadow-dom/untriaged/shadow-trees/upper-boundary-encapsulation/test-009.html` | testharness | a11y | translate |
| `shadow-dom/untriaged/shadow-trees/upper-boundary-encapsulation/test-011.html` | testharness | a11y | translate |
| `shadow-dom/untriaged/shadow-trees/upper-boundary-encapsulation/window-named-properties-001.html` | testharness | a11y | translate |
| `shadow-dom/untriaged/shadow-trees/upper-boundary-encapsulation/window-named-properties-002.html` | testharness | a11y | translate |
| `shadow-dom/untriaged/shadow-trees/upper-boundary-encapsulation/window-named-properties-003.html` | testharness | a11y | translate |
| `shadow-dom/untriaged/styles/not-apply-in-shadow-root-001.html` (ref `not-apply-in-shadow-root-001-ref.html`) | reftest | rendering | translate |
| `shadow-dom/untriaged/styles/test-001.html` | testharness | rendering | translate |
| `shadow-dom/untriaged/styles/test-003.html` | testharness | a11y | translate |
| `shadow-dom/untriaged/styles/test-005.html` | testharness | rendering | translate |
| `shadow-dom/untriaged/styles/test-008.html` | testharness | rendering | translate |
| `shadow-dom/untriaged/user-interaction/active-element/test-001.html` | testharness | focus | translate |
| `shadow-dom/untriaged/user-interaction/active-element/test-002.html` | testharness | focus | translate |
| `shadow-dom/untriaged/user-interaction/editing/inheritance-of-content-editable-001.html` | testharness | dom-model | translate |
| `shadow-dom/untriaged/user-interaction/ranges-and-selections/test-001.html` | testharness | rendering | translate |
| `shadow-dom/untriaged/user-interaction/ranges-and-selections/test-002.html` | testharness | rendering | translate |

### `shadow-dom (top level)`

| File | Kind | Area | Class |
|---|---|---|---|
| `shadow-dom/user-agent-shadow-root-crash.html` | crashtest | mutation | runnable |
| `shadow-dom/wheel-event-related-target.html` | testharness | rendering | translate |

## Script-host run: the real test files

The translated tests above run the library directly. This section is the other half of the bar: the original `shadow-dom/` and `css/css-shadow/` files, run unchanged (testharness.js files, `reftest-wait` and script-dependent reftests) in a headless host that provides script, the DOM bindings and rendering on top of this library. Pinned commit `ffc4686d117de150daf1287809302e3edea82dc6`. Per-file results, with the layer that owns each failure and the reason, are in `testdata/wpt/shadow/script-host-expectations.tsv`.

| Directory | Files | Pass | Subtests | Subtests passing |
|---|---:|---:|---:|---:|
| `shadow-dom/` | 338 | 149 | 15,325 | 14,474 |
| `css/css-shadow/` | 168 | 135 | 366 | 310 |

A file passes when the harness completes and every subtest passes (reftests: the picture matches): 284 of 506 files. Failing files by the layer that owns the failure:

| Layer | shadow-dom | css/css-shadow | What it means |
|---|---:|---:|---|
| script bindings | 112 | 24 | the host lacks or mis-wires a script-facing API: iframes (31 files), reference-target IDL, `Element.part`, `getComputedStyle` of some pseudo-elements, animations, `ElementInternals.shadowRoot`, the declarative adopted style sheet specifier resolver (36 files). Where the library has the behaviour, a unit test in `tests/OneHtml.Tests/Shadow/ScriptHostRegressionTests.cs` shows it |
| rendering | 57 | 3 | needs layout, scrolling or painting (reading-flow order, offset geometry, animation sampling in computed style) |
| input driver | 19 | 2 | needs pointer or keyboard input, selection or focus movement from the host |
| test bug | 1 | 4 | excluded, see below |

No failing file is currently attributed to this library.

### Excluded as test bugs

- `css/css-shadow/has-slotted-functional-changing-00{1,2,3,4}.tentative.html` compare against `rgb(0, 0,  255)` with two spaces after the second comma. A computed colour serializes with single spaces (CSS Color 4 section 15.2), so the comparison cannot hold in any engine. Their intent, a slot restyling its siblings when its assigned nodes change, is covered by `Light_children_added_to_and_removed_from_the_host_restyle_has_slotted_dependents` in `ScriptHostRegressionTests`.
- `shadow-dom/imperative-slot-api-cross-shadow-root.html` was listed here until Chrome for Testing 156.0.8078.47 passed it (run as a black box with a minimal harness): it is not a test bug. The test expects `slotchange` on a slot that was assigned a node that is not a child of the slot's host. DOM 4.2.2.3 "assign slottables" signals only when the slot's list of assigned nodes differs, and "find slottables" for a manual slot keeps only nodes whose parent is the host, so by the text nothing is signalled; browsers signal the slot whenever its manually assigned nodes change, and so does this library (`HTMLSlotElement.assign`, `docs/shadow-dom.md`).

### Found by this run, fixed here

- A live restyle after a host's light children changed did not restyle what `:has-slotted` feeds through sibling and descendant combinators (`slot:not(:has-slotted) + p`). The restyle now compares the `:has-slotted` rules between the old and the new document (`docs/cascade.md`).
- Manually assigned nodes now survive adoption into another document and back (`docs/dom-node-model.md` section 6).
- A live query (`matches`, `querySelectorAll`) saw a stale list of manual assignments made after the previous query.
- A control's `form` attribute named a form even while the control was not connected; HTML 4.10.18.3 applies it only to a connected control (the lookup is in the control's own tree).
