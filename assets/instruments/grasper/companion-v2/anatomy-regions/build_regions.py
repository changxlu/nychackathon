#!/usr/bin/env python3
"""Generate the native case classifier, per-station limits and retained-pose opening sweep.

Read immutable case_001/{liver.glb,gallbladder.glb,manifest.json} and case_002 analogues,
the accepted grasper visual, and sibling anatomy results. Write ONLY to a separate empty folder.
"""

import sys

sys.dont_write_bytecode = True
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(ROOT / "anatomy"))
import argparse, csv, hashlib, importlib.metadata as im, json, struct
import numpy as np
import trimesh as tm
import assess_cases as A
import registered_evidence as ev
import pose_angles
import wedge

LABEL = "geometric estimate, not anatomically verified"
NAMES = ["fundus", "body", "neck-side"]
BOUNDS = [0.0, 1 / 3, 2 / 3, 1.0]
SNAP = 1e-12  # m, roundoff policy, not an anatomical tolerance
HERE = Path(__file__).resolve().parent
STUDY = "https://pmc.ncbi.nlm.nih.gov/articles/PMC11229944/"
PINNED_ANALYSIS = {
    "anatomy/assess_cases.py": "1512d1a6021a0696e378a712e8f48e48dcf180f7b3d7e0f494b6294f38957d30",
    "anatomy/case_fit.json": "255abe356462e8b938f250f7213e475b9d35a31edc700e8b2d527c0c4d5f280b",
    "anatomy/section_calipers.csv": "c130e7d9f77b49f7c8bb040086cb5e0311ba44ebd56c93b42aa3063ec9faf234",
    "anatomy/pose_search.csv": "b2562a1fb8496d379b2465d456c7823683c225e619c76c23d15a9a281dc0c365",
    "proxy_spec.json": A.SPEC,
}


def classify_axial(case, p_native_m):
    """For known gallbladder points only. No organ-membership test implied."""
    f = case["frame"]
    t = float(np.dot(np.asarray(p_native_m) - f["origin_m"], f["unit_axis"]))
    length = f["length_m"]
    cuts = [p["from_region_origin_m"] for p in f["planes"]]
    for cut in cuts:
        if abs(t - cut) <= SNAP:
            t = cut
            break
    if t < 0 or t > length:
        return "outside_axial_extent"
    return NAMES[0] if t < cuts[1] else (NAMES[1] if t < cuts[2] else NAMES[2])


def cf(i):
    return NAMES[0] if i * 3 < 100 else (NAMES[1] if i * 3 < 200 else NAMES[2])


def cast(x):
    return x.tolist() if isinstance(x, np.ndarray) else x.item()


def write_json(p, o):
    p.write_text(
        json.dumps(o, indent=2, default=cast, allow_nan=False) + "\n", encoding="utf-8"
    )


def write_csv(p, rows):
    with p.open("w", newline="", encoding="utf-8") as f:
        w = csv.DictWriter(f, fieldnames=list(rows[0]), lineterminator="\n")
        w.writeheader()
        w.writerows(rows)


def replay_summary(openings):
    out = {}
    for scope in ("full_section", "local_margin"):
        subset = [p for p in openings if p["scope"] == scope]
        dd = {}
        for stage, field in [
            ("jaws_vs_gallbladder", "minimum_tested_deg_jaws_clear_gallbladder"),
            (
                "all_parts_both_organs_static",
                "minimum_tested_deg_static_all_parts_both_organs",
            ),
            ("all_parts_both_organs_entry", "minimum_tested_deg_clear_entry"),
        ]:
            vals = [(p[field], p["s_percent"]) for p in subset if p[field] is not None]
            mini = min(vals)[0] if vals else None
            dd[stage] = {
                "min_demonstrated_per_jaw_deg": mini,
                "stations_at_this_minimum": [s for x, s in vals if x == mini],
                "successful_station_minima_deg": {str(s): v for v, s in vals},
            }
        out[scope] = dd
    return out


def compact(poses, scope):
    group = {}
    for p in poses:
        if p["kind"] == scope:
            group.setdefault(p["result"], []).append(p["s_percent"])
    return group


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--assets", type=Path, required=True)
    parser.add_argument("--visual", type=Path, required=True)
    parser.add_argument(
        "--out",
        type=Path,
        required=True,
        help="separate empty output root; not the v2 package",
    )
    args = parser.parse_args()
    out = args.out.resolve()
    assert (
        not out.is_relative_to(ROOT)
        and not out.is_relative_to(args.assets.resolve())
        and (not out.exists() or not any(out.iterdir()))
    ), "Use a fresh empty out directory outside the source and case roots."
    filemap = dict((s, ROOT / s) for s in PINNED_ANALYSIS)
    filemap["grasper_closed.glb"] = args.visual
    for cid in A.CASE_INFO:
        for name in ("gallbladder.glb", "liver.glb", "manifest.json"):
            filemap["assets/" + cid + "/" + name] = args.assets / cid / name
    before = {name: A.sha(p) for name, p in filemap.items()}
    assert (
        all(before[n] == h for n, h in PINNED_ANALYSIS.items())
        and before["grasper_closed.glb"] == A.VIS
    )
    prior = json.loads(filemap["anatomy/case_fit.json"].read_text())
    assert (
        all(before[k] == v for k, v in prior["before_sha256"].items())
        and prior["before_sha256"] == prior["after_sha256"]
    )
    assert prior["main_commit"] == A.PIN
    with filemap["anatomy/section_calipers.csv"].open() as f:
        legacycal = {(x["case_id"], int(x["s_percent"])): x for x in csv.DictReader(f)}
    assert len(legacycal) == 198
    objs = {}
    station_rows = []
    log = {}
    table = []
    closed, samples = pose_angles.prepare(A, args.visual, ROOT / "proxy_spec.json")
    with filemap["anatomy/pose_search.csv"].open() as f:
        logcsv = list(csv.DictReader(f))
        assert len(logcsv) == len(prior["searches"]) == 46
    for r0, r1 in zip(logcsv, prior["searches"]):
        assert all(str(r1[k]) == v for k, v in r0.items())
    for cid, (subject, gb, liver, man) in A.CASE_INFO.items():
        src = prior["provenance"][cid]
        mpath = filemap[f"assets/{cid}/manifest.json"]
        raw = mpath.read_bytes()
        assert (
            hashlib.sha1(b"blob " + str(len(raw)).encode() + b"\0" + raw).hexdigest()
            == man
        )
        for organ, meta in [("gallbladder", gb), ("liver", liver)]:
            p = filemap[f"assets/{cid}/{organ}.glb"]
            h = p.read_bytes()
            assert (
                struct.unpack_from("<4sII", h) == (b"glTF", 2, meta[2])
                and len(h) == meta[2]
                and before[f"assets/{cid}/{organ}.glb"] == meta[1]
            )
        m = A.load_case(filemap[f"assets/{cid}/gallbladder.glb"])
        li = A.load_case(filemap[f"assets/{cid}/liver.glb"])
        assert (
            m.body_count == src["gallbladder_mesh"]["components"] == 1
            and li.body_count == src["liver_mesh"]["components"]
        )
        G, L = A.solid(m), A.solid(li)
        D = ev.signed_distance(li)
        a, b, c, q, lo, hi, vals = A.frames(m)
        assert np.linalg.norm(a - src["long_axis"]) < 1e-10
        assert np.all(np.diff(vals) > 0)
        origin = (q + a * lo) / 1000
        length = (hi - lo) / 1000
        planes = [
            dict(
                fraction=t,
                from_region_origin_m=t * length,
                point_m=origin + a * (t * length),
                unit_normal=a,
                dot_normal_point_m=float(a @ (origin + a * (t * length))),
            )
            for t in BOUNDS
        ]
        frame = dict(
            shared_case_origin_m=[0.0, 0.0, 0.0],
            origin_m=origin,
            origin_definition="Principal line through volume centroid, intersected with the minimum-projection supporting plane; need not lie on the surface.",
            unit_axis=a,
            axis_direction="lower native +Y projection end toward higher; operational fundus-side to neck-side",
            length_m=length,
            volume_centroid_m=q / 1000,
            principal_moments_unit_density_mm5=vals,
            principal_axis_selection="unit eigenvector of minimum eigenvalue of uniform solid moment of inertia; flip such that dot(axis, native +Y)>0",
            station_basis_u=b,
            station_basis_v=c,
            planes=planes,
        )
        case = dict(
            case_id=cid,
            subject=subject,
            annotation_status=LABEL,
            gallbladder_connected_components=m.body_count,
            liver_connected_components_all_preserved=li.body_count,
            sources={
                "gallbladder": src["objects"]["gallbladder"]["media_url"],
                "liver": src["objects"]["liver"]["media_url"],
                "manifest": src["manifest_url"],
            },
            frame=frame,
        )
        secs = {}
        ss = {}
        dd = {}
        native_overlap = A.inter(G, L)
        assert abs(native_overlap - src["source_organ_intersection_mm3"]) < 1e-6
        for i in range(1, 100):
            P = q + a * (lo + (hi - lo) * i / 100)
            e, h, info = A.grid_info(m, a, b, c, P)
            secs[i] = e
            ss[i] = info
            w = float(info["min_feret_mm"])
            old = legacycal[cid, i]
            assert (
                int(info["loops"]) == 1
                and abs(w - float(old["min_feret_mm"])) < 1e-7
                and abs(info["section_area_mm2"] - float(old["section_area_mm2"]))
                < 1e-6
            )
            if i <= 20 or i >= 80:
                dd[i] = ev.contour_evidence(tm.load_path(e).discrete[0], D, L)
            marker, eligible = [
                float(np.degrees(np.arcsin(w / (2 * z)))) for z in (22.4, wedge.R1)
            ]
            row = dict(
                case_id=cid,
                region=cf(i),
                s_percent=i,
                contour_centroid_x_m=info["center"][0] / 1000,
                contour_centroid_y_m=info["center"][1] / 1000,
                contour_centroid_z_m=info["center"][2] / 1000,
                min_feret_mm=w,
                max_feret_mm=info["max_feret_mm"],
                section_area_mm2=info["section_area_mm2"],
                equivalent_marker_per_jaw_deg=marker,
                equivalent_max_eligible_per_jaw_deg=eligible,
                eligible_exceeds_25=eligible > 25,
                **wedge.bound(h, w),
            )
            station_rows.append(row)
            assert classify_axial(case, info["center"] / 1000) == cf(i)
        exposure = ev.ends(m, G, L, D, a, q, lo, hi, ss, dd)
        rationale = (
            dict(
                strength="weak; mixed geometric cues",
                for_low="Lower/anterior end has greater neighborhood clearance and less hugging of the liver.",
                against_low="Opposite end is bulkier at matched 10% and 20% neighborhoods and widens faster inward. Both ends largely outside the liver; the exact high-end extreme is actually farther from liver than the low extreme.",
            )
            if cid == "case_001"
            else dict(
                strength="strong relative exposure asymmetry; moderate geometric orientation heuristic only",
                for_low="Low end is inferior and substantially more exposed; the entire sampled upper 20% contour population is within 2 mm of liver. Terminal S1 is bulkier than S99 by both area and minimum width.",
                against_low="The upper end widens much faster inward and is bulkier averaged over the end 10% and 20%; simple broad-end labeling would reverse the result. High-end submillimetre signed overlap is a property of the uncorrected source segmentation; it does not locate a duct or hilum.",
            )
        )
        case["orientation_evidence"] = dict(
            provisional_fundus_end="low",
            provisional_neck_side_end="high",
            anatomical_landmark_verified=False,
            assessment=rationale,
            whole_gallbladder_liver_overlap_mm3=native_overlap,
            ends=exposure,
        )
        recordings = [p for p in prior["full_poses"] if p["case_id"] == cid]
        checked = []
        for p in recordings:
            checked.append(
                pose_angles.recheck(A, p, secs[p["s_percent"]], G, L, closed, samples)
            )
        log[cid] = checked
        reg = []
        for j, name in enumerate(NAMES):
            rows = [
                r for r in station_rows if r["case_id"] == cid and r["region"] == name
            ]
            assert len(rows) == 33
            top = max(rows, key=lambda r: r["min_feret_mm"])
            searches = [
                p
                for p in prior["searches"]
                if p["case_id"] == cid and cf(p["s_percent"]) == name
            ]
            rec = [p for p in checked if cf(p["s_percent"]) == name]
            sumry = replay_summary(rec)
            peak = dict(
                s_percent=top["s_percent"],
                contour_centroid_m=[top[f"contour_centroid_{x}_m"] for x in "xyz"],
                maximum_sampled_min_feret_mm=top["min_feret_mm"],
                equivalent_marker_per_jaw_deg=top["equivalent_marker_per_jaw_deg"],
                equivalent_max_eligible_per_jaw_deg=top[
                    "equivalent_max_eligible_per_jaw_deg"
                ],
                exceeds_25_deg=top["eligible_exceeds_25"],
                peak_ideal_wedge_status=top["ideal_status"],
            )
            assert top["min_feret_mm"] > wedge.R1 - wedge.R0
            possible = [
                r["s_percent"]
                for r in rows
                if r["ideal_witness_deg"] is not None and r["ideal_witness_deg"] <= 25
            ]
            possible_extra = [
                r["s_percent"]
                for r in rows
                if r["ideal_witness_deg"] is not None and r["ideal_lower_deg"] > 25
            ]
            impossible = [
                r["s_percent"]
                for r in rows
                if r["ideal_status"].startswith("impossible")
            ]
            assert len(possible) + len(possible_extra) + len(impossible) == 33
            reg.append(
                dict(
                    id=name,
                    annotation_status=LABEL,
                    fraction_bounds=[BOUNDS[j], BOUNDS[j + 1]],
                    offset_bounds_m=[
                        planes[j]["from_region_origin_m"],
                        planes[j + 1]["from_region_origin_m"],
                    ],
                    low_inclusive=True,
                    high_inclusive=j == 2,
                    sampled_stations_percent=[r["s_percent"] for r in rows],
                    peak_width_requirement=peak,
                    ideal_planar_stations=dict(
                        witness_at_or_below_25=possible,
                        mathematical_witness_only_above_25=possible_extra,
                        no_angle_even_extrapolated=impossible,
                    ),
                    original_25deg_searches=dict(
                        full_section=compact(searches, "full_section"),
                        local_margin=compact(searches, "local_margin"),
                    ),
                    retained_placement_angle_sweep=sumry,
                )
            )
            tab = dict(
                case_id=cid,
                region=name,
                sampled_stations="S%d-S%d"
                % (rows[0]["s_percent"], rows[-1]["s_percent"]),
                peak_station_percent=top["s_percent"],
                peak_min_feret_mm=top["min_feret_mm"],
                marker_equivalent_deg_per_jaw=top["equivalent_marker_per_jaw_deg"],
                widest_eligible_equivalent_deg_per_jaw=top[
                    "equivalent_max_eligible_per_jaw_deg"
                ],
                peak_exceeds_operating_limit=True,
                ideal_at_peak="impossible_any_angle_width_depth",
            )
            for sc, short in [("full_section", "whole"), ("local_margin", "local")]:
                for st, key in [
                    ("jaws_vs_gallbladder", "gb_only"),
                    ("all_parts_both_organs_static", "static_both"),
                    ("all_parts_both_organs_entry", "entry_both"),
                ]:
                    info = sumry[sc][st]
                    tab[f"{short}_{key}_lowest_tested_deg"] = info[
                        "min_demonstrated_per_jaw_deg"
                    ]
                    tab[f"{short}_{key}_at_station_percent"] = ";".join(
                        map(str, info["stations_at_this_minimum"])
                    )
            table.append(tab)
        case["regions"] = reg
        objs[cid] = case
        for ix, pl in enumerate(planes):
            assert classify_axial(case, pl["point_m"]) == NAMES[min(ix, 2)]
        assert (
            classify_axial(case, exposure["low"]["endpoint"]["gallbladder_surface_m"])
            == "fundus"
            and classify_axial(
                case, exposure["high"]["endpoint"]["gallbladder_surface_m"]
            )
            == "neck-side"
        )
    after = {name: A.sha(p) for name, p in filemap.items()}
    assert before == after
    sub = out / "anatomy-regions"
    sub.mkdir(exist_ok=False, parents=True)
    j = dict(
        schema="gallbladder-geometric-thirds/v1",
        annotation_status=LABEL,
        not_for_clinical_use=True,
        verified_anatomical_regions=False,
        source_commit=A.PIN,
        coordinate_system=dict(
            space="native scene/world coordinates of the two registered glTFs within each individual case",
            handedness="right-handed",
            axes=["+X patient right", "+Y superior", "+Z posterior (minus anterior)"],
            position_unit="metre",
            independent_normalization_or_registration=False,
            case_builder=A.BASE + "pipeline/build_case.py",
        ),
        classification=dict(
            precondition="p is a known point of this case gallbladder (on/in its solid), in native case glTF metres. Classifier assigns axial slabs, does not test organ membership.",
            projection_m="t = dot(p - frame.origin_m, frame.unit_axis)",
            normalized_coordinate="u = t / frame.length_m; S_percent = 100*u",
            plane_equation="dot(plane.unit_normal, p) = plane.dot_normal_point_m; positive side is toward increasing S.",
            boundary_rule="Snap t to the nearest of the four supplied cut offsets if within 1e-12 metre (floating-point roundoff only). If t<0 or t>L: outside_axial_extent, no extrapolation. Otherwise [0,L/3): fundus; [L/3,2L/3): body; [2L/3,L]: neck-side. Both interior ties belong to the higher-S third.",
            snap_tolerance_m=SNAP,
            does_not_identify="true anatomical boundaries, Hartmann pouch, duct, or hilum",
        ),
        opening_model=dict(
            max_per_jaw_deg=25,
            symmetric_angles="glTF local +X; left +theta, right -theta. All reported opening angles per jaw, not total included angle.",
            marker_station_mm=22.4,
            eligible_distal_station_mm=wedge.R1,
            eligible_proximal_station_mm=wedge.R0,
            full_open_marker_gap_mm=2 * 22.4 * np.sin(np.radians(25)),
            full_open_widest_eligible_gap_mm=2 * wedge.R1 * np.sin(np.radians(25)),
            simple_equivalent_deg="degrees(asin(min_feret_mm/(2*d_mm))) at d=22.4 marker or 22.765 farthest eligible. Optimistic necessary span at that station, not section inclusion or a stop recommendation.",
            ideal_model="Whole profile in its transverse plane (tool X=section normal); unrestricted in-plane yaw and translations; 2.8*cos(theta)<=Z<=22.765*cos(theta), abs(Y)<=Z*tan(theta). Ideal is at best a necessary 2D envelope, ignoring lateral finite patch extent and actual 3D solids. Angles above 25 degrees are extrapolation only.",
        ),
        sampling=dict(
            stations="S1 through S99 inclusive, 1 percent of projected native length between planes; 33 transverse sections per label; no claim of a continuous maximum.",
            surface_evidence="96 equally arclength-spaced points per contour for S1-20 and S80-99, equal station weighting. Signed nearest liver-triangle distance (negative inside); 2 mm is a descriptive band, not an attachment threshold. Cap volumes are intersection of solids in native registration.",
        ),
        source_inputs_sha256_before=before,
        source_inputs_sha256_after=after,
        source_inputs_unchanged=True,
        cases=objs,
        files=dict(
            stations="anatomy-regions/stations.csv",
            segment_table="anatomy-regions/segments.csv",
            retained_pose_sweep="anatomy-regions/pose_openings.json",
            methods="anatomy-regions/README.md",
        ),
        general_anatomy_reference_not_case_labels=STUDY,
        verified_offline=[
            "Registered projection boundaries and endpoints; sampled contour widths and native liver relation.",
            "Finite visual geometry and witnessed positive bracket; static endpoint and separate 100 mm straight-entry tests where noted.",
        ],
        untested_in_unity=[
            "Importer/reflection, world pose, cooked colliders, margins, CCD, contacts, forces, retention, and any closure under load; no play-mode or engine verification."
        ],
        other_limits=[
            "Only two rigid native organ segmentations; no reviewed region, cystic duct junction, wall, fold, or clinical annotation.",
            "Positive chord is not bilateral contact. No whole third is captured. Finite searches do not rule out other poses or trajectories.",
        ],
        library_versions={
            k: im.version(k)
            for k in ["numpy", "scipy", "trimesh", "manifold3d", "shapely", "vtk"]
        },
    )
    write_json(out / "gallbladder_regions.json", j)
    write_csv(sub / "stations.csv", station_rows)
    write_csv(sub / "segments.csv", table)
    write_json(
        sub / "pose_openings.json",
        dict(
            annotation_status=LABEL,
            angles_deg_per_jaw="0,0.25,...,25 inclusive; minimum TESTED successes on fixed placement families only, not clinical or continuum minima",
            full_section="Same hinge and complete orientation as retained 25 degree pose; require whole original contour inside trial wedge.",
            local_margin="Keep orientation and original 22.1 mm nose midpoint fixed in case coordinates: H(theta)=H25 + Bz*22.1mm*(cos25-cos(theta)). Require this nose witness in addition to >=2 distinct gold patch-pair IDs.",
            witness_rule="two ordered intersections across each finite opposed line; positive end gaps >0.0001 mm and maximum chord >=1 mm. 0.0001 mm end-gap equality is not a positive pass.",
            tests="Original accepted jaw meshes and five-part entry certificates; 100 mm straight rigid entry against both organs. All statuses retained; detailed witness/entry records for first stage successes and 25 degrees. GB-only and clear endpoint are not entry. Zero overlap at tolerance 1e-8 mm3. No solver offsets.",
            cases=log,
        ),
    )
    print(
        f"Generated {len(objs)} cases, {len(station_rows)} stations, {len(table)} segment peaks, {sum(len(q) for q in log.values())} retained pose families; all frozen hashes unchanged."
    )


if __name__ == "__main__":
    main()
