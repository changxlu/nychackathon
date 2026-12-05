# Four-tool loader pickup

**Use [#147](https://github.com/changxlu/nychackathon/pull/147) for the maintained scissors.** Devin promotes the four canonical full visuals; the regular-Git review alone intentionally lacks their raw bytes. Chang makes no LFS upload. Preserve [#139](https://github.com/changxlu/nychackathon/pull/139) with retrievable rollback evidence before retirement; [#144](https://github.com/changxlu/nychackathon/pull/144) remains the hook donor and [#110](https://github.com/changxlu/nychackathon/pull/110) stays inactive. The ZIP never writes to GitHub.

**Case status:** the fixtures use acceptance `e21b5d9`. [Main `1a3191f2`](https://github.com/changxlu/nychackathon/commit/1a3191f2f9a827593aa061f896d4e989dba5c05e) now changes both cases. None of the four poses is a current-main clearance or gameplay pass.

**Review guides:** [Stock descriptors and proxies](qa/loader-pickup/specs/SPEC_ACCEPTANCE.md) · [Scissors acceptance and four poses](scissors/qa/loader_pickup/BLADES_ACCEPTANCE.md) · [Action measurements and stock limits](qa/loader-pickup/actions/ACCEPTANCE.md) · [Checked case-by-case reconciliation](qa/loader-pickup/case-reconciliation.json) · [Cold verification instructions](qa/loader-pickup/README.md). All three author receipts are preserved verbatim; references in the original blade replay to frame/profile bytes apply to its isolated owner bundle, not the merged action roots.

| State | What the reader actually has |
|---|---|
| Exact #147 checkout alone | Original #147 scissors source and sidecars; no four-tool integration. |
| #147 + reviewed regular-Git delta, no binary hydration | Four explicit descriptors / five instance IDs, **zero loaded slots**. Stock scan reported one frozen-grasper pointer and three missing canonical visuals; no inference. A second pre-existing pointer is the nested grasper reference proxy. No new LFS pointers. |
| Same metadata + verified external payload | Four loose primary visuals, four nested LODs, four nested authoring proxy visuals, original clip source and optional baked grasper; all 14 hash verified. Five explicit slots loaded using compiled stock C# sources with a shim. **Not Unity/glTFast/PhysX.** |

## Every participating GLB

Paths in the table are **relative to `assets/instruments/`**, case-sensitive. “Reference proxy” means the original **GLB for authoring/inspection**, not a stock collision file. The only four loader-selected visuals are the rows marked **runtime full**. LOD is optional *render only*: an external selector exchanges tiers rather than instantiating both. Never infer new contact face IDs from a reduced mesh. In particular, #144's full visual SHA governs active electrode face identity.

| Destination | Role | Bytes | SHA-256 |
|---|---|---:|---|
| `clip_applier/clip_applier_loader.glb` | **runtime full** | 164,224 | `6ed9b86e047492de38d3901625a9043c4a4ba42d2048b1a3837dc920f155acfa` |
| `clip_applier/companion/proxy_reference.glb` | reference proxy | 19,632 | `bb10c7caa2aa78fc79b0f1de7b97b3cf7ebf7dce03f0be047294387ea6f3baee` |
| `clip_applier/lod/clip_applier_lod.glb` | render LOD | 81,928 | `dc1de99c9768687e19aa34a80bc246f9b80e4d7d0ee0210bc42257b652ff7d66` |
| `clip_applier/reference/clip_applier.glb` | unmodified physical source | 164,144 | `7fa6c49bf0c430ec24d50fabdc72cac9dbc2a776a47b82979679977ad011b9b5` |
| `grasper/alternates/grasper_animated.glb` | optional baked animation | 198,328 | `99b1452c74a25bff18eec8b6eb65b288510329f2a2f29beb26837f7b45fbdc5e` |
| `grasper/companion-v2/proxy_reference.glb` | reference proxy | 23,300 | `f0a0b3f3de877d22a7aa417237e643739b467171c2af7b3741c6a3a12602ce0d` |
| `grasper/grasper_closed.glb` | **runtime full** | 195,484 | `742323c70b0350ac61045e561854599f7ca0724a432688e70e6b00025bbc195e` |
| `grasper/lod/grasper_closed_lod.glb` | render LOD | 50,452 | `17f9238e82a254c88e41e828e2489c08c5f0f86e6d36e7af2a4001b491a6f6f5` |
| `hook/companion/proxy_reference.glb` | reference proxy | 28,996 | `47508479f7e51f2c0da7e166ff3e19fe90a3bfa5e039a9017ba34de4a821a3f7` |
| `hook/hook.glb` | **runtime full** | 166,924 | `7b47ea4c072eca259ae7d6bf1fef5c3a02a370ef9d04b8638804702bb410ee85` |
| `hook/lod/hook_lod.glb` | render LOD | 57,600 | `3b633c50a722291a34cca67e80562f5c72ca10a3ec266ac7e1b4db395e3c4e59` |
| `scissors/companion/proxy_reference.glb` | reference proxy | 61,160 | `174b9f325c1e050aef0eed17f6b6153fd1c7cf5d9f429cdeec8ffefbee60dec7` |
| `scissors/lod/scissors_lod.glb` | render LOD | 95,484 | `c73c1f54d28f44d52c1797bbc3f5875ed60cd9b6ba3fe9d35f566085bd2efcb7` |
| `scissors/scissors.glb` | **runtime full** | 168,588 | `cb07db253de5092560ab8da08990a166f0a64d0ca382c1f09224e939a725f6c1` |

Full/LOD visible triangles: grasper **9,008/2,498**; clip **5,586/2,498** (stock counts 5,434 MeshFilter triangles, excluding the 152-triangle morph renderer); hook **7,968/2,496**; scissors **6,276/2,498**. Both grasper instances share the same frozen full file. Khronos glTF Validator 2.0.0-dev.3.10: **14 files, zero errors, zero warnings**; informational markers/hints are retained in the report. In separate disposable fixtures, all four exact LODs resolved all explicit tip, jaw, tint and per-body proxy parents in the unmodified stock code: five slots, 207 proxy parent checks, zero warnings/problems. The historical unmarked #139 clip LOD was rejected on the missing closed-tip node; the marked render version (all BIN bytes preserved) passed. No alternate descriptor was installed. All 137 negative publication tests also rejected as expected. Closed→half→open→closed numeric comparison found identical full/LOD named-node transforms and parents in all four tools. Hook preserves all 1,792 original electrode triangles, indexed geometry, 640 eligible face ordinals and the rigid tip; its handle, shaft and insulated neck were simplified.

## Directory policy and stock acceptance

The [pinned ToolSpec](https://raw.githubusercontent.com/changxlu/nychackathon/e21b5d95a5b56d4ba3bc5237fa20c300ad6312ea/unity/Assets/Scripts/Runtime/Instruments/ToolSpec.cs) scans loose instrument-root GLBs and non-dot immediate tool directories. A valid explicit `tool.json` chooses one visual even if an extra loose GLB is present; without it, basename inference and duplicate-ID claims can change results. Our stricter pickup forbids second loose GLBs. Use `tool/lod/`, `tool/alternates/`, `tool/reference/` and `tool/companion[-v2]/`, **never** an extra scanned top-level tool directory. All four descriptors explicitly resolve `loader-v2/contact_reference.json`—one directory level deep, within the two-level fallback search. History's similarly suffixed contact documents stay in their authored companions, never implicitly selected. The [stock loader](https://raw.githubusercontent.com/changxlu/nychackathon/e21b5d95a5b56d4ba3bc5237fa20c300ad6312ea/unity/Assets/Scripts/Runtime/Instruments/ToolModelLoader.cs) distinguishes the 0.01–1.50 m extent range and 5 mm distal-tip tolerance from the **warning only** threshold above 30,000 triangles. It does not validate a clinically correct physical unit by looking at metadata alone. The [host notes](https://raw.githubusercontent.com/changxlu/nychackathon/e21b5d95a5b56d4ba3bc5237fa20c300ad6312ea/unity/docs/instruments/grasper-model-hook.md) describe a separate runtime integration.

| Tool | Fixed loader mount | Left/right angles (closed → open) | `tool.json` SHA-256 | `loader-v2/contact_reference.json` SHA-256 |
|---|---|---|---|---|
| `grasper` | `tip_ref_closed` | 0/0 → +25/−25° | `5aa906e7d67c82e0dea004cc596151fb8d5fd796d34ebc494ca9a003429be809` | `b3796907859d0dd52921fc3cf91206f06666372d0570c625d446e39e67888a14` |
| `scissors` | `scissors_closed_tip_ref` | 0/0 → −22/+22° | `3b5c2badb79256bd04d1a1cbaaf940ae0dbf712c723fe3b363076d167cbae281` | `707dae12ed18b8f32a0f87503ba3ca9d1982e3ac194ad494e1b12c59f5963d1b` |
| `clip_applier` | `clip_applier_tip_ref_closed` | +7.5/−7.5 → 0/0° (open file pose) | `4f74c39b6d89e52cb6d39eaa24e7b37edd51654c453bff77e982a300ba8ba6b0` | `c3228ab972a96d8c08900d7a0adc985d2b9e7dea368a568872dc3507b9b65c04` |
| `hook` | `hook_active_tip` | No joints | `0eb72eb4782f9a33c1bdc24047459f408d75f54c3d700b0cf6f3180292e808ca` | `67e8f350f9ca9c0c87deae9f97ec258dfcf51d8f2f1c1fc70df0c32c20bae99f` |

The scissors loader mount is the existing **fixed virtual axial datum**. Its physical blade tip is moving and drifts 8.887 mm at full open; the cutting datum is not the mount. The unmodified clips had no suitable loader node: add one *fixed* marker to the preserved exact visual/LOD at a distinct primary path/hash; unchanged BIN chunks and original node maps are verified. The clip's open-file distal extent sits 0.354 mm proximal to the closed reach datum, within the stock tolerance. The original jaw/morph, semantic companion and physical face maps still refer to the original source SHA. Adapter counts: grasper 11 per instance, clip 15, hook 30, scissors 140 (bored clevis sectors, **not** 140 cutting regions). Whether that collider count meets the frame budget on hardware remains open.

## Immutable rollback and auxiliary companions

**Never unpack rollback into `assets/instruments/`.** The historical [#139 checkpoint](https://github.com/changxlu/nychackathon/pull/139) used different scissors. Our independent replay passed evidence integrity and intentionally failed the required case_004 duct/artery fitted-plane runtime gate (exit 3). Keep the useful original grasper/clip LOD evidence, but no historical scissors descriptor is active. The ZIP contains the two original instrument trees and original TOOL_SPEC (125 exact Git blobs) plus rollback metadata; all five user-archive transport members matched their original bytes. A local copy is not the required durable, independent transfer prior to closing #139.

Rollback file: `rollback/PR139-d100689-assets-evidence.zip`; SHA-256 `9c11212939328a0266dbef204edf8e5dd796c0024adb985aa9b538f597b813d2`. Original user transport archive, retained by Chang: `f0cab6a880d829138f4f427d2b423f31b62f16d5a3a3a612a4ec91d1adb2cb93`.

| Relative location within rollback archive (archive!member) | Original raw SHA-256 |
|---|---|
| `assets/instruments/lod-scissors-checkpoint/clip_applier_lod.glb.zip!clip_applier_lod.glb` | `3bfdf3215ce00dba778900b590578387c81b8b8872149a1f80cf1b5bacb986f8` |
| `assets/instruments/lod-scissors-checkpoint/grasper_closed_lod.glb.zip!grasper_closed_lod.glb` | `17f9238e82a254c88e41e828e2489c08c5f0f86e6d36e7af2a4001b491a6f6f5` |
| `assets/instruments/lod-scissors-checkpoint/scissors.glb.zip!scissors.glb` | `f862a747ae9c7b9088bdabc75c95bc7f2d3b3e8f38e4eb8e4832119ad7f0270f` |
| `assets/instruments/lod-scissors-checkpoint/scissors_lod.glb.zip!scissors_lod.glb` | `430acce59dd99e6daf6a0a13dde8230a7ea5096be84a09291c721a2f71907d31` |
| `assets/instruments/lod-scissors-checkpoint/proxy_reference.glb.zip!proxy_reference.glb` | `fdd1f62d65ed0c1877b85cf6f424b32c8bb27eff9fb37b0a5cd99f7913ed35ee` |

**Original companion assets:** these archives keep original donor metadata; never expand them over newer root frames. Their proxy GLB members are identical to the corresponding live nested reference proxy, not extra selectable visuals.

- `assets/instruments/hook/hook-companion.zip` — `1d742cdcf3aa05f31322a1b9db9195f424b349760de1583a9160168a528a9bbf`.
- `assets/instruments/scissors/scissors-companion.zip` — `14eea37d1bc483940071e4b07e6fc9195d255456d29e0c04433c9a4958d8e4a6`.
- `assets/instruments/hook/companion/verification/inspection.png` — `b168b450cdb01edbb863c3ab83f281cfeb8b94c9c8c787eb58d2b6f94af7146b`.

## Safe pickup and operating ownership

1. **Chang / Devin:** independently verify the transfer ZIP SHA against the separate receipt, extract **outside any checkout**, then verify every extracted member: `sha256sum -c ARCHIVE_SHA256SUMS.txt`. Use Python 3.9+ and a normal git repository containing the immutable #147 commit below. No LFS or network access is needed by our tools. The ZIP's `README.md` gives the exact cold-stage commands.
2. **Regular Git review:** use `review_tree.py` with the exact #147 base and reviewed overlay; it writes ordinary objects using a separate temporary index, never changes a branch or checkout, and refuses different donor bytes. `review.patch` is the exact review delta. The frozen path and regular-Git pointer blob `0f7cc4694d3f502554e2f76973dbe8128091428d` remain identical. The source pins have **no** loose tracked `grasper_animated.glb` or `clip_applier.glb` (originals arrive in ordinary `.glb.zip`s); if a later **reviewed** Git tree has either verified existing pointer, the guarded relocation reuses its exact mode/blob at the nested destination. It never manufactures a pointer. In a working folder an existing loose raw copy is removed *only* after both SHA and destination are verified. Unknown additions or changed bytes stop the operation.
3. **Inspect both states:** `stage_pickup.py DEST --audit-raw` is a diagnostic, **not a success claim about binaries**. Run `stage_pickup.py DEST`, repeat with `--verify-only`, then `check_tools.py` and `check_poses.py`; on .NET 8 run `run_stock.py` against the real materialized bytes. No edits to `/unity`, case assets or Studio. This packet's review metadata is a checkpoint; any later owner revisions must be SHA-guarded, reconciled once, and rechecked; do not drop alternate roots beside it.
4. **Publication and role boundaries:** the regular-Git review and the transferable physical GLBs are different layers. Only Chang handles publication/coordination and donor disposition. A live PR can carry the final download and immutable rollback links. The designated durable historical location is `assets/instruments/qa/loader-pickup/historical-139/original/` (verbatim #139 `lod-scissors-checkpoint` tree), with the original #139 scissors tree and spec in sibling archive locations. Those supplementary Git-only additions are outside the local hydration hash gate. Never install that history as an active tool folder. Preserve the frozen grasper, Studio, all cases and `/unity`.

**Case assessment at the acceptance pin.** On all four pinned targets the named moving edges intersected the intended mesh with clearance to the opposite tube at a fixed root (full and matching LOD). The *stock gameplay scissors sphere* misses its intended capsule at each of those same four poses. Do not label these as runtime cut/scoring passes, or extrapolate to a different case mesh. Regular-Git review captures blade-owned cutting frames plus the action owner’s separately SHA-guarded additive `action_geometry` on all four roots. Original donor companions remain unchanged. See `qa/loader-pickup/actions/` for the exact accepted input cohort. The original acceptance anatomy does not yield a guarded physical two-clip-plus-cut pass on case_004 duct; do not turn the separate blade pose into a clip or event pass.

**Open/untested:** actual Unity/Play Mode, glTFast import/morph routing, PhysX cooking/performance/contact, runtime scoring, tissue interaction, cache/LFS remote availability and gameplay replay. Fixed geometry or a JSON proxy accepted by a shim is not evidence of any of those. Verify against current team-owned gameplay before promotion. Step 6 remains gated: no standalone 5 mm or 11 mm port, per-case port placements or Maryland model found in the inventory through [PR 151](https://github.com/changxlu/nychackathon/pull/151) (290 refs / 159 distinct heads / 16 ordinary archive blobs). Existing procedural classes are not completed external assets; no model built here. Unpushed or unregistered work cannot be excluded.

**Source pins:** [main acceptance e21b5d9](https://github.com/changxlu/nychackathon/commit/e21b5d95a5b56d4ba3bc5237fa20c300ad6312ea); [#139 d1006894](https://github.com/changxlu/nychackathon/pull/139); [#144 e1c85672](https://github.com/changxlu/nychackathon/pull/144); [#147 b27de44c](https://github.com/changxlu/nychackathon/pull/147). The review tree is rooted directly in #147 `b27de44ca0d016393e5ab42699399162446a753b`.

## Case pin versus observed main

**The four geometric case fixtures are historical, not current-main acceptance.** As of 2026-12-05 08:29:38 UTC, [observed main 1a3191f2](https://github.com/changxlu/nychackathon/commit/1a3191f2f9a827593aa061f896d4e989dba5c05e) contains [merged PR #151](https://github.com/changxlu/nychackathon/pull/151) (case_004 target reroute, fat and playback targets) and [#152](https://github.com/changxlu/nychackathon/pull/152) (new common hepatic duct and right hepatic artery structures, trimmed CBD, updated manifests and centerlines in both cases). **Revalidate all four case fixtures, obstacle clearances, clip guards and probe predictions against both fresh case bundles; do not copy the old poses onto either current case.** The [object comparison](qa/loader-pickup/live-pin-vs-tip.json) records exact input Git IDs.

[PR #134](https://github.com/changxlu/nychackathon/pull/134) also changed grasper bite detection to a closing-jaw sweep: the original contact sphere alone no longer describes `critical_contact`. Separate [compiled-shim readback](qa/loader-pickup/tip-shim-summary.json) against the eleven stock source files at the observed tip gave identical full and low reports, five slots, no warnings/problems. That check did **not** exercise the new bite, current case anatomy or a Unity scene. [Stock acceptance](qa/loader-pickup/specs/SPEC_ACCEPTANCE.md) · [Blade tests](scissors/qa/loader_pickup/BLADES_ACCEPTANCE.md) · [Action tests](qa/loader-pickup/actions/ACCEPTANCE.md).

| Frozen target | Opposite tube clearance through scissors closure (lower bound, mm) | Stock scissors probe gap to intended capsule (mm; positive = misses) | Guarded two clips + cut after original fat is omitted |
|---|---:|---:|---|
| `case_001/cystic_duct` | 1.627 | +1.027 | Yes, static fixture only |
| `case_001/cystic_artery` | 4.161 | +1.699 | Yes, static fixture only |
| `case_004/cystic_duct` | 3.220 | +1.178 | **No**; unguarded witness is not admissible |
| `case_004/cystic_artery` | 1.864 | +1.698 | Yes, static fixture only |

No target had a certified full-envelope interval with the original fat intact. The independent archive replay reproduced all seven action tests, finite blade crossings and the three admissible clip examples. The guarded case_004 duct deficit is 2.004 mm on the certified interval; its relaxed first clip touches deleted triangle 159. No cut-station seed implies an accepted stock event. Full transforms, millimetre origins and signed axes are in the [blade fixtures](scissors/qa/loader_pickup/reports/case-poses.json); clip dimensions, end guards and shafts are in the [action measurements](qa/loader-pickup/actions/ACCEPTANCE.md).
