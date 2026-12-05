"""Independent per-angle transforms and finite checks on the 16 previously retained placements."""

import numpy as np
import manifold3d as md


def prepare(A, visual, spec):
    # Reuse frozen hull/patch definitions and their checked original witnesses; unpose the
    # accepted open jaw solids to remove their +/-25 degrees before applying trial angle.
    _, bodies, _, _, _, samples = A.prepare_tool(visual, spec)
    closed = [
        b.rotate([(-25 if i == 0 else 25), 0, 0]) if i < 2 else b
        for i, b in enumerate(bodies)
    ]
    return closed, samples


def recheck(A, template, sec, G, L, closed, samples):
    B = np.array(template["basis_columns_tool_XYZ_in_case"])
    H0 = np.array(template["hinge_case_xyz_mm"])
    assert (
        np.allclose(B.T @ B, np.eye(3), atol=1e-10) and np.linalg.det(B) > 0.999999999
    )
    locale = template["scope"] == "local_margin"
    points = sec.reshape(-1, 3)
    res = []
    for angle in np.arange(0.0, 25.0001, 0.25):
        t = np.radians(float(angle))
        si = np.sin(t)
        co = np.cos(t)
        H = (
            H0.copy()
            if not locale
            else H0 + B[:, 2] * (22.1 * (np.cos(np.radians(25)) - co))
        )
        T = A.tf(B, H)
        row = dict(angle_deg=angle)
        res.append(row)
        if not locale:
            yz = (points - H) @ B[:, 1:]
            slack = min(
                yz[:, 1].min() - 2.8 * co,
                22.765 * co - yz[:, 1].max(),
                (yz[:, 1] * np.tan(t) - abs(yz[:, 0])).min(),
            )
            row["whole_plane_margin_mm"] = float(slack)
            if slack < -1e-8:
                row["status"] = "whole_plane_not_contained"
                continue
        witnesses = []
        for name, x, z in samples:
            l = H + B @ np.array([x, -z * si, z * co])
            r = H + B @ np.array([x, z * si, z * co])
            hit = G.ray_cast(l, r) if angle else []
            if (
                len(hit) != 2
                or np.dot(hit[0].normal, B[:, 1]) >= 0
                or np.dot(hit[1].normal, B[:, 1]) <= 0
            ):
                continue
            i, j = np.array(hit[0].position), np.array(hit[1].position)
            d = np.linalg.norm(i - l)
            w = np.linalg.norm(j - i)
            e = np.linalg.norm(r - j)
            if min(d, w, e) <= 0.0001:
                continue
            assert abs(d + w + e - 2 * z * si) < 1e-7
            witnesses.append(
                dict(
                    patch_pair=name,
                    local_x_mm=x,
                    local_z_mm=z,
                    chord_mm=w,
                    left_gap_mm=d,
                    right_gap_mm=e,
                )
            )
        row["anchored_22p1_nose_witness"] = any(
            w["patch_pair"] == "nose" and w["local_z_mm"] == 22.1 for w in witnesses
        )
        row["witness_pair_count"] = len(set(w["patch_pair"] for w in witnesses))
        row["max_chord_mm"] = max([w["chord_mm"] for w in witnesses], default=0)
        if (
            (locale and not row["anchored_22p1_nose_witness"])
            or row["witness_pair_count"] < 2
            or row["max_chord_mm"] < 1
        ):
            row["status"] = "insufficient_finite_witnesses"
            continue
        jaws = [closed[j].rotate([angle if j == 0 else -angle, 0, 0]) for j in (0, 1)]
        local = jaws + closed[2:]
        posed = [b.transform(T) for b in local]
        ovg = [A.inter(b, G) for b in posed[:2]]
        row["jaw_gallbladder_overlap_mm3"] = ovg
        if max(ovg) > A.EPS:
            row["status"] = "jaw_gallbladder_overlap"
            continue
        row["witnesses"] = witnesses
        ovl = [A.inter(b, L) for b in posed[:2]]
        row["jaw_liver_overlap_mm3"] = ovl
        if max(ovl) > A.EPS:
            row["status"] = "jaw_gallbladder_clear_liver_overlap"
            continue
        end = [A.inter(b, o) for b in posed[2:] for o in (G, L)]
        if max(end) > A.EPS:
            row["status"] = "jaws_both_clear_other_instrument_overlap"
            continue
        certs = {}
        for n, b, lcl in zip(A.NAMES, posed, local):
            sw = md.Manifold.batch_hull([lcl, lcl.translate([0, 0, -A.D])]).transform(T)
            for organ, o in [("gallbladder", G), ("liver", L)]:
                certs[n + "/" + organ] = A.certificate(b, sw, o, B[:, 2])
        row["entry_certificates"] = certs
        row["witnesses"] = witnesses
        row["status"] = (
            "all_five_clear_entry"
            if all(v["status"].startswith("continuous_clear") for v in certs.values())
            else (
                "all_five_clear_endpoint_entry_overlap"
                if any(
                    v["status"] == "sampled_positive_overlap" for v in certs.values()
                )
                else "all_five_clear_endpoint_entry_unresolved"
            )
        )
    final = res[-1]["status"]
    expected = template["entry_status"]
    assert (
        (
            final == "all_five_clear_entry"
            and expected == "all_five_parts_both_organs_continuous_clear"
        )
        or (
            final.startswith("all_five_clear_endpoint_entry_")
            and expected == "endpoint_clear_entry_not_certified"
        )
        or (
            final == "jaw_gallbladder_clear_liver_overlap"
            and expected == "jaws_clear_gallbladder_liver_overlaps"
        )
    ), (template["pose_id"], final, expected)
    gb = next(
        (
            x["angle_deg"]
            for x in res
            if x["status"].startswith(
                ("jaw_gallbladder_clear", "jaws_both_clear", "all_five_clear")
            )
        ),
        None,
    )
    static = next(
        (x["angle_deg"] for x in res if x["status"].startswith("all_five_clear")), None
    )
    entry = next(
        (x["angle_deg"] for x in res if x["status"] == "all_five_clear_entry"), None
    )
    if locale:
        z = 22.1
        at25 = next(
            w
            for w in template["witnesses"]
            if w["patch_pair"] == "nose" and w["local_z_mm"] == z
        )
        half = z * np.sin(np.radians(25))
        left = -half + at25["distance_from_left_patch_mm"]
        right = half - at25["distance_from_right_patch_mm"]
        necessary = float(np.degrees(np.arcsin((max(-left, right) + 0.0001) / z)))
        necessary_method = "Enclose the same fixed-centre 22.1 mm nose chord with both 0.0001 mm witness end gaps; not sufficient for full solid clearance."
    else:
        yz = (points - H0) @ B[:, 1:]
        assert yz[:, 1].min() > 0
        necessary = float(
            np.degrees(
                max(
                    np.arctan2(abs(yz[:, 0]), yz[:, 1]).max(),
                    np.arccos(np.clip(yz[:, 1].min() / 2.8, -1, 1)),
                )
            )
        )
        necessary_method = "Fixed hinge and bearing: all contour vertices satisfy |Y|<=Z tan(theta) and Z>=2.8 cos(theta); Zmax imposes a separate upper angle, and no 3-D solid is tested by this bound."
    assert gb is None or necessary <= gb + 1e-6
    for r in res:
        if r["angle_deg"] not in (gb, static, entry, 25.0):
            r.pop("entry_certificates", None)
            r.pop("witnesses", None)
    return dict(
        pose_id=template["pose_id"],
        s_percent=template["s_percent"],
        scope=template["scope"],
        basis_columns_xyz=B,
        hinge_at_25_native_m=H0 / 1000,
        necessary_target_lower_bound_deg=necessary,
        necessary_target_bound_method=necessary_method,
        minimum_tested_deg_jaws_clear_gallbladder=gb,
        minimum_tested_deg_static_all_parts_both_organs=static,
        minimum_tested_deg_clear_entry=entry,
        angle_results=res,
    )
