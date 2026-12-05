#!/usr/bin/env python3
"""Type-check unity/Assets/Scripts against the installed Unity editor's assemblies. Run via ../typecheck.sh.

What it does:
  1. Finds the editor at $UNITY_APP: engine modules (Unity 6000.3: Contents/Resources/Scripting/Managed/UnityEngine/*.dll;
     older editors: Contents/Managed/UnityEngine) and built-in packages (Contents/Resources/PackageManager/BuiltInPackages).
  2. Picks the engine modules Unity would reference for THIS project: a module that is a built-in package
     (com.unity.modules.<x>) is referenced only if Packages/manifest.json enables it, directly or through a
     dependency. Modules that are not packages (Core, InputLegacy, ...) are always referenced.
  3. Builds UnityEngine.UI.dll from the editor's com.unity.ugui sources (uGUI ships as source).
  4. Compiles every .cs under Assets/Scripts as one assembly, C# 9, netstandard2.1, with Unity's defines.
  5. Prints compiler errors as  <path relative to unity/>:<line>:<col>: error CSxxxx: <message>

Exit code: 0 no errors, 1 compiler errors in our scripts, 2 the harness could not run.
"""
import argparse
import json
import os
import plistlib
import re
import shutil
import subprocess
import sys
from pathlib import Path
from xml.sax.saxutils import escape

HERE = Path(__file__).resolve().parent           # unity/cs-tests/UnityTypecheck
UNITY_PROJECT = HERE.parent.parent               # unity/
DEFAULT_UNITY_APP = "/Applications/Unity/Hub/Editor/6000.3.30f1/Unity.app"
PROPS = HERE / "obj" / "UnityRefs.props"
UI_CSPROJ = HERE / "UnityEngine.UI" / "UnityEngine.UI.csproj"
MAIN_CSPROJ = HERE / "UnityTypecheck.csproj"

# Every release stream that has a UNITY_x_y_OR_NEWER define. Unity defines all of them up to its own version.
STREAMS = [(5, 3), (5, 4), (5, 5), (5, 6),
           (2017, 1), (2017, 2), (2017, 3), (2017, 4), (2018, 1), (2018, 2), (2018, 3), (2018, 4),
           (2019, 1), (2019, 2), (2019, 3), (2019, 4), (2020, 1), (2020, 2), (2020, 3),
           (2021, 1), (2021, 2), (2021, 3), (2022, 1), (2022, 2), (2022, 3), (2023, 1), (2023, 2), (2023, 3),
           (6000, 0), (6000, 1), (6000, 2), (6000, 3), (6000, 4), (6000, 5)]

DIAG = re.compile(r"^\s*(?P<file>.+?)\((?P<line>\d+),(?P<col>\d+)\): (?P<kind>error|warning) (?P<code>[A-Za-z]+\d+): "
                  r"(?P<msg>.*?)(?: \[[^\]]*\])?\s*$")
DIAG_NOPOS = re.compile(r"^\s*(?P<origin>[^:(]*?)\s*: (?P<kind>error|warning) (?P<code>[A-Za-z]+\d+): "
                        r"(?P<msg>.*?)(?: \[[^\]]*\])?\s*$")


class HarnessError(Exception):
    pass


def say(text=""):
    print(text, flush=True)


def read_json(path):
    with open(path, "r", encoding="utf-8-sig") as f:
        return json.load(f)


def first_existing(base, candidates, marker=None):
    for rel in candidates:
        p = base / rel
        if p.is_dir() and (marker is None or (p / marker).exists()):
            return p
    return None


def find_dir_by_walk(base, wanted_dir_name, marker=None, max_depth=7):
    base = str(base)
    for root, dirs, files in os.walk(base):
        depth = root[len(base):].count(os.sep)
        if depth >= max_depth:
            dirs[:] = []
            continue
        if os.path.basename(root) == wanted_dir_name and (marker is None or marker in files):
            return Path(root)
    return None


def find_managed_dir(app):
    marker = "UnityEngine.CoreModule.dll"
    # Unity 6000.3 on macOS: Contents/Resources/Scripting/Managed/UnityEngine. Older editors: Contents/Managed/UnityEngine.
    found = first_existing(app, ["Contents/Resources/Scripting/Managed/UnityEngine", "Contents/Managed/UnityEngine",
                                 "Data/Resources/Scripting/Managed/UnityEngine", "Data/Managed/UnityEngine",
                                 "Editor/Data/Resources/Scripting/Managed/UnityEngine", "Editor/Data/Managed/UnityEngine",
                                 "Managed/UnityEngine"], marker)
    return found or find_dir_by_walk(app, "UnityEngine", marker)


def find_builtin_packages(app):
    found = first_existing(app, ["Contents/Resources/PackageManager/BuiltInPackages",
                                 "Data/Resources/PackageManager/BuiltInPackages",
                                 "Editor/Data/Resources/PackageManager/BuiltInPackages",
                                 "Resources/PackageManager/BuiltInPackages"])
    return found or find_dir_by_walk(app, "BuiltInPackages")


def editor_version(app):
    """Version string of the editor itself, e.g. 6000.3.30f1, or None."""
    plist = app / "Contents" / "Info.plist"
    if plist.is_file():
        try:
            with open(plist, "rb") as f:
                info = plistlib.load(f)
            for key in ("CFBundleVersion", "CFBundleShortVersionString"):
                value = str(info.get(key, ""))
                if re.match(r"^\d+\.\d+\.\d+", value):
                    return value.replace("Unity version ", "")
        except Exception:
            pass
    return None


def project_version():
    path = UNITY_PROJECT / "ProjectSettings" / "ProjectVersion.txt"
    if path.is_file():
        m = re.search(r"m_EditorVersion:\s*(\S+)", path.read_text(encoding="utf-8", errors="replace"))
        if m:
            return m.group(1)
    return None


def parse_major_minor(version):
    m = re.match(r"^(\d+)\.(\d+)", version or "")
    return (int(m.group(1)), int(m.group(2))) if m else None


def resolve_packages(builtin_dir):
    """Packages enabled for the project: manifest.json dependencies plus the dependencies of built-in packages."""
    manifest = UNITY_PROJECT / "Packages" / "manifest.json"
    if not manifest.is_file():
        raise HarnessError("no Packages/manifest.json in %s" % UNITY_PROJECT)
    enabled = {}
    todo = list((read_json(manifest).get("dependencies") or {}).items())
    while todo:
        name, version = todo.pop()
        if name in enabled:
            continue
        enabled[name] = str(version)
        package_json = builtin_dir / name / "package.json"
        if package_json.is_file():
            try:
                todo.extend((read_json(package_json).get("dependencies") or {}).items())
            except Exception:
                pass
    return enabled


def select_engine_refs(managed_dir, builtin_dir, packages, all_modules, editor):
    refs, disabled = [], []
    for dll in sorted(managed_dir.glob("*.dll")):
        name = dll.name
        if name.startswith("UnityEditor"):
            if editor:
                refs.append(dll)
            continue
        if not name.startswith("UnityEngine"):
            continue
        m = re.match(r"^UnityEngine\.(.+)Module\.dll$", name)
        if m and not all_modules:
            package = "com.unity.modules." + m.group(1).lower()
            if (builtin_dir / package).is_dir() and package not in packages:
                disabled.append(name)
                continue
        refs.append(dll)
    if editor and not (managed_dir / "UnityEditor.dll").is_file():
        # Old layouts only ship the monolithic Managed/UnityEditor.dll. Where the modular set exists it
        # already holds a UnityEditor.dll facade; adding the monolith too makes every editor type ambiguous (CS0433).
        legacy = managed_dir.parent / "UnityEditor.dll"
        if legacy.is_file():
            refs.append(legacy)
    return refs, disabled


def version_tuple(text):
    return tuple(int(x) for x in re.findall(r"\d+", text)[:3])


def expression_holds(expression, version):
    """asmdef versionDefines expression: empty, a minimum version, or a range like [1.0,2.0)."""
    expression = (expression or "").strip()
    if not expression:
        return True
    try:
        have = version_tuple(version)
        m = re.match(r"^([\[\(])\s*([^,\]\)]*)\s*(?:,\s*([^\]\)]*))?\s*([\]\)])$", expression)
        if not m:
            return have >= version_tuple(expression)
        low, high = m.group(2).strip(), (m.group(3) or "").strip()
        if "," not in expression:
            return have == version_tuple(low)
        if low:
            lo = version_tuple(low)
            if have < lo or (have == lo and m.group(1) == "("):
                return False
        if high:
            hi = version_tuple(high)
            if have > hi or (have == hi and m.group(4) == ")"):
                return False
        return True
    except Exception:
        return True


def find_ugui(builtin_dir, packages):
    """Returns (source_dir, defines, allow_unsafe) for the UnityEngine.UI assembly definition, or None."""
    package_dir = builtin_dir / "com.unity.ugui"
    if not package_dir.is_dir():
        return None
    candidates = [p for p in sorted(package_dir.rglob("UnityEngine.UI.asmdef"))
                  if not ({"Editor", "Tests"} & set(p.relative_to(package_dir).parts))]
    if not candidates:
        return None
    asmdef_path = candidates[0]
    asmdef = read_json(asmdef_path)
    defines = []
    for entry in asmdef.get("versionDefines") or []:
        name, define = entry.get("name"), entry.get("define")
        if name in packages and define and expression_holds(entry.get("expression"), packages[name]):
            defines.append(define)
    return asmdef_path.parent, defines, bool(asmdef.get("allowUnsafeCode"))


def unity_defines(version, editor, extra):
    major_minor = parse_major_minor(version)
    if major_minor is None:
        raise HarnessError("cannot parse a Unity version from %r" % version)
    major, minor = major_minor
    defines = ["UNITY_%d_%d_OR_NEWER" % s for s in STREAMS if s <= (major, minor)]
    defines += ["UNITY_%d" % major, "UNITY_%d_%d" % (major, minor)]
    patch = re.match(r"^\d+\.\d+\.(\d+)", version)
    if patch:
        defines.append("UNITY_%d_%d_%s" % (major, minor, patch.group(1)))
    defines += ["UNITY_STANDALONE", "UNITY_STANDALONE_OSX", "UNITY_64", "ENABLE_MONO", "ENABLE_LEGACY_INPUT_MANAGER",
                "NET_STANDARD", "NET_STANDARD_2_0", "NET_STANDARD_2_1", "NETSTANDARD", "NETSTANDARD2_1",
                "CSHARP_7_OR_LATER", "CSHARP_7_3_OR_NEWER", "UNITY_ASSERTIONS", "DEBUG", "TRACE"]
    if editor:
        defines += ["UNITY_EDITOR", "UNITY_EDITOR_64", "UNITY_EDITOR_OSX"]
    defines += [d for d in extra if d]
    seen, unique = set(), []
    for d in defines:
        if d not in seen:
            seen.add(d)
            unique.append(d)
    return unique


def select_package_refs():
    """Runtime assemblies of registry packages (glTFast and what it needs), as Unity compiled them.

    They only exist after the project has been opened in Unity once (Library/ScriptAssemblies).
    Editor-only, code-generation, test and documentation assemblies are left out, and so is
    UnityEngine.UI, which this harness builds from source.
    """
    folder = UNITY_PROJECT / "Library" / "ScriptAssemblies"
    if not folder.is_dir():
        return []
    skip = re.compile(r"^(Assembly-CSharp|UnityEngine\.|UnityEditor\.|Unity\.Pipeline|Unity\.TextMeshPro|"
                      r"Unity\.PerformanceTesting|Unity\.InternalAPIEngineBridge)|"
                      r"(\.Editor|\.CodeGen|\.Examples|\.Tests)\.dll$")
    return [dll for dll in sorted(folder.glob("*.dll")) if not skip.search(dll.name)]


def write_props(refs, defines, ugui):
    lines = ["<Project>", "  <!-- Generated by typecheck.py. Do not edit; do not commit. -->", "  <PropertyGroup>",
             "    <UnityDefines>%s</UnityDefines>" % escape(";".join(defines))]
    if ugui is not None:
        source_dir, ugui_defines, allow_unsafe = ugui
        lines.append("    <UguiSourceDir>%s</UguiSourceDir>" % escape(str(source_dir)))
        lines.append("    <UguiDefines>%s</UguiDefines>" % escape(";".join(ugui_defines)))
    lines.append("  </PropertyGroup>")
    lines.append("  <ItemGroup>")
    for ref in refs:
        lines.append('    <UnityRef Include="%s" />' % escape(str(ref), {'"': "&quot;"}))
    lines.append("  </ItemGroup>")
    lines.append("</Project>")
    PROPS.parent.mkdir(parents=True, exist_ok=True)
    PROPS.write_text("\n".join(lines) + "\n", encoding="utf-8")


def dotnet_build(dotnet, csproj, properties):
    cmd = [dotnet, "build", str(csproj), "-nologo", "-v", "q", "--no-incremental", "-clp:NoSummary"]
    for key, value in properties.items():
        cmd.append("-p:%s=%s" % (key, value))
    env = dict(os.environ, DOTNET_CLI_TELEMETRY_OPTOUT="1", DOTNET_NOLOGO="1")
    proc = subprocess.run(cmd, stdout=subprocess.PIPE, stderr=subprocess.STDOUT, env=env, text=True, errors="replace")
    return proc.returncode, proc.stdout


def parse_diagnostics(output):
    """Returns a list of (file or None, line, col, kind, code, message), duplicates removed, order kept."""
    seen, result = set(), []
    for raw in output.splitlines():
        m = DIAG.match(raw)
        if m:
            item = (m.group("file").strip(), int(m.group("line")), int(m.group("col")),
                    m.group("kind"), m.group("code"), m.group("msg").strip())
        else:
            m = DIAG_NOPOS.match(raw)
            if not m:
                continue
            item = (None, 0, 0, m.group("kind"), m.group("code"),
                    (m.group("origin").strip() + ": " if m.group("origin").strip() else "") + m.group("msg").strip())
        if item not in seen:
            seen.add(item)
            result.append(item)
    return result


def relative_to_project(path):
    try:
        return str(Path(path).resolve().relative_to(UNITY_PROJECT))
    except Exception:
        return path


def main():
    parser = argparse.ArgumentParser(prog="typecheck.sh", description=__doc__,
                                     formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--unity-app", default=os.environ.get("UNITY_APP") or DEFAULT_UNITY_APP,
                        help="Unity.app (or editor install folder). Default: $UNITY_APP, else %s" % DEFAULT_UNITY_APP)
    parser.add_argument("--editor", action="store_true",
                        help="define UNITY_EDITOR and reference UnityEditor, as the editor does for Play mode")
    parser.add_argument("--all-modules", action="store_true",
                        help="reference every engine module, even those not enabled in Packages/manifest.json")
    parser.add_argument("--warnings", action="store_true", help="print compiler warnings too")
    parser.add_argument("--define", action="append", default=[], help="extra scripting define (repeatable)")
    parser.add_argument("--scripts", default=None, help="folder to compile instead of Assets/Scripts (for testing the harness)")
    parser.add_argument("--ui-dll", default=os.environ.get("UNITY_UI_DLL"),
                        help="use this prebuilt UnityEngine.UI.dll instead of building uGUI from source")
    args = parser.parse_args()

    dotnet = os.environ.get("DOTNET") or shutil.which("dotnet")
    if not dotnet:
        raise HarnessError("dotnet not found on PATH (set DOTNET=/path/to/dotnet)")

    app = Path(args.unity_app).expanduser()
    if not app.exists():
        raise HarnessError("Unity editor not found at %s\n  Set UNITY_APP to the installed Unity.app (Unity Hub > Installs > "
                           "Show in Finder)." % app)
    managed_dir = find_managed_dir(app)
    if managed_dir is None:
        raise HarnessError("no Managed/UnityEngine/UnityEngine.CoreModule.dll under %s (is the install complete?)" % app)
    builtin_dir = find_builtin_packages(app)
    if builtin_dir is None:
        raise HarnessError("no PackageManager/BuiltInPackages folder under %s" % app)

    version = editor_version(app)
    wanted = project_version()
    if version is None:
        version = wanted
        say("note: could not read the editor's version; using ProjectVersion.txt (%s) for the UNITY_* defines" % wanted)
    elif wanted and wanted != version:
        say("WARNING: editor at %s is %s but ProjectSettings/ProjectVersion.txt says %s" % (app, version, wanted))
    if version is None:
        raise HarnessError("cannot determine the Unity version (no Info.plist version and no ProjectVersion.txt)")

    packages = resolve_packages(builtin_dir)
    refs, disabled = select_engine_refs(managed_dir, builtin_dir, packages, args.all_modules, args.editor)
    if not refs:
        raise HarnessError("no UnityEngine*.dll found in %s" % managed_dir)
    package_refs = select_package_refs()
    refs = refs + package_refs
    defines = unity_defines(version, args.editor, args.define)

    scripts_dir = Path(args.scripts).resolve() if args.scripts else UNITY_PROJECT / "Assets" / "Scripts"
    scripts = [p for p in sorted(scripts_dir.rglob("*.cs")) if "Editor" not in p.relative_to(scripts_dir).parts]
    if not scripts:
        raise HarnessError("no .cs files under %s" % scripts_dir)

    say("Unity %s at %s" % (version, app))
    say("engine modules: %d referenced, %d left out because Packages/manifest.json does not enable them%s"
        % (len(refs), len(disabled), " (--all-modules: none left out)" if args.all_modules else ""))
    say("mode: %s; %d scripts under %s" % ("editor (UNITY_EDITOR)" if args.editor else "player-like",
                                             len(scripts), relative_to_project(scripts_dir)))
    if package_refs:
        say("package assemblies from Library/ScriptAssemblies: %s" % ", ".join(d.name for d in package_refs))
    else:
        say("note: no Library/ScriptAssemblies yet, so registry packages (glTFast) are not referenced. "
            "Open the project in Unity once; until then errors about GLTFast below are false.")

    # --- UnityEngine.UI
    ui_dll = None
    ugui = None
    if args.ui_dll:
        ui_dll = Path(args.ui_dll).expanduser()
        if not ui_dll.is_file():
            raise HarnessError("--ui-dll / UNITY_UI_DLL does not exist: %s" % ui_dll)
        say("UnityEngine.UI: prebuilt %s" % ui_dll)
    elif "com.unity.ugui" in packages:
        ugui = find_ugui(builtin_dir, packages)

    write_props(refs, defines, ugui)

    if ui_dll is None and "com.unity.ugui" in packages:
        library_dll = UNITY_PROJECT / "Library" / "ScriptAssemblies" / "UnityEngine.UI.dll"
        problem = None
        if ugui is None:
            problem = "no UnityEngine.UI.asmdef under %s" % (builtin_dir / "com.unity.ugui")
        else:
            rc, out = dotnet_build(dotnet, UI_CSPROJ, {})
            built = UI_CSPROJ.parent / "bin" / "Debug" / "netstandard2.1" / "UnityEngine.UI.dll"
            errors = [d for d in parse_diagnostics(out) if d[3] == "error"]
            if rc == 0 and built.is_file() and not errors:
                ui_dll = built
                say("UnityEngine.UI: built from %s (defines: %s)" % (ugui[0], ", ".join(ugui[1]) or "none"))
            else:
                problem = "building uGUI from %s failed with %d error(s)" % (ugui[0], len(errors))
                for file, line, col, kind, code, msg in errors[:15]:
                    say("  ugui: %s:%d:%d: %s %s: %s" % (file, line, col, kind, code, msg) if file
                        else "  ugui: %s %s: %s" % (kind, code, msg))
                if not errors:
                    say(out[-2000:])
        if ui_dll is None:
            if library_dll.is_file():
                ui_dll = library_dll
                say("WARNING: %s; using the project's own %s instead" % (problem, relative_to_project(library_dll)))
            else:
                raise HarnessError(problem + "\n  Open the project in Unity once (creates Library/ScriptAssemblies/UnityEngine.UI.dll) "
                                             "or pass --ui-dll.")
    if ui_dll is None:
        say("UnityEngine.UI: not referenced (com.unity.ugui is not in Packages/manifest.json)")

    if any(re.search(r"\bTMPro\b", p.read_text(encoding="utf-8", errors="replace")) for p in scripts):
        say("note: some scripts use TMPro. This harness does not build Unity.TextMeshPro, so TMPro errors below may be false.")

    # --- our scripts
    properties = {}
    if ui_dll is not None:
        properties["UnityUiDll"] = str(ui_dll)
    if args.scripts:
        properties["ScriptsDir"] = str(scripts_dir)
    rc, out = dotnet_build(dotnet, MAIN_CSPROJ, properties)
    diagnostics = parse_diagnostics(out)
    errors = [d for d in diagnostics if d[3] == "error"]
    warnings = [d for d in diagnostics if d[3] == "warning"]

    def show(d):
        file, line, col, kind, code, msg = d
        if file:
            say("%s:%d:%d: %s %s: %s" % (relative_to_project(file), line, col, kind, code, msg))
        else:
            say("%s %s: %s" % (kind, code, msg))

    say()
    if args.warnings:
        for d in sorted((w for w in warnings if w[0]), key=lambda d: (d[0], d[1], d[2])):
            show(d)
    script_errors = sorted((e for e in errors if e[0]), key=lambda d: (d[0], d[1], d[2]))
    other_errors = [e for e in errors if not e[0]]
    for d in script_errors:
        show(d)
    for d in other_errors:
        show(d)

    if other_errors or (rc != 0 and not errors):
        if rc != 0 and not errors:
            say(out[-3000:])
        say("TYPECHECK HARNESS ERROR: the build failed for a reason other than a script error (see above)")
        return 2
    if script_errors:
        files = sorted({relative_to_project(e[0]) for e in script_errors})
        say("TYPECHECK FAIL: %d error(s) in %d file(s)" % (len(script_errors), len(files)))
        return 1
    say("TYPECHECK PASS: %d scripts, 0 errors, %d warning(s)%s" % (len(scripts), len(warnings),
                                                                  "" if args.warnings else " (--warnings to list)"))
    return 0


if __name__ == "__main__":
    try:
        sys.exit(main())
    except HarnessError as e:
        say("TYPECHECK HARNESS ERROR: %s" % e)
        sys.exit(2)
