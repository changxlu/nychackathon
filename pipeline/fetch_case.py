"""Download one public TotalSegmentator CT subject for the case and reference-slice builders.

Range-reads a single CT and its multilabel mask from the pinned CT-Lite mirror and
writes them in the layout render_slice.py expects. Choose a folder outside the repo.
"""
import argparse
from hashlib import sha256
from pathlib import Path

import nibabel as nib
import numpy as np
from remotezip import RemoteZip

REVISION = "6f14b84ecf8ad7592fd7ad06c57c26d34ee61067"
MIRROR = ("https://huggingface.co/datasets/YongchengYAO/TotalSegmentator-CT-Lite/"
          f"resolve/{REVISION}/")
LABELS = {"liver": 5, "gallbladder": 4}


def fetch(subject, folder):
    folder = folder / subject
    (folder / "segmentations").mkdir(parents=True, exist_ok=True)
    for archive_name, target in (("Masks", "mask.nii.gz"), ("Images", "ct.nii.gz")):
        with RemoteZip(MIRROR + archive_name + ".zip", timeout=60) as archive:
            content = archive.read(f"{archive_name}/{subject}.nii.gz")
        (folder / target).write_bytes(content)
        print(f"{target}: {len(content)} bytes, sha256 {sha256(content).hexdigest()}")
    mask = nib.load(folder / "mask.nii.gz")
    ct = nib.load(folder / "ct.nii.gz")
    if mask.shape != ct.shape or not np.allclose(mask.affine, ct.affine, atol=0.01):
        raise ValueError("Mask and CT do not share a voxel grid")
    data = np.asanyarray(mask.dataobj)
    for name, label in LABELS.items():
        binary = (data == label).astype(np.uint8)
        if not binary.any():
            raise ValueError(f"{subject} has no {name} label")
        nib.save(nib.Nifti1Image(binary, mask.affine), folder / "segmentations" / f"{name}.nii.gz")
    print(folder)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("subject", help="TotalSegmentator subject ID, e.g. s0325")
    parser.add_argument("folder", type=Path, help="Working folder outside the repository")
    args = parser.parse_args()
    fetch(args.subject, args.folder)
