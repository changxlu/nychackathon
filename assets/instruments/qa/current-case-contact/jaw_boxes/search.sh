#!/bin/sh
# Optional, deterministic candidate regeneration. Writes only to an explicit scratch directory.
set -eu
repo=$(cd "$1" && pwd); mkdir -p "$2"; cache=$(cd "$2" && pwd); here=$(CDPATH='' cd -- "$(dirname -- "$0")" && pwd)
export OPENBLAS_NUM_THREADS=1 OMP_NUM_THREADS=1
for group in 'G left 0 1 2 3' 'C left 0 1 2' 'S left 0 1 2 3 4 5' 'S right 0 1 2 3 4 5'; do
  set -- $group; k=$1; s=$2; shift 2
  python -B "$here/fit.py" --repo "$repo" --cache "$cache" --key "$k" --side "$s" --variants "$@"
  for v in "$@"; do
    case "$k$v" in G1|G3|C0) continue;; esac
    python -B "$here/refine.py" --repo "$repo" --cache "$cache" --key "$k" --side "$s" --variant "$v"
  done
done
python -B "$here/compare.py" --repo "$repo" --cache "$cache" --out "$cache/candidates.csv"
