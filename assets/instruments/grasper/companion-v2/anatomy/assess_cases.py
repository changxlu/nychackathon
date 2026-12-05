#!/usr/bin/env python3
"""Recompute read-only, hash-pinned rigid jaw/organ section and pose tests. See METHODS.md."""

import argparse, csv, hashlib, importlib.metadata as im, json, math, struct, sys
from pathlib import Path
import numpy as np
import trimesh as tm
import manifold3d as md
from scipy.spatial import ConvexHull, distance
from shapely.geometry import Polygon, Point

PIN = "685fc948f9b03047f36ff7ca0f9298aaa194be36"
BASE = f"https://github.com/changxlu/nychackathon/blob/{PIN}/"
MEDIA = f"https://media.githubusercontent.com/media/changxlu/nychackathon/{PIN}/"
CASE_INFO = {
    "case_001": (
        "s0306",
        (
            "f0c3e87764a78cd6d235ca1d2b7eb3d7db7f14cf",
            "97edde8ede73b9a4b3e42a755aae569d80650cbfdee5d9bea1a46955a3158c4f",
            145224,
        ),
        (
            "e7b837e12ad16b8312da0d3cb86f6b439618353a",
            "eeda4cdc9df26a3c485a22f612636fc2af199c11313464f3797034189ef010eb",
            721164,
        ),
        "67cdc59dc5a47f3ff61f4535d22ba5a9a95d275c",
    ),
    "case_002": (
        "s0325",
        (
            "3e95f3dc60dc363790193de06ac2bc90f488e089",
            "96c7e74ffd1fbc4cee7889aea0df32f33252155667a4f9355fa46a447b1881cd",
            145224,
        ),
        (
            "3bd59372bb175ce8a451eff9a4c793368d95232a",
            "179c62c6ce530d0b38457bb9ba6359b9092d0db328c8eea262a7b55f54ed80bd",
            721276,
        ),
        "bed48e853cf976aa896a9e0e554b1d375ecb8907",
    ),
}
VIS = "742323c70b0350ac61045e561854599f7ca0724a432688e70e6b00025bbc195e"
SPEC = "f7b817fd1e6a50afe4c1491ca745aa86903bd6cda23797a3f9ad4570fd984687"
SEARCH_STATIONS = {1, 2, 3, 4, 5, 6, 7, 10, 15, 20, 25, 50, 75, 90, 95, 97, 98, 99}
LOCAL_STATIONS = {10, 25, 50, 75, 90}
ANGLES = range(0, 360, 5)
WEDGE_OFFS = (0.0, -0.7, 0.7)
LOCAL_OFFS = (0.0, -0.7, 0.7)
LOCAL_PEN = (1.0, 2.0, 3.0, 4.0, 5.0, 7.0, 9.0)
R = np.radians(25)
CO = np.cos(R)
SI = np.sin(R)
TA = np.tan(R)
ZLO = 2.8 * CO
ZHI = 22.765 * CO
ZTIP = 22.4 * CO
NAMES = (
    "grasper_jaw_left",
    "grasper_jaw_right",
    "grasper_hinge",
    "grasper_shaft",
    "grasper_handle",
)
D = 100.0
EPS = 1e-8


def arr(v):
    return np.asarray(v, dtype=float)


def sha(p):
    return hashlib.sha256(p.read_bytes()).hexdigest()


def outjson(path, v):
    path.write_text(
        json.dumps(
            v,
            indent=2,
            allow_nan=False,
            default=lambda x: x.tolist() if isinstance(x, np.ndarray) else x.item(),
        )
        + "\n"
    )


def outcsv(path, rows):
    with path.open("w", newline="") as f:
        w = csv.DictWriter(f, fieldnames=list(rows[0]))
        w.writeheader()
        w.writerows(rows)


def cleanmesh(m):
    m = m.copy()
    m.merge_vertices(merge_norm=True, merge_tex=True)
    assert (
        m.is_watertight
        and m.is_winding_consistent
        and m.volume > 0
        and min(m.area_faces) > 1e-12
    )
    return m


def solid(m):
    m = md.Manifold(
        md.Mesh64(
            np.ascontiguousarray(m.vertices, dtype=np.float64),
            np.ascontiguousarray(m.faces, dtype=np.uint64),
        )
    )
    assert m.status() == md.Error.NoError and m.volume() > 0
    return m


def load_case(p):
    sc = tm.load_scene(p)
    assert len(sc.graph.nodes_geometry) == 1
    T, k = sc.graph.get(sc.graph.nodes_geometry[0])
    m = sc.geometry[k].copy()
    m.apply_transform(T)
    m.apply_scale(1000)
    return cleanmesh(m)


def meshinfo(m):
    return dict(
        vertices=len(m.vertices),
        triangles=len(m.faces),
        watertight=m.is_watertight,
        components=m.body_count,
        winding_consistent=m.is_winding_consistent,
        min_triangle_area_mm2=float(m.area_faces.min()),
        bounds_case_xyz_mm=m.bounds,
        volume_mm3=m.volume,
    )


def prepare_tool(visual, spec):
    sc = tm.load_scene(visual)
    data = json.loads(spec.read_text())
    assert data["pose"]["left_x_deg"] == [0, 25] and data["pose"]["right_x_deg"] == [
        0,
        -25,
    ]
    meshes = []
    hinge = 1000 * arr(data["pose"]["hinge_in_root_m"])
    for i, n in enumerate(NAMES):
        T, k = sc.graph.get(n)
        m = sc.geometry[k].copy()
        m.apply_transform(T)
        m.apply_scale(1000)
        m.apply_translation(-hinge)
        if i < 2:
            m.apply_transform(
                tm.transformations.rotation_matrix(R if i == 0 else -R, [1, 0, 0])
            )
        meshes.append(cleanmesh(m))
    bodies = [solid(m) for m in meshes]
    sweeps = [md.Manifold.batch_hull([m, m.translate([0, 0, -D])]) for m in bodies]
    jaw_hulls = [m.hull() for m in bodies[:2]]
    proxies = []
    for p in data["proxies"]:
        if p["shape"] != "convex_hull":
            continue
        h = md.Manifold.hull_points(1000 * arr(p["convex_vertices_m"]))
        h = h.rotate([25 if "left" in p["parent_node"] else -25, 0, 0])
        proxies.append((p["id"], h))
    patches = {
        p["id"]: Polygon(arr(p["polygon_xz_m"]) * 1000) for p in data["contact_regions"]
    }
    samples = [("heel", 0, 4.1), ("nose", 0, 22.1), ("nose", 0, 22.4)]
    for suff, x in [("rail_xneg", -1.68), ("rail_xpos", 1.68)]:
        samples += [(suff, x, z) for z in (6.0, 9.0, 13.4, 16.0, 18.0, 19.0, 20.5)]
    for suff, x, z in samples:
        for side in ("left", "right"):
            assert patches[f"inner_{side}_{suff}"].contains(Point(x, z))
    return meshes, bodies, sweeps, jaw_hulls, proxies, samples


def frames(m):
    vals, V = np.linalg.eigh(m.moment_inertia)
    a = V[:, 0]
    a = a * np.sign(a[1])
    b = np.cross(a, [0, 0, 1.0])
    b /= np.linalg.norm(b)
    c = np.cross(a, b)
    q = m.center_mass
    ax = (m.vertices - q) @ a
    return a, b, c, q, ax.min(), ax.max(), vals


def section(m, n, P):
    return tm.intersections.mesh_plane(m, n, P)


def grid_info(m, a, b, c, P):
    seg = section(m, a, P)
    world = seg.reshape(-1, 3)
    xy = (world - P) @ np.column_stack((b, c))
    h = ConvexHull(xy)
    hull = xy[h.vertices]
    e = np.roll(hull, -1, axis=0) - hull
    dirs = np.c_[-e[:, 1], e[:, 0]] / np.linalg.norm(e, axis=1)[:, None]
    width = np.ptp(hull @ dirs.T, axis=0)
    j = width.argmin()
    cal = dirs[j]
    uv = hull @ cal
    minpt = hull[uv.argmin()]
    maxpt = hull[uv.argmax()]
    # Section loop counts/areas; generate closed paths from actual segments (not convex hull).
    loops = tm.load_path(seg).discrete
    areas = []
    for loop in loops:
        v = (loop - P) @ np.column_stack((b, c))
        areas.append(Polygon(v))
    from shapely.ops import unary_union

    # symmetric difference permits holes if present
    region = Polygon()
    for poly in areas:
        region = region.symmetric_difference(poly)
    assert region.area > 0
    cen = np.array(region.centroid.coords[0])
    return (
        seg,
        hull,
        dict(
            min_feret_mm=float(width.min()),
            max_feret_mm=float(distance.pdist(hull).max()),
            section_area_mm2=region.area,
            loops=len(loops),
            center=P + b * cen[0] + c * cen[1],
            min_feret_normal=cal[0] * b + cal[1] * c,
            support_low=P + minpt[0] * b + minpt[1] * c,
            support_high=P + maxpt[0] * b + maxpt[1] * c,
        ),
    )


def geom_at(hull, angle, a, b, c, P):
    a0 = np.radians(angle)
    z = b * np.cos(a0) + c * np.sin(a0)
    y = np.cross(z, a)
    B = np.column_stack((a, y, z))
    yz = np.c_[hull @ arr([y @ b, y @ c]), hull @ arr([z @ b, z @ c])]
    hyz = yz.copy()
    hz = yz[:, 1].max() - ZHI
    hyz[:, 1] -= hz
    low = (hyz[:, 0] - TA * hyz[:, 1]).max()
    high = (hyz[:, 0] + TA * hyz[:, 1]).min()
    margin = min((high - low) * 0.5, hyz[:, 1].min() - ZLO)
    return B, yz, hz, low, high, margin


def all_poses(g, h, seg, a, b, c, P, kind):
    cand = []
    for angle in ANGLES:
        B, yz, hz, low, high, margin = geom_at(h, angle, a, b, c, P)
        y, z = B[:, 1], B[:, 2]
        if kind == "full_section":
            if margin < 0:
                continue
            for frac in WEDGE_OFFS:
                hy = (high + low) / 2 + frac * (high - low) / 2
                world = P + y * hy + z * hz
                cand.append(
                    dict(
                        deg=angle,
                        B=B,
                        H=world,
                        rank=margin * (1 - 0.15 * abs(frac)),
                        depth=None,
                        y_offset=frac,
                        margin=margin,
                    )
                )
        else:
            syz = (seg - P) @ B[:, 1:]
            Z = syz[:, :, 1]
            L = syz[:, 0]
            U = syz[:, 1]
            for pen in LOCAL_PEN:
                testZ = Z.min() + pen
                use = ((L[:, 1] <= testZ) & (testZ < U[:, 1])) | (
                    (U[:, 1] <= testZ) & (testZ < L[:, 1])
                )
                hits = np.sort(
                    L[use, 0]
                    + (testZ - L[use, 1])
                    * (U[use, 0] - L[use, 0])
                    / (U[use, 1] - L[use, 1])
                )
                if len(hits) != 2:
                    continue
                w = np.ptp(hits)
                hz = testZ - 22.1 * CO
                avail = 2 * 22.1 * SI - w
                if avail < 0.3 or w < 0.5:
                    continue
                for frac in LOCAL_OFFS:
                    hy = hits.mean() + frac * min(1.0, avail / 2)
                    world = P + y * hy + z * hz
                    cand.append(
                        dict(
                            deg=angle,
                            B=B,
                            H=world,
                            rank=min(w, 12) - 0.25 * abs(w - 11) - 0.08 * abs(frac),
                            depth=pen,
                            y_offset=frac,
                            margin=margin,
                        )
                    )
    cand = sorted(cand, key=lambda p: -p["rank"])
    if kind == "full_section":
        for p in cand:
            p["tilt_deg"] = 0
        return cand
    # Tilt the approach about the gap axis through the nose midpoint: that central chord stays fixed.
    expanded = []
    for p in cand:
        for phi in (0, -30, 30, -60, 60):
            B = p["B"]
            t = np.radians(phi)
            C = B @ arr(
                [[np.cos(t), 0, np.sin(t)], [0, 1, 0], [-np.sin(t), 0, np.cos(t)]]
            )
            expanded.append(
                dict(p, B=C, H=p["H"] + (B[:, 2] - C[:, 2]) * (22.1 * CO), tilt_deg=phi)
            )
    return expanded


def hit_witnesses(G, p, samples):
    B, H = p["B"], p["H"]
    out = []
    for suffix, x, s in samples:
        l = H + B @ arr([x, -s * SI, s * CO])
        r = H + B @ arr([x, s * SI, s * CO])
        hit = G.ray_cast(l, r)
        if (
            len(hit) != 2
            or np.dot(hit[0].normal, B[:, 1]) >= 0
            or np.dot(hit[1].normal, B[:, 1]) <= 0
        ):
            continue
        d0 = np.linalg.norm(arr(hit[0].position) - l)
        d1 = np.linalg.norm(r - arr(hit[1].position))
        w = np.linalg.norm(arr(hit[1].position) - arr(hit[0].position))
        if min(w, d0, d1) < 0.0001:
            continue
        out.append(
            dict(
                patch_pair=suffix,
                local_x_mm=x,
                local_z_mm=s,
                paired_gap_mm=2 * s * SI,
                distance_from_left_patch_mm=d0,
                distance_from_right_patch_mm=d1,
                inside_mesh_chord_mm=w,
                entry_case_xyz_mm=hit[0].position,
                exit_case_xyz_mm=hit[1].position,
            )
        )
    return out


def tf(B, H):
    return np.column_stack((B, H))


def inter(b, o):
    v = b ^ o
    assert v.status() == md.Error.NoError
    return max(0.0, v.volume())


def certificate(body, sweep, org, similar, limit=100):
    # Convex hull of translated endpoints contains every intermediate point of rigid translation.
    if inter(sweep, org) <= EPS:
        gap = sweep.min_gap(org, 1.0)
        # conservative positive separation; stop at 1 mm to avoid expansive search
        if gap > 1e-6:
            return dict(
                status="continuous_clear_convex_bound", lower_gap_mm_capped_1=gap
            )
    # Tight alternative: midpoint distance is 1-Lipschitz along a rigid translation, use clipped queries.
    seen = 0
    stack = [(0.0, D)]
    lower = 1.0
    while stack and seen < limit:
        l, r = stack.pop()
        mid = (l + r) / 2
        v = body.translate(-mid * similar)
        half = (r - l) / 2
        gap = v.min_gap(org, half + 1.0)
        seen += 1
        if gap > half + 1e-5:
            lower = min(lower, gap - half)
            continue
        if gap <= 1e-6 and inter(v, org) > EPS:
            return dict(status="sampled_positive_overlap", mid_retraction_mm=mid)
        if half < 0.05:
            return dict(status="inconclusive_bound", queries=seen)
        stack.extend(((l, mid), (mid, r)))
    if stack:
        return dict(status="inconclusive_budget", queries=seen)
    return dict(
        status="continuous_clear_distance_bound",
        queries=seen,
        lower_gap_mm_capped_1=lower,
    )


def select_pose(kind, prefix, candidates, G, L, tool, fast=False):
    meshes, bodies, sweeps, jh, proxies, samples = tool
    counters = dict(
        planar_candidates=len(candidates),
        witnessed=0,
        exact_jaw_tests=0,
        jaw_clear_gallbladder=0,
        jaw_clear_both_organs=0,
        complete_instrument_endpoint_clear=0,
        path_tests=0,
    )
    fail = None
    best = None
    score0 = -1
    # Maximum budget over exact two-jaw endpoint tests; scan other candidates for witnesses until budget reached.
    budget = 216 if kind == "full_section" else 4500
    for p in candidates:
        if counters["exact_jaw_tests"] >= budget:
            break
        ws = hit_witnesses(G, p, samples)
        if (
            len({w["patch_pair"] for w in ws}) < 2
            or max(w["inside_mesh_chord_mm"] for w in ws) < 1
        ):
            continue
        counters["witnessed"] += 1
        B, H = p["B"], p["H"]
        T = tf(B, H)
        posed = [b.transform(T) for b in bodies]
        counters["exact_jaw_tests"] += 1
        ovg = [inter(b, G) for b in posed[:2]]
        lv = None
        if fail is None or sum(ovg) < sum(fail["gallbladder_jaw_overlap_mm3"]):
            fail = {
                "yaw_deg": p["deg"],
                "tilt_deg": p["tilt_deg"],
                "hinge_case_xyz_mm": H,
                "basis_columns_tool_XYZ_in_case": B,
                "gallbladder_jaw_overlap_mm3": ovg,
            }
        if max(ovg) > EPS:
            continue
        counters["jaw_clear_gallbladder"] += 1
        lv = [inter(b, L) for b in posed[:2]]
        both = max(lv) <= EPS
        dct = dict(
            pose_id=prefix,
            scope=kind,
            yaw_deg=p["deg"],
            tilt_deg=p["tilt_deg"],
            hinge_case_xyz_mm=H,
            basis_columns_tool_XYZ_in_case=B,
            near_boundary_insertion_mm=p["depth"],
            lateral_center_offset_parameter=p["y_offset"],
            witnesses=ws,
        )
        score = 1
        if both:
            counters["jaw_clear_both_organs"] += 1
            restg = [inter(b, G) for b in posed[2:]]
            restl = [inter(b, L) for b in posed[2:]]
            score = 2
            if max(restg + restl) <= EPS:
                counters["complete_instrument_endpoint_clear"] += 1
                score = 3
                if counters["path_tests"] < 18:
                    counters["path_tests"] += 1
                    certs = {}
                    allok = True
                    for name, b, sw in zip(NAMES, posed, sweeps):
                        certs[name] = {}
                        for organ, obj in [("gallbladder", G), ("liver", L)]:
                            certs[name][organ] = certificate(
                                b, sw.transform(T), obj, B[:, 2]
                            )
                            allok &= certs[name][organ]["status"].startswith(
                                "continuous_clear"
                            )
                    dct["entry"] = certs
                    if allok:
                        score = 4
        if score > score0:
            best = (score, dct, p, posed)
            score0 = score
        if score == 4:
            break
    if best:
        score, dct, p, posed = best
        dct["endpoint_geometry"] = {
            n: {
                org: dict(
                    overlap_mm3=inter(b, o),
                    minimum_surface_gap_mm_capped_10=b.min_gap(o, 10.0),
                )
                for org, o in [("gallbladder", G), ("liver", L)]
            }
            for n, b in zip(NAMES, posed)
        }
        dct["jaw_proxy_check"] = {
            key: {
                org: inter(h.transform(tf(p["B"], p["H"])), o)
                for org, o in [("gallbladder_overlap_mm3", G), ("liver_overlap_mm3", L)]
            }
            for key, h in proxies
        }
        dct["entry_status"] = (
            "all_five_parts_both_organs_continuous_clear"
            if score == 4
            else (
                "endpoint_clear_entry_not_certified"
                if score == 3
                else (
                    "jaws_clear_both_not_whole_instrument"
                    if score == 2
                    else "jaws_clear_gallbladder_liver_overlaps"
                )
            )
        )
        dct["max_chord_witness"] = max(
            dct["witnesses"], key=lambda w: w["inside_mesh_chord_mm"]
        )
        return dct, counters, fail
    return None, counters, fail


def summarize(p, i):
    if p is None:
        return None
    keys = ["pose_id", "scope", "entry_status", "yaw_deg", "tilt_deg"]
    s = {k: p[k] for k in keys}
    s["frac_percent"] = i
    s["verified_paired_chords"] = len(p["witnesses"])
    s["chord_max_mm"] = p["max_chord_witness"]["inside_mesh_chord_mm"]
    s["jaw_L_gallbladder_gap_mm"] = p["endpoint_geometry"][NAMES[0]]["gallbladder"][
        "minimum_surface_gap_mm_capped_10"
    ]
    s["jaw_R_gallbladder_gap_mm"] = p["endpoint_geometry"][NAMES[1]]["gallbladder"][
        "minimum_surface_gap_mm_capped_10"
    ]
    s["hinge_xyz_case_mm"] = " ".join(f"{x:.6f}" for x in p["hinge_case_xyz_mm"])
    return s


def main():
    ap = argparse.ArgumentParser(description=__doc__)
    ap.add_argument(
        "--assets",
        required=True,
        type=Path,
        help="Case parent, containing case_001 and case_002",
    )
    ap.add_argument("--visual", required=True, type=Path)
    ap.add_argument("--spec", required=True, type=Path)
    ap.add_argument(
        "--out",
        required=True,
        type=Path,
        help="Separate output directory, never within input cases",
    )
    args = ap.parse_args()
    out = args.out.resolve()
    for cid in CASE_INFO:
        assert not out.is_relative_to((args.assets / cid).resolve())
    out.mkdir(parents=True, exist_ok=True)
    files = {"grasper_closed.glb": args.visual, "proxy_spec.json": args.spec}
    prov = {}
    for cid, (subj, gb, liv, man) in CASE_INFO.items():
        folder = args.assets / cid
        pr = {
            "subject": subj,
            "manifest_url": BASE + f"assets/{cid}/manifest.json",
            "manifest_git_blob": man,
            "objects": {},
        }
        prov[cid] = pr
        for n, (gitblob, oid, size) in [("gallbladder", gb), ("liver", liv)]:
            rel = f"assets/{cid}/{n}.glb"
            p = folder / (n + ".glb")
            f = p.read_bytes()
            assert (
                sha(p) == oid
                and len(f) == size
                and struct.unpack_from("<4sII", f) == (b"glTF", 2, size)
            ), f"Wrong GLB {p}"
            files[rel] = p
            pr["objects"][n] = {
                "path": rel,
                "git_lfs_pointer_blob_sha1": gitblob,
                "lfs_oid_sha256": oid,
                "bytes": size,
                "magic": "glTF",
                "version": 2,
                "media_url": MEDIA + rel,
            }
        p = folder / "manifest.json"
        raw = p.read_bytes()
        assert (
            hashlib.sha1(b"blob " + str(len(raw)).encode() + b"\0" + raw).hexdigest()
            == man
        )
        files[f"assets/{cid}/manifest.json"] = p
        pr["manifest"] = json.loads(raw)
    before = {k: sha(p) for k, p in files.items()}
    assert before["grasper_closed.glb"] == VIS and before["proxy_spec.json"] == SPEC
    tool = prepare_tool(args.visual, args.spec)
    stats = []
    poses = []
    profiles = []
    small = []
    searched = []
    for cid in CASE_INFO:
        m = load_case(args.assets / cid / "gallbladder.glb")
        liver = load_case(args.assets / cid / "liver.glb")
        G, L = solid(m), solid(liver)
        a, b, c, q, lo, hi, vals = frames(m)
        pr = prov[cid]
        pr.update(
            source_organ_intersection_mm3=inter(G, L),
            gallbladder_mesh=meshinfo(m),
            liver_mesh=meshinfo(liver),
            long_axis=a,
            plane_u=b,
            plane_v=c,
            case_mass_center_mm=q,
            axis_projection_from_mass_center_mm=[lo, hi],
            principal_moments_mm5=vals,
        )
        for i in range(1, 100):
            P = q + a * (lo + (hi - lo) * i / 100)
            sg, h, info = grid_info(m, a, b, c, P)
            r = dict(
                case_id=cid,
                s_percent=i,
                center_x_mm=info["center"][0],
                center_y_mm=info["center"][1],
                center_z_mm=info["center"][2],
            )
            r.update(
                {
                    k: info[k]
                    for k in [
                        "min_feret_mm",
                        "max_feret_mm",
                        "section_area_mm2",
                        "loops",
                    ]
                }
            )
            for prefix, key in [
                ("min_feret_normal", "min_feret_normal"),
                ("low_support_mm", "support_low"),
                ("high_support_mm", "support_high"),
            ]:
                for ax, val in zip("xyz", info[key]):
                    r[prefix + "_" + ax] = val
            scores = [geom_at(h, th, a, b, c, P)[-1] for th in ANGLES]
            r["best_2d_wedge_margin_mm"] = max(scores)
            r["sampled_yaws_fitting_entire_section"] = sum(x >= 0 for x in scores)
            r["fits_marker_width_only"] = info["min_feret_mm"] <= 2 * 22.4 * SI
            r["fits_widest_gold_width_only"] = info["min_feret_mm"] <= 2 * 22.765 * SI
            profiles.append(r)
            if i not in SEARCH_STATIONS:
                continue
            for kind in (
                ["full_section", "local_margin"]
                if i in LOCAL_STATIONS
                else ["full_section"]
            ):
                pid = f"{cid}-s{i:02d}-" + (
                    "whole" if kind == "full_section" else "margin"
                )
                cd = all_poses(G, h, sg, a, b, c, P, kind)
                p, ct, fail = select_pose(kind, pid, cd, G, L, tool)
                st = dict(
                    pose_id=pid,
                    case_id=cid,
                    s_percent=i,
                    kind=kind,
                    result=(
                        p["entry_status"]
                        if p
                        else (
                            "no_planar_candidate"
                            if not cd
                            else "no_finite_bracket_found_in_budget"
                        )
                    ),
                    **ct,
                )
                stats.append(st)
                searched.append(
                    dict(**st, first_or_least_overlapping_tested_candidate=fail)
                )
                if p is not None:
                    p.update(
                        case_id=cid,
                        s_percent=i,
                        section_center_case_xyz_mm=info["center"],
                        section_min_feret_mm=info["min_feret_mm"],
                    )
                    poses.append(p)
                    small.append(summarize(p, i))
                print(
                    pid,
                    st["result"],
                    ct["exact_jaw_tests"],
                    ct["path_tests"],
                    flush=True,
                )
    outcsv(out / "section_calipers.csv", profiles)
    outcsv(out / "pose_search.csv", stats)
    outcsv(out / "bracketed_poses.csv", small)
    after = {k: sha(p) for k, p in files.items()}
    assert before == after
    outjson(
        out / "case_fit.json",
        dict(
            schema_version=1,
            not_for_clinical_use=True,
            main_commit=PIN,
            source_paths_relative_to_repository_root=True,
            coordinate_convention="Native right-handed glTF. Input metres; all reported positions are case-frame millimetres (multiply by 0.001 to place in native metres). The pose transform maps fully opened hinge-relative tool mm to case mm: H + B @ v. No per-organ centering for placement.",
            provenance=prov,
            before_sha256=before,
            after_sha256=after,
            versions={
                k: im.version(k)
                for k in ("numpy", "scipy", "trimesh", "manifold3d", "shapely")
            },
            sweep_standoff_mm=D,
            full_open_stations_mm={
                k: 2 * z * SI
                for k, z in [
                    ("heel", 4.1),
                    ("mid_rail", 13.4),
                    ("distal_marker", 22.4),
                    ("gold_polygon_maximum", 22.765),
                ]
            },
            full_poses=poses,
            searches=searched,
        ),
    )


if __name__ == "__main__":
    main()
