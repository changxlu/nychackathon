# chole_cvs clinical review: laparoscopic cholecystectomy and the critical view of safety

Reviewed by AI agents in reviewer roles (surgeon, product design). Not a clinician sign-off. Not for clinical use.

Base: main at **f507f4c** (PR #112). "Main" below means f507f4c. Main has since moved to ffee2b9; see the status block below and "Changed on main since f507f4c" after section 1. Re-based from b63c420 (PR #106), where PR #69 had brought B's chole task code and the instrument rewrite to main. Every chole and instrument file cited here has the same blob on b63c420 and f507f4c except `Chole/CholeHud.cs`, which gained one line at :64 (camera help): its :65-73 is now :66-74 and :97-106 is now :98-107; :16, :25 and :27 are unchanged. Other cited files that changed: `pipeline/README.md` (lines moved; this version cites f507f4c lines), `COMMUNICATION.md` (:29 unchanged, new :35), `assets/case_001/pancreas.glb` (loose slivers dropped, f2e4981). When this review ran, the checkout `out` was on another session's branch (b/progress-0100, 8a631de, an ancestor of f507f4c), so main was read with `git -C out show f507f4c:<path>`. Scripts ran on files in `out`; those are blob-identical to f507f4c except `pancreas.glb` (the b63c420 version), `body.glb` (older than main's b72cbcf) and `case_001/manifest.json` (differs only in the body's `back_z_m`). Neither newer GLB was analysed. Design doc: `unity/docs/chole-cvs-design.md` ("design"), blob 6b36773, identical in pr23 a3fa0a5 and on main. Older pr23 line numbers appear only where a defect is now fixed. Unity was not run. All code checks are by reading, plus one-off python3 runs.

Scratch folders (on the review machine only, not in the repo, may be cleared; `<scratch>` is the review lane's local scratch folder): `S=design-audit`, `C2=chole-supervisor2`, `C3=chole-supervisor3`, `CAM=camera-los`, `VOC=cvs-event-vocab`, `ANA=anatomy-source`, `BR=branch-fix-check`, `X=chole-camera-duodenum`, `E=chole-editor`. Scratch paths are evidence only. Key outputs are copied into this document, and every Verify under "Changes for code owners" is an in-repo command or a Play-mode step.

**Status on main ffee2b9 (checked 02:45, 5 Dec):**
- Item 1, "No part registers": no longer true. PR #126 registers a chole part (`ContextOrganClearance.cs:28`), but it writes no step. Steps 2 to 8 are still not written, so item 1 stands.
- Item 1, "catalog lists chole as `coming_soon`": no longer true. Chole is `available` on case_001 and case_004, and C's server can send `task_launch`. Unity does not accept it yet. Item 1 is now more urgent.
- Item 2, "every other organ keeps an opaque mesh and a MeshCollider" and "Do not hide it": main now hides each blocking non-critical organ, not drawn and no collider (`ContextOrganClearance.cs:152-158`). The colon should no longer block today's camera (not run). The S1 camera move still stands.
- Duodenum rows, not runnable as written if main hides the duodenum: item 2's see-through spec, section 6 "Energy near the duodenum", section 10 rows 13-14, and the Changes rows "See-through duodenum" (its `contact:duodenum` Verify fails) and "`contact:duodenum` ... raw count". They now ask B to change `ContextOrganClearance`, not to add new code.
- Section 9, "a see-through duodenum is labelled on screen": main meets the rule another way. The HUD names hidden organs in both modes (`CholeHud.cs:66-70` on ffee2b9).
- Changes row "Left start position sits inside the colon": a colon around the left start is now hidden with its collider off. The start point itself is unchanged.
- Changes row "Sight test against every structure ...": partly changed. A second test against all context organs exists, but it hides organs instead of moving the camera. `PlaceCamera` is still liver-only.
- Changes row "Do not demo chole on case_004": partly met. The app marks case_004 untested, for another reason (one closure can log `critical_contact` for both duct and artery). The camera and sight check is still not done.
- Header: `out` is now on b/review-docs-v3 at ffee2b9.
- Line numbers still cite f507f4c. Moved on ffee2b9: `CholeHud.cs` after :65 (+6), `Grasper.cs`, `COMMUNICATION.md:35` (now :33), `pipeline/README.md:155` (now :156).
- Every other finding was re-checked on ffee2b9 and still holds; the code and data it cites are unchanged. Not re-read: the pitch deck pages (file unchanged since f507f4c).

How the evidence was judged:
- Supervising agent read on b63c420 (same blobs on f507f4c except CholeHud.cs): CholeCvsTask.cs, CholeConfig.cs, CholeScene.cs, CholeHud.cs, GallbladderRetraction.cs (key lines), Hook.cs, Grasper.cs, InstrumentBase.cs, Scissors.cs, ClipApplier.cs, CriticalContactLatch.cs, CaseLoader.cs:249, edu/scorer/score.py:425-529 and :636-658, the chole task file, rubric and quiz file, edu/app/catalog.json, AGENTS.md, COMMUNICATION.md.
- Supervising agent ran once: `python3 -I $C3/score_main.py` (main's scorer on five sessions; output `$C3/score-main/out.txt`, copied in section 7).
- Follow-ups accepted: event vocabulary (`$VOC`), camera and line of sight (`$CAM`), branch fix check (`$BR`), camera and duodenum (`$X`). Anatomy follow-up (`$ANA`) came back not fully confirmed: the supervising agent re-opened ZHU24 full text and the REN21, DAN16, SCH25, LUC25 and TAY87 abstracts; the rest stays (W).
- Citation checks (three checker agents, 15 sources): all supported except MAJ20 (partly: positioning and camera-port wording corrected below), MSG20 Q2 as support for "stop" (partly), TG18 "steps 2 to 6" for clip and divide (partly), and GJ19 "two graspers" (partly). All corrected below.
- Editing pass on f507f4c (this version): blob comparison of every cited file, the CholeHud.cs diff, the cited lines of CholeScene.cs, CholeConfig.cs, ContactProbe.cs, InstrumentBase.cs, InstrumentRack.cs, CaseLoader.cs, SuctionIrrigator.cs, OverlayHighlighter.cs, GraphicsSettings.asset, pipeline/README.md, PLAN.md, AGENTS.md, business-model.md, and the pitch deck text (pypdf). Re-opened MAJ20, JOMI and HUN91. Ran once, output in `$E`: `python3 unity/tools/gen_chole_session.py` (seed 1, clean) and `python3 -m edu.scorer` on a copy with steps 2 to 8 removed.

## Sources

(S) opened by the supervising agent this run. (C) opened by a citation-checker or follow-up agent this run. (E) re-opened by the editing agent in this pass. (W) read by a worker agent only. At most one short verbatim quote; the rest is paraphrase.

| Key | Source | Read as |
|---|---|---|
| SAGES | SAGES Safe Cholecystectomy Program, https://www.sages.org/safe-cholecystectomy-program/ | (S)(C) full page in a browser; plain fetch returns 403 (again in this pass). (E) search snippets agree on strategies 5 (halt, finish by a safe method) and 6 (help from another surgeon) |
| SB10 | Strasberg SM, Brunt LM. J Am Coll Surg 2010;211:132-138. PMID 20610259, doi:10.1016/j.jamcollsurg.2010.02.053 | (S)(C) full text (Ovid; one checker used a third-party PDF copy with the same DOI) |
| MSG20 | Brunt LM et al. Surg Endosc 2020;34:2827-2855. PMID 32399938, doi:10.1007/s00464-020-07568-7. Copy: https://www.sages.org/publications/guidelines/safe-cholecystectomy-multi-society-practice-guideline/ | (S)(C) SAGES-hosted full text. (W) Springer copy |
| TG18 | Wakabayashi G et al. J Hepatobiliary Pancreat Sci 2018;25:73-86. PMID 29095575, doi:10.1002/jhbp.517 | (S)(C) full text. The six steps are its Q4 (Level D), written for acute cholecystitis |
| GJ19 | Gupta V, Jain G. World J Gastrointest Surg 2019;11:62-84. PMID 30842813, doi:10.4240/wjgs.v11.i2.62 (PMC6397793) | (S)(C) full text |
| MAJ20 | Majumder A, Altieri MS, Brunt LM. Ann Laparosc Endosc Surg 2020;5:15. doi:10.21037/ales.2020.02.06, https://ales.amegroups.org/article/view/5766/html | (S)(C) full text. (E) re-opened: Hasson cannula at the umbilicus (T1); the text names a camera port only for obese patients |
| SS14 | Sanford DE, Strasberg SM. J Am Coll Surg 2014;218:170-178. PMID 24440064, doi:10.1016/j.jamcollsurg.2013.11.003 | (S) abstract. (C) full text |
| MA20 | Mascagni P et al. Surg Endosc 2020;34:2709-2714. PMID 31583466, doi:10.1007/s00464-019-07149-3 | (S)(C) abstract |
| WAY03 | Way LW et al. Ann Surg 2003;237:460-469. PMID 12677139, doi:10.1097/01.SLA.0000060680.92690.E9 | (S)(C) abstract |
| WAU08 | Wauben LS et al. World J Surg 2008;32:613-620. PMID 18224485, doi:10.1007/s00268-007-9323-9 | (C) full text PMC2267858 |
| END25 | Mascagni P et al. Sci Data 2025;12:331. PMID 40000637, doi:10.1038/s41597-025-04642-4 | (C) full text PMC11861586 |
| GUP23 | Gupta V. Ann Hepatobiliary Pancreat Surg 2023;27(2):201-210. PMID 36793183, doi:10.14701/ahbps.22-064 | (C) full text PMC10201064 |
| NIJ15 | Nijssen MAJ et al. World J Surg 2015;39:1798-1803. PMID 25711485, doi:10.1007/s00268-015-2993-9 | (C) abstract |
| DEAL17 | Deal SB et al. Surg Endosc 2017;31:5094-5100. PMID 28444497, doi:10.1007/s00464-017-5574-1 | (C) abstract |
| ZHU24 | Zhu JH et al. World J Gastrointest Surg 2024;16:307-317. PMID 38463380, doi:10.4240/wjgs.v16.i2.307 | (S) full text PMC10921219 |
| REN21 | Renzulli M et al. J Gastrointest Surg 2021;25:2268-2279. PMID 33269458, doi:10.1007/s11605-020-04852-8 | (S) abstract. (W) full text PMC8484130 |
| DAN16 | Dandekar U, Dandekar K. Anat Res Int 2016:7201858. PMID 27822387, doi:10.1155/2016/7201858 | (S) abstract. (W) full text PMC5086348 |
| SCH25 | Schiewe JA et al. Arq Bras Cir Dig 2025;38:e1880. PMID 40366990, doi:10.1590/0102-67202025000011e1880 | (S) abstract. (W) full text PMC12077571 |
| LUC25 | Lucius C et al. Diagnostics 2025;15(7):919. PMID 40218269, doi:10.3390/diagnostics15070919 | (S) abstract. (W) full text PMC11988351 |
| TAY87 | Taylor TV, Armstrong CP. BMJ 1987;294:1320-1322. PMID 3109635, doi:10.1136/bmj.294.6583.1320 | (S) abstract |
| JOMI | Sell N, Gee DW. Laparoscopic Cholecystectomy. J Med Insight 2022. doi:10.24296/jomi/251, https://jomi.com/article/251/laparoscopic-cholecystectomy/transcript | (C) transcript. (E) re-opened: camera port around the umbilicus; reverse Trendelenburg and roll to the left so other organs fall away from the gallbladder |
| HUN91 | Hunter JG. Am J Surg 1991;162:71-76. PMID 1829588, doi:10.1016/0002-9610(91)90207-t | (C)(E) abstract via PubMed: routine 30 degree forward-oblique telescope, one author's first 180 cases |

## 1. What to change tonight (ranked)

| # | Change | Why (evidence on main f507f4c) | Owner |
|---|---|---|---|
| 1 | Until B writes steps 2 to 8, no chole session should be judged. Either B-main keeps scissors (X) and clip applier (C) unequippable in chole and drops X from the key line, or C keeps chole `pass` null and out of entrustment. One instruction for B-main: today H, X and C all act in chole (product-review.md section 0, row "Tool keys useless on main"); in chole H stays and X and C wait for `critical_view`. product-review.md item 8 covers the peg board. | The only step writer is `CholeCvsTask.cs:190` (`retract_gallbladder`). No part registers (`git -C out grep -n 'RegisterPart(' f507f4c -- unity` finds only the definition at `CholeCvsTask.cs:55` and a doc example at `ICholePart.cs:9`). B says so at `COMMUNICATION.md:29`. H and X are rack entries (`InstrumentRack.cs:54-55`), C registers itself (`ClipApplier.cs:39-40`), and the rack equips any entry while a hand is active (`InstrumentRack.cs:338-343`). The chole key line lists G, H and X, not C (`CholeHud.cs:27`). Scissors still write `cut` (`Scissors.cs:86`, `:92`). Main's scorer on a clean session with every step but the first removed: pass false, 7 `missing_step`, `rule_broken:cvs_before_clip_or_cut` (section 7; reproduced in this pass with the in-repo generator, Changes row 2). After three such attempts the simulated entrustment level is 1 (`score.py:649-653`). C's catalog lists chole as `coming_soon` (`edu/app/catalog.json:29`), so the app does not launch it yet; the scorer still scores it by hand. Nothing writes `clip_placed` on main: ClipApplier leaves that to a `TubeClips` handler (`ClipApplier.cs:11-14`) that is not on main. | B-main, C |
| 2 | Move the chole camera to subumbilical pose S1 and test sight against every organ. Draw the duodenum see-through: keep its collider and contact reporting, leave it out of the sight test only, and show "Duodenum shown see-through for this view (teaching view)" on the HUD. Do not hide it. | `CholeConfig.cs:37` uses design :17's offset (0.05, -0.10, -0.05). That camera sits inside the colon and sees 0 of 10 sight points (table below). A reports the colon between the default camera and the tubes in case_001 and case_004 (`COMMUNICATION.md:35`). `CholeScene.cs:334-392` tests only the liver (`LiverBlocks`, `:174-191`); every other organ keeps an opaque mesh and a MeshCollider (`CaseLoader.cs:249-250`). The duodenum surface lies 2.5 to 4.3 mm from the duct centreline at d7 to d20 (`$X/c4_tips.out`); A notes the duct grazes the duodenum label for about 3 mm (`pipeline/README.md:126`). Of 991 cameras within a 30 degree scope angle of 36 test ports around the umbilicus, the duodenum alone blocks 3 or more of duct points d7, d11, d16, d20 in 986; with every organ drawn the best sees 2 of 10 at rest and 6 of 10 at any pose (`$X/c2_analyse.out`, `c3_detail.out`). So no subumbilical camera works with the duodenum opaque. Hiding it would remove a structure that section 6 ("Energy near the duodenum") and section 10 rows 13-14 treat as a safety case, and learners would rehearse a field without it. See-through keeps it in view, and contact stays because contact is collider-only (`ContactProbe.cs:36`, `:42`; `InstrumentBase.cs:285`). Camera A, proposed in the previous version, needs a 57 degree scope angle from the nearest test port; HUN91 describes routine use of a 30 degree telescope. | B-main |
| 3 | Build `critical_view` as a learner declaration: write it only on a confirm press while all three proxies hold. Ask C for a `declare_cvs` step written on the first press. Label proxy 3 "front view only". | Design :67 writes it automatically after `HoldS`. SB10: affirm the view at a pause, like a second timeout. SAGES strategy 4: consider a momentary pause and confirm with the doublet (front and back) view. MSG20 Q13 and TG18 Q3: a pause or timeout before clipping. SS14: single views satisfactory in 76.8%, doublets in 96.4%. NIJ15: notes claimed the view in 80% of 65 complicated cases, video showed 10.8%. Without `declare_cvs`, a refused false declaration leaves no trace: main's scorer gives S3 the same result as the clean S1 (pass null, section 7). `CholeCvsTask.cs:225-229` refuses a step name not in C's file, so B cannot write `declare_cvs` until C adds it. No Contract 2 change is needed: with a 9-step task file the validator exits 0 on the follow-up's S9a (3314 pose lines, 17 events; `$VOC/run_output.txt`). | B-main, C |
| 4 | A stop before any clip or cut must not score like clipping without the view. Coaching must name stopping. | Main's scorer gives the stop (S5) and clip-without-view (S2) the same pass false (`score.py:497-498`), and both count toward entrustment (`:507-510`). Only `rule_broken` tells them apart. A clean run is now pass null (`:499-501`), which is right. Basis for stopping: SAGES 5 (halt, finish by a safe method: subtotal cholecystectomy, cholecystostomy tube or conversion); SB10 (halt CVS attempts; cholangiography, conversion or a colleague). The sim models none of those bail-outs, so label the outcome "stopped before clipping", never "bailed out safely". Coaching says check "from two views" (`edu/data/rubrics/chole_cvs.json:23`) and, for a structure the learner cannot name, "keep dissecting" (`:24`), which has no stop condition. The quiz FAQ repeats "two views" (`edu/data/quiz/chole_cvs.json:73`). The sim has one front view. Replacement text: Changes row "Coaching". | C |
| 5 | Proxy sight points must lie outside every mesh, and the swing limit must not bury the artery. | Duct bins 0 to 2 sit in the gallbladder and 21 to 23 in the bile duct; artery bins 0 to 6 sit in the gallbladder at rest (`$CAM/s1_stats.out`). The gallbladder turns about the neck while the tubes stay fixed (`GallbladderRetraction.cs:16-18`, `MaxSwingDeg` 60 at `:35`). At 60 degrees cephalad, artery bins 0 to 18 are inside the gallbladder; only the distal 3.7 mm stays outside (`$CAM/s5_bins.out`). Use duct bins 3, 7, 11, 16, 20 and artery bins 19 to 23, or recompute per pose; ignore the target tube's own collider. | B-main |
| 6 | In chole, scissors should cut the tube inside the probe, as the clip applier does. | Scissors cut `ContactStructure`, the nearest surface (`Scissors.cs:71`), and cut liver and gallbladder on purpose (`Scissors.cs:11-14`, design :87). ClipApplier already prefers a tube when the liver is "a hair closer" (`ClipApplier.cs:93-111`). The proximal duct runs inside the gallbladder mesh, so a correct division near the neck may be logged `cut:gallbladder`, which C flags (`rubric :13-19`). Not checked in Play mode. | B-main |
| 7 | Regenerate the synthetic chole samples in Unity world space, with the plate step on the gallbladder. | `unity/tools/gen_chole_session.py:42-46` (same blob on main) uses glTF centroids with X not negated: duct, artery and bile duct anchors have x -0.0243, -0.0098, -0.0409 (`:43-45`), where Unity space gives +0.0243, +0.0098, +0.0409 against the gallbladder's -0.0023. So they sit lateral to the gallbladder instead of medial (`python3 -I $C2/centroids.py out/assets/case_001`, re-run in this pass; `AGENTS.md:252`). `:192-201` run the plate step on a liver anchor: in this pass (seed 1, clean), 439 of 8972 hook pose lines have a contact, and every one of them is the liver, none the gallbladder. `:11` still says C has not accepted the steps; C accepted them (c-comm = branch origin/c/comm-replies, 14e7499, `COMMUNICATION.md:20-21`; main's task file lists the same eight names, `contracts/tasks/chole_cvs.json:4-13`). | B-main |

**Item 2 key results (case_001 only; numpy ray tests on GLB vertices with X negated; Unity not run).** Sight points: duct bins 3, 7, 11, 16, 20 and artery bins 19 to 23 (item 5). Poses: rest, then the gallbladder swung 20, 40 and 60 degrees toward +Y, -X+Y and +Y-Z. FOV 40 at 16:9 (`CholeConfig.cs:38`, `CholeScene.cs:375-377`). Scope angle: between the shaft (port to camera) and the camera's line to Target. Ports: 36 points around an umbilicus estimated from the decimated skin mesh (x 0.058, 0.068, 0.078; y -0.06 to -0.12; on the skin and lifted 2 and 4 cm to stand for gas inflation). All sight results are for the camera's home pose. The trainee can pan and zoom it (`Runtime/ScopeCamera.cs:32-36`: pan up to 0.6, in 0.6, out 0.8 of the focus distance); that range was not tested.

| Camera (offset from Target, m) | Fit to an umbilical port | Every organ drawn | Duodenum see-through: rest; +Y 20/40/60; -X+Y 20/40/60; +Y-Z 20/40/60 |
|---|---|---|---|
| Today (0.05, -0.10, -0.05), 122 mm | Sight line meets the skin 1.8 cm left of midline, about 6 to 7 cm below the umbilicus estimate; camera inside the colon | 0/10 every pose | 0/10 every pose (colon) |
| A (0.068, -0.024, -0.035), 80 mm | Sight line meets the skin 9.6 cm left of midline; 57 degree scope angle; 0 of 36 ports within 30 degrees | 0/10 every pose | 10; 10/10/10; 10/10/10; 10/10/8 |
| **S1 (0.0477, -0.0613, -0.0454), 90 mm** | 17 degrees from port (0.078, -0.12, -0.073), 1 cm left of midline, 3 to 4 cm below the umbilicus; 9 of 36 ports within 30 degrees; nearest mesh 15 mm | 0/10 every pose | 9 (d3 behind gallbladder); 10/10/8; 10/10/10; 9/8/4 |
| S2 (0.0497, -0.0487, -0.0395), 80 mm | 26 degrees; 4 of 36 ports within 30 degrees | 0/10 every pose | 9; 10/10/9; 10/10/10; 9/9/5 |

From `$X/c6_verify.out` (S1, S2, A), `$X/c3_detail.out` (skin exit points) and `$CAM/s10_verify.out` (today). The camera placement check must not count the gallbladder at rest: it covers d3, and `PlaceCamera` (`CholeScene.cs:336-379`) would move the camera away. Spec for B-main (design only, not run): copy the duodenum's `Anatomy_duodenum` material (`CaseLoader.cs:261-275`) and switch it to Standard Fade as `SuctionIrrigator.cs:362-372` does, alpha about 0.35 (a display choice with no source), shadows off; put the saved materials back in `Dispose` (`CholeScene.cs:166-172`) because the V view reuses the loaded case; never call `DisableMeshColliders` (`:329-332`) on it. The project uses the built-in pipeline (`unity/ProjectSettings/GraphicsSettings.asset:40`). The overlay highlight keeps the material's alpha (`OverlayHighlighter.cs:145-148`).

## Changed on main since f507f4c (ffee2b9, by reading, not run)

- PR #126 adds a chole part, `Chole/ContextOrganClearance.cs`. When the scene is built, it hides each non-critical organ other than the liver and gallbladder that lies between the camera and the tubes, gallbladder points or tool start points. It tests the home pose and the edge of the pan and zoom range. Hidden means not drawn and no collider until the scene is left. The HUD names the hidden organs in both modes (`CholeHud.cs:66-70` on ffee2b9). On case_001 the colon and duodenum are `critical:false`, so either can be hidden. Which organs it hides on case_001 was not run.
  - Item 1: a part now registers, but it writes no step. Steps 2 to 8 are still not written.
  - Item 2, section 6 "Energy near the duodenum", section 9 (see-through label), section 10 rows 13-14, and the Changes rows on the see-through duodenum, the left start position and `contact:duodenum`: main took the hide path these advise against. A hidden duodenum has no collider, so `contact:duodenum` cannot be written. A hidden colon should no longer block today's camera. The case for see-through still stands; the Changes row now means changing `ContextOrganClearance` for the duodenum. The camera offset (`CholeConfig.cs:37`) and the liver-only `PlaceCamera` are unchanged, so the S1 move still stands.
- Item 1: C's catalog now lists chole_cvs as `available` on cases with the cystic duct and artery (`edu/app/catalog.json:26-35`). C's server can send `task_launch` for it (`POST /api/launch`, `--live` only; `COMMUNICATION.md`, C at 02:20). Unity does not accept `task_launch` yet (B at 02:22). Item 1 is more urgent.
- Changes row on case_004: the catalog marks chole_cvs on case_004 untested, for a different reason (one jaw closure near the neck can log `critical_contact` for both duct and artery). Its camera and sight points are still not checked.
- PR #131 moves organ colours to `unity/config/structure_colours.json`. No finding here depends on colour.

## 2. Fixed on main by PR #69 (by reading, not run)

Blob hashes of these files on b63c420 equal the WIP commit 29a989e (`$BR/blob-compare.txt`) and are unchanged on f507f4c (`git rev-parse <commit>:<path>`), except CholeHud.cs (one line added at :64).

| Earlier finding (pr23 lines) | State on f507f4c |
|---|---|
| Hook wrote `cut` on every structure (Hook.cs:54-60) | Fixed. `Hook.cs:16`: no cut event. Tick at `:57-72` never calls LogCut. Only `Scissors.cs:86`, `:92` call LogCut in the registered instruments |
| `critical_contact` on any touch by any tool (InstrumentBase.cs:271-278) | Fixed. `InstrumentBase.cs:17-18`, `:281-286` write nothing. Writers: energised hook (`Hook.cs:57-72`) and a closing grasper (`Grasper.cs:217-236`), both through `CriticalContactLatch.cs:54-80` (0.25 s gap, `:23`) |
| Grasper could not hold or report anatomy (Grasper.cs:46, :125-137) | Partly fixed. Contact is the held structure or the nearest within 3 mm (`Grasper.cs:87-95`). The gallbladder is held through `GallbladderRetraction` calling `HoldStructure` (`Grasper.cs:185-188`). `FindCandidate` still finds only PegObject (`:238-251`) |
| Scissors cut every structure in the probe (Scissors.cs:51-63) | Fixed to one structure per closing (`Scissors.cs:70-93`). See item 6 |
| Hook jaw always 0 (Hook.cs:10) | Fixed: 0 while energised, 1 otherwise (`Hook.cs:29`). Schema still says "Jaw opening fraction" (`contracts/telemetry.schema.json:41`) |
| b-clip clip applier wrote `critical_contact` on approach | Replaced. Main's ClipApplier writes none (`ClipApplier.cs:17-18`) |
| Hard-coded tube points and NeckPivot (design :13-14) | Code derives NeckPivot at load (`CholeScene.cs:149`). Design text still stale |
| Legend omitted the bile duct (design :19) | Code builds the legend from the manifest (`CholeHud.cs:98-107`) |
| Reach box too high for the fundus | Chole sets a box of Target ± (0.06, 0.05, 0.06) (`CholeConfig.cs:48`, `CholeCvsTask.cs:456`) |

C must still answer design C3 and C4 (`design :140-141`): the narrower `critical_contact` changes the `critical_contacts` metric (`score.py:449`), and quiz cards fire on it (`edu/data/quiz/chole_cvs.json:46-66`). No reply found in COMMUNICATION.md on main or in c-comm.

## 3. The critical view of safety as published

| Criterion | SAGES | SB10 | TG18 |
|---|---|---|---|
| 1 | Hepatocystic triangle cleared of fat and fibrous tissue. Triangle: cystic duct, common hepatic duct, inferior liver edge. Common bile duct and common hepatic duct need not be exposed. | Triangle cleared for a 360 degree view around duct and artery. Common duct need not be seen. | Step 6 creates the view. Q3: all three criteria, noted in a timeout, before clipping or cutting. |
| 2 | Lower one third of the gallbladder off the liver to expose the cystic plate. | No fixed amount. About a centimeter of plate in mild inflammation; more with more inflammation, up to the fundus if in doubt. | Step 5: at least one third of the lower gallbladder bed. |
| 3 | "Two and only two structures should be seen entering the gallbladder." | Same, from front and from behind (reverse Calot view). | Same three criteria. |

Other published points:
- All three are required. Two windows without the cystic plate exposed is not the view (SB10 Fig. 3; GUP23).
- The view identifies; it is not a dissection technique. Affirm it at a pause, ideally agreed by the surgeon and an assistant if present (SB10).
- Confirm with front and back images, the doublet view (SAGES strategies 1 and 4). Strategy 4 says "consider" a momentary pause: a suggestion.
- If the view cannot be reached: halt and finish by a safe method (SAGES 5); get help from another surgeon (SAGES 6); cholangiography, conversion or a colleague (SB10); subtotal over fundus-first when imaging cannot define the anatomy (MSG20 Q2, expert opinion); bail out when scarring prevents the view (TG18). GJ19 lists aborting, conversion, cholecystostomy, subtotal and fundus-first. All end in an operation the sim does not model.
- Evidence level: MSG20 Q1 found no direct comparative evidence; its guideline development group judged the pooled single-arm figures (2 per million with the view, 1.5 per 1000 infundibular) high risk of bias. SB10: no Level I evidence. TG18's six steps are Level D.
- Rater agreement depends on method. MA20: overall CVS kappa 0.75 binary vs 0.54 doublet scale, two raters, 60 s clips; per criterion binary 0.62, 0.77, 0.79. END25: frame-level binary kappa 0.38 overall, one frame per 5 s, view present in 6.1% of frames; not comparable with MA20. SS14's pass mark (mean 5 of 6) came from two raters scoring photos from elective cases where the surgeon had reached the view. Never reuse it as a telemetry pass line.
- Skill is not safe identification: of 16 top-skill videos, 12.5% reached a satisfactory view (DEAL17).
- Attainability is never a target. MSG20 SAGES copy: 90 to 95% of attempted cases. GUP23 quotes 85 to 95% citing MSG20. MA20: 41% of 78 attempts.

Paraphrase proposed for the product (not reviewed by a clinician):

> Simulated critical view of safety. Teaching proxies, not a clinical assessment.
> 1. The hepatocystic triangle is cleared of covering tissue. (Simulated tissue patches.)
> 2. The lower part of the gallbladder is freed from its liver bed, the cystic plate. (Simulated: the model does not separate.)
> 3. Two structures, and only two, enter the gallbladder. (Checked from the front view only.)
> The common bile duct does not need to be seen. Pause and confirm before any clip or cut. If you cannot reach this view, stop dissecting and get help. A real operation then finishes by a safe method this simulator does not model.
> Sources: SAGES Safe Cholecystectomy Program; Strasberg and Brunt 2010.

Sourced quiz items for C: the three criteria (SAGES); must the common bile duct be seen: no (SAGES, SB10); are two windows enough: no (SB10, GUP23); fundus-only traction lines the common duct up with the cystic duct (GJ19 Fig. 9); the classic injury is the common duct taken for the cystic duct and cut on purpose (WAY03: class III, 61% of 252 injuries; a visual illusion was the primary cause in 97% of all 252); if the view cannot be reached: stop, image, get help, bail out (SAGES 3, 5, 6). C's quiz on main is consistent with these, except the FAQ wording in item 4 and the retraction answer (`edu/data/quiz/chole_cvs.json:74`), which omits "down": GJ19 pulls the infundibulum inferolaterally, MAJ20 lateral and inferior.

## 4. Claim by claim: B's design doc

Lines are `unity/docs/chole-cvs-design.md:<n>` (same on pr23, b63c420 and f507f4c).

| Claim (line) | Verdict | Evidence | Fix |
|---|---|---|---|
| Nothing here is a clinical threshold (:3) | needs wording | `HoldS` and `RetractMinDeg` decide `step_complete` (`CholeCvsTask.cs:78`, `:188-190`; `GallbladderRetraction.cs:43`); a missing step fails the attempt (`score.py:497-498`) | Say: simulation parameters that decide step events |
| Three criteria, "paraphrased from memory" (:5) | correct | SAGES wording matches | Delete the caveat; add SB10, TG18 |
| Four structures (:9) | stale | 10 structures plus a display-only `surfaces` body on main (`assets/case_001/manifest.json`; `AGENTS.md:107`) | Name all; say which block sight |
| Tube points and NeckPivot (:13-14) | stale text | Code derives them (`CholeScene.cs:149`) | Replace numbers with "derived at load" |
| Camera sees the tubes (:17) | wrong on main | Used at `CholeConfig.cs:37`; inside the colon (item 2 table); only the liver tested (`CholeScene.cs:334-392`) | Item 2 |
| Legend: duct and artery hand-modeled (:19) | stale text | Bile duct is hand_modeled too; code already names it (`CholeHud.cs:98-107`) | Match the code |
| Grasp, hook, clip, scissors per stage (:23-28) | needs wording | MAJ20: traction on fundus and infundibulum, L-hook dissection, clips, hook scissors for the artery. One institution | Label "one common sequence" |
| One grasper, any pull direction, 20 degrees (:30, :39, :49, :64) | unsourced | GJ19: fundus toward the right shoulder, infundibulum inferolaterally; two retraction points. No source gives an angle | Label "simplified retraction, direction not checked" |
| FixedUpdate, deterministic (:34) | wrong against code | Task ticks in LateUpdate on `Time.unscaledDeltaTime` (`CholeCvsTask.cs:179-182`); hook and latch use `Time.unscaledTime` | Fix the time base, or say step times depend on frame timing (rule 2.6) |
| Gallbladder turns about the neck, tubes fixed, 60 degrees (:39, :42) | conflicts with anatomy | `GallbladderRetraction.cs:16-18`, `:35`; artery bins 0 to 18 inside the gallbladder at 60 degrees (`$CAM/s5_bins.out`) | Item 5 |
| Six midline patches cover both tubes (:45-46) | wrong on main (W) | Half the tube gap grows 4.4 to 11 mm; patch radius 6 mm | One patch chain per tube |
| Hook energised while held, 1.5 s dwell (:48) | needs wording | GJ19: 30 W or less to avoid arcing to the bile duct, bursts at 2 to 3 s intervals. SB10: bursts of 2 to 3 s or less | Never reward continuous activation |
| `MaxClips` 6 (:52) | unsourced | MAJ20: 2 proximal plus 1 specimen-side clip per structure, which uses all six | Raise or drop the cap |
| Clipping while covered is the error (:53) | correct | SAGES 4; MSG20 Q13; TG18 Q3 | Keep |
| `critical_view` automatic after `HoldS` (:67, :126) | needs change | SB10; SAGES 4; MSG20 Q13; NIJ15 | Item 3 |
| At least 2 clips, 4 mm apart; one each side (:68-73) | unsourced, labelled | No clip count in MSG20 or GJ19 (text search); WAU08: protocols vary | Show raw; "simulation rule" on screen |
| Steps in any order (:73) | correct | SB10: artery first is the authors' practice. WAU08: 3 of 10 protocols artery first, 5 duct first | C must not enforce list order |
| Task ends on both cut, End key, timeout (:75) | needs wording | Code: Enter ends (`CholeCvsTask.cs:175`); R and F1 abort with no `task_end` (`:263-267`, `:385`); no timeout because `time_s` has no max (task file :15) | Say "End before any clip or cut = stopped before clipping" |
| `critical_contact` gated (:85, :92, :110-111) | correct on main | Section 2 | Keep |
| `cut` by scissors, liver and gallbladder included (:87) | conflicts with C's rule | `Scissors.cs:11-14`, `:71`; rubric :13-19 | Item 6 |
| `drop` on a retraction slip (:88, :112) | conflicts with log | Written at `GallbladderRetraction.cs:180`; `AGENTS.md:253`: drop only when an object leaves reach and cannot be retrieved | Log the chole meaning or write nothing; chole has no drops metric (task file :14-18) |
| Hook `jaw` 0 while energised (:99, :113) | correct on main | `Hook.cs:29` | Schema text (`telemetry.schema.json:41`) |
| Proxies 1 and 2 with limits (:122-123) | correct as labelled | SAGES, TG18 "at least one third"; SB10 no fraction | Show limits on screen |
| Proxy 3 from one camera (:124) | correct as limited | SAGES doublet view | "Front view only" |
| Proxy 3: "only two tubular structures exist" (:124) | wrong | Bile duct and portal vein on main; samples inside other meshes (item 5) | Reword; exclude target collider |
| Triangle at least 15 mm (:131) | unsourced | Model 21.9 mm at far ends; README says typical values (`pipeline/README.md:126`) | Needs clinician review |
| No published time or clip targets (:143) | correct for sources opened | Not exhaustive | Raw only |
| Build CVS now, H3 open (:149, :154-166) | owner decision | `TASK.md:25` asks for teaching review before a CVS exercise | Keep "teaching shapes, not reviewed" on screen |

## 5. Step list review

The first four items (retract, clear, expose, confirm) match TG18 steps 2 to 6. Clip and divide after the timeout come from TG18 Q3, not from the six steps. Every source shares one rule: nothing is clipped or cut before the view is confirmed (SAGES 4, SB10, MSG20 Q13, TG18 Q3). No source fixes an order inside the clip and divide pairs. Main's scorer flags missing steps plus the sourced rules, not order; keep it so. The practice HUD lists steps as a checklist (`CholeHud.cs:66-74`); assessed mode hides it (`:66`; class comment `:15-16`). C accepted the eight names (c-comm `COMMUNICATION.md:20-21`).

| Step | Meaning in the sources | What the sim can detect | State on main |
|---|---|---|---|
| `retract_gallbladder` | Fundus toward the right shoulder, infundibulum down and lateral (GJ19, MAJ20) | Gallbladder held and swung 20 degrees for 1 s (`CholeCvsTask.cs:188-190`) | Written. One grasper, any direction |
| `clear_triangle` | Criterion 1 | Hook dwell on B primitives | Not written: no part |
| `expose_cystic_plate` | Criterion 2; TG18 step 5 | Hook dwell on neck-side primitives | Not written: no part |
| `declare_cvs` (proposed) | The pause and affirmation (SB10, SAGES 4) | First confirm press | Needs C's task file |
| `critical_view` | All three, affirmed at a pause, front and back | Proxies true at a confirm press | Not written: no part |
| `clip_duct`, `clip_artery` | Occlude before division; no count in the sources opened (section 4, row :68-73) | `clip_placed:<id>` | Not written: no `TubeClips` |
| `divide_duct`, `divide_artery` | Divide between clips (MAJ20 clip layout), either first (SB10, WAU08) | `cut:<id>` with `"tool":"scissors"` | Not written as steps; `cut` lines are |

Steps 2 to 4 cannot be recomputed by C from pose lines: patches have no ID, and thresholds live in Unity code. Under rule 2.6 they are records of what Unity decided.

## 6. Safety and error cases on the closed event list

Events from `AGENTS.md:42`. No new names.

| Case | Basis | Expressed by | State on main |
|---|---|---|---|
| Clip or cut before the view | SAGES 4; MSG20 Q13; TG18 Q3 | `clip_placed:*` or scissors `cut:*` before `step_complete:critical_view` | Every scissors cut breaks it, since `critical_view` is never written (item 1) |
| Clip or cut on the common bile duct | WAY03; GJ19: common duct taken for the cystic duct in 65% (secondary, its ref 16) | `cut:common_bile_duct`, `clip_placed:common_bile_duct` | Scissors can cut it; rubric flags it |
| Energised hook on duct, artery or bile duct | GJ19: low power to avoid arcing to the bile duct | `critical_contact:<id>`, hook | Correct on main |
| Grasper closing on a critical structure | Design :111 | `critical_contact:<id>`, grasper | Correct on main |
| Hook on liver, off the gallbladder plane | TG18 step 4 | Pose lines `"contact":"liver","jaw":0` | Expressible on main; raw count only |
| Energy near the duodenum | MAJ20: avoid energy near an adherent duodenum | Pose lines `"contact":"duodenum","jaw":0` | Expressible only while the duodenum keeps its collider (item 2: see-through, never hidden). Duodenum is `critical:false`. Tips are placed with no collision (`InstrumentBase.cs:267`), and every straight path from the right start position to the 10 sight points crosses the duodenum for cameras S1, S2 and A (`$X/c4_tips.out`). So `contact:duodenum` appears in normal work on case_001: raw count only, never an error |
| Long continuous activation | GJ19, SB10: short bursts | Energised run length from `jaw` | Expressible, raw |
| Stopped before any clip or cut | SAGES 5; SB10 | `task_end` (Enter) with no `clip_placed`, no `cut` | Scored like S2 (item 4). Not a bail-out |
| Declaration while proxies are false | NIJ15 | `declare_cvs` earlier than `critical_view`, or `critical_view` missing | Needs C's step. Only the first declaration is timed (a step cannot repeat) |
| Retraction lost | Design :112 | `drop` with `grasper_L` | Written; conflicts with `AGENTS.md:253` |
| Dissection below the segment 4 to Rouviere's sulcus line | TG18 Q3 | No landmark | Caption only |
| Tenting injury at clipping | SB10: clip and divide so as to avoid tenting injury | Rigid model | Caption only |

## 7. Main's scorer on the follow-up sessions

`python3 -I $C3/score_main.py` (sessions from `$VOC`, scorer and rubric from `out`, blob-identical to b63c420 and f507f4c). One attempt each, so no entrustment level (needs 3, `score.py:636`, `:649-650`). The S_mainnow row was reproduced in this pass with in-repo files only (Changes row 2).

| Session | pass | Flags |
|---|---|---|
| S1 clean, 8 steps, clips after the view | null | `no_sourced_targets` |
| S2 false confirm refused, then clips | false | `missing_step` x2, `rule_broken:cvs_before_clip_or_cut` |
| S3 false confirm refused, then fixed | null | same as S1: the false confirm is invisible |
| S5 stop before any clip | false | `missing_step` x5 |
| S_mainnow (S1 with only step 1, as main writes) | false | `missing_step` x7, `rule_broken:cvs_before_clip_or_cut` |

The follow-up ran the same sessions on c-phase2 82320a8, where S1 gave pass true; main's scorer changed that to null.

## 8. Metrics and thresholds in the design doc

| Metric or threshold | Line | Status |
|---|---|---|
| Three CVS criteria | :5, :118-124 | has source (SAGES, SB10, TG18). The proxies have none |
| "Lower third" for criterion 2 | :123 | has source (SAGES; TG18 "at least one third"). SB10 sets no fraction |
| Clip or cut before `critical_view` is an error | :105-106 | has source (SAGES 4; MSG20 Q13, expert opinion; TG18 Q3). A flag, not a number |
| `time_s` target, max, timeout | :75, :143-144 | needs source, show raw only |
| 2 clips per tube, 4 mm gap, one each side | :68-73 | needs source, show raw only |
| `MaxClips` 6, `MinClipSpacing` 2 mm | :52 | needs source, show raw only |
| `RetractMinDeg` 20, `HoldS` 1.0 s | :49, :64, :67 | needs source, show raw only (decide step events; `GallbladderRetraction.cs:43`, `CholeCvsTask.cs:78`) |
| `MaxSwingDeg` 60, `SlipDistance` 15 mm | :39-41 | needs source, show raw only (`GallbladderRetraction.cs:35`, `:39`) |
| `PatchDwellS` 1.5 s, patch radius 6 mm | :45-48 | needs source, show raw only |
| Tip radii, debounce 0.25 and 0.5 s | :48, :52, :56, :85, :87 | needs source, show raw only |
| Triangle width 15 mm | :131 | needs source, show raw only |
| Counts of `critical_contact`, wrong-structure `cut` | :85-87, :108 | needs source, show raw only |
| Task pass line | none | none in the sources opened; main gives null for a clean run (`score.py:499-501`) |
| Pause length, declaration to first clip | not in the doc | needs source, show raw only (MSG20 Q13 gives no duration) |

## 9. What the simulation must not claim

- No certification, ABS assessment or clinical clearance (`AGENTS.md:60`). No entrustment level from chole runs while steps 2 to 8 cannot be written; the mapping has no published source (`score.py:639-658` says so).
- Not "critical view achieved". Say "simulated CVS proxies met" and name them.
- Not "identified the cystic duct". Proxy 3 is a visibility check from one front camera.
- Not "bailed out safely". Say "stopped before clipping".
- Not that a score or simulated CVS training predicts or lowers bile duct injury, harm or premiums. MSG20 Q16: no recommendation on simulation, no evidence for injury or its proxies. Q1: no direct comparative evidence. SB10: no Level I evidence. Never show the 2 per million figure as a benefit. `PLAN.md:11` (insurer-facing competence record), `:19` (premiums) and `:61` (insurer report): keep as hypotheses; `PLAN.md:21` already says that evidence is still to be built. On main f507f4c, `docs/business/pitch-deck.pdf` p.1 says the rehearsal "lowers risk and premiums" and p.3 says rehearsal before surgery prevents harm (under "Our hypothesis"); p.1 carries no such label.
- Not rehearsal on a real patient before surgery. Deck p.4 ("Rehearse before you operate"; a patient's CT or MRI goes in; surgeons rehearse their own patients) and `docs/business/business-model.md:7` (surgeons rehearse on their own patients' scans) describe clinical use. They break `PLAN.md:12`, `AGENTS.md:11` and 2.8 (`AGENTS.md:68`).
- Not that clip count, clip rule, retraction angle or hook dwell are clinical standards.
- Duct, artery and bile duct are hand-modeled teaching shapes, not this patient, course not clinician-reviewed (`pipeline/README.md:126`). Covering tissue and plate are B primitives.
- Not a clear field where the model shows one: a see-through duodenum is labelled on screen (item 2).
- No attainability figure as a target.
- Coaching never tells a learner who cannot identify a structure only to keep dissecting.
- "Not for clinical use" on every case screen (`AGENTS.md:11`; chole HUD has it at `CholeHud.cs:25`).

## 10. Anatomy notes for owner A

Measured on `out/assets/case_001` (structure GLBs match the LFS oids on f507f4c; main's newer `pancreas.glb` was not re-measured). Unity world: +X patient left, +Y superior, +Z posterior. Scripts: `$ANA/measure.py`, `angles.py`, `duo.py`; `$CAM/s1_stats.py`; `$X/c4_tips.py`, `c7_shift.py`. Lengths differ by method: cystic duct 30.6 mm centreline (32.6 by end points, about 27.6 mm outside the gallbladder), artery 20.1 to 20.6 mm. Every verdict needs clinician review. case_004 is not covered (section 11).

| # | Model | Published | Verdict |
|---|---|---|---|
| 1 | Bile duct 6 mm wide | Ultrasound reference 5 to 9 mm (LUC25, S abstract) | Within range |
| 2 | Bile duct 62 mm, straight, parallel to the portal trunk (`pipeline/model_cystic.py:116-117`, `:128-129`); lower end 23.0 mm from the duodenum, in the pancreas label | Extrahepatic duct runs to the duodenal papilla (REN21, S abstract); median 76 mm, IQR 68 to 85 (REN21, W) | Short; never reaches the duodenum. Bend the lower end toward the duodenum or document the truncation |
| 3 | Bile duct 61.8 degrees off vertical, 51 mm medial, 29 mm down | No published numeric norm found | UNVERIFIED |
| 4 | Cystic duct about 31 mm, straight | Median 23.4 mm, IQR 17.3 to 29.8; only 39% linear, 61% tortuous (ZHU24, S) | Upper quartile; a straight duct is one variant. Label "one example" |
| 5 | Cystic duct 4 mm wide | Normal cystic duct 4 mm or less (TAY87, S abstract) | At the upper normal limit |
| 6 | Cystic duct joins from the right, slightly posterior | Right side in 88.3% (ZHU24, S) | Matches the common pattern |
| 7 | Cystic duct to common hepatic duct angle 51 degrees in 3D, 54 to 56 in coronal projection | Median 31.6 degrees, IQR 21.8 to 45.7, on 2D MRCP, n=300 (ZHU24, S) | Above the upper quartile; full range not reported |
| 8 | Artery about 20 mm long, 2.5 mm wide | Mean 16.9 mm (2 to 55), mean 1.6 mm (1 to 5), 82 cadavers (DAN16, S abstract) | Within range |
| 9 | Artery far end free, no parent artery (`pipeline/README.md:126`) | From the right hepatic artery in 79.3% (DAN16, S abstract) | Parent missing. Needs a stub (new ID in ids.json first) or a hidden end |
| 10 | Artery end 2.6 mm in front of the common hepatic duct axis | Usual course behind the common hepatic duct (SCH25, S abstract); crosses it in front in 26.8%, behind in 6.1% (DAN16, S abstract) | Within described variants |
| 11 | Upper part of the bile duct stands for the common hepatic duct (`pipeline/README.md:122`); no `common_hepatic_duct` in `contracts/ids.json` | SAGES defines the triangle by the common hepatic duct | Labels and quiz name that border wrong |
| 12 | Tubes start inside the gallbladder; 60 degree swing buries the artery | `$CAM/s5_bins.out` | A and B agree one neck point |
| 13 | Duodenum 2.5 to 4.3 mm from the duct centreline, in front of it from every subumbilical camera; colon fills the space of today's camera (item 2) | JOMI: camera port around the umbilicus; head-up tilt and roll to the left so other organs fall away from the gallbladder. MAJ20: Hasson cannula at the umbilicus (T1), supine with left arm tucked; the text names a camera port only for obese patients, about 15 cm below the xiphoid | Supine CT, by inference not insufflated (UNVERIFIED). B: see-through duodenum with collider kept (item 2), not hidden. Option for A, no source gives a size: moving the duodenum 2 cm caudal and 2 cm to the patient's left lets 116 to 151 of 991 cameras see 10/10 at the -X+Y poses with every organ drawn (`$X/c7_shift.out`); overlap of the moved mesh with other meshes not checked |
| 14 | Duodenum `critical:false` | MAJ20: avoid energy near an adherent duodenum | Keep the collider so hook-on-duodenum shows as raw pose lines (section 6). If A flags it critical (C must agree), an energised hook touching it writes `critical_contact:duodenum` (`Hook.cs:68-70`), and tips cross it on a normal approach on case_001 |
| 15 | No fat, cystic plate, Rouviere's sulcus or segment 4 mark (`contracts/ids.json`) | TG18 Q3 safe line | B primitives or captions only (`pipeline/README.md:155`: a CVS rehearsal needs a reviewed teaching scene) |

## 11. Unverified items and what was not checked

- UNVERIFIED: text of the 1995 paper that named the view (PMID 8000648). Known through SB10 only.
- UNVERIFIED: MSG20 "85 to 95%" in the Springer copy (worker read; Springer asked for a login). GUP23 quotes 85 to 95%; the SAGES copy says 90 to 95%.
- UNVERIFIED: TG18 ranking of bail-out options (Iwashita 2017); not opened.
- UNVERIFIED: a published norm for the bile duct's angle to the body axes; the retroduodenal course (NCBI Bookshelf bot check, Europe PMC 403, Radiopaedia 402). StatPearls NBK448145 (port placement) was blocked by a captcha.
- (W) only: REN21 medians, LUC25, DAN16, SCH25 full texts. The supervising agent read their abstracts.
- UNVERIFIED: that the public CT was not insufflated (inferred).
- UNVERIFIED: the umbilicus position. It is estimated from the decimated skin mesh in `out`, which is older than main's `body.glb` (b72cbcf).
- UNVERIFIED: that Standard's `_ALPHABLEND_ON` variant may be stripped from a player build. The repo says so (`SuctionIrrigator.cs:338`); the Unity docs page the follow-up opened did not cover it. Play mode in the Editor is unaffected.
- UNVERIFIED: that a tip probe fully inside the non-convex duodenum or colon MeshCollider reports nothing (search snippets only). This decides whether `contact:duodenum` shows mid-crossing and whether `Home` (`CholeScene.cs:417-429`) sees the left start position inside the colon.
- UNVERIFIED: what "right" means on screen in a laparoscopic view. The caption fix uses the sources' "patient's right shoulder".
- Every camera, port and sight-bin number in this document covers case_001 only. case_004 landed on main with f507f4c (PR #103; commit f2e4981, "artery outside the gallbladder") and is not reviewed: no camera, sight, anatomy or scoring check was run on it. A reports the colon between the default chole camera and the tubes in both cases (`COMMUNICATION.md:35`).
- Not run: Unity, Play mode, PhysX queries. Camera and sight results are numpy ray tests on GLB vertices with X negated. Whether the colon shows when the camera sits inside it (back-face culling) was not checked, and the camera-in-colon ray result was not re-run in this pass. Not checked: rendering of the Fade material; whether the gallbladder capsule colliders block the same lines as the gallbladder mesh; main's newer `pancreas.glb` and `body.glb`. Item 6 (scissors near the neck) is a code reading. Build checks: not run, build checks are run later by the lead, serially.
- Not read: C's web app pages, D's wireframes, case_002, case_003, unregistered InstrumentLibrary drafts beyond the cautery cut lines, the CRICO precedent in `PLAN.md:19`, pitch deck pages 2, 5 and 6 beyond a text extract.

## Changes for code owners

| Change | File and line (main f507f4c) | Owner | Verify |
|---|---|---|---|
| Write steps 2 to 8, or keep scissors (X) and clip applier (C) unequippable in chole until `critical_view` exists and drop X from the key line (same instruction as product-review.md section 0; peg is its item 8) | `unity/Assets/Scripts/Runtime/Chole/CholeCvsTask.cs:190`; `Runtime/Instruments/InstrumentRack.cs:54-55`, `:338-343`; `Runtime/Instruments/ClipApplier.cs:39-40`; `Chole/CholeHud.cs:27` | B-main | Play F2, full run: `grep -c '"step_complete:' sessions/<session_id>.jsonl` gives 8, or 9 once C adds `declare_cvs` (row "Add `declare_cvs`"); the HUD prints the path (`CholeHud.cs:88-89`). Until then: Play F2, press X and C with the active hand: the tool does not change |
| Chole `pass` null and no entrustment while the sim cannot write all steps | `edu/scorer/score.py:497-498`, `:507-510` | C | `python3 unity/tools/gen_chole_session.py --out /tmp/c.jsonl`; `grep -v '"event":"step_complete:[^r]' /tmp/c.jsonl > /tmp/now.jsonl` (keeps only `retract_gallbladder`); `python3 -m edu.scorer /tmp/now.jsonl`. Today: pass false, 7 `missing_step`, `rule_broken:cvs_before_clip_or_cut` (run in this pass). After: pass not false |
| Stop before clipping not scored like clipping without the view; flags `stopped_before_clip_or_cut`, `cvs_declared_before_proxies` | `edu/scorer/score.py:438-443`, `:497-498` | C | Play F2 (practice): retract, press Enter before any clip or cut, then `python3 -m edu.scorer sessions/<session_id>.jsonl`: flag `stopped_before_clip_or_cut`, and the result differs from section 7's S2 beyond `rule_broken` |
| Camera S1 offset (0.0477, -0.0613, -0.0454) | `unity/Assets/Scripts/Runtime/Chole/CholeConfig.cs:37` | B-main | Play F2: in the log line at `CholeScene.cs:159`, camera minus target equals S1, and no warning or error from `PlaceCamera` (`:365-369`). Expected sight counts: item 2 table |
| See-through duodenum: Fade copy of its material, shadows off, saved materials restored on Dispose; collider and contact kept; HUD line "Duodenum shown see-through for this view (teaching view)" | `Chole/CholeScene.cs:107-163`, `:166-172`, `:329-332`; model `InstrumentLibrary/SuctionIrrigator.cs:362-372`; `Runtime/CaseLoader.cs:249-250`, `:261-275`; `Chole/CholeHud.cs:44-45` | B-main | Play F2: duct visible through the duodenum and the HUD line shows; hook tip on the duodenum writes `"contact":"duodenum"` (`grep -c '"contact":"duodenum"' sessions/<session_id>.jsonl` above 0); press V: the duodenum is opaque again |
| Sight test against every structure except the target tube's own colliders, the gallbladder at rest and see-through structures; item 5 points instead of `s = i/(n-1)` | `Chole/CholeScene.cs:174-191`, `:381-392` | B-main | Play F2: no warning or error from `PlaceCamera` (`:365-369`) |
| Left start position sits inside the colon for S1, S2 and A (nearest colon vertex 8 to 16 mm, above `HomeClearance` 6 mm) | `Chole/CholeScene.cs:411`, `:417-429`; `Chole/CholeConfig.cs:50`, `:54` | B-main | Play F2, then the Scene view: the left tip starts outside the colon mesh and is visible in the Game view |
| `critical_view` only on a confirm press while proxies hold; `declare_cvs` on the first press; proxy HUD hidden in assessed mode | design :67, :118, :160 (new chole part) | B-main | Play F2 without the confirm key: `grep -c '"step_complete:critical_view"' sessions/<session_id>.jsonl` gives 0 |
| Add `declare_cvs` before `critical_view` | `contracts/tasks/chole_cvs.json:8` | C | `python3 unity/tools/validate_session.py sessions/<session_id>.jsonl` exits 0 on a Play session with `step_complete:declare_cvs` (today an unknown step is an error). Follow-up result with a 9-step file: exit 0 (item 3) |
| Sight points outside all meshes; lower swing limit or per-pose points | design :39, :42, :124; `Chole/GallbladderRetraction.cs:35` | B-main | Play F2 (practice), once the proxy part exists: swing the gallbladder to its limit toward the head; proxy 3 does not count a point inside the gallbladder (item 5 numbers) |
| Scissors cut the tube inside the probe in chole | `Runtime/Instruments/Scissors.cs:71` (see `ClipApplier.cs:93-111`) | B-main | Play: close scissors on the duct 2 mm from the gallbladder: `cut:cystic_duct` |
| Synthetic chole samples: X negated, plate step on the gallbladder, header updated | `unity/tools/gen_chole_session.py:11`, `:42-46`, `:192-201` | B-main | Read `:43-45`: x is +0.0243, +0.0098, +0.0409. `python3 unity/tools/gen_chole_session.py --out /tmp/c.jsonl; grep -c '"tool":"hook","pos".*"contact":"liver"' /tmp/c.jsonl` near 0 (today 439) |
| Coaching: rubric `:23` "Stop before the first clip. Check the three criteria, then go on." Rubric `:24` "Name each structure aloud before you clip it. Do not clip or cut what you cannot name. If you cannot reach the view, stop and get help." (SAGES 5 and 6, SB10, section 3). Quiz `:73` "Not until the critical view is confirmed. Pause and check the three criteria first. This simulator shows the front view only." Quiz `:74` "Lift the fundus up toward the patient's right shoulder, then pull the neck down and out to the side to open the triangle." (GJ19, MAJ20) | `edu/data/rubrics/chole_cvs.json:23-24`; `edu/data/quiz/chole_cvs.json:73-74` | C | `grep -n -e 'two views' -e 'keep dissecting' edu/data/rubrics/chole_cvs.json edu/data/quiz/chole_cvs.json` returns nothing |
| `contact:duodenum` during an approach is a raw count, never an error, for case_001 | `edu/scorer/score.py` (chole rules); `edu/data/rubrics/chole_cvs.json` | C | `python3 -m edu.scorer sessions/<session_id>.jsonl` on a Play session from the see-through row: no flag names the duodenum |
| Answer design C3 and C4 (narrower `critical_contact`, hook jaw) | design :140-141 | C | Reply in COMMUNICATION.md |
| Do not register library cautery tools for chole while they write `cut` on liver and gallbladder | `unity/Assets/Scripts/InstrumentLibrary/JHookCautery.cs:9-10`, `:184`; `SpatulaCautery.cs:40-42`, `:204` | B-parallel | `git grep -n -e JHookCautery -e SpatulaCautery -- unity/Assets/Scripts` finds no registration outside InstrumentLibrary |
| Decide `drop` on a retraction slip against the logged rule | `Chole/GallbladderRetraction.cs:23-25`, `:180`; `AGENTS.md:253` | B-main, lead | Play F2: grasp the gallbladder and pull until it slips; `grep -c '"event":"drop"' sessions/<session_id>.jsonl` gives 0, or a Decision log line covers it |
| Schema text for hook jaw | `contracts/telemetry.schema.json:41` | B-main | Read the description |
| Design text: :3, :5, :9, :13-14, :17, :19, :34, :75, :87-88 updated to the code | `unity/docs/chole-cvs-design.md` | B-main | Read each line against section 4 |
| Caption "toward the patient's right shoulder" | `unity/Assets/Scripts/Overlay/OverlayDebugKeys.cs:45`; `unity/Assets/Scripts/Overlay/README.md:31` | B-main | `grep -rn 'up and to the right' unity` returns nothing |
| Same caption in the Contract 4 example | `AGENTS.md:143` | C | `grep -n 'up and to the right' AGENTS.md` returns nothing |
| SAGES wording: the third refers to the gallbladder, not the plate | `TASK.md:39` | A | Read against SAGES strategy 1 |
| Name size sources; label the common hepatic duct part; artery parent or hidden end; bile duct lower end | `pipeline/README.md:122`, `:126`; `pipeline/model_cystic.py:116-117`, `:125`, `:128-129` | A | Play, press V to case_001: the bile duct's lower end meets the duodenum (today 23.0 mm short, section 10 row 2); README names its sources |
| Optional: move the duodenum off the duct (2 cm caudal, 2 cm to the patient's left; no source gives a size) | `pipeline/add_context.py:20`; `pipeline/README.md:126`, `:130` | A | Play F2 with the duodenum opaque: duct and artery visible at the -X+Y retraction poses |
| Do not demo chole on case_004 until its camera and sight points are checked | `Chole/CholeConfig.cs:32-33`; `assets/case_004/manifest.json` | B-main | Play with `-task chole_cvs -case case_004`: log line at `CholeScene.cs:159` and no `PlaceCamera` warning or error |
| No injury, outcome or premium claim from simulated CVS results; insurer value stays a hypothesis | `PLAN.md:11`, `:19`, `:61` | D, lead | `grep -ni -e injur -e predict -e premium -e insurer-facing PLAN.md`, read each hit |
| No rehearsal on a real patient's scan before surgery: deck p.4 ("Rehearse before you operate", a patient's CT or MRI goes in, surgeons rehearse their own patients) and business model "own patients' scans" break `PLAN.md:12`, `AGENTS.md:11`, `AGENTS.md:68` | `docs/business/pitch-deck.pdf` p.4; `docs/business/business-model.md:7` | D | `grep -n 'own patients' docs/business/business-model.md` returns nothing; open the deck: p.4 names only the de-identified case library |
| Outcome claims stated as hypotheses to test: deck p.1 "lowers risk and premiums", p.3 "Rehearsal before surgery prevents harm" (MSG20 Q16, Q1; SB10; `PLAN.md:21`) | `docs/business/pitch-deck.pdf` p.1, p.3 | D | Open the deck: p.1 and p.3 label harm and premium effects as hypotheses not yet shown |
