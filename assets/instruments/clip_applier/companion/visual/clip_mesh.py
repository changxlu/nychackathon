"""Minimal strict reader for this known indexed, uncompressed, metre GLB (not a generic glTF importer)."""

from pathlib import Path
from hashlib import sha256
import struct, json, math
import numpy as np

HERE = Path(__file__).resolve().parent
DEFAULT = HERE.parents[1] / "clip_applier.glb"
ROOT = "clip_applier_root"


def sha(path):
    return sha256(Path(path).read_bytes()).hexdigest()


def read(path):
    b = Path(path).read_bytes()
    magic, version, total = struct.unpack_from("<4sII", b)
    assert (magic, version, total) == (b"glTF", 2, len(b))
    jsize, jtag = struct.unpack_from("<I4s", b, 12)
    assert jtag == b"JSON"
    j = json.loads(b[20 : 20 + jsize])
    n, tag = struct.unpack_from("<I4s", b, 20 + jsize)
    blob = b[28 + jsize :]
    assert (
        tag == b"BIN\0"
        and len(blob) == n
        and len(blob) == j["buffers"][0]["byteLength"]
    )
    return j, blob


def write(path, j, b):
    s = json.dumps(j, separators=(",", ":"), allow_nan=False).encode()
    s += b" " * (-len(s) % 4)
    assert len(b) % 4 == 0
    Path(path).write_bytes(
        struct.pack("<4sII", b"glTF", 2, 28 + len(s) + len(b))
        + struct.pack("<I4s", len(s), b"JSON")
        + s
        + struct.pack("<I4s", len(b), b"BIN\0")
        + b
    )


def acc(j, b, i):
    a = j["accessors"][i]
    v = j["bufferViews"][a["bufferView"]]
    assert not a.get("sparse") and not a.get("normalized", False) and v["buffer"] == 0
    dt = np.dtype({5123: "<u2", 5125: "<u4", 5126: "<f4"}[a["componentType"]])
    w = {"VEC3": 3, "SCALAR": 1}[a["type"]]
    n = a["count"]
    stride = v.get("byteStride", w * dt.itemsize)
    off = v.get("byteOffset", 0) + a.get("byteOffset", 0)
    return np.ndarray(
        (n, w), dtype=dt, buffer=b, offset=off, strides=(stride, dt.itemsize)
    ).copy()


def rx(deg):
    t = math.radians(deg)
    c = math.cos(t)
    s = math.sin(t)
    return np.array([[1, 0, 0], [0, c, -s], [0, s, c]])


def qx(deg):
    t = math.radians(deg) / 2
    return [math.sin(t), 0.0, 0.0, math.cos(t)]


def ns(j):
    return {n["name"]: n for n in j["nodes"]}


def tree(j):
    p = {}
    walk = {}

    def visit(i, parent=None, origin=np.zeros(3)):
        n = j["nodes"][i]
        name = n["name"]
        assert (
            name not in walk
            and n.get("rotation", [0, 0, 0, 1]) == [0, 0, 0, 1]
            and n.get("scale", [1] * 3) == [1] * 3
            and "matrix" not in n
        )
        walk[name] = origin + np.array(n.get("translation", [0] * 3))
        p[name] = parent
        for c in n.get("children", []):
            visit(c, name, walk[name])

    for i in j["scenes"][j.get("scene", 0)]["nodes"]:
        visit(i)
    assert len(walk) == len(j["nodes"])
    return p, walk


def primitives(j, b):
    p, orig = tree(j)
    result = {}
    for n in j["nodes"]:
        if "mesh" not in n:
            continue
        mesh = j["meshes"][n["mesh"]]
        assert n["name"] == mesh["name"] and len(mesh["primitives"]) == 1
        prim = mesh["primitives"][0]
        assert prim.get("mode", 4) == 4
        at = prim["attributes"]
        pos = acc(j, b, at["POSITION"]).astype(float)
        norm = acc(j, b, at["NORMAL"]).astype(float)
        tris = acc(j, b, prim["indices"]).reshape(-1, 3).astype(int)
        assert tris.min() >= 0 and tris.max() < len(pos)
        mp = mn = None
        if prim.get("targets"):
            tar = prim["targets"]
            assert len(tar) == 1
            mp = acc(j, b, tar[0]["POSITION"]).astype(float)
            mn = acc(j, b, tar[0]["NORMAL"]).astype(float)
        result[n["name"]] = {
            "position": pos,
            "normal": norm,
            "faces": tris,
            "morph_position": mp,
            "morph_normal": mn,
            "origin": orig[n["name"]],
            "material": j["materials"][prim["material"]],
            "prim": prim,
            "mesh": mesh,
        }
    return result


def posed(parts, part, closure):
    assert 0 <= closure <= 1
    e = parts[part]
    v = e["position"]
    n = e["normal"]
    w = closure
    if "jaw_left" in part or "jaw_right" in part:
        r = rx((1 if "jaw_left" in part else -1) * 7.5 * w)
        v = v @ r.T
        n = n @ r.T
    if e["morph_position"] is not None:
        v = v + w * e["morph_position"]
        n = n + w * e["morph_normal"]
        n /= np.linalg.norm(n, axis=1, keepdims=True)
    return v + e["origin"], n, e["faces"]


def packed(x):
    if isinstance(x, np.ndarray):
        return packed(x.tolist())
    if isinstance(x, (bool, np.bool_)):
        return bool(x)
    if isinstance(x, (int, np.integer)):
        return int(x)
    if isinstance(x, (float, np.floating)):
        return round(float(x), 12) or 0.0
    if isinstance(x, list):
        return list(map(packed, x))
    if isinstance(x, dict):
        return {k: packed(v) for k, v in x.items()}
    return x


def dump(p, x):
    Path(p).write_text(json.dumps(packed(x), indent=2, allow_nan=False) + "\n")
