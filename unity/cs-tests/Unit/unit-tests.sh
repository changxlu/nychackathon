#!/usr/bin/env bash
# Unit tests for owner B's Unity scripts, run without opening Unity.
#
# What it does: compiles the real scripts under unity/Assets/Scripts together with a small stand-in for the
# Unity API (Shim/), the test framework (Framework/) and the tests (Tests/) into one program, and runs it on
# Unity's own Mono runtime. No Unity project is opened and no editor licence seat is used.
#
#   ./unit-tests.sh                         everything
#   ./unit-tests.sh --core-only             only Assets/Scripts/Core and Tests/Core (needs no Unity stand-in)
#   ./unit-tests.sh --only Tests/Runtime/PegTransferTaskTests.cs     compile just this test file (repeatable)
#   ./unit-tests.sh --filter Peg            run only tests whose Class.Method contains this text
#   ./unit-tests.sh --scripts DIR           test another copy of Assets/Scripts (another checkout, a mutated copy)
#   ./unit-tests.sh --rules FILE.md         also write the rule-to-test table
#   ./unit-tests.sh --list                  list test names, run nothing
#   ./unit-tests.sh --quiet                 print only failures, gaps and the summary line
#   ./unit-tests.sh --compile-only          stop after compiling
#   ./unit-tests.sh --out DIR               build folder (default: obj/<key>, one per --only set, so runs in parallel are safe)
#
# Editor location: env UNITY_APP, default /Applications/Unity/Hub/Editor/6000.3.30f1/Unity.app
# Tests can read env SURGSIM_UNIT_DIR (this folder), SURGSIM_SCRIPTS_DIR (scripts under test), SURGSIM_REPO_ROOT.
# Exit code: 0 all passed, 1 a test failed, 2 could not build or find the toolchain.
# Output: one line per test (PASS / FAIL / GAP / GAP-CLOSED), then  passed=N failed=N known_gaps=N gaps_closed=N
set -u
HERE="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
UNITY_PROJECT="$(cd "$HERE/../.." && pwd)"
SCRIPTS="$UNITY_PROJECT/Assets/Scripts"
UNITY_APP="${UNITY_APP:-/Applications/Unity/Hub/Editor/6000.3.30f1/Unity.app}"
# Scripting defines the scripts test for. Same values a desktop player build of this project has.
DEFINES="UNITY_2022_2_OR_NEWER;UNITY_6000_0_OR_NEWER;UNITY_6000_3_OR_NEWER;UNITY_STANDALONE;ENABLE_LEGACY_INPUT_MANAGER;SURGSIM_UNIT_TESTS"

ONLY=()
RUN_ARGS=()
CORE_ONLY=0
COMPILE_ONLY=0
OUT=""
usage() { sed -n '2,21p' "${BASH_SOURCE[0]}" | sed 's/^# \{0,1\}//'; }
while [ $# -gt 0 ]; do
  case "$1" in
    --scripts) SCRIPTS="$(cd "$2" && pwd)" || { echo "UNIT TESTS HARNESS ERROR: no such folder: $2"; exit 2; }; shift 2 ;;
    --only) ONLY+=("$2"); shift 2 ;;
    --out) OUT="$2"; shift 2 ;;
    --core-only) CORE_ONLY=1; shift ;;
    --compile-only) COMPILE_ONLY=1; shift ;;
    --filter|--rules) RUN_ARGS+=("$1" "$2"); shift 2 ;;
    --list|--quiet) RUN_ARGS+=("$1"); shift ;;
    -h|--help) usage; exit 0 ;;
    *) echo "UNIT TESTS HARNESS ERROR: unknown option $1 (try --help)"; exit 2 ;;
  esac
done

# Unity 6000.3 keeps the scripting toolchain in Contents/Resources/Scripting; older editors directly in Contents.
SCRIPTING="$UNITY_APP/Contents/Resources/Scripting"
[ -d "$SCRIPTING/MonoBleedingEdge" ] || SCRIPTING="$UNITY_APP/Contents"
MONO_HOME="$SCRIPTING/MonoBleedingEdge"
MONO="$MONO_HOME/bin/mono"
if [ ! -x "$MONO" ]; then
  echo "UNIT TESTS HARNESS ERROR: no Unity Mono at $MONO (set UNITY_APP to the installed Unity.app)"; exit 2
fi
API=""
for d in "$MONO_HOME/lib/mono/4.7.1-api" "$MONO_HOME/lib/mono/4.8-api" "$MONO_HOME/lib/mono/unityjit-macos" "$MONO_HOME/lib/mono/unityjit" "$MONO_HOME/lib/mono/4.5"; do
  if [ -f "$d/mscorlib.dll" ] && [ -f "$d/System.dll" ]; then API="$d"; break; fi
done
RUNTIME_LIBS=""
for d in "$MONO_HOME/lib/mono/unityjit-macos" "$MONO_HOME/lib/mono/unityjit" "$MONO_HOME/lib/mono/4.5"; do
  if [ -f "$d/mscorlib.dll" ]; then RUNTIME_LIBS="$d"; break; fi
done
if [ -z "$API" ] || [ -z "$RUNTIME_LIBS" ]; then
  echo "UNIT TESTS HARNESS ERROR: no mscorlib.dll under $MONO_HOME/lib/mono"; exit 2
fi
# Compiler: Unity's own Roslyn if the editor ships it (the compiler Unity uses), else the dotnet SDK's.
if [ -f "$SCRIPTING/DotNetSdkRoslyn/csc.dll" ] && [ -x "$SCRIPTING/NetCoreRuntime/dotnet" ]; then
  CSC=("$SCRIPTING/NetCoreRuntime/dotnet" "$SCRIPTING/DotNetSdkRoslyn/csc.dll")
else
  DOTNET="${DOTNET:-$(command -v dotnet || true)}"
  if [ -z "$DOTNET" ]; then echo "UNIT TESTS HARNESS ERROR: no compiler (no Roslyn in the editor, no dotnet on PATH)"; exit 2; fi
  SDK_LINE="$("$DOTNET" --list-sdks | tail -1)"
  SDK_DIR="$(echo "$SDK_LINE" | sed -E 's/^([^ ]+) \[(.*)\]$/\2\/\1/')"
  if [ ! -f "$SDK_DIR/Roslyn/bincore/csc.dll" ]; then echo "UNIT TESTS HARNESS ERROR: no csc.dll in $SDK_DIR/Roslyn/bincore"; exit 2; fi
  CSC=("$DOTNET" "$SDK_DIR/Roslyn/bincore/csc.dll")
fi

# Build folder: one per distinct --only set, so several people (or agents) can run at the same time.
if [ -z "$OUT" ]; then
  if [ ${#ONLY[@]} -gt 0 ]; then KEY="only-$(printf '%s\n' "${ONLY[@]}" "$SCRIPTS" | cksum | cut -d' ' -f1)"
  elif [ "$CORE_ONLY" = 1 ]; then KEY="core-$(printf '%s' "$SCRIPTS" | cksum | cut -d' ' -f1)"
  else KEY="all-$(printf '%s' "$SCRIPTS" | cksum | cut -d' ' -f1)"; fi
  OUT="$HERE/obj/$KEY"
fi
mkdir -p "$OUT" || { echo "UNIT TESTS HARNESS ERROR: cannot create $OUT"; exit 2; }
RSP="$OUT/sources.rsp"
: > "$RSP"
add_tree() { # every .cs under $1, except Editor folders (those belong to the editor assembly, not the player)
  [ -d "$1" ] || return 0
  find "$1" -name '*.cs' -not -path '*/Editor/*' -not -path '*/obj/*' -not -path '*/bin/*' | LC_ALL=C sort | while IFS= read -r f; do printf '"%s"\n' "$f" >> "$RSP"; done
}
if [ "$CORE_ONLY" = 1 ]; then
  add_tree "$SCRIPTS/Core"
else
  add_tree "$SCRIPTS"
  add_tree "$HERE/Shim"
fi
add_tree "$HERE/Framework"
if [ ${#ONLY[@]} -gt 0 ]; then
  for f in "${ONLY[@]}"; do
    case "$f" in /*) p="$f" ;; *) p="$HERE/$f" ;; esac
    if [ ! -f "$p" ]; then echo "UNIT TESTS HARNESS ERROR: no such test file: $f"; exit 2; fi
    printf '"%s"\n' "$p" >> "$RSP"
  done
elif [ "$CORE_ONLY" = 1 ]; then
  add_tree "$HERE/Tests/Core"
  add_tree "$HERE/Tests/Framework"
else
  add_tree "$HERE/Tests"
fi

if [ ! -d "$SCRIPTS/Core" ]; then echo "UNIT TESTS HARNESS ERROR: $SCRIPTS has no Core folder (is --scripts an Assets/Scripts folder?)"; exit 2; fi
echo "scripts:   $SCRIPTS"
echo "mono:      $("$MONO" --version | head -1)"
echo "build:     $OUT ($(grep -c '' "$RSP") source files)"

# CS0169/CS0649/CS0414: Unity silences these too (fields set by the Inspector look unused to the compiler).
if ! "${CSC[@]}" -nologo -nostdlib -noconfig -langversion:9.0 -nullable:disable -debug:portable -target:exe \
      -main:SurgSim.UnitTests.Runner -define:"$DEFINES" -nowarn:CS0169,CS0649,CS0414,CS0067 \
      -r:"$API/mscorlib.dll" -r:"$API/System.dll" -r:"$API/System.Core.dll" \
      -out:"$OUT/UnitTests.exe" @"$RSP" > "$OUT/compile.log" 2>&1; then
  grep -E "error [A-Z]+[0-9]+" "$OUT/compile.log" | sed "s#$UNITY_PROJECT/##g" | head -60
  echo "UNIT TESTS HARNESS ERROR: compile failed, $(grep -cE 'error [A-Z]+[0-9]+' "$OUT/compile.log") error(s) (full log: $OUT/compile.log)"; exit 2
fi
if [ "$COMPILE_ONLY" = 1 ]; then echo "UNIT TESTS COMPILE OK"; exit 0; fi

export MONO_PATH="$RUNTIME_LIBS"
# Where tests find data files: this folder, the scripts under test, and the repo root (contracts/, assets/, unity/tools/samples/).
export SURGSIM_UNIT_DIR="$HERE"
export SURGSIM_SCRIPTS_DIR="$SCRIPTS"
export SURGSIM_REPO_ROOT="$(cd "$UNITY_PROJECT/.." && pwd)"
echo
"$MONO" --debug "$OUT/UnitTests.exe" ${RUN_ARGS[@]+"${RUN_ARGS[@]}"} 2>&1 | tee "$OUT/run.log"
CODE=${PIPESTATUS[0]}
echo
if [ "$CODE" = 0 ]; then echo "UNIT TESTS PASS"; exit 0; fi
if [ "$CODE" = 1 ]; then echo "UNIT TESTS FAIL (full output: $OUT/run.log)"; exit 1; fi
echo "UNIT TESTS HARNESS ERROR: the test program exited with code $CODE (full output: $OUT/run.log)"; exit 2
