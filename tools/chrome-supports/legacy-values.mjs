// Records what headless Chrome does with old -webkit- value forms, the legacy text-align keywords and page-break-*, over the DevTools protocol.
// Usage: node legacy-values.mjs <chrome> <out.json>
// Each case sets one declaration on a child of a styled parent and records CSS.supports, the style attribute's reading, a style sheet rule's
// reading and the computed values. The library's tests read the recording (testdata/css/legacy-values.json).
import { spawn } from 'node:child_process';
import { mkdtempSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join } from 'node:path';

const [chrome, outFile] = process.argv.slice(2);
const cases = [];
const add = (property, values, read, parent = '', own = '') => values.forEach(value => cases.push({ property, value, parent, own, read }));

const align = ['-webkit-center', '-webkit-left', '-webkit-right', '-webkit-auto', '-webkit-match-parent', 'match-parent', 'justify-all'];
add('text-align', [...align, 'start', 'end', 'center', 'justify', '-webkit-nowrap', '-webkit-justify', '-internal-center', '"."', 'bogus', '-WebKit-Center', 'center left'], ['text-align']);
for (const parent of ['direction: rtl', 'direction: rtl; text-align: end', 'text-align: end', 'text-align: center', 'text-align: -webkit-center', 'text-align: justify', 'text-align: -webkit-auto', 'direction: rtl; text-align: left']) {
  add('text-align', ['-webkit-match-parent', 'match-parent', '-webkit-auto', 'inherit'], ['text-align'], parent, 'direction: ltr');
}
add('text-align', ['-webkit-match-parent'], ['text-align'], 'text-align: start', 'direction: rtl');
add('text-align', ['-webkit-match-parent'], ['text-align'], 'text-align: end', 'direction: rtl');
for (const p of ['text-align-last']) add(p, align, [p]);

add('-webkit-perspective', ['100', '1.5', '0', '-1', '100px', 'none', '10%', '10em', 'calc(100)', 'calc(50px * 2)'], ['perspective']);
add('perspective', ['100', '0', '100px'], ['perspective']);

const corners = ['border-top-left-radius', 'border-top-right-radius', 'border-bottom-right-radius', 'border-bottom-left-radius'];
const radii = ['10px', '10px 20px', '10% 20px', '0 20px', '10px 20px 30px', '1px 2px 3px 4px', '10px / 20px', '10px 20px / 5px', '10px 20px / 5px 6px', '10', '10px 20px 30px 40px 50px'];
add('-webkit-border-radius', radii, corners);
add('border-radius', ['10px 20px'], corners);
add('-webkit-border-top-left-radius', ['10px', '10px 20px'], corners);

const sizes = ['10px', '50%', 'auto', 'cover', 'contain', '10px auto', '10px 20px', '10px, 20%', '10px, cover, 5px 6px', '10', '0', 'calc(1px + 1%)'];
add('-webkit-background-size', sizes, ['background-size']);
add('background-size', ['10px'], ['background-size']);
add('-webkit-mask-size', ['10px', '50%'], ['mask-size']);

const masks = ['mask-image', 'mask-clip', 'mask-origin', 'mask-position', 'mask-repeat', 'mask-size', 'mask-composite', 'mask-mode'];
const clips = ['text', 'border-box', 'content', 'padding', 'border', 'content-box', 'no-clip', 'fill-box', 'view-box', 'text, border-box', 'border-box, text', 'border-area'];
add('-webkit-mask-clip', clips, ['mask-clip']);
add('mask-clip', clips, ['mask-clip']);
for (const p of ['-webkit-mask', 'mask']) {
  add(p, ['text', 'url("a.png") text', 'none text', 'linear-gradient(red, blue) text', 'text border-box', 'border-box text', 'content-box text', 'text text', 'padding-box content-box text', 'url("a.png") no-repeat text, none', 'content', 'border', 'padding'], masks);
}

const breaks = ['auto', 'always', 'avoid', 'left', 'right', 'page', 'column', 'avoid-page', 'avoid-column', 'recto', 'verso', 'all', 'AlWaYs'];
for (const side of ['before', 'after', 'inside']) {
  add('page-break-' + side, breaks, ['break-' + side, 'page-break-' + side]);
  add('break-' + side, breaks.slice(0, 12), ['break-' + side, 'page-break-' + side]);
  add('-webkit-column-break-' + side, ['auto', 'always', 'avoid'], ['break-' + side, 'page-break-' + side, '-webkit-column-break-' + side]);
}

// Defaults the user agent gives a list item, where they differ from what it inherits.
const items = [];
for (const parent of ['', 'direction: rtl', 'direction: rtl; text-align: start', 'direction: rtl; text-align: end', 'text-align: end', 'text-align: center']) {
  for (const own of ['direction: ltr', 'direction: rtl', '']) items.push({ parent, own });
}

const dir = mkdtempSync(join(tmpdir(), 'legacyvalues-'));
const proc = spawn(chrome, ['--headless=new', '--disable-gpu', '--no-sandbox', '--remote-debugging-port=0', '--user-data-dir=' + dir, 'about:blank'], { detached: true, stdio: ['ignore', 'ignore', 'pipe'] });
const url = await new Promise((res, rej) => {
  let buf = '';
  proc.stderr.on('data', d => { buf += d; const m = /DevTools listening on (ws:\/\/\S+)/.exec(buf); if (m) res(m[1]); });
  setTimeout(() => rej(new Error('no devtools')), 20000);
});
const ws = new WebSocket(url);
await new Promise(r => ws.addEventListener('open', r));
let id = 0; const pending = new Map();
ws.addEventListener('message', e => { const m = JSON.parse(e.data); if (m.id && pending.has(m.id)) { pending.get(m.id)(m); pending.delete(m.id); } });
const send = (method, params = {}, sessionId) => new Promise(r => { const i = ++id; pending.set(i, r); ws.send(JSON.stringify({ id: i, method, params, sessionId })); });

function inPage(cases, items) {
  const sheet = new CSSStyleSheet();
  const results = cases.map(c => {
    document.body.innerHTML = '<div><div></div></div>';
    const parent = document.body.firstChild, el = parent.firstChild;
    parent.style.cssText = c.parent;
    el.style.cssText = c.own;
    el.style.setProperty(c.property, c.value);
    const read = style => Object.fromEntries(c.read.map(p => [p, style.getPropertyValue(p)]));
    sheet.replaceSync('x { ' + c.property + ': ' + c.value + ' }');
    const computed = read(getComputedStyle(el));
    const own = c.own ? c.own + '; ' : '';
    el.setAttribute('style', own + c.property + ': ' + c.value);
    const attribute = read(getComputedStyle(el));
    return {
      property: c.property, value: c.value, parent: c.parent, own: c.own,
      supports: CSS.supports(c.property, c.value),
      specified: read(el.style),
      sheet: sheet.cssRules[0].style.cssText,
      computed,
      ...(JSON.stringify(attribute) === JSON.stringify(computed) ? {} : { attribute }),
    };
  });
  const listItems = items.map(c => {
    document.body.innerHTML = '<ul><li></li></ul>';
    const parent = document.body.firstChild, el = parent.firstChild;
    parent.style.cssText = c.parent;
    el.style.cssText = c.own;
    return { parent: c.parent, own: c.own, textAlign: getComputedStyle(el).textAlign };
  });
  // The root element has no parent: what the two match-parent spellings and -webkit-auto compute to there.
  const rootValues = [];
  for (const direction of ['ltr', 'rtl']) {
    for (const value of ['-webkit-match-parent', '-webkit-auto']) {
      const root = document.documentElement;
      root.style.cssText = 'direction: ' + direction + '; text-align: ' + value;
      rootValues.push({ direction, value, textAlign: getComputedStyle(root).textAlign });
      root.style.cssText = '';
    }
  }
  return { results, listItems, rootValues };
}

try {
  const { result: { targetId } } = await send('Target.createTarget', { url: 'about:blank' });
  const { result: { sessionId } } = await send('Target.attachToTarget', { targetId, flatten: true });
  const expr = `(${inPage})(${JSON.stringify(cases)}, ${JSON.stringify(items)})`;
  const { result } = await send('Runtime.evaluate', { expression: expr, returnByValue: true }, sessionId);
  if (result.exceptionDetails) throw new Error(JSON.stringify(result.exceptionDetails));
  const { product } = (await send('Browser.getVersion')).result;
  const lines = list => '[\n' + list.map(x => '    ' + JSON.stringify(x)).join(',\n') + '\n  ]';
  const value = result.result.value;
  writeFileSync(outFile, `{\n  "browser": ${JSON.stringify(product)},\n  "cases": ${lines(value.results)},\n  "listItems": ${lines(value.listItems)},\n  "rootValues": ${lines(value.rootValues)}\n}\n`);
  console.log(product, value.results.length, 'cases');
} finally {
  ws.close();
  try { process.kill(-proc.pid, 'SIGKILL'); } catch {}
}
process.exit(0);
