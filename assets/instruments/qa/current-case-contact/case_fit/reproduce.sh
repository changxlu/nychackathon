#!/bin/sh
# Recompute both analyses from immutable objects and verified payloads, without writing to the checkout.
set -eu
here=$(CDPATH='' cd -- "$(dirname -- "$0")" && pwd)
repo=${CASE_FIT_REPO:-$(git -C "$here" rev-parse --show-toplevel)}
: "${CASE_FIT_CACHE:?Set CASE_FIT_CACHE to the private current-revision cache from hydrate_case_fit.py}"
out=${1:-$(mktemp -d)}
mkdir -p "$out"; [ -z "$(ls -A "$out")" ] || { echo 'Use an empty private scratch directory.' >&2; exit 2; }
export PYTHONDONTWRITEBYTECODE=1 OPENBLAS_NUM_THREADS=1 OMP_NUM_THREADS=1 CASE_FIT_REPO="$repo"
python=${PYTHON:-python}
(cd "$here" && "$python" -m unittest -v test_audit)
"$python" "$here/audit.py" --repo "$repo" --cache "$CASE_FIT_CACHE" --out "$out"
"$python" "$here/check.py" --repo "$repo" --cache "$CASE_FIT_CACHE" --in-dir "$out" --out "$out/independent_checks.json"
"$python" "$here/blocked_grid.py" --repo "$repo" --cache "$CASE_FIT_CACHE" --results "$out/results.json" --out "$out/blocked_grid.json"
"$python" "$here/target_table.py" --results "$out/results.json" --out "$out/TARGETS.md"
"$python" "$here/hook_links.py" --repo "$repo" --cache "$CASE_FIT_CACHE" --endpoints "$out" --out "$out"
for f in results.json per_structure.csv orientation_search.csv independent_checks.json blocked_grid.json TARGETS.md hook_links.csv hook_links.json; do cmp "$out/$f" "$here/$f"; done
(cd "$here" && "$python" -m unittest -v test_hook_links)
printf 'All eight numerical/table artifacts reproduced byte-for-byte; endpoint goldens verified at the current pin.\n'
