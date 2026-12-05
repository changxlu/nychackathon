#!/usr/bin/env python3
"""Clip checkpoint: derive/rebuild proxy + contact sidecars from the final visual; verify serialized data.
Python 3.10+, numpy, scipy, trimesh, manifold3d. Run --help. No Unity/STEP/source checkout required.
Geometry computations below are in mm, consistently converted to metres in serialized glTF/JSON.
"""

from pathlib import Path
from collections import Counter
from itertools import product, combinations
from hashlib import sha256
import argparse, csv, io, json, math, struct
import numpy as np
from scipy.spatial import ConvexHull
import trimesh
import manifold3d as md

P = "clip_applier_"
root = P + "root"
shaft = P + "shaft"
handle = P + "handle"
hinge = P + "hinge"
L = P + "jaw_left"
R = P + "jaw_right"
clip = P + "clip"
mount = P + "clip_mount"
Sides = [(L, 1, "left"), (R, -1, "right")]
I = [0.0, 0.0, 0.0, 1.0]
ZERO = [0.0, 0.0, 0.0]
ONE = [1.0, 1.0, 1.0]
bed = lambda z: 0.18 * z + 0.16
ident = lambda t=ZERO: {"translation_m": list(t), "rotation_xyzw": I, "scale": ONE}


def tid(side):
    return "ca.seat." + side + ".v1"


def aid(side):
    return "ca.clip_arm." + side + ".v1"


def dig(path):
    return sha256(Path(path).read_bytes()).hexdigest()


def js(o):
    return (json.dumps(o, indent=2, allow_nan=False) + "\n").encode()


def arr(x):
    return np.asarray(x, dtype=float)


def tolist(x, n=12):
    return np.round(arr(x), n).tolist()


def normal(tri):
    n = np.cross(tri[..., 1, :] - tri[..., 0, :], tri[..., 2, :] - tri[..., 0, :])
    return n / np.linalg.norm(n, axis=-1, keepdims=True)


def rotate(v, d):
    r = math.radians(d)
    co, si = math.cos(r), math.sin(r)
    return arr(v) @ np.array([[1, 0, 0], [0, co, si], [0, -si, co]])


def solid(v, f):
    u, ii = np.unique(np.ascontiguousarray(v, dtype=float), axis=0, return_inverse=True)
    m = md.Manifold(md.Mesh64(u, np.ascontiguousarray(ii[f], dtype=np.uint64)))
    assert m.status() == md.Error.NoError and m.volume() > 0, m.status()
    return m


def intersect(a, b):
    return max(0.0, (a ^ b).volume())


class Glb:
    def __init__(self, path):
        data = Path(path).read_bytes()
        magic, ver, size, jl, tag = struct.unpack_from("<4sIII4s", data)
        assert (magic, ver, size, tag) == (b"glTF", 2, len(data), b"JSON")
        self.g = json.loads(data[20 : 20 + jl])
        bl, tag = struct.unpack_from("<I4s", data, 20 + jl)
        assert tag == b"BIN\0" and 28 + jl + bl == len(data)
        self.bin = data[28 + jl :]
        self.path = Path(path)
        self.nodes = {n["name"]: n for n in self.g["nodes"]}
        self.parents = {
            self.g["nodes"][i]["name"]: p["name"]
            for p in self.g["nodes"]
            for i in p.get("children", [])
        }

    def acc(self, i):
        a = self.g["accessors"][i]
        v = self.g["bufferViews"][a["bufferView"]]
        d = np.dtype(
            {5126: "<f4", 5123: "<u2", 5125: "<u4", 5121: "u1"}[a["componentType"]]
        )
        dim = {"VEC3": 3, "SCALAR": 1}[a["type"]]
        offset = v.get("byteOffset", 0) + a.get("byteOffset", 0)
        return np.ndarray(
            (a["count"], dim),
            d,
            self.bin,
            offset,
            strides=(v.get("byteStride", d.itemsize * dim), d.itemsize),
        ).copy()

    def geo(self, name):
        mesh = self.g["meshes"][self.nodes[name]["mesh"]]
        p = mesh["primitives"]
        assert len(p) == 1 and p[0].get("mode", 4) == 4
        p = p[0]
        v = self.acc(p["attributes"]["POSITION"]).astype(float) * 1000
        f = self.acc(p["indices"]).reshape(-1, 3)
        return v, f

    def rest(self, name):
        p = self.nodes[name]
        assert (
            "matrix" not in p
            and p.get("rotation", I) == I
            and p.get("scale", ONE) == ONE
        )
        return arr(p.get("translation", ZERO)) * 1000

    def worldrest(self, name):
        return self.rest(name) + (
            self.worldrest(self.parents[name]) if name in self.parents else 0
        )

    def delta(self):
        m = self.g["meshes"][self.nodes[clip]["mesh"]]
        assert m["extras"]["targetNames"] == ["Formed"] and m["weights"] == [0.0]
        return (
            self.acc(m["primitives"][0]["targets"][0]["POSITION"]).astype(float) * 1000
        )


def outline(v, f, ids):
    """Trace the boundary of a contiguous indexed face, welding duplicate shading vertices by POSITION only."""
    cells = [[tuple(x) for x in t] for t in v[f[ids]]]
    edges = [(a, b) for t in cells for a, b in zip(t, t[1:] + t[:1])]
    counts = Counter(tuple(sorted(e)) for e in edges)
    loop = {a: b for a, b in edges if counts[tuple(sorted((a, b)))] == 1}
    cur = min(loop)
    first = cur
    p = []
    while True:
        p.append(cur)
        cur = loop.pop(cur)
        if cur == first:
            break
    assert not loop  # no holes or disconnected/cancelled edges
    return arr(p)


def select(v, f, s, arm=False):
    tr = v[f]
    z = tr[:, :, 2] + (6.65 if arm else 0)
    r = np.max(abs(tr[:, :, 1] * s - bed(z)), axis=1)
    norm = arr([0, -s, 0.18])
    norm /= np.linalg.norm(norm)
    norm *= -1 if arm else 1
    idx = np.where((r < 0.000015) & (normal(tr) @ norm > 0.999999))[0]
    assert len(idx) == (2 if arm else 4)
    return idx


def contact(vis):
    regs = []
    arms = []
    walls = []
    for j, s, side in Sides:
        for wantarm in (False, True):
            parent = clip if wantarm else j
            v, f = vis.geo(parent)
            idx = select(v, f, s, wantarm)
            poly = outline(v, f, idx)
            n = normal(v[f[idx]]).mean(0)
            n /= np.linalg.norm(n)
            tr0 = vis.worldrest(parent)
            area = sum(
                np.linalg.norm(np.cross(t[1] - t[0], t[2] - t[0])) / 2
                for t in v[f[idx]]
            )
            assert len(poly) == (4 if wantarm else 6)
            ent = {
                "id": aid(side) if wantarm else tid(side),
                "kind": (
                    "paired_visual_outer_arm" if wantarm else "finite_visual_bed_label"
                ),
                "creates_collider": False,
                "visual_parent": parent,
                "visual_mesh": vis.g["meshes"][vis.nodes[parent]["mesh"]]["name"],
                "primitive_index": 0,
                "triangle_ordinals_0_based": idx.tolist(),
                "outward_winding": "CCW from outside; geometric rather than smooth shading normals",
                "parent_local_polygon_rest_m": tolist(poly / 1000),
                "root_rest_polygon_m": tolist((poly + tr0) / 1000),
                "parent_to_root_rest": ident(tolist(tr0 / 1000)),
                "normal_parent_local_rest": tolist(n),
                "normal_root_rest": tolist(n),
                "triangle_geometric_normals_parent_rest": tolist(normal(v[f[idx]])),
                "area_rest_m2": round(area * 1e-6, 13),
                "paired_region_id": tid(side) if wantarm else aid(side),
            }
            if wantarm:
                dv = vis.delta()
                loc = [np.where(np.all(v == q, axis=1))[0][0] for q in poly]
                ent.update(
                    {
                        "polygon_vertex_source_indices": loc and list(map(int, loc)),
                        "parent_local_polygon_formed_m": tolist(
                            (poly + dv[loc]) / 1000
                        ),
                        "normal_rule": "Recalculate from current morphed triangle positions. Parent is clip (zero local pose beneath clip_mount while loaded).",
                        "morph": "Formed",
                    }
                )
                arms.append(ent)
            else:
                ent.update(
                    {
                        "source_cad_jaw": "upper_jaw" if s == 1 else "lower_jaw",
                        "nominal_parent_plane": {
                            "normal_coefficients_xyz": [0, s, -0.18],
                            "rhs_m": 0.00016,
                        },
                        "joint_axis_parent_local": [1, 0, 0],
                        "signed_absolute_limits_deg": (
                            [0.0, 7.5] if s == 1 else [-7.5, 0.0]
                        ),
                        "rest_angle_deg": 0.0,
                        "closure_degrees_per_unit": 7.5 * s,
                        "root_rest_is_not_live": "New hit: transform world point and world geometric normal into the current moving visual-parent frame, not the rest frame.",
                    }
                )
                regs.append(ent)
        v, f = vis.geo(j)
        tr = v[f]
        nn = normal(tr)
        for k in (-1, 1):
            ids = np.where(
                (np.max(abs(tr[:, :, 0] - k * 0.49), axis=1) < 0.00001)
                & (abs(nn[:, 0] + k) < 0.00001)
            )[0]
            assert len(ids) == 4
            walls.append(
                {
                    "id": f'ca.inactive_wall.{side}.x_{"neg" if k<0 else "pos"}.v1',
                    "visual_parent": j,
                    "primitive_index": 0,
                    "triangle_ordinals_0_based": ids.tolist(),
                    "plane_x_parent_m": k * 0.00049,
                    "normal_toward_channel_parent": [int(-k), 0, 0],
                    "creates_collider": False,
                    "seat_eligible": False,
                }
            )
    witnesses = []
    cv, cf = vis.geo(clip)
    dv = vis.delta()
    for (j, s, side), se, ar in zip(Sides, regs, arms):
        jv, jf = vis.geo(j)
        tids = se["triangle_ordinals_0_based"]
        tri = jv[jf[tids]]
        aid0 = ar["triangle_ordinals_0_based"][0]
        bc = np.ones(3) / 3
        for c in (0.0, 1.0):
            at = (cv + c * dv)[cf[aid0]]
            cp = bc @ at
            rt = cp + vis.worldrest(clip)
            q = rotate(rt - vis.worldrest(j), -s * 7.5 * c)
            outer = rotate(normal(at), -s * 7.5 * c)
            found = []
            for idx, t in zip(tids, tri):
                n = normal(t)
                d = (q - t[0]) @ n
                proj = q - n * d
                if not in_tri(proj, t):
                    continue
                e1, e2 = t[1] - t[0], t[2] - t[0]
                uv = np.linalg.lstsq(
                    np.column_stack([e1, e2]), proj - t[0], rcond=None
                )[0]
                bs = arr([1 - uv.sum(), *uv])
                pointroot = rotate(proj, s * 7.5 * c) + vis.worldrest(j)
                assert (
                    abs(d) < 0.002
                    and outer @ n < -0.999
                    and np.max(abs(bs @ t - proj)) < 1e-8
                )
                assert eligible(q, outer, se["id"], ar["id"], se, tri)
                found.append(
                    {
                        "closure": c,
                        "load_state": "loaded",
                        "Formed_weight": c,
                        "paired_arm_id": ar["id"],
                        "seat_id": se["id"],
                        "arm_triangle_0_based": aid0,
                        "arm_triangle_barycentric": tolist(bc),
                        "arm_point_in_morphed_clip_local_m": tolist(cp / 1000),
                        "arm_point_root_current_m": tolist(rt / 1000),
                        "seat_triangle_0_based": idx,
                        "seat_triangle_barycentric": tolist(bs),
                        "seat_point_in_jaw_local_m": tolist(proj / 1000),
                        "seat_point_root_current_m": tolist(pointroot / 1000),
                        "seat_to_arm_signed_gap_m": float(d / 1000),
                        "opposing_normal_dot": float(outer @ n),
                        "authorizes_deployment_by_itself": False,
                    }
                )
            assert len(found) == 1
            witnesses += found
    return {
        "schema_version": "1.0",
        "visual_file": "../clip_applier.glb",
        "visual_sha256": dig(vis.path),
        "units": "m unless an explicit suffix says otherwise; glTF right-handed, +Z distal +Y up +X transverse",
        "root_node": root,
        "region_id_policy": "IDs are immutable semantic keys; indices refer only to the visual hash above. Never use display names, repeated instance names or reindexed engine triangles as persistent contact IDs.",
        "seat_regions": regs,
        "paired_clip_arm_regions": arms,
        "inactive_channel_walls": walls,
        "example_paired_witnesses": witnesses,
        "deployment_permission_all_of": [
            "loaded_and_owned_clip",
            "symmetric_terminal_closure_and_Formed_one",
            "left_matching_finite_pair",
            "right_matching_finite_pair",
            "current_external_allowlisted_tissue_hit",
            "deliberate_placement_request",
            "not_already_dispensed",
        ],
        "classifications": {
            "unlisted_jaw_triangles": "inactive: lips including inward-facing walls and coplanar-looking ledges, tang/bore, distal bevel, sidewalls, back and outer jaw",
            "shaft_housing_fork_handle_hinge": "inactive for seat, clip target, tissue approval and deployment",
            "proxy_meshes": "solid approximations for gross external collisions only; no proxy is an active seat, clip-arm contact a tissue target, or a deployment permit",
            "external_tissue_target": {
                "id": "ca.target.external_allowed_tissue.v1",
                "creates_collider": False,
                "present_in_instrument": False,
                "default_allow_list": [],
                "source": "Integration-owned allow-listed external anatomy target and valid target hit; do not synthesize a patient or a tool trigger as tissue.",
            },
        },
        "pair_evaluation": {
            "point_rule": "Clip outer face and matching moving seat only. Project an arm surface point onto the CURRENT seat along its unit geometric normal. Require inside an actual listed triangle (or the concave six-corner polygon); do not use the bounding rectangle/whole jaw.",
            "signed_gap": "dot(arm_point - seat_point, seat_outward_unit_normal). Positive = air; negative = penetration.",
            "offline_max_abs_gap_m": 0.000002,
            "offline_opposing_geometric_normals_max_dot": -0.999,
            "role": "Offline geometric witnesses only; thresholds are not engine contact offsets, physical-force parameters, or clinical limits.",
        },
        "state_gates": {
            "loaded_open": "Both labelled arms may be seated; never deploy just because jaws/arm touch.",
            "loaded_moving": "Normalized mirrored motion only, Formed weight = closure; cosmetic morph, no clip vs self-tool solid collision or pressure/force estimate. Never deploy on sweep contact.",
            "loaded_fully_commanded": "One-shot deployment may be requested only when both finite matching arm/seat witnesses, a current permitted external anatomy hit and a deliberate user action agree, with tool ownership and loaded state still valid. No automatic deployment on pose or geometry alone.",
            "empty_or_deployed": "All clip-seat deployment semantics disabled. Leave deployed clip at its independent anatomy attachment; asymmetric empty jaws may move within individual limits.",
        },
    }


def hull(points):
    v = np.unique(arr(points), axis=0)
    h = ConvexHull(v)
    f = []
    for t, e in zip(h.simplices, h.equations):
        a, b, c = map(int, t)
        n = np.cross(v[b] - v[a], v[c] - v[a])
        if n @ e[:3] < 0:
            b, c = c, b
        tri = [a, b, c]
        k = tri.index(min(tri))
        f.append(tri[k:] + tri[:k])
    used = np.unique(f)
    return v[used], np.searchsorted(used, np.asarray(sorted(f), int))


def prism(poly, x0, x1, s=1):
    return [(s * x, s * y, z) for x in (x0, x1) for z, y in poly]


def rings(stations, N, axis="z"):
    points = []
    for z, r in stations:
        for k in range(N):
            a = math.tau * k / N
            p = [r * math.cos(a), r * math.sin(a), z]
            points.append(p if axis == "z" else [z, p[0], p[1]])
    return points


def designs():
    rows = []

    def add(parent, key, pts, note):
        v, f = hull(pts)
        rows.append((parent, key, v, f, note))

    add(
        shaft,
        "shaft_tube",
        rings([(0.01, 2.48), (320.99, 2.48)], 24),
        "Inscribed 24-gon on the long 5.00 mm visual tube only; not a passage gauge.",
    )
    # separate ramp + short barrel: no solid cylinder through the distal fork.
    add(
        shaft,
        "housing",
        rings([(321.01, 2.42), (324, 3.26), (324.99, 3.26)], 24),
        "24-sided housing only, stops before the open fork. Visual outer diameter is 6.70 mm.",
    )
    for k in (-1, 1):
        key = "neg" if k < 0 else "pos"
        a, b = sorted([1.56 * k, 2.58 * k])
        add(
            shaft,
            "fork_stub_" + key,
            prism(
                [(325.01, -1.58), (329.10, -1.58), (329.10, 1.58), (325.01, 1.58)], a, b
            ),
            "Individual lateral fixed fork stub; stops proximal to pin bore. Distal ear arcs/bore omitted, never bridged by a central solid.",
        )
        a, b = sorted([2.64 * k, 2.86 * k])
        add(
            hinge,
            "pin_cap_" + key,
            rings([(a, 1.09), (b, 1.09)], 12, "x"),
            "Outer pin head only. Internal axle omitted; no obstruction in the opening.",
        )
    add(
        handle,
        "handle_body",
        prism(
            [
                (-52, 3),
                (-46, 6),
                (-20, 6),
                (-11, 3.7),
                (-11, -3.7),
                (-20, -8),
                (-40, -7),
                (-52, -3.8),
            ],
            -4.35,
            4.35,
        ),
        "Upper handle body for gross collision only. Open thumb loops/arms and collar deliberately omitted; not an XR grip transform.",
    )
    for j, s, side in Sides:
        for key, x0, x1, drop in [
            ("backing", -0.4999, 0.4999, 0),
            ("guide_tang_side", -1.015, -0.5, 0.24),
            ("guide_free_side", 0.5, 1.015, 0.24),
        ]:
            prof = [
                (4.84, bed(4.84) + 0.04 - drop),
                (17.18, bed(17.18) + 0.04 - drop),
                (17.66, bed(17.66) + 0.20),
                (17.66, bed(17.66) + 0.64),
                (16.94, bed(16.94) + 0.96),
                (6.43, bed(6.43) + 0.99),
                (4.82, 1.95),
            ]
            add(
                j,
                side + "_" + key,
                prism(prof, x0, x1, s),
                (
                    "Inboard central backing set 0.040 mm vertically behind true bed; 0.0001 mm lateral seam to each rail avoids coincident float faces. Non-active."
                    if drop == 0
                    else "Guide wholly outside |x|<0.500 mm; true inner wall at |x|=0.490 mm. Rail front set 0.040 mm behind corresponding lip plane. Never use as seat."
                ),
            )
        add(
            j,
            side + "_tang_stub",
            prism(
                [(1.25, -1.15), (4.79, 0.67), (4.79, 2.32), (1.25, 1.70)],
                -1.425,
                -0.515,
                s,
            ),
            "Off-centre tang stub only; hole/pin and tang portion beneath proximal track intentionally omitted.",
        )
    return rows


def make_proxy(vis):
    g = {
        "asset": {
            "version": "2.0",
            "generator": "clip_geometry.py / conservative educational reference",
        },
        "scene": 0,
        "scenes": [{"nodes": [0]}],
        "nodes": [
            {
                "name": P + "proxy_root",
                "children": [],
                "extras": {"visual_parent": root, "role": "reference_only"},
            }
        ],
        "meshes": [],
        "materials": [
            {
                "name": "proxy_reference_surface",
                "pbrMetallicRoughness": {
                    "baseColorFactor": [0.15, 0.45, 0.57, 1.0],
                    "metallicFactor": 0.0,
                    "roughnessFactor": 0.75,
                },
            }
        ],
        "bufferViews": [],
        "accessors": [],
    }
    bb = bytearray()
    mapping = {}
    entries = []

    def access(x, ct, typ, target):
        a = np.ascontiguousarray(x, dtype="<f4" if ct == 5126 else "<u2")
        bb.extend(b"\0" * (-len(bb) % 4))
        at = len(bb)
        bb.extend(a.tobytes())
        g["bufferViews"].append(
            {"buffer": 0, "byteOffset": at, "byteLength": a.nbytes, "target": target}
        )
        idx = len(g["accessors"])
        g["accessors"].append(
            {
                "bufferView": len(g["bufferViews"]) - 1,
                "componentType": ct,
                "count": len(a),
                "type": typ,
                "min": np.atleast_1d(a.min(axis=0)).tolist(),
                "max": np.atleast_1d(a.max(axis=0)).tolist(),
            }
        )
        return idx

    for parent, key, v, f, note in designs():
        if parent not in mapping:
            ix = len(g["nodes"])
            name = parent + "_proxy_frame"
            mapping[parent] = ix
            g["nodes"][0]["children"].append(ix)
            g["nodes"].append(
                {
                    "name": name,
                    "translation": tolist(vis.worldrest(parent) / 1000),
                    "children": [],
                    "extras": {
                        "visual_parent": parent,
                        "role": "mirror_rest_frame_not_an_extra_offset",
                    },
                }
            )
        ix = mapping[parent]
        t = (v.min(0) + v.max(0)) / 2000
        local = np.asarray(v / 1000 - t, dtype="<f4")
        pos = access(local, 5126, "VEC3", 34962)
        ind = access(f.flatten(), 5123, "SCALAR", 34963)
        mi = len(g["meshes"])
        node = P + "proxy_" + key
        pid = "ca.proxy." + key + ".v1"
        g["meshes"].append(
            {
                "name": node,
                "primitives": [
                    {"attributes": {"POSITION": pos}, "indices": ind, "material": 0}
                ],
            }
        )
        g["nodes"][ix]["children"].append(len(g["nodes"]))
        g["nodes"].append(
            {
                "name": node,
                "mesh": mi,
                "translation": tolist(t),
                "extras": {
                    "id": pid,
                    "visual_parent": parent,
                    "seat_eligible": False,
                    "convex": True,
                },
            }
        )
        entries.append(
            {
                "id": pid,
                "proxy_node": node,
                "reference_parent_node": g["nodes"][ix]["name"],
                "visual_parent": parent,
                "kind": "convex_solid",
                "interaction": "gross_external_collision_only",
                "seat_eligible": False,
                "root_rest_from_visual_parent": ident(
                    tolist(vis.worldrest(parent) / 1000)
                ),
                "visual_parent_from_proxy_mesh": ident(tolist(t)),
                "vertices_mesh_local_m": local.astype(float).tolist(),
                "triangle_indices": f.tolist(),
                "triangle_count": len(f),
                "approximation": note,
            }
        )
    bb.extend(b"\0" * (-len(bb) % 4))
    g["buffers"] = [{"byteLength": len(bb)}]
    jg = json.dumps(g, separators=(",", ":")).encode()
    jg += b" " * (-len(jg) % 4)
    glb = (
        struct.pack("<4sIII4s", b"glTF", 2, 28 + len(jg) + len(bb), len(jg), b"JSON")
        + jg
        + struct.pack("<I4s", len(bb), b"BIN\0")
        + bb
    )
    spec = {
        "schema_version": "1.0",
        "visual_file": "../clip_applier.glb",
        "visual_sha256": dig(vis.path),
        "proxy_glb": "proxy_reference.glb",
        "proxy_glb_sha256": sha256(glb).hexdigest(),
        "units": "m; glTF RH (+Z distal, +Y up, +X transverse)",
        "reference_scene_root": g["nodes"][0]["name"],
        "visual_root": root,
        "role": "Invisible convex collision reference, not display geometry or contact labels. Keep instance IDs external to these immutable shape keys.",
        "binding": "Use either the reference hierarchy OR graft each MESH CHILD under its named visual_parent with visual_parent_from_proxy_mesh. Never parent the translated reference frame below the visual jaw, never add a second 0.330 m. Hide/disable all proxy renderers. Do not combine meshes across nodes or cook a single convex hull of a jaw or tool.",
        "transform_composition": "p_root = T_root_from_visual_parent(current) * T_visual_parent_from_proxy_mesh * p_mesh. XYZW quaternions; vectors/lengths are metres. Do not scale or recenter.",
        "collision_policy": "Use kinematic per-parent compound convex pieces for gross external collisions; ignore all same-instrument and loaded clip↔tool pairs. Keep seats, clip-arm witnesses and external tissue permissions as independent metadata queries, not triggers/solid meshes. Do not substitute solver contact offsets for the much smaller calibrated witness tolerance.",
        "omissions": "No collider for clip, deploy socket, seat labels, internal pin/tang bore, handle rings, distal ear arcs or tissue. Approximate proxies are deliberately under-filled, not a bore/fit or clinical sizing gauge.",
        "convex_mesh_count": len(entries),
        "triangles_total": sum(e["triangle_count"] for e in entries),
        "proxies": entries,
    }
    return glb, spec


def in_tri(p, tri, eps=1e-7):
    """Projected point inside actual triangle; bisection-free, triangle barycentrics."""
    a, b, c = tri
    u = b - a
    v = c - a
    w = p - a
    uu, vv, uv, uw, vw = u @ u, v @ v, u @ v, u @ w, v @ w
    den = uu * vv - uv * uv
    s = (vv * uw - uv * vw) / den
    t = (uu * vw - uv * uw) / den
    return min(s, t, 1 - s - t) >= -eps


def eligible(p, armn, seat_id, arm_id, seat, tris, tol_mm=0.002):
    if seat_id != seat["id"] or arm_id != seat["paired_region_id"]:
        return False
    for tri, n in zip(tris, normal(tris)):
        d = (p - tri[0]) @ n
        if abs(d) <= tol_mm and n @ armn <= -0.999 and in_tri(p - n * d, tri):
            return True
    return False


def nominal(s):
    return arr([0.0, -s, 0.18]) / np.hypot(1, 0.18)


def affine_graph(tri):
    # tri is (x, tangent-along-bed, signed outward height). Return coefficients for the affine height graph.
    return np.linalg.solve(np.column_stack([tri[:, :2], np.ones(3)]), tri[:, 2])


def projected_overlap(aa, bb):
    # Sutherland–Hodgman clipping in the common x/longitudinal coordinates. No AABBs used.
    tr = bb[:, :2]
    cross = lambda e, q: e[0] * q[1] - e[1] * q[0]
    sign = np.sign(cross(tr[1] - tr[0], tr[2] - tr[0]))
    out = list(aa[:, :2])
    for A, B in zip(tr, np.roll(tr, -1, axis=0)):
        seq = out
        out = []
        if not seq:
            break
        edge = (B - A) * sign
        prev = seq[-1]
        pd = cross(edge, prev - A)
        for cur in seq:
            cd = cross(edge, cur - A)
            if (pd >= 0) != (cd >= 0):
                out.append(prev + pd / (pd - cd) * (cur - prev))
            if cd >= 0:
                out.append(cur)
            prev, pd = cur, cd
    return arr(out) if out else np.empty((0, 2))


def packed_arm_gaps(tips, ts, s):
    # Exact min/max separation along the nominal normal between the FINITE packed triangles.
    # In this orthonormal chart (X,tangent,n), each pair is two affine-height graphs. Extrema
    # over the clipped common footprint occur at the vertices of their convex intersection.
    n = nominal(s)
    u = arr([0.0, 0.18 * s, 1.0]) / np.hypot(1.0, 0.18)
    basis = np.column_stack([[1.0, 0.0, 0.0], u, n])
    A = tips @ basis
    B = ts @ basis
    ds = []
    cut = []
    for a in A:
        an = affine_graph(a)
        for b in B:
            p = projected_overlap(a, b)
            if not len(p):
                continue
            ph = np.c_[p, np.ones(len(p))]
            h = ph @ an
            ds.extend((h - ph @ affine_graph(b)).tolist())
            cut.extend((np.c_[p, h] @ basis.T).tolist())
    assert ds
    return np.asarray(ds), np.asarray(cut)


def audit(vis, proxy, spec, ref):
    assert (
        all(vis.parents[k] == root for k in (L, R, shaft, hinge, handle, mount))
        and vis.parents[clip] == mount
    )
    assert all(
        np.max(abs(vis.worldrest(k) - [0, 0, 330])) < 1e-9 for k in (L, R, hinge)
    )
    assert all(np.max(abs(vis.worldrest(k))) < 1e-9 for k in (root, shaft, handle))
    assert (
        np.max(abs(vis.worldrest(mount) - [0, 0, 336.65])) < 1e-9
        and np.max(abs(vis.rest(clip))) == 0
    )
    assert spec["visual_sha256"] == ref["visual_sha256"] == dig(vis.path) and spec[
        "proxy_glb_sha256"
    ] == dig(proxy.path)
    assert (
        proxy.g["scenes"][proxy.g["scene"]]["nodes"] == [0]
        and proxy.g["nodes"][0]["name"] == spec["reference_scene_root"]
        and np.max(abs(proxy.worldrest(spec["reference_scene_root"]))) == 0
    )
    fixed = [shaft, handle, hinge]
    names = fixed + [L, R, clip]
    verts = {k: vis.geo(k)[0] for k in names}
    faces = {k: vis.geo(k)[1] for k in names}
    dv = vis.delta()
    offs = {k: vis.worldrest(k) - vis.worldrest(L) for k in names}
    sv = {k: solid(verts[k] + offs[k], faces[k]) for k in fixed + [L, R]}
    V, F = verts[clip], faces[clip]
    raws = {}
    sentries = {x["id"]: x for x in ref["seat_regions"]}
    arms = {x["id"]: x for x in ref["paired_clip_arm_regions"]}
    for j, s, side in Sides:
        vs, fs = verts[j], faces[j]
        tang = vs[vs[:, 2] < -0.01]
        assert np.allclose(
            np.sort(s * tang[:, 0])[[0, -1]], [-1.45, -0.07], atol=0.00002
        )
        n0 = vis.nodes[j]["extras"]
        assert (
            n0["signedClosureTravelDeg"] == s * 7.5
            and n0["axisLocal"] == [1, 0, 0]
            and n0["restAngleDeg"] == 0
        )
        se = sentries[tid(side)]
        ar = arms[aid(side)]
        ids = np.asarray(se["triangle_ordinals_0_based"])
        aidx = np.asarray(ar["triangle_ordinals_0_based"])
        tp = vs[fs[ids]]
        an = normal(V[F[aidx]])
        norma = arr(se["normal_parent_local_rest"])
        poly = arr(se["parent_local_polygon_rest_m"]) * 1000
        assert np.allclose(
            poly + vis.worldrest(j),
            arr(se["root_rest_polygon_m"]) * 1000,
            atol=1e-7,
            rtol=0,
        )
        assert np.min(normal(tp) @ norma) > 0.999999 and np.max(an @ norma) < -0.999999
        # Every polygon edge must be an actual boundary edge of the listed finite triangles, not a guessed rectangle.
        assert np.max(abs(poly - outline(vs, fs, ids))) < 1e-7
        assert np.isclose(se["area_rest_m2"] * 1e6, 11.907591717378141, atol=0.00005)
        # Negative samples on real lip, exterior bevel, tang notch, housing, wrong arm and opposite normal.
        cp = V[F[aidx[0]]].mean(0) + offs[clip]
        ns = an[0]
        assert eligible(cp, ns, se["id"], ar["id"], se, tp)
        assert not eligible(cp, -ns, se["id"], ar["id"], se, tp)
        assert not eligible(
            cp, ns, se["id"], aid("right" if side == "left" else "left"), se, tp
        )
        excludes = [
            [-s * 0.3, s * bed(5.1), 5.1],
            [0, s * bed(17.4), 17.4],
            [0.7, s * bed(12), 12],
            [0, s * (bed(12) + 0.02), 12],
            [0, 0, -6],
        ]
        for q in excludes:
            assert not eligible(arr(q), ns, se["id"], ar["id"], se, tp)
        for wall in [
            e for e in ref["inactive_channel_walls"] if e["visual_parent"] == j
        ]:
            tri = vs[fs[wall["triangle_ordinals_0_based"]]]
            assert np.max(abs(tri[:, :, 0] - wall["plane_x_parent_m"] * 1000)) < 1e-5
            assert (
                np.min(normal(tri) @ arr(wall["normal_toward_channel_parent"]))
                > 0.999999
            )
            assert all(
                not eligible(t.mean(0), ns, se["id"], ar["id"], se, tp) for t in tri
            )
        # Negative incl. the actual low rails, rounded toe, all remaining real face centroids: no arbitrary eligibility.
        assert all(
            not eligible(t.mean(0), ns, se["id"], ar["id"], se, tp, tol_mm=0.00002)
            for k, t in enumerate(vs[fs])
            if k not in ids
        )
        raws[j] = (se, ar, tp, poly, aidx)
    assert len(ref["seat_regions"]) == len(ref["paired_clip_arm_regions"]) == 2 and all(
        not x["creates_collider"] for x in [*sentries.values(), *arms.values()]
    )
    assert ref["classifications"]["external_tissue_target"]["default_allow_list"] == []
    # Read and test the actual serialized node geometry; do not trust generator bounds/hull claims.
    groups = {k: [] for k in fixed + [L, R]}
    counts = []
    maxout = 0.0
    maxrot = 0.0
    back = []
    rails = []
    misc = []
    fixed_zmax = -1e9
    assert len({e["id"] for e in spec["proxies"]}) == len(spec["proxies"])
    assert len(proxy.g["meshes"]) == len(spec["proxies"])
    assert set(n["name"] for n in proxy.g["nodes"] if "mesh" in n) == {
        e["proxy_node"] for e in spec["proxies"]
    }
    for e in spec["proxies"]:
        node = e["proxy_node"]
        par = e["visual_parent"]
        vr, fr = proxy.geo(node)
        child = e["visual_parent_from_proxy_mesh"]
        wrap = e["reference_parent_node"]
        assert (
            proxy.parents[node] == wrap
            and proxy.parents[wrap] == spec["reference_scene_root"]
        )
        assert (
            proxy.nodes[node]["extras"]["id"] == e["id"]
            and proxy.nodes[wrap]["extras"]["visual_parent"] == par
            and not e["seat_eligible"]
        )
        assert np.max(
            abs(vr / 1000 - arr(e["vertices_mesh_local_m"]))
        ) < 1e-12 and np.array_equal(fr, e["triangle_indices"])
        assert (
            child["rotation_xyzw"] == I
            and child["scale"] == ONE
            and e["root_rest_from_visual_parent"]
            == ident(tolist(vis.worldrest(par) / 1000))
        )
        assert np.allclose(
            proxy.rest(node), arr(child["translation_m"]) * 1000, atol=1e-9, rtol=0
        ) and np.allclose(proxy.worldrest(wrap), vis.worldrest(par), atol=1e-9, rtol=0)
        vp = vr + proxy.rest(node)
        tr = trimesh.Trimesh(vp, fr, process=False)
        assert (
            tr.is_watertight
            and tr.is_winding_consistent
            and tr.is_volume
            and tr.is_convex
            and tr.body_count == 1
            and tr.area_faces.min() > 1e-9
        )
        assert abs(ConvexHull(vp).volume - tr.volume) < 1e-5 * max(1, tr.volume)
        m = solid(vp + (vis.worldrest(par) - vis.worldrest(L)), fr)
        outside = (m - sv[par]).volume()
        maxout = max(maxout, outside)
        counts.append(
            {
                "id": e["id"],
                "triangles": len(fr),
                "volume_mm3": round(m.volume(), 6),
                "outside_own_visual_mm3": round(outside, 10),
            }
        )
        assert outside < 1e-4, (node, outside)
        groups[par].append((node, m))
        assert len(fr) == e["triangle_count"]
        if par not in (L, R):
            fixed_zmax = max(fixed_zmax, float((vp + vis.worldrest(par))[:, 2].max()))
        if par in (L, R):
            s = 1 if par == L else -1
            for c in [0.0, 0.37, 1.0]:
                # Compare positions using the detached-reference→jaw conversion versus literal visual child composition.
                a = 7.5 * s * c
                refp = vr + proxy.worldrest(node)
                graft = rotate(
                    vr + arr(child["translation_m"]) * 1000, a
                ) + vis.worldrest(par)
                fromref = rotate(refp - proxy.worldrest(wrap), a) + proxy.worldrest(
                    wrap
                )
                err = np.max(abs(fromref - graft))
                maxrot = max(maxrot, err)
                assert err < 1e-8
            if "backing" in node:
                back.append(
                    float(
                        (s * vp[:, 1] - 0.18 * vp[:, 2] - 0.16).min()
                        / np.hypot(1, 0.18)
                    )
                )
            elif "guide" in node:
                rails.append(float(abs(vp[:, 0]).min()))
            else:
                misc.append(float(abs(vp[:, 0]).min()))
    total = sum(x["triangles"] for x in counts)
    assert total == spec["triangles_total"]
    assert min(back) > 0.038 and min(rails) > 0.49999 and min(misc) > 0.50
    # Independent clipping of complete visual closed volumes for actual moving jaw-to-jaw and tool clearance.
    angles = np.linspace(0.0, 7.5, 9)
    minsep = {"jaw_to_jaw_mm": 10.0, "jaw_to_shaft_mm": 10.0, "jaw_to_hinge_mm": 10.0}
    posemat = {}
    for j, s, side in Sides:
        for c in angles:
            m = sv[j].rotate((s * c, 0, 0))
            posemat[j, c] = m
            for k, label in [(shaft, "jaw_to_shaft_mm"), (hinge, "jaw_to_hinge_mm")]:
                minsep[label] = min(minsep[label], m.min_gap(sv[k], 10.0))
    for a, b in product(angles, repeat=2):
        minsep["jaw_to_jaw_mm"] = min(
            minsep["jaw_to_jaw_mm"], posemat[L, a].min_gap(posemat[R, b], 10.0)
        )
    assert min(minsep.values()) > 0.055, minsep
    # Certify the whole independent empty angle square. Rigid distance is invariant to
    # applying the same rotation about the pin to both objects: opposite-angle jaw
    # clearance depends only on the SUM of the two closure magnitudes (0..15 deg).
    rad = max(float(np.linalg.norm(verts[k][:, 1:], axis=1).max()) for k in (L, R))
    empty_step = 0.09375
    empty_displacement = 2 * rad * math.sin(math.radians(empty_step) / 4)
    dense = {
        "jaw_to_jaw_mm": min(
            sv[L].rotate((a, 0, 0)).min_gap(sv[R], 10.0)
            for a in np.linspace(0.0, 15.0, 161)
        )
    }
    for stat, label in ((shaft, "jaw_to_shaft_mm"), (hinge, "jaw_to_hinge_mm")):
        dense[label] = min(
            sv[j].rotate((s * a, 0, 0)).min_gap(sv[stat], 10.0)
            for j, s, _ in Sides
            for a in np.linspace(0.0, 7.5, 81)
        )
    certified = {k: x - empty_displacement for k, x in dense.items()}
    assert min(certified.values()) > 0.05
    fixed_visual_zmax = max(
        float((verts[x] + vis.worldrest(x))[:, 2].max()) for x in fixed
    )
    clip_zmin = min(
        float((V + vis.worldrest(clip))[:, 2].min()),
        float((V + dv + vis.worldrest(clip))[:, 2].min()),
    )
    assert clip_zmin - max(fixed_visual_zmax, fixed_zmax) > 4.5
    # Independent logical gate exercise. A witness is never sufficient; a tool or proxy
    # can never be supplied as tissue. Truth-table fixture is not an engine implementation.
    criteria = ref["deployment_permission_all_of"]
    assert len(criteria) == 7 and len(set(criteria)) == 7
    accept = lambda b: all(b.get(k, False) for k in criteria)
    rows = list(product((False, True), repeat=len(criteria)))
    accepted = [v for v in rows if accept(dict(zip(criteria, v)))]
    assert accepted == [(True,) * len(criteria)]
    # Test a non-identity scene frame with a translation and rotation cycling XYZ. Inverse
    # world/parent composition returns the documented local seat point on BOTH jaws.
    u = arr([[0.0, 0.0, 1.0], [1.0, 0.0, 0.0], [0.0, 1.0, 0.0]])
    shift = arr([0.123, -0.231, 0.487])
    root_recovery_err = 0.0
    for witness in ref["example_paired_witnesses"]:
        c = witness["closure"]
        j = next(x for x, sign, side in Sides if tid(side) == witness["seat_id"])
        sg = 1 if j == L else -1
        loc = arr(witness["seat_point_in_jaw_local_m"])
        xr = arr(witness["seat_point_root_current_m"])
        world = u @ xr + shift
        recover = rotate(u.T @ (world - shift) - vis.worldrest(j) / 1000, -sg * 7.5 * c)
        root_recovery_err = max(root_recovery_err, float(np.max(abs(recover - loc))))
        assert root_recovery_err < 2e-12

    # All unique proxy pairs under independent jaw motion. Same-parent internal faces may touch (seams).
    pc = 0
    worst = 0.0
    wn = None
    entries = [(k, n, m) for k, items in groups.items() for n, m in items]
    testangles = (0.0, 1.875, 3.75, 5.625, 7.5)
    for (k1, n1, m1), (k2, n2, m2) in combinations(entries, 2):
        aa = (
            [(0.0, 0.0)]
            if k1 == k2 or (k1 in fixed and k2 in fixed)
            else list(
                product(
                    testangles if k1 in [L, R] else [0.0],
                    testangles if k2 in [L, R] else [0.0],
                )
            )
        )
        for a, b in aa:
            m = m1.rotate(((1 if k1 == L else -1) * a, 0, 0))
            n = m2.rotate(((1 if k2 == L else -1) * b, 0, 0))
            vol = intersect(m, n)
            pc += 1
            if vol > worst:
                worst = vol
                wn = [n1, n2, float(a), float(b)]
    assert worst < 1e-9, (worst, wn)

    # Absolute signed clearance at all clip mesh vertices; projected finite paired faces for witnesses.
    def geom(c, j, s):
        mov = V + offs[clip] + c * dv
        loc = rotate(mov, -s * 7.5 * c)
        se, ar, tp, poly, ids = raws[j]
        n = nominal(s)
        gn = loc @ n + 0.16 / np.hypot(1, 0.18)
        ag, witness = packed_arm_gaps(loc[F[ids]], tp, s)
        return loc, gn, ag, witness

    samples = np.linspace(0.0, 1.0, 1001)
    nominal_depth = -1.0
    nominal_air = -1.0
    seat_perturb = 0.0
    pmax = (-1.0, None)
    airmax = (-1.0, None)
    zmin = 1e3
    zmax = -1e3
    opposition = -2
    witnessct = 0
    xmin = 1e3
    xmax = -1e3
    for c in samples:
        for j, s, side in Sides:
            loc, g, ag, cut = geom(c, j, s)
            iid = np.argmin(ag)
            value = -ag[iid]
            se, ar, tp, poly, ids = raws[j]
            n = nominal(s)
            nominal_depth = max(nominal_depth, -g.min())
            nominal_air = max(nominal_air, g[F[ids]].max())
            seat_perturb = max(
                seat_perturb, np.max(np.abs(tp @ n + 0.16 / np.hypot(1, 0.18)))
            )
            if value > pmax[0]:
                pmax = (
                    float(value),
                    {
                        "closure": round(float(c), 4),
                        "parent": j,
                        "point_on_paired_arm_parent_local_mm": tolist(cut[iid], 8),
                    },
                )
            if ag.max() > airmax[0]:
                airmax = (float(ag.max()), {"closure": round(float(c), 4), "parent": j})
            armtris = loc[F[ids]]
            anns = normal(armtris)
            d = anns @ n
            opposition = max(opposition, d.max())
            assert np.max(abs(ag)) < 0.002 and max(d) < -0.999
            proj = armtris - (armtris - tp[0, 0]) @ n[:, None] * n
            zmin = min(zmin, proj[:, :, 2].min())
            zmax = max(zmax, proj[:, :, 2].max())
            xmin = min(xmin, proj[:, :, 0].min())
            xmax = max(xmax, proj[:, :, 0].max())
            # All arm vertices lie in the full-width, notch-free portion of the finite seat; enforce from actual polygon.
            notch = np.sort(np.unique(poly[:, 2]))[-2]
            assert (
                proj[:, :, 2].min() > notch + 0.1
                and proj[:, :, 2].max() < poly[:, 2].max() - 0.05
                and abs(proj[:, :, 0]).max() < max(abs(poly[:, 0])) - 0.05
            )
            if np.isclose(c * 100, round(c * 100)):
                for a, narm in zip(armtris, anns):
                    assert eligible(a.mean(0), narm, se["id"], ar["id"], se, tp)
                    witnessct += 1
    # Bound signed-gap maxima between grid samples. For any vertex, in rotating frame q(c) = R(-a*c)(q0+c*delta),
    # |q''| <= a^2*max(|q0|, |q1|)+2*a*|delta|. Linear interpolation error <= max|q''|*h²/8.
    a = math.radians(7.5)
    q0 = V + offs[clip]
    curv = float(
        (
            a
            * a
            * np.maximum(
                np.linalg.norm(q0[:, 1:], axis=1),
                np.linalg.norm((q0 + dv)[:, 1:], axis=1),
            )
            + 2 * a * np.linalg.norm(dv[:, 1:], axis=1)
        ).max()
    )
    bound = curv * (1.0 / 1000) ** 2 / 8
    maxdepth = nominal_depth + seat_perturb + bound
    maxair = nominal_air + seat_perturb + bound
    assert (
        maxdepth >= pmax[0]
        and maxair >= airmax[0]
        and maxdepth < 0.0006
        and maxair < 0.001
    )
    assert min(back) - maxdepth > 0.038
    assert max(abs(V[:, 0]).max(), abs((V + dv)[:, 0]).max()) < 0.40001
    assert np.min(np.r_[q0[:, 2], (q0 + dv)[:, 2]]) > 6.5

    # Max outline physical aperture (span) and min/distal centreline gaps from finite polygons, not jaw AABBs.
    def gapstats(c):
        up = raws[L][3]
        lo = raws[R][3]
        upw = rotate(up, 7.5 * c)
        low = rotate(lo, -7.5 * c)
        vv = np.vstack([rotate(verts[L], 7.5 * c), rotate(verts[R], -7.5 * c)])
        z0 = up[:, 2].min()
        z1 = up[:, 2].max()
        marks = []
        for z in [z0, z1]:
            y = up[abs(up[:, 2] - z) < 1e-7, 1].mean()
            yl = lo[abs(lo[:, 2] - z) < 1e-7, 1].mean()
            A = rotate([0, y, z], 7.5 * c)
            B = rotate([0, yl, z], -7.5 * c)
            assert abs(A[2] - B[2]) < 1e-7
            marks.extend([float(A[1] - B[1]), float(330 + A[2])])
            # x=0 is inside both true edge segments in each pose, including the notched proximal edge.
            assert all(
                np.min(arr(q)[abs(arr(q)[:, 2] - z) < 1e-7, 0])
                <= 0
                <= np.max(arr(q)[abs(arr(q)[:, 2] - z) < 1e-7, 0])
                for q in [up, lo]
            )
        assert abs((upw[:, 1].min() - low[:, 1].max()) - marks[0]) < 1e-7
        return marks + [
            float(np.ptp(vv[:, 1])),
            float(vv[:, 2].max() + 330),
            float(vv[:, 2].max() + 330 - verts[handle][:, 2].min()),
        ]

    vrmax = 0.0
    vc_at = 0.0
    realposes = []
    proxvol = 0.0
    proxgap = 1.0e3
    nclip = 0
    vends = {}
    for i in range(101):
        c = i / 100
        mc = solid(V + offs[clip] + dv * c, F)
        vols = []
        prgap = 999.0
        prmax = 0.0
        trueload = []
        for j, s, side in Sides:
            jaw = sv[j].rotate((s * c * 7.5, 0, 0))
            vols.append(intersect(mc, jaw))
            trueload.append(float(mc.min_gap(jaw, 2.0)))
        for k, node, m in entries:
            ma = m.rotate(((7.5 if k == L else -7.5) * c, 0, 0)) if k in (L, R) else m
            prmax = max(prmax, intersect(ma, mc))
            prgap = min(prgap, mc.min_gap(ma, 1.0))
            nclip += 1
        proxvol = max(proxvol, prmax)
        proxgap = min(proxgap, prgap)
        if sum(vols) > vrmax:
            vrmax = sum(vols)
            vc_at = c
        if i in (0, 25, 50, 75, 100):
            vends[i] = (vols, prgap, trueload)
        realposes.append([c, *vols])
    assert vrmax < 0.01 and proxvol < 1e-7 and proxgap > 0.038, (
        vrmax,
        proxvol,
        proxgap,
    )
    fields = [
        "load_state",
        "closure_0_to_1",
        "left_upper_absolute_deg",
        "right_lower_absolute_deg",
        "Formed_weight_0_to_1",
        "finite_seats_min_gap_mm",
        "prox_gap_root_z_mm",
        "finite_seats_distal_edge_gap_mm",
        "distal_gap_root_z_mm",
        "both_jaws_full_y_span_mm",
        "jaw_tip_farthest_root_z_mm",
        "assembly_axial_length_mm",
        "clip_tip_inner_aperture_mm",
        "left_arm_min_signed_gap_mm",
        "left_arm_max_signed_gap_mm",
        "right_arm_min_signed_gap_mm",
        "right_arm_max_signed_gap_mm",
        "left_clip_jaw_overlap_mm3",
        "right_clip_jaw_overlap_mm3",
        "min_clip_to_any_proxy_mm",
    ]
    fp = io.StringIO(newline="")
    wr = csv.writer(fp, lineterminator="\n")
    wr.writerow(fields)
    for i in (0, 25, 50, 75, 100):
        c = i / 100
        gr = gapstats(c)
        vols, gp, _ = vends[i]
        left = geom(c, L, 1)[2]
        right = geom(c, R, -1)[2]
        tip = V[V[:, 2] > V[:, 2].max() - 0.001]
        tidx = V[:, 2] > V[:, 2].max() - 0.001
        tipmov = (V + dv * c)[tidx]
        inner = float(2 * np.min(np.abs(tipmov[:, 1])))
        opts = [inner, left.min(), left.max(), right.min(), right.max(), *vols, gp]
        for loaded in (False, True):
            fm = lambda x: f"{float(x):.9f}" if abs(x) > 5e-12 else "0.000000000"
            wr.writerow(
                [
                    "loaded" if loaded else "empty",
                    f"{c:.2f}",
                    fm(7.5 * c),
                    fm(-7.5 * c),
                    f"{c:.2f}" if loaded else "",
                    *[fm(x) for x in gr],
                    *([fm(x) for x in opts] if loaded else [""] * len(opts)),
                ]
            )
    fig = {
        "status": "PASS with quantified visual interpolation limitation; no Unity/clinical/physical fit validation",
        "visual_sha256": dig(vis.path),
        "proxy_sha256": dig(proxy.path),
        "weld_policy": "Only equal POSITION vertices welded to recover closed geometric shells; exported indexed render topology is unchanged. All booleans/distances evaluated in millimetres.",
        "parenting": {
            "all_child_frames_verified": True,
            "parenting_roundtrip_max_error_mm": round(maxrot, 12),
            "jaw_pivot_root_m": [0, 0, 0.330],
            "clip_mount_root_m": [0, 0, 0.33665],
            "clip_beneath_mount_local_m": [0, 0, 0],
            "nonidentity_root_contact_witness_roundtrip_max_m": root_recovery_err,
            "negative_x_tang_is_left": True,
        },
        "proxy": {
            "pieces": counts,
            "convex_closed_wound_single_shell_verified": True,
            "total_triangles": total,
            "max_piece_volume_outside_visual_mm3": round(maxout, 10),
            "maximum_self_overlap_mm3": round(worst, 12),
            "max_self_overlap_witness": wn,
            "unique_pose_pair_tests": pc,
            "two_jaw_independent_proxy_grid_per_side_deg": testangles,
            "nonjaw_static_or_within_one_rigid_group_tested_once": True,
            "min_backing_retreat_normal_to_bed_mm": min(back),
            "min_abs_guide_x_mm": min(rails),
            "min_abs_tang_proxy_x_mm": min(misc),
            "max_abs_clip_x_mm": float(
                max(abs(V[:, 0]).max(), abs((V + dv)[:, 0]).max())
            ),
            "lateral_guide_proxy_clearance_per_side_mm": min(rails)
            - max(abs(V[:, 0]).max(), abs((V + dv)[:, 0]).max()),
            "max_clip_to_any_proxy_overlap_mm3": proxvol,
            "min_clip_to_any_proxy_gap_mm_sampled": proxgap,
            "clip_proxy_pair_tests": nclip,
            "stations_checked_loaded": 101,
            "max_fixed_proxy_z_root_mm": fixed_zmax,
            "max_fixed_visual_z_root_mm": fixed_visual_zmax,
            "min_all_clip_z_root_mm_continuous_linear_morph": clip_zmin,
        },
        "finite_contact": {
            "accepted_matching_witnesses": witnessct,
            "example_witness_records_in_contact_reference": len(
                ref["example_paired_witnesses"]
            ),
            "deployment_gate_test": {
                "total_logical_fixtures": len(rows),
                "accepted": len(accepted),
                "denied": len(rows) - len(accepted),
                "synthetic_only_no_tissue_validated": True,
            },
            "rejections_tested": "Wrong side, reversed normal, tang-notch point in seat AABB, beyond distal edge, wrong X, wrong depth, housing, each excluded wall plus all other actual jaw triangle centroids.",
            "arm_normal_most_positive_dot_to_corresponding_seat_sampled": float(
                opposition
            ),
            "projected_arm_both_sides_ranges_mm": {
                "x": [xmin, xmax],
                "z_local": [zmin, zmax],
            },
            "positive_air_gap_definition": "arm minus actual finite packed seat, along nominal outward unit normal. Each affine arm/seat triangle pair is clipped to its actual common projected footprint; extrema evaluated at those intersection corners. The continuous bound separately covers ALL clip vertices and each actual seat triangle deviation.",
            "peak_into_seat_mm_grid": pmax[0],
            "peak_into_seat_witness": pmax[1],
            "max_arm_air_gap_mm_grid": airmax[0],
            "max_arm_air_gap_witness": airmax[1],
            "grid_symmetric_closures": 1001,
            "max_second_derivative_mm_per_c_squared": curv,
            "between_sample_error_bound_mm": bound,
            "continuous_upper_bound_all_clip_points_into_bed_plane_mm": maxdepth,
            "continuous_upper_bound_paired_arm_air_gap_mm": maxair,
            "max_packed_seat_departure_from_nominal_plane_mm": seat_perturb,
            "nominal_plane_max_clip_penetration_mm_grid": nominal_depth,
            "continuous_lower_bound_backing_vs_clip_at_channel_mm": min(back)
            - nominal_depth
            - bound,
        },
        "actual_visual_solids": {
            "independent_empty_grid_per_side_magnitude_deg": angles.tolist(),
            "independent_empty_pose_count": len(angles) ** 2,
            "minimum_real_clearance_sampled": minsep,
            "continuous_empty_motion": {
                "relative_angle_reduction": "jaw/jaw = one jaw rotated by sum of both closure magnitudes around the common axis; jaw/fixed = own angle",
                "one_dimensional_step_deg": empty_step,
                "max_surface_radius_mm": rad,
                "max_displacement_to_nearest_sample_mm": empty_displacement,
                "sampled_min_clearance_mm": dense,
                "certified_lower_bound_clearance_mm": certified,
            },
            "loaded_symmetric_station_count": 101,
            "peak_combined_clip_into_visual_jaws_mm3_sampled": vrmax,
            "peak_combined_sample_closure": vc_at,
            "endpoints_and_quarters": {
                str(k / 100): {
                    "clip_vs_left_and_right_visual_overlap_mm3": v[0],
                    "clip_vs_left_and_right_visual_gap_mm": v[2],
                    "clip_vs_proxy_min_gap_mm": v[1],
                }
                for k, v in vends.items()
            },
        },
        "limitations": "Closed-volume intersection is sampled, not continuously certified; finite-clip penetration upper bound uses a separate continuous bound, not Unity contact dynamics. Under-filled proxy shells are not passage envelopes.",
    }
    return fp.getvalue().encode(), fig


def main():
    ap = argparse.ArgumentParser(description=__doc__)
    here = Path(__file__).resolve().parents[1]
    ap.add_argument("--visual", type=Path, default=here.parent / "clip_applier.glb")
    ap.add_argument("--companion", type=Path, default=here)
    mode = ap.add_mutually_exclusive_group()
    mode.add_argument("--check", action="store_true", help="read-only QA (default)")
    mode.add_argument(
        "--rebuild",
        action="store_true",
        help="write proxy GLB/spec/labels, regenerate CSV and fit report. Default: check existing files without writing.",
    )
    args = ap.parse_args()
    C = args.companion
    vis = Glb(args.visual)
    sfile = C / "proxy_spec.json"
    pfile = C / "proxy_reference.glb"
    rfile = C / "clip_applier_contact_reference.json"
    csvfile = C / "geometry" / "pose_gaps.csv"
    repfile = C / "collision-qa" / "geometry_validation.json"
    derived = contact(vis)
    if args.rebuild:
        (C / "geometry").mkdir(parents=True, exist_ok=True)
        (C / "collision-qa").mkdir(parents=True, exist_ok=True)
        binary, spec = make_proxy(vis)
        pfile.write_bytes(binary)
        sfile.write_bytes(js(spec))
        rfile.write_bytes(js(derived))
    spec = json.loads(sfile.read_text())
    ref = json.loads(rfile.read_text())
    assert ref == derived, "Contact reference differs from the actual indexed visual"
    pq = Glb(pfile)
    csvdata, report = audit(vis, pq, spec, ref)
    if args.rebuild:
        csvfile.write_bytes(csvdata)
        repfile.write_bytes(js(report))
    else:
        assert csvdata == csvfile.read_bytes(), "Pose table differs"
        old = json.loads(repfile.read_text())

        def approx(a, b):
            if isinstance(a, dict):
                return a.keys() == b.keys() and all(
                    approx(v, b[k]) for k, v in a.items()
                )
            if isinstance(a, (list, tuple)):
                return len(a) == len(b) and all(approx(x, y) for x, y in zip(a, b))
            return (
                abs(a - b) < 1e-7
                if isinstance(a, (int, float)) and not isinstance(a, bool)
                else a == b
            )

        assert approx(report, old), "QA report differs from current serialized inputs"
    print(
        json.dumps(
            {
                "mode": "rebuild" if args.rebuild else "check",
                "proxy_pieces": len(spec["proxies"]),
                "proxy_triangles": spec["triangles_total"],
                "both_files_parsed": True,
                "visual_sha256": dig(vis.path),
                "proxy_sha256": dig(pfile),
                "worst_sample_visual_penetration_mm": report["finite_contact"][
                    "peak_into_seat_mm_grid"
                ],
                "continuous_upper_bound_mm": report["finite_contact"][
                    "continuous_upper_bound_all_clip_points_into_bed_plane_mm"
                ],
                "sampled_min_loaded_clip_proxy_gap_mm": report["proxy"][
                    "min_clip_to_any_proxy_gap_mm_sampled"
                ],
            },
            indent=2,
        )
    )


if __name__ == "__main__":
    main()
