#!/usr/bin/env python3
"""Run the overlay and voice conformance cases (AGENTS.md Contract 4, 2.4, 4.18) against a URL.

Usage: run.py [--url ws://localhost:8765] [--replay [FILE]] [--like-unity] [--speed 10]
              [--target unity|replay] [-k NAME ...] [--skip NAME ...] [--list]
              [--interactive] [--duration S] [--manifest FILE] [--ids FILE] [--json] [-v]

- No Unity: `run.py --replay` serves the sample session in-process on a free port and runs every
  case against it (target replay). `--like-unity` makes that replay send no header to a late joiner.
- Unity: `run.py --url ws://localhost:8765` with the scene in Play mode and a task running.
- -k / --only and --skip take a case name or a group name (overlay, robustness, events), repeatable.
- --interactive: cases that need a person ask "ACTION: ... [y/n]" on stderr and read stdin.
- --json: stdout is one JSON object {"url","target","ok","counts","results"}; nothing else.
Exit 0 all pass (skip and manual allowed), 1 any case failed, 2 cannot connect or bad usage/file.
"""
import argparse
import asyncio
import json
import sys
from pathlib import Path

TOOLS = Path(__file__).resolve().parents[1]
if str(TOOLS) not in sys.path:
    sys.path.insert(0, str(TOOLS))

from conformance import kit  # noqa: E402

DETAIL_WIDTH = 70


def build_parser():
    ap = argparse.ArgumentParser(description="Overlay and voice conformance cases (Contract 4).")
    ap.add_argument("--url", default="ws://localhost:8765", help="WebSocket to test (default ws://localhost:8765)")
    ap.add_argument("--replay", nargs="?", const=str(kit.SAMPLE), metavar="FILE",
                    help="serve FILE (default: the sample session) in-process and test that, no Unity needed")
    ap.add_argument("--like-unity", action="store_true",
                    help="with --replay: no header for a client that joins mid-session, as Unity does today")
    ap.add_argument("--speed", type=float, default=10.0, help="replay speed (default 10)")
    ap.add_argument("--target", choices=("unity", "replay"),
                    help="what is being tested (default replay with --replay, else unity)")
    ap.add_argument("-k", "--only", action="append", default=[], metavar="NAME",
                    help="run only this case or group (repeatable)")
    ap.add_argument("--skip", action="append", default=[], metavar="NAME",
                    help="skip this case or group (repeatable)")
    ap.add_argument("--list", action="store_true", help="list cases and exit")
    ap.add_argument("--interactive", action="store_true",
                    help="ask the person at the screen to confirm what only they can see")
    ap.add_argument("--duration", type=float, default=5.0, help="seconds of telemetry to capture (default 5)")
    ap.add_argument("--manifest", help="Contract 1 manifest: structure ids allowed in anchor and highlight")
    ap.add_argument("--ids", help="extra structure ids (JSON list or object with a structures list)")
    ap.add_argument("--json", action="store_true", help="print one JSON object instead of the table")
    ap.add_argument("-v", "--verbose", action="store_true", help="progress on stderr, full details")
    return ap


def note(msg):
    print(msg, file=sys.stderr, flush=True)


def print_list(import_failures):
    rows = [(c.name, c.group, c.doc) for c in kit.CASES.values()]
    rows += [(r.name, r.group, r.detail) for r in import_failures]
    w1 = max([len("CASE")] + [len(r[0]) for r in rows])
    w2 = max([len("GROUP")] + [len(r[1]) for r in rows])
    print(f"{'CASE':<{w1}}  {'GROUP':<{w2}}  DESCRIPTION", flush=True)
    for name, group, doc in rows:
        print(f"{name:<{w1}}  {group:<{w2}}  {doc}", flush=True)


def print_table(results, target, url, verbose):
    def cut(s):
        s = " ".join(str(s).split())
        return s if verbose or len(s) <= DETAIL_WIDTH else s[:DETAIL_WIDTH - 3] + "..."

    rows = [(r.name, r.group, r.status.upper(), f"{r.seconds:.2f}s", cut(r.detail)) for r in results]
    heads = ("CASE", "GROUP", "STATUS", "TIME", "DETAIL")
    widths = [max([len(heads[i])] + [len(r[i]) for r in rows]) for i in range(4)]
    line = lambda cols: "  ".join(f"{c:<{widths[i]}}" for i, c in enumerate(cols[:4])) + "  " + cols[4]
    print(line(heads), flush=True)
    for r in rows:
        print(line(r), flush=True)
    c = kit.counts(results)
    print(f"{target} {url}: {c['pass']} pass, {c['fail']} fail, {c['skip']} skip, {c['manual']} manual",
          flush=True)


async def probe(url):
    """Open and close one connection. Returns an error string, or None when it worked."""
    from websockets.asyncio.client import connect
    from websockets.exceptions import WebSocketException
    try:
        async with connect(url, max_queue=None, close_timeout=3, open_timeout=5):
            return None
    except (OSError, WebSocketException, asyncio.TimeoutError) as e:
        return f"{type(e).__name__}: {e}" if str(e) else type(e).__name__


async def run_against(a, url, target, structure_ids, server, import_failures):
    err = await probe(url)
    if err is not None:
        note(f"cannot connect to {url}: is Unity in Play mode? Or use --replay ({err})")
        return 2, None
    if a.verbose:
        note(f"# connected to {url}, target {target}")
    results = await kit.run_cases(url, names=a.only or None, skip=a.skip, target=target,
                                  interactive=a.interactive, duration=a.duration,
                                  structure_ids=structure_ids, server=server)
    return 0, list(import_failures) + results


async def amain(a, target, structure_ids, import_failures):
    if a.replay is not None:
        async with kit.replay_in_process(a.replay, speed=a.speed, loop=True, auto_answer=True,
                                         late_header=not a.like_unity) as h:
            code, results = await run_against(a, h.url, target, structure_ids, h.replay, import_failures)
            if a.verbose:
                for msg in h.log[-40:]:
                    note(f"# replay: {msg}")
            return code, h.url, results
    code, results = await run_against(a, a.url, target, structure_ids, None, import_failures)
    return code, a.url, results


def main(argv=None):
    ap = build_parser()
    try:
        a = ap.parse_args(argv)
    except SystemExit as e:
        return 0 if e.code == 0 else 2
    if a.like_unity and a.replay is None:
        note("--like-unity needs --replay")
        return 2
    if a.speed <= 0:
        note("--speed must be > 0")
        return 2
    if a.replay is not None and not Path(a.replay).is_file():
        note(f"cannot read replay file {a.replay}")
        return 2
    target = a.target or ("replay" if a.replay is not None else "unity")

    import_failures = kit.load_cases()
    if a.list:
        print_list(import_failures)
        return 0
    try:
        kit.select(a.only or None, a.skip)
    except ValueError as e:
        note(str(e) + (" (a case module failed to import)" if import_failures else ""))
        return 2
    try:
        structure_ids = kit.overlay_contract.load_structure_ids(a.manifest, a.ids)
    except (OSError, ValueError) as e:
        note(f"cannot load structure ids: {e}")
        return 2

    try:
        code, url, results = asyncio.run(amain(a, target, structure_ids, import_failures))
    except KeyboardInterrupt:
        note("interrupted")
        return 2
    except (OSError, ValueError) as e:
        note(f"ERROR: {type(e).__name__}: {e}")
        return 2
    if code:
        return code

    c = kit.counts(results)
    ok = c["fail"] == 0
    if a.json:
        print(json.dumps({"url": url, "target": target, "ok": ok, "counts": c,
                          "results": [{"name": r.name, "group": r.group, "status": r.status,
                                       "seconds": r.seconds, "detail": r.detail} for r in results]}),
              flush=True)
    else:
        print_table(results, target, url, a.verbose)
    return 0 if ok else 1


if __name__ == "__main__":
    sys.exit(main())
