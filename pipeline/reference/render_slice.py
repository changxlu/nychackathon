"""Render a case's reference slice from its source CT and binary liver and gallbladder masks."""
import argparse
from pathlib import Path

import nibabel as nib
import numpy as np
from PIL import Image, ImageDraw, ImageFont
from scipy.ndimage import binary_erosion


CREDIT = "TotalSegmentator v2.0.1, Wasserthal et al."


def render(case_dir, output, case_id, modality="CT", credit=CREDIT):
    ct = nib.as_closest_canonical(nib.load(case_dir / "ct.nii.gz"))
    masks = {}
    for name in ("liver", "gallbladder"):
        image = nib.as_closest_canonical(nib.load(case_dir / "segmentations" / f"{name}.nii.gz"))
        if image.shape != ct.shape or not np.allclose(image.affine, ct.affine, atol=0.01):
            raise ValueError(f"{name} does not share the CT voxel grid")
        masks[name] = np.asarray(image.dataobj) > 0
    if not masks["gallbladder"].any():
        raise ValueError("Gallbladder label is empty")
    z = int(masks["gallbladder"].sum(axis=(0, 1)).argmax())

    # RAS axes increase toward right, anterior and superior. Radiological display
    # places right on the left of the image and anterior at the top.
    def orient(array):
        return array.T[::-1, ::-1]

    scan = orient(np.asarray(ct.dataobj[:, :, z]))
    if modality == "CT":
        low, high = -150, 250
    else:  # MR intensities have no fixed scale
        low, high = np.percentile(scan, (1, 99.5))
    gray = (np.clip((scan - low) / (high - low), 0, 1) * 255).astype("uint8")
    plain = np.repeat(gray[:, :, None], 3, axis=2)
    overlay = plain.copy()
    colors = {"liver": (255, 173, 82), "gallbladder": (84, 230, 193)}
    for name, mask in masks.items():
        plane = orient(mask[:, :, z])
        overlay[plane ^ binary_erosion(plane)] = colors[name]

    dx, dy = ct.header.get_zooms()[:2]
    width = 480
    height = round(width * scan.shape[0] * dy / (scan.shape[1] * dx))
    panel = Image.new("RGB", (2 * width + 36, height + 122), "#111820")
    draw = ImageDraw.Draw(panel)
    title = ImageFont.load_default(size=21)
    label = ImageFont.load_default(size=15)
    for i, (name, pixels) in enumerate([(f"Source {modality}", plain), ("Segmentation overlay", overlay)]):
        x = 12 + i * (width + 12)
        draw.text((x, 7), name, font=title)
        panel.paste(Image.fromarray(pixels).resize((width, height)), (x, 39))
        draw.text((x + 8, 45), "R", font=label, stroke_width=1, stroke_fill="black")
        draw.text((x + width - 20, 45), "L", font=label, stroke_width=1, stroke_fill="black")
    y = height + 47
    draw.text((12, y), f"{case_id}  /  {case_dir.name}  /  axial slice {z} (RAS array, zero-based)", font=label)
    draw.text((504, y), "Liver", fill=colors["liver"], font=label)
    draw.text((571, y), "Gallbladder", fill=colors["gallbladder"], font=label)
    draw.text((12, y + 24), f"{credit}  /  CC BY 4.0  /  Not for clinical use", font=label)
    panel.save(output)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("case_dir", type=Path)
    parser.add_argument("output", type=Path)
    parser.add_argument("--case-id", default="case_001")
    parser.add_argument("--modality", choices=("CT", "MR"), default="CT")
    parser.add_argument("--credit", default=CREDIT)
    args = parser.parse_args()
    render(args.case_dir, args.output, args.case_id, args.modality, args.credit)
