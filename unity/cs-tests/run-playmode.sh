#!/bin/sh
# Runs Play mode check scripts in one headless Unity editor (owner B), each in its own Play session.
# usage: cs-tests/run-playmode.sh OUT_DIR script.cs [script.cs ...]     exit 0 = all passed
#   cs-tests/run-playmode.sh /tmp/pm "$PWD/cs-tests/playmode/OverlayModeCheck.cs"
# Script paths must be absolute. A script passes when its output says PASS and never FAIL.
# EDITOR_ARGS: extra editor switches. Use "-wsPort 8799" beside another editor, and "-skipHome" for
#   checks that drive the overlay or the scripted task (the shell Home screen blocks input and cards).
# EVAL_TIMEOUT: seconds per script (default 240). PROJECT: the unity folder (default: this one).
# The project must not be open in another editor. Ends with a console check: 0 errors required.
set -u
PROJECT=${PROJECT:-$(cd "$(dirname "$0")/.." && pwd)}
OUT=$1; shift
mkdir -p "$OUT/sessions"; OUT=$(cd "$OUT" && pwd)
T=${EVAL_TIMEOUT:-240}
UNITY_APP=${UNITY_APP:-/Applications/Unity/Hub/Editor/$(sed -n 's/^m_EditorVersion: //p' "$PROJECT/ProjectSettings/ProjectVersion.txt")/Unity.app}
BIN="$UNITY_APP/Contents/MacOS/Unity"
[ -x "$BIN" ] || { echo "no editor at $UNITY_APP"; exit 2; }
if [ -e "$PROJECT/Temp/UnityLockfile" ] && pgrep -f "projectPath $PROJECT" >/dev/null 2>&1; then echo "project open in another editor"; exit 2; fi
cmd() { unity command "$@" --project-path "$PROJECT"; }
ready() { unity status --until-ready --project-path "$PROJECT" --timeout "$1" >/dev/null 2>&1; }
# shellcheck disable=SC2086
"$BIN" -batchmode -projectPath "$PROJECT" -logFile "$OUT/editor.log" -sessionsDir "$OUT/sessions" ${EDITOR_ARGS:-} >/dev/null 2>&1 &
EDITOR_PID=$!
quit_editor() {
  cmd editor.playmode stop >/dev/null 2>&1; ready 60
  cmd editor set_auto_tick -- --enabled false >/dev/null 2>&1
  cmd editor quit -- --discard true >/dev/null 2>&1
  i=0; while kill -0 "$EDITOR_PID" 2>/dev/null && [ $i -lt 30 ]; do sleep 1; i=$((i+1)); done
  kill "$EDITOR_PID" 2>/dev/null
}
trap quit_editor EXIT
echo "== waiting for the editor (log: $OUT/editor.log)"
ready 600 || { echo "FAIL: editor not ready (compile errors?)"; grep -E "error CS[0-9]+" "$OUT/editor.log" | sort -u | head -40; exit 1; }
cmd editor set_auto_tick >/dev/null 2>&1
fail=0
for S in "$@"; do
  N=$(basename "$S" .cs)
  echo "== $N"
  cmd editor.playmode start >/dev/null 2>&1 || { echo "FAIL: could not enter Play mode"; fail=1; continue; }
  ready 120
  unity command script eval --timeout $((T+20)) --project-path "$PROJECT" -- --file "$S" --timeout "$T" >"$OUT/$N.txt" 2>&1
  echo "exit=$?"; tail -n 40 "$OUT/$N.txt"
  grep -q "PASS" "$OUT/$N.txt" && ! grep -q "FAIL" "$OUT/$N.txt" || { echo "RESULT $N: FAIL"; fail=1; }
  cmd editor.playmode stop >/dev/null 2>&1; ready 120
done
cmd console status --format json >"$OUT/console.json" 2>/dev/null
python3 - "$OUT/console.json" <<'PY' || fail=1
import json, sys
g = json.load(open(sys.argv[1]))["groundTruth"]
print("console errors: %d, compile failed: %s" % (g["consoleErrors"], g["compilationFailed"]))
sys.exit(1 if g["consoleErrors"] or g["compilationFailed"] else 0)
PY
ls -la "$OUT/sessions" | tail -n 12
[ $fail -eq 0 ] && echo "INTEGRATION PASS ($OUT)" || echo "INTEGRATION FAIL ($OUT)"
exit $fail
