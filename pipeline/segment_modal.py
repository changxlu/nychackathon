"""Label a CT on a rented GPU with TotalSegmentator, through Modal.

    modal run pipeline/segment_modal.py --ct CT.nii.gz --out MASK.nii.gz

SEGMENT_GPU= (empty) runs on CPU, for a Modal account with no payment method; add --fast.

The mask uses TotalSegmentator's `total` label values, which build_case.py reads.
Public de-identified scans only (AGENTS.md 2.8). Only voxels and the affine leave this
machine: the NIfTI header is rebuilt before upload.
"""

import gzip
import os
from pathlib import Path

import modal

app = modal.App("surgsim-segment")

image = (
    modal.Image.debian_slim(python_version="3.12")
    .pip_install("TotalSegmentator==2.11.0", "nibabel==5.3.2")
    .run_commands("totalseg_download_weights -t total", "totalseg_download_weights -t total_fast")
)


def bare_nifti(path):
    """The scan as NIfTI bytes holding voxels and affine only."""
    import nibabel as nib
    import numpy as np

    scan = nib.load(path)
    if len(scan.shape) != 3:
        raise ValueError("Expected a single 3D volume")
    clean = nib.Nifti1Image(np.asanyarray(scan.dataobj).astype(np.int16), scan.affine)
    return gzip.compress(clean.to_bytes(), compresslevel=1)


@app.function(image=image, gpu=os.environ.get("SEGMENT_GPU", "T4") or None, cpu=8, memory=16384, timeout=1800)
def segment(ct_gz: bytes, fast: bool = False) -> bytes:
    import tempfile

    import torch
    from totalsegmentator.python_api import totalsegmentator

    device = "gpu" if torch.cuda.is_available() else "cpu"

    with tempfile.TemporaryDirectory() as work:
        ct, mask = Path(work, "ct.nii.gz"), Path(work, "mask.nii.gz")
        ct.write_bytes(ct_gz)
        totalsegmentator(ct, mask, ml=True, fast=fast, device=device, quiet=True)
        return mask.read_bytes()


@app.local_entrypoint()
def main(ct: str, out: str, fast: bool = False):
    if Path(out).exists():
        raise FileExistsError(f"Choose a new output file: {out}")
    Path(out).write_bytes(segment.remote(bare_nifti(ct), fast))
    print(f"Wrote {out}. Not for clinical use.")
