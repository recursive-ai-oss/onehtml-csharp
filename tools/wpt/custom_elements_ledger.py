#!/usr/bin/env python3
"""Write the file-for-file ledger of the vendored web-platform-tests custom-elements/ suite.

    python3 tools/wpt/custom_elements_ledger.py          # rewrite testdata/wpt/custom-elements/ledger.tsv and docs/wpt-custom-elements.md
    python3 tools/wpt/custom_elements_ledger.py --check  # fail if either file is out of date

Every vendored file gets a STATUS and, when C# tests cover it, the names of those tests (methods of
tests/OneHtml.Tests/Mutation/CustomElementTests.cs, CustomElementRestyleTests.cs and Shadow/Wpt/WptShadowPartPageTests.cs, or the
accessibility tests). RULES run in order and the first match wins. "Test calls" counts the calls of test(), promise_test() and the
reactions.js helpers in the file: a helper call stands for several tests, so it is a size, not a pass count.
Statuses:
  translated  every DOM-level assertion of the file has a C# counterpart
  partial     the DOM-level assertions the library can express are translated; the rest is named in the reason
  none        not translated; the reason says why (JavaScript language, interface the library does not have, host work, later unit)
  support     not a test (helper script, reference page, README)
"""
import json
import os
import re
import sys
from collections import OrderedDict

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.normpath(os.path.join(HERE, "..", ".."))
VENDOR = os.path.join(ROOT, "testdata", "wpt", "custom-elements")
SUITE = os.path.join(VENDOR, "custom-elements")
TSV = os.path.join(VENDOR, "ledger.tsv")
DOC = os.path.join(ROOT, "docs", "wpt-custom-elements.md")
COMMIT = "ffc4686d117de150daf1287809302e3edea82dc6"

CE = "CustomElementTests."
OPS = ("the operations the library has (insert, replace, remove, replaceChildren, textContent, innerHTML, insertAdjacentHTML, attributes, "
       "class and style edits, cloneNode, importNode) are translated; the IDL-attribute halves and the adoption halves are not")
JS = "tests JavaScript classes, prototypes, new.target, realms or garbage collection, not DOM behaviour"
IDL = "tests a Web IDL interface or reflection the library does not have; the attribute change it causes is covered by the translated reactions tests"
SCOPED = "scoped custom element registries (new CustomElementRegistry(), the customElementRegistry property); a later unit"
RUNTIME = "needs the incremental parser or a script runtime (document.write, script execution during parsing); the hook it calls, CreateElementForToken, is covered"
HOST = "host work (events, focus, rendering, form submission, labels); the library holds the data"

# (regex on the path, status, covered by (names), reason)
RULES = [
    (r"^resources/|/resources/|-ref\.html$|-notref\.html$|README\.md$", "support", "", "helper, reference page or readme"),
    (r"crash\.(html|xhtml)$", "none", "", "crash test whose trigger is script (a constructor, a Proxy or a promise); the library's limits tests cover hostile reentrancy"),
    (r"^registries/valid-custom-element-names\.html$", "translated", CE + "Define_with_an_invalid_name_throws_SyntaxError, " + CE + "Define_accepts_valid_names", ""),
    (r"^registries/define-customized-builtins\.html$", "partial", CE + "Define_extends_a_valid_custom_name_or_an_unknown_element_throws, " + CE + "Define_extends_a_known_element_works_and_getters_report_it", "the IDL conversions of the options dictionary are the host's"),
    (r"^registries/", "none", "", SCOPED),
    (r"^CustomElementRegistry-constructor-and-callbacks-are-held-strongly|^HTMLElement-constructor|^htmlconstructor/|^builtin-coverage|^cross-realm|^customized-built-in-constructor-exceptions|^historical|^overwritten-customElements-global|^form-associated/ElementInternals-target-element-is-held-strongly|^state/custom-state-set-strong-ref", "none", "", JS),
    (r"^CustomElementRegistry-getName\.html$", "partial", CE + "Wpt_getName_returns_the_name_of_the_definition_with_that_constructor", "the argument-type checks are JavaScript conversions"),
    (r"^CustomElementRegistry\.html$", "partial", CE + "Define_with_an_invalid_name_throws_SyntaxError, " + CE + "Define_twice_and_define_with_a_used_constructor_throw_NotSupportedError, " + CE + "Define_throws_while_the_definition_running_flag_is_set, " + CE + "Define_extends_a_valid_custom_name_or_an_unknown_element_throws, " + CE + "Define_calls_the_defined_hook_and_reads_the_data_once", "the constructor-type, prototype, callback-getter, observedAttributes-conversion and whenDefined tests are JavaScript or promise behaviour"),
    (r"^Document-createElementNS|^Document-createElement-svg", "none", "", "createElementNS with prefixes and namespace checks; the library creates elements by namespace enum and has no prefixes"),
    (r"^Document-createElement(-customized-builtins)?\.html$", "partial", CE + "CreateElement_constructs_a_defined_autonomous_element_synchronously, " + CE + "CreateElement_where_the_constructor_throws_gives_a_failed_element_and_reports, " + CE + "CreateElement_checks_what_the_constructor_returned, " + CE + "CreateElement_with_an_is_value_upgrades_a_customized_built_in, " + CE + "A_wrong_is_value_or_wrong_local_name_does_not_match_a_definition", "the window.onerror delivery and the JavaScript return-value conversions are the host's"),
    (r"^createElement-reentrant-construction", "partial", CE + "A_constructor_that_creates_elements_of_its_own_name_during_an_upgrade_takes_the_construction_stack", "the second test needs a JavaScript constructor that returns a different object"),
    (r"^adopted-callback\.html$|^append-children-to-new-parent-cycle", "none", "", "adoptNode between documents; the library cannot adopt between documents yet"),
    (r"^upgrading/upgrade-custom-element-error-event", "none", "", "window error events; the library hands the exception to ExceptionReporter (covered by A_callback_that_throws_is_reported_and_the_rest_still_run)"),
    (r"^upgrading/Node-cloneNode", "partial", CE + "CloneNode_constructs_the_copy_and_replays_observed_attributes, " + CE + "CloneNode_ignores_unobserved_attributes, " + CE + "A_deep_clone_upgrades_the_custom_descendants_in_tree_order", ""),
    (r"^upgrading/Document-importNode", "partial", CE + "Import_from_a_snapshot_upgrades_a_candidate", "importNode between two documents needs adoption"),
    (r"^upgrading/upgrading-parser-created-element|^upgrading/upgrading-enqueue-reactions|^upgrading\.html$", "partial", CE + "Define_upgrades_connected_candidates_in_tree_order, " + CE + "Define_does_not_upgrade_detached_elements_but_Upgrade_does, " + CE + "An_upgrade_queues_attribute_changes_then_connected_after_construction, " + CE + "A_failing_upgrade_empties_the_queue_and_marks_the_element_failed, " + CE + "Elements_made_by_fragment_parsing_upgrade_when_inserted_in_a_connected_tree", "the cross-realm and constructor-return-value tests are JavaScript"),
    (r"^attribute-changed-callback\.html$", "partial", CE + "Observed_attribute_changes_are_reported_with_old_and_new_values, " + CE + "Attribute_namespace_is_passed_to_the_callback, " + CE + "Attribute_changes_before_the_upgrade_are_replayed_by_it", "attribute nodes (setAttributeNode, NamedNodeMap) do not exist in the library"),
    (r"^connected-callbacks|^disconnected-callbacks", "partial", CE + "AppendChild_enqueues_a_connected_reaction, " + CE + "RemoveChild_Remove_and_ReplaceChild_enqueue_disconnected, " + CE + "SetInnerHtml_and_InsertAdjacentHtml_construct_and_connect_new_elements, " + CE + "Elements_in_template_content_are_not_upgraded", "the createContextualFragment and Range cases need those interfaces"),
    (r"^custom-element-reaction-queue|^reaction-timing|^enqueue-custom-element-callback", "partial", CE + "A_host_scope_defers_reactions_until_it_pops, " + CE + "Scopes_nest_and_each_pop_runs_its_own_queue, " + CE + "Reactions_made_while_reactions_run_go_to_the_enclosing_queue", "tests whose triggers are JavaScript property setters run the same operations through the host's brackets"),
    (r"^shadow-descendant-lifecycle-order", "partial", CE + "Wpt_shadow_descendant_lifecycle_order_visits_closed_and_nested_shadow_trees_before_light_children, " + CE + "Wpt_shadow_descendant_lifecycle_order_a_failed_upgrade_does_not_skip_shadow_descendants_or_siblings", "the adoption step of the first test needs adoptNode between documents"),
    (r"^reactions/(Node|ChildNode|ParentNode|Element|HTMLElement|ShadowRoot|Document|DOMTokenList|CSSStyleDeclaration)\.html$", "partial", CE + "AppendChild_enqueues_a_connected_reaction, " + CE + "InsertBefore_enqueues_a_connected_reaction, " + CE + "ReplaceChild_enqueues_a_connected_reaction, " + CE + "ReplaceChildren_enqueues_a_connected_reaction, " + CE + "RemoveChild_Remove_and_ReplaceChild_enqueue_disconnected, " + CE + "SetInnerHtml_and_InsertAdjacentHtml_construct_and_connect_new_elements, " + CE + "SetTextContent_disconnects_removed_custom_children, " + CE + "ToggleAttribute_class_and_style_edits_report_the_attribute, " + CE + "CloneNode_constructs_the_copy_and_replays_observed_attributes", OPS),
    (r"^reactions/with-exceptions\.html$", "partial", CE + "A_callback_that_throws_is_reported_and_the_rest_still_run, " + CE + "Without_a_reporter_callback_exceptions_are_rethrown_after_all_reactions_ran", ""),
    (r"^reactions/", "none", "", IDL),
    (r"^pseudo-class-defined-print", "none", "", "print rendering"),
    (r"^pseudo-class-defined", "partial", CE + "Defined_follows_the_state_in_snapshots, " + CE + "Failed_elements_are_not_defined_in_snapshots, CustomElementRestyleTests.Upgrade_and_custom_state_changes_restyle_like_a_full_recompute", "the page checks getComputedStyle after define(); the translation checks :defined in snapshots and in a live restyle"),
    (r"^state/ElementInternals-states\.html$", "partial", CE + "CustomStateSet_behaves_as_a_set_in_insertion_order", "the iteration and DOMString conversions are Web IDL setlike behaviour"),
    (r"^state/(state-css-selector|state-pseudo-class)", "partial", CE + "State_selectors_match_the_custom_state_set_in_snapshots, CustomElementRestyleTests.Upgrade_and_custom_state_changes_restyle_like_a_full_recompute", "the page's querySelector and matches() calls run on snapshots; live matching on the mutable tree waits for the live selector work"),
    (r"^HTMLElement-attachInternals\.html$", "partial", CE + "AttachInternals_checks_state_definition_and_repeats, " + CE + "AttachInternals_works_inside_the_constructor_during_an_upgrade, " + CE + "AttachInternals_refuses_an_element_with_an_is_value", ""),
    (r"^element-internals-shadowroot\.html$", "none", "", "ElementInternals.shadowRoot is not implemented"),
    (r"^ElementInternals-accessibility|^ElementInternals-role", "partial", "ElementInternalsAriaTests.Internals_role_and_aria_defaults_are_the_default_semantics, ElementInternalsAriaTests.An_update_after_a_default_changes_equals_a_build", "the tests read the reflected IDL properties (ariaLabel, role); the accessibility tree reads the stored defaults"),
    (r"^element-internals-aria-element-reflection|^element-internals-behaviors|^form-associated/ElementInternals-behavior-accessibility", "none", "", "element-reference ARIA reflection and ElementInternals-driven behaviours (IDL)"),
    (r"^form-associated/ElementInternals-NotSupportedError", "partial", CE + "Form_internals_throw_NotSupportedError_for_other_elements", ""),
    (r"^form-associated/ElementInternals-form\.html$", "partial", CE + "A_form_associated_element_reports_its_form_on_upgrade_and_when_it_moves, " + CE + "The_form_attribute_names_an_owner_by_id", ""),
    (r"^form-associated/ElementInternals-setFormValue", "partial", CE + "SetFormValue_keeps_value_and_state", "FormData and File values are the host's"),
    (r"^form-associated/ElementInternals-setValidity-normalize-newlines|^form-associated/ElementInternals-validation", "partial", CE + "SetValidity_checks_message_anchor_and_clears_with_no_flags, " + CE + "SetValidity_accepts_an_anchor_inside_a_shadow_tree, " + CE + "WillValidate_follows_disabled_readonly_datalist_and_fieldsets, " + CE + "Form_internals_throw_NotSupportedError_for_other_elements", "checkValidity() and reportValidity() fire the invalid event, which is the host's; :valid and :invalid matching is not translated"),
    (r"^form-associated/form-associated-callback|^form-associated/form-disabled|^form-associated/form-reset-callback", "partial", CE + "A_form_associated_element_reports_its_form_on_upgrade_and_when_it_moves, " + CE + "The_form_attribute_names_an_owner_by_id, " + CE + "A_form_inserted_later_becomes_the_owner_of_a_form_attribute_reference, " + CE + "FormDisabled_follows_the_disabled_attribute_and_disabled_fieldsets, " + CE + "FormDisabled_is_queued_on_upgrade_for_a_disabled_element, " + CE + "FormReset_and_FormStateRestore_are_queued_by_the_host_calls", "the form.elements and fieldset.elements collections do not exist in the library"),
    (r"^form-associated/", "none", "", HOST + "; or form.elements, fieldset.elements and namedItem collections the library does not have"),
    (r"^parser/(parser-constructs-custom-elements|parser-sets-attributes-after|parser-constructs-custom-element-synchronously)", "partial", CE + "CreateElementForToken_constructs_synchronously_then_appends_the_attributes, " + CE + "CreateElementForToken_for_a_fragment_defers_construction, " + CE + "CreateElementForToken_with_a_failing_constructor_gives_a_failed_element_and_rebalances, " + CE + "CreateElementForToken_in_an_undefined_name_just_makes_the_element", RUNTIME),
    (r"^parser/", "none", "", RUNTIME),
    (r"^microtasks-and-constructors|^perform-microtask-checkpoint|^throw-on-dynamic-markup", "none", "", RUNTIME),
    (r"^range-and-constructors", "none", "", "live Range boundaries; a later unit"),
]


def count(path):
    try:
        text = open(os.path.join(SUITE, path), errors="replace").read()
    except OSError:
        return 0
    return len(re.findall(r"\b(?:test|promise_test|async_test|test_[a-z_]+|testNodeConnector|testNodeDisconnector|testInsertingMarkup|testParsingMarkup|testCloner|testAttributeMutator|testReflect[A-Za-z]*)\(", text))


def files():
    out = []
    for d, _, fs in os.walk(SUITE):
        for f in fs:
            if f in ("META.yml", "WEB_FEATURES.yml"):
                continue
            out.append(os.path.relpath(os.path.join(d, f), SUITE).replace(os.sep, "/"))
    return sorted(out)


def classify(path):
    for pat, status, covered, reason in RULES:
        if re.search(pat, path):
            return status, covered, reason
    return "none", "", "not classified yet"


def build():
    rows = []
    for p in files():
        status, covered, reason = classify(p)
        rows.append((p, count(p), status, covered, reason))
    return rows


def tsv(rows):
    lines = ["path\ttest calls\tstatus\tcovered by\treason"]
    for p, n, s, c, r in rows:
        lines.append(f"{p}\t{n}\t{s}\t{c}\t{r}")
    return "\n".join(lines) + "\n"


def doc(rows):
    by = OrderedDict((k, [0, 0]) for k in ("translated", "partial", "none", "support"))
    for _, n, s, _, _ in rows:
        by[s][0] += 1
        by[s][1] += n
    total_files = len(rows)
    tests = [r for r in rows if r[2] != "support"]
    out = []
    out.append("# web-platform-tests custom-elements/: file-for-file ledger")
    out.append("")
    out.append(f"Every file of `custom-elements/` at commit `{COMMIT}` (vendored in `testdata/wpt/custom-elements/`, hashes in `SHA256SUMS`, fetched by `tools/wpt/fetch_custom_elements.py`) with what the C# tests do with it. The machine-readable form is `testdata/wpt/custom-elements/ledger.tsv`; both come from `tools/wpt/custom_elements_ledger.py`. The behaviour is described in `custom-elements.md`.")
    out.append("")
    out.append("The library's tests translate the DOM-level assertions of these pages into C# (`tests/OneHtml.Tests/Mutation/CustomElementTests.cs`, `CustomElementRestyleTests.cs`, `tests/OneHtml.Accessibility.Tests/ElementInternalsAriaTests.cs`). The pages are JavaScript; a test here stands for the assertions of one page, grouped by behaviour, not for one `test()` call. **Partial** means the assertions the library can express are translated and the rest is listed with its reason. The thirty `css/css-shadow/part/` and `shadow-dom/` pages that use custom elements only to make shadow hosts are translated page by page in `tests/OneHtml.Tests/Shadow/Wpt/WptShadowPartPageTests.cs`; see `wpt-shadow-dom.md`.")
    out.append("")
    out.append("| Status | Files | Test calls |")
    out.append("|---|---:|---:|")
    for k, (f, n) in by.items():
        out.append(f"| {k} | {f} | {n} |")
    out.append(f"| **all** | **{total_files}** | **{sum(n for _, n, _, _, _ in rows)}** |")
    out.append("")
    nt = len(tests)
    covered_files = by["translated"][0] + by["partial"][0]
    covered_calls = by["translated"][1] + by["partial"][1]
    all_calls = sum(n for _, n, s, _, _ in tests)
    out.append(f"Of {nt} test files, {covered_files} have C# coverage ({by['translated'][0]} translated, {by['partial'][0]} partial), holding {covered_calls} of {all_calls} test calls. \"Test calls\" counts `test()`, `promise_test()` and reactions.js helper calls in the file; a helper call stands for several tests, so the numbers show size, not a pass count.")
    out.append("")
    reasons = OrderedDict()
    for p, n, s, c, r in rows:
        if s == "none":
            reasons.setdefault(r, [0, 0])
            reasons[r][0] += 1
            reasons[r][1] += n
    out.append("## Files with no coverage, by reason")
    out.append("")
    out.append("| Reason | Files | Test calls |")
    out.append("|---|---:|---:|")
    for r, (f, n) in sorted(reasons.items(), key=lambda kv: -kv[1][0]):
        out.append(f"| {r} | {f} | {n} |")
    out.append("")
    out.append("## Files")
    out.append("")
    out.append("| File | Test calls | Status | Covered by / reason |")
    out.append("|---|---:|---|---|")
    for p, n, s, c, r in rows:
        if s == "support":
            continue
        detail = (c.replace(CE, "") + ("; " if c and r else "") + r) if s != "none" else r
        out.append(f"| `{p}` | {n} | {s} | {detail} |")
    out.append("")
    return "\n".join(out)


def main():
    rows = build()
    t, d = tsv(rows), doc(rows)
    if "--check" in sys.argv:
        ok = os.path.exists(TSV) and open(TSV).read() == t and os.path.exists(DOC) and open(DOC).read() == d
        print("up to date" if ok else "out of date")
        sys.exit(0 if ok else 1)
    open(TSV, "w", newline="\n").write(t)
    open(DOC, "w", newline="\n").write(d)
    print(f"{len(rows)} files")


if __name__ == "__main__":
    main()
