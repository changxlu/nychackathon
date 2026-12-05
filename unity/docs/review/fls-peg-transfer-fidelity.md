# FLS peg transfer: surgical fidelity review

Reviewed by AI agents in reviewer roles (surgeon, product design). Not a clinician sign-off. Not for clinical use.

**Scope.** Main moved during this review: a3fa0a5 (PR #23), 96ab222 (PR #65, peg rules), 8a631de (checkout `out`), then **f507f4c**. Every code reference below is to main at **f507f4c** unless marked `8a631de`, `pr23` (a3fa0a5) or `c-comm` (C's PR #35). The `out` worktree was then at 8a631de, so f507f4c files were read with `git show f507f4c:<path>`. Between 8a631de and f507f4c these did not change (`git diff --stat 8a631de f507f4c` prints nothing for them): `Grasper.cs`, `PegObject.cs`, `PegTransferTask.cs`, `PegTransferSceneBuilder.cs`, `TelemetryHub.cs`, `cs-tests/playmode/Autopilot.cs`, `edu/scorer`, `edu/reports`, `edu/data`, `contracts`, `sessions`, `unity/tools/samples`. These shifted and were re-anchored: `DesktopInput.cs` (+4 lines; old `:177` is now `:180`), `Bootstrap.cs` (+1 line at `:35`, which adds the new `ScopeCamera.cs`), `edu/app/static/app.js`, `edu/app/server.py`, `cs-tests/playtest.sh` (+2), `AGENTS.md` (+1 before the Decision log). At 18e7cf9 the Unity runtime, `score.py` and `program.py` had not changed, and `app.js` "Passed" was at `:331`. Main is now ffee2b9, where `app.js` is deleted and `Grasper.cs` lines have moved; see "Changed on main since f507f4c" at the end. Unity paths are under `unity/Assets/Scripts/Runtime/` unless a longer path is given. C's scorer, web app, curricula, reports and `contracts/tasks/` are on main, so C references are to main too.

Lens, played by an AI agent: the agent was given the role of a minimally invasive surgeon who proctors FLS manual skills testing and runs a residency simulation curriculum. No such person reviewed this document. Inputs: a sources worker, a sim-audit worker (companion: `peg-transfer-sim-audit.md`), five follow-up investigators (hand-off rule, dimensions, simulator benchmarks, telemetry evidence, seat tolerance), three citation checkers, and spot checks by the supervising agent and two chief supervising agents (section 9). Rules are paraphrased, not quoted.

**Status on main ffee2b9 (checked 02:45, 5 Dec):**
- Line numbers stay at f507f4c. Lines that moved are listed in "Changed on main since f507f4c" at the end.
- `edu/app/static/app.js` is deleted (d703914). The web pages are a placeholder until C rebuilds them; the API still runs.
- Item 1: the `app.js:51,247,326,603` evidence and the "no Passed on the score page" check cannot be run. The finding still holds in code: `score.py:497-503` passes one attempt, `program.py:210` has a "Passed" column, both curricula count only 2 consecutive. Apply item 1 to the rebuilt pages.
- Section 2, "Training proficiency" row: no page shows "Passed" or "Met" today. The insurer report still counts one attempt as Passed.
- Section 5 "Places to fix" and the Changes row that cite `app.js`: apply to the rebuilt pages.
- Item 7: there are no learner pages now; attempts come from the API. `server.py:119-121` is now `_score` at `:157-159`, behind a cache. Same behaviour.
- Item 3 and the grab-cue Changes row: the cue is now `Grasper.cs:318-320`, and `:323` sends the same yellow to A's tool model. In assessed mode turn off both.
- Item 8, sections 6, 7 and 8, and the ring and telemetry Changes rows: `Grasper.cs` lines after `:24` moved (84cf2c6). Behaviour is the same.
- Every other finding was re-checked against ffee2b9 by reading the code and still holds. Nothing was run in Unity or Python for this check.

Sources. "S" = opened by the supervising agent in this run, "W" = opened by a worker or investigator agent in this run, "E" = opened by the editing agent in this run.

| Label | Source | Opened |
|---|---|---|
| G14 | FLS Manual Skills Written Instructions and Performance Guidelines, revised Feb 2014. https://www.flsprogram.org/wp-content/uploads/2014/03/Revised-Manual-Skills-Guidelines-February-2014.pdf (same text in the Stanford-hosted combined reference, https://med.stanford.edu/content/dam/sm/scalpel/documents/CoreAndSurgSkills/combined-FLS-reference-documents.pdf) | S, text extracted; E (extracted Task One text) |
| G12 | Same document, revised Dec 2012. https://cpd.partners.org/sites/default/files/manual_skills_guidelines[1].pdf | W |
| C19 | FLS Technical Skills Proficiency-Based Training Curriculum, updated May 2019 (Scott, Ritter). https://www.flsprogram.org/wp-content/uploads/2014/02/Proficiency-Based-Curriculum-updated-May-2019-v24-.pdf | S, text extracted; E (summary table in the extracted text) |
| BUL | FLS Bulletin of Information (UHN-hosted copy; content dated 2012 to 2014, file re-saved 2020). https://www.uhn.ca/Education/About-Us/Portfolios/Centres-of-Excellence/Temerty_Chang_Telesimulation_Centre/FLS/Documents/FLS_Info_Bulletin.pdf | W |
| ABS | American Board of Surgery, General Surgery Qualifying Exam page. https://www.absurgery.org/get-certified/general-surgery/qualifying-exam/ | W |
| F04 | Fried GM et al. Ann Surg 2004;240:518-25. PMID 15319723, DOI 10.1097/01.sla.0000136941.46529.56, https://pmc.ncbi.nlm.nih.gov/articles/PMC1356442/ | S (PubMed record), W (full text) |
| FR03 | Fraser SA et al. Surg Endosc 2003;17:964-7. PMID 12658417, DOI 10.1007/s00464-002-8828-4 | S (PubMed record); full text not opened (login) |
| S08 | Scott DJ et al. Surg Endosc 2008;22:1887-93. PMID 18270774, DOI 10.1007/s00464-008-9745-y | S (abstract) |
| R10 | Rosenthal ME et al. Surg Endosc 2010;24:2453-7. PMID 20349087, DOI 10.1007/s00464-010-0985-2 | W (abstract) |
| RS07 | Ritter EM, Scott DJ. Surg Innov 2007;14:107-12. PMID 17558016, DOI 10.1177/1553350607302329 | W (abstract; full text 403) |
| VB | Arikatla VS et al. Towards virtual FLS: VBLaST-PT. Int J Med Robot 2014;10:344-55. PMID 24030904, DOI 10.1002/rcs.1534, https://pmc.ncbi.nlm.nih.gov/articles/PMC3962520/ | S (full text) |
| A13 | Arikatla VS et al. Face and construct validation of a virtual peg transfer simulator. Surg Endosc 2013;27:1721-9. PMID 23263645, DOI 10.1007/s00464-012-2664-y, PMC3625247 | S (PubMed record), W (full text, Table 3) |
| H22 | Hwang M et al. Automating surgical peg transfer. IEEE T-ASE 2022. DOI 10.1109/TASE.2022.3171795, https://arxiv.org/abs/2012.12844 | W (figures; PDF text: task section, Fig. 2 caption); S (caption in worker extract); E (task sentence in the extracted text) |
| P20 | Paradis S et al. Intermittent visual servoing. arXiv 2020. DOI 10.48550/arXiv.2011.06163 | W (Fig. 2 rendered and read); E (Fig. 2 image viewed: labels 4.50, 2.25, 2.25, 1.15 mm) |
| H20 | Hwang M et al. Depth-sensing for automated surgical manipulation. ISMR 2020. DOI 10.48550/arXiv.2002.06302 | W; S (text lines in worker extract) |
| FA13 | Falcone JL et al. The traveling salesman problem in surgery. Surg Endosc 2013. PMID 23233017, DOI 10.1007/s00464-012-2644-2 | W (abstract only) |
| HA02 | Hanna GB, Cresswell AB, Cuschieri A. Shadow depth cues and endoscopic task performance. Arch Surg 2002;137:1166-9. PMID 12361428, DOI 10.1001/archsurg.137.10.1166 | W, E (PubMed record) |
| TA12 | Tanagho YS et al. 2D versus 3D visualization. J Laparoendosc Adv Surg Tech A 2012;22:865-70. PMID 23072406, DOI 10.1089/lap.2012.0220 | W, E (PubMed record) |
| RE23 | Restaino S et al. 3D versus 2D vision, systematic review. Updates Surg 2023;75:455-470. PMID 36811183, DOI 10.1007/s13304-023-01465-z | W, E (PubMed record) |
| DH18 | Dhakal V et al. Observations on typing from 136 million keystrokes. CHI 2018. DOI 10.1145/3173574.3174220, https://www.pokristensson.com/pubs/DhakalEtAlCHI2018.pdf | W (PDF text) |
| U3D | Unity scripting reference, Input.mouseScrollDelta. https://docs.unity.com/en-us/engine/current/script-reference/unityengine/input/mousescrolldelta | W |

## 1. What to change, ranked

| # | When | Change | Owner | Evidence | How to verify (expected result read from the code; not run) |
|---|---|---|---|---|---|
| 1 | Tonight | Stop calling one attempt "Passed" against 48 s. Show "within the 48 s box-trainer reference on this attempt" and a streak toward 2 consecutive plus 10 more nonconsecutive. Same in the insurer report and curriculum page. Reword "scored against the published FLS proficiency levels". | C | `edu/scorer/score.py:497-503` (pass = all checks of one session); `edu/app/static/app.js:51,247,326` ("Passed"; `:322` at 8a631de; file deleted on main at ffee2b9, so this applies to the rebuilt pages); `edu/reports/program.py:210` (insurer "Passed" column); `edu/data/curricula/laparoscopic_fundamentals.json:11-12` ("Met" after 2 consecutive, shown by `app.js:603`); `edu/app/catalog.json:6`. C19: 48 s is a training endpoint met on 2 consecutive then 10 more nonconsecutive repetitions. G14: finishing inside the time limit does not guarantee a pass. No simulator-specific benchmark exists (section 4). | Score one clean session under 48 s: no "Passed" on the score page or in `python -m edu.reports insurer --sessions sessions --format md`. |
| 2 | Tonight | Enforce the mid-air hand-off and hand order. An object counts only if the start-side grasper lifted it, the other grasper took it over in the air, and that grasper seated it on the far side. A release in between is allowed if the same grasper picks it up again (G14 same-hand rule); if the other grasper picks it up, the board was the transfer point and the transfer is void. Consequence of a void transfer: section 6 designs return-to-start, a design choice that costs the learner time. G14 gives no such consequence; it says only that a drop cannot be the transfer point. `product-review.md` 6.3 recommends a flag with no time penalty. The lead picks one. No contract change. Design: section 6. | B-main (lead picks the consequence) | `PegObject.cs:97-127` (any holder seats; `Grab` overwrites `Holder` at :105); `Grasper.cs:12-14` (hand-off optional); `PegTransferTask.cs:189-207` (only "all on one side"); one tip reaches both sides: `DesktopInput.cs:34-35` (x to +/-90 mm) vs pegs at x = +/-20 and +/-40 mm (`PegTransferSceneBuilder.cs:47-49`). | Press Q, click a left object, carry it to a free right peg, lower, click. Today the HUD shows (1/6). After the fix with return-to-start, the object returns and the HUD stays (0/6). |
| 3 | Tonight | Make placement a skill, with one seat rule for practice and assessed. Set `SeatRadius` to 4.0 mm (object radius 6 mm minus peg radius 2 mm): at or under that, the peg lies wholly inside the object's footprint. Final value set after a desktop playtest (section 8). Condition: while an object is held, a 12 mm ring on the board under the object's centre replaces the 6 mm tip disc, in both modes. Go to 2.5 mm only with a 1 mm scroll step, a bore in the object and a passed playtest. Keep the seat test and the 37 mm height allowance at `PegTransferSceneBuilder.cs:133` identical in both modes. In assessed mode turn off only the yellow grab cue. | B-main | `PegTransferSceneBuilder.cs:21-25`: peg 4 mm, object 12 mm, seat radius 9 mm. A 12 mm disc overlaps a 4 mm peg whenever the centres are within 8 mm, so an "overlap" rule would barely tighten 9 mm. Published play is 1.15 to 2.25 mm (section 8). `:129-131`: only x and z decide a seat. `:133`: a release up to 37 mm above the peg base seats at once; a higher release falls straight down and seats at touchdown inside the same radius (`PegObject.cs:119-126,157-159,176-181`), so `:133` changes when a seat is decided, not whether. `:79`: pegs have no collider, so the seat zone is the only way to seat. Depth moves in 4 mm scroll steps (`DesktopInput.cs:138`; `:135` at 8a631de): under about 2 mm some grab offsets cannot be reached (section 8). `PegTransferTask.cs:26-27` already promises identical seating in both modes. A looser practice seat would train a different motor skill and make practice times say nothing about assessed ones (section 2, last row). `Grasper.cs:292-294`: grab cue, informational (at ffee2b9 `:318-320`, and `:323` gives A's tool model the same tint). C's insurer scope says assessed attempts get no hints (`edu/reports/program.py:194-195`); the Unity grab cue still runs in assessed. | Hold an object, release low with its centre 8 mm beside a free peg. Today it seats. After the fix it falls to the board; 3 mm beside, it seats. Same result after pressing M. `grep -n -e Practice -e Assessed unity/Assets/Scripts/Runtime/PegTransferSceneBuilder.cs` prints nothing. |
| 4 | Tonight | Stop the attempt at 300 s: write `task_end`, show "time limit reached". | B-main | No limit in `PegTransferTask.cs:143-207`; the task ends only at `:198-206`. G14: 300 s maximum, the examinee is asked to stop, the task scores zero. C flags `over_max` only afterwards (`edu/scorer/score.py:470-472`). C already fails an attempt with missing steps (`score.py:439-443,497-498`), so a 300 s `task_end` breaks nothing. | Grasp once, wait 300 s. Today no `task_end` line appears in `sessions/<id>.jsonl`. |
| 5 | Tonight | Task file source text names the sim proxies (drop and timing, section 3) and the sim's seat rule (section 8). The insurer report's limits list names the FLS rules the sim does not enforce (hand-off until item 2 lands; drops near impossible, item 9). | C | `contracts/tasks/fls_peg_transfer.json:9,13` cite FLS wording only, and `edu/reports/program.py:183,222` print that text verbatim to insurers. Limits list: `program.py:198-202`. | Run `python -m edu.reports insurer --sessions sessions --format md` and read the "Source:" lines and "Limits of this record". |
| 6 | Tonight | Wording: HUD says "FLS-style peg transfer (simulated)". Catalog and curriculum titles stop using the program's own name. Drop "Box-trainer tasks": the product is not a box trainer. Drop the mid-air claim until item 2 lands. | B-main (HUD), C (catalog, curricula) | `DesktopInput.cs:180` shows "FLS peg transfer" (`:177` at 8a631de). `edu/app/catalog.json:5` and `edu/data/curricula/laparoscopic_fundamentals.json:4` use "Fundamentals of laparoscopic surgery" as a title. `catalog.json:6` "Box-trainer tasks scored against the published FLS proficiency levels": the product is not a box trainer, and the line implies equivalence with FLS. `catalog.json:12` promises hand-to-hand mid-air passing; nothing checks it (`PegTransferTask.cs:189-207`). Section 5. | Start the scene and read the top-left HUD line. Read the four JSON lines. |
| 7 | Tonight | Write a real learner ID into the session header instead of the constant `u_01` (B-main). Keep generated sessions out of learner pages and the insurer report (C). | B-main, C | `TelemetryHub.cs:70` (`UserId = "u_01"`), `:185`. Line 1 of all 9 uncompressed `.jsonl` files in `sessions/` and `unity/tools/samples/` carries `u_01`. Editing agent run on main's files (the chief supervising agent's run gave the same): `python3 -B -m edu.reports insurer --sessions sessions --sessions unity/tools/samples --format md`, the two folders `edu/demo.py:38-40` serves. Output: "Learners: 1", one row `u_01`, 2 assessed attempts, 1 Passed, best 44.6 s. Both attempts are generated: `sessions/fake_peg_assessed.jsonl` ("Fake assessed attempt", `edu/README.md:33`) and `unity/tools/samples/s_peg_assessed_synthetic.jsonl` (generated by script, `unity/tools/samples/README.md:3`). C groups learners by `user_id` (`edu/scorer/score.py:735-748`, folder from `edu/app/server.py:119-121`; `edu/reports/program.py:63-67,104`). "Assessed" is self-selected with M before the first grasp (`DesktopInput.cs:118`). | Rerun the command above: no generated attempt is counted for a learner. Record two sessions with different IDs and compare `user_id` in line 1. |
| 8 | Later | Telemetry that lets an auditor check hand order and mid-air transfer. Section 7 proposes Contract 2 v2 (`grasp`, `handoff`, `seat`, `land`, plus `obj`); `product-review.md` 6.3 withdrew its interim inferred count and now backs this Option A, with a `provenance` header in the same bump. The lead still decides the bump, with C's thumbs-up. | lead (B owns Contract 2; needs C's thumbs-up), B-main, C | Today only time and drops can be checked from a file: hand-offs and landings write nothing (`Grasper.cs:253-261`, `PegTransferTask.cs:172-176`). | Section 7 rollout checks. |
| 9 | Later | Make an out-of-reach loss possible for a human, and take a lost object out of play instead of putting it back. Or C labels drops "not testable in this simulation". | B-main, C | Section 2, drop rows. | Try to lose an object by hand. Run the Autopilot drop; `task_end` must still arrive with 5 objects placed. |
| 10 | Later | Geometry: ring-shaped objects with a bore and post colliders; one circular peg group; handedness option. | B-main | Sections 2 and 8. | Read the constants against the section 8 table. |

## 2. Rule by rule

| Rule or published figure | Source | Sim on main (f507f4c) | Gap | Severity | Change, owner |
|---|---|---|---|---|---|
| Two Maryland dissectors, one pegboard, six rubber ring objects | G14 | Two primitive graspers (`Bootstrap.cs:46-47`). Six solid discs, 12 x 6 mm, box collider, no hole (`PegTransferSceneBuilder.cs:23,93-109`; `PegObject.cs:45`). | Rings are discs. Threading over a post is not simulated. Published objects are triangular blocks with a bore (section 8). | Medium | Item 10. B-main |
| Objects start on the non-dominant side; one side parallel, the other circular | G14 | Always start left. Same 2 x 3 grid both sides (`PegTransferSceneBuilder.cs:47-61`). Prompts hardcode right, then left (`DesktopInput.cs:204-205`). | No left-handed setup. No circular group. | Medium | Item 10. B-main |
| Camera shows the whole board | G14 | Fixed home view, 40 degree vertical FOV, at (0, 0.17, -0.20) m (`Bootstrap.cs:99-101`). Hand estimate at 16:9: the reach box at board height is in view. | None for the home view; the learner can now move the camera (next row). Every sim "drop" stays on screen in the home view (matters for 3.1). | Info | None for the home view. Not run in Unity. |
| Camera adjusted so the view is centred on the pegboard and the entire pegboard is visible | G14 (the examinee may adjust the camera; the whole board must stay visible) | `ScopeCamera` is added at `Bootstrap.cs:35`. Right-drag pans up to 0.6 of the focus distance; right button plus scroll moves in up to 0.6 and out up to 0.8 (`ScopeCamera.cs:27-46`, `:76`, `:93-94`, clamp `:132-139`). No mode check, so assessed is included. Backspace or Home resets (`:28-29`). The camera pose is not written to the session file or socket (`:21-22`). | Hand calculation by the editing agent, not run in Unity: the focus is about 0.27 m away, so a full pan is about 0.165 m. A full vertical pan takes all four board corners out of view; a full side pan or full zoom-in takes two. An auditor cannot tell from the file what was visible, so "outside the field of view" (3.1) has no fixed meaning once the view moves. | Medium | Clamp pan and zoom in the peg task so all four board corners stay in view, same in both modes. Logging the camera pose would need a Contract 2 change (lead). B-main |
| Grasp with the non-dominant hand, pass mid-air to the dominant hand, place on the opposite side | G14 | Either grasper may lift, carry and seat. Hand-off optional (`Grasper.cs:12-14`, `PegObject.cs:97-127`, `PegTransferTask.cs:189-197`). | Core skill not required. No telemetry shows which tool lifted or seated. | High | Items 2 and 8 |
| Every transfer mid-air, without the board or pegs | G14 | A release that lands inside reach is Landed and writes nothing (`PegObject.cs:212-216`, `PegTransferTask.cs:172-176`). The other tool may then pick it up. | Board-assisted transfer leaves no trace. | High | Item 2: a pickup by the other grasper after a touchdown voids the transfer. B-main |
| Colour and order do not matter | G14 | Any free peg on the target side (`PegTransferSceneBuilder.cs:122-146`). | None | Info | None |
| Return trip with hands reversed | G14 | Return required (`PegTransferTask.cs:193-206`). | Hand reversal not enforced. | High | Item 2 covers both legs. B-main |
| Timing starts at the first touch (G14, C19 scoresheet); at the first grasp (G12) | G14, G12, C19 | Starts at the first successful grasp; no start key (`PegTransferTask.cs:143-150,166-169`; `DesktopInput.cs:30,116`). | A touch without a grasp is not detectable (no solid collider, `Grasper.cs:16`). Missed grasps before the first success are untimed. | Low | Item 5. C |
| Timing ends on release of the last object | G14, C19 | Ends when the last object seats (`PegTransferTask.cs:198-206`): at release when low (`PegObject.cs:119-120`), at touchdown after a high release (`:176-181`). | Adds fall time after a high release. | Low | Accept |
| Maximum 300 s; at the limit the task scores zero and the examinee is asked to stop | G14. G12 gives 300 s and the zero score but not the stop. | No limit (`PegTransferTask.cs:143-207`). | Overlong attempts continue. | Medium | Item 4. B-main |
| Drop outside the view: penalty, no retrieval, continue with the rest. A drop inside the view that cannot be retrieved: penalty. | G14 (no-retrieval sentence follows the outside-the-view case). G12: outside the view or outside reach. | `drop` only when an object rests outside the reach box (x +/-100 mm, z +/-70 mm) or falls below y = -0.3 m (`PegObject.cs:53-57,183-233`). It is put back at the board front (`PegTransferSceneBuilder.cs:161-169`) and all six must still be placed (`:141-146`). | A lost object is retrieved, the opposite of the rule. Time includes the extra transfer. | Medium | Item 9. B-main |
| Can a learner cause such a drop? | G14 | Active tip clamped to x +/-90 mm, z +/-60 mm (`DesktopInput.cs:34-35,147-149`). Released objects fall straight down with zero velocity (`PegObject.cs:155-161`) onto a 0.8 m table (`PegTransferSceneBuilder.cs:39-41`), so they land inside reach. The Autopilot makes its one drop by moving the non-active grasper, which DesktopInput does not clamp, to x = 130 mm (`unity/cs-tests/playmode/Autopilot.cs:163-171`). | "0 drops" is close to guaranteed, so it is weak evidence. Not run in Unity. | High | Item 9. B-main, C |
| Drop inside the view: no penalty, pick it up with the hand that dropped it, the drop is not the transfer | G14 | Landed, no telemetry, any tool may pick it up (`PegObject.cs:97-110,212-216`). | Same-hand rule not enforced. | Medium | Item 2 (T7, T8 in section 6). B-main |
| Object pushed out of reach after it landed | Inference from G14 (G14 penalizes an object that can no longer be retrieved; it does not mention one pushed away later) | Put back with no event (`PegObject.cs:36-38`). | Silent recovery. | Low | Write `drop` for it too. B-main |
| Exam: each task once (G14), given only by an approved proctor on the FLS Trainer Box (BUL) | G14, BUL | Assessed mode changes only the header; M toggles it before start (`PegTransferTask.cs:26-27,131-135`; `DesktopInput.cs:118`). | Assessed attempts get the same assists as practice. "Assessed" is self-selected and every session is `u_01`. | High | Items 3 and 7. B-main, C |
| Training proficiency: 48 s, no drops outside the view, 2 consecutive then 10 more nonconsecutive; move on after 80 repetitions | C19; method RS07 | Unity computes no score (correct under rule 2.6). C passes a single attempt (`edu/scorer/score.py:497-503`); the curriculum counts 2 consecutive only (`laparoscopic_fundamentals.json:11-12`). | One attempt shown as "Passed"; "Met" after 2. | High | Item 1. C |
| Quiz and talk during a practice attempt | AGENTS.md Contract 4 | The clock is unscaled real time and runs through overlay pauses (`TelemetryHub.cs:14-16`). The sample has talk and a quiz answer inside the timed window (`unity/tools/samples/s_20261205_052700.jsonl` lines 809, 858, 1069). | Practice `time_s` includes assist time, so it is not comparable with 48 s. | Low | No 48 s verdict for practice. C |

## 3. Decisions already made

Both are on main in the Decision log (`AGENTS.md:253`). C accepted both (`c-comm/COMMUNICATION.md:33-34`: no scorer change needed; the thread was later removed from main as resolved).

### 3.1 Unity writes `drop` only when an object leaves reach and cannot be retrieved

- **Published support: yes.** G14 penalizes a drop outside the view or one that can no longer be retrieved, and gives no penalty for a retrievable drop inside the view. G12 says outside the view or outside reach. C19 counts only drops outside the field of view.
- **On main: implemented.** `PegObject.cs:208-216` (out of reach goes to Recover; in reach is Landed), `:222-233` (Dropped only from Recover), `PegTransferTask.cs:179-187` (only Dropped writes `drop`). pr23 did not (`pr23 PegObject.cs:116-123`).
- **Remaining gaps:** the lost object is put back and must be placed; a human can hardly cause a drop (section 2); a landed object later pushed out of reach comes back silently (`PegObject.cs:36-38`). In the home view the reach box sits inside the camera view, so "cannot be retrieved" is the only kind of loss this sim has. Camera pan can now move part of the board out of view (section 2), and the file does not record it.
- **C's task file must add** (`contracts/tasks/fls_peg_transfer.json:13`): "Simulated proxy: an object that leaves the reachable field. Drops inside the field are not recorded." Until item 9 lands, feedback should not present "0 drops" as a demonstrated skill.

### 3.2 `task_start` (t = 0) is the first grasp, with no Enter key

- **Published support: close, not exact.** G14 and the C19 scoresheet start at the first touch. G12 started at the first grasp. G14 and C19 stop at the release of the last object.
- **On main: implemented.** `PegTransferTask.cs:143-150,166-169`; `DesktopInput.cs:116` (no start key). pr23 still had Enter (`pr23 DesktopInput.cs:61`).
- **Gap:** a touch without a grasp is invisible to the sim (`Grasper.cs:16`). Missed grasps before the first success are untimed, which slightly favours the learner. Size UNVERIFIED (no Play-mode run).
- **C's task file must add** (`contracts/tasks/fls_peg_transfer.json:9`): "Simulated timing: first successful grasp to last object seated (FLS: first touch to last release)."

## 4. Target values C may use

Repo rule 2.6: no source, no target. Show the raw metric without a pass line.

| Metric | Value | Source | Allowed use | Limits |
|---|---|---|---|---|
| `time_s` target | 48 s | C19, Task 1 proficiency level. C19 sets it at the mean of two experts doing five repetitions; RS07 names them as two experienced laparoscopic surgeons. | "Box-trainer reference time" | C19 sets the Task 1 level at the expert mean, while Tasks 2 to 5 use mean + 2 SD (C19 summary table), so 48 s is stricter than the other four task levels. A training endpoint on the physical box, reached on 2 consecutive plus 10 nonconsecutive attempts. C19 presents it as preparation for the FLS test, which has its own criteria; that it is not the exam pass mark is an inference, not a C19 statement. No published simulator-specific level exists: A13 reports VBLaST-PT experts at 166.68 +/- 32.57 s and novices at 227.53 +/- 90.52 s (one trial, different hardware), and VB reports faster completion on the box than on its virtual trainer. One attempt is not a verdict. |
| `time_s` max | 300 s | G14 | Hard stop; attempt fails | G14: zero score at the limit |
| `drops` max | 0 | C19, Task 1 allowable errors | Show with the proxy (3.1) | Near zero by construction today |
| Repetitions | 2 consecutive + 10 nonconsecutive; move on at 80 | C19 | Progress view | `edu/data/curricula/laparoscopic_fundamentals.json:11-12` and `laparoscopic_cholecystectomy.json:11-12` cite only the 2 consecutive |
| `path_m` | none | none found | Raw value, no pass line | Keep `contracts/tasks/fls_peg_transfer.json:15` empty. A13's tool path (64.13 +/- 14.55 cm for experts) is an average per hand from first pick to last transfer; `edu/scorer/score.py:531-538` sums every tool from `task_start` to `task_end`. Different definitions. |
| Do not use | 166.68 s | A13 | Context only | Different device, one trial, haptic input. A local level would need local expert data by the RS07 method; whether that counts as a published source is for C and the humans. |

Met on the way, not targets (another session owns scoring formulas):
- MISTELS task score = cutoff time minus completion time, minus a penalty, then normalized to a target set by a group of excellent chief residents and fellows (F04 full text). G14 says each task combines time and accuracy, penalties apply for specific errors, a zero applies at the limit, and task scores are normalized. It gives no formula, coefficients or peg penalty weight; neither does BUL.
- MISTELS pass/fail: total scores 372.5 (competent, n = 82) vs 189 (noncompetent, n = 83) (FR03 abstract; whether these are medians is UNVERIFIED). R10 calls 270 over 5 tasks the passing cutoff. F04 reports 270 as the cumulative score that maximizes sensitivity and specificity. It is a 5-task total, not a peg mark.
- Proficiency training: 21 novices needed 9.7 +/- 2.4 h and 119 +/- 31 repetitions summed across all five tasks, and all passed the exam at posttest (S08). Novices needed a mean of 57 (26 to 80) peg repetitions (C19).
- Validity: total MISTELS score correlated r = 0.81 with the authors' own intraoperative rating of gallbladder dissection, n = 19 (F04). Total score, not peg transfer alone.

## 5. Wording limits

Facts: FLS is a joint SAGES and ACS program (BUL). The test is given only by an approved proctor on the FLS Trainer Box (BUL). The certificate needs both the cognitive and manual parts (BUL). ABS applicants upload an FLS certificate (ABS). The assessment materials are SAGES property (BUL), and the curriculum title carries a trademark mark (C19). This product cannot produce an FLS result of any kind.

| May say | May not say |
|---|---|
| "FLS-style peg transfer", "modeled on FLS Task 1" | "FLS test", "FLS exam", "FLS score", "FLS pass", "FLS certified" |
| "Simulated", "practice", "simulated entrustment level" | "Passed" for one attempt, "proficient", "meets the ABS requirement", "certification" |
| "Box-trainer reference time 48 s (FLS proficiency curriculum, 2019)" | "Scored against the published FLS proficiency levels" (implies equivalence); "Box-trainer tasks" for this product (it is not a box trainer) |
| A paraphrase of the rules with a citation | A verbatim copy of the official instructions or scoresheet |

Places to fix:
- `DesktopInput.cs:180`: "FLS peg transfer" becomes "FLS-style peg transfer (simulated)". Keep `DesktopInput.cs:174` ("Not for clinical use. Simulated training task."). B-main.
- `edu/app/catalog.json:6`: "Box-trainer tasks scored against the published FLS proficiency levels." The product is not a box trainer, and the line implies equivalence with FLS. C.
- `edu/app/catalog.json:5,12`; `edu/app/static/app.js:51,247,326` (deleted at ffee2b9: the rebuilt pages); `edu/reports/program.py:210`. C.
- `edu/data/curricula/laparoscopic_fundamentals.json:4`: use, for example, "Laparoscopic basic skills (FLS-style)". C.
- Keep C's "Not an official assessment" lines (`edu/scorer/score.py:513-515`, `edu/reports/program.py:33`).

## 6. Hand-off rule for item 2 (design for B-main)

From the hand-off investigator; code claims spot-checked (section 9). Document only.

**Rule (G14 variant).** Per object, kept on `PegObject`. Lifter = the grasper on the side of the last peg the object sat on; placer = the other. Objects start left (`PegTransferSceneBuilder.cs:53-61`), so `grasper_L` is the start-side grasper (FLS: the non-dominant hand). On desktop one mouse drives one tool (`DesktopInput.cs:109-111,155-156`), so this enforces tool order, not two-hand coordination.

| # | Trigger (code point) | Condition | Result |
|---|---|---|---|
| T1-T2 | Grab of a seated object (`PegObject.Grab`, read `Seat` before :100) | Lifter / placer | Lifted / Void (WrongLift) |
| T3-T5 | Grab while the other grasper holds it (read `Holder` before :105; the giver opens by itself, `Grasper.cs:276-282`) | Lifted, giver is lifter, centre y >= 13 mm / Passed, giver is placer / y < 13 mm | Passed / Lifted (pass-back allowed) / Void (LowHandOff) |
| T6 | Release off a peg (`PegObject.cs:122-126`) | Lifted or Passed | Down; remember stage and tool |
| T7-T8 | Grab of a loose object | Same tool that let go / other tool | Back to the earlier stage (G14 same-hand pickup) / Void (BoardTransfer) |
| T9 | Recover (`:222-233`) | Any | Record unchanged; `drop` still written |
| T10 | Seat on a start-side peg | Any | Seat as today; reset |
| T11-T12 | Seat on a target-side peg (`:119-120`, `:179-180`) | Passed, or Down from Passed / anything else | Seat and count / reject (NoHandOff or the Void reason) |
| T13 | `SeatOn` with notify false (build, Restart) | Any | Reset; side from that peg |

- **The hand-off must be detected inside `PegObject.Grab`.** `Grasped` fires after `Holder` is overwritten (`Grasper.cs:258-260`), and the task phase is still Idle on the first grab (`PegTransferTask.cs:166-169`), so the rule must not read the phase.
- **"In the air" is a height test.** A held object is kinematic and the board static, so Unity sends no collision message for that pair (Unity 6000.0 manual, collider types interaction, opened by the investigator). 13 mm is a tuning value with no published source; the Autopilot hands off at about 54 mm (`Autopilot.cs:97`).
- **Consequence of a rejected placement: the lead's choice.** Return-to-start (below) is a design choice with a time cost: the learner redoes the object, and `time_s` includes the redo. G14 gives no such consequence; it says only that a drop cannot be the transfer point. `product-review.md` 6.3 recommends a flag with no time penalty. T1-T13 detection is the same for both.
- **Invalid placement, return-to-start variant:** the object does not seat; it returns upright to its source peg, or the nearest free start-side peg (one always exists: 6 objects, 6 pegs). Uses `SeatOn(peg, false)`, so no `Seated` event and no telemetry line. The HUD shows for 4 s: "Not counted: lift with grasper_L, pass to grasper_R in the air, place with grasper_R. Returned to start." Same text in both modes. A `Rejections` counter on `PegTransferTask`, never shown as a number. `OnSeated` and `step_complete` need no change.
- **Rejected alternatives:** seat-but-not-count looks identical to a counted seat (`PegObject.cs:144-145`); refuse-and-fall lands flat on the seat spot because pegs have no collider (`PegTransferSceneBuilder.cs:79`).
- **Strict "no touchdown" variant** (the earlier wording of item 2) goes beyond G14 and breaks the existing Autopilot: its `n==2` and `n==5` paths re-pick with `grasper_R` after a release (`Autopilot.cs:118-132,161-183`), so `playtest.sh:63-67` would fail. Use the G14 variant.
- **Abstract check run by the investigator:** a Python model of T1-T13 (not Unity) matched 14 of 14 scenarios and had 0 invariant failures in 3000 random runs. Output: `<scratch>/handoff-rule/model-output.txt`.

Play-mode checks after implementation (new `unity/cs-tests/playmode/HandOffRules.cs`, run after the Autopilot; log "FAILED" on a miss). H2 to H10 expectations are for the return-to-start variant:

| # | Steps | Expect |
|---|---|---|
| H1 | Existing Autopilot | `playtest.sh:63-67` pass, including "end: phase=Done onLeft=6 drops=1" |
| H2 | Pick L, place L on a free right peg | Returned to its left source peg; CountOn(false) = 0; NoHandOff |
| H3 | Pick R from the left, hand to L, place L right | Rejected, WrongLift |
| H4 | Pick L, open over the board, pick R, place R right | Rejected, BoardTransfer; Drops unchanged |
| H5 | As H4 but re-pick with L, hand to R, place R | Counted |
| H6 | Hand-off with the object at board height | Rejected, LowHandOff |
| H7 / H8 | Hand L to R, open 80 mm above a free right peg / same without the hand-off | Seats and counts / rejected |
| H10 | Back leg lifted by L | Rejected, WrongLift; returns to its right source peg |
| H16 | One rejected object on the out leg, then redone | `step_complete:transfer_out` only after the sixth counted seat |

Manual desktop checks (keys `DesktopInput.cs:27-30,109-111,155-156`; do not hold the right button, which now pans the camera, `ScopeCamera.cs:76`): M1 Q-only carry to a right peg returns the object, HUD stays (0/6). M2 Q, grasp, raise, Tab, R tip on the object, click (L opens), place right: (1/6). M3 as M2 but open L over the board first: returned. M4 as M2 with the hand-off at board level: returned.

## 7. Telemetry evidence for hand order (contract proposal, later)

From the telemetry investigator. B owns Contract 2 and the event list (AGENTS.md 1, 2.3), so this is the lead's call, with C's thumbs-up.

- **Product-review 6.3 now agrees.** This section rejects pose-derived hand-offs and proposes four events plus `obj` (Option A). Product-review 6.3 withdrew its interim inferred count and adopts Option A, with a `provenance` header in the same bump. Still the lead's call, with C's thumbs-up.
- **Today:** an auditor can check time and drops only. Hand order and mid-air transfer cannot be checked: grasps and hand-offs only raise C# events (`Grasper.cs:253-261`), landings only bump a counter (`PegTransferTask.cs:172-176`), and `drop` has no object (`:179-187`).
- **Option A (this section's recommendation): Contract 2 v2.** Events `grasp`, `handoff`, `seat`, `land`, each with `tool` and `obj` (`obj_0` to `obj_5`, `PegTransferSceneBuilder.cs:57,112`); `seat` adds `side`; `drop` adds `obj` in the peg task; optional header `dominant_hand`. VB logs per-object states in the same way (picked by left or right tool, passed between tools, dropped by a tool). Adds about 1.5% to a session file.
- **Option B (derive from pose and jaw lines): rejected here.** It finds the 12 hand-offs in the Play-mode sample only as a frame-timing side effect, cannot tell which object moved or whether a release seated, and depends on B constants no contract carries. Both recordings in which the signature was found are Autopilot runs, not human attempts: `s_20261205_052700.jsonl` on main (`unity/tools/README.md:69`, `unity/README.md:99`) and `s_20261205_040314.jsonl` in pr23 (`pr23 unity/tools/README.md:47`). Product-review 6.3 reports 0 on every synthetic sample and on C's fakes.
- **Why a version bump:** main's scorer rejects unknown events and any header `schema_version` other than 1 (investigator probe against `edu/scorer/score.py:337-338,384-398`); main's schema rejects extra keys (`contracts/telemetry.schema.json`, `additionalProperties:false`).
- **Readers that must accept 1 and 2:** C's header check (`score.py:337-338`) and its test (`edu/tests/test_scorer.py:185-188`); B playback (`Playback/SessionRecording.cs:384-387`); `unity/tools/validate_session.py`.
- **Rollout (main must always run):** B posts schema, AGENTS.md 2.3 list and Contract 2 text in one PR; C ships v1+v2 acceptance; B turns the lines on behind a launch flag.
- **No pass line from these events without a source.** G14 publishes no penalty values, so violations are flags only (AGENTS.md 2.6).
- Item 2 does not depend on this. Until v2, sessions from before and after item 2 look the same in the file.

## 8. Physical dimensions (partly resolved)

No FLS or vendor drawing could be opened. Peg and object figures come from one research group: two papers use 3D-printed copies stated to be at the same scale as the commercial FLS system (H22), one measured real off-the-shelf blocks (H20). Board size and peg pitch: none found.

| Item | Code (f507f4c) | Published | Source | Verdict |
|---|---|---|---|---|
| Board W x D x T | 110 x 75 x 6 mm (`PegTransferSceneBuilder.cs:17-19`) | none found | | UNVERIFIED |
| Peg height | 25 mm (`:20`) | 23.5 mm, printed copy | H22 | Close; one source |
| Peg diameter | 4 mm (`:21`) | 4.5 mm (P20); about 3.6 mm implied by H22 | H22, P20 | Inside the range |
| Peg pitch, group gap | 20 mm grid, columns at x = +/-20, +/-40 mm (`:22,47-49`) | none found. FA13 gives one-direction total object travel 30.3 / 33.3 / 36.5 cm (min / mean / max); the investigator's script gives 36.0 / 38.6 / 41.2 cm for the code board. FA13 method not read. | FA13 abstract | UNVERIFIED |
| Object shape | Solid cylinder, no hole (`:23,105-109`) | Rubber rings (G14); triangular blocks with a central bore | G14, H20, H22 | Mismatch |
| Object size | 12 mm diameter, 6 mm tall (`:23`; `PegObject.cs:45`) | About 18 mm triangle edge, about 15 mm tall, hollow centre 5 to 10 mm (real blocks); 15 mm tall, 9 mm bore (printed) | H20, H22 | Code smaller and much lower |
| Seated play | 9 mm seat radius (`:25`, `:122-138`) | 1.15 mm to the bore lobes, 2.25 mm to the bore wall (P20 Fig. 2 labels: bore radius 4.50 mm, peg radius 2.25 mm). H22 text gives the same 4.5 mm opening radius. Printed copies, not an official drawing. | P20, H22 | Code 4 to 8 times looser (item 3) |
| Peg pattern | Same grid both sides (`:47-61`) | One parallel, one circular group | G14 | Mismatch |

If objects grow to the published size, a 20 mm pitch lets seated neighbours touch (18 mm equilateral triangle, circumradius about 10.4 mm), so pitch would have to grow too, and the real pitch is unknown.

**Seat tolerance for mouse and keyboard (seat-tolerance investigator; not confirmed).** Code facts and input limits are settled by reading code and by arithmetic. Human aim error has not been measured, and no human session exists on main. Scripts and outputs: `<scratch>/seat-tolerance/` (`swing.py`, `view.py`, `reach.py`, each with a `.out` file).

| Fact | Code | Consequence |
|---|---|---|
| Only x and z decide a seat. Height only decides when (at release, or at touchdown after a high release). | `PegTransferSceneBuilder.cs:129-133`; `PegObject.cs:119-126,176-181` | A tip-height readout cannot help. Do not build one. |
| A grab takes any object within 10 mm of the tip and keeps the offset; the held object swings with the shaft about the fixed port. | `Grasper.cs:28`, `:238-251`, `:299-303`; `PegObject.cs:108`; ports `Bootstrap.cs:46-47` | `swing.py`: tip-to-object offset at the target peg 0.1 to 3.2 mm for a grab from above, up to 6.4 mm after a hand-off, 9.0 to 10.4 mm for a grab from the side. |
| The only depth cue is a 6 mm disc under the tip, not under the object. Shadows are off. | `Grasper.cs:126-128`, `:304-311`; `Bootstrap.cs:140`, `:148` | Lining the disc up with a peg misplaces the object by the offsets above. |
| Mouse moves x and height (0.22 m per screen height, 0.204 mm per pixel at 1080 px). Depth is scroll at 4 mm per unit, or W/S at 60 mm/s. | `DesktopInput.cs:37`, `:132`, `:134`, `:138`, `:143-144` | Depth is the limiting axis. A typing keypress lasts about 80 to 150 ms (DH18), so one W/S tap moves about 4.8 to 9.0 mm. |
| Camera pitch 38.3 degrees. | `Bootstrap.cs:99-101` | `view.py`: at a right peg on 1080 px, 1 mm is 5.7 px in x and 3.7 px in depth. |
| The Autopilot reads the object's true position. | `unity/cs-tests/playmode/Autopilot.cs:73-77` | A passing `playtest.sh` says nothing about human precision. |

- **Input limit (`reach.py`).** With the 4 mm scroll step the worst input error is 2.00 mm: a 1.15 mm tolerance is reachable for 57% of grab offsets, 2.0 mm or more for 100%. With a 1 mm step the worst error is 0.51 mm. Aim margin = tolerance minus worst error: 4.0 mm today leaves 2.0 mm; 2.25 mm today leaves 0.25 mm; 2.5 mm with a 1 mm step leaves 2.0 mm. The scroll value per wheel notch is platform dependent (U3D), so the 4 mm grid on the demo machine is UNVERIFIED.
- **Why 4.0 mm.** It comes from geometry: at 4 mm or less, the peg comes out of the object's top face, which a viewer can see without stereo. It is reachable with today's input with 2.0 mm of aim margin. It is 1.8 to 3.5 times the printed-copy play, so reports must not present the sim as equal to FLS. Seat zones still never overlap (8 mm wide against the 20 mm pitch, `PegTransferSceneBuilder.cs:22`), and the recovery row stays clear (`:156-169`).
- **Depth cue.** Required for any tolerance of 4 mm or less: a 12 mm ring on the board under the held object's centre, in both modes, colour never tied to whether the seat would count. Its geometry is the rule: the object seats when the peg foot lies wholly inside the ring. It is visible once the object's bottom is above 4.6 to 5.6 mm (`view.py`); lower, the peg through the top face is the cue. Real shadows are second choice: the light at Euler(55, 20, 0) (`Bootstrap.cs:149`) casts at a slant, and shadows were turned off for artifacts (`:139-140`). Do not build a numeric offset or a "would seat" peg tint: they give the answer, would be hints, and no event can count them (AGENTS.md 2.3, 2.6). On a 2D screen, shadows from a separate light improved success on an endoscopic task in 20 medical students (HA02). 2D viewing gives more peg-transfer errors than 3D (TA12, RE23), so expect more misses on desktop than in a headset.
- **Playtest that sets the final value (not run).** A playtest-only launch argument for `SeatRadius`, never used for scored sessions. One Player.log line per release (tool, object, nearest free peg, dx and dz of the object centre in mm, height, outcome, raw scroll delta, frame time), not telemetry. At least 5 people new to the sim (team members reported apart), a notched-wheel mouse and a Mac trackpad, a window at least 1080 px tall. 2 minutes of practice, then 2 runs at 4.0 mm; 2.5 mm only in a build with the 1 mm step, order counterbalanced. Accept on run 2 if (a) at least 4 of 5 new users seat at least 90% of placement attempts on the first release, (b) a screen-only observer agrees with the code on at least 90% of releases, and (c) the log shows the real depth step per notch. The 90% levels are a product choice with no published source. If (a) fails at 4.0 mm, fix the cue or the depth input; do not loosen past 4 mm. Report the 95th percentile of the radial offset.
- **Open for the lead:** sessions record neither the seat rule nor the input device (Contract 2 header, `AGENTS.md:110-113`), so files from builds with different rules could be pooled. `product-review.md` 6.4 recommends no Contract 2 change now.

## 9. Verification, unverified items, not checked

Spot checks by the supervising agent, made at 8a631de (all held unless noted):
1. Main moved to 8a631de: re-read the changed files and re-cited `Grasper.cs`, `DesktopInput.cs`, `TelemetryHub.cs`, `Bootstrap.cs`. Unchanged peg files confirmed with `git diff --stat`.
2. C on main: `edu/scorer/score.py:421-529,735-748`; `edu/app/static/app.js:50-53,247,322,591-599` (8a631de lines); `edu/app/catalog.json:1-20`; `edu/app/server.py:117-119` (8a631de lines); both curricula; `edu/reports/program.py:33,63-67,171-229`; `contracts/tasks/fls_peg_transfer.json`. Held: one session still passes on its own; the insurer report prints the task file source text verbatim.
3. Hand-off design code claims: `Grasper.cs:253-282`, `PegObject.cs:97-127`, `PegTransferTask.cs:160-187`, `Autopilot.cs:95-98,116-135,160-185`, `cs-tests/playtest.sh:60-72` (8a631de lines; `:62-74` at f507f4c). Held.
4. Corrected: the Autopilot does not "unclamp" a tool in the normal run. It moves `grasper_R`, which is not the active tool and so not clamped, and switches DesktopInput off only if R is active (`Autopilot.cs:163-171`). The finding (a human cannot reach that point) holds.
5. Table extent: 0.8 m (`PegTransferSceneBuilder.cs:39-41`), so an edge release lands inside the reach box. Held.
6. G14 Task One text re-read in the Stanford copy; H20 block sizes and the H22 "same scale" caption read in the investigator's extracts. Held.
7. A13 PubMed record (identity, experts faster than novices on VBLaST-PT). Held. Table 3 numbers rest on the investigator's full-text read.
8. Earlier checks still valid for unchanged files: drop rule, start rule, seat geometry, VB full text.

Chief supervising agents' checks (held): `score.py:497-503` passes a single session; `app.js:51` and `program.py:210` say "Passed"; `catalog.json:5,6,12`; `PegTransferSceneBuilder.cs:21-25`, `:79`, `:133`; `DesktopInput.cs:177` at 8a631de; `TelemetryHub.cs:70,185`; `laparoscopic_fundamentals.json:12` cites only 2 consecutive passes. G14 Task One re-extracted: mid-air transfer, asked to stop at the time limit, same-hand pickup, a drop cannot be the transfer point. C19 re-extracted: 48 s is the mean of two experts over five repetitions; 2 consecutive + 10 nonconsecutive; at most 80. A13 identity (PMID 23263645) confirmed.

Editing agent checks at f507f4c:
1. Line shifts: `git diff 8a631de f507f4c` on `DesktopInput.cs` and `Bootstrap.cs`, and `git show f507f4c:<path>` for `DesktopInput.cs`, `Bootstrap.cs`, `ScopeCamera.cs` (read in full), `app.js`, `server.py`, `playtest.sh`, `AGENTS.md`, `edu/demo.py`. The product chief agent's `app.js:327` holds at b63c420 only; at f507f4c the line is `:326`.
2. Insurer report run once on main's session files (item 7). Output matched the chief run.
3. Camera hand calculation: `<scratch>/fidelity-editor/camview.py`, output `camview.out` in the same folder. Board collider top at y = 0 (`PegTransferSceneBuilder.cs:43-45`).
4. Seat-tolerance script outputs read (`swing.out`, `view.out`, `reach.out`); P20 Fig. 2 image viewed; P20 and H22 dimension sentences read in the extracted text; HA02, TA12, RE23 PubMed records opened; C19 summary table read in the extracted text (Task 1 "mean", Tasks 2 to 5 "mean + 2 s.d."); G14 Task One read in the extracted text (camera sentence).
5. `grep -n -e Practice -e Assessed PegTransferSceneBuilder.cs` and `grep -n -i mode ScopeCamera.cs` print nothing.

Corrections from the citation checks, applied above: item 2 no longer bans every touchdown (G14 allows same-hand pickup); the 300 s stop rests on G14 alone; "not the exam pass mark" is marked as inference; the MISTELS normalization reference is chief residents and fellows; "median" for FR03 is UNVERIFIED; 270 is called the passing cutoff by R10, not F04; S08 figures cover all five tasks; the pushed-out-of-reach row is an inference from G14. Seated play corrected from "about 1.2 to 2.7 mm" to 1.15 to 2.25 mm (P20 Fig. 2 labels). The insurer command needs `--sessions` (`edu/reports/program.py:238`).

UNVERIFIED:
- Real board size and peg pitch. No FLS or vendor specification found; one 2025 printed-board paper (DOI 10.1016/j.surg.2025.109624) returned 403.
- The official FLS peg formula and penalty weight, any per-task pass mark, and the current official passing total.
- Whether FR03's 372.5 and 189 are medians (abstract does not say; full text behind a login).
- Whether anything newer than G14 exists. flsprogram.org subpages served spam on 2026-12-05; a 2025 SAGES-ABS statement returned 403.
- The camera-view estimate for the home view in section 2 (hand calculation; at 4:3 the near corners of the reach box sit at the screen edge), and the pan and zoom calculation (no Unity run).
- The size of the touch-to-grasp timing gap.
- What a real proctor does after a transfer that is not mid-air. G14 gives no consequence; return-to-start in section 6 is a design choice with a time cost, and product-review 6.3 recommends a flag.
- The 13 mm hand-off height in section 6 has no published source.
- Human aim error on desktop, the scroll value per notch on the demo machine, and whether 4.0 mm passes the playtest.

Not checked: Unity was not started and no key sequence in this document was run. Not run: build checks are run later by the lead, serially. `cs-tests/playmode/CameraPan.cs` not run. VR input (none on main). Instrument swap mid-attempt. Camera pan and zoom only by reading code and a hand calculation. C's attending and quiz logic. D's wireframes beyond `docs/ui-screens/README.md:13`. Paywalled full texts (FR03, RS07, FA13). No official FLS block or peg drawing.

## Changes for code owners

- `PegObject.cs:97-127`, `:133-147`, `:22-38`; `PegTransferSceneBuilder.cs:117-138`; `PegTransferTask.cs:47-52,77-91,152-162`: hand-off rule T1-T13 (section 6), with return-to-start or a flag as the lead picks, `Rejected` event, `Rejections` counter. B-main (lead picks the consequence). Verify: M1 leaves the HUD at (0/6) in the return-to-start variant; H1-H16 log no FAILED.
- New `unity/cs-tests/playmode/HandOffRules.cs`, called from `cs-tests/playtest.sh` after line 67. B-main. Verify: playtest output has no FAILED.
- `PegTransferSceneBuilder.cs:25` (SeatRadius): ObjectDiameter/2 minus PegDiameter/2 (4.0 mm), comment naming the rule and the P20 comparison; final value after the desktop playtest. `:122-138`, including the 37 mm allowance at `:133`: no practice or assessed branch. B-main. Verify: release low with the object centre 8 mm beside a free peg (it falls), then 3 mm beside (it seats), before and after pressing M; `grep -n -e Practice -e Assessed unity/Assets/Scripts/Runtime/PegTransferSceneBuilder.cs` prints nothing.
- `Grasper.cs:126-128`, `:304-311`: while holding, draw a 12 mm ring under the held object's centre instead of the tip disc, both modes, colour never tied to validity. B-main. Verify: grab from the side with the tip 10 mm off and carry; the ring stays under the object.
- `DesktopInput.cs:138`: keep 4 mm per scroll unit while SeatRadius is 4 mm; change to 1 mm only together with 2.5 mm and a 9 mm bore in the object visual (`PegTransferSceneBuilder.cs:108-109`). B-main. Verify: 10 notches move tip z by the expected amount in the probe log.
- New playtest-only launch argument for SeatRadius and a release probe (one Player.log line per release, not telemetry). B-main. Verify: one release prints one line with dx, dz and outcome.
- `Grasper.cs:292-294`: no yellow grab cue in assessed mode; the only mode difference in placement. At ffee2b9 the cue is at `:318-320` and `:323` passes it to A's tool model: turn off both. B-main. Verify: press M before start, hover a tip over an object; the jaw, or A's model if loaded, keeps its tool colour.
- `ScopeCamera.cs:32-34`, `:132-139` (added at `Bootstrap.cs:35`): in the peg task, clamp pan and zoom so all four board corners stay in view, same in both modes. B-main. Verify: Play, hold the right button and drag up as far as it goes, then right button plus scroll in fully; the whole board stays on screen. Backspace resets.
- `PegTransferTask.cs:143-207`: stop at 300 s with `task_end` and a HUD message. B-main. Verify: grasp once, wait 300 s, read the last line of `sessions/<id>.jsonl`.
- `DesktopInput.cs:180`: "FLS-style peg transfer (simulated)"; `:27-30`: help names the hand-off and hand order. B-main. Verify: read the HUD.
- `TelemetryHub.cs:70,185`: learner ID from a launch argument (`RepoPaths.Arg`, as `-mode` does at `PegTransferTask.cs:68`). B-main. Verify: two sessions with different IDs show different `user_id`.
- `edu/reports/program.py:38-67` and `edu/scorer/score.py:735-748` (sessions served by `edu/demo.py:38-40`): keep generated files (`fake_*`, `*_synthetic`) out of learner pages and the insurer report. C. Verify: `python3 -B -m edu.reports insurer --sessions sessions --sessions unity/tools/samples --format md` counts no generated attempt for a learner (today: "Learners: 1", u_01, 2 assessed, 1 Passed).
- `PegObject.cs:222-233`, `PegTransferSceneBuilder.cs:141-146`: take a lost object out of play; finish with the rest. B-main. Verify: Autopilot drop run still ends with `task_end`.
- `PegObject.cs:36-38`: write `drop` when a landed object is pushed out of reach. B-main. Verify: push a lying object off the reach box with a held one; a `drop` line appears.
- `PegObject.cs:155-161`, `DesktopInput.cs:34-35`: make a human-caused loss possible, or C labels drops untestable. B-main, C. Verify: try to lose an object without the Autopilot.
- `PegTransferSceneBuilder.cs:20-25,47-61,105-109`, `DesktopInput.cs:204-205`: ring objects with a bore, one circular group, handedness option; label board size "approximate". B-main. Verify: compare constants with the section 8 table.
- `edu/scorer/score.py:497-503`, `edu/app/static/app.js:51,247,326` (deleted at ffee2b9: apply to the rebuilt pages), `edu/reports/program.py:210`: no "Passed" for one attempt; streak toward the C19 repetitions. C. Verify: score one clean session under 48 s.
- `contracts/tasks/fls_peg_transfer.json:9,13`: add the timing and drop proxy sentences (3.1, 3.2) and the seat rule (4 mm footprint rule; printed-copy play 1.15 to 2.25 mm; not equivalent); state 48 s is a box-trainer level not validated on this simulator; keep `:15` empty. C. Verify: read the "Source:" lines in `python -m edu.reports insurer --sessions sessions --format md`.
- `edu/reports/program.py:198-202`: list the FLS rules the sim does not enforce. C. Verify: read "Limits of this record".
- `edu/app/catalog.json:5,6,12`, `edu/data/curricula/laparoscopic_fundamentals.json:4,11-12`, `laparoscopic_cholecystectomy.json:11-12`: reword titles and claims per section 5, including "Box-trainer tasks" at `catalog.json:6`; add the 10 nonconsecutive repetitions. C. Verify: read the files.
- Section 7 and `product-review.md` 6.3 now back the same proposal (Contract 2 v2, Option A). The lead decides whether the `provenance` header goes in the same bump. lead. Verify: the contract PR follows that choice.
- `contracts/telemetry.schema.json`, AGENTS.md 2.3 and Contract 2, `Core/TelemetryLines.cs`, `Grasper.cs:253-261`, `PegTransferTask.cs:166-207`, `Playback/SessionRecording.cs:384-387`, `edu/scorer/score.py:337-338,384-402`: telemetry per the proposal the lead picks, in the stated rollout order. lead (decision and contract text), B-main, C. Verify: a new session shows the hand-off line with the receiving tool, and C's scorer accepts both old and new samples.
- AGENTS.md Decision log, when item 2 lands: one line (the consequence the lead picked, no new event, `time_s` includes redos if return-to-start). lead. Verify: the line is there after pull.

## Changed on main since f507f4c (read at ffee2b9)

Line references above stay at f507f4c. Read them against ffee2b9 like this:
- `edu/app/static/app.js` is deleted (d703914). The web pages are a placeholder until C rebuilds them; the API still runs. Items 1 and 6 apply to the rebuilt pages. `score.py:497-503` and `program.py:210` still treat one attempt as passed.
- `Grasper.cs` gained a hook for A's tool model (84cf2c6). Behaviour is the same. `:12-16` did not move. `:28` is now `:32`; `:126-128` is `:135-137`; `:238-251` is `:261-274`; `:253-261` is `:276-284` (`:258-260` is `:281-283`); `:276-282` is `:302-308`; `:292-294` is `:318-320`, and the new `:323` gives A's model the same yellow cue; `:299-311` is `:326-338`.
- `edu/app/server.py:119-121` is now `_score` at `:157-159`, behind a cache. Same behaviour.
- Other cited lines read the same at ffee2b9.
