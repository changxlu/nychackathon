# Task HUD and score panel (namespace `SurgSim.Hud`)

Owner B. Code: `Assets/Scripts/Hud`. Draft (PR 64). Off unless you pass `-hud`, `-score` or `-scoreDemo`; with none of them nothing is created and the app runs as on main. It does not replace the `DesktopInput` OnGUI status line, which stays as it is.

**Desktop only.** Both screens are screen-space uGUI canvases. In a headset they are not drawn (the overlay has a camera-attached mode; these do not).

## What it is

- **Task HUD** (`TaskHud`): a semi-transparent card in the right margin during the peg task. Task name, practice or assessed chip, timer, drops, progress bar, step checklist.
- **Score panel** (`ScorePanel`): a centred modal that shows one score JSON file (the "Score output" block in `AGENTS.md` section 3). With `-score` or `-scoreDemo` it opens **at launch**, over the scene, and stays until Esc, F10, the Close button, or a task starts.

Features come from `docs/ui-reference.md` (step list, timer, counters, report). The look is our own.

## Rules the code keeps (AGENTS.md 2.6)

- The UI computes no score, pass or fail, or entrustment level. `ScorePanel` prints what `ScoreOutput` parsed, verbatim. Numbers print in the shortest round-trip form (`ToString("R")`, invariant culture), so they match the score file.
- A missing, null or wrong-typed field prints `not available`, never 0. Quiz asked and quiz correct are separate rows, each `not available` on its own (C's sample files often have `"correct": null`). A present empty `flags` list reads "None reported"; a missing one reads `not available`.
- Pass, entrustment, assists and quiz sit in the same "Score (simulated)" block.
- Wording says "simulated". Footer: `Simulated training only. Not for clinical use. Not an official certification or assessment.`
- The feedback section is titled "Feedback (from the scorer)": C's scorer writes those lines in code from the metrics.
- Every report read from a file prints the file's full path and `Loaded from a file, not an attempt from this run.` The demo prints `Built-in sample, not an attempt from this run.`
- An orange `SAMPLE DATA, not a real attempt` banner shows for `-scoreDemo` and for any file whose name contains `synthetic` (any case), such as `unity/tools/samples/*_synthetic.score.json`.
- The panel never opens, and closes at once, while `TelemetryHub.TaskRunning` is true. The report stays loaded; F10 brings it back after the task ends.
- The HUD card shows only while the peg task is active and enabled, its board is active in the scene, and the `DesktopInput` that drives it has `ShowHud` on. So it hides in the anatomy view (V hides the board) and during `chole_cvs` (which turns `ShowHud` off), where peg numbers would be wrong. Its timer rounds to tenths, like the `t=` value in the `DesktopInput` status line.

## How to turn it on

Flags are read with `RepoPaths.HasFlag` / `RepoPaths.Arg` (case-insensitive) in `HudBootstrap.Init`, which runs `AfterSceneLoad`. Like the other switches, they reach Unity only when the editor is started from a terminal (see `unity/README.md`).

| Flag | Effect |
|---|---|
| `-hud` | Waits one frame, then polls up to 120 frames for a `PegTransferTask` and adds a `TaskHud` with `PegTransferHudSource`. If none appears, one warning. |
| `-score <path>` | Opens that file in `ScorePanel` at launch. A missing path is shown as text on the panel; a missing file or bad JSON is shown as text with the path. A path that starts with `-` counts as no path. |
| `-scoreDemo` | Opens the embedded fake sample (`s_sample`, round invented numbers) at launch, with the SAMPLE DATA banner. If `-score` is also given, `-score` wins. |

Keys:

| Key | Where | Effect |
|---|---|---|
| F6 | `TaskHud.toggleKey` | Show or hide the HUD card (it still hides on its own outside the peg task). |
| F10 | `ScorePanel.ToggleKey` | Hide the panel, or bring back the last loaded report. Does nothing until a report or error was loaded, or while a task is running. |
| Esc | `ScorePanel.Update` | Close the panel while it is open. |
| Close button | mouse | Same as Esc. |

Both key handlers sit under `#if ENABLE_LEGACY_INPUT_MANAGER`. `ScorePanel` creates an `EventSystem` with `StandaloneInputModule` only when none exists.

**Key choice.** `Runtime/Playback/SessionPlayback.cs` owns F9 and O, and F1 to F4 are the overlay debug and chole keys, so the panel uses F10 and the HUD F6. Nothing else under `Assets` reads F6, F10 or Esc.

**Replay:** during a session replay the card is hidden (SessionPlayback disables `PegTransferTask`). It comes back when the replay ends.

## Layout

- HUD: card 360 wide on a 1920 x 1080 reference canvas, 16 from the right edge, `bandTop` 0.55 to `bandBottom` 0.90 of the height. Canvas sorting order 90, under the overlay (100).
- HUD takes no mouse input: no `GraphicRaycaster`, `raycastTarget` false on every graphic. It fades to `fadedAlpha` (0.22) when an instrument tip is within `tipClearance` (60) of the card.
- Score panel: 940 x 880 on the same reference canvas, sorting order 200, dark backdrop, scrollable body, Close button.
- Both use unscaled time. `ScorePanel` never touches `Time.timeScale`; the sim keeps running while it is open.

## Files

| File | What it does |
|---|---|
| `ITaskHudSource.cs` | Pull interface the HUD reads. Optional `ITaskHudStepStates`, `ITaskHudStepDetail`, and `ITaskHudGate` (when to show). |
| `TaskHud.cs` | The HUD component. Public `Source`, `Visible`, `AutoBindPegTask`, `toggleKey`, band and fade settings. Never throws from `Update`. |
| `PegTransferHudSource.cs` | Reads public members of `PegTransferTask`, its `Board`, `TelemetryHub.TaskTime` and `DesktopInput.ShowHud`. Assists are `-1` (not shown). |
| `ScorePanel.cs` | The modal. `Show`, `ShowFromJson`, `ShowFromFile`, `Hide`. All `ScoreOutput` access is in `ScoreView.From`. |
| `ScoreOutput.cs` | Model and `TryParse` for the score JSON. `Has*` flags tell present from missing. Only `schema_version` 1 is accepted. |
| `MiniJson.cs` | Small strict JSON parser used by `ScoreOutput`. Depth 64, 1 MB. Errors carry line and column. |
| `HudBootstrap.cs` | Flag handling and the demo JSON. Also declares the internal `HudBootstrapRunner` component (coroutine host). |

No code outside this folder is edited. `HudBootstrap` self-installs with `RuntimeInitializeOnLoadMethod`, like `PlaybackInstaller`. The project has no `.asmdef`, so a compile error here would stop Play for every owner: run the type-check below before any change lands.

## Limits and what is untested

- **Nothing was run in Unity.** Unverified: the band and fade, scrolling, text wrapping in the panel, the Close button, the mouse wheel, Esc, F6, F10, and whether `HudBootstrapRunner` attaches from a file of another name.
- The score panel never opens by itself at task end. It opens only from a flag at launch, or from code that calls `ShowFromFile`.
- While the panel is open, keys, mouse movement and the scroll wheel still reach `DesktopInput` (R restarts the board, scroll moves the tip); only clicks are swallowed. A grasp with Space still works, starts the task, and so closes the panel.
- The HUD works for the peg task only. There is no HUD for `chole_cvs`, which draws its own text.
- `ScoreOutput` accepts only `schema_version` 1.

## Open review findings (unfixed)

From three reviewers of an earlier snapshot; line numbers drift. Fixed since: the F9 clash (now F10), number rounding (now round-trip), flags and feedback notes, the unguarded F6 key, and every finding about the removed feed source.

- [low] `TaskHud.BindRows`: the current row's dot colour is rewritten every frame (sine pulse), so the HUD canvas rebuilds each frame during a task.
- [low] `TaskHud.ScanTools`: `FindObjectsByType<MonoBehaviour>()` every 2 s allocates an array of every behaviour in the scene.
- [low] `PegTransferHudSource.GetStepDetail`: the one-entry cache alternates between two steps during `transfer_back`, allocating two strings per poll.
- [low] `ScorePanel`: IMGUI text (DesktopInput, InstrumentRack, CaseView) draws over the panel's left side.
- [low] `ScorePanel`: value cells repeat their row label ("Assists used | Assists used: 1").
- [low] `ScorePanel`: fixed 880 height is cut off on very wide windows (32:9); Esc still closes it.
- [low] `HudBootstrap.TryStartHud`: an existing `TaskHud` with a null `Source` counts as done, leaving the HUD empty.
- [low] `HudBootstrapRunner` is declared in `HudBootstrap.cs`. `AddComponent<T>()` from code should work; to be confirmed in Unity.

## How to typecheck

From `unity/`:

```
./cs-tests/typecheck.sh            # player-like
./cs-tests/typecheck.sh --editor   # also UNITY_EDITOR, as Play mode compiles
```

It compiles every `.cs` under `Assets/Scripts` as one assembly against the installed editor's assemblies. Needs `dotnet` and `python3`; Unity is not opened. Editor path: `UNITY_APP`, default `/Applications/Unity/Hub/Editor/6000.3.30f1/Unity.app`.
