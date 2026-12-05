#!/usr/bin/env python3
"""Build/verify six frames and analytic mesh evidence from the shipped GLB; no CAD, network or prototype required.
Usage: python measure_visual.py [--asset ../.. /clip_applier.glb] [--write] (default compares against sidecars).
"""

import argparse, math, hashlib, json
from itertools import combinations
from pathlib import Path
import trimesh
from clip_mesh import *

P = "clip_applier_"
KEY = lambda k: P + k
I = [0.0, 0.0, 0.0, 1.0]
B = {"+" + a: np.eye(3)[i] for i, a in enumerate("XYZ")}


def unit(v):
    return np.asarray(v) / np.linalg.norm(v)


def weld_mm(v, faces):
    u, idx = np.unique(v * 1000.0, axis=0, return_inverse=True)
    return trimesh.Trimesh(u, idx[faces], process=False)


def metrics(v, f):
    m = weld_mm(v, f)
    a = m.area_faces
    assert (
        m.is_watertight
        and m.is_winding_consistent
        and m.is_volume
        and m.body_count == 1
        and np.min(a) > 1.0e-9
    )
    return {
        "triangles": len(f),
        "gltf_attribute_vertices": len(v),
        "unique_positions": len(m.vertices),
        "body_count": int(m.body_count),
        "watertight_exact_position_weld": True,
        "winding_consistent": True,
        "min_triangle_area_mm2": float(a.min()),
        "mesh_volume_mm3": float(m.volume),
        "bounds_root_m": [v.min(0), v.max(0)],
    }


def angle_data(ps):
    allbeds = {}
    for tail, sgn in [("jaw_left", 1), ("jaw_right", -1)]:
        e = ps[KEY(tail)]
        v = e["position"]
        f = e["faces"]
        tv = v[f]
        ids = np.flatnonzero(
            np.max(abs(sgn * tv[:, :, 1] - 0.18 * tv[:, :, 2] - 0.00016), axis=1)
            < 1.0e-8
        )
        assert tuple(ids) == (56, 57, 58, 59)
        bv = np.unique(tv[ids].reshape(-1, 3), axis=0)
        assert np.linalg.matrix_rank(bv - bv.mean(0), tol=1e-8) == 2
        slope, inter = np.linalg.lstsq(
            np.c_[bv[:, 2], np.ones(len(bv))], bv[:, 1], rcond=None
        )[0]
        open_ang = math.degrees(math.atan(slope))
        cz = rx(sgn * 7.5) @ np.array([0.0, slope, 1.0])
        full = math.degrees(math.atan2(cz[1], cz[2]))
        assert (
            abs(abs(open_ang) - math.degrees(math.atan(0.18))) < 0.00015
            and abs(open_ang - full - sgn * 7.5) < 1e-8
        )
        allbeds[tail] = {
            "open_bed_pitch_deg": open_ang,
            "full_stroke_bed_pitch_deg": full,
            "linear_slope_dy_dz_open": slope,
            "open_intercept_jaw_local_m": inter,
            "indexed_triangles_zero_based": list(ids),
            "triangle_scope": "Flat central clip seat only; not the outer lips, tang, tip chamfer, tissue target or full jaw.",
        }
    l = allbeds["jaw_left"]
    r = allbeds["jaw_right"]
    return {
        "definition": "Included angle between distal unit tangents of the two flat seat planes, in the median YZ section. Signed pitch = atan2(tangent.y, tangent.z); it is not the angle at the rounded bight, a tip bevel or a cutting angle. There is no cutting blade.",
        **allbeds,
        "included_open_deg": l["open_bed_pitch_deg"] - r["open_bed_pitch_deg"],
        "included_full_stroke_deg": l["full_stroke_bed_pitch_deg"]
        - r["full_stroke_bed_pitch_deg"],
        "relative_angular_travel_deg": 15.0,
        "travel_per_jaw_deg": 7.5,
    }


def jaw_nose(ps, c):
    refs = {}
    points = []
    yz = []
    for tail in ["jaw_left", "jaw_right"]:
        k = KEY(tail)
        v, n, f = posed(ps, k, c)
        mx = v[:, 2].max()
        rows = np.flatnonzero(abs(v[:, 2] - mx) < 1.0e-9)
        hist = np.unique(v[rows], axis=0)
        mid = (hist.min(0) + hist.max(0)) / 2
        points.append(mid)
        e = ps[k]
        refs[k] = {
            "zero_based_position_accessor_row": int(rows[0]),
            "representative_vertex_jaw_local_m": e["position"][rows[0]],
            "root_y_minmax_at_axial_max_m": [
                float(hist[:, 1].min()),
                float(hist[:, 1].max()),
            ],
            "distal_plane_z_root_m": mx,
            "nose_edge_midpoint_root_m": mid,
        }
    mid = np.mean(np.array(points), 0)
    assert abs(mid[0]) + abs(mid[1]) < 2.0e-9
    return {
        "closure": c,
        "position_root_m": mid,
        "pair_witnesses": refs,
        "definition": "Maximum +Z plane of each posed jaw; take its transverse width midpoint, then the midpoint between the two jaws. Reach datum on the axis, often in air; not an eligible face, an inner clip tip or a point that rotates with a single jaw.",
    }


def shaft_dims(ps):
    e = ps[KEY("shaft")]
    v = e["position"]
    r = np.linalg.norm(v[:, :2], axis=1)
    nom = 0.0025
    mask = abs(r - nom) < 1e-8
    zs = np.unique(v[mask, 2])
    assert len(zs) == 2
    lo, hi = zs
    rings = [np.unique(v[(v[:, 2] == z) & mask, :2], axis=0) for z in zs]
    assert np.array_equal(*rings) and len(rings[0]) >= 25
    join = e["faces"][
        np.isin(v[e["faces"], 2], zs).all(1) & (np.ptp(v[e["faces"], 2], axis=1) > 0.3)
    ]
    assert len(join) == 2 * len(rings[0])
    reach = e["position"]
    housingx = np.ptp(reach[:, 0])
    return {
        "straight_station_interval_m": [lo, hi],
        "straight_span_m": hi - lo,
        "default_station_m": (hi + lo) / 2,
        "mesh_vertex_ring_radius_range_m": [r[mask].min(), r[mask].max()],
        "straight_mesh_diameter_across_x_m": np.ptp(rings[0][:, 0]),
        "housing_max_diameter_across_x_m": housingx,
        "ring_vertices_at_each_end": len(rings[0]),
        "through_span_side_triangles": len(join),
        "method": "Matching x,y vertex rings near r=0.0025 m joined by axial side triangles. Taper/fork excluded. Cross-component handle overlap at junction is not a physical trocar datum.",
    }


def grip(ps):
    e = ps[KEY("handle")]
    m = weld_mm(e["position"] + e["origin"], e["faces"])
    loops = m.section(plane_normal=[1, 0, 0], plane_origin=[0, 0, 0]).discrete
    assert len(loops) == 3
    holes = sorted(
        loops,
        key=lambda p: abs(0.5 * np.sum(p[:-1, 1] * p[1:, 2] - p[1:, 1] * p[:-1, 2])),
    )[:2]
    yz = min((p[:, 1:] for p in holes), key=lambda p: np.mean(p[:, 1]))
    assert np.linalg.norm(yz[0] - yz[-1]) < 1e-5
    cum = np.r_[0, np.cumsum(np.linalg.norm(np.diff(yz, axis=0), axis=1))]
    si = np.linspace(0, cum[-1], 4096, endpoint=False)
    p = np.column_stack([np.interp(si, cum, yz[:, i]) for i in [0, 1]])
    val, vec = np.linalg.eigh(np.cov(p.T))
    u = vec[:, -1]
    u *= np.sign(u[0])
    theta = math.degrees(math.atan2(u[1], u[0]))
    q = qx(theta)
    axes = {"+" + a: rx(theta)[:, i] for i, a in enumerate("XYZ")}
    mid = (yz.min(0) + yz.max(0)) / 2
    assert abs(theta + 17) < 0.5 and np.linalg.norm(mid - [-48, -54]) < 0.15
    return {
        "position_root_m": [0.0, mid[0] / 1000, mid[1] / 1000],
        "rotation_local_to_root_xyzw": q,
        "basis_root": axes,
        "fit_angle_x_deg": theta,
        "yz_slice_aabb_m": [yz.min(0) / 1000, yz.max(0) / 1000],
        "reference": "Slice the actual handle mesh in the x=0 median plane, discard the external loop and select the most proximal of the two apertures. Origin is its yz bounding-box centre; +Y is the dominant PCA direction of 4096 equal-arc boundary samples, flipped toward tool +Y. +X is the aperture plane normal toward +root X; +Z = +X × +Y. Cad nominal centre [0,-0.048,-0.054] m, tilt about X −17°; mesh-fit registration is used here.",
    }


def clip_witness(ps, c):
    e = ps[KEY("clip")]
    v, n, f = posed(ps, KEY("clip"), c)
    base = e["position"]
    mask = abs(base[:, 2] - base[:, 2].max()) < 1e-9
    end = np.unique(v[mask], axis=0)
    yabs = abs(end[:, 1])
    ins = end[abs(yabs - yabs.min()) < 1e-9]
    out = end[abs(yabs - yabs.max()) < 1e-9]
    gap = np.ptp(ins[:, 1])
    return {
        "closure": c,
        "Formed_weight_gltf": c,
        "paired_inner_distal_vertices_vertical_separation_m": gap,
        "paired_inner_distal_vertices_z_root_m": ins[0, 2],
        "outermost_tip_vertex_reach_z_root_m": out[:, 2].max(),
        "clip_max_width_across_x_m": np.ptp(v[:, 0]),
        "clip_mesh_volume_mm3": weld_mm(v, f).volume,
        "definition": "Track the two inner-edge rows of the original distal end cap, not each jaw nose or the global minimum distance across the connected U-shaped clip.",
    }


def plane_residuals(ps, angles):
    k = KEY("clip")
    e = ps[k]
    raw = posed(ps, k, 0.0)[0]
    result = []
    for short, sgn in [("jaw_left", 1), ("jaw_right", -1)]:
        a = angles[short]
        pivot = ps[KEY(short)]["origin"]
        slope = a["linear_slope_dy_dz_open"]
        off = a["open_intercept_jaw_local_m"]
        N = unit([0.0, sgn, -sgn * slope])
        p0 = np.array([0, off, 0])
        d0 = (raw - pivot - p0) @ N
        eligible = (abs(d0) < 2e-8) & (raw[:, 2] - e["origin"][2] > 0.001265)
        sel = np.flatnonzero(eligible)
        assert len(sel) > 3
        scan = []
        for c in np.linspace(0, 1, 101):
            r = rx(sgn * 7.5 * c)
            pc = posed(ps, k, c)[0][sel]
            d = (pc - pivot - (r @ p0)) @ (r @ N)
            scan.append([c, d.min(), d.max()])
        arr = np.array(scan)
        i = np.unravel_index(abs(arr[:, 1:]).argmax(), arr[:, 1:].shape)[0]
        result.append(
            {
                "parent": KEY(short),
                "straight_arm_witness_rows": sel.tolist(),
                "signed_convention": "Positive points into the jaw bed; negative is distance away, toward the median plane. Evaluation at outer corner vertices, not the whole solid.",
                "samples": 101,
                "max_abs_residual_m": abs(arr[:, 1:]).max(),
                "signed_range_over_scan_m": [arr[:, 1].min(), arr[:, 2].max()],
                "worst_sample_closure": arr[i, 0],
                "open_signed_range_m": arr[0, 1:],
                "full_stroke_signed_range_m": arr[-1, 1:],
            }
        )
    return result


def sample_intersections(ps):
    out = []
    for c in (0.0, 0.25, 0.5, 0.75, 1.0):
        parts = {k: (*posed(ps, k, c)[::2],) for k in ps}
        for a, k in combinations(ps, 2):
            v, f = parts[a]
            q, h = parts[k]
            origin = [
                0,
                0,
                0.33 if not (a.endswith("handle") or k.endswith("handle")) else 0.0,
            ]
            x = weld_mm(v - origin, f)
            y = weld_mm(q - origin, h)
            if np.any(x.bounds[1] < y.bounds[0]) or np.any(y.bounds[1] < x.bounds[0]):
                vol = 0.0
            else:
                inter = trimesh.boolean.intersection([x, y], engine="manifold")
                with np.errstate(invalid="ignore", divide="ignore"):
                    vol = float(abs(inter.volume)) if len(inter.faces) else 0.0
            out.append({"closure": c, "parts": [a, k], "intersection_mm3": vol})
    return out


def build(file):
    j, b = read(file)
    ps = primitives(j, b)
    p, o = tree(j)
    assert set(ps) == {
        KEY(k) for k in ("shaft", "jaw_left", "jaw_right", "hinge", "handle", "clip")
    }
    assert (
        len(p) == 8
        and p[ROOT] is None
        and p[KEY("clip")] == KEY("clip_mount")
        and p[KEY("clip_mount")] == ROOT
    )
    h = sha(file)
    pivot = o[KEY("hinge")]
    assert np.array_equal(pivot, [0, 0, 0.33])
    gf = grip(ps)
    st = shaft_dims(ps)
    angles = angle_data(ps)
    open_tip = jaw_nose(ps, 0.0)
    full_tip = jaw_nose(ps, 1.0)
    co = clip_witness(ps, 0.0)
    cf = clip_witness(ps, 1.0)
    t0 = st["default_station_m"]
    mount = KEY("clip_mount")
    tip = KEY("tip_ref_closed")
    sha_axis = KEY("shaft_axis_origin")
    troc = KEY("trocar_pivot")
    gr = KEY("vr_grip")
    relations = {
        k: (ROOT + "/" + k)
        for k in [KEY("jaw_left"), KEY("jaw_right"), mount, KEY("shaft"), KEY("handle")]
    }

    def rec(name, role, pos, source, mount_how, *, quat=I, basis=B, **k):
        return {
            "name": name,
            "role": role,
            "source_node_path": source,
            "position_root_m": pos,
            "rotation_local_to_root_xyzw": quat,
            "basis_root": basis,
            "mount_instructions": mount_how,
            **k,
        }

    frames = [
        rec(
            tip,
            "closed_tip_point",
            full_tip["position_root_m"],
            None,
            "Make an optional non-colliding child of the root at the supplied fixed transform. This is a reach reference only for closure=1; use the distinct open witness or re-evaluate max-Z vertices for other poses.",
            pose="full_stroke / closure=1",
        ),
        rec(
            sha_axis,
            "shaft_axis",
            o[KEY("shaft")],
            None,
            "Use the co-located shaft-node origin and +Z or create this identity child of root; never apply the offset twice.",
            coincident_visual_node=relations[KEY("shaft")],
            axis_local=[0, 0, 1],
        ),
    ]
    for short, sgn in [("jaw_left", 1), ("jaw_right", -1)]:
        k = KEY(short)
        e = ps[k]
        assert p[k] == ROOT and np.array_equal(o[k], pivot)
        a = angles[short]
        x = np.unique(e["position"][e["position"][:, 2] < 0.0003, 0])
        assert len(x) == 2 and ((x * sgn) < 0.0).all()
        frames.append(
            rec(
                k,
                ("left" if sgn == 1 else "right") + "_jaw_pivot",
                o[k],
                relations[k],
                "Bind the EXISTING root child; its local origin is already the pin centre. Set q_rest times axis-angle(+X, closure_sign × 7.5° × c), as an absolute command. Do not add a second 330 mm offset or recenter its mesh.",
                joint={
                    "axis_local": [1, 0, 0],
                    "axis_root_open": [1, 0, 0],
                    "rest_angle_deg": 0,
                    "command_magnitude_range_deg": [0.0, 7.5],
                    "signed_min_deg": min(0, sgn * 7.5),
                    "signed_max_deg": max(0, sgn * 7.5),
                    "closure_sign": sgn,
                    "open_to_full_signed_deg": [0.0, sgn * 7.5],
                    "rotation_local_to_root_at_full_xyzw": qx(sgn * 7.5),
                    "tang_x_range_jaw_local_m": x,
                    "upper_or_lower": "upper" if sgn == 1 else "lower",
                    "full_stroke_bed_pitch_deg": a["full_stroke_bed_pitch_deg"],
                },
            )
        )
    frames += [
        rec(
            troc,
            "default_trocar_point",
            [0.0, 0.0, t0],
            None,
            "Sidecar only. Seed the virtual port station at the midpoint of the straight shaft; at runtime use the current scenario port in root coordinates (see trocar_kinematics). Never parent a fixed scene port to this moving tool.",
            pose="default station; not anatomy",
        ),
        rec(
            gr,
            "handle_grip",
            gf["position_root_m"],
            None,
            "Add this local transform once under the root (or handle, whose open transform is identity). Calibrate a separate device-to-grip offset; solve T_world_root = T_world_grip · inverse(T_root_grip). This registration point is inside the proximal handle aperture, not on its surface.",
            quat=gf["rotation_local_to_root_xyzw"],
            basis=gf["basis_root"],
            fit=gf["reference"],
        ),
    ]
    sckt = rec(
        mount,
        "detachable_clip_socket",
        o[mount],
        relations[mount],
        "Use the existing root child; instantiate/reload a fresh clip with identity local TRS beneath it. The authored scene already has one loaded. Do not add the mount offset again.",
    )
    sckt.update(
        {
            "child_path": relations[mount] + "/" + KEY("clip"),
            "child_local_position_m": [0, 0, 0],
            "child_local_rotation_xyzw": I,
            "child_local_scale": [1, 1, 1],
            "mesh_target": "Formed",
            "loaded": co,
            "formed": cf,
            "release": "Example only: on one already-authorized deployment event, latch weight 1, reparent only the clip to the scenario anchor preserving its world pose; stop tool-driven transform/weight updates. Reopening or reloading must not move the released instance. Clip-seat alignment is not a tissue hit.",
        }
    )
    fr = {
        "schema_version": 1,
        "asset": file.name,
        "asset_sha256": h,
        "reference_root": ROOT,
        "coordinate_system": "Right-handed glTF; position_root_m in metres; unit rotation_local_to_root_xyzw represents frame local to root. Basis columns in root coordinates; +X transverse, +Y up, +Z distal unless noted; scale one. Importer performs handedness conversion once.",
        "rest_pose": "Open and loaded; embedded jaw rotations are identity, with open pitches in geometry. All primary frames use authored reference orientation except the geometry-fitted VR grip; the fixed tip datum is explicitly evaluated at full stroke.",
        "frame_count": len(frames),
        "frames": frames,
        "tip_witnesses": {"open": open_tip, "full_stroke": full_tip},
        "clip_socket": sckt,
        "closure_kinematics": {
            "c_range": [0, 1],
            "command": "Absolute from open at c=0; 7.5*c degrees per jaw with left positive and right negative about their local +X; Formed = c in glTF and stock glTFast 6.21.0 (one blendshape frame at weight 1). For a different loader first inspect its imported full-frame weight. No baked animation.",
            "seat_angles": angles,
            "scope": "The full-stroke residual angle is not zero. No cutting blade, force, plastic-deformation, tissue contact or deployment test is implied.",
        },
        "trocar_kinematics": {
            **st,
            "dynamic_station": "u = transpose(R_world_root) * (P_world_port − t_world_root); s=u.z, local axis projection=(0,0,s). Check transverse residual norm(u.xy) against an application-defined bound. Reject out-of-span s; do not silently clamp. For fixed coaxial port and positive distal tool insertion Δi, s=s0−Δi.",
            "scope": "Geometric station only. Ø6.70 mm distal housing is larger than Ø5 mm; no 5 mm port passage or validity of an anatomical port is claimed.",
        },
        "grip_fit": gf,
        "geometry_validation": "visual/mesh_audit.json",
    }
    for f in frames + [sckt]:
        q = np.array(f["rotation_local_to_root_xyzw"])
        D = np.array(list(f["basis_root"].values())).T
        assert (
            abs(np.linalg.norm(q) - 1) < 1e-10
            and np.allclose(D.T @ D, np.eye(3))
            and abs(np.linalg.det(D) - 1) < 1e-10
            and np.allclose(D, rx(2 * math.degrees(math.atan2(q[0], q[3]))))
        )
    assert not j.get("animations") and not j.get("skins") and not j.get("textures")
    parts = []
    destnorm = None
    for name, e in ps.items():
        v, n, f = posed(ps, name, 0.0)
        md = e["material"]
        pbr = md["pbrMetallicRoughness"]
        assert (
            md["name"] == name + "_surface"
            and md["alphaMode"] == "OPAQUE"
            and md["doubleSided"] is False
            and len(pbr["baseColorFactor"]) == 4
            and pbr["baseColorFactor"][3] == 1
        )
        err = np.max(abs(np.linalg.norm(n, axis=1) - 1))
        assert err < 1e-6
        parts.append(
            {
                "name": name,
                "parent": p[name],
                "material": md,
                "primitives_per_instance": 1,
                "normal_max_length_error": err,
                **metrics(v, f),
            }
        )
        if e["morph_normal"] is not None:
            assert (
                name == KEY("clip")
                and e["mesh"]["extras"]["targetNames"] == ["Formed"]
                and e["mesh"]["weights"] == [0.0]
            )
            destnorm = float(
                np.max(abs(np.linalg.norm(e["normal"] + e["morph_normal"], axis=1) - 1))
            )
            assert destnorm < 1e-6
    v, _, f = posed(ps, KEY("clip"), 1)
    formed = metrics(v, f)
    tri = sum(x["triangles"] for x in parts)
    assert tri == 5586 and tri <= 9008
    # Single planar tip face angle in the middle strip, not an instrument cutting angle.
    e = ps[KEY("jaw_left")]
    ref = e["position"][e["faces"][96]]
    refpts = np.unique(ref[:, 1:], axis=0)
    diff = np.diff(refpts, axis=0)[0]
    tipbevel = math.degrees(math.atan2(diff[0], diff[1]))
    assert 25 < tipbevel < 30
    count = sum(x["gltf_attribute_vertices"] for x in parts)
    pairs = sample_intersections(ps)
    residuals = plane_residuals(ps, angles)
    audit = {
        "asset": file.name,
        "sha256": h,
        "size_bytes": file.stat().st_size,
        "bin_sha256": hashlib.sha256(b).hexdigest(),
        "bin_size_bytes": len(b),
        "accessors": len(j["accessors"]),
        "buffer_views": len(j["bufferViews"]),
        "nodes_visible_scene": len(j["nodes"]),
        "meshes": len(ps),
        "materials": len(j["materials"]),
        "submeshes_indexed_primitives": 6,
        "primitives_per_base_pass": 6,
        "per_instance_triangles": tri,
        "attribute_vertices": count,
        "comparison_budget_triangles": 9008,
        "lod_required": False,
        "camera_count": 0,
        "animation_tracks": 0,
        "units": "metres unless suffixed",
        "parts": parts,
        "clip_formed": formed,
        "morph_normal_max_endpoint_length_error": destnorm,
        "mesh_position_or_normal_repairs": 0,
        "nose_reach": fr["tip_witnesses"],
        "shaft": st,
        "closure_seat_angles": angles,
        "upper_median_tip_lead_in": {
            "primitive_face_zero_based": 96,
            "angle_from_distal_axis_to_lead_in_open_deg": tipbevel,
            "angle_from_distal_axis_to_lead_in_full_deg": tipbevel - 7.5,
            "scope": "Local central nose chamfer in the side section, not the flat seat, a cutting blade, or final aperture.",
        },
        "clip_endpoints": {"loaded": co, "formed": cf},
        "straight_arm_to_moving_bed_signed_distances": residuals,
        "sample_pair_intersections_mm3": pairs,
        "pair_intersection_method": "Fifteen visible-part pairs at five symmetric closures. Exact-position weld, trimesh + Manifold float booleans in mm with origin near the geometry; not a continuous test, contact solver, CAD tolerance or collider verification. Tiny positive/sliver values on coincident clip-seat faces are not proof of mechanical penetration. Fixed handle/shaft retain a small tessellated union overlap at the static coupling; no moving joint there.",
        "clip_morph_scope": "Topologically valid both endpoints; the approximate formed band is not incompressible and endpoints retain an opening. Do not infer force, duct closure or material physics.",
        "render_scope": "6 primitive submissions if each primitive is drawn once in one base pass. Unity batching, draw calls, shadows, XR FPS, import, tissue behaviour and runtime deliberately untested.",
    }
    return fr, audit


if __name__ == "__main__":
    arg = argparse.ArgumentParser(description=__doc__)
    arg.add_argument("--asset", type=Path, default=DEFAULT)
    arg.add_argument("--write", action="store_true")
    a = arg.parse_args()
    fr, au = build(a.asset)
    print(
        "frames",
        len(fr["frames"]),
        "triangles",
        au["per_instance_triangles"],
        "SHA256",
        au["sha256"],
    )
    for path, obj in [
        (HERE.parent / "clip_applier_frames.json", fr),
        (HERE / "mesh_audit.json", au),
    ]:
        if a.write:
            dump(path, obj)
        else:
            assert json.loads(path.read_text()) == packed(
                obj
            ), f"Measurements differ: {path}"
