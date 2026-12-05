"""One command for the demo.

    python -m edu.demo                 web app with the live link; uses the simulator if it is running
    python -m edu.demo --no-headset    the fallback: also plays a recorded session in place of the simulator

Either way the app opens at http://localhost:3000 and every recorded attempt
can be scored and replayed with no simulator at all (AGENTS.md 2.4).

A mock cohort is added so the Program and Insurer report pages have more than
one learner. Its learner IDs start with `mock_`: generated motion, nobody's
performance. `--no-mock` leaves it out. It is written to a temporary folder
and never committed.

Set ANTHROPIC_API_KEY first for model-worded coaching and answers; without it
the fixed text is used.
"""
from __future__ import annotations

import argparse
import os
import signal
import subprocess
import sys
import tempfile
import webbrowser
from pathlib import Path

REPO = Path(__file__).resolve().parents[1]
FALLBACK = REPO / "unity" / "tools" / "samples" / "s_20261205_052700.jsonl"  # recorded in B's Unity build


def replay_command(recording: Path, port: int = 8765) -> list:
    """B's replay server standing in for the simulator, looping one recording."""
    return [sys.executable, str(REPO / "unity" / "tools" / "replay_server.py"), str(recording),
            "--loop", "--auto-answer", "--port", str(port)]


def session_folders(cohort_dir=None) -> list:
    folders = [REPO / "sessions", REPO / "unity" / "tools" / "samples"]
    return folders + ([Path(cohort_dir)] if cohort_dir else [])


def main(argv=None) -> int:
    parser = argparse.ArgumentParser(prog="python -m edu.demo", description="Start everything C needs for the demo.")
    parser.add_argument("--no-headset", action="store_true", help="play a recorded session in place of the simulator")
    parser.add_argument("--recording", type=Path, default=FALLBACK, help="recording for --no-headset (default: %(default)s)")
    parser.add_argument("--no-mock", action="store_true", help="leave out the mock cohort")
    parser.add_argument("--no-open", action="store_true", help="do not open the browser")
    parser.add_argument("--port", type=int, default=3000)
    args = parser.parse_args(argv)

    from edu.app.live import LiveBridge
    from edu.app.server import make_server

    replay = None
    with tempfile.TemporaryDirectory(prefix="dextra_mock_cohort_") as tmp:
        cohort = None
        if not args.no_mock:
            from edu.tools.make_mock_cohort import main as make_cohort
            cohort = Path(tmp)
            make_cohort(cohort)
            print("Mock cohort added (learner IDs start with mock_): generated, nobody's performance.")
        if args.no_headset:
            if not args.recording.is_file():
                print(f"demo: no recording at {args.recording}", file=sys.stderr)
                return 2
            replay = subprocess.Popen(replay_command(args.recording), stdout=subprocess.DEVNULL)
            print(f"No headset: replaying {args.recording.name} on ws://localhost:8765.")
        print("Coaching and answers: " + ("Claude, filtered." if os.environ.get("ANTHROPIC_API_KEY", "").strip()
                                          else "fixed text (ANTHROPIC_API_KEY is not set)."))
        # A replayed recording's overlay log is throwaway; a real run's log belongs beside Unity's session file.
        live = LiveBridge(log_dir=Path(tmp) if args.no_headset else REPO / "sessions")
        live.start()
        server = make_server(args.port, session_dirs=session_folders(cohort), live=live)
        url = f"http://localhost:{server.server_address[1]}"
        print(f"Open {url}  (Ctrl-C to stop)")
        if not args.no_open:
            webbrowser.open(url)
        signal.signal(signal.SIGTERM, lambda *_: (_ for _ in ()).throw(KeyboardInterrupt()))  # stop the replay too
        try:
            server.serve_forever()
        except KeyboardInterrupt:
            print()
        finally:
            server.server_close()
            live.stop()
            if replay:
                replay.terminate()
    return 0


if __name__ == "__main__":
    sys.exit(main())
