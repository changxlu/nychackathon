#!/usr/bin/env python3
"""Compare what Unity imported with A's raw GLB files (AGENTS.md 2.1 and the liver-on-right test).

usage: check_case_import.py UNITY_JSON ASSETS_DIR

UNITY_JSON is the output of CaseImport.cs. Raw glTF space per AGENTS.md 2.1: meters, +Y up,
+X = patient right. glTFast negates X and nothing else, so for every structure Unity must show
(-x, y, z) of the raw file: same size, same triangle count, same outward-facing surface.
Standard library only. Exit 0 = all checks pass, 1 = a check failed, 2 = cannot read input.
"""
import json
import struct
import sys
from pathlib import Path

TOL_M = 2e-4  # float32 vertices, centroid of thousands of points


def load_glb(path):
    data = Path(path).read_bytes()
    magic, _version, length = struct.unpack_from("<4sII", data, 0)
    if magic != b"glTF":
        raise ValueError("%s is not a GLB file (Git LFS pointer? run 'git lfs pull')" % path)
    off, doc, blob = 12, None, None
    while off < length:
        clen, ctype = struct.unpack_from("<I4s", data, off)
        off += 8
        chunk = data[off:off + clen]
        off += clen
        if ctype == b"JSON":
            doc = json.loads(chunk)
        elif ctype.startswith(b"BIN"):
            blob = chunk
    return doc, blob


def raw_stats(path):
    doc, blob = load_glb(path)
    verts, tris, volume = [], 0, 0.0
    for node in doc.get("nodes", []):
        if any(k in node for k in ("matrix", "translation", "rotation", "scale")):
            raise ValueError("%s: node transforms are not handled by this checker" % path)
    for mesh in doc["meshes"]:
        for prim in mesh["primitives"]:
            acc = doc["accessors"][prim["attributes"]["POSITION"]]
            view = doc["bufferViews"][acc["bufferView"]]
            start = view.get("byteOffset", 0) + acc.get("byteOffset", 0)
            stride = view.get("byteStride", 12)
            pos = [struct.unpack_from("<3f", blob, start + i * stride) for i in range(acc["count"])]
            iacc = doc["accessors"][prim["indices"]]
            iview = doc["bufferViews"][iacc["bufferView"]]
            fmt = {5121: "B", 5123: "H", 5125: "I"}[iacc["componentType"]]
            idx = struct.unpack_from("<%d%s" % (iacc["count"], fmt), blob, iview.get("byteOffset", 0) + iacc.get("byteOffset", 0))
            for i in range(0, len(idx), 3):
                a, b, c = pos[idx[i]], pos[idx[i + 1]], pos[idx[i + 2]]
                volume += (a[0] * (b[1] * c[2] - b[2] * c[1]) - a[1] * (b[0] * c[2] - b[2] * c[0]) + a[2] * (b[0] * c[1] - b[1] * c[0])) / 6.0
            tris += len(idx) // 3
            verts += pos
    n = len(verts)
    return {
        "tris": tris,
        "centroid": [sum(v[k] for v in verts) / n for k in range(3)],
        "min": [min(v[k] for v in verts) for k in range(3)],
        "max": [max(v[k] for v in verts) for k in range(3)],
        "signed_volume_ml": volume * 1e6,
    }


def main():
    if len(sys.argv) != 3:
        print(__doc__)
        return 2
    try:
        text = Path(sys.argv[1]).read_text(encoding="utf-8").strip()
        unity = json.loads(text)
        if isinstance(unity, str):  # the CLI's JSON output wraps the script's string result
            unity = json.loads(unity)
    except (OSError, ValueError) as e:
        print("cannot read %s: %s" % (sys.argv[1], e))
        return 2
    assets = Path(sys.argv[2])
    failures = 0

    def check(ok, label):
        nonlocal failures
        print("  %s %s" % ("ok  " if ok else "FAIL", label))
        failures += 0 if ok else 1

    def close(a, b):
        return all(abs(x - y) <= TOL_M for x, y in zip(a, b))

    if not unity:
        print("FAIL: Unity reported no cases")
        return 1
    for case_id, case in sorted(unity.items()):
        print(case_id)
        check(case.get("loaded") is True, "case loaded in Unity")
        if not case.get("loaded"):
            continue
        manifest = json.loads((assets / case_id / "manifest.json").read_text(encoding="utf-8"))
        ids = [s["id"] for s in manifest["structures"]]
        check(sorted(ids) == sorted(case["structures"]), "structure IDs match the manifest: %s" % ", ".join(ids))
        total = 0
        for s in manifest["structures"]:
            u = case["structures"].get(s["id"])
            if u is None:
                continue
            try:
                raw = raw_stats(assets / case_id / s["mesh"])
            except (OSError, ValueError, KeyError) as e:
                check(False, "%s: cannot read raw mesh: %s" % (s["id"], e))
                continue
            total += u["tris"]
            flip = lambda v: [-v[0], v[1], v[2]]
            check(u["tris"] == raw["tris"], "%s: %d triangles, same as the file (no decimation at load)" % (s["id"], raw["tris"]))
            check(u["identity_transforms"], "%s: no rotation, scale or offset added" % s["id"])
            check(close(u["centroid"], flip(raw["centroid"])), "%s: centroid is (-x, y, z) of the file" % s["id"])
            # negating X swaps which end of the X range is min and which is max
            check(close(u["min"], [-raw["max"][0], raw["min"][1], raw["min"][2]]) and close(u["max"], [-raw["min"][0], raw["max"][1], raw["max"][2]]),
                  "%s: bounds match, size %.3f x %.3f x %.3f m (meters, no scale)" % ((s["id"],) + tuple(raw["max"][k] - raw["min"][k] for k in range(3))))
            check(raw["signed_volume_ml"] > 0 and abs(u["signed_volume_ml"] - raw["signed_volume_ml"]) <= 0.01 * abs(raw["signed_volume_ml"]),
                  "%s: surface faces outward, volume %.0f ml in both" % (s["id"], raw["signed_volume_ml"]))
            check(u["colliders"] >= 1, "%s: has a collider" % s["id"])
        check(total <= 100000, "whole case is %d triangles (budget 100k)" % total)
        liver = case["structures"].get("liver")
        if liver:
            # Unity +X is the patient's left. The bulky right lobe pulls the centroid toward the patient's
            # right (-X), and the thin left lobe reaches further toward the patient's left (+X).
            toward_left = liver["max"][0] - liver["centroid"][0]
            toward_right = liver["centroid"][0] - liver["min"][0]
            check(toward_left > toward_right,
                  "liver sits on the patient's right (reach to patient left %.3f m > to patient right %.3f m)" % (toward_left, toward_right))
    print("PASS" if failures == 0 else "FAIL: %d check(s)" % failures)
    return 0 if failures == 0 else 1


if __name__ == "__main__":
    sys.exit(main())
