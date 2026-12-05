#!/bin/sh
# Play mode test without a person at the keyboard (owner B).
#   1. Starts a headless Unity editor on this project and enters Play mode.
#   2. playmode/Autopilot.cs moves the graspers through a full peg transfer (12 transfers with
#      hand-offs, one deliberate drop, push-to-talk, a quiz answer sent by a socket client).
#   3. Validates the recorded session and checks the WebSocket stream equals the file.
#   4. playmode/CaseImport.cs loads every case under <repo>/assets; check_case_import.py compares
#      it with the raw GLBs (meters, no flip beyond glTFast's, liver on the patient's right).
# Needs: Unity 6000.3.30f1, the `unity` CLI, python3 with `websockets`, `git lfs pull` done.
# The project must not be open in another Unity editor.
# usage: cs-tests/playtest.sh [OUTPUT_DIR]     exit 0 = all passed
set -u
HERE=$(cd "$(dirname "$0")" && pwd)
PROJECT=$(cd "$HERE/.." && pwd)
REPO=$(cd "$PROJECT/.." && pwd)
OUT=${1:-$(mktemp -d)}
# WS_PORT: socket port for this run. Default 8765 (the contract port). Set another one only to run
# beside a second Unity editor on the same machine.
WS_PORT=${WS_PORT:-8765}
mkdir -p "$OUT/sessions"
OUT=$(cd "$OUT" && pwd)
UNITY_APP=${UNITY_APP:-/Applications/Unity/Hub/Editor/$(sed -n 's/^m_EditorVersion: //p' "$PROJECT/ProjectSettings/ProjectVersion.txt")/Unity.app}
BIN="$UNITY_APP/Contents/MacOS/Unity"
[ -x "$BIN" ] || { echo "Unity editor not found at $UNITY_APP (set UNITY_APP)"; exit 2; }
if [ -e "$PROJECT/Temp/UnityLockfile" ] && pgrep -f "projectPath $PROJECT" >/dev/null 2>&1; then
  echo "The project is open in another Unity editor. Close it first."; exit 2
fi

cmd() { unity command "$@" --project-path "$PROJECT"; }
fail=0
note() { echo "== $*"; }

"$BIN" -batchmode -projectPath "$PROJECT" -logFile "$OUT/editor.log" -sessionsDir "$OUT/sessions" -wsPort "$WS_PORT" >/dev/null 2>&1 &
EDITOR_PID=$!
quit_editor() {
  cmd editor.playmode stop >/dev/null 2>&1
  unity status --until-ready --project-path "$PROJECT" --timeout 60 >/dev/null 2>&1
  cmd editor set_auto_tick -- --enabled false >/dev/null 2>&1
  cmd editor quit -- --discard true >/dev/null 2>&1
  i=0; while kill -0 "$EDITOR_PID" 2>/dev/null && [ $i -lt 30 ]; do sleep 1; i=$((i+1)); done
  kill "$EDITOR_PID" 2>/dev/null
}
trap quit_editor EXIT

note "waiting for the editor (log: $OUT/editor.log)"
unity status --until-ready --project-path "$PROJECT" --timeout 600 >/dev/null 2>&1 || { echo "FAIL: editor did not become ready (compile errors? see the log)"; exit 1; }
cmd editor set_auto_tick >/dev/null 2>&1
cmd editor.playmode start >/dev/null 2>&1 || { echo "FAIL: could not enter Play mode"; exit 1; }
unity status --until-ready --project-path "$PROJECT" --timeout 120 >/dev/null 2>&1

note "peg transfer autopilot"
python3 "$PROJECT/tools/ws_client.py" --url "ws://localhost:$WS_PORT" --events-only --send-quiz --send-after 8 --duration 75 --out "$OUT/ws-capture.jsonl" >"$OUT/ws-client.log" 2>&1 &
WS_PID=$!
sleep 1
unity command script eval --timeout 200 --project-path "$PROJECT" -- --file "$HERE/playmode/Autopilot.cs" --timeout 180 >"$OUT/autopilot.txt" 2>&1
cat "$OUT/autopilot.txt"
grep -q "FAILED" "$OUT/autopilot.txt" && { echo "FAIL: a pick, hand-off or place failed"; fail=1; }
grep -q "^end: phase=Done onLeft=6 drops=1 running=False" "$OUT/autopilot.txt" || { echo "FAIL: the task did not finish with 6 objects back and exactly 1 drop"; fail=1; }
wait "$WS_PID" 2>/dev/null

SESSION=$(ls -t "$OUT"/sessions/*.jsonl 2>/dev/null | head -1)
if [ -z "$SESSION" ]; then echo "FAIL: no session file written"; fail=1; else
  python3 "$PROJECT/tools/validate_session.py" "$SESSION" --strict --strict-rate || fail=1
  if cmp -s "$SESSION" "$OUT/ws-capture.jsonl"; then echo "ok   WebSocket stream is byte-identical to $SESSION"; else echo "FAIL: WebSocket stream differs from the session file"; fail=1; fi
fi

note "case import"
unity command script eval --timeout 200 --format json --project-path "$PROJECT" -- --file "$HERE/playmode/CaseImport.cs" --timeout 180 >"$OUT/case-import.json" 2>"$OUT/case-import.err" || { cat "$OUT/case-import.err"; fail=1; }
python3 "$HERE/playmode/check_case_import.py" "$OUT/case-import.json" "$REPO/assets" || fail=1

note "console"
cmd console status --format json >"$OUT/console.json" 2>/dev/null
python3 - "$OUT/console.json" <<'PY' || fail=1
import json, sys
g = json.load(open(sys.argv[1]))["groundTruth"]
print("console errors: %d, compile failed: %s" % (g["consoleErrors"], g["compilationFailed"]))
sys.exit(1 if g["consoleErrors"] or g["compilationFailed"] else 0)
PY

[ $fail -eq 0 ] && echo "PLAYTEST PASS (output in $OUT)" || echo "PLAYTEST FAIL (output in $OUT)"
exit $fail
