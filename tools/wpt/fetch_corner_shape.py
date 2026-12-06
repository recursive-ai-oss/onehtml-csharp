#!/usr/bin/env python3
"""Fetch the web-platform-tests corner-shape parsing, computed-value and writing-mode files at the pinned commit into testdata/wpt/corner-shape/.

    python3 tools/wpt/fetch_corner_shape.py            # fetch, copy, write SHA256SUMS, then verify
    python3 tools/wpt/fetch_corner_shape.py --check    # verify the committed copy against SHA256SUMS only
    python3 tools/wpt/fetch_corner_shape.py --from DIR # copy from an existing sparse checkout instead of fetching

The files are the valid, invalid and computed pages of css/css-borders/corner-shape/ (the rendering tests there need layout and are not copied),
plus corner-block-start-writing-modes.html. Paths stay WPT-relative and the files are copied unchanged. Python 3 standard library and git.
"""
import argparse
import hashlib
import os
import shutil
import subprocess
import sys
import tempfile

COMMIT = "4133f2862ac3bf248188a864cbdbbeaa05f0460d"
REMOTE = "https://github.com/web-platform-tests/wpt.git"
DIR = "css/css-borders/corner-shape"
NAMES = [
    "corner-block-start-computed", "corner-block-start-valid", "corner-block-start-writing-modes", "corner-computed", "corner-invalid",
    "corner-shape-computed", "corner-shape-invalid", "corner-shape-valid", "corner-top-computed", "corner-top-invalid",
    "corner-top-left-computed", "corner-top-left-invalid", "corner-top-left-valid", "corner-top-valid", "corner-valid", "corners-invalid",
]
FILES = [f"{DIR}/{n}.html" for n in NAMES]

HERE = os.path.dirname(os.path.abspath(__file__))
DEST = os.path.normpath(os.path.join(HERE, "..", "..", "testdata", "wpt", "corner-shape"))
SUMS = os.path.join(DEST, "SHA256SUMS")


def run(*args, cwd=None):
    subprocess.run(args, cwd=cwd, check=True)


def fetch(into):
    run("git", "init", "-q", into)
    run("git", "remote", "add", "origin", REMOTE, cwd=into)
    run("git", "config", "core.sparseCheckout", "true", cwd=into)
    with open(os.path.join(into, ".git", "info", "sparse-checkout"), "w") as f:
        f.write("".join("/" + x + "\n" for x in FILES))
    run("git", "fetch", "-q", "--depth", "1", "--filter=blob:none", "origin", COMMIT, cwd=into)
    run("git", "checkout", "-q", "FETCH_HEAD", cwd=into)


def sha(path):
    with open(path, "rb") as f:
        return hashlib.sha256(f.read()).hexdigest()


def copy(src):
    shutil.rmtree(os.path.join(DEST, "css"), ignore_errors=True)
    for rel in FILES:
        target = os.path.join(DEST, rel)
        os.makedirs(os.path.dirname(target), exist_ok=True)
        shutil.copyfile(os.path.join(src, rel), target)
    with open(SUMS, "w", newline="\n") as f:
        for rel in sorted(FILES):
            f.write(f"{sha(os.path.join(DEST, rel))}  {rel}\n")
    print(f"copied {len(FILES)} files")


def check():
    bad = 0
    with open(SUMS) as f:
        lines = [l.rstrip("\n").split("  ", 1) for l in f]
    for digest, rel in lines:
        p = os.path.join(DEST, rel)
        if not os.path.isfile(p) or sha(p) != digest:
            print("MISMATCH", rel)
            bad += 1
    print(f"{len(lines)} files checked, {bad} problems")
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
