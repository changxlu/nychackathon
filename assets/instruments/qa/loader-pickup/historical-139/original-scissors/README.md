**Combined draft review:** [actual ZIP folder, failed case_004 fitted-plane check, rollback and manifest](../lod-scissors-checkpoint/README.md). The original receipt below describes the standalone pickup; on this branch use the five ZIPs in the sibling checkpoint folder and its `assemble_companion.py`. Source-side `package.py` rebuilds the optional standalone layout, not this branch layout.

# Scissors checkpoint · staged, not integrated

**For B-William:** start in `companion/START_HERE_B-William.md`. **For A-devin:** install just one visual tier per instrument. This is a geometry-only checkpoint for the medical-education simulator. No repository writes, LFS upload, `/unity` edits, case edits, clip/hook changes or changes to the [frozen Studio PR](https://github.com/changxlu/nychackathon/pull/110).

| Single-member transfer ZIP | Intended path after extraction | Triangles | SHA-256 of the unwrapped file |
|---|---|---:|---|
| `scissors.glb.zip` | `assets/instruments/scissors/scissors.glb` | **5,752** | `f862a747ae9c7b9088bdabc75c95bc7f2d3b3e8f38e4eb8e4832119ad7f0270f` |
| `scissors_lod.glb.zip` | `assets/instruments/scissors/scissors_lod.glb` | **2,490** | `430acce59dd99e6daf6a0a13dde8230a7ea5096be84a09291c721a2f71907d31` |
| `proxy_reference.glb.zip` | `assets/instruments/scissors/companion/proxy_reference.glb` | **972**, debugging only | `fdd1f62d65ed0c1877b85cf6f424b32c8bb27eff9fb37b0a5cd99f7913ed35ee` |

Place `frames.json` and `physics_profile.json` by the two unwrapped visual files. Keep the companion layout intact. Local unwrapped build outputs are in `models/` and `companion/`, distinct from the repeated-GLB-free transport ZIP. The script `source/restore_companion.py` assembles the standard companion ZIP directly from the centrally packed proxy plus loose companion members, with manifest verification. No binary appears twice in the outer bundle. This follows the [tool contract](https://github.com/changxlu/nychackathon/blob/ffee2b904f1d0d367354ca3eb38b1cf09a3a2db8/assets/instruments/TOOL_SPEC.md).

## What changed, what stayed fixed

The [pinned optional finish ZIP](https://github.com/changxlu/nychackathon/blob/ffee2b904f1d0d367354ca3eb38b1cf09a3a2db8/assets/instruments/optional-visuals/laparoscopic-instrument-finishes-v1.zip) contains the predecessor under `laparoscopic-instrument-finishes-v1/models/scissors.glb`; `evidence/source-lineage.json` verifies its 15 geometry accessor payloads and six nodes are identical to the earlier unskinned prototype. The archive was not changed and no finish, UV or Studio skin was used. The prior component names `scissors_root`, `scissors_shaft`, `scissors_hinge`, `scissors_handle`, child order, pin location, blade meshes and opening signs are preserved. The only two renamed nodes are `scissors_upper_blade`→`scissors_jaw_left` and `scissors_lower_blade`→`scissors_jaw_right`, to adopt the [pinned production interface](https://github.com/changxlu/nychackathon/blob/ffee2b904f1d0d367354ca3eb38b1cf09a3a2db8/assets/instruments/TOOL_SPEC.md). Full rest changes from 10° per blade to identity closed; old pose at `j=10/22`. Fixed pin radius reduces 0.021601 mm or less; a ≤0.004151 mm handle cap correction removes two source tessellation overlaps. All five full triangle counts are unchanged.

| Visual part | Full | LOD | Treatment |
|---|---:|---:|---|
| Upper / left jaw | 516 | 516 | All vertex positions, normals and indices identical |
| Lower / right jaw | 496 | 496 | All vertex positions, normals and indices identical |
| Shaft and fork | 764 | 542 | Tolerance reduction, retain slot and bores |
| Pin | 176 | 76 | Simplified fixed pin; source transverse length retained |
| Handle | 3,800 | 860 | Quadric reduction; both ring openings retained |

The complete model has six nodes and five opaque single-sided PBR primitives; those are not measured Unity draw calls. The proximal handle alone provides 2,940 of the 3,262 triangle savings. No automatic LOD controller is installed. 

## Verified in exported geometry

- Same full/LOD hierarchy, translations and frames at unit scale, root at shaft-handle junction; both moving origins `(0,0,0.330)` m. Closed / half / fully open: upper `0/−11/−22°`, lower `0/+11/+22°` about local +X. Poses and mirrored-grip/tip transform checks are in the companion.
- Two finite active lands and two explicitly passive blade backs map to visual parent triangles. Forty-one optional convex gross pieces are passive, including both blades’ cores. A label does not become a collider or action. Full and LOD clear openings measured from the complete offset solids are **0.000 / 3.624 / 8.073 mm** across Z=10.5–14.5 mm distal to the pin; values at center station Z=12.5 mm are **0.000 / 4.463 / 9.772 mm**. See `blade-interface.json`, the 606-row `pose_gaps.csv`, and the edge illustration.
- At the 101 sample poses, 3,030 carrier-pair rows for full/LOD/reference: **zero positive intersection volume**. The +X bypass gap stays 0.060 mm; for the continuous *visual* stroke only, the moving-to-fixed lower bound is 0.023839 mm. No inference about tissue contact or physics material coefficients.
- Full→LOD/LOD→full closest continuous-boundary distances; six orthographic directions; closed, half and open: worst observed **0.523143 mm**, upper bound **0.543143 mm** in *each* pose, on the rear handle. Measured-coordinate grids and tolerances are in `companion/geometry/silhouette-results.json`. Both blade meshes exactly coincide at all poses. No claim about arbitrary views, surface shading or runtime draw costs.
- Official [Khronos validator](https://github.com/KhronosGroup/glTF-Validator) **0 errors / 0 warnings / 0 infos / 0 hints** on each of full, LOD and proxy. The SHA-bound reports are in `companion/collision-qa/`. Rebuild commands: `REBUILD.md`.

## Reading the separate case check

The broader checkpoint's `finished-margins.json` compares all four case targets against these exact full/LOD hashes. On the authored transverse tube sections the band-width total margins, in **case_001 duct / artery then case_004 duct / artery** order, are **+4.069 / +5.572 / +4.061 / +5.570 mm**. Its conservative finite-disk **per-side** reserves are **+1.244 / +1.998 / +1.233 / +1.996 mm**. A universal orientation-independent fit is **not** established: under the separate fitted-normal stress test, case_004 duct and artery finite-disk reserves are **−0.760 / −6.993 mm**, and the case_004 artery total band-width margin is **−4.018 mm**. The case check owns its mesh cross-sections, frame definitions and precision; this is not placement advice. See the pinned [tube-construction model](https://github.com/changxlu/nychackathon/blob/ffee2b904f1d0d367354ca3eb38b1cf09a3a2db8/pipeline/model_cystic.py#L26-L71) and [runtime helper-line fitting method](https://github.com/changxlu/nychackathon/blob/ffee2b904f1d0d367354ca3eb38b1cf09a3a2db8/unity/Assets/Scripts/Runtime/Chole/TubeModel.cs#L135-L195) for the distinction. No case file was produced or modified in this scissors package.

## Not verified in Unity

Binding/import orientation, active-region evaluation, actual cut behavior or `divide_duct`/`divide_artery` progression, external collision response, telemetry, scoring, frame time, XR and device calibration. The [existing procedural Scissors class](https://github.com/changxlu/nychackathon/blob/ffee2b904f1d0d367354ca3eb38b1cf09a3a2db8/unity/Assets/Scripts/Runtime/Instruments/Scissors.cs) remains untouched; a new GLB or JSON does not replace its current nearest-sphere query. No clinical or physical instrument validation.
