"""Minimal GLB 2.0 reader/editor for the two hash-pinned, single-buffer assets.
No loader-created scene frame (e.g. trimesh's `world`) enters the path map.
"""

from hashlib import sha256
import json, math, struct
import numpy as np

VIS = "742323c70b0350ac61045e561854599f7ca0724a432688e70e6b00025bbc195e"
SPEC = "f7b817fd1e6a50afe4c1491ca745aa86903bd6cda23797a3f9ad4570fd984687"
V1 = "ccad231e768c9da0b2e1dba2c6d625375395a2e9e831d692ade29e8f4dd8eb7e"
V1_ZIP = "72e5c279ee1d9305aa1e1c1fcff994b33aadf253d243d0d221cdba9da003afd6"
BRANCH = "a/grasper-contact-reference-v2"
BASE = "685fc948f9b03047f36ff7ca0f9298aaa194be36"


def digest(data):
    return sha256(data).hexdigest()


def require(ok, why):
    if not ok:
        raise ValueError(why)


class Scene:
    def __init__(self, data):
        m, ver, size = struct.unpack_from("<4sII", data)
        require((m, ver, size) == (b"glTF", 2, len(data)), "invalid GLB header")
        n, t = struct.unpack_from("<I4s", data, 12)
        require(t == b"JSON", "missing JSON chunk")
        self.g = json.loads(data[20 : 20 + n])
        n2, t = struct.unpack_from("<I4s", data, 20 + n)
        self.bin = data[28 + n :]
        require(t == b"BIN\0" and len(self.bin) == n2, "invalid BIN chunk")
        self.index = {}
        self.path = {}
        self.parent = {}
        self.mat = {}
        self.mesh = {}
        self.prim = {}
        self.raw = {}

        def walk(idx, parent):
            node = self.g["nodes"][idx]
            name = node["name"]
            require(name not in self.index, "node names not unique in this pinned asset")
            self.index[name] = idx
            self.parent[name] = parent
            self.path[name] = (self.path[parent] + "/" if parent else "") + name
            require(
                not any(k in node for k in ("scale", "rotation", "translation")),
                "unexpected TRS on pinned inputs",
            )
            self.mat[name] = np.array(node.get("matrix", np.eye(4)), dtype=float).reshape(4, 4).T
            if "mesh" in node:
                obj = self.g["meshes"][node["mesh"]]
                p = obj["primitives"][0]
                self.prim[name] = p
                require(
                    len(obj["primitives"]) == 1 and p.get("mode", 4) == 4 and obj["name"] == name,
                    "unexpected mesh encoding",
                )
                raw = {k: self.access(ix) for k, ix in p["attributes"].items()}
                raw["indices"] = self.access(p["indices"])
                self.raw[name] = raw
                self.mesh[name] = (
                    raw["POSITION"].astype(float),
                    raw["indices"].reshape(-1, 3).astype(np.int64),
                )
            for ch in node.get("children", []):
                walk(ch, name)

        roots = self.g["scenes"][self.g.get("scene", 0)]["nodes"]
        require(len(roots) == 1, "unexpected scene roots")
        walk(roots[0], None)
        self.root = self.g["nodes"][roots[0]]["name"]
        require(len(self.g["nodes"]) == len(self.path), "unreachable nodes")

    def access(self, idx):
        a = self.g["accessors"][idx]
        bv = self.g["bufferViews"][a["bufferView"]]
        dtype = np.dtype({5125: "<u4", 5126: "<f4", 5123: "<u2"}[a["componentType"]])
        nc = {"VEC3": 3, "SCALAR": 1}[a["type"]]
        require(bv["buffer"] == 0 and "sparse" not in a, "unexpected buffer encoding")
        return np.ndarray(
            (a["count"], nc),
            dtype,
            self.bin,
            bv.get("byteOffset", 0) + a.get("byteOffset", 0),
            strides=(bv.get("byteStride", nc * dtype.itemsize), dtype.itemsize),
        )


def capsule(s):
    """16 azimuths; 3 latitude bands per cap, including the exact axial poles.
    Handle the float32-induced tiny non-coplanarity of a quad by selecting the
    outward diagonal of its rounded vertices, instead of alternately splitting.
    """
    r = s["radius_m"]
    a, b = np.asarray(s["sphere_centers_m"])[:, 2]
    n = 16
    az = [(math.cos(math.tau * j / n), math.sin(math.tau * j / n)) for j in range(n)]
    az = [(0.0 if abs(x) < 1e-15 else x, 0.0 if abs(y) < 1e-15 else y) for x, y in az]
    points = [[0.0, 0.0, a - r]]
    normals = [[0.0, 0.0, -1.0]]
    for z, lat in [(a, -60), (a, -30), (a, 0), (b, 0), (b, 30), (b, 60)]:
        c = math.cos(math.radians(lat))
        ss = math.sin(math.radians(lat))
        for x, y in az:
            u = [c * x, c * y, ss]
            normals.append(u)
            points.append([r * u[0], r * u[1], z + r * u[2]])
    pole = len(points)
    points.append([0.0, 0.0, b + r])
    normals.append([0.0, 0.0, 1.0])
    v = np.asarray(points, "<f4")
    dv = v.astype(float)
    faces = []
    at = lambda k, j: 1 + k * n + j % n
    for j in range(n):
        faces.extend([(0, at(0, j + 1), at(0, j)), (at(5, j), at(5, j + 1), pole)])
        for k in range(5):
            i0, i1, i2, i3 = at(k, j), at(k, j + 1), at(k + 1, j + 1), at(k + 1, j)
            A, B, C, D = dv[[i0, i1, i2, i3]]
            if np.dot(np.cross(B - A, C - A), D - A) > 0:
                faces.extend([(i0, i1, i3), (i1, i2, i3)])
            else:
                faces.extend([(i0, i1, i2), (i0, i2, i3)])
    return v, np.asarray(faces, "<u4"), np.asarray(normals, "<f4")


def retessellate(src, s):
    require(digest(src) == V1, "unrecognized v1 reference GLB")
    scene = Scene(src)
    g = scene.g
    v, f, n = capsule(s)
    p = scene.prim[s["id"]]
    rel = {
        p["indices"]: f.reshape(-1, 1),
        p["attributes"]["POSITION"]: v,
        p["attributes"]["NORMAL"]: n,
    }
    chunks = {}
    for i, arr in rel.items():
        ac = g["accessors"][i]
        require(ac.get("byteOffset", 0) == 0, "unexpected interleaving")
        ac["count"] = len(arr)
        ac["min"] = arr.min(axis=0).tolist()
        ac["max"] = arr.max(axis=0).tolist()
        chunks[ac["bufferView"]] = arr.tobytes()
    out = bytearray()
    for ix, bv in enumerate(g["bufferViews"]):
        start = bv.get("byteOffset", 0)
        raw = chunks.get(ix, scene.bin[start : start + bv["byteLength"]])
        out.extend(b"\0" * ((-len(out)) % 4))
        bv["byteOffset"] = len(out)
        bv["byteLength"] = len(raw)
        out.extend(raw)
    g["buffers"][0]["byteLength"] = len(out)
    out.extend(b"\0" * ((-len(out)) % 4))
    js = json.dumps(g, separators=(",", ":"), allow_nan=False).encode()
    js += b" " * ((-len(js)) % 4)
    result = (
        struct.pack("<4sIII4s", b"glTF", 2, 28 + len(js) + len(out), len(js), b"JSON")
        + js
        + struct.pack("<I4s", len(out), b"BIN\0")
        + out
    )
    return result
