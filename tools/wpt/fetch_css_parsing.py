#!/usr/bin/env python3
"""Fetch the web-platform-tests CSS parsing tests (valid, invalid and shorthand files) at the pinned commit into testdata/wpt/css-parsing/.

    python3 tools/wpt/fetch_css_parsing.py            # fetch, copy, write SHA256SUMS, then verify
    python3 tools/wpt/fetch_css_parsing.py --check    # verify the committed copy against SHA256SUMS only
    python3 tools/wpt/fetch_css_parsing.py --from DIR # copy from an existing sparse checkout instead of fetching

The files are the `*valid*.html`, `*invalid*.html` and `*shorthand*.html` files of each listed module's `parsing/` directory, plus the
WPT support scripts they load, the four anchor() / anchor-size() parsing files that sit directly in css/css-anchor-position/, and its position-visibility parsing file. Paths stay WPT-relative. Files are copied unchanged.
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
MODULES = [
    "compositing", "css-align", "css-animations", "css-backgrounds", "css-box", "css-break", "css-cascade", "css-color-adjust", "css-contain",
    "css-contain/content-visibility", "css-content", "css-display", "css-flexbox", "css-fonts", "css-grid", "css-images", "css-inline",
    "css-inline/text-box-trim", "css-lists", "css-logical", "css-masking", "css-multicol", "css-overflow", "css-page", "css-position",
    "css-pseudo", "css-rhythm", "css-ruby", "css-scroll-snap", "css-shapes", "css-sizing", "css-sizing/aspect-ratio",
    "css-sizing/contain-intrinsic-size", "css-tables", "css-text-decor", "css-text-decor/text-shadow", "css-text", "css-transforms",
    "css-transitions", "css-ui", "css-will-change", "css-writing-modes", "filter-effects", "motion",
]
DIRS = [f"css/{m}/parsing" for m in MODULES]
EXTRA = ["css/css-anchor-position/anchor-parse-valid.html", "css/css-anchor-position/anchor-parse-invalid.html",
         "css/css-anchor-position/anchor-size-parse-valid.html", "css/css-anchor-position/anchor-size-parse-invalid.html",
         "css/css-anchor-position/parsing/position-visibility-parsing.html",
         "css/support/shorthand-testcommon.js", "css/support/parsing-testcommon.js", "css/support/computed-testcommon.js"]
WANTED = ("valid", "shorthand")
SKIP_NAMES = {"META.yml", "WEB_FEATURES.yml"}


HERE = os.path.dirname(os.path.abspath(__file__))
DEST = os.path.normpath(os.path.join(HERE, "..", "..", "testdata", "wpt", "css-parsing"))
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
                continue  # subdirectories are other modules or tentative tests
            for n in names:
                if n in SKIP_NAMES or not n.endswith(".html") or not any(w in n for w in WANTED) or "tentative" in n:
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
