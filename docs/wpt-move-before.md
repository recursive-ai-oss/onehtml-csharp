# web-platform-tests `dom/nodes/moveBefore/`: file by file

At commit `4ba49e1395967de03a9bbcf16ede12980e4d0545`. The DOM-level assertions are translated into C# in `tests/OneHtml.Tests/Mutation/WptMoveBeforeTests.cs` (the role test is in `tests/OneHtml.Accessibility.Tests/PatchedUpdateTests.cs`), with expectations from the DOM and HTML Standards. A test count is the number of `test()` calls in the source file (a crash test counts as one; `Node-moveBefore.html` includes the nine of `pre-insertion-validation-hierarchy.js`). The behaviour is described in `mutable-document.md`.

Totals: 265 tests in 106 files; 133 translated and passing; 45 known failures (frames, the parser's form association, default selectedness); the rest do not apply.

| File | Tests | Passing | Known failing | Note |
|---|---:|---:|---:|---|
| `Node-moveBefore.html` | 32 | 29 | 0 | The three not translated test JavaScript binding behaviour (non-Node arguments throw `TypeError`; `moveBefore` returns `undefined`, here the moved node) |
| `active-style-update.html` | 1 | 0 | 0 | Pointer hit testing: `:hover` and `:active` are what the host reports |
| `child-style-preserve.html` | 1 | 0 | 0 | Layout or rendering: the library has none |
| `chrome-338071841-crash.html` | 1 | 1 | 0 |  |
| `chrome-433696404-crash.html` | 1 | 1 | 0 |  |
| `chrome-573058979-crash.html` | 1 | 1 | 0 |  |
| `continue-css-animation-left.html` | 1 | 0 | 0 | Animations and transitions: the library has none |
| `continue-css-animation-transform.html` | 1 | 0 | 0 | Animations and transitions: the library has none |
| `continue-css-transition-left-pseudo.html` | 1 | 0 | 0 | Animations and transitions: the library has none |
| `continue-css-transition-left.html` | 1 | 0 | 0 | Animations and transitions: the library has none |
| `continue-css-transition-transform-pseudo.html` | 1 | 0 | 0 | Animations and transitions: the library has none |
| `continue-css-transition-transform.html` | 1 | 0 | 0 | Animations and transitions: the library has none |
| `css-animation-commit-styles.html` | 1 | 0 | 0 | Animations and transitions: the library has none |
| `css-transition-cross-document.html` | 1 | 0 | 1 | Needs an iframe or a child document: known failure until frames exist |
| `css-transition-cross-shadow.html` | 1 | 0 | 0 | Animations and transitions: the library has none |
| `css-transition-to-disconnected-document.html` | 1 | 0 | 0 | Animations and transitions: the library has none |
| `css-transition-trigger.html` | 1 | 0 | 0 | Animations and transitions: the library has none |
| `custom-element-move-reactions.html` | 7 | 7 | 0 |  |
| `dialog-moveBefore-shadow-root.html` | 7 | 7 | 0 |  |
| `fieldset-child-blur-event.html` | 1 | 1 | 0 |  |
| `fieldset-child-date-input-blur-event.html` | 1 | 0 | 0 | Layout or rendering: the library has none |
| `fire-focusin-focusout.html` | 5 | 3 | 0 | The other two expect focus fix-up after a rendering update |
| `focus-preserve-render-ref.html` | 1 | 0 | 0 | Layout or rendering: the library has none |
| `focus-preserve-render.html` | 1 | 0 | 0 | Layout or rendering: the library has none |
| `focus-preserve.html` | 5 | 2 | 0 | The other three expect focus fix-up after a rendering update, which is the host's |
| `focus-within.html` | 5 | 3 | 0 | The other two expect focus fix-up after a rendering update |
| `form-associated-custom-element-reset.html` | 4 | 4 | 0 |  |
| `form-owner-after-move.html` | 28 | 4 | 24 | The other 24 rely on the association the parser makes through its form element pointer, which the mutable document does not keep, many of them on `img`, which has no form owner here |
| `fullscreen-preserve-ancestor.html` | 1 | 0 | 1 | Needs an iframe or a child document: known failure until frames exist |
| `fullscreen-preserve-cross-origin-iframe-ancestor.html` | 1 | 0 | 1 | Needs an iframe or a child document: known failure until frames exist |
| `fullscreen-preserve-into-display-none.html` | 1 | 0 | 1 | Needs an iframe or a child document: known failure until frames exist |
| `fullscreen-preserve-nested-iframe-ancestor.html` | 2 | 0 | 2 | Needs an iframe or a child document: known failure until frames exist |
| `fullscreen-preserve-pending-request.html` | 1 | 0 | 1 | Needs an iframe or a child document: known failure until frames exist |
| `fullscreen-preserve.html` | 1 | 0 | 1 | Needs an iframe or a child document: known failure until frames exist |
| `hover-style-update.html` | 2 | 0 | 0 | Pointer hit testing: `:hover` and `:active` are what the host reports |
| `iframe-document-preserve.window.js` | 4 | 0 | 4 | Needs an iframe or a child document: known failure until frames exist |
| `input-moveBefore-crash.html` | 1 | 1 | 0 |  |
| `listed-form-element-reset.html` | 6 | 6 | 0 |  |
| `live-range-updates.html` | 3 | 3 | 0 |  |
| `modal-dialog.html` | 1 | 1 | 0 | The modal state is reported by the host |
| `moveBefore-as-flex-item.html` | 1 | 0 | 0 | Layout or rendering: the library has none |
| `moveBefore-child-list-selector-invalidation.html` | 9 | 9 | 0 |  |
| `moveBefore-custom-element-registry.html` | 4 | 4 | 0 |  |
| `moveBefore-dir-auto-shadow-host.html` | 2 | 1 | 0 | The other checks layout |
| `moveBefore-dir.html` | 1 | 1 | 0 |  |
| `moveBefore-disconnected-id-map.html` | 4 | 3 | 0 | The fourth reads named properties of `window` |
| `moveBefore-display-contents-detach.html` | 1 | 0 | 0 | Layout or rendering: the library has none |
| `moveBefore-display-lock-preserve.html` | 1 | 0 | 0 | Layout or rendering: the library has none |
| `moveBefore-first-letter-detach.html` | 3 | 0 | 0 | Layout or rendering: the library has none |
| `moveBefore-from-light-to-shadow.html` | 1 | 0 | 0 | Layout or rendering: the library has none |
| `moveBefore-id-map.html` | 4 | 3 | 0 | The fourth reads named properties of `window` |
| `moveBefore-iframe-crash.html` | 1 | 0 | 1 | Needs an iframe or a child document: known failure until frames exist |
| `moveBefore-image-map-crash.html` | 1 | 0 | 0 | Rendering crash regression, nothing observable in the DOM |
| `moveBefore-image-map.html` | 3 | 0 | 0 | Script execution or resource loading: the library does neither |
| `moveBefore-img-fallback-shadow-detach.html` | 1 | 0 | 0 | Layout or rendering: the library has none |
| `moveBefore-img-usemap-crash.html` | 1 | 0 | 0 | Rendering crash regression, nothing observable in the DOM |
| `moveBefore-input-list-target-inserted-crash.html` | 1 | 0 | 0 | Rendering crash regression, nothing observable in the DOM |
| `moveBefore-input-list-target-removed-crash.html` | 1 | 0 | 0 | Rendering crash regression, nothing observable in the DOM |
| `moveBefore-into-disconnecting-subtree-iframe.html` | 5 | 0 | 5 | Needs an iframe or a child document: known failure until frames exist |
| `moveBefore-into-display-none.html` | 1 | 0 | 0 | Layout or rendering: the library has none |
| `moveBefore-lang.html` | 1 | 1 | 0 |  |
| `moveBefore-legend-input-crash.html` | 1 | 0 | 0 | Rendering crash regression, nothing observable in the DOM |
| `moveBefore-legend-into-content-visibility-hidden.html` | 1 | 0 | 0 | Layout or rendering: the library has none |
| `moveBefore-name-map.html` | 3 | 0 | 0 | `getElementsByName` and named properties of `window` are not in the library |
| `moveBefore-nodeiterator.html` | 1 | 1 | 0 |  |
| `moveBefore-old-parent-removed-recalc.html` | 1 | 0 | 0 | Layout or rendering: the library has none |
| `moveBefore-optgroup-crash.html` | 1 | 1 | 0 |  |
| `moveBefore-optgroup.html` | 3 | 2 | 0 | The third compares rendered heights |
| `moveBefore-option-recalc-style.html` | 1 | 0 | 0 | Layout or rendering: the library has none |
| `moveBefore-out-of-flow-sibling-crash.html` | 1 | 0 | 0 | Rendering crash regression, nothing observable in the DOM |
| `moveBefore-parent-slot-changed-detach.html` | 3 | 0 | 0 | Layout or rendering: the library has none |
| `moveBefore-radio-groups.html` | 8 | 8 | 0 |  |
| `moveBefore-range-iframe-crash.html` | 1 | 0 | 1 | Needs an iframe or a child document: known failure until frames exist |
| `moveBefore-scroll-marker.html` | 1 | 0 | 0 | Layout or rendering: the library has none |
| `moveBefore-scroll-offset-preserve.html` | 2 | 0 | 0 | Layout or rendering: the library has none |
| `moveBefore-select-hr-crash.html` | 1 | 1 | 0 |  |
| `moveBefore-selector-matching.html` | 1 | 1 | 0 |  |
| `moveBefore-shadow-boundary-id-change.html` | 2 | 2 | 0 |  |
| `moveBefore-shadow-host-id-map.html` | 3 | 3 | 0 |  |
| `moveBefore-shadow-inside.html` | 1 | 0 | 0 | Layout or rendering: the library has none |
| `moveBefore-shadow-root.html` | 5 | 1 | 0 | The other four check layout and animations |
| `moveBefore-size-query.html` | 1 | 0 | 0 | Layout or rendering: the library has none |
| `moveBefore-slot.html` | 1 | 1 | 0 |  |
| `moveBefore-slotted-element-crash.html` | 1 | 1 | 0 |  |
| `moveBefore-slotted-text-crash.html` | 1 | 1 | 0 |  |
| `moveBefore-source-in-picture.html` | 1 | 0 | 0 | Script execution or resource loading: the library does neither |
| `moveBefore-style-roots.html` | 4 | 1 | 0 | The other three check style bookkeeping for `display: none` subtrees |
| `moveBefore-subframe-count-crash.html` | 1 | 0 | 1 | Needs an iframe or a child document: known failure until frames exist |
| `mutation-observer-moved-subtree.window.js` | 1 | 1 | 0 |  |
| `mutation-observer.html` | 2 | 2 | 0 |  |
| `nonce.html` | 1 | 0 | 0 | Script execution or resource loading: the library does neither |
| `object-crash-regression.html` | 1 | 0 | 0 | Script execution or resource loading: the library does neither |
| `pointer-events.html` | 1 | 0 | 0 | Pointer hit testing: `:hover` and `:active` are what the host reports |
| `popover-preserve.html` | 1 | 1 | 0 | The showing state is reported by the host |
| `preserve-render-blocking-script.html` | 1 | 0 | 0 | Script execution or resource loading: the library does neither |
| `preserve-render-blocking-style.html` | 1 | 0 | 0 | Script execution or resource loading: the library does neither |
| `relevant-mutations.html` | 2 | 0 | 0 | Script execution or resource loading: the library does neither |
| `role-updates-after-move.html` | 1 | 1 | 0 | In `PatchedUpdateTests` |
| `script-move-before.html` | 2 | 0 | 0 | Script execution or resource loading: the library does neither |
| `select-option-optgroup.html` | 2 | 1 | 1 | Known failure: the default selectedness of an option is computed from its select rather than stored, so an option moved out of its select loses it |
| `selection-preserve.html` | 6 | 0 | 0 | `Selection` objects are not in the library (live ranges are, see `live-range-updates.html`) |
| `slotchange-events.html` | 4 | 4 | 0 | Checked through the signalled slots |
| `style-applies.html` | 1 | 1 | 0 | With a `style` element in place of the linked sheet |
| `stylesheet-cascade-order.html` | 1 | 1 | 0 | With `style` elements in place of the linked sheets |
| `stylesheet-no-refetch.html` | 1 | 0 | 0 | Script execution or resource loading: the library does neither |
| `throws-exception.html` | 1 | 1 | 0 |  |
