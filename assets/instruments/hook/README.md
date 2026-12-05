# Fixed L-hook | `hook`

> **Draft delivery status: GLBs not uploaded; not ready for Unity.** The loose metadata, generator and checks are on this branch. Use an authenticated LFS checkout to add the actual files, then verify them independently as described in `PICKUP_STATUS.md`.

Original rigid simulation asset for `chole_cvs`. No vendor geometry, moving joints, thermal/electrical model or Unity changes. The **active marker is off the shaft axis** and lies on the free-end rim. Its height, not the length of an imaginary hinge, matches the accepted grasper. See the [loose frames](frames.json), [adapter profile](physics_profile.json) and [grasper reference](../grasper/frames.json).

The local review package includes a rendered inspection sheet; the optional render steps below regenerate it.

**Handoff:** Use one `hook.glb` at unit scale, with `frames.json` and `physics_profile.json` beside it. The [companion guide](companion/START_HERE_B-William.md) describes proxy attachment, finite face eligibility and test limits. The [asset contract](../TOOL_SPEC.md) puts the proxy and labels in a separate companion. `hook-companion.zip` and the expanded `companion/` are equivalent; [`SHA256SUMS.txt`](companion/SHA256SUMS.txt) covers each member except itself. The companion ZIP is for the contract, **not** a substitute transport for the primary GLB. Do not open the proxy as a second instrument.

### Geometry and acceptance

| Measured or authored quantity | Value |
|---|---|
| Root & basis | Shaft centre at handle junction; RH glTF in metres, +Z distal, +Y up, +X transverse. |
| Straight insulated shaft | Ø5.000 × 325.500 mm, root z = 0…325.5 mm, same as the [analytic reference shaft](../grasper/companion-v2/motion-render/raw/shaft_step.json). |
| Distal reference & working reach | Fixed station z = 330.000 mm; no physical hinge. Active rim `(0, −1.900, 353.200)` mm, hence **353.200 mm axial reach**. Free-end pole `(0, −2.450, 352.650)` mm. |
| L geometry | 90° bend, Ø1.100 mm circular section; 1.450 mm centreline radius, **0.900 mm inside radius**. Fitted to 19 exported meridian vertices: 0.8999998 mm; smallest chord apothem 0.8991428 mm. |
| Eligible contact surface | **640 indexed faces / 5.41571789 mm²**, one connected surface. Inner heel sector + limb strip + last 0.45 mm band and rounded free end; the remaining faces are inactive. |
| Visual cost | **7,968 triangles**, four rigid mesh nodes, seven indexed material primitives per applicable pass; not measured Unity draw calls. Opaque single-sided metallic-roughness, vertex normals, no textures or animation. |
| Full bounds | Width 21.875 mm, height 23.200 mm, overall length 479.200 mm including the 126.000 mm proximal handle. |

Numbers above are from [the independent indexed-mesh audit](companion/verification/geometry.json) and [the indexed contact definition](companion/hook_contact_reference.json). The [Khronos visual report](companion/verification/khronos_hook.json) and [proxy report](companion/verification/khronos_proxy_reference.json) both record **0 errors, warnings, infos and hints**. Original modelling source is [build.py](source/build.py).

### What fits

Two ideal parallel walls have a normal transverse to the tool axis. Rotate the tool about +Z; permit a lateral shift to centre its projected support interval. Values below are **total slack**, not per-wall clearance. The all-roll bound is the XY convex-hull diameter, not a sample of favorable rolls. [Projection intervals and centered-axis widths](companion/verification/geometry.json)

| Geometry / wall normal | Width | Slack in 4.9 mm | Slack in 5.7 mm |
|---|---:|---:|---:|
| Metal only, normal +X (edge-on) | 1.100 mm | 3.800 mm | 4.600 mm |
| Complete end z ≥ 330 mm, normal +X | 3.200 mm | 1.700 mm | 2.500 mm |
| Complete end z ≥ 330 mm, worst roll with lateral centering | 4.675513 mm | 0.224487 mm | 1.024487 mm |
| Straight shaft, nominal diameter | **5.000 mm** | **−0.100 mm** | 0.700 mm |

At +Y the full end spans −2.450 to +2.225514 mm; if the shaft axis must stay exactly on the slot midplane, the tight fixture has **zero** per-side reserve on one wall. Meter-scale envelopes use the actual eccentric neck and terminal, not a sphere. The root-to-330 transition is not part of the narrower working-end claim. These are rigid static geometry checks, **not** dynamic passage or cannula clearance. [Measured bounds](companion/verification/geometry.json)

### Local case witnesses

The requested engineering fixtures stay at **4.9 and 5.7 mm**. They are rounded from centreline-sample distance minus nominal 2.000/1.250 mm tube radii (4.874 and 5.674 mm), not necessarily exact distances between triangle faces. The following independent test includes only the two hand-modelled teaching tubes. The shaft and the rest of the case are deliberately excluded. [Case fixture inputs, poses and distances](companion/verification/case_fixtures.json)

| Case | Tube representation used | Tube–tube face distance | Smallest verified end-to-wall distance in selected static pose |
|---|---|---:|---:|
| 001 | Both **actual repository GLBs**, locally cached and SHA-256 matched to the base | 5.499740 mm | **2.175831 mm** |
| 004 | Meshes **reconstructed** from that revision’s 25-point centreline JSON using the project’s 12-sided ring algorithm; actual GLB bytes not used | 5.743629 mm | **2.373914 mm** |

For each case, the marked rim is centred between the nearest tube surface witnesses, +X is aligned with that gap and the two transverse shaft directions are tested. The chosen fixture has positive triangle-to-triangle distance and no intersection or enclosure for either working-end body against either tube. **One pose, not every pose.** No case imagery, segmentation or meshes are included. Rerun against hash-matched actual case 004 files before calling its result an exact-mesh confirmation. [Fixture script](source/check_cases.py) · [Project tube method](../../../pipeline/model_cystic.py)

### Reproduce, offline

From this tool directory, with the packages in [`source/requirements.txt`](source/requirements.txt) and the official local Khronos npm package pinned in [`source/package-lock.json`](source/package-lock.json):

```sh
python source/build.py                   # writes visual, proxy and JSON; no asset download
python source/check_geometry.py          # independently decodes both GLBs; exits non-zero on failure
node source/validate_glb.cjs              # local validator only; official unfiltered reports
python source/check_cases.py --assets ../../ --output case-local-report.json
# Optional: also pass --exact-dir <private-folder> with case_001/ and case_004/ real GLB pairs.
# The default assets/ paths are read-only. A pointer is not a GLB; reconstructions are labelled.
```

Use a scratch destination for case replays: exact-mesh and reconstructed runs are intentionally distinguished. Both scripts resolve tool data relative to their own location. The pinned package can be installed in `source/` from your approved dependency cache; the validator also supports `NODE_PATH` pointing to an already installed module. Blender 4.3.2 CPU was used for the optional inspection sheet:

```sh
blender -b -t 3 --python-exit-code 1 --python source/render_review.py -- review-views
python source/make_sheet.py review-views
python source/package_companion.py
```

The [project physics template](../grasper/physics_profile.json) remains unchanged. Check the loose release files with `sha256sum -c SHA256SUMS.txt` from this directory. The proxy is an asset-side reference, not an installed collider. Importer hierarchy, mounted tip, contact filtering, telemetry, performance and gameplay remain **untested in Unity/OpenXR**. No remote or LFS publication is implied by this folder.

### Exact-mesh confirmation

A follow-up run used both actual SHA-verified tube GLBs for both current cases. The minimum working-end distance to either wall in the single selected static pose was **2.175831 mm for case_001** and **2.374154 mm for case_004**. The reconstructed 004 result above remains for comparison. These are static poses, not a dynamic approach or Unity test. [Exact-wall input hashes, poses and distances](qa/exact-walls-recheck.json).
