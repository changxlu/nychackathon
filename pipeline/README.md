# Curated gallbladder cases

From the repository root, run `git lfs pull --include="assets/case_*/*.glb"`. Load a case manifest such as [case_001](../assets/case_001/manifest.json) or [case_002](../assets/case_002/manifest.json) and resolve each mesh path relative to it. The two meshes are in meters with shared coordinates. Display **Not for clinical use** in any scan-derived view.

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

## Vertex normals

Every bundle GLB carries a glTF `NORMAL` attribute (unit length, one per vertex, outward), so Unity and other importers shade the surfaces without deriving normals. `build_case.py` writes them for new cases. The four existing files were rewritten in place with identical vertex positions and triangle indices:

```sh
cd pipeline && python add_normals.py ../assets/case_001/*.glb ../assets/case_002/*.glb
```

Import at native scale (meters) with no additional axis flip. The desktop viewer still computes normals itself when a file has none.

## Cystic duct and artery (teaching models)

TotalSegmentator does not label the cystic duct or cystic artery, so `case_001` carries two rough tubes marked `"origin": "hand_modeled"` and `"critical": true`. They are generated, not reconstructed from the scan:

```sh
cd pipeline && python model_cystic.py /path/outside/repo/s0306/mask.nii.gz ../assets/case_001
```

Both start at the gallbladder neck (the end nearest the portal vein label) and run toward the portal vein. The duct is 21 mm long and 4 mm wide, the artery 30 mm long and 2.5 mm wide; these are typical textbook sizes, not measurements of this patient. Each is 600 triangles, watertight, with normals, and shares the case origin. Their course has not been reviewed by a clinician, and the far end of the artery overlaps the portal vein label. `case_002` has none: placed the same way, both tubes fall inside its liver surface.

## Geometry and attribution

The two surfaces share the gallbladder mask's centroid as their origin. The exporter applies the NIfTI affine to obtain RAS millimeters, subtracts the shared origin, then exports `(R, S, -A) * 0.001`. The liver centroid lies rightward of the independently labeled aorta and stomach in the original case. The origin alone cannot serve as a patient midline. The two-organ scene totals 36,000 triangles. The underlying masks contain no cystic duct or cystic artery labels. This bundle supports anatomy exploration and initial interaction integration. A CVS rehearsal requires additional structures and a reviewed teaching scene.

Wasserthal et al., [TotalSegmentator dataset v2](https://zenodo.org/records/10047292), public de-identified CT. The source exporter uses the [CT-Lite mirror](https://huggingface.co/datasets/YongchengYAO/TotalSegmentator-CT-Lite). See also the [TotalSegmentator methods paper](https://doi.org/10.1148/ryai.230024). The derived meshes retain the source dataset's [CC BY 4.0 license](https://creativecommons.org/licenses/by/4.0/). Changes from source imaging consist of segmentation-to-surface conversion, smoothing, simplification, and coordinate conversion.
