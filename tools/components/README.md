# Component parity harness

Checks the shadow-tree cascade and the accessibility tree against Chrome on pages built from real component libraries: Lit (our own sample elements written against its public API), Shoelace and Material Web. Chrome is a black box driven over the DevTools protocol; the libraries are sample inputs and are fetched at pinned versions, never committed.

```
python3 tools/components/prepare.py --work <dir>                 # needs npm; fetches the pinned packages, builds <dir>/site
bash tools/components/run-worker.sh <dir>/site <out>             # captures in the pinned Chrome, then compares
```

`prepare.py` installs the versions in `package.json` (no install scripts), bundles each file of `entries/` with the pinned esbuild into `site/<name>.js`, copies `pages/` (Shoelace's light theme is written into the pages that use it) and Shoelace's icons. The pages are ours: one per area (`lit`, `shoelace1`, `shoelace2`, `material1`, `material2`), a `dialogs-*` page for each library whose modal dialog is open, and `control.html`, plain light-DOM markup of the same element types.

`capture_components.py` serves `site/` on a loopback port and loads each page with scripts running. After the components have rendered it records, with the capture tool's file layout (`tools/capture/README.md`):

- `ax.json.gz`: `Accessibility.getFullAXTree`.
- `styles.json.gz`: `CSS.getComputedStyleForNode` for every element of the flat tree (every property Chrome reports, custom properties apart), keyed by backend node id.
- `snapshot.json.gz`, `dom.json.gz`: `DOMSnapshot.captureSnapshot` and the serialized DOM.

The DOM has to be markup the library can read, so before serializing the harness: marks every shadow root serializable (a wrapper around `attachShadow` that the page's scripts go through), writes each constructed style sheet adopted by a root or the document as a `<style data-adopted>` element at the end of that root (with the text the page gave the sheet, which the wrapper around `replaceSync` keeps; re-reading the rules would turn a shorthand that contains `var()` into empty longhands), writes form state set from script (value, checked, selected) back to attributes, and writes the role and ARIA properties custom elements set through `ElementInternals` as attributes. The accessibility tree and the styles are taken before these steps and the snapshot after them. What markup cannot carry stays invisible: event listeners (Chrome keeps a generic element that has a click handler), the top layer and inertness of a modal dialog, running animations, focus.

Two C# commands read the captures (`tools/OneHtml.Differential`):

- `OneHtml.Differential components <captures> --out <dir>`: our computed style against Chrome's for every element, per property, with the normalization of value forms and the comparison with the control page that `docs/shadow-dom.md` ("Chrome parity") describes.
- `OneHtml.Differential components <captures> --out <dir> --negative-control`: the same comparison with every 50th Chrome value replaced by one that cannot be equal. The run exits non-zero unless the comparison reports every replaced value, which shows that the normalization and the tallies cannot hide a real difference. The report from a control run is not a result.
- `OneHtml.Differential ax <captures> --out <dir> --pages <prefixes>`: the accessibility comparison of `docs/chrome-ax-differential.md`.

Licences of what the script fetches (checked at the package metadata, not redistributed): Lit BSD-3-Clause, Shoelace MIT, Material Web Apache-2.0, esbuild MIT.
