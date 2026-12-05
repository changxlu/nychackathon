# chole_cvs clinical review: laparoscopic cholecystectomy and the critical view of safety

Reviewed by AI agents in reviewer roles (surgeon, product design). Not a clinician sign-off. Not for clinical use. Code references are to main at commit a3fa0a5 unless stated.

Scope: B's paper design `unity/docs/chole-cvs-design.md` ("design" below, 166 lines, same file in checkouts pr23 and out), judged against published sources and against the code and assets on main. Unity code: checkout pr23 (a3fa0a5). Assets, contracts, AGENTS.md, COMMUNICATION.md, pipeline: checkout out (main at cb63cd3). C's scorer: checkouts c-scorer (PR #13, 1032285) and c-web (PR #26), not on main. Unity was not run. There is no chole scene code on main (`grep -rnE 'critical_view|TrianglePatch|PlatePatch' unity/Assets/Scripts` returns nothing), so the design is checked on paper only.

Geometry commands below use worker scripts in scratch (may be cleared): `S=/private/tmp/claude-501/s/144203843085/scratchpad/lane3/design-audit`, run from `/Users/williamshiu/Projects/nychackathon-lane3/out`.

## Sources

(S) = re-opened by the supervisor on 2026-12-05. (W) = read by a worker only. Abstract-level items are according to PubMed. One verbatim quote is used in this document; all other wording is paraphrase.

| Key | Source | Read as |
|---|---|---|
| SAGES | SAGES Safe Cholecystectomy Program, https://www.sages.org/safe-cholecystectomy-program/ | (S) whole page in a browser. Plain fetch returns 403 |
| SB10 | Strasberg, Brunt. J Am Coll Surg 2010;211:132-138. PMID 20610259, https://doi.org/10.1016/j.jamcollsurg.2010.02.053 | (S) full text passages via the Ovid journal page |
| MSG20 | Brunt et al. Multi-society guideline. Surg Endosc 2020;34:2827-2855. PMID 32399938, https://doi.org/10.1007/s00464-020-07568-7. Copy: https://www.sages.org/publications/guidelines/safe-cholecystectomy-multi-society-practice-guideline/ | (S) questions 1, 2, 3, 13, 16 and keyword search |
| TG18 | Wakabayashi et al. Tokyo Guidelines 2018 safe steps. PMID 29095575, https://doi.org/10.1002/jhbp.517 | (S) abstract. (W) passages for the six safe steps |
| GJ19 | Gupta, Jain. World J Gastrointest Surg 2019;11:62-84. PMID 30842813, https://doi.org/10.4240/wjgs.v11.i2.62 (PMC6397793) | (S) passages on retraction, energy, stopping rules |
| SS14 | Sanford, Strasberg. Doublet photography. PMID 24440064, https://doi.org/10.1016/j.jamcollsurg.2013.11.003 | (S) abstract. (W) Table 2 |
| MA20 | Mascagni et al. Surg Endosc 2020;34:2709-2714. PMID 31583466, https://doi.org/10.1007/s00464-019-07149-3 | (S) abstract |
| WAY03 | Way et al. Ann Surg 2003;237:460-469. PMID 12677139, https://doi.org/10.1097/01.SLA.0000060680.92690.E9 | (S) abstract only |
| WAU08 | Wauben et al. World J Surg 2008;32:613-620. PMID 18224485, https://doi.org/10.1007/s00268-007-9323-9 | (S) abstract. (W) full text |
| DEAL17 | Deal et al. Surg Endosc 2017;31:5094-5100. PMID 28444497, https://doi.org/10.1007/s00464-017-5574-1 | (S) abstract |
| ST19 | Strasberg. J Hepatobiliary Pancreat Sci 2019;26:123-127. PMID 30828991, https://doi.org/10.1002/jhbp.616 | (S) abstract |
| NIJ15 | Nijssen et al. World J Surg 2015;39:1798-1803. PMID 25711485, https://doi.org/10.1007/s00268-015-2993-9 | (S) abstract |

## 1. What to change tonight

| # | Change | Why (evidence) | Owner |
|---|---|---|---|
| 1 | The hook must not write `cut:<id>`. Only scissors divide. | `unity/Assets/Scripts/Runtime/Instruments/Hook.cs:54-60` writes `cut` for every structure the energised hook touches. Under design :106 and :108 that is "cut before the critical view" and "wrong structure cut". Hook work on the gallbladder wall is the plane the sources ask for (GJ19: stay close to the gallbladder wall), so correct technique would be flagged as an error, and two hook touches could end the task (design :75). | B-main |
| 2 | `critical_contact` only for an energised hook or a closing grasper. Report hook energised state. | `InstrumentBase.cs:272-278` fires on any touch by any tool. A correct scissor division of duct and artery adds two critical contacts (`Scissors.cs:11-12`), and C counts every one (`edu/scorer/score.py:367`, c-scorer). Hook `Jaw` is always 0 (`InstrumentBase.cs:64`, `Hook.cs:10`), so design :99 and :113 cannot work. | B-main |
| 3 | Rebuild the scene numbers from the meshes on main. | A replaced the tubes after the design was written. Design :13-14 coordinates are stale. On main 5 of 6 midline patches reach neither tube (bare tubes from the start, so no "clip while covered" error), and proxy 3 cannot become true at rest: tube starts are inside the gallbladder mesh and the duct far point is inside the bile duct mesh. Run `python3 -I $S/patch_gap.py assets/case_001` and `python3 -I $S/los_check.py assets/case_001`. | B-main |
| 4 | Emit `step_complete:critical_view` only on a deliberate confirm by the learner while the three proxies hold. Label proxy 3 "front view only". | Design :67 emits it automatically after 1 s. SAGES strategy 4, SB10 (a pause treated like a second timeout), MSG20 question 13 (expert opinion) and TG18 all put a deliberate stop before clipping. SB10 and SAGES ask for the view from front and back; SS14: single photos satisfactory in 76.8%, doublets in 96.4%. | B-main, C |
| 5 | Treat `common_bile_duct` as a first-class structure: clips and cuts on it are recorded, legend names it, CVS proxies ignore it. | It is on main (`assets/case_001/manifest.json:35-41`, `contracts/ids.json:8`). Design :9, :19, :109 and :124 still assume two tubes. The classic injury is the common duct taken for the cystic duct and cut on purpose (WAY03, class III, 61% of 252 injuries). SAGES: the common ducts do not have to be exposed. | B-main |
| 6 | Write `contracts/tasks/chole_cvs.json` with steps as a set, no targets, and a "stopped without division" outcome. | File exists in no checkout. C's reply says "in this order" (`COMMUNICATION.md:21`). Sources give no fixed duct or artery order (SB10 divides the artery first by habit; WAU08: order differed between hospital protocols). No source for time or clip-count targets (design :143). `score.py:402-403` sets pass false on any missing step, so a correct stop (SAGES strategy 5) reads as a fail. | C |
| 7 | Wording: no claim that a simulated CVS result predicts or lowers bile duct injury. | MSG20 question 1: no direct comparative evidence for CVS itself. Question 16: no recommendation on simulation training, evidence insufficient. SB10: no Level I evidence. `PLAN.md:19` and :61 promise insurers a competence record. | C, D, lead |

## 2. The critical view of safety as published

| Criterion | SAGES (S) | SB10 (S) |
|---|---|---|
| 1 | Hepatocystic triangle cleared of fat and fibrous tissue. Triangle = cystic duct, common hepatic duct, inferior liver edge. Common bile duct and common hepatic duct need not be exposed. | Uses the older name, triangle of Calot. Same clearance. Common bile duct need not be exposed. |
| 2 | Lower one third of the gallbladder separated from the liver to expose the cystic plate (the liver bed). | Lowest part of the gallbladder off the cystic plate. No fixed fraction: about a centimeter can be enough with mild inflammation, more with worse inflammation. |
| 3 | "Two and only two structures should be seen entering the gallbladder." | Two and only two, seen all the way round (360 degrees), from the front and from behind (reverse Calot view). |

Other published points a trainer must respect:
- All three are required. Two windows alone do not meet the view, because the cystic plate is not identified (SB10 Figure 3).
- The view is a way to identify the two structures, not a way to dissect. It is confirmed at a pause with no dissection going on (SB10; ST19 abstract).
- SAGES confirms the view with a doublet view (one anterior, one posterior image) and defines the pre-clip pause as a stop to confirm it.
- If the view cannot be reached: stop. Options named are cholangiography, conversion, help from a colleague (SB10), subtotal cholecystectomy or cholecystostomy tube (SAGES strategy 5). TG18 abstract: choose a bail-out when scarring prevents the view.
- Evidence level: expert opinion. MSG20 question 1 and SB10 both say there is no direct comparative or Level I evidence.
- Rating data: binary per criterion (achieved or not) had higher rater agreement than the 6 point doublet score, kappa 0.75 vs 0.54 for overall CVS (MA20). The SS14 pass mark (5 of 6) rates photos by human raters. Do not reuse it as a telemetry pass line.
- High technical skill ratings did not imply a complete view: 16 top-rated videos, 12.5% satisfactory CVS (DEAL17). Time and path metrics are not evidence of safe identification.

Paraphrase that is safe to show in the product:

> Simulated critical view of safety. Teaching proxies, not a clinical assessment.
> 1. The hepatocystic triangle is cleared of covering tissue. (Simulated tissue patches.)
> 2. The lower part of the gallbladder is freed from its liver bed, the cystic plate. (Simulated: the model does not separate.)
> 3. Two structures, and only two, are seen entering the gallbladder. (Checked from the front view only.)
> The common bile duct does not need to be seen. Confirm the view at a pause before any clip or cut. If the view cannot be reached, stop.
> Sources: SAGES Safe Cholecystectomy Program; Strasberg and Brunt 2010.

Sourced quiz items for C: name the three criteria (SAGES); must the common bile duct be seen: no (SAGES, SB10); are two windows enough: no (SB10); what if the view cannot be reached: stop, image, get help, bail out (SAGES 3, 5, 6); a medium-large clip that does not close the duct is a stop sign (GJ19).

## 3. Claim by claim: B's design doc

Lines are `unity/docs/chole-cvs-design.md:<line>` in checkout pr23.

| Claim or number (line) | Verdict | Source | Fix |
|---|---|---|---|
| Three criteria, credited to SAGES, "from memory" (:5) | correct | SAGES (S): wording matches the page | Delete the "from memory" caveat. Add SB10 as second source |
| Nothing here is a clinical threshold (:3) | needs wording | :49 and :64-71 decide `step_complete`; `score.py:402-403` fails on a missing step | Say: simulation parameters that decide step events |
| Scene has four structures (:9) | wrong (stale) | `assets/case_001/manifest.json:7-41` has five | Add `common_bile_duct` to scene, colliders, legend, events |
| Gallbladder bounds and 62 mm axis (:12) | correct | `python3 -I $S/glb_measure.py assets/case_001`: 61.3 mm | none |
| Tube coordinates, "converge to the same far point", NeckPivot (:13-14) | wrong (stale) | Same command: 8.7 mm apart at the gallbladder, 21.9 mm at far ends, pivot (0.0088, 0.0085, 0.0203) | Derive from meshes at load. No hard-coded points |
| Camera has a clear line to tube midpoints (:17) | needs wording | `los_check.py`: liver is clear, gallbladder crosses the line to the artery at s 0.3 to 0.7 (rest pose) | Re-test against all meshes with retraction applied |
| Pivots and reach box are layout proxies (:16, :18) | unsourced, stated as such | Right shaft line crosses the liver twice (`los_check.py`). Code clamp is the peg box (`DesktopInput.cs:27-28`) | New reach box for the case. Keep "not clinical port sites" |
| Legend: duct and artery are hand-modeled (:19) | needs wording | `manifest.json:40`: bile duct is hand modeled too | Name all three |
| One tool per stage: grasper, hook, clip applier, scissors (:23-28) | needs wording | A common pattern, not a rule. WAU08: instrument descriptions differ between protocols | Label "one common sequence" |
| One grasper, any pull direction, angle 20 degrees for 1 s (:30, :39, :49, :64) | unsourced | GJ19 (S) gives directions, no angle: fundus to the right shoulder, infundibulum down and to the patient's right. Fundus pull alone lines the common duct up with the cystic duct | Label "simplified retraction". Attending must not coach it as correct traction |
| Six midline patches cover both tubes (:45-46) | wrong on main | `patch_gap.py`: centrelines 5.1 to 10.3 mm from the midline, patch radius 6 mm | One patch chain per tube |
| Hook energised while held, 1.5 s dwell, no decay (:48) | needs wording | SB10 and GJ19 (S): low power, small bites, short bursts of 2 to 3 s. Author advice, not a threshold | Never reward or coach continuous activation |
| `MaxClips` 6 (:52) | unsourced | Two on the patient side plus one on the specimen side, on both tubes, uses all six. One stray clip blocks completion | Raise the cap or remove it |
| Only tubes take clips, wrong-structure clip "cannot occur" (:52, :109) | wrong (stale) | `manifest.json:35-41`; WAY03 | Clip applier accepts `common_bile_duct` |
| Clipping while covered is the error to catch (:53) | correct | SAGES strategy 4; MSG20 question 13 | Keep. Depends on the patch fix above |
| `critical_view` emitted automatically after `HoldS` (:67, :126) | needs wording | SAGES 4; SB10; MSG20 question 13 | Explicit confirm (section 1, item 4) |
| At least 2 clips, 4 mm apart (:68-69) | unsourced | No "clip" count in MSG20 (S, text search of the SAGES copy) or GJ19 (S). WAU08: protocols vary | Show count raw. On screen: "simulation rule" |
| One clip each side before the cut, "not a clinical standard" (:70-73) | correct as labelled, unsourced | Same | Carry the label into UI and feedback |
| Steps in any order, pairs unordered (:73) | correct | SB10: artery first is the authors' own practice. WAU08: order differed | C must not enforce list order |
| Task ends on both cut, Enter, or timeout (:75) | needs wording | SAGES 5: stopping is a valid outcome. Enter starts the task today (`DesktopInput.cs:61`) | Separate "stopped without division". Pick an end key |
| `critical_contact` only for energised hook or closing grasper (:85, :92, :110-111) | wrong against code | `InstrumentBase.cs:272-278`; `Grasper.cs:46` (contact always null) | Section 1, item 2 |
| `cut` only by scissors, one structure, tubes once (:56-58, :87) | wrong against code | `Hook.cs:59`; `Scissors.cs:59-62` cuts everything in a 4 mm probe (`Scissors.cs:26`) | Section 1, item 1. One structure per closing |
| `drop` means retraction slipped (:88, :112) | needs wording | B told the team `drop` means an object left reach (`COMMUNICATION.md:34-35`) | Emit nothing. C reads retraction from `grasper_L` pose lines |
| Hook `jaw` 0 while energised (:99, :113) | wrong against code | `InstrumentBase.cs:64` | Implement, or drop the claim |
| UI label "Simulated CVS proxies (SAGES criteria)" (:118) | correct | `AGENTS.md:60` | Keep |
| Proxies 1 and 2 with stated limits (:122-123) | correct as labelled | SAGES; SB10 gives no fixed fraction | Show the limits on screen |
| Proxy 3: one camera; "SAGES also describes anterior and posterior views"; "only two tubular structures exist" (:124) | first two correct, third wrong | SAGES doublet view (S); `manifest.json:35-41` | Label "front view only". Reword the reason |
| Triangle at least 15 mm wide at the far end (:131) | unsourced | A delivered about 21 mm, "typical textbook values", no citation (`pipeline/README.md:82`) | Needs clinician review |
| No published source for time or clip-count targets (:143) | correct for the sources opened | Not an exhaustive search | Raw metrics only |

## 4. Step list review

Order: retract, clear, expose, confirm view, clip, divide agrees with the sources at one point only: nothing is clipped or cut before the view is confirmed (SAGES 4, SB10, TG18 abstract). Inside the pairs there is no published order. Naming: keep the eight IDs, C accepted them (`COMMUNICATION.md:20-21`). UI text for `clear_triangle` should say "hepatocystic triangle". Missing from the list: the pause (fold into `critical_view` as a confirm) and the bail-out (no step: see section 5).

| Step | Meaning in the sources | What a rigid-body sim detects | Honest status |
|---|---|---|---|
| `retract_gallbladder` | Fundus toward the right shoulder, infundibulum down and to the patient's right (GJ19) | Grasper closed on the gallbladder, swing angle at least 20 degrees for 1 s. No direction, no second grasper | Partly real: the angle is a fact. Exposure is a proxy |
| `clear_triangle` | Criterion 1 | Hook dwell on B-placed primitives | Proxy only. No tissue exists in the case |
| `expose_cystic_plate` | Criterion 2 | Hook dwell on 3 primitives on the neck-side third | Proxy only. No plate. Gallbladder does not separate |
| `critical_view` | All three criteria, confirmed at a pause, front and back | Two patch counts plus line of sight from one camera | Proxy of proxies. Tests visibility, not identification |
| `clip_duct`, `clip_artery` | Occlude each structure before division. No published count | `clip_placed:<id>` is a fact of the sim | Detectable. The "2 clips, 4 mm" rule is unsourced |
| `divide_duct`, `divide_artery` | Divide between clips, either structure first | `cut:<id>` with tool scissors is a fact of the sim | Detectable once item 1 is fixed. "Clip each side" is a simulation rule |

Steps 1 to 4 cannot be recomputed by C from pose lines: patches have no ID and `contact` is null on them (design :98). The `step_complete` line is the only record, and its thresholds live in Unity code, not in the task file.

## 5. Safety and error cases on the closed event list

Events are from `AGENTS.md:42`. No new names.

| Case | Basis | Expressed by | State on main |
|---|---|---|---|
| Clip before the view is confirmed | SAGES 4; MSG20 q13; TG18 abstract | `clip_placed:*` earlier than `step_complete:critical_view`, or that step absent | No clip applier (`InstrumentRack.cs:41-45`) |
| Division before the view is confirmed | Same | `cut:cystic_duct` or `cut:cystic_artery` with `"tool":"scissors"` before that step | Hook also writes `cut` (item 1) |
| Clip or cut on the common bile duct | WAY03; GJ19: common duct misidentified in 65% | `clip_placed:common_bile_duct`, `cut:common_bile_duct` | ID exists. Design does not handle it |
| Energised hook on duct, artery or bile duct | SB10, GJ19: thermal spread and arcing | `critical_contact:<id>` with `"tool":"hook"` | Fires on any touch (item 2) |
| Dissecting down to the cystic duct to bile duct junction | GJ19: do not aim to expose the junction | `critical_contact:common_bile_duct` with `"tool":"hook"` | Same |
| Scissor cut on liver or gallbladder | Design :108 | `cut:liver`, `cut:gallbladder` with `"tool":"scissors"` | Works, but a 4 mm probe also reports neighbours (`python3 -I $S/probe_overlap.py assets/case_001`: 2 of 24 artery stations touch the artery alone) |
| Grasper closing on a critical structure | Design :111 | `critical_contact:<id>` with `"tool":"grasper_L"` | Not implemented (`Grasper.cs:46`, :132) |
| Long continuous hook activation | SB10, GJ19: bursts of 2 to 3 s | Hook `jaw` on pose lines, shown raw | Not possible: hook jaw is always 0 |
| Stopped without reaching the view | SAGES 5; SB10; MSG20 q2 | `task_end` with no `clip_placed`, no scissor `cut`, no `critical_view` | Scored as a fail today (`score.py:402-403`) |
| Retraction lost | Design :112 | No event. Derive from `grasper_L` `jaw` and `contact` on pose lines | `drop` would clash with `COMMUNICATION.md:34-35` |
| Dissection below the safe line (segment 4 to Rouviere's sulcus) | TG18 abstract | Not expressible: no such landmark in the case | Caption only |
| Clip under hard traction (tenting) | SB10 mentions tenting injury | Not expressible in a rigid model | Caption only |
| Learner declares the view while proxies are false | NIJ15: notes claimed the view in 80% of 65 videos, reviewers found it in 10.8% | No closed-list event fits. Open question for B and C | Undecided |

## 6. Metrics and thresholds in the design doc

| Metric, threshold or pass line | Line | Status |
|---|---|---|
| Three CVS criteria (definition) | :5, :118-124 | has source (SAGES, SB10). The proxies themselves have none |
| "Lower third" for criterion 2 | :123 | has source (SAGES). SB10 gives no fraction |
| Clip or cut before `critical_view` is an error | :105-106 | has source for the rule (SAGES 4; MSG20 q13, expert opinion). A flag, not a number |
| `time_s` target and `max`, timeout | :75, :143-144 | needs source, show raw only |
| Clip count per tube (at least 2), `MinDivideGap` 4 mm | :68-69 | needs source, show raw only |
| One clip each side of the cut | :70-73 | needs source, show raw only. Doc already says simulation rule |
| `MaxClips` 6, `MinClipSpacing` 2 mm | :52 | needs source. Simulation parameter |
| `RetractMinDeg` 20, `HoldS` 1.0 s | :49, :64, :67 | needs source. Decides two step events |
| `MaxSwingDeg` 60, `SlipDistance` 15 mm, swing and return speeds | :39-41 | needs source. Simulation parameter |
| `PatchDwellS` 1.5 s, patch radius 6 mm, 6 plus 3 patches | :45-48 | needs source. Decides two step events |
| Tip radii 1.5 mm and 3 mm; debounce 0.25 s and 0.5 s | :48, :52, :56, :85, :87 | needs source. Simulation parameter |
| Triangle width 15 mm | :131 | needs source |
| Count of `critical_contact`, `drop`, wrong-structure `cut` | :85-88, :108 | no target in the doc. Show raw only |
| Time from `critical_view` to first clip (pause) | not in doc | Proposed raw metric. MSG20 q13 gives no duration. Show raw only |
| Pass line for the task | none in doc | `score.py:402-406`: fail on a missing step, else null without sourced targets. Keep null for chole |

## 7. What the simulation must not claim

- No certification, no ABS assessment, no clinical clearance (`AGENTS.md:60`, :182-183).
- Not "critical view achieved". Say "simulated CVS proxies met" and name the three proxies.
- Not "identified the cystic duct". Proxy 3 is a visibility check from one front camera.
- Not that a score predicts or lowers bile duct injury, or that simulation training does (MSG20 q1, q16; SB10).
- Not that the clip rule, clip count, retraction angle or hook dwell are clinical standards.
- Duct, artery and bile duct are hand-modeled teaching shapes, not this patient's anatomy (`pipeline/README.md:68`, :82). Covering tissue is a B primitive.
- No attainability figure as a target. MSG20 reports the view reachable in 90 to 95% of attempted cases (S); video reviews find far lower (MA20: 41% of 78; NIJ15: 10.8% of 65 complicated cases).
- Every case screen keeps "Not for clinical use" (`AGENTS.md:11`).

## 8. Anatomy notes for owner A

Measured on `assets/case_001` in checkout out (files identical in a-calot, so PR #24 is on main). Unity world: +X patient left, +Y superior, +Z posterior. Every row: needs clinician review.

| # | Measured | Why it matters |
|---|---|---|
| 1 | Cystic artery far end is free, 3.4 to 3.9 mm from the bile duct surface. No hepatic artery (`pipeline/README.md:82`) | The learner sees an artery that begins in mid air. Needs a parent stub (new ID in `ids.json` first) or a hidden end. needs clinician review |
| 2 | `common_bile_duct` is one straight tube, 62 mm long, 6 mm wide, 62 degrees off the superior axis. From hilum end to lower end it runs 51 mm to the patient's left, 29 mm down, 19 mm anterior. It is set parallel to the portal vein (`pipeline/model_cystic.py:26`, :110-116) | Whether the lower half should be steeper and more posterior was not checked against an anatomy source. needs clinician review |
| 3 | The cystic duct joins at 56% of that tube. The upper 27 mm stands for the common hepatic duct (`pipeline/README.md:78`) | SAGES defines the triangle by the common hepatic duct. A label calling the whole tube "common bile duct" names the border wrong. Label both parts. needs clinician review |
| 4 | Cystic duct: 31 mm, 4 mm wide, meets the bile duct at about 55 degrees, gap 0.7 mm | One fixed shape. SAGES strategy 2 and GJ19 stress variation (short duct, parallel course). Label "one example". needs clinician review |
| 5 | Cystic artery: 20 mm, 2.5 mm wide. Its centreline runs within 2.2 mm of the liver surface | Shorter than the duct, as SB10 describes. So tight that a 3 mm probe on the centreline also touches gallbladder or liver on 16 of 24 stations (`probe_overlap.py`). needs clinician review |
| 6 | Duct and artery start inside the gallbladder mesh (3 and 7 of 24 stations), 8.7 mm apart | B rotates the gallbladder about one point (design :39). Fixed tubes will pull out of it. A and B need one agreed neck point. needs clinician review |
| 7 | No covering fat, no cystic plate, no Rouviere's sulcus, no segment 4 mark (`contracts/ids.json:3-9`) | Criteria 1 and 2 and the TG18 safe line can only be captions or B primitives. A's README says a CVS rehearsal needs more structures and a reviewed scene (`pipeline/README.md:86`). needs clinician review |
| 8 | At rest the fundus lies to the patient's right, below and in front of the neck (supine CT pose) | Not the operative pose. Judge camera and sight lines with retraction applied. needs clinician review |

Commands: `python3 -I $S/glb_measure.py assets/case_001`; angles from `/private/tmp/claude-501/s/144203843085/scratchpad/lane3/chole-supervisor/angles.py`.

## 9. Unverified items and what was not checked

- UNVERIFIED: exact text of the 1995 paper that named the view (PMID 8000648). Not available. Known through SB10 only.
- UNVERIFIED: MSG20 attainability "85 to 95%" reported by one worker from a postprint. The SAGES copy says 90 to 95%.
- UNVERIFIED: TG18 ranking of bail-out options (Iwashita 2017, https://doi.org/10.1002/jhbp.503): table fragments only.
- UNVERIFIED: expected course, length and width of the bile duct, cystic duct and artery. No anatomy source was opened. Section 8 reports measurements and questions only.
- Worker-read only, not re-opened: TG18 six safe steps, SS14 Table 2, WAU08 full text (3 protocols artery first, 5 duct first), Strasberg 2002, Davidoff 1992, rater-agreement studies other than MA20.
- WAY03, MA20, DEAL17, ST19, SS14, TG18: abstract only for the supervisor.
- No search for published time, path or pass targets for a simulated CVS task. Another session owns metric sources.
- Geometry checks are rest pose, raw GLB vertices, single-ray tests. Retraction was not simulated. Unity's importer and PhysX were not exercised.
- Not read: other B branches, C's web app code beyond `catalog.json` and one keyword search, D's wireframes, case_002, case_003, grasper assets.
- `PLAN.md:19` insurer precedent (CRICO) was not checked.
- Checkout out was at cb63cd3, not 2b859cb as briefed. The design doc and instrument files are identical in out and pr23.

## Changes for code owners

| Change | File and line | Owner | Verify |
|---|---|---|---|
| Hook stops writing `cut` | `unity/Assets/Scripts/Runtime/Instruments/Hook.cs:54-60` | B-main | Record a hook session. `grep '"cut:' <session>.jsonl` shows no `"tool":"hook"` |
| `critical_contact` gated to energised hook or closing grasper, with the 0.25 s gap of design :85 | `Instruments/InstrumentBase.cs:249-260`, :272-278 | B-main | Touch the duct with open scissors: no `critical_contact` line |
| Hook reports energised state on `jaw` (design :99) or the design drops it | `InstrumentBase.cs:64`, `Hook.cs:10` | B-main | Hook pose lines show both `jaw` values in one session |
| Scissors cut one structure per closing (nearest) | `Instruments/Scissors.cs:59-62`, :26 | B-main | Close on the artery mid-length: one `cut` line |
| Pose `contact` picks the nearest structure, not critical first | `InstrumentBase.cs:279-282` | B-main | Tip on the gallbladder body near the neck reports `gallbladder` |
| Chole design: five structures, per-tube patches, derived pivot, sight points outside other meshes | `unity/docs/chole-cvs-design.md:9`, :13-14, :45-46, :124 | B-main | `patch_gap.py` and `los_check.py` on the new layout |
| `critical_view` on learner confirm; proxy 3 labelled front view only | design :67, :118, :124 | B-main | No `critical_view` line without the confirm input |
| Clip applier and legend handle `common_bile_duct`; raise `MaxClips` | design :19, :52, :109 | B-parallel | `clip_placed:common_bile_duct` appears when clipped |
| No `drop` for a retraction slip; name a start trigger and an end key | design :75, :83, :88; `Runtime/DesktopInput.cs:61` | B-main | Session has one `task_start`, no `drop` on slip |
| Reach box for the case | `Runtime/DesktopInput.cs:27-28`, `Instruments/InstrumentRack.cs:52-53` | B-main | Tip reaches y = -0.012 at the fundus |
| Validator knows `common_bile_duct` and chole steps | `unity/tools/validate_session.py:27`, :44 | B-main | Validate a chole session without `--manifest` |
| Add `contracts/tasks/chole_cvs.json`: steps as a set, no targets, sources named | `contracts/tasks/` (absent) | C | Score one artery-first and one duct-first session: same result |
| Division counted only from `"tool":"scissors"`; pass stays null; "stopped without division" outcome | `edu/scorer/score.py:357-367`, :402-406 (c-scorer) | C | Score a session with `task_end` and no clip or cut: not a fail |
| Quiz cards on `critical_contact` only after the gating fix | `COMMUNICATION.md:24-25` | C | One card per energised contact, not per touch |
| Catalog and reports: "simulated proxies", no injury or outcome claim | `edu/app/catalog.json:27-30` (c-web), `PLAN.md:19`, :61 | C, D, lead | `grep -rniE 'injur|predict|certif' edu docs` |
| Tube ends, bile duct label, artery parent, source for sizes | `pipeline/model_cystic.py:22-29`, `pipeline/README.md:76-82` | A | Rerun `glb_measure.py`; README names a source or says illustrative |
