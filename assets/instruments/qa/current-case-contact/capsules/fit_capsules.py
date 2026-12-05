#!/usr/bin/env python3
"""Measure full-volume directed Hausdorff excess of one enclosing capsule per rigid group.
Closed ROOT glTF coordinates. Internal mm, JSON positions/radii m. No case or Unity inputs.
"""

import argparse, ctypes, json, math, os, platform, struct, subprocess, sys, tempfile
from pathlib import Path
import numpy as np, scipy, trimesh
from scipy.spatial import ConvexHull
from scipy.spatial.transform import Rotation
from instrument_inputs import MAIN, P147, VISUAL, MEMBERS, lock

TOL_MM = 0.3
BOUND_RES_MM = 0.075
PAD_MM = 1e-8
EPS_MM = 2e-8
norm = lambda x: np.linalg.norm(x, axis=-1)
arr = lambda x: np.ascontiguousarray(x, dtype=np.float64)
ptr = lambda x: x.ctypes.data_as(ctypes.c_void_p)
met = lambda x: (np.asarray(x) / 1000).tolist()


def setup_backend(directory):
    global DLL
    f = Path(directory) / "distance.so"
    subprocess.run(
        [
            os.environ.get("CXX", "c++"),
            "-O3",
            "-std=c++17",
            "-shared",
            "-fPIC",
            str(Path(__file__).with_name("distance_bvh.cpp")),
            "-o",
            str(f),
        ],
        check=True,
    )
    DLL = ctypes.CDLL(str(f))
    DLL.setup.argtypes = [ctypes.c_int, ctypes.c_void_p, ctypes.c_void_p]
    DLL.query.argtypes = [ctypes.c_int, ctypes.c_void_p, ctypes.c_void_p, ctypes.c_int]
    DLL.setup.restype = DLL.query.restype = None


def dist(x, solid=True):
    x = arr(x)
    out = np.empty(len(x))
    DLL.query(len(x), ptr(x), ptr(out), int(solid))
    return out


def gltf(blob):
    assert blob[:4] == b"glTF" and struct.unpack_from("<II", blob, 4) == (2, len(blob))
    n, t = struct.unpack_from("<II", blob, 12)
    assert t == 0x4E4F534A
    g = json.loads(blob[20 : 20 + n])
    buf = blob[28 + n :]
    assert not g.get("skins") and not g.get("animations")

    def acc(i):
        a = g["accessors"][i]
        v = g["bufferViews"][a["bufferView"]]
        assert v.get("buffer", 0) == 0 and "sparse" not in a and not a.get("normalized", False)
        dtype = np.dtype({5123: "<u2", 5125: "<u4", 5121: "u1", 5126: "<f4"}[a["componentType"]])
        cols = {"SCALAR": 1, "VEC3": 3}[a["type"]]
        return np.ndarray(
            (a["count"], cols),
            dtype,
            buf,
            offset=v.get("byteOffset", 0) + a.get("byteOffset", 0),
            strides=(v.get("byteStride", dtype.itemsize * cols), dtype.itemsize),
        )

    (root,) = g["scenes"][g.get("scene", 0)]["nodes"]
    nodes = {}

    def walk(i, P, path):
        ob = g["nodes"][i]
        name = ob["name"]
        assert name not in nodes
        mat = np.eye(4)
        if "matrix" in ob:
            mat = np.array(ob["matrix"]).reshape(4, 4).T
        else:
            mat[:3, :3] = Rotation.from_quat(
                ob.get("rotation", [0, 0, 0, 1])
            ).as_matrix() @ np.diag(ob.get("scale", [1, 1, 1]))
            mat[:3, 3] = ob.get("translation", [0, 0, 0])
        # All source content is expressed relative to the named tool root, not the scene parent.
        W = (P @ mat) if i != root else np.eye(4)
        p = (path + "/" + name).lstrip("/")
        nodes[name] = (ob, p, W)
        for c in ob.get("children", []):
            walk(c, W, p)

    walk(root, np.eye(4), "")
    return g, nodes, acc


def rx(P, ang, pivot):
    return (P - pivot) @ Rotation.from_rotvec([math.radians(ang), 0, 0]).as_matrix().T + pivot


def buildgroup(g, nodes, acc, tool, suffixes, spec):
    records = []
    tri = []
    groups = []
    address = []
    vrefs = []
    verts = []
    vert_pose = []
    piv = None
    angles = (0.0, 0.0)
    bind = None
    for gi, suf in enumerate(suffixes):
        name = tool + "_" + suf
        ob, path, M = nodes[name]
        assert np.allclose(M[:3, :3], np.eye(3), atol=1e-12, rtol=0)
        pivot = M[:3, 3] * 1000
        move = next((r for r in spec["jaws"] if r["node"] == name), None)
        ca = 0.0
        if move:
            assert len(suffixes) == 1 and move["axis"] == [1, 0, 0]
            piv = pivot
            angles = move["closed_deg"], move["open_deg"]
            ca = angles[0]
            bind = name
        for pi, pr in enumerate(g["meshes"][ob["mesh"]]["primitives"]):
            assert not pr.get("targets") and pr.get("mode", 4) == 4 and "indices" in pr
            v0 = acc(pr["attributes"]["POSITION"]).astype(float) * 1000
            v = v0 @ M[:3, :3].T + pivot
            f = acc(pr["indices"]).reshape(-1, 3).astype(int)
            vf = np.unique(f.ravel())
            assert len(vf) == len(v)
            if ca:
                v = rx(v, ca, pivot)
            # Topology on exact duplicate coordinates; never repair, smooth, or remove a face.
            vv, ix = np.unique(v, axis=0, return_inverse=True)
            m = trimesh.Trimesh(vv, ix[f], process=False)
            assert (
                m.is_watertight
                and m.is_winding_consistent
                and np.all(m.area_faces > 0)
                and m.volume > 0
            )
            counts = [(len(a.faces), float(a.volume)) for a in m.split(only_watertight=False)]
            assert all(v > 0 for _, v in counts)
            records.append(
                dict(
                    node_path=path,
                    mesh_index=ob["mesh"],
                    primitive=pi,
                    position_accessor=pr["attributes"]["POSITION"],
                    index_accessor=pr["indices"],
                    all_referenced_vertices=len(v),
                    distinct_positions=len(vv),
                    all_triangles=len(f),
                    closed_welded_shells=len(counts),
                    closed_shell_triangle_counts=[n for n, _ in counts],
                    closed_bounds_root_m=met([v.min(0), v.max(0)]),
                )
            )
            tri.append(v[f])
            groups.extend([gi] * len(f))
            verts.append(v)
            vert_pose.append(v0)
            address.extend((name, pi, int(fi)) for fi in range(len(f)))
            vrefs.extend((name, pi, int(vi)) for vi in range(len(v)))
    tris = arr(np.concatenate(tri))
    groups = np.ascontiguousarray(groups, np.int32)
    DLL.setup(len(tris), ptr(tris), ptr(groups))
    vs = arr(np.concatenate(verts))
    uv, first = np.unique(vs, axis=0, return_index=True)
    refs = [vrefs[i] for i in first]
    return records, tris, uv, refs, address, piv, angles, bind, vert_pose


def segment_dist(v, a, b):
    e = b - a
    t = np.clip((v - a) @ e / (e @ e), 0, 1)
    return norm(v - (a + t[:, None] * e))


def frame(a, b):
    u = (b - a) / norm(b - a)
    x = np.cross(u, [0, 1, 0])
    x = x / norm(x)
    return x, np.cross(u, x), u


def samples(a, b, r, nt, nz, nh, interior=False):
    x, y, u = frame(a, b)
    th = np.arange(nt) * (2 * np.pi / nt)
    v = x * np.cos(th)[:, None] + y * np.sin(th)[:, None]
    ts = np.linspace(0, 1, nz)
    pts = [
        (a + (b - a) * ts[:, None])[:, None, :] + r * v,
    ]
    for pole, sign in ((a, -1), (b, 1)):
        ph = np.linspace(0, np.pi / 2, nh + 1)[1:]
        q = v[None, :, :] * np.cos(ph)[:, None, None] + sign * u * np.sin(ph)[:, None, None]
        pts.append(pole + r * q)
    if interior:
        pts.append((a + (b - a) * ts[:, None])[:, None, :] + 0.62 * r * v)
        pts.append((a + (b - a) * ts[:, None])[:, None, :])
    return np.concatenate([p.reshape(-1, 3) for p in pts])


def fit(v, shaft):
    # Optimize surface-to-surface excess on a deterministic angular/axial stencil. The final gate is independent of this objective.
    lo, hi = v.min(0), v.max(0)
    L = hi[2] - lo[2]
    w = np.max((hi - lo)[:2]) / 2
    za, zb = lo[2], hi[2]
    means = (hi + lo) / 2
    A = np.r_[means[:2], za]
    B = np.r_[means[:2], zb]
    seeds = []

    def score(ab):
        a, b = ab.reshape(2, 3)
        r = segment_dist(v, a, b).max() + PAD_MM
        p = samples(a, b, r, 12, 15 if not shaft else 17, 3)
        # all samples belong to capsule boundary (strict enclosure)
        return float(dist(p, False).max())

    seeds.append(np.r_[A, B])
    P = v - v.mean(0)
    u = np.linalg.svd(P, full_matrices=False)[2][0]
    u *= np.sign(u[2])
    pr = P @ u
    a = v.mean(0) + u * pr.min()
    b = v.mean(0) + u * pr.max()
    seeds.append(np.r_[a, b])
    for s in (0, 0.5, 1):
        aa = v[v[:, 2] < za + min(0.20 * L, 2 * w)].mean(0)
        bb = v[v[:, 2] > zb - min(0.20 * L, 2 * w)].mean(0)
        aa[2] = za + s * w
        bb[2] = zb - s * w
        seeds.append(np.r_[aa, bb])
        seeds.append(np.r_[A + [0, 0, s * w], B - [0, 0, s * w]])
    costs = [score(seed) for seed in seeds]
    base = costs[0]
    i = int(np.argmin(costs))
    ab = seeds[i].copy()
    cost = costs[i]
    evaluations = len(costs)
    # Six independent Cartesian endpoint coordinates plus translation, symmetric inset, and common tilt directions.
    dirs = (
        [d for d in np.eye(6)]
        + [np.r_[d, d] for d in np.eye(3)]
        + [np.r_[d, -d] for d in np.eye(3)]
    )
    for st in (0.45, 0.23, 0.12, 0.06, 0.025, 0.010):
        for _ in range(2):
            improved = False
            for d in dirs:
                vals = [score(ab + sg * st * w * d) for sg in (1, -1)]
                evaluations += 2
                ii = int(np.argmin(vals))
                if vals[ii] < cost - 1e-8:
                    ab += ((1, -1)[ii]) * st * w * d
                    cost = vals[ii]
                    improved = True
            if not improved:
                break
    coarse_cost = cost
    first = ab.copy()
    if shaft:
        # The straight shank can dwarf a short yoke/insulated transition. Seed additional circular stations
        # every ~0.8 mm through the distal 25 mm, rather than letting a long regular grid skip them.
        zs = np.linspace(max(za, zb - 25), zb, 33)
        nr = 18
        th = np.arange(nr) * 2 * np.pi / nr

        def feature_score(vec):
            a, b = vec.reshape(2, 3)
            r = segment_dist(v, a, b).max() + PAD_MM
            x, y, u = frame(a, b)
            z = np.unique(np.clip((zs - a[2]) / (b[2] - a[2]), 0, 1))
            ring = x * np.cos(th)[:, None] + y * np.sin(th)[:, None]
            extra = (a + (b - a) * z[:, None])[:, None, :] + r * ring
            ps = np.r_[samples(a, b, r, nr, 7, 5), extra.reshape(-1, 3)]
            return float(dist(ps, False).max())

        rich = [ab, *seeds]
        fc = [feature_score(x) for x in rich]
        ii = int(np.argmin(fc))
        ab = rich[ii].copy()
        cost = fc[ii]
        evaluations += len(fc)
        for st in (0.40, 0.19, 0.08, 0.035, 0.014):
            for _ in range(2):
                changed = False
                for d in dirs:
                    vals = [feature_score(ab + sg * st * w * d) for sg in (1, -1)]
                    evaluations += 2
                    ii = int(np.argmin(vals))
                    if vals[ii] < cost - 1e-8:
                        ab += ((1, -1)[ii]) * st * w * d
                        cost = vals[ii]
                        changed = True
                if not changed:
                    break
    finalists = {"centered_no_inset": seeds[0].reshape(2, 3), "coarse_pattern": first.reshape(2, 3)}
    if shaft:
        finalists["feature_pattern"] = ab.reshape(2, 3)
    return finalists, dict(
        raw_axis_baseline_sample_max_mm=base,
        first_stage_coarse_boundary_max_mm=coarse_cost,
        extra_shaft_feature_stations=33 if shaft else 0,
        last_stencil_boundary_max_mm=cost,
        candidate_evaluations=evaluations,
        initial_seed_count=len(seeds),
        selection="Free 3D endpoints; centered/PCA/slanted seeds; endpoint/translation/tilt/inset pattern search. Minimize maximum nearest-triangle distance on coarse capsule boundary. Not a global optimum; gate uses independent whole-volume cover.",
    )


def strip_width(v2):
    h = ConvexHull(v2)
    q = v2[h.vertices]
    e = np.roll(q, -1, axis=0) - q
    n = np.c_[-e[:, 1], e[:, 0]] / norm(e)[:, None]
    w = np.ptp(q @ n.T, axis=0)
    idx = w.argmin()
    return w[idx], n[idx]


def independent(v, refs, shaft):
    # Every projected capsule has minimum width 2r; it encloses every projected mesh vertex.
    w0, n0 = strip_width(v[:, 1:])
    xwidth = np.ptp(v[:, 0])
    bounds = [
        dict(
            type="projected_min_width_vs_thickness",
            plane_axes="YZ",
            minimum_visual_hull_width_in_plane_mm=w0,
            minimum_width_direction_yz=n0.tolist(),
            thin_axis="X",
            thin_axis_visual_width_mm=xwidth,
            lower_bound_mm=max(0.0, (w0 - xwidth) / 2 - EPS_MM),
        )
    ]
    for direction in range(1, 3):
        plane = [i for i in range(3) if i != direction]
        w, n = strip_width(v[:, plane])
        oo = np.ptp(v[:, direction])
        bounds.append(
            dict(
                type="projected_min_width_vs_thickness",
                plane_axes="".join("XYZ"[i] for i in plane),
                minimum_visual_hull_width_in_plane_mm=w,
                minimum_width_direction_2d=n.tolist(),
                thin_axis="XYZ"[direction],
                thin_axis_visual_width_mm=oo,
                lower_bound_mm=max(0.0, (w - oo) / 2 - EPS_MM),
            )
        )
    if shaft:
        # A proximal ring nearest z_min, exact plane; use maximum full-group radial extent to bound any transverse width.
        base = v[:, 2].min()
        p = v[v[:, 2] == base]
        wp, _ = strip_width(p[:, :2])
        R = norm(v[:, :2]).max()
        bounds.append(
            dict(
                type="blunt_end_ring_all_axis_orientations",
                end_plane_root_z_m=base / 1000,
                ring_vertices=len(p),
                min_half_width_mm=wp / 2,
                outer_xy_radius_mm=R,
                lower_bound_mm=float(np.hypot(R, wp / 2) - R - EPS_MM),
            )
        )
    # Convex-hull counterexamples from actual vertices (not bbox corners). Mix uniform vertex pairs and hull pairs over several chord fractions.
    hull = ConvexHull(v).vertices
    rng = np.random.default_rng(451726)
    i0 = rng.integers(len(v), size=(12000, 2))
    ih = rng.choice(hull, size=(9000, 2))
    ids = np.r_[i0, ih]
    ts = np.array([0.25, 0.5, 0.75])
    best = 0
    rec = None
    for t in ts:
        p = v[ids[:, 0]] * (1 - t) + v[ids[:, 1]] * t
        d = dist(p)
        i = int(d.argmax())
        if d[i] > best:
            best = float(d[i])
            rec = dict(
                type="inside_convex_hull_chord",
                coefficient_of_second=float(t),
                mesh_vertex_refs=[list(refs[k]) for k in ids[i]],
                mesh_vertices_root_m=met(v[ids[i]]),
                forced_point_root_m=met(p[i]),
                lower_bound_mm=max(0.0, best - EPS_MM),
            )
    if rec:
        bounds.append(rec)
    return sorted(bounds, key=lambda z: -z["lower_bound_mm"])


def nearest(p, tris, face_refs):
    pp = np.broadcast_to(p, (len(tris), 3))
    q = trimesh.triangles.closest_point(tris, pp)
    distances = norm(q - p)
    i = int(distances.argmin())
    return dict(
        query_root_m=met(p),
        closest_triangle_point_root_m=met(q[i]),
        face_reference=list(face_refs[i]),
        nearest_triangle_distance_mm=float(distances[i]),
    )


def escape(p, tris):
    # Independent global exterior certificate: explicit unobstructed half-line from query to infinity. A missed direction proves nothing; parity is a separate guard.
    rng = np.random.default_rng(30998)
    z = rng.normal(size=(256, 3))
    dirs = np.r_[np.eye(3), -np.eye(3), z / norm(z)[:, None]]
    e = tris[:, 1] - tris[:, 0]
    f = tris[:, 2] - tris[:, 0]
    s = p - tris[:, 0]
    q = np.cross(s, e)
    m = np.cross(e, f)
    mm = norm(m)
    for v in dirs:
        h = np.cross(v, f)
        det = np.sum(e * h, axis=1)
        ok = abs(det) > 1.0e-13 * norm(e) * norm(f)
        cop = (~ok) & (abs(np.sum(s * m, axis=1)) < 1.0e-9 * mm)
        if cop.any():
            continue
        u = np.sum(s * h, axis=1)[ok] / det[ok]
        w = (q @ v)[ok] / det[ok]
        t = np.sum(f * q, axis=1)[ok] / det[ok]
        hit = (u >= -1e-8) & (w >= -1e-8) & (u + w <= 1 + 1e-8) & (t >= -1e-8)
        if not np.any(hit):
            return dict(
                unobstructed_ray_direction_root=v.tolist(),
                intersected_triangles=0,
                triangles_tested=len(tris),
            )
    return None


def volume_bound(a, b, r, best, pbest, eps=BOUND_RES_MM, cap=800000):
    """Cover the ENTIRE solid capsule K. A cell's nonnegative d(center, solid)+covering radius bounds each point in that parameter cell. Pruned bounds are retained."""
    x, y, u = frame(a, b)
    L = norm(b - a)
    cells = []
    for k in (0, -1, 1):
        edges = np.linspace(
            0, L if k == 0 else np.pi / 2, (max(2, math.ceil(L / 10)) if k == 0 else 4) + 1
        )
        for l, h in zip(edges, edges[1:]):
            for t in np.arange(12) * np.pi / 6:
                for g in (0, r / 2):
                    cells.append(
                        [k, (l + h) / 2, t + np.pi / 12, g + r / 4, (h - l) / 2, np.pi / 12, r / 4]
                    )
    n = 0
    dead = 0.0
    budget = False
    cells = np.array(cells)
    remaining = 0.0
    rev = 0
    while len(cells):
        rev += 1
        k, c, th, rh, dc, dt, dr = cells.T
        isc = k == 0
        si = np.sin(c)
        co = np.cos(c)
        sg = np.where(isc, 1, si)
        radial = x * np.cos(th)[:, None] + y * np.sin(th)[:, None]
        pt = (
            np.where((k > 0)[:, None], b, a)
            + radial * (rh * sg)[:, None]
            + np.where(isc, c, k * rh * co)[:, None] * u
        )
        d = dist(pt)
        j = int(d.argmax())
        if d[j] > best:
            best = float(d[j])
            pbest = pt[j].copy()
        # Exact interval covering-radius inequality in cylindrical/spherical coordinates (see README).
        hi = rh + dr
        az = (2 * rh * hi) * (1 - np.cos(dt))
        polar = 2 * rh * hi * (1 - np.cos(dc))
        sa = np.sin(np.minimum(c + dc, np.pi / 2))
        rz = np.sqrt(dr**2 + np.where(isc, dc**2 + az, polar + az * si * sa))
        up = d + rz + EPS_MM
        n += len(cells)
        discard = up <= best + eps
        dead = max(dead, float(np.max(up[discard], initial=0)))
        live = ~discard
        if not live.any():
            break
        if n >= cap:
            budget = True
            remaining = float(np.max(up[live]))
            break
        # Split whichever parameter contributes most to this cell's covering radius.
        score = np.stack(
            [np.where(isc, dc**2, polar), np.where(isc, az, az * si * sa), dr**2], axis=1
        )
        choose = np.argmax(score[live], axis=1)
        old = cells[live]
        ii = np.arange(len(old))
        old[ii, choose + 4] *= 0.5
        left = old.copy()
        right = old.copy()
        left[ii, choose + 1] -= old[ii, choose + 4]
        right[ii, choose + 1] += old[ii, choose + 4]
        cells = np.concatenate([left, right])
    return (
        best,
        pbest,
        dict(
            upper_bound_mm=max(best + EPS_MM, dead, remaining),
            cells_evaluated=n,
            cover_split_rounds=rev,
            target_interval_width_mm=eps,
            cell_budget_reached=budget,
            definition="Continuum over entire enclosed capsule volume, including internal windows. Upper bound from a complete Lipschitz cell cover, not a sample maximum.",
        ),
    )


def parity_independent(p, tris, face_refs):
    # Signed solid angles on each closed oriented named mesh; 0 outside, 4pi inside. Second implementation independent of BVH ray parity.
    t = tris - p
    x, y, z = t.transpose(1, 0, 2)
    a, b, c = norm(x), norm(y), norm(z)
    den = a * b * c + (x * y).sum(1) * c + (y * z).sum(1) * a + (z * x).sum(1) * b
    omega = 2 * np.arctan2(np.einsum("ij,ij->i", x, np.cross(y, z)), den)
    names = np.array([q[0] for q in face_refs])
    w = {n: float(omega[names == n].sum() / (4 * np.pi)) for n in np.unique(names)}
    assert max(abs(v) for v in w.values()) < 1e-7, w
    return w


def window_proof(v, refs, tris, address):
    # Search across opposing sides, mid-body; require an unobstructed +-Y through-line (not a blind pocket or material). Use real mesh vertices only.
    rng = np.random.default_rng(7181)
    mask = (v[:, 2] > 335.0) & (v[:, 2] < 350.0)
    left = np.flatnonzero(mask & (v[:, 0] < -0.35))
    right = np.flatnonzero(mask & (v[:, 0] > 0.35))
    pair = np.c_[rng.choice(left, 30000), rng.choice(right, 30000)]
    L = v[pair[:, 0]]
    R = v[pair[:, 1]]
    keep = (abs(L[:, 2] - R[:, 2]) < 1.0) & (abs(L[:, 1] - R[:, 1]) < 0.3)
    pair = pair[keep]
    pp = (v[pair[:, 0]] + v[pair[:, 1]]) * 0.5
    dd = dist(pp)
    for i in np.argsort(dd)[::-1][:300]:
        p = pp[i]
        e = tris[:, 1] - tris[:, 0]
        f = tris[:, 2] - tris[:, 0]
        h = np.cross([0, 1, 0], f)
        det = (e * h).sum(1)
        ok = abs(det) > 1e-12 * norm(e) * norm(f)
        s = p - tris[:, 0]
        q = np.cross(s, e)
        ut = (s * h).sum(1)[ok] / det[ok]
        wt = q[ok, 1] / det[ok]
        cop = (~ok) & (abs((s * np.cross(e, f)).sum(1)) < 1e-9 * norm(np.cross(e, f)))
        if not cop.any() and not ((ut >= -1e-8) & (wt >= -1e-8) & (ut + wt <= 1 + 1e-8)).any():
            return dict(
                type="grasper_through_window_chord",
                coefficient_of_second=0.5,
                mesh_vertex_refs=[list(refs[k]) for k in pair[i]],
                mesh_vertices_root_m=met(v[pair[i]]),
                forced_point_root_m=met(p),
                through_line_root_direction=[0, 1, 0],
                through_line_intersections=0,
                triangles_tested=len(tris),
                lower_bound_mm=float(dd[i] - EPS_MM),
            )
    raise ValueError("No confirmed window chord")


def evaluate(tool, part, suffixes, g, nodes, acc, spec):
    records, tris, v, refs, address, pivot, ang, bind, vl = buildgroup(
        g, nodes, acc, tool, suffixes, spec
    )
    shaft = part == "shaft"
    ind = independent(v, refs, shaft)
    if tool == "grasper" and not shaft:
        ind.append(window_proof(v, refs, tris, address))
    for q in ind:
        if "forced_point_root_m" in q:
            p = np.array(q["forced_point_root_m"]) * 1000
            q["nearest_mesh"] = nearest(p, tris, address)
            q["winding_by_node"] = parity_independent(p, tris, address)
            q["escape_ray"] = escape(p, tris)
            assert (
                abs(q["nearest_mesh"]["nearest_triangle_distance_mm"] - q["lower_bound_mm"]) < 1e-6
            )
    ind.sort(key=lambda q: -q["lower_bound_mm"])
    finalists, optim = fit(v, shaft)
    trials = []
    scored = {}
    for label, ab in finalists.items():
        a, b = ab
        ds = segment_dist(v, a, b)
        idx = int(ds.argmax())
        r = float(ds[idx]) + PAD_MM
        dense = samples(a, b, r, 64, 151 if not shaft else 301, 24, True)
        dd = dist(dense)
        i = int(dd.argmax())
        sample = float(dd[i])
        best, pbest, cert = volume_bound(a, b, r, sample, dense[i].copy())
        scored[label] = (ab, ds, idx, r, len(dense), sample, best, pbest, cert)
        trials.append(
            dict(
                stage=label,
                volume_excess_lower_mm=best - EPS_MM,
                volume_excess_upper_mm=cert["upper_bound_mm"],
            )
        )
    chosen = min(trials, key=lambda x: x["volume_excess_upper_mm"])["stage"]
    ab, ds, idx, r, n_dense, sample, best, pbest, cert = scored[chosen]
    a, b = ab
    optim["finalist_comparison"] = trials
    optim["selected_by_smallest_proved_upper_bound"] = chosen
    enc = dict(
        max_mesh_vertex_to_finite_axis_mm=float(ds[idx]),
        outward_numeric_pad_mm=PAD_MM,
        max_mesh_outside_capsule_mm=0.0,
        max_signed_residual_mm=float(ds[idx] - r),
        max_vertex_ref=list(refs[idx]),
        max_vertex_root_m=met(v[idx]),
        all_referenced_vertices=sum(x["all_referenced_vertices"] for x in records),
        distinct_vertex_positions=len(v),
        triangles=len(tris),
        zero_visual_underreach_verified=True,
        reason="Distance to a closed segment is convex on each triangle; maximum is attained at a triangle vertex. Capsule contains the triangle mesh and its enclosed solid.",
    )
    w = nearest(pbest, tris, address)
    w["winding_by_node"] = parity_independent(pbest, tris, address)
    w["escape_ray"] = escape(pbest, tris)
    w["query_to_capsule_axis_mm"] = float(segment_dist(pbest[None, :], a, b)[0])
    assert w["query_to_capsule_axis_mm"] <= r + 1e-8
    assert abs(w["nearest_triangle_distance_mm"] - best) < 1e-6
    lower = max(0.0, best - EPS_MM)
    assert cert["upper_bound_mm"] >= max(ind[0]["lower_bound_mm"], lower)
    moving = bool(bind)
    zs = []
    for t in np.linspace(0, 1, 9):
        dz = t * (ang[1] - ang[0])
        mv = lambda P: rx(P, dz, pivot) if moving else P
        ma, mb = mv(ab)
        zs.append(abs(segment_dist(mv(v), ma, mb).max() - ds[idx]))
    motion = dict(
        kind="rotate_about_existing_node" if moving else "rigid",
        moving_node=bind,
        attachment_path=nodes[bind][1] if moving else tool + "_root",
        pivot_root_m=met(pivot) if moving else None,
        axis_root=[1, 0, 0] if moving else None,
        file_rest_local_x_deg=0 if moving else None,
        closed_local_x_deg=ang[0] if moving else None,
        open_local_x_deg=ang[1] if moving else None,
        normalized_open=(
            "q=0 closed, q=1 open; relative-to-closed Rx(q*(open_deg-closed_deg)); root_point(q)=pivot+Rx*(root_point_closed-pivot). To use node-local binding, inverse CLOSED node transform ONCE; apply current node transform, not a second pivot rotation."
            if moving
            else "Identity for all q; follows tool ROOT."
        ),
        max_enclosure_delta_mm_9_pose_check=float(max(zs)),
        continuous_proof="Same rigid isometry transports capsule, assigned visual solid, all axes and witnesses. Both directed distances and geometric lower bounds are invariant for every q, not just nine checked poses. No inter-part or inter-frame swept contact follows from this.",
    )
    if moving:
        motion["closed_endpoints_in_authored_node_local_m"] = met(rx(ab, -ang[0], pivot) - pivot)
    u = (b - a) / norm(b - a)
    poles = np.array([a - r * u, b + r * u])
    pole_evidence = [
        dict(end=label, point_root_m=met(pt), distance_to_solid_mm=float(d))
        for label, pt, d in zip(("A_outward", "B_outward"), poles, dist(poles))
    ]
    return dict(
        id=part,
        shape="capsule",
        endpoints_root_closed_m=met(ab),
        radius_m=r / 1000,
        node_membership=[x["node_path"] for x in records],
        primitives=records,
        motion=motion,
        enclosure=enc,
        excess_slack=dict(
            tolerance_mm=TOL_MM,
            metric="sup over p in solid capsule K of Euclidean distance to assigned closed mesh solid union M (inside M -> 0); enclosure makes reverse directed distance zero.",
            lower_bound_mm=lower,
            **cert,
            dense_interior_and_boundary_samples=n_dense,
            dense_sample_max_mm=sample,
            end_pole_diagnostics=pole_evidence,
            strongest_measured_witness=w,
        ),
        independent_lower_bounds=ind,
        optimization=optim,
        passes_0p3_mm_enclosure_and_excess=(
            False if lower > TOL_MM else (True if cert["upper_bound_mm"] <= TOL_MM else None)
        ),
        all_single_capsules_impossible_at_0p3_mm=bool(ind[0]["lower_bound_mm"] > TOL_MM),
        eligible_for_scoring=False,
        usage="Diagnostic conservative broad-phase only. Require part-specific continuous triangle/solid narrow phase; do not block or score on this capsule alone.",
    )


def run(args):
    for tool in args.tools:
        v = (args.visual_root / tool / VISUAL[tool][0]).read_bytes()
        locked, spec, frames = lock(args.repo, tool, v)
        g, nodes, acc = gltf(v)
        assert tool + "_root" in nodes
        parts = []
        for part, suffixes in MEMBERS[tool].items():
            p = evaluate(tool, part, suffixes, g, nodes, acc, spec)
            parts.append(p)
            e = p["excess_slack"]
            print(
                f"{tool}.{part}: {e['lower_bound_mm']:.5f} <= excess <= {e['upper_bound_mm']:.5f} mm; any capsule >= {p['independent_lower_bounds'][0]['lower_bound_mm']:.5f}; cells {e['cells_evaluated']}",
                flush=True,
            )
        m = [n for n, (o, path, M) in nodes.items() if "mesh" in o]
        inc = {n for seq in MEMBERS[tool].values() for n in (tool + "_" + s for s in seq)}
        excluded = {
            nodes[n][1]: (
                "detachable/deformable consumable clip; morph not a jaw/shaft, separate blocker required for clip coverage"
                if n.endswith("_clip")
                else "external handle, outside shaft/working-end scope"
            )
            for n in m
            if n not in inc
        }
        assert all(k.endswith(("_handle", "_clip")) for k in excluded)
        fragment = dict(
            schema_version=1,
            tool=tool,
            tool_ids=spec["tool_ids"],
            status="OFFLINE_DIAGNOSTIC_NOT_FOR_SCORING",
            runtime_enabled=False,
            usable_as_tip_blocker_without_narrow_phase=False,
            coordinate_system="Closed-pose right-handed glTF tool ROOT metres; +Z distal, +Y up; A/B are spherical-cap centers (not outer poles); no importer flip, scale, contact skin or root-to-tip offset applied.",
            normalized_open_range=[0, 1],
            visual_lock=locked,
            part_definition="One rigid shaft group includes ALL shaft and fixed transition/hinge/neck/clevis primitives. Exactly one additional whole jaw/blade/electrode group each; all ends, windows/bores, taper, flats and backs included. Empty nodes contain no triangles.",
            excluded_mesh_nodes=excluded,
            capsules=parts,
        )
        args.output.mkdir(parents=True, exist_ok=True)
        dest = args.output / (tool + ".json")
        dest.write_text(json.dumps(fragment, indent=2, allow_nan=False) + "\n")


if __name__ == "__main__":
    if not __debug__:
        raise RuntimeError("Do not disable validation with -O")
    p = argparse.ArgumentParser(description=__doc__)
    p.add_argument("--repo", required=True, type=Path)
    p.add_argument(
        "--visual-root",
        required=True,
        type=Path,
        help="Directory containing tool/filename, e.g. from instrument_inputs.py",
    )
    p.add_argument("--output", required=True, type=Path)
    p.add_argument("--tools", nargs="+", choices=VISUAL, default=list(VISUAL))
    args = p.parse_args()
    with tempfile.TemporaryDirectory() as td:
        setup_backend(td)
        run(args)
