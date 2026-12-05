"""Writes the cases that testdata/chrome/inherit-156.tsv was recorded from: an explicit `inherit` on properties that do not inherit.

Outputs into the directory given as the first argument (default: the working directory):
  inherit_cases.tsv       one case per line: `html<TAB>property,property,...`; the element measured has id `t`
  inherit_probe.html      a page that builds each case in a container and prints `html<TAB>property<TAB>value` lines into <pre id=o>

Open the page in Chrome for Testing 156.0.8078.47, for example
`chrome-headless-shell --dump-dom --virtual-time-budget=5000 file://.../inherit_probe.html`, and keep the lines of <pre id=o> as the recording.
Python 3.13, standard library only.
"""
import json
import os
import sys

cases = []


def case(markup, props):
    cases.append((markup, props))


def two(parent, child, props, head=''):
    case(head + '<div style="' + parent + '"><div id=t style="' + child + '"></div></div>', props)


LEN = 'outline-width,outline-offset'
# Lengths in font-relative units and calc() under a parent and a child with different font sizes.
for prop, extra, measured in [
    ('outline-width', 'outline-style:solid;', 'outline-width'),
    ('outline-offset', '', 'outline-offset'),
    ('border-top-width', 'border-top-style:solid;', 'border-top-width'),
    ('border-top-left-radius', '', 'border-top-left-radius'),
    ('column-gap', '', 'column-gap'),
    ('row-gap', '', 'row-gap'),
    ('text-underline-offset', '', 'text-underline-offset'),
    ('scroll-margin-top', '', 'scroll-margin-top'),
    ('flex-basis', '', 'flex-basis'),
    ('min-width', '', 'min-width'),
    ('max-width', '', 'max-width'),
    ('text-decoration-thickness', '', 'text-decoration-thickness'),
    ('perspective', '', 'perspective'),
    ('shape-margin', '', 'shape-margin'),
    ('vertical-align', '', 'vertical-align'),
]:
    # A percentage is not a line width; the library still accepts one for border widths (listed as a known gap), so those rows are not recorded.
    for v in ['1em', '1.5em', '10%', 'calc(1em + 10%)', 'calc(2em + 3px)', 'min(1em, 50px)', 'max(1em, 3px)', 'clamp(1px, 2em, 50px)', '1rem', '3px']:
        if prop == 'border-top-width' and '%' in v:
            continue
        two('font-size:10px;' + extra + prop + ':' + v, 'font-size:5px;' + extra + prop + ':inherit', measured)

# Colours: currentcolor stays the keyword and follows the child's color.
for prop in ['border-top-color', 'outline-color', 'text-decoration-color', 'background-color', 'column-rule-color', 'caret-color', 'text-emphasis-color']:
    for v in ['currentcolor', 'red', 'color-mix(in srgb, currentcolor, blue)', 'rgb(1 2 3 / .5)']:
        two('color:red;' + prop + ':' + v, 'color:blue;' + prop + ':inherit;border-top-style:solid;outline-style:solid', prop)

# var() with a plain custom property, and a registered one.
two('font-size:10px;--l:2em;outline-style:solid;outline-width:var(--l)', 'font-size:5px;outline-style:solid;outline-width:inherit', 'outline-width')
two('font-size:10px;--l:2em;outline-offset:var(--l)', 'font-size:5px;outline-offset:inherit', 'outline-offset')
reg = '<style>@property --r1 {syntax:"<length>";inherits:false;initial-value:0px} @property --r2 {syntax:"<length>";inherits:true;initial-value:0px}</style>'
two('font-size:10px;--r1:2em;outline-offset:var(--r1)', 'font-size:5px;outline-offset:inherit', 'outline-offset', reg)
two('font-size:10px;--r1:2em;outline-offset:var(--r1)', 'font-size:5px;--r1:inherit;outline-offset:var(--r1)', 'outline-offset', reg)
two('font-size:10px;--r2:2em;column-gap:var(--r2)', 'font-size:5px;column-gap:inherit', 'column-gap', reg)
two('font-size:10px;--r1:2em', 'font-size:5px;--r1:inherit;outline-offset:var(--r1)', 'outline-offset', reg)

# unset, initial, revert-layer reaching an inherit.
two('font-size:10px;outline-style:solid;outline-width:1em', 'font-size:5px;outline-style:solid;outline-width:unset', 'outline-width')
two('font-size:10px;outline-style:solid;outline-width:1em', 'font-size:5px;outline-style:solid;outline-width:initial', 'outline-width')
two('font-size:10px;outline-style:solid;outline-width:1em',
    'font-size:5px;outline-style:solid', 'outline-width',
    '<style>@layer a{#t{outline-width:inherit}} @layer b{#t{outline-width:revert-layer}}</style>')
two('font-size:10px;outline-style:solid;outline-width:1em',
    'font-size:5px;outline-style:solid', 'outline-width',
    '<style>@layer a{#t{outline-width:inherit}} @layer b{#t{outline-width:3em}}</style>')
two('font-size:10px;outline-style:solid;outline-width:1em',
    'font-size:5px;outline-style:solid', 'outline-width',
    '<style>@layer a{#t{outline-width:7px}} @layer b{#t{outline-width:inherit}} @layer c{#t{outline-width:revert-layer}}</style>')
two('font-size:10px;outline-style:solid;outline-width:1em', 'font-size:5px;outline-style:solid;outline-width:revert', 'outline-width')
# Through two levels: the grandchild takes the child's computed value, which took the grandparent's.
case('<div style="font-size:10px;outline-style:solid;outline-width:1em"><div style="font-size:20px;outline-style:solid;outline-width:inherit"><div id=t style="font-size:3px;outline-style:solid;outline-width:inherit"></div></div></div>', 'outline-width')
# Shorthand with inherit.
two('font-size:10px;outline:1em solid red;', 'font-size:5px;outline:inherit', 'outline-width,outline-style,outline-color,outline-offset')
two('font-size:10px;border-radius:1em 2em', 'font-size:5px;border-radius:inherit', 'border-top-left-radius,border-top-right-radius')
two('font-size:10px;gap:1em 2em', 'font-size:5px;gap:inherit', 'row-gap,column-gap')
two('font-size:10px;--g:2em;gap:var(--g)', 'font-size:5px;gap:inherit', 'row-gap,column-gap')

# outline-offset and outline-color: auto (CSS UI 4). Chrome 156 computes outline-color auto to the colour currentcolor gives, whatever the style.
# Chrome 156 does not take `inset` (CSS UI 4 section 3.5); it is not recorded.
for v in ['0', '-3px', '2em']:
    two('outline-style:solid;outline-width:4px;outline-offset:' + v, 'outline-style:solid;outline-width:10px;outline-offset:inherit', 'outline-offset')
    two('outline-style:solid;outline-width:4px;outline-offset:' + v, 'outline-style:solid;outline-width:10px;outline-offset:' + v, 'outline-offset')
two('', 'outline-offset:calc(1px + 2px)', 'outline-offset')
for style in ['auto', 'solid', 'none']:
    for col in ['auto', 'currentcolor', 'red', 'inherit']:
        two('color:green;outline-color:red', 'color:blue;outline-style:' + style + ';outline-color:' + col, 'outline-color,outline-style')
two('', 'outline-style:auto', 'outline-color,outline-style')
two('', 'outline-style:solid', 'outline-color')
two('color:green;outline-style:auto;outline-color:auto', 'color:blue;outline-color:inherit;outline-style:auto', 'outline-color')
two('color:green;outline-style:auto;outline-color:auto', 'color:blue;outline-color:inherit;outline-style:solid', 'outline-color')
two('', 'outline:auto', 'outline-color,outline-style,outline-width')

if __name__ == '__main__':
    out = sys.argv[1] if len(sys.argv) > 1 else '.'
    with open(os.path.join(out, 'inherit_cases.tsv'), 'w', encoding='utf-8') as f:
        for markup, props in cases:
            assert '\t' not in markup and '\n' not in markup
            f.write(markup + '\t' + props + '\n')
    data = json.dumps(cases)
    page = ('<!doctype html><meta charset=utf-8><style>body{margin:0}</style><pre id=o></pre><div id=host></div><script>\n'
            'const cases=' + data + ';\nconst out=[];\n'
            'cases.forEach(([markup,props],n)=>{\n'
            '  const c=document.createElement("div");c.innerHTML=markup;document.getElementById("host").appendChild(c);\n'
            '  const t=c.querySelector("#t");const cs=getComputedStyle(t);\n'
            '  for(const p of props.split(",")) out.push(markup+"\\t"+p+"\\t"+cs.getPropertyValue(p));\n'
            '});\n'
            'document.getElementById("o").textContent=out.join("\\n");\n</script>')
    with open(os.path.join(out, 'inherit_probe.html'), 'w', encoding='utf-8') as f:
        f.write(page)
    print(len(cases), 'cases')
