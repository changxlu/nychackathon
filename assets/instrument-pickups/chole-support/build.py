#!/usr/bin/env python3
"""Rebuild an isolated tool-only pickup from B's pinned visual constructors. Never write a stock catalog."""

import argparse, hashlib, json, math, zipfile
from pathlib import Path
from capture import HERE, LOCK, capture
from mesh import GLB, rnd, name

ROLES = {
    "scope": ("camera", "LaparoscopeCamera"),
    "liver_retractor": ("parked-support", "LiverFanRetractor"),
    "retrieval_bag": ("handheld", "RetrievalBag"),
    "suction_irrigator": ("handheld", "SuctionIrrigator"),
}
SHA = lambda b: hashlib.sha256(b).hexdigest()


def jbytes(x):
    return (json.dumps(x, indent=2, allow_nan=False) + "\n").encode()


def build(repo, out):
    if out.exists():
        raise ValueError("choose a new output ZIP; no overwrite")
    if (
        out.suffix.lower() != ".zip"
        or (repo / "assets/instruments").resolve() in out.resolve().parents
    ):
        raise ValueError("use an isolated output ZIP outside the stock catalog")
    data = capture(repo)
    files = {}
    for tool, (role, cls) in sorted(ROLES.items()):
        selected = data[tool]
        poses = list(selected)
        first = selected[poses[0]]
        reach = rnd([first["reach"]])[0]
        glb = GLB()
        for i, (tag, stage) in enumerate(selected.items()):
            glb.scene(tool, tag, stage, i == 0)
        model = glb.bytes()
        path = next(p for p in LOCK["sha256"] if p.endswith("/" + cls + ".cs"))
        url = LOCK["repository"] + "/blob/" + LOCK["commit"] + "/" + path
        spec = {
            "schema_version": 1,
            "tool_ids": [tool],
            "visual": tool + ".glb",
            "source": url,
            "tip_node": tool + "_tip",
            "distal_axis": [0, 0, 1],
            "jaws": [],
            "tint_nodes": [],
        }
        frames = {
            "schema_version": 1,
            "tool_id": tool,
            "visual_sha256": SHA(model),
            "source": url,
            "source_sha256": LOCK["sha256"][path],
            "role": role,
            "frames_space": "glTF root space, right handed, metres; +Y up, +Z distal; quaternions XYZW",
            "root": {
                "node": tool + "_root",
                "position_m": [0, 0, 0],
                "rotation_xyzw": [0, 0, 0, 1],
                "scale": [1, 1, 1],
                "datum": "proximal end of stock base shaft; no fabricated handle",
            },
            "tip": {
                "node": spec["tip_node"],
                "position_m": [0, 0, reach],
                "rotation_xyzw": [0, 0, 0, 1],
            },
            "hinge": None,
            "controller_grip": None,
            "patient_port_or_world_mount": None,
            "scene_poses": poses,
            "default_pose": poses[0],
        }
        if tool == "liver_retractor":
            ps = [
                p
                for p in selected["fanned"]["root"]["children"]
                if p["name"].startswith("BladePivot_")
            ]
            rows = []
            for p in ps:
                q = p["q"]
                u = round(-math.degrees(2 * math.atan2(q[1], q[3])), 4)
                node = tool + "_" + name(p["name"])
                pos = rnd([-p["t"][0], p["t"][1], p["t"][2] + first["reach"]])
                rows.append(dict(node=node, pivot_m=pos, axis=[0, 1, 0], open_deg=u))
                if abs(u) > 0.01:
                    spec["jaws"].append(
                        dict(node=node, axis=[0, 1, 0], closed_deg=0, open_deg=u)
                    )
            frames["hinge"] = {
                "position_m": rows[2]["pivot_m"],
                "axis": [0, 1, 0],
                "leaf_pivots": rows,
            }
            frames["mount_note"] = (
                "Passive fan held in position for exposure; not a current hand slot. No parking arm, parked world pose or lift/contact model supplied."
            )
        elif tool == "scope":
            opt = next(n for n in glb.g["nodes"] if n["name"] == "scope_optical_axis")
            x, y, z, w = opt["rotation"]
            frames["optical_frame"] = {
                "node": opt["name"],
                "position_m": [0, 0, reach],
                "rotation_xyzw": opt["rotation"],
                "view_direction": rnd(
                    [2 * (w * y + x * z), 2 * (y * z - w * x), 1 - 2 * (x * x + y * y)]
                ),
            }
            frames["mount_note"] = (
                "Camera instrument model, not a glTF camera. Separate camera/roll and host belong to B; no camera controls or hand slot."
            )
        elif tool == "retrieval_bag":
            frames["deployed_mouth"] = {
                "center_m": rnd(
                    [
                        0,
                        0,
                        first["reach"]
                        + next(
                            child
                            for group in selected["open"]["root"]["children"]
                            if group["name"] == "Deployed"
                            for child in group["children"]
                            if child["name"] == "RingRoot"
                        )["t"][2],
                    ]
                ),
                "normal": [0, 1, 0],
                "bag_direction": [0, -1, 0],
            }
            frames["mount_note"] = (
                "Hand-held introducer, no assigned side. The stock loader requests the stowed (main) scene only; open and cinched are separate reference scenes, not jaw rotations."
            )
        else:
            frames["mount_note"] = (
                "Hand-held rigid probe, no assigned side. Sump/lumen are stock visual discs, not open channels. No flow effect, valve handle or contact added."
            )
        base = role + "/" + tool + "/"
        files[base + tool + ".glb"] = model
        files[base + "frames.json"] = jbytes(frames)
        files[base + "tool.json"] = jbytes(spec)
    with zipfile.ZipFile(out, "x") as z:
        for p, b in sorted(files.items()):
            i = zipfile.ZipInfo(p, (2026, 1, 1, 0, 0, 0))
            i.create_system = 3
            i.external_attr = 0o100644 << 16
            i.compress_type = zipfile.ZIP_DEFLATED
            z.writestr(i, b)
    return {p: SHA(b) for p, b in sorted(files.items())}


if __name__ == "__main__":
    ap = argparse.ArgumentParser(description=__doc__)
    ap.add_argument("new_zip", type=Path)
    a = ap.parse_args()
    print(json.dumps(build(HERE.parents[2], a.new_zip), indent=2))
