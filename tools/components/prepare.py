#!/usr/bin/env python3
"""Fetch the pinned component libraries and build the sample site the parity harness loads.

    prepare.py --work DIR

npm installs the exact versions in package.json (no install scripts) into DIR, bundles each entry in entries/ into
DIR/site/<name>.js with the esbuild that package.json pins, copies the sample pages and Shoelace's icon assets, and
writes DIR/site/versions.json. Nothing here is committed: the libraries stay in DIR.
"""
import argparse
import json
import os
import shutil
import subprocess
import sys

HERE = os.path.dirname(os.path.abspath(__file__))


def run(cmd, **kw):
    print("+ " + " ".join(cmd), flush=True)
    subprocess.run(cmd, check=True, **kw)


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--work", required=True)
    ap.add_argument("--npm", default="npm")
    args = ap.parse_args()
    work = os.path.abspath(os.path.expanduser(args.work))
    os.makedirs(work, exist_ok=True)
    shutil.copy(os.path.join(HERE, "package.json"), os.path.join(work, "package.json"))
    run([args.npm, "install", "--ignore-scripts", "--no-audit", "--no-fund", "--cache", os.path.join(work, "npm-cache")], cwd=work)
    site = os.path.join(work, "site")
    shutil.rmtree(site, ignore_errors=True)
    os.makedirs(site)
    esbuild = os.path.join(work, "node_modules", ".bin", "esbuild")
    for name in sorted(os.listdir(os.path.join(HERE, "entries"))):
        entry = os.path.join(HERE, "entries", name)
        # The entries import bare package names, so bundle from DIR where node_modules lives.
        local = os.path.join(work, "entry-" + name)
        shutil.copy(entry, local)
        run([esbuild, local, "--bundle", "--format=esm", "--target=es2022", "--outfile=" + os.path.join(site, name), "--log-level=warning"], cwd=work)
    sl = os.path.join(work, "node_modules", "@shoelace-style", "shoelace", "dist")
    shutil.copytree(os.path.join(sl, "assets"), os.path.join(site, "shoelace", "assets"))
    with open(os.path.join(sl, "themes", "light.css"), encoding="utf-8") as f:
        light = f.read()
    for name in sorted(os.listdir(os.path.join(HERE, "pages"))):
        with open(os.path.join(HERE, "pages", name), encoding="utf-8") as f:
            text = f.read().replace("@@SHOELACE_LIGHT@@", light)
        with open(os.path.join(site, name), "w", encoding="utf-8") as f:
            f.write(text)
    versions = {}
    for pkg in ("lit", "@shoelace-style/shoelace", "@material/web", "esbuild"):
        with open(os.path.join(work, "node_modules", *pkg.split("/"), "package.json"), encoding="utf-8") as f:
            versions[pkg] = json.load(f)["version"]
    with open(os.path.join(site, "versions.json"), "w") as f:
        json.dump(versions, f, indent=1)
    print("site ready:", site, versions)


if __name__ == "__main__":
    sys.exit(main())
