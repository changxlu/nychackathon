"""Self-contained, authored-coordinate integration data and solid checks. All GLB
arrays are read directly; calculations here are in metres unless noted.
"""

import numpy as np
from scipy.spatial import ConvexHull
from shapely.geometry import Polygon
from shapely.ops import unary_union
import manifold3d as mf
from mesh_io import VIS, SPEC, V1, V1_ZIP, BRANCH, BASE, digest, require

CAP = "px_shaft_distal"
Q = [0, 0, 0, 1]
ZERO = [0, 0, 0]
ONE = [1, 1, 1]
STATIONS = {
    "distal": (0.0, 0.0224, "nose"),
    "heel": (0.0, 0.00410, "heel"),
    "mid_rail_xpos": (0.00168, 0.0134, "rail_xpos"),
    "mid_rail_xneg": (-0.00168, 0.0134, "rail_xneg"),
}
STATION_REFS = {
    k: {
        "jaw_local_point_m": [x, 0, z],
        "left_patch_id": "inner_left_" + suffix,
        "right_patch_id": "inner_right_" + suffix,
    }
    for k, (x, z, suffix) in STATIONS.items()
}


def unit(v):
    return v / np.linalg.norm(v, axis=-1, keepdims=True)


def solid(v, f):  # Manifold operations use mm, with float64 ingress/egress.
    s = mf.Manifold(mf.Mesh64(np.array(v * 1000, float), np.array(f, np.uint64)))
    require(s.status() == mf.Error.NoError, "invalid solid")
    return s


def sc_path(s):
    return {
        "scene_index": s.g["scene"],
        "scene_name": s.g["scenes"][s.g["scene"]].get("name"),
        "authored_root_path": s.path[s.root],
        "authored_world_node_path": s.path.get("world"),
        "nodes": [
            {
                "index": idx,
                "path": s.path[n],
                "parent_path": s.path[s.parent[n]] if s.parent[n] else None,
            }
            for n, idx in s.index.items()
        ],
    }


def glb_facts(v1, v2, visual):
    require(
        v1.g["nodes"] == v2.g["nodes"]
        and v1.g["scenes"] == v2.g["scenes"]
        and v1.g["meshes"] == v2.g["meshes"]
        and v1.g["materials"] == v2.g["materials"],
        "node, primitive, or material changed",
    )
    require(
        v1.root == v2.root == "grasper_proxy_reference" and visual.root == "grasper_root",
        "unexpected roots",
    )
    require(
        len(visual.index) == 11
        and len(v2.index) == 15
        and len(v2.mesh) == 11
        and len(visual.mesh) == 5,
        "node/mesh count",
    )
    for scene in (v1, v2, visual):
        for m in scene.mat.values():
            require(
                np.array_equal(m[:3, :3], np.eye(3)) and np.array_equal(m[3], [0, 0, 0, 1]),
                "unexpected rotation or scale",
            )
    for n in v2.mesh:
        require(np.array_equal(v2.mat[n], np.eye(4)), "mesh child transform")
        if n == CAP:
            vold = v1.mesh[n][0]
            vnew = v2.mesh[n][0]
            require(
                np.array_equal(vold.min(0), vnew.min(0))
                and np.array_equal(vold.max(0), vnew.max(0)),
                "shaft float32 extrema changed, including axial tips",
            )
            continue
        for k, raw in v1.raw[n].items():
            require(raw.tobytes() == v2.raw[n][k].tobytes(), f"changed jaw {n} {k}")
        for i in (v1.prim[n]["indices"], *v1.prim[n]["attributes"].values()):
            require(v1.g["accessors"][i] == v2.g["accessors"][i], "jaw accessor metadata")
    require(sum(len(f) for _, f in visual.mesh.values()) == 9008, "frozen visual triangle count")


def reference(spec, visual, proxy, v2hash):
    mm = {
        "schema_version": 2,
        "reference_type": "Offline attachment, collision-shape and surface-label reference; no authored gameplay or Unity components.",
        "intended_owner": "B-William",
        "tool_instance_ids": ["grasper_L", "grasper_R"],
        "branch_at_authoring": {
            "branch": BRANCH,
            "base_commit": BASE,
            "package_path": "assets/instruments/grasper/companion-v2",
        },
        "asset_fingerprints_sha256": {
            "accepted_visual_grasper_closed.glb": VIS,
            "frozen_v1_zip": V1_ZIP,
            "frozen_v1_proxy_reference.glb": V1,
            "proxy_spec.json": SPEC,
            "proxy_reference.glb": v2hash,
        },
        "frame": {
            "length_unit": "metre",
            "angle_unit": "degree",
            "rotation_representation": "unit quaternion, [x,y,z,w], dimensionless, local orientation relative to named parent; identity on all records. Patch geometry uses jaw axes, not a frame with normal as its Y axis.",
            "axes": "Authored RH glTF: +Y up, +Z distal, +X hinge; no Unity coordinate conversion has been applied.",
            "scale": [1, 1, 1],
            "rest_pose": "closed; both jaws pivot at local origin",
            "hinge_root_m": spec["pose"]["hinge_in_root_m"],
            "pose": "left +theta, right -theta about the local +X axis; 0 <= theta <= 25 degrees, included angle = 2*theta.",
        },
        "scene_path_rules": "Slash-joined glTF node names, from the selected GLB scene root. There is no authored world node in either pinned GLB; never prepend a loader-generated world, scene name or Unity instance object. The visual parent is the accepted target, not the attach_* carrier.",
        "scenes": {
            "accepted_visual": dict(semantic_instrument_root="grasper_root", **sc_path(visual)),
            "standalone_proxy": dict(
                semantic_reference_root="grasper_proxy_reference", **sc_path(proxy)
            ),
        },
        "semantics": {
            "body": "11 independent solid collision candidates; the bool is false for a whole solid, even if it carries an eligible patch. Do not hull either complete jaw.",
            "gold_patch": "8 zero-thickness finite face labels, never meshes, colliders, triggers or added nodes. is_gripping=true means eligible inward surface only; one hit is not a bilateral grasp. Test point, contact face, owner and into-gap normal in consistent coordinates.",
            "triangle_count": "For a body, authored GLB display triangles; for a gold patch, n-2 metadata triangles. Physical analytic capsule has no triangle count. Mesh-hull triangle counts here are offline triangulations, not Unity-cooked counts. Patch counts are never added to the GLB/physical budget.",
            "paths": "For metadata, proxy_scene_path and proxy_scene_parent_path are null because no patch node exists. binding_node_path is the real owning body. attached_*_path are expected integration paths only; neither original GLB is re-parented.",
            "centres": "Body local_center_m = nominal AABB midpoint; patch local_center_m = polygon area centroid. All local_size_m are axis-aligned extents, not half-extents. Coordinates already include their offsets; never translate mesh children by these centers.",
            "contact_normal": "Unit surface normal outward from material into the jaw gap (not an inward material normal). Transform with jaw rotation. Ignore smoothed vertex shading normals.",
        },
        "standalone_proxy_usage": "Optional diagnostic reference or collider input; never replace the accepted visual. Attach each carrier once to its named accepted visual parent at identity TRS. Use one native shaft capsule OR its diagnostic approximation, not both.",
        "carriers": [],
        "bodies": [],
        "gold_patches": [],
        "station_definitions": STATION_REFS,
        "tables": {
            "symmetric_pose_gaps": "geometry/pose_gaps.csv",
            "inverse_physical_opening": "geometry/inverse_gaps.csv",
            "offset_margins": "geometry/contact_offset_margins.csv",
            "offset_thresholds": "geometry/contact_offset_thresholds.csv",
            "numeric_verification": "geometry/verification.json",
            "method": "geometry/METHODS.md",
        },
    }
    for c in spec["carriers"]:
        n = c["name"]
        p = c["target_node"]
        require(
            proxy.parent[n] == proxy.root
            and visual.parent[p] == visual.root
            and np.array_equal(proxy.mat[n], visual.mat[p]),
            "carrier placement differs from target",
        )
        mm["carriers"].append(
            {
                "name": n,
                "proxy_scene_path": proxy.path[n],
                "proxy_scene_parent_path": proxy.path[proxy.parent[n]],
                "visual_parent_path": visual.path[p],
                "attached_carrier_path": visual.path[p] + "/" + n,
                "standalone_local_translation_m": proxy.mat[n][:3, 3].tolist(),
                "standalone_local_rotation_xyzw": Q,
                "standalone_local_scale": ONE,
                "attached_local_translation_m": ZERO,
                "attached_local_rotation_xyzw": Q,
                "attached_local_scale": ONE,
            }
        )
    bodies = {}
    polygons = {}
    qas = {}
    proxies = {}
    vis_s = {
        p: solid(*v)
        for p, v in visual.mesh.items()
        if p in {c["target_node"] for c in spec["carriers"]}
    }
    flags = {r["proxy_id"]: r["id"] for r in spec["contact_regions"]}
    # Shewchuk/Qhull work in mm for better-conditioned coordinates on the slender metals.
    for r in spec["proxies"]:
        n = r["id"]
        v, f = proxy.mesh[n]
        vf = v[f]
        parent = r["parent_node"]
        carrier = r["carrier_node"]
        require(proxy.parent[n] == carrier, "body parent")
        crpath = visual.path[parent] + "/" + carrier
        require(
            np.isfinite(v).all() and np.isfinite(proxy.raw[n]["NORMAL"]).all(), "nonfinite GLB data"
        )
        h = ConvexHull(v * 1000)
        t = vf - v.mean(axis=0)
        fns = np.cross(t[:, 1] - t[:, 0], t[:, 2] - t[:, 0])
        a = np.linalg.norm(fns, axis=1)
        require(a.min() > 1e-17, "degenerate mesh triangle")
        nface = fns / a[:, None]
        verts = v - v.mean(axis=0)
        max_out = float(np.max(nface @ verts.T - np.einsum("ij,ij->i", nface, t[:, 0])[:, None]))
        signed_vol = float(np.sum(np.einsum("ij,ij->i", t[:, 0], fns)) / 6)
        edges = np.vstack((f[:, [0, 1]], f[:, [1, 2]], f[:, [2, 0]]))
        eu, ec = np.unique(np.sort(edges, axis=1), axis=0, return_counts=True)
        require(
            np.all(ec == 2)
            and len(np.unique(edges, axis=0)) == len(edges)
            and len(v) - len(eu) + len(f) == 2,
            "not one oriented genus-zero mesh",
        )
        require(
            len(h.vertices) == len(v) and len(h.simplices) == len(f) < 255 and 0 < signed_vol,
            "hull extremes/budget/orientation",
        )
        hsolid = mf.Manifold.hull_points(v * 1000)
        raw = solid(v, f)
        require(hsolid.status() == mf.Error.NoError, "hull failure")
        # Comparing emitted surfaces with the *real*, fenestrated solid rather than its convex hull is essential.
        volumes = [abs((s - vis_s[parent]).volume()) for s in (raw, hsolid)]
        vol_err = abs(h.volume * 1e-9 - signed_vol)
        require(
            max_out < (1e-12 if n == CAP else 1e-9) and vol_err < 5e-16 and max(volumes) < 1e-6,
            "independent convexity/containment gate: " + n,
        )
        bb = np.vstack([v.min(0), v.max(0)])
        cap = n == CAP
        if cap:
            size = [2 * r["radius_m"], 2 * r["radius_m"], r["height_including_caps_m"]]
            center = r["center_m"]
            actual = raw
        else:
            size = r["bbox_size_xyz_m"]
            center = r["bbox_center_m"]
            nv = np.array(r["convex_vertices_m"])
            nvh = ConvexHull(nv * 1000)
            actual = mf.Manifold.hull_points(nv * 1000)
            require(
                len(nvh.vertices) == len(nv) == len(v)
                and len(nvh.simplices) == len(f)
                and float(np.max(np.abs(nv - v))) < 1e-9,
                "nominal vertex alignment",
            )
            require(
                actual.status() == mf.Error.NoError
                and abs((actual - vis_s[parent]).volume()) < 1e-6,
                "nominal native hull containment",
            )
        require(
            max(abs(bb.mean(0) - center)) < 5e-9 and max(abs(np.ptp(bb, axis=0) - size)) < 5e-9,
            "dimension drift",
        )
        b = {
            "id": n,
            "name": n,
            "shape_type": "analytic_capsule" if cap else "convex_hull",
            "record_type": "body",
            "visual_parent_path": visual.path[parent],
            "carrier": carrier,
            "carrier_scene_path": proxy.path[carrier],
            "proxy_scene_path": proxy.path[n],
            "proxy_scene_parent_path": proxy.path[carrier],
            "binding_node_path": proxy.path[n],
            "attached_carrier_path": crpath,
            "attached_body_path": crpath + "/" + n,
            "local_origin_translation_m": ZERO,
            "local_center_m": center,
            "center_definition": "AABB midpoint",
            "local_rotation_xyzw": Q,
            "local_size_m": size,
            "local_scale": ONE,
            "is_independent_collider": True,
            "is_gripping": False,
            "carries_gripping_patch": n in flags,
            "gold_patch_ids": [flags[n]] if n in flags else [],
            "role": r["role"],
            "triangle_count": len(f),
            "triangle_count_basis": (
                "standalone GLB display; no tessellation on native capsule"
                if cap
                else "standalone GLB display of one convex jaw solid"
            ),
            "native_collider_triangle_count": None if cap else len(nvh.simplices),
            "display_vertex_count": len(v),
            "gltf_mesh_index": proxy.g["nodes"][proxy.index[n]]["mesh"],
            "gltf_primitive_index": 0,
            "primitive_array_sha256": {k: digest(a.tobytes()) for k, a in proxy.raw[n].items()},
        }
        if cap:
            b["analytic_capsule"] = {
                k: r[k]
                for k in [
                    "center_m",
                    "axis_local",
                    "axis_index_xyz",
                    "radius_m",
                    "height_including_caps_m",
                    "sphere_centers_m",
                ]
            }
            b["analytic_capsule"]["axial_tip_z_m"] = [0.26545, 0.32545]
            b["display_recipe"] = (
                "16 azimuth sectors; cap latitudes 0/30/60 degrees and one unique pole at each end; diagnostic inscribed chord approximation, dimensions rounded to nearest float32."
            )
        else:
            b["convex_vertices_m"] = r["convex_vertices_m"]
            b["convex_definition"] = (
                "Convex hull of these target-local points; nominal v1 decimals, ordered one-to-one with GLB POSITION. No additional center translation or scale."
            )
        mm["bodies"].append(b)
        bodies[n] = b
        proxies[n] = hsolid
        qas[n] = {
            "authored_vertices": len(v),
            "authored_triangles": len(f),
            "independent_hull_vertices": len(h.vertices),
            "independent_hull_triangles": len(h.simplices),
            "all_finite_closed_oriented_genus_zero": True,
            "max_vertex_outside_own_triangle_plane_m": max(0.0, max_out),
            "raw_mesh_volume_m3": signed_vol,
            "independent_hull_volume_m3": h.volume * 1e-9,
            "abs_hull_minus_mesh_volume_m3": vol_err,
            "actual_display_bounds_m": bb.tolist(),
            "actual_display_size_m": np.ptp(bb, axis=0).tolist(),
            "display_minus_actual_visual_volume_mm3": volumes[0],
            "rebuilt_hull_minus_actual_visual_volume_mm3": volumes[1],
            "nominal_v1_point_hull_minus_visual_volume_mm3": (
                None if cap else abs((actual - vis_s[parent]).volume())
            ),
        }
    cap = spec["proxies"][0]
    require(cap["id"] == CAP, "shaft record order")
    A, B = np.array(cap["sphere_centers_m"])
    rad = cap["radius_m"]
    axis = np.array(cap["axis_local"])
    C = np.array(cap["center_m"])
    height = cap["height_including_caps_m"]
    require(
        np.allclose(
            [A, B],
            [C - axis * (height / 2 - rad), C + axis * (height / 2 - rad)],
            atol=1e-15,
            rtol=0,
        ),
        "capsule specification disagreement",
    )
    shaft = visual.mesh[cap["parent_node"]]
    hs = ConvexHull(shaft[0] * 1000)
    vs = vis_s[cap["parent_node"]]
    require(abs(vs.volume() - hs.volume) < 1e-6, "visual shaft not equal to its convex hull")
    n, d = hs.equations[:, :3], hs.equations[:, 3] * 0.001
    margin = -(np.maximum(n @ A, n @ B) + rad + d)
    require(margin.min() > 0, "analytic capsule protrudes through visual shaft")
    sh = {
        "analytic_capsule_visual_min_side_margin_m": float(margin[np.abs(n[:, 2]) < 0.5].min()),
        "analytic_capsule_visual_distal_plane_margin_m": float(margin[n[:, 2] > 0.99].min()),
        "analytic_capsule_visual_proximal_plane_margin_m": float(margin[n[:, 2] < -0.99].min()),
        "analytic_capsule_axial_tip_z_m": [A[2] - rad, B[2] + rad],
        "analytic_capsule_volume_m3": np.pi * rad**2 * (height - 2 * rad) + 4 * np.pi * rad**3 / 3,
    }
    cv, _ = proxy.mesh[CAP]
    sh["display_volume_shortfall_vs_analytic_percent"] = 100 * (
        1 - qas[CAP]["raw_mesh_volume_m3"] / sh["analytic_capsule_volume_m3"]
    )
    sh["display_axial_tip_residual_vs_nominal_m"] = [
        cv[:, 2].min() - (A[2] - rad),
        cv[:, 2].max() - (B[2] + rad),
    ]
    sh["display_vertices_max_outside_analytic_due_to_float32_m"] = max(
        0.0,
        float(
            np.max(
                np.linalg.norm(
                    cv - np.column_stack([np.zeros((len(cv), 2)), np.clip(cv[:, 2], A[2], B[2])]),
                    axis=1,
                )
                - rad
            )
        ),
    )
    # Surface loop handling: keep original order, identify original mesh TRIANGLES by geometric normal/plane, not shading normals.
    flat_v = {}
    patchqa = {}
    for r in spec["contact_regions"]:
        n = r["id"]
        owner = r["proxy_id"]
        b = bodies[owner]
        normal = np.array(r["inward_normal_local"])
        loop = np.array([[x, r["plane_y_m"], z] for x, z in r["polygon_xz_m"]])
        po = Polygon(loop[:, [0, 2]])
        polygons[n] = po
        require(
            po.is_valid
            and abs(po.convex_hull.area - po.area) < 1e-20
            and np.dot(unit(np.cross(loop, np.roll(loop, -1, axis=0)).sum(axis=0)), normal)
            > 1 - 1e-13,
            "patch loop invalid",
        )
        fan = np.array([(0, i, i + 1) for i in range(1, len(loop) - 1)])
        t = loop[fan]
        require(
            np.min(np.cross(t[:, 1] - t[:, 0], t[:, 2] - t[:, 0]) @ normal) > 0,
            "nonpositive metadata triangles",
        )
        parent = r["parent_node"]
        v, f = proxy.mesh[owner]
        t = v[f]
        flat = np.where(
            np.all(t[:, :, 1] == 0, axis=1)
            & (np.cross(t[:, 1] - t[:, 0], t[:, 2] - t[:, 0]) @ normal > 0)
        )[0]
        surface = unary_union([Polygon(t[i][:, [0, 2]]) for i in flat])
        if parent not in flat_v:
            vv, ff = visual.mesh[parent]
            tt = vv[ff]
            i = np.where(
                np.all(tt[:, :, 1] == 0, axis=1)
                & (np.cross(tt[:, 1] - tt[:, 0], tt[:, 2] - tt[:, 0]) @ normal > 0)
            )[0]
            flat_v[parent] = unary_union([Polygon(tt[j][:, [0, 2]]) for j in i])
        require(
            len(flat) == len(fan)
            and po.symmetric_difference(surface).area < 5e-12
            and po.difference(flat_v[parent]).area < 5e-12,
            "metadata not on physical face",
        )
        co = np.array([po.centroid.x, 0, po.centroid.y])
        require(
            max(abs(np.ptp(loop, axis=0) - r["bbox_size_xyz_m"])) < 2e-10
            and max(abs((loop.min(0) + loop.max(0)) / 2 - r["bbox_center_m"])) < 2e-10,
            "patch AABB",
        )
        require(
            max(abs(co - r["centroid_m"])) < 1e-10 and abs(po.area * 1e6 - r["area_mm2"]) < 1e-6,
            "patch area/centroid",
        )
        m = {
            "id": n,
            "name": n,
            "shape_type": "planar_convex_polygon",
            "record_type": "gold_patch",
            "visual_parent_path": b["visual_parent_path"],
            "carrier": b["carrier"],
            "carrier_scene_path": b["carrier_scene_path"],
            "proxy_scene_path": None,
            "proxy_scene_parent_path": None,
            "binding_node_path": b["proxy_scene_path"],
            "attached_carrier_path": b["attached_carrier_path"],
            "attached_body_path": b["attached_body_path"],
            "body_id": owner,
            "local_origin_translation_m": ZERO,
            "local_center_m": r["centroid_m"],
            "center_definition": "polygon area centroid",
            "local_rotation_xyzw": Q,
            "local_size_m": r["bbox_size_xyz_m"],
            "aabb_center_m": r["bbox_center_m"],
            "local_scale": ONE,
            "is_gripping": True,
            "is_independent_collider": False,
            "triangle_count": len(fan),
            "triangle_count_basis": "n-2 non-overlapping metadata triangles, zero GLB triangles added",
            "native_collider_triangle_count": None,
            "area_m2": r["area_mm2"] * 1e-6,
            "plane_y_m": r["plane_y_m"],
            "normal_into_gap_local": r["inward_normal_local"],
            "polygon_loop_local_m": loop.tolist(),
            "metadata_fan_indices": fan.tolist(),
            "owning_primitive_planar_triangle_indices": flat.tolist(),
            "indexing": "Zero-based. Fan indices address polygon_loop_local_m. Primitive triangle indices address only the owning standalone GLB primitive; not Unity-cooked contact face IDs.",
        }
        mm["gold_patches"].append(m)
        patchqa[n] = {
            "body_triangle_count": len(flat),
            "metadata_triangle_count": len(fan),
            "polygon_area_mm2": po.area * 1e6,
            "proxy_face_symmetric_difference_mm2": po.symmetric_difference(surface).area * 1e6,
            "label_outside_visual_flat_mm2": po.difference(flat_v[parent]).area * 1e6,
        }
    require(
        sum(b["is_gripping"] for b in mm["bodies"]) == 0
        and len(mm["bodies"]) == 11
        and len(mm["gold_patches"]) == 8
        and sum(p["triangle_count"] for p in mm["gold_patches"]) == 42,
        "record/flag counts",
    )
    mm["counts"] = {
        "independent_colliders": 11,
        "native_capsules": 1,
        "jaw_convex_mesh_colliders": 10,
        "gold_patches": 8,
        "metadata_triangles_not_in_glb": 42,
        "glb_display_triangles": sum(b["triangle_count"] for b in bodies.values()),
        "jaw_glb_triangles": sum(b["triangle_count"] for n, b in bodies.items() if n != CAP),
        "largest_display_triangles": 192,
        "largest_native_mesh_collider_triangles": 76,
    }
    require(
        mm["counts"]["glb_display_triangles"] == 664
        and max(b["triangle_count"] for b in bodies.values()) == 192
        and max(b["native_collider_triangle_count"] or 0 for b in bodies.values()) == 76,
        "display vs physics budgets",
    )
    return mm, {"body_checks": qas, "patch_checks": patchqa, "shaft": sh}, proxies, polygons
