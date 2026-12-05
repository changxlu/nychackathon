#!/usr/bin/env python3
"""Rebuild only the two review archives and loose member checksum lists, from the pinned Git base."""

import argparse
from hashlib import sha256
from io import BytesIO
import json
from pathlib import Path
import subprocess
from zipfile import ZipFile, ZipInfo, ZIP_DEFLATED

QA = Path(__file__).resolve().parent
INSTRUMENTS = QA.parent
REPO = INSTRUMENTS.parent.parent
LOCK = json.loads((QA / "source-lock.json").read_bytes())


def build(tool, companion, filename, changes, verify):
    directory = INSTRUMENTS / tool
    dest = directory / filename
    base_path = str(dest.relative_to(REPO))
    old = subprocess.check_output(
        ["git", "-C", str(REPO), "show", LOCK["asset_base"] + ":" + base_path]
    )
    assert sha256(old).hexdigest() == LOCK["base_companion_archives"][filename]
    with ZipFile(BytesIO(old)) as z:
        assert len(z.namelist()) == len(set(z.namelist())) and not z.testzip()
        files = {p: z.read(p) for p in z.namelist()}
    original_manifest = files.pop("SHA256SUMS.txt").decode().splitlines()
    assert set(original_manifest) == {
        sha256(data).hexdigest() + "  " + p for p, data in files.items()
    }
    source = directory / companion
    for s in changes + [
        "frames.json",
        "physics_profile.json",
        "START_HERE_B-William.md",
    ]:
        files[s] = (source / s).read_bytes()
    assert all(
        files[s] == (directory / s).read_bytes()
        for s in ["frames.json", "physics_profile.json"]
    )
    for s in ["check_alignment.py", "source-lock.json", "README.md"]:
        files["physics-qa/" + s] = (QA / s).read_bytes()
    assert not any(
        n.endswith(".zip") or d.startswith(b"version https://git-lfs")
        for n, d in files.items()
    )
    digest = (
        "".join(sha256(files[n]).hexdigest() + "  " + n + "\n" for n in sorted(files))
    ).encode()
    files["SHA256SUMS.txt"] = digest
    buf = BytesIO()
    with ZipFile(buf, "w") as z:
        for n in sorted(files):
            info = ZipInfo(n, date_time=(2026, 12, 5, 0, 0, 0))
            info.create_system = 3
            info.external_attr = 0o100644 << 16
            z.writestr(info, files[n], ZIP_DEFLATED, compresslevel=9)
    out = buf.getvalue()
    for p, data in [(source / "SHA256SUMS.txt", digest), (dest, out)]:
        if verify:
            if p.read_bytes() != data:
                raise ValueError(f"Rebuild mismatch: {p}")
        else:
            p.write_bytes(data)
    print(
        f'{"CHECKED" if verify else "BUILT"} {base_path}: {len(files)} members; {sha256(out).hexdigest()}'
    )


if __name__ == "__main__":
    ap = argparse.ArgumentParser(description=__doc__)
    ap.add_argument("--check", action="store_true")
    a = ap.parse_args()
    build(
        "grasper", "companion-v2", "grasper-frames-contact-companion.zip", [], a.check
    )
    build(
        "clip_applier",
        "companion",
        "clip-applier-companion.zip",
        ["clip_applier_frames.json", "visual/measure_visual.py", "visual/README.md"],
        a.check,
    )
