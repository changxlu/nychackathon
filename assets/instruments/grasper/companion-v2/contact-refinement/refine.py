#!/usr/bin/env python3
"""Offline, read-only geometry study. No Unity or dynamics. Run with python -B."""

import sys

sys.dont_write_bytecode = True
import argparse, csv, hashlib, itertools, json, math, platform
from pathlib import Path
from collections import defaultdict
from importlib.metadata import version
import numpy as np
import shapely, manifold3d as mf
from scipy.spatial import ConvexHull
from shapely.geometry import MultiPoint, LineString, Point, Polygon, box
from shapely.ops import unary_union
from distance_kernels import W, D, R, Feature, cs, world, rect_local, full3, first, u_z

HERE = Path(__file__).resolve().parent
ROOT = HERE.parent
sys.path.insert(0, str(ROOT / "geometry"))
from mesh_io import Scene

PINS = {
    "proxy_reference.glb": "f0a0b3f3de877d22a7aa417237e643739b467171c2af7b3741c6a3a12602ce0d",
    "proxy_spec.json": "f7b817fd1e6a50afe4c1491ca745aa86903bd6cda23797a3f9ad4570fd984687",
    "grasper_contact_reference.json": "b3796907859d0dd52921fc3cf91206f06666372d0570c625d446e39e67888a14",
    "geometry/mesh_io.py": "d5e1edfcdbfb0ac5e82f33aadec63c242f6396544fcb53a1956fae791c1cf2b1",
    "slabs/slab_results.json": "894c7fbcb73958d56eb6106c3c6f860eb8e2475f779d45b86b2b3bccd2eb038a",
    "geometry/contact_offset_thresholds.csv": "ddca0bb5a78f830d2aa904e941dd83d3328de3ee7bd48fbf3bdff57a4e36c370",
}
HIST = {
    "desktop_grasper/grasper_closed.glb": "742323c70b0350ac61045e561854599f7ca0724a432688e70e6b00025bbc195e",
    "grasper_collision_ref/package/proxy_spec.json": PINS["proxy_spec.json"],
    "grasper_collision_ref/package/proxy_reference.glb": "ccad231e768c9da0b2e1dba2c6d625375395a2e9e831d692ade29e8f4dd8eb7e",
}


def hashes(history):
    paths = [(k, ROOT / k, v) for k, v in PINS.items()]
    if history:
        paths += [("external:" + k, history / k, v) for k, v in HIST.items()]
    ans = {k: hashlib.sha256(p.read_bytes()).hexdigest() for k, p, _ in paths}
    assert all(ans[k] == v for k, p, v in paths), "Frozen input hash mismatch"
    return ans


def cr(j):
    return json.dumps(j, separators=(",", ":"), allow_nan=False)


def csv_out(path, rows):
    with path.open("w", newline="", encoding="utf-8") as f:
        w = csv.DictWriter(f, fieldnames=list(rows[0]), lineterminator="\n")
        w.writeheader()
        w.writerows(rows)


def sheet_poly(v):
    return MultiPoint(v[:, :2]).convex_hull


def planar_cells(p, z):
    tt = shapely.constrained_delaunay_triangles(p)
    assert abs(sum(el.area for el in tt.geoms) - p.area) < 1e-10
    return [np.array([[x, y, z] for x, y in list(el.exterior.coords)[:-1]]) for el in tt.geoms]


def build(sc, spec):
    vv = {k: v * 1000 for k, (v, _) in sc.mesh.items() if "shaft" not in k}
    feat = []
    gold = {}
    mesh_gold = {}
    qa = {}
    for reg in spec["contact_regions"]:
        q = np.array(reg["polygon_xz_m"]) * 1000
        gold[reg["proxy_id"]] = (reg["id"], q)
    for n, v in sorted(vv.items()):
        side = "left" if "_left_" in n else "right"
        part = n.split("_", 2)[2]
        vh = u_z(v, side)
        # Required for the exact finite-width reduction & the monotonic proof.
        _, s = cs(25)
        c, _ = cs(25)
        assert (
            max(abs(v[:, 0])) < W
            and min(vh[:, 1]) >= 0
            and max(v[:, 2]) < min(math.sqrt(R**2 - (t / 2) ** 2) + D for t in [1, 2, 3, 4])
        )
        assert min(vh[:, 2] * c - vh[:, 1] * s) > 0
        h = ConvexHull(v)
        assert len(h.vertices) == len(v)
        triangles = v[h.simplices]
        feat.append(Feature(n, "entire_convex_body", "body", triangles))
        if part == "neck":
            continue  # all neck surfaces are incidental, and this body never reaches a slab
        tagged = defaultdict(list)
        ends = defaultdict(list)
        for tri, eq in zip(triangles, h.equations):
            u = abs(tri[:, 1])
            z = tri[:, 2]
            if np.ptp(z) < 1e-9:
                ends["proximal" if abs(z[0] - v[:, 2].min()) < 1e-8 else "distal"].append(tri)
                continue
            if max(u) < 1e-8:
                group = "physical_flat_cap"
            elif min(u) > 1.21:
                group = "dorsal_back"
            elif max(u) < 0.221:
                group = "front_bevel"
            elif min(u) > 1.009:
                group = "rear_bevel"
            elif min(u) > 0.219 and max(u) < 1.011:
                group = "sidewall"
            else:
                raise ValueError((n, u))
            if part.startswith("rail") and group in ["front_bevel", "rear_bevel", "sidewall"]:
                group += "_window" if eq[0] * tri[:, 0].mean() < 0 else "_outer"
            tagged[group].append(tri)
        mesh_gold[n] = tagged["physical_flat_cap"]
        for end, ts in ends.items():
            # Distal rail ends coincide with the nose. Proximal rail ends coincide
            # with heel. Nose/heel terminal faces span a genuine window between
            # the rail ends: split exposed central face from buried coincidences.
            if (part, end) in [("nose", "proximal"), ("heel", "distal")]:
                vcap = np.concatenate(ts)
                z = float(vcap[0, 2])
                face = sheet_poly(vcap)
                covers = []
                for rail in ["xneg", "xpos"]:
                    rv = vv[f"px_{side}_rail_{rail}"]
                    sect = sheet_poly(rv[abs(rv[:, 2] - z) < 1e-8])
                    covers.append(sect)
                    assert sect.difference(face).area < 1e-10
                    tagged[end + "_seam_rail_" + rail] = planar_cells(sect.intersection(face), z)
                tagged[end + "_window_face"] = planar_cells(face.difference(unary_union(covers)), z)
            elif part.startswith("rail"):
                tagged[end + "_seam_" + ("nose" if end == "distal" else "heel")] = ts
            else:
                tagged[end + "_end"] = ts
        if part == "nose":
            tip = v[abs(v[:, 2] - v[:, 2].max()) < 1e-8]
            assert len(tip) == 2
            tagged["distal_crest"] = [tip]
        for group, polys in sorted(tagged.items()):
            feat.append(
                Feature(
                    n,
                    group,
                    "physical_cap" if group == "physical_flat_cap" else "incidental_feature",
                    polys,
                )
            )
        patch, q = gold[n]
        p3 = np.column_stack([q[:, 0], np.zeros(len(q)), q[:, 1]])
        feat.append(Feature(n, patch, "finite_gold_label", [p3]))
        feat.append(
            Feature(
                n, "gold_perimeter", "gold_boundary", [p3[[i, (i + 1) % len(q)]] for i in range(len(q))]
            )
        )
        actual = unary_union([Polygon(p[:, [0, 2]]) for p in mesh_gold[n]])
        qa[n] = float(actual.hausdorff_distance(Polygon(q)))
    assert len(vv) == 10 and len(gold) == 8 and max(qa.values()) < 3e-6
    return vv, feat, gold, mesh_gold, qa


def opposing(vv, threshold_rows):
    m = {n: mf.Manifold.hull_points(v) for n, v in vv.items()}
    left = sorted(n for n in vv if "_left_" in n)
    right = sorted(set(vv) - set(left))
    pairs = list(itertools.product(left, right))
    assert len(pairs) == 25
    cache = {}

    def allg(a):
        if a not in cache:
            p = {n: b.rotate([a if n in left else -a, 0, 0]) for n, b in m.items()}
            cache[a] = sorted((p[l].min_gap(p[r], 80), l, r) for l, r in pairs)
        return cache[a]

    rows = []
    reports = []
    max_err = 0.0
    for off, limits in [(0.30, (6.0, 6.25)), (0.50, (18.0, 19.0))]:
        delta = 2 * off
        bracket = first(lambda a: allg(a)[0][0], *limits, delta)
        a = sum(bracket[:2]) / 2
        rnd = math.floor(a * 100) / 100
        ev = []
        for lbl, x in [
            ("coarse_lower", limits[0]),
            ("coarse_upper", limits[1]),
            ("below_by_0.01_deg", a - 0.01),
            ("lower_hundredth", rnd),
            ("bisection_lower", bracket[0]),
            ("root_midpoint", a),
            ("bisection_upper", bracket[1]),
            ("upper_hundredth", rnd + 0.01),
            ("above_by_0.01_deg", a + 0.01),
        ]:
            dist = allg(x)
            marker = 2 * R * cs(x)[1]
            best, l, r = dist[0]
            ids = []
            for rank, (val, ll, rr) in enumerate(dist, 1):
                vals = full3(world(vv[ll], x, "left"), world(vv[rr], x, "right"), True)
                independent, wa, wb = vals
                max_err = max(max_err, abs(independent - val))
                assert abs(independent - val) < 2e-8, (ll, rr, x, val, independent)
                row = dict(
                    each_offset_mm=off,
                    pair_threshold_mm=delta,
                    evaluation=lbl,
                    per_jaw_deg=x,
                    distal_marker_pair_gap_mm=marker,
                    rank=rank,
                    left_body=ll,
                    right_body=rr,
                    physical_distance_mm=val,
                    signed_margin_mm=val - delta,
                    independent_3d_distance_mm=independent,
                    left_witness_hinge_xyz_mm=cr(wa.tolist()),
                    right_witness_hinge_xyz_mm=cr(wb.tolist()),
                )
                rows.append(row)
                if rank == 1:
                    ids = [wa.tolist(), wb.tolist()]
            ev.append(
                dict(
                    label=lbl,
                    angle_deg=x,
                    distal_gap_mm=marker,
                    min_gap_mm=best,
                    signed_margin_mm=best - delta,
                    nearest=[l, r],
                    next_gap_mm=dist[1][0],
                    nearest_witness_xyz_mm=ids,
                )
            )
        assert ev[3]["signed_margin_mm"] < 0 < ev[7]["signed_margin_mm"]
        reports.append(
            dict(
                each_offset_mm=off,
                pair_threshold_mm=delta,
                per_jaw_root_deg=a,
                initial_bracket_deg=limits,
                final_bracket_deg_and_signed_mm=bracket,
                evaluations=ev,
            )
        )
    old = float(
        next(
            r["tangent_per_jaw_deg"]
            for r in threshold_rows
            if r["station_or_pair"] == "whole_opposing_jaw_sets"
        )
    )
    assert abs(old - reports[0]["per_jaw_root_deg"]) < 3e-7
    return (
        rows,
        reports,
        {
            "independent_all_pairs_max_error_mm": max_err,
            "previous_v2_0p30_root_deg": old,
            "evaluated_distances_cross_checked_in_3d": len(rows),
        },
    )


def gold_witness_type(w, p):
    q = Point(w["local"][0], w["local"][2])
    if p.contains(q) and p.boundary.distance(q) > 3e-8:
        # For these rotated fixtures the nearest axial station is unique. X is
        # free across the full chord, with endpoints on the nominal gold rim.
        spans = w["x_spans"]
        assert len(spans) == 1
        for x in spans[0]:
            assert p.boundary.distance(Point(x, w["local"][2])) < 3e-8
        return "strict_interior_and_perimeter"
    return "perimeter_only"


def labels(stopped, root):
    if root is None:
        return "never"
    if abs(stopped - root) < TIED:
        return "with_first_gold"
    return "before_first_gold" if stopped > root else "after_first_gold"


TIED = 2e-5  # degrees or mm of alternate translation, merges metadata vs float32 edges (<3e-6 mm); never enlarges threshold


def physical_seat(vv, gold, mesh_gold, t, z0, stop):
    line = LineString([[-W, R], [W, R]])
    spans = {}
    maxerr = 0.0
    minu = min(float(np.min(u_z(p, "left" if "_left_" in n else "right")[:, 1])) for n, p in vv.items())
    assert minu == 0
    for n, (patch, q) in sorted(gold.items()):
        xz = Polygon(q).intersection(line)
        actual = unary_union([Polygon(v[:, [0, 2]]) for v in mesh_gold[n]]).intersection(line)
        maxerr = max(maxerr, abs(xz.length - actual.length))
        ends = None if xz.is_empty else [xz.bounds[0], xz.bounds[2]]
        assert (xz.length > 0) == n.endswith("nose")
        spans[patch] = {
            "line_x_mm": ends,
            "length_mm": xz.length,
            "glb_length_mm": actual.length,
            "rigid_area_mm2": 0.0,
        }
    assert maxerr < 3e-6
    solid_box = mf.Manifold.cube([2 * W, t, D]).translate([-W, -t / 2, z0])
    volumes = {}
    for n, v in vv.items():
        h = mf.Manifold.hull_points(v).rotate([stop if "_left_" in n else -stop, 0, 0])
        volumes[n] = abs((h ^ solid_box).volume())
    assert max(volumes.values()) < 1e-10
    return dict(
        positive_volume_intersection_mm3_by_body=volumes,
        thickness_mm=t,
        per_jaw_stop_deg=stop,
        distal_marker_gap_mm=2 * R * cs(stop)[1],
        slab_world_bounds_hinge_mm=[[-W, W], [-t / 2, t / 2], [z0, z0 + D]],
        min_jaw_material_side_local_u_mm=minu,
        box_max_rotated_u_at_stop_mm=t / 2 * cs(stop)[0] - z0 * cs(stop)[1],
        physical_contact_by_patch=spans,
        metadata_vs_glb_max_line_error_mm=maxerr,
    )


def feature_name(F):
    return F.body + "/" + F.name


def study(vv, features, gold, mesh_gold, cap, baseline):
    rows = []
    patches = []
    ins = []
    scenarios = []
    seats = []
    c3 = []
    full_count = 0
    ztip = max(p[2] for p in cap["sphere_centers_m"]) * 1000 + cap["radius_m"] * 1000 - 330
    assert abs(ztip + 4.55) < 1e-11
    for t in [1, 2, 3, 4]:
        stop = math.degrees(math.asin(t / (2 * R)))
        z0 = R * cs(stop)[0]
        seat = physical_seat(vv, gold, mesh_gold, t, z0, stop)
        seats.append(seat)
        if t in (2, 4):
            prior = next(p for p in baseline["poses"] if p["t_mm"] == t)
            assert abs(stop - prior["left_deg"]) < 1e-11 and abs(z0 - prior["Z0_mm_from_hinge"]) < 1e-12
            for p in prior["patches"]:
                assert (
                    abs(
                        seat["physical_contact_by_patch"][p["patch_id"]]["length_mm"]
                        - p["touch_line_length_mm"]
                    )
                    < 1e-8
                )
        for off in [0.30, 0.50]:
            threshold = 2 * off
            roots = {}
            inserts = {}
            data = []
            for F in features:
                name = feature_name(F)
                a = first(lambda q: F.d(rect_local(q, t, z0)), stop, 25.0, threshold)
                i = first(lambda q: F.d(rect_local(stop, t, z0, q)), 0.0, 6.0, threshold)
                roots[name] = None if a is None else sum(a[:2]) / 2
                inserts[name] = None if i is None else sum(i[:2]) / 2
                data.append((F, name, a, i))
            gold0 = max(
                roots[feature_name(f)]
                for f in features
                if f.role == "finite_gold_label" and roots[feature_name(f)] is not None
            )
            insgold = max(
                inserts[feature_name(f)]
                for f in features
                if f.role == "finite_gold_label" and inserts[feature_name(f)] is not None
            )
            ig = max(v for v in inserts.values() if v is not None)
            first_all = max(v for v in roots.values() if v is not None)
            assert abs(first_all - gold0) < TIED
            # Independent plane-foot formula: rotated leading corner is
            # (u,z)=(-r*sin(delta-theta),r*cos(delta-theta)) in jaw coordinates.
            analytic = stop + math.degrees(math.asin(threshold / R))
            assert abs(analytic - gold0) < 1e-8
            atstop = []
            atstop_strict = []
            early = []
            inc_first = []
            ins_win = []
            for F, name, a, i in data:
                sw = F.witness(stop, t, z0)
                d = sw["distance"]
                fr = roots[name]
                ir = inserts[name]
                fw = F.witness(fr, t, z0) if a else None
                dc = F.independent(stop, t, z0, 0)
                c3.append(abs(d - dc))
                full_count += 1
                if a:
                    dc = F.independent(fr, t, z0, 0)
                    c3.append(abs(threshold - dc))
                    full_count += 1
                assert max(c3) < 2e-7, (name, stop, off, max(c3))
                rel = "never" if fr is None else labels(fr, gold0)
                if rel == "with_first_gold":
                    early.append(name)
                if F.role == "incidental_feature":
                    if rel == "with_first_gold":
                        inc_first.append(name)
                typ = None
                ft = None
                if F.role == "finite_gold_label":
                    patch, q = gold[F.body]
                    poly = Polygon(q)
                    typ = gold_witness_type(sw, poly)
                    ft = gold_witness_type(fw, poly) if fw else None
                    # Exact restriction of rounded finite-box sublevel set on
                    # the cap plane at the matching stop (not an infinite plane).
                    assert (
                        q[:, 1].max() < R + D / cs(stop)[0]
                    )  # far face inactive for every frozen gold point
                    lo = max(float(q[:, 1].min()), R - threshold / cs(stop)[0])
                    hi = min(float(q[:, 1].max()), R + threshold / cs(stop)[1])
                    active = lo <= hi
                    band = poly.intersection(box(-W, lo, W, hi)) if active else Polygon()
                    assert (d <= threshold) == active and (band.area > 0) == active
                    if active:
                        atstop.append(patch)
                        atstop_strict += [patch] if typ == "strict_interior_and_perimeter" else []
                    p = seat["physical_contact_by_patch"][patch]
                    patches.append(
                        dict(
                            thickness_mm=t,
                            each_offset_mm=off,
                            pair_threshold_mm=threshold,
                            patch_id=patch,
                            stop_per_jaw_deg=stop,
                            min_closed_patch_to_box_mm=d,
                            at_stop_within_threshold=active,
                            stop_closest_locus=typ,
                            strict_interior_points_within_offset=bool(band.area > 0),
                            band_local_z_lo_mm=lo if active else None,
                            band_local_z_hi_mm=hi if active else None,
                            within_threshold_area_on_gold_mm2=band.area,
                            rigid_line_length_mm=p["length_mm"],
                            rigid_contact_area_mm2=p["rigid_area_mm2"],
                            first_closed_patch_angle_deg=fr,
                            first_closest_locus=ft,
                            strict_at_threshold_equality=(
                                (ft == "strict_interior_and_perimeter") if fw else None
                            ),
                            strict_interior_and_normal_aligned_at_first=(
                                (
                                    ft == "strict_interior_and_perimeter"
                                    and fw["gold_normal_dot"] >= 1.0 - 1e-8
                                )
                                if fw
                                else None
                            ),
                            first_nearest_separation_normal_dot_gold=(
                                fw["gold_normal_dot"] if fw else None
                            ),
                        )
                    )
                rows.append(
                    dict(
                        thickness_mm=t,
                        each_offset_mm=off,
                        pair_threshold_mm=threshold,
                        body=F.body,
                        feature=F.name,
                        role=F.role,
                        minimum_at_25deg_mm=F.d(rect_local(25, t, z0)),
                        minimum_at_stop_mm=d,
                        within_at_stop=d <= threshold,
                        closure_relation_to_first_gold=rel,
                        first_per_jaw_deg=fr,
                        inside_angle_deg=a[0] if a else None,
                        outside_angle_deg=a[1] if a else None,
                        inside_signed_margin_mm=a[2] if a else None,
                        outside_signed_margin_mm=a[3] if a else None,
                        first_jaw_local_xyz_mm=cr(fw["local"]) if a else None,
                        first_jaw_world_xyz_mm=cr(fw["jaw"]) if a else None,
                        first_slab_world_xyz_mm=cr(fw["slab"]) if a else None,
                        first_x_spans_at_witness_mm=cr(fw["x_spans"]) if a else None,
                        first_dot_into_gap=fw["gold_normal_dot"] if a else None,
                        stop_jaw_local_xyz_mm=cr(sw["local"]),
                        stop_jaw_world_xyz_mm=cr(sw["jaw"]),
                        stop_slab_world_xyz_mm=cr(sw["slab"]),
                        stop_x_spans_at_witness_mm=cr(sw["x_spans"]),
                        stop_dot_into_gap=sw["gold_normal_dot"],
                        insertion_first_translation_mm=ir,
                        insertion_relation_to_first_gold="never" if ir is None else labels(ir, insgold),
                    )
                )
                if i and (
                    abs(ig - ir) < TIED or (F.role == "finite_gold_label" and abs(ir - insgold) < TIED)
                ):
                    iw = F.witness(stop, t, z0, ir)
                    c3.append(abs(F.independent(stop, t, z0, ir) - threshold))
                    full_count += 1
                    ins.append(
                        dict(
                            thickness_mm=t,
                            each_offset_mm=off,
                            pair_threshold_mm=threshold,
                            body=F.body,
                            feature=F.name,
                            role=F.role,
                            first_translation_mm=ir,
                            relation_to_global_first="first" if abs(ig - ir) < TIED else "later_gold",
                            inside_translation_mm=i[0],
                            outside_translation_mm=i[1],
                            inside_signed_margin_mm=i[2],
                            outside_signed_margin_mm=i[3],
                            jaw_local_xyz_mm=cr(iw["local"]),
                            jaw_world_xyz_mm=cr(iw["jaw"]),
                            slab_world_xyz_mm=cr(iw["slab"]),
                            nearest_gold_locus=(
                                gold_witness_type(iw, Polygon(gold[F.body][1]))
                                if F.role == "finite_gold_label"
                                else None
                            ),
                            normal_dot_into_gap=iw["gold_normal_dot"],
                        )
                    )
                    if abs(ig - ir) < TIED:
                        ins_win.append(name)
            # Shaft is fixed, native (not its tessellation); centerline and box
            # overlap in X,Y so the exact min is axial pole to leading plane.
            ref = rows[-1]
            shaft = {k: None for k in ref}
            shaft.update(
                thickness_mm=t,
                each_offset_mm=off,
                pair_threshold_mm=threshold,
                body="px_shaft_distal",
                feature="analytic_capsule",
                role="body",
                minimum_at_25deg_mm=z0 - ztip,
                minimum_at_stop_mm=z0 - ztip,
                within_at_stop=False,
                closure_relation_to_first_gold="never",
                stop_jaw_world_xyz_mm=cr([0.0, 0.0, ztip]),
                stop_slab_world_xyz_mm=cr([0.0, 0.0, z0]),
                insertion_relation_to_first_gold="never",
            )
            assert z0 - ztip > threshold
            rows.append(shaft)
            scenarios.append(
                dict(
                    thickness_mm=t,
                    each_participating_collider_offset_mm=off,
                    summed_pair_threshold_mm=threshold,
                    per_jaw_stop_deg=stop,
                    first_closure_deg=first_all,
                    analytic_gold_crossing_deg=analytic,
                    first_closure_feature_ids=sorted(early),
                    same_time_incidental_closed_features=sorted(inc_first),
                    closed_patch_ids_within_at_stop=sorted(atstop),
                    patch_ids_with_strict_interior_within_at_stop=sorted(atstop),
                    patch_ids_with_strict_interior_among_actual_closest_at_stop=sorted(atstop_strict),
                    rigid_touch_patch_ids=sorted(
                        k for k, v in seat["physical_contact_by_patch"].items() if v["length_mm"]
                    ),
                    fixed_stop_insertion_first_translation_mm=ig,
                    insertion_first_gold_closed_set_translation_mm=insgold,
                    insertion_first_feature_ids=sorted(ins_win),
                    shaft_min_mm=z0 - ztip,
                )
            )
    return (
        rows,
        patches,
        ins,
        scenarios,
        seats,
        {
            "independent_full3_slab_checks": full_count,
            "max_independent_slab_distance_residual_mm": max(c3),
        },
    )


def main():
    ap = argparse.ArgumentParser(description=__doc__)
    ap.add_argument(
        "--out",
        type=Path,
        required=True,
        help="New/empty result directory or this script directory (outputs only).",
    )
    ap.add_argument(
        "--history-root",
        type=Path,
        help="Optional original workspace with desktop_grasper and grasper_collision_ref; read-only additional SHA checks.",
    )
    args = ap.parse_args()
    pre = hashes(args.history_root)
    sc = Scene((ROOT / "proxy_reference.glb").read_bytes())
    spec = json.loads((ROOT / "proxy_spec.json").read_text())
    manifest = json.loads((ROOT / "grasper_contact_reference.json").read_text())
    assert manifest["station_definitions"]["distal"]["jaw_local_point_m"] == [0, 0, R / 1000] and spec[
        "pose"
    ]["hinge_in_root_m"] == [0, 0, 0.33]
    for node in sc.mesh:
        assert np.array_equal(sc.mat[node], np.eye(4))
    for side in ["left", "right"]:
        assert np.array_equal(sc.mat["attach_grasper_jaw_" + side][:3, 3], [0, 0, 0.33])
    historical_check = None
    if args.history_root:
        visual = Scene((args.history_root / "desktop_grasper/grasper_closed.glb").read_bytes())
        v1 = Scene(
            (args.history_root / "grasper_collision_ref/package/proxy_reference.glb").read_bytes()
        )
        for side in ["left", "right"]:
            assert visual.parent[side + "_contact_ref"] == "grasper_jaw_" + side
            assert np.array_equal(visual.mat[side + "_contact_ref"][:3, 3], [0, 0, R / 1000])
        jaw_names = sorted(n for n in sc.mesh if "shaft" not in n)
        for n in jaw_names:
            for k in ["POSITION", "NORMAL", "indices"]:
                assert sc.raw[n][k].tobytes() == v1.raw[n][k].tobytes()
        historical_check = {
            "accepted_visual_marker_parents_and_positions_verified": True,
            "v1_v2_jaw_POSITION_NORMAL_indices_byte_identical": len(jaw_names),
        }
    vv, ff, gold, mg, qa = build(sc, spec)
    base = json.loads((ROOT / "slabs/slab_results.json").read_text())
    with (ROOT / "geometry/contact_offset_thresholds.csv").open() as f:
        pairs, roots, opqa = opposing(vv, list(csv.DictReader(f)))
    fs, ps, ins, scenarios, seats, sqa = study(vv, ff, gold, mg, spec["proxies"][0], base)
    out = args.out.resolve()
    out.mkdir(exist_ok=True, parents=True)
    assert out == HERE or not any(
        out.iterdir()
    ), "Choose an empty directory to avoid overwriting unrelated inputs."
    for fname, data in [
        ("opposing_pairs.csv", pairs),
        ("slab_features.csv", fs),
        ("patch_stops.csv", ps),
        ("insertion_first.csv", ins),
    ]:
        csv_out(out / fname, data)
    post = hashes(args.history_root)
    assert post == pre
    result = {
        "schema": "grasper_companion_v2/contact_refinement/1",
        "owner": "B-William",
        "model": "Offline distance candidates for frozen individual proxy hulls and native shaft. Opposite-jaw same-tool solver contacts disabled; tissue pairs remain enabled. No runtime events or forces measured.",
        "recommended_each_offset_mm": 0.30,
        "coordinate_system": "millimetres, degrees per jaw; hinge-relative RH glTF, +Z distal, +X hinge; world jaw rotations left +theta/right -theta. Gold positions are jaw-local. Slab fixed for closure.",
        "pair_model": "sum of equal per-collider offsets, with no physical dilation; signed margin = physical Euclidean distance minus sum",
        "rank_tie_reporting_tolerance_deg_or_insertion_mm": TIED,
        "opposing_roots": roots,
        "seating": seats,
        "slab_scenarios": scenarios,
        "verification": {
            **opqa,
            **sqa,
            "historical_input_check": historical_check,
            "max_cap_GLB_vs_metadata_perimeter_hausdorff_mm": max(qa.values()),
            "row_counts": {
                "opposing_pairs": len(pairs),
                "slab_features": len(fs),
                "patch_stops": len(ps),
                "insertion_first": len(ins),
            },
            "software": {
                "python": platform.python_version(),
                **{k: version(k) for k in ["numpy", "scipy", "shapely", "manifold3d"]},
            },
            "frozen_SHA256_before": pre,
            "frozen_SHA256_after": post,
            "read_only_hashes_identical": pre == post,
        },
    }
    (out / "results.json").write_text(json.dumps(result, allow_nan=False, indent=2) + "\n")
    print(json.dumps(result["verification"], indent=2))
    for a in scenarios:
        print(
            a["thickness_mm"],
            a["each_participating_collider_offset_mm"],
            a["first_closure_deg"],
            a["fixed_stop_insertion_first_translation_mm"],
            a["insertion_first_gold_closed_set_translation_mm"],
        )


if __name__ == "__main__":
    main()
