# @B-William | Grasper collision & contact reference v2

**Use with the already accepted `grasper_closed.glb`.** The visual is intentionally absent from this ZIP. No visual node was changed, renamed or moved. This is an offline geometry handoff for both `grasper_L` and `grasper_R`, not a Unity package. Physics, input, collision filtering and grasp decisions remain B’s.

## Changes from v1

- The ten moving jaw hulls, their hinge locations, the distal contact markers, all eight gold polygons and the native shaft capsule dimensions are unchanged. Only the shaft’s **display mesh** in the companion GLB was simplified, from 768 to 192 triangles. The accepted instrument GLB and the delivered v1 ZIP are byte-for-byte unchanged.
- `grasper_contact_reference.json` describes all 11 proxy bodies and eight gold patches. It distinguishes parent-local shape centers from the local transforms of mesh nodes; do **not** apply a shape center twice. `proxy_spec.json` is retained unchanged for consumers of v1’s polygon data.
- V2 adds four-station sweep and inverse tables, offset limits, importer-specific expected transforms, finite-radius classification tests, native-scale anatomical fit checks, and per-patch slab results. There are no new active colliders on the gold geometry.

## Attach without changing the accepted hierarchy

Treat the following as an integration recipe, not a request to edit the source GLB. In the runtime instrument instance attach **only the three new companion groups** to the existing visual nodes. Set each new group’s parent-relative translation to `(0,0,0)`, rotation to `(0,0,0,1)` (XYZW) and scale to `(1,1,1)`. Leave every original node and every companion mesh child alone. Use the same glTF importer and settings for both files.

| New companion group | Existing visual parent | What to attach |
|---|---|---|
| `attach_grasper_shaft` | `grasper_shaft` | One native Z capsule: center `(0,0,0.29545)` m; radius `0.00247` m; total height `0.06000` m. Do not also collide its display mesh. |
| `attach_grasper_jaw_left` | `grasper_jaw_left` | Five convex bodies: two rails, heel, nose and neck. Lower jaw; rotates `+θ` around authored +X. |
| `attach_grasper_jaw_right` | `grasper_jaw_right` | Five corresponding bodies. Upper jaw; rotates `−θ` around authored +X. |

Do **not** add the existing 0.330 m hinge offset again. Meshes use metres, right-handed glTF, +Y up and +Z distal. The [glTFast 6.20.0 conversion](https://github.com/Unity-Technologies/com.unity.cloud.gltfast/blob/7625689b3a88aead413063a3154d465273c629da/Packages/com.unity.cloud.gltfast/Runtime/Scripts/NodeExtension.cs#L26-L88) and [UnityGLTF 2.25.1 conversion](https://github.com/KhronosGroup/UnityGLTF/blob/83f59f16035fc4c45343b16ca65088573a12f671/Runtime/Plugins/GLTFSerialization/Schema/SchemaExtensions.cs#L10-L30) both reflect X for these nodes. There is no second mirror. For raw JSON, reflect X **once** in positions and normals, and reverse vertex order **once** if making oriented triangles. Into-gap normals are local +Y on the left, −Y on the right, so those specific vectors do not change sign. See `readiness/import_expectations.json` for expected transforms and world-space comparisons relative to the instrument root.

## Geometry and stop-angle lookup

`geometry/pose_gaps.csv` contains **101** angle samples with separate actual proxy and visual surface intersections at the distal marker, heel and both mid-rails. `geometry/inverse_gaps.csv` contains **37** requested thicknesses, 0–18 mm inclusive; select the station where the object actually sits. Unreachable station/thickness combinations are left blank. These are geometry stop angles, not force or grasp thresholds.

| Jaw opening, per side | Heel gap (mm) | Mid-rail gap, either side (mm) | Distal marker gap (mm) |
|---|---:|---:|---:|
| 0° | 0.000 | 0.000 | 0.000 |
| 12.5° | 1.775 | 5.801 | 9.696 |
| 25° | 3.465 | 11.326 | 18.933 |

At local station distance `d` from the hinge, the opposing planar surfaces give `gap = 2d sin(θ)`. The distal `d = 22.4 mm`, so a **2 mm** distal stop is **2.558698° per jaw**, and a **4 mm** stop is **5.122516°**. These angles do not create 2 or 4 mm of clearance back at the heel.

## Contact and PhysX pickup

Only a hit on a **finite gold face** is eligible as an inner-face contact. The 11 whole bodies are `is_gripping: false`; their sides, backs and the entire neck or shaft are incidental. The eight gold patches are `is_gripping: true`; each has its own parent, oriented boundary and into-gap normal. Eligibility on one jaw is not a bilateral grasp. For the physical mesh normal, first agree which collider’s outward direction is being reported. The classifier's offline output and overlay are in `probes/`.

- **Preserve zero-clearance closure.** Configure a same-instrument exception for the 5 × 5 opposite-jaw pairs. Do not mask contact with tissue or the other instrument. A 0.1 mm geometry change would neither preserve the accepted closure nor overcome a 0.6 mm pair offset. [Unity’s pair-specific API](https://docs.unity.com/en-us/engine/6000.0/script-reference/unityengine/physics/ignorecollision) provides one way for B to implement that policy.
- **Start with `contactOffset = 0.00030 m` on each participating collider**, including tissue. Unity’s [default is 0.01 m](https://docs.unity.com/en-us/engine/6000.0/manual/unity-editor/editor-settings-reference/comp-manager-group/class-physics-manager), and [a pair uses the sum](https://docs.unity.com/en-us/engine/6000.0/script-reference/unityengine/collider/contactoffset). The physical gap stays positive at every nonzero angle at the measured stations; the predictive envelopes cannot. With 0.30 mm per side, the same-line, posed-plane margins become positive above **0.76745° distal**, **1.28317° at the rails** and **4.20748° at the heel**. The closest points anywhere on the two facing jaw assemblies clear the 0.60 mm pair distance only above **6.15064° per jaw**, first observed on the 6.25° sample. See `geometry/contact_offset_margins.csv`; do not interpret those margins as a reported collision or solid penetration.
- **Convexity:** all 11 display shapes are convex and under [Unity's 255-triangle convex limit](https://docs.unity.com/en-us/engine/6000.0/manual/physics-section/physics-overview/collision-section/collider-shapes/mesh-colliders/class-mesh-collider). The 192-triangle shaft is normally replaced with its native capsule. The largest *moving collider* is a heel at 76 triangles. Each jaw must remain five shapes to keep its window clear.
- **Motion:** trial [Continuous Speculative](https://docs.unity.com/en-us/engine/6000.0/script-reference/unityengine/collisiondetectionmode/continuousspeculative) for moving kinematic jaws; keep slow fixtures discrete. The [documented CCD shape restrictions](https://docs.unity.com/en-us/engine/6000.0/manual/physics-section/physics-overview/collision-section/collision-detection/continuous) mean convex-jaw coverage needs a play-mode test. `readiness/README.md` gives speed/timestep assumptions, a pure-rotation test, expected importer poses, and the checks to run if contacts are missed or reported early.

## Verification results

**Probe shots.** I swept 1, 2 and 4 mm radius spheres against both jaws, including inner, back, side, nose and rim approaches. Each shot was replayed against the accepted visual and the companion proxy. The following matrices use independent physical face labels; all exclusions are retained in the per-shot log.

| Reference target | True gripping | False gripping | Missed gripping | True incidental | Scored shots |
|---|---:|---:|---:|---:|---:|
| Authored gold patches | 102 | 0 | 0 | 184 | 286 |
| Entire flat inner surface of the visual | 102 | 0 | 88 | 92 | 282 |

Of the 354 planned shots, 68 were excluded from the gold matrix: 16 misses, 18 occluded paths, 22 initial overlaps and 12 ambiguous tangencies. These are not true negatives. The 88 omissions in the second row are narrow visual-flat regions omitted by the conservative gold geometry; the two rows have different eligibility sets. Removing the sphere-to-surface separation-normal check caused 116 false gripping results on these fixtures. Use `probes/results/first_contact_overlay.png` and `probes/results/shots.jsonl` to inspect specific locations. To rerun from the extracted ZIP: `python -m pip install -r probes/requirements.txt`, then `python -B probes/probe_contacts.py --visual /path/to/grasper_closed.glb --out my_probe_run`.

**Thin slab.** The per-patch result depends on how far the tissue is inserted and whether it deforms. In the specified nonpenetrating test, a rigid, centered slab begins at the distal witness plane and extends distally. At the 2 mm and 4 mm stops it touches **only the two nose patches**, each along a 2.095001 mm line. The true first-contact **area is 0 mm² on each of the eight patches**, at both thicknesses. For comparison, within 0.01 mm of the slab the nearby gold area is 0.394183 mm² per nose at 2 mm, or 0.215867 mm² at 4 mm. Neither value is a loaded tissue contact area. `slabs/slab_areas_by_patch.csv` has all 16 patch-by-thickness rows; `slabs/slab_stop_overlay.png` shows the seating and proximity bands.

**Real anatomy, native scale.** The study tested actual fully open jaw surfaces against the gallbladder and registered liver, with no anatomical vertices moved. “Span” below means a section or local chord is bracketed by finite opposing surfaces; it does **not** mean tissue is contacting both surfaces or would be retained after closure. Positions are reported in each case’s own shared frame. Not for clinical use.

| Region or geometric surrogate | Case 001 | Case 002 |
|---|---|---|
| Inferior cap, possible fundus | The complete 1–3% sections fit, with a clear modeled straight entry. The 3% section measures **8.35 × 9.26 mm**. This does not establish that the entire anatomical fundus fits. [Case 001 mesh](https://media.githubusercontent.com/media/changxlu/nychackathon/685fc948f9b03047f36ff7ca0f9298aaa194be36/assets/case_001/gallbladder.glb) | No whole inferior-cap fit was found on the tested grid. At 1%, the **6.26 mm** minimum width looked promising, yet all 102 placements with bracketing witnesses intersected the gallbladder. Local margins elsewhere at 10% and 25% had clear entries. [Case 002 mesh](https://media.githubusercontent.com/media/changxlu/nychackathon/685fc948f9b03047f36ff7ca0f9298aaa194be36/assets/case_002/gallbladder.glb) |
| Midbody, central geometric third | Whole midbody section too wide: **30.58 mm minimum** at 50%. A local margin had a collision-free pose and entry. [Case 001 mesh](https://media.githubusercontent.com/media/changxlu/nychackathon/685fc948f9b03047f36ff7ca0f9298aaa194be36/assets/case_001/gallbladder.glb) | Whole midbody section too wide: **29.26 mm minimum** at 50%. A local margin fit the jaws without intersecting the gallbladder, but the retained pose intersected the registered liver. [Case 002 mesh](https://media.githubusercontent.com/media/changxlu/nychackathon/685fc948f9b03047f36ff7ca0f9298aaa194be36/assets/case_002/gallbladder.glb) · [registered liver](https://media.githubusercontent.com/media/changxlu/nychackathon/685fc948f9b03047f36ff7ca0f9298aaa194be36/assets/case_002/liver.glb) |
| Hartmann’s pouch | Not identifiable from the [case 001 labels](https://github.com/changxlu/nychackathon/blob/685fc948f9b03047f36ff7ca0f9298aaa194be36/assets/case_001/manifest.json). | Not identifiable from the [case 002 labels](https://github.com/changxlu/nychackathon/blob/685fc948f9b03047f36ff7ca0f9298aaa194be36/assets/case_002/manifest.json). |

`anatomy/METHODS.md` distinguishes a clear endpoint, a clear 100 mm straight approach, and a failed placement. `anatomy/case_fit.json` records the native-coordinate poses and witnesses; `anatomy/section_calipers.csv` lists the 198 sampled sections. The full-open distal **marker** gap is 18.933 mm; the most distal point on a gold planar patch gives **19.242 mm**, still well below either midbody width.

## Open limitations

- **Unity:** the recommendations, transforms and offsets have not been verified in this project's installed importer or a cooked PhysX scene. No `/unity` file, controller, physics setting or grasp logic was edited. B owns play-mode checks for cooking, normals, ignored pairs, callbacks and fast motion.
- **Classification:** the strict finite-gold result applies to the 286 scored diagnostic shots, not arbitrary contact manifolds. Exact tangencies may be ambiguous. The 82.05% gold coverage intentionally omits some of the physical flat face. A single gold hit does not establish grasp retention.
- **Anatomy:** the inferior cap and central third are geometric surrogates, not reviewed fundus/body boundaries. Absence of a pouch label is not absence of a pouch. To resolve the named regions, supply reviewed boundaries and a same-frame pouch or cystic-duct landmark. Only the two modeled organs, sampled poses and the stated entry were checked; their smoothed boundaries and finite search do not support a general clinical or access claim.
- **Tissue:** no wall/lumen separation, compliance, force, friction or compression was measured. The slab gives a rigid contact line for one defined seating. A loaded contact area or stop for a deformable fold needs a material/contact model and load or displacement data.

## Integrity and reproduction

`verification/frozen_inputs.json` records the direct byte comparison of the accepted visual with the original `desktop-grasper-handoff.zip` member, both anatomy hashes before and after, and all nine v1 members. Frozen visual: **195,484 bytes**, SHA-256 `742323c70b0350ac61045e561854599f7ca0724a432688e70e6b00025bbc195e`. Frozen v1 ZIP: SHA-256 `72e5c279ee1d9305aa1e1c1fcff994b33aadf253d243d0d221cdba9da003afd6`. `SHA256SUMS.txt` covers every other entry in this v2 ZIP.

For the shortest review, open the three new sheets: `probes/results/first_contact_overlay.png`, `slabs/slab_stop_overlay.png`, and `anatomy/case_profiles_and_poses.png`. Reproduction instructions, dependency lists, data and scripts are grouped by experiment. The pose sweep has an independent triangle-ray replay in `geometry/check_csv_rays.py`.
