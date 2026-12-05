#!/usr/bin/env python3
"""Assemble/check four *offline-only* sidecars. Never changes tool.json or runs Unity.

  P=assets/instruments/qa/current-case-contact
  python -B "$P/check_sidecars.py" --visual-root /path/to/full/instruments
  # OR from a clean repo with the pinned commits and a hydrated frozen grasper:
  python -B "$P/check_sidecars.py" --grasper /path/to/grasper_closed.glb
  # --write regenerates only the four collision_audit.json after all inputs validate.

The no-flag path uses the frozen grasper in the checkout and reconstructs the
other three full visuals in a temporary directory, not under the checkout. See
capsules/README.md and jaw_boxes/README.md for the expensive distance/cell
replays. This preflight verifies the serialized data, hashes, hierarchy and
binding, not a new distance solve, clinical clearance or runtime behavior.
"""

import argparse
import contextlib
import hashlib
import json
import math
from pathlib import Path
import struct
import subprocess
import sys
import tempfile

HERE = Path(__file__).resolve().parent
INSTRUMENTS = HERE.parents[1]
REPO = INSTRUMENTS.parents[1]
sys.dont_write_bytecode = True
sys.path.insert(0, str(HERE / "capsules"))
from instrument_inputs import MAIN, P144, P147, MEMBERS, VISUAL, blob, lock, materialize

# Refuse to build on silently replaced measurement runs, including otherwise valid JSON.
# New measurements must be reviewed and re-pinned; never use --write as an approval step.
CASE_MAIN = "69cc63df7d9c3062cb56e4356f3798248b5ec2ac"  # case audit owner; not an anatomy result here
FRAGMENTS = {
    "capsules": {
        "grasper": "1cde5264f76fdefe45edab9973098d7a9fa84f69cf298f5501fa6542f37436f3",
        "hook": "29a8ba872e2babf61127d0e0ea6d5071aa4b971fc8682d61a62c7504f1d54970",
        "scissors": "3195f8c8c61ceebb90ef4aa3905bdd7820de797246a1c2fb11231fce0a2dbb6d",
        "clip_applier": "a82d0ce6797201fece4e20eade42ade729121fad253dbb39a8fac0ffc4199f1d",
    },
    "jaw_boxes": {
        "grasper": "dfcff7c4b1d989818082fae3db9b4d9ace031b7257e19da50c1e514de4ca9e1f",
        "clip_applier": "97b8fa9b615ab052228b4c92b561863c565f5ef6b57ecab24c08da61f2cacb58",
        "scissors": "d1f1053825273ffc17a1e03e4d9b754dc39ef03bfe3eaedafff04f16b1bf9986",
    },
}
OFF = dict(
    disabled=True,
    runtime_enabled=False,
    runtime_not_approved=True,
    eligible_for_scoring=False,
    can_stop_motion=False,
)


def require(ok, message):
    if not ok:
        raise ValueError(message)


def number(n):
    require(type(n) in (int, float) and math.isfinite(n), f"not a finite number: {n!r}")
    return n


def vec(v, n):
    require(isinstance(v, list) and len(v) == n, f"expected {n}-vector: {v!r}")
    return [number(x) for x in v]


def frozen_fragment(kind, tool):
    f = HERE / kind / (tool + ".json")
    raw = f.read_bytes()
    h = hashlib.sha256(raw).hexdigest()
    require(h == FRAGMENTS[kind][tool], f"fragment hash changed: {f.relative_to(REPO)}")
    d = json.loads(raw)
    require(
        d["tool"] == tool and d["schema_version"] == 1 and d["runtime_enabled"] is False,
        f"{kind}/{tool} is not a disabled v1 fragment",
    )
    return d, dict(path="../qa/current-case-contact/" + kind + "/" + f.name, sha256=h)


def hierarchy(raw, root):
    require(
        raw[:4] == b"glTF" and struct.unpack_from("<II", raw, 4) == (2, len(raw)) and raw[16:20] == b"JSON",
        "not a full GLB v2 payload",
    )
    g = json.loads(raw[20 : 20 + struct.unpack_from("<I", raw, 12)[0]])
    nodes = {}

    def walk(i, parent):
        n = g["nodes"][i]
        p = "/".join(filter(None, [parent, n["name"]]))
        require(p not in nodes, "duplicate or ambiguous node " + p)
        nodes[p] = n
        for child in n.get("children", []):
            walk(child, p)

    for i in g["scenes"][g.get("scene", 0)]["nodes"]:
        walk(i, "")
    require(
        root in nodes and len(nodes) == len(g["nodes"]) and not g.get("animations"),
        "unexpected scene roots, unreferenced, or animated nodes",
    )
    return nodes, g


def translation(n):
    """All audited attachment nodes are translations in authored glTF; refuse general TRS."""
    if "matrix" in n:
        m = vec(n["matrix"], 16)
        require(m[:12] == [1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1, 0] and m[15] == 1, "non-translation matrix")
        return m[12:15]
    require(
        n.get("rotation", [0, 0, 0, 1]) == [0, 0, 0, 1] and n.get("scale", [1, 1, 1]) == [1, 1, 1],
        "authored rotation/scale differs",
    )
    return vec(n.get("translation", [0, 0, 0]), 3)


def hinge(j, frames, nodes, root):
    path = root + "/" + j["node"]
    side = j["node"].rsplit("_", 1)[1]
    p = translation(nodes[path])
    end = frames[side + "_range_x_deg"]
    a, b = j["closed_deg"], j["open_deg"]
    require(
        side in ("left", "right")
        and j["axis"] == frames["hinge_axis"] == [1, 0, 0]
        and [x / 1000 for x in frames["hinge_center_mm"]] == p
        and end == [0, a or b]
        and (a == 0) != (b == 0),
        "inconsistent hinge origin/angles: " + path,
    )
    return dict(
        node_path=path,
        axis_node_local=j["axis"],
        pivot_tool_root_m=p,
        closed_absolute_local_x_deg=a,
        open_absolute_local_x_deg=b,
        authored_rest=("open" if b == 0 else "closed"),
    )


def rx(p, deg):
    c, s = math.cos(math.radians(deg)), math.sin(math.radians(deg))
    x, y, z = p
    return [x, c * y - s * z, s * y + c * z]


def bounds(lo, hi, limit):
    require(0 <= number(lo) <= number(hi), "invalid directed distance interval")
    return dict(
        lower_mm=lo,
        upper_mm=hi,
        limit_mm=limit,
        verdict=("met" if hi <= limit else "not_met" if lo > limit else "unresolved"),
    )


def capsule(tool, c, idx, root, joints, nodes, g):
    ident = c["id"]
    members = c["node_membership"]
    motion = c["motion"]
    xyz = c["endpoints_root_closed_m"]
    expected = [root + "/" + tool + "_" + s for s in MEMBERS[tool][ident]]
    require(
        c["shape"] == "capsule" and members == expected and len(xyz) == 2,
        "capsule membership or kind differs: " + ident,
    )
    a, b = [vec(v, 3) for v in xyz]
    seg = math.dist(a, b)
    require(seg > 0 and number(c["radius_m"]) > 0, "degenerate capsule: " + ident)
    direction = [(y - x) / seg for x, y in zip(a, b)]
    prims = []
    for path in members:
        mesh = nodes[path]["mesh"]
        for i, p in enumerate(g["meshes"][mesh]["primitives"]):
            count = g["accessors"][p["indices"]]["count"]
            require(p.get("mode", 4) == 4 and count % 3 == 0 and not p.get("targets"), "not rigid triangles")
            prims.append((path, mesh, i, p["attributes"]["POSITION"], p["indices"], count // 3))
    fields = ("node_path", "mesh_index", "primitive", "position_accessor", "index_accessor", "all_triangles")
    require(
        prims == [tuple(x[k] for k in fields) for x in c["primitives"]], "primitive/face membership: " + ident
    )
    path = motion["attachment_path"]
    node = motion["moving_node"]
    if node is None:
        require(
            motion["kind"] == "rigid"
            and path == root
            and not any(n in joints for n in members)
            and all(
                motion[k] is None
                for k in ("pivot_root_m", "axis_root", "closed_local_x_deg", "open_local_x_deg")
            ),
            "invalid rigid binding: " + ident,
        )
        binding = dict(node_path=root, kind="rigid_tool_root")
    else:
        h = joints[path]
        pivot = h["pivot_tool_root_m"]
        closed = h["closed_absolute_local_x_deg"]
        require(
            motion["kind"] == "rotate_about_existing_node"
            and members == [path]
            and path == root + "/" + node
            and motion["file_rest_local_x_deg"] == 0
            and motion["pivot_root_m"] == pivot
            and motion["axis_root"] == h["axis_node_local"]
            and motion["closed_local_x_deg"] == closed
            and motion["open_local_x_deg"] == h["open_absolute_local_x_deg"],
            "invalid moving capsule binding: " + ident,
        )
        local = motion["closed_endpoints_in_authored_node_local_m"]
        require(len(local) == 2, "missing endpoint pair")
        for v, ep in zip(local, xyz):
            at_closed = [a + b for a, b in zip(rx(vec(v, 3), closed), pivot)]
            require(math.dist(ep, at_closed) < 1e-11, "closed tool-root versus authored jaw-local mismatch")
        binding = dict(**h, kind="rotate_about_existing_node", endpoints_in_authored_node_local_m=local)
    exc, enc = c["excess_slack"], c["enclosure"]
    fwd = bounds(exc["lower_bound_mm"], exc["upper_bound_mm"], 0.3)
    require(
        exc["tolerance_mm"] == 0.3
        and exc["cell_budget_reached"] is False
        and enc["zero_visual_underreach_verified"] is True
        and enc["max_mesh_outside_capsule_mm"] == 0
        and 1000 * c["radius_m"] >= enc["max_mesh_vertex_to_finite_axis_mm"]
        and c["passes_0p3_mm_enclosure_and_excess"] is False
        and fwd["verdict"] == "not_met"
        and c["all_single_capsules_impossible_at_0p3_mm"] is True
        and c["eligible_for_scoring"] is False
        and max(number(x["lower_bound_mm"]) for x in c["independent_lower_bounds"]) > 0.3,
        "missing enclosure or excess rejection: " + ident,
    )
    return dict(
        id=ident,
        **OFF,
        offline_role="broad_phase_candidate_only",
        shape="capsule",
        member_node_paths=members,
        binding=binding,
        cap_centers_tool_root_closed_m=xyz,
        cap_a_to_b_unit_direction_tool_root_closed=direction,
        radius_m=c["radius_m"],
        proxy_to_visual_excess=fwd,
        visual_to_proxy_underreach=bounds(0, 0, 0),
        evidence_pointer=f"/capsules/{idx}",
    )


def window_gate(w):
    eps = number(w["projection_area_roundoff_mm2"])
    a = number(w["visual_open_area_mm2"])
    rem = number(w["remaining_open_area_mm2"])
    blocked = number(w["blocked_area_mm2"])
    return (
        0 <= eps <= 1e-8
        and a > 0
        and 0 <= blocked <= eps
        and abs(a - rem) <= eps
        and w["connected_open_components"] == 1
        and abs(number(w["fraction_open"]) - 1) <= eps / a
        and 0 < number(w["clear_test_rectangle_area_mm2"]) <= rem
        and min(number(w["rectangle_to_visual_shadow_mm"]), number(w["rectangle_to_proxy_shadow_mm"])) > 0
    )


def union_of_boxes(tool, j, i, h):
    path = j["node_path"]
    val = j["validation"]
    boxes = j["boxes"]
    require(
        path == h["node_path"]
        and j["node"] == path.rsplit("/", 1)[1]
        and j["root_from_node_rest_translation_m"] == h["pivot_tool_root_m"]
        and j["motion_about_local_x_deg"]
        == [0, h["closed_absolute_local_x_deg"] or h["open_absolute_local_x_deg"]]
        and j["rest_pose"] == ("open_loaded" if h["authored_rest"] == "open" else "closed")
        and j["watertight_positive_consistently_oriented_single_body"] is True
        and len(boxes) == 5,
        "invalid box count or attachment: " + path,
    )
    require(len({b["id"] for b in boxes}) == len(boxes), "duplicate box IDs")
    shapes = []
    for b in boxes:
        x, y, z, w = vec(b["rotation_xyzw"], 4)
        size = vec(b["size_m"], 3)
        vec(b["center_m"], 3)
        require(
            abs(math.hypot(x, y, z, w) - 1) < 1e-10 and min(size) > 0 and b["type"] == "oriented_box",
            "invalid OBB",
        )
        shapes.append(dict(**b, node_path=path, **OFF))
    verdict = {}
    for direction in ("proxy_to_visual_excess", "visual_to_proxy_underreach"):
        e = val[direction]
        g = bounds(e["numerical_lower_bound_mm"], e["numerical_upper_bound_mm"], 0.2)
        require(
            e["tolerance_mm"] == 0.0004
            and g["upper_mm"] - g["lower_mm"] <= 0.000401
            and g["lower_mm"] <= number(e["observed_lower_witness_mm"]) <= g["upper_mm"],
            "unresolved direction interval: " + path,
        )
        verdict[direction] = g
    fwd, rev = [v["verdict"] == "met" for v in verdict.values()]
    require(
        val["both_directions_within_0p2_mm"] is (fwd and rev)
        and val["excess_within_0p2_mm"] is fwd
        and val["underreach_within_0p2_mm"] is rev,
        "direction verdict mismatch: " + path,
    )
    win = val["fenestration"] if tool == "grasper" else None
    require(tool != "grasper" or isinstance(win, dict), "missing projected-window evidence: " + path)
    win_ok = window_gate(win) if win is not None else True
    full = fwd and rev and win_ok
    return dict(
        node_path=path,
        binding=h,
        **OFF,
        evidence_pointer=f"/jaws/{i}",
        boxes=shapes,
        directed_distances_for_union=verdict,
        nonzero_underreach_witnessed=verdict["visual_to_proxy_underreach"]["lower_mm"] > 0,
        grasper_window=(
            {"verdict": ("met" if win_ok else "not_met"), **win}
            if win is not None
            else {"verdict": "not_applicable"}
        ),
        geometry_only_gate="met" if full else "not_accepted",
        offline_role="reference_geometry_only" if full else "rejected_for_bite_geometry",
    )


def cross_base(tool, visual_lock, selector, frames, jaw_inputs):
    """Compare main leaves, not whole tool directories or unrelated optional skins.

    Equal absence is NOT an equality proof for a model: those bytes come from the
    explicit donor instead. Hash compiled payloads against the accepted pickup.
    Canonical grasper/clip root frame JSON includes #147-only action metadata;
    compare its motion keys to both main roots, not unrelated metadata fields.
    """
    visual_path = visual_lock["visual_path"]
    root = "assets/instruments/" + tool + "/"
    fields = sorted(
        {
            visual_path,
            root + "tool.json",
            root + "frames.json",
            *jaw_inputs,
            *([root + "source/build.py"] if tool == "hook" else []),
        }
    )

    def tree(rev):
        entries = subprocess.check_output(
            ["git", "-C", str(REPO), "ls-tree", "-r", rev, "--", *fields], text=True
        )
        by_path = {}
        for line in entries.splitlines():
            meta, path = line.split("\t", 1)
            mode, kind, oid = meta.split()
            require(kind == "blob", "unexpected nonfile: " + path)
            by_path[path] = (mode, oid)
        return by_path

    a, b = tree(MAIN), tree(CASE_MAIN)
    require(a == b, tool + ": canonical source path changed across main bases")
    for path, x in jaw_inputs.items():
        if x["commit"] == MAIN:
            require(path in b and b[path][1] == x["git_blob"], "main dependency no longer identical: " + path)
    stage = "not_shipped_at_either_main_pin"
    if root + "frames.json" in b:
        old = json.loads(blob(REPO, CASE_MAIN, root + "frames.json")[0])
        require(
            all(
                frames[k] == old[k]
                for k in (
                    "glb_unit",
                    "hinge_axis",
                    "hinge_center_mm",
                    "left_range_x_deg",
                    "right_range_x_deg",
                    "closed_tip_ref_mm",
                )
            ),
            "main-to-loader motion/frame discrepancy: " + tool,
        )
        stage = "identical_motion_fields_on_both_main_pins_and_loader_selector"
    if tool == "grasper":
        pointer = blob(REPO, CASE_MAIN, visual_path)[0].decode("ascii").splitlines()
        require(
            "oid sha256:" + visual_lock["visual_sha256"] in pointer
            and "size " + str(visual_lock["visual_bytes"]) in pointer,
            "new main grasper LFS OID/size mismatch",
        )
    else:
        require(visual_path not in b, "canonical full visual availability changed; re-audit hydration")
    donors = {}
    if tool == "hook":
        path = root + "source/build.py"
        donors[path] = blob(REPO, P144, path)[1]
        require(
            donors[path]["git_blob_sha1"] == blob(REPO, P147, path)[1]["git_blob_sha1"],
            "#144/#147 hook source mismatch",
        )
    require(
        root + "tool.json" not in b and selector["visual"] == VISUAL[tool][0],
        "canonical selector availability differs",
    )
    return dict(
        instrument_only_main_pin=MAIN,
        refreshed_case_main_pin_comparison_only=CASE_MAIN,
        case_fit_report_directory_relative_to_sidecar="../qa/current-case-contact/case_fit/",
        case_fit_evaluated_by_this_preflight=False,
        runtime_behavior_evaluated=False,
        main_blobs_identical_at_both_commits={path: a[path][1] for path in sorted(a)},
        absent_at_both_main_commits=sorted(set(fields) - a.keys()),
        root_frame_motion_check=stage,
        extra_donor_inputs=donors,
        scope="Compared these instrument inputs only; missing main files are not equivalence evidence. Canonical overlays use the same pinned #147 selector/frames and verified full-payload hash for both bases. No carry-forward of anatomy or Unity behavior.",
    )


def assembled(tool, visual_root):
    root = tool + "_root"
    file, size, digest = VISUAL[tool]
    raw = (visual_root / tool / file).read_bytes()
    cap, cref = frozen_fragment("capsules", tool)
    # Verifies pinned Git blobs, accepted payload SHA/size, grasper LFS OID and marked clip BIN.
    actual, selector, frames = lock(REPO, tool, raw)
    require(
        cap["visual_lock"] == actual
        and selector["tool_ids"] == cap["tool_ids"]
        and selector["visual"] == file
        and frames["glb_unit"] == "m"
        and selector["distal_axis"] == [0, 0, 1]
        and cap["usable_as_tip_blocker_without_narrow_phase"] is False
        and cap["normalized_open_range"] == [0, 1],
        tool + ": visual, descriptor or capsule units/bindings disagree",
    )
    nodes, g = hierarchy(raw, root)
    require(translation(nodes[root]) == [0, 0, 0], "unexpected root frame")
    tip = root + "/" + selector["tip_node"]
    tip_pos = translation(nodes[tip])
    tip_m = [v / 1000 for v in frames["closed_tip_ref_mm"]]
    require(math.dist(tip_pos, tip_m) < 1e-11, "fixed marker/frames discrepancy: " + tip)
    joints = {root + "/" + j["node"]: hinge(j, frames, nodes, root) for j in selector["jaws"]}
    require(
        set(joints)
        == ({root + "/" + tool + "_jaw_" + s for s in ("left", "right")} if tool != "hook" else set()),
        tool + ": canonical active hinge set changed",
    )
    require([c["id"] for c in cap["capsules"]] == list(MEMBERS[tool]), "wrong capsule count or IDs")
    caps = [capsule(tool, c, i, root, joints, nodes, g) for i, c in enumerate(cap["capsules"])]
    all_meshes = {path for path, n in nodes.items() if "mesh" in n}
    covered = [n for c in caps for n in c["member_node_paths"]]
    excluded = set(cap["excluded_mesh_nodes"])
    require(
        len(set(covered)) == len(covered)
        and not (set(covered) & excluded)
        and set(covered) | excluded == all_meshes,
        tool + ": missing/overlapping/excluded mesh groups",
    )
    source = {"capsules": cref}
    unions = []
    jaw_inputs = {}
    if joints:
        jaw, source["jaw_boxes"] = frozen_fragment("jaw_boxes", tool)
        jl = jaw["visual_lock"]
        require(
            jaw["tool_ids"] == selector["tool_ids"]
            and jaw["production_contact_data"] is False
            and jaw["target_each_direction_mm"] == 0.2
            and jaw["comparison_tolerance_mm"] == 0.0004
            and jl["pinned_main_commit"] == MAIN
            and jl["canonical_selector_commit"] == P147
            and jl["selected_visual"] == actual["visual_path"]
            and jl["full_visual_size_bytes"] == size
            and jl["full_visual_sha256"] == digest,
            tool + ": jaw provenance or gate mismatch",
        )
        jaw_inputs = jl["input_blobs"]
        for path, source_blob in jaw_inputs.items():
            rev = source_blob["commit"]
            require(rev in (MAIN, P147), "unexpected jaw provenance pin")
            _, item = blob(REPO, rev, path)
            require(
                (item["git_blob_sha1"], item["sha256"]) == (source_blob["git_blob"], source_blob["sha256"]),
                "input blob changed: " + path,
            )
        require([j["node_path"] for j in jaw["jaws"]] == list(joints), "missing/duplicate/reordered jaw")
        unions = [union_of_boxes(tool, j, i, joints[j["node_path"]]) for i, j in enumerate(jaw["jaws"])]
        reported = (
            "GEOMETRIC_TARGET_MET_OFFLINE_ONLY"
            if all(j["geometry_only_gate"] == "met" for j in unions)
            else "REVIEW_ONLY_TARGET_NOT_MET"
        )
        require(jaw["status"] == reported, tool + ": jaw verdict does not account for miss/excess/window")
    else:
        require(
            not (HERE / "jaw_boxes" / (tool + ".json")).exists()
            and frames["hinge_axis"] is None
            and frames["hinge_center_mm"] is None,
            "rigid hook must not have a jaw, hinge or jaw-box fragment",
        )
    return dict(
        schema_version=1,
        document_type="offline_collision_audit",
        tool=tool,
        tool_ids=selector["tool_ids"],
        **OFF,
        unity_tested=False,
        replaces_runtime_descriptors=False,
        usage={
            "positive_proxy_hit_confirms_contact": False,
            "jaw_box_miss_rules_out_contact": False,
            "do_not_emit_events": True,
            "do_not_apply_contact_offset": True,
            "required_for_confirmed_contact": "Separate verified narrow phase on the actual moving parts and unchanged semantic eligibility; check continuous motion separately.",
        },
        model={
            "filename_relative_to_sidecar": file,
            "canonical_repo_path": actual["visual_path"],
            "sha256": digest,
            "bytes": size,
            "selected_from": actual["selection"],
            "frames_from": actual["frames"],
            "main_geometry_pin": MAIN,
            **({"hook_build_source_commit": P144} if tool == "hook" else {}),
            "availability": "Canonical destination in hydrated instrument pickup; not a claim that this branch ships the full visual.",
        },
        frame={
            "space": "glTF right-handed; no import flip, scale, skin or root-to-tip offset",
            "length_unit": "m",
            "error_unit": "mm",
            "area_unit": "mm^2",
            "angle_unit": "deg",
            "root_node_path": root,
            "distal_axis": [0, 0, 1],
            "up_axis": [0, 1, 0],
            "fixed_tip_reference_node_path_not_an_action": tip,
            "q": "normalized openness: 0 closed, 1 open",
            "absolute_node_angle": "closed_absolute_local_x_deg + q * (open_absolute_local_x_deg - closed_absolute_local_x_deg)",
            "capsule_binding": "Sphere centers, not poles. Either rotate closed ROOT centers about pivot by q*(open-closed) OR parent authored-node-local centers to the posed node. Never both; rigid groups follow root.",
            "box_binding": "Five-box solid union per moving jaw. center_m in exact authored jaw node; size_m is FULL length along box XYZ axes; rotation_xyzw actively rotates those axes into jaw-local space. Apply named node transform once.",
            "distance_scope": "Of closed solids; per rigid group throughout authored jaw travel. No certification of trajectories against tissues.",
        },
        cross_base_instrument_continuity=cross_base(tool, actual, selector, frames, jaw_inputs),
        source_fragments_relative_to_sidecar=source,
        capsule_envelopes={
            "offline_role": "conservative broad phase only; a candidate is not a blocker or contact",
            "excluded_mesh_nodes": cap["excluded_mesh_nodes"],
            "shapes": caps,
        },
        jaw_box_unions={
            "applicability": ("applicable_to_two_moving_nodes" if joints else "not_applicable_rigid_hook"),
            "error_scope": "Both directed distances apply to the union on a jaw, NOT to each of its boxes. Nonzero miss precludes using absence to exclude contact.",
            "jaws": unions,
        },
    )


def main():
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    group = ap.add_mutually_exclusive_group()
    group.add_argument(
        "--visual-root", type=Path, help="directory of <tool>/<full visual>; all four SHA-256s must match"
    )
    group.add_argument(
        "--grasper",
        type=Path,
        help="hydrated frozen grasper; reconstruct the other three outside the checkout",
    )
    ap.add_argument(
        "--write",
        action="store_true",
        help="write validated sidecars; default compares all four byte-for-byte",
    )
    a = ap.parse_args()
    require(__debug__, "run without -O (upstream source checks use assertions)")
    with contextlib.ExitStack() as stack:
        if a.visual_root:
            vis = a.visual_root
        else:
            vis = Path(stack.enter_context(tempfile.TemporaryDirectory())) / "instruments"
            frozen = a.grasper or INSTRUMENTS / "grasper" / VISUAL["grasper"][0]
            require(
                frozen.is_file() and frozen.read_bytes()[:4] == b"glTF",
                "hydrate grasper_closed.glb or supply --grasper/--visual-root; pointer text is not a model",
            )
            materialize(REPO, vis, frozen)
        records = {t: assembled(t, vis) for t in VISUAL}
    seen = set()
    total_caps = total_jaws = total_boxes = met = 0
    for t, d in records.items():
        caps = d["capsule_envelopes"]["shapes"]
        jaws = d["jaw_box_unions"]["jaws"]
        ids = [b["id"] for j in jaws for b in j["boxes"]]
        require(not set(ids) & seen and len(set(ids)) == len(ids), "duplicate box ID")
        seen.update(ids)
        total_caps += len(caps)
        total_jaws += len(jaws)
        total_boxes += len(ids)
        met += sum(j["geometry_only_gate"] == "met" for j in jaws)
    require(
        (len(records), total_caps, total_jaws, total_boxes) == (4, 11, 6, 30),
        "cross-tool shape counts do not match reviewed set",
    )
    expected = {
        INSTRUMENTS
        / t
        / "collision_audit.json": (
            json.dumps(d, ensure_ascii=False, indent=2, allow_nan=False) + "\n"
        ).encode()
        for t, d in records.items()
    }
    if a.write:
        for f, data in expected.items():
            f.parent.mkdir(parents=True, exist_ok=True)
            f.write_bytes(data)
    for f, data in expected.items():
        require(
            f.is_file() and f.read_bytes() == data,
            "missing, stale or edited sidecar: " + str(f.relative_to(REPO)),
        )
    print(
        f"{len(records)} sidecars match; {total_caps} capsules: 0 within 0.300 mm; {total_boxes} boxes, {met}/{total_jaws} jaw unions within both 0.200 mm limits and window gate if applicable."
    )
    print(
        "All shapes disabled and runtime-not-approved. No contact, scoring or motion-stop permission. Untested in Unity"
    )


if __name__ == "__main__":
    try:
        main()
    except (
        ValueError,
        KeyError,
        OSError,
        subprocess.SubprocessError,
        AssertionError,
        TypeError,
        IndexError,
    ) as e:
        raise SystemExit(f"FAIL CLOSED — {type(e).__name__}: {e}") from e
