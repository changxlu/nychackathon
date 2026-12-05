#!/usr/bin/env python3
"""Generate a plausible, deterministic chole_cvs telemetry session on case_001 (Contract 2).

Usage: gen_chole_session.py --out <path> [--scenario clean|critical_contacts|clip_then_cut|assessed]
                            [--seed N] [--mode practice|assessed] [--session-id ID] [--user-id ID]
                            [--no-header]

Same seed + mode + scenario => byte-identical file. 30 Hz poses for grasper_L, grasper_R, hook,
scissors, clip_applier. Synthetic motion, not a recording. `force` is always null.

Steps are PROVISIONAL (proposed by B in COMMUNICATION.md, owner C has not accepted them):
retract_gallbladder, clear_triangle, expose_cystic_plate, critical_view, clip_duct, clip_artery,
divide_duct, divide_artery. Anchor points below are approximate centroids of the case_001 meshes
(Unity world space, metres, case origin), not exact surface points.

Scenarios:
  clean              all 8 steps in order, no critical_contact events, 2 clips + 1 cut per structure
  critical_contacts  as clean, plus critical_contact:cystic_duct (hook) and :common_bile_duct (scissors)
  clip_then_cut      short: clip_duct then divide_duct only (grasper_L already holding)
  assessed           clean, forced mode "assessed" (no overlay_answer; talk events allowed)

`contact` is the structure whose anchor is within CONTACT_R of the tool tip, else null.
Late-client output: strip_header(lines) / --no-header drops the header line.

Import use: generate_lines(seed, mode, session_id, user_id, scenario) returns the file's lines.
"""
import argparse
import json
import math
import random
import sys

HZ = 30
CASE_ID = "case_001"
TASK_ID = "chole_cvs"
SCENARIOS = ("clean", "critical_contacts", "clip_then_cut", "assessed")
TOOLS = ("grasper_L", "grasper_R", "hook", "scissors", "clip_applier")
CONTACT_R = 0.004

# Approximate anchor points (m). Critical ones are centroids of the hand-modeled meshes.
A = {
    "cystic_duct": [(-0.0243, 0.0135, 0.0232)],
    "cystic_artery": [(-0.0098, 0.0176, 0.0205)],
    "common_bile_duct": [(-0.0409, 0.0179, 0.0166)],
    "gallbladder": [(0.010, 0.016, -0.012), (-0.012, 0.012, 0.010)],  # fundus, neck
    "liver": [(-0.005, -0.030, 0.010)],  # gallbladder bed
}
FUNDUS, NECK = A["gallbladder"]
CRITICAL = {"cystic_duct", "cystic_artery", "common_bile_duct"}
HOMES = {"grasper_L": (0.05, 0.075, -0.05), "grasper_R": (-0.07, 0.075, 0.07),
         "hook": (0.02, 0.08, 0.08), "scissors": (-0.03, 0.085, 0.08),
         "clip_applier": (0.06, 0.08, 0.04)}
STEPS = ["retract_gallbladder", "clear_triangle", "expose_cystic_plate", "critical_view",
         "clip_duct", "clip_artery", "divide_duct", "divide_artery"]


def dumps(o):
    return json.dumps(o, separators=(",", ":"))


def smooth(u):
    u = max(0.0, min(1.0, u))
    return u * u * (3 - 2 * u)


def add(p, d):
    return (p[0] + d[0], p[1] + d[1], p[2] + d[2])


def above(p, h=0.02):
    return (p[0], p[1] + h, p[2])


def dist(a, b):
    return math.dist(a, b)


def contact_of(pos):
    best, bd = None, CONTACT_R
    for sid, pts in A.items():
        for p in pts:
            d = dist(pos, p)
            if d < bd:
                best, bd = sid, d
    return best


class Track:
    """Piecewise keyframed position + jaw for one tool."""

    def __init__(self, home, jaw=1.0):
        self.keys = [(0.0, home, jaw)]

    def last(self):
        return self.keys[-1]

    def to(self, t, pos, jaw):
        assert t >= self.keys[-1][0], (t, self.keys[-1][0])
        self.keys.append((t, pos, jaw))

    def sample(self, t):
        ks = self.keys
        if t >= ks[-1][0]:
            return ks[-1][1], ks[-1][2]
        for (t0, p0, j0), (t1, p1, j1) in zip(ks, ks[1:]):
            if t0 <= t < t1:
                u = smooth((t - t0) / (t1 - t0)) if t1 > t0 else 1.0
                return tuple(a + (b - a) * u for a, b in zip(p0, p1)), j0 + (j1 - j0) * u
        return ks[0][1], ks[0][2]


class Sway:
    """Slow sub-millimetre hand sway (smooth: white noise would inflate path_m)."""

    def __init__(self, rng):
        self.terms = [[(rng.uniform(0.00006, 0.00018), rng.uniform(0.3, 2.2), rng.uniform(0.0, 2 * math.pi))
                       for _ in range(3)] for _axis in range(3)]

    def at(self, t):
        return [sum(a * math.sin(2 * math.pi * f * t + ph) for a, f, ph in axis) for axis in self.terms]


class Plan:
    def __init__(self, rng, grasper_L_holding, short=False):
        self.rng = rng
        self.scale = 1.0 if short else 1.65  # full procedures run ~5 min
        self.t = 0.6
        self.tr = {k: Track(HOMES[k]) for k in TOOLS}
        if grasper_L_holding:
            self.tr["grasper_L"] = Track(FUNDUS, 0.15)
        self.events = [(0.0, {"event": "task_start"})]
        self.slips = []  # (event_obj_index, tool, id, t_from)

    def d(self, lo, hi):
        return self.rng.uniform(lo, hi)

    def act(self, tool, path):
        """path: [(duration_s, pos, jaw)] starting at the current cursor; tool stays where it ends."""
        tr = self.tr[tool]
        _, p, j = tr.last()
        tr.to(self.t, p, j)
        for dur, pos, jaw in path:
            self.t += dur * self.scale * self.d(0.9, 1.1)
            tr.to(self.t, pos, jaw)

    def home(self, tool):
        self.act(tool, [(self.d(1.0, 1.6), HOMES[tool], 1.0)])

    def ev(self, name, **kw):
        self.events.append((round(self.t, 3), {"event": name, **kw}))

    def step(self, name):
        self.t += self.d(0.3, 0.6)
        self.ev("step_complete:" + name)
        self.t += self.d(0.4, 0.9)

    def reach(self, tool, p, jaw=1.0, settle=0.3):
        self.act(tool, [(self.d(1.6, 2.4), above(p), jaw), (self.d(0.8, 1.2), p, jaw), (settle, p, jaw)])


def build(seed, mode, scenario):
    rng = random.Random(seed)
    short = scenario == "clip_then_cut"
    P = Plan(rng, grasper_L_holding=short, short=short)
    duct, art, cbd = A["cystic_duct"][0], A["cystic_artery"][0], A["common_bile_duct"][0]
    crit_mode = scenario == "critical_contacts"

    def retract():
        P.reach("grasper_L", FUNDUS)
        P.act("grasper_L", [(0.5, FUNDUS, 0.15), (3.0, add(FUNDUS, (0.002, 0.002, 0.0)), 0.15)])
        P.step("retract_gallbladder")

    def clear_triangle():
        P.reach("grasper_R", NECK)
        P.act("grasper_R", [(0.5, NECK, 0.15), (2.5, add(NECK, (0.0, 0.001, 0.0)), 0.15)])
        mid = ((duct[0] + art[0]) / 2, 0.0155 + 0.009, (duct[2] + art[2]) / 2)
        sweeps = [add(duct, (0.0, 0.009, 0.004)), mid, add(art, (0.004, 0.009, 0.0)), mid,
                  add(duct, (0.003, 0.010, -0.004)), add(art, (0.0, 0.009, -0.004))]
        P.act("hook", [(2.2, above(sweeps[0], 0.02), 1.0)])
        for rep in range(4):
            for s in sweeps:
                P.act("hook", [(rng.uniform(1.8, 2.6), s, 1.0), (0.4, s, 1.0)])
            if crit_mode and rep == 1:
                t0 = P.t
                P.act("hook", [(1.0, add(duct, (0.004, 0.003, 0.0)), 1.0), (0.5, add(duct, (0.001, 0.0, 0.0)), 1.0),
                               (0.9, add(duct, (0.001, 0.0, 0.0)), 1.0), (0.9, add(duct, (0.0, 0.009, 0.002)), 1.0)])
                P.slips.append((len(P.events), "hook", "cystic_duct", t0))
                P.events.append((t0, {"event": "critical_contact:cystic_duct", "tool": "hook"}))
        P.home("hook")
        P.step("clear_triangle")

    def expose_plate():
        bed = A["liver"][0]
        P.reach("hook", bed)
        for k in range(3):
            P.act("hook", [(2.0, add(bed, (0.004 * (k - 1), 0.0, 0.004)), 1.0), (2.2, add(bed, (0.004 * (1 - k), 0.0, -0.004)), 1.0)])
        P.act("hook", [(1.5, above(bed, 0.025), 1.0)])
        P.home("hook")
        P.act("grasper_R", [(1.0, NECK, 0.15), (0.8, above(NECK, 0.015), 1.0)])
        P.home("grasper_R")
        P.step("expose_cystic_plate")

    def critical_view():
        spots = [add(duct, (0.0, 0.007, 0.0)), add(art, (0.0, 0.007, 0.0)), add(cbd, (0.0, 0.007, 0.0))]
        P.act("hook", [(2.4, above(spots[0], 0.015), 1.0)])
        for s in spots + spots[:2]:
            P.act("hook", [(rng.uniform(2.5, 3.3), s, 1.0), (rng.uniform(3.0, 4.5), s, 1.0)])
        P.home("hook")
        P.step("critical_view")

    def clip(sid):
        base = A[sid][0]
        P.act("clip_applier", [(2.6, above(base, 0.02), 1.0), (1.2, add(base, (-0.0015, 0.0, 0.0)), 1.0), (0.8, add(base, (-0.0015, 0.0, 0.0)), 1.0)])
        P.act("clip_applier", [(0.5, add(base, (-0.0015, 0.0, 0.0)), 0.1)])
        P.ev("clip_placed:" + sid, tool="clip_applier")
        P.act("clip_applier", [(0.6, add(base, (-0.0015, 0.0, 0.0)), 1.0), (1.4, add(base, (0.0015, 0.0, 0.0)), 1.0), (0.8, add(base, (0.0015, 0.0, 0.0)), 1.0)])
        P.act("clip_applier", [(0.5, add(base, (0.0015, 0.0, 0.0)), 0.1)])
        P.ev("clip_placed:" + sid, tool="clip_applier")
        P.act("clip_applier", [(0.6, add(base, (0.0015, 0.0, 0.0)), 1.0)])
        P.home("clip_applier")

    def divide(sid, slip=None):
        base = A[sid][0]
        P.act("scissors", [(2.6, above(base, 0.02), 1.0)])
        if slip:
            t0 = P.t
            P.act("scissors", [(1.4, add(cbd, (0.0, 0.006, 0.0)), 1.0), (0.7, add(cbd, (0.0008, 0.0, 0.0)), 1.0),
                               (0.8, add(cbd, (0.0008, 0.0, 0.0)), 1.0), (0.9, add(cbd, (0.0, 0.01, 0.0)), 1.0),
                               (1.8, above(base, 0.012), 1.0)])
            P.slips.append((len(P.events), "scissors", "common_bile_duct", t0))
            P.events.append((t0, {"event": "critical_contact:common_bile_duct", "tool": "scissors"}))
        P.act("scissors", [(1.2, base, 1.0), (0.7, base, 1.0)])
        P.act("scissors", [(0.5, base, 0.0)])
        P.ev("cut:" + sid, tool="scissors")
        P.act("scissors", [(0.5, base, 1.0), (0.4, base, 1.0)])
        P.act("scissors", [(0.5, base, 0.0)])
        P.act("scissors", [(0.5, base, 1.0)])
        P.home("scissors")

    if short:
        P.t = 1.0
        clip("cystic_duct")
        P.step("clip_duct")
        divide("cystic_duct")
        P.step("divide_duct")
    else:
        retract()
        clear_triangle()
        expose_plate()
        # voice question during dissection (both modes) and a quiz answer in practice mode only
        critical_view()
        clip("cystic_duct")
        P.step("clip_duct")
        clip("cystic_artery")
        P.step("clip_artery")
        divide("cystic_duct", slip=crit_mode)
        P.step("divide_duct")
        divide("cystic_artery")
        P.step("divide_artery")
        P.act("grasper_L", [(1.0, add(FUNDUS, (0.002, 0.002, 0.0)), 1.0), (1.2, above(FUNDUS, 0.02), 1.0)])
        P.home("grasper_L")
    t_end = round(P.t + rng.uniform(0.3, 0.6), 3)

    ev = P.events
    if not short:
        ev.append((round(t_end * 0.20, 3), {"event": "talk_start"}))
        ev.append((round(t_end * 0.20 + 2.6, 3), {"event": "talk_end"}))
        if mode == "practice":
            ev.append((round(t_end * 0.45, 3), {"event": "overlay_answer", "id": "q_001", "choice": 0}))
    ev.append((t_end, {"event": "task_end"}))

    # Poses
    sway = {k: Sway(rng) for k in TOOLS}
    poses = []
    n = int(t_end * HZ)
    for k in range(n + 1):
        pt = round(k / HZ, 4)
        if pt > t_end:
            break
        for tool in TOOLS:
            p, jaw = P.tr[tool].sample(pt)
            sw = sway[tool].at(pt)
            pos = [round(a + b, 4) + 0.0 for a, b in zip(p, sw)]
            sign = 1 if tool in ("grasper_L", "clip_applier") else -1
            pitch = math.radians(40 + 5 * math.sin(pt * 0.8 + sign) + rng.gauss(0, 0.3))
            yaw = math.radians(sign * 30 + rng.gauss(0, 0.3))
            sx, cx = math.sin(pitch / 2), math.cos(pitch / 2)
            sy, cy = math.sin(yaw / 2), math.cos(yaw / 2)
            q = [cy * sx, sy * cx, -sy * sx, cy * cx]
            nrm = math.sqrt(sum(c * c for c in q))
            poses.append((pt, 0, {"t": pt, "tool": tool, "pos": pos, "rot": [round(c / nrm, 4) for c in q],
                                  "jaw": round(max(0.0, min(1.0, jaw)), 3),
                                  "contact": contact_of(pos), "force": None}))

    # Critical-contact events fire when the tool tip first enters the structure's contact radius.
    for idx, tool, sid, t_from in P.slips:
        hit = next(r for r in poses if r[2]["tool"] == tool and r[0] >= t_from and r[2]["contact"] == sid)
        ev[idx] = (hit[0], ev[idx][1])

    if scenario != "critical_contacts":
        for r in poses:
            c = r[2]["contact"]
            if c in CRITICAL and r[2]["tool"] not in ("clip_applier", "scissors"):
                raise AssertionError(f"unintended critical contact {c} by {r[2]['tool']} at t={r[0]}")

    rows = [(et, -1 if e["event"] == "task_start" else (2 if e["event"] == "task_end" else 1), {"t": et, **e})
            for et, e in ev] + poses
    rows.sort(key=lambda r: (r[0], r[1]))
    return [r[2] for r in rows]


def generate_lines(seed=1, mode="practice", session_id="s_sample_chole", user_id="u_01", scenario="clean"):
    """The whole session as a list of JSON strings: header first, then pose and event lines."""
    if scenario not in SCENARIOS:
        raise ValueError(f"unknown scenario {scenario!r}; one of {SCENARIOS}")
    if scenario == "assessed":
        mode = "assessed"
    header = {"schema_version": 1, "session_id": session_id, "user_id": user_id,
              "task_id": TASK_ID, "case_id": CASE_ID, "mode": mode}
    return [dumps(header)] + [dumps(o) for o in build(seed, mode, scenario)]


def strip_header(lines):
    """What a client that connected mid-session sees: the same stream without the header line."""
    return list(lines[1:])


def main(argv=None):
    ap = argparse.ArgumentParser(description="Generate a sample chole_cvs session.")
    ap.add_argument("--out", required=True)
    ap.add_argument("--scenario", choices=SCENARIOS, default="clean")
    ap.add_argument("--seed", type=int, default=1)
    ap.add_argument("--mode", choices=["practice", "assessed"], default="practice")
    ap.add_argument("--session-id", default="s_sample_chole")
    ap.add_argument("--user-id", default="u_01")
    ap.add_argument("--no-header", action="store_true", help="omit the header line (late-joining client)")
    a = ap.parse_args(argv)

    lines = generate_lines(a.seed, a.mode, a.session_id, a.user_id, a.scenario)
    if a.no_header:
        lines = strip_header(lines)
    with open(a.out, "w", encoding="utf-8", newline="\n") as f:
        f.write("\n".join(lines) + "\n")
    n_ev = sum(1 for line in lines if '"event"' in line)
    print(f"wrote {a.out}: {len(lines)} lines ({len(lines) - n_ev} incl. header/pose, {n_ev} events), "
          f"duration {json.loads(lines[-1])['t']} s, seed {a.seed}, scenario {a.scenario}")
    return 0


if __name__ == "__main__":
    sys.exit(main())
