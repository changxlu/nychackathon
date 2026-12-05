# Demo runbook: B's Unity part

Reviewed by AI agents in reviewer roles (surgeon, product design). Not a clinician sign-off. Not for clinical use. AI agents also wrote it. Code references are to main at commit f507f4c unless stated. On main ffee2b9, C removed the web pages and the voice panel (`edu/README.md:47` there). Steps that used them (P13, P14, 1:55 to 3:00, D3, 3C steps 4 and 5) now say what to do instead.

How to show the Unity part in three minutes with C's official demo running, and what to do when it fails. The script covers peg transfer, replay, the chole_cvs scene on F2, a card from C's attending, and the score from C's server. Every key, flag and command below was checked against the code or a README. No person and no agent pressed these keys in this review: Unity was not started (section 5). Paths are relative to the repo root.

This edit re-based the runbook on f507f4c (merge of PR #112), read with `git show` in checkout `out`. Nothing was run. The first draft read a3fa0a5 (checkout `pr23`), 32db717 and 07bb5b0; its runs stay in section 6, labelled. At the end of this edit `origin/main` was 18e7cf9. Between the two, no file under `unity/Assets`, `unity/README.md`, `unity/tools/README.md`, `AGENTS.md`, `edu/demo.py` or `edu/attending/runner.py` changed. `edu/app/` and `edu/attending/engine.py` did (C's chole launch and case picker, by commit title), so C's line numbers there may have moved.

**Status on main 786f22e (dry run 05:25, 5 Dec, headless Unity with `-site charite_or -taskLaunch` against `edu.app --live`; no person pressed keys, no headset, no microphone). Read this first: it replaces the ffee2b9 block below where they disagree.**
- **Switches need a terminal launch.** `-site`, `-taskLaunch` and `-userId` are read from the editor's own command line; Unity Hub passes none. Without `-taskLaunch`, C's launch gets no reply (`/api/live` shows `"reason": "no_reply"`). Close the project, then: `/Applications/Unity/Hub/Editor/6000.3.30f1/Unity.app/Contents/MacOS/Unity -projectPath "$PWD/unity" -taskLaunch -site charite_or`, open PegTransfer.unity, Play (`unity/README.md:53`).
- **Voice is back** (C's PR 185): open http://localhost:3000/voice in Chrome, allow the microphone once (Chrome's speech service needs a network). Hold T only after the first grasp: `talk_start` is not written before `task_start`, so an earlier question never reaches C. Each spoken or typed question counts as an assist in practice. Microphone and speech were not tested with Unity.
- **The attending's own words need `ANTHROPIC_API_KEY`** in the shell that runs C's app. Without it, questions outside C's fixed answers get "I do not have an answer to that yet. Ask about the controls or the next step." (seen in the dry run).
- **`task_launch` works** with `-taskLaunch`: `POST /api/launch` is accepted, and refused with `task_running` mid-task. Rule 4 and the launch "Do not" bullet no longer apply when the flag is on.
- **Chole has 8 steps now.** A full scripted run writes all 8 with 0 critical contacts (PR 193); C's score then reads `"pass": null` with flag `no_sourced_targets` (no published chole target), not `false`. Script 2:15 to 2:50: say "no published target, so no pass line". A partial attempt still reads `false` with `missing_step:` flags. Retraction now uses neck traction too (`unity/docs/chole-steps.md`).
- **The duodenum is drawn see-through** in chole and keeps its collider (PR 192). The HUD says so; hook contact with it is written as raw pose `contact`, never `critical_contact`.
- **F9 after a task was refused** on main before PR 194: C's app writes `<id>.overlay.jsonl` into `sessions/` at `task_end`, and F9 picked it. Fixed in PR 194 (pull before the demo); drill D21 no longer applies.
- **Room:** `-site charite_or` places the OR, table and skin around the case (display only, no colliders), credit bottom left. Seen placed around case_001.
- **Ports:** 8765 (Unity) and 3000 (C's app) must be free; on the test machine 3000 was already held by another app. Check both in P6. `edu.demo` itself was not run in this dry run (its simulator URL is fixed to 8765).

**Status on main ffee2b9 (checked 02:45, 5 Dec):**
- C deleted `edu/app/static/app.js` and `style.css`. `index.html` is now a placeholder. Every browser page is gone: Practice, Courses, score, replay, Program and Insurer. The server and its `/api/...` routes still work. `edu.demo` still opens http://localhost:3000 (P12, section 0 "Official demo command"), but shows only the placeholder.
- Voice does not run. Unity still sends `talk_start`, but nothing answers, and in practice each one still counts as an assist. The section 0 Voice row, the old P14 voice rehearsal, script 1:55 to 2:10, and the spoken-reply part of rule 7 no longer apply. The `task_end` part of rule 7 still holds.
- Score page (script 2:15 to 3:00): replaced by the JSON at `/api/attempts/<id>/score`. The old "No verdict" was wrong even on f507f4c: the demo chole attempt has only step 1 of 8, so it gets `"pass": false`.
- P13, the 0:00 state and D3: the page texts "Simulator connected.", "Ask the attending" and "Allow microphone" no longer exist. Use `/api/live` and its `connected` value.
- `task_launch` (section 0 row, rule 4, the launch "Do not" bullet, change 15): the button is gone. `POST /api/launch` remains, and Unity still ignores the command.
- Insurer and Program (section 0 row, rule 3, change 16): the pages are gone. `/api/insurer` and `/api/program` still count C's fakes, synthetic files and `mock_` learners. `server.py:205-212` is now `:247-254`.
- Rule 2, rule 8, and 3C steps 4 and 5: there is no Courses, score, attempt or replay page. The same data is at `/api/catalog`, `/api/attempts/<id>/coaching` and `/api/attempts`.
- Script 1:15 to 1:25: the chole HUD may add a line naming context organs hidden from the camera (`ContextOrganClearance.cs:80`). Script 0:00 to 0:45: the graspers may show A's grasper model instead of the plain shapes, with the tint copied (commit 84cf2c6). Neither was checked in Unity.
- Same meaning, moved lines: `edu/attending/engine.py:165` is `:178`; `server.py:55`, `:83` are `:56`, `:85`; every `edu/README.md` line cited after `:46` is +2 (`:76` is `:78`, `:103` is `:105`, `:130-139` is `:132-141`).
- Wrong at f507f4c and fixed here: D7 now cites `CaseView.cs:72-75`, the real V guard.
- Every other finding was re-checked on ffee2b9 and still holds: the other section 0 rows, P1 to P11 and P15 to P19, script keys 0:00 to 1:55 and 2:10 to 2:15, rules 1, 5 and 6, drills other than D3 and D7, 3A, 3B, 3C steps 1 to 3 and 6, and changes 3, 4, 6 to 11, 13, plus the substance of 16 and 17.

## 0. What changed on main after a3fa0a5

| Item | On f507f4c | Effect on the demo |
|---|---|---|
| Official demo command | `python -m edu.demo` (`AGENTS.md:95`). Opens C's web app at http://localhost:3000 with the live link on, runs C's attending on Unity's socket, and adds a generated mock cohort unless `--no-mock` (`edu/demo.py:1-16`, `:55-78`) | The script runs with it (P12, section 2). `--no-headset` is the Unity-down fallback only: it starts a replay server on 8765, the port Unity holds in Play mode (`edu/demo.py:63-68`) |
| Chole scene | F2 on the board, with no task running, opens `chole_cvs` on case_001 (`CholeConfig.cs:33`, `:73`; `CholeCvsTask.cs:17-30`). The first tool action starts the task, Enter ends it with `task_end`, R aborts, F1 goes back to the board (`CholeConfig.cs:74-78`; `CholeCvsTask.cs:170-176`). Only `retract_gallbladder` completes (`unity/README.md:25`) | Script segment 1:15 to 2:15 |
| C's attending | Runs inside `edu.demo` (`edu/app/live.py:20`, `:47-49`). Chole card `q_cvs_triangle` fires on `step_complete:retract_gallbladder`, pinned to the gallbladder (`edu/data/quiz/chole_cvs.json:6-14`). Peg cards fire on `step_complete:transfer_out` and `drop` only (`edu/data/quiz/fls_peg_transfer.json:8`, `:17`) | The card in the script comes from the chole retraction. One peg transfer triggers no card. B's `ws_client.py` sender is now a backup only (D22) |
| Voice | Runs in C's browser page with `--live`, which `edu.demo` turns on. Hold T in Unity, the page listens, speaks the answer and sends it to Unity as a `caption` (`edu/README.md:130-139`; `edu/app/static/app.js:136-228`). Needs Chrome or Edge, a network connection and microphone permission (`edu/README.md:132`, `:136`). Tested only with stand-ins, not with Unity or a real microphone (`edu/README.md:139`). `edu/README.md:76` still says voice is not built | Gone on ffee2b9: C deleted `app.js`, so nothing listens to T and no answer comes. The voice segment is cut. In practice each `talk_start` still counts as an assist (`edu/README.md:103`), so do not press T |
| Overlay logs in `sessions/` | `edu.demo` writes `sessions/<session_id>.overlay.jsonl` (`edu/demo.py:71-72`) at the session header, on every command sent, on every answer, and at `task_end` (`edu/attending/runner.py:53`, `:58-59`, `:67`, `:78`). Line 1 holds only `schema_version` and `session_id` (`edu/attending/engine.py:165`) | When that write is the newest, F9 picks the log and refuses it: "breaks the telemetry contract", first problem the missing `user_id` (`SessionPlayback.cs:321-332`; `SessionRecording.cs:389-403`). The pose check at `SessionPlayback.cs:334` is never reached. Drill D21 |
| Late join | A client that connects during a task now gets the header first, then lines from that moment on (`TelemetryHub.cs:38-45`; `Core/WsServer.cs:6`). `unity/README.md:59` and `unity/tools/README.md:82` still say it does not | A late client misses earlier events, so cards for earlier steps never fire (D5) |
| `task_launch` | C's page shows Learner, Mode and "Start in the simulator" (`edu/app/static/app.js:110-128`). Unity ignores the command (`OverlayRenderer.cs:455-456`) | Presenter rule 4 |
| Camera | Right-drag pans, right button plus scroll moves in or out, Backspace or Home resets (`ScopeCamera.cs:5-9`, `:28-29`, `:46`) | Presenter rule 5 |
| Headset | Headset input sits inside `#if SURGSIM_XR` (`Vr/XrDeviceHandSource.cs:1`). `unity/ProjectSettings` does not define the symbol (git grep on f507f4c). `unity/Packages/manifest.json` has no XR package | Desktop only. Say "desktop fallback" (rule 1) |
| `drop` | Written only when a released object comes to rest out of reach (0.100 m by 0.070 m from the board centre) or falls off the table. The object returns at the front edge (`PegObject.cs:53-55`, `:190`, `:210`, `:222-228`; `unity/tools/README.md:44`) | A fumble within reach is not a drop (D15) |
| Samples | One Unity recording, `unity/tools/samples/s_20261205_052700.jsonl` (autopilot, `unity/tools/README.md:69`), plus generated files with `synthetic` in the name (`unity/tools/samples/README.md:3`) | Below, `<rec>` means `s_20261205_052700.jsonl` |
| `sessions/` in git | C's `fake_peg.jsonl` and `fake_peg_assessed.jsonl`, both `user_id` u_01 (line 1 of each) | On a fresh clone F9 plays C's fake as "Recorded assessed attempt of fls_peg_transfer (case_000) by u_01" (`PlaybackHud.cs:44-47`; `product-review.md` 6.1). P15 is mandatory |
| Cases | case_001 to case_004 (`assets/*/manifest.json`). case_003 is MR, with a low-confidence line (`CaseView.cs:233-235`). V cycles the board, each case, then the board (`CaseView.cs:10`, `:99-103`) | V takes five presses to get back. Do not cycle V on stage |
| Insurer and Program pages | Built from every `*.jsonl` in `sessions/`, `unity/tools/samples/` and the mock cohort folder (`edu/demo.py:38-40`, `:74`; `edu/app/server.py:205-212`). Assessed u_01 rows include `sessions/fake_peg_assessed.jsonl` and `unity/tools/samples/s_peg_assessed_synthetic.jsonl` (line 1 of each). Neither `edu/reports/` nor `app.js` nor `server.py` contains "mock" or "generated" (git grep on f507f4c) | Presenter rule 3 |
| `-replay -replayLoop` | Fixed: a switch after `-replay` means "latest" (`SessionPlayback.cs:155-160`) | Any flag order works |

## 1. Pre-flight checklist (start 30 minutes before)

Run from the repo root unless a step says otherwise. Order matters: P15 must be the last step that writes a session.

| # | Check | Command or action | Expected | Source |
|---|---|---|---|---|
| P1 | Latest main | `git pull` on `main` | Clean pull. Note the commit | AGENTS.md 2.9 |
| P2 | Python packages | `pip install -r unity/tools/requirements.txt` and `pip install -r edu/requirements.txt`, then `python3 -c "import websockets; print(websockets.__version__)"` | `16.0` | `unity/tools/README.md:3-7`; `edu/README.md:58`, `:164` |
| P3 | B's preflight | `python3 unity/tools/preflight.py` | No FAIL row, exit 0. Each problem prints its fix command. Not run in this review | `unity/tools/DEMO_TOOLS.md:7-9` |
| P4 | Tool tests | `python3 -m unittest discover -s unity/tools/tests` | `OK`. Count and time: not run: build checks are run later by the lead, serially | `unity/README.md:79` |
| P5 | Recorded sample is valid | `python3 unity/tools/validate_session.py unity/tools/samples/s_20261205_052700.jsonl --strict --strict-rate` | Line starting `OK:`, exit 0 | `unity/README.md:99`; `unity/tools/README.md:21` |
| P6 | Port 8765 free | `lsof -nP -iTCP:8765 -sTCP:LISTEN` | No output (exit 1). Anything listed: stop it (an old `replay_server.py`, `edu.demo --no-headset`, another editor) | `TelemetryHub.cs:50`, `:113-122`; `edu/demo.py:63-68` |
| P7 | Optional full self-test, editor closed | `unity/cs-tests/playtest.sh` | `PLAYTEST PASS`. Not timed in this review | `unity/README.md:82-92`; `unity/cs-tests/playtest.sh:119` |
| P8 | Editor and scene | `git lfs pull`. Unity Hub, Unity 6000.3.30f1, open the `unity` folder, open `Assets/Scenes/PegTransfer.unity` | Console has no red errors | `unity/README.md:5-9` |
| P9 | Game view size | Set the Game view to 1920x1080 or maximise it | Cards, captions and the top-left text do not overlap. The overlay lays out for 1920x1080 | `OverlayRenderer.cs:128`, `:731` |
| P10 | Press Play | Play | Peg board, two graspers, top-left "Not for clinical use. Simulated training task.", bottom-left "Not for clinical use", bottom-right "MIC (hold T)" | `unity/README.md:12`; `DesktopInput.cs:174`; `OverlayRenderer.cs:745-755` |
| P11 | Practice mode | Read the status line | `[practice]` and `ready: grasp an object to start`. If `[assessed]`, press M while ready | `DesktopInput.cs:118`, `:180`, `:203` |
| P12 | Start C's demo (terminal T1) | `python -m edu.demo` (add `--no-mock` only under rule 3) | Prints `Coaching and answers: ...` and `Open http://localhost:3000`; the browser opens. On ffee2b9 it shows only a placeholder ("The pages are being rebuilt"). Unity status shows `ws clients: 1` | `AGENTS.md:95`; `edu/demo.py:62`, `:69-78`; `DesktopInput.cs:185` |
| P13 | Live link | Open http://localhost:3000/api/live on the Unity machine. On ffee2b9 there is no Practice page and no microphone panel | JSON with `"connected": true` | `edu/app/server.py:24`, `:377-378`; `edu/app/live.py:68-70` (ffee2b9) |
| P14 | Chole rehearsal (no voice on ffee2b9) | F2. Q. Left click on the gallbladder to close on it (starts the task). Pull as in segment 1:25 to 1:55 until `[x] retract_gallbladder` shows and C's card appears, press 1. Press Enter, note the `Saved:` session ID, then F1. Do not press T | `Saved: .../sessions/s_<id>.jsonl`. http://localhost:3000/api/attempts/s_<id>/score returns score JSON, not an error | `CholeCvsTask.cs:175`, `:184-190`; `CholeHud.cs:88-89`; `edu/app/server.py:16`, `:467-470` (ffee2b9) |
| P15 | Rehearsal recording (mandatory) | On the board: grasp one object, place it on a right peg, press R. Do not talk | A new `sessions/s_<UTC date>_<time>.jsonl`. It is the newest file, so F9 has a real recording if live input fails later | `TelemetryHub.cs:151-188`, `:219`; `SessionPlayback.cs:636-670`; `unity/README.md:19` |
| P16 | Newest session | `ls -t sessions/*.jsonl \| head -3` | Your P15 file is first. Not `fake_peg*`, not an `.overlay.jsonl`, not the P14 chole file | `SessionPlayback.cs:636-670` |
| P17 | Fn+F9 | On an Apple keyboard press Fn+F9, read the banner, press Fn+F9 to close | `REPLAY of s_<your P15 id>` opens and closes. Plain F9 may be a media key | [S1]; `SessionPlayback.cs:60`, `:164-177`; `PlaybackHud.cs:37` |
| P18 | Same machine | Unity, `edu.demo` and the browser on one machine | Unity listens on loopback only | `Core/WsServer.cs:76-77`, `:105` |
| P19 | Optional backstage monitor (terminal T2) | `python3 unity/tools/ws_client.py --events-only` | `# connected to ws://localhost:8765`; status shows `ws clients: 2` | `unity/tools/README.md:91`; `DesktopInput.cs:185` |

Do not, during the demo:
- Press H, X or G on the peg board. They swap the active hand's tool (`InstrumentRack.cs:54-55`, `:70`, `:338-343`), and that hand then streams hook or scissors poses inside a peg session (`unity/README.md:48`).
- Send `task_launch` from C's server. Unity ignores it (`OverlayRenderer.cs:455-456`). Set the mode with M in Unity. (The launch panel at `edu/app/static/app.js:110-128` is gone on ffee2b9.)
- Press T during a task. On ffee2b9 no voice page listens, and in practice each `talk_start` still counts as an assist (`edu/README.md:103`).
- Hold T before the first grasp or tool action. Unity writes no `talk_start` outside a task (`TelemetryHub.cs:28-29`, `:248-251`), but the LISTENING pill lights on any T press (`OverlayRenderer.cs:654`, `:678-690`).
- Launch with `-overlayDebug`. Its F1 to F4 cards are hand-test fixtures (`OverlayDebugKeys.cs:7`; `unity/README.md:55`), and it turns off F1 and F2 for the chole scene (`CholeCvsTask.cs:17-18`, `:153`).
- Write a capture into `sessions/`. The example at `unity/tools/README.md:99` does. F9 would pick it (D11).
- Copy samples into `sessions/` (`unity/tools/samples/README.md:3`).
- Cycle V on stage: five presses, four case loads (`CaseView.cs:99-103`).
- Open C's `/api/program` or `/api/insurer` (rule 3). The pages are gone on ffee2b9.

## 2. Three-minute script (Unity part)

Presenter rules:
1. Say "desktop fallback" out loud at the start. The demo target is a tethered headset (`AGENTS.md:64`), but headset input is compiled out (`Vr/XrDeviceHandSource.cs:1`) and no XR package is installed (`unity/Packages/manifest.json`).
2. Say "peg transfer drill". The status line reads "FLS peg transfer" (`DesktopInput.cs:180`). C's catalog (the old Courses page, gone on ffee2b9) uses the FLS program's name and says tasks are "scored against the published FLS proficiency levels" (`edu/app/catalog.json:5-6`). Nothing here is an FLS test, and no wording may imply an official certification (`AGENTS.md:60`). If a peg score shows `"pass": true` or `false`, say it compares one simulated attempt with a box-trainer training level (`contracts/tasks/fls_peg_transfer.json:9`; `edu/README.md:95`).
3. Do not open the insurer or program data (`/api/insurer`, `/api/program`; the pages are gone on ffee2b9) until C stops counting generated attempts. Today their assessed u_01 rows include C's fake and B's synthetic sample, and the `mock_` learners are generated (section 0). If you must show the insurer view, start `python -m edu.demo --no-mock` in P12 and say first that the u_01 rows include generated files. "Assessed" there is self-selected with M (`DesktopInput.cs:118`) under the one learner ID u_01 (`TelemetryHub.cs:70`).
4. Do not send a launch from C's server (`POST /api/launch`; the page button is gone on ffee2b9). Unity ignores `task_launch` (`OverlayRenderer.cs:455-456`), which AGENTS.md allows until B and C test it together (`AGENTS.md:147`).
5. After a right-drag, press Backspace to put the camera back (`ScopeCamera.cs:28-29`, `:46`).
6. On the insurer value, say what the record is for, not a proven result. `PLAN.md:21` says the evidence that VR scores predict OR performance is still to be built. Never say a score lowers premiums or certifies anyone (`AGENTS.md:60`, `:186`).
7. Wait for the caption before Enter or R. A spoken reply that lands after R rewrites the overlay log, and F9 then picks it and refuses it (`edu/attending/runner.py:67`, `:78`; D21). The script has no talk before F9.
8. Do not read C's coaching tips aloud (`/api/attempts/<id>/coaching`; no score page on ffee2b9). One of them (`edu/data/rubrics/chole_cvs.json:24`) is flagged in `chole-cvs-clinical-review.md` row 4.

State at 0:00: Play mode, board idle and `[practice]`, P15 done, `edu.demo` running (`ws clients: 1`), a browser tab on http://localhost:3000/api/live showing `"connected": true`, Game view focused (click it once; a click away from an object only closes the empty jaw, click again to open).

| Time | Do (exact keys) | Audience sees | Say | Code |
|---|---|---|---|---|
| 0:00 to 0:10 | Nothing | Board, two graspers, both "Not for clinical use" labels, MIC button | "Desktop fallback of the trainer. Training only, never clinical." | `DesktopInput.cs:174`; `OverlayRenderer.cs:745-755` |
| 0:10 to 0:45 | The left grasper (blue tint) is active at start. Move the mouse until its tip is over a front-left object and the jaws turn yellow. Left click to grasp. W or S (or scroll) for depth. Carry it over a right peg, left click to release | Status `move all objects to the right pegs (0/6)`, then `(1/6)` after the place; `t=` counts up | "The first grasp starts the clock. Tool poses go to a file and to C's service at 30 Hz. Unity computes no score." | `Bootstrap.cs:46-47`; `DesktopInput.cs:62`, `:155-156`, `:204`; `Grasper.cs:292-294`; `PegTransferTask.cs:149`; `TelemetryHub.cs:102`, `:151-188` |
| 0:45 to 0:50 | Press R | Board resets, status `ready: grasp an object to start` | "R ends the attempt. The file closes without `task_end`, so the record shows it was not finished." | `DesktopInput.cs:117`; `PegTransferTask.cs:153-155`; `TelemetryHub.cs:219` |
| 0:50 to 1:15 | Fn+F9. Then P (pause), L (forward 2 s), ] (2x), J (back 2 s). Fn+F9 to close | Red frame, `REPLAY of s_<id>`, "Recorded practice attempt of fls_peg_transfer (case_000) by u_01. Playback only: not a live attempt, nothing is recorded or scored from it.", yellow "no task_end event: the attempt was aborted or not finished", the note that peg objects are hidden, the event list | "Instant replay of the attempt just aborted. A replay never records or scores." | `SessionPlayback.cs:55-56`, `:164-177`, `:188-198`; `PlaybackHud.cs:37`, `:44-47`, `:116-126`, `:155`; `SessionRecording.cs:300` |
| 1:15 to 1:25 | Press F2 | case_001 loads as the task scene. Top-left: "Not for clinical use. Training only. De-identified public scan.", "cystic duct, cystic artery, common bile duct: hand-modeled teaching shapes, not from the scan", `chole_cvs (simulated) on case_001 [practice]  ready: the first tool action starts the task`, the step list. On ffee2b9 also a line naming context organs hidden from the camera, if any (`ContextOrganClearance.cs:80`, `CholeHud.cs:66-70` there) | "Gallbladder exercise on a de-identified public CT. The duct, the artery and the common bile duct are hand-modeled teaching shapes, and the screen says so." | `CholeConfig.cs:33`, `:73`; `CholeHud.cs:25`, `:49-52`, `:69-74`, `:98-107`; `assets/case_001/manifest.json` |
| 1:25 to 1:55 | Press Q (left grasper; the right hand holds the hook). Move the tip onto the gallbladder and left click to close on it: this starts the task. Move the tip away (mouse up) until the gallbladder swings by 20 degrees or more, then hold still for 1 s. When the card appears, press 1 | `[x] retract_gallbladder` in the step list. C's quiz "Which triangle must be cleared next?" pinned to the gallbladder, with an outline. The chosen option shows | "C's attending picked this card when the step completed. Unity only draws it. The answer is written into the session." | `CholeConfig.cs:60-62`; `GallbladderRetraction.cs:10-14`, `:33`, `:43`; `CholeCvsTask.cs:184-190`; `unity/README.md:25`; `edu/data/quiz/chole_cvs.json:6-14`; `OverlayRenderer.cs:590-602`, `:664`; `TelemetryHub.cs:305-309` |
| 1:55 to 2:10 | Cut on ffee2b9: C removed the voice page, so no answer comes. Do not press T (it still counts as an assist). Point at the MIC button | MIC button, bottom-right | "Push-to-talk is wired in Unity. Unity reports only the button. C's voice page is being rebuilt." | `OverlayRenderer.cs:750-755`; `edu/README.md:103`; `edu/README.md:47` (ffee2b9) |
| 2:10 to 2:15 | Press Enter | `ended. R: go again` and `Saved: .../sessions/s_<id>.jsonl` | "Enter ends the task. That file is the record." | `CholeConfig.cs:75`; `CholeCvsTask.cs:175`, `:243-249`; `CholeHud.cs:54`, `:88-89` |
| 2:15 to 2:50 | Switch to the browser. Open `http://localhost:3000/api/attempts/s_<id>/score`, with the ID from the `Saved:` path. On ffee2b9 there is no score page, only this JSON | `"pass": false`, each measure, `quiz`, `assists`, `flags` with `missing_step:` for steps 2 to 8, and lines "Step not completed: ..." | "Every number here is computed in code from that file. It reads false because the build has only step 1 of 8 today, and the scorer needs every step. Chole has no published numeric target yet." | `edu/scorer/score.py:438-443`, `:497-498`; `edu/README.md:88`; `unity/README.md:25`; `edu/app/server.py:16`, `:467-470` (ffee2b9) |
| 2:50 to 3:00 | Stop here | Score JSON | "De-identified public scan, simulated, not for clinical use. Code computes the numbers; the AI only words coaching." | `AGENTS.md:60`, `:186`; `edu/README.md:128` |

If grasping fails between 0:10 and 0:45: press R, then Fn+F9. F9 replays the newest file: the P15 rehearsal or the attempt just aborted. If a task is still running, F9 asks for a second press within 3 s (`SessionPlayback.cs:164-176`).

If F2 fails or the retraction will not hold: R if a task runs, then F1, and go to 2:15 with the P14 session ID. Say it was recorded before the demo.

Do not try all 12 transfers on stage. Nobody has timed a human run with mouse and keyboard (section 5).

## 3. Fallback path

**3A. Headset.** There is no headset path on main. Headset input is inside `#if SURGSIM_XR` (`Vr/XrDeviceHandSource.cs:1`), `unity/Packages/manifest.json` holds no XR package, and `unity/README.md:13` says there is no headset input on main. The desktop script in section 2 is the demo. Say "desktop fallback" out loud.

**3B. Unity runs, live input fails.** Fn+F9 replays the newest recording (P15). To show the full autopilot run instead, quit the editor, relaunch it from a terminal at the repo root, then press Play:

```
/Applications/Unity/Hub/Editor/6000.3.30f1/Unity.app/Contents/MacOS/Unity -projectPath "$PWD/unity" -replay s_20261205_052700 -replayLoop
```

- The editor path is the one in `unity/README.md:53`. Switches are read from the editor's own command line, and Unity Hub passes none (`unity/README.md:53`; `RepoPaths.cs:62-88`).
- `-replay` takes a path or a session ID and searches `sessions/`, `persistentDataPath/sessions` and `unity/tools/samples/` (`SessionPlayback.cs:155-160`, `:580-633`). Flag order does not matter.
- Say: "autopilot recording: real scene and physics, graspers moved by a script, not a person" (`unity/tools/README.md:69`; `unity/README.md:99`).
- Leave `edu.demo` running. It reconnects every 2 s (`edu/app/live.py:176-181`).

**3C. Unity fails (crash, compile error, frozen editor).** C must work from a recorded file alone (`AGENTS.md:48`). Run every command from the repo root.

1. Quit Play mode or the editor. Unity frees port 8765 when its telemetry object is destroyed (`TelemetryHub.cs:498-500`). Check with `lsof -nP -iTCP:8765 -sTCP:LISTEN`.
2. Ctrl-C `edu.demo`, then run C's fallback: `python -m edu.demo --no-headset`. It loops `<rec>` through B's replay server on 8765, the attending still runs, and its overlay logs go to a temporary folder (`edu/demo.py:63-72`; `edu/README.md:167-169`).
3. Optional stream check: `python3 unity/tools/ws_client.py --events-only --max-lines 20` (`unity/tools/README.md:93`).
4. Open http://localhost:3000/api/attempts for the list, then `/api/attempts/<id>/score` for one. On ffee2b9 there is no attempt page and no web replay (`edu/README.md:47` there). Present `<rec>` as an autopilot run, not anyone's performance (`unity/tools/README.md:69`).
5. Nothing live at all: `python -m edu.app`, then the same `/api/attempts` links, or step 6.
6. Score from the command line: `python3 -m edu.scorer unity/tools/samples/s_20261205_052700.jsonl`. The first draft ran C's scorer (PR #13) on both Unity recordings: exit 0, one drop, `pass` false (section 6). Not re-run on f507f4c.

## 4. Failure drills

| # | Symptom | Likely cause | What to do in 20 seconds |
|---|---|---|---|
| D1 | Keys and mouse do nothing | Game view not focused | Click once inside the Game view, away from objects. Click again to reopen the jaw |
| D2 | F9 does nothing on a Mac | Top row acts as media keys [S1] | Press Fn+F9 |
| D3 | http://localhost:3000/api/live shows `"connected": false`; status shows `ws clients: 0` | Not in Play mode, or Unity could not bind 8765 (console: `[TelemetryHub] WebSocket server failed to start on port 8765`) | Stop Play, Ctrl-C any `replay_server.py` or `edu.demo --no-headset`, run `lsof -nP -iTCP:8765 -sTCP:LISTEN`, press Play. The session file is still written meanwhile (`TelemetryHub.cs:113-122`). `edu.demo` reconnects by itself (`edu/app/live.py:176-181`) |
| D4 | `replay_server.py` prints `ERROR: OSError` and exits 2 | Unity is in Play mode and holds 8765 | Stop Play mode, run it again (`unity/tools/replay_server.py:237-239`) |
| D5 | No card arrives for a step already done | C's service connected after the task started. Unity sends a late client the header, then only new lines (`TelemetryHub.cs:38-45`) | Press R, check `ws clients: 1`, start again |
| D6 | `edu.demo` on another laptop cannot connect | Unity listens on loopback only | Run `edu.demo` on the Unity machine (`Core/WsServer.cs:76-77`, `:105`) |
| D7 | V does nothing | A task is running, or a case is still loading (`CaseView.cs:72-75`) | Press R, then V. Or wait for the load |
| D8 | V or F2 puts you back on the board, with a red `[CaseLoader]` or `[CholeCvsTask] cannot open chole_cvs` error in the console | Manifest or mesh problem, a missing structure, or an LFS pointer instead of a GLB (`CaseLoader.cs:159`; `CholeCvsTask.cs:19-21`, `:324-329`) | Skip that segment. If the message names Git LFS, run `git lfs pull` after the demo. Tell A |
| D9 | F9 shows "Replay needs the peg board: leave the anatomy view or the case task first." | The anatomy view or the chole scene is open (`SessionPlayback.cs:310-312`) | With no task running, press F1 to go back to the board (`CholeCvsTask.cs:155`, `:170`) |
| D10 | F9 replays the wrong file: `fake_peg_assessed`, a capture, or "Recording is of task 'chole_cvs' on case_001: that scene is not shown here, instruments only." | F9 plays the newest non-empty `.jsonl` in `sessions/` (`SessionPlayback.cs:636-670`, `:357-358`) | Fn+F9 to close. Grasp once and press R to make a fresh newest file, then Fn+F9. Or use 3B |
| D11 | Replay shows "no task_start event: the capture began after the task started" | A `ws_client.py --out` capture in `sessions/` joined late and was the newest file (`unity/tools/README.md:99`; `TelemetryHub.cs:38-45`; `SessionRecording.cs:299`) | Close it. Grasp once, press R, then Fn+F9. Move captures out of `sessions/` after the demo |
| D12 | Quiz card sits in the top-right corner, no outline | Anchor not found: peg board (C's peg cards have no anchor, `edu/data/quiz/fls_peg_transfer.json:5-20`), or a case without the structure (case_002, case_003) | Expected there. C's chole cards anchor on case_001 (`OverlayRenderer.cs:529-547`, `:990`) |
| D13 | Number keys do not answer | Card already answered, expired after its `ttl_s`, or not on screen (`OverlayRenderer.cs:491`, `:590`, `:640-664`) | Carry on |
| D14 | Answer or talk is missing from the record | No task is running: these are written only during a task (`TelemetryHub.cs:28-34`, `:248-251`, `:309`) | Expected before the first grasp or tool action and after Enter. Say so |
| D15 | `drops=` rises by one | A released object came to rest out of reach or fell off the table (`PegObject.cs:53-55`, `:190`, `:210`) | Say "that object left the reachable field, which counts as a drop". Pick it up from the front edge |
| D16 | An object jumps to the front edge of the board | Same as D15: it was put back (`PegObject.cs:222-228`) | Pick it up from the front edge |
| D17 | Grasper replaced by another tool; click does not grasp | H or X pressed (`InstrumentRack.cs:54-55`, `:338-343`) | Press G. If it refuses ("put the object down before changing instrument"), release first (`InstrumentRack.cs:70`, `:160`) |
| D18 | Play shows only the camera and light | Launched with `-noBootstrap` (`Bootstrap.cs:12`, `:20`) | Relaunch without that flag |
| D20 | Editor will not enter Play (compile error) or freezes | Code on the pulled main, or machine load | Go to 3C. Do not debug on stage |
| D21 | F9 says "Replay refused: s_<id>.overlay.jsonl breaks the telemetry contract (... problem(s)). First: line 1: header "user_id" is missing or not a non-empty string" | `edu.demo` rewrote its overlay log in `sessions/` after Unity's last line: at `task_end`, or for a reply that landed after R (`edu/demo.py:71-72`; `edu/attending/runner.py:53`, `:58-59`, `:67`, `:78`). Line 1 has only `schema_version` and `session_id` (`edu/attending/engine.py:165`; `SessionRecording.cs:389-403`; `SessionPlayback.cs:321-332`) | Grasp once, press R, then Fn+F9. To avoid it: never finish an attempt just before F9, and wait for the caption before R (rule 7) |
| D22 | No card after `[x] retract_gallbladder` | `edu.demo` not connected (`ws clients: 0`), assessed mode (no cards), or the card waited more than 12 s and was dropped (`edu/README.md:75`) | Say what the card would do and carry on. Backup: in a terminal, `python3 unity/tools/ws_client.py --send-quiz --send-caption --duration 2` sends test quiz `q_014`, pinned to the cystic duct (`unity/tools/ws_client.py:24-26`, `:134`) |
| D23 | The gallbladder falls back to rest during the pull | The grasp slipped: the tip was pulled past the limit. One `drop` line is written (`GallbladderRetraction.cs:20-25`) | Close the jaw on it again and pull less far |

D19 (flag order) was removed: fixed at `SessionPlayback.cs:155-160`.

## 5. What has NOT been verified

- No person has played the build with mouse and keyboard. The automated Play mode test does not cover mouse and keyboard input, on-screen layout or a headset (`unity/README.md:92`).
- No headset. No XR package is on main. Nothing was run on a Quest or a Windows PC.
- No standalone build exists or was tried. A build moved away from the repo finds no `AGENTS.md`, so sessions go to `persistentDataPath` and no cases are found (`RepoPaths.cs:8`, `:30`, `:45-57`; `CaseLoader.cs:78-88`).
- Unity was not started in this review. Every key in sections 2 and 4 is read from code, not pressed.
- `python -m edu.demo`, C's web app, browser voice, the score page and the insurer page were read, not run. C tested voice only with stand-ins, never with Unity or a real microphone (`edu/README.md:139`).
- The chole segment was not tried: whether a mouse pull reaches 20 degrees without a slip, whether C's card arrives in time, and whether C's scorer accepts a Unity chole recording (it stops on unknown IDs, `edu/README.md:91`). The result is read from code: with steps 2 to 8 missing, the scorer sets `pass` to false, not null (`edu/scorer/score.py:438-443`, `:497-498`; `edu/README.md:88`). The earlier "No verdict" was wrong.
- The late-join header (`TelemetryHub.cs:38-45`) was read, not run.
- The section 2 timings are estimates, never rehearsed. Case load time after F2 or V was not measured.
- Launching the editor (not batch mode) with `-replay` was not run.
- Fn+F9 on the demo keyboard, projector legibility, and non-US keyboard layouts for `[` `]` were not checked.
- `playtest.sh`, `preflight.py`, the tool tests and C's scorer were not run on f507f4c (not run: build checks are run later by the lead, serially).
- `origin/main` at 18e7cf9 was checked only for which files changed (header).

## 6. What this review ran (evidence)

| Command (checkout) | Result |
|---|---|
| This edit: `git show f507f4c:<path>` for every file cited; `git grep` on f507f4c for `task_launch`, `SURGSIM_XR`, `mock` and `generated`; `git diff --stat f507f4c 18e7cf9` on the cited paths (out) | Read only. Results are the citations above |
| This edit: tests, preflight, playtest, scorer | not run: build checks are run later by the lead, serially |
| First draft: `python3 -B -m unittest discover -s unity/tools/tests` (pr23, a3fa0a5) | OK. The count applies to a3fa0a5 only; the test folder has changed since |
| First draft: `python3 -B unity/tools/validate_session.py unity/tools/samples/<file> --strict --strict-rate` for `s_20261205_040314.jsonl` and `s_sample_peg.jsonl` (pr23) | Both `OK`, exit 0 |
| First draft: 32db717 validator from `git show`, run in scratch on `s_20261205_052700.jsonl`, `--no-contracts --strict --strict-rate` | `OK`, exit 0, 8 events |
| First draft: `replay_server.py <s_20261205_040314.jsonl> --port 0 --speed 20 --auto-answer --exit-on-end`, then `ws_client.py --url ws://localhost:<port> --events-only --send-quiz --send-caption --send-unknown --out <scratch>` (pr23) | Full stream; unknown `cmd` logged as ignored; two `overlay_answer` lines for `q_014` (recorded plus auto) |
| First draft: `python3 -B -m edu.scorer <file>` on both Unity recordings (c-scorer) | Exit 0. `time_s` 40.96 and 42.73, `drops` 1, `pass` false |
| First draft: `git check-ignore -v sessions/s_test.jsonl` (out) | Not ignored. On f507f4c the root `.gitignore` still holds only `/sites/` (`.gitignore:1`); `unity/.gitignore:39` ignores `unity/sessions/` only |

## Changes for code owners

| # | Change | File and line | Owner | How to verify |
|---|---|---|---|---|
| 3 | F9 plays only real Unity recordings: skip `*.overlay.jsonl`, C's fakes and synthetic files, and try the next newest when a file is refused (rules R1 to R7 in `product-review.md` 6.1). Change 12 is merged here | `unity/Assets/Scripts/Runtime/Playback/SessionPlayback.cs:636-670`, refusals `:321-334` | B-main | Fresh clone, Play, Fn+F9: today `REPLAY of fake_peg_assessed`. With `python -m edu.demo` running, finish a peg attempt, Fn+F9: today "breaks the telemetry contract" |
| 4 | Replay banner says "Recorded ... attempt ... by u_01" for every file, C fakes and synthetic files included | `unity/Assets/Scripts/Runtime/Playback/PlaybackHud.cs:44-47` | B-main | Launch with `-replay fake_peg_assessed` and read the banner |
| 6 | Change the capture example so it does not write into `sessions/` | `unity/tools/README.md:99` | B-main | Read the line: it writes `sessions/capture.jsonl` |
| 7 | Show Fn+F9 in the live help lines | `unity/Assets/Scripts/Runtime/DesktopInput.cs:27-31` | B-main | Press Play and read the top-left |
| 8 | Ignore repo-root `sessions/` for demo recordings while keeping C's committed fakes, or agree a demo `-sessionsDir` | Root `.gitignore:1`; `unity/.gitignore:39` | lead (with C) | `git check-ignore -v sessions/s_test.jsonl` exits 1 today |
| 9 | Docs say a late client gets no header; the hub now sends it | `unity/README.md:59`; `unity/tools/README.md:82` (code: `TelemetryHub.cs:38-45`) | B-main | Read the three places side by side |
| 10 | Headset path: add the XR package and define `SURGSIM_XR`, per `unity/docs/vr-input.md` | `unity/Packages/manifest.json`; `unity/Assets/Scripts/Runtime/Vr/XrDeviceHandSource.cs:1` | B-parallel | `grep -i openxr unity/Packages/manifest.json` returns nothing today |
| 11 | Say in the tools README that `--auto-answer` on a recording that already holds an answer for the same quiz ID sends a second answer | `unity/tools/README.md:86` | B-main | Run the section 6 replay command and count `overlay_answer` lines for `q_014` |
| 13 | Drop "FLS" from the peg status line | `unity/Assets/Scripts/Runtime/DesktopInput.cs:180` | B-main | Press Play: the status line has no "FLS" |
| 14 | Make the voice text agree. On ffee2b9 "Voice ... is not built yet" (`:78`) is true again, and the voice section (`:132-141`) describes the removed panel | `edu/README.md:76` vs `:130-139` | C | Read both lines |
| 15 | Keep "Start in the simulator" out of C's rebuilt pages until Unity handles `task_launch`, or ship `task_launch` behind its flag. On ffee2b9 the old button went with `app.js`; `POST /api/launch` remains | `edu/app/static/app.js:110-128`; `unity/Assets/Scripts/Overlay/OverlayRenderer.cs:455-456` | C, B-main | Backstage, with `edu.demo` and Unity in Play, press the button: the Unity console warns `Ignored unknown cmd 'task_launch'.` |
| 16 | Label or leave out generated files (C's fakes, `*synthetic*`, `mock_*`) on the Insurer and Program pages | `edu/demo.py:38-40`; `edu/app/server.py:205-212`; `edu/reports/program.py:52` | C | `python -m edu.demo --no-mock`, open `/api/insurer` (no page on ffee2b9): from the code, u_01 counts `fake_peg_assessed` and `s_peg_assessed_synthetic` as assessed attempts today |
| 17 | Optional, if change 3 is late: write live overlay logs to a folder F9 does not read, passed to the app as an overlay folder | `edu/demo.py:71-72`; `edu/app/server.py:55`, `:83` | C | With `edu.demo` running, finish an attempt: `ls -t sessions/*.jsonl \| head -1` is not an overlay log |

Done on f507f4c and removed: change 1 (README Enter row, F9 and tool keys, `-replay` switches: `unity/README.md:42`, `:48-49`, `:55`), change 2 (terminal launch note: `unity/README.md:53`), change 5 (flag order: `SessionPlayback.cs:155-160`). Change 12 is merged into change 3.

## Sources

- [S1] Apple Support, "How to use the function keys on your Mac", https://support.apple.com/en-us/102439. Re-opened in this run. It says the top row by default can "control different functions on your Mac", and that holding Fn while pressing a top-row key gives the standard F key. No PMID or DOI.
