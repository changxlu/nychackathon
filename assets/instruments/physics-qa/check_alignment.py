#!/usr/bin/env python3
"""Offline numeric contract tests, not a Unity driver or Play Mode evidence. Python >=3.9, stdlib only."""

import argparse, csv, hashlib, io, json, math, struct, subprocess, tarfile, urllib.request, zipfile
from pathlib import Path


def check(ok, what):
    if not ok:
        raise AssertionError(what)


def approx(a, b, eps=2e-9):
    if isinstance(a, (list, tuple)):
        return len(a) == len(b) and all(approx(x, y, eps) for x, y in zip(a, b))
    return abs(a - b) <= eps


def near(a, b, what, eps=2e-9):
    check(approx(a, b, eps), f"{what}: {a} != {b}")


def sha(b):
    return hashlib.sha256(b).hexdigest()


def j(p):
    return json.loads(p.read_bytes())


def getfile(path):
    if path.is_file() and path.read_bytes()[:4] == b"glTF":
        return path.read_bytes()
    z = path.with_name(path.name + ".zip")
    if z.is_file():
        with zipfile.ZipFile(z) as f:
            check(f.namelist() == [path.name], f"expected single GLB in {z}")
            return f.read(path.name)
    raise ValueError(
        f"Missing real binary {path}; extract visual or materialize LFS. No pointer-only pass."
    )


class Glb:
    def __init__(self, b):
        m, v, n, nj, t = struct.unpack_from("<4sIIII", b)
        check((m, v, n, t) == (b"glTF", 2, len(b), 0x4E4F534A), "GLB header")
        self.j = json.loads(b[20 : 20 + nj])
        self.bin = b[28 + nj :]
        self.nodes = {n["name"]: n for n in self.j["nodes"]}
        check(len(self.nodes) == len(self.j["nodes"]), "ambiguous node names")

    def children(self, n):
        return [self.j["nodes"][i]["name"] for i in self.nodes[n].get("children", [])]

    def pos(self, n):
        o = self.nodes[n]
        return o["matrix"][12:15] if "matrix" in o else o.get("translation", [0, 0, 0])

    def mesh(self, n):
        return self.j["meshes"][self.nodes[n]["mesh"]]

    def acc(self, i):
        a = self.j["accessors"][i]
        v = self.j["bufferViews"][a["bufferView"]]
        start = v.get("byteOffset", 0) + a.get("byteOffset", 0)
        fmt = (
            "<"
            + {"SCALAR": 1, "VEC3": 3, "VEC4": 4}[a["type"]]
            * {5126: "f", 5125: "I", 5123: "H", 5121: "B"}[a["componentType"]]
        )
        stride = v.get("byteStride", struct.calcsize(fmt))
        return [
            struct.unpack_from(fmt, self.bin, start + k * stride)
            for k in range(a["count"])
        ]


def add(a, b):
    return [x + y for x, y in zip(a, b)]


def sub(a, b):
    return [x - y for x, y in zip(a, b)]


def mul(a, b):
    return [a * x for x in b]


def dot(a, b):
    return sum(x * y for x, y in zip(a, b))


def norm(a):
    return math.sqrt(dot(a, a))


def cross(a, b):
    return [
        a[1] * b[2] - a[2] * b[1],
        a[2] * b[0] - a[0] * b[2],
        a[0] * b[1] - a[1] * b[0],
    ]


def unit(a):
    return mul(1 / norm(a), a)


def qr(q, p):
    return add(
        p, add(mul(2 * q[3], cross(q[:3], p)), mul(2, cross(q[:3], cross(q[:3], p))))
    )


def rx(deg, p):
    a = math.radians(deg)
    return [
        p[0],
        math.cos(a) * p[1] - math.sin(a) * p[2],
        math.sin(a) * p[1] + math.cos(a) * p[2],
    ]


def one_pose(j, profile):
    check(math.isfinite(j), "nonfinite input")
    j = max(0, min(j, 1))
    return {
        n: (1 - j) * v[0] + j * v[1]
        for n, v in profile["input"]["linear_deg_at_jaw_0_then_1"].items()
    }


def trigger(closed, t, p):
    return (
        (not (t < p["strict_reopen_below"])) if closed else t > p["strict_close_above"]
    )


def pose_checks(p, fr, model, is_g):
    raw = p["mount"]
    root = raw["imported_semantic_root"]
    check(
        model.j["scenes"][0]["nodes"] == [0] and model.j["nodes"][0]["name"] == root,
        "one semantic root",
    )
    near(model.pos(root), [0, 0, 0], "rest root")
    tip = fr["frames"][0]["position_root_m"]
    mount = raw["tip_from_imported_visual_root"]
    q = mount["rotation_xyzw"]
    t = mount["position_m"]
    near(raw["scale"], [1, 1, 1], "unit scale")
    near(q, [0, 0, 0, 1], "no extra roll/yaw")
    near(raw["local_hinge_rotation_axis"], [1, 0, 0], "local axis")
    near(raw["raw_gltf_to_unity_position_diagonal"], [-1, 1, 1], "mirror-X")
    H = lambda v: [s * x for s, x in zip(raw["raw_gltf_to_unity_position_diagonal"], v)]
    # Oblique actual bootstrap home/pivot with non-zero X: local translation must rotate with the tool.
    for side, hs in [("grasper_L", -1), ("grasper_R", 1)]:
        port = p["registration"]["scene_port"]["peg_scene_world_ports_m"][side]
        home = [hs * 0.03, 0.05, 0]
        z = unit(sub(home, port))
        x = unit(cross([0, 1, 0], z))
        y = cross(z, x)
        world = lambda v: add(
            home, [x[i] * v[0] + y[i] * v[1] + z[i] * v[2] for i in range(3)]
        )
        calc = lambda pt: world(add(t, qr(q, H(pt))))
        near(calc(tip), home, "registered closed tip")
        check(
            norm(sub(add(home, t), calc([0, 0, 0]))) > 0.05, "reject world-space offset"
        )
        near(
            norm(sub(calc(tip), calc([0, 0, 0.33]))),
            (0.0232 if is_g else 0.018074072223),
            "true hinge distance",
        )
        s_tip = norm(sub(home, port))
        s = tip[2] - s_tip
        lo, hi = p["registration"]["scene_port"]["straight_interval_m"]
        check(lo < s < hi, "bootstrap port within straight span")
        near(calc([0, 0, s]), port, "fixed port on oblique shaft")
    near(raw["hinge_in_tip_m"], add(t, [0, 0, 0.33]), "hinge tip-local")
    g = p["registration"]["root_from_asset_grip"]
    d = p["registration"]["asset_grip_from_closed_tip"]
    near(
        add(g["position_m"], qr(g["rotation_xyzw"], d["position_m"])),
        tip,
        "grip inverse translation",
    )
    near(
        qr(g["rotation_xyzw"], qr(d["rotation_xyzw"], [0.2, 0.43, 0.71])),
        [0.2, 0.43, 0.71],
        "inverse grip rotation",
    )
    check(
        norm(sub(d["position_m"], [0, 0, 0.05])) > 0.25,
        "reject generic XR scalar offset",
    )
    # Use a non-X rotation and off-axis asymmetric vector to catch second mirror / mistaken rotation-axis sign.
    qc = unit([0.2, 0.3, -0.1, 0.8])
    qc_u = [
        a * b
        for a, b in zip(qc, raw["raw_gltf_to_unity_quaternion_xyzw_component_factors"])
    ]
    v = [0.013, -0.037, 0.018]
    near(qr(qc_u, H(v)), H(qr(qc, v)), "conjugated sidecar rotation")
    left = root[:-5] + "_jaw_left"
    right = root[:-5] + "_jaw_right"
    check(
        {left, right} <= set(model.children(root)),
        "do not bind root or primitive hinges",
    )
    near(model.pos(left), [0, 0, 0.33], "left pin")
    near(model.pos(right), model.pos(left), "same pin")
    check(
        all(
            approx(model.nodes[n].get("rotation", [0, 0, 0, 1]), [0, 0, 0, 1])
            and approx(model.nodes[n].get("scale", [1, 1, 1]), [1, 1, 1])
            and (
                "matrix" not in model.nodes[n]
                or approx(
                    [
                        val
                        for idx, val in enumerate(model.nodes[n]["matrix"])
                        if idx not in [12, 13, 14]
                    ],
                    [1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1, 0, 1],
                )
            )
            for n in [left, right, root]
        ),
        "identity basis of authored roots and jaw nodes",
    )
    check(
        p["input"]["upper_node"] == (right if is_g else left)
        and p["input"]["lower_node"] == (left if is_g else right),
        "anatomical side role",
    )
    for jv, mag in zip([0, 0.5, 1], ([0, 12.5, 25] if is_g else [7.5, 3.75, 0])):
        angles = one_pose(jv, p)
        near([angles[left], angles[right]], [mag, -mag], "signed travel")
        if is_g:
            for jaw, cn in [(left, "left_contact_ref"), (right, "right_contact_ref")]:
                check(cn in model.children(jaw), "moving witness path")
                near(model.pos(cn), [0, 0, 0.0224], "jaw-local witness")
            a = rx(angles[left], model.pos("left_contact_ref"))
            b = rx(angles[right], model.pos("right_contact_ref"))
            near(
                (b[1] - a[1]) * 1000,
                {0: 0, 0.5: 9.696, 1: 18.933}[jv],
                "witness gap mm",
                0.00065,
            )
    check(
        one_pose(-0.1, p) == one_pose(0, p) and one_pose(1.1, p) == one_pose(1, p),
        "clamp",
    )
    xp = p["input"]["xr_example_not_shipped"]
    check(
        [
            trigger(False, 0.6, xp),
            trigger(False, 0.60001, xp),
            trigger(True, 0.4, xp),
            trigger(True, 0.39999, xp),
        ]
        == [False, True, True, False],
        "strict hysteresis, state retained at equality",
    )


def grasper_checks(p, ct, fr, models, c):
    body = {v["id"]: v for v in ct["bodies"]}
    patches = ct["gold_patches"]
    ta = p["contact"]["tissue_adapter_not_shipped"]
    sets = ta["finite_regions_by_jaw"]
    check(len(body) == 11 and len(patches) == 8, "accepted shapes")
    check(
        ta["same_instance_ignored_opposing_hull_pairs"] == 25
        and ta["hold_between_tools_or_tissue_pairs_ignored"] == 0,
        "ignore only own 5x5",
    )
    near(
        [
            ta["participant_contact_offsets_m"][k]
            for k in ["jaw", "tissue", "participating_shaft"]
        ],
        [0.0003] * 3,
        "per-shape offset",
    )

    def hit(patch, instance, target, point, n):
        loop = patch["polygon_loop_local_m"]
        pr = patch["normal_into_gap_local"]
        return (
            (instance, target, patch["id"])
            if (
                abs(point[1]) < 1e-9
                and dot(pr, n) > 0.999
                and all(
                    dot(cross(sub(b, a), sub(point, a)), pr) > 1e-13
                    for a, b in zip(loop, loop[1:] + loop[:1])
                )
            )
            else None
        )

    def grip(a, b):
        return bool(
            a
            and b
            and a[:2] == b[:2]
            and a[2] in sets["left"]
            and b[2] in sets["right"]
        )

    near(
        p["contact"]["global_bootstrap_contact_offset_m"],
        0.0005,
        "main default, not local",
    )
    check(
        set(sets["left"] + sets["right"]) == {v["id"] for v in patches},
        "positive labels",
    )
    patch = {a["id"]: a for a in patches}
    good = lambda side: hit(
        patch["inner_" + side + "_nose"],
        "g1",
        "fixture",
        patch["inner_" + side + "_nose"]["local_center_m"],
        patch["inner_" + side + "_nose"]["normal_into_gap_local"],
    )
    a, b = good("left"), good("right")
    check(grip(a, b), "bilateral fixture")
    check(
        not any(
            grip(a, v)
            for v in [
                None,
                ("g2", "fixture", b[2]),
                ("g1", "other", b[2]),
                ("g1", "fixture", "px_right_neck"),
                a,
            ]
        ),
        "missing, cross-instance, mismatched target, gross hull or same side",
    )
    pp = patch["inner_left_rail_xpos"]
    check(
        not hit(pp, "g1", "fixture", [0, 0, 0.013], pp["normal_into_gap_local"])
        and not hit(pp, "g1", "fixture", pp["local_center_m"], [0, -1, 0]),
        "fenestration and backface",
    )
    for v in patches:
        check(
            v["body_id"] in body and not v["is_independent_collider"],
            "label is not a shape",
        )
        check(
            v["id"]
            in sets["left" if v["visual_parent_path"].endswith("left") else "right"],
            "correct side",
        )
    r = list(csv.DictReader((c / "geometry/contact_offset_margins.csv").open()))
    grid = p["contact"]["envelope_diagnostics_only"][
        "first_clear_grid_angle_deg_at_each_offset_m"
    ]
    for o in [0.0003, 0.0005]:
        expected = next(
            float(v["per_jaw_deg"])
            for v in r
            if float(v["whole_proxy_min_euclidean_gap_mm"]) > 2 * o * 1000
        )
        near(expected, grid[f"{o:.4f}"], "first strict grid clearance")
        near(expected, (6.25 if o == 0.0003 else 18.5), "source baseline")
    near(p["contact"]["peg_scene_shipped"]["overlap_radius_m"], 0.010, "main peg query")
    near(
        p["contact"]["unregistered_fenestrated_candidate"]["center_tip_m"],
        [0, 0, -0.006],
        "library query center",
    )
    near(
        p["contact"]["unregistered_fenestrated_candidate"]["radius_m"],
        0.0045,
        "library query radius",
    )
    near(ta["pair_prediction_window_m"], 0.0006, "pair band")
    check(
        ta["minimum_open_angle_deg"] == 0 and ta["nearby_only_is_grasp"] is False,
        "no minimum opening or prediction-only grasp",
    )
    anim = models["grasper_animated.glb"]
    ac = anim.j["animations"][0]
    check(
        ac["name"] == "grasper_open_close" and len(ac["channels"]) == 2,
        "two-channel review clip",
    )
    for ch in ac["channels"]:
        name = anim.j["nodes"][ch["target"]["node"]]["name"]
        sa = ac["samplers"][ch["sampler"]]
        out = anim.acc(sa["output"])
        time = anim.acc(sa["input"])
        near([time[0][0], time[30][0], time[-1][0]], [0, 1, 2], "baked time")
        near(
            [math.degrees(2 * math.atan2(out[k][0], out[k][3])) for k in [0, 30, -1]],
            [0, one_pose(1, p)[name], 0],
            "baked signs",
            1e-5,
        )


def clip_checks(p, ct, fr, m, c):
    q = p["input"]["formed_weight"]
    root = fr["reference_root"]
    socket = root[:-5] + "_clip_mount"
    clip = root[:-5] + "_clip"
    check(
        q["node_path"] == "/".join([root, socket, clip])
        and socket in m.children(root)
        and m.children(socket) == [clip],
        "socket binding",
    )
    near(
        add(m.pos(socket), p["mount"]["tip_from_imported_visual_root"]["position_m"]),
        p["binding_status"]["socket_in_tip_m"],
        "socket offset",
    )
    near(m.pos(clip), [0, 0, 0], "one socket translation only")
    mesh = m.mesh(clip)
    check(
        mesh["extras"]["targetNames"] == [q["target_name"]] == ["Formed"]
        and len(mesh["primitives"][0]["targets"]) == 1
        and q["target_index_in_this_glb"] == 0,
        "named blendshape",
    )
    near(q["gltfast_6_21_0_full_frame_weight"], 1, "pinned frame scale")
    near(q["gltf_weight_at_jaw_0_then_1"], [1, 0], "morph follows closure, not opening")
    pr = mesh["primitives"][0]
    v = m.acc(pr["attributes"]["POSITION"])
    d = m.acc(pr["targets"][0]["POSITION"])
    z = max(a[2] for a in v)
    yi = min(abs(a[1]) for a in v if abs(a[2] - z) < 1e-8)
    ids = [
        k
        for k, a in enumerate(v)
        if abs(a[2] - z) < 1e-8 and abs(abs(a[1]) - yi) < 1e-8
    ]
    check(len(ids) >= 2, "positive and negative distal inner tips")
    for jv, gap in [(1, 5.5999998), (0.5, 3.646529745), (0, 1.69305969)]:
        w = (1 - jv) * q["gltfast_6_21_0_full_frame_weight"]
        ys = [v[k][1] + w * d[k][1] for k in ids]
        near((max(ys) - min(ys)) * 1000, gap, "actual morphed aperture", 5e-6)
    sa = fr["closure_kinematics"]["seat_angles"]
    near(
        sa["included_open_deg"] - sa["included_full_stroke_deg"], 15, "relative travel"
    )
    near(sa["included_full_stroke_deg"], 5.407959901694, "residual angle")
    a = p["contact"]
    pair = a["seat_contract"]
    pairs = pair["matching_pairs"]
    check(
        len(pairs) == 2
        and pairs
        == [
            [w["id"], v["id"]]
            for w, v in zip(ct["seat_regions"], ct["paired_clip_arm_regions"])
        ],
        "finite matched arm-seat IDs",
    )
    wc = {w["seat_id"]: w for w in ct["example_paired_witnesses"] if w["closure"] == 1}
    for seat, arm in pairs:
        w = wc[seat]
        check(
            w["paired_arm_id"] == arm
            and abs(w["seat_to_arm_signed_gap_m"]) <= pair["offline_pair_abs_gap_max_m"]
            and w["opposing_normal_dot"] <= pair["offline_pair_normal_dot_max"],
            "finite full-stroke witness",
        )
        check(
            w["seat_triangle_0_based"]
            in next(
                s["triangle_ordinals_0_based"]
                for s in ct["seat_regions"]
                if s["id"] == seat
            ),
            "seat triangle",
        )
    check(
        a["default_allowed_external_target_ids"] == []
        and a["all_required_before_dispense"] == ct["deployment_permission_all_of"],
        "deny by default; all gates",
    )
    gates = set(a["all_required_before_dispense"])
    check(
        len(gates) == 7,
        "explicit terminal, target, finite-pair, input and ownership gates",
    )
    permit = lambda flags, target, allow: gates <= flags and target in allow
    example = a["example_scene_override_not_automatic"]["chole_cvs"]
    target = "cystic_duct"
    check(
        permit(gates, target, example)
        and not permit(gates, target, [])
        and not permit(gates, "liver", example)
        and not any(permit(gates - {v}, target, example) for v in gates),
        "single positive and fail-closed negatives",
    )
    r = [
        float(v["min_clip_to_any_proxy_mm"])
        for v in csv.DictReader((c / "geometry/pose_gaps.csv").open())
        if v["load_state"] == "loaded"
    ]
    near(
        r,
        a["loaded_clip_vs_tool"]["sampled_loaded_clearance_to_nearest_proxy_mm"],
        "small loaded clearances",
    )
    check(
        max(r) < 0.04 and not a["loaded_clip_vs_tool"]["solid_clip_vs_tool_enabled"],
        "exclude self",
    )
    near(a["draft_query_only"]["overlap_radius_m"], 0.010, "draft not 3 mm")
    near(a["instrument_base_default_probe_radius_m"], 0.003, "base probe")
    check(not a["main_has_live_clip_tool"], "no shipped binding at source pin")

    # Transition fixture, not a new runtime permission or a model of PhysX.
    def step(
        state, *, deliberate, target, allow, left, right, jl, jr, formed, new_clip=None
    ):
        owned, spent, placed = state
        if new_clip is not None and owned is None and new_clip not in spent:
            owned = new_clip
        flags = {
            k
            for k, v in [
                ("loaded_and_owned_clip", owned is not None),
                (
                    "symmetric_terminal_closure_and_Formed_one",
                    abs(jl - 7.5) < 1e-8 and abs(jr + 7.5) < 1e-8 and formed == 1,
                ),
                ("left_matching_finite_pair", left == tuple(pairs[0])),
                ("right_matching_finite_pair", right == tuple(pairs[1])),
                ("current_external_allowlisted_tissue_hit", target in allow),
                ("deliberate_placement_request", deliberate),
                ("not_already_dispensed", owned is not None and owned not in spent),
            ]
            if v
        }
        if permit(flags, target, allow):
            spent = spent | {owned}
            placed = placed + ((owned, target, formed),)
            owned = None
        return owned, spent, placed

    start = ("clip1", frozenset(), ())
    valid = dict(
        deliberate=True,
        target="cystic_duct",
        allow=example,
        left=tuple(pairs[0]),
        right=tuple(pairs[1]),
        jl=7.5,
        jr=-7.5,
        formed=1,
    )
    for wrong in [
        dict(right=None),
        dict(left=tuple(pairs[1])),
        dict(target="liver"),
        dict(allow=[]),
        dict(formed=0.99),
        dict(jr=-3.75),
        dict(deliberate=False),
    ]:
        check(
            step(start, **(valid | wrong)) == start,
            "ineligible stroke must preserve loaded ownership",
        )
    placed = step(start, **valid)
    check(
        placed[0] is None and placed[2] == (("clip1", "cystic_duct", 1),),
        "single transfer",
    )
    check(
        step(placed, **valid) == placed
        and step(placed, **(valid | dict(jl=0, jr=0, formed=0))) == placed,
        "no second dispense or reopening released clip",
    )
    check(
        step(placed, new_clip="clip1", **valid) == placed, "spent instance cannot rearm"
    )
    reloaded = step(
        placed,
        new_clip="clip2",
        **(valid | dict(deliberate=False, jl=0, jr=0, formed=0)),
    )
    check(
        reloaded[0] == "clip2"
        and reloaded[2] == placed[2]
        and len(step(reloaded, **valid)[2]) == 2,
        "explicit reload and subsequent new request",
    )


def source_check(lock, repo, vendor_tgz):
    for s in lock["project_files"]:
        b = (
            subprocess.check_output(
                ["git", "-C", str(repo), "show", s["commit"] + ":" + s["path"]]
            )
            if repo
            else urllib.request.urlopen(s["raw_url"], timeout=45).read()
        )
        check(sha(b) == s["sha256"], s["path"] + " source drift")
        check(
            all(k.lower() in b.decode().lower() for k in s["contains"]),
            s["path"] + " semantic pin",
        )
    v = lock["importer"]
    b = (
        vendor_tgz.read_bytes()
        if vendor_tgz
        else urllib.request.urlopen(v["registry_url"], timeout=60).read()
    )
    check(sha(b) == v["sha256"], "UPM package bytes")
    with tarfile.open(fileobj=io.BytesIO(b), mode="r:gz") as t:
        for s in v["files"]:
            data = t.extractfile("package/" + s["path"]).read()
            check(sha(data) == s["sha256"], s["path"])
            check(
                all(k in data.decode() for k in s["contains"]),
                s["path"] + " semantic pin",
            )
    print(
        f"PASS {len(lock['project_files'])} repository source files + {len(v['files'])} package source files; registry archive digest"
    )


def main():
    ap = argparse.ArgumentParser(description=__doc__)
    ap.add_argument(
        "companion", type=Path, help="extracted one-tool companion directory"
    )
    ap.add_argument(
        "--visual-dir",
        type=Path,
        help="directory with loose and/or single-file ZIP visuals; defaults to parent of companion",
    )
    ap.add_argument(
        "--frozen",
        type=Path,
        help="explicit real frozen GLB for grasper; default: visual-dir/grasper_closed.glb",
    )
    ap.add_argument("--check-sources", action="store_true")
    ap.add_argument(
        "--repo",
        type=Path,
        help="read immutable project sources from local Git objects instead of pinned raw URLs",
    )
    ap.add_argument(
        "--vendor-tgz", type=Path, help="offline copy of pinned Unity registry tarball"
    )
    a = ap.parse_args()
    c = a.companion.resolve()
    lock = j(Path(__file__).with_name("source-lock.json"))
    p = j(c / "physics_profile.json")
    fr = j(c / p["assets"]["full_frames_member"])
    ct = j(c / p["assets"]["contact_member"])
    is_g = p["tool_ids"] == ["grasper_L", "grasper_R"]
    check(is_g or p["tool_ids"] == ["clip_applier"], "known ID")
    vdir = a.visual_dir or c.parent
    loose = j(c / "frames.json")
    check(
        sha((c / "frames.json").read_bytes()) == p["assets"]["loose_frames_sha256"],
        "loose frames checksum",
    )
    near(
        loose["closed_tip_ref_mm"],
        mul(1000, fr["frames"][0]["position_root_m"]),
        "loose/detailed tip",
    )
    near(loose["hinge_center_mm"], [0, 0, 330], "loose hinge")
    models = {}
    for variant in p["assets"]["variants"]:
        fname = variant["file"]
        b = getfile(
            a.frozen if fname == "grasper_closed.glb" and a.frozen else vdir / fname
        )
        check(
            sha(b) == variant["sha256"] == lock["unchanged_visuals"][fname],
            fname + " frozen fingerprint",
        )
        m = Glb(b)
        pose_checks(p, fr, m, is_g)
        models[fname] = m
    b = getfile(c / "proxy_reference.glb")
    proxy = Glb(b)
    ps = j(c / "proxy_spec.json")
    keys = {n["name"] for n in proxy.j["nodes"]}
    check(len(ps["proxies"]) == (11 if is_g else 15), "proxy count")
    for v in ps["proxies"]:
        check(
            v["reference_mesh_node" if is_g else "proxy_node"] in keys,
            "named physical proxy",
        )
    expected_hash = (
        ct["asset_fingerprints_sha256"]["proxy_reference.glb"]
        if is_g
        else j(c / "collision-qa/reproducibility.json")["reconstructed_sha256"][
            "proxy_reference.glb"
        ]
    )
    check(sha(b) == expected_hash, "actual unchanged proxy bytes")
    if is_g:
        grasper_checks(p, ct, fr, models, c)
    else:
        clip_checks(p, ct, fr, models["clip_applier.glb"], c)
    print(
        "PASS",
        p["profile_id"],
        ", ".join(models),
        "— numeric, hierarchy, input, contact and exclusion checks (offline)",
    )
    if a.check_sources:
        source_check(lock, a.repo, a.vendor_tgz)


if __name__ == "__main__":
    main()
