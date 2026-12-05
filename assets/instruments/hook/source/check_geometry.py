#!/usr/bin/env python3
"""Independent readback from indexed GLBs, not an import of the generator. Reports mm unless stated."""

import itertools, json, hashlib, struct, math
from pathlib import Path
import numpy as np, trimesh
from scipy.spatial import ConvexHull, cKDTree, distance

ROOT = Path(__file__).resolve().parents[1]
C = ROOT / "companion"
V = C / "verification"


def digest(p):
    return hashlib.sha256(Path(p).read_bytes()).hexdigest()


def j(p):
    return json.loads(Path(p).read_text())


def save(p, d):
    p.write_text(json.dumps(d, indent=2, allow_nan=False) + "\n")


def close(a, b, t=3e-5):
    assert np.max(np.abs(np.array(a) - np.array(b))) < t, (a, b)


def decode(p):
    b = p.read_bytes()
    magic, ver, ln, jl, tag = struct.unpack_from("<4s4I", b, 0)
    assert magic == b"glTF" and ver == 2 and ln == len(b) and tag == 0x4E4F534A
    d = json.loads(b[20 : 20 + jl])
    bin = b[28 + jl :]
    assert "animations" not in d and "skins" not in d and len(d["scenes"]) == 1

    def ac(i):
        a = d["accessors"][i]
        bv = d["bufferViews"][a["bufferView"]]
        k = {"SCALAR": 1, "VEC3": 3}[a["type"]]
        return np.frombuffer(
            bin,
            {"5126": "<f4", "5123": "<u2"}[str(a["componentType"])],
            count=a["count"] * k,
            offset=bv.get("byteOffset", 0) + a.get("byteOffset", 0),
        ).reshape(-1, k)

    meshes = {}
    raw = {}
    orig = {}
    paths = {}
    primct = 0

    def walk(i, parent=np.zeros(3), path=""):
        nonlocal primct
        n = d["nodes"][i]
        name = n["name"]
        assert name not in orig and "matrix" not in n
        assert n.get("rotation", [0, 0, 0, 1]) == [0, 0, 0, 1] and n.get(
            "scale", [1, 1, 1]
        ) == [1, 1, 1]
        loc = parent + np.array(n.get("translation", [0, 0, 0])) * 1000
        orig[name] = loc
        paths[name] = (path + "/" + name).lstrip("/")
        if "mesh" in n:
            prims = d["meshes"][n["mesh"]]["primitives"]
            chunk = []
            raw[name] = []
            primct += len(prims)
            for pr in prims:
                assert pr["mode"] == 4 and "targets" not in pr
                pos = loc + 1000 * ac(pr["attributes"]["POSITION"]).astype("f8")
                norm = ac(pr["attributes"]["NORMAL"])
                faces = ac(pr["indices"]).reshape(-1, 3)
                assert np.isfinite(pos).all() and np.isfinite(norm).all()
                close(np.linalg.norm(norm, axis=1), 1, 2e-6)
                mesh = trimesh.Trimesh(pos, faces, process=False)
                chunk.append(mesh)
                raw[name].append(mesh)
                mat = d["materials"][pr["material"]]
                assert (
                    mat.get("alphaMode", "OPAQUE") == "OPAQUE"
                    and not mat.get("doubleSided", False)
                    and mat["name"].endswith("_surface")
                )
                m = mat["pbrMetallicRoughness"]
                assert (
                    m["baseColorFactor"][3] == 1
                    and 0 <= m["metallicFactor"] <= 1
                    and 0 <= m["roughnessFactor"] <= 1
                )
            welded = trimesh.util.concatenate(chunk)
            welded.merge_vertices(merge_tex=True, merge_norm=True)
            meshes[name] = welded
        for k in n.get("children", []):
            walk(k, loc, paths[name])

    for i in d["scenes"][0]["nodes"]:
        walk(i)
    assert len(orig) == len(d["nodes"])
    return d, meshes, raw, orig, paths, primct


def envelope(pts):
    xy = np.unique(pts[:, :2], axis=0)
    h = xy[ConvexHull(xy).vertices]
    diam = float(distance.pdist(h).max())
    rows = []
    for deg in [0, 30, 45, 60, 90, 120, 135, 150]:
        a = np.deg2rad(deg)
        pr = xy @ [np.cos(a), np.sin(a)]
        w = float(np.ptp(pr))
        c = float((pr.max() + pr.min()) / 2)
        centered = 2 * max(abs(pr.min()), abs(pr.max()))
        rows.append(
            {
                "wall_normal_roll_deg": deg,
                "projected_width_mm": round(w, 6),
                "center_of_support_interval_mm": round(c, 6),
                "centered_width_about_shaft_axis_mm": round(float(centered), 6),
                "total_margin_mm": {str(g): round(g - w, 6) for g in (4.9, 5.7)},
            }
        )
    return {
        "bounds_mm": [pts.min(0).round(6).tolist(), pts.max(0).round(6).tolist()],
        "rolls": rows,
        "worst_all_roll_translated_span_mm": round(diam, 6),
        "worst_all_roll_axis_centered_span_mm": round(
            float(2 * np.linalg.norm(xy, axis=1).max()), 6
        ),
        "minimum_total_margin_over_roll_mm": {
            str(g): round(g - diam, 6) for g in (4.9, 5.7)
        },
    }


def main():
    fr = j(ROOT / "frames.json")
    pf = j(ROOT / "physics_profile.json")
    ct = j(C / "hook_contact_reference.json")
    sp = j(C / "proxy_spec.json")
    full = j(C / "hook_frames.json")
    vis = ROOT / "hook.glb"
    prx = C / "proxy_reference.glb"
    d, M, raw, o, paths, n = decode(vis)
    dp, P, praw, po, pp, np_ = decode(prx)
    assert set(M) == {
        "hook_handle",
        "hook_shaft",
        "hook_neck",
        "hook_electrode",
    } and not any(x in key for key in o for x in ["hinge", "jaw"])
    assert len(d["scenes"][0]["nodes"]) == 1 and paths["hook_root"] == "hook_root"
    assert (
        fr["hinge_center_mm"] is None
        and fr["hinge_axis"] is None
        and fr["joint"] is None
    )
    assert (
        digest(vis)
        == fr["asset_sha256"]
        == ct["asset_fingerprints_sha256"]["hook.glb"]
        == pf["assets"]["variants"][0]["sha256"]
        == sp["source"]["sha256"]
        == full["asset_sha256"]
    )
    assert digest(prx) == ct["asset_fingerprints_sha256"]["proxy_reference.glb"]
    assert digest(ROOT / "frames.json") == pf["assets"]["loose_frames_sha256"]
    assert (
        digest(C / "proxy_spec.json")
        == ct["asset_fingerprints_sha256"]["proxy_spec.json"]
    )
    for f in ["frames.json", "physics_profile.json"]:
        assert (ROOT / f).read_bytes() == (C / f).read_bytes()
    stats = {}
    for name, m in {**M, **P}.items():
        assert (
            m.is_watertight
            and m.is_winding_consistent
            and m.is_volume
            and m.volume > 0
            and m.area_faces.min() > 1e-9
            and len(m.split(only_watertight=False)) == 1
        ), name
        if name in P:
            assert m.is_convex, name
        stats[name] = {
            "triangles": len(m.faces),
            "bounds_mm": m.bounds.round(6).tolist(),
            "volume_mm3": round(float(m.volume), 6),
            "min_face_area_mm2": round(float(m.area_faces.min()), 9),
            "welded_one_closed_outward_shell": True,
            "convex": bool(m.is_convex),
        }
        if name in M:
            assert len(m.faces) == fr["parts"][name]["triangles"]
            close(
                m.bounds,
                [fr["parts"][name]["min_root_mm"], fr["parts"][name]["max_root_mm"]],
            )
            close(o[name], fr["parts"][name]["origin_mm"])
    assert sum(len(m.faces) for m in M.values()) == fr["triangles"] <= 9008
    for rec in sp["carriers"]:
        close(po[rec["name"]], o[rec["target_node"]])
        assert paths[rec["target_node"]] == rec["visual_parent_path"]
        assert len(sp["carriers"]) == 3
    assert set(P) == {r["id"] for r in sp["proxies"]}
    for rec in sp["proxies"]:
        assert pp[rec["id"]] == f"hook_proxy_root/{rec['carrier_node']}/{rec['id']}"
        close(po[rec["id"]], o[rec["parent_node"]])
        assert len(P[rec["id"]].faces) == rec["triangles"]
    # Disjointness: every visual component occupies a single, disjoint ordered axial interval.
    # Adjacent end disks have nonzero common footprint at the axis or at the eccentric stem.
    contacts = []
    membership = ["hook_handle", "hook_shaft", "hook_neck", "hook_electrode"]
    for i, k in itertools.combinations(range(4), 2):
        a, b = membership[i], membership[k]
        delta = M[b].bounds[0, 2] - M[a].bounds[1, 2]
        assert delta >= -3e-5
        if k == i + 1:
            assert abs(delta) < 3e-5

            def disk(m, top):
                z = m.bounds[top, 2]
                sel = m.vertices[np.abs(m.vertices[:, 2] - z) < 3e-5, :2]
                return sel[ConvexHull(sel).vertices]

            from shapely.geometry import Polygon

            area = Polygon(disk(M[a], 1)).intersection(Polygon(disk(M[b], 0))).area
            assert area > 0.9
            contacts.append(
                {
                    "pair": [a, b],
                    "nominal_joint": "butt, zero intended overlap",
                    "signed_axial_gap_mm": round(float(delta), 9),
                    "overlapping_endface_footprint_mm2": round(area, 6),
                }
            )
        else:
            assert delta > 0
    shaft = M["hook_shaft"]
    close(shaft.bounds, [[-2.5, -2.5, 0], [2.5, 2.5, 325.5]])
    xy = shaft.vertices[:, :2]
    close(np.linalg.norm(xy[np.linalg.norm(xy, axis=1) > 1e-5], axis=1), 2.5)
    close(o["hook_distal_datum"], [0, 0, 330])
    close(o["hook_shaft_origin"], [0, 0, 0])
    close(o["hook_active_tip"], [0, -1.9, 353.2])
    close(o["hook_active_tip"], np.array(fr["active_tip_root_m"]) * 1000)
    close(
        np.array(pf["mount"]["tip_from_imported_visual_root"]["position_m"]) * 1000
        + o["hook_active_tip"] * [-1, 1, 1],
        0,
    )
    assert pf["mount"]["local_hinge_rotation_axis"] is None
    assert sorted(pf.keys()) == sorted(
        [
            "schema_version",
            "profile_id",
            "scope",
            "tool_ids",
            "reference_code",
            "assets",
            "mount",
            "input",
            "registration",
            "contact",
            "binding_status",
            "sources",
        ]
    )
    assert pf["mount"]["scale"] == [1, 1, 1]
    e = raw["hook_electrode"][0]
    reg = ct["regions"][0]
    assert paths["hook_electrode"] == reg["visual_node_path"]
    assert len(raw["hook_electrode"]) == 1 and reg["primitive_index"] == 0
    ids = np.array([n for a, b in reg["triangle_ranges"] for n in range(a, b)])
    assert (
        (np.diff(ids) > 0).all()
        and len(ids) == reg["triangle_count"]
        and ids.max() < len(e.faces)
        and ids.min() >= 0
    )
    patch = e.submesh([ids], append=True)
    patch.merge_vertices(merge_tex=True, merge_norm=True)
    assert len(patch.split(only_watertight=False)) == 1 and not patch.is_watertight
    close(patch.area, reg["area_mm2"], 5e-5)
    dist = trimesh.proximity.closest_point(patch, o["hook_active_tip"][None])[1][0]
    assert dist < 3e-5
    # Independent positive + negative membership oracles on actual triangle centroids, no volume collider labels.
    rawc = e.triangles_center
    labels = np.isin(np.arange(len(e.faces)), ids)
    axial_test = rawc[:, 2] < 350
    assert axial_test.any() and not labels[axial_test].any()
    pole_test = rawc[:, 1] < -2.3
    assert pole_test.any() and labels[pole_test].all()
    assert labels.mean() < 0.4
    # Reconstruct inner radius from measured meridional vertices, not the material or a proxy.
    rv = np.unique(e.vertices, axis=0)
    theta = np.deg2rad(np.arange(0, 91, 5))
    origin = np.array([-0.15, 351.2])
    guess = origin + np.stack((np.cos(theta), np.sin(theta)), 1) * 0.9
    tree = cKDTree(rv)
    err, ix = tree.query(np.column_stack((np.zeros(19), guess)))
    assert max(err) < 3e-5
    points = rv[ix, 1:]
    x, y = (points - points.mean(0)).T
    c = np.linalg.lstsq(
        np.c_[2 * x, 2 * y, np.ones(len(x))], x * x + y * y, rcond=None
    )[0]
    c0 = points.mean(0) + c[:2]
    radius = np.linalg.norm(points - c0, axis=1).mean()
    close(radius, 0.9)
    close(c0, origin)
    apothem = np.linalg.norm((points[1:] + points[:-1]) / 2 - c0, axis=1).min()
    close(apothem, 0.9 * math.cos(math.radians(2.5)))
    # Trim at authored neck ring exactly on the fixed station; no unaccounted cross-plane vertices.
    neck = M["hook_neck"]
    z = neck.vertices[:, 2]
    assert min(abs(z - 330)) < 3e-5
    assert all(
        not ((z[t] < 330 - 3e-5).any() and (z[t] > 330 + 3e-5).any())
        for t in neck.faces
    )
    head = np.vstack([neck.vertices[z >= 330 - 3e-5], e.vertices])
    env = {
        k: envelope(v)
        for k, v in [
            ("metal_only", e.vertices),
            ("working_end_from_330mm", head),
            ("straight_shaft", shaft.vertices),
        ]
    }
    assert all(
        env["working_end_from_330mm"]["minimum_total_margin_over_roll_mm"][str(g)] > 0
        for g in [4.9, 5.7]
    )
    assert env["straight_shaft"]["rolls"][0]["total_margin_mm"]["4.9"] < 0
    guides = {}
    for f in full["frames"]:
        if f["source_node_path"]:
            assert f["source_node_path"] == paths[f["name"]]
            close(o[f["name"]], np.asarray(f["position_root_m"]) * 1000)
        close(f["rotation_local_to_root_xyzw"], [0, 0, 0, 1])
        guides[f["name"]] = f["position_root_m"]
    report = {
        "scope": "Independent serialized GLB geometry and sidecar readback. Fixed static training asset; not Unity, haptic, clinical or thermal testing.",
        "sha256": {"hook.glb": digest(vis), "proxy_reference.glb": digest(prx)},
        "visible_triangles": fr["triangles"],
        "unbatched_visual_primitive_submissions_per_applicable_pass": n,
        "proxy_triangles": sum(len(m.faces) for m in P.values()),
        "proxy_bodies": np_,
        "triangles_and_topology": stats,
        "visual_pairwise_axial_interval_sweep": {
            "pairs_checked": 6,
            "absolute_seam_tolerance_mm": 0.00003,
            "unintended_overlap_over_tolerance": False,
            "adjacent": contacts,
        },
        "active_patch": {
            "measured_serialized_area_mm2": round(float(patch.area), 8),
            "triangles": len(ids),
            "connected": True,
            "off_axis_rim_to_patch_distance_mm": round(float(dist), 9),
            "active_fraction_of_electrode_triangles": round(float(labels.mean()), 6),
            "inactive_stem_sample_faces": int(axial_test.sum()),
            "eligible_free_dome_sample_faces": int(pole_test.sum()),
        },
        "bend": {
            "inner_circle_fit_radius_mm": round(float(radius), 7),
            "minimum_inner_segment_apothem_mm": round(float(apothem), 7),
            "measurement_meridian_vertices": 19,
            "inner_circle_center_yz_mm": c0.round(7).tolist(),
            "nominal_centerline_radius_mm": 1.45,
            "nominal_wire_diameter_mm": 1.1,
        },
        "fixed_frames_root_m": guides,
        "envelopes": env,
        "slab_method": "Two parallel tangent walls; normal (cos roll,sin roll,0) in tool space. Translation allowed to the support-interval midpoint. Continuous all-roll maximum is the 2D convex-hull diameter, not the largest discrete roll sample. These are total widths/slack (per-wall half only when centered). No path, compliance, dynamic contact offset, organ access or anatomical all-poses claim.",
    }
    save(V / "geometry.json", report)
    print(
        "verified",
        report["visible_triangles"],
        n,
        report["proxy_triangles"],
        report["active_patch"],
        report["bend"],
    )
    print("working envelope", env["working_end_from_330mm"])
    print("seams", contacts)


if __name__ == "__main__":
    main()
