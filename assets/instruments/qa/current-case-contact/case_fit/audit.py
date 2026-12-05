#!/usr/bin/env python3
"""All target/face offline rigid-mesh case fit; numerical results only. See README.md."""

import argparse, csv, heapq, io, json, math, os, tempfile
from pathlib import Path as FilePath
from collections import Counter
import numpy as np
from geometry import (
    MAIN,
    IDS,
    VHASH,
    E,
    Tool,
    Inputs,
    require,
    bvh,
    gap,
    patch_gap,
    signed_points,
    unit,
    rot,
)

RETREAT = 120.0
PRECISION = 0.10
HOOK_REG = 0.002
BUDGET = 1600


def load_case(inputs, case):
    p = "assets/" + case + "/"
    man = inputs.j(MAIN, p + "manifest.json")
    require(man["case_id"] == case and man["step_targets"] == "step_targets.json", "case manifest")
    crit = {a["id"]: a["mesh"] for a in man["structures"] if a["critical"]}
    require(
        set(crit) == IDS and len([a for a in man["structures"] if a["critical"]]) == len(IDS),
        "unexpected critical IDs",
    )
    fat = [a for a in man["dissection"] if a["id"] == "hepatocystic_fat"]
    require(len(fat) == 1, "hook cover absent")
    meshes = {
        s: inputs.mesh(case, file)
        for s, file in {**crit, "hepatocystic_fat": fat[0]["mesh"]}.items()
    }
    objects = {s: bvh(m.vertices, m.faces) for s, m in meshes.items()}
    d = inputs.j(MAIN, p + man["step_targets"])
    require(
        d["case_id"] == case
        and d["units"] == "m"
        and d["task_id"] == "chole_cvs"
        and d["schema_version"] == 1,
        "target metadata",
    )
    st = d["steps"]
    out = []

    def add(step, i, face, row, pos, app, tan, intended):
        pos = np.array(pos) * 1000
        app = unit(app)
        require(pos.shape == (3,) and np.isfinite(pos).all(), "invalid target")
        out.append(
            dict(
                case=case,
                step=step,
                index=i,
                s=row["s"],
                face=face,
                tool=st[step]["tool"],
                intended=intended,
                pos=pos,
                app=app,
                tan=None if tan is None else unit(tan),
            )
        )

    sweep = st["clear_triangle"]["sweep"]
    require(
        len(sweep) == 6
        and len(set(row["s"] for row in sweep)) == 6
        and st["clear_triangle"]["tool"] == "hook",
        "unexpected authored sweep",
    )
    for i, row in enumerate(sweep):
        for face, sign in [("front", 1), ("back", -1)]:
            add(
                "clear_triangle",
                i,
                face,
                row,
                row[face],
                np.array(d["triangle"]["normal_front"]) * sign,
                None,
                "hepatocystic_fat",
            )
    for prefix in ("clip", "divide"):
        for label in ("duct", "artery"):
            key = prefix + "_" + label
            step = st[key]
            rows = step["clips"] if prefix == "clip" else [step["cut"]]
            expected = "clip_applier" if prefix == "clip" else "scissors"
            require(
                step["structure"] == "cystic_" + label
                and step["tool"] == expected
                and len(rows) == (3 if prefix == "clip" else 1),
                "unexpected " + key,
            )
            for i, row in enumerate(rows):
                add(
                    key, i, "", row, row["pos"], row["approach"], row["tangent"], step["structure"]
                )
    require(len(out) == 20, "target count")
    return out, meshes, objects


def candidates(t, extended=False):
    # Approach in the table is from the standby side; printed +Z points FROM standby TO target.
    outward = t["app"]
    tan = t["tan"]
    basis = np.eye(3)[np.argmin(abs(outward))]
    u = unit(basis - (basis @ outward) * outward)
    if tan is None:
        for tilt, azims in [(0, [0]), (40, range(0, 360, 90)), (70, range(0, 360, 90))]:
            for az in azims:
                z = -unit(
                    math.cos(math.radians(tilt)) * outward
                    + math.sin(math.radians(tilt)) * (rot(outward, az) @ u)
                )
                x = unit(u - z * (u @ z))
                for roll in (0, 90, 180, 270):
                    xx = rot(z, roll) @ x
                    yield np.column_stack((xx, np.cross(z, xx), z)), tilt, az, roll, 0
    else:
        outward = unit(outward - tan * (outward @ tan))
        azs = (
            range(-180, 180, 15)
            if extended
            else (0, -30, 30, -60, 60, -90, 90, -120, 120, -150, 150, 180)
        )
        rolls = (
            (0, 180, -30, 30, 150, 210, -55, 55, 125, 235)
            if extended
            else (0, 180, -12, 12, 168, 192)
        )
        for a in azs:
            zp = -(rot(tan, a) @ outward)
            for beta in ((0, -25, 25) if extended else (0,)):
                z = unit(math.cos(math.radians(beta)) * zp + math.sin(math.radians(beta)) * tan)
                x0 = unit(tan - z * (tan @ z))
                for roll in rolls:
                    if extended and a % 30 == 0 and beta == 0 and roll in (0, 180):
                        continue
                    x = rot(z, roll) @ x0
                    yield np.column_stack((x, np.cross(z, x), z)), a, 0, roll, beta


def mouth_capture(mesh, R, anchor, pos, tool):
    # All actual wall vertices/edge-plane hits in the finite metal-width slab, not a nominal cylinder.
    v = (mesh.vertices - pos) @ R + anchor
    edges = mesh.edges_unique
    a, b = v[edges[:, 0]], v[edges[:, 1]]
    h = 0.4 if tool == "clip_applier" else 0.21
    zz = [v[np.abs(v[:, 0]) <= h, 2]]
    for x in (-h, h):
        mask = (a[:, 0] - x) * (b[:, 0] - x) < 0
        w = (x - a[mask, 0]) / (b[mask, 0] - a[mask, 0])
        zz.append(a[mask, 2] + w * (b[mask, 2] - a[mask, 2]))
    zz = np.concatenate(zz)
    require(len(zz) > 1, "no target section in active slab")
    lo, hi = (337.920000008, 347.000000113) if tool == "clip_applier" else (333.0, 352.0)
    return float(zz.min() - lo), float(hi - zz.max())


def engagement(t, tool, R, mesh):
    if tool.name == "hook":
        signed = signed_points(mesh, [t["pos"]])[0]
        err = abs(signed)
        upper = err + tool.patch_error
        return dict(
            kind="eligible_rim_to_authored_fat_wall",
            target_point_to_wall_mm=err,
            target_point_signed_inside_mm=signed,
            rim_registration_tolerance_mm=HOOK_REG,
            active_patch_to_wall_upper_mm=upper,
            registered=bool(upper <= HOOK_REG),
        )
    points = np.vstack([tool.probes0, tool.probes1])
    distance = signed_points(mesh, (points - tool.anchor) @ R.T + t["pos"])
    ax = mouth_capture(mesh, R, tool.anchor, t["pos"], tool.name)
    inside = signed_points(mesh, [t["pos"]])[0]
    return dict(
        kind="bilateral_finite_surface_crossing",
        center_inside_wall_depth_mm=inside,
        open_left_right_signed_inside_mm=distance[:2].tolist(),
        closed_left_right_signed_inside_mm=distance[2:].tolist(),
        finite_slab_proximal_axial_reserve_mm=ax[0],
        finite_slab_distal_axial_reserve_mm=ax[1],
        registered=bool(
            inside > E and max(distance[:2]) < -E and min(distance[2:]) > E and min(ax) > E
        ),
    )


class MotionPath:
    def __init__(self, t, tool, R, meshes, objs):
        self.t, self.tool, self.R, self.meshes, self.objs = t, tool, R, meshes, objs
        self.cache = {}
        self.required = sorted(IDS - {t["intended"]})
        self.hook = tool.name == "hook"
        self.z = R[:, 2].copy()
        require(
            np.max(np.abs(R.T @ R - np.eye(3))) < 1e-8 and np.linalg.det(R) > 0.999999,
            "non-rigid search frame",
        )
        self.starts = {
            s: float(
                np.min((meshes[s].vertices - t["pos"]) @ self.z) - (tool.pose(0)[2] - RETREAT)
            )
            for s in set(self.required) | {t["intended"]}
        }
        require(min(self.starts.values()) > E, "standby not certified outside by axial support")

    def get(self, s, withdrawal, c):
        k = (s, withdrawal, c)
        if k not in self.cache:
            self.cache[k] = gap(
                self.tool, c, self.R, self.t["pos"] - withdrawal * self.z, self.objs[s]
            )
        return self.cache[k]

    def coarse(self):
        # Each concrete intersection already rejects this particular candidate. Unseen intervals do not pass.
        samples = [(0.0, 0.0), (6.0, 0.0)] + ([] if self.hook else [(0.0, 0.5), (0.0, 1.0)])
        vals = []
        hit = set()
        hit_examples = []
        targetopen = float("inf")
        for s in self.required:
            for w, c in samples:
                v = self.get(s, w, c)[0]
                vals.append(v)
                if v <= E:
                    if s not in hit:
                        hit_examples.append(f"{s}@{w:g}mm,c={c:g},{self.get(s,w,c)[1]}")
                    hit.add(s)
        if not self.hook:
            targetopen = min(self.get(self.t["intended"], w, 0.0)[0] for w in (0.0, 6.0))
        return dict(
            other_hits=len(hit),
            min_other=min(vals),
            target_open=targetopen,
            upper_sum=sum(sorted(vals)[:6]),
            hit_examples=";".join(hit_examples),
        )

    def phase(self, s, closing):
        L = self.tool.moving if closing else RETREAT
        prev = [0, 0.5, 1.0] if closing else [0.0, 0.05, 0.2, 1.0]
        cache = {}

        def sample(x):
            if x not in cache:
                w = 0.0 if closing else x * RETREAT
                c = x if closing else 0.0
                cache[x] = self.get(s, w, c)
            return cache[x][0]

        def bounds(a, b):
            da, db = sample(a), sample(b)
            w = L * (b - a)
            require(abs(da - db) <= w + 0.0002, "Lipschitz assumption violated")
            return max(0.0, (da + db - w) / 2.0 - E)

        pq = [(bounds(a, b), a, b) for a, b in zip(prev, prev[1:])]
        heapq.heapify(pq)
        best = min(cache, key=lambda t: cache[t][0])
        hi = cache[best][0]
        while (
            hi > 0
            and (hi + E - pq[0][0] > PRECISION or (pq[0][0] <= E and hi > 2 * E))
            and len(cache) < BUDGET
        ):
            lo, a, b = heapq.heappop(pq)
            mid = (a + b) * 0.5
            val = sample(mid)
            if val < hi:
                hi = val
                best = mid
            heapq.heappush(pq, (bounds(a, mid), a, mid))
            heapq.heappush(pq, (bounds(mid, b), mid, b))
            # Machine-precision termination; do not mark an unresolved interval as clear.
            if min(mid - a, b - mid) < 1e-9:
                break
        return dict(
            phase=(
                "close_at_target"
                if closing
                else "open_approach" if not self.hook else "fixed_approach"
            ),
            lower_mm=0.0 if hi == 0 else pq[0][0],
            upper_mm=0.0 if hi == 0 else hi + E,
            sampled_mm=hi,
            component=cache[best][1],
            withdrawal_mm=0.0 if closing else best * RETREAT,
            closure=best if closing else 0.0,
            samples=len(cache),
            collision=hi == 0,
        )

    def detail(self):
        results = {}
        ent = engagement(self.t, self.tool, self.R, self.meshes[self.t["intended"]])
        okay = ent["registered"]
        if not self.hook:
            opened = self.phase(self.t["intended"], False)
            ent["open_entry_vs_intended"] = opened
            okay = okay and opened["lower_mm"] > E
        for s in self.required:
            app = self.phase(s, False)
            phases = [app]
            if not self.hook:
                phases.append(self.phase(s, True))
            lo = min(q["lower_mm"] for q in phases)
            closest = min(phases, key=lambda q: q["upper_mm"])
            hit = any(q["collision"] for q in phases)
            okay = okay and lo > E
            results[s] = dict(
                lower_mm=lo,
                upper_mm=closest["upper_mm"],
                collision=hit,
                nearest_sample=closest,
                phases=phases,
                start_axial_separation_mm=self.starts[s],
                authored_target_point_signed_inside_mm=signed_points(
                    self.meshes[s], [self.t["pos"]]
                )[0],
            )
        return bool(okay), ent, results


def analyze(t, tool, meshes, objs):
    otherlogs = []
    fallback = None
    best_valid = None
    prefer = 0.15
    nfull = 0
    stop = False
    for extended in ([False] if tool.name == "hook" else [False, True]):
        pool = []
        for R, a, az, roll, beta in candidates(t, extended):
            idx = len(otherlogs)
            p = MotionPath(t, tool, R, meshes, objs)
            v = p.coarse()
            reject = v["other_hits"] > 0 or v["target_open"] <= E
            score = (
                reject,
                v["other_hits"] + int(v["target_open"] <= E),
                -v["min_other"],
                -min(v["target_open"], 5.0),
                -v["upper_sum"],
                idx,
            )
            pool.append((score, p, idx, a, az, roll, beta, v))
            otherlogs.append(
                dict(
                    candidate=idx,
                    grid="oblique" if extended else "base",
                    axis_angle_deg=a,
                    axis_azimuth_deg=az,
                    toward_tangent_deg=beta,
                    roll_deg=roll,
                    sample_min_other_mm=v["min_other"],
                    sample_entry_intended_mm=None if p.hook else v["target_open"],
                    other_hit_structures=v["other_hits"],
                    coarse_hit_examples=v["hit_examples"],
                    disposition="coarse_reject" if reject else "not_fully_tested",
                )
            )
        pool.sort(key=lambda e: e[0])
        round_detailed = 0
        for score, p, idx, a, az, roll, beta, v in pool:
            if score[0] and (round_detailed or best_valid is not None):
                continue
            if best_valid is not None and v["min_other"] + E <= best_valid[0]:
                continue
            detail = p.detail()
            nfull += 1
            round_detailed += 1
            valid, ent, res = detail
            worst = min(x["lower_mm"] for x in res.values())
            rank = (
                not bool(ent["registered"]),
                int(not p.hook and ent["open_entry_vs_intended"]["lower_mm"] <= E),
                sum(x["lower_mm"] <= E for x in res.values()),
                -worst,
                -v["upper_sum"],
                idx,
            )
            r = (p, idx, a, az, roll, beta, detail)
            otherlogs[idx]["disposition"] = (
                "certified_candidate" if valid else "detailed_reject_or_unresolved"
            )
            if fallback is None or rank < fallback[0]:
                fallback = (rank, r)
            if valid and (best_valid is None or worst > best_valid[0]):
                best_valid = (worst, r)
            if valid and worst > prefer:
                stop = True
                break
        if stop:
            break
    chosen = (best_valid or fallback)[1]
    p, idx, a, az, roll, beta, (valid, ent, res) = chosen
    z = p.z
    R = p.R
    q = {k: t[k] for k in ("case", "step", "index", "s", "face", "tool", "intended")}
    reasons = []
    if tool.name == "hook":
        patch_d, patch_hit = patch_gap(tool, R, t["pos"], objs[t["intended"]])
        ent["eligible_patch_surface_gap_at_selected_pose_mm"] = patch_d
        ent["eligible_patch_surface_intersection_at_selected_pose"] = patch_hit
        if not ent["registered"]:
            reasons.append("active_rim_not_registered_to_intended_fat_surface")
    else:
        if not ent["registered"]:
            reasons.append("bilateral_target_engagement_not_verified")
        if ent["open_entry_vs_intended"]["lower_mm"] <= E:
            reasons.append("open_entry_to_intended_wall_not_clear")
    reasons.extend(
        ("intersection:" if v["collision"] else "clearance_not_established:") + n
        for n, v in res.items()
        if v["lower_mm"] <= E
    )
    require(bool(valid) == (not reasons), "primary status/reason mismatch")
    q.update(
        failure_reasons=reasons,
        status="CANDIDATE" if valid else "NO_QUALIFYING_PATH_IN_TESTED_SET",
        candidate_index=idx,
        axes_root_to_case_columns=R.T.tolist(),
        insertion_direction=z.tolist(),
        outward_standby_direction=(-z).tolist(),
        axis_angle_deg=a,
        axis_azimuth_deg=az,
        roll_deg=roll,
        toward_tangent_deg=beta,
        orientation_count=len(otherlogs),
        detailed_candidates=nfull,
        selection=(
            "preferred bounded path; below 0.15 mm keep largest tested lower bound"
            if valid
            else "diagnostic pose only; not a working approach"
        ),
        engagement=ent,
        other_critical=res,
        search_dispositions=dict(Counter(x["disposition"] for x in otherlogs)),
    )
    return q, otherlogs


def clean(o):
    if isinstance(o, dict):
        return {k: clean(v) for k, v in o.items()}
    if isinstance(o, (list, tuple)):
        return [clean(x) for x in o]
    if isinstance(o, (np.floating, float)):
        return round(float(o), 10)
    if isinstance(o, np.integer):
        return int(o)
    if isinstance(o, np.bool_):
        return bool(o)
    return o


def js(d):
    return json.dumps(clean(d), allow_nan=False, indent=1) + "\n"


def csvtext(rows):
    o = io.StringIO(newline="")
    w = csv.DictWriter(o, fieldnames=list(rows[0]), lineterminator="\n")
    w.writeheader()
    w.writerows(clean(rows))
    return o.getvalue()


def run(repo, cache, out):
    cases = ["case_001", "case_004"]
    # No publication before all inputs and all targets in requested cases verify.
    ins = Inputs(repo, cache)
    tools = {k: Tool(k, ins) for k in VHASH}
    case_data = {k: load_case(ins, k) for k in cases}
    rows = []
    results = []
    ledger = []
    for case, (ts, meshes, objs) in case_data.items():
        for t in ts:
            q, logs = analyze(t, tools[t["tool"]], meshes, objs)
            results.append(q)
            base = {k: q[k] for k in ("case", "step", "index", "s", "face", "tool")}
            for c in logs:
                ledger.append({**base, **c})
            for s, r in q["other_critical"].items():
                w = r["nearest_sample"]
                rows.append(
                    {
                        **base,
                        "status": q["status"],
                        "other_critical": s,
                        "lower_mm": r["lower_mm"],
                        "upper_mm": r["upper_mm"],
                        "observed_collision": r["collision"],
                        "closest_component": w["component"],
                        "closest_phase": w["phase"],
                        "withdrawal_mm": w["withdrawal_mm"],
                        "closure": w["closure"],
                        "roll_deg": q["roll_deg"],
                        **dict(
                            zip(
                                ("insertion_x", "insertion_y", "insertion_z"),
                                q["insertion_direction"],
                            )
                        ),
                    }
                )
            print(
                case,
                t["step"],
                t["index"],
                t["face"],
                q["status"],
                q["candidate_index"],
                q["detailed_candidates"],
                round(min(x["lower_mm"] for x in q["other_critical"].values()), 4),
                flush=True,
            )
    output = FilePath(out)
    output.mkdir(parents=True, exist_ok=True)
    files = {
        "results.json": js(
            dict(
                schema_version=1,
                main_commit=MAIN,
                retreat_mm=RETREAT,
                numeric_guard_mm=E,
                interval_precision_goal_mm=PRECISION,
                hook_station_interpolation_checked=False,
                tool_geometry={k: v.intrinsic for k, v in tools.items()},
                input_receipt=ins.receipt,
                targets=results,
            )
        ),
        "per_structure.csv": csvtext(rows),
        "orientation_search.csv": csvtext(ledger),
    }
    for n, s in files.items():
        with tempfile.NamedTemporaryFile("w", dir=output, delete=False) as tmp:
            tmp.write(s)
        os.replace(tmp.name, output / n)


if __name__ == "__main__":
    ag = argparse.ArgumentParser(description=__doc__)
    ag.add_argument("--repo", required=True)
    ag.add_argument("--cache", required=True)
    ag.add_argument("--out", required=True)
    a = ag.parse_args()
    run(a.repo, a.cache, a.out)
