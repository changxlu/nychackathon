"""Download one public labeled scan for the case and reference-slice builders.

Range-reads a single scan and its multilabel mask from a pinned mirror and writes them in
the layout render_slice.py expects (the scan is always saved as ct.nii.gz). Choose a folder outside the repo.
"""
import argparse
from hashlib import sha256
from pathlib import Path

import nibabel as nib
import numpy as np
from remotezip import RemoteZip

MIRROR = "https://huggingface.co/datasets/YongchengYAO/"
# Pinned mirror revision, then (archive, member) for the mask and the image, then label values.
DATASETS = {
    "totalsegmentator": {
        "base": MIRROR + "TotalSegmentator-CT-Lite/resolve/6f14b84ecf8ad7592fd7ad06c57c26d34ee61067/",
        "mask": ("Masks.zip", "Masks/{}.nii.gz"), "image": ("Images.zip", "Images/{}.nii.gz"),
        "labels": {"liver": 5, "gallbladder": 4}},
    "amos22-mri": {
        "base": MIRROR + "AMOS22-Lite/resolve/7f51487c26d7a8a93b644e27285d14716f5b6704/",
        "mask": ("data-part003.zip", "AMOS22-MRI/Masks/{}.nii.gz"),
        "image": ("data-part003.zip", "AMOS22-MRI/Images/{}.nii.gz"),
        "labels": {"liver": 6, "gallbladder": 4}},
}


def fetch(subject, folder, dataset="totalsegmentator"):
    source = DATASETS[dataset]
    folder = folder / subject
    (folder / "segmentations").mkdir(parents=True, exist_ok=True)
    for kind, target in (("mask", "mask.nii.gz"), ("image", "ct.nii.gz")):
        archive_name, member = source[kind]
        with RemoteZip(source["base"] + archive_name, timeout=60) as archive:
            content = archive.read(member.format(subject))
        (folder / target).write_bytes(content)
        print(f"{target}: {len(content)} bytes, sha256 {sha256(content).hexdigest()}")
    mask = nib.load(folder / "mask.nii.gz")
    ct = nib.load(folder / "ct.nii.gz")
    if mask.shape != ct.shape or not np.allclose(mask.affine, ct.affine, atol=0.01):
        raise ValueError("Mask and image do not share a voxel grid")
    data = np.asanyarray(mask.dataobj)
    for name, label in source["labels"].items():
        binary = (data == label).astype(np.uint8)
        if not binary.any():
            raise ValueError(f"{subject} has no {name} label")
        nib.save(nib.Nifti1Image(binary, mask.affine), folder / "segmentations" / f"{name}.nii.gz")
    print(folder)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("subject", help="Subject ID, e.g. s0325 or amos_0545")
    parser.add_argument("folder", type=Path, help="Working folder outside the repository")
    parser.add_argument("--dataset", choices=DATASETS, default="totalsegmentator")
    args = parser.parse_args()
    fetch(args.subject, args.folder, args.dataset)
