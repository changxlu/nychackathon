#!/usr/bin/env python3
"""Read-only numerical cross-check of a generated regional package, no Unity or network."""

import sys

sys.dont_write_bytecode = True
from pathlib import Path
import argparse, csv, hashlib, json
import numpy as np
import trimesh as tm
import scipy.spatial
from build_regions import classify_axial, LABEL, NAMES, ROOT
import wedge


def csv_rows(p):
    with p.open() as f:
        return list(csv.DictReader(f))


def native(p):
    sc = tm.load_scene(p)
    T, k = sc.graph.get(sc.graph.nodes_geometry[0])
    m = sc.geometry[k].copy()
    m.apply_transform(T)
    m.merge_vertices(merge_norm=True, merge_tex=True)
    return m


def tetra_integrals(m):
    """Direct signed tetra integration about origin; independent of computed inertia tensor."""
    v = m.triangles
    vol = np.einsum("ij,ij->i", v[:, 0], np.cross(v[:, 1], v[:, 2])) / 6
    s = v.sum(axis=1)
    M = vol.sum()
    q = np.einsum("i,ij->j", vol, s) / (4 * M)
    C = (
        np.einsum("i,ij,ik->jk", vol, s, s) + np.einsum("i,inj,ink->jk", vol, v, v)
    ) / (20 * M) - np.outer(q, q)
    ev, V = np.linalg.eigh(C)
    a = V[:, -1] * np.sign(V[1, -1])
    return q, a


def dense(h, ang, yaws):
    h = h - h.mean(axis=0)
    z = h @ np.vstack([np.cos(yaws), np.sin(yaws)])
    y = h @ np.vstack([-np.sin(yaws), np.cos(yaws)])
    a = np.radians(ang)
    Z = wedge.R1 * np.cos(a) + z - z.max(axis=0)
    g = np.minimum(
        Z.min(axis=0) - wedge.R0 * np.cos(a),
        ((y + Z * np.tan(a)).min(axis=0) - (y - Z * np.tan(a)).max(axis=0)) * np.cos(a),
    )
    return g


def main():
    p = argparse.ArgumentParser(description=__doc__)
    p.add_argument("--assets", type=Path, required=True)
    p.add_argument("--visual", type=Path, required=True)
    p.add_argument(
        "--results",
        type=Path,
        required=True,
        help="root containing gallbladder_regions.json",
    )
    args = p.parse_args()
    d = args.results
    sub = d / "anatomy-regions"
    j = json.loads((d / "gallbladder_regions.json").read_text())
    rows = csv_rows(sub / "stations.csv")
    tab = csv_rows(sub / "segments.csv")
    log = json.loads((sub / "pose_openings.json").read_text())["cases"]
    assert (
        j["annotation_status"] == LABEL
        and len(j["cases"]) == 2
        and len(rows) == 198
        and len(tab) == 6
    )
    expected_inputs = j["source_inputs_sha256_before"]
    assert expected_inputs == j["source_inputs_sha256_after"]
    for name, sha in expected_inputs.items():
        path = (
            args.assets / Path(name).relative_to("assets")
            if name.startswith("assets/")
            else args.visual if name == "grasper_closed.glb" else ROOT / name
        )
        assert hashlib.sha256(path.read_bytes()).hexdigest() == sha
    legacy = json.loads((ROOT / "anatomy/case_fit.json").read_text())
    residual = []
    wslack = []
    curve = []
    trialcnt = 0
    truew = 0
    for cid, case in j["cases"].items():
        gb = native(args.assets / cid / "gallbladder.glb")
        li = native(args.assets / cid / "liver.glb")
        q, axis = tetra_integrals(gb)
        F = case["frame"]
        a = np.array(F["unit_axis"])
        O = np.array(F["origin_m"])
        L = F["length_m"]
        assert (
            np.linalg.norm(a - axis) < 1e-10
            and abs(np.linalg.norm(a) - 1) < 1e-12
            and np.linalg.norm(q - F["volume_centroid_m"]) < 1e-12
        )
        pro = (gb.vertices - O) @ a
        assert abs(pro.min()) < 1e-12 and abs(pro.max() - L) < 1e-12
        for i, t in enumerate([0, 1 / 3, 2 / 3, 1]):
            expected = [
                ("outside_axial_extent", "fundus", "fundus"),
                ("fundus", "body", "body"),
                ("body", "neck-side", "neck-side"),
                ("neck-side", "neck-side", "outside_axial_extent"),
            ][i]
            pl = F["planes"][i]
            n = np.array(pl["unit_normal"])
            pm = np.array(pl["point_m"])
            assert (
                abs(n @ pm - pl["dot_normal_point_m"]) < 1e-12
                and abs(pl["from_region_origin_m"] - L * t) < 1e-12
            )
            assert (
                tuple(classify_axial(case, pm + e * a) for e in (-1e-7, 0, 1e-7))
                == expected
            )
            assert (
                classify_axial(case, pm + a * 5e-13) == expected[1]
                and classify_axial(case, pm - a * 5e-13) == expected[1]
            )
        for k in ["low", "high"]:
            e = case["orientation_evidence"]["ends"][k]
            end = e["endpoint"]
            pt = np.array(end["gallbladder_surface_m"])
            cp, dist, _ = tm.proximity.closest_point(li, np.array([pt]))
            assert (
                abs(dist[0] * 1000 - abs(end["signed_distance_to_liver_mm"])) < 1e-6
                and np.linalg.norm(cp[0] - end["liver_closest_surface_m"]) < 1e-8
            )
            assert li.contains([pt])[0] == (end["signed_distance_to_liver_mm"] < 0)
            for n, g in e["end_neighborhoods_percent_inward"].items():
                assert (
                    g["n_equal_station_and_perimeter_samples"] == 96 * int(n)
                    and abs(
                        g["fraction_inside_liver"]
                        + g["fraction_outside_or_on_liver"]
                        - 1
                    )
                    < 1e-12
                    and 0 <= g["cap_volume_fraction_in_liver"] <= 1
                )
        seen = [r for r in rows if r["case_id"] == cid]
        assert [int(r["s_percent"]) for r in seen] == list(range(1, 100))
        u = np.asarray(F["station_basis_u"])
        v = np.asarray(F["station_basis_v"])
        yaws = np.radians(np.arange(0.0, 360.0, 0.25))
        ds = np.vstack([np.cos(yaws[:720]), np.sin(yaws[:720])])
        for r in seen:
            idx = int(r["s_percent"])
            base = O + a * (idx * L / 100)
            xyz = tm.intersections.mesh_plane(gb, a, base).reshape(-1, 3)
            xy = (xyz - base) @ np.column_stack((u, v)) * 1000
            h = xy[scipy.spatial.ConvexHull(xy).vertices]
            fer = float(r["min_feret_mm"])
            err = np.ptp(h @ ds, axis=0).min() - fer
            residual.append(err)
            assert -1e-6 <= err <= 0.06
            assert classify_axial(case, base) == r["region"]
            assert (
                abs(
                    2
                    * wedge.R1
                    * np.sin(
                        np.radians(float(r["equivalent_max_eligible_per_jaw_deg"]))
                    )
                    - fer
                )
                < 1e-8
            )
            old = (
                next(
                    x
                    for x in legacy["searches"]
                    if x["case_id"] == cid
                    and x["s_percent"] == idx
                    and x["kind"] == "full_section"
                )
                if idx in (1, 2, 3, 50, 99)
                else None
            )
            if r["ideal_status"] == "bracketed_ideal_min":
                lower, theta, yaw = map(
                    float,
                    [
                        r["ideal_lower_deg"],
                        r["ideal_witness_deg"],
                        r["ideal_witness_yaw_deg"],
                    ],
                )
                assert (
                    theta
                    >= lower
                    >= float(r["equivalent_max_eligible_per_jaw_deg"]) - 1e-8
                )
                g = dense(h, theta, np.radians([yaw]))[0]
                assert g >= -2e-7
                truew += 1
                curve.append(theta - lower)
            if old and old["planar_candidates"] > 0:
                assert (
                    r["ideal_status"] == "bracketed_ideal_min"
                    and float(r["ideal_lower_deg"]) <= 25
                )
            # Compare exact event solver with directly transformed vertices on a fine yaw grid.
            h = h - h.mean(axis=0)
            ed = np.roll(h, -1, axis=0) - h
            ns = np.arctan2(-ed[:, 0], ed[:, 1])
            theta = 25.0
            a25 = np.radians(theta)
            opt, yaw = wedge.fit(
                h, ns, a25, wedge.R0 * np.cos(a25), wedge.R1 * np.cos(a25)
            )
            maximum = dense(h, theta, yaws).max()
            wslack.append(opt - maximum)
            assert -1e-7 <= opt - maximum <= 0.1
            assert abs(opt - dense(h, theta, [yaw])[0]) < 1e-7
        for region in case["regions"]:
            ids = region["sampled_stations_percent"]
            g = [r for r in seen if r["region"] == region["id"]]
            assert len(g) == len(ids) == 33
            top = max(g, key=lambda x: float(x["min_feret_mm"]))
            ps = region["peak_width_requirement"]
            assert (
                ps["s_percent"] == int(top["s_percent"])
                and abs(float(top["min_feret_mm"]) - ps["maximum_sampled_min_feret_mm"])
                < 1e-10
            )
            tt = next(
                rr
                for rr in tab
                if rr["case_id"] == cid and rr["region"] == region["id"]
            )
            assert (
                float(tt["peak_min_feret_mm"]) == float(top["min_feret_mm"])
                and ps["peak_ideal_wedge_status"] == "impossible_any_angle_width_depth"
            )
            assert float(top["min_feret_mm"]) > wedge.R1 - wedge.R0
            for p in [x for x in log[cid] if x["s_percent"] in ids]:
                st = p["angle_results"]
                trialcnt += len(st)
                assert [x["angle_deg"] for x in st] == list(np.arange(0.0, 25.01, 0.25))
                good = [
                    x
                    for x in st
                    if x["status"].startswith(
                        ("jaw_gallbladder_clear", "jaws_both_clear", "all_five_clear")
                    )
                ]
                assert (
                    good
                    and p["necessary_target_lower_bound_deg"]
                    <= good[0]["angle_deg"] + 1e-7
                )
                for key, cats in [
                    ("minimum_tested_deg_clear_entry", ("all_five_clear_entry",)),
                    (
                        "minimum_tested_deg_static_all_parts_both_organs",
                        ("all_five_clear",),
                    ),
                    (
                        "minimum_tested_deg_jaws_clear_gallbladder",
                        ("jaw_gallbladder_clear", "jaws_both_clear", "all_five_clear"),
                    ),
                ]:
                    g0 = [x for x in st if x["status"].startswith(cats)]
                    deg = p[key]
                    assert deg == (g0[0]["angle_deg"] if g0 else None)
                    if g0:
                        for w in g0[0]["witnesses"]:
                            assert (
                                abs(
                                    w["left_gap_mm"]
                                    + w["chord_mm"]
                                    + w["right_gap_mm"]
                                    - 2 * w["local_z_mm"] * np.sin(np.radians(deg))
                                )
                                < 1e-7
                            )
                    if cats == ("all_five_clear_entry",) and g0:
                        assert len(g0[0]["entry_certificates"]) == 10 and all(
                            x["status"].startswith("continuous_clear")
                            for x in g0[0]["entry_certificates"].values()
                        )
    assert trialcnt == 1616
    print(
        f"PASS: {len(expected_inputs)} input hashes; 2 independent tetrahedral axes and 4 closest surface-point pairs; 198 independent native slices; 6 segment maxima; {trialcnt} opening trials."
    )
    print(
        f"0.25-degree yaw grid: max caliper excess {max(residual):.6f} mm; max optimised-wedge advantage {max(wslack):.6f} mm. {truew} ideal-angle witnesses verified; widest angle bracket {max(curve):.6f} deg."
    )


if __name__ == "__main__":
    main()
