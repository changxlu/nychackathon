# @B-William | Grasper collision & contact reference v2

**Current integration:** use the [four-tool pickup](../../PICKUP_STATUS.md); its root `tool.json`, `frames.json`, and `physics_profile.json` supersede the original authoring copies. Paths and unzip instructions below are historical; the physical SHA-qualified fixture remains available in the original ZIP. Never overwrite current loose files by expanding it over the pickup.

## @B-William / Devin — bind this asset, not the procedural stand-in

Keep `grasper_closed.glb` or the extracted `grasper_animated.glb` (never select both), **`frames.json` and `physics_profile.json` side by side** under `assets/instruments/grasper/`. Extract this companion ZIP to `companion-v2/`; for standalone downloads copy its two JSON files up one level. The [loose frames](frames.json) are the project layout with **mm** tip/hinge fields; use the [profile](physics_profile.json) for **metre** transforms and signed actuation. The [accepted layout](https://github.com/changxlu/nychackathon/blob/abc5cee72777a89f287eaa29eaac6747214c2062/COMMUNICATION.md#L23-L27) calls for a B-side importer, not a re-export. Existing [case import](https://github.com/changxlu/nychackathon/blob/abc5cee72777a89f287eaa29eaac6747214c2062/unity/Assets/Scripts/Runtime/CaseLoader.cs#L221-L249) is for anatomy and must not add its material/collider policy to these tools.

1. At unit scale, place the semantic root at **(0, 0, −0.353200) m in the tracked tip’s local frame**, rotation identity. Use one visual driver per hand. Drive the existing authored jaw-local +X rotations (left/lower **+25J°**, right/upper **−25J°**). `J` is [runtime opening](https://github.com/changxlu/nychackathon/blob/abc5cee72777a89f287eaa29eaac6747214c2062/contracts/telemetry.schema.json#L34-L43), not controller squeeze. The [pinned importer’s mirror-X](https://github.com/needle-mirror/com.unity.cloud.gltfast/blob/049f834773768da9069e5b7a9148b4c3082fa14c/Runtime/Scripts/NodeExtension.cs#L33-L87) preserves these angular signs; never flip imported transforms again. The [unregistered library driver](https://github.com/changxlu/nychackathon/blob/7aa5349235bfa138e48dbf0555d38b0d3a208cbf/unity/Assets/Scripts/InstrumentLibrary/Base/TwoJawInstrument.cs#L56-L95) calls its upper jaw *left*; do not bind this model by that suffix. Neither [main’s peg driver](https://github.com/changxlu/nychackathon/blob/abc5cee72777a89f287eaa29eaac6747214c2062/unity/Assets/Scripts/Runtime/Grasper.cs#L163-L190) nor its generic rack binds these GLB jaws.
2. **Do not use a query as contact.** The [10 mm peg search](https://github.com/changxlu/nychackathon/blob/abc5cee72777a89f287eaa29eaac6747214c2062/unity/Assets/Scripts/Runtime/Grasper.cs#L125-L145) and [4.5 mm unregistered fenestrated query](https://github.com/changxlu/nychackathon/blob/7aa5349235bfa138e48dbf0555d38b0d3a208cbf/unity/Assets/Scripts/InstrumentLibrary/FenestratedGrasper.cs#L53-L79) are candidate searches only. Use opposing finite eligible patches on the same tool and external structure, never the jaw window or back. Keep peg pickup independent.
3. **Offsets are predictions, not thresholds.** [Bootstrap](https://github.com/changxlu/nychackathon/blob/abc5cee72777a89f287eaa29eaac6747214c2062/unity/Assets/Scripts/Runtime/Bootstrap.cs#L23-L29) defaults to 0.50 mm **per collider**. At 0.50 + 0.50 mm the first strictly clear whole-proxy grid sample is **18.50° per jaw**; at the asset proposal 0.30 + 0.30 mm it is **6.25°**. These compare the *same* [0.25° gap table](geometry/contact_offset_margins.csv); neither predicts a grasp, tissue contact or minimum opening. Keep closure at zero degrees; never change the global default for this package.

**Offline replay:** from the extracted `companion-v2/`, run `python -B physics-qa/check_alignment.py . --visual-dir ..`; the grasper replay requires both real variants. The archive includes `physics-qa/README.md` and `physics-qa/source-lock.json`. In a repository checkout the same QA files are at `../../physics-qa/`. The project does **not** discover these sidecars; B still owns binding and Play Mode acceptance.


## New in the frames handoff

| Open first | What to check |
|---|---|
| [Frame definitions](grasper_frames.json) and [annotated overlay](tool-frames/frame_overlay.png) | Six authored-root poses. The trocar station slides as the instrument advances. The ring attachment is not a calibrated OpenXR pose. |
| [Motion, port and render audit](motion-render/README.md) | Drive the signed jaw rotations **or** play the separate baked `grasper_animated.glb`, never both. See the per-part insertion envelope before treating a nominal 5 mm shaft as a port-fit guarantee. |
| [Native case reach](case-reach/README.md) | Read the two case-specific surrogate ports, target definitions, measured path clearance and limits of the anatomy test. |

The new ZIP includes the accepted contact data and real `proxy_reference.glb`, not a Git LFS pointer. The accepted contact-only archive remains available separately. Use `sha256sum -c SHA256SUMS.txt` after extraction. All checks here are offline unless explicitly stated otherwise.

**Proposed local settings for B to test, not active globals: keep the accepted zero-gap closure. For that local fixture use 0.30 mm per participating collider, including tissue. Ignore only the 25 opposite-jaw pairs within each instrument; keep tissue and the other instrument eligible.** The [finite-slab comparison](contact-refinement/README.md) supports this choice without adding clearance, a minimum jaw angle or colliders on the gold labels.

Use this offline companion with the separately supplied, frozen `grasper_closed.glb` for `grasper_L` and `grasper_R`. It is not a Unity package. Nothing here changes a visual node, case mesh, manifest, input binding or controller. @B-William owns runtime setup, collision filtering and grasp decisions.

## Changes since first v2 commit

The comparison is with the **first v2 snapshot as prepared and staged**, not a commit made here. Its archive SHA-256 was `805d860eede00ed5f6029289dd4383de31761cdf296a889a926367db620e0de6`. This revision adds measurements and Editor checks, not replacement jaw geometry.

| Start here | Decision or use | Evidence |
|---|---|---|
| [Tissue and offsets](contact-refinement/README.md) | Compare closure against 1, 2, 3 and 4 mm slabs with a fixed seating; use the separate insertion result only if the tissue is advancing into already-open jaws. | [Per-patch results](contact-refinement/patch_stops.csv) · [feature order](contact-refinement/slab_features.csv) · [insertion witnesses](contact-refinement/insertion_first.csv) |
| [Gallbladder thirds](anatomy-regions/README.md) | For a **known gallbladder point**, classify its location in native case metres. Use the table below to distinguish a full-section fit from a local margin. | [Classifier and planes](gallbladder_regions.json) · [six peaks](anatomy-regions/segments.csv) · [finite-jaw trials](anatomy-regions/pose_openings.json) |
| [William’s one-page Editor checklist](editor-kit/editor_checks.pdf) | Eight checks, budget **7 min 50 s** in a prepared scene. Record PASS, FAIL or NOT TESTED; these are offline targets, not observed Editor passes. | [Instructions](editor-kit/README.md) · [expected values and tolerances](editor-kit/expected_values.json) · [optional read-only snippet](editor-kit/ReadSnapshot.cs.txt) |

### What tissue reaches the jaws?

The fixed box is 6 mm wide × 3 mm deep and seated at its distal-marker stop. From 25° per jaw, **close the jaws on that stationary box**. Compare distance to the *sum* of the two collider offsets, not to a single offset and not to inflated meshes. The following are geometric candidates, **not** predicted counts of Unity contact points. [Seating and signed brackets](contact-refinement/results.json) · [distance method](contact-refinement/METHOD.md).

| Slab thickness | Distal stop per jaw | First nose entry on closure: 0.30 / 0.50 mm each | First distal rail edge: 0.30 / 0.50 mm each |
|---:|---:|---:|---:|
| 1 mm | 1.27903° | 2.81392° / 3.83773° | Never / 2.84195° |
| 2 mm | 2.55870° | 4.09359° / 5.11740° | Never / 4.12162° |
| 3 mm | 3.83964° | 5.37454° / 6.39834° | Never / 5.40257° |
| 4 mm | 5.12252° | 6.65741° / 7.68121° | Never / 6.68544° |

- **At 0.30 mm each (0.60 mm pair):** at every stop the only in-band gold patches are `inner_left_nose` and `inner_right_nose`. No incidental feature arrives earlier on closure: the first chord contains strict gold-face interior, while its endpoints tie the non-gripping rim/front bevel on that **same** collider. Nose sidewalls and distal crests enter later; the back, window lip, rails, heels, necks and shaft do not lead. [Feature-by-feature results](contact-refinement/README.md)
- **At 0.50 mm each (1.00 mm pair):** the same noses arrive first; later the distal edges of **all four rail patches** join the window lip and seams in the distance band. Their closest witnesses are on edges with oblique separation normals, not strict gripping-face hits; neither heel enters. At every stop for either offset, true rigid contact is a **2.095001 mm line on each nose** and **0 mm² on all eight patches**. A positive band area is not a loaded contact area. Prefer **0.30 mm**: the larger offset adds ambiguous candidates, not rigid contact. [64 patch/stop measurements](contact-refinement/patch_stops.csv)
- **During axial insertion, the order reverses.** Hold the jaws at their stop and advance the box from 6 mm distal. At both offsets and all four thicknesses, an incidental nose-tip crest reaches the envelope **0.245–0.302 mm of insertion before** the first closed gold polygon, at its distal apex (a boundary point, not strict face interior). [Insertion results](contact-refinement/insertion_first.csv)

**Opposite jaws — diagnostic, no action for William.** With 0.30 mm on each collider, the physical heel-to-heel minimum equals **0.600000 mm at 6.150640° per jaw**; the distal-marker gap there is **4.800000 mm**. At 6.15° the signed margin is −0.000062197 mm; at 6.16° it is +0.000909553 mm. The first strictly clear hundredth is 6.16°. With the 25 same-instrument pairs ignored, overlap of those predictive envelopes has **no direct mutual solver contact or response**. Do not introduce an angular stop; this test does not disable tissue or cross-instrument interactions. [Bisection and all opposing pairs](contact-refinement/opposing_pairs.csv) · [pair-specific Unity API](https://docs.unity.com/en-us/engine/6000.0/script-reference/unityengine/physics/ignorecollision).

### Can the open jaws span each third?

**Geometric estimate, not anatomically verified.** The labels are thirds of each organ’s long axis, with the low, inferior end called “fundus.” Case 001 has weak, mixed end-shape and exposure cues; in case 002 the low end is more exposed to free space but the high-end neighborhood is wider on average. Neither case labels a hilum, cystic-duct junction or Hartmann’s pouch. The [regional evidence](anatomy-regions/README.md) explains both assignments; [case 001](https://github.com/changxlu/nychackathon/blob/685fc948f9b03047f36ff7ca0f9298aaa194be36/assets/case_001/manifest.json) and [case 002](https://github.com/changxlu/nychackathon/blob/685fc948f9b03047f36ff7ca0f9298aaa194be36/assets/case_002/manifest.json) contain only organ-level labels.

For a point already known to belong to the gallbladder, compute `t = dot(p − origin, unit_axis)` in native glTF metres, without recentering the organ. The intervals are `[0, L/3)`, `[L/3, 2L/3)`, `[2L/3, L]`; points beyond the extent are not clamped. Use the [case-specific origins, planes and roundoff rule](gallbladder_regions.json).

**Peak** = largest sampled whole-contour *minimum* width at one of 33 stations per third (S = % along the native axis). Equivalent angles use that width at the distal marker / farthest eligible gold point. At ±25°, their gaps are **18.933 / 19.242 mm**, respectively. **None of the six peak contours fits within the operating range.** These equivalents are width screens, not settings; a small contour near one end can still fit. [198 stations](anatomy-regions/stations.csv) · [six peak widths and angles](anatomy-regions/segments.csv).

| Case · third | Peak width @ station | Equivalent per jaw: marker / eligible | Whole transverse section | Local margin chord |
|---|---:|---:|---|---|
| 001 · fundus | 27.64 mm @ S33 | 38.09° / 37.37° | Clear entry: S1/S2 at 21.25°, S3 at 24°. S4 static only at 24.75° (liver blocks entry); S5 jaw–GB only at 25°. | Clear entry: S10 at 20°, S25 at 21.25°. |
| 001 · body | 30.97 mm @ S56 | 43.72° / 42.85° | None; all sampled body sections exceed the available span. | Clear entry: S50 at 24.5°. |
| 001 · neck-side | 30.26 mm @ S67 | 42.49° / 41.66° | None; S98/S99 fit a 2-D idealization, not the tested finite jaws. | Clear entry: S75 at 23.5°, S90 at 23.25°. |
| 002 · fundus | 25.71 mm @ S31 | 35.03° / 34.39° | None; ideal S1/S2 projections pass, but no finite whole bracket was found. | Clear entry: S10 at 20.5°, S25 at 24.75°. |
| 002 · body | 32.27 mm @ S64 | 46.08° / 45.13° | None; all sampled body sections exceed the available span. | S50 jaw–GB only from 17.5°; no two-organ static fit or entry. |
| 002 · neck-side | 32.31 mm @ S71 | 46.16° / 45.21° | S99 jaw–GB only at 25°; no two-organ static fit or entry. | S75 at 21.25°, S90 at 20.5°: jaw–GB only, no two-organ static fit or entry. |

**Clear entry** means the whole rigid instrument cleared both gallbladder (GB) and registered liver at the endpoint **and** throughout a 100 mm straight approach. **Static only** means the endpoint passed but the approach did not. **Jaw–GB only** ignores the liver; it is not access. The angles are the *lowest demonstrated* on each retained placement’s 0.25° grid, not universal minima. “None” is limited to the tested sections and placements. Bracketing a chord does not demonstrate contact, compression or retention. [16 placement families and 1,616 trials](anatomy-regions/pose_openings.json).

## Verified offline

- **Geometry:** 11 proxy bodies, eight metadata-only gold patches, unchanged jaw geometry and a zero distal gap at closure. The original [surface-ray sweep](geometry/pose_gaps.csv), [finite-sphere trials](probes/results/confusion.json) and [slab seating](slabs/slab_results.json) are retained. [Original verification](verification/package_checks.json)
- **Contact refinement:** two separately bisected opposing roots, 450 pair distances, eight offset/thickness scenarios and 64 patch rows; the [independent audit](contact-refinement/audit.py) distinguishes finite face, incident edge and rigid touch. [Measurements](contact-refinement/results.json)
- **Regions:** native case frames, max sampled minimum widths and full/local fits; the [independent validator](anatomy-regions/validate_regions.py) checked 12 input fingerprints, two axes, four extreme/closest-liver point pairs, 198 sections, six peaks and 1,616 replay entries. [Regional methods](anatomy-regions/README.md)
- **Editor targets and integrity:** expected marker gaps, mirrored rail centers and eight inward labels checked against source geometry, **without** running Unity. Visual bytes, v1, native cases, original snapshot and current package integrity were checked separately. [Editor targets](editor-kit/expected_values.json) · [revision acceptance record](verification/revision_checks.json)

## Untested in Unity

- No project import, cooking or play-mode test was run. William must verify the three parents, positive unit scales, X reflection, actual label vectors, cooked face normals, marker gaps and collider settings. [Editor instructions and tolerances](editor-kit/README.md)
- Verify live pair flags after spawn/reuse and record one **identified** cross-instrument contact and one jaw–tissue contact. A false ignore flag, a ray hit or visual overlap is not a contact event. Solver manifold selection, callbacks, fast rotation/CCD and missed or early contacts remain untested. [Editor controls](editor-kit/README.md) · [motion test](readiness/README.md)
- Neither offline geometry nor the Editor checklist establishes force, friction, deformable wall behavior, tissue retention or clinical feasibility. [Slab limitations](contact-refinement/METHOD.md) · [regional limitations](anatomy-regions/README.md)

## Changes from v1

- The ten moving jaw hulls, their hinge locations, the distal contact markers, all eight gold polygons and the native shaft capsule dimensions are unchanged. Only the shaft’s **display mesh** in the companion GLB was simplified, from 768 to 192 triangles. The accepted instrument GLB and the delivered v1 ZIP are byte-for-byte unchanged.
- `grasper_contact_reference.json` describes all 11 proxy bodies and eight gold patches. It distinguishes parent-local shape centers from the local transforms of mesh nodes; do **not** apply a shape center twice. `proxy_spec.json` is retained unchanged for consumers of v1’s polygon data.
- V2 adds four-station sweep and inverse tables, predictive offset diagnostics, importer-specific expected transforms, finite-radius classification tests, native-scale anatomical fit checks, and per-patch slab results. There are no new active colliders on the gold geometry.

## Attach without changing the accepted hierarchy

Treat the following as an integration recipe, not a request to edit the source GLB. In the runtime instrument instance attach **only the three new companion groups** to the existing visual nodes. Set each new group’s parent-relative translation to `(0,0,0)`, rotation to `(0,0,0,1)` (XYZW) and scale to `(1,1,1)`. Leave every original node and every companion mesh child alone. Use the same glTF importer and settings for both files.

| New companion group | Existing visual parent | What to attach |
|---|---|---|
| `attach_grasper_shaft` | `grasper_shaft` | One native Z capsule: center `(0,0,0.29545)` m; radius `0.00247` m; total height `0.06000` m. Do not also collide its display mesh. |
| `attach_grasper_jaw_left` | `grasper_jaw_left` | Five convex bodies: two rails, heel, nose and neck. Lower jaw; rotates `+θ` around authored +X. |
| `attach_grasper_jaw_right` | `grasper_jaw_right` | Five corresponding bodies. Upper jaw; rotates `−θ` around authored +X. |

Do **not** add the existing 0.330 m hinge offset again. Meshes use metres, right-handed glTF, +Y up and +Z distal. The [glTFast 6.20.0 conversion](https://github.com/Unity-Technologies/com.unity.cloud.gltfast/blob/7625689b3a88aead413063a3154d465273c629da/Packages/com.unity.cloud.gltfast/Runtime/Scripts/NodeExtension.cs#L26-L88) and [UnityGLTF 2.25.1 conversion](https://github.com/KhronosGroup/UnityGLTF/blob/83f59f16035fc4c45343b16ca65088573a12f671/Runtime/Plugins/GLTFSerialization/Schema/SchemaExtensions.cs#L10-L30) both reflect X for these nodes. There is no second mirror. For raw JSON, reflect X **once** in positions and normals, and reverse vertex order **once** if making oriented triangles. Into-gap normals are local +Y on the left, −Y on the right, so those specific vectors do not change sign. See the [import expectations](readiness/import_expectations.json) for expected transforms and world-space comparisons relative to the instrument root.

## Historical first-v2 measurements — unchanged source data

The original geometry, probe, slab, anatomy, readiness and verification files are retained byte-for-byte. Read their quarter-degree offset scan as a **sampling diagnostic**, not a motion limit. For current tissue/contact recommendations, segment labels or Editor targets, use the three links at the top.

### Geometry and stop-angle lookup

The [pose sweep](geometry/pose_gaps.csv) contains **101** angle samples with separate actual proxy and visual surface intersections at the distal marker, heel and both mid-rails. [Inverse lookup](geometry/inverse_gaps.csv) contains **37** requested thicknesses, 0–18 mm inclusive; select the station where the object actually sits. Unreachable station/thickness combinations are left blank. These are geometry stop angles, not force or grasp thresholds.

| Jaw opening, per side | Heel gap (mm) | Mid-rail gap, either side (mm) | Distal marker gap (mm) |
|---|---:|---:|---:|
| 0° | 0.000 | 0.000 | 0.000 |
| 12.5° | 1.775 | 5.801 | 9.696 |
| 25° | 3.465 | 11.326 | 18.933 |

At local station distance `d` from the hinge, the opposing planar surfaces give `gap = 2d sin(θ)`. The distal `d = 22.4 mm`, so a **2 mm** distal stop is **2.558698° per jaw**, and a **4 mm** stop is **5.122516°**. These angles do not create 2 or 4 mm of clearance back at the heel.

### Collider construction and motion guidance

Only a finite, inward-facing gold patch is eligible. The 11 bodies are not gripping labels; the eight patches are metadata, never additional colliders. One eligible hit is not a bilateral grasp. Do not infer runtime manifold normals from the [offline probes](probes/README.md). The original [offset margins](geometry/contact_offset_margins.csv) distinguish same-line/plane checks from global minimum distance; [Unity uses the sum of per-collider offsets](https://docs.unity.com/en-us/engine/6000.0/script-reference/unityengine/collider/contactoffset).

- **Convexity:** all 11 display shapes are convex and under [Unity's 255-triangle convex limit](https://docs.unity.com/en-us/engine/6000.0/manual/physics-section/physics-overview/collision-section/collider-shapes/mesh-colliders/class-mesh-collider). The 192-triangle shaft is normally replaced with its native capsule. The largest *moving collider* is a heel at 76 triangles. Each jaw must remain five shapes to keep its window clear.
- **Motion:** trial [Continuous Speculative](https://docs.unity.com/en-us/engine/6000.0/script-reference/unityengine/collisiondetectionmode/continuousspeculative) for moving kinematic jaws; keep slow fixtures discrete. The [documented CCD shape restrictions](https://docs.unity.com/en-us/engine/6000.0/manual/physics-section/physics-overview/collision-section/collision-detection/continuous) mean convex-jaw coverage needs a play-mode test. The [initial readiness note](readiness/README.md) gives speed/timestep assumptions, a pure-rotation test, expected importer poses, and the checks to run if contacts are missed or reported early.

### Original probe and slab measurements

**Probe shots.** The first snapshot swept 1, 2 and 4 mm radius spheres against both jaws, including inner, back, side, nose and rim approaches. Each shot was replayed against the accepted visual and the companion proxy. The following matrices use independent physical face labels; all exclusions are retained in the per-shot log.

| Reference target | True gripping | False gripping | Missed gripping | True incidental | Scored shots |
|---|---:|---:|---:|---:|---:|
| Authored gold patches | 102 | 0 | 0 | 184 | 286 |
| Entire flat inner surface of the visual | 102 | 0 | 88 | 92 | 282 |

Of the 354 planned shots, 68 were excluded from the gold matrix: 16 misses, 18 occluded paths, 22 initial overlaps and 12 ambiguous tangencies. These are not true negatives. The 88 omissions in the second row are narrow visual-flat regions omitted by the conservative gold geometry; the two rows have different eligibility sets. Removing the sphere-to-surface separation-normal check caused 116 false gripping results on these fixtures. Use the [first-contact overlay](probes/results/first_contact_overlay.png) and the [per-shot record](probes/results/shots.jsonl) to inspect specific locations. To rerun from the extracted ZIP: `python -m pip install -r probes/requirements.txt`, then `python -B probes/probe_contacts.py --visual /path/to/grasper_closed.glb --out my_probe_run`.

**Original thin-slab comparison (2 and 4 mm).** The per-patch result depends on how far the tissue is inserted and whether it deforms. In the specified nonpenetrating test, a rigid, centered slab begins at the distal witness plane and extends distally. At the 2 mm and 4 mm stops it touches **only the two nose patches**, each along a 2.095001 mm line. The true first-contact **area is 0 mm² on each of the eight patches**, at both thicknesses. For comparison, within 0.01 mm of the slab the nearby gold area is 0.394183 mm² per nose at 2 mm, or 0.215867 mm² at 4 mm. Neither value is a loaded tissue contact area. The [original patch table](slabs/slab_areas_by_patch.csv) has all 16 patch-by-thickness rows; the [slab overlay](slabs/slab_stop_overlay.png) shows the seating and proximity bands.

### Original full-open anatomy search

At 25° per jaw, case 001’s 3% cap section measured **8.35 × 9.26 mm** and admitted clear straight entry. Case 002’s 1% cap looked narrow (**6.26 mm** minimum), but all 102 witnessed candidates overlapped its gallbladder. At the original 50% station, the minimum widths were **30.58 mm** (001) and **29.26 mm** (002); those are *single stations*, not body-third maxima. The current six-row table above adds other stations and distinguishes static fit, entry, and GB-only clearance. [Original solid tests and pose coordinates](anatomy/case_fit.json) · [original 198 sections](anatomy/section_calipers.csv) · [original methods](anatomy/METHODS.md).

## Integrity and reproduction

`grasper_closed.glb` was compared as a **complete byte sequence** with its original member in `desktop-grasper-handoff.zip`: **195,484 bytes**, SHA-256 `742323c70b0350ac61045e561854599f7ca0724a432688e70e6b00025bbc195e`. The v1 ZIP remains `72e5c279ee1d9305aa1e1c1fcff994b33aadf253d243d0d221cdba9da003afd6`; all nine v1 members, four native anatomy GLBs and two case manifests were rechecked. The only GLB in this companion is the separate proxy. [Frozen input records](verification/frozen_inputs.json) · [current checks](verification/revision_checks.json).

From the extracted root, `sha256sum -c SHA256SUMS.txt` verifies every other member. For experiment reproduction, use the [contact instructions](contact-refinement/README.md), [case instructions](anatomy-regions/README.md) and the [original ray replay](geometry/check_csv_rays.py). The original review sheets remain available: [probe overlay](probes/results/first_contact_overlay.png), [slab seating](slabs/slab_stop_overlay.png) and [case profiles](anatomy/case_profiles_and_poses.png).
