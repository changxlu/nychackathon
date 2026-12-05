# Controls map: keyboard and mouse in B's Unity app

Reviewed by AI agents in reviewer roles (surgeon, product design). Not a clinician sign-off. Not for clinical use. The roles are not real people. Code references are to commit f507f4c (main when written) unless stated.

Lens (a role an AI agent took): product design (learner experience, demo readiness). Built from code only. Nothing was run in Unity. This version re-bases the a3fa0a5 draft on f507f4c: every line reference re-read, chole and camera keys added, K2, K4, K9, K13 and K15 marked fixed, K22 to K24 added.

**Status on main ffee2b9 (checked 02:45, 5 Dec):**

- Line numbers in this doc stay at f507f4c. Only the items below changed on ffee2b9.
- No key, mouse button or help text changed, and no key was added. Two input files changed: `Grasper.cs` and `CholeHud.cs`. Every row in section 3 still holds.
- `Grasper.cs` (owner A's tool model hook): line numbers moved, behaviour did not. `:28` is now `:32`, `:155-179` is `:178-202`, `:160-161` is `:183-184`, `:164` is `:187`. This touches the "Left click" and "First tool action" rows and K4.
- `CholeHud.cs`: after `:64` a new line, shown in both modes, lists the context organs chole hides from the camera. The chole help block is one line longer. The key lines `:26-27` and the clamp `:41` are unchanged, so the section 6 drop-in still applies.
- K18 and change 13: `edu/README.md:76` is now `:78`, and `:130-139` is `:132-141`. C's voice page is still removed for a rebuild (`:47`). K18 still holds: each T tap in a running task writes `talk_start`, and `score.py` counts each one as an assist.
- K7, K15, K23: `edu/attending/engine.py:118` is now `:131`, and `:208` is `:221`. The practice-only card gate and the assessed controls and safety filter are unchanged. New: a question about the score or result gets a fixed reply in every mode. The K23 controls answer is unchanged.
- K22: the new `Chole/ContextOrganClearance.cs` hides context organs that block the chole camera. It does not move the camera. The peg-board finding is unchanged, and chole stays out of scope.
- No Verify step uses a changed file. They are still untested.
- Every other finding (K1 to K24, "Checked, not a conflict", changes 1 to 23) was re-checked against ffee2b9 and still holds.

## 1. Scope and method

- Checkout `out`. Code read with `git show f507f4c:<path>` (copies in `<scratch>/controls-map-edit/f507/`). `git merge-base --is-ancestor f507f4c origin/main` is true. Paths are relative to the repo root. Short names below are under `unity/Assets/Scripts/Runtime/` (and its `Chole/`, `Instruments/`, `Playback/`, `Vr/`) or `unity/Assets/Scripts/Overlay/`.
- Input sites: `grep -rlnE "Input\.|GetKey|GetMouseButton|KeyCode|OnGUI|mouseScrollDelta|Cursor\." unity/Assets/Scripts` on that copy. Read in full: `DesktopInput.cs`, `ScopeCamera.cs`, `CaseView.cs`, `CholeCvsTask.cs`, `CholeConfig.cs`, `CholeHud.cs`, `InstrumentRack.cs`, `PegTransferTask.cs`, `OverlayDebugKeys.cs`. Read in the parts cited: `OverlayRenderer.cs`, `SessionPlayback.cs`, `PlaybackHud.cs`, `TelemetryHub.cs`, `Grasper.cs`, `Hook.cs`, `Scissors.cs`, `ClipApplier.cs`, `InstrumentBase.cs`, `Bootstrap.cs`, `CaseLoader.cs`. The other grep hits read no key (second grep without `OnGUI`), except `Vr/SimulatedHandSource.cs`, which is not live (section 4).
- Input API: legacy `UnityEngine.Input` only. `unity/ProjectSettings/ProjectSettings.asset:686` is `activeInputHandler: 0`, so the `#if ENABLE_LEGACY_INPUT_MANAGER` blocks at `OverlayRenderer.cs:653` and `OverlayDebugKeys.cs:37` compile in.
- No `Cursor.` call: the OS pointer is never hidden or locked. Unbound for live input on f507f4c: Esc, A, D, F5, F6, F8, F10 to F12 (list of every `KeyCode.` in the copy). The right mouse button is bound: camera pan (`ScopeCamera.cs:27`, `:76`) and, in the anatomy view, focus pan (`CaseView.cs:87-92`). C is bound: clip applier (`ClipApplier.cs:39-40`).
- Newer main: see the ffee2b9 status block under the header. Method: `git diff --stat f507f4c ffee2b9`, and the input grep above gives the same lines at both commits.

## 2. Modes

| Mode | Definition | Gate in code |
|---|---|---|
| Board, idle | Peg board shown, no task running | `DesktopInput` enabled, `PegTransferTask.Current == Idle` (`PegTransferTask.cs:37`) |
| Board, running | Between `task_start` and `task_end` | `TelemetryHub.TaskRunning` (`TelemetryHub.cs:77`) |
| Board, done | Task finished, board shown | `Phase.Done` (`PegTransferTask.cs:205`) |
| Anatomy view (V) | A case replaces the board, view only | `CaseView` hides tools and disables `DesktopInput` (`CaseView.cs:185`, `:219`). "View only: no task" (`:16`) |
| Chole scene (F2) | case_001 as a task scene: idle, running, done | `CholeCvsTask.Active` (`CholeCvsTask.cs:93`), states `:41`. `CaseView.TaskMode` keeps tools and `DesktopInput` on (`CaseView.cs:150-153`, `:219`). Peg task disabled (`CholeCvsTask.cs:321`) |
| Replay | A recorded session plays | `SessionPlayback` disables `DesktopInput`, `PegTransferTask`, `CaseView`, `CholeCvsTask` (`SessionPlayback.cs:73-87`, `:414-429`). Starts only from the peg board (`:310-312`) |

"Board live" means any of the three board modes. "Tools live" means board live or the chole scene. `InstrumentRack` follows `DesktopInput` (`InstrumentRack.cs:217`, `:338`, `:359`). `OverlayRenderer` reads its keys in every mode (`OverlayRenderer.cs:272`). `ScopeCamera` reads its inputs in every mode except while the anatomy view drives the camera (`ScopeCamera.cs:69-72`, `:76`, `:82`); it is not in the replay's disable list, so it also works in replay.

## 3. Controls table

| Key or mouse action | What it does | path:line | Active when |
|---|---|---|---|
| Mouse move | Moves the active tip left/right and up/down. Peg board: 0.22 m per screen height, clamped to x -0.09..0.09, y -0.004..0.10, z -0.06..0.06 m. Chole sets its own box, scale and camera axes | `DesktopInput.cs:122-137`, `:146-150`; box and scale `:34-37`; chole `CholeCvsTask.cs:450-457` | Tools live. No button needed. Ignored when unfocused, on a jump over 300 px (`DesktopInput.cs:126`) and while the right button is held (`:127-128`) |
| Arrow keys | Same two axes, 0.06 m/s | `DesktopInput.cs:134`, `:139-142` | Tools live, also while the right button is held |
| W / S | Tip away from / toward the camera, 0.06 m/s | `DesktopInput.cs:143-144` | Tools live, also while the right button is held |
| Scroll wheel | Tip depth, 4 mm per scroll unit | `DesktopInput.cs:138` | Tools live, not while the right button is held |
| Right drag | Pans the camera, the scene follows the cursor. Sideways up to 0.6 of the focus distance. Never turns the camera. Not logged | `ScopeCamera.cs:27`, `:32`, `:76`, `:94`, `:101-113`, `:134-136`; not telemetry `:21-22` | Board (every phase, assessed included), chole, replay (K22) |
| Right button + scroll | Camera in or out, 0.06 of the focus distance per notch, in up to 0.6, out up to 0.8 | `ScopeCamera.cs:34-38`, `:94`, `:111`, `:137` | Same as right drag |
| Backspace, Home | Camera back to where its owner placed it. Help names Backspace only | `ScopeCamera.cs:28-29`, `:93`, `:116-120`; help `:46` | Same as right drag |
| Scroll wheel | Camera zoom, distance 0.08 to 3 m | `CaseView.cs:94` | Anatomy view |
| Left drag | Orbit, 0.3 degrees per pixel, pitch -85..85 | `CaseView.cs:82-86` | Anatomy view. No pointer-over-UI check (K8) |
| Right drag | Pans the orbit point | `CaseView.cs:87-92` | Anatomy view. No pointer-over-UI check |
| Backspace, Home | Orbit point back to the case centre | `CaseView.cs:93` | Anatomy view |
| Tab | Switch active hand | `DesktopInput.cs:109` | Tools live |
| Q / E | Select left / right hand | `DesktopInput.cs:110-111` | Tools live |
| Left click (pointer not on a card or MIC) | Toggles the active grasper's jaw if it is in the hand. Closing grabs the nearest object within 10 mm | `DesktopInput.cs:155-156`; `Grasper.cs:28`, `:155-179` | Tools live. A grasper swapped out for an instrument does not toggle (`DesktopInput.cs:156`; `Grasper.cs:160-161`) |
| Space | Same as left click, no pointer check | `DesktopInput.cs:156` | Tools live |
| First grasp | Starts the peg task: session file, header, `task_start` | `PegTransferTask.cs:166-169`, `:143-150` | Board idle |
| First tool action | Starts chole: a jaw close or an instrument action | `CholeCvsTask.cs:286-298`; `Grasper.cs:164`; `InstrumentBase.cs:181-185` | Chole idle |
| Enter, keypad Enter | Ends a running chole task, writes `task_end`. No confirm. Unbound on the peg board since f507f4c | `CholeCvsTask.cs:175`, `:243-249`; key `CholeConfig.cs:75` | Chole running |
| R | Peg restart: session closed without `task_end`, graspers and objects reset, idle. A held instrument stays in the hand. No confirm | `DesktopInput.cs:114-117`; `PegTransferTask.cs:153-162` | Board live, every phase |
| R | Chole restart: session aborted (no `task_end`), tools and held instruments home, parts reset. No confirm | `CholeCvsTask.cs:176`, `:263-284` | Chole, every state |
| M | Toggle practice / assessed | Board `DesktopInput.cs:118`, `PegTransferTask.cs:131-135`; chole `CholeCvsTask.cs:174`, `:252-257` | Read in board live and chole; acts in idle only (`PegTransferTask.cs:133`, `CholeCvsTask.cs:254`), silently |
| G | Active hand takes its grasper back | `InstrumentRack.cs:70`, `:340` | Tools live, every phase |
| H / X / C | Active hand takes the hook / scissors / clip applier. Refused (3 s note) if the other hand has it or the grasper holds an object or tissue | `InstrumentRack.cs:54-55`, `:342`; `ClipApplier.cs:39-40`; refusals `InstrumentRack.cs:150`, `:156-162`; note `:203-208`, `:423` | Tools live, every phase (K3) |
| Hold left click or Space, hook held | Energise. `critical_contact:<id>` once per continuous contact with a critical structure. The hook writes no `cut` | `InstrumentRack.cs:384-386`; `Hook.cs:13-16`, `:59-71` | Tools live, active hand. Only the chole scene has anatomy to touch (`InstrumentBase.cs:12-15`) |
| Left click or Space, scissors held | Toggle blades. Closing writes `cut:<id>` for what is between them | `InstrumentRack.cs:385`; `Scissors.cs:11-14`, `:62-73` | Same as hook |
| Left click or Space, clip applier held | Fire. The chole scene decides whether a clip is placed and writes `clip_placed:<id>` | `InstrumentRack.cs:385`; `ClipApplier.cs:11-14`, `:75-80` | Same as hook |
| V | Next view: board, each case in name order, board. Each press loads a case | `CaseView.cs:72-75`, `:99-104`; order `CaseLoader.cs:78-94` | Board idle, board done, anatomy view. Not while loading, running or replaying. Silent when refused |
| V | Leaves chole, then next view | `CholeCvsTask.cs:168`, `:171` | Chole idle or done |
| F2 | Opens chole on case_001 | `CholeCvsTask.cs:151-154`, `:308-374`; key and case `CholeConfig.cs:33`, `:73` | Board idle or done, anatomy view. No session open, no `-overlayDebug`. Silent when refused |
| F1 | Back to the peg board | Anatomy view `CholeCvsTask.cs:155`; chole `:168-170`; key `CholeConfig.cs:74` | Anatomy view; chole idle or done. Nothing on the board. Not with `-overlayDebug` (K24) |
| Hold T | Push-to-talk. LISTENING pill. `talk_start` / `talk_end` | `OverlayRenderer.cs:116`, `:654`, `:675-691`; `TelemetryHub.cs:296-299` | Pill: every mode. Events: a task running only (`TelemetryHub.cs:248-253`) |
| Hold left click on MIC | Same as T. Ends on pointer up or exit | `OverlayRenderer.cs:755-759`, `:770-776` | Same as T |
| 1 to 9, keypad 1 to 9 | Answer the newest unanswered quiz card | `OverlayRenderer.cs:641-647`, `:658-670`, `:588-625` | Every mode while such a card is up, except during an assessed session (`:643`). `overlay_answer` written only while a task runs (`TelemetryHub.cs:305-316`) |
| Left click on a quiz option | Same as the number key | `OverlayRenderer.cs:923-925` | Same as number keys |
| Left click on a quiz, hint or label card | Swallowed: no jaw toggle, no instrument action | `OverlayRenderer.cs:827`, `:904`; `DesktopInput.cs:155`; `InstrumentRack.cs:384-386` | Tools live. Not in the anatomy view (K8) |
| F9 | Idle or done: replay the newest session file. Running: first press warns, a second within 3 s aborts (no `task_end`) and replays. Replaying: exit | `SessionPlayback.cs:60`, `:164-177`; file pick `:635-670`; abort `:411-412` | Once the scene is built. Refused in the anatomy view and chole with a message (`:310-312`), after the abort warning if chole is running (K20) |
| P | Pause / resume. At the end: from 0 | `SessionPlayback.cs:61`, `:188-192` | Replay |
| O | Replay from t = 0 | `SessionPlayback.cs:62`, `:193` | Replay |
| [ / ] | Speed 0.5x, 1x, 2x | `SessionPlayback.cs:63-64`, `:99`, `:194-195` | Replay |
| J / L, Shift + J / L | Back / forward 2 s, with Shift 10 s | `SessionPlayback.cs:65-66`, `:196-198` | Replay |
| Drag time slider | Scrub, keeps pause state | `PlaybackHud.cs:110-112` | Replay |
| F1, F2, F3 | Debug: sample quiz (anchor `cystic_duct`), caption, hint plus label | `OverlayDebugKeys.cs:40-50` | Only with `-overlayDebug` (`Bootstrap.cs:174-175`), then every mode. Quiz and hint refused in an assessed session (`OverlayRenderer.cs:480-486`) |
| F4, Shift + F4 | Debug: clear the four samples; send three bad commands | `OverlayDebugKeys.cs:51-66` | Same |

Launch switches that set control state: `-mode practice|assessed`, `-case <id>`, `-task chole_cvs`, `-overlayDebug`, `-noBootstrap`, `-replay [path or id]`, `-replayLoop` (`unity/README.md:22`, `:55`; `CholeCvsTask.cs:63-67`). `-replay` followed by another switch now means the newest session (`SessionPlayback.cs:155-161`); at a3fa0a5 it read that switch as a file name. The README still describes only `-replay` as the last switch (`unity/README.md:55`).

### Where help is shown today

| Place | Source | Gap |
|---|---|---|
| Top-left, board live | `DesktopInput.cs:27-31`, drawn `:187-190` with `ScopeCamera.HelpText` (`ScopeCamera.cs:46`) | No G/H/X/C, no F9, no F1. Lists V, M and F2 in phases where they are dead (K20). "R: restart" does not say it ends the attempt. Camera line omits Home |
| Left edge, mid height, tools live | `InstrumentRack.cs:403-426` | Only board place G/H/X/C appear. Shown on the peg board too (K3) |
| Top-left, chole | `CholeHud.cs:26-27`, `:64` | No C (clip applier), which the rack line lists. "Enter: end task" with no warning that it ends at once (K5) |
| Top-left, anatomy view | `CaseView.cs:236` | "F1: peg board   F2: chole task" is wrong with `-overlayDebug` (K24) |
| Top-left, replay | `PlaybackHud.cs:128` | Complete for replay |
| MIC label | `OverlayRenderer.cs:755` | "MIC  (hold T)" |
| `unity/README.md:36-49` | Controls table | Enter removed (K2). No camera keys, no F1/F2 in the table (they are at `:22`). `:48` says G/H/X are "peg board only", against `:24` and the code (K3). `:15` says keep pressing V to leave a case; F1 does it (K9). `:32` names orbit and zoom only. `:55` says `-overlayDebug` "ignores the mode" (K15). `InstrumentRack.cs:49` names this table as the clash list |
| `edu/data/quiz/chole_cvs.json:69` | C's FAQ answer | "Press Tab to switch tools" (K23) |

## 4. Conflicts

Verify conventions. None of these steps were run.
- "Play": open `unity/Assets/Scenes/PegTransfer.unity`, press Play (`unity/README.md:9`, `:12`).
- "Launch with X": editor started from a terminal with switch X (`unity/README.md:53`).
- "Chole": from the board with no task running, press F2 (`unity/README.md:22`).
- "Send quiz": from the repo root, `python3 unity/tools/ws_client.py --send-quiz --events-only --duration 30` (flags at `unity/tools/ws_client.py:130-140`).
- "Newest session": `ls -t sessions/*.jsonl | head -1`.

Types: A = one key, two meanings. B = one input reaches two systems. C = works in a mode where it should not, or gives feedback with no effect. D = doc and code disagree.

| # | Sev | Type | What happens | Evidence | Verify | Owner |
|---|---|---|---|---|---|---|
| K1 | high | B | On the board and in chole the mouse is both the instrument and the UI pointer. Every trip to the MIC or a quiz option drags the active tip (and any held object). C sums all tip travel into `path_m`. A click with the pointer on a card answers the option under it; since f507f4c it no longer also toggles the jaw. Unanchored cards dock top-right, where the right pegs pull the pointer. Holding the right button freezes the tip but pans the camera, so it is no pointer mode | Tip follows every move: `DesktopInput.cs:122-137`, `:146-150`. Click gate: `:155`. Cards and MIC take clicks: `OverlayRenderer.cs:755-759`, `:827`, `:904`, `:925`. Dock: `:990`, `:1011`. Design rule: `unity/docs/ui-reference.md:51`. Path metric: `edu/scorer/score.py:531-538` | Play. Send quiz. Move until the pointer is on option 2, click. Expected: option 2 marked, jaw unchanged, tip moved with the pointer | B-main |
| K2 | high, fixed on f507f4c | C, D | At a3fa0a5 Enter started the peg task against the B/C decision (first grasp, no Enter) and padded `time_s`. f507f4c has no Enter in `DesktopInput` and none in the README controls table. Enter now ends a chole task (K5) | `DesktopInput.cs:106-157` (no Enter); `unity/README.md:36-49`; chole `CholeCvsTask.cs:175` | Play, press Enter in idle. Status stays "ready", no new file in `sessions/` | Done |
| K3 | high, narrowed | C, D | G/H/X/C act on the peg board in every phase, assessed included. The session then has `hook`, `scissors` or `clip_applier` pose lines and loses that hand's grasper lines. Since f507f4c the same keys also act in chole, where they belong. `unity/README.md:48` says "peg board only", the opposite of the code and of `:24` | Keys: `InstrumentRack.cs:338-343`; C `ClipApplier.cs:39-40`. Live wherever `DesktopInput` is on: `InstrumentRack.cs:217`, `:331`; on in chole `CaseView.cs:150-153`, `:219`. Telemetry swap: `InstrumentRack.cs:181`, `:186`, `:197`. Scorer sums every tool: `edu/scorer/score.py:534` | Play. Grasp left to start. Tab, H. Then `grep -c '"tool":"hook"' <newest session>` is above 0 | B-main; lead (README) |
| K4 | medium, fixed on f507f4c | B | At a3fa0a5 one click with hook or scissors held also toggled the hidden parked grasper, which could take an object from the other hand. f507f4c toggles only a grasper in the hand, and a hidden grasper cannot close | `DesktopInput.cs:153-156`; `Grasper.cs:160-161` (`:183-184` on ffee2b9) | H, click 3 times, read `Grasper.Closed` of the swapped-out grasper from a script: false | Done |
| K5 | medium | C | R ends an attempt at once, board and chole, assessed included, no confirm, closed without `task_end`. Enter ends a chole attempt with one key and writes a normal `task_end`, so a stray Enter closes an assessed chole attempt as if the learner chose to stop. F9 in the same state asks for a second press within 3 s. On QWERTY, R sits between E (right hand) and T (talk) | R: `DesktopInput.cs:117`; `PegTransferTask.cs:153-162`; `CholeCvsTask.cs:176`, `:263-267`. Enter: `CholeCvsTask.cs:175`, `:243-249`. F9 confirm: `SessionPlayback.cs:167-170`. E: `DesktopInput.cs:111`. T: `OverlayRenderer.cs:116` | Play. Grasp, press R once. `python3 unity/tools/validate_session.py <newest session>` reports "no task_end event" (`unity/tools/validate_session.py:484`). Chole: click once to start, Enter once: the newest session already ends with `task_end` | B-main |
| K6 | medium | C | Holding T shows "LISTENING  -  release to send" in idle, done, anatomy view, chole idle and replay, but no `talk_start` is sent, so C cannot know. T held across the first grasp loses the `talk_end` too | Pill any mode: `OverlayRenderer.cs:654`, `:675-691`, text `:765`. Dropped: `TelemetryHub.cs:248-253`. Unpaired end dropped: `:276-279` | Play. Do not grasp. Hold T: pill shows, console prints "talk_start not sent: no task is running" (`TelemetryHub.cs:251`). A client on `ws://localhost:8765` gets nothing | B-main |
| K7 | medium, narrowed | C | Number keys and option clicks are accepted with no task running: the option is marked, the card leaves after 1 s, no `overlay_answer` is written. C's attending now sends bank cards only during a practice task, and chole runs a task on anatomy, so this hits stale cards (K19), debug cards and any card in the anatomy view, where no task can run | Accept: `OverlayRenderer.cs:641-647`, `:658-670`, hold `:115`. Drop: `TelemetryHub.cs:309`. C's gate: `edu/attending/engine.py:208`. No task in the anatomy view: `CaseView.cs:16`, `:185` | Launch with `-case case_001`. Send quiz. Press 1: option marked, client prints no `overlay_answer`, no new file in `sessions/` | B-main |
| K8 | medium | A, B | Both buttons and the wheel change meaning by mode. Left: jaw or blade toggle, hold to energise, fire a clip, orbit, UI click. Right: camera pan, or focus pan in the anatomy view. Scroll: tip depth, camera in/out with the right button, orbit distance. Orbit and focus pan have no pointer-over-UI check, so in the anatomy view pressing a card or the MIC also moves the camera | `CaseView.cs:82-94`; board check it lacks: `DesktopInput.cs:99-104`, `:155`. Hold vs toggle: `Hook.cs:59`, `Scissors.cs:62`, `ClipApplier.cs:75`. Camera: `ScopeCamera.cs:76`, `:94`; scroll split `DesktopInput.cs:138` | Launch with `-overlayDebug -case case_001`. F3. Press on the hint card and drag: the camera orbits. Right-drag on it: the view pans | B-main |
| K9 | low, fixed on f507f4c except with `-overlayDebug` | A, D | At a3fa0a5 V was the only way out of the anatomy view, one load per case. On f507f4c F1 goes back to the peg board from the anatomy view and from chole. With `-overlayDebug` F1 is a debug quiz instead (K24). V still cycles four cases (case_001 to case_004). `unity/README.md:15` still says keep pressing V | F1: `CholeCvsTask.cs:155`, `:170`; help `CaseView.cs:236`. Cases: `git ls-tree --name-only f507f4c assets/` (four folders with `manifest.json`); `CaseLoader.cs:78-94` | Launch with `-case case_001`. F1: board, R and M work | Done; lead (README) |
| K10 | low | A | Restart is R on the board and in chole, O in replay. R does nothing in replay | `DesktopInput.cs:117`; `CholeCvsTask.cs:176`; `SessionPlayback.cs:62`, `:193`; both disabled in replay `:73-87` | Play. F9. R: clock unchanged. O: 0.00 | B-main |
| K11 | low | D | The chole design says `F` cycles the right-hand tool and `grasper_R` is unused; code uses G/H/X/C on the active hand, and the README follows the code | `unity/docs/chole-cvs-design.md:30`, `:148`, `:161`; `InstrumentRack.cs:338-343`; `ClipApplier.cs:40`; `unity/README.md:24` | Read the lines | lead |
| K12 | low | C | On the peg board R does not give a hand its grasper back: status says "ready: grasp an object to start" while the active hand may hold a hook (the README documents this). By reading: the instrument resets only if the parked grasper sits exactly at Home, but `DesktopInput` adds the same frame's movement after R, so with the mouse or a move key moving, the instrument moves by Home minus the park point (about 3 cm outward) instead of resetting. Chole R resets held instruments explicitly | `PegTransferTask.cs:156-157`; rack test `InstrumentRack.cs:371-374`, else branch `:377`; movement after R `DesktopInput.cs:117`, `:146-150`; Home `Bootstrap.cs:46-47`; park `InstrumentRack.cs:225`, box `DesktopInput.cs:34-35`; README `unity/README.md:43`; chole `CholeCvsTask.cs:275` | Play. H. Move the tip. Press R while moving the mouse. Rack line still says "Holding hook"; the hook does not return to its start pose | B-main |
| K13 | low, fixed on f507f4c | B | The F9 prompt and the rack line used one rectangle. Now the prompt starts 76 px below mid height and the rack box is 70 px tall from mid height. Not rendered: rack text over 70 px would be clipped, not overlapped | `PlaybackHud.cs:76-80`; `InstrumentRack.cs:426` | Play. Grasp. F9 once. The prompt sits under the rack line | Done |
| K14 | low | C | F1, F2 and F9 are now product keys: F2 opens chole, F1 leaves the anatomy view and chole, F9 is the demo fallback. On an Apple keyboard the top row can control Mac features, and then a function key needs fn held [S1]. The live help lists F2 and F1 without fn and does not list F9 | `CholeConfig.cs:73-74`; `SessionPlayback.cs:60`; help `DesktopInput.cs:27-31`, `CholeHud.cs:27`, `CaseView.cs:236` | On the demo Mac press F2 and F9 with and without fn | B-main |
| K15 | low, fixed in Unity on f507f4c | C, D | During an assessed session the overlay refuses quiz and hint cards from any source, debug keys included, removes ones already up and accepts no answer. C's attending sends no cards in assessed. `unity/README.md:55` still says `-overlayDebug` "ignores the mode" | Rule: `OverlayRenderer.cs:338-386`; applied `:394-403`, `:480-486`, `:593-600`, `:643`. Debug keys use the same path: `OverlayDebugKeys.cs:70-73`. C: `edu/attending/engine.py:208` | Launch with `-overlayDebug -mode assessed`. Grasp. F1: no card, console warns "not drawn". `grep -c overlay_answer <newest session>` is 0 | Done; lead (README) |
| K16 | low | C | A card with `"pause":true` stops physics time but not input. Tips move, jaws toggle, the telemetry clock runs | `OverlayRenderer.cs:513-522`; unscaled input `DesktopInput.cs:122-126`, `:133`, jaw `:156`; clock `TelemetryHub.cs:14-16` | Play. Grasp. `python3 unity/tools/ws_client.py --send '{"cmd":"overlay_show","id":"p1","kind":"hint","text":"pause test","pause":true,"ttl_s":10}' --duration 15`. Move the mouse | B-main, C |
| K17 | low, now reachable in chole | B | With the hook energised by a held click on a critical structure, sliding the pointer over a card drops the hold and clears the contact latch; leaving it re-energises, so one physical hold can write `critical_contact:<id>` twice | `InstrumentRack.cs:384-386`; `Hook.cs:13-16`, `:59-63`, `:70` | Chole, practice, a card up near the field. Hold click with the hook on a critical structure, slide over the card and back. `grep -c 'critical_contact:'` for that structure in the newest session is 2 | B-main |
| K18 | medium | C | A tap on T has no minimum hold. Each tap in a running task writes `talk_start` and `talk_end`; C counts each `talk_start` as one assist in practice. At f507f4c voice ran in C's browser page with `--live` (`edu/README.md:130-139`), not yet tested with Unity or a real microphone (`:139`), while `:76` said voice is not built. On ffee2b9 the pages, voice panel included, are removed for a rebuild (`edu/README.md:47` there). `AGENTS.md:59` and `:161` count "spoken answers" | `OverlayRenderer.cs:654`, `:675-685`; `TelemetryHub.cs:296-299`; `edu/scorer/score.py:544`, `:577` | Play. Grasp. Tap T. `grep -c talk_start <newest session>` is 1 | C, B-main |
| K19 | low | C | R, V, F1, F2 and F9 leave the previous context's overlay cards up. A card without `ttl_s` stays until C clears it; a `"pause":true` card keeps `Time.timeScale` at 0 into the next attempt. A stale quiz answered after the next first grasp writes an old card id into the new session. Since f507f4c an assessed start removes stale quiz and hint cards and their pause; practice does not, and captions and labels stay | No overlay call: `PegTransferTask.cs:153-162`, `CaseView.cs:116-172`, `CholeCvsTask.cs:263-284`, `:381-401`, `SessionPlayback.cs:403-429`. `ClearAll` only at `OverlayRenderer.cs:298`, `:453`. No expiry when `ttl_s` is 0: `:491`. Assessed removal: `:394-403`, `:557-564` | Play. Grasp. Send quiz with `--send '{"cmd":"overlay_show","id":"q9","kind":"quiz","text":"t","options":["a","b"],"pause":true}'`. Press R: card still up. Grasp, release in the air: the object hangs | B-main, C |
| K20 | low | C | Dead keys are silent. On the board V, M and F2 do nothing while a task runs; in chole M does nothing after the start, and F1 and V do nothing while it runs. No message, though the help lists them. While chole runs, F9 says "Press F9 again within 3 s to abort it", then refuses the second press with "Replay needs the peg board" and the attempt keeps running. The rack shows a 3 s note for its refusals; these do not | `CaseView.cs:72-75`; `PegTransferTask.cs:133`; `CholeCvsTask.cs:153`, `:168-172`, `:254`; help `DesktopInput.cs:29-31`, `CholeHud.cs:27`; F9 `SessionPlayback.cs:167-170`, `:174-175`, `:307-312`; rack note `InstrumentRack.cs:203-208`, `:423` | Play. Grasp. Press V, then M, then F2: nothing changes, nothing is shown. Chole: click once, F9 twice: second message is the refusal, HUD still says "running" | B-main |
| K21 | low | A | Two "forward" keys move different axes: Up arrow raises the tip (+Y), W pushes it away (+Z). W and S are bound, A and D are not, so a WASD reflex moves depth only | `DesktopInput.cs:141`, `:143-144`; no A/D binding (`KeyCode.` list) | Play. Press A: nothing. Up, then W: tip rises, then moves away | B-main |
| K22 | medium | C | Right-drag pan and right button plus scroll work in every board phase, assessed included, and in chole. Nothing checks the mode and nothing is logged. The offset carries into the next attempt: nothing outside `ScopeCamera` calls `ResetView`, and R, M and the first grasp leave the camera alone. By calculation (code constants, not seen in Unity): a vertical pan of 0.60 of a screen height takes the whole board out of view at 16:9, 16:10 and 4:3, inside the 0.1645 m limit; at the zoom-in limit no peg group is fully in view at 16:9 or 4:3. The FLS manual sets the camera before the peg task so "the entire pegboard is visible" [S2]; fixing it during an attempt is our inference. Scored numbers are not changed: drops are judged by reach and the tip is frozen while panning. `fls-peg-transfer-fidelity.md:68` proposes another fix (clamp so the board corners stay in view, both modes); the lead picks one | `Bootstrap.cs:35`, home `:99-101`; `ScopeCamera.cs:21-22`, `:32-38`, `:76`, `:93-94`, `:101-113`, `:132-139`; no "mode" or "assessed" in `ScopeCamera.cs` (grep); mode only in the header `PegTransferTask.cs:26-27`, `:149`; pose lines only for registered tools `TelemetryHub.cs:366-375`; `ResetView` callers: `ScopeCamera.cs:93` and the playtest only (`git grep ResetView f507f4c`); pan survives the anatomy view `unity/cs-tests/playmode/CameraPan.cs:72-76`; reach `PegObject.cs:53-55`, `:86-89`. Frustum: `frustum2.py` and `frustum2-out.txt` in `<scratch>/camera-assessed/` | Launch with `-mode assessed`. Grasp. Hold the right button and drag down 0.7 of the screen height: the board leaves the view. Press R, grasp again: still panned | B-main |
| K23 | medium | D | C's FAQ tells learners "Press Tab to switch tools. Q selects the left one, E the right." Tab, Q and E pick the hand; G/H/X/C pick the tool. Controls answers are also served in assessed attempts, where they are the only help | `edu/data/quiz/chole_cvs.json:69`; `DesktopInput.cs:109-111`; `InstrumentRack.cs:340-342`; `ClipApplier.cs:40`; `CholeHud.cs:27`; assessed topics `edu/attending/engine.py:41`, `:118` | Read the lines. In chole press Tab: the HUD's "active hand" changes, the tool does not | C |
| K24 | low | A, D | With `-overlayDebug`, F1 and F2 are debug cards (quiz, caption) and chole ignores them. The help still says "F1: peg board" and "F2: chole task", so with the flag F1 shows a quiz in the anatomy view instead of leaving it, and chole is reachable only with `-task chole_cvs` and left only with V | `OverlayDebugKeys.cs:40-45`; `CholeCvsTask.cs:129`, `:153`, `:170-171`; help `CaseView.cs:236`, `CholeHud.cs:27`, `DesktopInput.cs:31` | Launch with `-overlayDebug -case case_001`. F1: a quiz card appears, the view stays | B-main |

### Checked, not a conflict

- Keys read by two scripts are split by mode, so each press has one reader. Space and left click: grasper in the hand (`DesktopInput.cs:156`) or held instrument (`InstrumentRack.cs:385-386`). R and M: peg task while it is enabled (`DesktopInput.cs:114`) or chole while shown, which disables the peg task (`CholeCvsTask.cs:321`, `:500-504`). V: `CaseView` outside a task scene (`CaseView.cs:75`) or chole (`CholeCvsTask.cs:171`). F1 and F2: chole, or the debug keys with `-overlayDebug` (`CholeCvsTask.cs:129`, `:153`, `:170`). Right button and Backspace/Home: `ScopeCamera`, or `CaseView` while it drives the camera (`ScopeCamera.cs:69-72`, `:82`). Scroll: tip, or camera while the right button is held (`DesktopInput.cs:138`).
- Full set of live keys: Tab Q E W S R M Space arrows (DesktopInput); G H X C Space (rack); V (CaseView); F1 F2 Enter keypad-Enter R M V (chole); Backspace Home (ScopeCamera, CaseView); T 1-9 (overlay); F9 P O [ ] J L (replay); F1 to F4 (debug). Shift modifies J, L, F4 only.
- Space and Enter are uGUI Submit buttons (`unity/ProjectSettings/InputManager.asset:249-271`), but cannot press a quiz option: options use `Navigation.Mode.None` (`OverlayRenderer.cs:923`), and uGUI selects on pointer down only when navigation is not None (`Runtime/UGUI/UI/Core/Selectable.cs:1205-1216`, built-in `com.unity.ugui` 2.0.0 in the local Unity 6000.3.30f1 install, re-read in this run). The MIC is an `EventTrigger`, not a selectable (`OverlayRenderer.cs:756-759`).
- A click in the anatomy view does not toggle a jaw (`CaseView.cs:219`); a click on the board or in chole does not orbit (`CaseView.cs:76`).
- Input cannot record or score a replay: live input is off (`SessionPlayback.cs:73-87`, `:414-429`) and a started task stops the replay (`:182-186`). The camera pans in replay; nothing is recorded (`ScopeCamera.cs:21-22`).
- Replaying the attempt F9 just aborted works: the writer shares read access and flushes per line (`unity/Assets/Scripts/Core/SessionWriter.cs:29`, `:42`); the reader opens with `FileShare.ReadWrite` (`SessionRecording.cs:232`).
- `Vr/SimulatedHandSource.cs:65-84` reads F7, comma, period, semicolon, slash, I, K, N, B, Z, U and Y, but nothing calls `HandSources.Create` (`Vr/HandSources.cs:26`; grep finds no caller), so these keys are not live.
- The instrument library classes declare jaw modes but register no rack key (grep: `InstrumentRack.Register` only in `ClipApplier.cs:39`).

## 5. PROPOSAL: one consistent scheme

This is a proposal. No code was changed. Line references say where a change would go. Code belongs to another B session.

Rules:
1. One key, one meaning. A mode may switch a key off, never change what it means. Fixes K10, K11, K24. Accepted exception: scroll. With the right button held it moves the camera (a chord, `DesktopInput.cs:138`), and in the anatomy view, which has no tip, it zooms.
2. On the board and in chole the mouse is the instrument. Fixes K1, K17. One option, untested:
   - Option A: hide and lock the pointer while tools are live; cards and MIC are keyboard only there (1-9, T). In the anatomy view and replay the mouse is a pointer. Narrows `unity/docs/ui-reference.md:51` to those modes. Cost: learners must read the help to answer. Catch: Unity's lock "Locks the cursor to the center of the Game view" [S3]. `DesktopInput` and `ScopeCamera` measure movement from `Input.mousePosition` (`DesktopInput.cs:122-126`, `ScopeCamera.cs:87-91`), so under a lock both would likely read no movement (inference, not run). They would need the "Mouse X" and "Mouse Y" axes (`InputManager.asset:105`, `:121`).
   - Option B (hold the right button for a pointer mode) is withdrawn. On f507f4c the right button pans the camera (`ScopeCamera.cs:27`, `:76`, `:94`); reaching a card with it held would pan, and the pan stays after release (`unity/cs-tests/playmode/CameraPan.cs:41`).
3. Left click or Space acts with what the active hand holds. One reader. Done on f507f4c (K4).
4. Feedback only when the effect happens: no LISTENING pill, no accepted answer, unless the event is written. Fixes K6, K7.
5. A dead key says why for 3 s, in the rack's style. Fixes K20.
6. Ending an attempt needs a second press within 3 s while a task runs, one prompt style: R on the board and in chole, Enter in chole. Fixes K5.
7. A tool key is live only in a task that uses the tool. Fixes K3.
8. Leaving a context (R, V, F1, F2, F9) clears its overlay cards and any pause. Fixes K19.
9. F1 goes back to the live peg board from every view. Done for the anatomy view and chole; add replay. Esc as an alias for Mac keyboards (K14), after checking Esc in the editor and a full-screen build. Fixes K9.
10. An assessed attempt starts at the home camera view and the camera stays fixed until it ends. Basis: the FLS manual sets the camera before the task so the whole pegboard is visible [S2]; fixing it during the attempt is our inference, because the session file cannot show what was in view (`AGENTS.md` 2.6). Fixes K22. Chole is not decided here.

| Input | Meaning | Live in | Change from f507f4c |
|---|---|---|---|
| Mouse move, arrows | Move tip in the screen plane | Board, chole | Pointer per rule 2 |
| W / S, scroll | Tip depth | Board, chole | Help says "Depth" (K21). A, D stay unbound |
| Right drag, right + scroll, Backspace or Home | Camera pan, in/out, reset | Board in practice, chole, replay | Off in assessed peg attempts; reset at assessed start and when M picks assessed (`ScopeCamera.cs:76`, `:93-94`; `PegTransferTask.cs:131-135`, `:143-150`). Help adds Home (`ScopeCamera.cs:46`) |
| Scroll, right drag, Backspace or Home | Zoom, focus pan, recentre | Anatomy view | Ignore a drag that starts on overlay UI (`CaseView.cs:82`, `:87`) |
| Tab, Q, E | Switch / left / right hand | Board, chole | None |
| Left click, Space | Act with held tool: grasper and scissors toggle, hook holds, clip applier fires | Board, chole | None (done) |
| G, H, X, C | Pick the active hand's tool | Chole, not the peg board | Gate `InstrumentRack.cs:338-343`. Replace `F` in `chole-cvs-design.md:30` |
| First grasp / first tool action | Start the task | Board idle / chole idle | None |
| Enter | Chole: end the task, second press within 3 s. Peg board: unbound | Chole running | `CholeCvsTask.cs:175` |
| R | Restart. Running: twice within 3 s. Replay: t = 0. Both hands get graspers back | Board, chole, replay | `DesktopInput.cs:117`, `CholeCvsTask.cs:176`, `SessionPlayback.cs:193` (O stays), `InstrumentRack.cs:371-374` |
| M | Practice / assessed | Board idle, chole idle | Note when refused (`PegTransferTask.cs:133`, `CholeCvsTask.cs:254`) |
| V | Next case | Board idle or done, anatomy view, chole idle or done | Note when refused (`CaseView.cs:75`, `CholeCvsTask.cs:168`) |
| F2 | Open the chole task | Board idle or done, anatomy view | Note when refused (`CholeCvsTask.cs:153`) |
| F1, Esc | Back to the live board | Anatomy view, chole idle or done, replay | F1 done for anatomy view and chole; add replay (`SessionPlayback.cs:164-166`) and the Esc alias |
| Left drag | Orbit | Anatomy view | Ignore a drag that starts on overlay UI (`CaseView.cs:82`) |
| Hold T | Talk to the attending | A running task | Outside a task: one-line note, no pill (`OverlayRenderer.cs:675-691`) |
| 1 to 9 | Answer the quiz card | A running practice task | Outside a task: card stays unanswered (`OverlayRenderer.cs:641-647`, `:925`) |
| F9 | Replay on / off; second press within 3 s while a task runs | Board, replay | Add to help with fn for Mac. In chole or the anatomy view: say "leave first" at the first press, no abort prompt (`SessionPlayback.cs:164-177`, `:310-312`) |
| P, O, [ ], J, L, Shift, slider | Replay transport | Replay | None |
| F3, F4, F5, F6 | Debug cards | `-overlayDebug` only | Move the F1 quiz and F2 caption to F5 and F6 (`OverlayDebugKeys.cs:40-45`); F7 is taken by the VR simulator (`SimulatedHandSource.cs:65`). Assessed guard done |

## 6. PROPOSAL: two-line on-screen help

For the scheme in section 5, board live (117 and 151 characters), then the camera line:

```
Move tip: mouse or arrows   Depth: W/S or scroll   Hand: Tab (Q left, E right)   Act: click or Space   Grasp to start
R twice: restart   M: mode (before start)   V: anatomy   F2: gallbladder task   F1 or Esc: back   F9: replay   In a task: hold T to talk, 1-9 to answer
```

Camera line in practice: as the drop-in below. In assessed: `Camera fixed in assessed attempts`.

Drop-in that is true on f507f4c with no other change. Board: two lines replace `DesktopInput.cs:27-31` (today three lines of 105, 161 and 57 characters), and one line replaces `ScopeCamera.HelpText` (`ScopeCamera.cs:46`, today 87 characters; it is drawn on the board and in chole):

```
Move tip: mouse or arrows   Depth: W/S or scroll   Hand: Tab (Q left, E right)   Jaw: click or Space   Grasp to start
R: restart, ends the attempt   M: mode (before start)   V: anatomy   F2: gallbladder task   F9: replay   In a task: hold T to talk, 1-9 to answer
Right-drag: pan camera   Right button + scroll: camera in/out   Backspace or Home: reset camera
```

Chole: two lines replace `CholeHud.cs:26-27` (today 142 and 166 characters). The second names C, which the rack registers but today's chole help omits:

```
Act: click or Space (first action starts)   Hand: Tab (Q left, E right)   Move tip: mouse or arrows   Depth: W/S or scroll
Tool: G grasper, H hook, X scissors, C clip applier   Enter: end now   R: restart   M: mode (before start)   F1: peg board   V: anatomy   Hold T: talk
```

Notes:
- "Talk", not "ask": a spoken answer needs C's browser page with `--live` (`edu/README.md:130-139`), which is removed on ffee2b9 for a rebuild (K18).
- On a Mac keyboard whose top row controls Mac features, F1, F2 and F9 need fn held [S1]. The drop-in does not say so, to stay inside today's width; the scheme adds Esc instead (rule 9).
- With `-overlayDebug` the F1 and F2 entries are wrong until rule 1 moves the debug keys (K24).
- Where tools are live, the rack line (`InstrumentRack.cs:403-426`) stays as a separate line. Under the scheme it is not on the peg board.
- Width not measured. Labels wrap (`DesktopInput.cs:165`) in an area `max(380, Screen.width * 0.5 - 230)` px wide (`:170`); the chole area is clamped at `CholeHud.cs:41`.
- IMGUI text is not visible in a headset per `unity/docs/vr-input.md:123`. VR help is out of scope.

## 7. Not checked

- Nothing was run: no Unity, no Play mode, no key pressed. Every Verify step is untested. K4, K12 and K17 come from reading the update order (`[DefaultExecutionOrder]` at `ScopeCamera.cs:24`, `InstrumentRack.cs:33`, `CholeCvsTask.cs:37`).
- K22's view geometry is a calculation from code constants by the review lane's script, not seen in Unity. The demo screen's aspect ratio is unknown. Chole view geometry was not checked.
- `origin/main` ffee2b9 was diffed for the input files, not read in full. No key changed. Other B branches were not seen; some findings may be fixed there.
- D's wireframe `docs/ui-screens/01-rehearse.html` (checkout `d-docs`) was not compared.
- Rendered widths, overlap on real window sizes, pointer at screen edges, Windows keyboards, editor shortcuts in the Game view, Esc and pointer lock in the editor, right-click on a Mac trackpad.
- uGUI behaviour read from the editor's built-in package, not run.
- One claim here is about FLS: the camera setup sentence [S2]. Fixing the camera in assessed is our inference, not a rule in that source. No claim is about surgery or a published metric.

## 8. Sources

- [S1] Apple Support article 102439, "How to use the function keys on your Mac", https://support.apple.com/en-us/102439 . Opened in this run. Quote: "can control built-in Mac features or be used as standard function keys". No PMID or DOI.
- [S2] FLS Manual Skills Written Instructions and Performance Guidelines, revised February 2014, https://www.flsprogram.org/wp-content/uploads/2014/03/Revised-Manual-Skills-Guidelines-February-2014.pdf . Opened in this run; text extracted with pypdf (copy in `<scratch>/controls-map-edit/dl-g14/`). Task One quote: "the entire pegboard is visible". No PMID or DOI.
- [S3] Unity scripting reference, `CursorLockMode.Locked`, https://docs.unity.com/en-us/engine/current/script-reference/unityengine/cursorlockmode/locked . Opened in this run. Quote: "Locks the cursor to the center of the Game view."
- Unity `com.unity.ugui` 2.0.0, local install: `.../BuiltInPackages/com.unity.ugui/Runtime/UGUI/UI/Core/Selectable.cs:1205-1216`. Re-read in this run.

## Changes for code owners

Fixed on f507f4c and removed from this list: K2 (code), K4, K9 (without `-overlayDebug`), K13, K15 (Unity), and C's card gate for K7.

| # | Change | File:line | Owner | Verify |
|---|---|---|---|---|
| 1 | README: camera keys, F1/F2 and C in the controls table; `:48` "peg board only" to "peg board and chole"; `:15` use F1 to leave a case; `:32` add right-drag pan and Backspace; `:55` say the overlay refuses quiz and hint in assessed, and that F1/F2 are debug keys with the flag (K3, K9, K15, K24) | `unity/README.md:15`, `:32`, `:36-49`, `:55` | lead | Read the table against section 3 |
| 2 | Pointer while tools are live: Option A, reading "Mouse X"/"Mouse Y" (K1, K17) | `OverlayRenderer.cs:755-759`, `:827`, `:904`; `DesktopInput.cs:122-128`, `:155`; `ScopeCamera.cs:87-91` | B-main | Grasp, send quiz, click with the pointer on an option: jaw toggles, no `overlay_answer`. Press 2: `"choice":1` |
| 3 | Tool keys off on the peg board (K3) | `InstrumentRack.cs:338-343` | B-main | Peg task: H, then `grep -c '"tool":"hook"' <newest session>` is 0. Chole: H still equips the hook |
| 4 | R twice within 3 s while a task runs, board and chole; Enter twice in chole (K5) | `DesktopInput.cs:117`; `CholeCvsTask.cs:175-176`; pattern `SessionPlayback.cs:164-177` | B-main | Grasp, R once, finish: session ends with `task_end`. Chole: click, Enter once: HUD still "running" |
| 5 | Peg R returns both hands to graspers by an explicit reset, not the Home test (K12) | `PegTransferTask.cs:153-162`; `InstrumentRack.cs:231-243`, `:371-374` | B-main | H, R while moving the mouse: grasper at its start pose, no "Holding" line |
| 6 | Pill only when `talk_start` was written; note otherwise (K6) | `OverlayRenderer.cs:675-691`; `Bootstrap.cs:170` | B-main | Hold T in idle: no pill. In a task: pill and `talk_start` |
| 7 | No accepted answer when no task runs (K7) | `OverlayRenderer.cs:641-647`, `:925` | B-main | `-case case_001`, send quiz, press 1: card unanswered |
| 8 | Orbit and focus pan ignore a drag that starts on overlay UI (K8) | `CaseView.cs:82`, `:87` | B-main | `-overlayDebug -case case_001`, F3, drag on the card: camera still |
| 9 | F1 also leaves replay; Esc alias for F1 (K9, K14) | `SessionPlayback.cs:164-166`; `CholeCvsTask.cs:155`, `:170` | B-main | F9, then F1: replay closes, board live |
| 10 | R also restarts a replay; O stays (K10) | `SessionPlayback.cs:193` | B-main | F9, wait, R: clock 0.00 |
| 11 | F9 in the live help, fn noted for Mac (K14) | `DesktopInput.cs:27-31`; `CholeHud.cs:27`; `CaseView.cs:236` | B-main | Read the help on the demo Mac |
| 12 | Decide if input holds during an overlay pause, or stop sending `"pause":true` (K16) | `OverlayRenderer.cs:513-522`; `DesktopInput.cs:133`, `:156` | B-main, C | Send the K16 command in a task, move the mouse |
| 13 | Decide whether a very short talk, or a question with no answer, counts as an assist; fix `edu/README.md:76` against `:130-139` (K18) | `edu/scorer/score.py:544`, `:577`; `edu/README.md:76` | C | Score a fake practice session with a 0.1 s talk pair and no caption after it, read `assists` |
| 14 | Clear overlay cards and pause on R, V, F1, F2, F9 (K19) | `PegTransferTask.cs:153-162`; `CaseView.cs:116-124`; `CholeCvsTask.cs:263-284`, `:381-401`; `SessionPlayback.cs:403-412` | B-main | K19 Verify: card gone after R, objects fall |
| 15 | 3 s note when V, M, F1 or F2 is refused; F9 in chole refuses at the first press (K20) | `CaseView.cs:75`; `DesktopInput.cs:118`; `CholeCvsTask.cs:153`, `:168-174`, `:254`; `SessionPlayback.cs:164-177`, `:310-312` | B-main | Grasp, press V: note appears. Chole running, F9 once: "leave first", no abort prompt |
| 16 | Replace the help lines with section 6 | `DesktopInput.cs:27-31`; `ScopeCamera.cs:46`; `CholeHud.cs:26-27` | B-main | Play, read the top-left text against section 3; in chole the line names C |
| 17 | Chole design: tool keys G/H/X/C instead of `F`; Enter with a second press | `unity/docs/chole-cvs-design.md:30`, `:75`, `:148`, `:161` | lead | Read the lines against section 5 |
| 18 | Camera fixed in assessed peg attempts, reset to home at assessed start and when M picks assessed; help says "camera fixed" (K22). Or the clamp in `fls-peg-transfer-fidelity.md:68`: lead picks one | `ScopeCamera.cs:76`, `:93-94`; `PegTransferTask.cs:131-135`, `:143-150`; `DesktopInput.cs:190` | B-main | `-mode assessed`. Hold the right button and drag 0.6 of the screen height: the camera stays at (0, 0.17, -0.20) |
| 19 | Practice: reset the camera on R so each attempt starts at the home view (optional, K22) | `PegTransferTask.cs:153-162` | B-main | Pan, press R: the view is back at home |
| 20 | Playtest: at home the board bounds are inside the camera frustum; in assessed `Pan` does not move the camera (K22) | `unity/cs-tests/playmode/CameraPan.cs:25-59`; board `PegTransferSceneBuilder.cs:43` | B-main | `GeometryUtility.TestPlanesAABB` true at home; after `Pan(new Vector2(0,-1e6f),0)` in practice it is false |
| 21 | FAQ: "G grasper, H hook, X scissors, C clip applier. Tab, Q and E pick the hand." (K23) | `edu/data/quiz/chole_cvs.json:69` | C | Read the line; ask "how do I switch tools" in chole: the answer names G/H/X/C |
| 22 | Debug quiz and caption off F1 and F2, to F5 and F6 (K24) | `OverlayDebugKeys.cs:40-45` | B-main | `-overlayDebug -case case_001`, F1: board returns. F5: sample quiz |
| 23 | Logging the camera pose would need a Contract 2 bump and a scorer change. Not tonight | `contracts/telemetry.schema.json:18`; `edu/scorer/score.py:362-364`, `:398` | B (Contract 2), C (scorer) | Today the header allows no extra field and the scorer stops on an unknown tool or event |
