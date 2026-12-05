#!/usr/bin/env python3
"""Bake only two rigid-node rotations into a new GLB. No GLTF export/re-meshing.

Usage: python bake_grasper.py /path/to/grasper_closed.glb /new/grasper_animated.glb
The SHA-locked input is mandatory. An identical existing output is a no-op;
a different existing file is never overwritten. Only Python's stdlib is used.
"""

import argparse
import hashlib
import json
import math
from pathlib import Path
import struct

FROZEN = "742323c70b0350ac61045e561854599f7ca0724a432688e70e6b00025bbc195e"
TARGETS = [("grasper_jaw_left", 1), ("grasper_jaw_right", -1)]


def chunk(tag, payload, pad):
    payload += pad * (-len(payload) % 4)
    return struct.pack("<I4s", len(payload), tag) + payload


def bake(src: bytes) -> bytes:
    if hashlib.sha256(src).hexdigest() != FROZEN:
        raise ValueError(
            "Expected the verified frozen grasper GLB bytes, not a substitute or LFS pointer"
        )
    magic, version, length, jl, jt = struct.unpack_from("<4sIII4s", src)
    bl, bt = struct.unpack_from("<I4s", src, 20 + jl)
    if (magic, version, length, jt, bt) != (b"glTF", 2, len(src), b"JSON", b"BIN\x00"):
        raise ValueError("Invalid source container")
    doc = json.loads(src[20 : 20 + jl])
    data = bytearray(src[28 + jl :])
    if (
        bl != len(data)
        or doc["buffers"] != [{"byteLength": bl}]
        or doc.get("animations")
    ):
        raise ValueError("Unexpected original data shape")

    # Append after the ENTIRE binary chunk; never rewrite any existing view or byte.
    def append_f32(label, kind, rows, time=False):
        offset = len(data)
        width = {"SCALAR": 1, "VEC4": 4}[kind]
        assert offset % 4 == 0
        for row in rows:
            data.extend(struct.pack("<" + "f" * width, *row))
        view = len(doc["bufferViews"])
        acc = len(doc["accessors"])
        doc["bufferViews"].append(
            dict(buffer=0, byteOffset=offset, byteLength=len(data) - offset)
        )
        accessor = dict(
            name=label, bufferView=view, componentType=5126, count=len(rows), type=kind
        )
        if time:
            accessor.update(min=[0.0], max=[2.0])
        doc["accessors"].append(accessor)
        return acc

    time = append_f32(
        "key_time_seconds", "SCALAR", [(i / 30,) for i in range(61)], True
    )
    clip = dict(name="grasper_open_close", channels=[], samplers=[])
    for name, sign in TARGETS:
        (idx,) = [i for i, n in enumerate(doc["nodes"]) if n["name"] == name]
        node = doc["nodes"][idx]
        mat = node.pop("matrix")
        # Safe *only* for the known translation-only matrices; never discard rotation,
        # scale, shear, or the original JSON translation by a lossy decomposition.
        if [v for i, v in enumerate(mat) if i not in (12, 13, 14)] != [
            1,
            0,
            0,
            0,
            0,
            1,
            0,
            0,
            0,
            0,
            1,
            0,
            1,
        ]:
            raise ValueError(f"{name} rest matrix is not pure translation")
        node["translation"] = mat[
            12:15
        ]  # exact JSON doubles; rest R and S use glTF defaults
        rots = []
        for i in range(61):
            n = min(i, 60 - i)  # exactly mirrored bit patterns on the return stroke
            deg = 12.5 * (1 - math.cos(math.pi * n / 30))
            h = sign * math.radians(deg) / 2
            rots.append((math.sin(h), 0.0, 0.0, math.cos(h)) if n else (0, 0, 0, 1))
        rot = append_f32(name + "_local_xyzw", "VEC4", rots)
        clip["channels"].append(
            {
                "sampler": len(clip["samplers"]),
                "target": {"node": idx, "path": "rotation"},
            }
        )
        clip["samplers"].append(
            {"input": time, "output": rot, "interpolation": "LINEAR"}
        )
    doc["animations"] = [clip]
    doc["buffers"][0]["byteLength"] = len(data)
    chunks = chunk(
        b"JSON",
        json.dumps(
            doc, ensure_ascii=False, separators=(",", ":"), allow_nan=False
        ).encode("utf8"),
        b" ",
    ) + chunk(b"BIN\0", bytes(data), b"\0")
    return struct.pack("<4sII", b"glTF", 2, 12 + len(chunks)) + chunks


def main():
    p = argparse.ArgumentParser(description=__doc__)
    p.add_argument("input", type=Path)
    p.add_argument("output", type=Path)
    a = p.parse_args()
    if a.input.resolve() == a.output.resolve():
        p.error("Refusing to overwrite source")
    result = bake(a.input.read_bytes())
    if a.output.exists():
        if a.output.read_bytes() != result:
            p.error("Nonidentical destination exists; choose a new file")
    else:
        with a.output.open("xb") as f:
            f.write(result)
    print(hashlib.sha256(result).hexdigest(), a.output, len(result), "bytes")


if __name__ == "__main__":
    main()
