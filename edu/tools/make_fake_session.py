"""Generate fake peg-transfer sessions in Contract 2 format (AGENTS.md section 3).

These stand in for B's telemetry until the real peg-transfer build emits it.
Output is deterministic: running this again rewrites identical files.

    python edu/tools/make_fake_session.py

Writes:
    sessions/fake_peg.jsonl            practice attempt, 52.1 s, 2 spoken questions, 3 quiz answers
    sessions/fake_peg_assessed.jsonl   assessed attempt, 44.6 s, no assists
    edu/fixtures/fake_peg.overlay.jsonl   C's log of the overlay commands sent during fake_peg
    edu/fixtures/fake_peg_assessed.overlay.jsonl   the same for fake_peg_assessed (no cards)

Not modelled: `contact` and `force` are null on every pose line, because no
ID exists yet for the peg objects (AGENTS.md 2.3).
"""
from __future__ import annotations

import json
import math
from pathlib import Path

REPO = Path(__file__).resolve().parents[2]
RATE_HZ = 30
OBJECTS = 6
JAW_OPEN, JAW_CLOSED = 0.8, 0.1


def peg(side: int, i: int):
    """Peg i on the left (-1) or right (+1) half of the board. Meters, +Y up."""
    return (side * (0.030 + 0.015 * (i % 2)), 0.0, -0.030 + 0.030 * (i // 2))


def above(p, height):
    return (p[0], height, p[2])


class Track:
    """Keyframed tool-tip position and jaw opening."""

    def __init__(self, pos, jaw):
        self.keys = [(0.0, pos, jaw)]

    def to(self, t, pos=None, jaw=None):
        _, last_pos, last_jaw = self.keys[-1]
        self.keys.append((t, last_pos if pos is None else pos, last_jaw if jaw is None else jaw))

    def at(self, t):
        keys = self.keys
        if t >= keys[-1][0]:
            return keys[-1][1], keys[-1][2]
        for (t0, p0, j0), (t1, p1, j1) in zip(keys, keys[1:]):
            if t0 <= t < t1:
                u = (t - t0) / (t1 - t0)
                ease = u * u * (3.0 - 2.0 * u)
                return tuple(a + (b - a) * ease for a, b in zip(p0, p1)), j0 + (j1 - j0) * u
        return keys[0][1], keys[0][2]


def build_tracks(seconds_per_transfer: float):
    """Six objects left to right, then six back, each handed over in mid-air."""
    T = seconds_per_transfer
    tracks = {
        "grasper_L": Track((-0.020, 0.060, 0.050), JAW_OPEN),
        "grasper_R": Track((0.020, 0.060, 0.050), JAW_OPEN),
    }
    releases = []
    for n in range(2 * OBJECTS):
        outbound = n < OBJECTS
        i = n % OBJECTS
        giver, taker = ("grasper_L", "grasper_R") if outbound else ("grasper_R", "grasper_L")
        from_side = -1 if outbound else 1
        src, dst = peg(from_side, i), peg(-from_side, i)
        handoff = (0.0, 0.060, src[2] * 0.5)
        ts = n * T

        g = tracks[giver]
        g.to(ts + 0.20 * T, above(src, 0.035))
        g.to(ts + 0.30 * T, above(src, 0.012))
        g.to(ts + 0.34 * T, jaw=JAW_CLOSED)
        g.to(ts + 0.45 * T, (handoff[0] + from_side * 0.004, handoff[1], handoff[2]))
        g.to(ts + 0.56 * T)
        g.to(ts + 0.60 * T, jaw=JAW_OPEN)
        g.to(ts + 0.78 * T, (from_side * 0.025, 0.055, 0.0))

        k = tracks[taker]
        k.to(ts + 0.45 * T, (handoff[0] - from_side * 0.004, handoff[1], handoff[2]))
        k.to(ts + 0.52 * T)
        k.to(ts + 0.56 * T, jaw=JAW_CLOSED)
        k.to(ts + 0.60 * T)
        k.to(ts + 0.80 * T, above(dst, 0.035))
        k.to(ts + 0.90 * T, above(dst, 0.012))
        k.to(ts + 0.92 * T)
        k.to(ts + 0.95 * T, jaw=JAW_OPEN)
        k.to(ts + 1.00 * T, above(dst, 0.040))
        releases.append(ts + 0.95 * T)
    return tracks, releases


def make_session(session_id: str, mode: str, total_s: float, extra_events=(), user_id: str = "u_01"):
    """Return the session as a list of JSON-ready dicts, header first."""
    T = (total_s - 0.1) / (2 * OBJECTS)
    tracks, releases = build_tracks(T)

    events = [
        {"t": 0.0, "event": "task_start"},
        {"t": round(releases[OBJECTS - 1], 4), "event": "step_complete:transfer_out"},
        {"t": round(releases[-1], 4), "event": "step_complete:transfer_back"},
        {"t": round(total_s, 4), "event": "task_end"},
    ]
    events.extend(extra_events)

    poses = []
    # Like the Unity build: poses from t=0 and nothing after task_end.
    for frame in range(0, int(total_s * RATE_HZ) + 2):
        t = frame / RATE_HZ
        if t >= total_s:
            break
        for n, tool in enumerate(("grasper_L", "grasper_R")):
            pos, jaw = tracks[tool].at(t)
            # Small physiological tremor, a fixed sum of sines so output is reproducible.
            tremor = (
                0.00008 * math.sin(2 * math.pi * 5.3 * t + 1.1 * n),
                0.00008 * math.sin(2 * math.pi * 6.1 * t + 0.7 + 1.3 * n),
                0.00008 * math.sin(2 * math.pi * 4.7 * t + 2.0 + 0.9 * n),
            )
            yaw = 0.15 * math.sin(0.4 * t + n)
            poses.append({
                "t": round(t, 4),
                "tool": tool,
                "pos": [round(p + d, 5) for p, d in zip(pos, tremor)],
                "rot": [0.0, round(math.sin(yaw / 2), 4), 0.0, round(math.cos(yaw / 2), 4)],
                "jaw": round(jaw, 2),
                "contact": None,
                "force": None,
            })

    # Merge by time; at equal times events go first.
    body = sorted(events, key=lambda e: e["t"]) + poses
    body.sort(key=lambda line: (line["t"], 0 if "event" in line else 1))
    header = {
        "schema_version": 1,
        "session_id": session_id,
        "user_id": user_id,
        "task_id": "fls_peg_transfer",
        "case_id": "case_000",  # B's ID for the peg board: no anatomy, no manifest
        "mode": mode,
    }
    return [header] + body


# What the learner did during the practice attempt, as B would report it.
PRACTICE_EVENTS = [
    {"t": 6.5, "event": "overlay_answer", "id": "q_001", "choice": 1},
    {"t": 9.2, "event": "talk_start"},
    {"t": 11.6, "event": "talk_end"},
    {"t": 20.3, "event": "overlay_answer", "id": "q_002", "choice": 0},
    {"t": 31.0, "event": "talk_start"},
    {"t": 33.4, "event": "talk_end"},
    {"t": 40.8, "event": "overlay_answer", "id": "q_003", "choice": 2},
]

# What C sent during that attempt (Contract 4), plus C's private `t` and `answer`
# fields. The first line names the session the log belongs to.
PRACTICE_OVERLAY_LOG = [
    {"schema_version": 1, "session_id": "fake_peg"},
    {"t": 3.0, "cmd": "overlay_show", "id": "q_001", "kind": "quiz",
     "text": "Where must each object change hands?",
     "options": ["On the pegboard", "In mid-air", "On the floor of the box"],
     "anchor": None, "highlight": [], "ttl_s": 20, "answer": 1},
    {"t": 13.9, "cmd": "overlay_show", "id": "c_001", "kind": "caption",
     "text": "Pass it in mid-air, then place it on the opposite peg.", "ttl_s": 6},
    {"t": 17.0, "cmd": "overlay_show", "id": "q_002", "kind": "quiz",
     "text": "An object falls outside the field of view. What now?",
     "options": ["Leave it and continue; it is penalized", "Retrieve it and continue", "Restart the task"],
     "anchor": None, "highlight": [], "ttl_s": 20, "answer": 0},
    {"t": 35.8, "cmd": "overlay_show", "id": "c_002", "kind": "caption",
     "text": "Pick up a dropped object with the hand that dropped it.", "ttl_s": 6},
    {"t": 37.5, "cmd": "overlay_show", "id": "q_003", "kind": "quiz",
     "text": "What is the maximum time allowed for this task?",
     "options": ["300 seconds", "120 seconds", "600 seconds"],
     "anchor": None, "highlight": [], "ttl_s": 20, "answer": 0},
]

SESSIONS = {
    "sessions/fake_peg.jsonl": lambda: make_session("fake_peg", "practice", 52.1, PRACTICE_EVENTS),
    "sessions/fake_peg_assessed.jsonl": lambda: make_session("fake_peg_assessed", "assessed", 44.6),
    "edu/fixtures/fake_peg.overlay.jsonl": lambda: PRACTICE_OVERLAY_LOG,
    # Assessed mode shows no cards, so its log is the session line alone.
    "edu/fixtures/fake_peg_assessed.overlay.jsonl": lambda: [{"schema_version": 1, "session_id": "fake_peg_assessed"}],
}


def to_jsonl(lines) -> str:
    return "".join(json.dumps(line, separators=(",", ":")) + "\n" for line in lines)


def main(root: Path = REPO) -> None:
    for rel, build in SESSIONS.items():
        path = root / rel
        path.parent.mkdir(parents=True, exist_ok=True)
        text = to_jsonl(build())
        path.write_text(text, encoding="utf-8")
        print(f"wrote {rel} ({text.count(chr(10))} lines, {len(text) // 1024} KB)")


if __name__ == "__main__":
    main()
