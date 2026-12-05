"""Verify a #147 reconciled handoff, or reconstruct its byte-identical ZIP using the original Chang transfer plus the Git-published case additions. Standard library only; does not fetch, execute archive members, modify Git, or extract archives."""

import argparse, hashlib, io, json, zipfile
from pathlib import Path, PurePosixPath

PIN = "1a3191f2f9a827593aa061f896d4e989dba5c05e"
ORIG = "original/four-tool-loader-pickup-final.zip"
CLIP = "cases/action-handoff-current.zip"
SC = "cases/scissors_147_current_1a3191f2_qa.zip"
SEED = "95dcaa4d73c14795a13dc90a199c3c09bd25ef7e862fc6dbd23aeed385e46b5d"
KNOWN = {
    ORIG: (
        "58af2921b907f70292c828037074c72dece68d819091cbe41429de6e26ed2138",
        "ARCHIVE_SHA256SUMS.txt",
    ),
    CLIP: (
        "cb73a1a32030734e263a3440bbc84a0cac7116a5b58ffa0c91ef20fb52c1327f",
        "MANIFEST.sha256",
    ),
    SC: ("6dc61c179e2f60406e05401e5517924bcdc4e2c3e045165b7436a2c1e35fff66", "SHA256SUMS.txt"),
}
DOCS = ("README.md", "MANIFEST.json", "MAIN_DRIFT.json", "verify_pickup.py")
sha = lambda b: hashlib.sha256(b).hexdigest()


def require(test, msg):
    if not test:
        raise ValueError(msg)


def checked(data, path):
    dig, checks = KNOWN[path]
    require(sha(data) == dig, "Wrong sealed input: " + path)
    z = zipfile.ZipFile(io.BytesIO(data))
    names = z.namelist()
    require(
        len(set(names)) == len(names) and z.testzip() is None, path + " ZIP CRC or duplicate"
    )
    expected = {}
    for s in z.read(checks).decode().splitlines():
        digest, n = s.split(None, 1)
        n = n.lstrip("*")
        require(
            n not in expected and not n.startswith("/") and ".." not in PurePosixPath(n).parts,
            "Unsafe hash list",
        )
        expected[n] = digest
    require(set(expected) == set(names) - {checks}, path + " checksum-list coverage")
    require(all(sha(z.read(n)) == h for n, h in expected.items()), path + " member checksum")
    return z


def validate(rows):
    require(set(rows) == set(DOCS) | set(KNOWN), "Unexpected or missing outer members")
    m = json.loads(rows["MANIFEST.json"])
    d = json.loads(rows["MAIN_DRIFT.json"])
    require(
        m["case_pin"] == PIN
        and d["reference_pin"] == PIN
        and m["main_comparison_sha256"] == sha(rows["MAIN_DRIFT.json"]),
        "pin/drift binding",
    )
    require(m["applies_to_later_observed_main"] is False, "misleading applicability")
    zs = {p: checked(rows[p], p) for p in KNOWN}
    for item in m["inputs"]:
        p = item["transfer_path"]
        require(
            item["bytes"] == len(rows[p])
            and item["sha256"] == KNOWN[p][0]
            and item["members"] == len(zs[p].namelist()),
            p + " ledger",
        )
    require({x["transfer_path"] for x in m["inputs"]} == set(KNOWN), "binding coverage")
    o, c, s = [zs[k] for k in (ORIG, CLIP, SC)]
    bm = json.loads(o.read("binary-manifest.json"))
    require(
        len(bm["files"]) == 14
        and sha(o.read("binary-manifest.json")) == m["base_binary_manifest_sha256"],
        "original model manifest",
    )
    for f in bm["files"]:
        b = o.read("payload/" + f["path"])
        require(len(b) == f["bytes"] and sha(b) == f["sha256"], "immutable model: " + f["path"])
    roll = bm["rollback"]
    require(
        sha(o.read(roll["path"])) == roll["sha256"] == m["base_rollback_sha256"],
        "original rollback",
    )
    require(
        c.read("STATION_SEEDS.json") == s.read("reports/actions-station-seeds.json")
        and sha(c.read("STATION_SEEDS.json")) == SEED == m["shared_seed_sha256"],
        "different station seeds",
    )
    poses = json.loads(s.read("POSES_CURRENT.json"))
    clips = json.loads(c.read("ACTION_INTERFACE_CURRENT.json"))
    replay = json.loads(s.read("reports/clean-replay-current.json"))
    require(
        poses["cohort_pin"] == clips["pin"] == PIN and replay["status"] == "PASS",
        "case QA pin or clean replay",
    )
    require(
        sha(c.read("ACTION_INTERFACE_CURRENT.json"))
        == json.loads(s.read("reports/final-clip-join.json"))["peer_action_interface_sha256"],
        "peer clip mismatch",
    )
    sv = json.loads(s.read("reports/SUMMARY_CURRENT.json"))["targets"]
    require(
        len(poses["targets"]) == 4 and set(poses["targets"]) == set(m["targets"]), "target list"
    )
    for k, p in poses["targets"].items():
        ca, n = k.split("/")
        q = m["targets"][k]
        f = clips["cases"][ca][n]
        v = f["conditional_fixture"]
        require(
            v["full_pass_guarded_static_geometry"]
            and q["intact_fat_guarded_upper_mm"]
            == f["further_tests"]["intact_guarded_longest_upper_bound_mm"]
            == 0,
            k + " exposure",
        )
        require(
            q["clip_span_lower_mm"] == f["profile"]["longest_guarded_lower_bound_mm"]
            and q["clip_stock_both"] == v["stock_probe_and_centers_pass"],
            k + " clip",
        )
        require(
            q["opposite_lower_mm"]
            == min(p["opposite_tube_certified_continuous_lower_bound_mm_by_tier"].values())
            and q["jaw_open_each_deg"] == p["start_left_right_deg"][1]
            and q["retained_clips_lower_mm"]
            == p["retained_formed_metal_minimum_continuous_clearance_mm_per_clip"]
            and min(q["retained_clips_lower_mm"]) > 0,
            k + " clearance",
        )
        require(
            q["stock_scissors_gap_mm"] == p["stock_target_probe_signed_gap_mm"] > 0
            and p["stock_target_probe_overlap"] is False
            and q["stock_other_overlaps_mm"] == p["stock_other_tube_overlaps"],
            k + " stock",
        )
        require(
            q["fitted_s"] == p["fitted_normalized_s"]
            and q["root_case_quat_xyzw"] == p["root_case_quaternion_xyzw"]
            and q["root_case_t_mm"]
            == [r[3] for r in p["matrix_tool_root_mm_to_case_mm_row_major_4x4"][:3]],
            k + " transform",
        )
        require(
            q["nonfat_context_contacts"]
            == sv[k]["secondary_snapshot_intersections_context_organs"]
            and q["nonfat_context_contacts"]
            and p["whole_scene_collision_free"] is False
            and p["gameplay_status"] == "not verified",
            k + " scene limits",
        )
        require(
            all(v > 0 for v in p["finite_land_inside_left_right_mm"]), k + " no positive target"
        )
    q = m["targets"]["case_004/cystic_duct"]
    require(
        q["jaw_open_each_deg"] == 11
        and q["opposite_lower_mm"] >= 2.669
        and q["retained_clips_lower_mm"][0] >= 0.621
        and q["retained_clips_lower_mm"][1] >= 0.222
        and 0.946 < q["stock_scissors_gap_mm"] < 0.948,
        "stale case_004 duct",
    )
    return m


def make(rows):
    validate(rows)
    out = io.BytesIO()
    with zipfile.ZipFile(out, "w") as z:
        for p in sorted(rows):
            # Store even the small ledger uncompressed. No zlib-version dependence or double compression.
            i = zipfile.ZipInfo(p, (2026, 12, 5, 0, 0, 0))
            i.create_system = 3
            i.external_attr = 0o100644 << 16
            z.writestr(i, rows[p], compress_type=zipfile.ZIP_STORED)
    return out.getvalue()


def main():
    a = argparse.ArgumentParser(description=__doc__)
    g = a.add_mutually_exclusive_group(required=True)
    g.add_argument("--archive", type=Path)
    g.add_argument("--original", type=Path)
    a.add_argument("--out", type=Path, help="Optional new output for --original")
    a.add_argument("--expect", help="Independent outer ZIP SHA-256, e.g. from PR 147")
    o = a.parse_args()
    if o.archive:
        b = o.archive.read_bytes()
        z = zipfile.ZipFile(io.BytesIO(b))
        require(
            z.testzip() is None and len(z.namelist()) == len(set(z.namelist())), "bad outer ZIP"
        )
        validate({n: z.read(n) for n in z.namelist()})
    else:
        root = Path(__file__).resolve().parent
        rows = {n: (root / n).read_bytes() for n in list(DOCS) + [CLIP, SC]}
        rows[ORIG] = o.original.read_bytes()
        b = make(rows)
    h = sha(b)
    require(not o.expect or h == o.expect, "outer SHA-256 mismatch")
    if o.out:
        require(o.original and not o.out.exists(), "output must be a new path for --original")
        o.out.write_bytes(b)
    print(
        "PASS: 3 immutable archives, 14 GLBs, rollback, all manifest members, shared seeds and 4 correct conditional geometry rows; 0 intended scissors probe hits."
    )
    print(h, len(b), "bytes")


if __name__ == "__main__":
    main()
