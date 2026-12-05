#!/usr/bin/env python3
"""Original fixed simulation model. No asset inputs. Build from any working directory.
Design computations in mm; GLB accessors and node translations in metres.
"""

import hashlib, json, math, struct
from pathlib import Path
from collections import OrderedDict
import numpy as np
from scipy.spatial import ConvexHull

OUT = Path(__file__).resolve().parents[1]
COMP = OUT / "companion"
VERIFY = COMP / "verification"
BASE = "64de7dae8d29b2a7648f5bee1cd248928729036e"
TAU = 2 * math.pi
unit = lambda v: np.asarray(v) / np.linalg.norm(v, axis=-1, keepdims=True)


def sha(p):
    return hashlib.sha256(Path(p).read_bytes()).hexdigest()


def write(p, d):
    p.write_text(json.dumps(d, indent=2, allow_nan=False) + "\n", encoding="utf-8")


def mm(v):
    return (np.array(v, dtype=float) * 0.001).round(12).tolist()


I = [0, 0, 0, 1]
ZERO = [0, 0, 0]
ONE = [1, 1, 1]
# Linear glTF factors, not display RGB. No colour carries activation semantics.
PALETTE = {
    "hook_handle_surface": ([0.124, 0.214, 0.264], 0.13, 0.36),
    "hook_grip_surface": ([0.028, 0.042, 0.047], 0.02, 0.68),
    "hook_trim_surface": ([0.018, 0.235, 0.244], 0.32, 0.31),
    "hook_ferrule_surface": ([0.30, 0.35, 0.36], 0.78, 0.31),
    "hook_shaft_surface": ([0.026, 0.045, 0.052], 0.09, 0.37),
    "hook_neck_surface": ([0.052, 0.088, 0.093], 0.09, 0.37),
    "hook_electrode_surface": ([0.56, 0.60, 0.62], 0.87, 0.23),
    "hook_proxy_surface": ([0.19, 0.46, 0.37], 0, 0.63),
}


class Scene:
    def __init__(self, root):
        self.bin = bytearray()
        self.access = []
        self.views = []
        self.meshes = []
        self.nodes = []
        self.materials = []
        self.mi = {}
        self.node(root)

    def node(self, name, parent=None, origin=None, mesh=None, extras=None):
        n = {"name": name}
        idx = len(self.nodes)
        self.nodes.append(n)
        if parent is not None:
            self.nodes[parent].setdefault("children", []).append(idx)
        if origin is not None and np.any(origin):
            n["translation"] = mm(origin)
        if mesh is not None:
            n["mesh"] = mesh
        if extras:
            n["extras"] = extras
        return idx

    def mat(self, name):
        if name not in self.mi:
            col, metal, rough = PALETTE[name]
            self.mi[name] = len(self.materials)
            self.materials.append(
                {
                    "name": name,
                    "pbrMetallicRoughness": {
                        "baseColorFactor": col + [1],
                        "metallicFactor": metal,
                        "roughnessFactor": rough,
                    },
                    "alphaMode": "OPAQUE",
                    "doubleSided": False,
                }
            )
        return self.mi[name]

    def buf(self, arr, typ, target):
        while len(self.bin) % 4:
            self.bin += b"\0"
        a = np.ascontiguousarray(arr, dtype="<u2" if typ == "SCALAR" else "<f4")
        o = len(self.bin)
        self.bin.extend(a.tobytes())
        vi = len(self.views)
        self.views.append(
            {"buffer": 0, "byteOffset": o, "byteLength": a.nbytes, "target": target}
        )
        ac = {
            "bufferView": vi,
            "componentType": 5123 if typ == "SCALAR" else 5126,
            "count": len(a),
            "type": typ,
        }
        if typ != "SCALAR":
            ac.update(min=a.min(0).tolist(), max=a.max(0).tolist())
        self.access.append(ac)
        return len(self.access) - 1

    def solid(self, name, v, f, mat, parent=0, origin=(0, 0, 0), hard=None):
        v = np.array(v, float)
        f = np.array(f, int)
        hard = hard or {}
        n = np.zeros_like(v)
        F = unit(np.cross(v[f[:, 1]] - v[f[:, 0]], v[f[:, 2]] - v[f[:, 0]]))
        # Corner-angle weighted geometric normals; planar end caps have independent attribute vertices.
        for i in range(3):
            ea = unit(v[f[:, (i + 1) % 3]] - v[f[:, i]])
            eb = unit(v[f[:, (i + 2) % 3]] - v[f[:, i]])
            ang = np.arccos(np.sum(ea * eb, axis=1).clip(-1, 1))
            good = np.array([j not in hard for j in range(len(f))])
            np.add.at(n, f[good, i], F[good] * ang[good, None])
        lengths = np.linalg.norm(n, axis=1)
        n[lengths > 1e-13] /= lengths[lengths > 1e-13, None]
        groups = OrderedDict()
        for i, m in enumerate(mat):
            groups.setdefault(m, []).append(i)
        prim = []
        maps = {}
        for k, ids in groups.items():
            p = []
            q = []
            ix = []
            seen = {}
            for i in ids:
                for j in f[i]:
                    normal = tuple(hard[i]) if i in hard else tuple(n[j])
                    key = (int(j), normal)
                    if key not in seen:
                        seen[key] = len(p)
                        p.append(v[j])
                        q.append(normal)
                    ix.append(seen[key])
            maps[k] = ids
            prim.append(
                {
                    "attributes": {
                        "POSITION": self.buf(
                            (np.array(p) - origin) * 0.001, "VEC3", 34962
                        ),
                        "NORMAL": self.buf(q, "VEC3", 34962),
                    },
                    "indices": self.buf(ix, "SCALAR", 34963),
                    "material": self.mat(k),
                    "mode": 4,
                }
            )
        self.meshes.append({"name": name, "primitives": prim})
        self.node(name, parent, origin if parent == 0 else None, len(self.meshes) - 1)
        return maps

    def save(self, p):
        d = {
            "asset": {
                "version": "2.0",
                "generator": "NYC rehearsal | original fixed L-hook v1",
            },
            "scene": 0,
            "scenes": [{"name": "fixed_reference", "nodes": [0]}],
            "nodes": self.nodes,
            "meshes": self.meshes,
            "materials": self.materials,
            "buffers": [{"byteLength": len(self.bin)}],
            "bufferViews": self.views,
            "accessors": self.access,
        }
        j = json.dumps(d, separators=(",", ":")).encode()
        j += b" " * (-len(j) % 4)
        b = bytes(self.bin) + b"\0" * (-len(self.bin) % 4)
        p.write_bytes(
            struct.pack("<4sII", b"glTF", 2, 28 + len(j) + len(b))
            + struct.pack("<I4s", len(j), b"JSON")
            + j
            + struct.pack("<I4s", len(b), b"BIN\0")
            + b
        )


def radial(z, rx, ry=None, cy=0, n=32):
    a = np.arange(n) * TAU / n
    return np.column_stack(
        (rx * np.cos(a), cy + (rx if ry is None else ry) * np.sin(a), np.full(n, z))
    )


def loft(rings, material, axis0=(0, 0, -1), axis1=(0, 0, 1), pole=None):
    n = len(rings[0])
    v = list(np.vstack(rings))
    f = []
    m = []
    hard = {}

    def add(face, k):
        f.append(face)
        m.append(k)

    for s in range(len(rings) - 1):
        for j in range(n):
            a = s * n + j
            b = s * n + (j + 1) % n
            add([a, b, b + n], material(s, j))
            add([a, b + n, a + n], material(s, j))
    for low in [True, False]:
        o = 0 if low else (len(rings) - 1) * n
        ci = len(v)
        v.append(rings[0 if low else -1].mean(0) if low or pole is None else pole)
        for j in range(n):
            if low or pole is None:
                hard[len(f)] = axis0 if low else axis1
            a, b = o + j, o + (j + 1) % n
            add(
                [ci, b, a] if low else [a, b, ci],
                material(0 if low else len(rings) - 2, j),
            )
    return np.array(v), np.array(f), m, hard


def toroot(rings):
    return np.array(rings)


def make():
    COMP.mkdir(exist_ok=True)
    VERIFY.mkdir(exist_ok=True)
    S = Scene("hook_root")
    P = Scene("hook_proxy_root")
    parts = {}
    carriers = []
    proxies = []
    cmap = {}

    def emit(name, v, f, m, h, zone, ori=ZERO):
        S.solid(name, v, f, m, origin=ori, hard=h)
        b = np.array(v)
        parts[name] = {
            "origin_mm": list(ori),
            "min_root_mm": b.min(0).round(7).tolist(),
            "max_root_mm": b.max(0).round(7).tolist(),
            "triangles": len(f),
            "role": zone,
        }

    def px(name, parent, rings, origin, role):
        if parent not in cmap:
            carrier = "attach_" + parent
            cmap[parent] = P.node(carrier, 0, origin)
            carriers.append(
                {
                    "name": carrier,
                    "target_node": parent,
                    "visual_parent_path": "hook_root/" + parent,
                    "rest_translation_in_visual_root_m": mm(origin),
                    "attachment": "Graft under the exact visual node; reset carrier local position, rotation and scale to identity.",
                }
            )
        v = np.round(np.vstack(rings), 9)
        h = ConvexHull(v)
        uniq = np.sort(np.unique(h.simplices))
        vs = v[uniq]
        fs = np.searchsorted(uniq, h.simplices)
        tr = vs[fs]
        bad = (
            np.sum(
                np.cross(tr[:, 1] - tr[:, 0], tr[:, 2] - tr[:, 0]) * h.equations[:, :3],
                1,
            )
            < 0
        )
        fs[bad] = fs[bad][:, [0, 2, 1]]
        P.solid(
            name, vs, fs, ["hook_proxy_surface"] * len(fs), cmap[parent], origin=origin
        )
        proxies.append(
            {
                "id": name,
                "parent_node": parent,
                "carrier_node": "attach_" + parent,
                "reference_mesh_node": name,
                "shape": "convex_hull",
                "role": role,
                "local_transform": "identity; vertices in named visual parent frame",
                "triangles": len(fs),
            }
        )

    # Molded handle: a single continuous shell with a bi-lateral overmould, integral tactile ribs,
    # a flush dorsal index and two restrained accent bands. No switches, hinges or loose ornaments.
    hp = np.array(
        [
            [-126, 3.7, 4.0, -3.2],
            [-125.3, 5.8, 6.1, -3.2],
            [-123, 7.1, 7.4, -3.0],
            [-119, 7.4, 7.8, -2.9],
            [-115, 7.2, 7.6, -2.5],
            [-112, 7.5, 8.1, -2.2],
            [-109, 8.2, 9.0, -1.9],
            [-101, 9.1, 10.2, -1.6],
            [-89, 10.15, 11.4, -1.4],
            [-78, 10.4, 11.6, -1.2],
            [-65, 10.0, 10.8, -0.9],
            [-53, 8.65, 9.45, -0.6],
            [-44, 7.8, 8.65, -0.6],
            [-36, 7.55, 8.3, -0.3],
            [-30, 8.1, 8.65, -0.15],
            [-25, 8.7, 9.1, 0],
            [-21, 8.35, 8.6, 0],
            [-18, 7.3, 7.5, 0],
            [-14.5, 6.1, 6.15, 0],
            [-12.8, 5.8, 5.85, 0],
            [-9.6, 5.05, 5.05, 0],
            [-6.0, 4.35, 4.35, 0],
            [-1.2, 3.85, 3.85, 0],
            [0, 3.45, 3.45, 0],
        ]
    )
    ribs = [-89, -82, -75, -68, -61, -54]
    zs = sorted(
        set(hp[:, 0])
        | {
            -113,
            -111.6,
            -14,
            -12.9,
            -7,
            -3.0,
            -22.4,
            -20.6,
            -40,
            -35,
            -29,
            -98,
            -95,
            -49,
        }
        | {-107, -106, -104.5, -102.0, -97, -92, -58, -49, -46, -44.5, -43.5, -43}
        | {x + d for x in ribs for d in [-1.15, 0, 1.15]}
    )
    n = 40
    a = np.arange(n) * TAU / n

    def surf(z, ang):
        lateral = np.abs(np.cos(ang))
        span = np.maximum(0, 1 - ((z + 74) / 32) ** 4)
        pad = np.clip((lateral - 0.48) / 0.38, 0, 1) * span
        rib = max(0, max(1 - abs(z - c) / 1.15 for c in ribs))
        return pad * (0.15 + 0.48 * rib)

    rings = []
    for z in zs:
        rx, ry, cy = [np.interp(z, hp[:, 0], hp[:, i]) for i in [1, 2, 3]]
        blend = np.clip(min((z + 122) / 12, (-z - 12) / 10), 0, 1)
        expo = 1 - 0.14 * blend
        side = np.arcsin(np.sin(a))
        distance_to_end = min(abs(z + 107), abs(z + 43))
        width = (
            np.interp(
                distance_to_end,
                [0, 1, 2.5, 5, 10, 16],
                [0.21, 0.32, 0.46, 0.62, 0.73, 0.76],
            )
            if -107 <= z <= -43
            else np.interp(distance_to_end, [0, 8], [0.21, math.pi / 4])
        )
        magnitude = np.abs(side)
        wside = np.sign(side) * np.where(
            magnitude <= math.pi / 4,
            magnitude * width / (math.pi / 4),
            width + (magnitude - math.pi / 4) * (math.pi / 2 - width) / (math.pi / 4),
        )
        c = np.sign(np.cos(a)) * np.cos(wside)
        s = np.sin(wside)
        q = surf(z, np.arctan2(s, c))
        rings.append(
            np.column_stack(
                (
                    (rx + q) * np.sign(c) * abs(c) ** expo,
                    cy + (ry + q) * np.sign(s) * abs(s) ** expo,
                    np.full(n, z),
                )
            )
        )

    def handlemat(s, j):
        z = (zs[s] + zs[s + 1]) / 2
        t = (j + 0.5) * TAU / n
        if -113 < z < -111.6 or -14 < z < -12.9:
            return "hook_trim_surface"
        if z < -113 or -12.9 < z < -9.6:
            return "hook_grip_surface"
        if z >= -9.6:
            return "hook_ferrule_surface"
        # panel boundary wraps progressively away from each end of the saddle
        if -107 < z < -43 and abs(np.cos(t)) > math.cos(math.pi / 4):
            return "hook_grip_surface"
        if -40 < z < -29 and np.sin(t) > 0.956:
            return "hook_trim_surface"
        return "hook_handle_surface"

    v, f, m, h = loft(rings, handlemat)
    emit("hook_handle", v, f, m, h, "fixed handpiece; incidental only")
    # There is no distal joint. Separately named insulation, ferrule/nozzle and fixed electrode.
    sr = [radial(z, 2.5, n=48) for z in (0, 325.5)]
    v, f, m, h = loft(sr, lambda s, j: "hook_shaft_surface")
    emit("hook_shaft", v, f, m, h, "straight insulated shaft; inactive")
    px(
        "px_insulated_shaft",
        "hook_shaft",
        [r[::3] for r in sr],
        ZERO,
        "incidental_only",
    )
    nr = [
        (325.5, 2.5),
        (325.85, 2.46),
        (327.2, 2.24),
        (328.6, 1.86),
        (330, 1.60),
        (330.6, 1.57),
        (336, 1.31),
        (341.4, 0.99),
        (342.4, 0.95),
        (343.05, 0.90),
        (343.5, 0.78),
    ]
    offset = lambda z: 1.30 * (lambda t: t * t * (3 - 2 * t))(
        np.clip((z - 330) / 13.5, 0, 1)
    )
    nrings = [radial(z, r, cy=offset(z), n=32) for z, r in nr]
    v, f, m, h = loft(nrings, lambda s, j: "hook_neck_surface")
    emit("hook_neck", v, f, m, h, "insulated fixed transition, inactive", [0, 0, 325.5])
    for i, (lo, hi) in enumerate([(0, 4), (4, 7), (7, 10)]):
        px(
            "px_insulator_" + str(i + 1),
            "hook_neck",
            [r[::2] for r in nrings[lo : hi + 1]],
            [0, 0, 325.5],
            "incidental_only",
        )
    r = 0.55
    R = 1.45
    z0 = 351.2
    N = 32
    a = np.arange(N) * TAU / N
    cs = np.cos(a)
    sn = np.sin(a)
    rings = []
    tags = []

    def sweep(c, angle, rr, tag):
        V = np.array([0, math.cos(angle), math.sin(angle)])
        point = np.array(c) + [0, 1.30, 0]
        rings.append(point + rr * (np.outer(cs, [1, 0, 0]) + np.outer(sn, V)))
        tags.append(tag)

    sweep([0, 0, 343.5], 0, r, "stem")
    for angle in range(0, 91, 5):
        t = math.radians(angle)
        sweep(
            [0, -R + R * math.cos(t), z0 + R * math.sin(t)], t, r, "bend_" + str(angle)
        )
    for y, tag in [(-2.1, "limb"), (-2.75, "full_band"), (-3.20, "dome_0")]:
        sweep([0, y, z0 + R], math.pi / 2, r, tag)
    for angle in range(15, 90, 15):
        t = math.radians(angle)
        sweep(
            [0, -3.2 - r * math.sin(t), z0 + R],
            math.pi / 2,
            r * math.cos(t),
            "dome_" + str(angle),
        )
    pole = np.array([0, 1.3 - 3.2 - r, z0 + R])
    v, f, m, h = loft(rings, lambda s, j: "hook_electrode_surface", pole=pole)
    emit(
        "hook_electrode",
        v,
        f,
        m,
        h,
        "fixed metal; only the indexed contact patch is eligible",
        [0, 1.3, 343.5],
    )
    # Stable accessor triangle ordinals: there is exactly one material primitive on this rigid part.
    active = []
    for s, tag in enumerate(tags[:-1]):
        for j in range(N):
            strip = (20 <= j < 28) and (s >= tags.index("bend_30"))
            full = s >= tags.index("full_band")
            if strip or full:
                active.extend((2 * (s * N + j), 2 * (s * N + j) + 1))
    active += list(
        range(len(f) - N, len(f))
    )  # free dome pole triangles, not the proximal lid
    g = v[f[active]]
    area = float(
        0.5
        * np.linalg.norm(np.cross(g[:, 1] - g[:, 0], g[:, 2] - g[:, 0]), axis=1).sum()
    )
    for name, lo, hi in [
        ("stem", "stem", "bend_0"),
        ("heel_a", "bend_0", "bend_30"),
        ("heel_b", "bend_30", "bend_60"),
        ("heel_c", "bend_60", "bend_90"),
    ]:
        px(
            "px_electrode_" + name,
            "hook_electrode",
            [q[::2] for q in rings[tags.index(lo) : tags.index(hi) + 1]],
            [0, 1.3, 343.5],
            "candidate_only; test authored finite visual patch",
        )
    px(
        "px_electrode_limb",
        "hook_electrode",
        [q[::2] for q in rings[tags.index("bend_90") :]] + [pole.reshape(1, 3)],
        [0, 1.3, 343.5],
        "candidate_only; test authored finite visual patch",
    )
    tip = [0, -1.9, 353.2]
    datum = [0, 0, 330]
    grip = [0, -1.0, -70.0]
    axial = [0, 0, 353.2]
    fixed = [
        (
            "hook_active_tip",
            tip,
            "sample on cap/terminal-band boundary; +Z distal-most rim",
        ),
        ("hook_distal_datum", datum, "fixed station only; not a pivot"),
        ("hook_shaft_origin", ZERO, "shaft centre at handle junction"),
    ]
    for name, pos, role in fixed:
        S.node(name, 0, pos, extras={"role": role})
    S.save(OUT / "hook.glb")
    P.save(COMP / "proxy_reference.glb")
    visualsha = sha(OUT / "hook.glb")
    proxysha = sha(COMP / "proxy_reference.glb")
    total = sum(p["triangles"] for p in parts.values())
    unitdesc = "Right-handed glTF: +Z distal, +Y up, +X transverse. Model root at shaft centre/handle junction. Unity importer converts handedness once."

    def frame(name, role, pos, node=None):
        return {
            "name": name,
            "role": role,
            "source_node_path": ("hook_root/" + node) if node else None,
            "position_root_m": mm(pos),
            "rotation_local_to_root_xyzw": I,
        }

    ff = [frame(n, r, p, n) for n, p, r in fixed] + [
        frame(
            "hook_controller_grip",
            "illustrative fixed grip datum, device override required",
            grip,
        ),
        frame(
            "hook_trocar",
            "nominal straight-shaft registration, not a world-space port",
            [0, 0, 162.75],
        ),
        frame(
            "hook_axial_reach", "shaft-axis projection only; not a contact point", axial
        ),
    ]
    full = {
        "schema_version": 1,
        "asset": "hook.glb",
        "asset_sha256": visualsha,
        "reference_root": "hook_root",
        "coordinate_system": unitdesc,
        "rest_pose": "fixed",
        "frame_count": len(ff),
        "frames": ff,
        "hinge_root_m": None,
        "joint": None,
        "straight_station_interval_m": [0, 0.3255],
    }
    write(COMP / "hook_frames.json", full)
    loose = {
        "schema_version": 1,
        "model": "hook",
        "asset_sha256": visualsha,
        "cad_unit": "mm",
        "glb_unit": "m",
        "frame": unitdesc,
        "root": "hook_root",
        "rest_pose": "fixed",
        "hinge_center_mm": None,
        "hinge_axis": None,
        "left_range_x_deg": None,
        "right_range_x_deg": None,
        "joint": None,
        "fixed_distal_datum_mm": datum,
        "closed_tip_ref_mm": tip,
        "active_tip_root_m": mm(tip),
        "active_tip_ref_mm": tip,
        "axial_reach_ref_mm": axial,
        "free_end_pole_root_mm": [0, -2.45, 352.65],
        "datum_note": "closed_tip_ref_mm is a compatibility alias of the physical fixed active rim, NOT a closed-jaw state. The free-end pole and projected axial reach are distinct.",
        "rotation_local_to_root_xyzw": I,
        "triangles": total,
        "parts": parts,
        "detailed_frames_member": "hook_frames.json",
    }
    write(OUT / "frames.json", loose)
    write(COMP / "frames.json", loose)
    spec = {
        "schema_version": 1,
        "reference_type": "simulation sidecar; no runtime components",
        "owner": "B-William",
        "source": {
            "filename": "hook.glb",
            "sha256": visualsha,
            "unmodified_visual_root": "hook_root",
            "source_mesh_triangles": total,
        },
        "coordinate_system": unitdesc,
        "length_unit": "m unless explicitly suffixed",
        "pose": {"kind": "fixed", "hinge_in_root_m": None},
        "carriers": carriers,
        "proxies": proxies,
        "contact_regions": ["active_inner_limb_and_terminal"],
        "polygon_winding": "CCW from exterior in glTF. No second mirror under the glTF importer.",
    }
    write(COMP / "proxy_spec.json", spec)
    spans = []
    for i in active:
        if spans and i == spans[-1][1]:
            spans[-1][1] += 1
        else:
            spans.append([i, i + 1])
    contact = {
        "schema_version": 1,
        "reference_type": "simulation eligibility labels; no operating parameters or effects",
        "tool_instance_ids": ["hook"],
        "intended_owner": "B-William",
        "asset_fingerprints_sha256": {
            "hook.glb": visualsha,
            "proxy_reference.glb": proxysha,
            "proxy_spec.json": sha(COMP / "proxy_spec.json"),
        },
        "reference_root": "hook_root",
        "coordinates": unitdesc,
        "pose": "fixed",
        "hinge_root_m": None,
        "active_tip_root_m": mm(tip),
        "regions": [
            {
                "id": "active_inner_limb_and_terminal",
                "visual_node_path": "hook_root/hook_electrode",
                "geometry_frame": "hook_electrode",
                "local_origin_in_root_m": [0, 0.0013, 0.3435],
                "primitive_index": 0,
                "triangle_id_encoding": "zero-based [start,end) ranges into the indexed TRIANGLES primitive, in original accessor order; bind only to the matching visual SHA. triangle ordinal i uses indices[3*i:3*i+3].",
                "triangle_ranges": spans,
                "triangle_count": len(active),
                "area_mm2": round(area, 8),
                "area_method": "sum of Euclidean areas of the indexed rendered triangles; not a guessed circle or proxy area",
                "boundary": "Inner 90-degree azimuth sector from 30 degrees along heel through limb; entire final 0.45 mm band and rounded free-end dome. Other faces are ineligible.",
                "active_tip_marker": "hook_active_tip",
                "local_tip_m": mm(np.array(tip) - [0, 1.3, 343.5]),
            }
        ],
        "bend": {
            "angle_deg": 90,
            "cross_section_radius_m": 0.00055,
            "centerline_radius_m": 0.00145,
            "inner_radius_m": 0.0009,
            "center_of_arc_root_m": [0, -0.00015, 0.3512],
            "discrete_arc_step_deg": 5,
            "inner_polygon_apothem_m": round(0.0009 * math.cos(math.radians(2.5)), 12),
        },
        "incidental": [
            "hook_handle",
            "hook_shaft",
            "hook_neck",
            "all hook_electrode triangles outside the named ranges",
        ],
        "eligibility": "Only a hit inside a labelled triangle is a geometric candidate. A whole rigid mesh, proxy overlap, proximity to marker, disabled simulation state or material colour grants no action. Runtime owns input, events and effects.",
    }
    write(COMP / "hook_contact_reference.json", contact)
    profile = {
        "schema_version": 1,
        "profile_id": "hook.physics_alignment.v1",
        "scope": "Asset-side offline adapter, not auto-loaded. Simulation only; no clinical or electrical model.",
        "tool_ids": ["hook"],
        "reference_code": {
            "main_commit": BASE,
            "runtime_class": "SurgSim.Hook (L-shaped); not the separate JHookCautery library variant",
        },
        "assets": {
            "default": "hook.glb",
            "variants": [
                {
                    "file": "hook.glb",
                    "sha256": visualsha,
                    "authored_rest": "fixed",
                    "default_controller": "rigid",
                    "embedded_jaw_animation": None,
                }
            ],
            "loose_frames": "frames.json",
            "loose_frames_sha256": sha(OUT / "frames.json"),
            "companion_directory": "companion",
            "full_frames_member": "hook_frames.json",
            "contact_member": "hook_contact_reference.json",
            "proxy_spec_member": "proxy_spec.json",
            "proxy_visual_member": "proxy_reference.glb",
        },
        "mount": {
            "imported_semantic_root": "hook_root",
            "parent_space": "B tip frame, metres, +Z distal; use one pose driver",
            "tracking_anchor": "hook_active_tip: fixed off-axis point on the rendered terminal rim",
            "authored_root_to_closed_tip_m": mm(tip),
            "tip_from_imported_visual_root": {
                "position_m": [0, 0.0019, -0.3532],
                "rotation_xyzw": I,
            },
            "scale": ONE,
            "hinge_in_tip_m": None,
            "local_hinge_rotation_axis": None,
            "raw_gltf_to_unity_position_diagonal": [-1, 1, 1],
            "raw_gltf_to_unity_quaternion_xyzw_component_factors": [1, -1, -1, 1],
            "rigid_composition": "Unity mount t=-H*tip, R=identity; H=diag(-1,1,1) only for raw glTF numbers, never apply another flip to an imported Transform.",
        },
        "input": {
            "telemetry": "Shipped fixed L-hook reports jaw=0 while simulated activation is held; jaw=1 otherwise. Not a degree of freedom.",
            "range": [0, 1],
            "reset_jaw": 1,
            "drive": "no geometry animation; preserve B-owned simulated state and existing telemetry",
            "linear_deg_at_jaw_0_then_1": {},
        },
        "registration": {
            "root_from_asset_grip": {"position_m": mm(grip), "rotation_xyzw": I},
            "asset_grip_from_closed_tip": {
                "position_m": mm(np.array(tip) - grip),
                "rotation_xyzw": I,
            },
            "world_from_root": "Use a calibrated device-to-grip solve OR the desktop tip solve, never both.",
            "scene_port": {
                "default_shaft_station_m": 0.16275,
                "straight_interval_m": [0, 0.3255],
                "override": "Fixed scenario port is authoritative; reject out-of-span.",
            },
        },
        "contact": {
            "finite_region": "active_inner_limb_and_terminal",
            "finite_contact_member": "hook_contact_reference.json",
            "candidate_only_proxy_meshes": True,
            "inactive_shafts": ["hook_shaft", "hook_neck"],
            "shipped_probe_not_asset_geometry": {
                "radius_m": 0.0015,
                "center_tip_m": [0, -0.002, 0],
                "note": "Procedural L-hook overlap query is not equivalent to the finite face set. Do not reuse it as proof of active patch contact.",
            },
            "contact_offset_m": None,
            "force": None,
            "thermal_model": None,
        },
        "binding_status": {
            "main": "Unintegrated offline asset. B owns instrument import, runtime contact filtering and all events; no animation binding required. Does not replace the J-hook.",
            "proxy_attachment": "Only graft the three documented carriers at identity. Do not render proxy, add an active solid, or attach duplicate bodies.",
            "release_gate": "Check native scale, off-axis tip mapping, inactive shaft rejection and UI/telemetry unchanged in Unity. No runtime results claimed.",
        },
        "sources": {
            "asset_spec": "../TOOL_SPEC.md",
            "review": "../TOOL_REVIEW.md",
            "reference": "../grasper/frames.json",
            "physics_template": "../grasper/physics_profile.json",
            "shaft_source": "../grasper/companion-v2/motion-render/raw/shaft_step.json",
            "runtime": "unity/Assets/Scripts/Runtime/Instruments/Hook.cs (repository root)",
        },
    }
    write(OUT / "physics_profile.json", profile)
    write(COMP / "physics_profile.json", profile)
    print(
        f'visual {total} triangles / {len(S.materials)} materials; proxy {sum(p["triangles"] for p in proxies)} triangles; active {len(active)} faces {area:.8f} mm²'
    )


if __name__ == "__main__":
    make()
