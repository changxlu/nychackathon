# Clip applier · visual and frame evidence

**For B-William and Devin:** import `../../clip_applier.glb` at unit scale and keep its eight-node hierarchy. It already contains one open clip. Use `../clip_applier_frames.json` for the six primary frame poses, mount instructions, auxiliary socket, open/full-stroke witnesses and aperture definitions. Use the separate contact/proxy companion records for active finite regions; the diagrams are not colliders. The [project instrument contract](https://github.com/changxlu/nychackathon/commit/1122879cd850a1900951158c5926c84d1d949bde) is the naming and budget reference.

- `instrument_overview.png`: final GLB with measured root, grip, pivot and default port projected into the actual render camera.
- `clip_seat_detail.png`: loaded and fully formed states at the same camera and scale. In the lower-left x=0 section, dashed outlines are loaded and filled sections are formed. The right view slices the **upper** shoe and clip arm at root z = 342 mm (12 mm beyond the pin); it is a true transverse section, not a projected edge or an exaggerated gap. The section panels have independent magnifications and equal scale along both axes within each panel.

## What moved, and where

Right-handed glTF +Z distal, +Y up. Positions in the JSON are **metres** and quaternion order is **XYZW, local-to-root**. Both rigid jaws are already children of `clip_applier_root`, each with an identity rest rotation and origin at `(0, 0, 0.330) m`. The negative-X proximal tang identifies `clip_applier_jaw_left` (upper); the positive-X tang identifies `clip_applier_jaw_right` (lower). A command is **absolute**, not incremental.

| Quantity | Loaded / `c=0` | Full stroke / `c=1` |
|---|---:|---:|
| Upper / lower node rotation about local +X | 0° / 0° | +7.5° / −7.5° |
| Upper / lower signed seat pitch measured from +Z | +10.204° / −10.204° | +2.704° / −2.704° |
| Included angle **between seat tangents** | 20.408° | **5.408°** |
| Maximum jaw-nose +Z reach from root | 347.720 mm | **348.074 mm** |
| Paired inner clip-end vertex separation in Y | 5.600 mm | **1.693 mm** |
| Farthest **clip** vertex +Z reach from root | 347.000 mm | 347.275 mm |

The two jaws have **15° of relative angular travel, not 15° of final opening**. On each jaw, zero-based triangles 56–59 are the finite, flat central seat, not the whole shoe or both lips. A least-squares fit to those triangles confirms the nominal upper bed `y = 0.18 z + 0.16` in jaw-local mm, i.e. `atan(0.18) ≈ 10.204°`; the lower bed is mirrored. At the full stroke, subtract 7.5° per side. The separate forward edge chamfer (central nose face 96 on the upper jaw) is 27.751° to +Z open and 20.251° after travel; these are **not** the seat angle or a cutting angle. There is no cutting blade.

The fixed closed-tip datum is the centre between the most distal **posed jaw edges**, found by scanning all final vertex positions after rigid rotation. Its supporting edge can change between states. It is a virtual reach point—usually in air—not the clip tip, tissue contact or trigger. The shaft-axis origin is root zero. The trocar defaults to z = 0.160500 m because two matching 40-point r = 2.5 mm rings and 80 axial side triangles define the straight span z = 0 to 0.321000 m. Recompute the station from the scenario port; reject out-of-span or excessive transverse residual. The distal housing is **Ø6.70 mm**, not a 5 mm passage envelope.

The grip is at `(0, −0.048018, −0.054008) m`, inside the proximal handle aperture. The x=0 median slice isolates the actual inner outline; its bounding-box centre and principal direction of equal-arc boundary samples give the frame. The resulting X-axis tilt is −17.086°. It is not a measured hand or OpenXR grip pose. Calibrate the external controller offset separately.

### Clip state

The socket `clip_applier_root/clip_applier_clip_mount` is at `(0,0,0.33665) m`. Its only child is the separate `clip_applier_clip`, with identity child transform. The `Formed` mesh target retains both original POSITION and NORMAL deltas. Use normalized weight `c`. The [project-pinned glTFast morph builder](https://github.com/needle-mirror/com.unity.cloud.gltfast/blob/049f834773768da9069e5b7a9148b4c3082fa14c/Runtime/Scripts/MorphTargetsGenerator.cs#L442-L446) authors its full shape at **1**, not 100. For another importer, verify the actual frame weight before use. On an authorized deployment event, hold the final morph and reparent only the clip, preserving its world pose. A clip-seat contact is not a tissue hit. No baked track is required or included.

## Validation and limits

| Visible part | glTF attribute vertices | Indexed triangles |
|---|---:|---:|
| Shaft | 792 | 908 |
| Left / upper jaw | 351 | 334 |
| Right / lower jaw | 351 | 334 |
| Hinge | 480 | 476 |
| Handle | 2,814 | 3,382 |
| Detachable clip | 166 | 152 |
| **One loaded tool** | **4,954** | **5,586** |

Every visible mesh has one indexed primitive and its own opaque, single-sided metallic-roughness `<part>_surface` PBR material. Six primitives per single base pass is a **render submission estimate**, not a measurement of Unity draw calls. The visual is below the 9,008-triangle comparison budget; no extra LOD was needed. Position-welded render meshes have one closed, consistently wound, positive-volume body per part and no zero-area triangle; the formed clip also passes those tests. These are render meshes, not collision or manufacturing solids.

`khronos_prototype.json` and `khronos_visual.json` are verbatim, unfiltered reports from the [official Khronos gltf-validator npm distribution](https://registry.npmjs.org/gltf-validator/-/gltf-validator-2.0.0-dev.3.10.tgz), version `2.0.0-dev.3.10`: **zero errors, warnings, infos or hints, not truncated**, both files. Each `_run.json` ties the report to its input SHA and version. No normal repair was necessary: the largest base normal length deviation is < 4.5×10⁻⁸; the largest reconstructed fully formed normal deviation is < 3.7×10⁻⁸. The on-disk 156,396-byte BIN chunk and all data accessors, original PBR factors and index order match exactly. `provenance.json` records the hashes. The approved original is independently recoverable and the conversion replays byte-for-byte.

**Do not use the morph as a tissue or mechanics model.** The clip stays open at full stroke and its mesh volume drops from 7.337 to 2.372 mm³ (~68%); this is the inherited virtual approximation, not plastic-deformation physics. Over 101 symmetric stroke samples the registered outer straight-arm vertices were up to 0.000412 mm into, or 0.000857 mm away from, the moving ideal flat bed. Because a linear morph tracks a chord and the jaws rotate, do not treat continuous perfect seating as established. On five separately tested symmetric render-mesh configurations, `mesh_audit.json` also records all 15 part pairs: the fixed collar/shaft has ~0.007948 mm³ overlap at their static coupling, and the largest sampled clip–jaw overlap is ~0.001424 mm³ per side at c=0.25. These are tessellated Boolean volumes, not contact force or runtime collider results. Tiny endpoint slivers on coincident bed faces are precision-sensitive. No sampled positive overlap was found between the two jaws. Unit-scale Blender import was exercised: its independent evaluated jaw and clip distal limits matched the parsed GLB within 0.0002 mm at both endpoints (`render_verification.json`). **Unity import, controller calibration, XR frame rate, tissue attachment, deployment logic, clinical fit and forces are untested.**

## Reproduce without a project checkout

Keep `clip_applier.glb` one level above the unpacked companion directory. From this `visual/` directory (or pass an explicit `--asset` to the Python commands):

```sh
export PYTHONDONTWRITEBYTECODE=1
# Python 3.13; install the versions in requirements.txt in your own environment.
python verify_provenance.py    # reconstructs historical bytes and forward replay in a temp directory
python measure_visual.py      # recomputes & compares both frame and mesh JSON files, including Boolean sweep
# If you own a separate copy, --write regenerates its two JSON files.
```

`verify_provenance.py` can additionally compare an independent extracted prototype using `--prototype path/to/legacy.glb`, and an untouched historical package using `--historical-archive path/to/surgical-instrument-assets.zip`. For an explicit one-way rebuild: `python convert_prototype.py path/to/legacy.glb --out /tmp/rebuilt.glb`. It rejects writes to legacy `unity` paths.

```sh
# Official validator in a scratch folder; report carries every severity, no ignore list.
work=$(mktemp -d); cp package.json package-lock.json "$work/"; npm ci --prefix "$work" --ignore-scripts
MOTION_NPM_ROOT="$work" node validate_glb.cjs ../../clip_applier.glb "$work/khronos_visual.json"
cmp khronos_visual.json "$work/khronos_visual.json"

# Blender 4.3.2 CPU Cycles, local DejaVu fonts and Pillow; no baked pose file necessary.
mkdir -p "$work/passes" "$work/plates"
blender -b --factory-startup --disable-autoexec -t 6 --python-exit-code 1 \
  --python render_studio.py -- ../../clip_applier.glb "$work/passes"
python compose_plates.py "$work/passes" --out "$work/plates"
```

The Blender script checks evaluated world geometry at open and formed endpoints, not just the requested transform values. GPU, renderer and font versions can change image pixels; use the numerical evidence and full-mesh fingerprints for geometry identity. All coordinates, diagrams and deformation examples are for virtual educational integration only.
