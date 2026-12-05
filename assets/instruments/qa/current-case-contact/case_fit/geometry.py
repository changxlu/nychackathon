"""Pinned GLB inputs, root-space pose geometry (mm) and double-precision FCL surface queries."""

from hashlib import sha256, sha1
from io import BytesIO
import json, math, re, struct, subprocess, zipfile
from pathlib import Path
import numpy as np
import trimesh
import fcl

MAIN = "69cc63df7d9c3062cb56e4356f3798248b5ec2ac"
HOOK = "e1c856726d9413df1dada0e4bc88343ac898a79a"
SCISS = "759708f4aec2a2b7e97b97acbeb28f33fddf5df2"
VHASH = {
    "hook": "7b47ea4c072eca259ae7d6bf1fef5c3a02a370ef9d04b8638804702bb410ee85",
    "clip_applier": "7fa6c49bf0c430ec24d50fabdc72cac9dbc2a776a47b82979679977ad011b9b5",
    "scissors": "cb07db253de5092560ab8da08990a166f0a64d0ca382c1f09224e939a725f6c1",
}
IDS = {
    "cystic_duct",
    "cystic_artery",
    "common_bile_duct",
    "common_hepatic_duct",
    "right_hepatic_artery",
}
E = 1e-5  # numeric guard, mm (not a safety margin)


def require(ok, msg):
    if not ok:
        raise ValueError(msg)


def unit(x):
    x = np.asarray(x, float)
    require(np.isfinite(x).all() and np.linalg.norm(x) > 1e-10, "bad direction")
    return x / np.linalg.norm(x)


def rot(a, deg):
    a = unit(a)
    c = np.cos(np.deg2rad(deg))
    s = np.sin(np.deg2rad(deg))
    x, y, z = a
    K = np.array([[0, -z, y], [z, 0, -x], [-y, x, 0]])
    return np.eye(3) * c + (1 - c) * np.outer(a, a) + s * K


def dig(b):
    return sha256(b).hexdigest()


class Inputs:
    def __init__(self, repo, cache):
        self.repo, self.cache, self.receipt = Path(repo), Path(cache), {}

    def blob(self, rev, path):
        key = f"{rev}:{path}"
        cmd = ["git", "-C", str(self.repo)]
        b = subprocess.check_output(cmd + ["cat-file", "blob", key])
        h = subprocess.check_output(cmd + ["rev-parse", key]).decode().strip()
        require(
            h == sha1(b"blob " + str(len(b)).encode() + b"\0" + b).hexdigest(),
            key + " invalid Git blob",
        )
        self.receipt[key] = {"git_blob": h, "sha256": dig(b)}
        return b

    def j(self, rev, p):
        return json.loads(self.blob(rev, p))

    def mesh(self, case, file):
        require(Path(file).name == file and file.endswith(".glb"), "unsafe mesh path")
        p = f"assets/{case}/{file}"
        ptr = self.blob(MAIN, p)
        m = re.fullmatch(
            rb"version https://git-lfs.github.com/spec/v1\noid sha256:([0-9a-f]{64})\nsize (\d+)\n?",
            ptr,
        )
        require(m, "expected pinned LFS pointer " + p)
        h = m[1].decode()
        b = (self.cache / p).read_bytes()
        require(dig(b) == h and len(b) == int(m[2]), "wrong LFS bytes: " + p)
        self.receipt[f"{MAIN}:{p}"].update(payload_sha256=h, payload_bytes=len(b))
        scene = trimesh.load(BytesIO(b), file_type="glb", force="scene", process=False)
        mesh = scene.to_geometry()
        require(isinstance(mesh, trimesh.Trimesh), "expected triangle mesh " + p)
        mesh = mesh.copy()
        mesh.apply_scale(1000.0)
        mesh.merge_vertices(merge_tex=True, merge_norm=True, digits_vertex=8)
        require(
            mesh.is_volume
            and mesh.is_watertight
            and mesh.is_winding_consistent
            and mesh.body_count == 1
            and min(mesh.area_faces) > 1e-12,
            "invalid volume " + p,
        )
        self.receipt[f"{MAIN}:{p}"].update(
            triangles=len(mesh.faces), components=1, watertight=True
        )
        return mesh

    def visual(self, tool):
        base = "assets/instruments/" + tool + "/"
        sha = {"hook": HOOK, "clip_applier": MAIN, "scissors": SCISS}[tool]
        f = self.j(sha, base + "frames.json")
        require(f["asset_sha256"] == VHASH[tool], "foreign frames")
        if tool == "clip_applier":
            z = zipfile.ZipFile(BytesIO(self.blob(MAIN, base + "clip_applier.glb.zip")))
            require(z.namelist() == ["clip_applier.glb"], "bad clip archive")
            b = z.read("clip_applier.glb")
            station = self.j(SCISS, base + "frames.json")["action_geometry"]["clip"]
            require(
                station["immutable_reference_visual_sha256"] == VHASH[tool], "wrong action station"
            )
            f["audit_station"] = station["action_station_root_mm"]
        else:
            b = (self.cache / base / (tool + ".glb")).read_bytes()
        require(dig(b) == VHASH[tool], "wrong authoring-reference visual " + tool)
        receipt = self.j(SCISS, "assets/instruments/qa/loader-pickup/action-frame-merge.json")[
            tool
        ]
        if tool == "clip_applier":
            candidate = (self.cache / base / "clip_applier_loader.glb").read_bytes()
            require(
                dig(candidate)
                == receipt["full_visual"]
                == "6ed9b86e047492de38d3901625a9043c4a4ba42d2048b1a3837dc920f155acfa",
                "incorrect loader visual",
            )
            a, k = GLB(b), GLB(candidate)
            require(
                a.g["meshes"] == k.g["meshes"]
                and a.g["accessors"] == k.g["accessors"]
                and a.g["bufferViews"] == k.g["bufferViews"]
                and a.b == k.b,
                "loader/reference geometry differs",
            )
            require(
                set(k.off) - set(a.off) == {"clip_applier_tip_ref_closed"}
                and all(np.array_equal(v, k.off[n]) for n, v in a.off.items()),
                "loader/reference poses differ",
            )
            self.receipt["visual/clip_applier_authoring_reference"] = {
                "sha256": dig(b),
                "bytes": len(b),
                "all_binary_buffers_mesh_definitions_accessors_and_rest_offsets_equal_loader": True,
            }
            b = candidate
        require(dig(b) == receipt["full_visual"], "loader pick-up mismatch")
        self.receipt["visual/" + tool] = {"sha256": dig(b), "bytes": len(b)}
        return b, f, self.j(sha, base + "companion/" + tool + "_contact_reference.json")


class GLB:
    def __init__(self, b):
        magic, version, size, n, tag = struct.unpack_from("<4sIII4s", b)
        require((magic, version, size, tag) == (b"glTF", 2, len(b), b"JSON"), "invalid GLB")
        self.g = json.loads(b[20 : 20 + n])
        bl, bt = struct.unpack_from("<I4s", b, 20 + n)
        require(bt == b"BIN\x00" and bl + 28 + n == len(b), "invalid BIN")
        self.b = b[28 + n :]
        ns = self.g["nodes"]
        self.byname = {n["name"]: i for i, n in enumerate(ns)}
        require(len(ns) == len(self.byname), "duplicate node names")
        self.off = {}

        def walk(i, t):
            v = ns[i]
            require(
                "matrix" not in v
                and np.allclose(v.get("rotation", [0, 0, 0, 1]), [0, 0, 0, 1])
                and np.allclose(v.get("scale", [1, 1, 1]), 1),
                "unexpected non-identity at rest",
            )
            t = t + np.array(v.get("translation", [0, 0, 0])) * 1000
            self.off[v["name"]] = t
            for j in v.get("children", []):
                walk(j, t)

        for i in self.g["scenes"][self.g.get("scene", 0)]["nodes"]:
            walk(i, np.zeros(3))
        require(len(self.off) == len(ns), "unreachable node")

    def acc(self, i):
        a = self.g["accessors"][i]
        v = self.g["bufferViews"][a["bufferView"]]
        require("sparse" not in a and v.get("buffer", 0) == 0, "unsupported accessor")
        dt = np.dtype({5126: "<f4", 5123: "<u2", 5125: "<u4", 5121: "u1"}[a["componentType"]])
        dim = {"SCALAR": 1, "VEC3": 3}[a["type"]]
        return np.ndarray(
            (a["count"], dim),
            dt,
            self.b,
            v.get("byteOffset", 0) + a.get("byteOffset", 0),
            strides=(v.get("byteStride", dt.itemsize * dim), dt.itemsize),
        ).copy()

    def parts(self):
        parts = []
        for n in self.g["nodes"]:
            if "mesh" not in n:
                continue
            for i, p in enumerate(self.g["meshes"][n["mesh"]]["primitives"]):
                require(p.get("mode", 4) == 4, "not triangles")
                v = self.acc(p["attributes"]["POSITION"]).astype(float) * 1000
                f = self.acc(p["indices"]).reshape(-1, 3).astype(np.int32)
                dv = None
                if "targets" in p:
                    require(
                        self.g["meshes"][n["mesh"]]["extras"]["targetNames"] == ["Formed"],
                        "unexpected morph",
                    )
                    dv = self.acc(p["targets"][0]["POSITION"]).astype(float) * 1000
                parts.append((n["name"], i, self.off[n["name"]], v, f, dv))
        return parts


def bvh(v, f):
    model = fcl.BVHModel()
    model.beginModel(len(f), len(v))
    model.addSubModel(
        np.ascontiguousarray(v, dtype=float), np.ascontiguousarray(f, dtype=np.int32)
    )
    model.endModel()
    return fcl.CollisionObject(model)


class Tool:
    def __init__(self, name, inputs):
        self.name = name
        b, frames, contact = inputs.visual(name)
        g = GLB(b)
        self.parts = g.parts()
        self.frames = frames
        self.cache = {}
        self.moving = 0.0
        self.intrinsic = {}
        self.signs = frames.get("left_range_x_deg"), frames.get("right_range_x_deg")
        self.names = [p[0] for p in self.parts]
        require(any(s.endswith("_shaft") for s in self.names), "missing shaft")
        for n, i, o, v, f, dv in self.parts:
            if "_jaw_" in n:
                self.moving = max(
                    self.moving,
                    np.linalg.norm(v[:, 1:], axis=1).max()
                    * math.radians(abs(self.signs[int(n.endswith("_right"))][1])),
                )
            if dv is not None:
                self.moving = max(self.moving, np.linalg.norm(dv, axis=1).max())
        if name == "hook":
            require(
                contact["asset_fingerprints_sha256"]["hook.glb"] == VHASH[name], "hook patch hash"
            )
            self.anchor = np.array(frames["active_tip_ref_mm"])
            reg = contact["regions"][0]
            n, i, o, v, f, dv = next(
                p
                for p in self.parts
                if p[0] == "hook_electrode" and p[1] == reg["primitive_index"]
            )
            ids = np.concatenate([np.arange(a, b) for a, b in reg["triangle_ranges"]])
            tri = (v + o)[f[ids]]
            dist = np.linalg.norm(
                trimesh.triangles.closest_point(tri, np.broadcast_to(self.anchor, (len(tri), 3)))
                - self.anchor,
                axis=1,
            )
            self.patch_error = float(np.min(dist))
            require(self.patch_error < 0.0001, "hook active rim not on bound patch")
            self.patch = bvh(v + o - self.anchor, f[ids])
            self.intrinsic = {"active_patch_faces": len(ids), "rim_to_patch_mm": self.patch_error}
        elif name == "scissors":
            require(contact["visual_sha256"] == VHASH[name], "scissors patch hash")
            self.dat = []
            for k, side in [
                ("scissors_cutting_point", "left"),
                ("scissors_opposing_edge_point", "right"),
            ]:
                dat = contact["datums"][k]
                n, i, o, v, f, dv = next(p for p in self.parts if p[0] == name + "_jaw_" + side)
                q = np.array(dat["parent_local_m"]) * 1000
                require(
                    np.linalg.norm(np.array(dat["barycentric"]) @ v[f[dat["source_triangle"]]] - q)
                    < 1e-5
                    and np.linalg.norm(g.off[k] - o - q) < 1e-7,
                    "moving datum not bound",
                )
                rr = next(x for x in contact["regions"] if x["region_id"].startswith(side))
                poly = next(
                    x
                    for x in rr["triangle_source_map"]
                    if x["visual_triangle_index"] == dat["source_triangle"]
                )["polygon_jaw_local_m"]
                p = np.array(poly) * 1000
                tri = p[[[0, j, j + 1] for j in range(1, len(p) - 1)]]
                require(
                    min(
                        np.linalg.norm(
                            trimesh.triangles.closest_point(tri, np.tile(q, (len(tri), 1))) - q,
                            axis=1,
                        )
                    )
                    < 1e-5,
                    "datum outside active finite land",
                )
                self.dat.append((n, o, q))
            self.anchor = np.mean([o + q for _, o, q in self.dat], axis=0)
        else:
            require(contact["visual_sha256"] == VHASH[name], "clip seat hash")
            self.anchor = np.array(frames["audit_station"])
            n, i, o, v, f, dv = next(p for p in self.parts if p[0] == "clip_applier_clip")
            require(dv is not None, "missing Formed morph")
            self.clip = o, v, f, dv
        self.probes0, self.probes1 = (
            (self.probes(0), self.probes(1)) if name != "hook" else (None, None)
        )
        self.intrinsic.update(
            anchor_root_mm=self.anchor.tolist(),
            whole_visual_mesh_primitives=self.names,
            max_point_motion_mm_per_closure=self.moving,
        )
        if name != "hook":
            self.intrinsic.update(
                open_markers_root_mm=self.probes0.tolist(),
                closed_markers_root_mm=self.probes1.tolist(),
                left_right_open_to_closed_angle_deg=[
                    [self.angle(name + "_jaw_" + s, c) for c in (0, 1)] for s in ("left", "right")
                ],
            )

    def angle(self, n, c):
        return self.signs[int(n.endswith("_right"))][1] * (
            c if self.name == "clip_applier" else 1 - c
        )

    def probes(self, c):
        if self.name == "scissors":
            return np.array([o + rot([1, 0, 0], self.angle(n, c)) @ q for n, o, q in self.dat])
        o, v, f, dv = self.clip
        tri = (o + v + c * dv)[f]
        result = []
        # Inward arm faces, not the OUTER arm/bed pair. Intersect x=0,z=station inside their actual indexed triangles.
        for sign, inds in [(1, [74, 75]), (-1, [40, 41])]:
            hits = []
            for i in inds:
                pts = tri[i]
                w = np.linalg.solve(
                    np.array([pts[:, 0], pts[:, 2], np.ones(3)]), [0, self.anchor[2], 1]
                )
                norm = unit(np.cross(pts[1] - pts[0], pts[2] - pts[0]))
                require(norm[1] * sign < -0.8, "not inward clip surface")
                if min(w) >= -1e-8:
                    hits.append(w @ pts)
            require(hits and hits[0][1] * sign > 0, "finite clip arm absent")
            result.append(hits[0])
        return np.array(result)

    def pose(self, c):
        if c not in self.cache:
            vs = []
            fs = []
            ends = []
            nv = 0
            nf = 0
            for n, i, o, v, f, dv in self.parts:
                q = (
                    v @ rot([1, 0, 0], self.angle(n, c)).T
                    if "_jaw_" in n
                    else v + c * dv if dv is not None else v
                )
                vs.append(q + o - self.anchor)
                fs.append(f + nv)
                nv += len(v)
                nf += len(f)
                ends.append(nf)
            v = np.vstack(vs)
            self.cache[c] = (bvh(v, np.vstack(fs)), np.array(ends), float(v[:, 2].max()))
        return self.cache[c]


DREQ = fcl.DistanceRequest(enable_nearest_points=False)
CREQ = fcl.CollisionRequest(num_max_contacts=1, enable_contact=True)


def gap(tool, c, R, pos, obstacle):
    obj, ends, _ = tool.pose(c)
    obj.setTransform(fcl.Transform(R, pos))
    qr = fcl.DistanceResult()
    d = fcl.distance(obj, obstacle, DREQ, qr)
    require(np.isfinite(d), "nonfinite FCL result")
    ix = qr.b1
    if d <= E:
        cr = fcl.CollisionResult()
        n = fcl.collide(obj, obstacle, CREQ, cr)
        if n:
            d = 0.0
            ix = cr.contacts[0].b1
        else:
            require(d >= 0, "distance/collision disagreement")
    require(0 <= ix < ends[-1], "invalid primitive ID")
    return float(d), tool.names[int(np.searchsorted(ends, ix, side="right"))]


def patch_gap(tool, R, p, obstacle):
    tool.patch.setTransform(fcl.Transform(R, p))
    qr = fcl.DistanceResult()
    d = fcl.distance(tool.patch, obstacle, DREQ, qr)
    require(np.isfinite(d), "bad eligible patch distance")
    hit = False
    if d <= E:
        hit = bool(fcl.collide(tool.patch, obstacle, CREQ, fcl.CollisionResult()))
        require(hit or d >= 0, "patch distance/collision disagreement")
    return (0.0 if hit else float(d)), hit


def signed_points(mesh, points):
    """Positive inside. Triangle distance + oriented solid-angle winding; single, closed oriented case mesh."""
    tri = mesh.triangles
    ans = []
    for p in points:
        delta = tri - p
        u = delta[:, 0]
        v = delta[:, 1]
        w = delta[:, 2]
        a, b, c = np.linalg.norm(delta, axis=2).T
        dot = lambda l, r: np.einsum("ij,ij->i", l, r)
        num = dot(u, np.cross(v, w))
        den = a * b * c + dot(u, v) * c + dot(v, w) * a + dot(w, u) * b
        wind = abs(np.arctan2(num, den).sum() / (2 * np.pi))
        d = np.linalg.norm(
            trimesh.triangles.closest_point(tri, np.broadcast_to(p, (len(tri), 3))) - p, axis=1
        ).min()
        require(d < 1e-8 or min(abs(wind), abs(1 - wind)) < 1e-4, "ambiguous containment")
        ans.append(float(d if wind > 0.5 else -d))
    return np.array(ans)
