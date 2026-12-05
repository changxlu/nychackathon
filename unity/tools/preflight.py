#!/usr/bin/env python3
"""Demo preflight for owner B: one command, a PASS / WARN / FAIL table, non-zero exit on any FAIL.

Usage (from the repo root):
    python3 unity/tools/preflight.py
    python3 unity/tools/preflight.py --only port samples
    python3 unity/tools/preflight.py --skip git --json
    python3 unity/tools/preflight.py --repo PATH --port 8765 --min-free-gb 5

Checks: unity_editor, build_modules, python, websockets, lfs_glb, manifests, port, sessions_dir,
disk, samples, git. Every FAIL and WARN prints one fix command, meant to be run from the repo root.

Exit 0 = no FAIL (WARN never changes the exit code), 1 = at least one FAIL, 2 = usage error
(unknown check name, repo not found).

The script changes nothing: no file writes, no mkdir, no git fetch or pull, no socket bind, no
network. The port check reads `lsof`; only when lsof is missing it tries a TCP connect to
127.0.0.1. Standard library only. Env UNITY_APP overrides the editor location (the Unity.app
folder on macOS, the Editor folder holding Unity.exe on Windows), as in cs-tests/playtest.sh.
"""
import argparse
import importlib
import json
import os
import re
import shutil
import socket
import struct
import subprocess
import sys
from collections import OrderedDict
from dataclasses import asdict, dataclass, field
from pathlib import Path
from typing import Callable, Iterable, List, Optional, Set, Tuple

TOOLS_DIR = Path(__file__).resolve().parent
STATUSES = ("PASS", "WARN", "FAIL")
CHECK_NAMES = ["unity_editor", "build_modules", "python", "websockets", "lfs_glb", "manifests",
               "port", "sessions_dir", "disk", "samples", "git"]

# Contract 1 (AGENTS.md section 3).
MANIFEST_KEYS = {"schema_version", "case_id", "source", "modality", "structures"}
STRUCTURE_KEYS = {"id", "mesh", "critical", "tissue", "origin"}
TISSUES = {"soft", "duct", "vessel", "bone", "rigid"}
ORIGINS = {"auto", "hand_modeled"}
CASE_DIR_RE = re.compile(r"^case_[0-9]{3,}$")
ID_RE = re.compile(r"^[a-z][a-z0-9_]*$")

LFS_PREFIX = b"version https://git-lfs.github.com/spec/v1"
WANT_PYTHON = ((3, 12), (3, 13))
WANT_WEBSOCKETS = "16.0"
UNMERGED = {"DD", "AU", "UD", "UA", "DU", "AA", "UU"}

# Fix commands use the Unity CLI (`unity`, installed with the Hub). Syntax confirmed with
# `unity install --help` and `unity install-modules --help` on this machine. The Hub CLI
# (`Unity Hub -- --headless ...`) is deprecated from Hub 3.18 and removed in Hub 4
# (https://docs.unity.com/en-us/hub/cli-overview), so it is not used here.
REQS_FIX = "python3 -m pip install -r unity/tools/requirements.txt"
LFS_FIX = "git lfs pull"
ASK_A = "ask owner A: fix assets/{case}/manifest.json ({what})"


@dataclass(frozen=True)
class Result:
    check: str      # one of CHECK_NAMES
    status: str     # PASS | WARN | FAIL
    detail: str     # one line
    fix: str = ""   # one shell command (or "ask owner A: ..."); set for FAIL and WARN


def run_cmd(argv: List[str], timeout: float = 15.0) -> Tuple[int, str, str]:
    """Run a command; return (returncode, stdout, stderr). Never raises; 127 if the program is missing."""
    argv = list(argv)
    if not argv:
        return 127, "", "empty command"
    exe = shutil.which(argv[0])
    if exe is None:
        for d in ("/usr/sbin", "/usr/bin", "/sbin", "/opt/homebrew/bin", "/usr/local/bin"):
            cand = Path(d) / argv[0]
            if cand.is_file() and os.access(cand, os.X_OK):
                exe = str(cand)
                break
    if exe is None:
        return 127, "", f"{argv[0]}: not found"
    try:
        p = subprocess.run([exe] + argv[1:], capture_output=True, text=True, timeout=timeout,
                           stdin=subprocess.DEVNULL)
        return p.returncode, p.stdout, p.stderr
    except subprocess.TimeoutExpired:
        return 124, "", f"{argv[0]}: timed out after {timeout:g} s"
    except OSError as e:
        return 127, "", f"{argv[0]}: {e}"


@dataclass
class Context:
    repo: Path
    port: int = 8765
    min_free_gb: float = 5.0
    unity_app: Optional[Path] = None          # else env UNITY_APP, else unity_app_path()
    run: Callable[[List[str]], Tuple[int, str, str]] = field(default_factory=lambda: run_cmd)
    platform: str = sys.platform


# ---------------------------------------------------------------- helpers

def read_project_version(repo: Path) -> Tuple[str, Optional[str]]:
    """("6000.3.30f1", "2fdaaa454674") from unity/ProjectSettings/ProjectVersion.txt."""
    text = (Path(repo) / "unity" / "ProjectSettings" / "ProjectVersion.txt").read_text(encoding="utf-8")
    version, rev = None, None
    for line in text.splitlines():
        if line.startswith("m_EditorVersion:"):
            version = line.split(":", 1)[1].strip()
        elif line.startswith("m_EditorVersionWithRevision:"):
            m = re.search(r"\(([0-9a-f]+)\)", line)
            rev = m.group(1) if m else None
    if not version:
        raise ValueError("no m_EditorVersion line in ProjectVersion.txt")
    return version, rev


def unity_app_path(version: str, override: Optional[Path] = None, platform: str = sys.platform) -> Path:
    """Unity.app on macOS, the Editor folder (holding Unity.exe) on Windows and Linux."""
    if override is not None:
        return Path(override)
    if platform == "darwin":
        return Path("/Applications/Unity/Hub/Editor") / version / "Unity.app"
    if platform.startswith("win"):
        return Path("C:/Program Files/Unity/Hub/Editor") / version / "Editor"
    return Path.home() / "Unity" / "Hub" / "Editor" / version / "Editor"


def _editor_binary(app: Path, platform: str) -> Path:
    if platform == "darwin":
        return app / "Contents" / "MacOS" / "Unity"
    if platform.startswith("win"):
        return app / "Unity.exe"
    return app / "Unity"


def _resolve_app(ctx: Context, version: str) -> Path:
    if ctx.unity_app is not None:
        return Path(ctx.unity_app)
    env = os.environ.get("UNITY_APP")
    return unity_app_path(version, Path(env) if env else None, ctx.platform)


def _playback_roots(app: Path) -> List[Path]:
    # macOS: bundled engines sit in Unity.app/Contents/PlaybackEngines, Hub-added modules in
    # <version>/PlaybackEngines next to Unity.app (modules.json {UNITY_PATH}/PlaybackEngines).
    # Windows/Linux: <Editor>/Data/PlaybackEngines.
    return [app / "Contents" / "PlaybackEngines", app.parent / "PlaybackEngines",
            app / "Data" / "PlaybackEngines", app / "PlaybackEngines"]


def _has_engine(app: Path, folder: str) -> bool:
    return any((root / folder).is_dir() for root in _playback_roots(app))


def _host_target(platform: str) -> Tuple[str, str]:
    if platform == "darwin":
        return "mac", "MacStandaloneSupport"
    if platform.startswith("win"):
        return "win64", "WindowsStandaloneSupport"
    return "linux", "LinuxStandaloneSupport"


def _install_cmd(version: str, rev: Optional[str]) -> str:
    return f"unity install {version}" + (f" --changeset {rev}" if rev else "")


def classify_glb(path: Path) -> Tuple[str, str]:
    """("ok"|"lfs_pointer"|"bad", detail) from the first bytes of the file."""
    path = Path(path)
    size = path.stat().st_size
    with open(path, "rb") as f:
        head = f.read(64)
    if head.startswith(LFS_PREFIX):
        return "lfs_pointer", f"Git LFS pointer ({size} bytes), not mesh data"
    if size < 12:
        return "bad", f"too small for a GLB ({size} bytes)"
    magic, ver, length = head[:4], *struct.unpack("<II", head[4:12])
    if magic != b"glTF":
        return "bad", f"no glTF magic (first bytes {head[:4]!r})"
    if ver != 2:
        return "bad", f"glTF container version {ver}, expected 2"
    if length != size:
        return "bad", f"header length {length} != file size {size} (truncated?)"
    return "ok", f"GLB v2, {size} bytes"


def load_known_ids(repo: Path) -> Set[str]:
    """Structure IDs from contracts/ids.json ({"structures": [...]} or a plain list)."""
    data = json.loads((Path(repo) / "contracts" / "ids.json").read_text(encoding="utf-8"))
    ids = data.get("structures") if isinstance(data, dict) else data
    if not isinstance(ids, list) or not all(isinstance(i, str) for i in ids):
        raise ValueError("contracts/ids.json: expected a list of strings under 'structures'")
    return set(ids)


def _is_int(v) -> bool:
    return isinstance(v, int) and not isinstance(v, bool)


def validate_manifest(manifest: dict, case_dir: Path, known_ids: Set[str]) -> Tuple[List[str], List[str]]:
    """Check one manifest against Contract 1. Returns (errors, warnings)."""
    errors: List[str] = []
    warnings: List[str] = []
    case_dir = Path(case_dir)
    if not isinstance(manifest, dict):
        return ["manifest is not a JSON object"], warnings
    for k in sorted(MANIFEST_KEYS - manifest.keys()):
        errors.append(f"missing key '{k}'")
    for k in sorted(manifest.keys() - MANIFEST_KEYS):
        warnings.append(f"unknown key '{k}' (Contract 1 does not list it)")
    if "schema_version" in manifest and not (_is_int(manifest["schema_version"]) and manifest["schema_version"] == 1):
        errors.append(f"schema_version {manifest['schema_version']!r}, expected 1")
    if "case_id" in manifest and manifest["case_id"] != case_dir.name:
        errors.append(f"case_id {manifest['case_id']!r} != folder name '{case_dir.name}'")
    if "source" in manifest and not (isinstance(manifest["source"], str) and manifest["source"].strip()):
        errors.append("source must be a non-empty string")
    if "modality" in manifest:
        mod = manifest["modality"]
        if not (isinstance(mod, str) and mod.strip()):
            errors.append("modality must be a non-empty string")
        elif mod != "CT":
            warnings.append(f"modality {mod!r}: curated cases use CT (AGENTS.md 4.6)")
    structures = manifest.get("structures")
    if "structures" in manifest and not (isinstance(structures, list) and structures):
        errors.append("structures must be a non-empty list")
        structures = []
    seen: Set[str] = set()
    for i, s in enumerate(structures or []):
        where = f"structures[{i}]"
        if not isinstance(s, dict):
            errors.append(f"{where} is not an object")
            continue
        sid = s.get("id")
        if isinstance(sid, str):
            where = f"structure '{sid}'"
        for k in sorted(STRUCTURE_KEYS - s.keys()):
            errors.append(f"{where}: missing key '{k}'")
        for k in sorted(s.keys() - STRUCTURE_KEYS):
            warnings.append(f"{where}: unknown key '{k}'")
        if "id" in s:
            if not isinstance(sid, str) or not ID_RE.match(sid):
                errors.append(f"{where}: id {sid!r} is not lowercase letters, digits and underscores")
            else:
                if sid not in known_ids:
                    errors.append(f"{where}: id not in contracts/ids.json")
                if sid in seen:
                    errors.append(f"{where}: duplicate id")
                seen.add(sid)
        if "mesh" in s:
            mesh = s["mesh"]
            if not (isinstance(mesh, str) and mesh.strip()):
                errors.append(f"{where}: mesh must be a non-empty string")
            elif Path(mesh).is_absolute() or re.match(r"^[A-Za-z]:[\\/]", mesh):
                errors.append(f"{where}: mesh {mesh!r} must be relative to the manifest")
            elif not (case_dir / mesh).is_file():
                errors.append(f"{where}: mesh file {mesh!r} not found next to the manifest")
        if "critical" in s and not isinstance(s["critical"], bool):
            errors.append(f"{where}: critical must be true or false")
        if "tissue" in s and s["tissue"] not in TISSUES:
            errors.append(f"{where}: tissue {s['tissue']!r} not in {sorted(TISSUES)}")
        if "origin" in s and s["origin"] not in ORIGINS:
            errors.append(f"{where}: origin {s['origin']!r} not in {sorted(ORIGINS)}")
    return errors, warnings


def parse_lsof(output: str) -> List[Tuple[int, str]]:
    """Parse `lsof -nP -iTCP:<port> -sTCP:LISTEN -Fpc` output into [(pid, command)], one per pid."""
    out: List[Tuple[int, str]] = []
    pid: Optional[int] = None
    seen: Set[int] = set()
    for line in output.splitlines():
        if not line:
            continue
        tag, val = line[0], line[1:]
        if tag == "p":
            try:
                pid = int(val)
            except ValueError:
                pid = None
        elif tag == "c" and pid is not None and pid not in seen:
            out.append((pid, val))
            seen.add(pid)
    return out


def classify_port(holders: List[Tuple[int, str]], port: int) -> Result:
    if not holders:
        return Result("port", "PASS", f"{port} free")
    names = ", ".join(f"{c} pid {p}" for p, c in holders)
    others = [(p, c) for p, c in holders if not c.startswith("Unity")]
    if not others:
        return Result("port", "PASS", f"{port} held by Unity ({names})")
    bad = [(p, c) for p, c in others if not c.lower().startswith("python")]
    if bad:
        p, c = bad[0]
        return Result("port", "FAIL", f"{port} held by {names}; Unity cannot serve the socket", f"kill {p}")
    p, c = others[0]
    return Result("port", "WARN", f"{port} held by {names} (likely replay_server.py)",
                  f"kill {p}  # only if this is not the replay you meant to run")


def _one_line(s: str) -> str:
    return " ".join(str(s).split())


def _rel(ctx: Context, p: Path) -> str:
    try:
        return str(Path(p).relative_to(ctx.repo))
    except ValueError:
        return str(p)


# ---------------------------------------------------------------- checks

def check_unity_editor(ctx: Context) -> List[Result]:
    try:
        version, rev = read_project_version(ctx.repo)
    except (OSError, ValueError) as e:
        return [Result("unity_editor", "FAIL", f"cannot read unity/ProjectSettings/ProjectVersion.txt: {e}",
                       "git status unity/ProjectSettings/ProjectVersion.txt")]
    app = _resolve_app(ctx, version)
    binary = _editor_binary(app, ctx.platform)
    if binary.is_file():
        return [Result("unity_editor", "PASS", f"{version} at {app}")]
    return [Result("unity_editor", "FAIL", f"{version} not found at {binary} (set UNITY_APP if it lives elsewhere)",
                   _install_cmd(version, rev))]


def check_build_modules(ctx: Context) -> List[Result]:
    try:
        version, rev = read_project_version(ctx.repo)
    except (OSError, ValueError) as e:
        return [Result("build_modules", "FAIL", f"cannot read ProjectVersion.txt: {e}",
                       "git status unity/ProjectSettings/ProjectVersion.txt")]
    app = _resolve_app(ctx, version)
    host, host_folder = _host_target(ctx.platform)
    if not _editor_binary(app, ctx.platform).is_file():
        return [Result("build_modules", "FAIL", f"editor {version} not installed, no build targets",
                       _install_cmd(version, rev))]
    avail = {"mac": _has_engine(app, "MacStandaloneSupport"),
             "win64": _has_engine(app, "WindowsStandaloneSupport")}
    if host == "linux":
        avail["linux"] = _has_engine(app, "LinuxStandaloneSupport")
    listing = " ".join(f"{k}={'available' if v else 'not_installed'}" for k, v in avail.items())
    if not _has_engine(app, host_folder):
        mod = {"mac": "mac-mono", "win64": "windows-mono", "linux": "linux-mono"}[host]
        return [Result("build_modules", "FAIL", f"host standalone module missing ({listing})",
                       f"unity install-modules --editor-version {version} --module {mod}")]
    if not avail["win64"]:
        return [Result("build_modules", "WARN", f"{listing}; no Windows 64-bit player build",
                       f"unity install-modules --editor-version {version} --module windows-mono")]
    return [Result("build_modules", "PASS", listing)]


def check_python(ctx: Context) -> List[Result]:
    v = sys.version_info
    ver = f"{v.major}.{v.minor}.{v.micro}"
    if (v.major, v.minor) in WANT_PYTHON:
        return [Result("python", "PASS", f"{ver} at {sys.executable}")]
    return [Result("python", "WARN", f"{ver}; unity/tools expects 3.12 or 3.13",
                   "brew install python@3.13")]


def check_websockets(ctx: Context) -> List[Result]:
    try:
        mod = importlib.import_module("websockets")
    except Exception as e:  # ImportError or a broken install
        return [Result("websockets", "FAIL", f"cannot import websockets: {_one_line(e)}", REQS_FIX)]
    ver = getattr(mod, "__version__", None)
    if ver is None:
        try:
            from importlib.metadata import version as _dist_version
            ver = _dist_version("websockets")
        except Exception:
            ver = "unknown"
    if ver != WANT_WEBSOCKETS:
        return [Result("websockets", "WARN", f"websockets {ver}; requirements pin {WANT_WEBSOCKETS}", REQS_FIX)]
    return [Result("websockets", "PASS", f"websockets {ver}")]


def check_lfs_glb(ctx: Context) -> List[Result]:
    assets = Path(ctx.repo) / "assets"
    if not assets.is_dir():
        return [Result("lfs_glb", "FAIL", "assets/ folder not found (wrong --repo?)", "git status assets")]
    glbs = sorted(p for p in assets.rglob("*") if p.is_file() and p.suffix.lower() == ".glb")
    if not glbs:
        return [Result("lfs_glb", "WARN", "no GLB files under assets/", LFS_FIX)]
    results: List[Result] = []
    pointers = 0
    for p in glbs:
        kind, detail = classify_glb(p)
        if kind == "ok":
            continue
        pointers += kind == "lfs_pointer"
        results.append(Result("lfs_glb", "FAIL", f"{_rel(ctx, p)}: {detail}", LFS_FIX))
    if pointers:
        rc, _, _ = ctx.run(["git", "lfs", "version"])
        if rc != 0:
            fix = "brew install git-lfs && git lfs install && git lfs pull"
            results = [Result(r.check, r.status, r.detail, fix) for r in results]
    if not results:
        results.append(Result("lfs_glb", "PASS", f"{len(glbs)} GLB files are real data"))
    return results


def check_manifests(ctx: Context) -> List[Result]:
    assets = Path(ctx.repo) / "assets"
    cases = sorted(d for d in assets.iterdir() if d.is_dir() and CASE_DIR_RE.match(d.name)) if assets.is_dir() else []
    if not cases:
        return [Result("manifests", "FAIL", "no assets/case_NNN folders found", "git status assets")]
    try:
        known = load_known_ids(ctx.repo)
    except (OSError, ValueError) as e:
        return [Result("manifests", "FAIL", f"cannot read contracts/ids.json: {_one_line(e)}",
                       "git status contracts/ids.json")]
    results: List[Result] = []
    for case in cases:
        mpath = case / "manifest.json"
        if not mpath.is_file():
            results.append(Result("manifests", "FAIL", f"{case.name}: manifest.json missing",
                                  ASK_A.format(case=case.name, what="file missing")))
            continue
        try:
            data = json.loads(mpath.read_text(encoding="utf-8"),
                              object_pairs_hook=_no_dup_keys)
        except (OSError, ValueError) as e:
            results.append(Result("manifests", "FAIL", f"{case.name}: not valid JSON: {_one_line(e)}",
                                  ASK_A.format(case=case.name, what="invalid JSON")))
            continue
        errors, warnings = validate_manifest(data, case, known)
        if errors:
            more = f" (+{len(errors) - 1} more)" if len(errors) > 1 else ""
            results.append(Result("manifests", "FAIL", f"{case.name}: {errors[0]}{more}",
                                  ASK_A.format(case=case.name, what="; ".join(errors))))
        elif warnings:
            results.append(Result("manifests", "WARN", f"{case.name}: {'; '.join(warnings)}",
                                  ASK_A.format(case=case.name, what="; ".join(warnings))))
        else:
            n = len(data["structures"])
            results.append(Result("manifests", "PASS", f"{case.name}: {n} structures, {data['modality']}"))
    return results


def _no_dup_keys(pairs):
    d = {}
    for k, v in pairs:
        if k in d:
            raise ValueError(f"duplicate key {k!r}")
        d[k] = v
    return d


def check_port(ctx: Context) -> List[Result]:
    lsof = ["lsof", "-nP", f"-iTCP:{ctx.port}", "-sTCP:LISTEN", "-Fpc"]
    rc, out, _ = ctx.run(lsof)
    if rc != 127:
        return [classify_port(parse_lsof(out), ctx.port)]
    # lsof missing: probe with a plain connect (no bind).
    s = socket.socket(socket.AF_INET, socket.SOCK_STREAM)
    s.settimeout(1.0)
    try:
        open_ = s.connect_ex(("127.0.0.1", ctx.port)) == 0
    finally:
        s.close()
    if open_:
        return [Result("port", "WARN", f"{ctx.port} held by unknown process (lsof not found)", " ".join(lsof))]
    return [Result("port", "PASS", f"{ctx.port} free (connect probe; lsof not found)")]


def check_sessions_dir(ctx: Context) -> List[Result]:
    d = Path(ctx.repo) / "sessions"
    if d.exists():
        if not d.is_dir():
            return [Result("sessions_dir", "FAIL", "sessions exists but is not a folder", "ls -l sessions")]
        if os.access(d, os.W_OK | os.X_OK):
            return [Result("sessions_dir", "PASS", f"{d} writable")]
        return [Result("sessions_dir", "FAIL", f"{d} not writable", "chmod u+w sessions")]
    if os.access(d.parent, os.W_OK | os.X_OK):
        return [Result("sessions_dir", "WARN", f"{d} missing (Unity creates it on the first session)",
                       "mkdir -p sessions")]
    return [Result("sessions_dir", "FAIL", f"{d} missing and {d.parent} not writable",
                   f"ls -ld {d.parent}  # Unity needs a writable repo root or -sessionsDir DIR")]


def check_disk(ctx: Context) -> List[Result]:
    free_gb = shutil.disk_usage(ctx.repo).free / 1e9
    detail = f"{free_gb:.1f} GB free (need {ctx.min_free_gb:g})"
    fix = f"df -h {ctx.repo}  # then free space: player builds and screen captures need several GB"
    if free_gb < ctx.min_free_gb:
        return [Result("disk", "FAIL", detail, fix)]
    if free_gb < 2 * ctx.min_free_gb:
        return [Result("disk", "WARN", f"{detail}; under {2 * ctx.min_free_gb:g} GB", fix)]
    return [Result("disk", "PASS", detail)]


def check_samples(ctx: Context) -> List[Result]:
    folder = Path(ctx.repo) / "unity" / "tools" / "samples"
    files = sorted(folder.glob("*.jsonl")) if folder.is_dir() else []
    if not files:
        return [Result("samples", "WARN", "no sample sessions in unity/tools/samples",
                       "python3 unity/tools/gen_peg_session.py --out unity/tools/samples/s_sample_peg.jsonl")]
    if str(TOOLS_DIR) not in sys.path:
        sys.path.insert(0, str(TOOLS_DIR))
    old_flag = sys.dont_write_bytecode
    sys.dont_write_bytecode = True  # the preflight writes nothing, not even __pycache__
    try:
        from validate_session import validate_file
    finally:
        sys.dont_write_bytecode = old_flag
    results: List[Result] = []
    for f in files:
        rel = _rel(ctx, f)
        fix = f"python3 unity/tools/validate_session.py {rel}"
        v = validate_file(str(f))
        if v.errors:
            line, msg = v.errors[0]
            more = f" (+{len(v.errors) - 1} more)" if len(v.errors) > 1 else ""
            results.append(Result("samples", "FAIL", f"{rel}: line {line}: {_one_line(msg)}{more}", fix))
        elif v.warnings:
            line, msg = v.warnings[0]
            results.append(Result("samples", "WARN", f"{rel}: {len(v.warnings)} warnings, line {line}: {_one_line(msg)}", fix))
        else:
            results.append(Result("samples", "PASS", f"{rel} valid"))
    return results


def check_git(ctx: Context) -> List[Result]:
    g = ["git", "--no-optional-locks", "-C", str(ctx.repo)]
    # Three read-only calls (git is slow on a busy machine; each call has run_cmd's timeout).
    rc, out, err = ctx.run(g + ["status", "--porcelain"])
    if rc == 127:
        return [Result("git", "WARN", "git not found", "xcode-select --install")]
    if rc == 124:
        return [Result("git", "WARN", f"git status timed out: {_one_line(err)}", "git status")]
    if rc != 0:
        return [Result("git", "WARN", f"not a git checkout or git failed: {_one_line(err)}", "git status")]
    status_out = out
    _, out, _ = ctx.run(g + ["branch", "--show-current"])
    branch = out.strip() or "(detached HEAD)"
    out = status_out
    lines = [l for l in out.splitlines() if l.strip()]
    unmerged = [l for l in lines if l[:2] in UNMERGED]
    results: List[Result] = []
    if unmerged:
        results.append(Result("git", "FAIL", f"branch {branch}: {len(unmerged)} unmerged paths",
                              "git status  # then resolve the conflicts"))
    elif lines:
        results.append(Result("git", "WARN", f"branch {branch}: {len(lines)} changed or untracked paths", "git status"))
    # Fails (non-zero) when there is no local origin/main ref; then the behind check is skipped.
    rc, out, _ = ctx.run(g + ["rev-list", "--left-right", "--count", "HEAD...origin/main"])
    parts = out.split()
    if rc == 0 and len(parts) == 2 and parts[1].isdigit() and int(parts[1]) > 0:
        results.append(Result("git", "WARN", f"branch {branch}: {parts[1]} commits behind origin/main (local ref)",
                              "git pull"))
    if not results:
        results.append(Result("git", "PASS", f"branch {branch}, clean"))
    return results


CHECKS: "OrderedDict[str, Callable[[Context], List[Result]]]" = OrderedDict([
    ("unity_editor", check_unity_editor),
    ("build_modules", check_build_modules),
    ("python", check_python),
    ("websockets", check_websockets),
    ("lfs_glb", check_lfs_glb),
    ("manifests", check_manifests),
    ("port", check_port),
    ("sessions_dir", check_sessions_dir),
    ("disk", check_disk),
    ("samples", check_samples),
    ("git", check_git),
])
assert list(CHECKS) == CHECK_NAMES


def run_checks(ctx: Context, only: Optional[Iterable[str]] = None, skip: Iterable[str] = ()) -> List[Result]:
    """Run the selected checks in CHECK_NAMES order. A crashing check becomes one FAIL row."""
    only_set = set(only) if only is not None else None
    skip_set = set(skip)
    unknown = ((only_set or set()) | skip_set) - set(CHECK_NAMES)
    if unknown:
        raise ValueError(f"unknown check name(s): {', '.join(sorted(unknown))}")
    results: List[Result] = []
    for name, fn in CHECKS.items():
        if (only_set is not None and name not in only_set) or name in skip_set:
            continue
        try:
            rows = list(fn(ctx))
        except Exception as e:
            rows = [Result(name, "FAIL", f"check crashed: {_one_line(repr(e))}",
                           f"python3 unity/tools/preflight.py --only {name}")]
        results.extend(rows)
    return results


def format_table(results: List[Result]) -> str:
    lines = [f"{'CHECK':<16} {'STATUS':<6}  DETAIL"]
    for r in results:
        lines.append(f"{r.check:<16} {r.status:<6}  {_one_line(r.detail)}")
    for r in results:
        if r.status in ("FAIL", "WARN"):
            lines.append(f"  fix [{r.check}]: {_one_line(r.fix)}")
    failed = sum(r.status == "FAIL" for r in results)
    warned = sum(r.status == "WARN" for r in results)
    lines.append("PREFLIGHT PASS" if failed == 0 else f"PREFLIGHT FAIL ({failed} failed, {warned} warnings)")
    return "\n".join(lines)


def main(argv: Optional[List[str]] = None) -> int:
    ap = argparse.ArgumentParser(prog="preflight.py", description="Owner B demo preflight (changes nothing).")
    ap.add_argument("--repo", type=Path, default=Path(__file__).resolve().parents[2])
    ap.add_argument("--port", type=int, default=8765)
    ap.add_argument("--min-free-gb", type=float, default=5.0)
    ap.add_argument("--only", nargs="+", action="extend", metavar="NAME", choices=CHECK_NAMES)
    ap.add_argument("--skip", nargs="+", action="extend", metavar="NAME", choices=CHECK_NAMES, default=[])
    ap.add_argument("--json", action="store_true", help="print a JSON list of results instead of the table")
    try:
        args = ap.parse_args(argv)
    except SystemExit as e:
        return 0 if e.code in (0, None) else 2
    repo = args.repo.expanduser().resolve()
    if not (repo / "AGENTS.md").is_file():
        print(f"preflight: {repo} is not the repo root (no AGENTS.md); pass --repo PATH", file=sys.stderr)
        return 2
    ctx = Context(repo=repo, port=args.port, min_free_gb=args.min_free_gb)
    results = run_checks(ctx, only=args.only, skip=args.skip)
    if args.json:
        print(json.dumps([asdict(r) for r in results], indent=2))
    else:
        print(format_table(results))
    return 1 if any(r.status == "FAIL" for r in results) else 0


if __name__ == "__main__":
    sys.exit(main())
