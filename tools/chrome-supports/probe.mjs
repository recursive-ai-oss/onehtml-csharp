// Compares the library's support check for declarations with headless Chrome's CSS.supports, over the DevTools protocol.
// Usage: node probe.mjs <chrome> <cases.json>
// Properties Chrome does not know are skipped: the library is meant to know more of them than Chrome does.
// With a third argument, a tab-separated list of `property value` lines, prints the answer of both for each of them.
// cases.json is a list of [property, value, supportedByLibrary, validAtParseTime]. Prints the declarations the two disagree on.
import { spawn } from 'node:child_process';
import { mkdtempSync, readFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join } from 'node:path';

const [chrome, file, extrasFile] = process.argv.slice(2);
const cases = JSON.parse(readFileSync(file, 'utf8'));
const dir = mkdtempSync(join(tmpdir(), 'supportsprobe-'));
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
try {
  const { result: { targetId } } = await send('Target.createTarget', { url: 'about:blank' });
  const { result: { sessionId } } = await send('Target.attachToTarget', { targetId, flatten: true });
  const expr = `(() => ${JSON.stringify(cases.map(c => [c[0], c[1]]))}.map(([p, v]) => [CSS.supports(p, v), CSS.supports(p, 'initial')]))()`;
  const { result } = await send('Runtime.evaluate', { expression: expr, returnByValue: true }, sessionId);
  const chromeSays = result.result.value.map(x => x[0]);
  const known = result.result.value.map(x => x[1]);
  const ver = await send('Browser.getVersion');
  console.log('# ' + ver.result.product);
  const out = { lenient: [], strict: [], cascadeLenient: [] };
  cases.forEach(([p, v, lib, cascade], i) => {
    if (!known[i]) return;
    if (lib && !chromeSays[i]) out.lenient.push(p + ': ' + v);
    if (!lib && chromeSays[i]) out.strict.push(p + ': ' + v);
    if (cascade && !chromeSays[i]) out.cascadeLenient.push(p + ': ' + v);
  });
  console.log(JSON.stringify({ cases: cases.length, lenient: out.lenient.length, strict: out.strict.length, cascadeLenient: out.cascadeLenient.length }));
  const byProp = (list) => { const m = new Map(); for (const s of list) { const k = s.slice(0, s.indexOf(':')); (m.get(k) ?? m.set(k, []).get(k)).push(s.slice(k.length + 2)); } return [...m].map(([k, v]) => k + ' <- ' + v.length + ' ' + v.slice(0, 5).map(x => x.length > 14 ? x.slice(0, 14) + '…' : x).join(' | ')).join('\n'); };
  if (extrasFile) {
    const want = new Set(readFileSync(extrasFile, 'utf8').split('\n').filter(Boolean));
    cases.forEach(([p, v, lib], i) => { if (want.has(p + '\t' + v)) console.log((lib ? 'lib+ ' : 'lib- ') + (chromeSays[i] ? 'chrome+ ' : 'chrome- ') + p + ': ' + v); });
  }
  console.log('== library accepts, Chrome rejects ==\n' + byProp(out.lenient));
  console.log('== library rejects, Chrome accepts ==\n' + byProp(out.strict));
} finally {
  ws.close();
  try { process.kill(-proc.pid, 'SIGKILL'); } catch {}
}
process.exit(0);
