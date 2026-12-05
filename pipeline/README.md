# Imaging → 3D anatomy pipeline

Self-contained module: converts a public, de-identified CT segmentation into
glTF (`.glb`) organ meshes plus a `case.json` descriptor that any engine
(three.js, Unity, Unreal, Blender) can load. It has no dependency on the rest
of the app.

```bash
python3 -m venv .venv && . .venv/bin/activate
pip install -r requirements.txt
python build_case.py s0306 output/cases
```

## Data source
TotalSegmentator CT dataset (University Hospital Basel), CC BY 4.0, fetched from
the Hugging Face mirror `YongchengYAO/TotalSegmentator-CT-Lite`. Scans are
de-identified by the publisher. Only derived meshes are committed; no raw
imaging is stored in this repository.

## Output (`output/cases/<id>/`)
- `<organ>.glb`: liver, gallbladder, stomach, duodenum, pancreas, colon,
  small bowel, portal vein, IVC, aorta, right kidney.
- `case.json`: source/licence, scan metadata (age, sex, study), mesh list, and
  gallbladder landmarks (neck, fundus, volume) for the simulation.

Coordinates are metres, origin at the gallbladder centroid, +x patient right,
+y superior, +z posterior (right-handed, y-up).

## Limitations
- The dataset has no cystic duct or cystic artery label; the simulation must
  model these and should label them as modelled, not scan-derived.
- 1.5 mm voxels, smoothed and decimated: for education only, not clinical use.
