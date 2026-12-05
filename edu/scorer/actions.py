"""A record of each clip and cut in a session: where, with what, and why.

Nothing here is scored. Each record is read from the saved files only:
- where: the acting tool's recorded position nearest the event, projected onto
  the structure's centerline in the case's centerlines.json (A's file).
- with what: the tool named on the event, beside the tool the step file names.
- why: what was on record before the action: whether the critical view was
  complete, the answer to the pause card, and what the learner said shortly
  before. Words are present only when the transcript setting was on.

Not for clinical use.
"""
import json
import math
from pathlib import Path

REPO = Path(__file__).resolve().parents[2]
SAID_WINDOW_S = 30.0   # assumption by C: speech this close before an action, and after the action before it, is taken as about it
POSE_WINDOW_S = 0.5    # the tool position must be recorded this close to the event
NEAR_M = 0.01          # assumption by C: beyond this from the centerline the position says nothing about the structure
KINDS = {"clip_placed": "clip", "cut": "cut"}
NOTICE = ("Recorded, not scored. Position is the tool's recorded position at the action, measured along the "
          "modelled centerline; the simulator does not report where the structure was divided.")


def _json(path):
    try:
        return json.loads(Path(path).read_text(encoding="utf-8"))
    except (OSError, ValueError):
        return None


def _along(points, pos):
    """(fraction of the tube's length from its first point, distance to the centerline in metres)."""
    best, walked, total = (math.inf, 0.0), 0.0, 0.0
    for a, b in zip(points, points[1:]):
        seg = [b[i] - a[i] for i in range(3)]
        length = math.sqrt(sum(c * c for c in seg))
        if length == 0:
            continue
        u = max(0.0, min(1.0, sum((pos[i] - a[i]) * seg[i] for i in range(3)) / (length * length)))
        gap = math.dist(pos, [a[i] + u * seg[i] for i in range(3)])
        if gap < best[0]:
            best = (gap, walked + u * length)
        walked += length
        total = walked
    if not total or math.isinf(best[0]):
        return None
    return round(best[1] / total, 3), round(best[0], 4)


def _expected_tools(task_id, steps_dir):
    """kind -> tool IDs the step file names for clipping and for dividing."""
    data = _json(Path(steps_dir or REPO / "edu" / "data" / "steps") / f"{task_id}.json") or {}
    out = {"clip": set(), "cut": set()}
    for step in data.get("steps", []):
        name = str(step.get("step", ""))
        kind = "clip" if name.startswith("clip_") else "cut" if name.startswith("divide_") else None
        if kind:
            out[kind].update(step.get("tools", []))
    return out


def actions(header, events, samples, log, *, assets_dir=None, steps_dir=None) -> dict:
    """`events` and `samples` as read by edu.scorer.areas; `log` is its overlay-log reading."""
    case = header.get("case_id")
    lines = _json(Path(assets_dir or REPO / "assets") / str(case) / "centerlines.json") or {}
    tubes = {t["id"]: t["points"] for t in lines.get("tubes", []) if len(t.get("points", [])) > 1}
    expected = _expected_tools(header.get("task_id"), steps_dir)
    view_at = next((e["t"] for e in events if e["event"] == "step_complete:critical_view"), None)
    pause = next((c for c in log["cards"] if c.get("role") == "pause"), None)
    transcript = bool((log["settings"] or {}).get("transcript"))

    rows, clips = [], {}
    for event in events:
        name, _, structure = event["event"].partition(":")
        if name not in KINDS:
            continue
        kind, t, tool = KINDS[name], event["t"], event.get("tool")
        where = {"along": None, "off_centerline_m": None, "why": None}
        near = min(samples.get(tool, []), key=lambda s: abs(s[0] - t), default=None)
        if tool is None:
            where["why"] = "The event names no tool."
        elif near is None or abs(near[0] - t) > POSE_WINDOW_S:
            where["why"] = "No position was recorded for this tool at that moment."
        elif structure not in tubes:
            where["why"] = "This case has no centerline for that structure."
        else:
            found = _along(tubes[structure], near[1:4])
            if found and found[1] > NEAR_M:
                where["why"] = f"The tool was recorded {found[1]} m from the structure, too far to place the action on it."
            elif found:
                where.update(along=found[0], off_centerline_m=found[1])
                where.pop("why")
        if kind == "clip":
            if where["along"] is not None:
                clips.setdefault(structure, []).append(where["along"])
        else:
            placed = clips.get(structure, [])
            cut_at = where["along"]
            where["clips_on_structure_before"] = sum(1 for e in events if e["event"] == f"clip_placed:{structure}" and e["t"] < t)
            where["clips_gallbladder_side"] = sum(1 for c in placed if c < cut_at) if cut_at is not None else None
            where["clips_far_side"] = sum(1 for c in placed if c > cut_at) if cut_at is not None else None
            where["between_clips"] = (where["clips_gallbladder_side"] > 0 and where["clips_far_side"] > 0) if cut_at is not None else None

        answer = None
        if pause is not None:
            picks = [(e["t"], e.get("choice")) for e in events if e["event"] == "overlay_answer" and e.get("id") == pause["id"]]
            picks += [(s["t"], s["said"]["choice"]) for s in log["said"] if s["said"].get("card") == pause["id"]]
            picks = sorted(p for p in picks if isinstance(p[1], int) and p[0] <= t)
            if picks:
                choice = picks[-1][1]
                answer = {"t": picks[-1][0], "choice": pause["options"][choice] if 0 <= choice < len(pause["options"]) else None,
                          "accepted": choice in pause.get("accept", [])}
        since = max([t - SAID_WINDOW_S] + [r["t"] for r in rows])  # words before an earlier action belong to that one
        heard = [s for s in log["said"] if since <= s["t"] <= t and s["t"] > since - (since == t - SAID_WINDOW_S) and (s["said"].get("text") or s["said"].get("tags"))]
        why = {
            "critical_view_complete": view_at is not None and view_at <= t,
            "pause_card": answer if pause is not None else None,
            "pause_card_shown": pause is not None and pause["t"] <= t,
            "said_before": [{"t": s["t"], "text": s["said"].get("text"), "tags": s["said"].get("tags", [])} for s in heard]
            if transcript else None,
        }
        if not transcript:
            why["said_why"] = "The transcript setting was off, so no words were saved." if log["settings"] else "No overlay log."
        rows.append({"t": t, "kind": kind, "structure": structure, "tool": tool,
                     "tool_named_for_step": sorted(expected[kind]) or None,
                     "tool_as_named": (tool in expected[kind]) if expected[kind] and tool else None,
                     "where": where, "why": why})
    return {"notice": NOTICE, "said_window_s": SAID_WINDOW_S, "near_m": NEAR_M,
            "assumptions": "The two limits above are C's choices, not published values.",
            "along_meaning": "0 is the gallbladder end of the structure and 1 the far end, along A's centerline.",
            "actions": rows}
