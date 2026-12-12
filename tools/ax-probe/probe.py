#!/usr/bin/env python3
"""Prints Chrome's accessibility tree (Accessibility.getFullAXTree) for an HTML file, one line per node:
indent role "name" value=... desc=... properties. Chrome is a black box here; only its protocol output is read.

    probe.py FILE.html [--json] [--chrome PATH]

Python 3, standard library only; the DevTools protocol runs over pipes (no port is opened).
"""
import fcntl, json, os, signal, subprocess, sys, tempfile, shutil

def main():
    args = [a for a in sys.argv[1:] if not a.startswith("--")]
    chrome = "google-chrome"
    if "--chrome" in sys.argv:
        chrome = sys.argv[sys.argv.index("--chrome") + 1]
        args.remove(chrome)
    path = os.path.abspath(args[0])
    prof = tempfile.mkdtemp(prefix="axprobe-")
    r_in, w_in = os.pipe()    # we write, chrome reads (fd 3)
    r_out, w_out = os.pipe()  # chrome writes (fd 4), we read
    r_in, w_out = fcntl.fcntl(r_in, fcntl.F_DUPFD, 10), fcntl.fcntl(w_out, fcntl.F_DUPFD, 10)
    def setup():
        os.dup2(r_in, 3, inheritable=True); os.dup2(w_out, 4, inheritable=True)
    p = subprocess.Popen([chrome, "--headless=new", "--disable-gpu", "--no-sandbox", "--remote-debugging-pipe",
                          f"--user-data-dir={prof}", "--force-renderer-accessibility", "about:blank"],
                         pass_fds=(3, 4), preexec_fn=lambda: (setup(), os.setsid()), stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL)
    os.close(r_in); os.close(w_out)
    rd = os.fdopen(r_out, "rb"); wr = os.fdopen(w_in, "wb")
    n = 0
    buf = b""
    def call(method, params=None, session=None):
        nonlocal n, buf
        n += 1
        msg = {"id": n, "method": method, "params": params or {}}
        if session: msg["sessionId"] = session
        wr.write(json.dumps(msg).encode() + b"\0"); wr.flush()
        while True:
            while b"\0" not in buf:
                chunk = os.read(rd.fileno(), 1 << 20)
                if not chunk: raise SystemExit("chrome closed the pipe")
                buf += chunk
            line, buf = buf.split(b"\0", 1)
            m = json.loads(line)
            if m.get("id") == n:
                if "error" in m: raise SystemExit(str(m["error"]))
                return m["result"]
    try:
        t = call("Target.createTarget", {"url": "about:blank"})["targetId"]
        s = call("Target.attachToTarget", {"targetId": t, "flatten": True})["sessionId"]
        call("Page.enable", session=s); call("Accessibility.enable", session=s)
        call("Page.navigate", {"url": "file://" + path}, s)
        import time; time.sleep(1.5)
        nodes = call("Accessibility.getFullAXTree", session=s)["nodes"]
        by = {x["nodeId"]: x for x in nodes}
        if "--json" in sys.argv:
            print(json.dumps(nodes, indent=1)); return
        def walk(x, d):
            if x["role"]["value"] == "InlineTextBox": return
            props = " ".join(f'{q["name"]}={json.dumps(q["value"].get("value"))}' for q in x.get("properties", []))
            val = f' value={json.dumps(x["value"]["value"])}' if "value" in x else ""
            desc = f' desc={json.dumps(x["description"]["value"])}' if "description" in x else ""
            ign = " [ignored]" if x.get("ignored") else ""
            print(f'{"  " * d}{x["role"]["value"]} {json.dumps(x.get("name", {}).get("value", ""))}{val}{desc} {props}{ign}')
            for c in x.get("childIds", []): walk(by[c], d + 1)
        walk(nodes[0], 0)
    finally:
        try: os.killpg(p.pid, signal.SIGKILL)
        except ProcessLookupError: pass
        p.wait(); shutil.rmtree(prof, ignore_errors=True)

main()
