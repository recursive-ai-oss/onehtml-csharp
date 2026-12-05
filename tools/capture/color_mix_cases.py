"""Writes the page that testdata/chrome/color-mix-156.tsv was recorded from.

Outputs probe_color_mix.html in the working directory: for every case it sets `color` on a div and prints `case<TAB>computed value` lines into <pre id=o>.
Open it in Chrome for Testing 156.0.8078.47 (`chrome-headless-shell --dump-dom --virtual-time-budget=5000 file://.../probe_color_mix.html`) and keep the
lines this library reproduces. Python 3.13, standard library only.

Each case mixes a color with one `none` component (in each color space family) with a plain second color in each interpolation space, which
exercises the carry-forward of analogous components (CSS Color 4 section 12.2).
"""
import json

SOURCES = {
    'rgb': ['rgb({} 128 0)', 'rgb(200 {} 0)', 'rgb(200 128 {})'],
    'hsl': ['hsl({} 60% 40%)', 'hsl(200 {} 40%)', 'hsl(200 60% {})'],
    'hwb': ['hwb({} 20% 30%)', 'hwb(200 {} 30%)', 'hwb(200 20% {})'],
    'lab': ['lab({} 20 30)', 'lab(60 {} 30)', 'lab(60 20 {})'],
    'lch': ['lch({} 40 30)', 'lch(60 {} 30)', 'lch(60 40 {})'],
    'oklab': ['oklab({} 0.1 0.05)', 'oklab(0.6 {} 0.05)', 'oklab(0.6 0.1 {})'],
    'oklch': ['oklch({} 0.1 30)', 'oklch(0.6 {} 30)', 'oklch(0.6 0.1 {})'],
    'p3': ['color(display-p3 {} 0.5 0.2)', 'color(display-p3 0.8 {} 0.2)', 'color(display-p3 0.8 0.5 {})'],
    'xyz': ['color(xyz-d65 {} 0.4 0.3)', 'color(xyz-d65 0.3 {} 0.3)', 'color(xyz-d65 0.3 0.4 {})'],
}
SPACES = ['srgb', 'srgb-linear', 'display-p3', 'xyz', 'hsl', 'hwb', 'lab', 'lch', 'oklab', 'oklch']
OTHER = 'oklch(0.7 0.12 250)'

cases = []
for forms in SOURCES.values():
    for form in forms:
        src = form.format('none')
        for sp in SPACES:
            cases.append('color-mix(in %s, %s, %s)' % (sp, src, OTHER))
cases.append('color-mix(in oklab, oklch(none 0.1 30), oklab(0.5 0.2 0.1))')
cases.append('color-mix(in oklch longer hue, oklch(0.5 none 30), oklch(0.7 0.2 200))')

page = '''<!doctype html><meta charset=utf-8><div id=t></div><pre id=o></pre><script>
const cases=%s;const t=document.getElementById('t');let out=[];
for(const c of cases){t.style.color='';t.style.color=c;out.push(c+'\\t'+(t.style.color?getComputedStyle(t).color:'INVALID'));}
document.getElementById('o').textContent=out.join('\\n');
</script>''' % json.dumps(cases)
with open('probe_color_mix.html', 'w', encoding='utf-8') as f:
    f.write(page)
print(len(cases), 'cases')
