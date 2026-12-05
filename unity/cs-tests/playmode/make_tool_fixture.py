#!/usr/bin/env python3
"""Write tiny tool-model GLBs for ToolModelCheck.cs (Play mode check of ToolModelLoader).

usage: make_tool_fixture.py OUT_DIR [--tools grasper,scissors] [--variant ok|mm|lfs|no_jaws|no_tip|unknown_id]

The models follow owner A's convention (assets/instruments/TOOL_SPEC.md), which B adapts to on import:
glTF 2.0, meters, right-handed, +Z distal, +Y up, +X transverse. <name>_root sits at the shaft
centre by the handle (NOT at the tip), with children <name>_shaft (z 0 .. 0.30), <name>_handle
(behind the root), <name>_jaw_left (lower) and <name>_jaw_right (upper), each jaw a separate node
whose origin is its hinge at z = 0.30, and tip_ref_closed at the closed tip (z = 0.32).

Layout written, as an institution would drop it under assets/instruments:
  OUT_DIR/grasper/grasper_fixture.glb   a folder named "grasper" stands for grasper_L and grasper_R
  OUT_DIR/scissors/scissors.glb         a file named by its tool ID

Variants (for the loader's loud validation):
  ok          valid models
  mm          coordinates in millimetres (1000 x too big): "wrong units"
  lfs         a Git LFS pointer text file instead of the GLB
  no_jaws     no jaw nodes: "missing jaw nodes"
  no_tip      no tip_ref_closed node: tip taken as the most distal mesh point (a warning, still loads)
  unknown_id  file and folder named "forceps", not a tool ID: "unknown tool ID"

Standard library only. Exit 0 on success, 2 on bad arguments.
"""
import argparse
import json
import struct
import sys
from pathlib import Path

HINGE_Z = 0.30
JAW_LEN = 0.020
SHAFT_R = 0.0025
JAW_HALF_W = 0.0022
JAW_H = 0.0015


def box(x0, x1, y0, y1, z0, z1):
    """24 vertices with flat normals, 12 counter-clockwise outward triangles (glTF front faces)."""
    faces = [  # normal, four corners counter-clockwise seen from outside
        ((1, 0, 0), [(x1, y0, z0), (x1, y1, z0), (x1, y1, z1), (x1, y0, z1)]),
        ((-1, 0, 0), [(x0, y0, z1), (x0, y1, z1), (x0, y1, z0), (x0, y0, z0)]),
        ((0, 1, 0), [(x0, y1, z0), (x0, y1, z1), (x1, y1, z1), (x1, y1, z0)]),
        ((0, -1, 0), [(x0, y0, z1), (x0, y0, z0), (x1, y0, z0), (x1, y0, z1)]),
        ((0, 0, 1), [(x0, y0, z1), (x1, y0, z1), (x1, y1, z1), (x0, y1, z1)]),
        ((0, 0, -1), [(x1, y0, z0), (x0, y0, z0), (x0, y1, z0), (x1, y1, z0)]),
    ]
    pos, nrm, idx = [], [], []
    for n, quad in faces:
        b = len(pos)
        pos.extend(quad)
        nrm.extend([n] * 4)
        idx.extend([b, b + 1, b + 2, b, b + 2, b + 3])
    return pos, nrm, idx


class Glb:
    def __init__(self):
        self.bin = bytearray()
        self.doc = {"asset": {"version": "2.0", "generator": "make_tool_fixture.py"},
                    "scene": 0, "scenes": [{"nodes": []}], "nodes": [], "meshes": [],
                    "accessors": [], "bufferViews": [], "buffers": [],
                    "materials": [{"name": "fixture_surface", "pbrMetallicRoughness": {
                        "baseColorFactor": [0.7, 0.72, 0.75, 1.0], "metallicFactor": 0.6, "roughnessFactor": 0.4}}]}

    def _view(self, data, target):
        while len(self.bin) % 4:
            self.bin.append(0)
        off = len(self.bin)
        self.bin.extend(data)
        self.doc["bufferViews"].append({"buffer": 0, "byteOffset": off, "byteLength": len(data), "target": target})
        return len(self.doc["bufferViews"]) - 1

    def _accessor(self, view, ctype, count, typ, mn=None, mx=None):
        a = {"bufferView": view, "componentType": ctype, "count": count, "type": typ}
        if mn is not None:
            a["min"], a["max"] = mn, mx
        self.doc["accessors"].append(a)
        return len(self.doc["accessors"]) - 1

    def mesh(self, name, pos, nrm, idx):
        pv = self._view(b"".join(struct.pack("<3f", *p) for p in pos), 34962)
        nv = self._view(b"".join(struct.pack("<3f", *n) for n in nrm), 34962)
        iv = self._view(b"".join(struct.pack("<H", i) for i in idx), 34963)
        mn = [min(p[k] for p in pos) for k in range(3)]
        mx = [max(p[k] for p in pos) for k in range(3)]
        pa = self._accessor(pv, 5126, len(pos), "VEC3", mn, mx)
        na = self._accessor(nv, 5126, len(nrm), "VEC3")
        ia = self._accessor(iv, 5123, len(idx), "SCALAR")
        self.doc["meshes"].append({"name": name, "primitives": [
            {"attributes": {"POSITION": pa, "NORMAL": na}, "indices": ia, "material": 0}]})
        return len(self.doc["meshes"]) - 1

    def node(self, name, mesh=None, translation=None, children=None):
        n = {"name": name}
        if mesh is not None:
            n["mesh"] = mesh
        if translation is not None:
            n["translation"] = translation
        if children:
            n["children"] = children
        self.doc["nodes"].append(n)
        return len(self.doc["nodes"]) - 1

    def write(self, path):
        while len(self.bin) % 4:
            self.bin.append(0)
        self.doc["buffers"] = [{"byteLength": len(self.bin)}]
        js = json.dumps(self.doc, separators=(",", ":")).encode("utf-8")
        while len(js) % 4:
            js += b" "
        total = 12 + 8 + len(js) + 8 + len(self.bin)
        out = struct.pack("<4sII", b"glTF", 2, total)
        out += struct.pack("<I4s", len(js), b"JSON") + js
        out += struct.pack("<I4s", len(self.bin), b"BIN\x00") + bytes(self.bin)
        path.write_bytes(out)


def build(name, variant):
    s = 1000.0 if variant == "mm" else 1.0
    g = Glb()

    def part(node_name, x0, x1, y0, y1, z0, z1, translation=None):
        m = g.mesh(node_name, *box(x0 * s, x1 * s, y0 * s, y1 * s, z0 * s, z1 * s))
        return g.node(node_name, m, [t * s for t in translation] if translation else None)

    kids = [part(name + "_shaft", -SHAFT_R, SHAFT_R, -SHAFT_R, SHAFT_R, 0.0, HINGE_Z),
            part(name + "_handle", -0.008, 0.008, -0.06, 0.008, -0.09, 0.0)]
    if variant != "no_jaws":
        # Jaw origins on the hinge pin; meshes run distally from it. Left = lower, right = upper.
        kids.append(part(name + "_jaw_left", -JAW_HALF_W, JAW_HALF_W, -JAW_H, 0.0, 0.0, JAW_LEN, [0.0, 0.0, HINGE_Z]))
        kids.append(part(name + "_jaw_right", -JAW_HALF_W, JAW_HALF_W, 0.0, JAW_H, 0.0, JAW_LEN, [0.0, 0.0, HINGE_Z]))
    if variant != "no_tip":
        kids.append(g.node("tip_ref_closed", translation=[0.0, 0.0, (HINGE_Z + JAW_LEN) * s]))
    root = g.node(name + "_root", children=kids)
    g.doc["scenes"][0]["nodes"] = [root]
    return g


def main(argv):
    ap = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    ap.add_argument("out_dir")
    ap.add_argument("--tools", default="grasper,scissors", help="comma list: grasper (folder family) and/or single tool IDs")
    ap.add_argument("--variant", default="ok", choices=["ok", "mm", "lfs", "no_jaws", "no_tip", "unknown_id"])
    args = ap.parse_args(argv)

    out = Path(args.out_dir)
    out.mkdir(parents=True, exist_ok=True)
    written = []
    tools = ["forceps"] if args.variant == "unknown_id" else [t for t in args.tools.split(",") if t]
    for tool in tools:
        folder = out / tool
        folder.mkdir(parents=True, exist_ok=True)
        # A folder named by a tool family gets one model not named by a tool ID; a tool ID gets <id>.glb.
        path = folder / ((tool + "_fixture.glb") if tool == "grasper" else (tool + ".glb"))
        if args.variant == "lfs":
            path.write_text("version https://git-lfs.github.com/spec/v1\n"
                            "oid sha256:0000000000000000000000000000000000000000000000000000000000000000\nsize 1234\n")
        else:
            build(tool, args.variant).write(path)
        written.append(str(path))
    print(json.dumps({"out_dir": str(out), "variant": args.variant, "files": written}))
    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
