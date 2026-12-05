"""Generate complete eight-step `chole_cvs` recordings in Contract 2 format.

B's Unity build does not yet complete all eight steps, so no recorded attempt
reaches the end. These files let the scorer, the attending, the five-area
assessment and the reports be exercised on a complete run. They are generated,
not a person's attempt, and show nothing about whether the task is playable.
Not for clinical use.

    python edu/tools/make_chole_session.py                 # the one recording kept in the repo
    python edu/tools/make_chole_session.py --series DIR    # one learner's whole series, into DIR

Writes, for each attempt:
    sessions/<id>.jsonl                 the recording
    edu/fixtures/<id>.overlay.jsonl     C's overlay log, produced by running the real attending over it
(with --series, both go into DIR).

The series is five attempts by one made-up learner: a slow guided one that
stalls and touches the bile duct, one that answers the pause card "not yet",
one that meets the benchmark, a re-test 31 days later, and an assessed one.
Only the third is kept in the repo: it keeps the repo small, and a generated
assessed attempt in `sessions/` would be counted in the insurer report.

Output is deterministic: running this again rewrites identical files.

Tool tips move through A's reference points for case_001
(`assets/case_001/step_targets.json`). Step timings are chosen by C; they are
not measurements. `force` is null on every pose line: nothing here models tissue.
Only the grasper and the instrument in use report poses, to keep the files small.
"""
from __future__ import annotations

import json
import math
import sys
from pathlib import Path

REPO = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(REPO))

from edu.attending.engine import attending_for  # noqa: E402

RATE_HZ = 30
CASE = "case_001"
USER = "u_generated"
TOOLS = ("grasper_L", "hook", "clip_applier", "scissors")
STEPS = ("retract_gallbladder", "clear_triangle", "expose_cystic_plate", "critical_view",
         "clip_duct", "clip_artery", "divide_duct", "divide_artery")
# Seconds each step takes at speed 1.0. Dissection (steps 2 to 4) 228 s, clip and cut 96 s.
BASE = (24.0, 122.0, 74.0, 32.0, 26.0, 22.0, 24.0, 24.0)

# id, mode, time scale, level, saved start time, what goes wrong
ATTEMPTS = (
    ("generated_chole_1", "practice", 1.45, "guided", "2026-09-01T09:00:00+00:00", "stalls"),
    ("generated_chole_2", "practice", 1.15, "practice", "2026-09-03T09:00:00+00:00", "says_not_yet"),
    ("generated_chole", "practice", 0.95, "practice", "2026-09-08T09:00:00+00:00", None),
    ("generated_chole_30d", "practice", 0.98, "practice", "2026-10-09T09:00:00+00:00", None),
    ("generated_chole_assessed", "assessed", 1.0, None, "2026-10-10T09:00:00+00:00", None),
)


def _points(value):
    """Every [x, y, z] inside A's data for one step, in file order."""
    if isinstance(value, list) and len(value) == 3 and all(isinstance(v, (int, float)) for v in value):
        return [tuple(value)]
    if isinstance(value, dict):
        value = [v for k, v in value.items() if k not in ("pull_dir", "view_dirs", "normal", "tangent", "approach")]
    return [p for item in value for p in _points(item)] if isinstance(value, list) else []


def _lerp(a, b, u):
    u = u * u * (3.0 - 2.0 * u)
    return tuple(x + (y - x) * u for x, y in zip(a, b))


def make(session_id, mode, scale, problem):
    targets = json.loads((REPO / "assets" / CASE / "step_targets.json").read_text(encoding="utf-8"))
    centre = targets["triangle"]["center"]
    front = targets["triangle"]["normal_front"]
    ends, t = [], 0.0
    for n, seconds in enumerate(BASE):
        t += 262.0 if (problem == "stalls" and n == 1) else seconds * scale
        ends.append(round(t, 2))
    total = round(ends[-1] + 3.0, 2)

    # Keyframes per tool: (t, position). An idle tool waits in front of the triangle.
    keys, acts = {}, []
    for n, tool in enumerate(TOOLS):
        park = tuple(c + 0.05 * f + 0.012 * (n - 1.5) * (i == 0) for i, (c, f) in enumerate(zip(centre, front)))
        keys[tool] = [(0.0, park)]
    begin = 0.0
    for step, end in zip(STEPS, ends):
        spec = targets["steps"][step]
        way = _points({k: v for k, v in spec.items() if k != "fundus"}) or [tuple(centre)]
        track = keys[spec["tool"]]
        for i, point in enumerate(way):
            track.append((begin + (end - begin) * (i + 1) / (len(way) + 1), point))
            if "structure" in spec:  # a clip or a cut happens where and when the tool reaches A's point
                acts.append((round(track[-1][0], 2), ("clip_placed:" if "clips" in spec else "cut:") + spec["structure"],
                             spec["tool"]))
        if spec["tool"] != "grasper_L":  # the grasper keeps holding the gallbladder; the others withdraw
            track.append((end, track[0][1]))
        begin = end

    def at(tool, when):
        track = keys[tool]
        for (t0, p0), (t1, p1) in zip(track, track[1:]):
            if t0 <= when < t1:
                return _lerp(p0, p1, (when - t0) / (t1 - t0))
        return track[-1][1]

    events = [{"t": 0.0, "event": "task_start"}]
    events += [{"t": end, "event": f"step_complete:{step}"} for step, end in zip(STEPS, ends)]
    cvs = ends[3]
    events += [{"t": when, "event": name, "tool": tool} for when, name, tool in acts]
    if problem == "stalls":
        # The bail-out card appears after 240 s with no step completed; the learner calls for help.
        events.append({"t": round(ends[0] + 247, 2), "event": "overlay_answer", "id": "d_bailout", "choice": 2})
        events.append({"t": round(ends[1] - 20, 2), "event": "critical_contact:common_bile_duct", "tool": "hook"})
        events.append({"t": round(ends[2] - 15, 2), "event": "critical_contact:cystic_artery", "tool": "hook"})
    if mode == "practice":
        # Answers to the cards the attending shows (IDs from the quiz bank and the step guide).
        events += [{"t": round(ends[0] + 5, 2), "event": "overlay_answer", "id": "q_cvs_triangle", "choice": 0},
                   {"t": round(ends[1] + 6, 2), "event": "overlay_answer", "id": "q_cvs_plate", "choice": 0},
                   {"t": round(ends[2] + 5, 2), "event": "overlay_answer", "id": "q_cvs_two_structures",
                    "choice": 1 if problem == "stalls" else 0},
                   {"t": round(cvs + 4, 2), "event": "overlay_answer", "id": "d_pause",
                    "choice": 1 if problem == "says_not_yet" else 0}]
    events.append({"t": total, "event": "task_end"})

    poses = []
    for frame in range(int(total * RATE_HZ)):
        when = frame / RATE_HZ
        using = next((targets["steps"][s]["tool"] for s, e in zip(STEPS, ends) if when < e), None)
        for n, tool in enumerate(TOOLS):
            if tool not in ("grasper_L", using):
                continue
            pos = at(tool, when)
            tremor = [0.00002 * math.sin(2 * math.pi * f * when + 1.1 * n + k)
                      for k, f in enumerate((5.3, 6.1, 4.7))]
            holding = tool == "grasper_L" and when >= ends[0] * 0.5
            poses.append({"t": round(when, 4), "tool": tool, "pos": [round(p + d, 5) for p, d in zip(pos, tremor)],
                          "rot": [0.0, 0.0, 0.0, 1.0], "jaw": 0.1 if holding else 0.8,
                          "contact": "gallbladder" if holding else None, "force": None})
    body = events + poses
    body.sort(key=lambda line: (line["t"], 0 if "event" in line else 1))
    header = {"schema_version": 1, "session_id": session_id, "user_id": USER, "task_id": "chole_cvs",
              "case_id": CASE, "mode": mode}
    return [header] + body


def overlay_log(lines, level, started_at):
    """Run the real attending over the recording and return its log, with the saved start time."""
    attending = attending_for(lines[0], level=level, started_at=started_at)
    # Before each cut the made-up learner says what they are about to do. Kept only if the transcript is on.
    cuts = [(line["t"] - 2.0, line["event"].split(":")[1].replace("_", " ")) for line in lines
            if str(line.get("event", "")).startswith("cut:")]
    for line in lines:
        while cuts and line.get("t", 0.0) >= cuts[0][0]:
            attending.heard(f"I'm going to divide the {cuts.pop(0)[1]} between the clips.")
        attending.feed(line)
    return attending.log_text()


KEPT = ("generated_chole",)


def write_series(folder, only=None) -> list:
    """Write the attempts (all, or those named) with their overlay logs into `folder`."""
    folder = Path(folder)
    folder.mkdir(parents=True, exist_ok=True)
    written = []
    for session_id, mode, scale, level, started_at, problem in ATTEMPTS:
        if only and session_id not in only:
            continue
        lines = make(session_id, mode, scale, problem)
        text = "".join(json.dumps(line, separators=(",", ":")) + "\n" for line in lines)
        (folder / f"{session_id}.jsonl").write_text(text, encoding="utf-8")
        (folder / f"{session_id}.overlay.jsonl").write_text(overlay_log(lines, level, started_at), encoding="utf-8")
        written.append(session_id)
    return written


def main(argv=None) -> int:
    argv = sys.argv[1:] if argv is None else argv
    if argv[:1] == ["--series"] and len(argv) == 2:
        print("\n".join(write_series(argv[1])))
        return 0
    if argv:
        print(__doc__)
        return 2
    for session_id in write_series(REPO / "sessions", KEPT):
        log = REPO / "sessions" / f"{session_id}.overlay.jsonl"
        log.replace(REPO / "edu" / "fixtures" / log.name)
        print(session_id)
    return 0


if __name__ == "__main__":
    sys.exit(main())
