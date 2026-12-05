# Curated gallbladder case

From the repository root, run `git lfs pull --include="assets/case_001/*.glb"`. Load [the manifest](../assets/case_001/manifest.json) and resolve each mesh path relative to it. The two meshes are in meters with shared coordinates. Display **Not for clinical use** in any scan-derived view.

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

## Geometry and attribution

The two surfaces share the gallbladder mask's centroid as their origin. The exporter applies the NIfTI affine to obtain RAS millimeters, subtracts the shared origin, then exports `(R, S, -A) * 0.001`. The liver centroid lies rightward of the independently labeled aorta and stomach in the original case. The origin alone cannot serve as a patient midline. The two-organ scene totals 36,000 triangles. The underlying masks contain no cystic duct or cystic artery labels. This bundle supports anatomy exploration and initial interaction integration. A CVS rehearsal requires additional structures and a reviewed teaching scene.

Wasserthal et al., [TotalSegmentator dataset v2](https://zenodo.org/records/10047292), public de-identified CT. The source exporter uses the [CT-Lite mirror](https://huggingface.co/datasets/YongchengYAO/TotalSegmentator-CT-Lite). See also the [TotalSegmentator methods paper](https://doi.org/10.1148/ryai.230024). The derived meshes retain the source dataset's [CC BY 4.0 license](https://creativecommons.org/licenses/by/4.0/). Changes from source imaging consist of segmentation-to-surface conversion, smoothing, simplification, and coordinate conversion.
