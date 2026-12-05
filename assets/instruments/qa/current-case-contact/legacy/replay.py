#!/usr/bin/env python3
"""Retarget historical geometry, never case or model files in Git. Fresh private work area required."""

import argparse, csv, importlib.util, io, json, os, shutil, subprocess, sys, zipfile
from pathlib import Path
from types import SimpleNamespace
import numpy as np
from hydrate import (
    MAIN,
    P139,
    P144,
    P147,
    B,
    CASES,
    SID,
    FIVE,
    H,
    archive,
    blob,
    git,
    private_dir,
    lock,
    scoped,
    save,
)


def mod(file, changes=()):
    code = file.read_text()
    sys.path.insert(0, str(file.parent))
    d = {"__name__": "legacy_adapter", "__file__": str(file)}
    for old, new in changes:
        assert code.count(old) == 1, repr(old)
        code = code.replace(old, new)
    exec(compile(code, str(file), "exec"), d)
    return d


def copy(p, q):
    q.parent.mkdir(exist_ok=True, parents=True)
    shutil.copyfile(p, q)


def read(p):
    return json.loads(p.read_bytes())


def write(p, x):
    save(
        p,
        (
            json.dumps(
                x,
                indent=2,
                sort_keys=True,
                allow_nan=False,
                default=lambda n: n.tolist() if isinstance(n, np.ndarray) else n.item(),
            )
            + "\n"
        ).encode(),
    )


def cap(name):
    return SRC / B / name


def cfile(c, name):
    return CACHE / "assets" / c / name


def vis(tool):
    return (
        CACHE
        / B
        / tool
        / {
            "grasper": "grasper_closed.glb",
            "clip_applier": "clip_applier_loader.glb",
            "scissors": "scissors.glb",
            "hook": "hook.glb",
        }[tool]
    )


def git_source(pin, folders):
    archive(REPO, pin, folders, SRC)


def rollback():
    # Keep complete original evidence tree for the negative control, foreign JSON never escapes private scratch.
    P = "assets/instruments/lod-scissors-checkpoint/"
    E = P + "evidence/cases/"
    v = P + "verification/snapshot-64de7da/"
    git_source(P139, [P, B + "scissors", B + "TOOL_SPEC.md"])
    ctrl = subprocess.run(
        [
            sys.executable,
            "-B",
            SRC / P / "evidence/checkpoint/replay.py",
            "--require-runtime-acceptance",
        ],
        cwd=SRC,
        capture_output=True,
        text=True,
    )
    assert ctrl.returncode == 3, ctrl.stderr
    print("original historical gate exit 3")
    f = SRC / v / "replay.py"
    d = mod(
        f,
        [
            ("64de7dae8d29b2a7648f5bee1cd248928729036e", MAIN),
            ("==[10,1,2]", '==[len(ma["structures"]),1,2]'),
            (
                "assert len(assets)==28",
                "assert len(assets)==len(set(paths)) and len(assets)==32",
            ),
        ],
    )
    d["C"].mkdir(exist_ok=True)
    (d["C"] / "blobs").symlink_to(CACHE, target_is_directory=True)
    d["B"] = CACHE
    d["tr"] = lambda rev: {
        p.decode(): oid.decode()
        for line in git(REPO, "ls-tree", "-r", rev).splitlines()
        for head, p in [line.split(b"\t", 1)]
        for oid in [head.split()[2]]
    }

    def src(p, rev=MAIN):
        b = blob(REPO, rev, p)
        dest = d["C"] / ("pin" if rev == MAIN else "release") / p
        save(dest, b)
        assert d["blob"](b) == d["TREES"][rev][p]
        return b

    d["src"] = src
    d["get"] = lambda f, u: f.read_bytes()
    d["main"](SimpleNamespace(dotnet=DOT, out=W / "snapshot.json"))
    r = read(W / "snapshot.json")
    assert r["case_pin"] == MAIN
    b = mod(SRC / v / "blade_center_witness.py")
    b["pin"] = lambda path: b["SCR"] / path
    for p, h in b["LOCK"].items():
        content = blob(REPO, b["PR"], p)
        assert H(content) == h
        save(b["SCR"] / p, content)
    # Helper modules used by snapshot and witness are the same Git bytes.
    geo = b["choose_and_certify"]()
    res = {
        "historical_gate_exit": ctrl.returncode,
        "current": r["decision"],
        "variants": {},
        "scene": {},
        "shifted_disk_safe_radius_mm": geo["safe_radius_downrounded_mm"],
        "original_disk_radius_mm": geo["old_center_clearance_mm"],
        "models": {k: z["sha256"] for k, z in r["tools"].items()},
    }
    for k, t in r["four_target_results"].items():
        fam = t["current_families"]
        res["variants"][k] = {
            "max_fit_vs_compiled_point_error_mm": t[
                "compiled_CSharp_vs_float32_max_center_delta_mm"
            ],
            "sidecar_vs_ring_mm": t["max_sidecar_minus_ring_center_mm"],
            "current_sections": {
                n: {
                    i: w[i]
                    for i in [
                        "D_up_mm",
                        "R_up_mm",
                        "band_total_margin_mm",
                        "finite_per_side_margin_mm",
                        "swept_nonempty_events",
                        "pass_band_and_finite",
                    ]
                }
                | w["independent_QA"]
                for n, w in fam.items()
            },
            "fixed_band_and_disk_mm": [
                t["active_runtime_conservative"][n]
                for n in ["band_total_margin_mm", "finite_per_side_margin_mm"]
            ],
            "relocated_disk_reserve_mm": geo["safe_radius_downrounded_mm"]
            - t["active_runtime_conservative"]["R_up_mm"],
        }
    for c, s in r["scene_cases"].items():
        res["scene"][c] = s["scenario"]
    write(W / "compiled-lines.json", r["csharp_line_receipt"])
    return res


def hook():
    git_source(P144, [B + "hook"])
    q = cap("hook")
    copy(vis("hook"), q / "hook.glb")
    d = mod(q / "source/check_cases.py")
    d["SHA"] = {
        c: [H(cfile(c, "centerlines.json").read_bytes())]
        + [lock(REPO, MAIN, f"assets/{c}/{n}.glb")[0] for n in SID]
        for c in CASES
    }
    r = d["run"](CACHE / "assets", CACHE / "assets")
    assert all(
        v["geometry_fidelity"] == "exact_sha256_pinned_repo_glb"
        for v in r["cases"].values()
    )
    return {
        c: {
            "sidecar_gap_mm": v["centerline_sample_gap_minus_nominal_radii_mm"],
            "original_wall_gap_mm": v["measured_nearest_surface_pair_mm"],
            "reconstruction_residual_mm_not_used": v[
                "reconstruction_to_actual_bidirectional_max_vertex_distance_mm"
            ],
            "chosen_sign": v["chosen_fixture"]["transverse_axis_sign"],
            "chosen_clearance_mm": v["chosen_fixture"]["distance_to_tube_mesh_mm"],
            "chosen_minimum_mm": v["chosen_fixture"]["min_mm"],
            "alternate_minimum_mm": v["alternate_fixture_minimum_mm"],
        }
        for c, v in r["cases"].items()
    }


def scissors():
    git_source(
        P147,
        [
            B + "scissors",
            B + "optional-visuals/laparoscopic-instrument-finishes-v1.zip",
        ],
    )
    p = cap("scissors")
    q = p / "qa"
    scoped(
        [
            sys.executable,
            p / "source/build.py",
            "--archive",
            cap("optional-visuals/laparoscopic-instrument-finishes-v1.zip"),
            "--out",
            W / "rebuild",
        ]
    )
    assert (W / "rebuild/scissors.glb").read_bytes() == vis("scissors").read_bytes()
    copy(vis("scissors"), p / "scissors.glb")
    copy(
        W / "rebuild/companion/proxy_reference.glb", p / "companion/proxy_reference.glb"
    )
    scoped([sys.executable, q / "measure_tool.py", "--grasper", vis("grasper")])
    scoped(
        [
            sys.executable,
            q / "case_replay.py",
            "--repo",
            REPO,
            "--revision",
            MAIN,
            "--cache",
            CACHE / "objects",
            "--dotnet",
            DOT,
            "--output",
            q / "current-cases.json",
        ]
    )
    scoped(
        [
            sys.executable,
            q / "join_fixtures.py",
            "--repo",
            REPO,
            "--cache",
            CACHE / "objects",
        ]
    )
    r = read(q / "fit-comparison.json")
    cs = read(q / "current-cases.json")
    me = read(q / "tool-measurements.json")
    res = {
        "aperture_radius_mm": me["finite_aperture_open"]["radius_mm"],
        "target_comparisons": r["comparisons"]["current"]["targets"],
        "six_poses_per_case": {},
        "original_wall_gap_mm": {},
        "slots": {},
    }
    for c, v in r["actual_clearance_fixture_examples"].items():
        res["original_wall_gap_mm"][c] = v["true_faceted_wall_minimum_mm"]
        res["six_poses_per_case"][c] = [
            {
                "axis": x["fixed_orientation_direction"],
                "degrees": x["jaw_each_deg"],
                "mesh_distances_mm": {
                    part: {
                        k: {
                            "hit": j["intersects"],
                            "distance": j["surface_distance_mm"],
                        }
                        for k, j in sr.items()
                    }
                    for part, sr in x["results"].items()
                },
            }
            for x in v["poses"]
        ]
    res["model_keys"] = list(me)
    res["slots"] = {k: v for k, v in me.items() if "slot" in k or "wall" in k}
    return res


def clip_base():
    git_source(MAIN, [B + "clip_applier/companion"])
    p = cap("clip_applier/companion")
    q = p / "proxy_reference.glb"
    z = zipfile.ZipFile(p / "proxy_reference.glb.zip")
    save(q, z.read(q.name))
    base = CACHE / B / "clip_applier/reference/clip_applier.glb"
    out = subprocess.check_output(
        [
            sys.executable,
            "-B",
            p / "geometry/clip_geometry.py",
            "--visual",
            base,
            "--companion",
            p,
            "--check",
        ],
        text=True,
    )
    return json.loads(out)


def playback():
    git_source(MAIN, ["pipeline/step_targets.py"])
    s = {}
    for c in CASES:
        p = W / c
        shutil.copytree(CACHE / "assets" / c, p)
        raw = (p / "step_targets.json").read_bytes()
        scoped([sys.executable, SRC / "pipeline/step_targets.py", p])
        q = p / "step_targets.json"
        r = read(q)
        s[c] = {
            "target_file_byte_identical": raw == q.read_bytes(),
            "structured_equal": json.loads(raw) == r,
            "current_sha256": H(raw),
            "regenerated_sha256": H(q.read_bytes()),
            "stops": {
                t: {
                    "three_clip_s": [v["s"] for v in r["steps"]["clip_" + t]["clips"]],
                    "cut_s": r["steps"]["divide_" + t]["cut"]["s"],
                }
                for t in ["duct", "artery"]
            },
        }
        assert s[c]["structured_equal"]
    return s


def grasper():
    dname = "grasper/companion-v2/"
    git_source(
        MAIN, [B + dname + "anatomy/assess_cases.py", B + dname + "proxy_spec.json"]
    )
    p = cap(dname)
    d = mod(p / "anatomy/assess_cases.py")
    d["CASE_INFO"] = {}
    d["PIN"] = MAIN
    d["BASE"] = d["BASE"].replace("685fc948f9b03047f36ff7ca0f9298aaa194be36", MAIN)
    d["MEDIA"] = d["MEDIA"].replace("685fc948f9b03047f36ff7ca0f9298aaa194be36", MAIN)
    for c in CASES:
        pre = "assets/" + c + "/"
        info = lambda name: (
            git(REPO, "rev-parse", MAIN + ":" + pre + name).decode().strip(),
            *lock(REPO, MAIN, pre + name),
        )
        d["CASE_INFO"][c] = (
            "withheld",
            info("gallbladder.glb"),
            info("liver.glb"),
            git(REPO, "rev-parse", MAIN + ":" + pre + "manifest.json").decode().strip(),
        )
    out = W / "grasper"
    sys.argv = [
        "assess_cases",
        "--assets",
        str(CACHE / "assets"),
        "--visual",
        str(vis("grasper")),
        "--spec",
        str(p / "proxy_spec.json"),
        "--out",
        str(out),
    ]
    d["main"]()
    res = {}
    rows = list(csv.DictReader((out / "pose_search.csv").open()))
    sec = list(csv.DictReader((out / "section_calipers.csv").open()))
    for c in CASES:
        rr = [r for r in rows if r["case_id"] == c]
        ss = [r for r in sec if r["case_id"] == c]
        res[c] = {
            "search_stations_and_modes": len(rr),
            "section_count": len(ss),
            "results": {
                k: sum(r["result"] == k for r in rr)
                for k in sorted({r["result"] for r in rr})
            },
            "sections_fitting_2d_wedge_some_sampled_yaw": sum(
                float(r["sampled_yaws_fitting_entire_section"]) > 0 for r in ss
            ),
        }
    return res


def cli():
    global REPO, CACHE, W, SRC, DOT, BASEWORK
    p = argparse.ArgumentParser()
    p.add_argument(
        "task",
        choices=[
            "rollback",
            "hook",
            "scissors",
            "clip_base",
            "playback",
            "grasper",
            "action",
            "blades",
            "reach",
            "regions",
            "controls",
            "clip_variant",
            "clip_active_gauge",
            "merged_runtime",
        ],
    )
    p.add_argument("--repo", type=Path, required=True)
    p.add_argument("--cache", type=Path, required=True)
    p.add_argument("--work", type=Path, required=True)
    p.add_argument("--dotnet", default="dotnet")
    a = p.parse_args()
    os.umask(0o077)
    assert __debug__
    REPO = a.repo.resolve()
    CACHE = private_dir(a.cache, REPO)
    BASEWORK = private_dir(a.work, REPO)
    assert not BASEWORK.is_relative_to(CACHE) and not CACHE.is_relative_to(BASEWORK)
    DOT = a.dotnet
    W = BASEWORK / a.task
    W.mkdir(exist_ok=False)
    SRC = W / "source"
    SRC.mkdir()
    manifest = read(CACHE / "verified.json")
    assert manifest["main"] == MAIN and manifest["instruments"] == P147
    # Don't trust cache provenance alone; re-check actual current bytes against independent Git OIDs.
    for rel, rec in manifest["files"].items():
        b = (CACHE / rel).read_bytes()
        assert H(b) == rec["sha256"] and len(b) == rec["bytes"], rel
        if "/case_" in rel or rel.startswith(("assets/props", "assets/environments")):
            if rel.endswith(".glb"):
                assert lock(REPO, MAIN, rel) == (H(b), len(b))
            else:
                assert b == blob(REPO, MAIN, rel)
    pins = json.loads(blob(REPO, P147, B + "qa/loader-pickup/action-frame-merge.json"))
    assert all(H(vis(t).read_bytes()) == q["full_visual"] for t, q in pins.items())
    assert (
        len([r for r in manifest["files"] if "/case_" in r and r.endswith(".glb")])
        == 30
    ), "--inventory required"
    fn = globals().get(a.task)
    if not fn:
        import extensions as ex

        fn = lambda: getattr(ex, a.task)(sys.modules[__name__])
    out = fn()
    write(W / "summary.json", out)
    print("DONE", a.task, W / "summary.json")


if __name__ == "__main__":
    cli()
