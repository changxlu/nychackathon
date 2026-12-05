#!/usr/bin/env python3
"""Generate a plausible, deterministic fls_peg_transfer telemetry session (Contract 2).

Usage: gen_peg_session.py --out <path> [--seed N] [--mode practice|assessed]
                          [--session-id ID] [--user-id ID]

Same seed + mode => byte-identical file. ~60 s, 30 Hz poses for grasper_L and grasper_R.
Synthetic motion, not a recording: `contact` and `force` are always null
(peg objects have no structure ID; Unity built-in physics reports no force).
case_id is "case_000" = the peg board (no anatomy).

Import use: generate_lines(seed, mode, session_id, user_id) returns the file's lines.
"""
import argparse
import json
import math
import random
import sys

HZ = 30
N_OBJECTS = 6
CASE_ID = "case_000"

# Unity world space, meters, +Y up. Board centred at origin.
PEGS_L = [(-0.045, 0.02, -0.02 + 0.02 * i) for i in range(3)] + \
         [(-0.065, 0.02, -0.01 + 0.02 * i) for i in range(3)]
PEGS_R = [(-x, y, z) for (x, y, z) in PEGS_L]
MID = (0.0, 0.075, 0.0)
HOME_L = (-0.06, 0.09, 0.03)
HOME_R = (0.06, 0.09, 0.03)


def dumps(o):
    return json.dumps(o, separators=(",", ":"))


def smooth(u):
    u = max(0.0, min(1.0, u))
    return u * u * (3 - 2 * u)


class Track:
    """Piecewise keyframed position + jaw for one tool."""

    def __init__(self, home):
        self.keys = [(0.0, home, 1.0)]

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


def above(p, h=0.05):
    return (p[0], p[1] + h, p[2])


class Sway:
    """Slow hand sway, well under a millimeter: a few low-frequency sinusoids per axis.
    Smooth on purpose: per-sample white noise would add metres of fake path length (path_m)."""

    def __init__(self, rng):
        self.terms = [[(rng.uniform(0.00008, 0.00022), rng.uniform(0.3, 2.2), rng.uniform(0.0, 2 * math.pi))
                       for _ in range(3)] for _axis in range(3)]

    def at(self, t):
        return [sum(a * math.sin(2 * math.pi * f * t + ph) for a, f, ph in axis) for axis in self.terms]


def build(seed, mode):
    rng = random.Random(seed)
    L, R = Track(HOME_L), Track(HOME_R)
    events = [(0.0, {"event": "task_start"})]
    t = 0.6
    drop_at = rng.randrange(N_OBJECTS)  # one drop in the outbound half

    def transfer(src, dst, giver, taker, tool_giver, allow_drop):
        nonlocal t
        d = lambda lo, hi: rng.uniform(lo, hi)
        home_g, home_t = giver.keys[0][1], taker.keys[0][1]
        t0 = t
        t1 = t0 + d(0.5, 0.7)
        giver.to(t1, above(src), 1.0)                       # approach
        t1 += d(0.35, 0.5)
        giver.to(t1, src, 1.0)                              # descend
        t2 = t1 + d(0.25, 0.35)
        giver.to(t2, src, 0.15)                             # grasp
        t3 = t2 + d(0.6, 0.8)
        side = -1 if home_g[0] < 0 else 1
        gm = (MID[0] + side * 0.006, MID[1], MID[2])
        tm = (MID[0] - side * 0.006, MID[1], MID[2])
        giver.to(t3, gm, 0.15)                              # carry to mid-air
        taker.to(t2, taker.sample(t2)[0], 1.0)
        taker.to(t3, tm, 1.0)                               # taker meets it
        t4 = t3 + d(0.3, 0.4)
        taker.to(t4, tm, 0.15)                              # taker grasps
        giver.to(t4, gm, 0.15)
        t5 = t4 + d(0.2, 0.3)
        giver.to(t5, gm, 1.0)                               # giver releases
        taker.to(t5, tm, 0.15)
        if allow_drop:
            events.append((round(t5 + 0.05, 3), {"event": "drop", "tool": tool_giver}))
            # object slips; taker opens, goes down to the board and re-grasps
            floor = (tm[0], 0.012, tm[2] + 0.01)
            t6 = t5 + d(0.2, 0.3)
            taker.to(t6, tm, 1.0)
            t6 += d(0.7, 0.9)
            taker.to(t6, floor, 1.0)
            t5 = t6 + d(0.3, 0.4)
            taker.to(t5, floor, 0.15)
        t8 = t5 + d(0.6, 0.8)
        taker.to(t8, above(dst), 0.15)                      # carry to peg
        giver.to(t8, home_g, 1.0)                           # giver retreats
        t9 = t8 + d(0.35, 0.5)
        on_peg = (dst[0], dst[1] + 0.008, dst[2])
        taker.to(t9, on_peg, 0.15)                          # lower onto peg
        t10 = t9 + d(0.2, 0.3)
        taker.to(t10, on_peg, 1.0)                          # release
        t11 = t10 + d(0.4, 0.55)
        taker.to(t11, home_t, 1.0)
        giver.to(t11, home_g, 1.0)
        t = t11 + d(0.05, 0.2)

    for i in range(N_OBJECTS):
        transfer(PEGS_L[i], PEGS_R[i], L, R, "grasper_L", allow_drop=(i == drop_at))
    events.append((round(t, 3), {"event": "step_complete:transfer_out"}))
    t += 0.4
    for i in range(N_OBJECTS):
        transfer(PEGS_R[i], PEGS_L[i], R, L, "grasper_R", allow_drop=False)
    events.append((round(t, 3), {"event": "step_complete:transfer_back"}))
    t_end = round(t + 0.3, 3)

    # Voice question (both modes; assessed answers controls/safety only).
    events.append((14.2, {"event": "talk_start"}))
    events.append((16.9, {"event": "talk_end"}))
    if mode == "practice":
        # A quiz card was shown by C and answered. No quiz cards in assessed mode.
        events.append((22.75, {"event": "overlay_answer", "id": "q_001", "choice": 1}))
    events.append((t_end, {"event": "task_end"}))

    # Rows: (t, order, obj). order 0 = pose, 1 = event; task_end sorts last.
    rows = [(et, 1 if e["event"] != "task_start" else -1, {"t": et, **e}) for et, e in events]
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
    return [r[2] for r in rows]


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
    with open(a.out, "w", encoding="utf-8", newline="\n") as f:
        f.write("\n".join(lines) + "\n")
    n_ev = sum(1 for line in lines if '"event"' in line)
    print(f"wrote {a.out}: {len(lines)} lines ({len(lines) - 1 - n_ev} pose, {n_ev} events), "
          f"duration {json.loads(lines[-1])['t']} s, seed {a.seed}, mode {a.mode}")
    return 0


if __name__ == "__main__":
    sys.exit(main())
