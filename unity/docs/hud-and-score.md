# Task HUD and score panel (namespace `SurgSim.Hud`)

Owner B. Code: `Assets/Scripts/Hud`. Nothing here is turned on by default.

## What it is

Two generic screens, built from code with uGUI like `OverlayRenderer`:

- **Task HUD** (`TaskHud`): a semi-transparent card in the right margin during a task. Task name, practice or assessed chip, timer, drops, assists (only if the source reports them), progress bar, step checklist.
- **Score panel** (`ScorePanel`): a centred modal that shows one score JSON file ("Score output" block in `AGENTS.md` section 3) after a task.

Why: customizability, data not code where it applies. Steps come from the task file, scores come from C's scorer file, and tasks plug in through small interfaces. A new task (`chole_cvs`) needs no UI code change.

Features come from `docs/ui-reference.md` (step list, timer, counters, immediate report). The look is our own.

## Rules the code keeps (AGENTS.md 2.6)

- The UI computes no score, pass or fail, or entrustment level. `ScorePanel` prints what `ScoreOutput` parsed, verbatim. Numbers print in the shortest round-trip form (`ToString("R")`, invariant culture), with no rounding, so they match the score file.
- A missing, null or wrong-typed field prints `not available`, never 0 (this includes `flags`: a present empty list reads "None reported", a missing one reads `not available`).
- Assists, entrustment and pass sit in the same "Score (simulated)" block.
- Wording says "simulated". Footer: `Simulated training only. Not for clinical use. Not an official certification or assessment.`
- Mode is shown on both screens (`PRACTICE`, `ASSESSED`, or `MODE N/A`).
- Sample data carries an orange banner: `SAMPLE DATA, not a real attempt`.
- The feedback section is titled "Feedback (AI-written from the computed metrics)".

## How to turn it on

Flags are read with `RepoPaths.HasFlag` / `RepoPaths.Arg` (case-insensitive) in `HudBootstrap.Init`, which runs `AfterSceneLoad`. With none of the three flags, `Init` returns at once and nothing is created.

| Flag | Effect |
|---|---|
| `-hud` | Waits one frame, then polls up to 120 frames for a `PegTransferTask`. Adds a `TaskHud` with `PegTransferHudSource`. If none appears, one warning. |
| `-score <path>` | Reads that file and shows it in `ScorePanel`. A missing path, missing file or bad JSON is shown as text on the panel. A path that starts with `-` counts as no path. |
| `-scoreDemo` | Shows the embedded fake sample (`s_sample`, round invented numbers) with the SAMPLE DATA banner. If `-score` is also given, `-score` wins. |

Keys:

| Key | Where | Effect |
|---|---|---|
| F6 | `TaskHud.toggleKey` | Show or hide the HUD. |
| F10 | `ScorePanel.Update` | Hide the panel, or bring back the last loaded report. Does nothing until a report or error was loaded. Key is `ScorePanel.ToggleKey`. |
| Esc | `ScorePanel.Update` | Close the panel while it is open. |
| Close button | mouse | Same as Esc. |

Both key handlers sit under `#if ENABLE_LEGACY_INPUT_MANAGER`. `ScorePanel` creates an `EventSystem` with `StandaloneInputModule` only when none exists.

**Key choice: F10.** `Runtime/Playback/SessionPlayback.cs` owns F9 (toggle replay) and O (restart replay) and is installed in every run, so the score panel uses F10, which nothing else in `Assets/Scripts` reads. F6 and Esc have no conflict (F1 to F4 are the overlay debug keys).

**Replay:** during a session replay the HUD still shows the live `PegTransferTask` state (idle, 0 s); it does not follow the replay.

## Layout

- HUD: card 360 wide on a 1920 x 1080 reference canvas, 16 from the right edge, `bandTop` 0.55 to `bandBottom` 0.90 of the height (public fields, can be changed on the component). Canvas sorting order 90, under the overlay (100), so overlay cards win any overlap.
- HUD takes no mouse input: no `GraphicRaycaster`, `raycastTarget` false on every graphic.
- HUD fades to `fadedAlpha` (0.22) when an instrument tip is within `tipClearance` (60) of the card. Tips are found through `ITelemetryTool` (rescanned every 2 s) and projected with the main camera.
- More steps than fit in the band: the list scrolls to keep the current step in view.
- Score panel: 940 x 880 on the same reference canvas, sorting order 200, dark backdrop, scrollable body, Close button. It is meant to appear after a task, so it may cover the field.
- Both use unscaled time. `ScorePanel` never touches `Time.timeScale`; the sim keeps running while it is open.
- The panel does not draw its own "Not for clinical use" at the bottom-left. The footer line sits inside the modal.

## Files

| File | What it does |
|---|---|
| `ITaskHudSource.cs` | Pull interface the HUD reads (task id, mode, steps, current step, running, done, elapsed, drops, assists). Also optional `ITaskHudStepStates` and `ITaskHudStepDetail`. |
| `TaskHud.cs` | The HUD component. Public `Source`, `Visible`, `AutoBindPegTask`, `toggleKey`, band and fade settings. Never throws from `Update`. |
| `PegTransferHudSource.cs` | Reads the public members of `PegTransferTask` (Mode, Current, Drops, Steps, Board counts) and `TelemetryHub.TaskTime`. Assists are `-1`. Pegs seated show as `seated/total`. |
| `TaskHudFeed.cs` | Static push feed: `TaskHudFeed.Publish(evt, tool)` raises `EventPublished`. A throwing listener cannot stop the others. |
| `FeedHudSource.cs` | HUD source driven by the feed, for any task. Follows `task_start`, `step_complete:<step>`, `drop`, `task_end`. Ignores other events and unknown step names (one warning). `Reset()`, `SetAssists(n)`, `Dispose()`. |
| `TaskStepsFile.cs` | Reads `steps` (and optional `task_id`) from `contracts/tasks/<task_id>.json`, read only. Missing file returns false quietly. Rejects unsafe ids, files over 1 MB, more than 64 steps, empty or repeated names, and a mismatching `task_id`. |
| `ScorePanel.cs` | The modal. `Show`, `ShowFromJson`, `ShowFromFile`, `Hide`. All `ScoreOutput` access is in `ScoreView.From`. |
| `ScoreOutput.cs` | Model and `TryParse` for the score output JSON. `Has*` flags tell present from missing. Only `schema_version` 1 is accepted. Has `SelfCheck(out string)`. |
| `MiniJson.cs` | Small strict JSON parser used by `ScoreOutput`. Limits: depth 64, 1 MB of UTF-8. Errors carry line and column. Has `SelfCheck(out string)`. |
| `HudBootstrap.cs` | Flag handling for `-hud`, `-score`, `-scoreDemo` and the demo JSON. |

## How it plugs in with no edits to existing files

- `HudBootstrap` self-installs with `RuntimeInitializeOnLoadMethod`, the same trick as `PlaybackInstaller`. `Bootstrap.cs` is not touched.
- `PegTransferHudSource` uses public members of `PegTransferTask` and `TelemetryHub` only.
- Steps for the peg task come from `PegTransferTask.Steps`, which that class already loads from the task file.
- Score files are plain files on disk, so no code path from the scorer is needed yet.

What this means today:

- `-hud` works for the peg task only. `FeedHudSource` and `TaskStepsFile` are not used by any installed code path. `FeedHudSource` gets nothing until the hooks below are added.
- The score panel never opens by itself at task end. It opens from a flag, or from code that calls `AddComponent<ScorePanel>()` and `ShowFromFile`.

## Hooks someone with write access could add later

These are not applied. Line numbers refer to `Runtime/TelemetryHub.cs` in this worktree and will drift.

**1. Feed the HUD from telemetry** (makes `FeedHudSource` work for any task). `task_start` and `task_end` do not go through `LogEvent`, so there are three one-liners.

In `LogEvent`, immediately before `Emit(TelemetryLines.Event(_clock, evt, toolOrNull));` (about line 221), so only accepted events reach the feed:

```csharp
SurgSim.Hud.TaskHudFeed.Publish(evt, toolOrNull);
```

In `BeginTask`, right after `Emit(TelemetryLines.Event(0.0, Ids.TaskStart, null));` (about line 143):

```csharp
SurgSim.Hud.TaskHudFeed.Publish(Ids.TaskStart, null);
```

In `EndTask`, right after `Emit(TelemetryLines.Event(_clock, Ids.TaskEnd, null));` (about line 159):

```csharp
SurgSim.Hud.TaskHudFeed.Publish(Ids.TaskEnd, null);
```

`AbortTask` writes no event. A `FeedHudSource` keeps its state until the next `task_start`, or until you call `Reset()`.

**2. HUD for a task other than the peg task.** After the hooks above, from any bootstrap code:

```csharp
string[] steps;
if (SurgSim.Hud.TaskStepsFile.TryLoadSteps("chole_cvs", out steps))
{
    var go = new GameObject("TaskHud");
    var hud = go.AddComponent<SurgSim.Hud.TaskHud>();
    hud.Source = new SurgSim.Hud.FeedHudSource("chole_cvs", steps, "practice");
}
```

The mode string must be `practice` or `assessed`. Dispose the source when the HUD is destroyed.

**3. Add `-hud` handling to `Bootstrap.Build`** instead of the self-installer. After the `PegTransferTask` is added:

```csharp
if (RepoPaths.HasFlag("-hud"))
{
    var hud = new GameObject("TaskHud").AddComponent<SurgSim.Hud.TaskHud>();
    hud.Source = new SurgSim.Hud.PegTransferHudSource(task);
}
```

`HudBootstrap` skips adding a second HUD if a `TaskHud` already exists, so the two can coexist.

**4. Show the report when a task ends.** Where C's scorer output path is known (the path is not decided in `AGENTS.md`; this is only the call shape):

```csharp
var panel = Object.FindAnyObjectByType<SurgSim.Hud.ScorePanel>();
if (panel == null) panel = new GameObject("ScorePanel").AddComponent<SurgSim.Hud.ScorePanel>();
panel.ShowFromFile(scoreJsonPath);   // false for a real attempt; ShowFromJson(json, true) marks sample data
```

**5. Move the score key.** Change `ScorePanel.ToggleKey` if F10 is needed elsewhere.

## Limits and what is untested

- **Nothing was run in Unity.** All of these are unverified visually or in Play mode: the 55 to 90 percent band, tip fade (needs a `MainCamera`-tagged camera), scrolling of long step lists, `VerticalLayoutGroup` text wrapping and the manual scrollbar in the panel, the Close button, mouse wheel, Esc and F10.
- `-scoreDemo` JSON was only checked as valid JSON, not run through `ScoreOutput.TryParse`. `-score` with a real file from C's scorer was not tried, and no such file exists in the repo yet.
- `SelfCheck` in `MiniJson` and `ScoreOutput` is not called by anything: `cs-tests/Tests/Program.cs` does not reference the Hud folder, and `mono-tests.sh` compiles Core only. They can be run by hand from a script, not from the harness.
- `-hud` follows only `PegTransferTask`. If the task object is destroyed, the source returns idle values.
- `FeedHudSource` does not know about `critical_contact`, `clip_placed`, `cut` or the talk events. The HUD shows only steps, time, drops and (when reported) assists.
- `FeedHudSource` assists stay `-1` (not shown) unless a caller uses `SetAssists`. Assist counts come from C's side, not from the closed event list.
- `TaskStepsFile` is stricter than Contract 3: repeated step names or a different `task_id` make it return false. That is deliberate because `step_complete:<step>` finds a step by name.
- Time for `FeedHudSource` is `Time.unscaledTimeAsDouble` at the moment the event arrives, so it can differ by a frame from the session file's `t`. `PegTransferHudSource` uses the hub clock and matches the file.
- `ScorePanel` shows the pass flag and entrustment level only as given by the scorer. The panel has no pass line or target values, since those come from task files owned by C.
- `ScoreOutput` accepts only `schema_version` 1. A bump needs a change in `ScoreOutput.TryParse` and `ScoreView.From`.

## How to typecheck

From `unity/`:

```
./cs-tests/typecheck.sh                  # player-like
./cs-tests/typecheck.sh --editor         # also UNITY_EDITOR, as Play mode compiles
./cs-tests/typecheck.sh --all-modules    # reference every engine module
```

It compiles every `.cs` under `Assets/Scripts` as one assembly with Unity's own assemblies, C# 9, netstandard 2.1. Needs `dotnet` and `python3`. Unity is not opened. Editor path: `UNITY_APP`, default `/Applications/Unity/Hub/Editor/6000.3.30f1/Unity.app`.

Defines used (from `cs-tests/UnityTypecheck/typecheck.py`): all `UNITY_x_y_OR_NEWER` up to 6000.3, `UNITY_6000`, `UNITY_6000_3`, `UNITY_6000_3_30`, `UNITY_STANDALONE`, `UNITY_STANDALONE_OSX`, `UNITY_64`, `ENABLE_MONO`, `ENABLE_LEGACY_INPUT_MANAGER`, `NET_STANDARD`, `NET_STANDARD_2_0`, `NET_STANDARD_2_1`, `NETSTANDARD`, `NETSTANDARD2_1`, `CSHARP_7_OR_LATER`, `CSHARP_7_3_OR_NEWER`, `UNITY_ASSERTIONS`, `DEBUG`, `TRACE`. `--editor` adds `UNITY_EDITOR`, `UNITY_EDITOR_64`, `UNITY_EDITOR_OSX`. `UnityEngine.UI` is built from the editor's bundled package source.

Result in this worktree: exit 1 with two errors, both `Runtime/CaseLoader.cs` (`GLTFast` and `GltfImport` not found). That is the known false error until the project is opened once in Unity, so `Library/ScriptAssemblies` exists. No line mentions `Assets/Scripts/Hud`. Caveat: a missing-type error of that kind can stop the compiler before it reports errors inside method bodies, in every file. The unit judges rebuilt the sandbox with a GLTFast stub and got 0 errors in plain, `--editor` and `--all-modules` runs; that was not repeated for this document.

## WIP status and open review findings (unfixed)

Status when the build was stopped: all files installed, `cs-tests/typecheck.sh` clean except the two known GLTFast errors in `CaseLoader.cs` (the `--editor` variant was not completed). Three independent reviewers (runtime, rules, integration) reported the findings below. The fixer and the final skeptic never ran, so **none of these are fixed**. Two promised guards are also open: the task HUD should not redraw the timer and drops that `DesktopInput` already draws (make them off by default), and main must agree before this replaces its OnGUI HUD. The score panel toggle is already F10 in the code; F9 belongs to SessionPlayback. The F9 findings below were raised against an earlier snapshot, so check them against the current code.

- [runtime, medium] `ScorePanel.cs`:171: F9 clashes with SessionPlayback.ToggleKey (F9, tracked on main, installed on every run). One press reaches both scripts. With a score loaded (-score or -scoreDemo), F9 to hide or reshow the panel also runs replay: PlayLatest hides the peg objects and the ghost takes over the scene. If a live task is running, it shows the 'press F9 again to abort' message. The task brief called F9 free, but it is not. The author's own doc admits this clash is untested. Fix: Move the score key. Change KeyCode.F9 in ScorePanel.Update to a free key (F10 has no other user in Assets/Scripts) and update the doc, the 'Close (Esc)' hint, and the class comment.
- [runtime, medium] `ScorePanel.cs`:589: FormatNumber rounds every metric to 2 decimals (ToString("0.##")), so the panel does not show the scorer's number verbatim. AGENTS.md 2.6 requires every number be shown as computed, and the ScoreOutput header says 'copied verbatim'. Example: path_m 1.8449 shows as 1.84, and time_s 52.126 shows as 52.13. A program director comparing the panel against the score JSON sees different numbers. The zero guard only covers values that round to 0. Fix: Show the shortest round-trip form: d.ToString("R", CultureInfo.InvariantCulture), or "G17" trimmed. Drop the 0.## rounding. If rounding is wanted for readability, show the exact value in a second column or tooltip.
- [runtime, low] `TaskHud.cs`:469: BindRows writes row.dot.color every frame because 'pulse' (a sine of unscaledTime) changes each frame. The current row's dot is dirty every frame, so the HUD canvas rebuilds its batch every frame while a task is running. Several other per-row color writes also change during fades. It is a small cost, but it is constant for the whole task, and it adds to frame time in VR. Fix: Quantise the pulse (for example round it to 1/16) or update the pulse at about 15 Hz, and only write row colors when the value differs from the last one written.
- [runtime, low] `TaskHud.cs`:512: ScanTools calls FindObjectsByType<MonoBehaviour>() every 2 s (line 484) only to find ITelemetryTool objects. It allocates an array of every MonoBehaviour in the scene each time, a periodic GC hitch. A tool created after a scan is also missed for up to 2 s, so the tip fade can lag. Fix: Find the concrete tool base type (for example FindObjectsByType<InstrumentBase>) or use the tool list TelemetryHub already holds. Alternatively rescan at 5 s or more, or only when the HUD becomes visible.
- [runtime, low] `FeedHudSource.cs`:36: FeedHudSource subscribes to the static TaskHudFeed.EventPublished in its constructor and unsubscribes only in Dispose. TaskHud never calls Dispose. It does not do so when Source is replaced, when the component is destroyed, or when HudBootstrap swaps sources. A replaced or destroyed HUD leaves a live listener holding the old source, and several sources keep processing every event (a leak, and extra work per event). A scene reload with domain reload off is covered by ResetStatics, but nothing else covers it. Fix: Add OnDestroy to TaskHud that disposes the Source if it is IDisposable. Disposing the previous Source when it is reassigned would need Source turned into a property. Also state in the docs who owns the source's lifetime.
- [runtime, low] `PegTransferHudSource.cs`:117: The detail cache holds one (a, total) pair. TaskHud polls GetStepDetail for every step every 100 ms. In TransferBack, step 0 is done (a = total) and step 1 is current (a = pegs on the left), so the key alternates between the two. Two strings are allocated per poll, about 20 per second for the whole transfer_back phase, despite the 'must not allocate' contract in ITaskHudSource. Fix: Keep a small per-index cache, for example a string[2] and an int[2], or a static table of "n/total" strings built once.
- [runtime, low] `ScorePanel.cs`:304: The modal's backdrop and panel are a uGUI canvas (sorting 200). The existing IMGUI labels draw above every canvas, including DesktopInput (top-left), InstrumentRack (x=10, y=height/2, width up to W/2-230), CaseView and the replay HUD. Their text overlaps the left part of the centred 940-wide panel and reads through the dim backdrop, which hurts legibility of the score report. The backdrop also blocks clicks only through IsPointerOverGameObject, so instruments still follow the mouse behind it. Fix: Accept it as cosmetic, or have ScorePanel's modal be the only owner of the screen by hiding those components while it is open. The latter would mean editing existing files, so note the overlap in the doc and leave it.
- [runtime, low] `TaskHud.cs`:188: Input.GetKeyDown is called without the #if ENABLE_LEGACY_INPUT_MANAGER guard that ScorePanel uses. If the project is ever set to Input System only, this throws every frame. The try/catch turns that into one warning, but the HUD then never ticks and stays blank. The two files treat the same risk differently. Fix: Wrap the key check in the same #if ENABLE_LEGACY_INPUT_MANAGER, or read the key in a small helper.
- [rules, medium] `ScorePanel.cs`:171: F9 clashes with SessionPlayback. Runtime/Playback/SessionPlayback.cs line 50 sets ToggleKey = KeyCode.F9, and PlaybackInstaller adds that component in every run. One F9 press reaches both scripts. Fix: Move the score key to a free key, for example KeyCode.F10 (nothing in the tree uses F10 to F12). Change line 171 and the docs/hud-and-score.md key table. If the brief really needs F9, ask the owner of SessionPlayback to move the replay key instead. Do not leave both on F9.
- [rules, medium] `ScorePanel.cs`:590: The panel does not show numbers verbatim, which AGENTS.md 2.6 and the lane brief require. FormatNumber uses ToString("0.##"), so it rounds. docs/hud-and-score.md line 19 even documents the two-decimal rounding, while line 18 of the same file says 'verbatim'. Fix: Print the parsed double with ToString("R", CultureInfo.InvariantCulture), which gives the shortest string that round-trips. 52.1 still prints as 52.1 and 52.137 as 52.137. Keep the NaN/Infinity guard and drop the G2 special case. Update the doc sentence.
- [rules, low] `FeedHudSource.cs`:88: Reset() is documented as returning to the idle state and BeginRun calls it on every task_start, but it never clears assists. Once SetAssists(n) has been called, the old attempt's count stays at n. The HUD then shows 'Assists n' beside the new attempt's timer until the caller overwrites it. That is a stale number next to a new score, against the 2.6 assists rule. Fix: Add 'assists = -1;' to Reset(). The caller then has to call SetAssists again for each attempt, and that should be stated in the doc comment.
- [rules, low] `ScorePanel.cs`:240: Row labels repeat the value text. The rows read 'Assists used | Assists used: 2' and 'Entrustment | Simulated entrustment level: 2' (value strings at lines 549 to 554, rows at lines 241 and 242). This is noisy but not wrong. The 'Simulated' wording sits only in the value column. Fix: Make the value just the number ('2'). Keep the row labels 'Assists used' and 'Entrustment level (simulated)'. For the result row, keep the '(simulated)' suffix.
- [rules, low] `ScorePanel.cs`:98: The panel height is a fixed 880 reference units. With CanvasScaler match 0.5, a very wide window (for example 32:9, 3840x1080) gives a canvas only about 764 units tall. The top (banner and title) and the Close button at the bottom are then pushed off screen. A normal 16:9 or 21:9 window is fine. Fix: Anchor the panel to the canvas with margins (anchorMin 0.5,0.05 and anchorMax 0.5,0.95, width 940), or clamp sizeDelta.y to canvasRect.height minus 60 in Present().
- [rules, low] `TaskHud.cs`:512: ScanTools calls FindObjectsByType<MonoBehaviour>() every 2 s. That returns every MonoBehaviour in the scene, including each uGUI Text and Image from the overlay, the HUD and the score panel. It allocates a large array each time, which goes against the 'avoid allocations' rule. It is not per frame. Fix: Use FindObjectsByType<Grasper>() (or the other concrete tool types), or rescan only when a tool is not found. A cheaper option is to rescan every 10 s, or only once the tool list is empty.
- [integration, medium] `ScorePanel.cs`:171: F9 clashes with SessionPlayback. SessionPlayback.ToggleKey is F9 (Runtime/Playback/SessionPlayback.cs:50, handled at line 107) and PlaybackInstaller adds it on every run. A single F9 press reaches both scripts. Concrete case: the peg task finishes (TaskRunning is false), the user presses F9 to bring the score panel back, and SessionPlayback also runs PlayLatest(). It replays the session just recorded, disables DesktopInput, PegTransferTask and CaseView, and hides the live tools while the panel opens. The brief did not list F9 as taken, and the lane docs only note the clash as untested. Fix: Move ScorePanel off F9 to a key that nothing else reads. Make it a public KeyCode field defaulting to F10, or F5 or F11 (a bare F-key may have platform meaning), and update docs/hud-and-score.md. ScorePanel cannot suppress the other script's F9 handler, so changing the key is the only fix inside this lane.
- [integration, medium] `ScorePanel.cs`:249: The Flags section ignores ScoreOutput.HasFlags. ScoreView.From copies only Flags.Count, so a score file with no "flags" field, or a wrong-typed one, renders "None reported". That asserts the scorer found no flags, which breaks the rule that a missing field shows as "not available" (AGENTS.md 2.6; the same rule is claimed in the file header and docs). The Feedback section has the opposite flaw: a present but empty array is shown as "not available". Fix: Add FlagsNote and FeedbackNote strings to ScoreView, set in From from s.HasFlags and s.HasFeedback. Missing gives "not available". Present and empty gives "None reported" (flags) or "No feedback was provided" (feedback). Render the notes at lines 250 and 254 instead of the Count == 0 checks.
- [integration, low] `HudBootstrap.cs`:121: HudBootstrapRunner is a MonoBehaviour declared in a file named HudBootstrap.cs. Every other MonoBehaviour in the repo sits in a file with the same name, and Unity's Editor can refuse to add scripts from mismatched files. If AddComponent<HudBootstrapRunner>() fails or returns null, runner.StartCoroutine at line 57 throws, the catch logs one warning, and -hud, -score and -scoreDemo silently do nothing (started is already true). I could not confirm this without running Unity; the risk is cheap to remove. Fix: Move HudBootstrapRunner into its own file HudBootstrapRunner.cs (with a .meta) and keep it internal.
- [integration, low] `ScorePanel.cs`:304: While the modal is open, the backdrop swallows mouse clicks but not keys or the wheel. DesktopInput.cs:88 adds Input.mouseScrollDelta.y to the active tool's z without checking PointerOverUi, so scrolling the report's list also pushes the grasper depth. Enter, R, Space, Tab, Q, E and the arrow keys still drive or restart the task behind the dimmed panel. R calls Task.Restart(), which resets the board under the report. Fix: A fix inside this lane is not possible. Note it for the owner of DesktopInput: gate the scroll line with !PointerOverUi() and optionally skip keys while a ScorePanel is visible. Otherwise document it as known.
- [integration, low] `HudBootstrap.cs`:76: TryStartHud returns true whenever any TaskHud exists, even one whose Source is null. With -hud, a TaskHud added elsewhere without a Source (and AutoBindPegTask false) leaves the HUD permanently empty and no warning is logged. Fix: Fetch the existing TaskHud. If its Source is null, set Source = new PegTransferHudSource(task) before returning true.
- [integration, low] `FeedHudSource.cs`:103: The documented hook set misses aborts. TelemetryHub.AbortTask writes no event, so with FeedHudSource wired through TaskHudFeed, pressing R mid-task leaves the HUD at "In progress" with the timer still running and old ticks showing until the next task_start. PegTransferHudSource does not have this problem, because it reads PegTransferTask.Current. The brief forbids inventing an event name, so a fake abort event is not an option. Fix: Add a separate TaskHudFeed.Abort() that raises a second static event (not a telemetry event), have FeedHudSource subscribe and call Reset(), and document a one-line hook inside TelemetryHub.AbortTask or CloseSession. Alternatively list calling Reset() from the task's Restart in the hooks section of docs/hud-and-score.md.
- [integration, low] `ScorePanel.cs`:559: FormatNumber rounds to 2 decimals ("0.##"), so the panel does not show scorer numbers exactly as written. A scorer value of 52.126 prints 52.13. The brief and the file header say verbatim. An insurer comparing the panel with the score JSON would see a mismatch. Fix: Print doubles with the shortest round-trip form (ToString("R", InvariantCulture)), or state in the doc that the display rounds to 2 decimals and the JSON is authoritative.
- [integration, low] `HudBootstrap.cs`:130: The brief says the score panel appears only after a task ends, but nothing opens it at task end. It opens only at startup via -score or -scoreDemo (covering the whole scene, with the sim running behind it) or via F9 once content is loaded. The immediate post-task report does not happen with the default wiring. The docs state this, but it is a gap against the brief. Fix: Optional, flag-gated: add -scoreWatch <dir> that polls for a new score JSON and calls ShowFromFile when the peg task reaches Phase.Done. Otherwise keep the docs note.
- [integration, low] `TaskHud.cs`:532: Both TaskHud and ScorePanel use ScreenSpaceOverlay canvases only. OverlayRenderer has a CameraAttachedWorldSpace mode for the headset, and the XR lane switches to it. On the tethered headset the HUD and score panel are not visible, although the overlay cards are. Fix: Note it as desktop-only in the docs, or have the XR lane put these canvases in camera-attached world space as the overlay does.
- [integration, low] `ScorePanel.cs`:98: The panel is a fixed 940x880 on a 1920x1080 reference with MatchWidthOrHeight 0.5. On very wide windows such as 5120x1440, the canvas height shrinks to about 763 units, so the 880-tall panel is cut off top and bottom. The Close button is in the bottom part and goes off-screen; Esc still works. Fix: Clamp the height: panelRt.sizeDelta.y = Mathf.Min(PanelH, canvasHeight - 40) in Present, or anchor the panel with 20-unit margins and let the scroll area flex.

