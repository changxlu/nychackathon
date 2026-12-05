#!/bin/sh
# Standalone addendum; no changes to/replay of the current 40-target outputs required.
set -eu
here=$(CDPATH='' cd -- "$(dirname -- "$0")" && pwd)
repo=${CASE_FIT_REPO:-$(git -C "$here" rev-parse --show-toplevel)}
: "${CASE_FIT_CACHE:?Private current-revision cache from hydrate_case_fit.py required}"
out=${1:-$(mktemp -d)}
mkdir -p "$out"
[ -z "$(ls -A "$out")" ] || { echo 'Use an empty output directory.' >&2; exit 2; }
export PYTHONDONTWRITEBYTECODE=1 OPENBLAS_NUM_THREADS=1 OMP_NUM_THREADS=1
python=${PYTHON:-python}
"$python" "$here/hook_links.py" --repo "$repo" --cache "$CASE_FIT_CACHE" --out "$out"
for f in hook_links.json hook_links.csv; do cmp "$out/$f" "$here/$f"; done
(cd "$here" && "$python" -m unittest -v test_hook_links)
printf 'Both hook-link outputs reproduced byte-for-byte; six current endpoint golden hashes verified.\n'
