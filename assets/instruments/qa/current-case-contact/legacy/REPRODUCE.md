# Reproduce the legacy regression families privately

**Prerequisites.** This directory is the replay overlay; it need not be committed. Use `REPO` for an independent local checkout of `changxlu/nychackathon`, with the commits listed below. These scripts use only read-only Git commands and write regenerated files exclusively to a new owned directory under `/tmp`, outside all Git worktrees. Use Python 3.13 (not `-O`), Git, .NET SDK 8, NumPy 2.5.5, SciPy 1.18.1, trimesh 5.2.2, manifold3d 3.5.5, Shapely 2.2.0, python-fcl 0.7.0.11, VTK 9.7.2 and rtree 1.4.1 for the measured environment. The optional *original-owner ZIP* replay has its own dependency list and is not the current-input run.

```sh
set -eu
: "${REPO:?absolute path to clean read-only repository}"
: "${LEGACY:?absolute path to this legacy directory}"
DOTNET=${DOTNET:-dotnet}
PIN=69cc63df7d9c3062cb56e4356f3798248b5ec2ac
P139=d1006894c552e162aa882533dd9725361b71065e
P144=e1c856726d9413df1dada0e4bc88343ac898a79a
P147=759708f4aec2a2b7e97b97acbeb28f33fddf5df2
for rev in "$PIN" "$P139" "$P144" "$P147" e21b5d95a5b56d4ba3bc5237fa20c300ad6312ea 64de7dae8d29b2a7648f5bee1cd248928729036e; do
  git -C "$REPO" cat-file -e "$rev^{commit}"
done
# If PR refs are absent from a clean clone, read-only acquisition (not a push):
# git -C "$REPO" fetch origin refs/pull/139/head:refs/audit/pr139 refs/pull/144/head:refs/audit/pr144 refs/pull/147/head:refs/audit/pr147
# Recheck the *specified object hashes*, not just changing ref names.
umask 077
AREA=$(mktemp -d /tmp/legacy-fit.XXXXXXXX)
CACHE="$AREA/fixtures"; WORK="$AREA/runs"; mkdir -m 700 "$CACHE" "$WORK" "$AREA/logs"
export PYTHONDONTWRITEBYTECODE=1 OPENBLAS_NUM_THREADS=1 OMP_NUM_THREADS=1 VTK_SMP_MAX_THREADS=1
python -B "$LEGACY/hydrate.py" --repo "$REPO" --cache "$CACHE" --inventory --media
# Offline alternative to the previous line: --source may be repeated.
# python -B "$LEGACY/hydrate.py" --repo "$REPO" --cache "$CACHE" --inventory --source "$ORIGINAL_OID_CACHE" --source "$ORIGINAL_VISUAL_ROOT"
run() { python -B "$LEGACY/replay.py" "$1" --repo "$REPO" --cache "$CACHE" --work "$WORK" --dotnet "$DOTNET" >"$AREA/logs/$1.log" 2>&1; }
for task in rollback scissors hook clip_base playback action blades controls grasper regions reach clip_active_gauge merged_runtime; do run "$task"; done
# Optional: earlier private clip variant, *not* a clean-Git asset or canonical loader visual.
# export LEGACY_CLIP_VARIANT=/private/path/to/old/overlay/assets/instruments/clip_applier
# run clip_variant
# Collect the 13 Git-input families; add --include-external-clip if it was run.
python -B "$LEGACY/collect.py" --work "$WORK" --verified "$CACHE/verified.json" --out "$AREA/results-core.json"
# To reproduce the complete distributed 14-family ledger:
# python -B "$LEGACY/collect.py" --work "$WORK" --verified "$CACHE/verified.json" --out "$AREA/results.json" --include-external-clip
# cmp "$AREA/results.json" "$LEGACY/results.json"
```

Without `--media`, the hydrator first tries the private target, Git LFS object store, and any supplied OID/fixture roots. With `--media`, it only GETs missing, *already-repository*, main-SHA-pinned LFS blobs and verifies bytes. If a repository is private and public media does not work, use your authorized local read-only `git lfs fetch --include='assets/case_001/*.glb,assets/case_004/*.glb,assets/environments/charite_or/*.glb,assets/props/operating_table/*.glb,assets/instruments/grasper/grasper_closed.glb' origin "$PIN"` first; no smudge, upload or checkout mutation is required. No CT/mask download or third-party image search is attempted. For clip/scissors/hook the fallback is the locked original generator/promoter; each final byte hash must match `action-frame-merge.json`. A Git LFS pointer file is never a usable substitute. The cold run used only already-verified SHA-addressed LFS object files, rebuilt the 3 semantic visuals, and `cmp` matched its entire `verified.json` to the 43-file warm manifest.

**Run order and data handling.** `blades` reads the *newly generated* `rollback/compiled-lines.json` and `action/fresh-station-seeds.json`; `regions` requires current `grasper/grasper/` evidence, not prior downloaded region CSVs. The other jobs are independent. The new #159 clip/artery upper bound is computed using the unchanged original metre-space sidecars through `searchsorted`: converting to mm first can shift an exactly coincident sample by one. All sixteen regenerated clip/cut fractions are cross-checked. The physical guard uses the actual parent surfaces, including RHA for artery; the optional post-fit probe search only prefers poses consistent with the isolated six tube chains and merged spacing rules. Each task refuses to overwrite a previous task directory. Store all logs, intermediate evidence, private pose transforms and cut mesh diagnostics under `$AREA`; do not commit, display or share them. Nonzero exits must be inspected, never converted into passes. Summary under each `$WORK/<task>/summary.json`; `results.json` in this overlay is the combined **sanitized** ledger from completed runs. Feed only whitelisted scalar/count/identifier tables to any handoff. The available case mesh provenance is in the separate hash/path manifest; no raw metadata is part of this report.

**Specific portability limitations.** The historical clip correction requires three externally supplied bytes: its visual `9cb79cdde6262ad75b8f07edc1b0e066f4f8dc24c06415cb9ff3507c9b745a3a`, `validate_stroke_case.py` `cf14be45948dc019ec822a06f9d9f7788b920d544fef1f0918984320c7e2a4e7`, and its `clip_geometry.py` `f00d8ccd8899b43f59de5c4503ab69c96478b7913b1c70623177d368c10aaf40`. The earlier local overlay supplies them; their identity, not their machine location, is the contract. Indexed current tube quads are checked triangle for triangle irrespective of reversed winding. `clip_active_gauge` requires **no** external variant and retests the same bench question on the actual maintained visual. The historical CT reach fixture also needs subject-matched CT and segmentation masks, including a CT-defined wall pivot; repo mesh-only route findings are explicitly partial. The exact standalone action and blade owner bundles, if supplied, must first match `final-owner-bundles.json`; follow the [original owner replay instructions](https://github.com/changxlu/nychackathon/blob/759708f4aec2a2b7e97b97acbeb28f33fddf5df2/assets/instruments/qa/loader-pickup/README.md) only under a new private scratch directory. They recheck the old pin, not this current case geometry. Do not unpack them over model releases or the checkout.

**Repeatability at this pin.** A clean detached checkout at `69cc63df7d9c3062cb56e4356f3798248b5ec2ac` was used for a second complete run (Git objects shared read-only, independent index/worktree, empty private fixture and run directories). No previous per-case result or pose file was supplied. The external alternate received only its three explicitly hashed model/code inputs. All 43 fixture lock entries and all **14/14** family `summary.json` files matched byte-for-byte; the combined complete `results.json` SHA-256 is `3c82376a61358846736b2473aa9f5d9170226ff324e7697abdded2da3def0983`, and the 43-file `verified.json` SHA-256 is `962962290c5ccade7e21b0f1a3e564830f641ead1cafb879bb408799877d1cbd`. A successful `merged_runtime` means source/fixture assertions ran; inspect its recorded synthetic-session checker errors rather than claiming that session passed.
