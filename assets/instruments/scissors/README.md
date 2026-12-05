# Full laparoscopic scissors | asset-side review for B-William

**Candidate for review, not a Unity or LFS release.** `scissors.glb` is the real 168,588-byte visual, not a pointer. Use it with the adjacent `frames.json` and `physics_profile.json`. The companion is supplied loose and as the contract ZIP (`python source/package_companion.py`); `companion/proxy_reference.glb` is reference-only, never a second visible instrument. The companion ZIP is not an alternate transport for the primary LFS model. No optional skins, multi-tool LODs, case edits or Unity edits are included. [Will’s asset contract](https://github.com/changxlu/nychackathon/blob/459f0895a377e6a042e22318d7dc1ab4e6e5bc86/assets/instruments/TOOL_SPEC.md)

**Key distinction:** all four current tube targets pass the conservative centered finite-span test. A separate 3D placement check found artery intersection in **5 of 12** static placements. These are not contradictory: the first asks whether one section fits inside the open cutter; the second asks whether both rigid blades avoid both curved neighbors at a specified full pose. Neither certifies an insertion path, gameplay or clinical use. [Measured geometry](qa/tool-measurements.json) · [All case results, including failures](qa/fit-comparison.json)

## Geometry and binding

| Serialized-mesh check | Result |
|---|---|
| Reference match | Scissors / accepted grasper: **5.000 mm** OD, constant ring section **0–325.500 mm**, pin center at **330.000 mm**, farthest closed physical vertex at **353.200 mm**. Measured from each binary, not from a nominal datum. [Frozen grasper](https://github.com/changxlu/nychackathon/blob/459f0895a377e6a042e22318d7dc1ab4e6e5bc86/assets/instruments/grasper/grasper_closed.glb) |
| Three different lengths | Straight shaft = 325.5 mm; shaft-root–pivot = 330.0 mm; closed centerline reach = 353.2 mm. Previous scissors reached 348.590 mm. Original jaw bearing geometry retained through 2 mm from the hinge; distal blade Z was extended, then edge maps, gap witnesses, normals, markers and aperture were re-derived. [Previous full scissors](https://github.com/changxlu/nychackathon/pull/139) |
| Moving parts | `scissors_jaw_left` upper and `scissors_jaw_right` lower are siblings of the shaft, not children of the pin. Drive their **absolute** local-X angles `−22J°/+22J°`, J=0 closed, 1 open. Identity rest, root at the handle/shaft joint; glTF metres, +Z distal, +Y up, +X transverse, scale 1. [Frames](frames.json) · [Main reference profile](https://github.com/changxlu/nychackathon/blob/459f0895a377e6a042e22318d7dc1ab4e6e5bc86/assets/instruments/grasper/physics_profile.json) |
| Cut marker | Real child `scissors_root/scissors_jaw_left/scissors_cutting_point`; on interior of triangle 191 of that jaw’s primitive 0. Closed/half/open root XYZ in mm: **(0.120, −0.645, 342.500)** / **(0.120, 1.752, 342.393)** / **(0.120, 4.084, 341.832)**. There is a separate opposing-edge point and **physical tip**; fixed `scissors_closed_tip_ref` is an axial tracking plane only. [SHA-bound frames](frames.json) |
| Finite contact | Two separately indexed finite lands: upper **3.441 mm²**, lower **3.450 mm²**, each clipped in jaw-local Z = 3–22 mm. Actual area polygon and barycentric point on each mesh; backs, rounded tips and all remaining material inactive. No force or cut threshold inferred. [Triangle/polygon map](companion/scissors_contact_reference.json) |
| Model cost and material | **6,276 visible triangles**, six indexed opaque, single-sided metallic-roughness primitives; 9,008-triangle reference budget. Separate nine-mesh proxy is not included in that count. Each primary part has consistent winding and positive watertight volume after exact weld of normal splits. No Unity draw-call or whole-scene estimate. [Mesh audit](qa/tool-measurements.json) |
| QA/replay | All 15 component-pair distances checked at **89** angles, 0–22° in 0.25° increments. Opposing blades bypass across 0.060 mm. The handle/shaft and shaft/clevis are intentional butt junctions (≤0.000012 mm float drift); positive clearance for the other pairs. Khronos visual and proxy each returned **zero** errors, warnings, infos and hints. [Visual](qa/khronos-visual.json) · [Proxy](qa/khronos-proxy.json) |

[Pose overlay: hinge, lands and moving cutting point at 0°, 11°, and 22°](companion/geometry/pose_overlay.svg).

## Inter-wall fit is orientation dependent

Cross-wall numbers below are **total envelope margins**, not per-side clearances. X-normal means looking through the stack of the two blades; Y-normal means measuring in their opening plane. No shaft, hinge housing or skin padding is included in the blade-pair row. [Roll samples and actual vertices](qa/tool-measurements.json)

| Per-blade opening | Across X / Y (mm) | Margin against 4.9 mm, X / Y | Margin against 5.7 mm, X / Y |
|---|---:|---:|---:|
| Closed | 1.740 / 3.842 | +3.160 / +1.058 | +3.960 / +1.858 |
| 11° | 1.740 / 9.949 | +3.160 / **−5.049** | +3.960 / **−4.249** |
| 22° | 1.740 / 17.770 | +3.160 / **−12.870** | +3.960 / **−12.070** |

At 22°, roll samples from +X toward +Y (modulo 180°, in 0.25° increments) passed the 4.9 mm fixture at **0–10.25° and 164–180°**; the 5.7 mm fixture at **0–13° and 161.25–180°**. These are sampled boundaries, not exact transition angles. The 5 mm shaft **does not fit the nominal 4.9 mm fixture**; its nominal total margin at 5.7 mm is only 0.7 mm. [Wall fixtures](qa/tool-measurements.json)

From the two [case_001](https://github.com/changxlu/nychackathon/blob/459f0895a377e6a042e22318d7dc1ab4e6e5bc86/assets/case_001/centerlines.json) and [case_004](https://github.com/changxlu/nychackathon/blob/459f0895a377e6a042e22318d7dc1ab4e6e5bc86/assets/case_004/centerlines.json) centerline files, the [project’s discrete minimum-center-distance-minus-radii rule](https://github.com/changxlu/nychackathon/blob/459f0895a377e6a042e22318d7dc1ab4e6e5bc86/pipeline/model_cystic.py) gives **4.8742 / 5.6741 mm** (rounds to 4.9 / 5.7). An independent triangle-to-triangle calculation on the actual finite faceted walls gives **5.4997 / 5.7441 mm**. Different definitions; no substitution for the requested fixtures. [Triangle and coordinate witnesses](qa/current-cases.json)

**Static case check:** At the exact closest-walls midpoint, align tool X with the wall normal; set the root 342.5 mm station there and test both signs of the local duct tangent for tool Z. Using the same closed/half/open poses in both cases, the blades hit the artery in case_001 **+Z/open**, and case_004 **−Z/half** plus **+Z/closed, half, open**. The tested shaft/clevis/pin also hit the case_004 artery in all three +Z poses. Seven of twelve sampled complete distal poses avoided both target meshes. Signs refer only to the recorded fixture basis, not a patient direction. No 3D swept-path, whole-anatomy or physics acceptance. [All transforms, collisions and distances](qa/fit-comparison.json)

## Reconciliation with draft #139

The [historical draft](https://github.com/changxlu/nychackathon/pull/139) is unchanged. The original raw tube inputs were fetched by SHA, and the project’s [unchanged C# FitCentreline method](https://github.com/changxlu/nychackathon/blob/459f0895a377e6a042e22318d7dc1ab4e6e5bc86/unity/Assets/Scripts/Runtime/Chole/TubeModel.cs) was compiled with the original project test shim, outside Unity. Fitted C#, float32 and float64 replays and source-ring normals sweep **all** mesh vertex-plane events across the full 0–1 arc range, including simultaneous disjoint contours and both normals at knots. The current 25-point-per-tube published centerlines were additionally checked against actual ring centroids. No pose was selected to evade the old failure. [Historical run](qa/historical-cases.json) · [Current run](qa/current-cases.json)

Same fixture: **22° per blade; station Z=342.500 mm; band Z=340.500–344.500 mm**, tube-plane normal along X, all in-plane rolls. New free gap at station = **9.651 mm**; guaranteed whole-band gap = **7.900 mm**. Finite centered disk radius = **4.230 mm** (limited by the lower blade). Maximum width and centered radius independent and rounded outward to 0.001 mm before subtraction. [Aperture limits](qa/tool-measurements.json)

| Current case/target | Authored-ring finite reserve, per side | Including all runtime fits, per side | Total band margin, including runtime fits |
|---|---:|---:|---:|
| 001 duct | +2.224 mm | +2.080 mm | +3.849 mm |
| 001 artery | +2.978 mm | +2.923 mm | +5.390 mm |
| 004 duct | +2.213 mm | **+0.220 mm** | +2.097 mm |
| 004 artery | +2.977 mm | +2.054 mm | +4.557 mm |

The old scissors on the old fixtures reproduce case_004’s **−0.760 mm duct** and **−6.993 mm artery** per-side failures (artery band −4.018 mm). The extended scissors on the old artery still **fail** (−6.013 mm per side; band −4.191 mm). Conversely, the archived scissors on the updated artery pass (+1.074 mm) but still fail the unchanged duct (−0.760 mm). Thus the **new artery mesh**, not a change of pose, resolves the old artery geometry; the blade extension is what clears the unchanged duct. [Four-way comparison](qa/fit-comparison.json) · [Anatomy update](https://github.com/changxlu/nychackathon/pull/135)

## Pickup, ownership and limits

- **B-William / Devin:** load exactly one primary visual; import converts handedness once. Bind the upper and lower blades by exact names and use the loose profile and finite polygon maps; verify all three marker poses in Unity. A reference convex proxy is never an active edge. [Pickup](companion/START_HERE_B-William.md)
- The [A-Devin request](https://github.com/changxlu/nychackathon/pull/136), [C‑Yohan’s stage reply](https://github.com/changxlu/nychackathon/pull/140) and [later priority note](https://github.com/changxlu/nychackathon/pull/141) describe the same asset gap, not separate models. C documents duct scissors as a simulation-task assumption. Do not treat these results as clinical evidence.
- No `/unity`, `/edu`, or case changes. Remote LFS upload and independent checkout verification are outstanding; the hook PR was opened first. Use the [repository’s existing GLB LFS policy](https://github.com/changxlu/nychackathon/blob/459f0895a377e6a042e22318d7dc1ab4e6e5bc86/assets/.gitattributes); verify the two real binary hashes from a fresh authenticated checkout **before** posting ready or attaching gameplay. [Rebuild](REBUILD.md) · [Checksums](SHA256SUMS.txt)
