"""Write the placeholder case: sphere meshes plus a Contract 1 manifest.

A test fixture in the agreed format. Unlike A's scan-derived cases it has a
cystic duct and cystic artery, so `chole_cvs` scoring can be built and tested
before those structures are hand-modeled. Stdlib only.

It lives under /edu, not /assets: /assets is A's folder and its GLBs go
through Git LFS. Pass `--assets edu/fixtures/assets` to the scorer to use it.

    python edu/tools/make_placeholder_case.py     # writes edu/fixtures/assets/case_999/

Meshes follow AGENTS.md 2.1: standard glTF, meters, right-handed, +Y up,
+X is patient right, and every mesh shares the case origin. Vertex positions
are baked in case coordinates, so the importer needs no transform.
"""
from __future__ import annotations

import json
import math
import struct
import sys
from pathlib import Path

REPO = Path(__file__).resolve().parents[2]
CASE_ID = "case_999"  # not case_000: that ID means "no anatomy" in B's telemetry

# id, centre (m, case coordinates), radius (m), critical, tissue, RGBA
STRUCTURES = [
    ("liver", (0.050, 0.040, 0.000), 0.060, False, "soft", (0.55, 0.27, 0.22, 1.0)),
    ("gallbladder", (0.000, 0.000, 0.000), 0.020, False, "soft", (0.35, 0.60, 0.30, 1.0)),
    ("cystic_duct", (-0.028, -0.008, 0.000), 0.006, True, "duct", (0.80, 0.75, 0.30, 1.0)),
    ("cystic_artery", (-0.028, 0.008, 0.000), 0.004, True, "vessel", (0.80, 0.20, 0.20, 1.0)),
]


def uv_sphere(centre, radius, segments=24, rings=16):
    """Return (positions, normals, indices) for a closed UV sphere.

    Vertices are unique (one per pole, no duplicated seam), so the surface is
    watertight and B can build a collider or physics mesh from it.
    """
    normals = [(0.0, 1.0, 0.0)]
    for r in range(1, rings):
        phi = math.pi * r / rings
        for s in range(segments):
            theta = 2.0 * math.pi * s / segments
            normals.append((math.sin(phi) * math.cos(theta), math.cos(phi), math.sin(phi) * math.sin(theta)))
    normals.append((0.0, -1.0, 0.0))
    positions = [tuple(centre[i] + radius * n[i] for i in range(3)) for n in normals]

    def ring(r, s):  # index of vertex s on ring r (1..rings-1)
        return 1 + (r - 1) * segments + (s % segments)

    top, bottom = 0, len(normals) - 1
    indices = []
    # Counter-clockwise when seen from outside (glTF front face).
    for s in range(segments):
        indices += [top, ring(1, s + 1), ring(1, s)]
        indices += [bottom, ring(rings - 1, s), ring(rings - 1, s + 1)]
    for r in range(1, rings - 1):
        for s in range(segments):
            a, a1, b, b1 = ring(r, s), ring(r, s + 1), ring(r + 1, s), ring(r + 1, s + 1)
            indices += [a, a1, b, a1, b1, b]
    return positions, normals, indices


def write_glb(path: Path, name: str, positions, normals, indices, rgba) -> int:
    """Write one mesh as a binary glTF 2.0 file. Returns the triangle count."""
    pos_bytes = b"".join(struct.pack("<3f", *p) for p in positions)
    nrm_bytes = b"".join(struct.pack("<3f", *n) for n in normals)
    idx_bytes = struct.pack(f"<{len(indices)}H", *indices)
    idx_bytes += b"\x00" * (-len(idx_bytes) % 4)
    blob = pos_bytes + nrm_bytes + idx_bytes

    # Bounds from the float32 values actually stored, as glTF requires.
    stored = [struct.unpack("<3f", struct.pack("<3f", *p)) for p in positions]
    lo = [min(p[i] for p in stored) for i in range(3)]
    hi = [max(p[i] for p in stored) for i in range(3)]

    doc = {
        "asset": {"version": "2.0", "generator": "edu/tools/make_placeholder_case.py"},
        "scene": 0,
        "scenes": [{"nodes": [0]}],
        "nodes": [{"mesh": 0, "name": name}],
        "meshes": [{
            "name": name,
            "primitives": [{"attributes": {"POSITION": 0, "NORMAL": 1}, "indices": 2, "material": 0, "mode": 4}],
        }],
        "materials": [{
            "name": name,
            "pbrMetallicRoughness": {"baseColorFactor": list(rgba), "metallicFactor": 0.0, "roughnessFactor": 0.8},
        }],
        "buffers": [{"byteLength": len(blob)}],
        "bufferViews": [
            {"buffer": 0, "byteOffset": 0, "byteLength": len(pos_bytes), "target": 34962},
            {"buffer": 0, "byteOffset": len(pos_bytes), "byteLength": len(nrm_bytes), "target": 34962},
            {"buffer": 0, "byteOffset": len(pos_bytes) + len(nrm_bytes), "byteLength": len(indices) * 2, "target": 34963},
        ],
        "accessors": [
            {"bufferView": 0, "componentType": 5126, "count": len(positions), "type": "VEC3", "min": lo, "max": hi},
            {"bufferView": 1, "componentType": 5126, "count": len(normals), "type": "VEC3"},
            {"bufferView": 2, "componentType": 5123, "count": len(indices), "type": "SCALAR"},
        ],
    }
    body = json.dumps(doc, separators=(",", ":")).encode("utf-8")
    body += b" " * (-len(body) % 4)
    total = 12 + 8 + len(body) + 8 + len(blob)
    with open(path, "wb") as fh:
        fh.write(struct.pack("<4sII", b"glTF", 2, total))
        fh.write(struct.pack("<I4s", len(body), b"JSON"))
        fh.write(body)
        fh.write(struct.pack("<I4s", len(blob), b"BIN\x00"))
        fh.write(blob)
    return len(indices) // 3


def main(out_root: Path) -> None:
    case_dir = out_root / CASE_ID
    case_dir.mkdir(parents=True, exist_ok=True)
    entries, triangles = [], 0
    for sid, centre, radius, critical, tissue, rgba in STRUCTURES:
        positions, normals, indices = uv_sphere(centre, radius)
        triangles += write_glb(case_dir / f"{sid}.glb", sid, positions, normals, indices, rgba)
        entries.append({"id": sid, "mesh": f"{sid}.glb", "critical": critical, "tissue": tissue, "origin": "hand_modeled"})
    manifest = {
        "schema_version": 1,
        "case_id": CASE_ID,
        "source": "PLACEHOLDER spheres, not scan-derived. Test fixture only.",
        "modality": "CT",
        "structures": entries,
    }
    (case_dir / "manifest.json").write_text(json.dumps(manifest, indent=2) + "\n", encoding="utf-8")
    print(f"wrote {case_dir} ({len(entries)} structures, {triangles} triangles)")


if __name__ == "__main__":
    main(Path(sys.argv[1]) if len(sys.argv) > 1 else REPO / "edu" / "fixtures" / "assets")
