"""Attempt history for one learner on one task: how many attempts it took to
meet the benchmark, and whether it was still met at the 30 and 90 day re-tests.

Works from the five-area assessment of each recording (edu/scorer/areas.py),
so it inherits its rules: computed from saved files, reproducible, simulated.
Practice and assessed attempts are never mixed (AGENTS.md 2.6): the history
of an attempt is the other attempts by the same learner, at the same task, in
the same mode.

Order and dates come from the start time C saves in each overlay log (`at`).
An attempt with no saved start time is counted but cannot be placed in time,
so it is left out of the order and the re-tests, and the output says so.
"""
from __future__ import annotations

from datetime import timedelta

from edu.scorer.areas import _measure, assess, load_benchmark, parse_time
from edu.scorer.score import REPO, read_header

__all__ = ["learning", "assess_with_history", "same_learner"]


def learning(rows: list, session_id: str, retests_days=(30, 90)) -> dict:
    """`rows`: one dict per attempt in the same mode, with `session_id`, `at`
    (ISO text or None) and `benchmark_met` (True, False or None)."""
    dated = sorted((dict(r, when=parse_time(r["at"])) for r in rows if parse_time(r.get("at"))),
                   key=lambda r: (r["when"], r["session_id"]))
    undated = len(rows) - len(dated)
    order = [r["session_id"] for r in dated]
    first = next((n for n, r in enumerate(dated) if r["benchmark_met"]), None)
    note = f"{undated} attempt(s) have no saved start time and are left out of the order." if undated else None
    measures = [
        _measure("attempts", "Attempts at this task in this mode", len(rows), why="A count, not a score.", note=note),
        _measure("attempt_number", "This attempt's place in the order",
                 order.index(session_id) + 1 if session_id in order else None,
                 why="A count, not a score." if session_id in order else "This attempt has no saved start time."),
        _measure("attempts_to_benchmark", "Attempts needed to first meet the benchmark",
                 None if first is None else first + 1,
                 why="No published number of attempts to compare with." if first is not None
                 else "The benchmark has not been met yet."),
    ]
    for days in retests_days:
        label = f"Benchmark still met at the {days}-day re-test"
        if first is None:
            measures.append(_measure(f"retained_{days}d", label, None, why="The benchmark has not been met yet."))
            continue
        due = dated[first]["when"] + timedelta(days=days)
        retest = next((r for r in dated[first + 1:] if r["when"] >= due), None)
        if retest is None:
            measures.append(_measure(f"retained_{days}d", label, None, due=due.isoformat(),
                                     why=f"No attempt {days} days or more after the benchmark was first met."))
        elif retest["benchmark_met"] is None:
            measures.append(_measure(f"retained_{days}d", label, None, retest=retest["session_id"],
                                     why="The re-test could not be judged against the benchmark."))
        else:
            measures.append(_measure(f"retained_{days}d", label, retest["benchmark_met"],
                                     points=1.0 if retest["benchmark_met"] else 0.0, retest=retest["session_id"],
                                     source="Re-test intervals are a product decision; the benchmark itself rests on "
                                            "the published references named under technical skill and safety."))
    return {"measures": measures, "order": order}


def same_learner(header: dict, files: dict) -> dict:
    """The recordings in `files` ({session_id: path}) by this learner, at this task, in this mode."""
    out = {}
    for session_id, path in files.items():
        try:
            other = read_header(path)
        except Exception:  # an unreadable neighbour is not part of anyone's history
            continue
        if isinstance(other, dict) and all(other.get(k) == header.get(k) for k in ("user_id", "task_id", "mode")):
            out[session_id] = path
    return out


def assess_with_history(session_id: str, files: dict, overlay_for, cache=None, **dirs) -> dict:
    """Five-area assessment of `session_id` with its learning area filled in.

    `files` is {session_id: path} for every known recording; `overlay_for`
    maps (session_id, path) to that recording's overlay log path or None.
    `cache`, if given, keeps each recording's own assessment between calls;
    the caller empties it when a file changes.
    """
    cache = {} if cache is None else cache
    path = files[session_id]
    rows = []
    for other_id, other_path in sorted(same_learner(read_header(path), files).items()):
        try:
            if str(other_path) not in cache:
                cache[str(other_path)] = assess(other_path, overlay_log_path=overlay_for(other_id, other_path), **dirs)
            found = cache[str(other_path)]
        except Exception:
            if other_id == session_id:
                raise
            continue  # one unscoreable neighbour must not stop this assessment
        rows.append({"session_id": other_id, "at": found["recorded_at"], "benchmark_met": found["benchmark_met"],
                     "index": found["index"], "scored_weight": found["scored_weight"]})
    bench = load_benchmark((dirs.get("benchmarks_dir") or REPO / "edu" / "data" / "benchmarks")
                           / f"{read_header(path)['task_id']}.json")
    history = learning(rows, session_id, tuple(bench.get("benchmark_met", {}).get("retests_days", (30, 90))))
    result = assess(path, overlay_log_path=overlay_for(session_id, path), history=history,
                    base=cache.get(str(path)), **dirs)
    placed = {r["session_id"]: r for r in rows}
    result["history"] = [placed[sid] for sid in history["order"]]
    return result
