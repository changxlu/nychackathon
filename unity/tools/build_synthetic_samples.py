#!/usr/bin/env python3
"""Regenerate every synthetic sample session, validate it, and score it (writes the .score.json files).

Usage: build_synthetic_samples.py [--scorer-root DIR]   (DIR = a checkout with edu/scorer, default: repo root)
chole_cvs samples are stored gzipped (about 6 MB each uncompressed): `gunzip -k` before replaying.
All files are SYNTHETIC (generated, not recorded in Unity). Never mix them with real sessions (AGENTS.md 2.6).
"""
import argparse, gzip, json, subprocess, sys
from pathlib import Path

HERE = Path(__file__).resolve().parent
REPO = HERE.parent.parent
S, T = HERE / "samples", HERE / "samples" / "tasks"
MANIFEST = REPO / "assets" / "case_001" / "manifest.json"

# (file stem, generator, scenario, mode, header, gz)
CHOLE = [("s_chole_clean_synthetic", "clean", "practice", True), ("s_chole_critical_contacts_synthetic", "critical_contacts", "practice", True),
         ("s_chole_clip_then_cut_synthetic", "clip_then_cut", "practice", True), ("s_chole_assessed_synthetic", "assessed", "assessed", True),
         ("s_chole_late_client_no_header_synthetic", "clean", "practice", False)]
PEG = [("s_peg_clean_synthetic", "clean", "practice"), ("s_peg_unretrievable_drop_synthetic", "one_unretrievable_drop", "practice"),
       ("s_peg_slip_recovered_synthetic", "slip_recovered", "practice"), ("s_peg_assessed_synthetic", "assessed", "assessed")]


def run(cmd, cwd=None):
    p = subprocess.run(cmd, cwd=cwd, capture_output=True, text=True)
    return p.returncode, (p.stdout + p.stderr).strip()


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--scorer-root", type=Path, default=REPO)
    a = ap.parse_args()
    rows = []
    jobs = []
    for stem, sc, mode, hdr in CHOLE:
        jobs.append((stem, "gen_chole_session.py", sc, mode, hdr, "chole_cvs", True))
    for stem, sc, mode in PEG:
        jobs.append((stem, "gen_peg_synthetic.py", sc, mode, True, "fls_peg_transfer", False))
    for stem, gen, sc, mode, hdr, task, gz in jobs:
        out = S / (stem + ".jsonl")
        cmd = [sys.executable, "-B", str(HERE / gen), "--out", str(out), "--scenario", sc, "--mode", mode, "--session-id", stem, "--seed", "1"]
        if not hdr:
            cmd.append("--no-header")
        rc, msg = run(cmd)
        assert rc == 0, msg
        vcmd = [sys.executable, "-B", str(HERE / "validate_session.py"), str(out), "--task-file", str(T / f"{task}_fixture_stub.json"), "--strict"]
        if task == "chole_cvs":
            vcmd += ["--manifest", str(MANIFEST)]
        vrc, vmsg = run(vcmd)
        score = S / (stem + ".score.json")
        if score.exists():
            score.unlink()
        src, smsg = run([sys.executable, "-B", "-m", "edu.scorer", str(out), "--task", str(T / f"{task}_fixture_stub.json"), "--assets", str(REPO / "assets"), "--out", str(score)], cwd=a.scorer_root)
        summ = ""
        if src == 0 and score.exists():
            d = json.loads(score.read_text())
            m = d["metrics"]
            summ = f"time_s {m.get('time_s')}, drops {m.get('drops')}, path_m {m.get('path_m')}, crit {m.get('critical_contacts')}, pass {d.get('pass')}, assists {d.get('assists')}"
        else:
            summ = "no score: " + smsg.splitlines()[-1][-110:]
        rows.append((stem, vrc, src, summ))
        if gz and out.stat().st_size > 2_000_000:
            data = out.read_bytes()
            with open(str(out) + ".gz", "wb") as raw, gzip.GzipFile(filename="", mode="wb", fileobj=raw, compresslevel=9, mtime=0) as g:
                g.write(data)
            out.unlink()
    print("| sample | validator exit | scorer exit | score |\n|---|---|---|---|")
    for r in rows:
        print(f"| {r[0]} | {r[1]} | {r[2]} | {r[3]} |")


if __name__ == "__main__":
    main()
