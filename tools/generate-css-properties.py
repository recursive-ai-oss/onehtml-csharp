#!/usr/bin/env python3
"""Generates the CSS property table of RecursiveAI.OneHtml from the w3c/webref CSS extract.

Input (fetched once; its SHA-256 is checked against the pin below and written into the generated file):
  css.json  `ed/css.json` of the `@webref/css@latest` branch of https://github.com/w3c/webref,
            pinned at commit PIN_COMMIT. The extract is machine-read from the W3C and WHATWG CSS specs' property
            definition tables (MIT licence for the data format; the text stays under the W3C Software and
            Document Licence).
  Fetch:    git clone --filter=blob:none --no-checkout https://github.com/w3c/webref.git webref
            git -C webref fetch origin '+refs/heads/@webref/css@latest:refs/remotes/origin/css-latest'
            git -C webref show PIN_COMMIT:ed/css.json > css.json

Rows the pinned extract does not have (OVERRIDES below): CSS Grid Layout 3 (https://drafts.csswg.org/css-grid-3/) renamed
`flow-tolerance` to `fit-tolerance` (the extract has the new name only) and leaves the orientation and packing of a grid lanes
container open (2.3 "TBD property"; the dense keyword is described in 4.3). Browsers and the web-platform-tests tentative
parsing tests (css/css-grid/grid-lanes/tentative/parsing/) still use `flow-tolerance`, `grid-lanes-direction`, `grid-lanes-pack`
and the `grid-lanes` shorthand, so those four rows are added here, each with the grammar the tests exercise.
Browser properties with no specification are added here too, as observed in Chrome: the two halves of `border-spacing`,
`-webkit-box-direction` and `app-region`.

Usage: tools/generate-css-properties.py <path to css.json>

Output (relative to the repository root):
  src/OneHtml/Css/Generated/PropertyTableData.g.cs

Deterministic: running it again on the same input changes nothing.
"""
import hashlib
import json
import re
import sys
import os

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
PIN_COMMIT = "bb927df3d6cc86f1c0beca204844a170a0843a18"
PIN_DATE = "2026-10-22"
PIN_SHA256 = "30cb8daa786d6c27a1f74c5d413311c785ee0eec1dd34c65e8a4e6681c86baca"

INITIAL_VALUE, INITIAL_SEE_LONGHANDS, INITIAL_USER_AGENT, INITIAL_NOT_DEFINED, INITIAL_MISSING = range(5)
INH_NO, INH_YES, INH_SEE_LONGHANDS, INH_UNSPECIFIED = range(4)
LOGICAL_WORD = re.compile(r"(^|-)(block|inline|start|end)(-|$)")


# Rows added to the extract. Each is a webref-shaped property record; `source` is kept in the generated header.
OVERRIDES = [
    {"name": "flow-tolerance", "legacyAliasOf": "fit-tolerance", "syntax": "normal | <length-percentage [0,∞]> | infinite"},
    {"name": "grid-lanes-direction", "initial": "normal", "appliesTo": "grid lanes containers", "inherited": "no",
     "percentages": "n/a", "computedValue": "specified keyword(s)",
     "syntax": "normal | [ row | column ] [ fill-reverse || track-reverse ]?"},
    {"name": "grid-lanes-pack", "initial": "normal", "appliesTo": "grid lanes containers", "inherited": "no",
     "percentages": "n/a", "computedValue": "specified keyword", "syntax": "normal | dense"},
    {"name": "grid-lanes", "initial": "see individual properties", "appliesTo": "grid lanes containers", "inherited": "see individual properties",
     "percentages": "see individual properties", "computedValue": "see individual properties",
     "longhands": ["grid-template-rows", "grid-template-columns", "grid-template-areas", "grid-lanes-direction"],
     "syntax": "[ <'grid-template-areas'> || <track-list> || <'grid-lanes-direction'> ]"},
    # Non-standard: the two halves of border-spacing (see LONGHAND_PATCHES).
    {"name": "-webkit-border-horizontal-spacing", "initial": "0", "inherited": "yes", "computedValue": "absolute length", "syntax": "<length [0,∞]>"},
    {"name": "-webkit-border-vertical-spacing", "initial": "0", "inherited": "yes", "computedValue": "absolute length", "syntax": "<length [0,∞]>"},
    {"name": "-webkit-box-direction", "initial": "normal", "inherited": "no", "syntax": "normal | reverse"},
    # Non-standard (no specification): marks the draggable regions of a frameless application window. Not inherited.
    {"name": "app-region", "initial": "none", "inherited": "no", "syntax": "none | drag | no-drag"},
    {"name": "-webkit-app-region", "legacyAliasOf": "app-region", "syntax": "none | drag | no-drag"},
]


# The legacy -webkit- names Chrome 156 takes for a property of the table and the extract does not list as aliases (found by black-box
# CSS.supports, style-attribute and computed-value probes). Each becomes a legacy name alias of its target: a row with the target's grammar
# and longhands. A few of them take only part of the target's grammar, or other keywords: CssLegacyValues in the library.
LEGACY_ALIASES = {
    "-webkit-%s-%s" % (box, side): "%s-%s" % (box, logical)
    for box in ("margin", "padding")
    for side, logical in (("start", "inline-start"), ("end", "inline-end"), ("before", "block-start"), ("after", "block-end"))
}
LEGACY_ALIASES.update({
    "-webkit-border-%s%s" % (side, part): "border-%s%s" % (logical, part)
    for side, logical in (("start", "inline-start"), ("end", "inline-end"), ("before", "block-start"), ("after", "block-end"))
    for part in ("", "-color", "-style", "-width")
})
LEGACY_ALIASES.update({
    "-webkit-%slogical-%s" % (limit, side): "%s%s-size" % (limit, axis)
    for limit in ("", "min-", "max-")
    for side, axis in (("width", "inline"), ("height", "block"))
})
LEGACY_ALIASES.update({"-webkit-column-%s" % n: "column-%s" % n for n in ("count", "gap", "rule", "rule-color", "rule-style", "rule-width", "span", "width")})
LEGACY_ALIASES.update({"-webkit-column-break-%s" % n: "break-%s" % n for n in ("after", "before", "inside")})
LEGACY_ALIASES.update({"-webkit-%s" % n: n for n in (
    "box-decoration-break", "clip-path", "columns", "font-feature-settings", "hyphenate-character", "line-break", "opacity", "print-color-adjust",
    "ruby-position", "shape-image-threshold", "shape-margin", "shape-outside", "text-emphasis", "text-emphasis-color", "text-emphasis-position",
    "text-emphasis-style", "text-orientation", "user-select", "writing-mode")})
LEGACY_ALIASES["-webkit-text-combine"] = "text-combine-upright"


# Longhand lists the pinned extract leaves out. `text-box` is a shorthand of text-box-trim and text-box-edge in CSS Inline 3
# (https://drafts.csswg.org/css-inline-3/#text-box-shorthand) but the extract's row has no longhands.
LONGHAND_PATCHES = {
    "text-box": ["text-box-trim", "text-box-edge"],
    # CSS Tables 3 has one property; Chrome 156 (black box) makes it the shorthand of the two -webkit- halves, which real style sheets set.
    "border-spacing": ["-webkit-border-horizontal-spacing", "-webkit-border-vertical-spacing"],
    # CSS Fragmentation 3 section 3.4: the CSS 2 names are legacy shorthands of the break-* properties.
    "page-break-after": ["break-after"],
    "page-break-before": ["break-before"],
    "page-break-inside": ["break-inside"],
}


# The legacy flexible box properties the Compatibility Standard (https://compat.spec.whatwg.org/) keeps for `display: -webkit-box`. The extract
# lists their names with no definition, so each gets the grammar, initial value and inheritance browsers implement (none inherits).
# `-webkit-box-direction` has no row in the extract at all and is added to OVERRIDES.
PROPERTY_PATCHES = {
    # Rows whose extract entry has no definition table: SVG 2 section 13.2.4 (gradient stops) and CSS Multi-column 1 section 3.1.
    "stop-color": {"initial": "black", "inherited": "no"},
    "stop-opacity": {"initial": "1", "inherited": "no"},
    "column-width": {"initial": "auto", "inherited": "no"},
    "-webkit-box-align": {"initial": "stretch", "inherited": "no", "syntax": "stretch | start | center | end | baseline"},
    "-webkit-box-flex": {"initial": "0", "inherited": "no", "syntax": "<number>"},
    "-webkit-box-ordinal-group": {"initial": "1", "inherited": "no", "syntax": "<integer [1,∞]>"},
    "-webkit-box-orient": {"initial": "horizontal", "inherited": "no", "syntax": "horizontal | vertical | inline-axis | block-axis"},
    "-webkit-box-pack": {"initial": "start", "inherited": "no", "syntax": "start | center | end | justify"},
}


# Editor's placeholders in a draft, not properties: CSS Backgrounds 4 has a "background-tbd" definition table standing in for names not yet chosen.
PLACEHOLDERS = {"background-tbd"}


def cs(s):
    if s is None:
        return "null"
    out = []
    for ch in s:
        o = ord(ch)
        if ch == '"':
            out.append('\\"')
        elif ch == "\\":
            out.append("\\\\")
        elif o < 0x20 or o > 0x7E:
            out.append("\\u%04X" % o if o < 0x10000 else "".join("\\u%04X" % u for u in
                       (0xD800 + ((o - 0x10000) >> 10), 0xDC00 + ((o - 0x10000) & 0x3FF))))
        else:
            out.append(ch)
    return '"' + "".join(out) + '"'


def classify_initial(p):
    v = p.get("initial")
    if v is None:
        return INITIAL_MISSING, None
    low = v.strip().lower()
    if low == "see individual properties":
        return INITIAL_SEE_LONGHANDS, None
    if low == "depends on user agent":
        return INITIAL_USER_AGENT, None
    if low == "not defined for shorthand properties":
        return INITIAL_NOT_DEFINED, None
    return INITIAL_VALUE, v.strip()


def classify_inherited(p):
    v = (p.get("inherited") or "").strip().lower()
    if v.startswith("yes"):
        return INH_YES
    if v.startswith("no"):
        return INH_NO
    if v.startswith("see individual"):
        return INH_SEE_LONGHANDS
    return INH_UNSPECIFIED


def main():
    path = sys.argv[1]
    with open(path, "rb") as f:
        raw = f.read()
    digest = hashlib.sha256(raw).hexdigest()
    if digest != PIN_SHA256:
        sys.exit("css.json does not match the pinned SHA-256 (%s)" % digest)
    props = json.loads(raw)["properties"]
    have = {p["name"] for p in props}
    for o in OVERRIDES:
        assert o["name"] not in have, o["name"]
        props.append(o)
    for p in props:
        if p["name"] in LONGHAND_PATCHES:
            assert not p.get("longhands"), p["name"]
            p["longhands"] = LONGHAND_PATCHES[p["name"]]
        if p["name"] in PROPERTY_PATCHES:
            for k, v in PROPERTY_PATCHES[p["name"]].items():
                assert not p.get(k), (p["name"], k)
                p[k] = v
    by_name = {p["name"]: p for p in props}
    for name in sorted(LEGACY_ALIASES):
        target = by_name[LEGACY_ALIASES[name]]
        assert not target.get("legacyAliasOf"), name
        row = by_name.get(name)
        if row is None:
            row = {"name": name}
            props.append(row)
        assert not row.get("legacyAliasOf"), name
        row["legacyAliasOf"] = target["name"]
        for key in ("syntax", "longhands", "resetLonghands"):
            if key in target:
                row[key] = target[key]
    assert PLACEHOLDERS <= {p["name"] for p in props}
    props = [p for p in props if p["name"] not in PLACEHOLDERS]
    props.sort(key=lambda p: p["name"])
    names = [p["name"] for p in props]
    assert len(set(names)) == len(names)

    rows = []
    stats = {"shorthands": 0, "prose": []}
    for p in props:
        ik, iv = classify_initial(p)
        inh = classify_inherited(p)
        longhands = p.get("longhands") or []
        reset = p.get("resetLonghands") or []
        group = p.get("logicalPropertyGroup")
        logical = bool(group) and bool(LOGICAL_WORD.search(p["name"]))
        flags = (1 if longhands else 0) | (2 if logical else 0)
        if longhands:
            stats["shorthands"] += 1
        if ik != INITIAL_VALUE:
            stats["prose"].append(p["name"])
        rows.append(
            "        P(%s, %s, %d, %d, %s, %s, %s, %s, %s, %s, %s, %s, %d)," % (
                cs(p["name"]), cs(iv), ik, inh,
                cs(p.get("appliesTo")), cs(p.get("percentages")), cs(p.get("computedValue")), cs(p.get("syntax")),
                cs(p.get("legacyAliasOf")),
                cs(" ".join(longhands)) if longhands else "null",
                cs(" ".join(reset)) if reset else "null",
                cs(group), flags))

    chunk = 80
    parts = []
    for i in range(0, len(rows), chunk):
        parts.append(
            "    private static void Fill%d(List<PropertyInfo> list)\n    {\n"
            "        static PropertyInfo P(string name, string? initial, int initialKind, int inherited, string? appliesTo,\n"
            "            string? percentages, string? computedValue, string? syntax, string? aliasOf, string? longhands,\n"
            "            string? resetLonghands, string? logicalGroup, int flags) =>\n"
            "            new(name, initial, (PropertyInitialKind)initialKind, (PropertyInheritance)inherited, appliesTo, percentages,\n"
            "                computedValue, syntax, aliasOf, longhands, resetLonghands, logicalGroup, (flags & 1) != 0, (flags & 2) != 0);\n\n"
            "        PropertyInfo[] rows =\n        [\n%s\n        ];\n        list.AddRange(rows);\n    }\n"
            % (i // chunk, "\n".join(rows[i:i + chunk])))
    calls = "\n".join("        Fill%d(list);" % k for k in range(len(parts)))

    text = """// <auto-generated>
// Generated by tools/generate-css-properties.py. Do not edit.
// Source: ed/css.json of https://github.com/w3c/webref (branch @webref/css@latest)
//   commit %(commit)s, committed %(date)s, SHA-256 %(sha)s.
// Four rows come from the generator's OVERRIDES instead (flow-tolerance, grid-lanes-direction, grid-lanes-pack, grid-lanes): the
// extract has no row for them; their source is https://drafts.csswg.org/css-grid-3/ (editor's draft of 21 October 2026, which
// renamed flow-tolerance to fit-tolerance and leaves the orientation property open) and the web-platform-tests tentative parsing
// tests css/css-grid/grid-lanes/tentative/parsing/ at commit ffc4686d117de150daf1287809302e3edea82dc6.
// The -webkit-box-* properties get a grammar, initial value and inheritance from the generator's PROPERTY_PATCHES (the Compatibility
// Standard names them without defining them), and -webkit-box-direction is added to OVERRIDES.
// The -webkit- legacy name aliases of LEGACY_ALIASES in the generator (logical margin, padding, border and size names, the column names
// and others) are added as Chrome 156 (black box) takes them.
// app-region and its -webkit- alias are added to OVERRIDES too: a non-standard property the Chromium family uses to mark draggable regions of a frameless window.
// -webkit-border-horizontal-spacing and -webkit-border-vertical-spacing are added to OVERRIDES as well: the non-standard longhands of
// border-spacing, which Chrome 156 (black box) makes their shorthand.
// stop-color, stop-opacity and column-width get an initial value and inheritance from PROPERTY_PATCHES, and the background-tbd placeholder
// is left out.
// text-box gets its two longhands from the generator's LONGHAND_PATCHES: CSS Inline 3 defines it as a shorthand of text-box-trim and
// text-box-edge (https://drafts.csswg.org/css-inline-3/#text-box-shorthand), but the extract's row lists none.
// The data is extracted from the W3C and WHATWG CSS specifications' property definitions; see
// THIRD-PARTY-NOTICES.md for the licences.
// </auto-generated>
#nullable enable
using System.Collections.Generic;

namespace RecursiveAI.OneHtml.Css;

internal static class PropertyTableData
{
    public const string SourceCommit = "%(commit)s";
    public const string SourceDate = "%(date)s";
    public const string SourceSha256 = "%(sha)s";

    public static PropertyInfo[] Create()
    {
        var list = new List<PropertyInfo>(%(count)d);
%(calls)s
        return list.ToArray();
    }

%(parts)s}
""" % {"commit": PIN_COMMIT, "date": PIN_DATE, "sha": PIN_SHA256, "count": len(rows), "calls": calls,
       "parts": "\n".join(parts)}

    out = os.path.join(ROOT, "src/OneHtml/Css/Generated/PropertyTableData.g.cs")
    os.makedirs(os.path.dirname(out), exist_ok=True)
    with open(out, "w", encoding="utf-8", newline="\n") as f:
        f.write(text)
    print("properties %d, shorthands %d, prose-initial %d" % (len(rows), stats["shorthands"], len(stats["prose"])))


main()
