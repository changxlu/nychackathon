# Controls map: keyboard and mouse in B's Unity app

Reviewed by AI agents in reviewer roles (surgeon, product design). Not a clinician sign-off. Not for clinical use. Code references are to main at commit a3fa0a5 unless stated.

Lens for this file: product design (learner experience, demo readiness). Built from code only. Nothing was run.

## 1. Scope and method

- Read in checkout `pr23` (a3fa0a5): every input site under `unity/Assets/Scripts`, found with `grep -rnE "Input\.|KeyCode|OnGUI|EventTrigger|onClick" unity/Assets/Scripts`. Files with input: `Runtime/DesktopInput.cs`, `Runtime/Instruments/InstrumentRack.cs`, `Runtime/CaseView.cs`, `Runtime/Playback/SessionPlayback.cs`, `Runtime/Playback/PlaybackHud.cs`, `Overlay/OverlayRenderer.cs`, `Overlay/OverlayDebugKeys.cs`. `Runtime/PegTransferTask.cs` reads no key itself; it holds the actions the keys call.
- Checkout `out` (main at 2b859cb) has the same `unity/` tree (`diff -rq pr23/unity out/unity` reports only `docs/review`).
- Input API: legacy `UnityEngine.Input` only. `unity/ProjectSettings/ProjectSettings.asset:686` has `activeInputHandler: 0`, so the `#if ENABLE_LEGACY_INPUT_MANAGER` blocks at `unity/Assets/Scripts/Overlay/OverlayRenderer.cs:499` and `unity/Assets/Scripts/Overlay/OverlayDebugKeys.cs:37` compile in.
- No gamepad, XR or Input System code exists under `unity/Assets/Scripts` (grep for `UnityEngine.XR`, `InputSystem`, `joystick`, `Gamepad`: no hits). `unity/docs/vr-input.md` is a design, not code.
- No call to `Cursor.` exists (grep: no hits). The OS pointer is never hidden or locked.

## 2. Modes

"Mode" below means one of these five states. The lines show what switches input on and off.

| Mode | Definition | Gate in code |
|---|---|---|
| Board, idle | Peg board shown, no task running | `DesktopInput` enabled, `PegTransferTask.Current == Idle` |
| Board, running | Between `task_start` and `task_end` | `TelemetryHub.TaskRunning` true (`unity/Assets/Scripts/Runtime/TelemetryHub.cs:37`) |
| Board, done | Task finished, board still shown | `Phase.Done` (`unity/Assets/Scripts/Runtime/PegTransferTask.cs:155`) |
| Anatomy view | A case is shown instead of the board | `CaseView` disables `DesktopInput` (`unity/Assets/Scripts/Runtime/CaseView.cs:161`). No task can run here: `BeginTask` is called only at `unity/Assets/Scripts/Runtime/PegTransferTask.cs:113` |
| Replay | A recorded session is playing | `SessionPlayback` disables `DesktopInput`, `PegTransferTask`, `CaseView` (`unity/Assets/Scripts/Runtime/Playback/SessionPlayback.cs:284-286`) |

"Board live" = any of the three board modes. The overlay (`OverlayRenderer`) reads its keys in every mode.

## 3. The controls table

| Key or mouse action | What it does | path:line | Active when |
|---|---|---|---|
| Mouse move | Moves the active tip left/right and up/down. 0.22 m per screen height. The tip stays inside the reach box x -0.09..0.09, y -0.004..0.10, z -0.06..0.06 m | `unity/Assets/Scripts/Runtime/DesktopInput.cs:67-81`, clamp `:90-93`, box `:27-28` | Board live. Ignored when the app is unfocused or the jump is over 300 px (`:71`). No button needed |
| Arrow keys | Same two axes, 0.06 m/s | `unity/Assets/Scripts/Runtime/DesktopInput.cs:82-85` | Board live |
| W / S | Tip away from / toward the camera, 0.06 m/s | `unity/Assets/Scripts/Runtime/DesktopInput.cs:86-87` | Board live |
| Scroll wheel | Tip away / toward, 4 mm per scroll unit | `unity/Assets/Scripts/Runtime/DesktopInput.cs:88` | Board live |
| Scroll wheel | Camera zoom, distance 0.08 to 3 m | `unity/Assets/Scripts/Runtime/CaseView.cs:70` | Anatomy view |
| Tab | Switch the active hand | `unity/Assets/Scripts/Runtime/DesktopInput.cs:55` | Board live |
| Q / E | Select left / right hand | `unity/Assets/Scripts/Runtime/DesktopInput.cs:56-57` | Board live |
| Left click, pointer not over an overlay card or button | Grasper: toggle the jaw. Closing grabs the nearest object within 10 mm, opening releases | `unity/Assets/Scripts/Runtime/DesktopInput.cs:96-97`; `unity/Assets/Scripts/Runtime/Grasper.cs:19`, `:104-113`, `:140-148` | Board live. Also reaches the hidden grasper while an instrument is equipped (conflict K4) |
| Space | Same as left click, with no pointer check | `unity/Assets/Scripts/Runtime/DesktopInput.cs:97` | Board live |
| First grasp | Starts the task: opens the session file, writes `task_start` | `unity/Assets/Scripts/Runtime/PegTransferTask.cs:127-130`, `:108-114` | Board, idle |
| Enter, keypad Enter | Starts the task | `unity/Assets/Scripts/Runtime/DesktopInput.cs:61`; `unity/Assets/Scripts/Runtime/PegTransferTask.cs:108-114` | Read in board live. Acts only in idle (`unity/Assets/Scripts/Runtime/PegTransferTask.cs:110`) |
| R | Restart. Closes the session without `task_end`, resets graspers and objects, back to idle. No confirm | `unity/Assets/Scripts/Runtime/DesktopInput.cs:62`; `unity/Assets/Scripts/Runtime/PegTransferTask.cs:117-125` | Board live, every phase |
| M | Toggle practice / assessed | `unity/Assets/Scripts/Runtime/DesktopInput.cs:63`; `unity/Assets/Scripts/Runtime/PegTransferTask.cs:101-105` | Read in board live. Acts only in idle (`unity/Assets/Scripts/Runtime/PegTransferTask.cs:103`) |
| G | Active hand takes its grasper back | `unity/Assets/Scripts/Runtime/Instruments/InstrumentRack.cs:47`, `:250` | Board live, every phase (`:248`) |
| H | Active hand takes the hook. Refused if the other hand has it or the grasper holds an object | `unity/Assets/Scripts/Runtime/Instruments/InstrumentRack.cs:43`, `:251-252`, refusals `:120-124` | Board live, every phase |
| X | Active hand takes the scissors. Same refusals | `unity/Assets/Scripts/Runtime/Instruments/InstrumentRack.cs:44`, `:251-252` | Board live, every phase |
| Hold left click (not over overlay UI) or hold Space, hook equipped | Energise. Writes `cut:<id>` once per touched structure per activation | `unity/Assets/Scripts/Runtime/Instruments/InstrumentRack.cs:288-289`; `unity/Assets/Scripts/Runtime/Instruments/Hook.cs:47-60` | Board live, active hand. Contact needs anatomy colliders, and the board has none (`unity/Assets/Scripts/Runtime/Instruments/InstrumentBase.cs:12-14`) |
| Left click or Space, scissors equipped | Toggle the blades. Closing writes `cut:<id>` for what is between them | `unity/Assets/Scripts/Runtime/Instruments/InstrumentRack.cs:288`; `unity/Assets/Scripts/Runtime/Instruments/Scissors.cs:51-63` | Same as hook |
| (no key) | `clip_applier` has no instrument and no key | `unity/Assets/Scripts/Runtime/Instruments/InstrumentRack.cs:41-45` | Never |
| V | Next view: board, then each case in name order, then board. Each press loads a case | `unity/Assets/Scripts/Runtime/CaseView.cs:57-58`, `:75-80` | Board idle, board done, anatomy view. Not while loading, not in board running, not in replay |
| Left-button drag | Orbit the camera. 0.3 degrees per pixel, pitch -85..85 | `unity/Assets/Scripts/Runtime/CaseView.cs:65-69` | Anatomy view. No pointer-over-UI check |
| Hold T | Push-to-talk. Shows the LISTENING pill. Writes `talk_start` on press, `talk_end` on release | `unity/Assets/Scripts/Overlay/OverlayRenderer.cs:97`, `:500`, `:521-537`; `unity/Assets/Scripts/Runtime/TelemetryHub.cs:230-233` | Pill: every mode. Events: board running only (`unity/Assets/Scripts/Runtime/TelemetryHub.cs:187-192`) |
| Hold left click on the MIC button | Same as hold T. Ends on pointer up or pointer exit | `unity/Assets/Scripts/Overlay/OverlayRenderer.cs:597-605`, `:620` | Same as T |
| 1 to 9, keypad 1 to 9 | Answer the newest unanswered quiz card | `unity/Assets/Scripts/Overlay/OverlayRenderer.cs:504-516`, `:443-472` | Every mode while such a card is up. `overlay_answer` is written in board running only (`unity/Assets/Scripts/Runtime/TelemetryHub.cs:236-240`) |
| Left click on a quiz option | Same as the number key | `unity/Assets/Scripts/Overlay/OverlayRenderer.cs:771` | Same as number keys |
| Left click on a quiz, hint or label card body | Swallowed. No jaw toggle, no instrument action | `unity/Assets/Scripts/Overlay/OverlayRenderer.cs:672-673`; `unity/Assets/Scripts/Runtime/DesktopInput.cs:96`; `unity/Assets/Scripts/Runtime/Instruments/InstrumentRack.cs:287-289` | Every mode |
| F9 | Idle or done: replay the newest session file. Running: first press warns, a second press within 3 s aborts the task (no `task_end`) and replays the newest file, normally the attempt just aborted. Replaying: exit | `unity/Assets/Scripts/Runtime/Playback/SessionPlayback.cs:50`, `:107-120`, `:184-193`, `:430-438` | Every mode once the scene is built. Refused in the anatomy view with a message (`:211-216`) |
| P | Pause or resume. At the end: restart from 0 | `unity/Assets/Scripts/Runtime/Playback/SessionPlayback.cs:51`, `:131-135` | Replay |
| O | Restart the replay from t = 0 | `unity/Assets/Scripts/Runtime/Playback/SessionPlayback.cs:52`, `:136` | Replay |
| [ / ] | Slower / faster: 0.5x, 1x, 2x | `unity/Assets/Scripts/Runtime/Playback/SessionPlayback.cs:53-54`, `:58`, `:137-138` | Replay |
| J / L | Back / forward 2 s | `unity/Assets/Scripts/Runtime/Playback/SessionPlayback.cs:55-56`, `:140-141` | Replay |
| Shift + J / L | Back / forward 10 s | `unity/Assets/Scripts/Runtime/Playback/SessionPlayback.cs:139-141` | Replay |
| Drag the time slider | Scrub. Keeps the pause state | `unity/Assets/Scripts/Runtime/Playback/PlaybackHud.cs:76-77` | Replay |
| F1 | Debug: sample quiz card anchored to `cystic_duct` | `unity/Assets/Scripts/Overlay/OverlayDebugKeys.cs:40-43` | Only when launched with `-overlayDebug` (`unity/Assets/Scripts/Runtime/Bootstrap.cs:163-164`). Then every mode |
| F2 | Debug: sample caption | `unity/Assets/Scripts/Overlay/OverlayDebugKeys.cs:44-45` | Same |
| F3 | Debug: sample hint and label | `unity/Assets/Scripts/Overlay/OverlayDebugKeys.cs:46-50` | Same |
| F4 | Debug: clear the four sample cards | `unity/Assets/Scripts/Overlay/OverlayDebugKeys.cs:51`, `:59-65` | Same |
| Shift + F4 | Debug: send three bad commands | `unity/Assets/Scripts/Overlay/OverlayDebugKeys.cs:53-58` | Same |

Launch switches that set control state without a key (`unity/README.md:41`, replay ones at `unity/Assets/Scripts/Runtime/Playback/SessionPlayback.cs:101-104`): `-mode practice|assessed`, `-case <id>`, `-replay [path or id]`, `-replayLoop`, `-overlayDebug`, `-noBootstrap` (nothing above exists).

### Where help is shown today

| Place | Text source | Gap |
|---|---|---|
| Top-left, board live | `unity/Assets/Scripts/Runtime/DesktopInput.cs:18-21`, drawn at `:127-128` | Says "Enter: start" (see K2). No G / H / X. No F9 |
| Left edge, mid height, board live | `unity/Assets/Scripts/Runtime/Instruments/InstrumentRack.cs:307-320` | The only place G / H / X appear |
| Top-left, anatomy view | `unity/Assets/Scripts/Runtime/CaseView.cs:175` | Does not say how many presses of V lead back to the board |
| Top-left, replay | `unity/Assets/Scripts/Runtime/Playback/PlaybackHud.cs:90` | Complete for replay |
| MIC button label | `unity/Assets/Scripts/Overlay/OverlayRenderer.cs:601` | "MIC  (hold T)" |
| `unity/README.md:25-37` | Controls table | No G / H / X, no F9, no replay keys. `unity/Assets/Scripts/Runtime/Playback/SessionPlayback.cs:44` says so. `unity/Assets/Scripts/Runtime/Instruments/InstrumentRack.cs:40` names the README as the clash list |

## 4. Conflicts

How to read "Verify". None of these steps were run in this review.
- "Play": open `unity/Assets/Scenes/PegTransfer.unity` and press Play (`unity/README.md:8-11`).
- "Launch with X": start the editor or a build with command-line switch X (`unity/README.md:41`).
- "Send quiz": from the repo root, `python3 unity/tools/ws_client.py --send-quiz --events-only --duration 30`.
- "Newest session": `ls -t sessions/*.jsonl | head -1`.

Types: A = one key, two meanings. B = one click reaches two systems. C = works in a mode where it should not. D = document and code disagree.

| # | Sev | Type | What happens | Evidence | Verify | Owner |
|---|---|---|---|---|---|---|
| K1 | high | B | On the board the mouse is the instrument and also the UI pointer. Every trip to the MIC button or a quiz option moves the active tip, and tip travel is what C sums into `path_m`. The OS pointer is not hidden or tied to the tip, so a grasp click lands on a card whenever the pointer happens to sit on it: the jaw does not move and a quiz option under the pointer is answered. Unanchored cards dock top-right, and reaching the right pegs moves the pointer up and right | Tip follows every mouse move: `unity/Assets/Scripts/Runtime/DesktopInput.cs:67-81`. Click gate: `:96`. Cards and MIC take clicks: `unity/Assets/Scripts/Overlay/OverlayRenderer.cs:597-605`, `:672-673`, `:750`, `:771`. Dock: `:857`. No `Cursor.` call anywhere. Path metric: `edu/scorer/score.py:432-439` in checkout `c-web` (PR #26). Design rule that cards take the mouse: `unity/docs/ui-reference.md:51` | Play. Send quiz. Move the mouse until the OS pointer is on option 2, then click to grasp. Expected on main: option 2 highlights, the jaw stays open, and the tip has moved with the pointer | B-main |
| K2 | high | C, D | Enter starts the peg task. The team decision on main says the peg `task_start` is the first grasp with no Enter key, and C confirmed that time runs from `task_start`. Enter before the first grasp makes `time_s` longer against C's 48 s target. The help line and the ready text still advertise Enter. A third story exists: the chole design uses Enter to end a task | Code: `unity/Assets/Scripts/Runtime/DesktopInput.cs:61`, help `:21`, ready text `:141`; `unity/Assets/Scripts/Runtime/PegTransferTask.cs:107`; `unity/README.md:32`. Decision: `COMMUNICATION.md:34` in checkout `out` (main 2b859cb). C's reply: `COMMUNICATION.md:34` in checkout `c-comm` (PR #35). Target: `contracts/tasks/fls_peg_transfer.json:6-10` in checkout `c-web`. Chole: `unity/docs/chole-cvs-design.md:75` | Play. Without touching the mouse buttons press Enter. The status line counts `t` and the newest session starts with a header and `task_start` | B-main |
| K3 | high | C | G / H / X work on the peg board in every phase, including a running assessed peg transfer. The session then carries `hook` or `scissors` pose lines and loses that hand's grasper lines. In the anatomy view, the only place with anatomy colliders, the same keys are dead and the instruments are hidden. So on main the hook and scissors cannot touch a structure from the keyboard | Keys: `unity/Assets/Scripts/Runtime/Instruments/InstrumentRack.cs:248-253`. Telemetry swap: `:148`, `:157`. Hidden when input is off: `:177`, `:266`. Input off in anatomy view: `unity/Assets/Scripts/Runtime/CaseView.cs:161`. Contact needs anatomy: `unity/Assets/Scripts/Runtime/Instruments/InstrumentBase.cs:12-14`. C sums every tool: `edu/scorer/score.py:435` in checkout `c-web` | Play. Grasp with the left hand to start. Press Tab, then H: the right hand becomes a hook mid-task. `grep -c '"tool":"hook"' <newest session>` is above 0. Press R, then V: the hook is gone and H does nothing | B-main |
| K4 | medium | B | With a hook or scissors equipped, one click or Space is read twice: by the rack for the instrument and by `DesktopInput` for the hidden, parked grasper. The hidden grasper toggles its jaw and tries a grab at its park point. If the other hand holds an object within 10 mm of that point, the hidden grasper takes it and the object vanishes with it. In idle that grab also starts the task | Two readers: `unity/Assets/Scripts/Runtime/DesktopInput.cs:96-97` and `unity/Assets/Scripts/Runtime/Instruments/InstrumentRack.cs:288-289`. Park point: `unity/Assets/Scripts/Runtime/Instruments/InstrumentRack.cs:199`. Grab: `unity/Assets/Scripts/Runtime/Grasper.cs:106-113`, `:140-148`. Reparent to the inactive tool: `unity/Assets/Scripts/Runtime/PegObject.cs:63`, `unity/Assets/Scripts/Runtime/Grasper.cs:100`. Cleanup on swap back only: `unity/Assets/Scripts/Runtime/Instruments/InstrumentRack.cs:141` | Read the two line ranges: neither checks the other. Runtime check needs a script that reads `Grasper.Closed` of the swapped-out grasper after one click | B-main |
| K5 | medium | C | R ends an attempt at once in every phase, assessed included, with no confirm. F9 in the same situation asks for a second press within 3 s. On a QWERTY layout R is the key between E (select right hand) and T (talk). Layout fact, not sourced | R: `unity/Assets/Scripts/Runtime/DesktopInput.cs:62`; `unity/Assets/Scripts/Runtime/PegTransferTask.cs:117-125`. F9 confirm: `unity/Assets/Scripts/Runtime/Playback/SessionPlayback.cs:110-114`. E: `unity/Assets/Scripts/Runtime/DesktopInput.cs:57`. T: `unity/Assets/Scripts/Overlay/OverlayRenderer.cs:97` | Play. Grasp, then press R once. The board resets. `python3 unity/tools/validate_session.py <newest session> --strict` reports the missing `task_end` | B-main |
| K6 | medium | C | Holding T shows "LISTENING  -  release to send" in idle, done, anatomy view and replay, but no `talk_start` is sent, so C never opens the microphone. If T is held across the first grasp, the `talk_end` is dropped too | Pill in any mode: `unity/Assets/Scripts/Overlay/OverlayRenderer.cs:500`, `:521-537`, text `:611`. Dropped when no task runs: `unity/Assets/Scripts/Runtime/TelemetryHub.cs:187-192`. Unpaired end dropped: `:215-218` | Play. Do not grasp. Hold T. The pill shows and the console prints "talk_start not sent: no task is running". A client on `ws://localhost:8765` receives nothing | B-main |
| K7 | medium | C | Number keys and option clicks are accepted on screen with no task running: the option highlights and the card leaves after 1 s, but no `overlay_answer` is written. In the anatomy view, where anchored quiz cards make most sense, no task can run, so every answer there is lost | Accept and mark: `unity/Assets/Scripts/Overlay/OverlayRenderer.cs:504-516`, `:443-472`. Dropped: `unity/Assets/Scripts/Runtime/TelemetryHub.cs:236-240`. No task in anatomy view: `unity/Assets/Scripts/Runtime/CaseView.cs:15`, `unity/Assets/Scripts/Runtime/PegTransferTask.cs:113` | Launch with `-case case_001`. Send quiz. Press 1. The option highlights. No new file appears in `sessions/` and the client prints no `overlay_answer` | B-main, C |
| K8 | medium | A, B | Left button and scroll change meaning by mode: jaw or blade toggle, hold to energise, orbit, UI click; tip depth or camera zoom. The orbit has no pointer-over-UI check, so in the anatomy view a press on a card or on the MIC button also turns the camera | Orbit and zoom: `unity/Assets/Scripts/Runtime/CaseView.cs:65-70`. Board check that the orbit lacks: `unity/Assets/Scripts/Runtime/DesktopInput.cs:46-50`, `:96`. Hook hold vs toggle: `unity/Assets/Scripts/Runtime/Instruments/Hook.cs:19`, `unity/Assets/Scripts/Runtime/Instruments/Scissors.cs:21` | Launch with `-overlayDebug -case case_001`. Press F3. Press on the hint card and drag: the camera orbits | B-main |
| K9 | low | A | V means "next case" and "leave the anatomy view". There is no direct way back. Main has two cases, so leaving `case_001` takes two presses and one extra case load. PR #34 adds `case_003`, which makes it three. R, Enter, M, Tab, G / H / X are dead in the anatomy view, so after "complete. Press R to go again" a learner who pressed V must cycle out first | Cycle: `unity/Assets/Scripts/Runtime/CaseView.cs:75-80`. Case list: `unity/Assets/Scripts/Runtime/CaseLoader.cs:76-94`; `assets/case_001`, `assets/case_002` in checkout `out`; `assets/case_003` in checkout `a-mri`. Input off: `unity/Assets/Scripts/Runtime/CaseView.cs:161`. Done text: `unity/Assets/Scripts/Runtime/DesktopInput.cs:144` | Play. Press V three times and count the views. In a case view press R: nothing happens | B-main |
| K10 | low | A | "Restart" is R on the board and O in replay. R does nothing in replay | `unity/Assets/Scripts/Runtime/DesktopInput.cs:62`; `unity/Assets/Scripts/Runtime/Playback/SessionPlayback.cs:52`, `:136`, `:284` | Play. F9. Press R: the replay clock does not change. Press O: it returns to 0.00 | B-main |
| K11 | low | D | The chole design says `F` cycles the right-hand tool. The code uses G / H / X on the active hand. Whoever builds the chole scene from the design will add a second tool-select scheme | `unity/docs/chole-cvs-design.md:30`; `unity/Assets/Scripts/Runtime/Instruments/InstrumentRack.cs:43-47` | Read both | lead |
| K12 | medium | C | R does not give the hand its grasper back. After R the status says "ready: grasp an object or press Enter to start" while the active hand may hold a hook that cannot grasp. By reading: the instrument's pose reset depends on the grasper sitting exactly at Home, and `DesktopInput` adds the same frame's mouse movement after the restart, so with a moving mouse the active instrument is shifted by Home minus Park (2 cm in, 2 cm down) and not reset | Restart resets graspers only: `unity/Assets/Scripts/Runtime/PegTransferTask.cs:120-121`. Rack test: `unity/Assets/Scripts/Runtime/Instruments/InstrumentRack.cs:269-279`. Movement added after R: `unity/Assets/Scripts/Runtime/DesktopInput.cs:62`, `:79-93`. Home and Park: `unity/Assets/Scripts/Runtime/Bootstrap.cs:44-45`, `unity/Assets/Scripts/Runtime/Instruments/InstrumentRack.cs:199` | Play. Press H. Move the tip. Press R while moving the mouse. The rack line still says "Holding hook". Note where the hook ends up. A click does not grasp | B-main |
| K13 | low | B | The F9 confirm prompt and the instrument help line are drawn at the same screen rectangle. The prompt appears only while a task runs, which is when the instrument line is also shown | `unity/Assets/Scripts/Runtime/Playback/PlaybackHud.cs:46`; `unity/Assets/Scripts/Runtime/Instruments/InstrumentRack.cs:320` | Play. Grasp. Press F9 once. Look at the left edge at mid height | B-main |
| K14 | low | C | F9 and F1 to F4 are function keys. On an Apple keyboard they need Fn unless a system setting is changed. Apple: "By default, the top row of keys on your Apple keyboard control different functions" [S1]. F9 is the fallback when live input fails, and it is not in the live help | `unity/Assets/Scripts/Runtime/Playback/SessionPlayback.cs:26-27`, `:50`; `unity/Assets/Scripts/Overlay/OverlayDebugKeys.cs:40-51`; help without F9: `unity/Assets/Scripts/Runtime/DesktopInput.cs:18-21` | On the demo machine press F9 with and without Fn | B-main |
| K15 | low | C | With `-overlayDebug`, F1 to F4 work in every mode. F1 shows a quiz card in assessed mode, and answering it writes `overlay_answer` into an assessed session. C's scorer flags that | No mode check: `unity/Assets/Scripts/Overlay/OverlayDebugKeys.cs:38-67`. Flag: `unity/Assets/Scripts/Runtime/Bootstrap.cs:163-164`. Scorer: `edu/scorer/score.py:470-475` in checkout `c-web` | Launch with `-overlayDebug -mode assessed`. Grasp. Press F1, then 1. `grep -c overlay_answer <newest session>` is 1 | B-main |
| K16 | low | C | A card with `"pause":true` stops physics time but not input. Tips still move and jaws still toggle. The telemetry clock also keeps running | Pause: `unity/Assets/Scripts/Overlay/OverlayRenderer.cs:368-377`. Unscaled movement: `unity/Assets/Scripts/Runtime/DesktopInput.cs:76-88`, jaw `:97`. Clock: `unity/Assets/Scripts/Runtime/TelemetryHub.cs:14-16` | Play. Grasp. `python3 unity/tools/ws_client.py --send '{"cmd":"overlay_show","id":"p1","kind":"hint","text":"pause test","pause":true,"ttl_s":10}' --duration 15`. Move the mouse | B-main, C |
| K17 | low | B | While the hook is energised by a held click, moving the OS pointer across a card cuts the hold, and leaving the card starts a new activation. One physical hold can then write `cut:<id>` twice for one structure. Not reachable on main today because of K3 | `unity/Assets/Scripts/Runtime/Instruments/InstrumentRack.cs:287-289`; `unity/Assets/Scripts/Runtime/Instruments/Hook.cs:49-60` | Read the lines. Becomes testable once the hook can reach anatomy | B-main |
| K18 | low | C | A tap on T has no minimum hold. Each tap in a running task writes `talk_start` and `talk_end`, and C's scorer counts every `talk_start` as one assist in practice mode | `unity/Assets/Scripts/Overlay/OverlayRenderer.cs:500`; `unity/Assets/Scripts/Runtime/TelemetryHub.cs:230-233`; `edu/scorer/score.py:445`, `:477` in checkout `c-web` | Play. Grasp. Tap T once. `grep -c talk_start <newest session>` is 1 | C, B-main |

### Checked, not a conflict

- No letter or function key is bound twice. Full set: Tab Q E W S R M (DesktopInput), G H X (rack), V (CaseView), T and 1 to 9 (overlay), F9 P O [ ] J L (replay), F1 to F4 (debug). Shift is a modifier for J / L and F4 only.
- Space and Enter are the uGUI "Submit" buttons (`unity/ProjectSettings/InputManager.asset:249-271`), but they cannot press a quiz option. Options use `Navigation.Mode.None` (`unity/Assets/Scripts/Overlay/OverlayRenderer.cs:769`), and uGUI selects a button on pointer down only when navigation is not None (`Runtime/UGUI/UI/Core/Selectable.cs:1211` in the editor's built-in `com.unity.ugui` 2.0.0, read from the Unity 6000.3.30f1 install). The MIC is an `EventTrigger` on an image, not a selectable (`unity/Assets/Scripts/Overlay/OverlayRenderer.cs:602-605`).
- A left click in the anatomy view does not toggle a jaw, and a click on the board does not orbit (`unity/Assets/Scripts/Runtime/CaseView.cs:59`, `:161`).
- A replay cannot record or be scored through input: live input is off (`unity/Assets/Scripts/Runtime/Playback/SessionPlayback.cs:284-286`) and the replay stops if a task starts (`:125-129`).
- Number keys are read only while an unanswered quiz card is up (`unity/Assets/Scripts/Overlay/OverlayRenderer.cs:504-505`).

## 5. PROPOSAL: one consistent scheme

This section is a proposal. No code was changed. Line references say where a change would go.

Rules:
1. A key means one thing. A mode can switch a key off. It never changes what the key means.
2. On the board the mouse is the instrument. Cards and the MIC button do not take the mouse there: answer with 1 to 9, talk with T. Hide the OS pointer on the board. In the anatomy view and in replay the mouse is a pointer. This narrows the rule at `unity/docs/ui-reference.md:51` to those two modes. Fixes K1, K17.
3. Left click or Space is "act with what the active hand holds". One reader only. Fixes K4.
4. A key that shows feedback must have the effect. No LISTENING pill and no accepted answer unless the event is written. Fixes K6, K7.
5. Anything that ends an attempt needs a second press within 3 s while a task runs, with one prompt style. Fixes K5.
6. A tool key is live only in a task that uses that tool. Fixes K3.
7. Esc always means "back to the live board". Fixes K9.

| Input | Meaning | Live in | Change from main |
|---|---|---|---|
| Mouse move, arrows | Move the active tip | Board | None |
| W / S, scroll | Tip depth on the board. Scroll zooms in the anatomy view | Board, anatomy view | None. The two scroll meanings stay; both are "closer / farther" |
| Tab, Q, E | Switch, left, right hand | Board | None |
| Left click, Space | Act with the held tool: grasper and scissors toggle, hook holds | Board | Skip the grasper toggle when the hand holds an instrument (`DesktopInput.cs:96-97`) |
| G, H, X, and C reserved for `clip_applier` | Pick the tool for the active hand | Tasks that use the tool. Off on the peg board | Gate at `InstrumentRack.cs:248-253`. Replace `F` in `chole-cvs-design.md:30` |
| First grasp | Start the task | Board idle | None |
| Enter | Not bound on the peg board. Reserved: Enter twice ends a chole task (`chole-cvs-design.md:75`) | Chole task only | Remove `DesktopInput.cs:61` and the Enter words at `:21`, `:141` |
| R | Restart what is on screen. Idle or done: at once. Running: R twice within 3 s. Replay: back to t = 0. Also returns both hands to graspers | Board, replay | `DesktopInput.cs:62`, `SessionPlayback.cs:136` (keep O as a second key), `InstrumentRack.cs:269-272` |
| M | Practice / assessed, before the start | Board idle | None |
| V | Next case | Board idle or done, anatomy view | None |
| Esc | Back to the live board: leaves the anatomy view from any case, exits a replay | Anatomy view, replay | New, at `CaseView.cs:58` and `SessionPlayback.cs:107`. Not run: check Esc in a full-screen build first. Fallback key: B |
| Left drag | Orbit | Anatomy view | Ignore a drag that starts on overlay UI (`CaseView.cs:65`) |
| Hold T | Ask the attending | Board running | Outside a running task show a one-line note, not the pill (`OverlayRenderer.cs:521-537`) |
| 1 to 9 | Answer the quiz card | Board running | Outside a running task leave the card unanswered (`OverlayRenderer.cs:504-516`, `:771`) |
| F9, plus one letter (suggest Y) | Replay on / off. Second press within 3 s while a task runs | Board, replay | Letter alias at `SessionPlayback.cs:50`. Move the prompt off the rack line (`PlaybackHud.cs:46`) |
| P, O, [ ], J, L, Shift, slider | Replay transport | Replay | None |
| F1 to F4 | Debug cards | Only with `-overlayDebug`, never in assessed mode | Mode check at `OverlayDebugKeys.cs:38-52`. Keep the flag out of the demo launch line |

Short paths in this table are under `unity/Assets/Scripts/Runtime/`, `unity/Assets/Scripts/Runtime/Instruments/`, `unity/Assets/Scripts/Runtime/Playback/`, `unity/Assets/Scripts/Overlay/` and `unity/docs/`, as in section 3.

## 6. PROPOSAL: two-line on-screen help

For the proposed scheme, board live (100 and 120 characters; the current pair at `unity/Assets/Scripts/Runtime/DesktopInput.cs:18-21` is 105 and 146):

```
Move tip: mouse or arrows   Depth: W/S or scroll   Hand: Tab (Q left, E right)   Act: click or Space
R twice: restart   M: practice/assessed (before start)   V: anatomy   F9: replay   Esc: back   Hold T: ask   1-9: answer
```

Drop-in for main as it is today, true without any other change except that it stops advertising Enter (109 and 121 characters):

```
Move tip: mouse or arrows   Depth: W/S or scroll   Hand: Tab (Q left, E right)   Grab/release: click or Space
R: restart, ends this attempt   M: practice/assessed (before start)   V: anatomy   F9: replay   Hold T: ask   1-9: answer
```

Notes:
- The ready text at `unity/Assets/Scripts/Runtime/DesktopInput.cs:141` becomes "ready: grasp an object to start the clock".
- In a task that uses tools, the rack line (`unity/Assets/Scripts/Runtime/Instruments/InstrumentRack.cs:307-313`) stays as the third line. It should not show on the peg board.
- Rendered width was not measured. The label wraps (`unity/Assets/Scripts/Runtime/DesktopInput.cs:105`), and the area is `max(380, Screen.width * 0.5 - 230)` px wide (`:110`), so both lines wrap on small windows.
- These IMGUI lines are not visible in a headset according to B's own note at `unity/docs/vr-input.md:123`. VR help is out of scope here.

## 7. Not checked

- Nothing was run. No Unity, no Play mode, no key was pressed. Every "Verify" step is untested.
- Branches of other B sessions. Some findings may already be fixed there.
- Rendered text widths, HUD overlap on real window sizes, pointer behaviour at screen edges, Windows keyboards, Unity editor shortcut interference in the Game view.
- Whether Esc is safe in a full-screen build.
- VR and gamepad input: none exists on main.
- C's live overlay sender: PR #26 holds the scorer, tests and a fake-session tool only (`grep -rn overlay_show edu` in checkout `c-web`), so when C sends quiz cards is unknown.
- uGUI behaviour was read from the editor's built-in package source, not from the project's package cache, and not run.
- K4's lost-object case and K12's pose shift come from reading the update order (`[DefaultExecutionOrder(50)]` at `unity/Assets/Scripts/Runtime/Instruments/InstrumentRack.cs:25`). Not reproduced.
- No claim here is about surgery, FLS or a published metric. The 48 s figure is quoted from C's task file only, not checked against its source.

## 8. Sources

- [S1] Apple Support, "How to use the function keys on your Mac", https://support.apple.com/en-us/102439 . Opened in this run. No PMID or DOI.
- Unity `com.unity.ugui` 2.0.0 source, local file in the Unity 6000.3.30f1 install: `PackageManager/BuiltInPackages/com.unity.ugui/Runtime/UGUI/UI/Core/Selectable.cs:1205-1216`, `.../Core/Button.cs:65-72`, `:149-160`, `.../EventSystem/InputModules/StandaloneInputModule.cs:470-482`.

## Changes for code owners

| # | Change | File:line | Owner | Verify |
|---|---|---|---|---|
| 1 | Remove the Enter start and its help words (K2) | `unity/Assets/Scripts/Runtime/DesktopInput.cs:61`, `:21`, `:141`; comment at `unity/Assets/Scripts/Runtime/PegTransferTask.cs:107` | B-main | Play. Press Enter in idle: phase stays "ready", no new file in `sessions/` |
| 2 | Board live: cards and MIC stop taking the mouse, OS pointer hidden (K1, K17) | `unity/Assets/Scripts/Overlay/OverlayRenderer.cs:600`, `:673`, `:750`; `unity/Assets/Scripts/Runtime/DesktopInput.cs:96` | B-main | Play. Grasp to start a task. Send quiz. Click with the pointer on an option: the jaw toggles and the client prints no `overlay_answer`. Press 2: the client prints `overlay_answer` with `"choice":1` |
| 3 | Tool keys off on the peg board, on where anatomy is (K3) | `unity/Assets/Scripts/Runtime/Instruments/InstrumentRack.cs:248-253`, `:266`; `unity/Assets/Scripts/Runtime/CaseView.cs:161` | B-main, B-parallel for the chole scene | Peg task: press H, then `grep -c '"tool":"hook"' <newest session>` is 0. Chole scene: H then touch `cystic_duct`, pose lines show `"contact":"cystic_duct"` |
| 4 | One reader for click and Space when an instrument is held (K4) | `unity/Assets/Scripts/Runtime/DesktopInput.cs:96-97` | B-main | Press H, click three times, read `Grasper.Closed` of the swapped-out grasper by script: false |
| 5 | R needs a second press within 3 s while a task runs (K5) | `unity/Assets/Scripts/Runtime/DesktopInput.cs:62` | B-main | Grasp, press R once, finish the task: the session ends with `task_end` |
| 6 | R gives both hands their graspers back; replace the Home-equality test with an explicit reset (K12) | `unity/Assets/Scripts/Runtime/PegTransferTask.cs:117-125`; `unity/Assets/Scripts/Runtime/Instruments/InstrumentRack.cs:269-272` | B-main | Press H, press R while moving the mouse: active tool is the grasper at its start pose |
| 7 | LISTENING pill only when `talk_start` was written; a short note otherwise (K6) | `unity/Assets/Scripts/Overlay/OverlayRenderer.cs:521-537`; wiring at `unity/Assets/Scripts/Runtime/Bootstrap.cs:159` | B-main | Hold T in idle: no pill. Hold T in a running task: pill, and `talk_start` in the session |
| 8 | Do not accept a quiz answer when no task runs (K7) | `unity/Assets/Scripts/Overlay/OverlayRenderer.cs:504-516`, `:771` | B-main | Launch with `-case case_001`. Send quiz. Press 1: the card stays unanswered |
| 9 | Do not send quiz cards outside a running task, or say how anatomy-view answers should be recorded (K7) | No sender exists in PR #26. The rule belongs with Contract 4, `AGENTS.md:129-157` in checkout `out` (owned by C) | C | Read C's sender when it lands: a quiz `overlay_show` is sent only between `task_start` and `task_end` |
| 10 | Orbit ignores a drag that starts on overlay UI (K8) | `unity/Assets/Scripts/Runtime/CaseView.cs:65` | B-main | Launch with `-overlayDebug -case case_001`. F3. Drag on the card: camera still |
| 11 | Esc (or B) returns to the board from any case and exits replay (K9) | `unity/Assets/Scripts/Runtime/CaseView.cs:58`; `unity/Assets/Scripts/Runtime/Playback/SessionPlayback.cs:107` | B-main | Launch with `-case case_001`. Press Esc: peg board, R works |
| 12 | R also restarts a replay; O stays (K10) | `unity/Assets/Scripts/Runtime/Playback/SessionPlayback.cs:136` | B-main | F9, wait, press R: clock shows 0.00 |
| 13 | Move the replay message off the instrument line (K13) | `unity/Assets/Scripts/Runtime/Playback/PlaybackHud.cs:46` or `unity/Assets/Scripts/Runtime/Instruments/InstrumentRack.cs:320` | B-main | Grasp, press F9 once: the prompt is readable |
| 14 | Letter alias for F9 and F9 in the live help (K14) | `unity/Assets/Scripts/Runtime/Playback/SessionPlayback.cs:50`, `:107`; `unity/Assets/Scripts/Runtime/DesktopInput.cs:20-21` | B-main | On an Apple keyboard press the letter without Fn: replay starts |
| 15 | Debug keys refuse quiz and hint cards in assessed mode; flag stays out of the demo command (K15) | `unity/Assets/Scripts/Overlay/OverlayDebugKeys.cs:38-52`; `unity/Assets/Scripts/Runtime/Bootstrap.cs:163` | B-main | Launch with `-overlayDebug -mode assessed`. F1: no card |
| 16 | Decide whether input is held during an overlay pause, or stop sending `"pause":true` (K16) | `unity/Assets/Scripts/Overlay/OverlayRenderer.cs:368-377`; `unity/Assets/Scripts/Runtime/DesktopInput.cs:76-97` | B-main, C | Send the K16 command during a task and move the mouse |
| 17 | Decide whether a talk shorter than a set length counts as an assist (K18) | `edu/scorer/score.py:445`, `:477` (PR #26) | C | Score a fake session with a 0.1 s `talk_start` / `talk_end` pair in practice mode and read `assists` |
| 18 | Replace the two help lines with section 6 | `unity/Assets/Scripts/Runtime/DesktopInput.cs:18-21`, `:141` | B-main | Play. Read the top-left text against section 3 |
| 19 | Point the README controls table at this file, or add G / H / X, F9 and the replay keys | `unity/README.md:25-37` | lead | Read the table against section 3 |
| 20 | Chole design: tool keys G / H / X / C in place of `F`; state that Enter twice ends the task | `unity/docs/chole-cvs-design.md:30`, `:75` | lead | Read both lines against section 5 |
