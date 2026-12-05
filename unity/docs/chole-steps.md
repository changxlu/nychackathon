Simulated training. Not for clinical use. Covering tissue, CVS proxies, clips and cuts are simulation aids, not anatomy from the scan and not a clinical assessment.

# chole_cvs steps 2 to 8 (as built)

## 1. Summary

- Steps 2 to 8 of `contracts/tasks/chole_cvs.json` are written by four new parts in `unity/Assets/Scripts/Runtime/Chole/`: `DissectionPatches`, `CvsProxies`, `TubeClips`, `TubeDivision`.
- Each registers itself as an `ICholePart` from its own file. No edit to `CholeCvsTask`, `ClipApplier` or `Hook`. On by default; `-noCholeSteps` on the command line leaves all four out.
- Steps go only through `CholeCvsTask.Complete`: at most once per session, only while the task runs, in any order.
- `TubeClips` is the only writer of `clip_placed:<structure_id>`. `TubeDivision` ends the task once both cystic tubes are cut.
- Play-mode autopilot: `unity/cs-tests/playmode/CholeStepsAutopilot.cs` (clean run, flawed run, assessed-mode HUD check). Recorded-file checker: `unity/tools/check_chole_steps.py`.
- Play-tested headless (Unity 6000.3.30f1, case_001, main 1943f82 plus neck traction): `CholeStepsAutopilot` writes all 8 steps once each in the clean run (0 drops), and only `retract_gallbladder` in the flawed run. `check_chole_steps.py` finds 0 errors. The clean run writes no `critical_contact` (0, checked: the autopilot fails otherwise). It energises the hook only after the tip has landed within reach of the patch with no critical structure inside the hook's probe, trying other points around the patch when a solid organ (the see-through duodenum) stops the tip short.
- **`critical_view` needs neck traction.** Fundus retraction alone pivots about the neck, so from the task camera the neck stays in front of the cystic artery: 0 of 5 artery sight points are clear at any of 8 pull directions at 45 or 60 degrees, and 1 of about 560 reachable scope pan and zoom poses clears it. Holding the gallbladder neck with the right grasper and pulling it toward the patient's right (`GallbladderRetraction`, neck traction) clears all 5. The autopilot reaches it with an 11 mm neck pull.
- **Steps 5 to 8 (clips, division) do not wait for `critical_view`.** C (PR 166): do not gate in Unity; the scorer flags a clip or cut before `critical_view`.
- Hold timers count at most 0.05 s per frame, so one slow frame cannot complete a CVS hold or a patch's hook dwell. A division counts only if the clips on that tube also pass the clip step's gap rule (`HasDivideGap`).

## 2. Steps and conditions

| Step | Condition (as built) | File |
|---|---|---|
| `retract_gallbladder` | Unchanged: `grasper_L` holds the gallbladder at `RetractMinDeg` or more for `HoldS` | `CholeCvsTask.cs`, `GallbladderRetraction.cs` |
| `clear_triangle` | Every triangle patch removed. A patch is removed after `PatchDwellS` in total with the energised hook tip within `PatchRadius` plus the hook tip radius of its centre, while the gallbladder is retracted | `DissectionPatches.cs` |
| `expose_cystic_plate` | Every plate patch removed, same rule | `DissectionPatches.cs` |
| `critical_view` | Proxies 1, 2 and 3 (section 5) all true without a break for `HoldS` while the task runs | `CvsProxies.cs` |
| `clip_duct` | `cystic_duct` has 2 or more clips and two neighbours are at least `MinDivideGap` apart along the centreline | `TubeClips.cs` |
| `clip_artery` | Same on `cystic_artery` | `TubeClips.cs` |
| `divide_duct` | First scissors cut of `cystic_duct` with a clip at least `ClipClearanceM` below the cut and one at least that far above, judged at the moment of the cut | `TubeDivision.cs` |
| `divide_artery` | Same on `cystic_artery` | `TubeDivision.cs` |

- Positions along a tube use the `TubeModel` parameter s (0 at the gallbladder end, 1 at the far end, by arc length). Every spacing, gap and clearance compares s times the tube length, in meters.
- Several patches inside the hook's reach gain dwell together.
- Once written, a step stays written for the session (for example `critical_view` after a later slip).

## 3. Events written

- `step_complete:<step>`: only through `CholeCvsTask.Complete` (names from the task file, once per session, no tool).
- `clip_placed:<structure_id>` with tool `clip_applier`: `TubeClips`, one line per placed clip, through `TelemetryHub`, after `Ids.IsValidStructure` and `Ids.IsValidEvent`. A fire that places nothing (no tube under the tip, within `MinClipSpacing` of a clip on the same tube, `MaxClips` reached, no session) writes nothing.
- `task_end`: `TubeDivision` calls `CholeCvsTask.EndTask` one frame after both `cystic_duct` and `cystic_artery` are cut, with or without their divide steps.
- Unchanged writers: `cut:<id>` by `Scissors`, `critical_contact:<id>` by `Hook` and `Grasper`, `drop` by `GallbladderRetraction`.
- No new event types, structure IDs or tool IDs.

## 4. Parameters

Simulation parameters, not clinical values. Several decide step events.

| Name | Value | Part |
|---|---|---|
| `PatchRadius` | 0.006 m | DissectionPatches |
| `PatchDwellS` | 1.5 s (total energised contact) | DissectionPatches |
| `FadeS` | 0.3 s (visual only) | DissectionPatches |
| `TriangleS` | 0.3, 0.5, 0.7 on each cystic tube | DissectionPatches |
| `PlateU` | 0.72, 0.82, 0.92 (rest-pose long axis, 0 fundus, 1 neck) | DissectionPatches |
| `PlateSearchM` | 0.04 m | DissectionPatches |
| `RetractMinDeg` | 20 degrees (also the dissection gate) | GallbladderRetraction |
| `MaxNeckShiftM` | 0.012 m (neck traction, largest shift) | GallbladderRetraction |
| `NeckShiftSpeedMPerS`, `NeckReturnSpeedMPerS` | 0.04, 0.02 m/s | GallbladderRetraction |
| `HoldS` | 1.0 s | CholeCvsTask |
| `SightSamplesPerTube` | 5 | CvsProxies |
| Sight scan step | 0.05 (s from 0.05 to 0.95) | CvsProxies |
| `MinUsableSamples` | 3 per tube | CvsProxies |
| `RequireConfirm` | false | CvsProxies |
| `MinClipSpacing` | 0.002 m | TubeClips |
| `MinDivideGap` | 0.004 m | TubeClips |
| `MaxClips` | 12 per session, all tubes (design said 6; raised per clinical review) | TubeClips |
| `ClipClearanceM` | 0.001 m | TubeDivision |
| `CutGapHalfM` | 0.0015 m (visual gap 3 mm) | TubeDivision |
| `EndWhenBothDivided` | true | TubeDivision |
| Kill switch | `-noCholeSteps` | all four |

## 5. Simplifications and limits

- Proxy 1, triangle cleared: patches are B-made primitives, not tissue from the scan. One chain of 3 patches is centred on each cystic tube, not the design's midline chain (midline patches missed the tubes on main's meshes).
- Proxy 2, plate exposed: no cystic plate is modelled and the gallbladder does not separate from the liver. Plate patches sit on the gallbladder surface nearest the liver in the neck-side third and follow retraction.
- Proxy 3, two structures: the gallbladder is retracted and, from the one front task camera, every chosen sight point on both cystic tubes has a clear line (no live patch, no other structure's solid collider, the gallbladder included). Visibility only: no identification, no check that only two structures enter, no back view.
- Sight points are chosen once at rest. A candidate inside another structure's collider, or hidden by a structure that never moves (anything but its own tube and the gallbladder), is left out, because no learner action could clear it.
- `critical_view` is written automatically after `HoldS`, not at a deliberate pause. `RequireConfirm` and `Confirm()` exist; no key is bound.
- Clips go on any tube, `common_bile_duct` included. Such a clip is recorded and completes no step. Clips over live covering tissue are allowed and counted on the practice HUD only.
- Divided stumps do not separate or move. The gap is a mesh copy without the triangles within `CutGapHalfM` of the cut, and the capsule holding the cut is disabled, so the contact gap can be up to one capsule (1/8 of the tube) wide.
- Hook dwell never decays and continuous activation counts the same as short bursts.
- Retraction is one grasper turning the gallbladder about one pivot; only the angle is checked, not the direction.
- Neck traction shifts the whole gallbladder rigidly, up to 12 mm. The cystic duct and artery do not move with it, so at full shift the neck sits up to 12 mm from the tubes' gallbladder ends. Proxy 3 counts sight lines only; the shift direction is not checked.
- **case_001: the duodenum touches the cystic duct (known limit).** The duodenum is drawn see-through but stays solid to instrument tips. It lies within 3 mm of the duct from s 0.40 to 0.95 and behind it as seen from the camera from s 0.10 to 1.00, so only about 10 mm of duct (s 0.05 to 0.37) is clear of it. Every line from the right-hand port to the duct and artery passes within 3 mm of it. A port scan of the camera plane (spread up to 0.20 m, lift up to 0.14 m) found clear lines only on the camera's left, where the gallbladder neck then covers the duct past s 0.3 and the artery. Result: hand paths to the duct clip stop 2 to 3 mm short at the duodenum, and pose lines report contact `duodenum` (a non-critical structure: no `critical_contact`). Owner A has been asked to move the duodenum 3 to 5 mm off the duct in case_001.
- The clip rule (2 clips, 4 mm) and the divide rule (one clip each side) are simulation rules. The clinical review found no published clip count.
- Clinical background, for limits only (GJ19, opened in this run): the view has three components, all required, and two windows alone are not the view; it is checked from front and back and reconfirmed at a time out; the cystic duct to bile duct junction need not be exposed; hook current in short bursts at 2 to 3 s intervals.

## 6. Scripted run vs human

- A script can reach steps 1 to 8: every action is a method call (`SetClosed`, `Act`, `ActionHeld`). Tips and shafts are stopped by `TipBlocker`. The autopilot's first pass to each target goes through the blocker; the last two are scripted placements (`TipBlocker.Forget`), so a tip lands on its target even where a neighbouring organ would stop a hand. `CHOLE_HAND_PATHS=1` makes every move a hand path and logs `HAND SHORT` lines for tips that stop more than 1 mm short.
- Graspers stop at the gallbladder capsules' surface; the hook, clip applier and scissors may press `TipBlocker.CapsuleGiveM` (4 mm) into them. With the give on the grasper too, the retracting grasper took the gallbladder 4 mm deeper, retraction stopped at 22.5 of 35 degrees, the artery stayed hidden and `critical_view` failed (PR 218).
- A script reaches step 4 too: after dissection the autopilot gives the right hand its grasper, takes the gallbladder neck and pulls it 11 mm toward the patient's right (`NeckPull`; other directions are tried only if that fails, each logged). A clean run that writes any `drop` fails.
- The autopilot reaches patches through tissue. A human must see them: `DissectionPatches` logs how many patch surfaces the camera sees at rest.
- A human also needs the C key for the clip applier (bound by the rack, missing from the HUD key line) and fine depth control to keep the hook about 4.5 mm off a tube.
- Autopilot phases: clean run (8 steps once each, 3 duct and 2 artery `clip_placed` lines with `clip_applier`, one repeat fire that places nothing, 2 scissors cuts, `task_end` by `TubeDivision`); flawed run (no dissection, one duct clip, a cut beyond it, `EndTask`: `clip_placed` and `cut` present, no `clip_duct`, `divide_duct`, `clear_triangle` or `critical_view`); assessed mode (no part HUD text). A failed check prints a line with FAILED; the last line starts with `end:`.

## 7. What Play mode must confirm

- All four parts build and none is dropped after throwing; the console has no errors.
- Patch placement: triangle patches cover their tubes, plate patches sit on the gallbladder next to the liver, the camera sees them.
- Each patch can be removed with the hook without a `critical_contact` line.
- Proxy 3 is available (3 or more usable sight points per tube) and turns true under at least one retraction.
- `clip_placed` lines carry `clip_applier`; a repeat fire within 2 mm writes nothing.
- Divide steps share the cut line's t; `task_end` follows one frame later.
- The cut gap shows on the mesh.
- Restart resets every part; assessed mode draws no part text.
- `check_chole_steps.py` and `validate_session.py` pass on the clean session; the flawed session gives the expected notes.
- HUD lengths: some part texts run past about 160 characters; check they fit the screen.

## 8. Proposals for owners

- CholeHud owner: add "C: clip applier" to the key line; the rack already binds C to the clip applier.
- CholeHud owner: in assessed mode keep one legend line naming yellow patches as simulated covering tissue; a label, not a hint.
- Lead: bind a free key to `CvsProxies.Confirm()` and set `RequireConfirm` true, so `critical_view` needs a deliberate pause (clinical review item 4).
- Design doc owner: update `chole-cvs-design.md` for `MaxClips` 12, per-tube triangle patches, and clips accepted on `common_bile_duct`.

## Sources

- GJ19, opened in this run: Gupta V, Jain G. Safe laparoscopic cholecystectomy: adoption of universal culture of safety in cholecystectomy. World J Gastrointest Surg 2019;11(2):62-84. PMID 30842813. DOI https://doi.org/10.4240/wjgs.v11.i2.62. Full text https://pmc.ncbi.nlm.nih.gov/articles/PMC6397793/ . Quote: "Two and only two tubular structures should be seen entering the gallbladder".
- SAGES Safe Cholecystectomy Program, https://www.sages.org/safe-cholecystectomy-program/ : not opened in this run (HTTP 403 to fetch).
- Strasberg SM, Brunt LM. J Am Coll Surg 2010;211:132-138. PMID 20610259. DOI https://doi.org/10.1016/j.jamcollsurg.2010.02.053 : not opened in this run.
- Every other statement here describes the code, not clinical practice. Anything clinical not covered by GJ19 is unconfirmed.
