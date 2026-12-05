"""Generate a mock cohort of peg-transfer sessions for the program grid and
insurer report. MOCK DATA: generated motion, invented learners, nobody's
performance. Deterministic: the same command writes the same files.

    python edu/tools/make_mock_cohort.py /tmp/cohort
    python -m edu.reports grid --sessions /tmp/cohort

Write it outside the repo: 24 sessions are about 8 MB and are not committed.
Each file is ordinary Contract 2 telemetry, so every figure in the reports is
still computed by the scorer from a session file.
"""
from __future__ import annotations

import sys
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parents[2]))
from edu.tools.make_fake_session import make_session, to_jsonl  # noqa: E402

# learner -> attempts in order: (mode, seconds, drops)
COHORT = {
    "mock_r1_a": [("practice", 71.4, 1), ("practice", 58.2, 0), ("assessed", 51.3, 0), ("assessed", 47.2, 0)],
    "mock_r1_b": [("practice", 66.0, 2), ("practice", 61.5, 1), ("assessed", 55.8, 1), ("assessed", 52.6, 0)],
    "mock_r2_a": [("practice", 52.9, 0), ("assessed", 46.1, 0), ("assessed", 44.8, 0), ("assessed", 45.5, 0)],
    "mock_r2_b": [("practice", 49.7, 0), ("assessed", 47.9, 0), ("assessed", 49.3, 0), ("assessed", 46.4, 0)],
    "mock_r3_a": [("practice", 45.0, 0), ("assessed", 41.2, 0), ("assessed", 42.7, 0), ("assessed", 40.9, 0)],
    "mock_ms_a": [("practice", 88.3, 3), ("practice", 79.9, 2), ("practice", 70.4, 1), ("assessed", 63.0, 1)],
}


def main(out_dir: Path) -> None:
    out_dir.mkdir(parents=True, exist_ok=True)
    count = 0
    for learner, attempts in COHORT.items():
        for n, (mode, seconds, drops) in enumerate(attempts, 1):
            session_id = f"mock_{learner[5:]}_{n:02d}"
            events = [{"t": round(seconds * (i + 1) / (drops + 1.5), 3), "event": "drop", "tool": "grasper_L"}
                      for i in range(drops)]
            lines = make_session(session_id, mode, seconds, events, user_id=learner)
            (out_dir / f"{session_id}.jsonl").write_text(to_jsonl(lines), encoding="utf-8")
            count += 1
    print(f"wrote {count} mock sessions for {len(COHORT)} mock learners to {out_dir}")


if __name__ == "__main__":
    if len(sys.argv) != 2:
        sys.exit("usage: python edu/tools/make_mock_cohort.py OUT_DIR   (choose a folder outside the repo)")
    main(Path(sys.argv[1]))
