#!/usr/bin/env python3
"""Generate a plausible, deterministic fls_peg_transfer telemetry session (Contract 2).

Usage: gen_peg_session.py --out <path> [--seed N] [--mode practice|assessed]
                          [--session-id ID] [--user-id ID]

Same seed + mode => byte-identical file. About 57 s, 30 Hz poses for grasper_L and grasper_R.
Synthetic motion, not a recording: `contact` and `force` are always null
(peg objects have no structure ID; Unity built-in physics reports no force).
case_id is "case_000" = the peg board (no anatomy).

The session follows the rules the Unity build applies (PegTransferTask.cs, PegObject.cs):
- Start. task_start is the first successful grasp and nothing else. At t = 0 grasper_L is on the
  first object with its jaw open and closes from there; there is no approach before t = 0.
- Drop. A `drop` line is written only when a released object leaves the field the tips can reach
  (|x| > 0.100 m or |z| > 0.070 m); Unity then puts it back at the front edge of the board. The
  session has one such release. To make it, the tool is carried 25 mm past that field, which is
  beyond the travel the desktop mouse input allows (0.09 m): a desktop session can only contain a
  drop when an object tumbles out by itself. The play test's autopilot does the same. It also has one mid-air release over the board: that object lands
  inside the field, nothing is written for it, and it is picked up again.
- End. step_complete is written when the last object of a step is seated; task_end is written
  together with step_complete:transfer_back.
Board, peg, home and recovery positions are the Unity scene's (PegTransferSceneBuilder.cs, Bootstrap.cs).

Import use: generate_lines(seed, mode, session_id, user_id) returns the file's lines;
build_marked(seed, mode) also returns where the start, the mid-air release and the drop are.
"""
import argparse
import json
import math
import random
import sys

HZ = 30
N_OBJECTS = 6
CASE_ID = "case_000"

# Unity world space, meters, +Y up. Board top at y = 0, origin at the board centre.
# Pegs as (x, z), in the order PegTransferSceneBuilder creates them; objects start on PEGS_L.
ROWS_Z = (-0.02, 0.0, 0.02)
PEGS_L = [(x, z) for x in (-0.04, -0.02) for z in ROWS_Z]
PEGS_R = [(x, z) for x in (0.02, 0.04) for z in ROWS_Z]
GRIP_Y = 0.004      # tip height on an object that sits on the board or a peg foot (object centre 0.003)
APPROACH_Y = 0.04
PLACE_Y = 0.022     # the jaw opens here over a peg: inside the seat zone, so the object is seated
MEET = (0.0, 0.055, 0.0)
HOME_L = (-0.03, 0.05, 0.0)
HOME_R = (0.03, 0.05, 0.0)
JAW_GRIP = 0.15

# The reachable field (PegObject.ReachX / ReachZ) and where a lost object is put back
# (PegTransferSceneBuilder.RecoverPosition).
REACH_X, REACH_Z = 0.100, 0.070
RECOVER_SLOT, RECOVER_Z = 0.014, -0.033


def in_reach(pos):
    """True when a world position (x, y, z) is inside the reachable field."""
    return abs(pos[0]) <= REACH_X and abs(pos[2]) <= REACH_Z


def recover_position(index):
    """Where Unity puts object `index` back after a drop (tip height for gripping it)."""
    return ((index - (N_OBJECTS - 1) * 0.5) * RECOVER_SLOT, GRIP_Y, RECOVER_Z)


def dumps(o):
    return json.dumps(o, separators=(",", ":"))


def smooth(u):
    u = max(0.0, min(1.0, u))
    return u * u * (3 - 2 * u)


class Track:
    """Piecewise keyframed position + jaw for one tool. `start` is where the tip is at t = 0."""

    def __init__(self, home, start=None):
        self.home = home
        self.keys = [(0.0, start if start is not None else home, 1.0)]

    def to(self, t, pos, jaw):
        assert t >= self.keys[-1][0], (t, self.keys[-1][0])
        self.keys.append((t, pos, jaw))

    def sample(self, t):
        ks = self.keys
        if t >= ks[-1][0]:
            return ks[-1][1], ks[-1][2]
        for (t0, p0, j0), (t1, p1, j1) in zip(ks, ks[1:]):
            if t0 <= t < t1:
                u = smooth((t - t0) / (t1 - t0))
                return tuple(a + (b - a) * u for a, b in zip(p0, p1)), j0 + (j1 - j0) * u
        return ks[0][1], ks[0][2]


class Sway:
    """Slow hand sway, well under a millimeter: a few low-frequency sinusoids per axis.
    Smooth on purpose: per-sample white noise would add metres of fake path length (path_m)."""

    def __init__(self, rng):
        self.terms = [[(rng.uniform(0.00008, 0.00022), rng.uniform(0.3, 2.2), rng.uniform(0.0, 2 * math.pi))
                       for _ in range(3)] for _axis in range(3)]

    def at(self, t):
        return [sum(a * math.sin(2 * math.pi * f * t + ph) for a, f, ph in axis) for axis in self.terms]


def build_marked(seed, mode):
    """Returns (rows, marks). rows: the pose and event objects in file order (no header).
    marks: the three moments the rules are about, each with `tool`, `object` (index) and `pos`
    (tip position): "start" (the first grasp, `t` = 0), "landing" (the mid-air release inside the
    field, at `t_release`) and "drop" (the release out of reach, at `t_release`, with `t_event` =
    the drop line and `recover` = where the object is picked up again)."""
    rng = random.Random(seed)
    first_grip = (PEGS_L[0][0], GRIP_Y, PEGS_L[0][1])
    L, R = Track(HOME_L, start=first_grip), Track(HOME_R)
    events = [(0.0, {"event": "task_start"})]
    marks = {"start": {"tool": "grasper_L", "object": 0, "t": 0.0, "pos": first_grip}}
    t = 0.0
    # Both in the outbound half, on different objects. Objects 3 to 5 are put back on grasper_R's
    # side of the board, so the drop is one of those.
    drop_at = rng.choice((3, 4, 5))
    landing_at = rng.choice([i for i in range(N_OBJECTS) if i != drop_at])

    def transfer(index, src, dst, giver, taker, tool_taker, first=False, landing=False, drop=False):
        """One object from peg `src` to peg `dst` with a mid-air hand-off. Returns the time it is seated."""
        nonlocal t
        d = lambda lo, hi: rng.uniform(lo, hi)
        grip = (src[0], GRIP_Y, src[1])
        if first:
            t2 = t + d(0.12, 0.18)                          # t = 0: on the object already, closing
        else:
            t1 = t + d(0.5, 0.7)
            giver.to(t1, (src[0], APPROACH_Y, src[1]), 1.0)  # approach
            t1 += d(0.35, 0.5)
            giver.to(t1, grip, 1.0)                         # descend
            t2 = t1 + d(0.25, 0.35)
        giver.to(t2, grip, JAW_GRIP)                        # grasp
        t3 = t2 + d(0.6, 0.8)
        side = -1 if giver.home[0] < 0 else 1
        gm = (MEET[0] + side * 0.006, MEET[1], MEET[2])
        tm = (MEET[0] - side * 0.006, MEET[1], MEET[2])
        giver.to(t3, gm, JAW_GRIP)                          # carry to mid-air
        taker.to(t2, taker.sample(t2)[0], 1.0)
        taker.to(t3, tm, 1.0)                               # taker meets it
        t4 = t3 + d(0.3, 0.4)
        taker.to(t4, tm, JAW_GRIP)                          # taker grasps
        giver.to(t4, gm, JAW_GRIP)
        t5 = t4 + d(0.2, 0.3)
        giver.to(t5, gm, 1.0)                               # giver lets go: hand-off done
        taker.to(t5, tm, JAW_GRIP)
        if landing:
            # Mid-air release over the board, between the peg groups. The object lands inside the
            # reachable field: retrievable, so no event. The taker goes down and grips it again.
            t_rel = t5 + d(0.25, 0.4)
            taker.to(t_rel, tm, JAW_GRIP)
            t6 = t_rel + d(0.13, 0.18)
            taker.to(t6, tm, 1.0)                           # jaw open, object falls
            floor = (tm[0], GRIP_Y, tm[2])
            t6 += d(0.7, 0.9)
            taker.to(t6, floor, 1.0)
            t5 = t6 + d(0.25, 0.35)
            taker.to(t5, floor, JAW_GRIP)                   # re-grasp where it lies
            marks["landing"] = {"tool": tool_taker, "object": index, "t_release": round(t_rel, 4), "pos": tm}
        if drop:
            # Release beyond the reachable field. The object comes to rest on the table out of reach,
            # Unity writes `drop` (tool = the one that let go) and puts it back at the front edge of
            # the board, where the taker grips it again.
            out = (-side * (REACH_X + 0.025), 0.03, dst[1])
            t_rel = t5 + d(0.6, 0.8)
            taker.to(t_rel, out, JAW_GRIP)                  # carried past the edge of the field
            t6 = t_rel + d(0.13, 0.18)
            taker.to(t6, out, 1.0)                          # jaw open, object falls
            t_event = round(t_rel + d(0.42, 0.55), 3)       # fall, then 0.3 s lying still out of reach
            events.append((t_event, {"event": "drop", "tool": tool_taker}))
            back = recover_position(index)
            t6 = max(t6, t_event) + d(0.5, 0.7)
            taker.to(t6, (back[0], APPROACH_Y, back[2]), 1.0)
            t6 += d(0.35, 0.5)
            taker.to(t6, back, 1.0)
            t5 = t6 + d(0.25, 0.35)
            taker.to(t5, back, JAW_GRIP)                    # re-grasp at the recovery spot
            marks["drop"] = {"tool": tool_taker, "object": index, "t_release": round(t_rel, 4), "pos": out,
                             "t_event": t_event, "recover": back}
        t8 = t5 + d(0.6, 0.8)
        taker.to(t8, (dst[0], APPROACH_Y, dst[1]), JAW_GRIP)  # carry to above the peg
        giver.to(t8, giver.home, 1.0)                       # giver retreats
        t9 = t8 + d(0.35, 0.5)
        on_peg = (dst[0], PLACE_Y, dst[1])
        taker.to(t9, on_peg, JAW_GRIP)                      # lower onto the peg
        t10 = t9 + d(0.2, 0.3)
        taker.to(t10, on_peg, 1.0)                          # jaw opens at t9: the object is seated
        t11 = t10 + d(0.4, 0.55)
        taker.to(t11, taker.home, 1.0)
        giver.to(t11, giver.home, 1.0)
        t = t11 + d(0.05, 0.2)
        return round(t9, 3)

    seated = 0.0
    for i in range(N_OBJECTS):
        seated = transfer(i, PEGS_L[i], PEGS_R[i], L, R, "grasper_R", first=(i == 0),
                          landing=(i == landing_at), drop=(i == drop_at))
    events.append((seated, {"event": "step_complete:transfer_out"}))
    t += 0.4
    for i in range(N_OBJECTS):
        seated = transfer(i, PEGS_R[i], PEGS_L[i], R, L, "grasper_L")
    events.append((seated, {"event": "step_complete:transfer_back"}))
    t_end = seated  # Unity ends the task in the same call that seats the last object

    # Voice question (both modes; assessed answers controls/safety only).
    events.append((14.2, {"event": "talk_start"}))
    events.append((16.9, {"event": "talk_end"}))
    if mode == "practice":
        # A quiz card was shown by C and answered. No quiz cards in assessed mode.
        events.append((22.75, {"event": "overlay_answer", "id": "q_001", "choice": 1}))
    events.append((t_end, {"event": "task_end"}))

    # Rows: (t, order, obj). Order at equal t: task_start, poses, events, task_end.
    order = {"task_start": -1, "task_end": 2}
    rows = [(et, order.get(e["event"], 1), {"t": et, **e}) for et, e in events]
    sway = {"grasper_L": Sway(rng), "grasper_R": Sway(rng)}
    k = 0
    while k / HZ <= t_end:
        pt = round(k / HZ, 4)
        for tool, tr, sign in (("grasper_L", L, 1), ("grasper_R", R, -1)):
            p, jaw = tr.sample(pt)
            pos = [round(a + b, 4) + 0.0 for a, b in zip(p, sway[tool].at(pt))]  # + 0.0: no "-0.0"
            # Shaft pitched ~35 deg toward the board, yawed inward, slight wobble.
            pitch = math.radians(35 + 6 * math.sin(pt * 0.9 + sign) + rng.gauss(0, 0.3))
            yaw = math.radians(sign * 25 - 200 * p[0] + rng.gauss(0, 0.3))
            sx, cx = math.sin(pitch / 2), math.cos(pitch / 2)
            sy, cy = math.sin(yaw / 2), math.cos(yaw / 2)
            q = [cy * sx, sy * cx, -sy * sx, cy * cx]  # yaw(Y) * pitch(X)
            n = math.sqrt(sum(c * c for c in q))
            rows.append((pt, 0, {"t": pt, "tool": tool, "pos": pos, "rot": [round(c / n, 4) for c in q],
                                 "jaw": round(max(0.0, min(1.0, jaw)), 3),
                                 "contact": None, "force": None}))
        k += 1
    rows.sort(key=lambda r: (r[0], r[1]))  # stable: L before R at equal t
    return [r[2] for r in rows], marks


def build(seed, mode):
    """The pose and event objects of the session in file order (no header)."""
    return build_marked(seed, mode)[0]


def generate_lines(seed=1, mode="practice", session_id="s_sample_peg", user_id="u_01"):
    """The whole session as a list of JSON strings: header first, then pose and event lines."""
    header = {"schema_version": 1, "session_id": session_id, "user_id": user_id,
              "task_id": "fls_peg_transfer", "case_id": CASE_ID, "mode": mode}
    return [dumps(header)] + [dumps(o) for o in build(seed, mode)]


def main(argv=None):
    ap = argparse.ArgumentParser(description="Generate a sample fls_peg_transfer session.")
    ap.add_argument("--out", required=True)
    ap.add_argument("--seed", type=int, default=1)
    ap.add_argument("--mode", choices=["practice", "assessed"], default="practice")
    ap.add_argument("--session-id", default="s_sample_peg")
    ap.add_argument("--user-id", default="u_01")
    a = ap.parse_args(argv)

    lines = generate_lines(a.seed, a.mode, a.session_id, a.user_id)
    marks = build_marked(a.seed, a.mode)[1]
    with open(a.out, "w", encoding="utf-8", newline="\n") as f:
        f.write("\n".join(lines) + "\n")
    n_ev = sum(1 for line in lines if '"event"' in line)
    print(f"wrote {a.out}: {len(lines)} lines ({len(lines) - 1 - n_ev} pose, {n_ev} events), "
          f"duration {json.loads(lines[-1])['t']} s, seed {a.seed}, mode {a.mode}")
    print(f"  mid-air release inside the field (no event): {marks['landing']['tool']} at t={marks['landing']['t_release']}; "
          f"release out of reach: {marks['drop']['tool']} at t={marks['drop']['t_release']}, drop line at t={marks['drop']['t_event']}")
    return 0


if __name__ == "__main__":
    sys.exit(main())
