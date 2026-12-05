#!/usr/bin/env python3
"""Load the sample component pages in Chrome with scripts running and record what Chrome says about them.

    capture_components.py --site DIR --out DIR [--chrome PATH] [--pages a.html,b.html] [--no-sandbox]

The output is a set of captures in the layout tools/capture/README.md describes (so `OneHtml.Differential ax` reads it
unchanged), plus `styles.json.gz`: Chrome's computed style for every element of the flat tree, from
`CSS.getComputedStyleForNode`. The protocol is spoken with the capture tool's pipe client; Chrome is a black box.

Because the pages need their scripts, the captured DOM is serialized after they ran: every shadow root is written as a
declarative template (the pages' scripts attach roots through a wrapper that marks them serializable, which changes
nothing the cascade can see), and a constructed style sheet adopted by a root or the document is written as a
`<style data-adopted>` element at the end of that root, because serialization has no other way to carry it. Form state set from script (value, checked, selected) and the roles and ARIA properties custom elements set through
ElementInternals are written back as attributes in the same step, since markup is all the library reads. The accessibility tree and the
computed styles are taken before the second step, and the DOM snapshot after it (so its node list holds the added
elements, which have no box and change nothing else).
"""
import argparse
import functools
import http.server
import json
import os
import shutil
import sys
import tempfile
import threading
import time

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, os.path.join(HERE, "..", "capture"))
import capture as C  # noqa: E402

SCHEMA = "onehtml-capture/1"
STYLES_SCHEMA = "onehtml-component-styles/1"

PATCH = """(() => {
  // Custom elements describe themselves to assistive technology through ElementInternals; markup cannot carry that,
  // so the internals are kept to be written back as attributes before serialization.
  window.__internals = [];
  const attachInternals = HTMLElement.prototype.attachInternals;
  HTMLElement.prototype.attachInternals = function () {
    const i = attachInternals.call(this);
    window.__internals.push([this, i]);
    return i;
  };
  const attach = Element.prototype.attachShadow;
  window.__roots = [];
  // A constructed sheet's text is kept as given: reading it back from the rules re-serializes it, and a shorthand
  // that contains var() comes back as empty longhands.
  const texts = new WeakMap();
  window.__sheetText = texts;
  const replaceSync = CSSStyleSheet.prototype.replaceSync;
  CSSStyleSheet.prototype.replaceSync = function (text) { texts.set(this, String(text)); return replaceSync.call(this, text); };
  const replace = CSSStyleSheet.prototype.replace;
  CSSStyleSheet.prototype.replace = function (text) { texts.set(this, String(text)); return replace.call(this, text); };
  for (const m of ['insertRule', 'deleteRule']) {
    const orig = CSSStyleSheet.prototype[m];
    CSSStyleSheet.prototype[m] = function (...a) { texts.delete(this); return orig.apply(this, a); };
  }
  Element.prototype.attachShadow = function (init) {
    const root = attach.call(this, Object.assign({}, init, { serializable: true }));
    window.__roots.push(root);
    return root;
  };
})()"""

EXPR_READY = """(async () => {
  for (let round = 0; round < 4; round++) {
    const els = [];
    const walk = (root) => { for (const el of root.querySelectorAll('*')) { els.push(el); if (el.shadowRoot) walk(el.shadowRoot); } };
    walk(document);
    for (const r of window.__roots) for (const el of r.querySelectorAll('*')) els.push(el);
    await Promise.all(els.map((el) => (el.updateComplete ? el.updateComplete.catch(() => 0) : 0)));
    await new Promise((r) => setTimeout(r, 400));
  }
  await document.fonts.ready;
  await new Promise((r) => setTimeout(r, 1500));
  // Adjacent text nodes read back from markup as one, so merge them in the live page first: the captured trees must be
  // the trees the markup parses to. Nothing renders or computes differently.
  document.normalize();
  for (const r of window.__roots) r.normalize();
  const undef = [...document.querySelectorAll(':not(:defined)')].map((e) => e.localName);
  return JSON.stringify({ roots: window.__roots.length, undefined: undef });
})()"""

EXPR_FLATTEN = """(() => {
  let n = 0;
  const flat = (root, into) => {
    const sheets = root.adoptedStyleSheets;
    if (!sheets || !sheets.length) return;
    const st = document.createElement('style');
    st.setAttribute('data-adopted', '');
    st.textContent = [...sheets].map((s) => window.__sheetText.has(s) ? window.__sheetText.get(s) : [...s.cssRules].map((r) => r.cssText).join('\\n')).join('\\n');
    into.append(st);
    n++;
  };
  flat(document, document.head);
  for (const r of window.__roots) flat(r, r);
  // Form state set from script lives in properties; write it back to the attributes the markup parser reads.
  const all = [document, ...window.__roots];
  for (const root of all) {
    for (const el of root.querySelectorAll('input, textarea, option')) {
      if (el.localName === 'input') {
        if (['checkbox', 'radio'].includes(el.type)) { el.toggleAttribute('checked', el.checked); }
        else if (el.type !== 'file') { el.setAttribute('value', el.value); }
      } else if (el.localName === 'textarea') { el.textContent = el.value; }
      else { el.toggleAttribute('selected', el.selected); }
    }
  }
  const aria = ['ariaAtomic', 'ariaAutoComplete', 'ariaBusy', 'ariaChecked', 'ariaColCount', 'ariaColIndex', 'ariaColSpan', 'ariaCurrent',
    'ariaDescription', 'ariaDisabled', 'ariaExpanded', 'ariaHasPopup', 'ariaHidden', 'ariaInvalid', 'ariaKeyShortcuts', 'ariaLabel',
    'ariaLevel', 'ariaLive', 'ariaModal', 'ariaMultiLine', 'ariaMultiSelectable', 'ariaOrientation', 'ariaPlaceholder', 'ariaPosInSet',
    'ariaPressed', 'ariaReadOnly', 'ariaRelevant', 'ariaRequired', 'ariaRoleDescription', 'ariaRowCount', 'ariaRowIndex', 'ariaRowSpan',
    'ariaSelected', 'ariaSetSize', 'ariaSort', 'ariaValueMax', 'ariaValueMin', 'ariaValueNow', 'ariaValueText'];
  for (const [el, internals] of window.__internals) {
    if (internals.role && !el.hasAttribute('role')) el.setAttribute('role', internals.role);
    for (const p of aria) {
      const attr = 'aria-' + p.slice(4).toLowerCase();
      if (internals[p] != null && !el.hasAttribute(attr)) el.setAttribute(attr, internals[p]);
    }
  }
  return n;
})()"""


class Quiet(http.server.SimpleHTTPRequestHandler):
    def log_message(self, *a):
        pass


def serve(site):
    handler = functools.partial(Quiet, directory=site)
    srv = http.server.ThreadingHTTPServer(("127.0.0.1", 0), handler)
    threading.Thread(target=srv.serve_forever, daemon=True).start()
    return srv


def walk_dom(root):
    """Elements of the flat tree's DOM in the order a pre-order walk gives (shadow roots first), skipping user-agent roots."""
    out, stack = [], [root]
    while stack:
        n = stack.pop()
        if n.get("nodeType") == 1:
            out.append(n)
        kids = []
        for r in n.get("shadowRoots") or []:
            if r.get("shadowRootType") != "user-agent":
                kids.append(r)
        kids.extend(n.get("children") or [])
        stack.extend(reversed(kids))
    return out


def capture_page(cdp, site_url, name, outdir, env, viewport, settle_extra):
    w, h = viewport
    ctx = cdp.send("Target.createBrowserContext", {"disposeOnDetach": True})["browserContextId"]
    target = cdp.send("Target.createTarget", {"url": "about:blank", "browserContextId": ctx})["targetId"]
    sess = cdp.send("Target.attachToTarget", {"targetId": target, "flatten": True})["sessionId"]

    def send(method, params=None, timeout=60.0):
        return cdp.send(method, params, session=sess, timeout=timeout)

    def ev(expr, await_promise=False, timeout=60.0):
        r = send("Runtime.evaluate", {"expression": expr, "returnByValue": True, "awaitPromise": await_promise}, timeout)
        if "exceptionDetails" in r:
            d = r["exceptionDetails"]
            raise C.CdpError("evaluation threw: %s" % (d.get("exception", {}).get("description") or d.get("text")))
        return r.get("result", {}).get("value")

    try:
        send("Page.enable")
        send("DOM.enable")
        send("CSS.enable")
        send("Emulation.setDeviceMetricsOverride", {"width": w, "height": h, "deviceScaleFactor": 1, "mobile": False})
        send("Page.addScriptToEvaluateOnNewDocument", {"source": PATCH})
        send("Page.navigate", {"url": site_url + "/" + name})
        deadline = time.monotonic() + 60
        while True:
            try:
                if ev("document.readyState + ' ' + location.href", timeout=5.0).startswith("complete " + site_url):
                    break
            except C.CdpError:
                pass
            if time.monotonic() > deadline:
                raise C.PageTimeout("page did not finish loading")
            time.sleep(0.05)
        ready = json.loads(ev(EXPR_READY, await_promise=True, timeout=120.0))
        time.sleep(settle_extra)
        meta = {"schema": SCHEMA + "/meta", "url": site_url + "/" + name, "body_sha256": name,
                "viewport": {"width": w, "height": h, "deviceScaleFactor": 1}, "captured_at": C.utcnow(),
                "script_mode": "scripts-running", "files": {}, "warnings": [], "errors": {}, "ready": ready,
                "final_url": ev("location.href")}
        if ready["undefined"]:
            meta["warnings"].append("undefined custom elements: " + ",".join(sorted(set(ready["undefined"]))))
        os.makedirs(outdir, exist_ok=True)

        nodes = send("Accessibility.getFullAXTree")["nodes"]
        meta["files"]["ax"] = C.gz_json(os.path.join(outdir, "ax.json.gz"), {
            "schema": SCHEMA + "/ax", "frames": [{"frameId": "main", "parentFrameId": None, "url": meta["url"], "nodes": nodes}]})
        meta["ax"] = {"frames": 1, "nodes": len(nodes), "nodes_main": len(nodes)}

        # Computed style of every element of the flat tree, including those with no box (display: none, contents).
        tree = send("DOM.getDocument", {"depth": -1, "pierce": True})["root"]
        els = walk_dom(tree)
        names, index, rows, customs = [], {}, [], []
        for el in els:
            res = send("CSS.getComputedStyleForNode", {"nodeId": el["nodeId"]})["computedStyle"]
            row, cust = {}, {}
            for p in res:
                if p["name"].startswith("--"):
                    cust[p["name"]] = p["value"]
                else:
                    if p["name"] not in index:
                        index[p["name"]] = len(names)
                        names.append(p["name"])
                    row[index[p["name"]]] = p["value"]
            rows.append([el["backendNodeId"], el["nodeName"].lower(), row, cust])
        out_rows = [[b, t, [row.get(i) for i in range(len(names))], cust] for b, t, row, cust in rows]
        meta["files"]["styles"] = C.gz_json(os.path.join(outdir, "styles.json.gz"), {
            "schema": STYLES_SCHEMA, "names": names, "nodes": out_rows})
        meta["styles"] = {"elements": len(els), "properties": len(names)}

        flattened = ev(EXPR_FLATTEN)
        params = {"computedStyles": C.COMPUTED_STYLES, "includePaintOrder": True, "includeDOMRects": True,
                  "includeBlendedBackgroundColors": True, "includeTextColorOpacities": True}
        snap = send("DOMSnapshot.captureSnapshot", params)
        fmt = {"domain": "DOMSnapshot", "method": "captureSnapshot", "protocolVersion": env["protocolVersion"],
               "product": env["product"], "parameters": params}
        meta["files"]["snapshot"] = C.gz_json(os.path.join(outdir, "snapshot.json.gz"),
                                             {"schema": SCHEMA + "/snapshot", "format": fmt, "snapshot": snap})

        html = ev(C.EXPR_DOM)
        doctype = ev(C.EXPR_DOCTYPE)
        meta["files"]["dom"] = C.gz_json(os.path.join(outdir, "dom.json.gz"), {
            "schema": SCHEMA + "/dom", "doctype": doctype, "outerHTML": html})
        meta["dom"] = {"chars": len(html), "adopted_sheets_written": flattened}
        meta["ok"] = True
        with open(os.path.join(outdir, "meta.json"), "w", encoding="utf-8") as f:
            json.dump(meta, f, indent=1)
        return meta
    finally:
        try:
            cdp.send("Target.disposeBrowserContext", {"browserContextId": ctx}, timeout=10.0)
        except Exception:
            pass


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--site", required=True)
    ap.add_argument("--out", required=True)
    ap.add_argument("--chrome")
    ap.add_argument("--pages")
    ap.add_argument("--viewport", default="1280x800")
    ap.add_argument("--settle", type=float, default=0.5)
    ap.add_argument("--no-sandbox", action="store_true")
    args = ap.parse_args()
    site = os.path.abspath(os.path.expanduser(args.site))
    out = os.path.abspath(os.path.expanduser(args.out))
    chrome = args.chrome or C.find_pins()[0]
    w, h = (int(x) for x in args.viewport.split("x"))
    C.install_exit_handlers()
    # Pages come from a local server, so the offline-capture network blocks do not apply.
    C.CHROME_FLAGS[:] = [f for f in C.CHROME_FLAGS if not f.startswith(("--proxy-server", "--host-resolver-rules"))]
    srv = serve(site)
    base = "http://127.0.0.1:%d" % srv.server_address[1]
    pages = args.pages.split(",") if args.pages else sorted(p for p in os.listdir(site) if p.endswith(".html"))
    work = tempfile.mkdtemp(prefix="components-")
    cdp = C.Cdp(chrome, os.path.join(work, "profile"), ["--no-sandbox"] if args.no_sandbox else [], os.path.join(work, "chrome.stderr"))
    try:
        try:
            ver = cdp.send("Browser.getVersion", timeout=60.0)
        except C.ChromeDied:
            with open(os.path.join(work, "chrome.stderr"), errors="replace") as f:
                sys.stderr.write(f.read()[-3000:])
            raise
        env = {"product": ver["product"], "protocolVersion": ver["protocolVersion"], "revision": ver.get("revision"),
               "userAgent": ver.get("userAgent")}
        os.makedirs(out, exist_ok=True)
        with open(os.path.join(out, "environment.json"), "w") as f:
            json.dump({"schema": SCHEMA + "/environment", "chrome": env, "viewports": [args.viewport],
                       "components": json.load(open(os.path.join(site, "versions.json"))) if os.path.exists(os.path.join(site, "versions.json")) else {}}, f, indent=1)
        for name in pages:
            outdir = os.path.join(out, "captures", name[:-5], args.viewport)
            t0 = time.monotonic()
            try:
                meta = capture_page(cdp, base, name, outdir, env, (w, h), args.settle)
                C.log("%s: %d AX nodes, %d elements, %d properties, %d adopted sheets, %.1fs %s" % (
                    name, meta["ax"]["nodes"], meta["styles"]["elements"], meta["styles"]["properties"],
                    meta["dom"]["adopted_sheets_written"], time.monotonic() - t0, meta["warnings"]))
            except Exception as e:  # keep going: one broken page must not hide the others
                C.log("%s: FAILED %r" % (name, e))
    finally:
        cdp.close()
        srv.shutdown()
        shutil.rmtree(work, ignore_errors=True)


if __name__ == "__main__":
    main()
