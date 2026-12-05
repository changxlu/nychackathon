# Product review: learner experience and demo readiness of B's Unity app

Reviewed by AI agents in reviewer roles (surgeon, product design). Not a clinician sign-off. Not for clinical use.

Lens (a role AI agents took, not a person): head of product design, medical education software. Team: three worker agents (controls map, demo runbook, learner walkthrough), follow-up investigators, two chief supervising agents (surgery, product), and this supervising agent as editor. Nothing was run in Unity. No person has played the build.

**Code references are to main at f507f4c** (PR #112 merge), read with `git show` and `git archive` from checkout `out`. From b63c420 (the previous base) to f507f4c, the only cited files whose lines moved are `DesktopInput.cs`, `CaseView.cs`, `Chole/CholeHud.cs`, `edu/demo.py` and `edu/app/static/app.js` after :292 (`git diff --stat b63c420 f507f4c`). origin/main 59fd283 has no `unity/` change since f507f4c; there `edu/app/server.py` lines after :37 are +1 and `app.js` lines after :349 are +13 or more. Lines marked [a3fa0a5] are from the first draft's checkout `pr23`. Main is now ffee2b9, and line numbers here stay at f507f4c. The status block below lists what changed there.

**Status on main ffee2b9 (checked 02:45, 5 Dec):**
- Every `edu/app/static/app.js` line cited below points at a deleted file. The scorer, `edu/reports/program.py`, `edu/demo.py` and `sessions/` did not change.
- Voice: C has no voice capture and no typed-question box now. Only `POST /api/ask` and the attending's terminal prompt (`python -m edu.attending --ask`, `edu/README.md:62-63` on ffee2b9) are left. No spoken reply reaches anyone. Not true or not runnable: tonight #2's C half and its "caption shows in Unity" Verify, section 0's "Narrowed" voice row, section 3's "a reply needs C's browser page", the section 5 voice risk, and Changes row 4. The B pill half still holds.
- K18 and 6.2 argue the assist rule needs no time cut-off because the browser sends nothing when nothing was heard (`app.js:186-189`). That code is gone. The argument now depends on the capture C rebuilds.
- `edu/README.md:78` (was `:76`) says voice is not built, which is now true. `:47` marks the Voice section as old-page text. Changes row 8: only the assist wording (now `:105`, `:139`) still applies.
- "Passed" and "Met" (tonight #6, section 2, 6.4, Changes rows 9, 10 and 15): the attempt, insurer and curriculum pages are gone. "Passed" still comes from `score.py:497-503` and shows in `GET /api/insurer.md` (`program.py:210`). Verify through the API, not a page. Changes row 16: read `GET /api/insurer.md`, not `#/insurer`.
- Duct colours: fixed by d8c26af. The cystic duct and common bile duct now differ. Tonight #7 and section 3's anatomy row still hold for loading text, the on-screen error and the legend (`CaseView.cs` unchanged).
- Launch panel: gone. The section 5 "Do not press it" advice and Changes row 22's launch panel warning no longer apply. `POST /api/launch` still sends `task_launch`, and Unity still has no handler (6.6, Changes row 18).
- "Peg only" for the handler (next in line, 6.6, Changes row 18): C now lists chole_cvs as available, needing cystic_duct and cystic_artery, with case_004 marked untested (`catalog.json:27-34` on ffee2b9). The reason given no longer holds.
- Page-only items in 6.5 and 6.6 (launch panel pre-fills u_01, notes show only on the attempt page, the page opens whichever session finishes) have no page. `attempt_notes` is now at `catalog.json:53-57`. `live.py` `note()` still accepts any header.
- Section 5 provenance risk: now applies to the API and `/api/insurer.md` only, where u_01 still shows 1 Passed. Section 2's `DesktopInput.cs:206` replacement would point learners to a placeholder page until C rebuilds.
- A verifier re-checked every other finding on ffee2b9, and they still hold, including every B Unity finding and D's docs. On ffee2b9 the lines of `engine.py`, `server.py`, `CholeHud.cs`, `Grasper.cs` and `edu/README.md` have shifted; this review keeps f507f4c numbers.

## 0. What changed since the first draft

Main moved from a3fa0a5 to b63c420, then to f507f4c. b63c420 brought PR #77 (merge 7f53180), a first chole_cvs scene on F2, headset input code that is compiled out, browser voice in C's web app, and C's one-command demo (`python -m edu.demo`, `AGENTS.md:95`). f507f4c adds a desktop camera pan and zoom (`ScopeCamera.cs`, added at `Bootstrap.cs:35`), sound, rumble and flash cues read from the session file (`Runtime/Feedback/`), and `Room/RoomFiles.cs`. Every "tonight" item was re-checked on f507f4c.

| Draft finding | Status on f507f4c | Evidence |
|---|---|---|
| F9 plays the wrong file | **Holds, and worse.** C's official demo writes overlay logs into `sessions/`. F9 refuses them with "breaks the telemetry contract" instead of "no pose lines" | `edu/demo.py:71-72`; `edu/attending/runner.py:53`, `:58-59`, `:67`, `:78`; `unity/Assets/Scripts/Runtime/Playback/SessionPlayback.cs:321-334`, `:636-670`; `SessionRecording.cs:390-393`, `:403` |
| Push-to-talk gets no reply | **Narrowed.** Voice now runs in C's browser page with `--live` (Chrome or Edge, network, microphone). Nobody has tested it with Unity or a real microphone. The LISTENING pill outside a task still holds. `edu/README.md:76` still says voice is not built, which contradicts `:130-139` | `edu/README.md:130-139`; `edu/app/static/app.js:133`, `:186-189`; `OverlayRenderer.cs:677-689`; `TelemetryHub.cs:248-251` |
| Talk taps count as assists | **Holds** | `edu/scorer/score.py:544`, `:577` |
| Top-left text does not teach | **Holds.** README no longer lists Enter for peg (fixed). F9 is in the README (`unity/README.md:49`) but not on screen. f507f4c added a fourth help line, for the camera only (`DesktopInput.cs:190`) | `unity/Assets/Scripts/Runtime/DesktopInput.cs:27-31`, `:180`, `:185`, `:203` |
| Anatomy view silent, unnamed | **Holds for the V view.** The chole HUD names hand-modeled structures; the V view does not | `CaseView.cs:139-145`, `:231`; `CaseLoader.cs:292`; `Chole/CholeHud.cs:102-107` |
| R ends an attempt with one key | **Holds.** README now documents "no confirm" | `DesktopInput.cs:117`; `PegTransferTask.cs:153-162`; `unity/README.md:43` |
| No headset path | **Holds.** Headset input exists but sits inside `#if SURGSIM_XR`, nothing outside `Vr/` references it, and there is no XR package | `unity/Assets/Scripts/Runtime/Vr/XrDeviceHandSource.cs:1`; `unity/Packages/manifest.json`; `AGENTS.md:64` vs `:93` |
| Mouse is tip and pointer | **Narrowed.** A click on a card no longer toggles the jaw. Moving the pointer to a card still drags the tip. Holding the right button now freezes the tip, but it also pans the camera (section 4) | `DesktopInput.cs:122-150`, `:127-128`, `:152-156`; `ScopeCamera.cs:76`; `InstrumentRack.cs:385` |
| Tool keys useless on main | **Narrowed.** In the chole scene the hook and scissors write events. The clip applier fires but places nothing: it leaves clips to a `TubeClips` handler that is not on main (`git grep TubeClips f507f4c -- unity/Assets/Scripts` finds only the comment at `ClipApplier.cs:13`). Only step 1 completes (`unity/README.md:25`; `chole-cvs-clinical-review.md` item 1). The keys are still live on the peg board, assessed included | `unity/README.md:22-25`; `Instruments/ClipApplier.cs:11-14`; `InstrumentRack.cs:338-343` |
| `-replay -replayLoop` reads a file name | **Fixed** | `SessionPlayback.cs:155-160` |
| Leaving the anatomy view takes one load per case | **Fixed** (F1) | `Chole/CholeCvsTask.cs:155` |
| K4: one click also toggles the hidden grasper | **Fixed** | `DesktopInput.cs:156`; `Grasper.cs:160` |
| K15: no assessed guard on cards | **Fixed in Unity** | `OverlayRenderer.cs:338-387`, `:593-600` |

Citation corrections from the checkers:
- [S1] (UHN page) only says objects are "transferred to the opposite forceps". It never says mid-air. The mid-air rule is now cited to the FLS manual [S5] and the trial protocol [S2].
- `AGENTS.md:159` was wrong. "Spoken answer" counting is at `AGENTS.md:59` and `:161`.
- `unity/README.md:24` says the clip applier writes `clip_placed`. On main it does not (`ClipApplier.cs:11-14`).
- `unity/README.md:59` says a client that joins late misses the header. The code sends it the header first (`TelemetryHub.cs:38-45`; `Core/WsServer.cs:20-22`). See section 5.

## 1. What to change tonight, ranked

| # | Change | Why | Where | Owner | Verify |
|---|---|---|---|---|---|
| 1 | F9 replays a real attempt. Skip `*.overlay.jsonl` and names outside C's stem rule. On a file with no poses or contract errors, try the next one instead of refusing. Real sessions come before samples, and C's fakes count as samples. Fall back to `s_20261205_052700` by name, with a SAMPLE banner (rule R1 to R7 in 6.1) | Replay is the demo's fallback. With C's demo running, every completed attempt makes F9 refuse. A fresh clone replays C's fake as "Recorded assessed attempt of fls_peg_transfer (case_000) by u_01" | `SessionPlayback.cs:636-670`, `:321-334`; `PlaybackHud.cs:41-47` | B-main | Fresh clone, Play, Fn+F9: by the code, today the banner is "REPLAY of fake_peg_assessed". With `python -m edu.demo` running, finish an attempt; `ls -t sessions/*.jsonl \| head -2` lists the overlay log first. Fn+F9 today, by the code: "Replay refused: ...overlay.jsonl breaks the telemetry contract" |
| 2 | Push-to-talk tells the truth. Show the pill only when `talk_start` was written. Outside a task, show "Grasp an object first". C sends a caption to Unity when nothing was heard | The pill lights on every T press, but `talk_start` is dropped outside a task. "Nothing was heard" only appears in the browser, never in the headset | `OverlayRenderer.cs:677-689`, `:765`; `TelemetryHub.cs:248-251`; `edu/app/static/app.js:186-189` | B-main (pill), C (caption) | Hold T before the first grasp: no LISTENING pill. In a practice task, tap T silently: a caption shows in Unity |
| 3 | Top-left copy (section 2): the goal with the mid-air hand-off, "FLS-style ... (simulated)", attending status in words, F9 in the help | First 30 seconds. Nothing on screen says objects pass between graspers, which the published task requires [S5][S2] | `DesktopInput.cs:27-31`, `:180`, `:185`, `:203`, `:206` | B-main | Play and read the top-left before the first grasp |
| 4 | R needs a second press within 3 s while a task runs, like F9 | One stray key ends an attempt with no `task_end`, assessed included. R sits between E (right hand) and T (talk) | `DesktopInput.cs:117`; `PegTransferTask.cs:153-162`; pattern `SessionPlayback.cs:164-176` | B-main | Grasp, press R once, finish: the session has `task_end` |
| 5 | Count only answered spoken questions as assists (rule in 6.2) | Every `talk_start` counts, answered or not, while the contract counts "spoken answers" | `edu/scorer/score.py:544`, `:577`; `edu/attending/engine.py:37`, `:202-204`, `:296-299`; `AGENTS.md:59`, `:161` | C | Score a practice session with a 0.1 s talk pair and no answer in the overlay log: `assists` 0 |
| 6 | No "Passed" for one attempt. Show 48 s as a box-trainer reference only, with a streak toward 2 consecutive plus 10 nonconsecutive, and say the level was set on the physical FLS box (6.4). Display and text only, no Contract 2 change | C19 makes 48 s a training endpoint reached on 2 consecutive, then 10 more nonconsecutive repetitions [S3]. G14: finishing inside the time limit does not guarantee a pass [S5]. VR and box peg scores were not interchangeable [S6][S7][S8]. Today the insurer report shows u_01 with 1 Passed, from a generated file (6.5) | `edu/scorer/score.py:497-503`; `edu/app/static/app.js:51`, `:326`, `:649`; `edu/reports/program.py:210`, `:222`; `contracts/tasks/fls_peg_transfer.json:9`, `:13`; `edu/app/catalog.json:6`; `edu/data/curricula/laparoscopic_fundamentals.json:11-12` | C | Score `sessions/fake_peg_assessed.jsonl` (44.6 s, pass true today): no "Passed" on its attempt page or in `GET /api/insurer.md`, and the limits list names the box |
| 7 | Anatomy view (V): show "Loading case_00N" while busy and the load error on screen. Show a legend; reuse the chole HUD's hand-modeled line | A failed load (LFS pointer GLBs) looks like V is broken. The cystic duct and common bile duct share one colour, and the V view names neither | `CaseView.cs:139-145`, `:231`; `CaseLoader.cs:292`; code to reuse `CholeHud.cs:102-107` | B-main (A confirms wording) | Without `git lfs pull`, press V: the error shows on screen. With meshes: the line names cystic duct, cystic artery, common bile duct |
| 8 | G/H/X off while the peg task is shown | Hook or scissors poses get recorded in a peg session, assessed included | `InstrumentRack.cs:338-343` | B-main | Peg task, press H, finish: `grep -c '"tool":"hook"' sessions/s_<UTC>.jsonl` is 0 |

Next in line:
- Hand-off: B enforces it in `PegObject.Grab` (`fls-peg-transfer-fidelity.md` item 2, section 6). Telemetry events later at Contract 2 v2 (fls section 7). No inferred count on any page (6.3).
- `task_launch` handler, peg only, behind `-taskLaunch`; C opens the score only when the header matches the launch (6.6).
- A `provenance` header field, so that only a person's attempts count (6.5).
- D drops the patient-specific, outcome and partner claims from the deck and business model (6.7).
- A jaw that closed on nothing stays closed (`Grasper.cs:155-175`, `:294`).
- The pointer drags the tip (K1). controls-map Option B (hold the right button) is now taken by the camera pan.
- Quiz feedback: the right answer is never shown after a card.

## 2. Wording problems met by this team

A full on-screen copy audit was planned but parked; no such file exists yet. These are only the strings our workers hit.

| Where | Today | Problem | Replacement |
|---|---|---|---|
| `DesktopInput.cs:203` | "ready: grasp an object to start" | No goal, no hand-off | "Pass each object to the other grasper in the air, then onto a far peg. Six across, then six back. Grasp to start." |
| `DesktopInput.cs:185` | "ws clients: 0" | Debug text is the only attending status | "AI attending: connected" or "AI attending: not connected (no cards or replies)" |
| `DesktopInput.cs:180` | "FLS peg transfer [practice]" | Uses the FLS program's own name for a simulation (fls section 5). Mode meaning and assist cost never stated (`AGENTS.md:59`, `:161`) | Title: "FLS-style peg transfer (simulated)". Practice: "Practice: hints on. Each hint or answered question counts as an assist." Assessed: "Assessed: no hints or quiz. Questions on controls and safety only." |
| `DesktopInput.cs:27-31`, `:190` | No F9, no G/H/X. The fourth line is camera help only | The README has them (`unity/README.md:43-49`); the screen does not | Add "Fn+F9: replay last attempt" (Mac) and the tool keys only where they work |
| `OverlayRenderer.cs:765` | "LISTENING  -  release to send" on every T press | Shown when nothing is sent | Outside a task: "Grasp an object first. The attending listens during a task." |
| `OverlayRenderer.cs:755` | "MIC  (hold T)" | Does not say who answers | "Ask the attending (hold T)" |
| `PlaybackHud.cs:41-47` | "Recorded <mode> attempt of <task> by u_01" for any file | A C fake or a script-driven sample reads as the learner's own | For samples: "SAMPLE" plus C's note from `edu/app/catalog.json:49-53`, or "Generated, not a person's attempt" |
| `CaseView.cs:231` | "N structures, M triangles" | Engineering numbers, no names | One row per structure: name, swatch, "critical", and "drawn by hand, not from the scan" for `hand_modeled` |
| `CaseView.cs:236` | "Anterior view: the patient's right is on your left." followed by the orbit, pan, zoom and recentre keys | The orientation line stays after orbiting or panning | Show the orientation line only at the start pose; keep the key list |
| `DesktopInput.cs:206` | "complete. Press R to go again" | No route to the score | "Complete. See your score at localhost:3000 (python -m edu.demo). R: go again." (`AGENTS.md:95`) |
| `DesktopInput.cs:184` | "active: grasper_R" while that hand holds the hook | Contradicts the rack's "Holding ..." line (`InstrumentRack.cs:421`) | Show the held tool |
| `edu/app/catalog.json:12` | "passing each one hand to hand in mid-air" | Nothing checks it (6.3) | Keep only once B enforces the hand-off (fls item 2) |
| `edu/app/catalog.json:6` | "Box-trainer tasks scored against the published FLS proficiency levels." | Implies equivalence with FLS; this is not a box trainer (6.4) | "Simulated FLS-style tasks, shown against box-trainer reference times (FLS proficiency curriculum, 2019)." |
| `edu/app/static/app.js:51`, `:326`, `:649`; `edu/reports/program.py:210` | "Passed" | One attempt judged against a training endpoint (6.4) | "Within the 48 s box-trainer reference on this attempt"; insurer column "Within reference" |
| `edu/data/curricula/laparoscopic_fundamentals.json:12`, `laparoscopic_cholecystectomy.json:12` | "Task 1: two consecutive repetitions at the proficiency level." | C19 asks for 2 consecutive, then 10 more nonconsecutive [S3]. "Met" (`app.js:603`) claims more than the cited rule | Cite both counts and show progress, for example "2 consecutive of 2, then 3 of 10" |

## 3. First-time learner walkthrough

An imagined first-year resident (an AI agent's walkthrough; no person played) with the desktop build. The full table is in `learner-walkthrough.md` (L1 to L28, lines for f9bb44c). Rows re-checked on f507f4c:

| Step | Friction | Evidence | Sev | Owner |
|---|---|---|---|---|
| First screen | No goal and no hand-off line. Seating all six finishes the task whether or not objects changed hands. The scorer has no hand-off rule. FLS requires a mid-air transfer [S5][S2] | `PegTransferTask.cs:189-207`; `edu/data/rubrics/fls_peg_transfer.json:4` (`"rules": []`) | medium | B-main (copy, rule), C (scoring) |
| First screen | Attending status reads "ws clients"; mode meaning is hidden | `DesktopInput.cs:180`, `:185` | medium | B-main |
| Grasping | Reaching a card or the MIC drags the tip and any held object, which adds to `path_m`. Holding the right button freezes the tip but pans the camera | `DesktopInput.cs:122-150`, `:127-128`; `edu/scorer/score.py:448` | medium (was high: clicks are now protected, `DesktopInput.cs:155`) | B-main |
| Grasping | A click in empty space leaves the jaw closed. The yellow cue hides while closed, so the next click opens instead of grabbing | `Grasper.cs:155-175`, `:294` | medium | B-main |
| Placing and drops | No cue for a valid seat. A lost object jumps to the front edge and `drops=` changes. f507f4c adds a drop tone in practice only; seats write no event, so they get no cue | `learner-walkthrough.md` L10, L11; `Feedback/Resources/SurgSimFeedback/feedback.json:31`, `:41`; assessed gate `Feedback/Core/CueEngine.cs:200` | low to medium | B-main |
| Camera | Right-drag and right button plus scroll move the camera mid-task. The camera pose is not written, so a replay cannot show what the learner saw | `ScopeCamera.cs:20-22`, `:76`, `:94` | low | B-main |
| Restart | R aborts with no confirm | `DesktopInput.cs:117`; `PegTransferTask.cs:153-162` | high | B-main |
| Push to talk | Outside a task the pill lights and nothing is sent. Inside a task a reply needs C's browser page open. Each press counts as an assist | `OverlayRenderer.cs:677-689`; `TelemetryHub.cs:248-251`; `edu/README.md:132-136`; `score.py:577` | high | B-main, C |
| Quiz card | No title and no countdown (expiry only removes the card). After an answer C clears the card and never gives the right answer | `OverlayRenderer.cs:270`, `:853`, `:929`; `edu/attending/engine.py:205-207` | medium | B-main (card), C (feedback) |
| Quiz outside a task | The answer is drawn as taken but never written. Answers in the chole task are now recorded | `OverlayRenderer.cs:588-600`; `TelemetryHub.cs:309` | low (was medium) | B-main |
| Finishing | No route to the score | `DesktopInput.cs:191-192`, `:206` | medium | B-main |
| Anatomy view (V) | Silent loading and silent failure. No names. The two ducts share a colour. Hand-modeled structures are unmarked | `CaseView.cs:139-145`, `:231`; `CaseLoader.cs:292`; `assets/case_001/manifest.json:26`, `:33`, `:40` | high | B-main, A (wording) |
| Instruments | H/X swap in on the peg board, assessed included | `InstrumentRack.cs:338-343` | medium (was high) | B-main |
| Replay | F9 is not on screen. It may replay C's fake as the learner's own | `DesktopInput.cs:27-31`; `SessionPlayback.cs:636-670`; `PlaybackHud.cs:41-47` | high | B-main |

Accepted deviation from FLS (`fls-peg-transfer-fidelity.md` 3.2):
- The clock starts at the first successful grasp (`PegTransferTask.cs:143-150`, `:166-169`). G14 starts timing when the first object is touched [S5]. A touch that fails to grasp is untimed, which slightly favours the learner.
- The clock stops when the last object seats (`PegTransferTask.cs:198-205`). An object seats when the jaw opens over a peg, or on its first touchdown after release (`PegObject.cs:26-27`). G14 stops at release of the last object [S5], so a high release adds fall time.

Works as intended, checked:
- The hand-off itself works: the giving jaw opens once the other grasper has taken the object (`Grasper.cs:276-282`).
- "Not for clinical use" shows on the board, anatomy view, chole scene, replay and overlay (`DesktopInput.cs:174`; `CaseView.cs:230`; `CholeHud.cs:25`; `OverlayRenderer.cs:748`).

## 4. Controls

Full map and proposed scheme: [controls-map.md](controls-map.md) (K1 to K24, re-based on f507f4c, with its own ffee2b9 status block).

| # | Conflict | Status on f507f4c | Sev | Owner |
|---|---|---|---|---|
| K1 | Mouse is the instrument and the UI pointer | Clicks on cards no longer toggle the jaw (`DesktopInput.cs:155`). Moving to a card still drags the tip (`:122-150`). controls-map Option B (hold the right button for a pointer, `controls-map.md:160`) no longer fits: the right button now pans the camera (`ScopeCamera.cs:76`, `:94`) while the tip freezes (`DesktopInput.cs:127-128`). Option A is left | medium | B-main |
| K3 | G/H/X live on the peg board | Still live (`InstrumentRack.cs:338-343`). Useful in chole for hook and scissors; the clip applier places nothing on main (`ClipApplier.cs:11-14`) | medium | B-main |
| K4 | One click also toggles the hidden grasper | Fixed (`DesktopInput.cs:156`; `Grasper.cs:160`) | none | none |
| K5 | R aborts with no confirm; F9 asks twice | Holds (`DesktopInput.cs:117`; `SessionPlayback.cs:164-176`) | high | B-main |
| K6 | Talk pill gives feedback with nothing written | Holds (`OverlayRenderer.cs:677-689`; `TelemetryHub.cs:248-251`) | medium | B-main |
| K7 | Quiz answers outside a task are not written | Narrowed: the chole task records them (`TelemetryHub.cs:309`) | low | B-main |
| K8 | Orbit drag passes through overlay cards in the V view | Holds, and wider. Orbit (left drag, `CaseView.cs:82-86`) and the new pan (right drag, `:87-92`) read the buttons with no pointer check. ScopeCamera has none either (`ScopeCamera.cs:76`) | medium | B-main |
| K18 | Each talk tap is an assist | Holds (`score.py:544`, `:577`). The browser sends no question when nothing was heard (`app.js:186-189`), so the 6.2 rule needs no time cut-off | medium | C |
| New | Camera controls added on f507f4c | Right-drag pans; right button plus scroll moves the camera in or out; Backspace or Home resets (`ScopeCamera.cs:27-29`, `:46`, `:76`, `:93-94`). The board shows it as a fourth help line (`DesktopInput.cs:190`), the chole HUD too (`Chole/CholeHud.cs:64`). In the V view right-drag pans and Backspace recentres (`CaseView.cs:87-93`, text at `:236`). Home also works but no help line names it. Verify: Play, hold the right button and drag: the board moves, the tips stay; press Backspace: the view returns | low | B-main |

## 5. Demo

Full runbook: [demo-runbook.md](demo-runbook.md). It is re-based on f507f4c around `python -m edu.demo`, with the launch warning and the camera keys, and has its own ffee2b9 status block. The stale rows the first draft had (Enter, voice not built, `-replay` order, README change 1) are fixed there.

| Risk on f507f4c | Evidence | What to do |
|---|---|---|
| No headset path, while the demo target is a headset | `AGENTS.md:64`; `Vr/XrDeviceHandSource.cs:1` (`#if SURGSIM_XR`); no XR package in `unity/Packages/manifest.json` | Present as the desktop fallback, out loud |
| F9 refuses after every attempt while C's demo runs, and a fresh clone plays C's fake. An attending reply that lands after R rewrites the overlay log, which becomes the newest file | 6.1; `edu/attending/runner.py:67` | Until change 1 ships: press R before the end of a rehearsal attempt, wait until any pending reply shows as a caption, then Fn+F9 (runbook D10, D21) |
| "Start in the simulator" sends `task_launch`, and Unity ignores it. The panel shows with a live link (`--live`, or `edu.demo`, which always builds one: `edu/demo.py:72-74`) and sends Learner and mode (`edu/app/static/app.js:109-128`; `edu/app/live.py:31-41`, `:72-79`). No Unity code handles it (`git grep task_launch f507f4c -- unity/Assets/Scripts`: no hits); the overlay warns "Ignored unknown cmd" once (`OverlayRenderer.cs:456`). The page still says "Sent to the simulator" (`app.js:120`). If the presenter then grasps, the header holds u_01 (`TelemetryHub.cs:70`, `:185`) and whatever mode M set, and the page opens that score as the launched attempt (`live.py:120-126`; `app.js:217-220`). So the record can differ from what the page showed. `edu/README.md:121`: not yet run against Unity | 6.6 | Do not press it. Set the mode with M in Unity, grasp to start, then open the score from the attempt list |
| Voice needs C's page open in Chrome or Edge, network and microphone permission. It was tested only with a stand-in simulator and recogniser | `edu/README.md:132-139` | Rehearse once with the real microphone. Typed questions are the fallback (`edu/README.md:171`) |
| C's `--no-headset` fallback loops `s_20261205_052700` | `edu/demo.py:29` | A runbook worker's scorer run gave it `pass: false` with one drop (not re-run). Present it as a script-driven run |
| A client that joins after the first grasp gets the header but misses `task_start` and earlier events. `unity/README.md:59` and `unity/tools/replay_server.py:11-12` say it gets no header; that text is stale | `TelemetryHub.cs:38-45`; `Core/WsServer.cs:20-22` | Start C before the first grasp |
| The socket is loopback only | `unity/Assets/Scripts/Core/WsServer.cs:76`, `:105` | C runs on the Unity machine |
| F9 needs Fn on an Apple keyboard [S4] | `SessionPlayback.cs:60` | Fn+F9 throughout |
| No learner row on C's pages is a person's attempt. Over `edu.demo`'s folders (`edu/demo.py:38-40`) the insurer report lists u_01 with 2 assessed attempts, 1 Passed, best 44.6 s: `sessions/fake_peg_assessed.jsonl` (pass true, 44.6 s) and `unity/tools/samples/s_peg_assessed_synthetic.jsonl`. `collect` has no provenance filter (`edu/reports/program.py:38-80`). The mock cohort is marked only by the `mock_` prefix (`edu/demo.py:9-12`, `:58-62`); "mock" and "generated" appear in neither `edu/reports/*.py` nor `app.js` | 6.5 | Say on stage that every row is generated or scripted. `--no-mock` removes the mock learners only, not u_01's generated rows |

## 6. Follow-up answers

### 6.1 F9 file rule (confirmed)

The rule as coded (`SessionPlayback.cs` on f507f4c):
- F9 with no live task plays the newest non-empty `*.jsonl` in `sessions/` and `persistentDataPath/sessions` (`:636-643`, `:645-670`).
- A tie goes to the larger path (`:660-661`). Samples are read only when those folders are empty (`:642`). There is no name filter.
- Only one file is tried. Contract errors refuse it (`:321-332`), and so does a file with no poses (`:334`).

| State | What F9 does today | Why |
|---|---|---|
| Fresh clone | Plays `sessions/fake_peg_assessed.jsonl` as "Recorded assessed attempt ... by u_01" | Checkout wrote it 1.2 to 3.0 ms after `fake_peg` in all 3 worktrees measured. The tie rule picks it too. Investigator measurement |
| Completed attempt with C's attending or `edu.demo` running | Refuses `s_<UTC>.overlay.jsonl` | C writes the log beside the session at the header (`edu/attending/runner.py:53`), on every command and at `task_end` (`:58-59`, `:78`), and after every answer (`:67`, reached from `edu/app/live.py:81`, `:102`). `edu.demo` points it at `REPO/sessions` (`edu/demo.py:71-72`). Its line 1 holds only `schema_version` and `session_id` (`edu/attending/engine.py:165`), so `user_id`, `task_id`, `case_id` and `mode` all fail the header check (`SessionRecording.cs:390-393`, error text at `:403`) |
| R mid-attempt | Plays the aborted attempt ("no task_end"), unless an attending reply lands after R | Its file is newest. A later reply rewrites the overlay log (`runner.py:67`), which is then newest and refused. Wait for the caption before F9 |
| Double F9 during a live attempt | Replays the attempt it just closed | `:164-176`, then `PlayLatest` |

Draft rule R1 to R7 (prose, for B-main):
- R1. Keep the same folders.
- R2. Use C's filter (`edu/app/server.py:72-73`): `.jsonl` but not `.overlay.jsonl`, stem `^[A-Za-z0-9_-]{1,80}$`, regular file, not empty.
- R3. A file is a sample if it sits in a sample folder, its stem is a key in `edu/app/catalog.json:49-53`, or its stem contains "synthetic".
- R4. Try real sessions newest first. Skip any file with errors, no poses or two headers.
- R5. Otherwise play `s_20261205_052700` by name, then `s_sample_peg`. Never pick a sample by its timestamp.
- R6. Sample banner: "SAMPLE" plus C's note. When newer files were skipped, name the newest one and why.
- R7 (optional). Skip a file whose `session_id` differs from its file name (`TelemetryHub.cs` names files after the session ID).

Generated files count as u_01's own attempts (confirmed; was PLAUSIBLE):
- Entrustment history: C pools every `*.jsonl` in the attempt's folder with the same `user_id`, `task_id` and `mode` (`edu/scorer/score.py:740-748`, key at `:744`; folder from `edu/app/server.py:121`). Unity always writes u_01 (`TelemetryHub.cs:70`). The provenance investigator added two stand-in practice files to a copy of `sessions/`: the second one's page read "level 1 ... over 3 attempts", and the third attempt was `fake_peg` (`<scratch>/provenance/out/run_history.txt`).
- Insurer report: over `edu.demo`'s folders (`edu/demo.py:38-40`), u_01 has 2 assessed attempts and 1 Passed: `fake_peg_assessed` (pass true, 44.6 s) and `s_peg_assessed_synthetic` (pass false, 56.18 s). No generated label; `collect` has no provenance filter (`edu/reports/program.py:38-80`). Editor run, once, on the f507f4c snapshot without the mock cohort: `<scratch>/product-review-edit/insurer_u01.out`.

### 6.2 Assists (confirmed on c-phase2; the same code is on f507f4c)

- The scorer counts every practice `talk_start`, even a 0.05 s tap with no answer (`score.py:544`, `:577`). Investigator run: an empty overlay log gave `assists` 2.
- An answer entry cannot show that it was spoken, that it helped, or which talk it answers. Spoken answers are always `caption` (`engine.py:296-299`), and `talking_since` is cleared at `talk_end` (`:204`).

Draft rule for C:
1. Log `asked` (spoken or typed), `helped` and `talk_t` on each answer. Add them to `PRIVATE_FIELDS` (`engine.py:37`) so B never receives them. Keep the `talk_start` time past `talk_end`.
2. Practice `assists` = `hint` entries + spoken, helpful answers whose `talk_t` matches a `talk_start`. At most one per talk.
3. A talk with no answer is not an assist. Flag it `talk_unanswered` and say so in the feedback.
4. Flag an answer whose `talk_t` matches no `talk_start`.
5. With no overlay log, count `talk_start` as an upper bound and flag it, like `hints_uncounted_no_overlay_log`.
6. Write the log entry before the speech plays.
7. Assessed mode is unchanged.

Taps need no cut-off: the browser sends no question when nothing was heard (`app.js:186-189`). A time threshold would be a scoring number with no published source (`AGENTS.md:57`).

### 6.3 Hand-off check (confirmed; interim count withdrawn)

- FLS: the transfer must be mid-air [S5][S2]. The manual's only penalty is for a drop outside the field of view or one that cannot be retrieved. It names no penalty for a transfer that is not mid-air [S5]. How proctors handle that case is UNVERIFIED.
- A pose-only detector (the giver's jaw starts opening in the same 30 Hz sample as the taker's starts closing, or one sample later) found 6/6 out and 6/6 back on both Unity recordings, with no false hits on the 13 ordinary releases.
- Both recordings are script-driven Autopilot runs, not human ones: `s_20261205_052700` (`unity/tools/README.md:69`; its drop at x = 0.13 m is the Autopilot move at `unity/cs-tests/playmode/Autopilot.cs:161-171`) and `s_20261205_040314` ([a3fa0a5] `unity/tools/README.md:47`). No human recording exists to test it on.
- The same-sample lag is a code path, not a learner action: the giver opens by itself once the other grasper takes the object (`Grasper.cs:276-282`). fls section 7 rejects pose inference (its Option B) for this reason: a frame-timing side effect that cannot say which object moved or whether a release seated.
- It finds 0 on every synthetic sample and on C's fakes, where the lag is 5 to 12 samples. Widening the window makes it count a missed take as a hand-off. The VR sketch would break it too (`unity/docs/vr-input.md:103-105`, not run).
- Recommendation:
  - No inferred hand-off count on any page: not the learner page, not the program page, not the insurer report.
  - B enforces the hand-off in `PegObject.Grab` (fls item 2 and section 6). No contract change.
  - Telemetry follows fls section 7 Option A: Contract 2 v2 with `grasp`, `handoff`, `seat` and `land`, each with `tool` and `obj`. On `handoff`, `tool` is the receiving grasper. C accepts v1 and v2 first: C's scorer and B's validator reject unknown events (`score.py:398`; `unity/tools/validate_session.py:62`). Bundle this with the `provenance` header field (6.5) in one bump (`AGENTS.md:42`, `:52`).
  - Violations are flags only, with no penalty value: G14 gives none [S5].
  - Call the starting grasper "start-side", not "non-dominant": the start side is always left (`PegObject.cs:10`).

### 6.4 Box-trainer target (confirmed)

- Every session on main is a mouse-and-keyboard run. A device field would hold one value. Adding a key breaks B's validator (`contracts/telemetry.schema.json:18`, `additionalProperties: false`). A version bump makes sessions unscorable until C updates.
- The 48 s level is the mean of two experts on the FLS trainer box [S3], using two Maryland dissectors [S3][S5]. C19 makes it a training endpoint: reached on 2 consecutive repetitions, then on 10 more nonconsecutive ones [S3]. G14 says finishing under the time limit does not guarantee a pass [S5]. Purpose-built VR peg tasks were not interchangeable with the box [S6][S7][S8]. That a mouse emulation is further off is INFERRED, not tested.
- Recommendation (aligned with fls item 1):
  - No "Passed" for one attempt. Show 48 s as a reference only: "within the 48 s box-trainer reference on this attempt", plus a streak toward 2 consecutive and 10 nonconsecutive. Places: `edu/scorer/score.py:497-503` (pass = all checks of one session), `edu/app/static/app.js:51`, `:326` (attempt page), `:649` (insurer page column), `edu/reports/program.py:210` (insurer markdown).
  - Curriculum "Met" (`app.js:603`) needs both counts. `edu/data/curricula/laparoscopic_fundamentals.json:11-12` asks for 2 consecutive only.
  - No Contract 2 change now.
  - C adds device-free wording to its own source text, catalog and insurer limits. Example: "The 48 s level was set on the physical FLS trainer box; simulator times are not interchangeable with it." The task file's source text is printed to insurers as written (`program.py:222`).
  - Propose an input field only in the PR that adds headset input, after C's OK.

### 6.5 Learner records mix generated, scripted and real attempts (confirmed)

- No attempt C shows today was made by a person. Provenance investigator, main 59fd283 (`edu/reports` and `edu/scorer` unchanged since f507f4c), `edu.demo` folders plus the mock cohort: 33 attempts, 0 unscored. 24 mock, 2 fakes, 6 synthetic or generator samples, 1 scripted Unity run, 0 human (`<scratch>/provenance/out/run_collect.txt`).
- u_01's practice cell: 6 attempts, best 42.73 s (the scripted `s_20261205_052700`), 7 assists. Assessed cell: 2 attempts, 1 passed, best 44.6 s (`fake_peg_assessed`). Curriculum "Met" shows for `mock_r2_a` and `mock_r3_a` (`app.js:603`).
- A real Unity session is also written as u_01 (`TelemetryHub.cs:70`, `:185`) into repo `sessions/` (`RepoPaths.cs:47-58`), so it merges into the same row. With one stand-in real pass added, u_01's "Met" turned true, and half of that streak was `fake_peg_assessed` (`run_met.txt`, same folder).
- Labels: `attempt_notes` cover 4 files and show only on the attempt page (`edu/app/catalog.json:49-53`; `app.js:364`). The mock rows and `*_synthetic` rows have none.
- "Assessed" is chosen by the learner with M before the first grasp (`DesktopInput.cs:118`; `PegTransferTask.cs:131-135`) and recorded under u_01. The insurer scope still says assessed attempts "get no hints or quiz cards" (`edu/reports/program.py:194-195`), which an insurer can read as proctored.
- A file-name rule cannot separate them. The scripted run has the same name format and header as a human run (`TelemetryHub.cs:449-458`; `unity/tools/README.md:69`). Play-mode test runs also write into repo `sessions/`, which is not git-ignored (`.gitignore` lists only `/sites/`).
- Proposal (design only, from the investigator):
  - A required header key `provenance` at Contract 2 schema_version 2: `person`, `scripted` (Unity scene, code moved the tools) or `generated` (written without Unity). A v1 header reads as `unrecorded`.
  - Only `person` counts toward grid cells, learner pages, curriculum Met, entrustment history and the insurer report. Every other attempt is listed with its label and never counted.
  - Order: C accepts header version 1 or 2 first (`score.py:337-338`; leave `SCHEMA_VERSION` at `:26`, which task, rubric and overlay files also use). Then B moves the schema, validator, Unity writer and generators. Raw v1 files are never rewritten (`AGENTS.md:58`).
  - One bump with the 6.3 events. B owns Contract 2; this needs the lead and C's thumbs-up.
  - Every person is still u_01 until `task_launch` carries `user_id` into the header (6.6). The launch panel also pre-fills u_01 (`app.js:113`).

### 6.6 `task_launch` has no handler in Unity (confirmed)

- `git grep -n task_launch f507f4c -- unity/Assets/Scripts` finds nothing. Investigators found the same on 59fd283 and on every b/ branch (`<scratch>/task-launch/branch_grep.txt`). A launch reaches the overlay switch and nothing else (`OverlayRenderer.cs:448-457`).
- C's side: `launch()` checks only that the socket is connected, then sets phase "launched" (`edu/app/live.py:72-79`). `note()` accepts any header (`:120-122`). The page opens whichever session finishes (`app.js:217-220`). An investigator reproduced it offline with C's `LiveBridge`: a launch for u_07 assessed, then a u_01 practice session, ended "finished" with that session's ID (`<scratch>/task_launch/bridge_probe.out`).
- The defaults hide it. Learner u_01 and Practice (`app.js:112-113`) equal Unity's constant user and default mode. Picking Assessed or another learner records practice for u_01, which mixes practice and assessed attempts (`AGENTS.md:59`).
- Smallest B handler (design, not built), peg only tonight (C lists chole as `coming_soon`, `edu/app/catalog.json:29`):
  - New `Runtime/TaskLaunch.cs`, added from `Bootstrap.cs` only with `-taskLaunch` (`RepoPaths.cs:62-68`). Without the flag, behaviour is as today.
  - While `hub.TaskRunning`, warn "ignored: a task is running" and return. `BeginTask` aborts a running session (`TelemetryHub.cs:159`), and Contract 4 says to ignore a launch mid-task (`AGENTS.md:147`).
  - Validate task `fls_peg_transfer`, case `case_000`, mode, and user ID by C's rule (`live.py:24`).
  - Arm, do not start: `Restart()`, set the mode, set the user. The first grasp still writes the header and `task_start` (`PegTransferTask.cs:137-142`, `:166-169`; decision `AGENTS.md:253`).
  - `TelemetryHub.cs:70`: the constant becomes a settable `UserId`, default u_01. Lock M until the task starts so the header equals what C sent.
  - Add `case "task_launch": break;` to `OverlayRenderer.cs:448-457`. Put the handler on the replay-off list (`Playback/SessionPlayback.cs:73-87`).
  - B's own tools reject `task_launch` too: `unity/tools/replay_server.py:114-119` (unknown cmd, needs an `id`), `unity/tools/overlay_contract.py:90-95`.
- C (design): open the score only when the header's task, case, mode and user equal `launch_sent` (`live.py:77`, `:120-122`; `app.js:217`). Otherwise show "The simulator did not use this launch." The status at `app.js:120` should say the first grasp in the simulator starts the task.
- Verify after both land: Unity with `-taskLaunch`, `python -m edu.app --live`, Start for u_07 in Assessed, grasp, finish. `head -1 sessions/<id>.jsonl` shows u_07 and assessed, and the attempt is under `#/learner/u_07`.

### 6.7 D's business docs make clinical-use and outcome claims (confirmed)

On main (checkout `out`; `docs/` unchanged through 59fd283), D's pitch deck, business model and first wireframe pitch patient-specific pre-operative rehearsal, outcome benefit and an insurer partner. `docs/README.md:3`: AGENTS.md wins over `/docs`. Deck p.4 ends with "Next: live demo", so an audience will read our demo as patient-specific. Agents must not edit `/docs` (`docs/README.md:10`); every change below is owner D's. Deck text: `<scratch>/product-review-edit/deck/deck.txt` (PyMuPDF extract).

| # | Claim on main | Where | Conflicts with | Replacement |
|---|---|---|---|---|
| D1 | Pre-operative rehearsal on a real patient: "Rehearse before you operate", "A patient's CT or MRI goes in", "Surgeons rehearse their own patients." | `docs/business/pitch-deck.pdf` p.4 | `AGENTS.md:11`, `:68`; `PLAN.md:12`, `:58` (uploads are explore only) | Title "Practice the procedure on real, de-identified anatomy". Step 1 "A public, de-identified CT or MRI from the case library". Footer "Students and residents train on a shared case library. Not for clinical use." |
| D2 | "a simulation of that exact anatomy" | deck p.4 | False for the demo case: cystic duct, cystic artery and common bile duct are `hand_modeled` (`assets/case_001/manifest.json:26`, `:33`, `:40`) | "Organs segmented automatically; key ducts and vessels hand-modeled at textbook sizes." |
| D3 | Outcome claims: "surgical rehearsal that lowers risk and premiums" (p.1); "Rehearsal before surgery prevents harm, and insurers can price that." (p.3) | deck p.1, p.3 | `PLAN.md:21`: VR-to-OR evidence is still to be built | "Hypothesis: measured simulated practice builds skill, and insurers can price a reproducible practice record. Not yet shown." |
| D4 | "11.2 → 5.7" claims per 100 coverage years, cited to Clinician.com | deck p.3; `docs/business/business-model.md:30` | `PLAN.md:21` | Figures confirmed [S9], with caveats the deck drops: before and after training in the same 292 OB/GYNs, team training on a high-acuity case (not VR procedure training), the 1-year comparison not significant, no difference in indemnity paid or injury severity. Caption with those caveats; cite the journal |
| D5 | "Practice earns premium credits from partner insurers" | deck p.4 | No partner exists; `business-model.md:83-84` list the first partner and filing as open questions | "Goal: a practice record insurers could credit. No insurer partner yet." |
| D6 | "surgeons rehearse cases, including on their own patients' scans" | `business-model.md:7` | `AGENTS.md:11`; `PLAN.md:12` | "Trainees rehearse procedures on public, de-identified scans; each run gives a reproducible, simulated practice record insurers could review." |
| D7 | "CME and MOC credit" as the surgeon incentive | `business-model.md:75` | `AGENTS.md:60`: no wording that implies official certification | "Private coaching and a practice log. We offer no CME, MOC or board credit." |
| D8 | No "Not for clinical use" anywhere; "Patient 0142 · CT · Run 3"; "Patient model from the CT" | `docs/ui-screens/01-rehearse.html:232` (template is JSON-encoded on that line; `grep -c -i clinical` on the file returns 0) | `AGENTS.md:11`; `docs/ui-screens/README.md:12` | Add "Not for clinical use. Training only. De-identified public scan." (B's string, `CaseView.cs:230`). "case_001 · public de-identified CT · Practice · Attempt 3" |

Regulatory context (an inference, not legal advice): Surgical Theater's SuRgical Planner, also sold as "Surgery Rehearsal Platform", is an FDA Class II device (21 CFR 892.2050, product code LLZ) whose indications include pre-operative planning and surgical training [S10]. "Surgeons rehearse their own patients" moves our pitch toward that cleared use. Whether this product would need clearance was not checked; that needs counsel.

## 7. What was not checked

- No person has played the build. No headset, no Windows PC, no standalone build. No agent on this team started Unity.
- Every key, screen and Verify step comes from reading code. Text size, overlap, projector legibility and load times were not seen. The camera pan was read, not used.
- The chole_cvs scene (F2) was read only for the items above. Its learner flow is in `chole-cvs-clinical-review.md`, not here.
- C's voice, demo, reports, mock cohort and launch panel were read, not run, except one editor run of `collect` and `insurer_report` on the f507f4c snapshot without the mock cohort. The insurer page was not rendered.
- The overlay-log refusal comes from reading `SessionRecording.cs:390-403` and `SessionPlayback.cs:321-332`, not from a run.
- `task_launch` findings come from code and an investigator's offline `LiveBridge` probe. No Unity or socket run. The handler and C-side designs were not compiled.
- The fresh-clone F9 order depends on checkout timestamps. It was measured on 3 macOS worktrees, not on Windows or with parallel checkout.
- The UHN page was checked through WebFetch's summary; the raw HTML was not grepped.
- D's deck sources other than [S9] (Clinician.com, APSF, CRICO, MDedge), its market figures, and FDA applicability to this product were not checked by the editor.
- Tests and builds: not run: build checks are run later by the lead, serially.

## Sources

S1 to S4 were opened by the supervising agent in the first pass. S5 was opened by a follow-up investigator. The supervising agent checked S6 to S8 through PubMed. In this edit the editor re-opened S3 and S5 (PDF text in `<scratch>/product-review-edit/dl_c19/c19.txt` and `<scratch>/product-review-edit/dl_g14/g14.txt`), opened S9 through PubMed, and opened S10 (text in `<scratch>/product-review-edit/dl_fda/k170793.txt`).

| ID | Source | Used for |
|---|---|---|
| S1 | University Health Network, FLS skills modules page: https://uhn.ca/Education/About-Us/Portfolios/Centres-of-Excellence/Temerty_Chang_Telesimulation_Centre/FLS/Pages/skills_modules_tasks.aspx . Objects are "transferred to the opposite forceps". No PMID or DOI | Hand-off between instruments only. **Not** mid-air |
| S2 | ClinicalTrials.gov NCT03083483 protocol: https://cdn.clinicaltrials.gov/large-docs/83/NCT03083483/Prot_SAP_000.pdf . "must be done in the air without assistance from the pegs". Secondary source | Mid-air hand-off |
| S3 | FLS Proficiency-Based Curriculum (C19), updated May 2019: https://www.flsprogram.org/wp-content/uploads/2014/02/Proficiency-Based-Curriculum-updated-May-2019-v24-.pdf . Task 1: 48 s with no drops outside the field of view, on 2 consecutive repetitions, then 10 more nonconsecutive ones. Levels "derived from the mean performance of two experts". Lists the FLS trainer box and 2 Maryland dissectors | 48 s is a box level and a training endpoint; repetition rule |
| S4 | Apple Support 102439: https://support.apple.com/en-us/102439 . The top row controls "different functions on your Mac" by default | Fn+F9 |
| S5 | FLS Manual Skills Written Instructions (G14), revised Feb 2014: https://www.flsprogram.org/wp-content/uploads/2014/03/Revised-Manual-Skills-Guidelines-February-2014.pdf . "Each transfer must be mid-air without using the board or pegs". 300 s maximum. Timing from the touch of the first object to the release of the last. Penalty only for a drop outside the field or one that cannot be retrieved. Finishing under the maximum time does not guarantee a pass; no penalty values given | Mid-air rule, penalties, timing, no pass on time alone |
| S6 | Brinkman et al. 2013, Surg Endosc. PMID 23549769, https://doi.org/10.1007/s00464-013-2930-7 . VR and box scores correlated, but "they were not interchangeable" | Box target |
| S7 | Chellali et al. 2014, Surg Endosc. PMID 24771197, https://doi.org/10.1007/s00464-014-3538-2 . "subjects performed significantly better in the FLS trainer" | Box target |
| S8 | Zhang et al. 2013, Surg Endosc. PMID 23572217, https://doi.org/10.1007/s00464-013-2932-5 . "the transfer of training between systems was not significant" | Box target |
| S9 | Schaffer AC et al. 2021, Obstet Gynecol 138(2):246-252. PMID 34237759, https://doi.org/10.1097/AOG.0000000000004464 . Retrospective before and after comparison of 292 OB/GYNs at one insurer; team training during a high-acuity case. 11.2 vs 5.7 claims per 100 coverage years over the full period; 1-year comparison not significant; no difference in indemnity or injury severity (abstract) | 6.7 D4 |
| S10 | FDA 510(k) summary K170793: https://www.accessdata.fda.gov/cdrh_docs/pdf17/K170793.pdf . SuRgical Planner, other trade name Surgery Rehearsal Platform. Class II, 21 CFR 892.2050, product code LLZ. Indications include pre-operative planning and surgical training in a virtual environment. No PMID or DOI | 6.7 regulatory context |

## Changes for code owners

| # | Change | File:line (main f507f4c) | Owner | Verify |
|---|---|---|---|---|
| 1 | F9 rule R1 to R7: filter, skip-and-try-next, real sessions first, named sample fallback | `unity/Assets/Scripts/Runtime/Playback/SessionPlayback.cs:636-670`, `:321-334` | B-main | Section 1, row 1 |
| 2 | SAMPLE banner with C's note | `unity/Assets/Scripts/Runtime/Playback/PlaybackHud.cs:41-47` | B-main | Fresh clone, Fn+F9: no "Recorded ... by u_01" for a fake |
| 3 | Pill only when `talk_start` is written; no-task note | `unity/Assets/Scripts/Overlay/OverlayRenderer.cs:677-689`, `:765` | B-main | Hold T before the first grasp: no pill |
| 4 | Send a caption to Unity when nothing was heard | `edu/app/static/app.js:189` | C | Tap T silently in a practice task: a caption shows in Unity |
| 5 | Top-left copy per section 2, including "FLS-style peg transfer (simulated)" | `unity/Assets/Scripts/Runtime/DesktopInput.cs:27-31`, `:180`, `:184-185`, `:203`, `:206` | B-main | Play, read the top-left |
| 6 | R confirm within 3 s while a task runs | `unity/Assets/Scripts/Runtime/DesktopInput.cs:117` | B-main | Grasp, R once, finish: `task_end` present |
| 7 | Assist rule 6.2 | `edu/attending/engine.py:37`, `:202-204`, `:296-299`; `edu/scorer/score.py:544`, `:577` | C | 0.1 s talk pair, no answer: `assists` 0 |
| 8 | "Each answered question counts" wording; drop "not built yet" | `edu/README.md:76`, `:103`, `:137` | C | Read the lines |
| 9 | No "Passed" for one attempt; 48 s as a box-trainer reference with a 2 + 10 streak; box-trainer disclosure in source texts, catalog and insurer limits | `edu/scorer/score.py:497-503`; `edu/app/static/app.js:51`, `:326`, `:649`; `edu/reports/program.py:198-202`, `:210`, `:222`; `contracts/tasks/fls_peg_transfer.json:9`, `:13`; `edu/app/catalog.json:6` | C | Score `sessions/fake_peg_assessed.jsonl`: no "Passed" on its page or in `GET /api/insurer.md`; the limits list names the box |
| 10 | Curriculum "Met" needs 2 consecutive plus 10 nonconsecutive | `edu/data/curricula/laparoscopic_fundamentals.json:11-12`; `laparoscopic_cholecystectomy.json:11-12`; `edu/app/static/app.js:603` | C | `mock_r2_a` (3 straight passes) no longer shows "Met" |
| 11 | Anatomy view loading text, on-screen error, legend | `unity/Assets/Scripts/Runtime/CaseView.cs:139-145`, `:231`; reuse `Chole/CholeHud.cs:102-107` | B-main (A confirms wording) | Section 1, row 7 |
| 12 | Tool keys off on the peg board | `unity/Assets/Scripts/Runtime/Instruments/InstrumentRack.cs:338-343` | B-main | Peg task, H, finish: no hook lines |
| 13 | Hand-off rule in `PegObject.Grab` (fls item 2, section 6). No inferred count on any page | `unity/Assets/Scripts/Runtime/PegObject.cs:97-127`; `edu/data/rubrics/fls_peg_transfer.json:4` stays without an inferred rule | B-main | fls check M1: Q only, carry a left object to a right peg, release: the object returns and the HUD stays (0/6) |
| 14 | Contract 2 v2 in one bump: `grasp`, `handoff`, `seat`, `land` with `tool` and `obj` (fls section 7 Option A) plus header `provenance` (6.5). C accepts v1 and v2 first | `contracts/telemetry.schema.json:17-20`; `AGENTS.md:42`, `:52`; `unity/tools/validate_session.py:62`, `:66`, `:245-251`; `edu/scorer/score.py:337-338`, `:398` | lead (B owns Contract 2), C first | A v2 file with a `handoff` line and `provenance` passes the validator and the scorer; a v1 file still passes |
| 15 | Count only `person` attempts; list the rest with their label | `edu/reports/program.py:38-80`, `:102-114`, `:147-168`; `edu/scorer/score.py:744`; `edu/app/static/app.js:230-270`, `:603`, `:611-635`, `:670-693` | C, after 14 | `collect` over the demo folders: 0 counted, every attempt listed as not a person's |
| 16 | Until 15 lands: label generated learners and fakes on the insurer and program pages | `edu/demo.py:58-62`; `edu/reports/program.py:198-202`; `edu/app/catalog.json:49-53` | C | `python -m edu.demo`, open `#/insurer`: the page says the mock learners and u_01's rows are generated |
| 17 | Insurer scope: assessed is self-selected and recorded under one learner ID | `edu/reports/program.py:194-195` | C | `GET /api/insurer.md`: the scope line says so |
| 18 | `task_launch` handler, peg only, behind `-taskLaunch`; settable user ID; M locked once armed | new `unity/Assets/Scripts/Runtime/TaskLaunch.cs`; `TelemetryHub.cs:70`; `PegTransferTask.cs:131-135`; `Bootstrap.cs`; `Overlay/OverlayRenderer.cs:448-457`; `Playback/SessionPlayback.cs:73-87` | B-main | `python3 unity/tools/ws_client.py --duration 120 --send '{"cmd":"task_launch","task_id":"fls_peg_transfer","case_id":"case_000","mode":"assessed","user_id":"u_07"}'`, then grasp: the header shows u_07 and assessed; a second launch mid-task is ignored and the session keeps writing |
| 19 | B's tools accept `task_launch` | `unity/tools/replay_server.py:114-119`; `unity/tools/overlay_contract.py:90-95` | B-main | `check_command` on a `task_launch` line returns no error |
| 20 | Open the score only when the header matches `launch_sent`; status text names the first grasp | `edu/app/live.py:72-79`, `:120-122`; `edu/app/static/app.js:120`, `:217` | C | Replay server looping `s_20261205_052700`, Start for u_07 Assessed: the page does not jump to that u_01 practice attempt |
| 21 | Fix the stale late-join text | `unity/README.md:59`; `unity/tools/replay_server.py:11-12` | B-main | Read against `TelemetryHub.cs:38-45` |
| 22 | Done: the runbook is re-based on f507f4c with `edu.demo`, the launch warning and the camera keys, and re-checked on ffee2b9 | [demo-runbook.md](demo-runbook.md) | lead | Read its ffee2b9 status block |
| 23 | Before building VR input, require a trigger release before a jaw closes again | `unity/docs/vr-input.md:103-105` | B-parallel | Read against `Grasper.cs:276-282`; Play test with both triggers held (not run) |
| 24 | Deck: drop the patient-specific, exact-anatomy, outcome and partner lines (6.7 D1 to D5) | `docs/business/pitch-deck.pdf` p.1, p.3, p.4 | D | Extract the text: no "own patients", "patient's CT", "exact anatomy", "partner", "prevents harm" or "lowers risk" |
| 25 | Business model: drop "own patients' scans" and the CME and MOC incentive; add the S9 caveats | `docs/business/business-model.md:7`, `:30`, `:75` | D | `grep -n "own patients" docs/business/business-model.md` prints nothing; line 75 no longer offers CME or MOC; line 30 names team training, not VR |
| 26 | Wireframe: add the notice, de-identify the case | `docs/ui-screens/01-rehearse.html:232` | D | `grep -c "Not for clinical use"` on the file is at least 1; `grep -c "Patient 0142"` is 0 |
