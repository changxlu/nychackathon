#!/usr/bin/env python3
"""Recompute the six closed-rest frames from the read-only grasper handoff.
Default: validate and compare to the published numeric files. --write: replace
only the two numeric frame sidecars. See README.md for annotated figure build.
"""

from __future__ import annotations
import argparse, csv, hashlib, io, json, math, re, struct, zipfile
from pathlib import Path
import numpy as np
import trimesh
from scipy.optimize import least_squares
from scipy.spatial.transform import Rotation

HERE = Path(__file__).resolve().parent
ROOT = "grasper_root"
GLB, CAD, LEGACY = "grasper_closed.glb", "parts/grasper_handle.step", "frames.json"
CONTACT, GAPS = "grasper_contact_reference.json", "geometry/pose_gaps.csv"
PINS = {
    GLB: "742323c70b0350ac61045e561854599f7ca0724a432688e70e6b00025bbc195e",
    CAD: "ead621e06b22769b2866d767b71d912a078b6abe6de926fb3b2ce46bba589e4f",
    LEGACY: "0cca64ee26d36833cc8a22cc3655ad99477ca766fbc732018c8cfb37a18ff4aa",
    CONTACT: "b3796907859d0dd52921fc3cf91206f06666372d0570c625d446e39e67888a14",
    GAPS: "a89a85bd1b349fb8d25eb9c204ed3f13b80311eb981a076f51389f2e68419da2",
}
URL_VISUAL = "https://github.com/changxlu/nychackathon/blob/005ee1f61af5ace7f665e88eb42f02e9efda2db1/assets/instruments/grasper/grasper_closed.glb"
URL_CONTACT = "https://github.com/changxlu/nychackathon/blob/fc1b5d9e0d22ee17271599a5fc1e53ba6f5d0aba/assets/instruments/grasper/companion-v2/grasper_contact_reference.json"
URL_SPEC = "https://github.com/changxlu/nychackathon/commit/1122879cd850a1900951158c5926c84d1d949bde"


def expect(ok, message):
    if not ok:
        raise ValueError(message)


def sha(b):
    return hashlib.sha256(b).hexdigest()


def unit(v):
    return v / np.linalg.norm(v)


def clean(v, dec=12):
    a = np.asarray(v)
    a = np.where(np.abs(a) < 0.5 * 10**-dec, 0.0, np.round(a.astype(float), dec))
    return a.tolist()


def sd(data):
    return (json.dumps(data, indent=2, ensure_ascii=False, allow_nan=False) + "\n").encode("utf-8")


def inputs(source, comp):
    keys = (GLB, CAD, LEGACY)
    if source.is_dir():
        d = {k: (source / k).read_bytes() for k in keys}
    else:
        with zipfile.ZipFile(source) as z:
            d = {k: z.read("assets/instruments/grasper/" + k) for k in keys}
    d.update({k: (comp / k).read_bytes() for k in (CONTACT, GAPS)})
    for k, v in d.items():
        expect(sha(v) == PINS[k], f"Unexpected input fingerprint: {k}")
    return d


def step_ring(data):
    """Resolve explicit Part 21 ELLIPSE -> AXIS2_PLACEMENT_3D -> vectors.
    The entity handles refer only to this *fingerprinted* B-rep, not arbitrary STEP.
    """
    entities = dict(
        (int(i), (tag, par))
        for i, tag, par in re.findall(r"#(\d+)\s*=\s*(\w+)\((.*?)\);", data.decode("ascii"), re.S)
    )

    def read(i, kind):
        name, field = entities[i]
        expect(name == kind, f"STEP #{i} is not {kind}")
        return field

    def v(i, kind):
        return np.fromstring(read(i, kind).split("(", 1)[1].split(")")[0], sep=",")

    def ellipse(i):
        p, ma, mi = read(i, "ELLIPSE").split(",")[1:]
        ids = list(map(int, re.findall(r"#(\d+)", read(int(p[1:]), "AXIS2_PLACEMENT_3D"))))
        return (
            v(ids[0], "CARTESIAN_POINT") * 0.001,
            unit(v(ids[1], "DIRECTION")),
            unit(v(ids[2], "DIRECTION")),
            [float(ma) * 0.001, float(mi) * 0.001],
        )

    p, x, z, r = ellipse(7928)
    for i in (8061, 8418, 1458, 1713):
        q, n, a, _ = ellipse(i)
        expect(np.max(abs(np.r_[q - p, n - x, a - z])) < 1e-11, "Concentric CAD ellipse mismatch")
    alt = ellipse(8242)[0]
    expect(
        p[2] < alt[2] and x[0] > 0 and z[2] > 0 and abs(x @ z) < 1e-11,
        "Ring selection / sign convention failed",
    )
    y = unit(np.cross(z, x))
    B = np.column_stack((x, y, z))
    expect(np.linalg.det(B) > 0.99999999, "CAD basis is not right-handed")
    return p, B, r, alt


def ring_fit(mesh):
    """Independent from STEP: select posterior inner loop of X=0 section, then fit its YZ ellipse."""
    p = mesh.section(plane_normal=[1, 0, 0], plane_origin=[0, 0, 0])
    expect(p is not None, "No X=0 section")
    loops = []
    for l in p.discrete:
        expect(np.linalg.norm(l[0] - l[-1]) < 1e-8, "Handle section is not closed")
        yz = l[:-1, 1:] * 1000.0  # mm keeps the least-squares parameters well scaled
        area = 0.5 * abs(yz[:, 0] @ np.roll(yz[:, 1], -1) - yz[:, 1] @ np.roll(yz[:, 0], -1))
        loops.append((area, yz))
    expect(len(loops) == 3, "Expected exterior plus two apertures")
    inners = sorted(loops, key=lambda v: v[0])[:-1]
    a = min((r[1] for r in inners), key=lambda r: r[:, 1].mean())
    est = np.mean(a, axis=0)
    vals, dirs = np.linalg.eigh(np.cov(a.T))
    long = dirs[:, 1] * np.sign(dirs[1, 1])
    angle = np.arctan2(-long[0], long[1])
    seed = [*est, *(2 * vals) ** 0.5, angle]

    def residual(par):
        c, s = np.cos(par[4]), np.sin(par[4])
        y, z = (a - par[:2]).T
        return ((c * y + s * z) / par[2]) ** 2 + ((-s * y + c * z) / par[3]) ** 2 - 1.0

    sol = least_squares(residual, seed, ftol=1e-13, xtol=1e-13, gtol=1e-13)
    expect(sol.success, "Ellipse solve failed")
    o, mi, ma, A = sol.x[:2], sol.x[2], sol.x[3], sol.x[4]
    return np.r_[0, o] * 0.001, mi * 0.001, ma * 0.001, A, len(a)


def R_x(deg):
    return Rotation.from_rotvec([np.deg2rad(deg), 0, 0]).as_matrix()


def build(data):
    scene = trimesh.load(io.BytesIO(data[GLB]), file_type="glb", force="scene", process=False)
    hd = json.loads(data[GLB][20 : 20 + struct.unpack_from("<I", data[GLB], 12)[0]])
    nodes = hd["nodes"]
    roots = hd["scenes"][hd["scene"]]["nodes"]
    expect([nodes[i]["name"] for i in roots] == [ROOT], "Wrong active GLB root")

    def M(n, parent=ROOT):
        return scene.graph.get(n, parent)[0]

    def pos(n, parent=ROOT):
        return M(n, parent)[:3, 3]

    paths = {}

    def walk(i, parent=""):
        n = nodes[i]
        k = n["name"]
        path = parent + "/" + k if parent else k
        paths[k] = path
        for ch in n.get("children", []):
            walk(ch, path)

    walk(roots[0])
    legacy = json.loads(data[LEGACY])
    contact = json.loads(data[CONTACT])
    gaps = list(csv.DictReader(io.StringIO(data[GAPS].decode())))
    expect(
        set(paths) == {a["path"].split("/")[-1] for a in contact["scenes"]["accepted_visual"]["nodes"]},
        "Accepted manifest node set changed",
    )
    for n in contact["scenes"]["accepted_visual"]["nodes"]:
        expect(paths[n["path"].split("/")[-1]] == n["path"], "Accepted manifest path mismatch")
    tip = pos("tip_ref_closed")
    hinge = pos("hinge_center")
    origin = pos("shaft_axis_origin")
    Id = np.eye(3)
    np.testing.assert_allclose(hinge, np.array(legacy["hinge_center_mm"]) * 0.001, atol=1e-12, rtol=0)
    np.testing.assert_allclose(tip, np.array(legacy["closed_tip_ref_mm"]) * 0.001, atol=1e-12, rtol=0)
    for n in paths:
        if n != ROOT:
            np.testing.assert_allclose(M(n)[:3, :3], Id, rtol=0, atol=1e-12)
    triangles = {n: len(m.faces) for n, m in scene.geometry.items()}
    expect(sum(triangles.values()) == 9008 == legacy["triangles"], "Triangle count changed")
    # Two circular end rings; fit each independently rather than using mesh AABB or origin as the centre.
    V = scene.geometry["grasper_shaft"].vertices
    ends = sorted(set(V[:, 2]))
    expect(len(ends) == 2, "Lost the two shaft end rings")
    centres = []
    radii = []
    for z in ends:
        xy = V[V[:, 2] == z, :2]
        cx, cy, c = np.linalg.lstsq(
            np.column_stack((2 * xy, np.ones(len(xy)))), np.sum(xy**2, axis=1), rcond=None
        )[0]
        centres.append(np.r_[cx, cy, z])
        radii.append((c + cx * cx + cy * cy) ** 0.5)
    shaft_axis = unit(centres[1] - centres[0])
    expect(
        np.linalg.norm(shaft_axis - [0, 0, 1]) < 1e-8 and np.linalg.norm(centres[0] - origin) < 1e-8,
        "Shaft centerline off-axis",
    )
    extent = legacy["parts"]["grasper_shaft"]
    shaft_ends = np.array([extent["local_min_mm"][2], extent["local_max_mm"][2]]) * 0.001
    expect(max(abs(shaft_ends - ends)) < 5e-8, "Mesh tube disagrees with CAD length")
    station = float(shaft_ends.mean())
    trocar = origin + np.array([0, 0, station])
    grip, B, rad, other = step_ring(data[CAD])
    q = Rotation.from_matrix(B).as_quat()
    expect(q[3] > 0, "Unexpected quaternion branch")
    mctr, mi, ma, ang, npoints = ring_fit(scene.geometry["grasper_handle"])
    a0 = np.degrees(np.arctan2(-B[1, 2], B[2, 2]))
    grip_err = np.linalg.norm(mctr - grip)
    angle_err = abs(np.degrees(ang) - a0)
    rad_err = max(abs(ma - rad[0]), abs(mi - rad[1]))
    expect(
        grip_err < 0.00010 and angle_err < 0.25 and rad_err < 0.00010,
        "Frozen grip aperture does not corroborate CAD anchor",
    )
    frames = []

    def add(name, role, p, basis, meaning, use, **extra):
        path = paths.get(name)
        frames.append(
            {
                "name": name,
                "role": role,
                "source_node_path": path,
                "position_root_m": clean(p),
                "rotation_local_to_root_xyzw": clean(Rotation.from_matrix(basis).as_quat()),
                "basis_root": {k: clean(basis[:, i]) for i, k in enumerate(("+X", "+Y", "+Z"))},
                "basis_meaning": meaning,
                "use": use,
                **extra,
            }
        )

    std = "+X transverse / pin axis; +Y tool-up; +Z distal along the shaft."
    add(
        "tip_ref_closed",
        "closed_tip_point",
        tip,
        Id,
        std,
        "Use this fixed nose-plane centre for closed reach, never as a physical contact point.",
    )
    add(
        "shaft_axis_origin",
        "shaft_axis",
        origin,
        Id,
        std,
        "Use the line origin + s·(+Z) for insertion, axial alignment and roll.",
        axis_local=[0, 0, 1],
    )
    contact_refs = []
    dists = {}
    for side, sign in [("left", 1), ("right", -1)]:
        n = "grasper_jaw_" + side
        marker = side + "_contact_ref"
        expect(paths[marker] == paths[n] + "/" + marker, "Contact witness not a moving jaw child")
        expect(np.linalg.norm(pos(n) - hinge) < 1e-12, "Hinge and jaw pivots do not coincide")
        closed, full = legacy[side + "_range_x_deg"]
        expect(closed == 0 and full == 25 * sign, "Legacy limits differ")
        add(
            n,
            side + "_jaw_pivot",
            pos(n),
            Id,
            "At rest " + std + " A positive opening command uses " + ("+" if sign > 0 else "−") + "X.",
            f"Rotate the {side} jaw about its own pin origin; "
            + (
                "positive X sends the nose toward −Y."
                if sign > 0
                else "negative X sends the nose toward +Y."
            ),
            joint={
                "axis_local": [1, 0, 0],
                "axis_root_closed": [1, 0, 0],
                "opening_axis_root_closed": [sign, 0, 0],
                "command_magnitude_range_deg": [0, 25],
                "opening_sign": sign,
                "closed_angle_deg": 0,
                "closed_to_open_signed_deg": [0, 25 * sign],
                "signed_min_deg": min(0, 25 * sign),
                "signed_max_deg": max(0, 25 * sign),
            },
        )
        w = pos(marker, n)
        np.testing.assert_allclose(
            w, np.array(legacy["contact_ref_jaw_local_mm"]) * 0.001, rtol=0, atol=1e-12
        )
        local = scene.geometry[n]
        reach = tip - hinge
        dist = trimesh.proximity.closest_point_naive(local, np.array([w, reach]))[1]
        expect(dist[0] < 1e-8 and dist[1] > 1e-5, "Contact and rest-tip distinction failed")
        expect(
            abs(local.vertices[:, 2].max() - reach[2]) < 1e-8,
            "Closed reach plane diverges from jaw geometry",
        )
        dists[side] = {
            "witness_to_visual_surface_m": clean(dist[0], 14),
            "fixed_tip_to_visual_surface_m": clean(dist[1]),
            "jaw_distal_plane_error_m": clean(abs(local.vertices[:, 2].max() - reach[2])),
        }
        contact_refs.append(
            {
                "name": marker,
                "source_node_path": paths[marker],
                "parent_jaw_path": paths[n],
                "position_jaw_local_m": clean(w),
                "position_root_at_rest_m": clean(pos(marker)),
                "use": "Follow the parent jaw; this is one moving distal face witness, not the whole eligible surface or a collision event.",
            }
        )
    add(
        "grasper_trocar_pivot",
        "default_trocar_point",
        trocar,
        Id,
        std,
        "Initialize the virtual port station here; recompute its root coordinate from the current insertion and scene port.",
        site="Sidecar assumption: midpoint of the nominal straight shaft, not the distal collision proxy; no authored trocar node, anatomy site or fixed world location.",
    )
    add(
        "grasper_vr_grip",
        "handle_grip",
        grip,
        B,
        "+X aperture normal toward +root X; +Z proximal-ring major axis toward distal; +Y = +Z × +X (ring minor axis).",
        "Use as a handle-side attachment; calibrate a separate controller-to-grip offset for each runtime/device.",
        site="Sidecar assumption: centre of the proximal handle aperture, in air, not a skin/metal contact point or calibrated OpenXR grip pose.",
    )
    expect(len(frames) == len({f["name"] for f in frames}) == 6, "Six distinct names required")
    dq = []
    db = []
    dr = []
    dhand = []
    for f in frames:
        Q = np.array(f["rotation_local_to_root_xyzw"])
        T = np.column_stack(list(f["basis_root"].values()))
        dq.append(abs(np.linalg.norm(Q) - 1))
        db.append(float(abs(T.T @ T - Id).max()))
        dr.append(float(abs(Rotation.from_quat(Q).as_matrix() - T).max()))
        dhand.append(np.linalg.det(T))
        expect(np.linalg.norm(np.cross(T[:, 0], T[:, 1]) - T[:, 2]) < 1e-10, "Improper handedness")
    expect(max(dq + db + dr) < 1e-10 and min(dhand) > 1 - 1e-10, "Invalid basis or quaternion")
    samples = []
    gapres = []
    for idx, row in enumerate(gaps):
        deg = float(row["per_jaw_deg"])
        expect(abs(deg - idx * 0.25) < 1e-12, "Wrong pose table spacing")
        points = []
        for a, w in zip((1, -1), contact_refs):
            points.append(hinge + R_x(a * deg) @ w["position_jaw_local_m"])
        sep = np.linalg.norm(points[1] - points[0])
        gapres.append(abs(sep - float(row["distal_visual_gap_mm"]) * 0.001))
        expect(points[0][1] <= 0 and points[1][1] >= 0, "Wrong opening direction")
        expect(
            float(row["left_x_deg"]) == deg and float(row["right_x_deg"]) == -deg,
            "Gaps table sign mismatch",
        )
        if idx in (0, 50, 100):
            samples.append(
                {
                    "per_jaw_deg": deg,
                    "included_deg": deg * 2,
                    "left_witness_root_m": clean(points[0]),
                    "right_witness_root_m": clean(points[1]),
                    "witness_separation_m": clean(sep),
                }
            )
    expect(len(gaps) == 101 and max(gapres) < 1e-10, "101-pose physical distal station failed")
    # Oblique scene transform; explicitly move root through a stationary *test* port. A runtime may move its port.
    W = Rotation.from_euler("xyz", [23, -61, 17], degrees=True).as_matrix()
    t = np.array([0.18, -0.3, 0.64])
    P = t + W @ trocar
    slide = []
    err = []
    for delta in [-0.040, 0.0, 0.040]:
        s = station - delta
        t_new = t + W @ np.array([0, 0, delta])
        p = t_new + W @ np.array([0.0, 0.0, s])
        err.append(np.linalg.norm(p - P))
        z_reach = tip[2] - np.linalg.norm((t_new + W @ tip) - P)
        err.append(abs(z_reach - s))
        expect(ends[0] < s < ends[1], "Example is outside straight tube")
        slide.append(
            {
                "insertion_delta_m": delta,
                "current_port_station_root_z_m": clean(s),
                "port_to_closed_tip_m": clean(tip[2] - s),
            }
        )
    expect(max(err) < 1e-12, "Insertion/reach station round trip failed")
    expect(
        "grasper_vr_grip" not in paths and "grasper_trocar_pivot" not in paths,
        "Synthetic frame conflicts with GLB node",
    )
    definition = {
        "schema_version": 1,
        "asset": "grasper_closed.glb",
        "asset_sha256": PINS[GLB],
        "reference_root": ROOT,
        "coordinate_system": "Authored right-handed glTF: +Z distal, +Y tool-up, +X transverse. Positions in metres. Rotations are unit [x,y,z,w], local-to-root, in the closed pose. Scale is one. Basis vectors are columns expressed in root coordinates. No Unity handedness conversion applied.",
        "rest_pose": "Both jaws closed. Four records bind existing GLB nodes; two null source_node_path records are sidecar-only. Never add these transforms twice.",
        "frame_count": 6,
        "frames": frames,
        "moving_contact_witnesses": contact_refs,
        "trocar_kinematics": {
            "nominal_straight_shaft_station_interval_m": clean(shaft_ends),
            "default_station_m": clean(station),
            "formula": "s = s0 − Δi, where positive Δi advances the root in +Z through a held scene port from the default pose; p_port_root = [0,0,s].",
            "external_port": "For any current scene port P, use u = R_root_to_scene^T (P − t_root_in_scene); s = u.z. Check |u.xy| against your alignment tolerance instead of silently snapping or clamping. P belongs to the scenario and can change.",
            "reach_test": "If an external port lies on the axis and a distal target equals the closed tip, s = z_tip − distance(port,target). Reject s outside the straight shaft span; do not substitute the default station for a case-specific one.",
            "scope": "No physical body-wall fixation, port trajectory, or anatomy location is inferred.",
        },
        "grip_convention": {
            "basis_evidence": "Actual handle STEP proximal aperture: ELLIPSE #7928 → placement #7929 → centre #7930, plane normal #7931, major direction #7932. Use the normal pointing +root X and major direction pointing +root Z.",
            "attachment_math": "T_scene_root = T_scene_grip · inverse(T_root_grip). Apply the device/controller profile offset before this equation; it is not supplied.",
            "scope": "Geometry-based registration choice for either instance; not a measured controller pose, hand pose, handedness conversion or OpenXR grip/aim calibration.",
        },
        "source_links": {
            "visual": URL_VISUAL,
            "contact_contract": URL_CONTACT,
            "instrument_spec_commit": URL_SPEC,
        },
        "validation": "tool-frames/validation.json",
    }
    validation = {
        "result": "PASS",
        "scope": "Offline frozen GLB + handle STEP + legacy datums + v2 contact manifest and physical gap table. No Unity/OpenXR, anatomy reach, port-fit or clinical validation.",
        "input_sha256": PINS,
        "frozen_visual_bytes": len(data[GLB]),
        "mesh_triangle_count": triangles,
        "frames_checked": len(frames),
        "new_glb_nodes": 0,
        "rotation_checks": {
            "max_abs_quaternion_length_minus_one": clean(max(dq), 15),
            "max_abs_basis_orthonormality_residual": clean(max(db), 15),
            "max_abs_quaternion_vs_basis_entry_residual": clean(max(dr), 15),
            "minimum_basis_determinant": clean(min(dhand), 15),
            "required_error_below": 1e-10,
        },
        "tip_and_jaws": {
            "pivot_coincidence_error_m": clean(
                np.linalg.norm(pos("grasper_jaw_left") - pos("grasper_jaw_right"))
            ),
            "jaw_pivot_root_m": clean(hinge),
            "fixed_reach_tip_root_m": clean(tip),
            "tip_minus_closed_witness_axial_m": clean(tip[2] - pos("left_contact_ref")[2]),
            "nearest_triangle_distances_at_rest": dists,
            "samples": samples,
            "poses_checked": len(gaps),
            "max_witness_separation_vs_v2_distal_visual_gap_error_m": clean(max(gapres), 15),
            "gap_tolerance_m": 1e-10,
            "interpretation": "Distances are to triangles on the frozen visual; a face witness on each jaw is not a contact event. Only v2 finite patches qualify as active surfaces.",
        },
        "shaft_and_trocar": {
            "glb_axis_unit": clean(shaft_axis),
            "glb_end_ring_centres_root_m": clean(centres),
            "glb_end_ring_radii_m": clean(radii),
            "cad_straight_tube_envelope_m": clean(shaft_ends),
            "assumed_default_root_m": clean(trocar),
            "oblique_pose_slide_examples": slide,
            "max_scene_or_reach_roundtrip_error_m": clean(max(err), 16),
            "roundtrip_tolerance_m": 1e-12,
        },
        "handle_section_vs_cad": {
            "method": "STEP #7928 (also #8061, #8418; outer #1458, #1713). Independently cut frozen handle triangles in plane X=0, discard exterior loop by area, fit ellipse to the more proximal of two interior loops. Initialise using only mesh section PCA, not CAD.",
            "other_aperture_centre_root_m": clean(other),
            "cad_grip_origin_root_m": clean(grip),
            "cad_inner_major_minor_semi_axes_m": clean(rad),
            "cad_normal_root": clean(B[:, 0]),
            "cad_major_axis_toward_distal_root": clean(B[:, 2]),
            "cad_angle_about_X_deg": clean(a0, 8),
            "section_vertices": npoints,
            "mesh_fitted_centre_root_m": clean(mctr),
            "mesh_fitted_major_minor_semi_axes_m": clean([ma, mi]),
            "mesh_fitted_angle_about_X_deg": clean(np.rad2deg(ang), 7),
            "centre_error_m": clean(grip_err),
            "angle_error_deg": clean(angle_err, 7),
            "max_semi_axis_error_m": clean(rad_err),
            "gates": {"centre_and_semi_axis_errors_below_m": 0.0001, "angle_error_below_deg": 0.25},
        },
        "operational_limit": "Offline geometry validated; device alignment, tracking, import conversion, interaction and comfort are untested.",
    }
    return definition, validation, scene


def main():
    p = argparse.ArgumentParser(description=__doc__)
    p.add_argument(
        "--source",
        type=Path,
        required=True,
        help="extracted original grasper directory or desktop-grasper-handoff.zip",
    )
    p.add_argument(
        "--companion",
        type=Path,
        default=HERE.parent,
        help="read v2 contact manifest and geometry/pose_gaps.csv from here",
    )
    p.add_argument("--out", type=Path, default=HERE.parent, help="companion root to check/write")
    p.add_argument(
        "--compare-zip", type=Path, help="also compare original ZIP visual member with source bytes"
    )
    p.add_argument("--write", action="store_true")
    args = p.parse_args()
    data = inputs(args.source, args.companion)
    if args.compare_zip:
        with zipfile.ZipFile(args.compare_zip) as z:
            expect(
                z.read("assets/instruments/grasper/" + GLB) == data[GLB],
                "Original ZIP member byte comparison failed",
            )
        print("Original handoff GLB member equals source byte for byte.")
    definition, validation, _ = build(data)
    for name, v in [("grasper_frames.json", definition), ("tool-frames/validation.json", validation)]:
        target = args.out / name
        payload = sd(v)
        if args.write:
            target.parent.mkdir(exist_ok=True, parents=True)
            target.write_bytes(payload)
        else:
            # Frame definitions are canonical; numerical fit in the report may differ at last bits on other BLAS versions.
            if name == "grasper_frames.json":
                expect(
                    json.loads(target.read_bytes()) == v,
                    "Published frame sidecar differs from recomputation",
                )
            else:

                def compare(a, b):
                    if isinstance(a, dict):
                        return (
                            isinstance(b, dict)
                            and a.keys() == b.keys()
                            and all(compare(a[k], b[k]) for k in a)
                        )
                    if isinstance(a, list):
                        return (
                            isinstance(b, list)
                            and len(a) == len(b)
                            and all(compare(x, y) for x, y in zip(a, b))
                        )
                    if isinstance(a, (int, float)):
                        return isinstance(b, (int, float)) and math.isclose(
                            a, b, rel_tol=1e-7, abs_tol=1e-12
                        )
                    return a == b

                expect(
                    compare(json.loads(target.read_bytes()), v),
                    "Published report differs from recomputation",
                )
        print(("Wrote " if args.write else "Checked ") + name)
    print(
        "PASS: 6 closed-rest frames; 101 poses; oblique insertion roundtrip; independent handle-section fit."
    )


if __name__ == "__main__":
    main()
