#!/usr/bin/env python3
"""Classify every test in the vendored Shadow DOM and CSS Shadow suites.

    python3 tools/wpt/inventory.py          # rewrite testdata/wpt/shadow/inventory.tsv and docs/wpt-shadow-dom.md
    python3 tools/wpt/inventory.py --check  # fail if either file is out of date

Each test gets an AREA (what it exercises) and a CLASS (how OneHtml measures it):
  runnable   a script-free page the runner can load and compare (declarative shadow DOM pages, script-free reftests,
             script-free crash tests)
  translate  a test whose assertions become C# tests in the feature area that owns the behaviour
  script     checks JavaScript-language behaviour itself (IDL shape, garbage collection); counted, with its reason
The rules are text heuristics over the file; OVERRIDES wins over them. A later unit that translates a file may correct its row.
Python 3 standard library only.
"""
import os
import re
import sys
from collections import Counter, OrderedDict

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.normpath(os.path.join(HERE, "..", ".."))
VENDOR = os.path.join(ROOT, "testdata", "wpt", "shadow")
TSV = os.path.join(VENDOR, "inventory.tsv")
DOC = os.path.join(ROOT, "docs", "wpt-shadow-dom.md")
COMMIT = "ffc4686d117de150daf1287809302e3edea82dc6"

TEST_EXT = (".html", ".htm", ".xhtml", ".xht", ".svg")

# Tests of JavaScript-language behaviour itself. Everything else is a DOM feature OneHtml builds in C#.
SCRIPT_REASONS = OrderedDict()
SCRIPT_REASONS["css/css-shadow/idlharness.html"] = "IDL interface shape (prototype chains, attribute descriptors, constructors) of the CSS Shadow interfaces"
SCRIPT_REASONS["shadow-dom/declarative/tentative/shadowrootadoptedstylesheets/shadowrootadoptedstylesheets-idl-feature-detection.html"] = "feature detection through IDL attribute presence on the JavaScript object"
for _n in ("get-elements", "html-collection", "selection", "window-frames"):
    SCRIPT_REASONS[f"shadow-dom/leaktests/{_n}.html"] = "garbage collection: asserts a detached tree is collected (WeakRef/gc), which needs a JavaScript heap"

# area, class overrides: path -> (area, class, note)
OVERRIDES = {
    'shadow-dom/focus-navigation/focus-navigation-slot-fallback-default-tabindex.html': ('focus', 'translate', 'translated: tests/OneHtml.Tests/Events/WptFocusNavigationTests.cs (run from the page)'),
    'shadow-dom/focus-navigation/focus-navigation-slot-fallback.html': ('focus', 'translate', 'translated: tests/OneHtml.Tests/Events/WptFocusNavigationTests.cs (run from the page)'),
    'shadow-dom/focus-navigation/focus-navigation-slot-nested-2levels.html': ('focus', 'translate', 'translated: tests/OneHtml.Tests/Events/WptFocusNavigationTests.cs (run from the page)'),
    'shadow-dom/focus-navigation/focus-navigation-slot-nested-delegatesFocus.html': ('focus', 'translate', 'translated: tests/OneHtml.Tests/Events/WptFocusNavigationTests.cs (run from the page)'),
    'shadow-dom/focus-navigation/focus-navigation-slot-nested-fallback.html': ('focus', 'translate', 'translated: tests/OneHtml.Tests/Events/WptFocusNavigationTests.cs (run from the page)'),
    'shadow-dom/focus-navigation/focus-navigation-slot-nested.html': ('focus', 'translate', 'translated: tests/OneHtml.Tests/Events/WptFocusNavigationTests.cs (run from the page)'),
    'shadow-dom/focus-navigation/focus-navigation-slot-shadow-in-fallback.html': ('focus', 'translate', 'translated: tests/OneHtml.Tests/Events/WptFocusNavigationTests.cs (run from the page)'),
    'shadow-dom/focus-navigation/focus-navigation-slot-shadow-in-slot.html': ('focus', 'translate', 'translated: tests/OneHtml.Tests/Events/WptFocusNavigationTests.cs (run from the page)'),
    'shadow-dom/focus-navigation/focus-navigation-slot-with-tabindex.html': ('focus', 'translate', 'translated: tests/OneHtml.Tests/Events/WptFocusNavigationTests.cs (run from the page)'),
    'shadow-dom/focus-navigation/focus-navigation-slots-in-slot.html': ('focus', 'translate', 'translated: tests/OneHtml.Tests/Events/WptFocusNavigationTests.cs (run from the page)'),
    'shadow-dom/focus-navigation/focus-navigation-slots.html': ('focus', 'translate', 'translated: tests/OneHtml.Tests/Events/WptFocusNavigationTests.cs (run from the page)'),
    'shadow-dom/focus-navigation/focus-navigation-with-delegatesFocus.html': ('focus', 'translate', 'translated: tests/OneHtml.Tests/Events/WptFocusNavigationTests.cs (run from the page)'),
    'shadow-dom/focus-navigation/focus-navigation.html': ('focus', 'translate', 'translated: tests/OneHtml.Tests/Events/WptFocusNavigationTests.cs (run from the page)'),
    'shadow-dom/focus-navigation/focus-reverse-unassigned-slot.html': ('focus', 'translate', 'translated: tests/OneHtml.Tests/Events/WptFocusNavigationTests.cs (run from the page)'),
    'shadow-dom/focus-navigation/focus-reverse-unassignable-slot.html': ('focus', 'translate', 'translated: tests/OneHtml.Tests/Events/WptFocusNavigationTests.cs (run from the page)'),
    'shadow-dom/focus-navigation/focus-navigation-web-component-radio.html': ('focus', 'translate', 'translated: tests/OneHtml.Tests/Events/WptFocusNavigationTests.cs (run from the page)'),
    'shadow-dom/focus-navigation/focus-negative-tabindex-at-end-of-shadow-tree.html': ('focus', 'translate', 'translated: tests/OneHtml.Tests/Events/WptFocusNavigationTests.cs (run from the page)'),
    'shadow-dom/focus-navigation/focus-nested-slots.html': ('focus', 'translate', 'translated: tests/OneHtml.Tests/Events/WptFocusNavigationTests.cs (run from the page)'),
    'shadow-dom/focus-navigation/focus-unassignable-slot.html': ('focus', 'translate', 'translated: tests/OneHtml.Tests/Events/WptFocusNavigationTests.cs (run from the page)'),
    'shadow-dom/focus-navigation/focus-with-negative-index.html': ('focus', 'translate', 'translated: tests/OneHtml.Tests/Events/WptFocusNavigationTests.cs (run from the page)'),
    'shadow-dom/focus-navigation/delegatesFocus-highlight-sibling.html': ('rendering', 'translate', ':focus-visible highlighting of a sibling: needs the focus state in the cascade and rendering (onerender)'),
    'shadow-dom/focus-navigation/tentative/focus-navigation-scroller-delegatesFocus.html': ('rendering', 'translate', 'scrollable regions are focusable areas only when laid out: onerender'),
    'shadow-dom/focus-navigation/tentative/focus-navigation-scroller-interactive-child.html': ('rendering', 'translate', 'scrollable regions are focusable areas only when laid out: onerender'),
    'shadow-dom/focus-navigation/tentative/focus-navigation-scroller-tabindex.html': ('rendering', 'translate', 'scrollable regions are focusable areas only when laid out: onerender'),
    'shadow-dom/focus-navigation/tentative/focus-scroller-layout-update.html': ('rendering', 'translate', 'scrollable regions are focusable areas only when laid out: onerender'),
    'shadow-dom/focus-within-shadow.html': ('focus', 'translate', 'translated: tests/OneHtml.Tests/Events/WptFocusBehaviourTests.cs'),
    'shadow-dom/focus/DocumentOrShadowRoot-activeElement.html': ('focus', 'translate', 'translated: tests/OneHtml.Tests/Events/WptFocusBehaviourTests.cs'),
    'shadow-dom/focus/ShadowRoot-delegatesFocus.html': ('focus', 'translate', 'translated: tests/OneHtml.Tests/Events/WptFocusBehaviourTests.cs'),
    'shadow-dom/focus/blur-on-shadow-host-delegatesFocus.html': ('focus', 'translate', 'translated: tests/OneHtml.Tests/Events/WptFocusBehaviourTests.cs'),
    'shadow-dom/focus/delegatesFocus-tabindex-change.html': ('focus', 'translate', 'translated: tests/OneHtml.Tests/Events/WptFocusBehaviourTests.cs'),
    'shadow-dom/focus/focus-autofocus.html': ('focus', 'translate', 'translated: tests/OneHtml.Tests/Events/WptFocusBehaviourTests.cs'),
    'shadow-dom/focus/focus-method-delegatesFocus.html': ('focus', 'translate', 'translated: tests/OneHtml.Tests/Events/WptFocusBehaviourTests.cs'),
    'shadow-dom/focus/focus-method-with-delegatesFocus.html': ('focus', 'translate', 'translated: tests/OneHtml.Tests/Events/WptFocusBehaviourTests.cs'),
    'shadow-dom/focus/focus-preserved-on-slot-reorder.html': ('focus', 'translate', 'translated: tests/OneHtml.Tests/Events/WptFocusBehaviourTests.cs'),
    'shadow-dom/focus/click-focus-delegatesFocus-click.html': ('focus', 'translate', 'translated: tests/OneHtml.Tests/Events/WptFocusBehaviourTests.cs (the click itself is a hit test; the delegate it picks is checked here)'),
    'shadow-dom/focus/click-focus-delegatesFocus-tabindex-varies.html': ('focus', 'translate', 'translated: tests/OneHtml.Tests/Events/WptFocusBehaviourTests.cs (the click itself is a hit test; the delegate it picks is checked here)'),
    'shadow-dom/focus/click-focus-delegatesFocus-tabindex-zero.html': ('focus', 'translate', 'translated: tests/OneHtml.Tests/Events/WptFocusBehaviourTests.cs (the click itself is a hit test; the delegate it picks is checked here)'),
    'shadow-dom/focus/focus-tabindex-order-shadow-negative-delegatesFocus.html': ('focus', 'translate', 'translated: tests/OneHtml.Tests/Events/WptFocusNavigationTests.cs (Tabindex_order_pages_with_prepare_dom, Tab_from_inside_a_negative_tabindex_host)'),
    'shadow-dom/focus/focus-tabindex-order-shadow-negative.html': ('focus', 'translate', 'translated: tests/OneHtml.Tests/Events/WptFocusNavigationTests.cs (Tabindex_order_pages_with_prepare_dom, Tab_from_inside_a_negative_tabindex_host)'),
    'shadow-dom/focus/focus-tabindex-order-shadow-slot-one.html': ('focus', 'translate', 'translated: tests/OneHtml.Tests/Events/WptFocusNavigationTests.cs (Tabindex_order_pages_with_prepare_dom, Tab_from_inside_a_negative_tabindex_host)'),
    'shadow-dom/focus/focus-tabindex-order-shadow-varying-delegatesFocus.html': ('focus', 'translate', 'translated: tests/OneHtml.Tests/Events/WptFocusNavigationTests.cs (Tabindex_order_pages_with_prepare_dom, Tab_from_inside_a_negative_tabindex_host)'),
    'shadow-dom/focus/focus-tabindex-order-shadow-varying-tabindex.html': ('focus', 'translate', 'translated: tests/OneHtml.Tests/Events/WptFocusNavigationTests.cs (Tabindex_order_pages_with_prepare_dom, Tab_from_inside_a_negative_tabindex_host)'),
    'shadow-dom/focus/focus-tabindex-order-shadow-varying-tabindex-2.html': ('focus', 'translate', 'translated: tests/OneHtml.Tests/Events/WptFocusNavigationTests.cs (Tabindex_order_pages_with_prepare_dom, Tab_from_inside_a_negative_tabindex_host)'),
    'shadow-dom/focus/focus-tabindex-order-shadow-varying-tabindex-3.html': ('focus', 'translate', 'translated: tests/OneHtml.Tests/Events/WptFocusNavigationTests.cs (Tabindex_order_pages_with_prepare_dom, Tab_from_inside_a_negative_tabindex_host)'),
    'shadow-dom/focus/focus-tabindex-order-shadow-zero-delegatesFocus.html': ('focus', 'translate', 'translated: tests/OneHtml.Tests/Events/WptFocusNavigationTests.cs (Tabindex_order_pages_with_prepare_dom, Tab_from_inside_a_negative_tabindex_host)'),
    'shadow-dom/focus/focus-tabindex-order-shadow-zero-host-negative.html': ('focus', 'translate', 'translated: tests/OneHtml.Tests/Events/WptFocusNavigationTests.cs (Tabindex_order_pages_with_prepare_dom, Tab_from_inside_a_negative_tabindex_host)'),
    'shadow-dom/focus/focus-tabindex-order-shadow-zero-host-not-set-scrollable.html': ('focus', 'translate', 'translated: tests/OneHtml.Tests/Events/WptFocusNavigationTests.cs (Tabindex_order_pages_with_prepare_dom, Tab_from_inside_a_negative_tabindex_host)'),
    'shadow-dom/focus/focus-tabindex-order-shadow-zero-host-not-set.html': ('focus', 'translate', 'translated: tests/OneHtml.Tests/Events/WptFocusNavigationTests.cs (Tabindex_order_pages_with_prepare_dom, Tab_from_inside_a_negative_tabindex_host)'),
    'shadow-dom/focus/focus-tabindex-order-shadow-zero-host-one.html': ('focus', 'translate', 'translated: tests/OneHtml.Tests/Events/WptFocusNavigationTests.cs (Tabindex_order_pages_with_prepare_dom, Tab_from_inside_a_negative_tabindex_host)'),
    'shadow-dom/focus/focus-tabindex-order-shadow-zero-host-scrollable.html': ('focus', 'translate', 'translated: tests/OneHtml.Tests/Events/WptFocusNavigationTests.cs (Tabindex_order_pages_with_prepare_dom, Tab_from_inside_a_negative_tabindex_host)'),
    'shadow-dom/focus/focus-tabindex-order-shadow-zero.html': ('focus', 'translate', 'translated: tests/OneHtml.Tests/Events/WptFocusNavigationTests.cs (Tabindex_order_pages_with_prepare_dom, Tab_from_inside_a_negative_tabindex_host)'),
    'shadow-dom/focus/click-focus-slot-ancestor.html': ('rendering', 'translate', 'clicks and text selection through hit testing: onerender'),
    'shadow-dom/focus/focus-click-on-shadow-host.html': ('rendering', 'translate', 'a click through hit testing, then :focus and :focus-visible state in the cascade: onerender'),
    'shadow-dom/focus/focus-method-delegatesFocus-nested-browsing-context.html': ('rendering', 'translate', 'needs an iframe (a nested browsing context): the script runtime and onerender'),
    'shadow-dom/focus/focus-pseudo-matches-on-shadow-host.html': ('cascade', 'translate', ':focus matching on a shadow host: scoped cascade with the focus state'),
    'shadow-dom/focus/focus-scroll-under-delegatesFocus.html': ('rendering', 'translate', 'scrolling the delegate into view: onerender'),
    'shadow-dom/focus/focus-selector-delegatesFocus.html': ('cascade', 'translate', ':focus selectors with delegatesFocus: scoped cascade with the focus state'),
    'shadow-dom/focus/focus-shadowhost-display-none.html': ('rendering', 'translate', 'focusability of a box that is not rendered: onerender (the IsFocusable hook)'),
    'shadow-dom/focus/focus-slot-box-generated-tabindex-0.html': ('rendering', 'translate', 'whether a slot generates a box: onerender (the IsFocusable hook)'),
    'shadow-dom/focus/focus-tab-on-shadow-host.html': ('rendering', 'translate', "Tab order is checked in WptFocusNavigationTests; the :focus and :focus-visible state is the cascade's and onerender's"),
    'shadow-dom/focus/text-selection-with-delegatesFocus-on-slotted-content.html': ('rendering', 'translate', 'text selection by pointer: onerender'),
    'shadow-dom/focus/text-selection-with-delegatesFocus-text-control.html': ('rendering', 'translate', 'text selection by pointer: onerender'),
    'shadow-dom/focus/text-selection-with-delegatesFocus.html': ('rendering', 'translate', 'text selection by pointer: onerender'),
    'shadow-dom/Extensions-to-Event-Interface.html': ('events', 'translate', 'translated: tests/OneHtml.Tests/Events/ShadowEventTests.cs, ShadowEventPageTests.cs and WptEventLogPageTests.cs (run from the page)'),
    'shadow-dom/capturing-and-bubbling-event-listeners-across-shadow-trees.html': ('events', 'translate', 'translated: tests/OneHtml.Tests/Events/ShadowEventTests.cs, ShadowEventPageTests.cs and WptEventLogPageTests.cs (run from the page)'),
    'shadow-dom/dragenter-related-target.html': ('events', 'translate', 'translated: tests/OneHtml.Tests/Events/ShadowEventTests.cs, ShadowEventPageTests.cs and WptEventLogPageTests.cs (run from the page)'),
    'shadow-dom/dragleave-related-target.html': ('events', 'translate', 'translated: tests/OneHtml.Tests/Events/ShadowEventTests.cs, ShadowEventPageTests.cs and WptEventLogPageTests.cs (run from the page)'),
    'shadow-dom/event-composed-path-after-dom-mutation.html': ('events', 'translate', 'translated: tests/OneHtml.Tests/Events/ShadowEventTests.cs, ShadowEventPageTests.cs and WptEventLogPageTests.cs (run from the page)'),
    'shadow-dom/event-composed-path-with-related-target.html': ('events', 'translate', 'translated: tests/OneHtml.Tests/Events/ShadowEventTests.cs, ShadowEventPageTests.cs and WptEventLogPageTests.cs (run from the page)'),
    'shadow-dom/event-composed-path.html': ('events', 'translate', 'translated: tests/OneHtml.Tests/Events/ShadowEventTests.cs, ShadowEventPageTests.cs and WptEventLogPageTests.cs (run from the page)'),
    'shadow-dom/event-composed.html': ('events', 'translate', 'translated: tests/OneHtml.Tests/Events/ShadowEventTests.cs, ShadowEventPageTests.cs and WptEventLogPageTests.cs (run from the page)'),
    'shadow-dom/event-dispatch-order.tentative.html': ('events', 'translate', 'translated: tests/OneHtml.Tests/Events/ShadowEventTests.cs, ShadowEventPageTests.cs and WptEventLogPageTests.cs (run from the page)'),
    'shadow-dom/event-inside-shadow-tree.html': ('events', 'translate', 'translated: tests/OneHtml.Tests/Events/ShadowEventTests.cs, ShadowEventPageTests.cs and WptEventLogPageTests.cs (run from the page)'),
    'shadow-dom/event-post-dispatch-listenerless.html': ('events', 'translate', 'translated: tests/OneHtml.Tests/Events/ShadowEventTests.cs, ShadowEventPageTests.cs and WptEventLogPageTests.cs (run from the page)'),
    'shadow-dom/event-post-dispatch-no-listeners.html': ('events', 'translate', 'translated: tests/OneHtml.Tests/Events/ShadowEventTests.cs, ShadowEventPageTests.cs and WptEventLogPageTests.cs (run from the page)'),
    'shadow-dom/event-post-dispatch.html': ('events', 'translate', 'translated: tests/OneHtml.Tests/Events/ShadowEventTests.cs, ShadowEventPageTests.cs and WptEventLogPageTests.cs (run from the page)'),
    'shadow-dom/event-with-related-target.html': ('events', 'translate', 'translated: tests/OneHtml.Tests/Events/ShadowEventTests.cs, ShadowEventPageTests.cs and WptEventLogPageTests.cs (run from the page)'),
    'shadow-dom/touch-event-retargeting-leak.html': ('events', 'translate', 'translated: tests/OneHtml.Tests/Events/ShadowEventTests.cs, ShadowEventPageTests.cs and WptEventLogPageTests.cs (run from the page)'),
    'shadow-dom/imperative-slot-api-slotchange.html': ('events', 'translate', 'translated: tests/OneHtml.Tests/Events/ShadowEventTests.cs, ShadowEventPageTests.cs and WptEventLogPageTests.cs (run from the page), SlotChangeTests (BehaviourTests.cs)'),
    'shadow-dom/slotchange.html': ('events', 'translate', 'translated: tests/OneHtml.Tests/Events/ShadowEventTests.cs, ShadowEventPageTests.cs and WptEventLogPageTests.cs (run from the page), SlotChangeTests (BehaviourTests.cs)'),
    'shadow-dom/untriaged/events/event-dispatch/test-003.html': ('events', 'translate', 'translated: ShadowEventPageTests.Focusin_paths'),
    'css/css-shadow/part/all-hosts.html': ('custom-elements', 'translate', 'translated: tests/OneHtml.Tests/Shadow/Wpt/WptShadowPartPageTests.cs (run from the page)'),
    'css/css-shadow/part/chaining-invalid-selector.html': ('custom-elements', 'translate', 'translated: tests/OneHtml.Tests/Shadow/Wpt/WptShadowPartPageTests.cs (run from the page)'),
    'css/css-shadow/part/complex-matching.html': ('custom-elements', 'translate', 'translated: tests/OneHtml.Tests/Shadow/Wpt/WptShadowPartPageTests.cs (run from the page)'),
    'css/css-shadow/part/complex-non-matching.html': ('custom-elements', 'translate', 'translated: tests/OneHtml.Tests/Shadow/Wpt/WptShadowPartPageTests.cs (run from the page)'),
    'css/css-shadow/part/different-host.html': ('custom-elements', 'translate', 'translated: tests/OneHtml.Tests/Shadow/Wpt/WptShadowPartPageTests.cs (run from the page)'),
    'css/css-shadow/part/double-forward.html': ('custom-elements', 'translate', 'translated: tests/OneHtml.Tests/Shadow/Wpt/WptShadowPartPageTests.cs (run from the page)'),
    'css/css-shadow/part/host-stylesheet.html': ('custom-elements', 'translate', 'translated: tests/OneHtml.Tests/Shadow/Wpt/WptShadowPartPageTests.cs (run from the page)'),
    'css/css-shadow/part/inner-host.html': ('custom-elements', 'translate', 'translated: tests/OneHtml.Tests/Shadow/Wpt/WptShadowPartPageTests.cs (run from the page)'),
    'css/css-shadow/part/interaction-with-pseudo-elements.html': ('custom-elements', 'translate', 'translated: tests/OneHtml.Tests/Shadow/Wpt/WptShadowPartPageTests.cs (run from the page)'),
    'css/css-shadow/part/invalidation-change-exportparts-forward.html': ('custom-elements', 'translate', 'translated: tests/OneHtml.Tests/Shadow/Wpt/WptShadowPartPageTests.cs (run from the page)'),
    'css/css-shadow/part/invalidation-change-part-name-forward.html': ('custom-elements', 'translate', 'translated: tests/OneHtml.Tests/Shadow/Wpt/WptShadowPartPageTests.cs (run from the page)'),
    'css/css-shadow/part/invalidation-change-part-name-idl-domtokenlist.html': ('custom-elements', 'translate', 'translated: tests/OneHtml.Tests/Shadow/Wpt/WptShadowPartPageTests.cs (run from the page)'),
    'css/css-shadow/part/invalidation-change-part-name-idl-setter.html': ('custom-elements', 'translate', 'translated: tests/OneHtml.Tests/Shadow/Wpt/WptShadowPartPageTests.cs (run from the page)'),
    'css/css-shadow/part/invalidation-change-part-name.html': ('custom-elements', 'translate', 'translated: tests/OneHtml.Tests/Shadow/Wpt/WptShadowPartPageTests.cs (run from the page)'),
    'css/css-shadow/part/invalidation-complex-selector-forward.html': ('custom-elements', 'translate', 'translated: tests/OneHtml.Tests/Shadow/Wpt/WptShadowPartPageTests.cs (run from the page)'),
    'css/css-shadow/part/invalidation-complex-selector.html': ('custom-elements', 'translate', 'translated: tests/OneHtml.Tests/Shadow/Wpt/WptShadowPartPageTests.cs (run from the page)'),
    'css/css-shadow/part/multiple-parts.html': ('custom-elements', 'translate', 'translated: tests/OneHtml.Tests/Shadow/Wpt/WptShadowPartPageTests.cs (run from the page)'),
    'css/css-shadow/part/part-mutation-pseudo.html': ('custom-elements', 'translate', 'translated: tests/OneHtml.Tests/Shadow/Wpt/WptShadowPartPageTests.cs (run from the page)'),
    'css/css-shadow/part/precedence-part-vs-part.html': ('custom-elements', 'translate', 'translated: tests/OneHtml.Tests/Shadow/Wpt/WptShadowPartPageTests.cs (run from the page)'),
    'css/css-shadow/part/pseudo-classes-after-part.html': ('custom-elements', 'translate', 'translated: tests/OneHtml.Tests/Selectors/WptSelectorTests.cs runs the selector lists of the page'),
    'css/css-shadow/part/simple-forward-shorthand.html': ('custom-elements', 'translate', 'translated: tests/OneHtml.Tests/Shadow/Wpt/WptShadowPartPageTests.cs (run from the page)'),
    'css/css-shadow/part/simple-forward.html': ('custom-elements', 'translate', 'translated: tests/OneHtml.Tests/Shadow/Wpt/WptShadowPartPageTests.cs (run from the page)'),
    'css/css-shadow/part/simple-important-important.html': ('custom-elements', 'translate', 'translated: tests/OneHtml.Tests/Shadow/Wpt/WptShadowPartPageTests.cs (run from the page)'),
    'css/css-shadow/part/simple-important-inline.html': ('custom-elements', 'translate', 'translated: tests/OneHtml.Tests/Shadow/Wpt/WptShadowPartPageTests.cs (run from the page)'),
    'css/css-shadow/part/simple-important.html': ('custom-elements', 'translate', 'translated: tests/OneHtml.Tests/Shadow/Wpt/WptShadowPartPageTests.cs (run from the page)'),
    'css/css-shadow/part/simple-inline.html': ('custom-elements', 'translate', 'translated: tests/OneHtml.Tests/Shadow/Wpt/WptShadowPartPageTests.cs (run from the page)'),
    'css/css-shadow/part/simple.html': ('custom-elements', 'translate', 'translated: tests/OneHtml.Tests/Shadow/Wpt/WptShadowPartPageTests.cs (run from the page)'),
    'shadow-dom/Element-interface-attachShadow-custom-element.html': ('custom-elements', 'translate', 'translated: tests/OneHtml.Tests/Shadow/Wpt/WptShadowPartPageTests.cs (run from the page)'),
    'shadow-dom/reference-target/tentative/gethtml-serialization.html': ('custom-elements', 'translate', 'waits for the reference-target work: the tentative shadowrootreferencetarget attribute does not exist yet'),
    'shadow-dom/slotchange-customelements.html': ('custom-elements', 'translate', 'translated: tests/OneHtml.Tests/Shadow/Wpt/WptShadowPartPageTests.cs (run from the page)'),
}
# Rows the text rules put in dom-model that exercise events or focus; the events and focus translations own them.
for _p in (
    "shadow-dom/untriaged/events/event-dispatch/test-002.html",
    "shadow-dom/untriaged/events/event-retargeting/test-001.html",
    "shadow-dom/untriaged/events/event-retargeting/test-003.html",
    "shadow-dom/untriaged/events/test-001.html",
):
    OVERRIDES.setdefault(_p, ("events", "translate", ""))
for _p in (
    "shadow-dom/accesskey.tentative.html",
    "shadow-dom/crashtests/css-focus-recalc.html",
    "shadow-dom/untriaged/events/retargeting-focus-events/test-001.html",
    "shadow-dom/untriaged/events/retargeting-focus-events/test-002.html",
    "shadow-dom/untriaged/events/retargeting-focus-events/test-003.html",
    "shadow-dom/untriaged/events/retargeting-relatedtarget/test-001.html",
    "shadow-dom/untriaged/events/retargeting-relatedtarget/test-002.html",
    "shadow-dom/untriaged/events/retargeting-relatedtarget/test-003.html",
    "shadow-dom/untriaged/user-interaction/active-element/test-001.html",
    "shadow-dom/untriaged/user-interaction/active-element/test-002.html",
    "shadow-dom/untriaged/elements-and-dom-objects/shadowroot-object/shadowroot-attributes/activeElement-confirm-return-null.html",
    "shadow-dom/untriaged/elements-and-dom-objects/shadowroot-object/shadowroot-attributes/test-007.html",
):
    OVERRIDES.setdefault(_p, ("focus", "translate", ""))

AREA_TITLES = OrderedDict([
    ("dom-model", "DOM model and slots"),
    ("mutation", "Live mutation (attachShadow, assign, insert/remove, slotchange)"),
    ("events", "Events: dispatch, composed path, retargeting, slotchange"),
    ("mutation-observer", "MutationObserver across shadow trees"),
    ("custom-elements", "Custom elements (registry, upgrade, reactions, :defined, ElementInternals)"),
    ("focus", "Focus, delegatesFocus and sequential focus navigation"),
    ("cascade", "Selectors and cascade (:host, ::slotted, ::part, scoping, adopted sheets)"),
    ("a11y", "Accessibility tree and ID references"),
    ("serialization", "Serialization and cloning (getHTML, innerHTML, cloneNode)"),
    ("declarative", "Declarative shadow DOM parsing"),
    ("rendering", "Layout, hit testing and rendering (onerender)"),
    ("js-language", "JavaScript-language behaviour"),
])


def read(rel):
    with open(os.path.join(VENDOR, rel), "rb") as f:
        return f.read().decode("utf-8", "replace")


def is_support_path(rel):
    parts = rel.split("/")
    name = parts[-1]
    if not rel.endswith(TEST_EXT):
        return True
    if any(p in ("resources", "support", "reference") for p in parts[:-1]):
        return True
    stem = name.rsplit(".", 1)[0]
    if re.search(r"(-|_)(ref|notref)(\d*|-\w+)?$", stem) or re.search(r"-ref-\d", stem) or stem.startswith("ref-"):
        return True
    return False


SCRIPT_TAG = re.compile(r"<script\b([^>]*)>", re.I)


def script_info(text):
    """Return (has_testharness, has_real_script)."""
    th = False
    real = False
    for m in SCRIPT_TAG.finditer(text):
        attrs = m.group(1)
        src = re.search(r"src\s*=\s*[\"']?([^\"'\s>]+)", attrs)
        if src:
            s = src.group(1)
            if "testharness" in s:
                th = True
                continue
            if "reftest-wait" in s or s.endswith("testharnessreport.js") or "/resources/testdriver" in s:
                continue
            real = True
        else:
            real = True
    return th, real


def reftest_links(text):
    out = []
    for m in re.finditer(r"<link\b[^>]*>", text, re.I):
        tag = m.group(0)
        if re.search(r"rel\s*=\s*[\"']?(match|mismatch)", tag, re.I):
            h = re.search(r"href\s*=\s*[\"']?([^\"'\s>]+)", tag)
            if h:
                out.append(h.group(1))
    return out


LAYOUT = re.compile(r"getBoundingClientRect|getClientRects|offsetWidth|offsetHeight|offsetParent|offsetTop|offsetLeft|elementFromPoint|elementsFromPoint|caretPositionFromPoint|scrollIntoView|scrollTop|scrollLeft|checkVisibility|getSelection|reading-flow|\.scroll\(|scrollTo|clientWidth|clientHeight|MouseEvent.*offsetX|hitTest")
A11Y = re.compile(r"aria-|accessib|a11y|accname|computedRole|computedName|ariaLabel|ariaDescribedBy|ariaLabelledBy|ariaOwns|ariaActiveDescendantElement|ariaControlsElements")


def area_of(rel, text, kind):
    parts = rel.split("/")
    name = parts[-1].lower()
    d = parts[1] if parts[0] == "shadow-dom" and len(parts) > 2 else ""
    if kind == "reftest":
        # CSS Shadow reftests check styling over the flat tree; the others are about layout and painting.
        return "cascade" if parts[0] == "css" else "rendering"
    if d in ("focus", "focus-navigation"):
        return "rendering" if "reading-flow" in rel or "/menu/" in rel else "focus"
    if name.startswith("focus") or "delegatesfocus" in name:
        return "focus"
    if d == "declarative":
        if re.search(r"gethtml|serializ|innerhtml|clonable|clone", name):
            return "serialization"
        if "adoptedstylesheet" in name:
            return "cascade"
        return "declarative"
    if parts[0] == "css" and not re.search(r"slot|reference", name) and "tentative" not in name and False:
        return "cascade"
    if re.search(r"customelements|custom-element|customelement|elementinternals|:defined", text) or "custom-element" in name:
        return "custom-elements"
    if "MutationObserver" in text:
        return "mutation-observer"
    if LAYOUT.search(text):
        return "rendering"
    if parts[0] == "css":
        return "a11y" if A11Y.search(text) else "cascade"
    if d == "reference-target":
        return "a11y"
    if d == "styles" or re.search(r"style|adopted|host-context|slotted|part|::|selector|pseudo|directionality|invalidat", name):
        return "cascade"
    if d == "events" or re.search(r"event|composed|dragenter|dragleave|capturing|bubbling|retarget|related-target|slotchange|dispatch", name) or "composedPath" in text:
        return "events"
    if A11Y.search(text) and d != "shadow-trees":
        return "a11y"
    if re.search(r"innerhtml|gethtml|serializ|clone|importnode|adoptnode|sethtml", name):
        return "serialization"
    if re.search(r"remove|insert|append|dynamic|imperative|assign|attach|detach|mutat|move|replace|crash", name):
        return "mutation"
    return "dom-model"


def classify(rel):
    text = read(rel)
    parts = rel.split("/")
    th, real_script = script_info(text)
    links = reftest_links(text)
    in_crash = "crashtests" in parts
    kind = None
    if th or "testharness.js" in text:
        kind = "testharness"
    elif links:
        kind = "reftest"
    elif in_crash or re.search(r"-crash\b|crash", parts[-1]):
        kind = "crashtest"
    else:
        return None
    area = area_of(rel, text, kind)
    ref = ""
    if rel in OVERRIDES:
        area, cls, note = OVERRIDES[rel]
        return kind, area, cls, note, ref
    if rel in SCRIPT_REASONS:
        return kind, "js-language", "script", SCRIPT_REASONS[rel], ref
    if kind == "testharness":
        return kind, area, "translate", "", ref
    if kind == "reftest":
        ref = links[0]
        if not real_script:
            return kind, area, "runnable", "script-free reftest: compare flat-tree styles of the page and its reference", ref
        return kind, area, "translate", "reftest that builds its tree in script; the build is translated, the picture is onerender's", ref
    if not real_script:
        return kind, area, "runnable", "script-free crash test: parse, style and serialize without failing", ref
    return kind, area, "translate", "crash test whose trigger is a script step; translated as a no-failure test", ref


def collect():
    rows = []
    support = Counter()
    for dirpath, _, names in os.walk(VENDOR):
        for n in names:
            full = os.path.join(dirpath, n)
            rel = os.path.relpath(full, VENDOR).replace(os.sep, "/")
            if rel in ("SHA256SUMS", "inventory.tsv", "expectations.txt") or rel.startswith(".") :
                continue
            bucket = bucket_of(rel)
            if is_support_path(rel):
                support[bucket] += 1
                continue
            c = classify(rel)
            if c is None:
                support[bucket] += 1
                continue
            kind, area, cls, note, ref = c
            rows.append((rel, kind, area, cls, note, ref))
    rows.sort()
    return rows, support


def bucket_of(rel):
    parts = rel.split("/")
    if parts[0] == "css":
        return "css/css-shadow"
    if len(parts) > 2:
        return "shadow-dom/" + parts[1]
    return "shadow-dom (top level)"


def tsv(rows):
    lines = ["path\tkind\tarea\tclass\treference\tnote"]
    for rel, kind, area, cls, note, ref in rows:
        lines.append(f"{rel}\t{kind}\t{area}\t{cls}\t{ref}\t{note}")
    return "\n".join(lines) + "\n"


def doc(rows, support):
    out = []
    w = out.append
    w("# WPT Shadow DOM and CSS Shadow: inventory")
    w("")
    w(f"Every test in web-platform-tests `shadow-dom/` (all subdirectories) and `css/css-shadow/` at commit `{COMMIT}`, with what it exercises and how OneHtml measures it. At this commit the CSS Scoping tests live in `css/css-shadow/`; there is no `css/css-scoping/` directory. `@scope` tests are in `css/css-cascade/` and are not part of this inventory. The files are vendored unchanged under `testdata/wpt/shadow/` (WPT-relative paths) by `tools/wpt/fetch_shadow.py`; `testdata/wpt/shadow/inventory.tsv` is the machine-readable form of the tables below and `tools/wpt/inventory.py` regenerates both. WPT is BSD-3-Clause licensed (`testdata/wpt/LICENSE.md`).")
    w("")
    w("The area and class come from text rules over each file, so a row can be wrong; a unit that translates a file corrects its row in `OVERRIDES` in the script.")
    w("")
    w("## Classes")
    w("")
    w("- **runnable**: a page with no script of its own (declarative shadow DOM, a script-free reftest, a script-free crash test). `tests/OneHtml.Tests/Wpt/ShadowSuiteTests.cs` loads it; reftests compare the flat-tree styles of the page and its reference once the Shadow DOM API exists.")
    w("- **translate**: a testharness test, a crash test or a script-built reftest whose behaviour OneHtml builds in C#. Its assertions become C# tests in the owning feature area (lists below). MutationObserver, custom elements, events, focus, `ElementInternals` and imperative `attachShadow`/`assign` are DOM features, not script-only.")
    w("- **script**: checks JavaScript-language behaviour itself. Counted, not run, each with its reason.")
    w("")
    tests = len(rows)
    cc = Counter(r[3] for r in rows)
    w(f"Totals: **{tests} tests** — {cc['runnable']} runnable, {cc['translate']} translate, {cc['script']} script. Support files (references, resources, scripts, stylesheets): {sum(support.values())}.")
    w("")
    w("## Counts per directory")
    w("")
    w("| Directory | Tests | Runnable | Translate | Script | Support files |")
    w("|---|---:|---:|---:|---:|---:|")
    per = {}
    for r in rows:
        b = bucket_of(r[0])
        per.setdefault(b, Counter())[r[3]] += 1
    buckets = sorted(set(per) | set(support))
    for b in buckets:
        c = per.get(b, Counter())
        w(f"| `{b}` | {sum(c.values())} | {c['runnable']} | {c['translate']} | {c['script']} | {support.get(b, 0)} |")
    w(f"| **Total** | {tests} | {cc['runnable']} | {cc['translate']} | {cc['script']} | {sum(support.values())} |")
    w("")
    w("## Translation lists by feature area")
    w("")
    w("Each later unit translates the testharness files listed for its area (full per-file lists in the tables at the end).")
    w("")
    w("| Area | Tests | Class counts | Owner |")
    w("|---|---:|---|---|")
    owners = {"dom-model": "model and slots unit", "mutation": "mutable layer unit", "events": "events unit",
              "mutation-observer": "mutable layer / events unit", "custom-elements": "custom elements unit",
              "focus": "events and focus unit", "cascade": "scoped cascade unit", "a11y": "accessibility unit",
              "serialization": "model unit (serialization)", "declarative": "model unit (parsing)",
              "rendering": "onerender; OneHtml's part is the style and tree build", "js-language": "later script runtime"}
    for a, title in AREA_TITLES.items():
        sel = [r for r in rows if r[2] == a]
        if not sel:
            continue
        c = Counter(r[3] for r in sel)
        w(f"| {title} | {len(sel)} | " + ", ".join(f"{k} {v}" for k, v in sorted(c.items())) + f" | {owners[a]} |")
    w("")
    w("## Tests marked script, with reasons")
    w("")
    for r in rows:
        if r[3] == "script":
            w(f"- `{r[0]}`: {r[4]}")
    w("")
    w("## Translation lists, per area")
    w("")
    w("The files each feature unit translates, in path order. Files of class `runnable` are run by the runner and need no translation; they are marked (run).")
    for a, title in AREA_TITLES.items():
        sel = [r for r in rows if r[2] == a]
        if not sel:
            continue
        w("")
        w(f"### {title} ({len(sel)})")
        w("")
        for r in sel:
            w(f"- `{r[0]}`" + (" (run)" if r[3] == "runnable" else "") + (" (script)" if r[3] == "script" else ""))
    w("")
    w("## Every test, by directory")
    w("")
    w("Columns: file, kind (testharness, reftest, crashtest), area, class. A reftest names its reference.")
    cur = None
    for r in rows:
        b = bucket_of(r[0])
        if b != cur:
            cur = b
            w("")
            w(f"### `{b}`")
            w("")
            w("| File | Kind | Area | Class |")
            w("|---|---|---|---|")
        base = r[0].split("/", 1)[1] if r[0].startswith("css/") is False else r[0]
        extra = f" (ref `{r[5]}`)" if r[5] else ""
        w(f"| `{r[0]}`{extra} | {r[1]} | {r[2]} | {r[3]} |")
    w("")
    return "\n".join(out)


def main():
    rows, support = collect()
    t, d = tsv(rows), doc(rows, support)
    if "--check" in sys.argv:
        ok = (open(TSV).read() == t and open(DOC).read() == d)
        print("up to date" if ok else "OUT OF DATE")
        sys.exit(0 if ok else 1)
    with open(TSV, "w", newline="\n") as f:
        f.write(t)
    with open(DOC, "w", newline="\n") as f:
        f.write(d)
    cc = Counter(r[3] for r in rows)
    print(len(rows), dict(cc), "support", sum(support.values()))
    print(dict(Counter(r[2] for r in rows)))


if __name__ == "__main__":
    main()
