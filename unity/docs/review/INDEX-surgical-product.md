# Index: surgical and product reviews (read this first)

Reviewed by AI agents in reviewer roles (surgeon, product design). Not a clinician sign-off. Not for clinical use. Code references are to main at commit f507f4c unless marked ffee2b9.

Stated base for this index: all five reports below were re-based to main **f507f4c** in the edit pass, so this page cites f507f4c too. Lines marked **ffee2b9** are from origin/main as fetched in checkout `out` (61 commits after f507f4c), read by the index editor (an AI agent) with `git show`. Covers five documents only: [fls](fls-peg-transfer-fidelity.md), [chole](chole-cvs-clinical-review.md), [product](product-review.md), [controls](controls-map.md), [runbook](demo-runbook.md).

**Status on main ffee2b9 (checked 02:45, 5 Dec):**

- Action 7 and Changes row 7: C's catalog now lists chole_cvs as available (`edu/app/catalog.json:29`, commit 1f58e4b). The action still stands and is more urgent. The chole report's "app does not launch it yet" note is stale.
- Section 0 row 4: chole item 1's "no part registers" is stale. `ContextOrganClearance` registers (`ContextOrganClearance.cs:28`) but writes no step, so `CholeCvsTask.cs:190` is still the only step writer.
- Action 12 and Changes row 12: the launch UI (`app.js:109-128`) is deleted, so the verify step cannot run. `/api/launch` still takes `mode` and `user_id` from the request (`server.py:412-413`), so the action now covers the rebuilt page and the API.
- Section 0 row 1 and action 3: every `app.js` line points to a deleted file. C's pages are gone (`edu/README.md:47`). The runbook has since moved P13, P14 and 2:15 to `/api` routes and cut the 1:55 voice step (its own status block).
- Action 9 and Changes row 9: the grab cue moved to `Grasper.cs:318-320`, and `:323` now gives A's tool model the same yellow. Turn off both in assessed (fls item 3).
- X1: the overlay log line cited at `engine.py:165` is now `:178`. Same content; X1 stays resolved.
- X2: the hand-off release at `Grasper.cs:276-282` is now `:302-308`. Same behaviour.
- Every other action, Changes row, and section 0 and 5 item was re-checked on ffee2b9 and still holds. Action 2 holds because its inputs are unchanged; the insurer report was not re-run. Section 3 items not named above and section 4 were not re-checked one by one.

## 0. Main moved after the reports (checked by the index editor)

| Fact on ffee2b9 | Evidence | Effect on the reports |
|---|---|---|
| C's web pages are gone. `edu/app/static/` holds a placeholder page; the API stays, `/api/insurer.md` and `/api/launch` included | `edu/README.md:47`; `edu/app/server.py:13-26`; `git ls-tree origin/main edu/app/static/` lists only `index.html` (PR #124) | Every `app.js` line in fls, product and runbook points to a deleted file. The runbook now uses `/api` routes for P13, P14 and 2:15 and cuts the 1:55 voice step. "No Passed for one attempt" now applies to the rebuilt pages and to `program.py:210`, which is unchanged |
| Chole hides any non-critical organ that blocks the camera: renderers and colliders off, HUD line names them | `Runtime/Chole/ContextOrganClearance.cs:7-20`, `:52`, `:155-157`, `:80` (PR #126). Duodenum is `"critical": false` (`assets/case_001/manifest.json:57-59`) | Opposite of chole item 2 (see-through duodenum, collider kept). See contradiction X13 |
| Cystic duct and common bile duct get distinct colours | `Runtime/Visual/StructureColours.cs:30`, `:32` (PR #131) | Product item 7's shared-colour point is fixed by reading: the V view loads through `CaseLoader`, which takes these colours (`CaseView.cs:135`, `CaseLoader.cs:281`, ffee2b9). Not seen on screen |
| Still only one chole step writer; no `task_launch` handler. `ContextOrganClearance` now registers as a chole part (`ContextOrganClearance.cs:28`) but writes no step | `Chole/CholeCvsTask.cs:190`; `git grep task_launch origin/main -- unity/Assets/Scripts` finds nothing. B asked C for a reply event and schema first (`COMMUNICATION.md:42`) | Chole item 1 and product 6.6 still hold |
| C's catalog now lists chole_cvs as available (it was coming_soon) | `edu/app/catalog.json:29-30` (ffee2b9, commit 1f58e4b); `edu/app/server.py:416-418` (ffee2b9) | Action 7 is more urgent: C now offers chole as ready, and every chole run still scores `pass` false. Unity has no `task_launch` handler, so a launch from C does not start it. The chole report's coming_soon note is stale |
| Unchanged f507f4c to ffee2b9 | `git diff --stat f507f4c origin/main` lists none of: `DesktopInput.cs`, `SessionPlayback.cs`, `OverlayRenderer.cs`, `TelemetryHub.cs`, `PegObject.cs`, `PegTransferTask.cs`, `PegTransferSceneBuilder.cs`, `ScopeCamera.cs`, `edu/scorer/score.py`, `edu/reports/program.py`, `edu/data/`, `contracts/tasks/` | Those citations hold. Lines in `Grasper.cs` moved (grab cue `:292-294` is now `:318-320`); `CaseLoader.cs`, `CholeHud.cs`, `catalog.json`, `engine.py`, `server.py` also changed |

## 1. Top actions for tonight

Merged from the two chief supervising agents' lists, duplicates removed, ranked by what an audience or an insurer would see first. File:line and verify steps are in "Changes for code owners".

| # | Action | Owner | Report |
|---|---|---|---|
| 1 | Remove real-patient rehearsal and outcome claims from the pitch deck (p.1, p.3, p.4) and `business-model.md:7` before the pitch | D | [chole §9](chole-cvs-clinical-review.md), [product 6.7](product-review.md) |
| 2 | Keep generated recordings out of the insurer and program reports; today u_01 shows 2 assessed attempts, 1 Passed, both generated | C | [product 6.5](product-review.md), [fls item 7](fls-peg-transfer-fidelity.md) |
| 3 | Rehearse the runbook once on ffee2b9 before the demo. Its ffee2b9 pass moved the browser steps to `/api` routes, cut the voice step and fixed the chole score line (X9, X14). Nothing in it was run | lead | [runbook §2](demo-runbook.md) |
| 4 | F9 replays a real attempt: skip `*.overlay.jsonl`, try the next file on refusal, real sessions before samples, SAMPLE banner | B-main | [product 6.1](product-review.md) |
| 5 | No "Passed" for one attempt: 48 s is a box-trainer reference, with a streak toward 2 consecutive plus 10 nonconsecutive | C | [fls item 1](fls-peg-transfer-fidelity.md), [product 6.4](product-review.md) |
| 6 | Put the simulator's limits in the source text insurers read: 48 s set on the physical box, hand-off not checked, timing and drop proxies, self-selected "assessed" | C | [fls items 5-6](fls-peg-transfer-fidelity.md), [product row 17](product-review.md) |
| 7 | No chole verdict while Unity writes only step 1: C keeps chole `pass` null and out of entrustment, or B-main keeps X and C unequippable in chole; otherwise F2 stays out of the demo | C, B-main | [chole item 1](chole-cvs-clinical-review.md) |
| 8 | Fix chole coaching: replace "keep dissecting" with stop-and-get-help, drop "two views", fix the FAQ that says Tab switches tools | C | [chole item 4](chole-cvs-clinical-review.md), [controls K23](controls-map.md) |
| 9 | Peg HUD: "FLS-style peg transfer (simulated)", goal with the mid-air hand-off, attending status in words, F9 in help; grab cue off in assessed; seat rule identical in both modes | B-main | [fls items 3, 6](fls-peg-transfer-fidelity.md), [product §2](product-review.md) |
| 10 | R ends a running attempt only on a second press within 3 s | B-main | [product item 4](product-review.md), [controls K5](controls-map.md) |
| 11 | LISTENING pill only when `talk_start` was written; outside a task say "Grasp an object first" | B-main | [product item 2](product-review.md), [controls K6](controls-map.md) |
| 12 | No editable Learner or Mode in the launch UI until Unity handles `task_launch` | C | [product 6.6](product-review.md) |

## 2. The five documents

Chief verdicts were given before the edit pass. "After edits" is the index editor's reading of the current file.

| Document | What it holds | Surgery chief agent | Product chief agent | After edits |
|---|---|---|---|---|
| [fls-peg-transfer-fidelity.md](fls-peg-transfer-fidelity.md) | FLS Task 1 rules against the sim, 10 ranked changes, hand-off rule T1-T13 with Play-mode checks, Contract 2 v2 proposal, 4.0 mm seat tolerance and playtest plan, targets C may use, wording limits | fix_then_ready | fix_then_ready | Must-fix items applied. Re-checked on ffee2b9; follows product 6.3 on hand-off telemetry (X2) |
| [chole-cvs-clinical-review.md](chole-cvs-clinical-review.md) | CVS as published (SAGES, SB10, TG18), B's design doc claim by claim, step list, safety cases on the closed event list, scorer on 5 sessions, camera S1 with see-through duodenum, anatomy notes for A, must-not-claim list | fix_then_ready | fix_then_ready | Must-fix items applied. Item 2 now conflicts with main ffee2b9 (X13). case_001 only |
| [product-review.md](product-review.md) | Learner experience and demo readiness: 8 ranked changes, copy fixes, walkthrough, controls and demo risks, follow-ups 6.1-6.7 (F9 rule, assists, hand-off, box target, provenance, `task_launch`, D's docs), 26 owner changes | fix_then_ready | fix_then_ready | Must-fix items applied. `app.js` rows point to a file deleted on ffee2b9 |
| [controls-map.md](controls-map.md) | Every key and mouse action by mode with file:line, conflicts K1-K24, a one-key-one-meaning scheme, help-line drafts | not_reliable | not_reliable | Verdict was on the a3fa0a5 draft. Re-based to f507f4c with every listed fix; no chief re-review. Input code unchanged on ffee2b9 except `Grasper.cs` |
| [demo-runbook.md](demo-runbook.md) | Pre-flight P1-P19, 3-minute script, 8 presenter rules, fallbacks 3A-3C, drills D1-D23 | not_reliable | not_reliable | Verdict was on the a3fa0a5 draft. Re-based to f507f4c around `python -m edu.demo`, then re-checked on ffee2b9; no chief re-review. X9 and X14 are fixed there |

fls, chole and product headers omit the code-reference clause; each names its base (f507f4c) near the top.

## 3. Contradictions between reports

| # | Topic | Reports | Resolution | Status |
|---|---|---|---|---|
| X1 | F9 refusal text for C's overlay log | runbook D21 vs product 6.1 | "breaks the telemetry contract": the header check (`SessionPlayback.cs:321-332`) runs before the pose check (`:334`); line 1 holds only `schema_version` and `session_id` (`edu/attending/engine.py:165`). Runbook D21 now quotes it | Resolved |
| X2 | Hand-offs inferred from pose and jaw lines | fls §7 vs product 6.3 | Product withdrew the inferred count: both recordings are Autopilot runs and the lag comes from `Grasper.cs:276-282`. fls item 8, section 7 and its Changes row now say so too | Resolved |
| X3 | Contract 2 v2 content | fls §7 Option A, product 6.3 and 6.5, fls §8 | Product adopts Option A (grasp, handoff, seat, land with `obj`). Still open: add the `provenance` header in the same bump (product 6.5); record seat rule and input device (fls §8) or not (product 6.4) | Open: lead, with C's thumbs-up |
| X4 | "Passed" for one attempt | fls item 1 vs product 6.4 | Product removed "keep Passed with a disclosure" | Resolved |
| X5 | Consequence of a transfer that is not mid-air | fls item 2, §6 vs product 6.3 | fls: return to start (time cost) or a flag; G14 names no penalty. Product's own verify (`product-review.md:317`) already expects return to start | Open: lead picks, then one Decision log line |
| X6 | Hand naming | fls §6, §7 vs product 6.3 | Use "start-side" in text; fls section 6 now does. The optional `dominant_hand` header is part of X3 | Resolved except the header (X3) |
| X7 | Clock start at first grasp | product §3 vs fls 3.2 | Product relabelled it an accepted deviation (G14 starts at first touch) | Resolved |
| X8 | H, X, C in chole | product §0 vs chole item 1 | One instruction in chole item 1: H stays; X and C wait for `critical_view`. Clip applier places nothing (`ClipApplier.cs:11-14`) | Resolved |
| X9 | Voice | runbook, controls K18, product | At f507f4c voice lived in C's browser page, untested with Unity. On ffee2b9 the page and voice panel are removed (`edu/README.md:47`). The runbook cut its voice step; the product and controls status blocks mark the voice items as not runnable | Resolved |
| X10 | Right mouse button | controls §1, Option B vs code | It pans the camera (`ScopeCamera.cs:76`). Controls withdrew Option B | Resolved |
| X11 | Camera in assessed peg attempts | fls §2 and Changes vs controls K22, rule 10 | fls: clamp in both modes so all four board corners stay in view. Controls: lock in assessed, reset at assessed start | Open: lead picks |
| X12 | Seat rule by mode | product chief agent's action vs fls item 3 | Same seat rule in both modes (`PegTransferTask.cs:26-27` promises it); only the grab cue goes off in assessed. Action 9 follows fls | Resolved |
| X13 | Duodenum in the chole view | chole item 2 vs main ffee2b9 | Chief agents agreed: see-through, collider kept, HUD label, because hiding removes the duodenum safety case (chole §6, §10 rows 13-14). Main now turns blockers' colliders off (`ContextOrganClearance.cs:155-157`), so `contact:duodenum` cannot be written while hidden. Which organs it hides on case_001 was not run | Open: lead and B-main |
| X14 | Chole score in the runbook | runbook script 2:15 to 2:50 vs chole item 1, §7 | The runbook said "No verdict". `score.py:497-498` sets `pass` false when any step is missing, and a retract-only run misses 7. Found by the index editor. The runbook now says `"pass": false` (its script 2:15 to 2:50 and section 5) | Resolved |
| X15 | Base commits | all five | All cite f507f4c now; main is ffee2b9 (section 0) | Resolved for f507f4c |

## 4. Still UNVERIFIED (gathered from the reports)

FLS and peg (fls §3.2, §8, §9; fls team report):
- Real board size and peg pitch: no FLS or vendor spec; a 2025 printed-board paper (DOI 10.1016/j.surg.2025.109624) returned 403.
- Peg and object sizes rest on one research group, mostly 3D-printed copies.
- The official peg formula, penalty weight, any per-task pass mark and the current passing total.
- Whether FR03's 372.5 and 189 are medians (full text behind a login).
- Whether anything newer than G14 exists (flsprogram.org subpages served spam; a 2025 SAGES-ABS statement returned 403).
- What a proctor does after a transfer that is not mid-air; G14 is silent (also product 6.3).
- The 13 mm hand-off height: no published source.
- Home-view camera estimate and the pan and zoom result: hand calculations, no Unity run.
- Size of the touch-to-grasp timing gap; human aim error on desktop; scroll value per notch on the demo machine; whether 4.0 mm passes the playtest.
- A13 Table 3 times (166.68 s) rest on an investigator's full-text read; the abstract lacks them. FA13 method not read.

Chole (chole §10, §11):
- The 1995 paper that named the view (PMID 8000648): known through SB10 only.
- MSG20 "85 to 95%" in the Springer copy (login); the SAGES copy says 90 to 95%.
- TG18 ranking of bail-out options (Iwashita 2017): not opened.
- A numeric norm for the bile duct's angle, and its retroduodenal course (Bookshelf bot check, Europe PMC 403, Radiopaedia 402, StatPearls captcha).
- REN21, LUC25, DAN16, SCH25 full texts: worker reads only.
- SAGES strategy 6 rests on an earlier browser read plus search snippets; fetch returns 403.
- That the public CT was not insufflated; the umbilicus position (from an older `body.glb`).
- Fade shader variant stripping in player builds; whether a probe inside a non-convex MeshCollider reports contact.
- What "right" means on screen in a laparoscopic view.
- All camera and sight numbers are numpy ray tests on case_001; case_004 not reviewed.

Product (product §6, §7):
- F9 refusing the overlay log: read from code, not run. The fresh-clone F9 pick: measured on 3 macOS worktrees only.
- C's browser voice never tested end to end with Unity or a real microphone (and removed on ffee2b9).
- INFERRED: a mouse emulation is further from the box than purpose-built VR simulators.
- The Autopilot sample scoring `pass:false` with one drop: worker run, not re-run.
- `task_launch` findings: code reading and an offline probe; handler designs not compiled.
- UHN page checked through a fetch summary only. D's deck sources other than S9, its market figures, and FDA applicability: not checked.

Controls and runbook (controls §7, runbook §5):
- Every Verify step and every key in both documents: read from code, never pressed.
- K22 view geometry: script calculation; demo screen aspect unknown.
- Option A pointer lock: that input reads no movement under lock is inference.
- The chole demo segment: whether a mouse pull reaches 20 degrees without a slip, card timing, and whether C's scorer accepts a Unity chole recording.
- Script timings, case load time, late-join header, `-replay` in the editor, Fn+F9 on the demo keyboard, projector legibility.

Index editor:
- Which organs `ContextOrganClearance.cs` hides on case_001. (The V view does use `StructureColours.cs`, through `CaseLoader.cs:281`, by reading.)
- Report lines in files changed after f507f4c (section 0) were not re-anchored, except the grab cue.

## 5. Messages the lead may post

Only where an owner is blocked or about to be broken. None of these is on main's `COMMUNICATION.md` yet (checked on ffee2b9). B's `task_launch` request is already there (`COMMUNICATION.md:42`).

- `[B-William] @C-Yohan: please add step declare_cvs before critical_view in contracts/tasks/chole_cvs.json. CholeCvsTask.cs:225-229 refuses unknown steps, so B cannot write it. Also answer design C3/C4.`
- `[B-William] @C-Yohan: Unity writes only chole step 1, so every chole run scores fail and feeds entrustment. Keep chole pass null until B writes steps 2-8.`
- `[B-William] @C-Yohan: the insurer report counts sessions/fake_peg_assessed.jsonl and s_peg_assessed_synthetic.jsonl as u_01's assessed attempts (1 Passed). Please exclude generated files before anyone shows it.`
- `[B-William] @D-Kate: pitch-deck.pdf p.4 and business-model.md:7 pitch rehearsal on real patients' scans; p.1 and p.3 claim less harm and lower premiums. These break AGENTS.md 2.8, PLAN.md:12, :21.`
- Only after the lead settles X3: `[B-William] @C-Yohan: B plans Contract 2 v2: grasp, handoff, seat, land events with obj, and a provenance header. Can your scorer accept v1 and v2 before B ships?`

## 6. Limits of this review

- AI agents in reviewer roles (surgeon, product design) wrote and checked these documents. No clinician reviewed or approved anything.
- Nobody started Unity, pressed a key, played the app, or wore a headset. No build, test or playtest ran: build checks are run later by the lead, serially.
- Code was read with `git show`. Commands that ran were one-off scripts (scorer, insurer report, numpy ray tests, PDF text extraction), listed in each report.
- Published sources were opened by agents; each report says who opened what. Paywalled full texts were not read.
- The chief agents did not re-review the edited controls map and runbook. This index checked the edits by reading, not by running.
- This index covers five documents. Two older companions in this folder were not reviewed or re-based here: [learner-walkthrough.md](learner-walkthrough.md) (main f9bb44c; product's full walkthrough table) and [peg-transfer-sim-audit.md](peg-transfer-sim-audit.md) (main 96ab222; fls's sim-audit input). Read their lines at those commits. Each now has its own ffee2b9 status block.

## Changes for code owners

Lines are on f507f4c unless marked ffee2b9.

| # | Change | File:line | Owner | Verify |
|---|---|---|---|---|
| 1 | Training-only, de-identified wording; outcomes stated as hypotheses; no CME or MOC credit offered | `docs/business/pitch-deck.pdf` p.1, p.3, p.4; `docs/business/business-model.md:7`, `:75` | D | Extract the deck text; `grep -i -e "own patients" -e "patient.s CT" -e "prevents harm" -e "partner insurers"` finds nothing; `business-model.md:75` offers no CME or MOC credit |
| 2 | Generated files never counted for a learner | `edu/reports/program.py:38-80`; `edu/scorer/score.py:735-748` | C | `python3 -B -m edu.reports insurer --sessions sessions --sessions unity/tools/samples --format md`: no generated attempt under u_01 |
| 3 | Done in the runbook's ffee2b9 pass: browser steps use `/api` routes, the voice step is cut, the chole score line says `pass` false. Left: one rehearsal | [demo-runbook.md](demo-runbook.md) P13, P14, script 1:55 to 2:50 | lead | Read the runbook against `edu/README.md:47` (ffee2b9) and `edu/scorer/score.py:497-498` |
| 4 | F9 rule R1 to R7 and SAMPLE banner | `Runtime/Playback/SessionPlayback.cs:636-670`, `:321-334`; `PlaybackHud.cs:41-47` | B-main | Run `python -m edu.demo`, finish an attempt, press Fn+F9: the attempt replays. Fresh clone, Fn+F9: banner says SAMPLE |
| 5 | No "Passed" for one attempt; 2 + 10 streak | `edu/scorer/score.py:497-503`; `edu/reports/program.py:210`; `edu/data/curricula/laparoscopic_fundamentals.json:11-12`; `edu/app/catalog.json:5-6` | C | Score `sessions/fake_peg_assessed.jsonl` (one clean run under 48 s): neither its score nor `GET /api/insurer.md` says "Passed" |
| 6 | Simulator limits in source and scope text | `contracts/tasks/fls_peg_transfer.json:9`, `:13`; `edu/reports/program.py:194-202`; `edu/app/catalog.json:12` | C | `GET /api/insurer.md`: "Source:" lines name the box and the proxies; scope says assessed is self-selected |
| 7 | Chole `pass` null and no entrustment, or X and C off in chole | `edu/scorer/score.py:494-510`; `Instruments/InstrumentRack.cs:338-343`; `Instruments/ClipApplier.cs:39-40` | C, B-main | chole Changes row 2 command: `pass` not false. Or Play F2, press X and C: tool does not change |
| 8 | Coaching and FAQ text | `edu/data/rubrics/chole_cvs.json:23-24`; `edu/data/quiz/chole_cvs.json:69`, `:73` | C | `grep -n -e 'two views' -e 'keep dissecting' -e 'Tab to switch tools'` on both files finds nothing |
| 9 | Peg HUD copy; grab cue off in assessed | `Runtime/DesktopInput.cs:27-31`, `:180`, `:185`, `:203`; `Runtime/Grasper.cs:292-294` (`:318-320` on ffee2b9) | B-main | Play, read the top-left. Press M, hover a tip over an object: the jaw keeps its tool colour |
| 10 | R confirm while a task runs | `Runtime/DesktopInput.cs:117`; pattern `SessionPlayback.cs:164-176` | B-main | Grasp, press R once, finish: the session ends with `task_end` |
| 11 | Pill only when `talk_start` is written | `Overlay/OverlayRenderer.cs:677-689`, `:765`; `Runtime/TelemetryHub.cs:248-251` | B-main | Hold T before the first grasp: no LISTENING pill |
| 12 | No editable Learner or Mode until `task_launch` works | `edu/app/static/app.js:109-128` (deleted on ffee2b9: applies to the rebuilt page); `edu/app/server.py:25` (ffee2b9) | C | Open the launch UI: no learner field or mode picker, or both say "not sent to the simulator yet" |
| 13 | Decide X13: see-through duodenum with collider, or hidden organs | `Runtime/Chole/ContextOrganClearance.cs:155-157` (ffee2b9) | lead, B-main | Play F2 on case_001, hook on the duodenum: `grep -c '"contact":"duodenum"' sessions/<id>.jsonl` above 0 if the collider is kept |
| 14 | Pick X5 (return to start or flag) and X11 (clamp or lock); log X5 | `PegObject.cs:97-127`; `ScopeCamera.cs:76`, `:132-139`; `AGENTS.md` Decision log | lead | One Decision log line after pull; one camera rule in the code |
