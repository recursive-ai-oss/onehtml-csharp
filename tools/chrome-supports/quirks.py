#!/usr/bin/env python3
# What headless Chrome makes of unitless lengths and hashless colours in quirks and standards documents, for every property
# name in the property table and in the places CSS can be written. Usage: quirks.py <chrome>
import html, json, re, subprocess, sys, tempfile, pathlib

PAGE_SCRIPT = r"""
const props = __PROPS__;
const values = ['3', '3.5', '-3', '+3', '1e1', '3 4', '1 2 3 4', '3px 4', 'solid 3', '3 solid', '3 solid red', 'rect(1 2 3 4)', 'rect(1, 2, 3, 4)', '3 serif', 'bold 3 serif', '12px/3 serif', '3 none', 'none 3', '1 1 3', 'left 3', '3 top',
  'ff0000', '123456', '123', '1234', 'fff', 'abc', 'abcd', 'ff00ff00', '00f', '0f0', '1e3', '12ab', '000', '0', '1px solid ff0000', 'solid ff0000', 'ff0000 00ff00', 'url(x) ff0000', 'ff0000 3', '1.0', '-123', '+123', '1234567', '12abc', '1abc', '#fff 123'];
const run = (arg) => { const [props, values] = arg; const e = document.createElement('div'); const out = {};
  for (const p of props) for (const v of values) { e.setAttribute('style', p + ':' + v); if (e.style.length) out[p + ': ' + v] = e.style.cssText; } return [document.compatMode, out]; };
const contexts = () => {
    const out = [];
    const log = (k, v) => out.push(k + ' = ' + JSON.stringify(v));
    const add = css => { const s = document.createElement('style'); s.textContent = css; document.head.appendChild(s); return s.sheet; };
    const rules = sh => [...sh.cssRules].map(r => r.cssText).join(' ');
    log('sheet rule', rules(add('.a{top:3;color:ff0000;width:calc(3);height:calc(1px + 3);margin:1 2 !important;left:var(--x);--y:3;padding:min(3,4)}')));
    log('nested', rules(add('.n{& b{top:3}; @media screen{left:3; i{right:3}}}')));
    log('media', rules(add('@media screen{.m{top:3}} @layer l{.m{left:3}} @container (width>0){.m{top:3}} @scope (body){p{top:3}} @starting-style{.m{top:3}}')));
    log('media query', rules(add('@media (min-width:3){.m{top:1px}} @container (min-width:3){.m{top:1px}}')));
    log('keyframes', rules(add('@keyframes k{to{top:3;color:ff0000}}')));
    log('page', rules(add('@page{margin:3;margin-top:4}')));
    log('font-face etc', rules(add('@position-try --a{top:3;width:4}')));
    log('supports rule', rules(add('@supports (top:3){.s{top:1px}} @supports (color:ff0000){.s{top:2px}} @supports selector(a){.t{top:3}}')));
    const d = document.createElement('div'); d.id = 'd'; document.body.appendChild(d);
    log('supports applied', (add('#d{position:relative}@supports (top:3){#d{left:1px}} @supports (color:ff0000){#d{top:2px}}'), [getComputedStyle(d).left, getComputedStyle(d).top]));
    log('CSS.supports 2', [CSS.supports('top', '3'), CSS.supports('color', 'ff0000'), CSS.supports('margin', '1 2'), CSS.supports('background-color', 'ff0000')]);
    log('CSS.supports 1', [CSS.supports('top:3'), CSS.supports('(top:3)'), CSS.supports('color:ff0000')]);
    log('matchMedia', [matchMedia('(min-width:3)').matches, matchMedia('(min-width:3)').media]);
    d.removeAttribute('style'); d.style.setProperty('top', '3'); d.style.left = '4'; d.style.color = 'ff0000'; d.style.margin = '1 2'; log('cssom property', d.style.cssText);
    d.style.cssText = 'top:5;color:00ff00'; log('cssom cssText', d.style.cssText);
    d.setAttribute('style', 'top:3;color:ff0000;margin:10 20;font-size:30'); log('attr', d.style.cssText); log('attr getAttribute', d.getAttribute('style'));
    log('computed', ['top', 'color', 'margin-left', 'font-size'].map(p => getComputedStyle(d).getPropertyValue(p)));
    const sh = add('.r{}'); const st = sh.cssRules[0].style; st.setProperty('top', '3'); st.color = 'ff0000'; log('rule setProperty', sh.cssRules[0].cssText);
    sh.cssRules[0].style.cssText = 'top:5;color:00ff00'; log('rule cssText', sh.cssRules[0].cssText);
    sh.insertRule('.i{top:3;color:ff0000}', 0); log('insertRule', sh.cssRules[0].cssText);
    const c = new CSSStyleSheet(); c.replaceSync('.c{top:3;color:ff0000}'); log('constructed', rules(c));
    for (const [p, v] of [['top', 'var(--v)'], ['color', 'var(--c)'], ['margin', 'var(--v)'], ['margin', '1px var(--v)'], ['border-color', 'var(--c)'], ['top', 'var(--none, 3)'], ['top', 'calc(var(--v) * 1)'], ['top', 'attr(data-v type(<number>))'], ['top','attr(data-v)'], ['top', 'if(else: 3)'], ['top','env(nothing, 3)'],['top','first-valid(3)'],['top','light-dark(3,3)'],['color','light-dark(ff0000,ff0000)'],['color','color-mix(in srgb, ff0000, red)']]) {
      d.setAttribute('style', `--v:3;--c:ff0000;position:relative;${p}:${v}`); d.setAttribute('data-v', '3');
      log('subst ' + p + ':' + v, [getComputedStyle(d).getPropertyValue(p === 'margin' ? 'margin-left' : p === 'border-color' ? 'border-top-color' : p), d.style.getPropertyValue(p)]);
    }
    d.setAttribute('style', 'position:relative'); const an = d.animate([{ top: '3', color: 'ff0000' }, { top: '3', color: 'ff0000' }], 10000); log('animate', [getComputedStyle(d).top, getComputedStyle(d).color, an.effect.getKeyframes().map(k => [k.top, k.color])]);
    const svg = document.createElementNS('http://www.w3.org/2000/svg', 'svg'); document.body.appendChild(svg); svg.setAttribute('style', 'top:3;color:ff0000;width:5'); log('svg style attr', svg.style.cssText);
    svg.setAttribute('color', 'ff0000'); svg.removeAttribute('style'); log('svg color attr', getComputedStyle(svg).color);
    const h = document.createElement('div'); document.body.appendChild(h); const sr = h.attachShadow({ mode: 'open' }); sr.innerHTML = '<style>p{margin-left:3}</style><p style="top:4">x</p>'; log('shadow', [getComputedStyle(sr.querySelector('p')).marginLeft, sr.querySelector('p').style.cssText]);
    try { log('typedom', [CSSStyleValue.parse('top', '3') + '', ]); } catch (e) { log('typedom', e.name); }
    d.setAttribute('style',''); try { d.attributeStyleMap.set('top', '3'); log('attributeStyleMap', d.style.cssText); } catch (e) { log('attributeStyleMap', e.name); }
    log('font shorthand computed', (d.setAttribute('style','font:30 serif'), getComputedStyle(d).fontSize));
    const tmpl = new DOMParser().parseFromString('<p style="top:3">', 'text/html'); log('domparser', [tmpl.compatMode, tmpl.querySelector('p').style.cssText]);
    const tmpl2 = document.implementation.createHTMLDocument(''); const p2 = tmpl2.createElement('p'); p2.setAttribute('style', 'top:3'); log('createHTMLDocument', [tmpl2.compatMode, p2.style.cssText]);
    return out;
  };
const out = [];
if (__MODE__ === 'sweep') out.push(...Object.entries(run([props, values])[1]).map(([k, v]) => k + '\t' + v)); else out.push(...contexts());
const pre = document.createElement('pre'); pre.id = 'result'; pre.textContent = out.join('\n'); document.documentElement.appendChild(pre);
"""

chrome = sys.argv[1]
table = pathlib.Path(__file__).resolve().parents[2] / "src/OneHtml/Css/Generated/PropertyTableData.g.cs"
names = sorted(set(re.findall(r'P\("([-a-z]+)"', table.read_text())))

def dump(prologue, mode):
    with tempfile.TemporaryDirectory() as d:
        script = PAGE_SCRIPT.replace('__PROPS__', json.dumps(names)).replace('__MODE__', json.dumps(mode))
        page = pathlib.Path(d) / 'p.html'
        page.write_text(prologue + '<body><script>' + script + '</script>')
        out = subprocess.run([chrome, '--headless=new', '--no-sandbox', '--disable-gpu', '--user-data-dir=' + d + '/u', '--dump-dom', page.as_uri()], capture_output=True, text=True, timeout=200).stdout
        m = re.search(r'<pre id="result">(.*?)</pre>', out, re.S)
        return html.unescape(m.group(1)).split('\n') if m else ['FAILED']

q = dict(l.split('\t', 1) for l in dump('', 'sweep'))
s = dict(l.split('\t', 1) for l in dump('<!doctype html>', 'sweep'))
print('== quirks differs from standards:', len(q), len(s))
for k, v in q.items():
    if s.get(k) != v:
        print(k, ' => ', v, ('(std: %s)' % s[k]) if k in s else '')
for k in s:
    if k not in q:
        print(k, ' only std => ', s[k])
for title, prologue in (('quirks', ''), ('standards', '<!doctype html>'), ('limited', '<!DOCTYPE HTML PUBLIC "-//W3C//DTD HTML 4.01 Transitional//EN" "http://www.w3.org/TR/html4/loose.dtd">')):
    print('== contexts', title)
    print('\n'.join(dump(prologue, 'contexts')))
