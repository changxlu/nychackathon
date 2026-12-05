#!/usr/bin/env bash
# One command for the demo (unity/docs/demo-shell-spec.md section 8). Run from anywhere:
#
#   unity/tools/demo.sh [extra Unity args]
#
# 1. Preflight: port 8765 free, the project not open in another editor, LFS meshes pulled.
# 2. C's web app in the background (python -m edu.demo --no-open; DEXTRA_WEB=app uses python -m edu.app --live).
#    Never --no-headset: that starts a replay server on 8765, the port Unity needs.
# 3. Waits for http://localhost:$WEB_PORT/api/live, then opens the small voice window (Chrome, app mode).
# 4. Starts the Unity editor on the project with -autoPlay -taskLaunch -site charite_or -userId u_01:
#    DemoAutoPlay.cs opens PegTransfer.unity and presses Play. Closing Unity stops the web app.
#
# Environment:
#   UNITY_APP        editor app (default /Applications/Unity/Hub/Editor/6000.3.30f1/Unity.app)
#   WEB_PORT         web app port (default 3000)
#   WS_PORT          simulator WebSocket port (default 8765; any other value needs DEXTRA_WEB=app, picked for you)
#   DEXTRA_WEB       demo (default) or app
#   DEXTRA_SITE      operating room site_id (default charite_or); "none" leaves the room off
#   DEXTRA_USER      user_id for the session header (default u_01)
#   DEXTRA_NO_VOICE  1 skips the voice window
#   PYTHON           python interpreter (default python3)
set -euo pipefail

REPO=$(cd "$(dirname "$0")/../.." && pwd)
UNITY=${UNITY_APP:-/Applications/Unity/Hub/Editor/6000.3.30f1/Unity.app}
WEB_PORT=${WEB_PORT:-3000}
WS_PORT=${WS_PORT:-8765}
WEB=${DEXTRA_WEB:-demo}
SITE=${DEXTRA_SITE:-charite_or}
USER_ID=${DEXTRA_USER:-u_01}
PY=${PYTHON:-python3}
BIN="$UNITY/Contents/MacOS/Unity"

die() { echo "demo: $*" >&2; exit 1; }

# --- preflight, one line each -------------------------------------------------------------------
[ -x "$BIN" ] || die "Unity editor not found at $UNITY (set UNITY_APP)."
command -v "$PY" >/dev/null 2>&1 || die "$PY not found (set PYTHON)."
command -v curl >/dev/null 2>&1 || die "curl not found."
if lsof -nP -iTCP:"$WS_PORT" -sTCP:LISTEN >/dev/null 2>&1; then
  die "port $WS_PORT is in use (stop replay_server.py or the other Unity first)."
fi
if lsof -nP -iTCP:"$WEB_PORT" -sTCP:LISTEN >/dev/null 2>&1; then
  die "port $WEB_PORT is in use (stop the other web app, or set WEB_PORT)."
fi
if [ -e "$REPO/unity/Temp/UnityLockfile" ] && pgrep -f "projectPath $REPO/unity" >/dev/null 2>&1; then
  die "the project is open in another Unity editor. Close it first."
fi
for glb in "$REPO"/assets/case_001/*.glb; do
  [ -e "$glb" ] || die "no meshes in assets/case_001 (run git lfs pull)."
  if head -c 64 "$glb" | grep -q "version https://git-lfs"; then
    die "$(basename "$glb") is an LFS pointer (run git lfs pull)."
  fi
done
if [ "$WS_PORT" != "8765" ] && [ "$WEB" = "demo" ]; then
  echo "demo: WS_PORT=$WS_PORT; edu.demo always uses 8765, so using edu.app --live instead."
  WEB=app
fi

# A force-quit editor leaves Temp/__Backupscenes; the next launch then waits on a hidden restore dialog.
if [ -d "$REPO/unity/Temp/__Backupscenes" ] && ! pgrep -f "projectPath $REPO/unity" >/dev/null 2>&1; then
  mv "$REPO/unity/Temp/__Backupscenes" "$REPO/unity/Temp/__Backupscenes.old.$(date +%s)" && echo "demo: moved stale scene backups aside."
fi
# --- web app ------------------------------------------------------------------------------------
case "$WEB" in
  demo) (cd "$REPO" && exec "$PY" -m edu.demo --no-open --port "$WEB_PORT") & ;;
  app)  (cd "$REPO" && exec "$PY" -m edu.app --live --port "$WEB_PORT" --sim-url "ws://localhost:$WS_PORT") & ;;
  *)    die "DEXTRA_WEB must be demo or app, not '$WEB'." ;;
esac
PY_PID=$!
trap 'kill "$PY_PID" 2>/dev/null || true' EXIT
trap 'exit 130' INT TERM

echo "demo: waiting for the web app on http://localhost:$WEB_PORT ..."
waited=0
until curl -sf "http://localhost:$WEB_PORT/api/live" >/dev/null; do
  kill -0 "$PY_PID" 2>/dev/null || die "the web app exited during start-up (see its output above)."
  [ "$waited" -ge 120 ] && die "the web app did not answer on port $WEB_PORT within 60 s."
  sleep 0.5
  waited=$((waited + 1))
done
echo "demo: web app up at http://localhost:$WEB_PORT"

# --- voice window (C's page; first run: click Allow microphone once) ------------------------------
if [ "${DEXTRA_NO_VOICE:-0}" != "1" ]; then
  if [ -d "/Applications/Google Chrome.app" ] || [ -d "$HOME/Applications/Google Chrome.app" ]; then
    open -na "Google Chrome" --args --user-data-dir="$HOME/.dextra-voice" --app="http://localhost:$WEB_PORT/voice" \
      --window-size=420,320 --disable-background-timer-throttling --disable-renderer-backgrounding \
      --disable-backgrounding-occluded-windows || echo "demo: could not open the voice window; open http://localhost:$WEB_PORT/voice in Chrome."
  else
    echo "demo: Google Chrome not found; open http://localhost:$WEB_PORT/voice in Chrome for voice (speech needs Chrome)."
  fi
fi

# --- Unity --------------------------------------------------------------------------------------
ARGS=(-projectPath "$REPO/unity" -autoPlay -taskLaunch -userId "$USER_ID")
[ "$SITE" != "none" ] && ARGS+=(-site "$SITE")
[ "$WS_PORT" != "8765" ] && ARGS+=(-wsPort "$WS_PORT")
echo "demo: starting Unity (Play starts by itself). Close Unity to stop everything."
"$BIN" "${ARGS[@]}" "$@"
