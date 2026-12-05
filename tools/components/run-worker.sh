#!/bin/bash
# Runs the component parity harness on a worker: captures the sample pages in the pinned Chrome, then compares them.
#
#   tools/components/run-worker.sh <site-dir> <out-dir>
#
# <site-dir> is what prepare.py built (the worker has no npm, so build it elsewhere and ship it, or run prepare.py here).
# <out-dir> gets captures/, ax-*/ and styles/ with the reports.
set -euo pipefail
SITE=$(cd "$1" && pwd)
OUT=$2
HERE=$(cd "$(dirname "$0")" && pwd)
REPO=$(cd "$HERE/../.." && pwd)
export PATH=$HOME/dotnet10:$PATH DOTNET_ROOT=$HOME/dotnet10 DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1 MSBUILDDISABLENODEREUSE=1
export ONEHTML_ARTIFACTS=${ONEHTML_ARTIFACTS:-$HOME/onehtml/u91/artifacts}
# Chrome puts a socket under its profile directory, and unix socket paths are short: keep it near the home directory.
export TMPDIR=$HOME/onehtml/u91/tmp
mkdir -p "$OUT" "$TMPDIR" "$ONEHTML_ARTIFACTS"
PY=$(~/.local/bin/uv python find 3.13)

"$PY" "$HERE/capture_components.py" --site "$SITE" --out "$OUT" ${CHROME:+--chrome "$CHROME"} ${NO_SANDBOX:+--no-sandbox}

nice dotnet build "$REPO/tools/OneHtml.Differential" -c Release -p:UseSharedCompilation=false -m:4 -v quiet -clp:NoSummary
D=$ONEHTML_ARTIFACTS/bin/OneHtml.Differential/release
dotnet "$D/OneHtml.Differential.dll" components "$OUT" --out "$OUT/styles"
for set in shadow:lit,shoelace,material control:control dialogs:dialogs; do
  dotnet "$D/OneHtml.Differential.dll" ax "$OUT" --out "$OUT/ax-${set%%:*}" --facts both --dump --pages "${set#*:}"
done
