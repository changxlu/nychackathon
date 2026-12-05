"""Read final GLBs, not design parameters. Reconstruct finite region polygons, inclusive 0..22° motion, exact source-triangle wall supports, and #139 centered finite slot fixture. Emits local adapter JSONs and QA; no simulated controls are installed."""

import json, math, sys, itertools, csv, argparse, hashlib
from pathlib import Path
import numpy as np, trimesh as tr
from scipy.spatial.transform import Rotation
from shapely.geometry import Point, MultiPoint
from shapely.ops import unary_union
from mesh_io import load, accessor, instances, inventory, local
from aperture import clip_z, projection, active_intervals, gap_bounds

P = Path(__file__).resolve().parents[1]
BASE = "459f0895a377e6a042e22318d7dc1ab4e6e5bc86"
PIN = "ffee2b904f1d0d367354ca3eb38b1cf09a3a2db8"
H = "https://github.com/changxlu/nychackathon"
DH = lambda p: hashlib.sha256(Path(p).read_bytes()).hexdigest()


def dump(p, x):
    p = Path(p)
    p.parent.mkdir(parents=True, exist_ok=True)
    p.write_text(json.dumps(x, indent=2, allow_nan=False) + "\n")


def rot(x):
    return Rotation.from_euler("x", x, degrees=True).as_matrix()


def wrld(d, pose=0):
    out = {}
    parents = {}

    def walk(i, par, anc):
        n = d["nodes"][i]
        name = n["name"]
        assert name not in out
        localM = local(n)
        side = name.split("_")[-1]
        if name in ("scissors_jaw_left", "scissors_jaw_right"):
            localM[:3, :3] = rot(-pose if side == "left" else pose)
        out[name] = anc @ localM
        parents[name] = par
        for j in n.get("children", []):
            walk(j, name, out[name])

    for i in d["scenes"][d["scene"]]["nodes"]:
        walk(i, None, np.eye(4))
    return out, parents


def mm(x):
    return np.asarray(x).astype(float) * 1000


def world(v, M):
    return v @ M[:3, :3].T + mm(M[:3, 3])


def umat(v, f):
    w, inv = np.unique(v, axis=0, return_inverse=True)
    return tr.Trimesh(w, inv[f], process=False)


def geometry(path):
    d, b, h = load(path)
    out = {}
    for rec, M, pr in instances(d):
        n = rec["node_path"].split("/")[-1]
        v = mm(accessor(d, b, pr["attributes"]["POSITION"]))
        f = accessor(d, b, pr["indices"]).reshape(-1, 3)
        norm = accessor(d, b, pr["attributes"]["NORMAL"])
        m = umat(v, f)
        assert (
            m.is_volume
            and m.is_watertight
            and m.is_winding_consistent
            and m.area_faces.min() > 1e-9
        ), (n, m.is_volume)
        assert np.max(np.abs(np.linalg.norm(norm, axis=1) - 1)) < 1e-4
        mt = d["materials"][pr["material"]]
        assert (
            mt["name"] == n + "_surface"
            and mt.get("alphaMode", "OPAQUE") == "OPAQUE"
            and not mt.get("doubleSided", False)
            and "metallicRoughnessTexture" not in mt["pbrMetallicRoughness"]
        )
        out[n] = (v, f, m)
    return d, h, out


def aft(x, k):
    return "scissors_" + k


def run(grasper):
    d, h, g = geometry(P / "scissors.glb")
    pd, ph, pg = geometry(P / "companion/proxy_reference.glb")
    x, par = wrld(d)
    dats = {n: q for n, q in zip([z["name"] for z in d["nodes"]], d["nodes"])}
    grows = inventory(P / "scissors.glb")
    prows = inventory(P / "companion/proxy_reference.glb")
    assert grows["triangles"] <= 9008
    ids = ["scissors_jaw_left", "scissors_jaw_right"]
    assert all(
        par[i] == "scissors_root" and np.allclose(x[i][:3, 3], [0, 0, 0.33])
        for i in ids
    )
    assert par["scissors_cutting_point"] == ids[0]
    assert np.allclose(x["scissors_root"], np.eye(4))
    assert all(np.allclose(np.linalg.det(m[:3, :3]), 1) for m in x.values())
    # Numeric pivot rigid-axis reconstruction: the line joining the two cap centroids of the pin.
    pin = g["scissors_hinge"][0]
    unique = np.unique(pin, axis=0)
    cap = [unique[np.isclose(unique[:, 0], sv, atol=1e-6)] for sv in [-2.38, 2.38]]
    from scipy.optimize import least_squares

    centers = []
    for q in cap:
        rr = np.linalg.norm(q[:, 1:], axis=1)
        q = q[rr > 0.65]
        res = least_squares(
            lambda a: np.linalg.norm(q[:, 1:] - a[:2], axis=1) - a[2], [0, 0, 0.6984]
        )
        centers.append(np.r_[q[0, 0], res.x[:2]])
    ctr = np.array(centers).mean(0) + mm(x["scissors_hinge"][:3, 3])
    assert np.linalg.norm(ctr - [0, 0, 330]) < 0.0001

    def dims(d, g, prefix):
        trf, _ = wrld(d)
        sv = g[prefix + "_shaft"][0]
        diam = float(np.ptp(sv[:, 0]))
        zmin, zmax = sv[:, 2].min(), sv[:, 2].max()
        r = np.linalg.norm(sv[:, :2], axis=1)
        rings = [
            np.unique(sv[np.isclose(sv[:, 2], z, rtol=0, atol=0.00005)], axis=0)
            for z in [zmin, zmax]
        ]
        outer = [q[np.linalg.norm(q[:, :2], axis=1) > 2.4][:, :2] for q in rings]
        assert (
            len(np.unique(sv[:, 2].round(4))) == 2
            and np.allclose(outer[0], outer[1], atol=0.00006)
            and np.max(np.abs(np.linalg.norm(outer[0], axis=1) - 2.5)) < 0.0001
        )
        reach = max(world(g[k][0], trf[k])[:, 2].max() for k in g)
        return {
            "straight_shaft_mm": [float(zmin), float(zmax)],
            "axial_length_mm": float(zmax - zmin),
            "shaft_OD_mm": diam,
            "shaft_ring_vertices": len(outer[0]),
            "closed_extreme_root_z_mm": float(reach),
            "hinge_root_m": trf[prefix + "_hinge"][:3, 3].tolist(),
        }

    gd, gb, gh = load(grasper)
    assert gh == "742323c70b0350ac61045e561854599f7ca0724a432688e70e6b00025bbc195e"
    gg = {
        q["node_path"].split("/")[-1]: (
            mm(accessor(gd, gb, p["attributes"]["POSITION"])),
        )
        for q, m, p in instances(gd)
    }
    ref = dims(gd, gg, "grasper")
    us = dims(d, g, "scissors")
    assert (
        abs(us["axial_length_mm"] - ref["axial_length_mm"]) < 0.00005
        and abs(us["closed_extreme_root_z_mm"] - ref["closed_extreme_root_z_mm"])
        < 0.00001
    )
    active = {}
    contact = []
    pa = {}
    for side, sg, name in [
        ("left", 1, "scissors_cutting_point"),
        ("right", -1, "scissors_opposing_edge_point"),
    ]:
        n = "scissors_jaw_" + side
        v, f, m = g[n]
        t = v[f]
        fn = np.cross(t[:, 1] - t[:, 0], t[:, 2] - t[:, 0])
        fn /= np.linalg.norm(fn, axis=1)[:, None]
        xx = t[:, :, 0] * sg
        eligible = (
            (xx.min(1) >= 0.02999)
            & (xx.max(1) <= 0.21001)
            & (np.ptp(xx, axis=1) > 0.17)
            & (fn[:, 1] * sg < -0.75)
        )
        regs = []
        area = 0
        for i in np.flatnonzero(eligible):
            q = clip_z(t[i], 3.0, 22.0)
            if len(q) < 3:
                continue
            ar = sum(
                np.linalg.norm(np.cross(q[k] - q[0], q[k + 1] - q[0])) / 2
                for k in range(1, len(q) - 1)
            )
            if ar < 1e-10:
                continue
            area += ar
            regs.append((int(i), q))
        active[n] = regs
        mark = dats[name]
        idx = mark["extras"]["source_triangle"]
        bary = mark["extras"]["barycentric"]
        p = mm(mark["translation"])
        assert (
            np.linalg.norm(np.array(bary) @ t[idx] - p) < 1e-7
            and idx in dict(regs)
            and min(bary) > 0
            and 3.0 < p[2] < 22.0
        )
        pa[name] = {
            "node": name,
            "parent_path": "scissors_root/" + n,
            "parent_local_m": mark["translation"],
            "source_triangle": idx,
            "barycentric": bary,
        }
        contact.append(
            {
                "region_id": side + "_finite_land",
                "active_for_cut": True,
                "visual_parent_path": "scissors_root/" + n,
                "query_only": True,
                "solid_collider": False,
                "area_mm2": float(area),
                "triangle_source_map": [
                    {
                        "visual_primitive": 0,
                        "visual_triangle_index": i,
                        "polygon_jaw_local_m": (q / 1000).tolist(),
                    }
                    for i, q in regs
                ],
            }
        )
        backs = [
            int(i)
            for i in np.flatnonzero(
                (fn[:, 1] * sg > 0.75)
                & (t[:, :, 2].mean(1) > 3)
                & (t[:, :, 2].mean(1) < 22)
            )
        ]
        assert len(backs) > 2
        contact.append(
            {
                "region_id": side + "_inactive_back_witnesses",
                "active_for_cut": False,
                "visual_parent_path": "scissors_root/" + n,
                "triangle_indices": backs,
                "scope": "Representative positive witnesses of the backs. All geometry not in the two clipped eligible lands is inactive, including unlisted backs, flats, bevels, rounded tip and bearing.",
            }
        )
    dump(
        P / "companion/scissors_contact_reference.json",
        {
            "schema_version": 1,
            "visual_sha256": h,
            "tool_ids": ["scissors"],
            "primitive_indices_zero_based": True,
            "active_pair": ["left_finite_land", "right_finite_land"],
            "surface_definition": {
                "local_z_band_m": [0.003, 0.022],
                "local_x_land_m": {
                    "left": [0.00003, 0.00021],
                    "right": [-0.00021, -0.00003],
                },
                "inner_normal_y_magnitude_min": 0.75,
                "positive_only": "The eligible region is precisely the listed finite polygon in its triangle, not the whole source triangle or jaw. Everything else is inactive.",
            },
            "datums": pa,
            "regions": contact,
            "gates": "Anatomy contact/closure requires the same target across opposing finite regions on a closing stroke. Witness alone, whole convex proxy, back, shaft or contact offset is not cutting. No prescribed surgical or physical threshold; runtime binding not implemented.",
        },
    )
    samples = []
    wall = []
    poses = {}
    minpair = {}
    fixedpairs = {"scissors_handle/scissors_shaft", "scissors_clevis/scissors_shaft"}
    meshlib = {k: trimesh_manager(v, f) for k, (v, f, m) in g.items()}
    pradius = None
    centers = None
    for deg in np.arange(0, 22.0001, 0.25):
        M, _ = wrld(d, deg)
        karr = {k: world(v, M[k]) for k, (v, f, m) in g.items()}
        jawverts = np.vstack([karr[n] for n in ids])
        allnon = np.vstack([v for k, v in karr.items() if k != "scissors_handle"])
        env = 2 * np.linalg.norm(allnon[:, :2], axis=1).max()
        for pair in itertools.combinations(g, 2):
            u, v = pair
            key = "/".join(sorted(pair))
            A = M[u].copy()
            A[:3, 3] *= 1000
            B = M[v].copy()
            B[:3, 3] *= 1000
            ma = meshlib[u]
            ma.set_transform("part", A)
            dst = ma.min_distance_single(g[v][2], transform=B)
            minpair[key] = min(minpair.get(key, 1e5), float(dst))
            assert dst > -0.0001 and (dst > 0.001 or key in fixedpairs), (deg, key, dst)
        if not any(np.isclose(deg, x) for x in (0, 5.5, 11, 16.5, 22)):
            continue
        rr = {}
        for k in ids:
            v, f, m = g[k]
            rr[k.split("_")[-1]] = {
                "all": projection(karr[k][f]),
                "eligible": projection([world(q, M[k]) for _, q in active[k]]),
                "range": active_intervals([world(q, M[k]) for _, q in active[k]]),
                "solid_tris": karr[k][f],
                "finite_polys": [world(q, M[k]) for _, q in active[k]],
            }
        sh = {k: d0["all"] for k, d0 in rr.items()}
        ash = {k: d0["eligible"] for k, d0 in rr.items()}
        cuts = {}
        for name, band in [
            ("central", [342.5, 342.5]),
            ("primary", [340.5, 344.5]),
            ("wide", [339, 345]),
        ]:
            values = {}
            for grp in ["solid_tris", "finite_polys"]:
                yy = []
                for side in ("left", "right"):
                    clips = [
                        v
                        for t in rr[side][grp]
                        if t[:, 2].max() >= band[0]
                        and t[:, 2].min() <= band[1]
                        and len(v := clip_z(t, *band))
                    ]
                    v = np.vstack(clips)
                    yy.append(float(v[:, 1].min() if side == "left" else v[:, 1].max()))
                values[grp] = np.array(yy)
            lower, upper = values["solid_tris"]
            assert (
                np.max(np.abs(values["finite_polys"] - values["solid_tris"])) < 0.00005
            ), (deg, band, values)
            cuts[name] = {
                "z_root_mm": list(band),
                "upper_inner_floor_y_mm": lower,
                "lower_inner_ceiling_y_mm": upper,
                "signed_edge_gap_y_mm": lower - upper,
                "mid_y_mm": (lower + upper) / 2,
                "finite_land_witness_discrepancy_mm": np.max(
                    np.abs(values["finite_polys"] - values["solid_tris"])
                ),
            }
        if deg == 22:
            c0 = Point(342.5, cuts["central"]["mid_y_mm"])
            beg = max(s["range"][0] for s in rr.values())
            end = min(s["range"][1] for s in rr.values())
            assert end > beg
            lim = {"proximal_active_end": 342.5 - beg, "distal_active_end": end - 342.5}
            for k, s in rr.items():
                lim[k + "_solid"] = c0.distance(s["all"])
                assert (
                    abs(
                        min(
                            c0.distance(MultiPoint(p[:, [2, 1]]).convex_hull)
                            for p in s["finite_polys"]
                        )
                        - lim[k + "_solid"]
                    )
                    < 0.00005
                )
            other = unary_union(
                [projection(karr[k][g[k][1]]) for k in g if k not in ids]
            )
            lim["other_solids"] = c0.distance(other)
            pradius = {
                "center_root_z_y_mm": list(c0.coords[0]),
                "active_overlapping_root_z_mm": [beg, end],
                "radius_limits_mm": lim,
                "radius_mm": min(lim.values()),
                "angle_each_deg": 22,
                "central_station_mm": 342.5,
                "primary_band_root_z_mm": [340.5, 344.5],
                "gaps": cuts,
            }
        if deg in (0, 11, 22):
            angles = np.arange(0, 180.0001, 0.25)
            incs = np.deg2rad(angles)
            w = np.ptp(
                jawverts[:, 0, None] * np.cos(incs)
                + jawverts[:, 1, None] * np.sin(incs),
                axis=0,
            )
            entries = {}
            for gap in (4.9, 5.7):
                pts = np.flatnonzero(w < gap)
                intervals = np.split(pts, np.flatnonzero(np.diff(pts) > 1) + 1)
                entries[str(gap)] = {
                    "positive_margin_angle_sample_runs_deg": [
                        [float(angles[u[0]]), float(angles[u[-1]])]
                        for u in intervals
                        if len(u)
                    ],
                    "X_total_margin_mm": float(gap - w[0]),
                    "Y_total_margin_mm": float(gap - w[360]),
                }
            wall.append(
                {
                    "jaw": float(deg / 22),
                    "per_blade_deg": float(deg),
                    "blade_pair_closed_or_posed_bbox_root_mm": [
                        jawverts.min(0).tolist(),
                        jawverts.max(0).tolist(),
                    ],
                    "across_x_mm": float(w[0]),
                    "across_y_mm": float(w[360]),
                    "fixtures": entries,
                    "shaft_port_distal_diameter_mm": float(env),
                }
            )
            poses[str(int(deg))] = {
                k: M[k][:3, 3].tolist()
                for k in [
                    "scissors_cutting_point",
                    "scissors_opposing_edge_point",
                    "scissors_distal_tip",
                    "scissors_hinge_center",
                    "scissors_closed_tip_ref",
                ]
            }
        samples.append(
            {
                "jaw": deg / 22,
                "per_blade_deg": deg,
                "signed_station_gap_mm": cuts["central"]["signed_edge_gap_y_mm"],
                "signed_primary_band_gap_mm": cuts["primary"]["signed_edge_gap_y_mm"],
                "clear_primary_band_gap_mm": max(
                    0, cuts["primary"]["signed_edge_gap_y_mm"]
                ),
            }
        )
    with (P / "companion/geometry/pose_gaps.csv").open("w") as fp:
        w = csv.DictWriter(fp, list(samples[0]))
        w.writeheader()
        w.writerows(samples)
    keys = list(g)
    partdata = {
        k: {
            "triangles": len(f),
            "local_bbox_mm": [v.min(0).tolist(), v.max(0).tolist()],
            "min_triangle_area_mm2": float(m.area_faces.min()),
            "watertight": bool(m.is_watertight),
            "consistent_winding": bool(m.is_winding_consistent),
            "components": int(m.body_count),
            "volume_mm3": float(m.volume),
        }
        for k, (v, f, m) in g.items()
    }
    report = {
        "visual_sha256": h,
        "proxy_sha256": ph,
        "visible_triangles": grows["triangles"],
        "visible_primitives": len(keys),
        "proxy_triangles_separate": prows["triangles"],
        "grasper_file_sha256": gh,
        "grasper_reference_mesh": ref,
        "scissors_mesh": us,
        "physical_pin_axis_center_by_endcap_fit_root_mm": ctr.tolist(),
        "parts": partdata,
        "blade_bound_datums": pa,
        "datum_root_m_closed_half_open": poses,
        "active_areas_mm2": {
            r["region_id"]: r["area_mm2"] for r in contact if r["active_for_cut"]
        },
        "pose_gaps": samples,
        "finite_aperture_open": pradius,
        "blade_wall_fixtures": wall,
        "wall_definition": "Full pair of blades, including bearing lobes; exact vertex projections at each stated pose/direction. Roll from wall normal +X toward +Y about +Z, 0.25° sampled, intervals inclusive sampled values; strict positive clearance. Tangent planes alone are not anatomical clearance. Full 5 mm shaft is assessed separately; do not insert into 4.9 mm.",
        "interference": {
            "angular_samples": 89,
            "range_deg_each": [0, 22],
            "step_deg_each": 0.25,
            "pairwise_minimum_signed_clearance_mm": minpair,
            "expected_contacts": "handle/shaft butt at root, clevis ears/shaft butt at 325.5 mm (1.2e-5 mm quantization); all other measured pairs separated. The pin resides in clevis and blade bores, not fused to them.",
            "continuity": "X coordinates do not change with jaw-local X rotation, so 0.06 mm opposing blade bypass and >=0.09 mm blade-to-clevis separation hold continuously; other pair values are sampled geometry, not physics.",
        },
    }
    dump(P / "qa/tool-measurements.json", report)
    frames = {
        "schema_version": 1,
        "model": "scissors",
        "asset_sha256": h,
        "cad_unit": "mm",
        "glb_unit": "m",
        "frame": "right-handed XYZ; +Z distal, +Y up, +X transverse; origin shaft center at handle junction. All translations named *_m in metres; numeric *_mm in millimetres. Authored identity scale.",
        "hinge_center_mm": [0, 0, 330],
        "hinge_axis": [1, 0, 0],
        "closed_tip_ref_mm": [0, 0, 353.2],
        "closed_physical_tip_root_m": poses["0"]["scissors_distal_tip"],
        "cutting_point_root_m_closed": poses["0"]["scissors_cutting_point"],
        "cutting_point_node": "scissors_root/scissors_jaw_left/scissors_cutting_point",
        "opposing_point_node": "scissors_root/scissors_jaw_right/scissors_opposing_edge_point",
        "tip_note": "Closed axial reference is a fixed station, not on the curved blade. Actual physical tip follows a blade; the separate marked cutting point lies within a finite working edge and is not a tip proxy.",
        "hinge_node": "scissors_root/scissors_hinge_center",
        "rest_pose": "closed",
        "left_range_x_deg": [0, -22],
        "right_range_x_deg": [0, 22],
        "joint_drivers": {
            n: {
                "parent": "scissors_root",
                "axis_local": [1, 0, 0],
                "pivot_root_m": [0, 0, 0.33],
            }
            for n in ids
        },
        "pose_reference_root_m": poses,
        "pose_reference_keys": "degrees per blade; 0 closed, 11 half, 22 open",
        "actual_moving_datum_locals": pa,
        "straight_shaft_interval_m": [0, 0.3255],
        "quaternion_order": "XYZW",
        "unit_scale": [1, 1, 1],
    }
    dump(P / "frames.json", frames)
    dump(P / "companion/scissors_frames.json", frames)
    profile = {
        "schema_version": 1,
        "profile_id": "scissors.physics_alignment.v1",
        "scope": "Asset-side adapter metadata, no Unity code or change to gameplay/Contract 2. Training only.",
        "tool_ids": ["scissors"],
        "reference_code": {
            "main_commit": BASE,
            "historical_evidence_pr139": "d44d9b2c31fcc0b1abb7d7878572e3f41baaa367",
        },
        "assets": {
            "default": "scissors.glb",
            "variants": [
                {
                    "file": "scissors.glb",
                    "sha256": h,
                    "authored_rest": "closed",
                    "default_controller": "manual_absolute_local_rotation",
                    "embedded_jaw_animation": None,
                }
            ],
            "loose_frames": "frames.json",
            "loose_frames_sha256": DH(P / "frames.json"),
            "companion_directory": "companion",
            "full_frames_member": "scissors_frames.json",
            "contact_member": "scissors_contact_reference.json",
            "proxy_spec_member": "proxy_spec.json",
            "proxy_visual_member": "proxy_reference.glb",
        },
        "mount": {
            "parent_space": "controller tip, imported Unity metres",
            "imported_semantic_root": "scissors_root",
            "tracking_anchor": "fixed axial closed tip plane (not a contact point)",
            "authored_root_to_closed_tip_m": [0, 0, 0.3532],
            "tip_from_imported_visual_root": {
                "position_m": [0, 0, -0.3532],
                "rotation_xyzw": [0, 0, 0, 1],
            },
            "scale": [1, 1, 1],
            "hinge_in_tip_m": [0, 0, -0.0232],
            "raw_gltf_to_unity_position_diagonal": [-1, 1, 1],
            "raw_gltf_to_unity_quaternion_xyzw_component_factors": [1, -1, -1, 1],
            "rule": "Importer converts once, do not mirror, rotate or translate the hinge twice.",
        },
        "input": {
            "telemetry": "j=0 closed, 1 open. Absolute rotation about authored local +X; never additive.",
            "range": [0, 1],
            "linear_deg_at_jaw_0_then_1": {ids[0]: [0, -22], ids[1]: [0, 22]},
            "upper_node": ids[0],
            "lower_node": ids[1],
            "bounds_policy": "reject nonfinite, clamp finite to [0,1]",
        },
        "registration": {
            "scene_port": {
                "default_shaft_station_m": 0.16275,
                "straight_interval_m": [0, 0.3255],
            },
            "grip": "No calibrated XR hand grip is claimed.",
        },
        "contact": {
            "marked_cutting_point": "scissors_root/scissors_jaw_left/scissors_cutting_point",
            "other_land_point": "scissors_root/scissors_jaw_right/scissors_opposing_edge_point",
            "eligible_regions": ["left_finite_land", "right_finite_land"],
            "region_source": "companion/scissors_contact_reference.json",
            "inactive": "backs, flats outside patches, rounded tips, pin, yoke, shaft and handle",
            "binding": "candidate geometry only; require opposing eligible edges, same target and closing stroke. Do not invent force, margins or gameplay events from these references.",
        },
        "binding_status": "No Unity import/play, collider binding, scoring, behavior or clinical validation. Keep procedural fallback until B accepts.",
        "sources": {
            "tool_contract": H + "/blob/" + BASE + "/assets/instruments/TOOL_SPEC.md",
            "grasper_profile": H
            + "/blob/"
            + BASE
            + "/assets/instruments/grasper/physics_profile.json",
            "historical_scissors": H + "/pull/139",
        },
    }
    dump(P / "physics_profile.json", profile)
    print(
        "parts / tris",
        len(keys),
        grows["triangles"],
        "aperture",
        pradius,
        "wall",
        wall,
        "datum",
        poses,
    )


def trimesh_manager(v, f):
    m = tr.collision.CollisionManager()
    m.add_object("part", umat(v, f))
    return m


if __name__ == "__main__":
    a = argparse.ArgumentParser()
    a.add_argument("--grasper", type=Path, required=True)
    run(a.parse_args().grasper)
