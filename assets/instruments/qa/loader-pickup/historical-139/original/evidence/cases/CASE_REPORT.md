# Scissors span and scene-budget evidence

**Decision:** The open scissors span the authored transverse surface of both synthetic targets throughout both cases. They do **not** guarantee a finite fit for every plane normal to the runtime helper line: the case_004 duct fails the centered finite-envelope test; the case_004 artery also fails the straight width test. This is an offline mesh result for two explicit orientation families, not a clinical or Unity outcome. [Tube construction](https://github.com/changxlu/nychackathon/blob/ffee2b904f1d0d367354ca3eb38b1cf09a3a2db8/pipeline/model_cystic.py#L26-L71) · [Runtime centerline fit](https://github.com/changxlu/nychackathon/blob/ffee2b904f1d0d367354ca3eb38b1cf09a3a2db8/unity/Assets/Scripts/Runtime/Chole/TubeModel.cs#L135-L195).

## What is the target?

The task names `divide_duct` and `divide_artery`; the design ties each to its structure with clips on either side, not an authored world point. The pinned scissors code reports the contacted structure on closure, and the tube helper estimates a 0–1 arc coordinate from vertices; neither case manifest specifies a clip pair, fixed cut coordinate, prescribed plane normal or specific axial fraction. The quarter/half/three-quarter sections supplied here are diagnostics only. The acceptance envelope sweeps the **entire [0,1] tube**, including endpoint neighborhoods, rather than choosing a narrow nearby slice. [Contract](https://github.com/changxlu/nychackathon/blob/ffee2b904f1d0d367354ca3eb38b1cf09a3a2db8/contracts/tasks/chole_cvs.json#L3-L13) · [Task design, including clip-side rule](https://github.com/changxlu/nychackathon/blob/ffee2b904f1d0d367354ca3eb38b1cf09a3a2db8/unity/docs/chole-cvs-design.md#L51-L73) · [Actual contact logic](https://github.com/changxlu/nychackathon/blob/ffee2b904f1d0d367354ca3eb38b1cf09a3a2db8/unity/Assets/Scripts/Runtime/Instruments/Scissors.cs#L64-L88) · [001 manifest](https://github.com/changxlu/nychackathon/blob/ffee2b904f1d0d367354ca3eb38b1cf09a3a2db8/assets/case_001/manifest.json) · [004 manifest](https://github.com/changxlu/nychackathon/blob/ffee2b904f1d0d367354ca3eb38b1cf09a3a2db8/assets/case_004/manifest.json).

## Finished span and margins

Both final visual GLBs were independently posed **22° per blade (44° included)**, and their limiting active regions matched the companion’s clipped visual triangles. The actual +Y gap at the interior blade station **12.5 mm distal to the hinge** is **9.771875 mm**. Across the entire **10.5–14.5 mm** band the guaranteed free +Y slot is **8.072856 mm**; over 9–15 mm it is **6.726844 mm**. These are full-material projections across X, not tip-to-tip spacing or bypass-face separation. Input digests and edge witnesses are in `finished-margins.json`.

**How to read the two margin columns:** station and band values are **total linear/diametral** +Y clearances: measured free gap minus maximum all-roll projected breadth. They do not imply a finite fit. The last column is instead the **per-side radial reserve** for the complete centered finite section; it is not half the preceding band margin. It includes lost active-blade length in Z. Zero is tangency; negative fails the stated guarantee. No circumference arc length is reported.

### A. Transverse to the actual modeled tube

| Case / target | Whole-range maximum breadth¹ (mm) | Required centered radius¹ (mm) | Total at 12.5 mm station (mm) | Total over 10.5–14.5 band (mm) | Finite per-side reserve (mm) |
|---|---:|---:|---:|---:|---:|
| [case_001 / duct](https://github.com/changxlu/nychackathon/blob/ffee2b904f1d0d367354ca3eb38b1cf09a3a2db8/assets/case_001/cystic_duct.glb) | 4.004 | 2.006 | +5.768 | +4.069 | **+1.244** |
| [case_001 / artery](https://github.com/changxlu/nychackathon/blob/ffee2b904f1d0d367354ca3eb38b1cf09a3a2db8/assets/case_001/cystic_artery.glb) | 2.501 | 1.252 | +7.271 | +5.572 | **+1.998** |
| [case_004 / duct](https://github.com/changxlu/nychackathon/blob/ffee2b904f1d0d367354ca3eb38b1cf09a3a2db8/assets/case_004/cystic_duct.glb) | 4.012 | 2.017 | +5.760 | +4.061 | **+1.233** |
| [case_004 / artery](https://github.com/changxlu/nychackathon/blob/ffee2b904f1d0d367354ca3eb38b1cf09a3a2db8/assets/case_004/cystic_artery.glb) | 2.503 | 1.254 | +7.269 | +5.570 | **+1.996** |

### B. Conservative union, including runtime-fitted normals

| Case / target | Whole-range maximum breadth¹ (mm) | Required centered radius¹ (mm) | Total at 12.5 mm station (mm) | Total over 10.5–14.5 band (mm) | Finite per-side reserve (mm) |
|---|---:|---:|---:|---:|---:|
| [case_001 / duct](https://github.com/changxlu/nychackathon/blob/ffee2b904f1d0d367354ca3eb38b1cf09a3a2db8/assets/case_001/cystic_duct.glb) | 4.051 | 2.150 | +5.721 | +4.022 | **+1.100** |
| [case_001 / artery](https://github.com/changxlu/nychackathon/blob/ffee2b904f1d0d367354ca3eb38b1cf09a3a2db8/assets/case_001/cystic_artery.glb) | 2.510 | 1.307 | +7.262 | +5.563 | **+1.943** |
| [case_004 / duct](https://github.com/changxlu/nychackathon/blob/ffee2b904f1d0d367354ca3eb38b1cf09a3a2db8/assets/case_004/cystic_duct.glb) | 5.803 | 4.010 | +3.969 | +2.270 | **−0.760** |
| [case_004 / artery](https://github.com/changxlu/nychackathon/blob/ffee2b904f1d0d367354ca3eb38b1cf09a3a2db8/assets/case_004/cystic_artery.glb) | 12.091 | 10.243 | −2.319 | −4.018 | **−6.993** |

¹ Width and centered radius are separately maximized over all stations and outward-rounded to 0.001 mm before subtraction; they need not occur together. For A the section normal follows a segment joining successive centroids of the actual 12-vertex rings; B also covers the default 24-segment fitted polyline. No runtime rule requires a blade to be normal to this estimate. No other section orientations, deformations, physical ports or patient-specific physiology are inferred. [Authored ring construction](https://github.com/changxlu/nychackathon/blob/ffee2b904f1d0d367354ca3eb38b1cf09a3a2db8/pipeline/model_cystic.py#L26-L71) · [Runtime line and capsule use](https://github.com/changxlu/nychackathon/blob/ffee2b904f1d0d367354ca3eb38b1cf09a3a2db8/unity/Assets/Scripts/Runtime/Chole/CholeScene.cs#L195-L220) · [Default resolution](https://github.com/changxlu/nychackathon/blob/ffee2b904f1d0d367354ca3eb38b1cf09a3a2db8/unity/Assets/Scripts/Runtime/Chole/CholeConfig.cs#L63-L69).

**Why case_004 differs.** At fitted fraction **0.9180**, the duct makes one oblique contour (3.923–5.803 mm across orientations). The width fits the blade band, but centered all-roll occupancy does not. At fitted fraction **0.7900**, the artery plane meets the curved tube twice. The loop containing the station center is 2.449–3.934 mm; the other is 2.464–4.652 mm. Together they span **12.090 mm** in the worst direction—not the local artery diameter. The full-plane guarantee retains both loops. This does not establish that an individual chosen loop/roll cannot fit; it prevents claiming that *every* fitted-normal cut plane fits. `case-qa.json` gives every witness’s connected-loop widths and whether the station center is in each loop. [004 duct surface](https://github.com/changxlu/nychackathon/blob/ffee2b904f1d0d367354ca3eb38b1cf09a3a2db8/assets/case_004/cystic_duct.glb) · [004 artery surface](https://github.com/changxlu/nychackathon/blob/ffee2b904f1d0d367354ca3eb38b1cf09a3a2db8/assets/case_004/cystic_artery.glb).

### Actual local sections and directions

The table is the half-arc **example in authored coordinates**, never the acceptance substitute. Minimum Feret is the narrowest parallel supporting-line gap in the section plane; maximum Feret is its widest, realized by a diametral pair. Widths along any specified unit direction `d` are `max(p·d) − min(p·d)`. `case-inputs.json` gives each XYZ center in **glTF metres**, plane normal, deterministic orthonormal U/V and min/max directions, signed (u,v) hull points in **mm** and the two basis-direction widths at 25%, 50%, 75% and both worst witnesses. `case-qa.json` separates closed local loops where the plane intersects more than one.

| Case / mesh | Example section min / max (mm) | Directional projections U / V (mm) | Case-space center (m, XYZ) | Unit normal (XYZ) |
|---|---:|---:|---|---|
| [case_001/cystic_duct](https://github.com/changxlu/nychackathon/blob/ffee2b904f1d0d367354ca3eb38b1cf09a3a2db8/assets/case_001/cystic_duct.glb) | 3.8616 / 3.9999 | 3.9578 / 3.9601 | -0.025537, 0.014190, 0.025224 | -0.8813, 0.4247, -0.2070 |
| [case_001/cystic_artery](https://github.com/changxlu/nychackathon/blob/ffee2b904f1d0d367354ca3eb38b1cf09a3a2db8/assets/case_001/cystic_artery.glb) | 2.4140 / 2.5000 | 2.4938 / 2.4932 | -0.009026, 0.018307, 0.020837 | -0.6282, 0.7649, 0.1424 |
| [case_004/cystic_duct](https://github.com/changxlu/nychackathon/blob/ffee2b904f1d0d367354ca3eb38b1cf09a3a2db8/assets/case_004/cystic_duct.glb) | 3.8596 / 3.9999 | 3.9956 / 3.9987 | -0.008540, 0.041528, 0.013686 | -0.9664, -0.0612, -0.2495 |
| [case_004/cystic_artery](https://github.com/changxlu/nychackathon/blob/ffee2b904f1d0d367354ca3eb38b1cf09a3a2db8/assets/case_004/cystic_artery.glb) | 2.4130 / 2.5000 | 2.4293 / 2.4313 | 0.005331, 0.038410, 0.010055 | -0.1946, 0.9603, -0.1999 |

### Finite-section method

The local tube normal maps to tool +X and the transverse section to its YZ plane; every in-plane roll is bounded. Each target point is enclosed by a disk centered on its own section plane origin. Both disk and slot centers coincide at tool root **(Z,Y) = (342.500, -0.957586) mm**. The full-GLB triangles of upper, lower and all other tool solids are projected across X. The closest planar solid distances are **4.808970, 4.156751, 10.686645 mm** respectively. Both finite active edge maps project continuously through the common Z interval **332.947849–345.750481 mm**. Distance to its distal end limits the guaranteed centered disk radius to **3.250481 mm**. This checks a finite 2D outline, not the volume of a curved/deforming tube over the blade thickness, motion, cuts, neighboring structures or a safe physical approach. The cut rule in code is not replaced by any of these geometric tests. [Runtime behavior](https://github.com/changxlu/nychackathon/blob/ffee2b904f1d0d367354ca3eb38b1cf09a3a2db8/unity/Assets/Scripts/Runtime/Instruments/Scissors.cs#L64-L88).

### Why these bounds are continuous rather than a grid estimate

The 302 raw vertices and indexed 600 triangles of each target were read from the verified LFS object, instantiated through its main-scene parent transforms. All four target transforms are identity; they share case coordinates and are hand-modeled. No raw-CT affine, second scale/offset or extra mirror was applied. Only the runtime-line replay uses the one glTFast X reflection into Unity metres and back. [Loader coordinate contract](https://github.com/changxlu/nychackathon/blob/ffee2b904f1d0d367354ca3eb38b1cf09a3a2db8/unity/Assets/Scripts/Runtime/CaseLoader.cs#L10-L21) · [Synthetic mesh definition](https://github.com/changxlu/nychackathon/blob/ffee2b904f1d0d367354ca3eb38b1cf09a3a2db8/pipeline/model_cystic.py#L26-L71).

On each straight centerline segment the normal is fixed. Sweep its plane from one endpoint to the next, including every mesh-vertex projection and both segment bounds. Between consecutive projections each crossed edge point and the center are affine in station. For a fixed edge pair, their distance is convex; the distance to the center is also convex. Their maxima therefore occur at included interval endpoints. We take all edge pairs / radii, retain coplanar extreme vertices and use both incident segment normals at a knot. Upper bounds cover the entire piecewise-normal family, not every smooth interpolated normal or arbitrary oblique plane. The local basis is `U = normalize(e − n(n·e))`, choosing the least-aligned case axis `e`; `V = n × U`. Widths use every intersected contour, not a selected nearest branch.

The fitted-family check uses the pinned C# `FitCentreline` method compiled unchanged with .NET 8 vector/math shims, plus independent float and double reconstructions. It is not a Unity/glTFast runtime test. Four watertight, consistently wound surfaces; 25 current GLBs independently recounted with `trimesh`; **1152** interior planes independently checked; independent triangle-plane witness discrepancies **<0.000001 mm** (numerical agreement, not physical accuracy). [Pinned fitted-line code](https://github.com/changxlu/nychackathon/blob/ffee2b904f1d0d367354ca3eb38b1cf09a3a2db8/unity/Assets/Scripts/Runtime/Chole/TubeModel.cs#L135-L195).

## Scene budget — submitted geometry, one pass

The accounting scene is the **requested fixture**, not a claim about a live desktop camera: all manifest structures, external body display surface, one room, one table and the listed tool instances, without camera culling. Count one glTF TRIANGLES primitive per reachable renderer occurrence (including nonzero-alpha glazing and any shared mesh instances); do not count double-sided shading, morph targets, physics/semantic/debug geometry, UI, shadows, stereo views or unspecified runtime spawns as extra scene geometry. All source hashes, renderer paths and primitive counts are in `case-inputs.json`. [Whole-scene limit](https://github.com/changxlu/nychackathon/blob/ffee2b904f1d0d367354ca3eb38b1cf09a3a2db8/AGENTS.md#L25-L36) · [Instrument counting rule](https://github.com/changxlu/nychackathon/blob/ffee2b904f1d0d367354ca3eb38b1cf09a3a2db8/assets/instruments/TOOL_SPEC.md#L6-L10) · [Pinned full scene including body and table](https://github.com/changxlu/nychackathon/blob/ffee2b904f1d0d367354ca3eb38b1cf09a3a2db8/pipeline/README.md#L183-L190).

| Visible item (one per scene unless stated) | case_001 | case_004 |
|---|---:|---:|
| liver.glb | [30,000](https://github.com/changxlu/nychackathon/blob/ffee2b904f1d0d367354ca3eb38b1cf09a3a2db8/assets/case_001/liver.glb) | [30,000](https://github.com/changxlu/nychackathon/blob/ffee2b904f1d0d367354ca3eb38b1cf09a3a2db8/assets/case_004/liver.glb) |
| gallbladder.glb | [6,000](https://github.com/changxlu/nychackathon/blob/ffee2b904f1d0d367354ca3eb38b1cf09a3a2db8/assets/case_001/gallbladder.glb) | [6,000](https://github.com/changxlu/nychackathon/blob/ffee2b904f1d0d367354ca3eb38b1cf09a3a2db8/assets/case_004/gallbladder.glb) |
| cystic_duct.glb | [600](https://github.com/changxlu/nychackathon/blob/ffee2b904f1d0d367354ca3eb38b1cf09a3a2db8/assets/case_001/cystic_duct.glb) | [600](https://github.com/changxlu/nychackathon/blob/ffee2b904f1d0d367354ca3eb38b1cf09a3a2db8/assets/case_004/cystic_duct.glb) |
| cystic_artery.glb | [600](https://github.com/changxlu/nychackathon/blob/ffee2b904f1d0d367354ca3eb38b1cf09a3a2db8/assets/case_001/cystic_artery.glb) | [600](https://github.com/changxlu/nychackathon/blob/ffee2b904f1d0d367354ca3eb38b1cf09a3a2db8/assets/case_004/cystic_artery.glb) |
| common_bile_duct.glb | [600](https://github.com/changxlu/nychackathon/blob/ffee2b904f1d0d367354ca3eb38b1cf09a3a2db8/assets/case_001/common_bile_duct.glb) | [600](https://github.com/changxlu/nychackathon/blob/ffee2b904f1d0d367354ca3eb38b1cf09a3a2db8/assets/case_004/common_bile_duct.glb) |
| stomach.glb | [1,500](https://github.com/changxlu/nychackathon/blob/ffee2b904f1d0d367354ca3eb38b1cf09a3a2db8/assets/case_001/stomach.glb) | [1,500](https://github.com/changxlu/nychackathon/blob/ffee2b904f1d0d367354ca3eb38b1cf09a3a2db8/assets/case_004/stomach.glb) |
| colon.glb | [1,500](https://github.com/changxlu/nychackathon/blob/ffee2b904f1d0d367354ca3eb38b1cf09a3a2db8/assets/case_001/colon.glb) | [1,500](https://github.com/changxlu/nychackathon/blob/ffee2b904f1d0d367354ca3eb38b1cf09a3a2db8/assets/case_004/colon.glb) |
| duodenum.glb | [800](https://github.com/changxlu/nychackathon/blob/ffee2b904f1d0d367354ca3eb38b1cf09a3a2db8/assets/case_001/duodenum.glb) | [800](https://github.com/changxlu/nychackathon/blob/ffee2b904f1d0d367354ca3eb38b1cf09a3a2db8/assets/case_004/duodenum.glb) |
| pancreas.glb | [798](https://github.com/changxlu/nychackathon/blob/ffee2b904f1d0d367354ca3eb38b1cf09a3a2db8/assets/case_001/pancreas.glb) | [800](https://github.com/changxlu/nychackathon/blob/ffee2b904f1d0d367354ca3eb38b1cf09a3a2db8/assets/case_004/pancreas.glb) |
| portal_vein_and_splenic_vein.glb | [800](https://github.com/changxlu/nychackathon/blob/ffee2b904f1d0d367354ca3eb38b1cf09a3a2db8/assets/case_001/portal_vein_and_splenic_vein.glb) | [796](https://github.com/changxlu/nychackathon/blob/ffee2b904f1d0d367354ca3eb38b1cf09a3a2db8/assets/case_004/portal_vein_and_splenic_vein.glb) |
| body.glb | [4,032](https://github.com/changxlu/nychackathon/blob/ffee2b904f1d0d367354ca3eb38b1cf09a3a2db8/assets/case_001/body.glb) | [5,904](https://github.com/changxlu/nychackathon/blob/ffee2b904f1d0d367354ca3eb38b1cf09a3a2db8/assets/case_004/body.glb) |
| environment.glb | [29,722](https://github.com/changxlu/nychackathon/blob/ffee2b904f1d0d367354ca3eb38b1cf09a3a2db8/assets/environments/charite_or/environment.glb) | [29,722](https://github.com/changxlu/nychackathon/blob/ffee2b904f1d0d367354ca3eb38b1cf09a3a2db8/assets/environments/charite_or/environment.glb) |
| operating_table.glb | [880](https://github.com/changxlu/nychackathon/blob/ffee2b904f1d0d367354ca3eb38b1cf09a3a2db8/assets/props/operating_table/operating_table.glb) | [880](https://github.com/changxlu/nychackathon/blob/ffee2b904f1d0d367354ca3eb38b1cf09a3a2db8/assets/props/operating_table/operating_table.glb) |
| **Base** | **77,832** | **79,702** |
| Frozen grasper L + R (9,008 each) | +18,016 | +18,016 |
| **Historical-comparison load, current assets** | **95,848** | **97,718** |
| LOD grasper L + R (2,498 each), clip (2,498), scissors (2,490); replaces both full graspers | +9,984 | +9,984 |
| **Four-tool LOD total** | **87,816** | **89,686** |
| Distance to 100,000 (strict cap) | 12,184 | 10,314 |

**The supplied 99,638 is real but historical.** At commit `61ba379a` the table frame/pads are 1,960 + 840 = **2,800**; the pinned version is 616 + 264 = **880**. Keeping both 9,008-triangle graspers and replacing only the table yields **97,718 − 880 + 2,800 = 99,638**, exactly. The four-LOD results above use 880. Of all 25 historical-versus-current GLB pointers, the other 24 are byte-identical, and the membership of both case manifests is unchanged. `historical-reconciliation.json` includes the old and new binary hashes, per-path comparison and actual patch from [the table-reduction commit](https://github.com/changxlu/nychackathon/commit/e018c7f107bb1e3e76ec159002f3dc57a00d4aa5). [Historical table manifest](https://github.com/changxlu/nychackathon/blob/61ba379a85444324388821fa0144615c15867406/assets/props/operating_table/manifest.json) · [Current published accounting](https://github.com/changxlu/nychackathon/blob/ffee2b904f1d0d367354ca3eb38b1cf09a3a2db8/pipeline/README.md#L183-L190).

## Reproduction and handoff

From this evidence directory, use Python 3 with `numpy`, `scipy`, `shapely`, `trimesh`. The default `.cache` is disposable. The SHA-bound single-file inputs are fetched from GitHub media where needed; no LFS upload, repository change, or full fixture redistribution. For a release unpacked into different folders pass the actual four GLB paths and matching interface/contact JSON paths. A byte mismatch is fatal.

```sh
python acquire_case_inputs.py
python verify_table_history.py
# Optional independent replay: .NET 8; the checked-in runtime-centerlines.json also works as-is.
python replay_centerlines.py --dotnet /path/to/dotnet
python measure_cases.py
python validate_case_evidence.py
python integrate_case_margins.py --interface ../scissors/blade-interface.json \
  --contact ../scissors/companion/scissors_contact_reference.json \
  --full ../scissors/models/scissors.glb --lod ../scissors/models/scissors_lod.glb \
  --grasper-lod ../lod/release/grasper_closed_lod.glb --clip-lod ../lod/release/clip_applier_lod.glb
python report_cases.py
```

`input-provenance.json` lists every pinned source, pointer blob, byte length, SHA-256 and direct binary URL. `case-inputs.json` is the stationary case-side interface; `finished-margins.json` binds that file to the final active region and model bytes. `case-qa.json` contains independent counts and loop-by-loop evidence. The full and LOD scissors SHA-256 were **`f862a747ae9c7b9088bdabc75c95bc7f2d3b3e8f38e4eb8e4832119ad7f0270f`** / **`430acce59dd99e6daf6a0a13dde8230a7ea5096be84a09291c721a2f71907d31`**; final grasper and clip LOD hashes are **`17f9238e82a254c88e41e828e2489c08c5f0f86e6d36e7af2a4001b491a6f6f5`** / **`3bfdf3215ce00dba778900b590578387c81b8b8872149a1f80cf1b5bacb986f8`**. Unity behavior, deformed anatomy and release publication are outside this read-only case check.
