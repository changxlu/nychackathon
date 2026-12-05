# Animated grasper | motion, render cost and closed insertion envelope

**For B-William / Devin.** Use `grasper_animated.glb` as the *visual alternative* to the frozen grasper, not a second mesh stacked on top of it. At time **0 or 2 s** all 4,500 positions and all 27,024 indexed triangle corners coincide exactly with the frozen visual in `grasper_root` coordinates; at **1 s** the jaws reach **50.0000013° included**, with an **18.933299 mm** contact-marker gap. These are geometry/animation measurements, not a contact-force or physical-fit test. [Decoded geometry and motion](raw/audit.json) · [independent Three.js playback](raw/three_crosscheck.json)

**Fit decision:** the full closed virtual insertion portion is nominally Ø5 mm but has **no positive margin** in an ideal Ø5.000 mm bore. Its literal fixed-axis minimum inner diameter (ID) is **5.000000195447113 mm**. Only shaft/hinge ring vertices exceed Ø5 at the serialized float precision; neither closed jaw protrudes past the nominal bore. The straight shaft is **325.5 mm** in the analytical CAD, not the **330 mm** root-to-hinge reach. [Swept-envelope measurements](raw/audit.json) · [analytical STEP check](raw/shaft_step.json)

## Animation contract

One 2-second `grasper_open_close` action: two independent, **absolute local XYZW** quaternion channels, each with **61 FLOAT keys at 30 Hz**, sharing one time accessor. Both moving jaws are siblings under `grasper_root`; the left rotates toward −Y about +X and the right toward +Y about −X. The origin of both jaws remains `(0, 0, 0.33)` m throughout. The quaternion channels set the pose; do not accumulate their values, apply the hinge translation twice, or simultaneously let a procedural controller write the same rotations. [Serialized channels, hierarchy and pivot checks](raw/audit.json)

The eased target at authoring keys is `θ = 12.5° × (1 − cos(πt))`, with `t` in seconds from 0 through 2. At keys the left quaternion is `(sin(θ/2),0,0,cos(θ/2))`; the right has the opposite X component. Time and quaternions are stored as float32, and the return keys are bit-for-bit time-reversed copies of the orientation stream. glTF `LINEAR` rotation interpolation is sampled by shortest-arc SLERP; the continuous cosine is **not** evaluated between baked keys. [Source](bake_grasper.py) · [glTF interpolation specification](https://registry.khronos.org/glTF/specs/2.0/glTF-2.0.html)

| Time (s; display rounded) | Left / right about local X | Moving marker gap (mm) |
|---:|---:|---:|
| 0 | 0° / 0° | 0 |
| 0.25 | +3.673279° / −3.673279° | 2.870197 |
| 0.50 | +12.500000° / −12.500000° | 9.696495 |
| 0.75 | +21.326722° / −21.326722° | 16.293120 |
| **1.00** | **+25.000001° / −25.000001°** | **18.933299** |
| 1.50 | +12.500000° / −12.500000° | 9.696495 |
| 2.00 | 0° / 0° | 0 |

See [all 121 measured samples](raw/decoded_poses.csv), including every stored timestamp and one midpoint in every interval. At full open, the root-space markers are `(0, ±9.466649, 350.301294)` mm. The fixed `tip_ref_closed` remains at `(0,0,353.2)` mm and is **not** the moving contact marker or a tissue-gap measurement. [Decoded pose audit](raw/audit.json)

## What changed, and what did not

| Resource | Bytes | SHA-256 |
|---|---:|---|
| Frozen `grasper_closed.glb` | 195,484 | `742323c70b0350ac61045e561854599f7ca0724a432688e70e6b00025bbc195e` |
| New `grasper_animated.glb` | 198,328 | `99b1452c74a25bff18eec8b6eb65b288510329f2a2f29beb26837f7b45fbdc5e` |
| Original BIN = first 189,336 bytes of new BIN | 189,336 | `6930a51dc38837f06de012a7e6a200bb4345aa22d4e034cdb6db864ef134c345` |
| Appended animation payload | 2,196 | `ba6b645933cb472c7091833e2af58255bdc9dde8825ebc3cc27f9b7901cf4a29` |

The frozen input was checked directly against `assets/instruments/grasper/grasper_closed.glb` in the original desktop handoff ZIP; the full hash and each original buffer-view hash are in the [byte audit](raw/audit.json). A [published copy of the frozen visual](https://raw.githubusercontent.com/changxlu/nychackathon/fc1b5d9e0d22ee17271599a5fc1e53ba6f5d0aba/assets/instruments/grasper/grasper_closed.glb.zip) is also available as a single-file ZIP; verify its extracted bytes against the hash above.

- **Added:** one animation, one `SCALAR` time accessor and two `VEC4` outputs. The three new views/accessors are appended at indices **14, 15, 16**; only the declared buffer length changes, from 189,336 to 191,532 bytes. No existing geometry was re-exported, re-indexed, welded, sampled or compressed. [Byte and accessor audit](raw/audit.json)
- **Two matrix-to-TRS conversions only:** nodes 3/4 (`grasper_jaw_left`, `grasper_jaw_right`) originally carried pure-translation matrices. The source copies matrix slots 12:15 into `translation=[0.0,0.0,0.33]` without float32 conversion; rotation and scale use their identity defaults at rest. Both recomposed 4×4 matrices match exactly. No non-target matrix changed. The [glTF specification](https://registry.khronos.org/glTF/specs/2.0/glTF-2.0.html) forbids `matrix` on animation targets; [the audit](raw/audit.json) checks the conversion, and a [negative control](raw/validation_checks.json) confirms the official validator rejects a targeted matrix.
- **Preserved:** all 11 named nodes, parents and child ordering, scene and mesh references, all five materials and primitive material indices, accessor values and raw NORMAL/POSITION/index bytes; no skins, morphs or added datums. Stripping **only** the permitted additions and reversing the two TRS conversions yields the entire original parsed JSON tree. Both jaws still share index accessor 6, but each jaw is drawn separately. [Schema and buffer checks](raw/audit.json)
- **Two-reader position/normal test:** the Python reader decodes byte offsets, strides and component types, evaluates rigid transforms and interpolates the actual stored quaternions. Every root-space position and transformed unit normal at each of 27,024 indexed corners is checked at both closed times: **0 m / 0 unit-normal difference**. At all 121 samples, fixed geometry and pivots move zero; the worst animated vertex deviation from the independent analytical X-axis rotation is **4.62 × 10⁻¹⁰ m**. [Independent Python audit](raw/audit.json)
- **Second engine:** [Three.js GLTFLoader](https://threejs.org/docs/pages/GLTFLoader.html) and [AnimationMixer](https://threejs.org/docs/pages/AnimationMixer.html) independently parsed and played the actual two assets. The two closed poses also match the frozen import exactly in this loader; all 121 samples compared **544,500 vertex positions** and **544,500 unit normals** against the Python result. Worst differences were **5.51 × 10⁻¹⁰ m** and **2.32 × 10⁻⁸**; maximum contact-marker gap difference was **1.04 × 10⁻⁶ mm**. [Three.js results](raw/three_crosscheck.json)

## Render budget and materials

One visible instance has **5 distinct meshes, 5 primitive definitions, 5 drawn primitive instances, 4,500 position entries and 9,008 triangles**; two visible grasper instances have **10 drawn primitives and 18,016 triangles** before culling. This is exactly the [instrument triangle budget](../../../TOOL_SPEC.md), so no LOD was created. For each material the bound index points to `materials[i]`; every primitive is index 0 within its mesh. The base-color column below encodes the numerical RGB factor as the listed triplet divided by 255; alpha is 1. These are factors, not texture samples. [Primitive/material inventory with full-precision JSON factors](raw/audit.json)

| Node / mesh name | Mesh → material index | Bound material | Metallic | Roughness | Base RGB × 255 | Position entries | Triangles |
|---|---|---|---:|---:|---|---:|---:|
| `grasper_shaft` | 0 → 0 | `grasper_shaft_surface` | 0.62 | 0.38 | 112, 134, 144 | 116 | 228 |
| `grasper_hinge` | 1 → 1 | `grasper_hinge_surface` | 0.60 | 0.42 | 90, 112, 121 | 360 | 720 |
| `grasper_jaw_left` | 2 → 2 | `grasper_jaw_left_surface` | 0.51 | 0.32 | 165, 183, 185 | 1,113 | 2,230 |
| `grasper_jaw_right` | 3 → 3 | `grasper_jaw_right_surface` | 0.51 | 0.32 | 194, 202, 198 | 1,113 | 2,230 |
| `grasper_handle` | 4 → 4 | `grasper_handle_surface` | 0.08 | 0.54 | 53, 72, 78 | 1,798 | 3,600 |

All are metallic-roughness PBR, single-sided, default `OPAQUE`, without texture references. There are no zero-area indexed triangles, boundary edges or edges shared by more than two triangles in the individual rigid meshes. [Mesh topology and material audit](raw/audit.json)

**Estimated unbatched submissions per applicable pass:** one full instrument **5**, two instruments **10**, assuming all five primitives participate and each gets one submission. As a simple accounting example, one color pass + one shadow pass gives **10** per instrument or **20** for two *across those two passes*. Unity Frame Debugger / target device counts were **not measured**; cameras/eyes, shadow cascades, depth passes, batching, instancing and culling can change them. The [official asset report](raw/khronos_animated.json) lists `drawCallCount=5` for this GLB; it is not a Unity GPU capture.

## Closed insertion fit: radial sweep, not a bounding-box guess

The audit follows only **drawn indexed vertices** of shaft, fixed hinge/pin and both closed jaws (2,702 position entries). Handle and non-mesh datums are deliberately excluded. In the named root frame the centred bore axis is `X=Y=0`; for each position compute `r=hypot(x,y)`, then take `2 max(r)` for the minimum coaxial ID. The radius is convex on each triangle, so the maximum over the filled mesh cannot exceed its vertex maximum. A separate convex-hull test measures the maximum physical span between two projected points (Feret diameter); both methods give the same overall limit here, but need not agree for an asymmetric individual part. [Numerical envelope and witness vertices](raw/audit.json)

| Part | Straight/root Z extent (mm) | Max radius (mm) | Minimum coaxial ID (mm) | Worst witness X, Y; Z (mm) |
|---|---:|---:|---:|---|
| Shaft | 0–325.499982 | 2.500000097724 | 5.000000195447 | +0.925345, +2.322442; 325.499982 |
| Hinge including pin | 325.500000–331.447837 | 2.500000097724 | 5.000000195447 | +0.925345, +2.322442; 327.800000 |
| Left jaw | 328.505060–353.200000 | 2.473150205404 | 4.946300410808 | +2.260388, −1.003554; 350.900000 |
| Right jaw | 328.505060–353.200000 | 2.473150205404 | 4.946300410808 | −2.260388, +1.003554; 350.900000 |

**Straight shaft versus reach.** Its two GLB ring levels are `Z=0` and `325.4999816417694 mm`; the exact maximum decoded radius is `2.5000000977235564 mm`. Shaft XY spans alone give only `4.999999888241291 × 4.992667119950056 mm`, missing the off-axis maximum. Independently reading the original shaft STEP gives **one analytic cylinder R2.5 mm** and **two planes 325.5 mm apart**. The hinge pivot sits at **330 mm** and static closed tip datum at **353.2 mm**; neither is a shaft-length measurement. [GLB measurements](raw/audit.json) · [native analytical shaft check](raw/shaft_step.json)

**Where the Ø5.000 interference is.** Strict comparison, no epsilon: 40 shaft + 40 hinge vertex entries are just beyond radius 2.5 mm, on the shaft end rings (`Z=0, 325.499982 mm`) and cylindrical hinge/collar rings (`Z=325.500000, 327.800000 mm`). These are not just isolated end points: 20 actual axial mesh edges on the shaft and 20 on the collar retain their oversize radii all the way between the respective ring levels. The worst off-axis witness is at ≈68.276° in XY and there is an antipodal partner; the maximum outward radial excess is **0.000000097723556 mm ≈ 0.098 nm**, not a millimetre-scale design defect. The curved jaw flanks are ≈**0.026850 mm inside** that nominal radial limit, even at their off-axis bulges. Neither jaw shows an oversize vertex. Positive practical clearance is still absent—do **not** infer a real trocar fit from these numbers. [Per-part and combined radial audit](raw/audit.json)

**Idealized clearance examples only.** For perfectly coaxial, rigid geometry with closed jaws and a perfectly circular bore, radial clearance is `(bore ID − measured envelope diameter)/2`: **−0.000000098 mm at 5.000 mm**, **+0.049999902 mm at 5.100 mm**, **+0.099999902 mm at 5.200 mm**. These are hypothetical *inner* diameters, not guaranteed bore sizes or device recommendations. Off-centre pose, tilt across a finite length, manufacturing tolerances, seals, collision margins and tracking error are not included. [Clearance calculation](raw/audit.json)

## Official validation and rerun

The pinned [Khronos glTF-Validator](https://github.com/KhronosGroup/glTF-Validator) **2.0.0-dev.3.10** produced **0 errors, 0 warnings, 5 infos, 14 hints** on **each** asset. The five `NODE_EMPTY` infos name the intended leaf datum nodes 6–10; fourteen `BUFFER_VIEW_TARGET_MISSING` hints concern the existing geometry views. Both message lists are identical; no issue types were suppressed, severity-overridden or truncated. No attempt was made to “fix” the frozen original. [Raw frozen report](raw/khronos_frozen.json) · [raw animated report](raw/khronos_animated.json) · [issue equality and negative control](raw/validation_checks.json)

The run used Python 3.13.5, NumPy 2.5.5, Node v25.9.0 and Three.js 0.180.0. The optional STEP check used OCP 8.0.1.1. The [npm lockfile](package-lock.json) records both tarballs and their integrity hashes; the [validator build receipt](raw/validator_build.json) includes tarball SHA-256 `4e03dbdc3bc0d1342afd5d2d7ae341a7e3474502ccb872b02dbbaddaee0fdec6` and the installed engine/entry-point hashes. [Python runtime](raw/audit.json) · [Node/Three runtime](raw/three_crosscheck.json) · [OCP runtime](raw/shaft_step.json)

Run in a shell **from this `motion-render/` directory**. This procedure installs no modules into the checkout. Supply real GLB bytes, not a Git LFS pointer. Replace the two example paths; the replay refuses an existing output directory. Install NumPy in your Python environment if absent (tested `numpy==2.5.5`).

```sh
export MOTION_NPM_ROOT="$(mktemp -d)"
cp package.json package-lock.json "$MOTION_NPM_ROOT/"
npm ci --prefix "$MOTION_NPM_ROOT" --ignore-scripts --no-audit --no-fund
FROZEN=/absolute/path/to/grasper_closed.glb
DELIVERED=/absolute/path/to/grasper_animated.glb
python reproduce.py "$FROZEN" "$MOTION_NPM_ROOT/rebuild" --compare "$DELIVERED"
# Add --archive /path/to/desktop-grasper-handoff.zip to check the original desktop ZIP member.
# Optional independent CAD check (requires OCP):
# python check_shaft_step.py /path/to/parts/grasper_shaft.step "$MOTION_NPM_ROOT/shaft_step.json"
```

- [Baker](bake_grasper.py): standard-library-only, deterministic, SHA-locks the source and refuses to overwrite a nonidentical destination. [Independent decoder](audit_grasper.py): scene traversal, indices, transformed normals, radial/convex-hull test, transforms at every key and midpoint. [Second loader](crosscheck_three.mjs): loads actual assets in Three.js without Unity, checks hierarchy and geometry arrays, then cross-checks every position/normal at all frames. [Replay entry point](reproduce.py) regenerates reports and verifies a deliberately invalid matrix-target fixture in temporary storage.
- **Use the official validator alone on any subsequent self-contained GLB:** with the same `$MOTION_NPM_ROOT`, run `node validate_glb.cjs /path/to/another.glb /path/to/new-report.json`. It writes the complete official report and prints the input SHA-256, size, engine version and all severity counts; exit `1` = validation errors, `2` = run/IO failure. Raw [frozen](raw/khronos_frozen_run.json) / [animated](raw/khronos_animated_run.json) run receipts are included. [Reusable wrapper](validate_glb.cjs)

**Untested in Unity:** import settings, animation naming/bindings after importer conversion, play mode, controller/rig interaction, active-vs-procedural animation ownership, runtime draw calls, frame time, collision response and physical device fit. For pickup, use scale `(1,1,1)`, sample 0/1/2 s, inspect both jaw pivots and marker gap, and inspect the Frame Debugger separately; these are acceptance checks, not claimed outcomes. [Instrument contract](../../../TOOL_SPEC.md)
