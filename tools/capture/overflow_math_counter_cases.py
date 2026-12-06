"""Writes the cases that testdata/chrome/overflow-math-counter-156.tsv was recorded from: the legacy `overflow: overlay` keyword, `display: math`
and the style argument of counter() and counters().

Outputs into the directory given as the first argument (default: the working directory):
  omc_cases.tsv   one case per line: `html<TAB>property,property,...`; the element measured has id `t`. A property written `::before|content` is read
                  from the pseudo-element.
  omc_probe.html  a page that builds each case in a container and prints `html<TAB>property<TAB>value` lines into <pre id=o>

Open the page in Chrome for Testing 156.0.8078.47, for example
`chrome-headless-shell --dump-dom --virtual-time-budget=5000 file://.../omc_probe.html`, and keep the lines of <pre id=o> as the recording.
Python 3.13, standard library only.
"""
import json
import os
import sys

cases = []


def case(markup, props):
    cases.append((markup, props))


# overflow: overlay parses and computes as auto.
for p in ['overflow-x', 'overflow-y']:
    for v in ['overlay', 'OVERLAY', 'auto', 'visible', 'overlay overlay', 'overlays']:
        case('<div id=t style="' + p + ':' + v + '"></div>', p)
case('<div id=t style="overflow-x:overlay;overflow-x:bogus"></div>', 'overflow-x')
for v in ['overlay', 'overlay hidden', 'hidden overlay', 'visible overlay', 'overlay visible', 'overlay clip', 'clip overlay', 'overlay overlay', 'overlay scroll auto']:
    case('<div id=t style="overflow:' + v + '"></div>', 'overflow,overflow-x,overflow-y')
case('<div id=t style="overflow:hidden;overflow:overlay"></div>', 'overflow,overflow-x,overflow-y')
case('<div id=t style="overflow:hidden;overflow:overlay bogus"></div>', 'overflow,overflow-x,overflow-y')
for p in ['overflow-block', 'overflow-inline']:
    case('<div id=t style="' + p + ':overlay"></div>', p + ',overflow-x,overflow-y')
case('<div id=t style="overflow-x:overlay;overflow-y:visible"></div>', 'overflow-x,overflow-y,overflow')
case('<div id=t style="overflow-x:overlay;overflow-y:clip"></div>', 'overflow-x,overflow-y,overflow')

# display: math.
for v in ['math', 'inline math', 'block math', 'MATH', 'flow math', 'math flow', 'inline-math', 'block-math', 'math list-item', 'inline flow-root math']:
    case('<div id=t style="display:' + v + '"></div>', 'display')
case('<span id=t style="display:math"></span>', 'display')
case('<div style="display:flex"><span id=t style="display:math"></span></div>', 'display')
case('<div style="display:grid"><span id=t style="display:inline math"></span></div>', 'display')
case('<div id=t style="float:left;display:math"></div>', 'display')
case('<div id=t style="position:absolute;display:inline math"></div>', 'display')
case('<div id=t style="position:absolute;display:math"></div>', 'display')
case('<div id=t style="float:left;display:inline math"></div>', 'display')
case('<math id=t></math>', 'display')
case('<math id=t style="display:block"></math>', 'display')
case('<math id=t style="display:block math"></math>', 'display')
case('<math id=t style="display:inline math"></math>', 'display')
case('<math id=t style="display:math"></math>', 'display')
case('<style>#t{display:block math;display:bogus}</style><div id=t></div>', 'display')

# counter() and counters(): the style is a <counter-style-name> other than none, or symbols(). An invalid declaration is dropped, so the earlier one wins.
STYLES = [
    'decimal', 'DECIMAL', 'none', 'NONE', 'symbols(cyclic "*")', 'symbols("*")', 'symbols(numeric "0" "1")', 'symbols(fixed "a" "b")', 'symbols()', 'symbols(numeric "0")',
    '"x"', '1', 'inherit', 'initial', 'unset', 'revert', 'default', 'upper-roman', 'foo', 'decimal foo', 'decimal decimal', 'url(x)', 'foo()', 'type()',
    'disc', 'lower-alpha', '-foo', '--foo', 'symbols(cyclic "a") x',
]
for st in STYLES:
    case('<style>#t::before{content:"early";content:counter(c, ' + st + ')}</style><div id=t></div>', '::before|content')
    case('<style>#t::before{content:"early";content:counters(c, ".", ' + st + ')}</style><div id=t></div>', '::before|content')
for body in ['counter(c)', 'counter(c,)', 'counter(c, decimal,)', 'counter(c, decimal, decimal)', 'counter(none)', 'counter(inherit)', 'counter(default)', 'counter(c ,decimal)',
             'counters(c, ".")', 'counters(c, ".", )', 'counters(c)', 'counters(c, x)', 'counters(c, ".", decimal, x)', 'counter("c")', 'counter(c, decimal) "a" counter(d, none)']:
    case('<style>#t::before{content:"early";content:' + body + '}</style><div id=t></div>', '::before|content')

if __name__ == '__main__':
    out = sys.argv[1] if len(sys.argv) > 1 else '.'
    with open(os.path.join(out, 'omc_cases.tsv'), 'w', encoding='utf-8') as f:
        for markup, props in cases:
            assert '\t' not in markup and '\n' not in markup
            f.write(markup + '\t' + props + '\n')
    data = json.dumps(cases)
    page = ('<!doctype html><meta charset=utf-8><style>body{margin:0}</style><pre id=o></pre><div id=host></div><script>\n'
            'const cases=' + data + ';\nconst out=[];\n'
            'cases.forEach(([markup,props],n)=>{\n'
            '  const c=document.createElement("div");c.innerHTML=markup;document.getElementById("host").appendChild(c);\n'
            '  const t=c.querySelector("#t");\n'
            '  for(const p of props.split(",")){const i=p.indexOf("|");const cs=i<0?getComputedStyle(t):getComputedStyle(t,p.slice(0,i));\n'
            '    out.push(markup+"\\t"+p+"\\t"+cs.getPropertyValue(i<0?p:p.slice(i+1)));}\n'
            '  c.remove();\n'
            '});\n'
            'document.getElementById("o").textContent=out.join("\\n");\n</script>')
    with open(os.path.join(out, 'omc_probe.html'), 'w', encoding='utf-8') as f:
        f.write(page)
    print(len(cases), 'cases')
