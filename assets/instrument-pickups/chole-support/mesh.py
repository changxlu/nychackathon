"""Minimal GLB 2.0 writer. Reuse positive-scale, right-handed equivalent meshes for the three symmetric source primitives."""

import json, math, re, struct


def dot(a, b):
    return sum(x * y for x, y in zip(a, b))


def sub(a, b):
    return [x - y for x, y in zip(a, b)]


def cross(a, b):
    return [
        a[1] * b[2] - a[2] * b[1],
        a[2] * b[0] - a[0] * b[2],
        a[0] * b[1] - a[1] * b[0],
    ]


def norm(a):
    return [x / math.sqrt(dot(a, a)) for x in a]


def rnd(xs):
    return [0.0 if abs(x) < 5e-8 else round(x, 7) for x in xs]


def name(s):
    return re.sub(r"(?<=[a-z])(?=[A-Z0-9])", "_", s).lower()


def primitive(kind, n=24):
    pos = []
    normals = []
    indices = []

    def vert(p, v):
        pos.append(p)
        normals.append(v)
        return len(pos) - 1

    def tri(i, j, k):
        normal = cross(sub(pos[j], pos[i]), sub(pos[k], pos[i]))
        avg = [normals[i][a] + normals[j][a] + normals[k][a] for a in range(3)]
        assert dot(normal, normal) > 1e-15 and abs(dot(normal, avg)) > 1e-8
        indices.extend((i, j, k) if dot(normal, avg) > 0 else (i, k, j))

    if kind == "Cylinder":
        for y in [-1, 1]:
            for i in range(n):
                t = math.tau * i / n
                v = (math.cos(t), 0, math.sin(t))
                vert((0.5 * v[0], y, 0.5 * v[2]), v)
        for i in range(n):
            j = (i + 1) % n
            tri(i, j, j + n)
            tri(i, i + n, j + n)
        for y in [-1, 1]:
            c = vert((0, y, 0), (0, y, 0))
            a = len(pos)
            for i in range(n):
                t = math.tau * i / n
                vert((0.5 * math.cos(t), y, 0.5 * math.sin(t)), (0, y, 0))
            for i in range(n):
                tri(c, a + i, a + (i + 1) % n)
    elif kind == "Cube":
        for axis in range(3):
            for sign in [-1, 1]:
                v = [0, 0, 0]
                v[axis] = sign
                a = len(pos)
                for u, w in [(-0.5, -0.5), (0.5, -0.5), (0.5, 0.5), (-0.5, 0.5)]:
                    p = [0, 0, 0]
                    p[axis] = sign * 0.5
                    p[(axis + 1) % 3] = u
                    p[(axis + 2) % 3] = w
                    vert(p, v)
                tri(a, a + 1, a + 2)
                tri(a, a + 2, a + 3)
    elif kind == "Sphere":
        south = vert((0, -0.5, 0), (0, -1, 0))
        bands = 12
        for row in range(1, bands):
            phi = -math.pi / 2 + math.pi * row / bands
            for i in range(n):
                t = math.tau * i / n
                v = (
                    math.cos(phi) * math.cos(t),
                    math.sin(phi),
                    math.cos(phi) * math.sin(t),
                )
                vert([0.5 * x for x in v], v)
        north = vert((0, 0.5, 0), (0, 1, 0))
        for i in range(n):
            j = (i + 1) % n
            tri(south, 1 + i, 1 + j)
            for row in range(bands - 2):
                a = 1 + row * n
                tri(a + i, a + j, a + n + j)
                tri(a + i, a + n + i, a + n + j)
            a = 1 + (bands - 2) * n
            tri(a + i, a + j, north)
    else:
        raise ValueError(kind)
    return pos, normals, indices


def chunk(b, fill):
    return b + fill * ((-len(b)) % 4)


class GLB:
    def __init__(self):
        self.b = bytearray()
        self.g = {
            "asset": {
                "version": "2.0",
                "generator": "A-Chang / stock visual capture v1",
            },
            "scene": 0,
            **{
                k: []
                for k in [
                    "scenes",
                    "nodes",
                    "meshes",
                    "materials",
                    "accessors",
                    "bufferViews",
                ]
            },
        }
        self.geos = {}
        self.mats = {}
        self.meshes = {}

    def acc(self, values, kind, fmt, ct, target):
        flat = [x for row in values for x in row]
        b = struct.pack("<" + str(len(flat)) + fmt, *flat)
        vs = self.g["bufferViews"]
        aa = self.g["accessors"]
        vs.append(
            dict(buffer=0, byteOffset=len(self.b), byteLength=len(b), target=target)
        )
        self.b.extend(chunk(b, b"\0"))
        aa.append(
            dict(
                bufferView=len(vs) - 1,
                componentType=ct,
                count=len(values),
                type=kind,
                min=[min(k) for k in zip(*values)],
                max=[max(k) for k in zip(*values)],
            )
        )
        return len(aa) - 1

    def mesh(self, k, color, part, scale):
        geom = (k, tuple(scale))
        if geom not in self.geos:
            p, n, i = primitive(k)
            # Store true metres in POSITION. Native ToolModel warns on non-unit node scales.
            p = [[v * f for v, f in zip(row, scale)] for row in p]
            n = [norm([v / f for v, f in zip(row, scale)]) for row in n]
            pa = self.acc(p, "VEC3", "f", 5126, 34962)
            na = self.acc(n, "VEC3", "f", 5126, 34962)
            ind = self.acc([(x,) for x in i], "SCALAR", "H", 5123, 34963)
            self.geos[geom] = dict(
                attributes={"POSITION": pa, "NORMAL": na}, indices=ind
            )
        key = tuple(rnd(color))
        if key not in self.mats:
            m = dict(
                name=part + "_surface",
                pbrMetallicRoughness={
                    "baseColorFactor": list(key),
                    "metallicFactor": 0,
                    "roughnessFactor": 0.75,
                },
            )
            if key[3] < 1:
                m["alphaMode"] = "BLEND"
            self.mats[key] = len(self.g["materials"])
            self.g["materials"].append(m)
        if (geom, key) not in self.meshes:
            self.meshes[(geom, key)] = len(self.g["meshes"])
            self.g["meshes"].append(
                dict(
                    name=k + "_" + part,
                    primitives=[dict(self.geos[geom], material=self.mats[key])],
                )
            )
        return self.meshes[(geom, key)]

    def node(self, n, p=None, **extra):
        nodes = self.g["nodes"]
        idx = len(nodes)
        nodes.append(dict(name=n, **extra))
        if p is not None:
            nodes[p].setdefault("children", []).append(idx)
        return idx

    def scene(self, tool, tag, pose, first):
        prefix = tool + "_" if first else tool + "_" + tag + "_"
        root = self.node(prefix + "root")
        self.g["scenes"].append(dict(name=tag, nodes=[root]))
        tip = self.node(prefix + "tip", root, translation=rnd([0, 0, pose["reach"]]))

        def add(d, parent):
            # X reflection maps Unity -> authored glTF. Positive scales and no root mirror.
            ts = d["t"]
            q = d["q"]
            q = rnd(norm([q[0], -q[1], -q[2], q[3]]))
            t = rnd([-ts[0], ts[1], ts[2]])
            s = rnd(d["s"])
            extra = {}
            if t != [0, 0, 0]:
                extra["translation"] = t
            if q != [0, 0, 0, 1]:
                extra["rotation"] = q
            if not d["shape"] and s != [1, 1, 1]:
                extra["scale"] = s
            if d["shape"]:
                assert not d["children"], "do not bake sizing across a joint"
                extra["mesh"] = self.mesh(d["shape"], d["color"], name(d["name"]), s)
            j = self.node(prefix + name(d["name"]), parent, **extra)
            for ch in d["children"]:
                add(ch, j)
            if tool == "scope" and d["name"] == "Rotor":
                # Visual axis from the source lens: the cylinder's +Y normal. Give the marker +Z along this normal.
                lens = next(c for c in d["children"] if c["name"] == "BevelFace")
                x, y, z, w = norm(lens["q"])
                delta = (
                    math.degrees(
                        math.atan2(2 * (y * z + w * x), 1 - 2 * (x * x + z * z))
                    )
                    - 90
                )
                a = math.radians(delta) / 2
                self.node(
                    prefix + "optical_axis",
                    j,
                    rotation=rnd([math.sin(a), 0, 0, math.cos(a)]),
                )

        for d in pose["root"]["children"]:
            add(d, tip)

    def bytes(self):
        self.g["buffers"] = [{"byteLength": len(self.b)}]
        j = chunk(
            json.dumps(
                self.g, separators=(",", ":"), ensure_ascii=True, allow_nan=False
            ).encode(),
            b" ",
        )
        b = bytes(self.b)
        return (
            struct.pack("<4sII", b"glTF", 2, 28 + len(j) + len(b))
            + struct.pack("<I4s", len(j), b"JSON")
            + j
            + struct.pack("<I4s", len(b), b"BIN\x00")
            + b
        )
