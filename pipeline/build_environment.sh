#!/usr/bin/env bash
# Build the OR environment GLB from the Sketchfab glTF download of the Charité operating room.
# Usage: pipeline/build_environment.sh SOURCE_DIR(with scene.gltf) OUTPUT.glb
# Needs Node (npx) and Python 3. SCALE is an estimate, see assets/environments/charite_or/README.md.
set -euo pipefail
SRC=$1; OUT=$2; SCALE=${SCALE:-0.55}; TMP=$(mktemp -d)
GT="npx --yes @gltf-transform/cli@4.5.1"
cp -r "$SRC"/. "$TMP"/
python3 - "$TMP/scene.gltf" "$SCALE" <<'PY'
import json, sys
path, s = sys.argv[1], float(sys.argv[2])
d = json.load(open(path))
for i in d["scenes"][0]["nodes"]:  # uniform scale about the origin, applied to each root
    m = d["nodes"][i].get("matrix", [1,0,0,0, 0,1,0,0, 0,0,1,0, 0,0,0,1])
    d["nodes"][i]["matrix"] = [v * s if k % 4 < 3 else v for k, v in enumerate(m)]
json.dump(d, open(path, "w"))
PY
$GT flatten "$TMP/scene.gltf" "$TMP/1.glb"
$GT join "$TMP/1.glb" "$TMP/2.glb"
$GT weld "$TMP/2.glb" "$TMP/3.glb"
$GT simplify "$TMP/3.glb" "$TMP/4.glb" --ratio 0.115 --error 0.01
# Second pass: 38,423 -> 34,554 triangles, so room, case, body, table and two graspers stay under 100k.
$GT simplify "$TMP/4.glb" "$TMP/4b.glb" --ratio 0.90 --error 0.01
$GT resize "$TMP/4b.glb" "$TMP/5.glb" --width 2048 --height 2048
$GT prune "$TMP/5.glb" "$OUT" --keep-attributes true
rm -rf "$TMP"
