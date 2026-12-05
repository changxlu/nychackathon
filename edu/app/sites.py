"""Room scans for a site's own operating room ("Your OR" page).

A phone scan is uploaded, cleaned of free-text metadata in memory, and handed
to A's `pipeline/build_site.py`, which writes `sites/<site_id>/environment.glb`
and `manifest.json` in the format of contracts/environment.md. `sites/` is
git-ignored: a private scan is never committed. The uploaded file's own name
is never stored, and the temporary copy given to the pipeline is deleted.

This module only prepares and runs; the conversion itself is A's code.
"""
from __future__ import annotations

import json
import re
import shutil
import struct
import subprocess
import sys
import tempfile
from pathlib import Path

SITE_ID = re.compile(r"site_[a-z0-9_]{1,40}")
KINDS = (".glb", ".obj", ".ply")
MAX_BYTES = 200 * 1024 * 1024
UP_AXES = ("y", "z")


class SiteError(ValueError):
    """What is wrong with an upload, in words for the page."""


def _manifest(folder: Path, private: bool):
    try:
        data = json.loads((folder / "manifest.json").read_text(encoding="utf-8"))
    except (OSError, ValueError):
        return None
    if not isinstance(data, dict) or not (folder / str(data.get("mesh", ""))).is_file():
        return None
    return {"site_id": data.get("site_id") or folder.name, "private": private,
            **{key: data.get(key) for key in ("source", "license", "credit", "kind", "scale_verified", "size_m", "triangles")}}


def list_sites(repo: Path) -> list:
    """Shared rooms in assets/environments and private ones in sites/."""
    found = []
    for root, private in ((repo / "assets" / "environments", False), (repo / "sites", True)):
        if root.is_dir():
            found += [m for m in (_manifest(f, private) for f in sorted(root.iterdir()) if f.is_dir()) if m]
    return found


def _strip_extras(node):
    if isinstance(node, dict):
        node.pop("extras", None)
        for value in node.values():
            _strip_extras(value)
    elif isinstance(node, list):
        for value in node:
            _strip_extras(value)


def clean_scan(filename: str, data: bytes):
    """Return (suffix, bytes) with free-text metadata removed, before anything
    touches the disk: glTF `extras`, copyright and generator; OBJ and PLY
    comments. Geometry is untouched."""
    suffix = Path(str(filename)).suffix.lower()
    if suffix not in KINDS:
        raise SiteError("Upload a .glb, .obj or .ply mesh exported from the scanning app.")
    if not data:
        raise SiteError("The file is empty.")
    if suffix == ".glb":
        if len(data) < 20 or data[:4] != b"glTF" or data[16:20] != b"JSON":
            raise SiteError("That file is not a binary glTF (.glb).")
        size = struct.unpack_from("<I", data, 12)[0]
        try:
            doc = json.loads(data[20:20 + size])
        except ValueError:
            raise SiteError("That .glb file cannot be read.") from None
        _strip_extras(doc)
        if isinstance(doc.get("asset"), dict):
            doc["asset"] = {"version": doc["asset"].get("version", "2.0")}
        text = json.dumps(doc, separators=(",", ":")).encode("utf-8")
        text += b" " * (-len(text) % 4)
        rest = data[20 + size:]
        return suffix, (b"glTF" + struct.pack("<II", 2, 12 + 8 + len(text) + len(rest)) +
                        struct.pack("<I", len(text)) + b"JSON" + text + rest)
    if suffix == ".obj":
        return suffix, b"\n".join(line for line in data.split(b"\n") if not line.lstrip().startswith(b"#"))
    end = data.find(b"end_header")
    if not data.startswith(b"ply") or end < 0:
        raise SiteError("That file is not a PLY mesh.")
    header = b"\n".join(line for line in data[:end].split(b"\n")
                        if not line.strip().startswith((b"comment", b"obj_info")))
    return suffix, header + data[end:]


def build(repo: Path, site_id: str, filename: str, data: bytes, source: str, up: str = "y",
          runner=subprocess.run, have=shutil.which) -> dict:
    """Clean the scan and run A's pipeline. Returns the new site's manifest."""
    if not isinstance(site_id, str) or not SITE_ID.fullmatch(site_id):
        raise SiteError("The room ID must look like site_my_or3: 'site_', then lowercase letters, digits or underscores.")
    source = " ".join(str(source or "").split())[:200]
    if len(source) < 3:
        raise SiteError("Say who scanned which room, and with what app.")
    if up not in UP_AXES:
        raise SiteError("The up axis must be y or z.")
    if len(data) > MAX_BYTES:
        raise SiteError("The scan is larger than 200 MB. Export a smaller mesh from the scanning app.")
    suffix, cleaned = clean_scan(filename, data)
    if not have("npx"):
        raise SiteError("The room converter needs Node (npx) on this computer. Install Node, then upload again.")
    target = repo / "sites" / site_id
    with tempfile.TemporaryDirectory() as tmp:
        scan = Path(tmp) / f"scan{suffix}"
        scan.write_bytes(cleaned)
        try:
            done = runner([sys.executable, str(repo / "pipeline" / "build_site.py"), str(scan), str(target),
                           "--site-id", site_id, "--source", source, "--up", up],
                          capture_output=True, text=True, timeout=600)
        except subprocess.TimeoutExpired:
            raise SiteError("Converting the scan took more than ten minutes and was stopped.") from None
    if done.returncode != 0:
        last = [line for line in (done.stderr or "").strip().splitlines() if line.strip()][-1:] or ["no message"]
        hint = " Run: pip install -r pipeline/requirements.txt" if "ModuleNotFoundError" in last[0] else ""
        raise SiteError(f"The scan could not be converted ({last[0].strip()[:200]}).{hint}")
    manifest = _manifest(target, True)
    if manifest is None:
        raise SiteError("The converter finished but wrote no room. Check pipeline/build_site.py on this computer.")
    return manifest
