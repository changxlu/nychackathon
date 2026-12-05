# Rebuild the scissors checkpoint

Run **in an isolated working copy**, not a live production tool folder. This source writes local files only. It needs no earlier task folders, case files, Unity, LFS, account keys or optional Studio branch. The deterministic base is the [pinned one-file archive](https://raw.githubusercontent.com/changxlu/nychackathon/ffee2b904f1d0d367354ca3eb38b1cf09a3a2db8/assets/instruments/optional-visuals/laparoscopic-instrument-finishes-v1.zip) (Git blob `0a8df06cb071f553f00ab1e4fd06de2b64aa2583`, SHA-256 `63baf56ec3fa0006cc2aeda3c01debf844698830dd73d28e3f08801ee4c17fc2`). Build reads the verified `models/scissors.glb` member only; it does **not** recreate or modify any finish.

## Preparation

Use `source/requirements.txt` for the tested numerical stack; CPython 3.13 on x86-64 Linux. `source/validate_gltf.cjs` uses the [official Khronos validator](https://github.com/KhronosGroup/glTF-Validator), pinned `2.0.0-dev.3.10`. Set `NODE_PATH` to its installed module directory. Raw downloads can be replaced by any local copy of that ZIP with the same SHA. Create the workspace directories `models`, `companion/{geometry,collision-qa}` and `evidence` under the directory *containing* `source/`; scripts resolve outputs relative to themselves, not the current working directory. In a combined release, copy the complete scissors-specific `source/` folder into its own scratch project; don't point output at other instruments.

```sh
python -m pip install -r source/requirements.txt
npm install --prefix ./.validator --ignore-scripts --no-audit --no-fund gltf-validator@2.0.0-dev.3.10
export NODE_PATH="$PWD/.validator/node_modules"
export OPENBLAS_NUM_THREADS=1
mkdir -p models evidence companion/geometry companion/collision-qa
python source/build.py                         # verified pinned fetch; or add --prior-zip /path/to/archive.zip
python source/interface.py models/scissors.glb models/scissors_lod.glb
python source/proxies.py
python source/verify.py
python source/extra_checks.py                  # independent frame/mirror checks and finite-land coverage
python source/label_witnesses.py                # 96 positive/negative contact-region witnesses
python source/silhouette.py
node source/validate_gltf.cjs
```

For historical validation when the original local *unskinned* GLB is available, use `python source/extra_checks.py --prior-zip /path/to/pinned.zip --local-baseline /path/to/old/unskinned.glb`. Only that optional comparison needs the earlier personal workspace file; the three new GLBs always build from pinned repository bytes. `extra_checks` also accepts just `--prior-zip` and will issue the same full migration report except for the optional private-file cross-check.

## Optional visual reproductions and local packaging

```sh
blender --background --factory-startup --disable-autoexec --threads 3 --python-exit-code 1 --python source/render_review.py
python source/plates.py                # writes actual binary-driven view plates to evidence/
mkdir -p .scratch
python source/replay.py                # clean SHA-equality receipt; fetches immutable predecessor again
python source/package.py               # stage loose evidence + deterministic one-member ZIPs; needs checked-in docs
```

Blender 4.3.2 CPU Cycles is used only to inspect the opaque PBR asset; 3D assets are not authored through Blender. Fonts on the reference machine: DejaVu Sans (standard `/usr/share/fonts/truetype/dejavu`). The geometry JSON/CSV files are authoritative for numeric results; image bytes may differ across platforms. `evidence/reproducibility.json` records an independent clean-directory full mesh/sidecar replay. The grasper and clip archives, combined case evidence, release publication/communication and frozen assets are outside this package.
