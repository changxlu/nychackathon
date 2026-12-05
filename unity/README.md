# Unity project (owner B)

VR surgical rehearsal trainer. **Training only. Not for clinical use.** De-identified scans only; nothing here is used to plan a real patient's care.

## Open
0. In the repo: `git lfs install` then `git lfs pull`. Case meshes and tool models are stored in Git LFS; without this they are pointer files and the case viewer reports them.
1. Install Unity **6000.3.30f1** (changeset `2fdaaa454674`) from Unity Hub.
2. Unity Hub > Add > Add project from disk > select this `unity` folder.
3. Open `Assets/Scenes/PegTransfer.unity` (the only scene). The first open imports packages and can take several minutes. Only B commits scenes and `.meta` files.

## Run
- Press Play. The scene holds only a camera and a light: a Bootstrap script builds the peg board, graspers, telemetry and overlay from code at runtime.
- Mouse and keyboard only: there is no headset input on main yet. Click the Game view once so it has keyboard focus.
- **Peg transfer:** there is no start key. The task, its clock and its session file start at the first grasp that picks up an object. Move all six objects to the right-hand pegs, then back. A `drop` is written only when a released object ends up out of the tips' reach (more than 10 cm left or right, or 7 cm front or back, of the board centre) or falls off the table; it then comes back at the front edge of the board. An object that lands within reach is not a drop: pick it up again. The session file path shows on screen at the end.
- **Case viewer:** press **V** before the first grasp or after the task ends. Each press shows the next case under `<repo>/assets`, then the peg board again. While a case is shown the peg-board keys are off; keep pressing V to get back. If a case fails to load you are put back on the board and the reason is in the Console.
- Play mode opens `ws://localhost:8765`. Only one program can hold that port: stop `tools/replay_server.py` or a second editor first. If the port is taken the Console shows one error and the session goes to the file only.
- **Input:** scripts use the legacy `UnityEngine.Input` API. The committed setting is Active Input Handling = Input Manager (Old). Do not switch it to the new Input System alone.
- Physics is Unity built-in (no iMSTK). Telemetry `force` is `null`.
- **Instruments stop at solid things.** The tip (a 1 mm sphere) stops at organs that are not tubes and at fixed props (peg board, pegs, table), and slides along them. The shaft (a 2.5 mm capsule behind the jaws, blades or rod) also stays out of loose rings; against organs the first 10 mm behind the working end may press in, as tissue gives. Tubes never block (jaws, clips and the hook work on them), nor does what the grasper holds, nor the duodenum while it is drawn see-through (the tip still stops on it). A tool that already overlaps something can always move out. `-noTipBlock` on the editor command line turns all of this off. Code: `Assets/Scripts/Runtime/Instruments/TipBlocker.cs`.
- Session files go to `<repo>/sessions/s_<UTC yyyyMMdd_HHmmss>.jsonl`, one per attempt. `-sessionsDir <path>` changes the folder; if it cannot be written the file goes to Unity's `persistentDataPath/sessions` and the Console says so. These files are not git-ignored: do not commit them (C's two `fake_peg` fixtures there are tracked).

## Gallbladder task (chole_cvs), first slice
- From the peg board, with no task running, press **F2**: case_001 opens as the task scene (`-task chole_cvs` on the editor command line does the same). F1 goes back to the peg board.
- The first tool action (closing a jaw, or a hook, scissors or clip action) starts the session. Enter ends it (`task_end`), R restarts, M switches practice/assessed before the start.
- Tools for the active hand: G grasper, H hook, X scissors, C clip applier. `critical_contact:<id>` comes from the energised hook (1.5 mm sphere at the bend) or a grasper jaw closing on a critical structure: anything the bounding boxes of the visible jaw parts pass through from their opening when the press came down to closed (owner A's model jaws while shown, else B's 10 mm blades), so one closure over both tubes writes both. Scissors write `cut:` for the structure under the tip; the clip applier writes `clip_placed:`.
- All eight steps have logic ([docs/chole-steps.md](docs/chole-steps.md)). For `critical_view`: retract the fundus with the left grasper, clear the patches with the hook, then give the right hand its grasper (G), close it on the gallbladder neck and pull toward the patient's right until the view holds for 1 s.
- Ports: each hand's port is placed beside the task camera, on its side of the screen, at the widest spread where no solid organ (liver, or a context organ still shown and not see-through) lies on the straight line to the cystic tubes. So the shafts come in from the edges of the view and never have to cross the liver. If no spot is clear, the fixed offsets in `CholeConfig` are used. `PortsBesideCamera = false` in `CholeConfig` restores the fixed ports.
- The step list comes from `contracts/tasks/chole_cvs.json` (C). Case_002 and case_003 have no cystic duct or artery, so the task refuses them.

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
| R | Restart at once, no confirm. An unfinished session is closed without `task_end` and its file stays. A hand holding the hook or scissors keeps it: press G |
| M | Switch practice/assessed, only while the board says ready (before the first grasp; after a finished task press R first). It sets `mode` in the next session header |
| V | Anatomy view: next case, then back to the peg board (not during a task) |
| Hold T, or hold the MIC button | Push-to-talk. `talk_start` / `talk_end` are written only while a task is running |
| 1 to 9 (also keypad), or click the option | Answer the newest quiz card. `overlay_answer` is written only while a task is running |
| G / H / X | Active hand holds the grasper / hook / scissors (peg board only). Hook: hold left click or Space to energise. Scissors: left click or Space closes and opens the blades. That hand then writes hook or scissors pose lines instead of grasper lines, so leave these alone in a peg attempt you want scored |
| F9 | Replay the newest session in `sessions/` (on a fresh checkout that is one of C's `fake_peg` files; C's `<id>.overlay.jsonl` logs are skipped). During a task, a second F9 within 3 s closes the attempt without `task_end`. In replay: P pause, O restart, `[` `]` speed, J / L back or forward 2 s (Shift: 10 s), F9 exit. A replay records nothing |

The jaws turn yellow when closing would pick an object up. The dark disc on the board is under the tip.

Switches are read from the Unity editor's own command line; opening the project from Unity Hub passes none. To use them, close the project and start the editor from a terminal, then press Play. macOS: `/Applications/Unity/Hub/Editor/6000.3.30f1/Unity.app/Contents/MacOS/Unity -projectPath <repo>/unity -case case_001`. Windows: `"C:\Program Files\Unity\Hub\Editor\6000.3.30f1\Editor\Unity.exe" -projectPath <repo>\unity -case case_001`.

Command-line switches: `-sessionsDir <path>`, `-mode practice|assessed` (lowercase), `-case <case_id>`, `-assetsDir <path>`, `-wsPort <n>` (default 8765), `-replay <path or session_id>` (or `-replay` as the last switch for the newest session), `-replayLoop`, `-noBootstrap` (builds nothing), `-taskLaunch` (accept Contract 4 `task_launch` from the web app and answer each with the reply on the socket; off by default until B and C have tested it together), `-userId <id>` (user_id in the session header until a `task_launch` sets another; default `u_01`), `-site <site_id>` (an operating room around any loaded case: `sites/<site_id>` first, then `assets/environments/<site_id>`, e.g. `-site charite_or`; with A's operating table and the patient's skin; display only, no colliders; its credit is shown at the bottom left), `-overlayDebug` (hand test only: F1 quiz, F2 caption, F3 hint and label, F4 clear, Shift+F4 bad input; it ignores the mode, so not in an assessed attempt or the demo).

## Telemetry (Contract 2 and 4)
- Session files: `sessions/<session_id>.jsonl`, UTF-8, one JSON object per line.
- WebSocket: `ws://localhost:8765`, same lines out, overlay commands in. Loopback only: the client runs on the same machine as Unity. Connect before the first grasp, or you miss that session's header line.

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
