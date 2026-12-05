# Unity project (owner B)

VR surgical rehearsal trainer. **Training only. Not for clinical use.** De-identified scans only; nothing here is used to plan a real patient's care.

## Open
0. In the repo: `git lfs install` then `git lfs pull`. Case meshes and tool models are stored in Git LFS; without this they are pointer files and the case viewer reports them.
1. Install Unity **6000.3.30f1** (changeset `2fdaaa454674`) from Unity Hub.
2. Unity Hub > Add > Add project from disk > select this `unity` folder.
3. Open `Assets/Scenes/PegTransfer.unity` (the only scene). The first open imports packages and can take several minutes. Only B commits scenes and `.meta` files.

## Run
- Press Play. The scene holds only a camera and a light: a Bootstrap script builds the peg board, graspers, telemetry and overlay from code at runtime.
- No headset needed: desktop mouse and keyboard fallback. Click the Game view once so it has keyboard focus.
- **Peg transfer:** grasp an object to start (no start key), move all six across and back. The session file path shows on screen at the end.
- **Case viewer:** press **V** while no task is running. Each press shows the next case under `<repo>/assets`, then the peg board again.
- **Input:** scripts use the legacy `UnityEngine.Input` API. The committed setting is Active Input Handling = Input Manager (Old). Do not switch it to the new Input System alone.
- Physics is Unity built-in (no iMSTK). Telemetry `force` is `null`.
- Session files go to `<repo>/sessions/`. `-sessionsDir <path>` on the command line changes that.

## Anatomy view (A's cases)
- Press **V** (while no task is running) to cycle: peg board, then each case under `<repo>/assets`, then back. `-case case_001` on the command line opens a case at start.
- The loader reads `assets/<case_id>/manifest.json` (Contract 1) and imports each GLB at runtime with glTFast. Nothing is copied into this project. Run `git lfs pull` in the repo first, or the GLBs are only pointers and the loader says so.
- No flip, rotation or scale is added. glTFast negates X when it converts glTF to Unity, so in Unity world space (and in telemetry) **+X is the patient's left, +Y is superior, +Z is posterior**.
- The default camera is anterior: the patient's right is on your left, so the liver is on the left of the screen. Drag to orbit, scroll to zoom.
- Each structure gets a root GameObject named by its ID, an `AnatomyStructure` component (critical, tissue, origin) and a mesh collider. Overlay `anchor` and `highlight` resolve to these.
- A manifest problem (wrong `schema_version`, `case_id` not matching the folder, unknown tissue or origin, duplicate or invalid ID, missing mesh) fails the whole load with an error in the console.

## Controls (desktop fallback)
| Input | Action |
|---|---|
| Tab (Q = left, E = right) | Switch the active grasper |
| Mouse or arrow keys | Move the tip left/right and up/down |
| W / S or scroll wheel | Move the tip away from / toward the camera |
| Left click or Space | Close/open the jaw (clicks on overlay cards are ignored). The first successful grasp starts the task: there is no start key |
| R | Restart. An unfinished session is closed without `task_end` |
| M | Switch practice/assessed, before the start only |
| V | Anatomy view: next case, then back to the peg board (not during a task) |
| Hold T | Push-to-talk (`talk_start` / `talk_end`) |
| 1 to 9 | Answer the visible quiz card |
| G / H / X | Active hand holds the grasper / hook / scissors. Hook: hold left click or Space to energise. Scissors: left click or Space closes and opens the blades |
| F9 | Replay the latest session in `sessions/` (asks again if a live task is running). In replay: P pause, O restart, `[` `]` speed, J / L back or forward 2 s (Shift: 10 s), F9 exit |

The jaws turn yellow when closing would pick an object up. The dark disc on the board is under the tip.

Command-line switches: `-sessionsDir <path>`, `-mode practice|assessed`, `-case <case_id>`, `-assetsDir <path>`, `-wsPort <n>` (default 8765), `-replay [<path or session_id>]` (replay at start; no value: latest), `-replayLoop`, `-noBootstrap`, `-overlayDebug` (F1 to F4 inject sample overlay commands).

## Telemetry (Contract 2 and 4)
- Session files: `sessions/<session_id>.jsonl`, UTF-8, one JSON object per line.
- WebSocket: `ws://localhost:8765`, same lines out, overlay commands in. Loopback only by default.

## Layout
| Path | Holds |
|---|---|
| `Assets/Scripts/Core` | Pure C# (`SurgSim.Core`), no `UnityEngine`: IDs, telemetry line formats, session writer, WebSocket server |
| `Assets/Scripts/Runtime` | Bootstrap, instruments, physics, telemetry wiring, case loader and anatomy view |
| `Assets/Scripts/Overlay` | Generic overlay renderer for Contract 4 |
| `cs-tests` | Tests outside `Assets` so Unity ignores them: Core unit tests, type-check, Play mode test |
| `tools` | Helper scripts |

## Tests (no Unity window needed)
Needs the .NET SDK (`brew install dotnet`) and Python `websockets`.
```sh
cd cs-tests
./typecheck.sh                  # all scripts against the installed editor's assemblies
dotnet build NetStandard        # Core against netstandard2.1, C# 9, warnings as errors
dotnet run --project Tests      # line formats, IDs, SessionWriter, WsServer lifecycle
python3 ws_test.py              # real WebSocket client against WsServer
./mono-tests.sh                 # the same two suites on Unity's own Mono
cd .. && python3 -m unittest discover -s tools/tests
```

## Play mode test (no person at the keyboard)
```sh
cs-tests/playtest.sh            # about 2 minutes; the project must not be open in another editor
```
Starts a headless editor, enters Play mode, and:
- runs `cs-tests/playmode/Autopilot.cs`: a full peg transfer with scripted graspers (12 transfers with hand-offs, one drop, push-to-talk, a quiz answer sent by a socket client);
- validates the recorded session (`--strict --strict-rate`) and checks the WebSocket stream is byte-identical to the file;
- runs `cs-tests/playmode/CaseImport.cs` and `check_case_import.py`: every case under `assets` loads, matches its raw GLB (meters, no added transform, same triangles, outward faces) and passes the liver-on-right test;
- fails on any console error.

It does not cover mouse and keyboard input, on-screen layout, or a headset.

## Driving the editor from the command line
`com.unity.pipeline` (in `Packages/manifest.json`) lets the Unity CLI start Play mode and run C# in a headless editor. It is an editor tool only and is not part of a build.
```sh
unity run .                     # import and compile headless, exit code 0 = no compile errors
```
`tools/samples/s_20261205_052700.jsonl` was recorded this way (the autopilot above): the real scene and physics in Play mode, with the graspers moved by a script instead of a person. It passes `tools/validate_session.py --strict --strict-rate`.
