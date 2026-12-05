# Curated cases for laparoscopic cholecystectomy (gallbladder removal)

From the repository root, run `git lfs pull --include="assets/case_*/*.glb"`. Load a case manifest such as [case_001](../assets/case_001/manifest.json) [case_002](../assets/case_002/manifest.json), [case_003](../assets/case_003/manifest.json) or [case_004](../assets/case_004/manifest.json) and resolve each mesh path relative to it. The two meshes are in meters with shared coordinates. Display **Not for clinical use** in any scan-derived view.

## Build from a local segmentation

Use Python 3.12 and a virtual environment. Supply a three-dimensional CT-Lite v2 multilabel NIfTI with affine distances in millimeters. This adapter uses scikit-image marching cubes and trimesh and retains the team's [existing extraction method](https://github.com/changxlu/nychackathon/blob/5c50ffb4fcf0eb6b924d9c8a0129dc2eea3ee36e/pipeline/build_case.py). It accepts an existing mask and writes a new case directory atomically. The mask must contain liver (5) and gallbladder (4). If spatial units are unspecified, the caller must confirm the affine is in millimeters. Keep raw masks outside the repo.

```sh
python -m pip install -r pipeline/requirements.txt
python pipeline/build_case.py /path/to/s0306.nii.gz /tmp/rebuilt/case_001 \
    --source "TotalSegmentator CT s0306, Wasserthal et al., https://doi.org/10.5281/zenodo.10047292"
```

To download just the public demo case mask, install `remotezip==0.12.6` into the virtual environment and run the following from an empty working directory. The remote ZIP is range-read. The example saves only the 773,049-byte compressed mask locally.

```python
from hashlib import sha256
from pathlib import Path
from remotezip import RemoteZip

url = ("https://huggingface.co/datasets/YongchengYAO/TotalSegmentator-CT-Lite/"
       "resolve/6f14b84ecf8ad7592fd7ad06c57c26d34ee61067/Masks.zip")
with RemoteZip(url, timeout=30) as archive:
    mask = archive.read("Masks/s0306.nii.gz")
assert sha256(mask).hexdigest() == "2c24e0e39888c17e89f071a50cd5d45363a68296e1aff4421324a8375fd2053c"
Path("s0306.nii.gz").write_bytes(mask)
```

The bundled meshes are the original team exports. Rebuilding from this case mask with the pinned libraries produced the same triangle counts and surface centroids within 0.001 mm of the originals. Mesh serialization and simplification can vary across environments.

## Reproduce case_002

case_002 is subject s0325 (65-year-old female, CT abdomen-pelvis, 1.5 mm isotropic voxels) from the same dataset release, read from the CT-Lite mirror pinned at revision `6f14b84ecf8ad7592fd7ad06c57c26d34ee61067`. `fetch_case.py` range-reads only that subject's CT (35,080,392 bytes, SHA-256 `95e04c341bcb7f4b860dee547635bd79e7e5c5c09072c8e1437d663c21cf20cf`) and multilabel mask (1,035,279 bytes, SHA-256 `4d68586ccc4f07ad6307dc400d90400798d2a38aebb40ec1a8704a52e021fb7a`). Keep the working folder outside the repository.

```sh
python -m pip install -r pipeline/requirements.txt remotezip==0.12.6 "pillow>=10.1"
python pipeline/fetch_case.py s0325 /tmp/tsg
python pipeline/build_case.py /tmp/tsg/s0325/mask.nii.gz assets/case_002 \
    --source "TotalSegmentator CT s0325, Wasserthal et al., https://doi.org/10.5281/zenodo.10047292"
python pipeline/reference/render_slice.py /tmp/tsg/s0325 pipeline/reference/case_002.png --case-id case_002
```

The builder refuses to overwrite, so delete `assets/case_002` before rebuilding. Checks made on this bundle with CPython 3.12.16 and the pinned packages:

| Check | Liver | Gallbladder |
|---|---|---|
| Triangles (scene total 36,000) | 30,000 | 6,000 |
| Mesh extent R × S × A, mm | 182.7 × 175.6 × 152.0 | 35.2 × 54.2 × 39.9 |
| Label extent R × S × A, mm | 186.0 × 177.0 × 153.0 | 36.0 × 55.5 × 40.5 |
| Mesh volume / label volume, ml | 1253 / 1257 | 36.2 / 37.1 |
| Mean CT value under the label, HU | 98 | 11 |

The liver label centroid lies 64 mm to the patient's right of the CT body centroid, 72 mm right of the aorta and 104 mm right of the stomach, and the reference slice shows the liver on the side marked R. Both meshes are watertight. The gallbladder label has two connected components and the builder keeps the larger one. The mask's NIfTI header leaves spatial units unspecified; the 1.5 mm spacing and the dimensions above confirm millimeters.

## Reproduce case_003 (MRI)

case_003 is the first MRI case: scan `amos_0545` from [AMOS22](https://doi.org/10.5281/zenodo.7155725) (Ji et al., CC BY 4.0), 1.41 × 1.5 × 1.41 mm voxels, read from the AMOS22-Lite mirror pinned at revision `7f51487c26d7a8a93b644e27285d14716f5b6704`. The mirror only reorients the source volumes to RAS. `fetch_case.py` range-reads that scan (13,757,325 bytes, SHA-256 `1fba9eccbf18e1f64f21271174fb7398cdcb64c585fd011a0ac929ecca09352f`) and its mask (103,331 bytes, SHA-256 `0da97e160dcbbfb9826b870e612d866c66f98862f3f5f8075c254169cdaa3a87`). AMOS22 labels are liver 6 and gallbladder 4, selected with `--labels amos22`.

```sh
python pipeline/fetch_case.py amos_0545 /tmp/amos --dataset amos22-mri
python pipeline/build_case.py /tmp/amos/amos_0545/mask.nii.gz assets/case_003 --labels amos22 --modality MR \
    --source "AMOS22 MRI amos_0545, Ji et al., https://doi.org/10.5281/zenodo.7155725"
python pipeline/reference/render_slice.py /tmp/amos/amos_0545 pipeline/reference/case_003.png \
    --case-id case_003 --modality MR --credit "AMOS22, Ji et al."
```

| Check | Liver | Gallbladder |
|---|---|---|
| Triangles (scene total 36,000) | 30,000 | 6,000 |
| Mesh extent R × S × A, mm | 187.1 × 139.1 × 157.4 | 66.0 × 42.9 × 53.9 |
| Mesh volume / label volume, ml | 1097 / 1100 | 25.2 / 26.1 |

The liver label centroid lies 164 mm to the patient's right of the spleen's. Both meshes are watertight, neither label touches the edge of the scan, and the gallbladder label is one connected component. The case has no cystic duct, cystic artery or common bile duct: `model_cystic.py` needs a portal vein label, which AMOS22 does not have. The viewer marks the case as MRI with a lower-confidence notice.

## Reproduce case_004

case_004 is subject s0355 from the same TotalSegmentator release and pinned CT-Lite mirror as case_002 (1.5 mm isotropic voxels; CT 26,085,468 bytes, SHA-256 `87cc704f6b4be696823e9e534544364f7e43d19fc484be7d324ffdc66574d299`; mask 1,111,033 bytes, SHA-256 `78e3ba388c98304ef3787108f94e20f4377994873b77e51ca521ca3fd4edc394`). It is the second case with the cystic duct, cystic artery and bile duct teaching tubes.

```sh
python pipeline/fetch_case.py s0355 /tmp/tsg
python pipeline/build_case.py /tmp/tsg/s0355/mask.nii.gz assets/case_004 \
    --source "TotalSegmentator CT s0355, Wasserthal et al., https://doi.org/10.5281/zenodo.10047292"
python pipeline/reference/render_slice.py /tmp/tsg/s0355 pipeline/reference/case_004.png --case-id case_004
cd pipeline && python add_context.py /tmp/tsg/s0355/mask.nii.gz ../assets/case_004 \
    && python model_cystic.py /tmp/tsg/s0355/mask.nii.gz ../assets/case_004 && cd ..
python pipeline/add_body.py /tmp/tsg/s0355/ct.nii.gz /tmp/tsg/s0355/mask.nii.gz assets/case_004
```

**Why this subject.** `model_cystic.py` on case_002 puts all three tubes through the liver, so the first 400 masks of the mirror were screened: 87 had a single-piece gallbladder of 15 to 70 ml with liver and gallbladder inside the scan, and the default placement was run on each. s0355 is the only one where no tube enters the liver, the cystic duct and artery lie outside every exported organ except where they join the gallbladder, and most of the artery is exposed. In many others the artery runs inside the gallbladder.

| Check | Liver | Gallbladder |
|---|---|---|
| Triangles (structures total 43,196) | 30,000 | 6,000 |
| Mesh extent R × S × A, mm | 238.6 × 187.3 × 181.6 | 42.6 × 72.9 × 46.5 |
| Mesh volume / label volume, ml | 2025 / 2028 | 54.9 / 56.1 |

The liver label centroid lies 168 mm to the patient's right of the spleen's. All ten structure meshes are watertight with unit normals, and the gallbladder label is one connected component. Tubes: cystic duct 25 mm (23 mm outside the gallbladder), cystic artery 15 mm, bile duct 62 mm. The default artery course left a 2.6 mm gap between the duct and artery walls, narrower than the grasper jaw (4.4 mm), so `model_cystic.py` moved the artery (up to 3.3 mm) until the gap reached 5.7 mm; case_001 has 4.9 mm with the default course. The far ends are 23 mm apart. Nearest tube wall to the liver mesh: artery and bile duct 2.2 mm, cystic duct 5.6 mm; to the portal vein mesh 2.1 mm. The lower third of the bile duct lies inside the pancreas mesh (up to 7.5 mm deep). The gallbladder is large (56 ml). The tube course has not been reviewed by a clinician.

## Vertex normals

Every bundle GLB carries a glTF `NORMAL` attribute (unit length, one per vertex, outward), so Unity and other importers shade the surfaces without deriving normals. `build_case.py` writes them for new cases. The four existing files were rewritten in place with identical vertex positions and triangle indices:

```sh
cd pipeline && python add_normals.py ../assets/case_001/*.glb ../assets/case_002/*.glb
```

Import at native scale (meters) with no additional axis flip. The desktop viewer still computes normals itself when a file has none.

## Cystic duct and artery (teaching models)

TotalSegmentator does not label the cystic duct, cystic artery or bile duct, so `case_001` carries three rough tubes marked `"origin": "hand_modeled"` and `"critical": true`. They are generated, not reconstructed from the scan:

```sh
cd pipeline && python model_cystic.py /path/outside/repo/s0306/mask.nii.gz ../assets/case_001
```

Rerunning replaces the five tubes. They are placed from the case's own labels:

| ID | Course | Length | Width |
|---|---|---|---|
| `common_bile_duct` | Straight, 14 mm in front and to the right of the main portal vein axis, from the pancreas up to the cystic duct junction. | 35 mm | 6 mm |
| `common_hepatic_duct` | The same straight line continued from the junction up to the liver hilum. | 27 mm | 6 mm |
| `cystic_duct` | From the gallbladder neck to the bile duct. | 31 mm | 4 mm |
| `cystic_artery` | From a point beside the bile duct, 20 mm above the junction, to the gallbladder neck. | 20 mm | 2.5 mm |
| `right_hepatic_artery` | Comes out from behind the common hepatic duct, passes through the cystic artery's origin and runs on toward the right lobe; at least 1 mm from the walls of the ducts. Only this stretch is modelled: it does not reach back to a hepatic artery trunk. | 24 mm | 3.5 mm |

The cystic duct and artery are 8 mm apart at the gallbladder and 21 mm apart at their far ends, so the three tubes and the liver edge bound an open hepatocystic triangle. Sizes are typical textbook values, not measurements of this patient. Each tube is 600 triangles, watertight, with normals, and shares the case origin. No tube vertex lies inside the liver surface. The tubes do touch labels that are not exported as meshes: the cystic duct grazes the duodenum label for about 3 mm, the bile duct wall touches the portal vein label near the hilum, and about 12 mm of the bile duct near its lower end lies in the pancreas label. Also, and the cystic duct and artery start inside the gallbladder so they join its surface. The course has not been reviewed by a clinician. The cystic artery's far end lies on the right hepatic artery's axis. `case_004` carries the same three tubes from the same command

### What the critical view of safety needs around the tubes

The `chole_cvs` task (laparoscopic cholecystectomy up to the critical view of safety) scores three criteria. The same `model_cystic.py` run writes one piece per criterion for `case_001` and `case_004`:

| File | Criterion | What it is | Triangles (001 / 004) |
|---|---|---|---|
| `hepatocystic_fat.glb` | 1, triangle cleared of fat and fibrous tissue | A convex pad spanning the cystic duct, the cystic artery and the bile duct between their far ends. It hides every duct and artery vertex outside the gallbladder under 3.5 mm of cover and half-buries the bile duct. `hand_modeled`: a shape, not this patient's fat. Watertight. | 456 / 512 |
| `cystic_plate.glb` | 2, lower third of the gallbladder off the liver bed | The liver surface within 3 mm of the third of the gallbladder nearest the neck, lifted 0.3 mm off the liver. `auto`: cut from the case's own liver mesh. An open sheet, not watertight (8 and 24 cm²). | 244 / 585 |
| `centerlines.json` | 3, two structures enter the gallbladder | For each tube: `radius_m` and 25 `points` in case space (meters, same axes and origin as the GLBs). Duct and artery run from the gallbladder to the bile duct side; the first points lie inside the gallbladder. | |

The two meshes are listed under `dissection` in the manifest and the path file under `centerlines`, not under `structures`, so a loader that reads only `structures` is unchanged. Neither mesh is in `contracts/ids.json`: B and C decide whether contact with them is reported. `model_cystic.py` also keeps at least 4.5 mm between the duct and artery walls, so a 4.4 mm grasper jaw can hold one without the other; where the default artery course is tighter it moves the artery's entry along the gallbladder, then its origin up the trunk, then its origin round the bile duct. None of this has been reviewed by a clinician or loaded in Unity ([Reproduce case_004](#reproduce-case_004)). `case_002` has none: there the script's tubes pass through the liver.

### Step target points for scripted playback

`step_targets.json` (manifest key `step_targets`, optional) gives the points an instrument visits in each of the eight `chole_cvs` steps, for B's demo keys that play a step at human pace. Case space: meters, same axes and origin as the GLBs (+x patient right, +y head, +z back). Built from the bundle alone:

```
cd pipeline && python step_targets.py ../assets/case_001
```

| Step | Fields |
|---|---|
| `retract_gallbladder` | `grasp` on the gallbladder wall a third of the way from the neck, clear of the liver; `pivot` at the neck; `pull_dir` to the patient's right and toward the feet; `fundus` |
| `clear_triangle` | `sweep`: stations along the midline between duct and artery, each with a `front` and `back` point on the face of the fat cover, moved outward where needed so each is at least 2.5 mm from every tube wall |
| `expose_cystic_plate` | 5 `points` spread over `cystic_plate.glb`, neck end first, each with the `normal` toward the gallbladder |
| `critical_view` | `look_at` and `view_dirs.front`, the direction from the `sight` camera to `look_at`. No back view is given |
| `clip_duct`, `clip_artery` | 3 `clips`: one on the gallbladder side, two on the side that stays. Each has `s` (centreline fraction, 0 at the gallbladder end), `pos`, `tangent`, and `approach` (unit vector from the tube toward the front, at right angles to it) |
| `divide_duct`, `divide_artery` | `cut` between the first and second clip, same fields |

**Sight check for the critical view.** The top-level `sight` block gives a `camera` position, a fundus `pull_dir` and `pull_deg` (35), and `points`: the clip and cut stops on both cystic tubes, each with `seen`. `sight.py` tries 300 camera positions 120 mm from `look_at` on the front side and 7 pull directions, turns the gallbladder rigidly about `pivot`, and draws straight lines to each point; the liver, the gallbladder and the five tubes block, the other organs do not (B hides them). In `case_001` one camera sees all 8 points, with the fundus pulled to the patient's right, toward the feet and back. In `case_004` no camera sees more than 7 (`sees_all` is false): the first artery clip, 1.7 mm above the gallbladder, stays hidden, because this gallbladder hangs neck up and the artery leaves its top, away from any camera below. Rerouting the artery within `model_cystic.py`'s search did not fix it. The earlier `front` and `back` directions saw the duct but none of the artery. This is an offline stand-in for B's check, not a Unity result.

**Loading in Unity.** Points and directions are in the case root's local space as glTF writes them. glTFast negates x on import, so negate the x of every `pos`, point and direction (`(-x, y, z)`), then apply the case root's transform; no scale or other flip. `s` matches `centerlines.json`. `tool` in each step is the tool ID from `edu/data/steps/chole_cvs.json`.

The last clip on each tube keeps 4 mm from the wall of the tube it joins: the common bile or hepatic duct for the cystic duct, the right hepatic artery for the cystic artery. `model_cystic.py` requires 11.5 mm of cystic artery clear of the right hepatic artery, and runs the right hepatic artery on across the cystic artery's end instead of back along it. Before this the third artery clip sat on the right hepatic artery wall in both cases. The cystic artery moved up to 4.1 mm in `case_001` and 6.0 mm in `case_004`; the ducts did not move.

In `case_001` neighbouring clips are 4.2 to 5.9 mm apart (`case_004`: 4.1 to 5.9) (B's `MinDivideGap` is 4 mm), every stop is outside the gallbladder, and the nearest stop is 5.6 mm from the common bile duct wall. The clip layout is a common teaching layout, an assumption with no cited source. Nothing here is scored, no clinician has reviewed it, and it is untested in Unity. Not for clinical use.

`case_004` has a file since its tubes were moved. Its gallbladder neck lies so close to the portal vein that the default course left 5 mm of cystic duct between the gallbladder wall and a point 4 mm from the bile duct, too short for three clips and a cut. `model_cystic.py` now requires 12.5 mm there: it swings the bile duct round to the front of the portal vein (5.8 mm in `case_004`), and if that is not enough joins the cystic duct lower. It also moves the cystic artery's origin toward the back of the bile duct when the artery would pass through the liver. `case_001` already had the room and is unchanged. In `case_004` the duct and artery walls are now 5.0 mm apart, the clips sit 4.5 to 5.9 mm apart and the nearest is 4.5 mm from the bile duct wall. The bile duct wall overlaps the liver surface by up to 2.4 mm at its hilum end and about a quarter of its length lies in the pancreas. Checked offline only, not reviewed by a clinician, not loaded in Unity.

## Surrounding organs (context)

`add_context.py` adds stomach, colon, duodenum, pancreas and the portal and splenic vein from the same TotalSegmentator mask to an existing bundle, as non-critical `auto` structures at 800 to 1,500 triangles each (5,400 per case). Only the largest connected piece of each label is kept, loose slivers of under four triangles left by decimation are dropped (so a mesh can be a few triangles under its limit) and smoothing thins narrow parts, so these are visual context, not measured anatomy.

```bash
cd pipeline && python add_context.py /path/to/s0306/mask.nii.gz ../assets/case_001
```

case_003 uses the AMOS22 labels (`--labels amos22`), which cover stomach, duodenum and pancreas but not the colon or the portal vein (3,100 triangles added).

## Public datasets checked

Only sources whose license allows commercial use with attribution are built into cases. Licenses were read from each dataset's DOI record or dataset card in December 2026.

| Dataset | Scans | Labels useful here | License | Status |
|---|---|---|---|---|
| [TotalSegmentator CT v2.0.1](https://doi.org/10.5281/zenodo.10047292) | 1,228 CT | 117 structures, incl. portal vein, duodenum, pancreas | CC BY 4.0 | Used: case_001, case_002, case_004 |
| [AMOS22](https://doi.org/10.5281/zenodo.7155725) | 300 CT and 60 MRI with public labels | 15 organs | CC BY 4.0 | Used: case_003 (MRI) |
| Medical Segmentation Decathlon, Task08 hepatic vessel | 443 CT | Liver vessels, incompletely labeled | CC BY-SA 4.0 | Not used: share-alike would apply to derived meshes |
| [PANORAMA](https://doi.org/10.5281/zenodo.13715870) | 2,238 CT | Common bile duct, arteries, veins (machine-generated) | CC BY-NC 4.0 | Not usable: non-commercial |
| TotalSegmentator MRI | 298 MRI | 56 structures | CC BY-NC-SA 2.0 | Not usable: non-commercial |
| CHAOS | 40 CT and MRI | Liver, kidneys, spleen | CC BY-NC-SA 4.0 | Not usable: non-commercial |
| [Dresden Surgical Anatomy Dataset](https://doi.org/10.6084/m9.figshare.21702600.v1) | 13,195 laparoscopic photos (2D, no volumes) | 11 organ masks | CC BY 4.0 | Used for tissue textures only; cannot give 3D anatomy |

Gaps no checked dataset fills under a usable license: cystic duct and cystic artery labels (none found anywhere), common bile duct labels (PANORAMA only), and MRI with a portal vein label. Those structures stay hand-modeled.

## Geometry and attribution

The two surfaces share the gallbladder mask's centroid as their origin. The exporter applies the NIfTI affine to obtain RAS millimeters, subtracts the shared origin, then exports `(R, S, -A) * 0.001`. The liver centroid lies rightward of the independently labeled aorta and stomach in the original case. The origin alone cannot serve as a patient midline. The two-organ scene totals 36,000 triangles. The underlying masks contain no cystic duct or cystic artery labels. This bundle supports anatomy exploration and initial interaction integration. A CVS rehearsal requires additional structures and a reviewed teaching scene.

Wasserthal et al., [TotalSegmentator dataset v2](https://zenodo.org/records/10047292), public de-identified CT. The source exporter uses the [CT-Lite mirror](https://huggingface.co/datasets/YongchengYAO/TotalSegmentator-CT-Lite). See also the [TotalSegmentator methods paper](https://doi.org/10.1148/ryai.230024). The derived meshes retain the source dataset's [CC BY 4.0 license](https://creativecommons.org/licenses/by/4.0/). Changes from source imaging consist of segmentation-to-surface conversion, smoothing, simplification, and coordinate conversion.

## Site environments (the trainee's own OR)

`build_site.py` turns a room scan exported from a phone app (LiDAR or photogrammetry; `.glb`, `.gltf`, `.obj`, `.ply` or `.usdz` mesh, or a `.zip` holding one with its textures) into a site bundle in the format of [contracts/environment.md](../contracts/environment.md). It needs Node for glTF-Transform.

```bash
python pipeline/build_site.py my_room.glb sites/site_my_or --source "Dr. X, OR 3, Polycam LiDAR" --table 1.2 -0.4
```

- Capturing on an iPhone Pro or iPad Pro: scan the empty room with a LiDAR scanning app (Scaniverse, Polycam or similar), walking once around the walls and once around the table, then export the mesh. Prefer GLB; USDZ and a zipped OBJ also work. A plain video is not a scan; see the next point.
- Only a video: `python pipeline/video_to_scan.py ROOM.mov room_scan.ply --ceiling 2.7`, then `build_site.py room_scan.ply ...`. It estimates cameras and depth with VGGT and fuses them into a coloured mesh; about 5 minutes on 8 CPU cores for 14 frames, no GPU. The result has holes where the video did not look and is rougher than LiDAR, and its size is only as right as `--ceiling` (the measured floor-to-ceiling height). Film slowly, include floor and ceiling, hold the phone upright at the start. Needs ffmpeg and the packages named at the top of the script (a separate environment is easiest); the default VGGT weights are non-commercial. Tried on one video (Apple ARKitScenes 41069021) only.
- Fallback when a scan or video cannot be converted: `python pipeline/build_site.py assets/environments/charite_or sites/site_office --source preset` copies that preset room under the new site ID, so whatever loads `site_office` gets a room either way. The preset's own source, licence and credit are kept (charite_or is CC BY-NC 4.0).
- `.usdz` needs `pip install usd-core`; its up axis and units are read from the file, so `--up` and `--scale` are not needed. A `.zip` is unpacked and the largest mesh file in it is used.
- LiDAR scans are already in meters and +Y up. Use `--scale` and `--up z` for exports that are not; the script warns if the room does not measure like a room.
- `--table X Z` puts the origin under the operating table. Without it the origin is the room centre.
- The floor is the largest level surface within 0.4 m of the bottom of the scan and is set to Y = 0, so scan noise below the floor does not lift the room and a countertop is not mistaken for it.
- The room is turned about +Y so its walls run along X and Z (phone apps start with an arbitrary heading). `--turn 90` adds a quarter turn; `--keep-heading` switches the squaring off. `--table` is still given in the scan's own coordinates.
- A scan coloured per vertex with no material (ARKit and most LiDAR `.ply` exports) gets an unlit, double-sided material so its colours show on import.
- Output goes to the git-ignored `sites/` folder ; do not commit a private scan. Scan an empty room: no people, no patient information.
- Tested on the Charité download (glTF, Z-up OBJ, and a zipped textured OBJ), on one iPad LiDAR room mesh from Apple ARKitScenes (`.ply`, 1.9 million triangles, Z-up, vertex colours; 12 s; not committed), and on a public textured `.usdz` object for the USD reader. Not yet tested on an export from Polycam or Scaniverse, nor in Unity.

## Patient body and operating table (display only)

`add_body.py` adds the patient's skin surface from the CT a case was segmented from. `build_table.py` models a table top for a room's table column.

```
python pipeline/add_body.py CT.nii.gz MASK.nii.gz assets/case_001
python pipeline/build_table.py assets/props/operating_table --column-top 0.68
```

- `body.glb` is listed under `surfaces` in the case manifest, not under `structures`. It is for display only: give it no collider and report no contact with it, or it will block the instruments.
- It is an open sleeve covering only the part of the torso the scan covers (about 33 cm of case_001, 43 cm of case_002), same origin and axes as the organs: 4,032 triangles in case_001, 5,328 in case_002 and 5,904 in case_004. Its material is double-sided so it also shows from inside.
- The mesh is a coarse grid of the skin's distance from the body's long axis. Relief finer than 6 mm and up to 4 mm deep (navel, folds) is read from the CT values and baked into a 1024 x 512 normal map, so it costs no triangles. The back also carries the imprint of the scanner couch and clothing; it faces the table. Skin colour and pores are generated, not taken from the scan. The builder refuses a scan whose outline folds back on itself, such as arms beside the torso.
- Both GLBs carry `TEXCOORD_0` and embedded PNG textures (base colour and normal map on the skin; normal and roughness maps on the table's steel and pads, tiled every 25 cm). They carry no tangents: the importer must derive them, as glTFast does.
- `operating_table.glb` is in room space (`contracts/environment.md`): origin on the floor under the table centre, head toward +Z, 880 triangles, nodes `table_frame` and `table_pads`. It is modeled from typical dimensions, not a scan and not a product. Its `manifest.json` gives `patient_surface_y_m`, the top of the mattress (0.80 m by default).
- To lay a case on the table, in glTF space before the importer's handedness change: rotate the case +90 degrees about X (anterior becomes up, head toward +Z), then raise it by `patient_surface_y_m + back_z_m`. Rotate about Y to turn the table and patient together in the room.
- The table sits on the Charité room's column (top at 0.673 m). Which way the table should face in that room is B's choice.
- Checked: stored normals are unit length; offline renders that apply the normal maps by the glTF rules show the relief the right way out. Not tested in Unity.
- Triangle budget: the Charité room is reduced to 29,722 triangles and the table to 880. Each case with its body, the room, the table and two `grasper_closed.glb` (9,008 each) stays under the 100k scene limit in AGENTS.md 2.2: case_001 95,848; case_004, the largest, 97,718. A 40-column body grid with a row every 20 mm (1,360 to 1,920 triangles) was tried and dropped: its cut edges and flanks looked faceted.

## Tissue textures from surgical photos

`build_tissue_textures.py` cuts a glare-free patch of each organ from laparoscopic photos in the Dresden Surgical Anatomy Dataset (Carstens et al. 2023, [doi:10.6084/m9.figshare.21702600.v1](https://doi.org/10.6084/m9.figshare.21702600.v1), CC BY 4.0), evens out the scope lighting and makes it tile.

```
python pipeline/build_tissue_textures.py DSAD_DIR assets/materials/tissue
```

- `DSAD_DIR` holds the six photos and masks named in the script, at their paths inside `DSAD.zip` (21 GB; the files can be read out of the zip with HTTP range requests).
- Output: 512 px `<name>_basecolor.png` and `<name>_normal.png` for liver, stomach, colon, pancreas, small_intestine and abdominal_wall, and a `manifest.json` that maps them to structure IDs, gives the tile size (5 cm) and the credit line. The credit must be shown wherever the textures are.
- The photos are of other patients. They give an organ a real surface pattern, not that case's appearance. The normal maps are estimated from photo brightness, not measured. The dataset has no gallbladder, duct or vessel class.
- The structure GLBs carry no UVs. Apply these by projecting along the three world axes (triplanar) in the shader. Not tested in Unity.
- The dataset is 2D photos, so it cannot replace the CT cases as a source of anatomy.

## Segment a CT on Modal

`segment_modal.py` runs TotalSegmentator's `total` task (Apache-2.0 weights) on [Modal](https://modal.com) and returns a multilabel mask that `build_case.py` reads. It is optional: the committed cases need no GPU.

```bash
pip install modal nibabel && python3 -m modal setup   # once; local Python 3.11 or later, or pin as the script does
modal run pipeline/segment_modal.py --ct CT.nii.gz --out MASK.nii.gz
python pipeline/build_case.py MASK.nii.gz OUTPUT/case_901 --source "dataset and case attribution"
```

- Public de-identified scans only (AGENTS.md 2.8). The script rebuilds the NIfTI header locally, so only voxels and the affine are uploaded.
- Runs on CPU (16 cores) by default, because Modal credits without a payment method do not allow GPUs. `--fast` uses the 3 mm model. `SEGMENT_GPU=T4 modal run ...` uses a GPU once the account has a payment method; that path is untested.
- Checked on s0306 (case_001's scan), Dice against the dataset mask. Full resolution, 4 min 26 s: 0.99 liver, 0.97 gallbladder, 0.96 stomach, 0.86 pancreas. `--fast`, 48 s: 0.97, 0.93, 0.92, 0.76. s0306 is from TotalSegmentator's own dataset, so a new scan will likely score lower. `build_case.py` built a bundle from the `--fast` mask.
- The scan must be in millimeters and the output must be named `*.nii.gz`.
- Not wired to the upload viewer. A local service can call the deployed function with `modal.Function.from_name("surgsim-segment", "segment")` after `modal deploy pipeline/segment_modal.py`, which keeps the Modal token on the PC.
