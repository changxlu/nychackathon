#!/usr/bin/env python3
"""Deterministic companion ZIP. Visual remains separate. No network, Git or LFS calls."""

import hashlib, zipfile
from pathlib import Path

D = Path(__file__).resolve().parents[1]
C = D / "companion"
h = lambda data: hashlib.sha256(data).hexdigest()
required = {
    "START_HERE_B-William.md",
    "proxy_reference.glb",
    "proxy_spec.json",
    "hook_contact_reference.json",
    "hook_frames.json",
    "frames.json",
    "physics_profile.json",
    "verification/case_fixtures.json",
    "verification/geometry.json",
    "verification/inspection.png",
    "verification/khronos_hook.json",
    "verification/khronos_proxy_reference.json",
}
files = {
    p.relative_to(C).as_posix()
    for p in C.rglob("*")
    if p.is_file() and p.name != "SHA256SUMS.txt"
}
assert files == required, files ^ required
(C / "SHA256SUMS.txt").write_text(
    "".join(f"{h((C/n).read_bytes())}  {n}\n" for n in sorted(files))
)
files.add("SHA256SUMS.txt")
zout = D / "hook-companion.zip"
with zipfile.ZipFile(zout, "w") as z:
    for n in sorted(files):
        info = zipfile.ZipInfo(n, date_time=(1980, 1, 1, 0, 0, 0))
        info.compress_type = zipfile.ZIP_DEFLATED
        info.external_attr = 0o100644 << 16
        z.writestr(info, (C / n).read_bytes(), compresslevel=9)
with zipfile.ZipFile(zout) as z:
    assert z.testzip() is None and set(z.namelist()) == files
    assert all(z.read(n) == (C / n).read_bytes() for n in files)
print(zout.name, h(zout.read_bytes()), len(files), "members")
