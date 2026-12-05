# Unity project (owner B)

VR surgical rehearsal trainer. **Training only. Not for clinical use.** De-identified scans only; nothing here is used to plan a real patient's care.

## Open
1. Install Unity **6000.3.30f1** (changeset `2fdaaa454674`) from Unity Hub.
2. Unity Hub > Add > Add project from disk > select this `unity` folder.
3. First open generates `Library/`, `ProjectSettings/*.asset` and `.meta` files. Only B commits scenes and `.meta` files.

## Run
- Press Play in the empty default scene. There is no saved scene: a Bootstrap script builds the whole scene from code at runtime.
- No headset needed: desktop mouse and keyboard fallback.
- **Input:** scripts use the legacy `UnityEngine.Input` API. Edit > Project Settings > Player > Other Settings > Active Input Handling must be **Both** or **Input Manager (Old)**. Unity restarts the editor when this changes.
- Physics is Unity built-in (no iMSTK). Telemetry `force` is `null`.

## Controls
TBD.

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

## Tests for Core (no Unity needed)
Needs the .NET SDK (`brew install dotnet`) and Python `websockets`.
```sh
cd cs-tests
dotnet build NetStandard        # same sources against netstandard2.1, C# 9, warnings as errors
dotnet run --project Tests      # line formats, IDs, SessionWriter, WsServer lifecycle
python3 ws_test.py              # real WebSocket client against WsServer
```
