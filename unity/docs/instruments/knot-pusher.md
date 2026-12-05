Training only, not for clinical use.

# Knot pusher (library instrument)

- Class: `SurgSim.InstrumentLibrary.KnotPusher : InstrumentBase`
- File: `unity/Assets/Scripts/InstrumentLibrary/KnotPusher.cs`
- Tool ID: `knot_pusher` (`LibraryIds.KnotPusher`). **Proposed, not approved.** It is not on the AGENTS.md 2.3 list.
- Status: not in `InstrumentRack.Registry`. As things stand the tool cannot write telemetry (see Telemetry).
- Priority: P2.

## What it is

**The real instrument.** A rigid, reusable stainless steel rod with a blunt nose and a guide at the distal end. It slides a throw that was tied outside the body down one suture limb, through the trocar, and onto the tissue. There are two tip styles:
- **Open:** a slot or slit in the side of the nose. Some designs end the slot in an eye.
- **Closed:** an eye that the suture has to be threaded through.

This class models the **open, notched** type.

**How it is used (extracorporeal tie):**
1. The needle is brought out through a port and the throw is tied outside the body.
2. One limb, the post, is loaded into the pusher's slot.
3. The other hand keeps light tension on the post while the pusher slides the throw down the post, through the port, to the tissue.
4. Each throw is pushed down on its own. In the randomized trial cited below, the knot had three throws, the second throw was reversed, and the posts were swapped before the third.

The motion is a long, smooth stroke along the shaft through the fixed port, with little sideways sweep. Real failure modes:
- The suture slips out of an open slot, and the pusher has to be withdrawn and reloaded.
- Tension is lost and an air knot forms.
- The knot slips.

**Tasks and steps.**
- No task in the current contracts uses this tool: `fls_peg_transfer`, `fls_pattern_cut` and `chole_cvs` have no knotting step.
- FLS Task 4 (suture with extracorporeal knot) lists a knot pusher, open or closed, as required equipment. Simulating it would need a new task ID from C, with steps and sourced targets.
- `chole_cvs` has no knotting step. `clip_duct` and `clip_artery` are clip-applier work. Do not offer this tool in `chole_cvs` until C defines what seating a knot on `cystic_duct` means. Without a suture model, it would only add `critical_contact` events there.

## Controls

**Desktop (single action input).**
| Input | Effect |
|---|---|
| Hold LMB or Space | Push: the knot counts as engaged and being advanced. `InstrumentRack.Update` sets `ActionHeld`. |
| Release | Free repositioning. The last push distance is kept. |
| Mouse or arrows, W/S or scroll | Moves the tip, the same way as for every other instrument. |

- On-screen help line: `hold LMB or Space: push knot down the shaft`.
- `Press()` is not overridden, so a click does nothing beyond starting the hold.
- **What deepens the tip:** any motion that takes the tip farther from the port pivot. With the default pivots, which sit above and behind the board on the camera side, lowering the tip or moving it away from the camera (W, scroll) both deepen it.
- No swap key exists until the tool is registered (see the last section).

**Suggested Quest (Touch) controller mapping.** Not built. The planned `XrToolInput` in `docs/vr-input.md` maps only the graspers today.
| Control | Suggested use |
|---|---|
| Grip pose (`devicePosition` / `deviceRotation`) | Tip target, as for the graspers. |
| Trigger | `ActionHeld`. Turn on above about 0.6 and off below about 0.4, so a half-pressed trigger does not chatter. Call `Press()` on the rising edge to match other instruments; it has no effect here. |
| X / A held | Stays push-to-talk (`talk_start` / `talk_end`), as in `docs/vr-input.md`. |
| Haptics | None in this class. Rumble on contact, if wanted, belongs to the input layer. |

## Behaviour

**Pose.** The base class places the tip at `TargetPosition` and aims the shaft through `Pivot` (`LookRotation(dir, Vector3.up)`). The tool has no jaws, so `Jaw` is always 0.

**Push tracking** (`Tick`, which runs in the base `LateUpdate` after the pose and contacts are updated):
- **Depth** = `Vector3.Distance(tip, Pivot)`. Because the shaft passes through the pivot, depth is travel along the shaft. Pivoting sideways at constant depth adds nothing.
- **Rising edge of `ActionHeld`:** `Pushing = true`, the start depth is recorded, and `PushDistance = 0`.
- **While held:** `PushDistance = max(PushDistance, depth - startDepth)`. This is a ratchet:
  - Pulling back does not lower it, because a pusher cannot pull a knot back up.
  - Re-advancing counts only past the previous furthest point.
  - Jitter cannot inflate it.
  - It depends on position, not frame rate.
- **Jump guard:** if depth changes by more than 0.05 m between frames, the start depth is rebased so that frame adds nothing. This covers `ResetTool`, `Equip` (which moves the tip to where the grasper was) and a pivot change.
- **Falling edge:** `Pushing = false`. `PushDistance` keeps the last push's result until the next push or a reset. Motion on the release frame itself is not counted.
- **Reset:** `OnReset` (from `ResetTool`) and `OnDisable` (from `SetVisible(false)`, which deactivates the object and stops `Tick`) clear `Pushing`, `PushDistance` and both stored depths.

**Public read-only state:**
- `bool Pushing`
- `float PushDistance`, in meters, always >= 0. Display only, rounded to 1 mm. It is never a score (see Telemetry).

**Tint.**
- The head and both prongs turn pale cyan (0.55, 0.85, 1.0) while pushing, but only when nothing is in contact.
- On contact, the base's yellow (any structure) or red (critical structure) always wins.
- Otherwise they show the base colour, dimmed toward grey when this tool is not on the active hand.
- The neck, the notch seat and the base shaft keep fixed colours.

**Contact.** Base probe only:
- An overlap sphere centred 1.5 mm behind the tip face, radius 2.6 mm. It reaches about 1.1 mm past the tip face and about 0.2 mm beyond the sides of the head.
- It matches only colliders under an `AnatomyStructure`, so `Contact` stays null when no case is loaded.
- The pose-line rule is unchanged: critical first, then lowest ID.
- The tool has no collider. It passes through tissue and never moves, cuts or clips anything. Pushing onto tissue does nothing extra.

**Visual** (built in `BuildTip`; origin is the tip face, +Z toward the tip, meters):
| Part | Primitive, colour | Size | Z span |
|---|---|---|---|
| Shaft (base, fixed) | Cylinder, steel | 4 mm dia x 0.30 m | -0.308 to -0.008 |
| Neck | Cylinder, steel, not tinted | 4.4 mm dia | -0.0082 to -0.0058 (0.2 mm into the shaft) |
| Head (blunt nose) | Cylinder, tinted | 4.8 mm dia | -0.006 to -0.0025 |
| ProngL / ProngR | Cube, tinted | 1.3 mm (X) x 3.0 mm (Y) x 3.0 mm (Z), at x = ±1.15 mm | -0.003 to 0 |
| NotchFloor (seat for the post) | Cylinder on local Y, dark, not tinted | 1.2 mm dia x 2.8 mm tall | -0.0034 to -0.0022 (centre -0.0028) |

Notes on the visual:
- **Notch:** 1.0 mm wide and open the full prong height in Y. The seat stands about 0.3 mm proud of the head face, so the visible slot is about 2.2 mm deep.
- **Notch orientation:** local +Y stays near world up, so the slot shows from above.
- **Fits a 5 mm port:** the outer prong corners sit 2.34 mm from the axis, inside the 2.4 mm head radius. The whole working end therefore fits a 4.8 mm circle.
- **Not drawn:** no handle (it sits outside the body), no suture, no knot.

## Telemetry

**Tool ID.** `knot_pusher` is proposed and needs the owner's approval. Adding it is a contract change. It is not in:
- the AGENTS.md 2.3 tool list
- `Ids.IsValidTool`
- `unity/tools/validate_session.py` `TOOL_IDS`
- C's scorer, which per AGENTS.md 4.9 should fail on unknown IDs

**What happens today:**
- `InstrumentRack` skips a registry entry with this ID. It logs `tool ID not in AGENTS.md 2.3, instrument skipped`, and the tool is never created.
- `TelemetryHub.RegisterTool` refuses the ID, so there are no pose lines even if the tool is created another way.

**After approval:** pose lines at 30 Hz carrying `pos`, `rot`, `jaw` (always 0), `contact` (structure ID or null) and `force` (always null).

**Events:**
- **KnotPusher writes none:** no `cut`, `clip_placed`, `drop` or `step_complete`.
- **`critical_contact:<structure_id>`** is written by `InstrumentBase`, once per contact entry with a critical structure, while a task runs. An entry that starts before `task_start` is written once the task runs, if the tip is still touching.
- **Unapproved-ID side effect:** if the tool is created outside the rack (`AddComponent` plus `Init`) while the ID is unapproved, the base still calls `hub.LogEvent("critical_contact:<id>", "knot_pusher")`. `TelemetryHub` then writes the event **without a `tool` field** and logs an error (`TelemetryHub.cs` lines 203 to 207). The validator accepts such a line because it checks `tool` only when present, so a session can carry contact events that no registered tool explains.

**Not telemetry:**
- `Pushing` and `PushDistance` are not Contract 2 fields. They never reach C.
- Per AGENTS.md 2.6, they must never be shown as a score or a pass line. The UI may show `PushDistance` only as live practice feedback.
- If C wants axial travel, it can recompute it from pose lines: the change in `pos` projected on `rot`'s forward (+Z) axis.

## Real dimensions and sources

| Quantity | Real | In the sim | Source |
|---|---|---|---|
| Shaft diameter | 5 mm for all six open, angled and closed variants in one manufacturer's catalogue. A 3.5 mm pusher is also listed in the FDA device database. | 4 mm shaft (base, cannot be changed). Nose drawn at 4.8 mm. | [1], [2] |
| Working length | 29 cm and 45 cm in the catalogue. 33 cm in the device database record. | 0.30 m shaft plus an 8 mm working end. No handle. | [1], [2] |
| Tip | Open slot or closed eye. FLS Task 4 allows either. | Open notch, 1.0 mm wide. The notch width and depth are design choices; no manufacturer drawing was found. | [3] |
| Task 4 suture | 90 cm silk on an SH needle. | Not modelled. | [3] |
| Task 4 proficiency | 136 s. Suture within 1 mm of the dots, slit closed, knot secure (not slipping, no air knot), on two consecutive repetitions. | Not scored. | [3] |
| Technique | Three throws, each pushed down on its own with the open pusher. Second throw reversed, posts exchanged for the third. Open and closed pushers performed equivalently. | The hold-to-push stroke only. | [4] |
| Slip-out failure | With an open groove, the strand can slip out depending on how the rod is turned. The rod then has to be withdrawn and reloaded. | Not modelled. | [5] |

Sources:
1. Manufacturer catalogue page for laparoscopic knot pushers. Lists 5 mm with 29 cm and 45 cm lengths, open, angled and closed: https://www.coopersurgical.com/product/laparoscopic-knot-pushers/
2. FDA device database (AccessGUDID) record for a laparoscopic knot pusher, 3.5 mm x 33 cm. Its description field reads "palpation probe", so treat it as weak evidence: https://accessgudid.nlm.nih.gov/devices/00842102112423
3. FLS Proficiency-Based Curriculum, updated May 2019. Task 4 equipment, suture and proficiency level: https://www.flsprogram.org/wp-content/uploads/2014/02/Proficiency-Based-Curriculum-updated-May-2019-v24-.pdf
4. Intracorporeal vs. extracorporeal open and closed knot tying in laparoscopy, randomized controlled study, Heliyon 2024: https://pmc.ncbi.nlm.nih.gov/articles/PMC10844269/
5. US 5,324,298, endoscopic knot pushing instrument. Strand slipping from an open groove; the nose bears on the knot: https://patents.google.com/patent/US5324298
6. Repo: `InstrumentBase.cs` (pose, probe, `critical_contact`), `TelemetryHub.cs` (`RegisterTool`, `LogEvent`), `InstrumentRack.cs` (`Press` / `ActionHeld` wiring, refuses unapproved IDs).

Sources 1 to 5 were opened and checked on 2026-12-05.

Unconfirmed:
- Slot width, slot depth and nose diameter of real open pushers.
- The 2-0 suture size and its 0.30 to 0.34 mm diameter. FLS says only "silk".
- Lengths of 33 and 43 cm seen only in search snippets.
- "Pushing slightly past the knot locks half hitches" comes from a patent snippet only, not a clinical source.
- The typical stroke from port to tissue (estimated 3 to 10 cm).
- `InstrumentDimensions.KnotPusher` still holds placeholders (5 mm, 0.36 m, marked unconfirmed). Its owner can update them from [1].

## Limits: what is not simulated

**Suture and knot:**
- No suture, no knot, no throws, no post tension, no slip-out, no air knot, no knot security.
- `PushDistance` measures hand travel along the shaft, not knot travel.
- Nothing checks that a knot is "loaded" or that the tip is near tissue. Holding the input anywhere counts as pushing.

**Push distance:**
- It is the furthest net forward travel within one hold. Several short strokes in one hold do not add up; each new hold starts again at 0.
- The release frame is not counted.
- Any depth change over 5 cm in one frame is thrown away as a jump.

**Tissue and force:**
- No collider and no tissue response. The tip does not stop at tissue and goes straight through.
- No port friction or fulcrum feel. `force` is always null.

**Pose and geometry:**
- Roll about the shaft cannot be controlled. `LookRotation` with world up keeps the notch facing up, so the slot cannot be turned.
- The shaft is fixed at 4 mm x 0.30 m by the base class: thinner than a 5 mm pusher and shorter than the 29 to 45 cm real lengths.
- With the default left pivot and the rack's reach box, tip depth ranges from about 0.13 to 0.34 m. That leaves room for realistic strokes, but the hand motion is desktop or tracked-controller motion, not a real port.

**Contact:**
- Probe contact against non-convex MeshColliders detects surface crossings only. A tip pushed fully inside a thick structure such as the liver loses contact. Coming back out is a new entry and can write another `critical_contact`. This is base behaviour and has not been tested in this project.

## How the main B session would register it (text only, no code changed here)

1. **Get the ID approved first.** Without approval, a registry line only logs "instrument skipped". Approval means:
   - Owner B adds `knot_pusher` to the AGENTS.md 2.3 tool list, to `Ids.cs` (a constant and `IsValidTool`), to `validate_session.py` `TOOL_IDS` and to `/contracts`.
   - Owner B bumps `schema_version` per AGENTS.md 2.5 and tells C, so the scorer accepts the ID.
   - Then point `KnotPusher.ToolId` at the approved `Ids` constant and drop it from `LibraryIds`. Update `InstrumentDimensions` checks that call `LibraryIds.IsProposed` at the same time.
2. **Add one line to `InstrumentRack.Registry`:** a new `Entry` with the approved ID, a free key, `go => go.AddComponent<SurgSim.InstrumentLibrary.KnotPusher>()` and a colour.
   - **Key:** `K` is unused in both the main tree and this copy as of 2026-12-05. Check `unity/README.md` controls first.
   - **Colour:** pick one that is not pale cyan, so the push tint stays readable.
3. **Do not work around the rack.** Calling `AddComponent` plus `Init` in a task scene gives no pose lines and can write `critical_contact` without a tool (see Telemetry).
4. **Keep it out of tasks for now.** Leave it out of `chole_cvs` and the FLS tasks until C ships a Task 4 task file with steps and sourced targets.
5. **HUD.** If `PushDistance` is shown, label it practice feedback, in millimetres rounded to 1 mm, with no pass line and no score wording.
6. **VR.** When `XrToolInput` exists, map the trigger to `ActionHeld` with hysteresis (see Controls).
7. **Camera.** `Bootstrap` sets near clip to 0.02 m, which is fine at the desktop camera distance (about 0.26 m). A close-up view of the 1 mm notch would need a lower near clip. The camera belongs to the main session.
8. **Verify in Play mode before merging:**
   - The push tint appears and clears on release.
   - `PushDistance` grows only when going deeper and holds after release.
   - It resets on R and on an instrument swap.
   - The contact tint still wins over the push tint.
   - With a case loaded, touching `cystic_duct` writes exactly one `critical_contact:cystic_duct` carrying `"tool":"knot_pusher"`.
