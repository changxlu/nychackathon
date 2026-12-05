# Source CT comparison

The figure pairs a de-identified axial CT slice with the liver and gallbladder outlines from the same subject, s0306. The script selects the slice with the largest gallbladder label area. Patient right is shown on the left. The slice illustrates the source labels. It does not establish the critical view of safety.

To recreate it, extract s0306/ct.nii.gz, s0306/segmentations/liver.nii.gz and s0306/segmentations/gallbladder.nii.gz from the [TotalSegmentator v2.0.1 release](https://zenodo.org/records/10047292). With the pipeline requirements and Pillow 10.1 or newer installed, run the following from the repository root.

```sh
python pipeline/reference/render_slice.py /path/to/s0306 pipeline/reference/case_001.png
```

`case_002.png` shows subject s0325 the same way. Its CT and labels came from the pinned CT-Lite mirror of the same release through `fetch_case.py`; see [Reproduce case_002](../README.md#reproduce-case_002).

`case_004.png` shows subject s0355 the same way as case_002; see [Reproduce case_004](../README.md#reproduce-case_004).

`case_003.png` shows AMOS22 MRI scan amos_0545 (Ji et al., CC BY 4.0), windowed between its 1st and 99.5th intensity percentiles; see [Reproduce case_003](../README.md#reproduce-case_003-mri).

Cases 001 and 002: Wasserthal et al., University Hospital Basel. [CC BY 4.0](https://creativecommons.org/licenses/by/4.0/). Changes include slice selection, intensity windowing, radiological orientation, contour overlays, and text labels.
