#!/usr/bin/env python3
"""Rebuild into a scratch directory and audit both independent readers. Never changes inputs.
Requires Python 3 + NumPy, node on PATH, and the npm lockfile's two dependencies installed.
Usage: python reproduce.py frozen.glb /new/scratch [--compare animated.glb] [--archive original.zip]
"""

import argparse
from collections import Counter
import hashlib
import json
from pathlib import Path
import struct
import subprocess
import sys
import tempfile

HERE = Path(__file__).resolve().parent


def require(ok, msg):
    if not ok:
        raise ValueError(msg)


def run(*args, expected=0):
    proc = subprocess.run(list(map(str, args)), capture_output=True, text=True)
    if proc.stderr:
        print(proc.stderr, end="", file=sys.stderr)
    if proc.stdout:
        print(proc.stdout, end="")
    print("exit", proc.returncode, Path(str(args[1])).name)
    require(proc.returncode == expected, "unexpected process exit: " + str(args[:2]))
    return proc.stdout


def main():
    ap = argparse.ArgumentParser(description=__doc__)
    ap.add_argument("frozen", type=Path)
    ap.add_argument("new_output", type=Path)
    ap.add_argument("--compare", type=Path)
    ap.add_argument("--archive", type=Path)
    aa = ap.parse_args()
    src = aa.frozen
    new = aa.new_output
    new.mkdir(parents=True, exist_ok=False)
    out = new / "grasper_animated.glb"
    raw = new / "raw"
    raw.mkdir()
    run(sys.executable, HERE / "bake_grasper.py", src, out)
    if aa.compare:
        require(
            aa.compare.read_bytes() == out.read_bytes(),
            "regenerated GLB not byte-identical to supplied animated GLB",
        )
    # Validate both first, storing the raw unfiltered results even if a validator reports errors.
    records = []
    for name, p in [("frozen", src), ("animated", out)]:
        rep = raw / f"khronos_{name}.json"
        proc = subprocess.run(
            ["node", str(HERE / "validate_glb.cjs"), str(p), str(rep)],
            capture_output=True,
            text=True,
        )
        if proc.stderr:
            print(proc.stderr, file=sys.stderr)
        require(
            proc.returncode in [0, 1] and rep.is_file(),
            "official validator failed to run",
        )
        (raw / f"khronos_{name}_run.json").write_text(proc.stdout)
        records.append(json.loads(rep.read_text()))
    with tempfile.TemporaryDirectory(prefix="grasper-motion-cross-") as td:
        cross = Path(td)
        optional = ["--archive", aa.archive] if aa.archive else []
        run(
            sys.executable,
            HERE / "audit_grasper.py",
            src,
            out,
            raw,
            "--cross-dir",
            cross,
            *optional,
        )
        run(
            "node",
            HERE / "crosscheck_three.mjs",
            src,
            out,
            cross,
            raw / "three_crosscheck.json",
        )
        # Negative control: put the original rest matrix back on a COPY of one targeted
        # node; confirm the official validator actually reports this specific violation.
        buf = out.read_bytes()
        jl = struct.unpack_from("<I", buf, 12)[0]
        j = json.loads(buf[20 : 20 + jl])
        idx = j["animations"][0]["channels"][0]["target"]["node"]
        node = j["nodes"][idx]
        x, y, z = node.pop("translation")
        node["matrix"] = [1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1, 0, x, y, z, 1]
        js = json.dumps(j, separators=(",", ":")).encode()
        js += b" " * (-len(js) % 4)
        trailing = buf[20 + jl :]
        fixture = cross / "invalid_matrix_control.glb"
        fixture.write_bytes(
            struct.pack(
                "<4sIII4s", b"glTF", 2, 20 + len(js) + len(trailing), len(js), b"JSON"
            )
            + js
            + trailing
        )
        neg = cross / "negative.json"
        run("node", HERE / "validate_glb.cjs", fixture, neg, expected=1)
        issues = json.loads(neg.read_text())["issues"]
        codes = [m for m in issues["messages"] if m["severity"] == 0]
        require(
            any(m["code"] == "ANIMATION_CHANNEL_TARGET_NODE_MATRIX" for m in codes),
            "validator did not detect invalid target matrix",
        )
        negative = {
            "fixture": "temporary non-deliverable copy: restored a matrix on the left animation target",
            "expected_validator_exit_code": 1,
            "actual_validator_exit_code": 1,
            "error_messages": codes,
        }
    validation = {
        "asset_sha256": {
            p.name: hashlib.sha256(p.read_bytes()).hexdigest() for p in [src, out]
        },
        "full_issue_lists_identical": records[0]["issues"] == records[1]["issues"],
        "grouped_issues_by_code": {
            n: dict(Counter(m["code"] for m in rec["issues"]["messages"]))
            for n, rec in zip(["frozen", "animated"], records)
        },
        "negative_control": negative,
    }
    (raw / "validation_checks.json").write_text(json.dumps(validation, indent=2) + "\n")
    require(
        all(
            rec["issues"]["numErrors"] == 0
            and rec["issues"]["numWarnings"] == 0
            and not rec["issues"]["truncated"]
            for rec in records
        ),
        "validation findings (see raw reports)",
    )
    require(validation["full_issue_lists_identical"], "validator messages changed")
    print(
        "PASS. Rebuild, official checks, Python/Three playback, and negative-control evidence:",
        new,
    )


if __name__ == "__main__":
    main()
