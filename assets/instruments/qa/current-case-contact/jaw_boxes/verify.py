"""Reconstruct the source, recertify serialized boxes, test witness feasibility and motion."""

from bounds import *
from argparse import ArgumentParser
import struct


def witness(m, B, E, M, angle):
    # Independent oracle: brute-force triangle distance + generalized winding number. For the box
    # union use explicit clamp-to-extents and Euclidean distance to the closest point in each box.
    c, h, r = unpack(B)

    def nearestbox(p):
        pt = np.array(p)
        q = [x + (R @ np.clip(R.T @ (pt - x), -d, d)) for x, d, R in zip(c, h, r)]
        return float(np.min(np.linalg.norm(pt - q, axis=1)))

    def surface(p):
        pt = np.array(p)
        cp, dist, _ = trimesh.proximity.closest_point_naive(m, pt[None, :])
        d = float(dist[0])
        a, b, c = np.moveaxis(m.triangles - pt, 1, 0)
        al, bl, cl = [np.linalg.norm(x, axis=1) for x in (a, b, c)]
        dot = lambda a, b: np.einsum("ij,ij->i", a, b)
        den = al * bl * cl + dot(a, b) * cl + dot(b, c) * al + dot(c, a) * bl
        w = float(np.arctan2(dot(a, np.cross(b, c)), den).sum() / (2 * np.pi))
        return d, w

    ep = E["witness_jaw_local_mm"]
    mp = M["witness_jaw_local_mm"]
    de, we = surface(ep)
    dm, wm = surface(mp)
    be = nearestbox(ep)
    bm = nearestbox(mp)
    assert (
        be < GUARD
        and abs(we) < 1e-6
        and abs(de - E["observed_lower_witness_mm"]) < GUARD
        and (dm < GUARD or abs(abs(wm) - 1) < 1e-6)
        and abs(bm - M["observed_lower_witness_mm"]) < GUARD
    )
    # Isometry proof covers every angle; numerical spot check additionally transforms the actual data.
    spot = []
    for a in np.linspace(0, angle, 5):
        q = Rotation.from_rotvec([np.deg2rad(a), 0, 0]).as_matrix()
        t = np.array([0, 0, 330.0])
        src = m.copy()
        T = np.eye(4)
        T[:3, :3] = q
        T[:3, 3] = t
        src.apply_transform(T)
        x = np.array(ep) @ q.T + t
        y = np.array(mp) @ q.T + t
        ew = float(Dist(src)(x)[0])
        mw = float(dboxes(y[None, :], (c @ q.T + t, h, q @ r))[0])
        assert abs(ew - de) < GUARD and abs(mw - bm) < GUARD
        spot.append(
            dict(x_deg=float(a), excess_witness_mm=ew, underreach_witness_mm=mw)
        )
    return dict(
        independent_witness_crosscheck=dict(
            excess_point_to_mesh_boundary_mm=de,
            excess_point_winding_number=we,
            excess_point_to_proxy_mm=be,
            miss_point_to_mesh_boundary_mm=dm,
            miss_point_winding_number=wm,
            miss_point_to_proxy_mm=bm,
        ),
        rigid_motion_spot_checks=spot,
    )


def measure(actual, k, s, B, frames, tol):
    n = IDS[k] + "_jaw_" + s
    g = json.loads(actual[20 : 20 + struct.unpack_from("<I", actual, 12)[0]])
    nd = next(x for x in g["nodes"] if x["name"] == n)
    assert (
        "skin" not in nd
        and not g.get("animations")
        and not any(p.get("targets") for p in g["meshes"][nd["mesh"]]["primitives"])
    )
    kids = list(nd.get("children", []))
    while kids:
        child = g["nodes"][kids.pop()]
        assert "mesh" not in child
        kids.extend(child.get("children", []))
    assert len(B) <= 5 and all(
        abs(np.linalg.norm(x["rotation_xyzw"]) - 1) < 1e-10 and min(x["size_m"]) > 0
        for x in B
    )
    m = jaw(actual, k, s)
    rng = frames[s + "_range_x_deg"]
    E = excess(m, B, tol)
    M = underreach(m, B, tol)
    flags = [x["numerical_upper_bound_mm"] <= 0.2 for x in (E, M)]
    metrics = dict(
        proxy_to_visual_excess=E,
        visual_to_proxy_underreach=M,
        both_directions_within_0p2_mm=all(flags),
        excess_within_0p2_mm=flags[0],
        underreach_within_0p2_mm=flags[1],
        **witness(m, B, E, M, rng[1])
    )
    if k == "G":
        metrics["fenestration"] = window(m, B)
        assert metrics["fenestration"]["blocked_area_mm2"] < 1e-8
    return dict(
        node=n,
        node_path=IDS[k] + "_root/" + n,
        root_from_node_rest_translation_m=[0, 0, 0.33],
        motion_about_local_x_deg=rng,
        rest_pose="open_loaded" if k == "C" else "closed",
        visual_welded_vertices=len(m.vertices),
        visual_triangles=len(m.faces),
        visual_bounds_in_node_mm=m.bounds.tolist(),
        visual_solid_volume_mm3=float(m.volume),
        watertight_positive_consistently_oriented_single_body=True,
        genus=(2 - int(m.euler_number)) // 2,
        boxes=B,
        validation=metrics,
    )


def seeds(k, s, seed):
    if k == "S":
        return [
            dict(id=p["proxy_node"])
            for p in seed["proxies"]
            if "jaw_" + s in p["visual_parent"]
        ]
    out = []
    for p in seed["proxies"]:
        if "jaw_" + s not in p.get("visual_parent", p.get("parent_node", "")):
            continue
        if k == "G":
            v = np.array(p["convex_vertices_m"])
        else:
            tr = p["visual_parent_from_proxy_mesh"]
            v = (
                Rotation.from_quat(tr["rotation_xyzw"]).apply(
                    np.array(p["vertices_mesh_local_m"]) * tr["scale"]
                )
                + tr["translation_m"]
            )
        out.append(
            dict(
                id=p["id"],
                prior_hull_bounds_in_node_mm=(
                    np.array([v.min(axis=0), v.max(axis=0)]) * 1000
                ).tolist(),
            )
        )
    return out


def current(root, k, variant, cache, output, tol):
    actual, source, seed, frames = inputs(root, k)
    jaws = []
    for s, sel in zip(["left", "right"], variant):
        if cache:
            init = "left" if k in "GC" else s
            p = json.loads(
                (cache / (k + init + str(sel) + "-refined.json")).read_text()
            )
            B = p["boxes"]
            if k in "GC" and s == "right":
                # A proper 180-deg rotation, not a handedness flip; still verify the actual right source.
                c, h, r = unpack(B)
                T = np.diag([-1.0, -1.0, 1.0])
                left = jaw(actual, k, "left")
                right = jaw(actual, k, "right")
                lc = left.triangles_center @ T.T
                assert cKDTree(right.triangles_center).query(lc)[0].max() < 1e-8
                for x, cc, rr in zip(B, c, r):
                    x["center_m"] = (T @ cc / 1000).tolist()
                    x["rotation_xyzw"] = (
                        Rotation.from_matrix(T @ rr).as_quat(canonical=True).tolist()
                    )
                    x["id"] = (
                        x["id"]
                        .replace("xpos", "TEMP")
                        .replace("xneg", "xpos")
                        .replace("TEMP", "xneg")
                    )
            for x in B:
                x["id"] = IDS[k] + "." + s + "." + x["id"]
        else:
            old = json.loads((output / (IDS[k] + ".json")).read_text())
            jold = old["jaws"][len(jaws)]
            B = jold["boxes"]
            sel = jold["fit_seed_variant"]
        j = measure(actual, k, s, B, frames, tol)
        j["fit_seed_variant"] = sel
        j["prior_convex_segment_seeds"] = seeds(k, s, seed)
        jaws.append(j)
    return dict(
        schema_version=1,
        tool=IDS[k],
        tool_ids=["grasper_L", "grasper_R"] if k == "G" else [IDS[k]],
        status=(
            "GEOMETRIC_TARGET_MET_OFFLINE_ONLY"
            if all(j["validation"]["both_directions_within_0p2_mm"] for j in jaws)
            else "REVIEW_ONLY_TARGET_NOT_MET"
        ),
        production_contact_data=False,
        runtime_enabled=False,
        coordinate_system="Moving visual jaw node LOCAL; right-handed glTF, +Y up; meters unless suffixed _mm. Centers relative to hinge; no root/tip/Unity offset. size_m = full local box dimensions XYZ; rotation_xyzw rotates box-local axes into jaw-local space. Union all five closed boxes per jaw, overlapping solids allowed.",
        metric="Directed Euclidean distance between two closed SOLIDS: excess=max(p in P) d(p,V), miss=max(v in V) d(v,P). Facial, edge, window, bore, interior and seam regions included. Values in mm. Numerical bounds guarded in float64; not exact arithmetic. No force, skin, tolerance inflation, activation rules or anatomy included.",
        motion="For every authored travel angle the same rigid transform acts on both solid sets; distance to a closed set and both maxima are invariant. Conditions: parent to this exact node with no second hinge offset, no nonuniform scale, skin or tissue deformation. Five pose checks corroborate, not the basis of the continuum bound.",
        target_each_direction_mm=0.2,
        comparison_tolerance_mm=tol,
        visual_lock=source,
        jaws=jaws,
    )


if __name__ == "__main__":
    ap = ArgumentParser()
    ap.add_argument("--repo", required=True)
    ap.add_argument("--directory", type=Path, default=Path(__file__).resolve().parent)
    ap.add_argument("--from-fit", type=Path)
    ap.add_argument("--tool", choices=["G", "C", "S", "all"], default="all")
    ap.add_argument("--variants", type=int, nargs=2)
    ap.add_argument("--tolerance", type=float, default=0.0004)
    o = ap.parse_args()
    for k in (IDS if o.tool == "all" else [o.tool]):
        target = o.directory / (IDS[k] + ".json")
        obj = current(
            o.repo, k, o.variants or [0, 0], o.from_fit, o.directory, o.tolerance
        )
        if o.from_fit:
            o.directory.mkdir(parents=True, exist_ok=True)
            target.write_text(json.dumps(obj, indent=2, allow_nan=False) + "\n")
        else:
            old = json.loads(target.read_text())
            assert (
                old["status"] == obj["status"]
                and old["visual_lock"] == obj["visual_lock"]
                and old["production_contact_data"] is False
                and old["runtime_enabled"] is False
            )
            for j, j0 in zip(obj["jaws"], old["jaws"]):
                assert (
                    j["node"] == j0["node"]
                    and j["boxes"] == j0["boxes"]
                    and j["validation"]["both_directions_within_0p2_mm"]
                    == j0["validation"]["both_directions_within_0p2_mm"]
                )
                for d in ("proxy_to_visual_excess", "visual_to_proxy_underreach"):
                    for f in ("numerical_lower_bound_mm", "numerical_upper_bound_mm"):
                        assert (
                            abs(j["validation"][d][f] - j0["validation"][d][f]) < 1e-6
                        ), (j["node"], d, f)
                if k == "G":
                    assert (
                        abs(
                            j["validation"]["fenestration"]["remaining_open_area_mm2"]
                            - j0["validation"]["fenestration"][
                                "remaining_open_area_mm2"
                            ]
                        )
                        < 1e-7
                    )
        for j in obj["jaws"]:
            V = j["validation"]
            print(
                j["node"],
                obj["status"],
                *[
                    tuple(
                        round(V[d][t], 6)
                        for t in (
                            "numerical_lower_bound_mm",
                            "numerical_upper_bound_mm",
                        )
                    )
                    for d in ("proxy_to_visual_excess", "visual_to_proxy_underreach")
                ],
                flush=True
            )
