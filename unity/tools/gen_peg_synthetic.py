#!/usr/bin/env python3
"""Deterministic synthetic fls_peg_transfer sessions under the NEW recording rules (Contract 2).

Usage: gen_peg_synthetic.py --out <path> [--scenario clean|one_unretrievable_drop|slip_recovered|assessed]
                            [--seed N] [--mode practice|assessed] [--session-id ID] [--user-id ID]

Rules:
- t=0 / task_start is the first grasp of the first peg (jaw closing on it). The approach is not recorded.
- `drop` is emitted only when an object is unretrievable (falls off the board / out of view, never picked up
  again). A slip that the other grasper re-grasps on the board is NOT a drop.
Scenarios: clean (no drop), one_unretrievable_drop (one object lost while held by the receiving grasper, never
returned; the rest still transfer both ways), slip_recovered (slip re-grasped, no drop), assessed (clean, mode assessed, no overlay_answer).
Same args => byte-identical output. Synthetic motion, not a recording; contact/force always null.
Import use: generate_lines(seed, mode, session_id, user_id, scenario).
"""
import argparse
import json
import math
import random
import sys

import gen_peg_session as g
from gen_peg_session import HZ, N_OBJECTS, HOME_L, HOME_R, Track, Sway, dumps

# Board layout from gen_peg_session (pegs are (x, z) pairs there). Grasp points sit at the grip
# height on each peg; approach, hand-off and placement heights follow the same module.
PEGS_L = [(x, g.GRIP_Y, z) for (x, z) in g.PEGS_L]
PEGS_R = [(x, g.GRIP_Y, z) for (x, z) in g.PEGS_R]
MID = g.MEET


def above(p):
    return (p[0], g.APPROACH_Y, p[2])

SCENARIOS = ["clean", "one_unretrievable_drop", "slip_recovered", "assessed"]


def build(seed, mode, scenario):
    rng = random.Random(seed)
    # Tracks start at the grasp point of the first peg (left grasper), right grasper at home.
    L, R = Track(PEGS_L[0]), Track(HOME_R)
    events = [(0.0, {"event": "task_start"})]
    t = 0.0
    special = rng.randrange(1, N_OBJECTS)  # outbound object that slips / is lost (not the first)
    n_drop = 0

    def d(lo, hi):
        return rng.uniform(lo, hi)

    def transfer(src, dst, giver, taker, home_g, home_t, tool_taker, first, fault):
        nonlocal t, n_drop
        t1 = t
        if not first:
            t1 = t + d(0.5, 0.7)
            giver.to(t1, above(src), 1.0)                   # approach
            t1 += d(0.35, 0.5)
            giver.to(t1, src, 1.0)                          # descend
        else:
            giver.to(t1, src, 1.0)                          # t=0: at the peg, jaw open, about to close
        t2 = t1 + d(0.25, 0.35)
        giver.to(t2, src, 0.15)                             # grasp
        t3 = t2 + d(0.6, 0.8)
        side = -1 if home_g[0] < 0 else 1
        gm = (MID[0] + side * 0.006, MID[1], MID[2])
        tm = (MID[0] - side * 0.006, MID[1], MID[2])
        giver.to(t3, gm, 0.15)
        taker.to(t2, taker.sample(t2)[0], 1.0)
        taker.to(t3, tm, 1.0)
        t4 = t3 + d(0.3, 0.4)
        taker.to(t4, tm, 0.15)
        giver.to(t4, gm, 0.15)
        t5 = t4 + d(0.2, 0.3)
        giver.to(t5, gm, 1.0)
        taker.to(t5, tm, 0.15)
        if fault == "lost":
            # The taker holds it (jaw closed), then it slips away, falls off the board / out of view and
            # is never picked up again. The drop is attributed to the tool that was holding it.
            t5 += 0.05
            events.append((round(t5, 3), {"event": "drop", "tool": tool_taker}))
            n_drop += 1
            taker.to(t5, tm, 0.15)
            t6 = t5 + d(0.3, 0.4)
            taker.to(t6, tm, 1.0)
            t7 = t6 + d(0.5, 0.7)
            taker.to(t7, home_t, 1.0)
            giver.to(t7, home_g, 1.0)
            t = t7 + d(0.05, 0.2)
            return
        if fault == "slip":
            # Slips onto the board; the taker re-grasps it there. Not a drop.
            floor = (tm[0], g.GRIP_Y, tm[2] + 0.01)
            t6 = t5 + d(0.2, 0.3)
            taker.to(t6, tm, 1.0)
            t6 += d(0.7, 0.9)
            taker.to(t6, floor, 1.0)
            t5 = t6 + d(0.3, 0.4)
            taker.to(t5, floor, 0.15)
        t8 = t5 + d(0.6, 0.8)
        taker.to(t8, above(dst), 0.15)
        giver.to(t8, home_g, 1.0)
        t9 = t8 + d(0.35, 0.5)
        on_peg = (dst[0], g.PLACE_Y, dst[2])
        taker.to(t9, on_peg, 0.15)
        t10 = t9 + d(0.2, 0.3)
        taker.to(t10, on_peg, 1.0)
        t11 = t10 + d(0.4, 0.55)
        taker.to(t11, home_t, 1.0)
        giver.to(t11, home_g, 1.0)
        t = t11 + d(0.05, 0.2)

    fault_out = {"one_unretrievable_drop": "lost", "slip_recovered": "slip"}.get(scenario)
    for i in range(N_OBJECTS):
        transfer(PEGS_L[i], PEGS_R[i], L, R, HOME_L, HOME_R, "grasper_R", i == 0,
                 fault_out if i == special else None)
    events.append((round(t, 3), {"event": "step_complete:transfer_out"}))
    t += 0.4
    for i in range(N_OBJECTS):
        if fault_out == "lost" and i == special:
            continue  # the lost object is gone: no tool goes near it again
        transfer(PEGS_R[i], PEGS_L[i], R, L, HOME_R, HOME_L, "grasper_R", False, None)
    events.append((round(t, 3), {"event": "step_complete:transfer_back"}))
    t_end = round(t + 0.3, 3)

    events.append((14.2, {"event": "talk_start"}))
    events.append((16.9, {"event": "talk_end"}))
    if mode == "practice":
        events.append((22.75, {"event": "overlay_answer", "id": "q_001", "choice": 1}))
    events.append((t_end, {"event": "task_end"}))

    rows = [(et, 1 if e["event"] != "task_start" else -1, {"t": et, **e}) for et, e in events]
    sway = {"grasper_L": Sway(rng), "grasper_R": Sway(rng)}
    k = 0
    while k / HZ <= t_end:
        pt = round(k / HZ, 4)
        for tool, tr, sign in (("grasper_L", L, 1), ("grasper_R", R, -1)):
            p, jaw = tr.sample(pt)
            pos = [round(a + b, 4) + 0.0 for a, b in zip(p, sway[tool].at(pt))]
            pitch = math.radians(35 + 6 * math.sin(pt * 0.9 + sign) + rng.gauss(0, 0.3))
            yaw = math.radians(sign * 25 - 200 * p[0] + rng.gauss(0, 0.3))
            sx, cx = math.sin(pitch / 2), math.cos(pitch / 2)
            sy, cy = math.sin(yaw / 2), math.cos(yaw / 2)
            q = [cy * sx, sy * cx, -sy * sx, cy * cx]
            n = math.sqrt(sum(c * c for c in q))
            rows.append((pt, 0, {"t": pt, "tool": tool, "pos": pos, "rot": [round(c / n, 4) for c in q],
                                 "jaw": round(max(0.0, min(1.0, jaw)), 3),
                                 "contact": None, "force": None}))
        k += 1
    rows.sort(key=lambda r: (r[0], r[1]))
    return [r[2] for r in rows]


def generate_lines(seed=1, mode="practice", session_id="s_synth_peg", user_id="u_01", scenario="clean"):
    """The whole session as a list of JSON strings: header first."""
    if scenario not in SCENARIOS:
        raise ValueError(f"unknown scenario {scenario!r}")
    if scenario == "assessed":
        mode = "assessed"
    header = {"schema_version": 1, "session_id": session_id, "user_id": user_id,
              "task_id": "fls_peg_transfer", "case_id": g.CASE_ID, "mode": mode}
    return [dumps(header)] + [dumps(o) for o in build(seed, mode, scenario)]


def main(argv=None):
    ap = argparse.ArgumentParser(description="Generate a synthetic fls_peg_transfer session (new rules).")
    ap.add_argument("--out", required=True)
    ap.add_argument("--scenario", choices=SCENARIOS, default="clean")
    ap.add_argument("--seed", type=int, default=1)
    ap.add_argument("--mode", choices=["practice", "assessed"], default="practice")
    ap.add_argument("--session-id", default="s_synth_peg")
    ap.add_argument("--user-id", default="u_01")
    a = ap.parse_args(argv)
    lines = generate_lines(a.seed, a.mode, a.session_id, a.user_id, a.scenario)
    with open(a.out, "w", encoding="utf-8", newline="\n") as f:
        f.write("\n".join(lines) + "\n")
    n_ev = sum(1 for line in lines if '"event"' in line)
    print(f"wrote {a.out}: {len(lines)} lines ({len(lines) - 1 - n_ev} pose, {n_ev} events), "
          f"scenario {a.scenario}, seed {a.seed}")
    return 0


if __name__ == "__main__":
    sys.exit(main())
