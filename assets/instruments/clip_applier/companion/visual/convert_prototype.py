#!/usr/bin/env python3
"""Deterministic tool-spec conversion. Changes metadata only; the complete BIN chunk must survive byte-for-byte."""

import argparse, copy, hashlib
from clip_mesh import read, write, sha, DEFAULT, ROOT, Path

PROTO = "46403cbd13c51ce09eeb8b4cb512ffd197aff350f2607424754a4333985b849b"


def convert(src, dst):
    assert src.resolve() != dst.resolve() and "unity" not in [
        p.lower() for p in dst.resolve().parts
    ], "Never write into the original unity directory."
    assert sha(src) == PROTO, "Not the approved legacy prototype."
    j, b = read(src)
    refs = copy.deepcopy((j["accessors"], j["bufferViews"], j["buffers"]))
    assert len(j["nodes"]) == 8 and len(j["materials"]) == 6
    # Change names only; retain every index and node-local transform, node and material order, primitive target and float value.
    rn = lambda s: s.replace("upper_jaw", "jaw_left").replace("lower_jaw", "jaw_right")
    for n in j["nodes"]:
        n["name"] = rn(n["name"])
    for m in j["meshes"]:
        m["name"] = rn(m["name"])
    for m in j["materials"]:
        assert m["name"].endswith("_finish")
        m["name"] = rn(m["name"][:-7]) + "_surface"
        m["alphaMode"] = "OPAQUE"
        m["doubleSided"] = False
    j["asset"]["generator"] = "Clip applier / tool-spec metadata conversion 1"
    j["nodes"][0]["extras"] = {
        "units": "m",
        "coordinateSystem": "RH; +Z distal, +Y up, +X transverse",
        "restPose": "open and loaded; closure=0",
        "frames": "companion/clip_applier_frames.json",
    }
    for n in j["nodes"]:
        if "jaw_" in n["name"]:
            s = 1 if n["name"].endswith("_left") else -1
            n["extras"] = {
                "jointType": "revolute",
                "axisLocal": [1, 0, 0],
                "restAngleDeg": 0,
                "command": "absolute from authored open rest",
                "signedClosureTravelDeg": s * 7.5,
            }
        if n["name"] == "clip_applier_clip_mount":
            n["extras"] = {
                "role": "detachable clip load/release socket",
                "defaultLoaded": True,
            }
    assert refs == (j["accessors"], j["bufferViews"], j["buffers"])
    write(dst, j, b)
    n, bb = read(dst)
    assert bb == b
    print(
        "final",
        sha(dst),
        "BIN",
        hashlib.sha256(bb).hexdigest(),
        "bytes",
        dst.stat().st_size,
    )


if __name__ == "__main__":
    a = argparse.ArgumentParser(description=__doc__)
    a.add_argument("prototype", type=Path)
    a.add_argument("--out", type=Path, default=DEFAULT)
    o = a.parse_args()
    convert(o.prototype, o.out)
