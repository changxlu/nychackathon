# Instrument LODs and scissors · draft review only

## William: choose the fixture and the blade center

**At `64de7da`, all four active fitted targets pass at the shared 11.633 mm blade center; only three pass at the original 12.500 mm center.** The limiting newer duct reserve is **+0.107 mm** at the shared center versus **−0.760 mm** at the original center. Authored mesh-transverse targets pass 4/4 at both centers on both pins; the newer authored sidecar also passes 4/4 and is not the active fitted line.

At full opening (22° per blade), the same center was chosen from the untouched full and LOD tools **without case data**: root (Z, Y) = (341.633, −0.490) mm, **11.633 mm distal to the hinge**. Its certified disk radius is **4.117 mm**. A reserve is that center’s available radius minus the outward-rounded required section radius, in mm **per side**; it is not total band width. A positive value covers the tested static projected sections and in-plane rolls only. It does not establish tissue passage, a cut, Unity readiness or merge eligibility.

**Newer acceptance snapshot [`64de7da`](https://github.com/changxlu/nychackathon/commit/64de7dae8d29b2a7648f5bee1cd248928729036e) — active fitted line.**

| Target | Fixed 12.500 mm: per-side reserve | Shared 11.633 mm: per-side reserve |
|---|---:|---:|
| 001 duct | +1.100 mm (pass) | +1.967 mm (pass) |
| 001 artery | +1.943 mm (pass) | +2.810 mm (pass) |
| 004 duct | −0.760 mm (fail) | +0.107 mm (pass) |
| 004 artery | +1.074 mm (pass) | +1.941 mm (pass) |
| **Fitted targets passing** | **3/4** | **4/4** |

**Historical fixture [`ffee2b9`](https://github.com/changxlu/nychackathon/commit/ffee2b904f1d0d367354ca3eb38b1cf09a3a2db8) — conservative sweep including fitted planes.**

| Target | Fixed 12.500 mm: per-side reserve | Shared 11.633 mm: per-side reserve |
|---|---:|---:|
| 001 duct | +1.100 mm (pass) | +1.967 mm (pass) |
| 001 artery | +1.943 mm (pass) | +2.810 mm (pass) |
| 004 duct | −0.760 mm (fail) | +0.107 mm (pass) |
| 004 artery | −6.993 mm (fail) | −6.126 mm (fail) |
| **Fitted targets passing** | **2/4** | **3/4** |

The 11.633 mm center lies in the 10.5–14.5 mm band; its disk is not confined to that band. The independent 8.073 mm total band opening and the historical acceptance gate are unchanged. [Inventory with both optional layers](../TOOL_SPEC.md): **88,516 / 90,783** newer; **87,816 / 89,686** in the earlier composition (001 / 004). Five GLB archives unchanged. [Fixed-station replay](verification/snapshot-64de7da/CURRENT_CASE_REPLAY.md) · [Shared-center witness](verification/snapshot-64de7da/BLADE_CENTER_WITNESS.md) · [Fixed-station numbers](verification/snapshot-64de7da/measurements.json) · [Both pin/center comparisons](verification/snapshot-64de7da/blade-center-witness.json) · [Case replay program](verification/snapshot-64de7da/replay.py) · [Blade-center program](verification/snapshot-64de7da/blade_center_witness.py).

### Original `ffee2b9` fixed-station review (unchanged)

**Do not merge or enable in Unity.** At the agreed pin, all four authored-transverse tubes fit when open. The stricter fitted-plane finite-envelope test **fails on the case_004 duct (−0.760 mm) and artery (−6.993 mm)**. The artery also fails the band-width test (−4.018 mm): that plane crosses the same curved tube twice. The combined 12.090 mm span is not its diameter. [Case evidence](evidence/cases/CASE_REPORT.md) · [hard-fail status](evidence/checkpoint/review-disposition.json).

**Revision boundary.** These counts and margins belong to [the agreed parent](https://github.com/changxlu/nychackathon/commit/ffee2b904f1d0d367354ca3eb38b1cf09a3a2db8), not moving main. After the pin, [PR #135’s merge](https://github.com/changxlu/nychackathon/commit/7a53d4e0b0b7ef15d08aa10d0f5d77575fe7c5ca) changed the case_004 artery, added dissection meshes and centerlines, and appended to COMMUNICATION. Preserve upstream work. Before any integration, recount and re-sweep the actual target revision, resolve COMMUNICATION append-only, and repeat Unity checks. This draft intentionally does **not** rebase, modify any case, or claim new-main fit.

## Pickup

@A-devin: all five single-member ZIPs are in **this folder**, ordinary Git blobs. Verify both hashes in [MANIFEST.json](MANIFEST.json), then extract each member to its indicated path in a **disposable** checkout. Leave frozen full grasper/clip assets, their original profiles and optional skins unchanged. [Canonical scissors sidecars and companion](../scissors/README.md) · [B-William handoff](../scissors/companion/START_HERE_B-William.md) · [portable verification/rebuild](evidence/checkpoint/PICKUP.md). Loose scissors frames/profile pickup copies here are byte-identical to the canonical files. Build the standard companion ZIP outside the checkout with `python assets/instruments/lod-scissors-checkpoint/assemble_companion.py . <external-output.zip>` from its root. The proxy is not a render tier or an active cut trigger. Use exactly one visual tier per tool instance.

| Role (one root member per ZIP) | Intended extracted path | Triangles | Reachable primitives | Khronos errors / warnings / infos / hints |
|---|---|---:|---:|---|
| [grasper_closed_lod.glb.zip](grasper_closed_lod.glb.zip) | `assets/instruments/grasper/grasper_closed_lod.glb` | 2,498 | 5 | [0 / 0 / 5 / 0](qa/khronos/grasper_closed_lod.glb.json) |
| [clip_applier_lod.glb.zip](clip_applier_lod.glb.zip) | `assets/instruments/clip_applier/clip_applier_lod.glb` | 2,498 | 6 | [0 / 0 / 0 / 0](qa/khronos/clip_applier_lod.glb.json) |
| [scissors.glb.zip](scissors.glb.zip) | `assets/instruments/scissors/scissors.glb` | 5,752 | 5 | [0 / 0 / 0 / 0](qa/khronos/scissors.glb.json) |
| [scissors_lod.glb.zip](scissors_lod.glb.zip) | `assets/instruments/scissors/scissors_lod.glb` | 2,490 | 5 | [0 / 0 / 0 / 0](qa/khronos/scissors_lod.glb.json) |
| [proxy_reference.glb.zip](proxy_reference.glb.zip) | `assets/instruments/scissors/companion/proxy_reference.glb` | 972 | 45 | [0 / 0 / 0 / 0](qa/khronos/proxy_reference.glb.json) |

The grasper’s five `NODE_EMPTY` infos are the unchanged `shaft_axis_origin`, `hinge_center`, `tip_ref_closed`, `left_contact_ref` and `right_contact_ref` datums. No suppressed issue; all other models have zero findings. Five / six reachable visual primitives per tree are not Unity draw-call measurements. All Khronos reports are from the exact separately extracted bytes using [official validator 2.0.0-dev.3.10](https://github.com/KhronosGroup/glTF-Validator).

## Verified offline

| Opening `j` | Grasper left/right +X; max over 15 views | Loaded clip left/right +X; `Formed`; max over 15 views | Scissors left/right +X; six-view sampled max / certified upper bound |
|---|---|---|---|
| Closed 0 | 0° / 0°; 0.633810 mm | +7.5° / −7.5°; 1; 0.326279 mm | 0° / 0°; 0.523143 / 0.543143 mm |
| Half 0.5 | +12.5° / −12.5°; 0.633810 mm | +3.75° / −3.75°; 0.5; 0.326279 mm | −11° / +11°; 0.523143 / 0.543143 mm |
| Open 1 | +25° / −25°; 0.633810 mm | 0° / 0°; 0; 0.326279 mm | −22° / +22°; 0.523143 / 0.543143 mm |

- **Grasper / loaded clip:** [15-view proof and directions](evidence/lod/reports/silhouette.json), [decoder/working-end checks](evidence/checkpoint/lod-release-gates.json). Bidirectional complete contours, holes included. At **each** pose the guarded intervals are **[0.633809880, 0.633810081] mm** grasper (−1,2,1), **[0.326279099, 0.326279300] mm** clip (1,0,−1). Both full→LOD winners lie on stationary handles. Exact rational planar winding; ≤2×10⁻⁸ mm directed numerical interval plus ±10⁻⁷ mm guard; limits 0.65 and 0.35 mm. Each grasper jaw retains 260 terminal-cap and 60 inward-face triangles (overlapping sets; visual ordinals changed). Both complete 334-triangle clip jaws and 152-triangle loaded clip with `Formed` position/normal deltas are byte-identical on all relevant streams. Grasper contact ordinals belong to its canonical proxy, not the LOD.
- **Scissors:** [six-view proof and directions](../scissors/companion/geometry/silhouette-results.json), [independent release gate](qa/scissors-release.json). Posed full and LOD contours include holes. Numerical grid 10⁻⁷ mm; point-to-segment boundary samples ≤0.040 mm apart, so the 1-Lipschitz bound adds **0.020 mm**. **0.523142597 mm** is the estimate; **0.543142597 mm** is the conservative certificate for those six snapped projections. Blade positions/normals/indices are identical; only rigid parts were reduced. None of these metrics certifies all camera views, all tissue contacts or shading.

### Free blade slot

Shaft +Z is distal; all distances are millimetres, hinge origin Z=330 mm. Taking the lowest upper-blade Y minus the highest lower-blade Y over all full-thickness triangles, clamp negative signed bypass overlap to zero. Extrema in a band may occur at different axial positions. This is not tip-to-tip distance. Both visual tiers reproduce the [606-row pose table](../scissors/companion/geometry/pose_gaps.csv) (101 poses × six stations/bands); [frame/region definition](../scissors/blade-interface.json).

| `j` | Per-blade opening | Included angle | At +12.5 mm | Across +10.5 to +14.5 mm |
|---:|---:|---:|---:|---:|
| 0 | 0° | 0° | 0.000 | 0.000 |
| .25 | 5.5° | 11° | 1.998 | 1.274 |
| .50 | 11° | 22° | 4.463 | 3.624 |
| .75 | 16.5° | 33° | 7.016 | 5.781 |
| 1 | 22° | 44° | 9.772 | 8.073 |

At full opening the usable centered YZ disk radius is 3.250481 mm, limited by the distal common active-Z endpoint. Each finite cutting land is clipped on its named visual jaw: two active, two passive back labels and 41 optional passive convex solids. Moving the proxy carrier a second time would double-apply the hinge offset. See [finite regions](../scissors/companion/scissors_contact_reference.json), [proxy map](../scissors/companion/proxy_spec.json) and [registration](../scissors/companion/scissors_frames.json).

### Four case/target results on the pin

Both tests cover the full [0,1] tube. **Band margin** is total linear clearance: free +Y band width minus maximum transverse breadth. **Finite reserve** is per-side *radial* clearance: usable centered disk radius minus required section radius. It is not half the band margin. Zero is tangency. The fitted-plane test includes every loop, not just the loop containing the cut station. [Raw finished margins](evidence/cases/finished-margins.json) · [complete section and centered-disk method](evidence/cases/CASE_REPORT.md).

| Case / target | Authored band total | Authored finite reserve | Including fitted planes: band total | Including fitted planes: finite reserve | Fitted envelope |
|---|---:|---:|---:|---:|---|
| case_001/cystic_duct | +4.069 mm | +1.244 mm | +4.022 mm | +1.100 mm | **PASS** |
| case_001/cystic_artery | +5.572 mm | +1.998 mm | +5.563 mm | +1.943 mm | **PASS** |
| case_004/cystic_duct | +4.061 mm | +1.233 mm | +2.270 mm | -0.760 mm | **FAIL** |
| case_004/cystic_artery | +5.570 mm | +1.996 mm | -4.018 mm | -6.993 mm | **FAIL** |

### Scene cost and rollback

On the pinned fixtures the four visual instances cost 2×2,498 + 2,498 + 2,490 = **9,984 triangles**. Base / total / distance to 100,000: **case_001 77,832 / 87,816 / 12,184; case_004 79,702 / 89,686 / 10,314**. Includes structures, display body, room and table; proxy excluded. The older 99,638 case_004 total is explained by the [2,800→880 triangle table reduction](https://github.com/changxlu/nychackathon/commit/e018c7f107bb1e3e76ec159002f3dc57a00d4aa5), not by anatomy drift between *those two* earlier snapshots. Pinned case_004 with two frozen full graspers is 97,718. This reconciliation predates #135. [Historical byte evidence](evidence/cases/historical-reconciliation.json) · [pinned budget](../TOOL_SPEC.md).

For rollback, leave this draft unmerged and use the unmodified full visuals from [the exact baseline](https://github.com/changxlu/nychackathon/commit/ffee2b904f1d0d367354ca3eb38b1cf09a3a2db8). No tracked full instrument was replaced and no LOD is automatically selected. [Comparison hashes and scope](qa/rollback.json). [Studio v2.1 / #110](https://github.com/changxlu/nychackathon/pull/110) remains frozen; no changes to its skins or review thread.

## Untested in Unity

@B-William: Unity import, scale and handedness, loaded `Formed`, jaw drivers, active/contact bindings, collision events, scoring, performance and XR remain untested. No runtime cut/clinical suitability claim. Do not treat this draft or the authored-only pass as runtime acceptance; do not merge. Tasks **3 (clip fixes), 4 (ports/starts/approach), 6 (cautery)** were not started.
