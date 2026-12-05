"""Compare both anatomies against *both* apertures; preserve #139 results exactly and document a real, fixed sampled 3D pose independent from the all-station fitted-plane gate."""

import json, math, sys, subprocess, argparse
from pathlib import Path
import numpy as np, trimesh as tr
from scipy.spatial.distance import cdist
from mesh_io import case_geom
from measure_tool import P, BASE, PIN, DH, geometry, world, wrld, dump
from case_replay import git

HEAD139 = "d44d9b2c31fcc0b1abb7d7878572e3f41baaa367"
up = lambda x: math.ceil(x * 1000 + 1e-7) / 1000


def unit(x):
    return x / np.linalg.norm(x)


def run(repo, cache):
    tool = json.loads((P / "qa/tool-measurements.json").read_text())
    fa = tool["finite_aperture_open"]
    fq = "assets/instruments/lod-scissors-checkpoint/evidence/cases/finished-margins.json"
    ref = json.loads(git(repo, HEAD139, fq))
    ap = ref["full_scissors"]
    ans = {
        "method": "Absolute 22 degrees each, +X tube normal, all in-plane rolls, z=342.5 mm root; same 340.5..344.5 mm band and finite-disk test as PR139. Floor/ceiling midpoint at that fixed Z, not independent pose optimization. Upper-round widths and centered radii to 0.001 mm. A negative disk reserve falsifies the guarantee, not every possible pose.",
        "baseline_pr_sha": HEAD139,
        "visual_sha256": tool["visual_sha256"],
        "comparisons": {},
        "actual_clearance_fixture_examples": {},
    }
    grm, h, geom = geometry(P / "scissors.glb")
    for f in ["historical", "current"]:
        data = json.loads((P / ("qa/" + f + "-cases.json")).read_text())
        table = {}
        for k, record in data["targets"].items():
            fam = record["families"]
            groups = {
                "authored_rings": ["authored_ring"],
                "including_runtime_fitted_normals": [
                    i for i in fam if i != "published_centerline"
                ],
            }
            if "published_centerline" in fam:
                groups["published_centerline"] = ["published_centerline"]
            target = {}
            for group, choose in groups.items():
                breadth = up(max(fam[t]["max_feret_mm"] for t in choose))
                radius = up(max(fam[t]["max_centered_radius_mm"] for t in choose))
                tt = {}
                for nm, r, g, b in [
                    (
                        "archived_scissors",
                        ap["max_usable_centered_disk_radius_mm"],
                        ap["gaps"]["central_station"]["signed_edge_gap_y_mm"],
                        ap["gaps"]["primary_band"]["signed_edge_gap_y_mm"],
                    ),
                    (
                        "dedicated_scissors",
                        fa["radius_mm"],
                        fa["gaps"]["central"]["signed_edge_gap_y_mm"],
                        fa["gaps"]["primary"]["signed_edge_gap_y_mm"],
                    ),
                ]:
                    tt[nm] = {
                        "per_side_reserve_mm": r - radius,
                        "station_total_margin_mm": g - breadth,
                        "band_total_margin_mm": b - breadth,
                        "finite_disk_guaranteed": r >= radius,
                    }
                if f == "historical" and group in (
                    "authored_rings",
                    "including_runtime_fitted_normals",
                ):
                    rr = ref["case_margins"][k][
                        "authored_transverse" if group == "authored_rings" else group
                    ]
                    assert (
                        abs(
                            tt["archived_scissors"]["per_side_reserve_mm"]
                            - rr["centered_finite_radial_margin_mm"]
                        )
                        < 1e-7
                        and abs(
                            tt["archived_scissors"]["band_total_margin_mm"]
                            - rr["primary_band_total_Y_margin_mm"]
                        )
                        < 1e-7
                    ), (k, tt, rr)
                target[group] = {
                    "breadth_mm": breadth,
                    "center_radius_mm": radius,
                    **tt,
                }
            table[k] = target
        ans["comparisons"][f] = {"revision": data["case_commit"], "targets": table}
        if f != "current":
            continue
        for c, hit in data["case_geometry"].items():
            L = json.loads(
                git(repo, data["case_commit"], f"assets/{c}/centerlines.json")
            )
            ln = {d["id"]: np.array(d["points"]) * 1000 for d in L["tubes"]}
            radii = {d["id"]: d["radius_m"] * 1000 for d in L["tubes"]}
            ct = (
                float(cdist(ln["cystic_duct"], ln["cystic_artery"]).min())
                - radii["cystic_duct"]
                - radii["cystic_artery"]
            )
            sids = ("cystic_duct", "cystic_artery")
            fixture_cm = tr.collision.CollisionManager()
            cm = {}
            for sid in sids:
                v, fc, _ = case_geom(cache / data["inputs"][c + "/" + sid])
                m = tr.Trimesh(v * 1000, fc, process=False)
                cm[sid] = tr.collision.CollisionManager()
                cm[sid].add_object(sid, m)
            xx = np.array(hit["gap_unit_normal_duct_to_artery"])
            mid = (
                np.array(hit["duct_surface_point_case_mm"])
                + hit["artery_surface_point_case_mm"]
            ) / 2
            t = ln[sids[0]]
            idx = np.linalg.norm(t - mid, axis=1).argmin()
            tng = t[min(len(t) - 1, idx + 1)] - t[max(0, idx - 1)]
            zbase = unit(tng - xx * (xx @ tng))
            poses = []
            for direction in (-1, 1):
                z = zbase * direction
                y = unit(np.cross(z, xx))
                orientation = np.stack([xx, y, z], 1)
                assert np.isclose(np.linalg.det(orientation), 1)
                for deg in [0, 11, 22]:
                    mats, _ = wrld(grm, deg)
                    midlocal = np.array([0, 0, 342.5])
                    translation = mid - orientation @ midlocal
                    sets = {}
                    for label, names in [
                        ("both_blades", ["scissors_jaw_left", "scissors_jaw_right"]),
                        (
                            "shaft_clevis_pin",
                            ["scissors_shaft", "scissors_clevis", "scissors_hinge"],
                        ),
                    ]:
                        meshes = [
                            tr.Trimesh(
                                world(geom[n][0], mats[n]) @ orientation.T
                                + translation,
                                geom[n][1],
                                process=False,
                            )
                            for n in names
                        ]
                        mm = tr.util.concatenate(meshes)
                        sets[label] = {}
                        for sid in sids:
                            col = bool(cm[sid].in_collision_single(mm))
                            distance = float(cm[sid].min_distance_single(mm))
                            sets[label][sid] = {
                                "intersects": col,
                                "surface_distance_mm": max(0.0, distance),
                            }
                    poses.append(
                        {
                            "fixed_orientation_direction": direction,
                            "jaw_each_deg": deg,
                            "tool_to_case_rotation_rowmajor": orientation.tolist(),
                            "tool_to_case_translation_mm": translation.tolist(),
                            "results": sets,
                        }
                    )
            ans["actual_clearance_fixture_examples"][c] = {
                "nominal_gap_mm": 4.9 if c == "case_001" else 5.7,
                "source_centerline_samples_min_distance_minus_radii_mm": ct,
                "true_faceted_wall_minimum_mm": hit["wall_mesh_minimum_distance_mm"],
                "source_rule": "pipeline/model_cystic.py::wall_gap: nearest pair of the two sets of 25 centers, minus both nominal radii. Different from exact distance between the rendered finite faceted surfaces.",
                "scope": "Diagnostic static poses, not the acceptance orientation used for fitted-plane guarantees: use exact closest wall midpoint as center at root (0,0,342.5 mm), tool X along gap normal, tool Z either sign of projected local duct tangent. Both signs and all three degrees shown without selection. Distances only to these two undistorted meshes; no patient anatomy, cut, port, path or playback claim.",
                "poses": poses,
            }
    dump(P / "qa/fit-comparison.json", ans)
    print(json.dumps(ans["comparisons"]["current"], indent=2))


if __name__ == "__main__":
    p = argparse.ArgumentParser()
    p.add_argument("--repo", type=Path, required=True)
    p.add_argument("--cache", type=Path, required=True)
    a = p.parse_args()
    run(a.repo, a.cache)
