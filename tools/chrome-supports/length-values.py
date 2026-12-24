#!/usr/bin/env python3
"""What headless Chrome answers to CSS.supports() for the values of the properties the library judges against their full grammar.

    python3 tools/chrome-supports/length-values.py <chrome>

Writes testdata/css/length-property-values.tsv: property, value, yes or no, tab separated. Python 3 standard library.
"""
import html
import json
import pathlib
import re
import subprocess
import sys
import tempfile

PROPERTIES = """width height min-width min-height max-width max-height margin-top margin-right margin-bottom margin-left
border-top-width border-right-width border-bottom-width border-left-width text-indent vertical-align mask-position -webkit-mask-position""".split()

UNITS = "px cm mm Q in pt pc em ex ch ic cap lh rem rex rch ric rcap rlh vw vh vi vb vmin vmax svw svh lvw lvh dvw dvh svi lvb dvmin dvmax cqw cqh cqi cqb cqmin cqmax PX Em".split()

VALUES = ["0", "-0", "-1px", "1.5em", "2%", "-2%", "1E2px", ".5px", "+1px", "1x", "1fr", "1s", "abc", "1px !ie", "100px\\9"] + ["1" + u for u in UNITS] + """
calc(1px + 2px)
calc(100% - 10px)
calc(50% + 1em)
calc(-1px)
calc(1px + 1cqw + 1dvh)
calc(1)
-webkit-calc(1px + 1px)
-moz-calc(1px + 1px)
min(1px, 2%)
max(10px, 5vw)
clamp(1px, 50%, 3px)
clamp(none, 50%, 3px)
round(10px, 3px)
round(up, 10%, 3px)
mod(10px, 3px)
rem(10px, 3px)
abs(-1px)
hypot(3px, 4px)
calc(1px * sign(1em - 1px))
calc(1px * sqrt(4))
calc(1px * pow(2, 2))
calc(1px * exp(1))
calc(1px * log(8, 2))
calc(sin(90deg) * 1px)
calc(1px * atan2(1px, 1px) / 1deg)
calc(10px / 2px * 1px)
calc(1px * sibling-index())
calc(1px * sibling-count())
progress(1px, 0px, 2px)
calc(1px * progress(1px, 0px, 2px))
calc(1px * random(1, 2))
random(1px, 2px)
env(safe-area-inset-top)
env(safe-area-inset-top, 10px)
min(100%, env(safe-area-inset-top, 1px))
var(--a)
var(--a, 1px)
attr(data-x type(<length>), 1px)
if(style(--a: 1): 1px; else: 2px)
first-valid(1px)
light-dark(1px, 2px)
calc-interpolate(0.5, 0%: 1px, 100%: 2px)
calc-mix(50%, 1px, 2px)
calc-size(auto, size)
calc-size(min-content, size + 10px)
calc-size(max-content, size)
calc-size(fit-content, size * 2)
calc-size(stretch, size)
calc-size(any, 10px)
calc-size(1px, size)
calc-size(calc-size(auto, size), size)
anchor-size(width)
anchor-size(--a height, 10px)
anchor-size(self-block)
anchor-size(--a)
anchor-size()
calc(anchor-size(width) + 1px)
min(anchor-size(width), 50%)
anchor(left)
anchor(--a top, 1px)
auto
AUTO
none
min-content
max-content
fit-content
fit-content(10px)
fit-content(50%)
stretch
contain
-webkit-fill-available
-webkit-fit-content
-webkit-min-content
-webkit-max-content
-moz-fit-content
-moz-max-content
-moz-min-content
-moz-available
intrinsic
min-intrinsic
-internal-extend-to-zoom
-webkit-auto
-moz-auto
-webkit-baseline-middle
baseline
sub
super
top
text-top
middle
bottom
text-bottom
center
first baseline
last baseline
thin
medium
thick
THIN
hanging 1px
1px hanging
1px each-line
1px hanging each-line
calc(1px) hanging
hanging
left
left top
1px 2px
1px center
right 1px bottom 2px
left 1px top
center, 1px 2px
left top, right bottom
inherit
initial
unset
revert
revert-layer
revert-rule""".split("\n")

PAGE = """<!doctype html><body><script>
const out = [];
for (const p of __P__) for (const v of __V__) out.push(p + '\\t' + v + '\\t' + (CSS.supports(p, v) ? 'yes' : 'no'));
const pre = document.createElement('pre'); pre.id = 'result'; pre.textContent = out.join('\\n'); document.body.appendChild(pre);
</script>"""


def main():
    chrome = sys.argv[1]
    with tempfile.TemporaryDirectory() as d:
        page = pathlib.Path(d) / "p.html"
        page.write_text(PAGE.replace("__P__", json.dumps(PROPERTIES)).replace("__V__", json.dumps(VALUES)))
        out = subprocess.run([chrome, "--headless=new", "--no-sandbox", "--disable-gpu", "--user-data-dir=" + d + "/u", "--dump-dom", page.as_uri()],
                             capture_output=True, text=True, timeout=200).stdout
    rows = html.unescape(re.search(r'<pre id="result">(.*?)</pre>', out, re.S).group(1))
    target = pathlib.Path(__file__).resolve().parents[2] / "testdata/css/length-property-values.tsv"
    target.write_text("# CSS.supports(property, value) in Chrome for Testing 156.0.8078.47, written by tools/chrome-supports/length-values.py.\n" + rows + "\n", newline="\n")
    print(len(rows.split("\n")), "rows")


if __name__ == "__main__":
    main()
