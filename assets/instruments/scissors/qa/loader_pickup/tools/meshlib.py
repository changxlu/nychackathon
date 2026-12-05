"""Shared mesh / GLB I/O. Numeric geometry in mm internally; glTF storage always metres."""

import hashlib, json, struct, math
from pathlib import Path
import numpy as np
import trimesh as tr


def sha(p):
    return hashlib.sha256(Path(p).read_bytes()).hexdigest()


def dump(p, obj):
    p = Path(p)
    p.parent.mkdir(parents=True, exist_ok=True)
    p.write_text(json.dumps(obj, indent=2, allow_nan=False) + "\n")


def read_glb(f):
    b = Path(f).read_bytes()
    s = struct.unpack_from("<I", b, 12)[0]
    j = json.loads(b[20 : 20 + s])
    return j, b[28 + s :]


def acc(g, b, k):
    a = g["accessors"][k]
    bv = g["bufferViews"][a["bufferView"]]
    typ = {5121: "<u1", 5123: "<u2", 5125: "<u4", 5126: "<f4"}[a["componentType"]]
    shape = {"SCALAR": 1, "VEC3": 3, "VEC2": 2, "VEC4": 4}[a["type"]]
    assert "byteStride" not in bv
    return (
        np.frombuffer(
            b,
            dtype=typ,
            count=a["count"] * shape,
            offset=bv.get("byteOffset", 0) + a.get("byteOffset", 0),
        )
        .reshape((-1, shape))
        .copy()
    )


def getmeshes(p):
    g, b = read_glb(p)
    parts = {}
    for nd in g["nodes"]:
        if "mesh" not in nd:
            continue
        ps = g["meshes"][nd["mesh"]]["primitives"]
        assert len(ps) == 1
        pr = ps[0]
        v = acc(g, b, pr["attributes"]["POSITION"])
        f = acc(g, b, pr["indices"]).reshape(-1, 3)
        n = acc(g, b, pr["attributes"]["NORMAL"])
        parts[nd["name"]] = (np.array(v, dtype="d") * 1000, f, n)
    return g, parts


def unit_mesh(v, f):
    # weld normal splits by *exact* position; do not coerce 0.06 mm bypass or alter triangle order.
    w, i = np.unique(v, axis=0, return_inverse=True)
    return tr.Trimesh(w, i[f], process=False)


def rotx(deg):
    a = math.radians(deg)
    c, s = math.cos(a), math.sin(a)
    return np.array([[1, 0, 0], [0, c, -s], [0, s, c]])


def qx(deg):
    a = math.radians(deg) / 2
    return [math.sin(a), 0, 0, math.cos(a)]


def clip(poly, k, lo, hi):
    a = np.asarray(poly, dtype=float)
    for h, d in [(lo, 1), (hi, -1)]:
        if len(a) == 0:
            break
        out = []
        for p, q in zip(a, np.roll(a, -1, axis=0)):
            p_in = (p[k] - h) * d >= 0
            q_in = (q[k] - h) * d >= 0
            if p_in:
                out.append(p)
            if p_in != q_in:
                out.append(p + (q - p) * ((h - p[k]) / (q[k] - p[k])))
        a = np.array(out)
    return a


def normed(a):
    return a / np.linalg.norm(a, axis=-1, keepdims=True)


def normals_split(v, f, crease=0.72):
    m = unit_mesh(v, f)
    fv = m.face_normals
    area = m.area_faces
    out = []
    fi = np.asarray(m.vertex_faces)
    for i, ids in enumerate(m.faces):
        for j in ids:
            adj = fi[j]
            adj = adj[adj >= 0]
            adj = adj[fv[adj] @ fv[i] > crease]
            vec = (fv[adj] * area[adj, None]).sum(axis=0)
            out.append(vec / np.linalg.norm(vec))
    v = m.vertices[m.faces].reshape((-1, 3))
    return fold_normals(v, np.array(out))


def fold_normals(verts, norms):
    flat = np.column_stack((verts, norms))
    _, idx, inv = np.unique(flat, axis=0, return_index=True, return_inverse=True)
    a = flat[idx]
    return a[:, :3], inv.reshape((-1, 3)), a[:, 3:]


class GLB:
    def __init__(self, rootname):
        self.b = bytearray()
        self.g = {
            "asset": {
                "version": "2.0",
                "generator": "NYC Surgical Rehearsal | full scissors v1",
            },
            "scene": 0,
            "scenes": [{"name": "scissors_reference", "nodes": [0]}],
            "nodes": [{"name": rootname}],
            "meshes": [],
            "materials": [],
            "accessors": [],
            "bufferViews": [],
        }

    def ac(self, a, typ, ctype, target):
        a = np.ascontiguousarray(a)
        self.b.extend(b"\0" * (-len(self.b) % 4))
        off = len(self.b)
        self.b.extend(a.tobytes())
        bv = self.g["bufferViews"]
        bv.append(dict(buffer=0, byteOffset=off, byteLength=a.nbytes, target=target))
        v = self.g["accessors"]
        d = dict(bufferView=len(bv) - 1, componentType=ctype, count=len(a), type=typ)
        d["min"] = np.atleast_1d(a.min(axis=0)).tolist()
        d["max"] = np.atleast_1d(a.max(axis=0)).tolist()
        v.append(d)
        return len(v) - 1

    def node(self, name, parent=0, t=None):
        a = self.g["nodes"]
        i = len(a)
        a.append({"name": name})
        a[parent].setdefault("children", []).append(i)
        if t is not None and np.any(t):
            a[i]["translation"] = list(t)
        return i

    def material(self, name, color, metal, rough, double=False):
        self.g["materials"].append(
            dict(
                name=name,
                pbrMetallicRoughness=dict(
                    baseColorFactor=list(color) + [1.0],
                    metallicFactor=metal,
                    roughnessFactor=rough,
                ),
                doubleSided=double,
            )
        )
        return len(self.g["materials"]) - 1

    def part(self, name, data, mat, parent=0, t=None):
        v, f, n = data
        i = self.node(name, parent, t)
        k = len(self.g["meshes"])
        self.g["nodes"][i]["mesh"] = k
        va = self.ac((v * 0.001).astype("<f4"), "VEC3", 5126, 34962)
        no = self.ac(n.astype("<f4"), "VEC3", 5126, 34962)
        fi = self.ac(f.ravel().astype("<u2"), "SCALAR", 5123, 34963)
        self.g["meshes"].append(
            dict(
                name=name,
                primitives=[
                    dict(
                        attributes=dict(POSITION=va, NORMAL=no),
                        indices=fi,
                        material=mat,
                    )
                ],
            )
        )
        return i

    def save(self, p):
        self.b.extend(b"\0" * (-len(self.b) % 4))
        self.g["buffers"] = [{"byteLength": len(self.b)}]
        j = json.dumps(self.g, separators=(",", ":"), allow_nan=False).encode()
        j += b" " * (-len(j) % 4)
        data = (
            struct.pack("<4sII", b"glTF", 2, 28 + len(j) + len(self.b))
            + struct.pack("<I4s", len(j), b"JSON")
            + j
            + struct.pack("<I4s", len(self.b), b"BIN\0")
            + self.b
        )
        Path(p).write_bytes(data)
