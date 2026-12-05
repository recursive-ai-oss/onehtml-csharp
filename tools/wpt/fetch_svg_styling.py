#!/usr/bin/env python3
"""Fetch the web-platform-tests files for SVG presentation attributes at the pinned commit into testdata/wpt/svg-styling/.

    python3 tools/wpt/fetch_svg_styling.py            # fetch, copy, write SHA256SUMS, then verify
    python3 tools/wpt/fetch_svg_styling.py --check    # verify the committed copy against SHA256SUMS only
    python3 tools/wpt/fetch_svg_styling.py --from DIR # copy from an existing checkout instead of fetching

The files are the `svg/styling/presentation-attributes*` pages and their data script, the negative-value geometry page and the
`css/css-variables` page that puts `var()` in presentation attributes. Paths stay WPT-relative; files are copied unchanged.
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
FILES = [
    "svg/styling/presentation-attributes-irrelevant.html",
    "svg/styling/presentation-attributes-relevant.html",
    "svg/styling/presentation-attributes-special-cases.html",
    "svg/styling/presentation-attributes-unknown.html",
    "svg/styling/presentation-attributes.js",
    "svg/geometry/parsing/negative-presentation-attribute-computed.svg",
    "css/css-variables/variable-presentation-attribute.html",
]

HERE = os.path.dirname(os.path.abspath(__file__))
DEST = os.path.normpath(os.path.join(HERE, "..", "..", "testdata", "wpt", "svg-styling"))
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
    head = subprocess.run(["git", "rev-parse", "HEAD"], cwd=into, check=True, capture_output=True, text=True).stdout.strip()
    if head != COMMIT:
        sys.exit(f"fetched {head}, expected {COMMIT}")


def sha(path):
    with open(path, "rb") as f:
        return hashlib.sha256(f.read()).hexdigest()


def copy(src):
    shutil.rmtree(DEST, ignore_errors=True)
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
        for line in f:
            digest, rel = line.rstrip("\n").split("  ", 1)
            p = os.path.join(DEST, rel)
            if not os.path.isfile(p) or sha(p) != digest:
                print("MISMATCH", rel)
                bad += 1
    print(f"checked, {bad} problems")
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
