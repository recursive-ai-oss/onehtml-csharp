// Records which elements match :hover and :active (each element named by id, or by tag for html and body) while the pointer is over
// each box of pages that put dialogs and popovers in the top layer in different orders, over the DevTools protocol, so the engine's
// chain for top-layer boxes can be compared with a browser's. Scenario shapes: a popover inside a modal dialog, a modal opened from a
// popover, a dialog inside a dialog, and so on. Every probe starts from a fresh page.
// Usage: node top-layer-hover.mjs <chrome-executable> <out.json> [extra chrome flags...]
// Setup steps: show:#id  modal:#id  popover:#id  hide:#id  close:#id.   Probes: at:#id  at:X,Y
import { spawn } from 'node:child_process';
import { mkdtempSync, readFileSync, writeFileSync, existsSync, rmSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join } from 'node:path';

const [chrome, out, ...flags] = process.argv.slice(2);

const dlg = (id, attrs = '', inner = '', style = '') => `<dialog id=${id} ${attrs} style="width:240px;height:160px;padding:0;${style}"><button id=${id}b>${id}b</button>${inner}</dialog>`;
const pop = (id, attrs = 'popover', inner = '', style = '') => `<div id=${id} ${attrs} style="width:120px;height:60px;margin:0;padding:0;${style}"><button id=${id}b>${id}b</button>${inner}</div>`;
const page = (...parts) => `<!doctype html><html><body style="margin:0"><button id=b style="position:absolute;left:600px;top:500px">b</button><button id=c style="position:absolute;left:20px;top:20px">c</button>${parts.join('')}</body></html>`;

const scenarios = [];
const add = (name, html, setup, probes) => scenarios.push({ name, html, setup, probes });
const ids = (...l) => l.flatMap((i) => [`at:#${i}`, `at:#${i}b`]);
const base = ['at:5,300', 'at:#b', 'at:#c'];

add('popover-in-modal', page(dlg('d1', '', pop('p1', 'popover', '', 'position:absolute;left:300px;top:20px'))),
  ['modal:#d1', 'popover:#p1'], [...base, ...ids('d1', 'p1')]);
add('popover-in-modal-closedby-any', page(dlg('d1', 'closedby=any', pop('p1'))),
  ['modal:#d1', 'popover:#p1'], [...base, ...ids('d1', 'p1')]);
add('nested-popovers-in-modal', page(dlg('d1', '', pop('p1', 'popover', pop('p2', 'popover', '', 'position:absolute;left:130px;top:70px'), 'position:absolute;left:300px;top:20px'))),
  ['modal:#d1', 'popover:#p1', 'popover:#p2'], [...base, ...ids('d1', 'p1', 'p2')]);
add('manual-popover-in-modal', page(dlg('d1', '', pop('p1', 'popover=manual', '', 'position:absolute;left:300px;top:20px'))),
  ['modal:#d1', 'popover:#p1'], [...base, ...ids('d1', 'p1')]);
add('popover-outside-after-modal', page(dlg('d1'), pop('p1', 'popover', '', 'position:fixed;left:500px;top:400px')),
  ['modal:#d1', 'popover:#p1'], [...base, ...ids('d1', 'p1')]);
add('manual-popover-outside-after-modal', page(dlg('d1'), pop('p1', 'popover=manual', '', 'position:fixed;left:500px;top:400px')),
  ['modal:#d1', 'popover:#p1'], [...base, ...ids('d1', 'p1')]);
add('manual-popover-then-modal', page(dlg('d1'), pop('p1', 'popover=manual', '', 'position:fixed;left:500px;top:400px')),
  ['popover:#p1', 'modal:#d1'], [...base, ...ids('d1', 'p1')]);
add('modal-from-popover-child', page(pop('p1', 'popover', dlg('d1', '', '', ''), 'width:300px;height:200px;position:fixed;left:100px;top:100px')),
  ['popover:#p1', 'modal:#d1'], [...base, ...ids('d1', 'p1')]);
add('modal-from-popover-sibling', page(pop('p1', 'popover=manual', '', 'position:fixed;left:100px;top:100px'), dlg('d1')),
  ['popover:#p1', 'modal:#d1'], [...base, ...ids('d1', 'p1')]);
add('modal-in-modal', page(dlg('d1', '', dlg('d2', '', '', 'width:120px;height:80px'), 'width:400px;height:300px')),
  ['modal:#d1', 'modal:#d2'], [...base, ...ids('d1', 'd2')]);
add('modal-then-sibling-modal', page(dlg('d1', '', '', 'margin-left:20px'), dlg('d2', '', '', 'margin-left:300px')),
  ['modal:#d1', 'modal:#d2'], [...base, ...ids('d1', 'd2')]);
add('modal-then-nonmodal-inside', page(dlg('d1', '', dlg('d2', '', '', 'width:120px;height:80px;position:absolute;left:100px;top:50px'), 'width:400px;height:300px')),
  ['modal:#d1', 'show:#d2'], [...base, ...ids('d1', 'd2')]);
add('modal-then-nonmodal-outside', page(dlg('d1', '', '', 'margin-left:20px'), dlg('d2', '', '', 'position:fixed;left:400px;top:400px')),
  ['modal:#d1', 'show:#d2'], [...base, ...ids('d1', 'd2')]);
add('nonmodal-then-modal', page(dlg('d1', '', '', 'position:fixed;left:50px;top:50px'), dlg('d2', '', '', 'margin-left:300px')),
  ['show:#d1', 'modal:#d2'], [...base, ...ids('d1', 'd2')]);
add('nonmodal-and-popover', page(dlg('d1', '', '', 'position:fixed;left:50px;top:50px'), pop('p1', 'popover', '', 'position:fixed;left:100px;top:80px')),
  ['show:#d1', 'popover:#p1'], [...base, ...ids('d1', 'p1')]);
add('popover-then-nonmodal', page(dlg('d1', '', '', 'position:fixed;left:50px;top:50px'), pop('p1', 'popover=manual', '', 'position:fixed;left:100px;top:80px')),
  ['popover:#p1', 'show:#d1'], [...base, ...ids('d1', 'p1')]);
add('two-popovers-nested-order', page(pop('p1', 'popover', pop('p2', 'popover', '', 'position:fixed;left:150px;top:100px'), 'position:fixed;left:100px;top:80px')),
  ['popover:#p1', 'popover:#p2'], [...base, ...ids('p1', 'p2')]);
add('modal-popover-then-second-modal', page(dlg('d1', '', pop('p1', 'popover=manual', '', 'position:absolute;left:300px;top:20px')), dlg('d2', '', '', 'margin-left:300px;margin-top:300px')),
  ['modal:#d1', 'popover:#p1', 'modal:#d2'], [...base, ...ids('d1', 'p1', 'd2')]);
add('modal-closed-then-page', page(dlg('d1')),
  ['modal:#d1', 'close:#d1'], [...base, ...ids('d1')]);

const dir = mkdtempSync(join(tmpdir(), 'tl-'));
const proc = spawn(chrome, ['--headless=new', '--disable-gpu', '--no-first-run', '--hide-scrollbars', '--force-device-scale-factor=1', '--remote-debugging-port=0', `--user-data-dir=${dir}`, '--window-size=800,600', ...flags, 'about:blank'], { stdio: 'ignore', detached: true });
const sleep = (ms) => new Promise((r) => setTimeout(r, ms));
try {
  const portFile = join(dir, 'DevToolsActivePort');
  for (let i = 0; i < 200 && !existsSync(portFile); i++) await sleep(100);
  const [port] = readFileSync(portFile, 'utf8').split('\n');
  const targets = await (await fetch(`http://127.0.0.1:${port}/json`)).json();
  const ws = new WebSocket(targets.find((t) => t.type === 'page').webSocketDebuggerUrl);
  await new Promise((r) => (ws.onopen = r));
  let id = 0;
  const pending = new Map();
  ws.onmessage = (m) => { const d = JSON.parse(m.data); if (d.id && pending.has(d.id)) { pending.get(d.id)(d); pending.delete(d.id); } };
  const send = (method, params = {}) => new Promise((r) => { const i = ++id; pending.set(i, r); ws.send(JSON.stringify({ id: i, method, params })); });
  const ev = async (expr) => {
    const r = (await send('Runtime.evaluate', { expression: expr, returnByValue: true, userGesture: true })).result;
    if (r.exceptionDetails) throw new Error(r.exceptionDetails.text + ' ' + JSON.stringify(r.exceptionDetails.exception?.description));
    return r.result.value;
  };
  await send('Page.enable');
  await send('Emulation.setDeviceMetricsOverride', { width: 800, height: 600, deviceScaleFactor: 1, mobile: false });

  const idOf = `(e=>e?(e.id||e.tagName.toLowerCase()):'(none)')`;
  const open = `(()=>[...document.querySelectorAll('dialog,[popover]')].filter(e=>e.tagName==='DIALOG'?e.open:e.matches(':popover-open')).map(e=>e.id).join(' '))()`;
  const centre = (sel) => ev(`(()=>{const r=document.querySelector(${JSON.stringify(sel)}).getBoundingClientRect();return r.width===0?null:[r.left+r.width/2,r.top+r.height/2]})()`);
  const key = async (k, code, vk) => {
    await send('Input.dispatchKeyEvent', { type: 'rawKeyDown', key: k, code, windowsVirtualKeyCode: vk });
    await send('Input.dispatchKeyEvent', { type: 'keyUp', key: k, code, windowsVirtualKeyCode: vk });
  };

  const setup = async (s) => {
    await send('Page.navigate', { url: 'data:text/html;charset=utf-8,' + encodeURIComponent(s.html) });
    await sleep(120);
    await ev(`(()=>{window.down=[];addEventListener('mousedown',e=>window.down.push(${idOf}(e.target)),true);return 0})()`);
    for (const step of s.setup) {
      const [verb, arg] = [step.split(':')[0], step.slice(step.indexOf(':') + 1)];
      const sel = JSON.stringify(arg);
      if (verb === 'show') await ev(`document.querySelector(${sel}).show()`);
      else if (verb === 'modal') await ev(`document.querySelector(${sel}).showModal()`);
      else if (verb === 'popover') await ev(`document.querySelector(${sel}).showPopover()`);
      else if (verb === 'hide') await ev(`document.querySelector(${sel}).hidePopover()`);
      else if (verb === 'close') await ev(`document.querySelector(${sel}).close()`);
    }
    await sleep(60);
  };

  for (const s of scenarios) {
    s.result = [];
    for (const probe of s.probes) {
      await setup(s);
      const [verb, arg] = [probe.split(':')[0], probe.slice(probe.indexOf(':') + 1)];
      const r = { probe };
      {
        let xy;
        if (/[a-z]/i.test(arg)) xy = await centre(arg); else xy = arg.split(',').map(Number);
        if (!xy) { r.from = 'hidden'; s.result.push(r); continue; }
        const [x, y] = xy;
        r.from = await ev(`${idOf}(document.elementFromPoint(${x},${y}))`);
        const matching = (pseudo) => ev(`[document.documentElement, document.body, ...document.querySelectorAll('[id]')].filter(e => e.matches('${pseudo}')).map(e => e.id || e.localName).join(' ')`);
        await send('Input.dispatchMouseEvent', { type: 'mouseMoved', x, y });
        await sleep(40);
        r.hover = await matching(':hover');
        await send('Input.dispatchMouseEvent', { type: 'mousePressed', x, y, button: 'left', buttons: 1, clickCount: 1 });
        await sleep(40);
        r.active = await matching(':active');
        await send('Input.dispatchMouseEvent', { type: 'mouseReleased', x, y, button: 'left', buttons: 0, clickCount: 1 });
      }
      s.result.push(r);
    }
    console.log(s.name, JSON.stringify(s.result.map((r) => `${r.probe}=>${r.from ?? ''}|${r.hover ?? ''}|${r.active ?? ''}`)));
  }
  writeFileSync(out, JSON.stringify({ chrome: (await send('Browser.getVersion')).result.product, scenarios }, null, 1) + '\n');
  ws.close();
} finally {
  try { process.kill(-proc.pid, 'SIGKILL'); } catch { /* already gone */ }
  rmSync(dir, { recursive: true, force: true });
}
process.exit(0);
