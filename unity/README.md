# Unity project (owner B)

VR surgical rehearsal trainer. **Training only. Not for clinical use.** De-identified scans only; nothing here is used to plan a real patient's care.

## Open
1. Install Unity **6000.3.30f1** (changeset `2fdaaa454674`) from Unity Hub.
2. Unity Hub > Add > Add project from disk > select this `unity` folder.
3. Open `Assets/Scenes/PegTransfer.unity`. Only B commits scenes and `.meta` files.

## Run
- Press Play. The scene holds only a camera and a light: a Bootstrap script builds the peg board, graspers, telemetry and overlay from code at runtime.
- No headset needed: desktop mouse and keyboard fallback.
- **Input:** scripts use the legacy `UnityEngine.Input` API. The committed setting is Active Input Handling = Input Manager (Old). Do not switch it to the new Input System alone.
- Physics is Unity built-in (no iMSTK). Telemetry `force` is `null`.
- Session files go to `<repo>/sessions/`. `-sessionsDir <path>` on the command line changes that.

## Controls (desktop fallback)
| Input | Action |
|---|---|
| Tab (Q = left, E = right) | Switch the active grasper |
| Mouse or arrow keys | Move the tip left/right and up/down |
| W / S or scroll wheel | Move the tip away from / toward the camera |
| Left click or Space | Close/open the jaw (clicks on overlay cards are ignored) |
| Enter | Start the task (the first grasp also starts it) |
| R | Restart. An unfinished session is closed without `task_end` |
| M | Switch practice/assessed, before the start only |
| Hold T | Push-to-talk (`talk_start` / `talk_end`) |
| 1 to 9 | Answer the visible quiz card |

The jaws turn yellow when closing would pick an object up. The dark disc on the board is under the tip.

Command-line switches: `-sessionsDir <path>`, `-mode practice|assessed`, `-noBootstrap`, `-overlayDebug` (F1 to F4 inject sample overlay commands).

## Telemetry (Contract 2 and 4)
- Session files: `sessions/<session_id>.jsonl`, UTF-8, one JSON object per line.
- WebSocket: `ws://localhost:8765`, same lines out, overlay commands in. Loopback only by default.

## Layout
| Path | Holds |
|---|---|
| `Assets/Scripts/Core` | Pure C# (`SurgSim.Core`), no `UnityEngine`: IDs, telemetry line formats, session writer, WebSocket server |
| `Assets/Scripts/Runtime` | Bootstrap, instruments, physics, telemetry wiring |
| `Assets/Scripts/Overlay` | Generic overlay renderer for Contract 4 |
| `cs-tests` | .NET test harness for `Core`, outside `Assets` so Unity ignores it |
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

## Driving the editor from the command line
`com.unity.pipeline` (in `Packages/manifest.json`) lets the Unity CLI start Play mode and run C# in a headless editor. It is an editor tool only and is not part of a build.
```sh
unity run .                     # import and compile headless, exit code 0 = no compile errors
```
`tools/samples/s_20261205_040314.jsonl` was recorded this way: the real scene and physics in Play mode, with the graspers moved by a script instead of a person. It passes `tools/validate_session.py --strict --strict-rate`.
