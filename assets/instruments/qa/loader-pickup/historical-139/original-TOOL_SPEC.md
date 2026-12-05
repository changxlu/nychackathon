# Instrument asset contract

For B-William and Devin. Use the [accepted grasper](https://github.com/changxlu/nychackathon/blob/005ee1f61af5ace7f665e88eb42f02e9efda2db1/assets/instruments/grasper/grasper_closed.glb) as the reference. This is the handoff contract for virtual instruments, not a specification for physical devices.

| Item | Rule and acceptance check |
|---|---|
| Units and axes | Author glTF 2.0 in **metres**, right-handed; **+Z distal, +Y up, +X transverse**. Put `<tool>_root` at the shaft centre at the handle junction. Import at `(1,1,1)`; let the importer convert handedness once. CAD/STL may use millimetres; convert exactly once. [Project spatial rules](https://github.com/changxlu/nychackathon/blob/005ee1f61af5ace7f665e88eb42f02e9efda2db1/AGENTS.md) |
| Names and pivots | Lowercase snake_case for authored nodes: `<tool>_root`, `<tool>_shaft`, `<tool>_handle`, and, where present, `<tool>_hinge`, `<tool>_jaw_left`, `<tool>_jaw_right`. Preserve named rigid parts. Each moving jaw is a sibling with its origin on the hinge pin; record its local axis, rest angle, signed limits and root-space pivot in metadata. Do not recenter, merge across a joint, or double-apply the hinge translation. Instance IDs are separate from node names. [Grasper paths and travel](https://github.com/changxlu/nychackathon/blob/fc1b5d9e0d22ee17271599a5fc1e53ba6f5d0aba/assets/instruments/grasper/companion-v2/geometry/METHODS.md) |
| Render budget | Use **9,008 visible triangles** as the full visual comparison budget. Every tool, including later tools, must also ship a separate selectable **≤2,500-triangle LOD** retaining node names, hierarchy, root, jaw pivots, frames and detailed working ends. Count all visible instance triangles; keep the entire scene **under 100,000**. Rendered primitives per pass are not measured Unity draw calls. [Checkpoint inventory](lod-scissors-checkpoint/MANIFEST.json) |
| Materials | Use the reference’s opaque, single-sided glTF metallic-roughness PBR and named part materials (`<part>_surface`); keep normals and factors, no textures required. Clip seats, grip patches and other active surfaces are finite *metadata* regions, not material colors or whole-collider flags. [Visual](https://github.com/changxlu/nychackathon/blob/005ee1f61af5ace7f665e88eb42f02e9efda2db1/assets/instruments/grasper/grasper_closed.glb) · [reference labels](https://github.com/changxlu/nychackathon/blob/fc1b5d9e0d22ee17271599a5fc1e53ba6f5d0aba/assets/instruments/grasper/companion-v2/geometry/METHODS.md) |
| Companion ZIP | Keep the visual separate. At ZIP root: `START_HERE_B-William.md`, `proxy_reference.glb`, `proxy_spec.json`, `<tool>_contact_reference.json`, `<tool>_frames.json`, `SHA256SUMS.txt`. Use `geometry/pose_gaps.csv` for moving jaws; keep verification, overlays and instructions alongside. Name the exact visual parent of each proxy; grip/active labels are not extra solid colliders. Store length fields in metres unless a column explicitly says `mm`; quaternions are local-to-root **XYZW**. Keep optional experiment folders tool-specific. [Accepted companion layout](https://github.com/changxlu/nychackathon/blob/fc1b5d9e0d22ee17271599a5fc1e53ba6f5d0aba/assets/instruments/grasper/companion-v2/START_HERE_B-William.md) |

**Reference exceptions.** The frozen grasper uses unprefixed datum names (`shaft_axis_origin`, `hinge_center`, `tip_ref_closed`, `left_contact_ref`, `right_contact_ref`); these are valid and must not be renamed. Its fixed `tip_ref_closed` measures closed reach, not tissue contact. The accepted v2 contact ZIP had no consolidated controller-grip or trocar frame, and the visual has neither node: this handoff adds those as sidecar frames only. The grasp/contact jaw signs and 0.330 m station are specific to this model, not universal dimensions. [Accepted grasper manifest](https://github.com/changxlu/nychackathon/blob/fc1b5d9e0d22ee17271599a5fc1e53ba6f5d0aba/assets/instruments/grasper/companion-v2/grasper_contact_reference.json)

## Low-detail checkpoint — pinned review fixture

Static default-scene triangles on [ffee2b9](https://github.com/changxlu/nychackathon/commit/ffee2b904f1d0d367354ca3eb38b1cf09a3a2db8): all manifest structures and the visible body, one room and one table. No proxy, hidden alternate tier or duplicate loaded clip. Not a live-main budget; [later cases changed](https://github.com/changxlu/nychackathon/commit/7a53d4e0b0b7ef15d08aa10d0f5d77575fe7c5ca).

| Fixture | Base | Two graspers | Loaded clip | Scissors | Total | Distance to 100,000 |
|---|---:|---:|---:|---:|---:|---:|
| case_001 | 77,832 | 2 × 2,498 | 2,498 | 2,490 | **87,816** | 12,184 |
| case_004 | 79,702 | 2 × 2,498 | 2,498 | 2,490 | **89,686** | 10,314 |

**Review-only.** These budgets do not establish runtime fit: the pin’s case_004 fitted-plane duct and artery finite-envelope tests failed. [Mathematical evidence and exact scope](lod-scissors-checkpoint/README.md).

## Additional snapshot: both optional dissection meshes at `64de7da`

The preceding table still describes `ffee2b9`. This separate [case and runtime snapshot](https://github.com/changxlu/nychackathon/commit/64de7dae8d29b2a7648f5bee1cd248928729036e) uses the **same four instrument LOD instances (9,984 triangles)**. Count all ten structures, the display body, one room, one table and the indicated optional meshes. “Both” is the conservative inventory; the pinned loader does not instantiate the two optional meshes. These are static, single-pass counts, not Unity frame measurements. [Inventory and visibility assumptions](lod-scissors-checkpoint/verification/snapshot-64de7da/CURRENT_CASE_REPLAY.md) · [per-mesh counts](lod-scissors-checkpoint/verification/snapshot-64de7da/measurements.json).

| `64de7da` fixture | Neither layer + tools | Fat only + tools | Plate only + tools | Base with both | Both + four tools | Distance to 100,000 (both) |
|---|---:|---:|---:|---:|---:|---:|
| case_001 | 87,816 | 88,272 | 88,060 | 78,532 | **88,516** | 11,484 |
| case_004 | 89,686 | 90,198 | 90,271 | 80,799 | **90,783** | 9,217 |

Budget headroom is not runtime acceptance. The [fixed 12.5 mm working-station replay](lod-scissors-checkpoint/verification/snapshot-64de7da/CURRENT_CASE_REPLAY.md) still finds a negative fitted-plane radial reserve on the case_004 duct. Untested in Unity.

### Scissors clearance at both blade centers

**At `64de7da`, all four active fitted targets pass at the shared 11.633 mm blade center; only three pass at the original 12.500 mm center.** The limiting newer duct reserve is **+0.107 mm** at the shared center versus **−0.760 mm** at the original center. Authored mesh-transverse targets pass 4/4 at both centers on both pins; the newer authored sidecar also passes 4/4 and is not the active fitted line.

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

Station distances are distal to the hinge. Values are **per-side radial reserve** at full opening, not total width. The 11.633 mm witness is a tool-selected projected disk, not a runtime/cut test. [Fixed-station replay](lod-scissors-checkpoint/verification/snapshot-64de7da/CURRENT_CASE_REPLAY.md) · [Shared-center witness](lod-scissors-checkpoint/verification/snapshot-64de7da/BLADE_CENTER_WITNESS.md) · [Fixed-station numbers](lod-scissors-checkpoint/verification/snapshot-64de7da/measurements.json) · [Both pin/center comparisons](lod-scissors-checkpoint/verification/snapshot-64de7da/blade-center-witness.json) · [Case replay program](lod-scissors-checkpoint/verification/snapshot-64de7da/replay.py) · [Blade-center program](lod-scissors-checkpoint/verification/snapshot-64de7da/blade_center_witness.py).
