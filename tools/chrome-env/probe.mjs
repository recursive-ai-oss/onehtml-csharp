// Reads computed values of env() declarations from headless Chrome with device-emulated safe-area insets, over the DevTools protocol.
// Usage: node probe.mjs <chrome> [top right bottom left]
import { spawn } from 'node:child_process';
import { mkdtempSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join } from 'node:path';

const chrome = process.argv[2];
const [top, right, bottom, left] = process.argv.slice(3).map(Number);
const dir = mkdtempSync(join(tmpdir(), 'envprobe-'));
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
  const s = (m, p) => send(m, p, sessionId);
  await s('Page.enable');
  if (!Number.isNaN(top)) {
    const r = await s('Emulation.setSafeAreaInsetsOverride', { insets: { top, right, bottom, left } });
    if (r.error) console.error('setSafeAreaInsetsOverride:', JSON.stringify(r.error));
  }
  const cases = [
    ['padding-top', 'env(safe-area-inset-top)'],
    ['padding-top', 'env(safe-area-inset-top, 7px)'],
    ['padding-right', 'env(safe-area-inset-right, 7px)'],
    ['padding-bottom', 'env(safe-area-inset-bottom, 7px)'],
    ['padding-left', 'env(safe-area-inset-left, 7px)'],
    ['padding-top', 'env(safe-area-max-inset-top, 7px)'],
    ['padding-left', 'calc(env(safe-area-inset-left, 0px) + 3px)'],
    ['padding-top', 'max(env(safe-area-inset-top, 0px), 10px)'],
    ['padding-top', 'env(nope, env(safe-area-inset-top, 3px))'],
    ['padding-top', 'env(nope, env(nope2, 3px))'],
    ['padding-top', 'env(titlebar-area-height, 9px)'],
    ['padding-top', 'env(keyboard-inset-top, 9px)'],
    ['padding-top', 'env(safe-area-inset-top 0, 9px)'],
    ['padding-top', 'env(SAFE-AREA-INSET-TOP, 9px)'],
    ['margin', 'env(safe-area-inset-top, 1px) env(safe-area-inset-right, 2px) env(safe-area-inset-bottom, 3px) env(safe-area-inset-left, 4px)'],
    ['--x', 'env(safe-area-inset-top, 4px)'],
  ];
  const expr = `(() => { const out = []; const d = document.createElement('div'); document.body.appendChild(d);
    for (const [p, v] of ${JSON.stringify(cases)}) { d.removeAttribute('style'); d.style.setProperty(p, '5px'); d.setAttribute('style', p + ':' + v);
      const cs = getComputedStyle(d); out.push([p, v, p.startsWith('--') ? cs.getPropertyValue(p) : (p === 'margin' ? [cs.marginTop, cs.marginRight, cs.marginBottom, cs.marginLeft].join(' ') : cs.getPropertyValue(p))]); }
    const st = document.createElement('style'); st.textContent = '@media (min-width: env(safe-area-inset-top, 100px)) { #mq { color: rgb(1, 2, 3) } } #mq { color: rgb(9, 9, 9) }'; document.head.appendChild(st);
    const m = document.createElement('div'); m.id = 'mq'; document.body.appendChild(m); out.push(['media', 'min-width: env(safe-area-inset-top, 100px)', getComputedStyle(m).color]);
    out.push(['matchMedia', '(min-width: env(safe-area-inset-top, 100px))', String(matchMedia('(min-width: env(safe-area-inset-top, 100px))').matches)]);
    return out; })()`;
  const { result } = await s('Runtime.evaluate', { expression: expr, returnByValue: true });
  console.log(JSON.stringify(result.result.value));
} finally {
  ws.close();
  try { process.kill(-proc.pid, 'SIGKILL'); } catch {}
}
process.exit(0);
