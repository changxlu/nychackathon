"""Offline build. Reads only the existing project-owned v1 finish archive on main for its verified scissors geometry; deliberately ignores old materials, transforms and images."""

from meshlib import *
import argparse, io, tempfile, zipfile
from scipy.spatial import ConvexHull

ROOT = Path(__file__).resolve().parents[1]
BASEZIP = "assets/instruments/optional-visuals/laparoscopic-instrument-finishes-v1.zip"
ARCH = "63baf56ec3fa0006cc2aeda3c01debf844698830dd73d28e3f08801ee4c17fc2"
MEMBER = "laparoscopic-instrument-finishes-v1/models/scissors.glb"
SOURCE = "4812e4c4188a995e56b363a306f0e6b9619139a0438bdf93d0f8eee9499e6a88"
PZ = 330.0
STR = 325.5
TIP = 353.2
DEG = 22.0
R = 2.50
START = 2.0
ACTIVE = (3.0, 22.0)


def tmesh(v, f):
    m = tr.Trimesh(v, f, process=False)
    m.fix_normals(multibody=True)
    return normals_split(np.asarray(m.vertices), np.asarray(m.faces))


def shaft():
    a = tr.creation.cylinder(radius=R, height=STR, sections=58)
    a.apply_translation([0, 0, STR / 2])
    return tmesh(a.vertices, a.faces)


def clevis():
    # Concentric bored ears, both attached at the real shaft end. Each corner is inside the shaft polygon. The pin never becomes a pivot for the handle.
    rr = 1.28
    back = PZ - STR
    thetas = sorted(
        set(
            [i * 2 * math.pi / 64 for i in range(64)]
            + [math.pi + math.atan2(rr, back), math.pi - math.atan2(rr, back)]
        )
    )
    N = len(thetas)
    vs = []
    faces = []
    for sg in [-1, 1]:
        off = len(vs)
        for x in [0.96, 2.06]:
            for hole in [False, True]:
                for a in thetas:
                    dy, dz = math.sin(a), math.cos(a)
                    rho = (
                        0.76
                        if hole
                        else (
                            rr
                            if dz >= 0
                            else min(rr / max(1e-15, abs(dy)), back / (-dz))
                        )
                    )
                    vs.append([sg * x, dy * rho, dz * rho])
        for i in range(N):
            j = (i + 1) % N
            for a, b in [(0, N), (2 * N, 3 * N), (0, 2 * N), (N, 3 * N)]:
                faces.extend(
                    [
                        [off + a + i, off + a + j, off + b + j],
                        [off + a + i, off + b + j, off + b + i],
                    ]
                )
    return tmesh(vs, faces)


def regions(mesh, side):
    v, f, _ = mesh
    t = v[f]
    sg = 1 if side == "left" else -1
    fn = normed(np.cross(t[:, 1] - t[:, 0], t[:, 2] - t[:, 0]))
    x = t[:, :, 0] * sg
    sel = (
        (fn[:, 1] * sg < -0.75)
        & (x.min(1) > 0.02999)
        & (x.max(1) < 0.21001)
        & (np.ptp(x, axis=1) > 0.17)
        & (t[:, :, 2].min(1) < ACTIVE[1])
        & (t[:, :, 2].max(1) > ACTIVE[0])
    )
    out = []
    for i in np.flatnonzero(sel):
        q = clip(t[i], 2, *ACTIVE)
        if len(q) > 2 and tr.triangles.area(np.array([[q[0], q[1], q[2]]]))[0] > 1e-10:
            out.append((int(i), q))
    return out


def point_on_land(data, side):
    v, f, n = data
    t = v[f]
    w = np.array([0.12 if side == "left" else -0.12, 12.5])
    for i, _ in regions(data, side):
        tri = t[i]
        xy = tri[:, [0, 2]]
        m = np.vstack([xy.T, np.ones(3)])
        b = np.linalg.solve(m, [*w, 1.0])
        if min(b) > -1e-8:
            return b @ tri, i, b
    raise ValueError("missing real finite-land marker")


def hull(mesh, zlo, zhi):
    v, f, n = mesh
    q = np.vstack([p for tri in v[f] if len(p := clip(tri, 2, zlo, zhi))])
    h = ConvexHull(q)
    return tmesh(q, h.simplices)


def build(zp, out):
    out.mkdir(parents=True, exist_ok=True)
    (out / "companion").mkdir(exist_ok=True)
    assert sha(zp) == ARCH
    raw = zipfile.ZipFile(zp).read(MEMBER)
    assert hashlib.sha256(raw).hexdigest() == SOURCE
    with tempfile.TemporaryDirectory() as d:
        a = Path(d) / "input.glb"
        a.write_bytes(raw)
        _, parts = getmeshes(a)
    wr = GLB("scissors_root")
    jaw_data = {}
    jn = {}
    partsnew = {}
    bright = {
        "shaft": (0.60, 0.68, 0.71),
        "clevis": (0.55, 0.61, 0.64),
        "hinge": (0.47, 0.54, 0.56),
        "jaw_left": (0.78, 0.82, 0.84),
        "jaw_right": (0.63, 0.70, 0.74),
        "handle": (0.11, 0.14, 0.16),
    }
    maxold = max(
        parts[q][0][:, 2].max()
        for q in ["scissors_upper_blade", "scissors_lower_blade"]
    )
    stretch = (TIP - PZ - START) / (maxold - START)
    for k, srgb in bright.items():
        if k == "shaft":
            v, f, n = shaft()
        elif k == "clevis":
            v, f, n = clevis()
        else:
            v, f, n = parts[
                {
                    "jaw_left": "scissors_upper_blade",
                    "jaw_right": "scissors_lower_blade",
                }.get(k, "scissors_" + k)
            ]
            v = v.copy()
            n = n.copy()
            if k == "hinge":
                v[:, 1:] *= 0.97
                n[:, 1:] /= 0.97
                n = normed(n)
            if k == "handle":
                v[v[:, 2] > -0.01, 2] = 0
            if k.startswith("jaw_"):
                mask = v[:, 2] > START
                v[mask, 2] = START + (v[mask, 2] - START) * stretch
                n[mask, 2] /= stretch
                n = normed(n)
        # Round-trip once to quantize; all metadata witnesses match *serialized* accessor bytes.
        v = (v * 0.001).astype("<f4").astype(float) * 1000
        name = "scissors_" + k
        rgb = np.array(srgb)
        lin = np.where(rgb <= 0.04045, rgb / 12.92, ((rgb + 0.055) / 1.055) ** 2.4)
        mat = wr.material(
            name + "_surface",
            lin.tolist(),
            0 if k == "handle" else 0.60,
            0.55 if k == "handle" else 0.32,
        )
        data = (v, f, n)
        partsnew[k] = data
        ni = wr.part(
            name, data, mat, t=[0, 0, 0.33] if k not in ("shaft", "handle") else None
        )
        if k.startswith("jaw_"):
            side = k.split("_")[-1]
            jaw_data[side] = data
            jn[side] = ni
    for side, name in [
        ("left", "scissors_cutting_point"),
        ("right", "scissors_opposing_edge_point"),
    ]:
        point, i, b = point_on_land(jaw_data[side], side)
        idx = wr.node(name, jn[side], (point / 1000).tolist())
        wr.g["nodes"][idx]["extras"] = {
            "role": "finite_land_witness",
            "source_triangle": i,
            "barycentric": b.tolist(),
            "active_side": side,
        }
    sv = max(jaw_data, key=lambda k: jaw_data[k][0][:, 2].max())
    vs = jaw_data[sv][0]
    vtip = vs[np.argmax(vs[:, 2])]
    idx = wr.node("scissors_distal_tip", jn[sv], (vtip / 1000).tolist())
    wr.g["nodes"][idx]["extras"] = {
        "role": "physical_max_Z_vertex_in_closed_pose_not_cut_activation"
    }
    for name, mm, role in [
        ("scissors_hinge_center", [0, 0, PZ], "hinge_axis_origin"),
        (
            "scissors_closed_tip_ref",
            [0, 0, TIP],
            "fixed_axial_virtual_mount_not_cut_activation",
        ),
    ]:
        wr.g["nodes"][wr.node(name, t=(np.array(mm) / 1000).tolist())]["extras"] = {
            "role": role
        }
    wr.save(out / "scissors.glb")
    pr = GLB("scissors_proxy_root")
    pr.g["scenes"][0]["name"] = "reference_only_never_render_with_tool"
    meta = []
    for nm, vis, data, piv in [
        ("distal_shaft", "shaft", None, 0),
        ("clevis", "clevis", partsnew["clevis"], PZ),
        ("pin", "hinge", partsnew["hinge"], PZ),
    ] + [
        (side + "_" + tag, "jaw_" + side, hull(jaw_data[side], lo, hi), PZ)
        for side in ["left", "right"]
        for tag, lo, hi in [
            ("heel", -1.55, 3.5),
            ("working", 3.5, 13),
            ("end", 13, 23.2),
        ]
    ]:
        if data is None:
            q = tr.creation.cylinder(radius=2.5, height=22, sections=16)
            q.apply_translation([0, 0, STR - 11])
            data = tmesh(q.vertices, q.faces)
        if nm == "pin":
            q = tr.creation.cylinder(radius=0.70, height=4.76, sections=16)
            q.apply_transform(tr.transformations.rotation_matrix(np.pi / 2, [0, 1, 0]))
            data = tmesh(q.vertices, q.faces)
        parent = "scissors_" + vis
        node = "scissors_proxy_" + nm
        mat = pr.material(node + "_surface", [0.06, 0.29, 0.43], 0.05, 0.6)
        pr.part(node, data, mat, t=[0, 0, piv / 1000] if piv else None)
        meta.append(
            {
                "proxy_node": node,
                "visual_parent": "scissors_root/" + parent,
                "local_vertices": "already in visual parent coordinates; discard proxy preview pivot translation when attaching",
                "active_for_cut": False,
                "usage": "query geometry reference, not preset Unity Collider",
            }
        )
    pr.save(out / "companion/proxy_reference.glb")
    dump(
        out / "companion/proxy_spec.json",
        {
            "schema_version": 1,
            "visual_sha256": sha(out / "scissors.glb"),
            "proxy_sha256": sha(out / "companion/proxy_reference.glb"),
            "units": "metres",
            "preview_pose": "closed",
            "proxies": meta,
            "caution": "Working proxies are convex over-approximations, never labels or proof of contact. Clevis includes two separate nonconvex ears; do not auto-convexify into a solid across the slot. Do not apply reference geometry, rigidbodies or physics settings automatically.",
        },
    )
    print(
        "built",
        sha(out / "scissors.glb"),
        "/ proxy",
        sha(out / "companion/proxy_reference.glb"),
    )


if __name__ == "__main__":
    a = argparse.ArgumentParser()
    a.add_argument("--archive", type=Path, default=ROOT.parents[2] / BASEZIP)
    a.add_argument("--out", type=Path, default=ROOT)
    x = a.parse_args()
    build(x.archive, x.out)
