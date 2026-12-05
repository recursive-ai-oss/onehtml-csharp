#!/usr/bin/env python3
"""Fetch the web-platform-tests CSS Grid Lanes parsing and computed-value tests at the pinned commit into testdata/wpt/grid-lanes/.

    python3 tools/wpt/fetch_grid_lanes.py            # fetch, copy, write SHA256SUMS, then verify
    python3 tools/wpt/fetch_grid_lanes.py --check    # verify the committed copy against SHA256SUMS only
    python3 tools/wpt/fetch_grid_lanes.py --from DIR # copy from an existing sparse checkout instead of fetching

The files are `css/css-grid/grid-lanes/tentative/parsing/*.html` and the tentative `display` parsing files of
`css/css-display/parsing/tentative/`. Paths stay WPT-relative. Files are copied unchanged.
Python 3 standard library and git.
"""
import argparse
import hashlib
import os
import shutil
import subprocess
import sys
import tempfile

COMMIT = "ffc4686d117de150daf1287809302e3edea82dc6"
REMOTE = "https://github.com/web-platform-tests/wpt.git"
DIRS = ["css/css-grid/grid-lanes/tentative/parsing", "css/css-display/parsing/tentative"]
EXTRA = []
SKIP_NAMES = {"META.yml", "WEB_FEATURES.yml"}


HERE = os.path.dirname(os.path.abspath(__file__))
DEST = os.path.normpath(os.path.join(HERE, "..", "..", "testdata", "wpt", "grid-lanes"))
SUMS = os.path.join(DEST, "SHA256SUMS")


def run(*args, cwd=None):
    subprocess.run(args, cwd=cwd, check=True)


def fetch(into):
    run("git", "init", "-q", into)
    run("git", "remote", "add", "origin", REMOTE, cwd=into)
    run("git", "config", "core.sparseCheckout", "true", cwd=into)
    with open(os.path.join(into, ".git", "info", "sparse-checkout"), "w") as f:
        f.write("".join("/" + d + "/\n" for d in DIRS) + "".join("/" + x + "\n" for x in EXTRA))
    run("git", "fetch", "-q", "--depth", "1", "--filter=blob:none", "origin", COMMIT, cwd=into)
    run("git", "checkout", "-q", "FETCH_HEAD", cwd=into)
    head = subprocess.run(["git", "rev-parse", "HEAD"], cwd=into, check=True, capture_output=True, text=True).stdout.strip()
    if head != COMMIT:
        sys.exit(f"fetched {head}, expected {COMMIT}")


def sha(path):
    h = hashlib.sha256()
    with open(path, "rb") as f:
        h.update(f.read())
    return h.hexdigest()


def files_under(root):
    out = []
    for d in DIRS:
        for dirpath, _, names in os.walk(os.path.join(root, d)):
            if os.path.normpath(dirpath) != os.path.normpath(os.path.join(root, d)):
                continue  # subdirectories (the subgrid layout tests) are not parsing tests
            for n in names:
                if n in SKIP_NAMES or not n.endswith(".html"):
                    continue
                out.append(os.path.relpath(os.path.join(dirpath, n), root).replace(os.sep, "/"))
    out.extend(x for x in EXTRA if os.path.isfile(os.path.join(root, x)))
    return sorted(out)


def copy(src):
    for d in ["css"]:
        shutil.rmtree(os.path.join(DEST, d), ignore_errors=True)
    rels = files_under(src)
    for rel in rels:
        target = os.path.join(DEST, rel)
        os.makedirs(os.path.dirname(target), exist_ok=True)
        shutil.copyfile(os.path.join(src, rel), target)
    with open(SUMS, "w", newline="\n") as f:
        for rel in rels:
            f.write(f"{sha(os.path.join(DEST, rel))}  {rel}\n")
    print(f"copied {len(rels)} files")


def check():
    bad = 0
    listed = set()
    with open(SUMS) as f:
        for line in f:
            digest, rel = line.rstrip("\n").split("  ", 1)
            listed.add(rel)
            p = os.path.join(DEST, rel)
            if not os.path.isfile(p) or sha(p) != digest:
                print("MISMATCH", rel)
                bad += 1
    for rel in files_under(DEST):
        if rel not in listed:
            print("UNLISTED", rel)
            bad += 1
    print(f"{len(listed)} files checked, {bad} problems")
    return bad == 0


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--check", action="store_true")
    ap.add_argument("--from", dest="src")
    a = ap.parse_args()
    if not a.check:
        if a.src:
            copy(a.src)
        else:
            with tempfile.TemporaryDirectory() as tmp:
                fetch(tmp)
                copy(tmp)
    sys.exit(0 if check() else 1)


if __name__ == "__main__":
    main()
