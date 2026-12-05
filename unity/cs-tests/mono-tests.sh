#!/usr/bin/env bash
# Run the Core tests on Unity's own Mono runtime instead of .NET.
#
# Why: `dotnet run --project Tests` and `python3 ws_test.py` prove the Core code on .NET only. Inside the
# editor (and in Mono players) the same code runs on Unity's Mono, where socket behaviour can differ:
# interrupting a blocked accept/read when a socket is closed, rebinding a port, send timeouts, number formatting.
# This compiles Core + Tests/Program.cs against Unity's Mono class libraries and runs both test suites on
# Unity's bundled mono. No Unity project is opened.
#
#   ./mono-tests.sh
#
# Editor location: env UNITY_APP, default /Applications/Unity/Hub/Editor/6000.3.30f1/Unity.app
# Exit code: 0 all passed, 1 a test failed, 2 could not build or find the runtime.
set -u
HERE="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
UNITY_APP="${UNITY_APP:-/Applications/Unity/Hub/Editor/6000.3.30f1/Unity.app}"
# Unity 6000.3 keeps the scripting toolchain in Contents/Resources/Scripting; older editors directly in Contents.
SCRIPTING="$UNITY_APP/Contents/Resources/Scripting"
[ -d "$SCRIPTING/MonoBleedingEdge" ] || SCRIPTING="$UNITY_APP/Contents"
MONO_HOME="$SCRIPTING/MonoBleedingEdge"
MONO="$MONO_HOME/bin/mono"
OUT="$HERE/Tests/obj/mono"

if [ ! -x "$MONO" ]; then
  echo "MONO TESTS HARNESS ERROR: no Unity Mono at $MONO (set UNITY_APP to the installed Unity.app)"; exit 2
fi

# Class libraries: the reference profile to compile against, and the runtime profile the editor loads.
API=""
for d in "$MONO_HOME/lib/mono/4.7.1-api" "$MONO_HOME/lib/mono/4.8-api" "$MONO_HOME/lib/mono/unityjit-macos" "$MONO_HOME/lib/mono/unityjit" "$MONO_HOME/lib/mono/4.5"; do
  if [ -f "$d/mscorlib.dll" ] && [ -f "$d/System.dll" ]; then API="$d"; break; fi
done
RUNTIME_LIBS=""
for d in "$MONO_HOME/lib/mono/unityjit-macos" "$MONO_HOME/lib/mono/unityjit" "$MONO_HOME/lib/mono/4.5"; do
  if [ -f "$d/mscorlib.dll" ]; then RUNTIME_LIBS="$d"; break; fi
done
if [ -z "$API" ] || [ -z "$RUNTIME_LIBS" ]; then
  echo "MONO TESTS HARNESS ERROR: no mscorlib.dll under $MONO_HOME/lib/mono (looked for 4.7.1-api, unityjit-macos, 4.5)"; exit 2
fi

# Compiler: Unity's own Roslyn if the editor ships it (same compiler Unity uses), else the dotnet SDK's.
if [ -f "$SCRIPTING/DotNetSdkRoslyn/csc.dll" ] && [ -x "$SCRIPTING/NetCoreRuntime/dotnet" ]; then
  CSC=("$SCRIPTING/NetCoreRuntime/dotnet" "$SCRIPTING/DotNetSdkRoslyn/csc.dll")
else
  DOTNET="${DOTNET:-$(command -v dotnet || true)}"
  if [ -z "$DOTNET" ]; then echo "MONO TESTS HARNESS ERROR: no compiler (no Roslyn in the editor, no dotnet on PATH)"; exit 2; fi
  SDK_LINE="$("$DOTNET" --list-sdks | tail -1)"          # "11.0.100 [/path/to/sdk]"
  SDK_DIR="$(echo "$SDK_LINE" | sed -E 's/^([^ ]+) \[(.*)\]$/\2\/\1/')"
  if [ ! -f "$SDK_DIR/Roslyn/bincore/csc.dll" ]; then echo "MONO TESTS HARNESS ERROR: no csc.dll in $SDK_DIR/Roslyn/bincore"; exit 2; fi
  CSC=("$DOTNET" "$SDK_DIR/Roslyn/bincore/csc.dll")
fi

mkdir -p "$OUT"
echo "mono:      $("$MONO" --version | head -1)"
echo "compile:   ${CSC[*]}"
echo "api:       $API"
echo "runtime:   $RUNTIME_LIBS"

if ! "${CSC[@]}" -nologo -nostdlib -noconfig -langversion:9.0 -nullable:disable -debug:portable -target:exe \
      -r:"$API/mscorlib.dll" -r:"$API/System.dll" -r:"$API/System.Core.dll" \
      -out:"$OUT/Tests.exe" "$HERE"/../Assets/Scripts/Core/*.cs "$HERE/Tests/Program.cs"; then
  echo "MONO TESTS HARNESS ERROR: compile against the Mono class libraries failed (errors above)"; exit 2
fi

export MONO_PATH="$RUNTIME_LIBS"
FAILED=0
echo
echo "== unit tests on Unity Mono"
"$MONO" "$OUT/Tests.exe" > "$OUT/unit.log" 2>&1 || FAILED=1
grep -E "^FAIL|^ +(expected|actual):|^passed=|^Unhandled|^\[ERROR\]" "$OUT/unit.log" || true
[ "$FAILED" = 0 ] || echo "(full output: $OUT/unit.log)"

echo
echo "== ws_test.py against WsServer on Unity Mono"
WS_TEST_SERVER_CMD="\"$MONO\" \"$OUT/Tests.exe\"" python3 "$HERE/ws_test.py" > "$OUT/ws.log" 2>&1 || FAILED=1
grep -E "^FAIL|^passed=|^Traceback|^Unhandled" "$OUT/ws.log" || true
[ "$FAILED" = 0 ] || echo "(full output: $OUT/ws.log)"

echo
if [ "$FAILED" = 0 ]; then echo "MONO TESTS PASS"; exit 0; fi
echo "MONO TESTS FAIL"; exit 1
