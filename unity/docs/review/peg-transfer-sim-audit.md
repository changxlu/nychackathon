# FLS peg transfer: what the simulation actually does (sim-audit)

Reviewed by AI agents in reviewer roles (surgeon). Not a clinician sign-off. Not for clinical use.

Team: Surgical fidelity, FLS peg transfer. Task: sim-audit. Lens: an AI agent taking the role of an expert surgeon judging FLS rules. Written by an AI agent working for lead B-William. No clinician reviewed this document. Base commit: main `96ab222`.

**Status on main ffee2b9 (checked 02:45, 5 Dec):**

- A7, D7: the camera now pans (right-drag) and zooms (right button plus scroll) since `f507f4c` (`ScopeCamera.cs`). "Whole reach box in view" holds only at the start view. Backspace returns to it.
- C8 and section 5 "VR input: none on main": main now has unfinished VR hand-input code in `Runtime/Vr/`. Nothing in the scene uses it, so one grasper at a time still stands.
- G1: main has C's `contracts/tasks/fls_peg_transfer.json` since `f507f4c`, and Unity reads it. The step names still match. G1's Verify step ("no `tasks` folder") no longer works.
- Summary 4, H3: main's scorer gives no entrustment level under 3 attempts (`edu/scorer/score.py:636`, `649-650`). "Level 3" in H3's check run is PR #13's scorer only. One attempt at or under 48 s with no drop still passes on main.
- H3, H5, change 11: `app.js` is deleted on main and `index.html` says the pages are being rebuilt. The "Passed" and "Learner" lines and change 11's Verify step cannot be checked there. The API still returns `passed` (`server.py:193`). `catalog.json:6` and `:12` are unchanged.
- B2: the runbook draft was rewritten. The one-handed carry is now its 0:10 to 0:45 row, not line 59.
- Summary 3, D1: the drop decision cited as `AGENTS.md:249` is now line 253. Same text.
- Section 5, A's grasper visual: main swaps only renderers for A's model. The grab sphere is unchanged, so C1 and C9 stand.
- Every other finding (A1-A6, B1-B6, C1-C7, C9, D1-D6, E1-E5, F1-F4, G2, H1, H2, H4, H5's Unity part, I1, I2) was re-checked on `ffee2b9` and still holds. Changes 1-10 and 12-15 are still open; change 10 is only partly met (no level under 3 attempts, but one attempt can still pass).

## 1. Scope

- Unity code read: main at `96ab222` (checkout `out`). The brief named main `2b859cb` and pr23 `a3fa0a5`. Main moved during this run: PR #65 (`b/peg-rules`) merged at 00:31 and changed `PegObject.cs`, `PegTransferTask.cs`, `PegTransferSceneBuilder.cs` and `DesktopInput.cs`. Section 2 lists what changed. Every `unity/` line number below is main at `96ab222` unless marked "pr23". `Grasper.cs`, `TelemetryHub.cs`, `Ids.cs`, `TelemetryLines.cs` and `Bootstrap.cs` are identical in both.
- Main is now `ffee2b9`. `PegObject.cs`, `PegTransferTask.cs`, `PegTransferSceneBuilder.cs`, `Autopilot.cs` and the recorded peg sample are unchanged since `96ab222`. `Grasper.cs`, `DesktopInput.cs`, `TelemetryHub.cs`, `Bootstrap.cs` and `OverlayRenderer.cs` changed, but the peg rules cited here did not. What changed: the camera can pan and zoom (A7, D7), unfinished VR hand-input code exists (C8), main has C's task file (G1), main's scorer gives no level under 3 attempts (H3), the web pages are being rebuilt (H3, H5), and the drop decision cited as `AGENTS.md:249` is now line 253.
- C code read: `c-scorer` (PR #13 at `1032285`): `edu/scorer/score.py`, `contracts/tasks/fls_peg_transfer.json`. `c-web` (PR #26 at `30937fd`): `edu/app`. Pass logic is the same in both scorers (diffed).
- To read a cited range: `git show 96ab222:<path> | sed -n <from>,<to>p`.
- To rerun the scorer without writing into C's checkout: copy `c-scorer/edu/scorer/score.py` to a scratch folder and run `python3 -B score.py <session> --task <c-scorer>/contracts/tasks/fls_peg_transfer.json --contracts out/contracts --assets out/assets`.
- Severity: **high** = could mislead a learner or an auditor. **medium** = fidelity gap that changes difficulty or time. **low** / **info** = minor gap or plain fact.
- Nothing here was run in Unity. "Play:" lines are key sequences for whoever runs the build.

## Summary

1. A full attempt completes, and can score "pass", with no mid-air hand-off, in any hand order, and with the board used as the transfer point. Nothing in the session file shows it (B2, B3, B4, I1).
2. Placement precision is not simulated. Pegs have no collider and a release within 9 mm of a free peg snaps the object onto it. Same in assessed mode, never counted as an assist (C4, C6, C7).
3. Drops now follow the decision at `AGENTS.md:249` (written only when the object is out of reach). Released objects fall straight down and the tips are clamped inside the reach box, so a human rarely produces a drop. "Drops: 0, within the limit of 0" is weak evidence (D1, D4).
4. C's scorer says `"pass": true` for one attempt at or under 48 s with no drop line, and the web app shows "Passed". FLS treats 48 s as a proficiency level for 2 consecutive plus 10 more attempts, measured by experts on the physical box. Main's scripted Unity recording, with its one forced drop line removed, scores pass true and simulated entrustment level 3 with PR #13's scorer. Main's scorer gives the same pass but no level under 3 attempts (H3, H4).
5. Every session carries `user_id` `u_01`, and the web app pools the whole sessions folder as one learner's history (H5).
6. Matches FLS: return trip required, clock from first grasp to last seat, drop only when the object cannot be retrieved, step names match C's task file (B1, E1, E3, D1, G1).

## 2. What PR #65 changed (pr23 `a3fa0a5` to main `96ab222`)

| Item | pr23 `a3fa0a5` | main `96ab222` |
|---|---|---|
| `drop` | Every release that did not seat (pr23 `PegObject.cs:111-124`) | Only an object that rests out of reach or falls past the table (`PegObject.cs:183-233`) |
| Start | Enter key or first grasp (pr23 `DesktopInput.cs:61`, pr23 `PegTransferTask.cs:107-114`, `127-130`) | First grasp only (`DesktopInput.cs:61`, `PegTransferTask.cs:143-150`, `166-169`) |
| Recorded sample | `s_20261205_040314.jsonl`: its drop at t=8.342 was a mid-air release that was grasped again (pr23 `cs-tests/playmode/Autopilot.cs:90-98`) | `s_20261205_052700.jsonl`: drop at t=22.02 from a release beyond reach (`cs-tests/playmode/Autopilot.cs:161-182`) |
| Where a lost object goes | Inline formula (pr23 `PegObject.cs:162`) | `PegTransferSceneBuilder.RecoverPosition` (`PegTransferSceneBuilder.cs:161-169`) |

## 3. Findings

All `unity/` paths below are under `unity/Assets/Scripts/Runtime/` unless a longer path is given.

### A. Board and objects

| ID | Fact | Evidence | Sev | Verify |
|---|---|---|---|---|
| A1 | Board is 110 mm wide (x), 75 mm deep (z), 6 mm thick, top at y = 0, centred on the origin. Table 800 x 800 mm, top 6 mm below the board top. | `PegTransferSceneBuilder.cs:17-19`, `39-45` | info | Read the lines. |
| A2 | 12 pegs. Left group at x = -40 and -20 mm, right group at x = +20 and +40 mm, each group 2 columns by 3 rows at z = -20, 0, +20 mm. Same grid on both sides. The FLS board has a parallel pattern on one side and a circular one on the other (S1). | `PegTransferSceneBuilder.cs:47-51`, `64-77` | low | Read the lines. |
| A3 | Pegs 25 mm tall, 4 mm diameter, 20 mm apart. Visual only: the collider is stripped. | `PegTransferSceneBuilder.cs:20-22`, `79-83` | see C6 | Read the lines. |
| A4 | 6 objects: solid cylinders 12 mm across, 6 mm tall, 5 g, box collider 12 x 6 x 12 mm, no hole. FLS uses six rubber ring objects (S1). | `PegTransferSceneBuilder.cs:23`, `53-61`, `88-109`; `PegObject.cs:45` | medium | Read the lines. |
| A5 | Objects always start on the learner's left pegs. No handedness setting. FLS puts them on the side of the non-dominant hand (S1), so a left-handed learner practises the mirror of the FLS hand order. | `PegTransferSceneBuilder.cs:8-9`, `53-61` | medium | Read the lines. |
| A6 | Real FLS board, peg and ring dimensions: UNVERIFIED. Neither FLS document opened (S1, S2) gives sizes; one web search found only unrelated commercial pegboards. The sim's sizes cannot be compared to the hardware from sources opened in this run. | none | info | None possible yet. |
| A7 | Camera fixed at (0, 0.17, -0.20) m, aimed at the board centre, vertical field 40 degrees. The whole tip reach box (D1) lies inside the view at 16:9 and 4:3 (scratch geometry check, not in Unity). FLS asks for the whole pegboard to be visible (S1). Changed on `f507f4c`: right-drag pans the camera and right button plus scroll zooms it (`ScopeCamera.cs`). This check holds only at the start view. Backspace returns to it. | `Bootstrap.cs:88-91` | info | Play: drive a tip to each travel limit; it stays on screen. |

### B. Rules the code enforces

| ID | Fact | Evidence | Sev | Verify |
|---|---|---|---|---|
| B1 | Return trip required. Phase TransferOut ends only when all 6 sit on right pegs (writes the first `step_complete`). TransferBack ends only when all 6 sit on left pegs (writes the second `step_complete`, then `task_end`). Matches S1. | `PegTransferTask.cs:37`, `189-207`; `PegTransferSceneBuilder.cs:141-146` | info | Play: put all 6 on the right; HUD switches to "move all objects back to the left pegs (0/6)". |
| B2 | Mid-air hand-off is not required. Either grasper can carry an object from a left peg to a right peg: both tips share one travel box and nothing records which tool grasped or seated an object. S1 requires every transfer to pass mid-air from one hand to the other. C's catalog tells learners the task passes each object hand to hand in mid-air. The demo runbook (`demo-runbook.md`, its 0:10 to 0:45 row) has the presenter do exactly this one-handed carry. | `DesktopInput.cs:27-28`, `73-93`; `PegTransferTask.cs:166-207`; c-web `edu/app/catalog.json:12` | high | Play: press Q, never Tab or E. Carry each object to a right peg, then back. Expect "complete" and a `task_end` line. |
| B3 | Hand order is not enforced (S1: out trip lifted by the non-dominant hand and placed by the dominant one, back trip the reverse). `LastToolId` is only used to label a drop. | `PegObject.cs:79`, `102-106`, `232`; `PegTransferTask.cs:166-207` | high | Play: do the whole task with E (right grasper) only. |
| B4 | Using the board as the transfer point leaves no trace. Release over the board, pick it up with the other grasper: the release ends as Landed, nothing is written, and the Landings counter is not in telemetry. S1 says a drop cannot serve as the transfer point. | `PegObject.cs:97-110`, `212-216`; `PegTransferTask.cs:47-52`, `171-176` | high | Play: release between the peg groups, Tab, grasp it. The session file has no line for it. |
| B5 | The retrieving hand is not enforced. S1: pick a dropped object up with the hand that dropped it. Any grasper can take it. | `Grasper.cs:125-148` | medium | Read the lines. |
| B6 | Colour and order of objects are free (only the side is checked). Matches S1. | `PegTransferSceneBuilder.cs:141-146` | info | Read the lines. |

### C. Grasp, hand-off and seating assists

| ID | Fact | Evidence | Sev | Verify |
|---|---|---|---|---|
| C1 | Grab: closing the jaw takes the nearest object whose collider touches a 10 mm sphere at the tip, at any angle. Jaw shape plays no part. VBLaST picks only when a jaw contact lies inside the ring hole's bounds (S3). | `Grasper.cs:19`, `125-148` | medium | Play: close the jaw with the tip 8 mm beside an object; it is taken. |
| C2 | Grab cue: both jaws turn yellow when closing now would pick something up. | `Grasper.cs:178-180` | medium | Play: hover a tip near an object. |
| C3 | Hand-off: the receiving grasper takes the object the moment its sphere touches it, and the giver opens by itself. There is no moment where both jaws hold. VBLaST simulates the two-tool hold (S3). | `Grasper.cs:11-13`, `163-169`; `PegObject.cs:92-110` | medium | Read the lines. |
| C4 | Seat snap: opening the jaw with the object within 9 mm (horizontal) of a free peg's axis and no higher than 37 mm (25 mm peg plus 12 mm) teleports it to the peg foot, upright. The target is an 18 mm circle around a 4 mm peg. | `PegTransferSceneBuilder.cs:24-25`, `122-138`; `PegObject.cs:119-120`, `133-147` | high | Play: release 8 mm off a peg axis at 30 mm height; the object jumps onto the peg. |
| C5 | Seat after a fall: released at any height, the first upward-facing contact within 9 mm of a free peg seats it. | `PegObject.cs:164-181` | medium | Play: release 60 mm above a free peg. |
| C6 | No post collision: a held object passes through peg posts and seated objects and can be slid in at board level. FLS objects are rings placed onto pegs (S1). VBLaST gives the posts cylinder collision shapes (S3). | `PegTransferSceneBuilder.cs:79`; `PegObject.cs:19-20` | high | Play: hold an object 5 mm above the board, sweep it sideways through a free peg, release inside the zone; it seats. |
| C7 | None of C1 to C6 depends on mode. Mode only goes into the header and the HUD, and the learner sets it with M while idle. C's scorer counts only hints and `talk_start` as assists. An assessed attempt has the same built-in help as practice, and none of it is recorded. | `PegObject.cs:40-41`; `PegTransferTask.cs:26-27`, `65-71`, `131-135`, `149`; `DesktopInput.cs:63`, `120`; c-scorer `edu/scorer/score.py:444-491` | high | Play: press M (HUD shows `[assessed]`), repeat C2 and C4; same behaviour. |
| C8 | Desktop input moves one grasper at a time (Tab, Q, E switch). No simultaneous two-hand motion. No VR input code on main at `96ab222`. From `f507f4c` main has unfinished VR hand-input code in `Runtime/Vr/`, but nothing in the scene uses it. | `DesktopInput.cs:52-98` | medium | Read the lines. |
| C9 | The tool has no solid collider, so it cannot knock an object off a peg. The tip can go 4 mm below the board top. | `Grasper.cs:15`, `58-66`; `DesktopInput.cs:27` | low | Read the lines. |

### D. Drops

| ID | Fact | Evidence | Sev | Verify |
|---|---|---|---|---|
| D1 | A `drop` line is written only when a released object comes to rest (0.3 s under 1 cm/s) with its centre outside \|x\| <= 100 mm, \|z\| <= 70 mm, or falls below y = -0.3 m. Tool = the grasper that released it. Matches `AGENTS.md:249`. | `PegObject.cs:53-62`, `183-233`; `PegTransferTask.cs:178-187` | info | Read the lines. |
| D2 | A release that ends off a peg but inside reach ends as Landed: nothing written, the object stays and can be grasped again. Matches S1 (no penalty for a drop in view that is retrieved). | `PegObject.cs:97-110`, `212-216` | info | Play: release over the board; HUD `drops=` stays 0. |
| D3 | A dropped object is put back on the board's front edge and must still be transferred: the task ends only when all 6 are seated. S1: an object dropped out of view may not be retrieved and the candidate carries on with the rest. After a drop the sim time includes one transfer that S1 does not ask for. | `PegObject.cs:222-233`; `PegTransferSceneBuilder.cs:141-146`, `161-169` | medium | Read the lines. |
| D4 | A human can rarely cause a drop. Tips are clamped to \|x\| <= 90 mm, \|z\| <= 60 mm. A released object falls straight down from rest. It ends outside the reach box only if carried at the travel limit on the tip's outer side (its centre can sit up to about 19 mm from the tip: 10 mm sphere plus 9 mm box half-diagonal), or if it tumbles 45 mm off the board. B's own Autopilot moves the tip 30 mm past the reach limit, beyond the human clamp, to make its one drop. Real rings bounce and roll; these do not. | `DesktopInput.cs:27-28`, `90-92`; `PegObject.cs:53-55`, `155-161`; `PegTransferSceneBuilder.cs:99-103`; `Grasper.cs:19`, `127`; `unity/cs-tests/playmode/Autopilot.cs:163-171` | high | Not run in Unity. Play: carry an object to the far right limit and release it; see whether a drop line appears. |
| D5 | The reach box ignores object size. The grab test hits colliders, so an object centred up to about 6 mm past the reach limit can still be gripped, yet if it rests there it is put back and counted as a drop. | `Grasper.cs:127`; `PegObject.cs:47-55`, `208-211` | low | Read the lines. |
| D6 | Drops before `task_start` or after `task_end` are neither written nor counted. | `PegTransferTask.cs:181`, `184` | info | Read the lines. |
| D7 | The whole reach box is in camera view (A7), so every drop the sim writes is an object in view that cannot be retrieved. S1 penalises that case too. On main from `f507f4c` this holds only at the start camera view (A7). | `PegObject.cs:53-55`; `Bootstrap.cs:88-91` | info | As A7. |

### E. Clock, end and time limit

| ID | Fact | Evidence | Sev | Verify |
|---|---|---|---|---|
| E1 | Start: the first successful grasp, and nothing else. `Grasper` raises `Grasped` inside `SetClosed`, the task starts the session in that same call, and the header plus `task_start` at t = 0 are written. No key starts it. The approach to the first object is neither timed nor recorded. S1 and S2 start timing when the first object is touched; a grasp is the nearest event the sim has, since tools make no contact. | `Grasper.cs:106-113`, `140-148`; `PegTransferTask.cs:14-19`, `143-150`, `166-169`; `TelemetryHub.cs:111-150`, `254-262`; `DesktopInput.cs:61` | info | Play: press Enter while idle; no file. Grasp; the line after the header is `{"t":0,"event":"task_start"}`. |
| E2 | The clock is real time. It keeps running while an overlay card pauses physics, during quiz cards and during push-to-talk. In practice mode those seconds count against the 48 s target. | `TelemetryHub.cs:14-17`, `254-262`; `unity/Assets/Scripts/Overlay/OverlayRenderer.cs:373-374` | medium | Read the lines. |
| E3 | End: the frame the last object seats on a left peg writes the second `step_complete`, then `task_end`. S1 and S2 stop timing at release of the last object. Same frame when the last release seats directly; a release above the peg ends at touchdown, a little later. | `PegTransferTask.cs:198-206`; `TelemetryHub.cs:153-166` | low | Read the lines. |
| E4 | No time limit. Nothing stops the attempt at 300 s; it runs until all 6 are back or R is pressed. S1: 300 s maximum, the candidate is stopped and scores zero. C flags `over_max:time_s` afterwards. | `PegTransferTask.cs:189-207` (the only end path); c-scorer `edu/scorer/score.py:388-400` | medium | Play: grasp once, wait past 300 s; HUD `t=` keeps counting. |
| E5 | R mid-task closes the session file with no `task_end`; the file stays in `sessions/`. C scores it as incomplete (pass false) and the web app counts it in the history used for the entrustment level. | `PegTransferTask.cs:152-162`; `TelemetryHub.cs:168-175`; c-scorer `edu/scorer/score.py:345-361`, `402-403`, `581-596`; c-web `edu/app/server.py:102-103` | medium | Play: grasp, press R; the newest file has no `task_end`. |

### F. HUD

| ID | Fact | Evidence | Sev | Verify |
|---|---|---|---|---|
| F1 | Top left: "Not for clinical use. Simulated training task."; "FLS peg transfer [mode]" with phase text and seated count n/6; after start, `t=` to 0.1 s and `drops=`; active tool; socket client count; key help; at the end, the saved file path. | `DesktopInput.cs:113-130`, `135-146` | info | Play: look at the top-left text. |
| F2 | HUD `drops=` equals the drop lines in the file (incremented only when a line is written). HUD `t=` and C's `time_s` come from the same clock; C rounds to 0.01 s. | `PegTransferTask.cs:42-46`, `183-186`; c-scorer `edu/scorer/score.py:364`, `372-375` | info | Compare HUD and file after a run. |
| F3 | No target time, no time limit, no landings on screen. Landings are hidden on purpose because they are not in telemetry (`AGENTS.md:56`). | `DesktopInput.cs:120-122`; `PegTransferTask.cs:47-52` | low | Play: look at the HUD. |
| F4 | The task label uses the program name "FLS". Next to "Simulated training task" it reads as a training copy; it must not sit next to "Passed" (H3, `AGENTS.md:60`). | `DesktopInput.cs:114`, `120` | low | Read the lines. |

### G. Step names

| ID | Fact | Evidence | Sev | Verify |
|---|---|---|---|---|
| G1 | Unity writes `step_complete:transfer_out` and `step_complete:transfer_back`. Names come from `contracts/tasks/fls_peg_transfer.json` when present, else built-in defaults. Main has no `contracts/tasks/` yet (C's PR #13 is open), so the defaults are used. Since `f507f4c` main has C's task file with the same two names, so Unity reads it instead. C's file lists the same two names. Match. | `PegTransferTask.cs:35`, `93-129`, `195`, `202`; c-scorer `contracts/tasks/fls_peg_transfer.json:4` | info | `ls out/contracts` shows no `tasks` folder. |
| G2 | Unity accepts exactly 2 steps. Any other count falls back to the defaults with an error, and C's scorer then stops on an unknown step. Loud, not silent. | `PegTransferTask.cs:103-109`; c-scorer `edu/scorer/score.py:310-312` | low | Read the lines. |

### H. C's scorer and web app

| ID | Fact | Evidence | Sev | Verify |
|---|---|---|---|---|
| H1 | `time_s` = t of `task_end` minus t of `task_start`, rounded to 0.01 s. Without `task_end` it uses the last t and marks the attempt incomplete. | c-scorer `edu/scorer/score.py:321-330`, `345-351`, `364`, `372-375` | info | Read the lines. |
| H2 | `drops` = number of `drop` events in the task window, any tool; each counts against `max: 0`. With main's Unity rule, a drop means "came to rest out of reach". | c-scorer `edu/scorer/score.py:352`, `365`; `contracts/tasks/fls_peg_transfer.json:11-13` | info | Read the lines. |
| H3 | Pass = complete (start, end, both steps) and every sourced limit met: `time_s <= 48` (target), `time_s <= 300` (max), `drops <= 0`. One attempt at or under 48 s with no drop is `"pass": true`. S2 sets 48 s with no drops out of view as a proficiency level to reach on 2 consecutive attempts and again on 10 more. S1 says finishing under the maximum time does not guarantee a passing score. The web app at `30937fd` prints "Passed" (main `ffee2b9` has removed the attempt pages for now), and its catalog says the tasks are scored against the published FLS proficiency levels. Check run: main's scripted recording scores pass false only because of its forced drop (42.73 s, 1 drop); the same file without that line scores pass true, entrustment level 3. Main's scorer (from `f507f4c`) still gives pass true but no level under 3 attempts. It is a script, not a person. | c-scorer `edu/scorer/score.py:356-361`, `377-408`; `contracts/tasks/fls_peg_transfer.json:7-9`, `12`; c-web `edu/app/static/app.js:50-52`, `173-175`; c-web `edu/app/catalog.json:6` | high | Run the scorer copy on `unity/tools/samples/s_20261205_052700.jsonl`, then on a copy with the `"event":"drop"` line removed. |
| H4 | The 48 s level is the mean of two experts, five repetitions each, on the physical box (S2). This sim uses a mouse, one tool at a time, a 10 mm grab sphere and seat snapping (C1 to C8). VBLaST reported higher completion times on its virtual trainer than on the box (S3). No source opened here supports applying 48 s to this sim. | c-scorer `contracts/tasks/fls_peg_transfer.json:7`, `9` | high | Read the task file source text. |
| H5 | The simulated entrustment level comes from the pass rate over the learner's history, where history = files in the same folder with the same `user_id`, task and mode. Unity writes `user_id` `u_01` in every session. The web app uses the sessions folder as history and shows `user_id` as "Learner". Everyone who trains on one machine pools into one record. | `TelemetryHub.cs:30`, `141`; c-scorer `edu/scorer/score.py:494-511`, `581-596`; c-web `edu/app/server.py:102-103`; c-web `edu/app/static/app.js:170` | high | `head -1` any session file; `user_id` is `u_01`. |

### I. What the record can prove

| ID | Fact | Evidence | Sev | Verify |
|---|---|---|---|---|
| I1 | Telemetry holds tool poses plus the closed event list. No grasp, release, hand-off, seat or landing. From the file alone C cannot tell whether a transfer was mid-air, which hand placed an object, or whether the board was used. VBLaST logs a state per object, including tool-to-tool transfers and drops on versus off the board (S3). B owns the event vocabulary (`AGENTS.md:18`, `42`). | `unity/Assets/Scripts/Core/TelemetryLines.cs:29-61`; `PegTransferTask.cs:8-12` | high | `grep -c event` on a session: only the listed events appear. |
| I2 | The synthetic "unretrievable drop" sample describes the object as never returned while the session still has both `step_complete` lines. In Unity a dropped object is put back and must be transferred (D3). Labelled synthetic, but the scenario as written cannot come out of the sim. | `unity/tools/samples/README.md:32`; `unity/tools/gen_peg_synthetic.py:9-12` | low | Read the lines. |

## 4. Sources opened in this run

Paraphrased; no source text is quoted.

- **S1.** FLS Manual Skills Written Instructions and Performance Guidelines, revised February 2014. https://www.flsprogram.org/wp-content/uploads/2014/03/Revised-Manual-Skills-Guidelines-February-2014.pdf (PDF downloaded, text extracted, Task One section read). No DOI or PMID. Used for: six rubber ring objects, two peg patterns, start on the non-dominant side, mid-air transfer each way, board not usable as the transfer point, drop rules (in view and retrievable: no penalty, same hand picks it up; out of view: no retrieval, carry on), timing from touching the first object to release of the last, 300 s maximum with stop and zero score, and that finishing in time does not guarantee a pass.
- **S2.** FLS Technical Skills Proficiency-Based Training Curriculum, D. J. Scott and E. M. Ritter for the SAGES FLS committee; PDF metadata dated 30 May 2019. https://www.flsprogram.org/wp-content/uploads/2014/02/Proficiency-Based-Curriculum-updated-May-2019-v24-.pdf (text extracted, all 7 pages). No DOI or PMID. Used for: 48 s with no drops outside the field of view, reached on 2 consecutive and 10 more attempts; levels derived from two experts doing five repetitions; scoresheet timing from first object touched to last object released.
- **S3.** Arikatla VS, Ahn W, Sankaranarayanan G, De S. Towards virtual FLS: development of a peg transfer simulator. Int J Med Robot. 2014;10(3):344-55. PMID 24030904. DOI https://doi.org/10.1002/rcs.1534. Full text read via PubMed Central (PMC3962520). Used for: posts modelled as collision cylinders, pick condition tied to the ring hole, two-tool hold during transfer, per-object state log including tool-to-tool transfer and drops on or off the board, completion times higher on the virtual trainer than on the box.
- **UNVERIFIED:** physical sizes of the FLS pegboard, pegs and rings (A6). Tried: S1, S2, one web search.

## 5. Not checked

- Unity was not started. No Play-mode sequence above was run by this lane.
- C's newer scorer on branch `c/phase2` (PR #48, `82320a8`, cited in `unity/tools/samples/README.md:36`) was not read; its pass and entrustment logic may differ from PR #13.
- C's fake sessions in `c-scorer/sessions/` were not scored.
- D's wireframes (`d-docs`) were not checked for "Passed" or certification wording.
- A's grasper visual (`a-visual`, `assets/instruments/grasper`) and how it would change the grab volume. On main `ffee2b9` the model swaps only renderers. The grab sphere is unchanged (`Grasper.cs:26-28` at `ffee2b9`).
- The FLS exam scoring formula (S1 says one exists per task; it is not published there).
- VR input: none on main; branches in other worktrees not seen.
- Swapping to hook or scissors during a peg attempt (`unity/Assets/Scripts/Runtime/Instruments/InstrumentRack.cs:43-47`) was not analysed.
- Only the default camera was checked (A7).

## Changes for code owners

| # | Where | Owner | Change | Verify |
|---|---|---|---|---|
| 1 | `unity/Assets/Scripts/Runtime/PegTransferTask.cs:166-207`, `Grasper.cs:163-169` | B-main | Track per object which grasper lifted it, whether the other grasper took it in the air, and which one placed it; flag a transfer without a hand-off or in the wrong hand order (B2, B3). | Play: carry one object with Q only; a flag or event must appear. |
| 2 | `AGENTS.md:42`, `contracts/telemetry.schema.json` | B-main with lead | Propose object events (grasp, hand-off, release outcome including landing) so C can audit B2 to B4. Agree with C first: C's scorer stops on unknown events (c-scorer `edu/scorer/score.py:313-316`). | `unity/tools/validate_session.py` and C's scorer accept a session with the new lines. |
| 3 | `unity/Assets/Scripts/Runtime/PegTransferSceneBuilder.cs:79`, `122-138`; `PegObject.cs:119-120`, `176-181` | B-main | Count a seat only after the object comes down over the peg top (or give posts colliders); shrink or drop the any-height snap (C4 to C6). | Play: sweep an object into a peg zone at board level; it must not seat. |
| 4 | `unity/Assets/Scripts/Runtime/Grasper.cs:125-138`, `178-180` | B-main | Make the grab cue and grab radius mode settings, off or reduced in assessed; record them in the session (a header field is a Contract 2 change, posted by lead) (C7). | Press M, hover a tip over an object; jaws keep their colour. |
| 5 | `unity/Assets/Scripts/Runtime/TelemetryHub.cs:30` | B-main | Take `user_id` from a launch switch or sign-in, not the constant `u_01` (H5). Tell C. | Two runs with two IDs; headers differ; web app lists two learners. |
| 6 | `unity/Assets/Scripts/Runtime/PegTransferSceneBuilder.cs:53-61` | B-main | Add a handedness setting that starts the objects on the non-dominant side (A5). | Left-handed launch; objects start on the right pegs. |
| 7 | `unity/Assets/Scripts/Runtime/PegTransferTask.cs:189-207` | B-main | Stop the attempt at the task file's `time_s.max` (300 s) and show time left; agree with C whether that writes `task_end` (E4). | Grasp once, wait 300 s; the attempt stops. |
| 8 | `unity/Assets/Scripts/Runtime/PegTransferSceneBuilder.cs:141-146`; `PegObject.cs:222-233` | B-main | Option to leave a lost object out (no put-back, not required to finish), as S1 does (D3). | Drop one beyond reach; the task ends after the other five return. |
| 9 | `unity/Assets/Scripts/Runtime/PegObject.cs:53-55` | B-main | Add the object half-size to `ReachX` and `ReachZ` so a grippable object is never counted as a drop (D5). | Rest an object at x = 104 mm; it can be gripped and no drop line appears. |
| 10 | c-scorer `edu/scorer/score.py:377-408`; `contracts/tasks/fls_peg_transfer.json:7-9` | C | Treat 48 s as a proficiency target, not a one-attempt pass; report "met the proficiency time on this attempt" and track 2 consecutive plus 10 (H3). | Score main's recorded sample without its drop line; the output must not call one attempt a pass. |
| 11 | c-web `edu/app/static/app.js:50-52`, `173-175`; `edu/app/catalog.json:6`, `12` | C | Replace "Passed" with wording tied to the simulated metric (on `ffee2b9` `app.js` is gone, so apply this to the rebuilt pages); remove "hand to hand in mid-air" until change 1 lands (B2, H3). | Open an attempt page; no "Passed". |
| 12 | c-scorer `contracts/tasks/fls_peg_transfer.json:9` | C | State in the time source that 48 s was measured on the physical box and is not validated for this sim (H4). | Read the file. |
| 13 | c-scorer `edu/scorer/score.py:581-596`; c-web `edu/app/server.py:102-103` | C | Keep sessions without `task_end` out of the pass rate, or list them apart (E5). | Press R mid-task, then score; the entrustment level does not change. |
| 14 | `unity/tools/samples/README.md:32`; `unity/tools/gen_peg_synthetic.py:9-12` | B-main | Reword the unretrievable-drop scenario to match Unity: the object is put back and transferred (I2). | Read the lines. |
| 15 | demo materials in `unity/docs/review/` | lead | When showing the peg task, say that hand-off, hand order and placement precision are not checked and that a drop means "out of reach". | Read the demo script. |
