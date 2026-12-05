#!/bin/sh
# Play mode test without a person at the keyboard (owner B).
#   1. Starts a headless Unity editor on this project and enters Play mode.
#   2. playmode/Autopilot.cs moves the graspers through a full peg transfer: 12 transfers with
#      hand-offs, started by the first grasp and nothing else; one mid-air release that lands on
#      the board (retrievable, so no drop line) and is picked up again; one release beyond the
#      reachable field (the one drop line); push-to-talk; a quiz answer sent by a socket client.
#   3. Validates the recorded session, checks it holds exactly one drop line and that the
#      WebSocket stream equals the file.
#   4. The contact feedback summary for that session (sound, rumble, flash cues) is in the editor log,
#      and playmode/CameraPan.cs checks right-drag pan, zoom, limits and reset without a mouse.
#   5. playmode/CaseImport.cs loads every case under <repo>/assets; check_case_import.py compares
#      it with the raw GLBs (meters, no flip beyond glTFast's, liver on the patient's right).
# Needs: Unity 6000.3.30f1, the `unity` CLI, python3 with `websockets`, `git lfs pull` done.
# The project must not be open in another Unity editor. The editor gets -skipHome: no shell Home at boot,
# so the scripted grasps are not behind Home's input block.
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

"$BIN" -batchmode -projectPath "$PROJECT" -logFile "$OUT/editor.log" -sessionsDir "$OUT/sessions" -wsPort "$WS_PORT" -skipHome >/dev/null 2>&1 &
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
# Entering Play mode takes seconds on an idle machine and minutes on a busy one (first shader compile).
unity status --until-ready --project-path "$PROJECT" --timeout 900 >/dev/null 2>&1 || { echo "FAIL: Play mode did not become ready within 15 minutes (machine too busy? see the log)"; exit 1; }

note "peg transfer autopilot"
python3 "$PROJECT/tools/ws_client.py" --url "ws://localhost:$WS_PORT" --events-only --send-quiz --send-after 8 --duration 75 --out "$OUT/ws-capture.jsonl" >"$OUT/ws-client.log" 2>&1 &
WS_PID=$!
sleep 1
unity command script eval --timeout 200 --project-path "$PROJECT" -- --file "$HERE/playmode/Autopilot.cs" --timeout 180 >"$OUT/autopilot.txt" 2>&1
cat "$OUT/autopilot.txt"
grep -q "FAILED" "$OUT/autopilot.txt" && { echo "FAIL: a start, pick, hand-off, place, landing or drop check failed (see the FAILED lines above)"; fail=1; }
grep -q "^after first grasp phase=TransferOut running=True" "$OUT/autopilot.txt" || { echo "FAIL: the first grasp did not start the task"; fail=1; }
grep -q "^after mid-air release: drops=0 landings=1 " "$OUT/autopilot.txt" || { echo "FAIL: the mid-air release over the board was not a retrievable landing with no drop"; fail=1; }
grep -q "^after out-of-reach release: drops=1 landings=1 " "$OUT/autopilot.txt" || { echo "FAIL: the release beyond the reachable field was not counted as the one drop"; fail=1; }
grep -q "^end: phase=Done onLeft=6 drops=1 running=False" "$OUT/autopilot.txt" || { echo "FAIL: the task did not finish with 6 objects back and exactly 1 drop"; fail=1; }
wait "$WS_PID" 2>/dev/null

SESSION=$(ls -t "$OUT"/sessions/*.jsonl 2>/dev/null | head -1)
if [ -z "$SESSION" ]; then echo "FAIL: no session file written"; fail=1; else
  python3 "$PROJECT/tools/validate_session.py" "$SESSION" --strict --strict-rate || fail=1
  # Decision 4b: one drop line (the release out of reach, by grasper_R, the tool that let go).
  # Decision 4c: the file starts header, task_start at t=0, then the first pose line, also at t=0.
  python3 - "$SESSION" <<'PY' || fail=1
import json, sys
with open(sys.argv[1], encoding="utf-8") as f:
    rows = [json.loads(line) for line in f]
drops = [r for r in rows if r.get("event") == "drop"]
checks = [
    (len(drops) == 1, "exactly 1 drop line in the session file (found %d)" % len(drops)),
    (all(r.get("tool") == "grasper_R" for r in drops), "the drop line names grasper_R"),
    (rows[1] == {"t": 0, "event": "task_start"}, "line 2 is task_start at t=0"),
    ("pos" in rows[2] and rows[2]["t"] == 0, "line 3 is the first pose line, at t=0"),
]
for ok, text in checks:
    print(("ok   " if ok else "FAIL: not true: ") + text)
sys.exit(0 if all(ok for ok, _ in checks) else 1)
PY
  if cmp -s "$SESSION" "$OUT/ws-capture.jsonl"; then echo "ok   WebSocket stream is byte-identical to $SESSION"; else echo "FAIL: WebSocket stream differs from the session file"; fail=1; fi
fi

note "contact feedback"
# FeedbackDriver tails the session file and logs one summary line when the task ends. The peg
# autopilot session holds task_start, one drop, two step_complete lines and task_end, and its pose
# lines carry no contact, so exactly these cues play.
FB=$(grep -m1 "^\[Feedback\] session " "$OUT/editor.log")
echo "${FB:-no [Feedback] summary line in the editor log}"
echo "$FB" | grep -q "cues (drop=1 step_done=2 task_end=1 task_start=1)" || { echo "FAIL: feedback did not play exactly task_start, drop, two step_done and task_end"; fail=1; }

note "camera pan"
unity command script eval --timeout 200 --project-path "$PROJECT" -- --file "$HERE/playmode/CameraPan.cs" --timeout 180 >"$OUT/camera-pan.txt" 2>&1
cat "$OUT/camera-pan.txt"
grep -q "camera pan: passed=[0-9]* failed=0" "$OUT/camera-pan.txt" || { echo "FAIL: a camera pan check failed (see above)"; fail=1; }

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
