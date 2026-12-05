# chole_cvs design spec (B, Unity built-in physics)

[B-William.7] Paper design only. Simulated training exercise on `case_001`. Not for clinical use. Nothing here is a clinical threshold; every number is a tunable simulation parameter.

Source for the critical view of safety (CVS): SAGES Safe Cholecystectomy Program, https://www.sages.org/safe-cholecystectomy-program/ . Three criteria: (1) hepatocystic triangle cleared of fat and fibrous tissue, (2) lower one third of the gallbladder separated from the liver to expose the cystic plate, (3) two and only two structures seen entering the gallbladder. Wording here is paraphrased from memory and TASK.md; check it against the page before it appears in UI.

## 1. Scene

Loaded through `CaseLoader` from `assets/case_001/manifest.json`, no flip or scale: `liver`, `gallbladder` (auto), `cystic_duct`, `cystic_artery` (hand_modeled, critical). Unity world after glTFast: **+X patient left, +Y superior, +Z posterior**, origin = gallbladder centroid.

Measured from the GLBs (Unity world, meters):
- Gallbladder bounds ±0.020 x, ±0.019 y, -0.027..0.026 z; long axis 62 mm. Fundus end (-0.016, -0.012, -0.026), neck end (0.015, 0.009, 0.023).
- `cystic_duct` runs (0.013, 0.008, 0.021) to (0.015, 0.024, 0.028); `cystic_artery` (0.011, 0.009, 0.017) to (0.015, 0.036, 0.028). They start about 5 mm apart and converge to the same far point.
- `NeckPivot` = (0.012, 0.008, 0.019) (mean of the two tube starts). `Target` = NeckPivot.

Placement (all relative to `Target`; layout proxies, not clinical port sites):
- Camera: position Target + (0.05, -0.10, -0.05), look at Target, up +Y, FOV 40. Ray test against the liver mesh: zero liver triangles between this camera and the duct or artery midpoints. A straight anterior camera is blocked by the liver, do not use it.
- Left-hand pivot (trocar): Target + (-0.10, -0.04, -0.12). Right-hand pivot: Target + (0.10, -0.02, -0.12). Tip reach box: Target ± (0.06, 0.05, 0.06).
- Banner on every frame: "Not for clinical use. Training only. De-identified public scan." Hand-modeled structures get a distinct tint and a legend line "cystic duct, cystic artery: hand-modeled teaching shapes, not from the scan". Covering-tissue patches (2.2) are labelled "simulated covering tissue".

Tools per stage (inactive right-hand tools are unregistered from `TelemetryHub`, so pose lines exist only for tools in a port):

| Stage | Left hand | Right hand |
|---|---|---|
| Retract | `grasper_L` | `hook` (idle) |
| Dissect | `grasper_L` holding gallbladder | `hook` |
| Critical view | `grasper_L` holding | `grasper_R` holding the neck, pulled toward the patient's right |
| Clip | `grasper_L` holding | `clip_applier` |
| Divide | `grasper_L` holding | `scissors` |

Desktop: existing mouse and W/S tip control; Tab switches hand; `F` cycles the right-hand tool hook, clip_applier, scissors; LMB or Space = act (close jaw, energise hook, fire clip, close scissors). A closed `grasper_L` keeps its pose while the right hand is active, so one mouse completes the task. `grasper_R` is used only for neck traction (2.1).

## 2. Mechanics

Global: set `Physics.defaultContactOffset = 0.0005` (default 0.01 is larger than the tubes). All contact detection is overlap queries, not collision callbacks: `Physics.OverlapSphere` at the tool tip each `FixedUpdate` (same convention as `Grasper.FindCandidate`), and for the grasper's bite, boxes swept with the closing jaw parts (`ContactProbe.InClosingJaws`). No dynamic rigidbodies in the baseline, so it is deterministic.

Colliders (B-generated): liver = static non-convex `MeshCollider` (already added by `CaseLoader`); gallbladder = 3 `CapsuleCollider`s along its long axis on a kinematic `Rigidbody`; each tube = 8 `CapsuleCollider`s along its centreline (centreline = vertices projected on the tube's principal axis, 24 bins, bin centroids). Each collider's parent carries `AnatomyStructure` so a hit resolves to a structure ID.

### 2.1 Grasp and retract (`GallbladderRetraction`, new)
- Baseline, scripted: when `grasper_L` closes within `GrabRadius` (0.010) of a gallbladder capsule, store the grab point in gallbladder local space. Each frame: `q = Quaternion.FromToRotation(grabRest - NeckPivot, tip - NeckPivot)`, clamp angle to `MaxSwingDeg` (60), `Quaternion.RotateTowards` at `SwingSpeedDegPerS` (120), apply about `NeckPivot` with `Rigidbody.MoveRotation/MovePosition`.
- Slip: if `|tip - currentGrabPoint| > SlipDistance` (0.015) the grasp breaks (tool pulled past the limit). Released or slipped gallbladder returns to rest at `ReturnSpeedDegPerS` (60).
- Optional upgrade if time allows: non-kinematic gallbladder, `ConfigurableJoint` to world at `NeckPivot` (linear locked, angular X/Y limited ±60, Z ±20, slerp drive spring 5, damper 1) plus a `SpringJoint` to the grasper. Only swap in if stable at this scale.
- Duct and artery are fixed at the pivot and do not move. After a cut, the gallbladder-side piece is parented to the gallbladder.
- Neck traction (added after play-testing: the swing about the neck never moves the neck off the artery's sight lines): the other grasper (`grasper_R`) closing within `GrabRadius` of the gallbladder, nearer the neck end than the fundus end, holds the neck. The whole gallbladder, pivot included, then shifts with that tip, clamped to `MaxNeckShiftM` (0.012) at `NeckShiftSpeedMPerS` (0.04); released, it returns at `NeckReturnSpeedMPerS` (0.02). Slip and `drop` work as for the retractor, with `grasper_R`.

### 2.2 Hook dissection (`TissuePatch`, new; `HookTool : ITelemetryTool`, new)
- Patches are B-made primitives (flattened spheres, radius `PatchRadius` 0.006), trigger colliders, not manifest structures:
  - `TrianglePatches`: 6, centred on the midline between the duct and artery centrelines at s = 0.1 .. 0.9, covering both tubes.
  - `PlatePatches`: 3, on gallbladder surface points nearest the liver within the neck-side third of the long axis; parented to the gallbladder.
- Hook is energised while LMB or Space is held. A patch accumulates `dwell` only while the energised tip sphere (`HookTipRadius` 0.0015) overlaps it; at `PatchDwellS` (1.5) it fades over 0.3 s and is destroyed. Dwell does not decay.
- Gate: patches accept dwell only while retraction angle ≥ `RetractMinDeg` (20). Otherwise the hook does nothing to them.

### 2.3 Clip (`ClipApplierTool`, new)
- Act with the tip sphere (`ClipTipRadius` 0.003) overlapping a tube capsule: spawn a clip (box 4 x 1 x 1 mm) at the nearest centreline point, parented to that structure, record its centreline parameter `s` in 0..1 (0 = gallbladder end). `MinClipSpacing` 0.002; a fire closer than that to an existing clip, or with no tube under the tip, does nothing. `MaxClips` 6 per session.
- Clips can be placed while patches still cover the tube. That is the error the task exists to catch.

### 2.4 Cut (`ScissorsTool`, new)
- Act with the tip sphere (`CutTipRadius` 0.003) overlapping a structure: record a cut on that structure.
- On a tube: split the mesh by centreline parameter (triangles with centroid `s` below `sCut - 0.03` and above `sCut + 0.03` become two meshes, the rest is dropped), split the capsule chain the same way. One cut per tube.
- On `liver` or `gallbladder`: no geometry change, event only.

## 3. Step list (PROPOSAL for C, Contract 3 is C's)

| # | Step name | Completion condition (scene state) |
|---|---|---|
| 1 | `retract_gallbladder` | `grasper_L` holds the gallbladder and retraction angle ≥ `RetractMinDeg` continuously for `HoldS` (1.0) |
| 2 | `clear_triangle` | `TrianglePatches` remaining = 0 |
| 3 | `expose_cystic_plate` | `PlatePatches` remaining = 0 |
| 4 | `critical_view` | all three proxies in section 7 true at once, continuously for `HoldS` |
| 5 | `clip_duct` | `cystic_duct` has ≥ 2 clips with at least `MinDivideGap` (0.004) of centreline between two neighbours |
| 6 | `clip_artery` | same on `cystic_artery` |
| 7 | `divide_duct` | `cystic_duct` cut with ≥ 1 clip on each side of the cut |
| 8 | `divide_artery` | same on `cystic_artery` |

Each step is emitted at most once, the first time its condition holds, in any order (2 and 3, 5 and 6, 7 and 8 are unordered pairs). B does not block out-of-order actions; order violations are visible to the scorer from timestamps. The "≥ 1 clip each side" rule is a simulation rule for step completion, not a clinical standard.

`task_end`: when both tubes are cut (whether or not steps 7 and 8 completed), or the learner presses Enter to end, or `metrics.time_s.max` from the task file elapses. A missing `step_complete` line is how an incomplete step is expressed.

## 4. Event emission

All through `TelemetryHub.LogEvent(evt, tool)` with `Ids` helpers. No new event types.

| Event string | Trigger | `tool` | Debounce |
|---|---|---|---|
| `task_start` | `BeginTask(Ids.CholeCvs, "case_001", mode)` | none | once |
| `step_complete:<step>` | section 3 condition first true | none | once per step per session |
| `critical_contact:cystic_duct`, `critical_contact:cystic_artery` | energised hook tip overlaps the structure (1.5 mm sphere on the bend); or a grasper jaw closes on it: the bounding box of each visible jaw part, in its hinge's frame, passes through the structure between the jaw's opening when the press came down and closed. Owner A's model jaws while shown: 24.7 x 4.6 x 3.3 mm, starting 1.5 mm behind the hinge, 25 degrees per jaw fully open. Else B's blades: 10 x 3 x 1.2 mm, 28 degrees. Every critical structure in that sweep counts, so a jaw closing over two tubes writes two lines. The box includes the outside of the open jaw and margin beyond the drawn jaw (model: up to 1.4 mm), so it over-reports, never under-reports; which visual was shown is not in the session | `hook` or `grasper_L` | one per continuous contact per tool and structure; contact ends after 0.25 s without overlap or when the hook is de-energised; so minimum gap 0.25 s |
| `clip_placed:<structure_id>` | clip spawned (2.3) | `clip_applier` | one per clip; `MinClipSpacing` prevents doubles |
| `cut:<structure_id>` | scissors act on a structure (2.4); ID is whatever was under the tip, including `liver` and `gallbladder` | `scissors` | tubes: once ever; liver and gallbladder: one per scissor closure, minimum gap 0.5 s |
| `drop` | grasp on the gallbladder breaks by slip (2.1) after `task_start` | `grasper_L` | one per slip. Opening the jaw on purpose is not a drop |
| `task_end` | see section 3 | none | once |
| `overlay_answer`, `talk_start`, `talk_end` | unchanged, existing overlay code | none | existing |

`critical_contact` is emitted for any structure with `"critical": true` in the manifest, read at load, not hard-coded. A non-energised hook touching a critical structure produces `contact` on pose lines but no event.

## 5. `contact` on pose lines

- Per tool, each `FixedUpdate`: `OverlapSphere` at the tip with that tool's tip radius, `QueryTriggerInteraction.Ignore` (patches are triggers, so never reported). Take the collider whose `ClosestPoint` is nearest the tip, walk up to `AnatomyStructure`, report its `Id`. No hit = `null`.
- A grasper that is holding the gallbladder reports `"gallbladder"` for as long as it holds.
- Values are only IDs from `contracts/ids.json`. While the hook is on a patch and nothing else, `contact` is `null` (patches have no ID; see open questions). `force` is always `null`.
- `jaw`: graspers and scissors 0..1 as today; `clip_applier` 1, dipping to 0 for 0.2 s on fire; `hook` 0 while energised, 1 otherwise (see open questions).

## 6. Failure and safety cases, and how the stream expresses them

| Case | Expressed by |
|---|---|
| Clip before the critical view | `clip_placed:*` with `t` earlier than `step_complete:critical_view`, or that step absent |
| Cut before the critical view | `cut:*` earlier than `step_complete:critical_view`, or that step absent |
| Cut without clips either side | `cut:cystic_duct` or `cut:cystic_artery` present, matching `step_complete:divide_*` absent |
| Wrong structure cut | `cut:<id>` with id not `cystic_duct` or `cystic_artery` |
| Clip on wrong structure | cannot occur today: only tubes accept clips. Needs more modelled structures (question for A) |
| Energised hook on a critical structure | `critical_contact:<id>` with `"tool":"hook"` |
| Grasper jaw closing on a critical structure | `critical_contact:<id>` with `"tool":"grasper_L"` |
| Retraction lost | `drop` with `"tool":"grasper_L"`; neck grasp lost: `drop` with `"tool":"grasper_R"` |
| Hook on liver | no event (`liver` is not critical); visible as `"contact":"liver"` on hook pose lines with `"jaw":0` |
| Task abandoned or timed out | `task_end` with steps missing |

## 7. CVS criteria as simulation proxies

Shown in UI as "Simulated CVS proxies (SAGES criteria)". They state what the sim measured, not that a real critical view was achieved.

| SAGES criterion | Proxy in the sim | Limits to state honestly |
|---|---|---|
| 1. Hepatocystic triangle cleared | `TrianglePatches` remaining = 0 | Patches are B-placed primitives, not scan tissue |
| 2. Lower third of gallbladder off the liver, cystic plate exposed | `PlatePatches` remaining = 0 (they sit on the neck-side third of the long axis) | No cystic plate is modelled; the gallbladder does not actually separate |
| 3. Two and only two structures entering the gallbladder | From the task camera, 5 sample points along each of `cystic_duct` and `cystic_artery` have clear line of sight (`Physics.Linecast` hits nothing first, patches included) and retraction angle ≥ `RetractMinDeg` | Only two tubular structures exist in the scene, so this is a visibility check, not identification. Single camera; SAGES also describes anterior and posterior views |

`step_complete:critical_view` requires all three for `HoldS`. If retraction is lost afterwards the step stays emitted; the `drop` line records it.

## 8. Open questions

For A (assets):
- A1. Duct and artery start 5 mm apart and converge to one point, so the triangle is a sliver. Can they diverge to a realistic triangle (≥ 15 mm apart at the far end)?
- A2. Can you add hand-modeled `common_bile_duct` and `common_hepatic_duct` (IDs in `ids.json`) so a wrong-structure clip or cut is possible?
- A3. The duct runs superiorly from the neck toward the portal vein and is unreviewed. Is this the course to build on, or will it move?
- A4. Should covering tissue have IDs in `ids.json` (for example `hepatocystic_fat`, `cystic_plate`) so `contact` can show dissection? Today it is `null`.
- A5. Can the manifest or a sidecar give each tube's centreline points, so B does not derive them from vertices?

For C (task file, scoring):
- C1. Accept or rename the eight step names in section 3 and publish `contracts/tasks/chole_cvs.json`. B reads steps from it.
- C2. Is `drop` acceptable to mean "retraction grasp slipped" in this task, or should B emit nothing for it?
- C3. OK that `critical_contact` fires only for an energised hook or a closing grasper, not for any touch?
- C4. OK that `hook` reports `jaw` 0 while energised? The scorer needs it to tell energised liver contact from a passive touch.
- C5. Should B block clip and cut until `critical_view` in `practice` mode, or always allow the error and let the scorer flag it (B's default)?
- C6. Which metrics get targets? SAGES gives the three criteria only; B knows no published source for time or clip-count targets, so per 2.6 they stay raw.
- C7. `task_end` on timeout uses `metrics.time_s.max`; if the file has none, B uses no timeout. OK?

For B's human owner:
- H1. Scripted pivot retraction (deterministic) as baseline, `ConfigurableJoint` only as an optional upgrade: agreed?
- H2. `F` to cycle the right-hand tool: agreed? (`grasper_R` is now used for neck traction.)
- H3. Ship with unreviewed duct and artery geometry behind a "teaching shapes, not reviewed" label, or wait for A's clinician review (TASK.md asks for review first)?
- H4. Single fixed camera for tonight, or add a second (posterior) view key?

Needs owner decision (not used in this design): no new event type is required. If C wants CVS proxies individually timestamped beyond the three `step_complete` lines, that is a Contract 2 change for B to approve.

## 9. Implementation order

| # | Item | Time |
|---|---|---|
| 1 | Smallest playable slice: `CholeCvsTask` loads case_001, camera and pivots, capsule colliders, `grasper_L` scripted retraction, `contact` on pose lines, `task_start`, `step_complete:retract_gallbladder`, `drop`, `task_end` on Enter, banner | 60 min |
| 2 | `HookTool`, `TrianglePatches`, dwell removal, `critical_contact`, `step_complete:clear_triangle` | 45 min |
| 3 | `PlatePatches`, the three proxies, `step_complete:expose_cystic_plate` and `critical_view`, proxy HUD | 30 min |
| 4 | `ClipApplierTool`, `clip_placed`, clip steps, `F` tool cycle | 30 min |
| 5 | `ScissorsTool`, mesh split, `cut`, divide steps, auto `task_end` | 45 min |
| 6 | Record one clean and one flawed session into `unity/tools/samples`, run `validate_session.py`, hand both to C | 20 min |
| 7 | Optional: joint-based retraction, second camera view, VR input | time left |

Items 2 to 5 touch separate new files and can go to parallel subagents after item 1 lands; `CholeCvsTask.cs` is edited by one at a time.
