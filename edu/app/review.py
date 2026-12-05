"""Case-review figures for the debrief page, computed here from the recording (AGENTS.md 2.6).

The page only draws what this returns. Times are seconds as recorded (t since task_start);
lengths are meters, summed tip to tip the way the scorer sums path_m. Nothing here is a
score, a pass line or a level: those stay in edu.scorer.
"""
from __future__ import annotations

import math
import re

GAP_S = 0.5  # a hole in a tool's samples longer than this ends a run
MOVING_M_S = 0.004  # tip speed above this counts as the instrument moving
MERGE_S = 1.0  # moving runs closer than this are drawn as one


def _split(event: str):
    name, _, arg = str(event or "").partition(":")
    return name, arg


def steps(task_steps: list, events: list, start: float, end: float, not_in_run=()) -> dict:
    """Each protocol step: done or not, and the span from the previous completion to its own.

    not_in_run: steps this kind of run leaves out by design (a run scope in edu/app/catalog.json);
    they are marked in_run False and are not counted as missing or as skipped before a later step.
    """
    done = {}
    for e in events:
        name, arg = _split(e.get("event"))
        if name == "step_complete" and start <= e["t"] <= end and arg not in done:
            done[arg] = e["t"]
    order = sorted(done.items(), key=lambda kv: kv[1])
    spans, prev = {}, start
    for sid, t in order:
        spans[sid] = (prev, t)
        prev = t
    rows = []
    for i, sid in enumerate(task_steps):
        if sid in spans:
            t0, t1 = spans[sid]
            skipped = [s for s in task_steps[:i] if s not in not_in_run and (s not in done or done[s] > t1)]
            rows.append({"id": sid, "done": True, "start": round(t0, 2), "end": round(t1, 2),
                         "duration_s": round(t1 - t0, 2), "earlier_steps_not_done": skipped})
        elif sid in not_in_run:
            rows.append({"id": sid, "done": False, "in_run": False})
        else:
            rows.append({"id": sid, "done": False})
    in_run = [sid for sid in task_steps if sid not in not_in_run or sid in spans]
    return {"rows": rows, "done": sum(1 for sid in in_run if sid in spans), "total": len(in_run),
            "completion_order": [sid for sid, _ in order]}


def tools(paths: dict, start: float, end: float) -> list:
    """Per instrument: tip path, time touching tissue, contact runs by structure, and when it moved."""
    out = []
    for tool in sorted(paths):
        pts = sorted((p for p in paths[tool] if start <= p[0] <= end), key=lambda p: p[0])
        if not pts:
            continue
        length, contact_s, runs, moving = 0.0, 0.0, [], []
        for a, b in zip(pts, pts[1:]):
            step = math.dist(a[1:4], b[1:4])
            length += step
            dt = b[0] - a[0]
            if dt <= 0 or dt > GAP_S:
                continue
            if a[5]:
                contact_s += dt
                if runs and runs[-1][2] == a[5] and abs(runs[-1][1] - a[0]) < 1e-6:
                    runs[-1][1] = b[0]
                else:
                    runs.append([a[0], b[0], a[5]])
            if step / dt > MOVING_M_S:
                if moving and a[0] - moving[-1][1] <= MERGE_S:
                    moving[-1][1] = b[0]
                else:
                    moving.append([a[0], b[0]])
        out.append({"tool": tool, "path_m": round(length, 3), "contact_s": round(contact_s, 1),
                    "moving_s": round(sum(t1 - t0 for t0, t1 in moving), 1),
                    "contacts": [[round(t0, 2), round(t1, 2), sid] for t0, t1, sid in runs],
                    "moving": [[round(t0, 2), round(t1, 2)] for t0, t1 in moving]})
    return out


def marks(events: list, start: float, end: float) -> dict:
    """Clips, cuts, critical contacts, drops, quiz answers and questions to the attending, in time order."""
    out, talk = [], None
    critical, clips, cuts = {}, {}, {}
    for e in events:
        t = e.get("t")
        if not isinstance(t, (int, float)) or not start <= t <= end:
            continue
        name, arg = _split(e.get("event"))
        if name == "critical_contact":
            critical[arg] = critical.get(arg, 0) + 1
            out.append({"t": t, "kind": "critical_contact", "structure": arg, "tool": e.get("tool")})
        elif name == "clip_placed":
            clips[arg] = clips.get(arg, 0) + 1
            out.append({"t": t, "kind": "clip", "structure": arg, "tool": e.get("tool")})
        elif name == "cut":
            cuts[arg] = cuts.get(arg, 0) + 1
            out.append({"t": t, "kind": "cut", "structure": arg, "tool": e.get("tool")})
        elif name == "drop":
            out.append({"t": t, "kind": "drop", "tool": e.get("tool")})
        elif name == "overlay_answer":
            out.append({"t": t, "kind": "quiz"})
        elif name == "talk_start":
            talk = t
        elif name == "talk_end" and talk is not None:
            out.append({"t": talk, "t_end": t, "kind": "talk"})
            talk = None
    return {"marks": out, "critical_by_structure": critical, "clips_by_structure": clips, "cuts_by_structure": cuts,
            "clips": sum(clips.values()), "cuts": sum(cuts.values())}


def rules(rubric: dict | None, events: list, start: float, end: float, rule_results) -> list:
    """The rubric's safety rules as the scorer judges them (rule_results is the scorer's own function)."""
    if not rubric:
        return []
    window = []
    for e in events:
        t = e.get("t")
        if isinstance(t, (int, float)) and start <= t <= end:
            name, arg = _split(e.get("event"))
            window.append((t, name, arg))
    return rule_results(rubric, window)


SESSION_TIME = re.compile(r"^s_(\d{4})(\d{2})(\d{2})_(\d{2})(\d{2})")


def recorded_at(session_id: str):
    m = SESSION_TIME.match(session_id or "")
    return f"{m[1]}-{m[2]}-{m[3]}T{m[4]}:{m[5]}" if m else None


def history(rows: list) -> dict:
    """Attempts at one procedure in recorded order, and the change from the first complete one to the latest.

    rows: dicts with session_id, at, mode, time_s, critical_contacts, path_m, steps_done, steps_total,
    complete. Undated recordings are counted and left out of the order.
    """
    dated = sorted((r for r in rows if r["at"]), key=lambda r: (r["at"], r["session_id"]))
    for n, r in enumerate(dated, start=1):
        r["n"] = n
    complete = [r for r in dated if r["complete"] and isinstance(r["time_s"], (int, float))]
    summary = None
    if len(complete) >= 2:
        first, last = complete[0], complete[-1]
        summary = {"first_time_s": first["time_s"], "first_n": first["n"],
                   "latest_time_s": last["time_s"], "latest_n": last["n"],
                   "best_time_s": min(r["time_s"] for r in complete),
                   "change_pct": round((last["time_s"] - first["time_s"]) / first["time_s"] * 100)}
    streak = 0
    for r in reversed(dated):
        if r["critical_contacts"] != 0:
            break
        streak += 1
    return {"rows": dated, "undated": len(rows) - len(dated), "complete": len(complete),
            "summary": summary, "no_contact_streak": streak}
