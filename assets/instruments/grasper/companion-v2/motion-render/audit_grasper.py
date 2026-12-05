#!/usr/bin/env python3
"""Independent decoder/audit for the fixed grasper pair (Python 3 + NumPy).
Does not import the baker, trimesh, any prior v2 audit, or CAD metadata.
Data model is the subset actually present in the locked input (one embedded
buffer, rigid unskinned triangle instances, non-sparse packed/strided accessors).
Every unexpected layout is rejected rather than implicitly welded or recentered.
"""

import argparse
import copy
import csv
import hashlib
import json
import math
from pathlib import Path
import platform
import struct
import zipfile
import numpy as np

FROZEN = "742323c70b0350ac61045e561854599f7ca0724a432688e70e6b00025bbc195e"
JAWS = ("grasper_jaw_left", "grasper_jaw_right")
PRIMS = ("grasper_shaft", "grasper_hinge", *JAWS, "grasper_handle")
CORNERS_EXPECTED = 27024


def chk(ok, message):
    if not ok:
        raise ValueError(message)


def sha(b):
    return hashlib.sha256(b).hexdigest()


def save(path, data):
    path.write_text(json.dumps(data, indent=2, allow_nan=False) + "\n")


def maxnorm(a):
    return float(np.max(np.linalg.norm(a, axis=-1)))


def rotation(q):
    x, y, z, w = np.array(q, dtype=np.float64) / np.linalg.norm(q)
    return np.array(
        [
            [1 - 2 * (y * y + z * z), 2 * (x * y - z * w), 2 * (x * z + y * w)],
            [2 * (x * y + z * w), 1 - 2 * (x * x + z * z), 2 * (y * z - x * w)],
            [2 * (x * z - y * w), 2 * (y * z + x * w), 1 - 2 * (x * x + y * y)],
        ]
    )


def local(node, override=None):
    if "matrix" in node:
        chk(
            override is None and not set(node) & {"rotation", "translation", "scale"},
            "matrix on animated node or mixed transforms",
        )
        return np.array(node["matrix"], float).reshape(4, 4, order="F")
    m = np.eye(4)
    m[:3, :3] = rotation(
        override if override is not None else node.get("rotation", [0, 0, 0, 1])
    ) @ np.diag(node.get("scale", [1, 1, 1]))
    m[:3, 3] = node.get("translation", [0, 0, 0])
    return m


class Asset:
    def __init__(self, path):
        self.bytes = path.read_bytes()
        magic, version, total = struct.unpack_from("<4sII", self.bytes)
        chk((magic, version, total) == (b"glTF", 2, len(self.bytes)), "bad header")
        blocks = []
        at = 12
        while at < total:
            size, tag = struct.unpack_from("<I4s", self.bytes, at)
            at += 8
            chk(size % 4 == 0 and at + size <= total, "corrupt chunk")
            blocks.append((tag, self.bytes[at : at + size]))
            at += size
        chk([k for k, _ in blocks] == [b"JSON", b"BIN\0"], "wrong GLB chunks")
        self.j = json.loads(blocks[0][1])
        self.bin = blocks[1][1]
        d = self.j
        chk(
            d["buffers"] == [{"byteLength": len(self.bin)}],
            "buffer length or external dependency",
        )
        chk(
            not d.get("skins") and not any("skin" in n for n in d["nodes"]),
            "skin not supported for rigid test",
        )
        self.names = [n["name"] for n in d["nodes"]]
        chk(len(set(self.names)) == len(self.names), "duplicate names")
        self.parents = {}
        self.order = []
        seen = set()

        def visit(i, parent):
            chk(i not in seen, "duplicate graph parent/cycle")
            seen.add(i)
            self.parents[i] = parent
            self.order.append(i)
            for kid in d["nodes"][i].get("children", []):
                visit(kid, i)

        roots = d["scenes"][d.get("scene", 0)]["nodes"]
        chk(len(roots) == 1, "expected one instrument root")
        self.root = roots[0]
        visit(self.root, None)
        chk(
            len(seen) == len(self.names) and self.names[self.root] == "grasper_root",
            "default scene not instrument",
        )
        self.instances = []
        for i in self.order:
            n = d["nodes"][i]
            if "mesh" not in n:
                continue
            mesh = d["meshes"][n["mesh"]]
            for k, p in enumerate(mesh["primitives"]):
                chk(
                    p.get("mode", 4) == 4
                    and set(p["attributes"]) == {"POSITION", "NORMAL"}
                    and not p.get("targets"),
                    "expected rigid indexed triangles",
                )
                v = self.acc(p["attributes"]["POSITION"]).astype(np.float64)
                normals = self.acc(p["attributes"]["NORMAL"]).astype(np.float64)
                ix = self.acc(p["indices"]).reshape(-1).astype(np.int64)
                chk(
                    len(ix) % 3 == 0
                    and ix.min() >= 0
                    and ix.max() < len(v)
                    and len(normals) == len(v),
                    "invalid topology",
                )
                self.instances.append(
                    dict(
                        name=n["name"],
                        node=i,
                        mesh=n["mesh"],
                        primitive=k,
                        p=p,
                        v=v,
                        normals=normals,
                        ix=ix,
                    )
                )

    def acc(self, i):
        a = self.j["accessors"][i]
        view = self.j["bufferViews"][a["bufferView"]]
        chk(
            view["buffer"] == 0 and not a.get("sparse") and not a.get("normalized"),
            "unexpected accessor encoding",
        )
        dt = np.dtype({5125: "<u4", 5126: "<f4"}[a["componentType"]])
        w = {"SCALAR": 1, "VEC3": 3, "VEC4": 4}[a["type"]]
        stride = view.get("byteStride", dt.itemsize * w)
        localoff = a.get("byteOffset", 0)
        start = localoff + view.get("byteOffset", 0)
        chk(
            stride >= dt.itemsize * w
            and localoff + (a["count"] - 1) * stride + w * dt.itemsize
            <= view["byteLength"],
            "accessor exceeds buffer view",
        )
        return np.ndarray(
            (a["count"], w),
            dtype=dt,
            buffer=self.bin,
            offset=start,
            strides=(stride, dt.itemsize),
        )

    def matrices(self, overrides=None):
        overrides = overrides or {}
        w = {}
        for i in self.order:
            p = self.parents[i]
            w[i] = (np.eye(4) if p is None else w[p]) @ local(
                self.j["nodes"][i], overrides.get(i)
            )
        inv = np.linalg.inv(w[self.root])
        return {i: inv @ mat for i, mat in w.items()}

    def sample(self, t):
        clip = self.j["animations"][0]
        overrides = {}
        for ch in clip["channels"]:
            sm = clip["samplers"][ch["sampler"]]
            tm = self.acc(sm["input"]).astype(float)[:, 0]
            quat = self.acc(sm["output"]).astype(float)
            chk(
                ch["target"]["path"] == "rotation"
                and sm.get("interpolation", "LINEAR") == "LINEAR",
                "non-rotation channel or interpolation",
            )
            k = int(np.searchsorted(tm, t, side="right"))
            k = min(max(k, 1), len(tm) - 1)
            u = float(np.clip((t - tm[k - 1]) / (tm[k] - tm[k - 1]), 0, 1))
            q0, q1 = quat[k - 1 : k + 1]
            q0 = q0 / np.linalg.norm(q0)
            q1 = q1 / np.linalg.norm(q1)
            d = float(q0 @ q1)
            if d < 0:
                q1 = -q1
                d = -d
            if 1 - d < 1e-12:
                q = q0 + u * (q1 - q0)
            else:
                a = math.acos(min(1, d))
                q = (math.sin((1 - u) * a) * q0 + math.sin(u * a) * q1) / math.sin(a)
            overrides[ch["target"]["node"]] = q / np.linalg.norm(q)
        return overrides


def posed(item, mat):
    p = item["v"] @ mat[:3, :3].T + mat[:3, 3]
    # Uploaded vertex normals: transform by the inverse transpose and unit-normalize.
    # Raw unnormalized source components are also compared byte-for-byte separately.
    n = item["normals"] @ np.linalg.inv(mat[:3, :3])
    n /= np.linalg.norm(n, axis=1)[:, None]
    return p, n


def feret(xyz):
    # Exact projected max point-to-point span for this vertex set. Only hull vertices
    # can form the diameter; Andrew hull, then all unordered hull pairs, no resampling.
    pts = sorted(set(map(tuple, xyz[:, :2].tolist())))

    def half(s):
        h = []
        for p in s:
            while (
                len(h) > 1
                and (h[-1][0] - h[-2][0]) * (p[1] - h[-2][1])
                - (h[-1][1] - h[-2][1]) * (p[0] - h[-2][0])
                <= 0
            ):
                h.pop()
            h.append(p)
        return h

    h = np.array(half(pts)[:-1] + half(reversed(pts))[:-1])
    ds = np.linalg.norm(h[:, None, :] - h[None, :, :], axis=2)
    a, b = np.unravel_index(int(np.argmax(ds)), ds.shape)
    return {
        "projected_max_span_mm": float(ds[a, b]),
        "endpoint_xy_mm": [h[a].tolist(), h[b].tolist()],
    }


def radial(v):
    r = np.hypot(v[:, 0], v[:, 1])
    k = int(np.argmax(r))
    mask = r > 2.5
    real = r > 2.500001
    return {
        "referenced_position_entries": len(v),
        "aabb_min_mm": v.min(0).tolist(),
        "aabb_max_mm": v.max(0).tolist(),
        "z_span_mm": float(np.ptp(v[:, 2])),
        "min_vertex_radius_mm": float(r.min()),
        "max_vertex_radius_mm": float(r[k]),
        "fixed_axis_min_ID_mm": float(2 * r[k]),
        "peak_xyz_mm": v[k].tolist(),
        "peak_projected_angle_deg": math.degrees(math.atan2(v[k, 1], v[k, 0])),
        "vertex_entries_r_gt_2p5mm_strict": int(mask.sum()),
        "z_levels_of_strict_outside_vertices_mm": np.unique(v[mask, 2]).tolist(),
        "vertex_entries_r_gt_2p500001mm": int(real.sum()),
        "min_radial_clearance_to_ID5_mm": float(2.5 - r[k]),
        **feret(v),
    }


def outside_axial_edges(xyz_mm, indices):
    """Indexed longitudinal edges entirely beyond a literal R2.5 mm bore."""
    f = indices.reshape(-1, 3)
    edges = np.unique(
        np.sort(np.concatenate([f[:, [0, 1]], f[:, [1, 2]], f[:, [2, 0]]]), axis=1),
        axis=0,
    )
    a, b = xyz_mm[edges].transpose(1, 0, 2)
    r = np.hypot(a[:, 0], a[:, 1])
    z = np.column_stack([a[:, 2], b[:, 2]])
    mask = (r > 2.5) & np.all(a[:, :2] == b[:, :2], axis=1) & (z[:, 0] != z[:, 1])
    return {
        "count": int(mask.sum()),
        "z_intervals_mm": np.unique(np.sort(z[mask], axis=1), axis=0).tolist(),
        "max_radius_mm": float(r[mask].max()) if mask.any() else None,
    }


def mesh_topology(v, ix):
    faces = ix.reshape(-1, 3)
    a, b, c = v[faces].transpose(1, 0, 2)
    areas = np.linalg.norm(np.cross(b - a, c - a), axis=1) * 0.5
    directed = np.concatenate([faces[:, [0, 1]], faces[:, [1, 2]], faces[:, [2, 0]]])
    undirected = np.sort(directed, axis=1)
    _, inv, counts = np.unique(
        undirected, axis=0, return_inverse=True, return_counts=True
    )
    signs = np.where(directed[:, 0] < directed[:, 1], 1, -1)
    return {
        "min_triangle_area_m2": float(areas.min()),
        "zero_area_triangles": int(np.count_nonzero(areas == 0)),
        "boundary_edges": int((counts == 1).sum()),
        "edges_with_more_than_two_faces": int((counts > 2).sum()),
        "opposite_winding_on_all_edges": bool(
            np.all(np.bincount(inv, weights=signs) == 0)
        ),
    }


def main():
    ap = argparse.ArgumentParser(description=__doc__)
    ap.add_argument("frozen", type=Path)
    ap.add_argument("animated", type=Path)
    ap.add_argument("output_dir", type=Path)
    ap.add_argument(
        "--archive",
        type=Path,
        help="Optional original desktop handoff ZIP to verify directly",
    )
    ap.add_argument(
        "--cross-dir",
        type=Path,
        help="Temporary raw float64 reference positions/normals for the Three.js cross-check",
    )
    args = ap.parse_args()
    A, B = Asset(args.frozen), Asset(args.animated)
    chk(sha(A.bytes) == FROZEN, "wrong frozen bytes")
    a, b = A.j, B.j
    args.output_dir.mkdir(parents=True, exist_ok=True)
    report = {
        "format": "grasper_motion_audit_1",
        "runtime": {"python": platform.python_version(), "numpy": np.__version__},
        "hashes": {
            "frozen_glb": sha(A.bytes),
            "animated_glb": sha(B.bytes),
            "frozen_bin": sha(A.bin),
            "animated_bin": sha(B.bin),
            "animated_original_prefix": sha(B.bin[: len(A.bin)]),
            "new_animation_payload": sha(B.bin[len(A.bin) :]),
        },
        "bytes": {
            "frozen_glb": len(A.bytes),
            "animated_glb": len(B.bytes),
            "frozen_bin": len(A.bin),
            "animated_bin": len(B.bin),
            "new_animation_payload": len(B.bin) - len(A.bin),
        },
    }
    if args.archive:
        member = "assets/instruments/grasper/grasper_closed.glb"
        with zipfile.ZipFile(args.archive) as z:
            archive_bytes = z.read(member)
        chk(archive_bytes == A.bytes, "original archive mismatch")
        report["archive_provenance"] = {
            "zip_name": args.archive.name,
            "member": member,
            "member_sha256": sha(archive_bytes),
            "identical_to_frozen": True,
        }
    chk(B.bin.startswith(A.bin), "original BIN prefix changed")
    chk(not a.get("animations") and len(b["animations"]) == 1, "clip count")
    targets = [A.names.index(k) for k in JAWS]
    channels = b["animations"][0]["channels"]
    chk(
        [c["target"] for c in channels]
        == [{"node": i, "path": "rotation"} for i in targets],
        "target set changed",
    )
    chk(len(b["animations"][0]["samplers"]) == 2, "wrong sampler count")
    chk(b["animations"][0]["name"] == "grasper_open_close", "clip name")
    # Reverse ONLY the explicitly permitted additive changes, then compare the entire
    # serialized JSON tree (objects, numeric values, array membership/order, references).
    stripped = copy.deepcopy(b)
    del stripped["animations"]
    na, nv = len(a["accessors"]), len(a["bufferViews"])
    chk(
        len(b["accessors"]) == na + 3 and len(b["bufferViews"]) == nv + 3,
        "unexpected buffer/accessor additions",
    )
    stripped["accessors"] = stripped["accessors"][:na]
    stripped["bufferViews"] = stripped["bufferViews"][:nv]
    stripped["buffers"][0]["byteLength"] = len(A.bin)
    for i in targets:
        on, nn = a["nodes"][i], stripped["nodes"][i]
        chk(
            set(nn) - set(on) == {"translation"} and set(on) - set(nn) == {"matrix"},
            "unexpected changed rest TRS",
        )
        chk(
            nn["translation"] == on["matrix"][12:15]
            and np.array_equal(local(nn), local(on)),
            "rest matrix / translation changed",
        )
        del nn["translation"]
        nn["matrix"] = on["matrix"]
    chk(stripped == a, "frozen JSON changed beyond authorized patch")
    chk(A.names == B.names and A.parents == B.parents, "changed hierarchy")
    viewChecks = []
    for i, (ac, vw) in enumerate(zip(a["accessors"], a["bufferViews"])):
        chk(
            np.array_equal(A.acc(i), B.acc(i))
            and A.acc(i).tobytes() == B.acc(i).tobytes(),
            "decoded accessor changed",
        )
        off = vw.get("byteOffset", 0)
        end = off + vw["byteLength"]
        chk(A.bin[off:end] == B.bin[off:end], "changed bufferView")
        viewChecks.append(
            {
                "index": i,
                "buffer_view_bytes": end - off,
                "view_sha256": sha(A.bin[off:end]),
                "accessor_logical_sha256": sha(A.acc(i).tobytes()),
                "accessor_type": ac["type"],
                "accessor_count": ac["count"],
            }
        )
    report["preservation"] = {
        "original_binary_prefix_equal": True,
        "original_buffer_views_validated": viewChecks,
        "original_accessors_and_views_preserved_in_order": True,
        "original_json_equal_after_reversing_only_documented_changes": True,
        "materials_meshes_primitive_bindings_and_skin_tables_identical": True,
        "skin_count": len(a.get("skins", [])),
        "hierarchy": [
            {
                "index": i,
                "name": n,
                "parent": A.parents[i],
                "mesh": a["nodes"][i].get("mesh"),
            }
            for i, n in enumerate(A.names)
        ],
        "converted_matrices": [
            {
                "node": A.names[i],
                "original_matrix": a["nodes"][i]["matrix"],
                "exact_translation": b["nodes"][i]["translation"],
                "rest_recomposed_equal": True,
            }
            for i in targets
        ],
    }
    fixed = A.matrices()
    rest = B.matrices()
    chk(
        all(np.array_equal(fixed[i], rest[i]) for i in A.order),
        "static transform changed",
    )
    originals = []
    draws = []
    insertion = []
    component_sizes = {}
    for item in A.instances:
        nm = item["name"]
        idx = item["ix"]
        draw = idx.size
        ii = np.unique(idx)
        p, n = posed(item, fixed[item["node"]])
        originals.append((p, n))
        xyz_mm = p[ii] * 1000
        pr = item["p"]
        ma = a["materials"][pr["material"]]
        row = {k: item[k] for k in ("name", "node", "mesh", "primitive")}
        row.update(
            {
                "mesh_name": a["meshes"][item["mesh"]]["name"],
                "material_index": pr["material"],
                "material_name": ma["name"],
                "index_accessor": pr["indices"],
                "position_accessor": pr["attributes"]["POSITION"],
                "normal_accessor": pr["attributes"]["NORMAL"],
                "vertices_in_accessor": len(p),
                "referenced_vertex_entries": len(ii),
                "index_corners": len(idx),
                "triangles": draw // 3,
                **mesh_topology(item["v"], idx),
            }
        )
        draws.append(row)
        if nm != "grasper_handle":
            s = radial(xyz_mm)
            s["axial_edges_strictly_outside_ID5"] = outside_axial_edges(p * 1000, idx)
            k = int(np.argmax(np.hypot(xyz_mm[:, 0], xyz_mm[:, 1])))
            s["peak_position_accessor_index"] = int(ii[k])
            component_sizes[nm] = s
            insertion.append(xyz_mm)
    chk(
        tuple(x["name"] for x in A.instances) == PRIMS
        and sum(x["index_corners"] for x in draws) == CORNERS_EXPECTED,
        "unexpected primitive-instance inventory",
    )
    joined = np.vstack(insertion)
    total = radial(joined)
    sx = component_sizes["grasper_shaft"]
    report["closed_insertion"] = {
        "units": "mm; fixed bore axis X=Y=0 in grasper_root, +Z distal",
        "parts": component_sizes,
        "all_handle_excluded": total,
        "shaft_endpoint_z_levels_mm": np.unique(insertion[0][:, 2]).tolist(),
        "root_to_hinge_mm": float(fixed[A.names.index("hinge_center")][2, 3] * 1000),
        "closed_marker_reach_mm": float(
            fixed[A.names.index("tip_ref_closed")][2, 3] * 1000
        ),
        "ideal_radial_clearances_mm": {
            str(d): (d - total["fixed_axis_min_ID_mm"]) / 2 for d in [5.0, 5.1, 5.2]
        },
        "scope": "Static mesh triangles; vertex maxima bound the entire triangles by convexity. No tolerances, seal deformation, inflation, tilt or tracking error.",
    }
    report["render"] = {
        "scene_index": a["scene"],
        "mesh_definitions": len(a["meshes"]),
        "primitive_definitions": sum(len(m["primitives"]) for m in a["meshes"]),
        "drawn_mesh_instances": len({x["node"] for x in draws}),
        "primitive_instances": len(draws),
        "triangles_per_instance_at_all_poses": sum(x["triangles"] for x in draws),
        "per_primitive_instance": draws,
        "position_entries_per_instrument": sum(
            x["vertices_in_accessor"] for x in draws
        ),
        "index_corners_per_instrument": sum(x["index_corners"] for x in draws),
        "estimated_unbatched_submissions_per_applicable_pass": {
            "one_instrument": len(draws),
            "two_instances": 2 * len(draws),
        },
        "LOD_created": False,
        "texture_count": len(a.get("textures", [])),
        "materials": [
            {
                "index": i,
                "referring_meshes": [
                    x["mesh"] for x in draws if x["material_index"] == i
                ],
                **m,
                "effectiveAlphaMode": m.get("alphaMode", "OPAQUE"),
            }
            for i, m in enumerate(a["materials"])
        ],
    }
    samps = b["animations"][0]["samplers"]
    chk(
        len({s["input"] for s in samps}) == 1
        and len({s["output"] for s in samps}) == 2,
        "time stream / outputs",
    )
    t = B.acc(samps[0]["input"])[:, 0].astype(float)
    ql = B.acc(samps[0]["output"])
    qr = B.acc(samps[1]["output"])
    keys = np.arange(61) / 30
    chk(
        np.array_equal(t, np.array(keys, dtype="<f4").astype(float)),
        "time keys not 30 Hz",
    )
    chk(
        np.all(np.diff(t) > 0) and ql.shape == (61, 4) and qr.shape == ql.shape,
        "key sizes/order",
    )
    chk(
        np.array_equal(ql, ql[::-1]) and np.array_equal(qr, qr[::-1]),
        "return path not exactly symmetric",
    )
    chk(
        np.array_equal(ql[:, 0], -qr[:, 0])
        and np.array_equal(ql[:, 1:], qr[:, 1:])
        and np.all(ql[:, 1:3] == 0)
        and np.all(ql[:, 3] > 0),
        "not symmetric rotations about X",
    )
    chk(
        np.array_equal(ql[[0, -1]], [[0, 0, 0, 1], [0, 0, 0, 1]])
        and np.array_equal(qr[[0, -1]], [[0, 0, 0, 1], [0, 0, 0, 1]]),
        "not identity at both ends",
    )
    qlenerr = float(np.max(np.abs(np.linalg.norm(ql.astype(float), axis=1) - 1)))
    chk(qlenerr < 1e-7, "quat not unit")
    actual = np.rad2deg(2 * np.arctan2(ql[:, 0].astype(float), ql[:, 3].astype(float)))
    ideal_keys = 12.5 * (1 - np.cos(np.pi * keys))
    keyerr = float(np.max(np.abs(actual - ideal_keys)))
    chk(keyerr < 2e-6, "absolute key profile wrong")
    times = np.empty(121)
    times[::2] = t
    times[1::2] = (t[:-1] + t[1:]) / 2
    outfield = (
        "sample",
        "type",
        "time_s",
        "left_local_x_deg",
        "right_local_x_deg",
        "included_deg",
        "left_marker_y_mm",
        "right_marker_y_mm",
        "marker_z_mm",
        "marker_gap_mm",
        "max_pivot_drift_mm",
        "max_static_world_vertex_error_m",
        "max_jaw_expected_world_vertex_error_m",
        "max_expected_world_unit_normal_error",
        "max_vertex_displacement_vs_frozen_mm",
    )
    comp = []
    endproof = []
    refs = []
    data = None
    if args.cross_dir:
        args.cross_dir.mkdir(parents=True, exist_ok=True)
        data = (args.cross_dir / "reference.bin").open("wb")
    try:
        for h, sec in enumerate(times):
            over = B.sample(sec)
            mat = B.matrices(over)
            angles = [
                math.degrees(2 * math.atan2(over[i][0], over[i][3])) for i in targets
            ]
            expected = float(np.interp(sec, t, ideal_keys))
            fixederr = jawerr = nerr = delta = epos = enor = 0.0
            lref, rref = [
                mat[B.names.index(name)][:3, 3]
                for name in ("left_contact_ref", "right_contact_ref")
            ]
            pivot = max(
                float(np.linalg.norm(mat[i][:3, 3] - fixed[i][:3, 3])) for i in targets
            )
            chk(pivot == 0, "pivot drift")
            for k, item in enumerate(B.instances):
                i = item["node"]
                ix = item["ix"]
                n0 = item["name"]
                p, n = posed(item, mat[i])
                p0, nf = originals[k]
                drift = maxnorm(p[ix] - p0[ix])
                delta = max(delta, drift)
                if i in targets:
                    # Independent analytic solution: rigid axis angle from authored profile,
                    # rotate frozen root-space vertices around fixed local +X hinge.
                    a0 = math.radians(expected * (1 if i == targets[0] else -1))
                    c, s = math.cos(a0), math.sin(a0)
                    rx = np.array([[1, 0, 0], [0, c, -s], [0, s, c]])
                    pivot0 = fixed[i][:3, 3]
                    reference = (p0 - pivot0) @ rx.T + pivot0
                    normals = nf @ rx.T
                    jawerr = max(jawerr, maxnorm(reference[ix] - p[ix]))
                else:
                    normals = nf
                    fixederr = max(fixederr, drift)
                nerr = max(nerr, maxnorm(normals[ix] - n[ix]))
                if h in (0, len(times) - 1):
                    epos = max(epos, drift)
                    enor = max(enor, maxnorm(n[ix] - nf[ix]))
                    chk(
                        np.array_equal(p, p0)
                        and np.array_equal(n, nf)
                        and np.array_equal(p[ix], p0[ix])
                        and np.array_equal(n[ix], nf[ix]),
                        "closed vertex/normal mismatch",
                    )
                if data is not None:
                    np.column_stack([p, n]).astype("<f8").tofile(data)
            chk(
                fixederr == 0
                and jawerr < 2e-9
                and nerr < 1e-7
                and abs(angles[0] - expected) < 2e-6
                and abs(angles[0] + angles[1]) < 1e-12,
                "evaluated pose is not prescribed motion",
            )
            chk(
                abs(lref[1] + rref[1]) < 1e-14
                and abs(lref[2] - rref[2]) < 1e-14
                and lref[1] <= 0 <= rref[1],
                "asymmetric contact-marker travel",
            )
            gap = float(np.linalg.norm(lref - rref) * 1000)
            comp.append(
                dict(
                    zip(
                        outfield,
                        [
                            h,
                            "key" if h % 2 == 0 else "midpoint",
                            float(sec),
                            *angles,
                            angles[0] - angles[1],
                            lref[1] * 1000,
                            rref[1] * 1000,
                            lref[2] * 1000,
                            gap,
                            pivot * 1000,
                            fixederr,
                            jawerr,
                            nerr,
                            delta * 1000,
                        ],
                    )
                )
            )
            if h in (0, len(times) - 1):
                endproof.append(
                    {
                        "time_s": float(sec),
                        "vertex_entries_compared": sum(
                            len(i["v"]) for i in A.instances
                        ),
                        "indexed_drawn_corners_compared": CORNERS_EXPECTED,
                        "unit_normals_compared_at_corners": CORNERS_EXPECTED,
                        "max_position_difference_m": epos,
                        "max_unit_normal_difference": enor,
                    }
                )
            refs.append(
                {"time": float(sec), "left_deg": angles[0], "marker_gap_mm": gap}
            )
    finally:
        if data is not None:
            data.close()
    if args.cross_dir:
        save(
            args.cross_dir / "layout.json",
            {
                "samples": refs,
                "instances": [
                    {
                        "name": i["name"],
                        "node": i["node"],
                        "vertex_count": len(i["v"]),
                        "indices": i["ix"].tolist(),
                    }
                    for i in A.instances
                ],
                "graph": report["preservation"]["hierarchy"],
            },
        )
    with (args.output_dir / "decoded_poses.csv").open("w", newline="") as f:
        w = csv.DictWriter(f, outfield)
        w.writeheader()
        w.writerows(comp)
    report["animation"] = {
        "name": b["animations"][0]["name"],
        "fps": 30,
        "duration_s": 2,
        "time_accessor": samps[0]["input"],
        "output_accessors": [s["output"] for s in samps],
        "keys_per_channel": len(t),
        "input_times_max_abs_quantization_s": float(np.max(np.abs(keys - t))),
        "absolute_key_angle_max_error_deg": keyerr,
        "max_stored_quaternion_length_error": qlenerr,
        "decoded_keys": 61,
        "decoded_between_key_midpoints": 60,
        "endpoint_equality": endproof,
        "max_fixed_position_error_m": max(
            x["max_static_world_vertex_error_m"] for x in comp
        ),
        "max_analytic_jaw_vertex_error_m": max(
            x["max_jaw_expected_world_vertex_error_m"] for x in comp
        ),
        "max_analytic_unit_normal_error": max(
            x["max_expected_world_unit_normal_error"] for x in comp
        ),
        "max_pivot_drift_mm": max(x["max_pivot_drift_mm"] for x in comp),
        "full_open": comp[60],
    }
    save(args.output_dir / "audit.json", report)
    print(
        "PASS:",
        len(times),
        "sample times;",
        CORNERS_EXPECTED,
        "drawn corners per pose;",
        total["fixed_axis_min_ID_mm"],
        "mm minimum centered insertion ID; shaft",
        sx["z_span_mm"],
        "mm",
    )


if __name__ == "__main__":
    main()
