#!/usr/bin/env python3
"""Generate a sample history of the one-minute chole_cvs run: eight generated attempts over a month, getting faster.

Usage: gen_chole_history.py [--out sessions] [--hz 5]

Each attempt is a gen_chole_session.py procedure cut the way the scripted one-minute run is cut
(ScriptedCholeDemo): retract, clip duct and artery, divide both; the hook dissection is taken out
and clear_triangle, expose_cystic_plate and critical_view are never written. Early attempts move
slower and carry the critical_contacts scenario's scissors slip onto the common bile duct.
user_id is demo_autoplay, as in the scripted run, so the web app applies the same run scope.
Synthetic motion, not a person's attempts; the web app scores them with edu.scorer like any
recording. Names follow the Unity pattern (s_<date>_<time>), so they are git-ignored in sessions/.
Same arguments => byte-identical files.
"""
import argparse
import json
import sys
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))
import gen_chole_session as gen  # noqa: E402

USER_ID = "demo_autoplay"  # ScriptedCholeDemo.DemoUserId
DISSECTION = ("clear_triangle", "expose_cystic_plate", "critical_view")
# (session_id, slowdown, scenario). Slowdown scales every motion (1.65 is the generator's own pace); the last
# attempt ends near 2:10, so a stage run of the scripted demo (about 1:40 with talk) is the newest and fastest.
HISTORY = [
    ("s_20261105_184000", 5.00, "critical_contacts"),
    ("s_20261109_065000", 4.40, "critical_contacts"),
    ("s_20261112_191000", 3.90, "clean"),
    ("s_20261116_070500", 3.60, "critical_contacts"),
    ("s_20261119_183000", 3.20, "clean"),
    ("s_20261123_064000", 2.90, "clean"),
    ("s_20261130_070000", 2.65, "clean"),
    ("s_20261203_184500", 2.45, "clean"),
]


def one_minute_cut(lines, hz):
    """Take out everything after retract_gallbladder's step line up to critical_view's, and close the gap.

    The gap is a whole number of pose intervals, so the poses stay evenly spaced across the cut.
    """
    header, body = json.loads(lines[0]), [json.loads(line) for line in lines[1:]]
    t_a = next(o["t"] for o in body if o.get("event") == "step_complete:retract_gallbladder")
    t_b = next(o["t"] for o in body if o.get("event") == "step_complete:critical_view")
    last_kept = max(o["t"] for o in body if "pos" in o and o["t"] <= t_a)
    first_after = min(o["t"] for o in body if "pos" in o and o["t"] > t_b)
    gap = round(first_after - last_kept - 1.0 / hz, 4)
    out = [header]
    for o in body:
        if t_a < o["t"] <= t_b:
            continue  # the dissection: its poses, its three step lines and anything said or answered during it
        if o["t"] > t_b:
            o = dict(o, t=round(o["t"] - gap, 4 if "pos" in o else 3))
        out.append(o)
    return [gen.dumps(o) for o in out]


def main(argv=None):
    ap = argparse.ArgumentParser(description="Generate a sample history of the one-minute chole_cvs run.")
    ap.add_argument("--out", default="sessions", help="folder to write into (default: sessions)")
    ap.add_argument("--hz", type=int, default=5,
                    help="pose lines per second (default 5: keeps the files quick to score; Unity records 30)")
    args = ap.parse_args(argv)
    gen.HZ = args.hz
    out = Path(args.out)
    out.mkdir(parents=True, exist_ok=True)
    original = gen.Plan.__init__
    for n, (sid, slowdown, scenario) in enumerate(HISTORY, start=1):
        def init(self, rng, grasper_L_holding, short=False, _s=slowdown):
            original(self, rng, grasper_L_holding, short)
            self.scale = _s
        gen.Plan.__init__ = init
        try:
            lines = gen.generate_lines(seed=200 + n, mode="practice", session_id=sid, user_id=USER_ID, scenario=scenario)
        finally:
            gen.Plan.__init__ = original
        path = out / f"{sid}.jsonl"
        path.write_text("\n".join(one_minute_cut(lines, args.hz)) + "\n", encoding="utf-8")
        print(f"{path}  {scenario}")
    return 0


if __name__ == "__main__":
    sys.exit(main())
