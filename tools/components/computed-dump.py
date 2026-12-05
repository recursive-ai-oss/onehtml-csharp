#!/usr/bin/env python3
"""Dump what Chrome computes for every element with an id on a page.

    computed-dump.py <page.html> <out.json> [--chrome PATH] [--no-sandbox]

The page is loaded from a temporary copy with one script appended, headless, with `--dump-dom`; the script writes
`getComputedStyle` of each element that has an id (every property Chrome lists except the layout-resolved sizes) into the
serialized page, and this tool reads it back. The output is `{"<id>": {"<property>": "<value>", ...}, ...}`. Chrome is a black
box here; use it to write down what a user-agent default or a computed value is before encoding it in a test.
"""
import argparse
import html
import json
import os
import re
import subprocess
import sys
import tempfile

SCRIPT = """<pre id="__out"></pre><script>
const skip = /^(width|height|inline-size|block-size|perspective-origin|transform-origin|min-|max-)/;
const out = {};
for (const el of document.querySelectorAll('[id]')) {
  if (el.id === '__out') continue;
  const cs = getComputedStyle(el); const r = {};
  for (const p of cs) { if (!skip.test(p)) r[p] = cs.getPropertyValue(p); }
  out[el.id] = r;
}
document.getElementById('__out').textContent = JSON.stringify(out);
</script>"""


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("page")
    ap.add_argument("out")
    ap.add_argument("--chrome", default=os.environ.get("CHROME", "chrome"))
    ap.add_argument("--no-sandbox", action="store_true")
    a = ap.parse_args()
    with open(a.page, encoding="utf-8") as f:
        text = f.read()
    i = text.lower().rfind("</body>")
    text = (text[:i] + SCRIPT + text[i:]) if i >= 0 else text + SCRIPT
    with tempfile.TemporaryDirectory() as d:
        page = os.path.join(d, "page.html")
        with open(page, "w", encoding="utf-8") as f:
            f.write(text)
        cmd = [a.chrome, "--headless", "--disable-gpu", "--user-data-dir=" + os.path.join(d, "profile"),
               "--window-size=1280,800", "--dump-dom", "file://" + page]
        if a.no_sandbox:
            cmd.insert(2, "--no-sandbox")
        res = subprocess.run(cmd, capture_output=True, text=True, timeout=120, check=False)
    m = re.search(r'<pre id="__out">(.*?)</pre>', res.stdout, re.S)
    if not m:
        sys.exit("no output from Chrome: " + res.stderr[-400:])
    data = json.loads(html.unescape(m.group(1)))
    with open(a.out, "w", encoding="utf-8", newline="\n") as f:
        json.dump(data, f, indent=0, sort_keys=True)
        f.write("\n")
    print(len(data), "elements")


main()
