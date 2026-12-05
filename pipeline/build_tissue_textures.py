"""Make tileable tissue textures from real laparoscopic photos in the Dresden Surgical Anatomy Dataset.

Writes OUT_DIR/<name>_basecolor.png, OUT_DIR/<name>_normal.png and OUT_DIR/manifest.json.
DSAD: Carstens et al., Sci Data 2023, https://doi.org/10.6084/m9.figshare.21702600.v1, CC BY 4.0.
The photos show other patients than the CT cases. They give organs a real surface colour pattern;
they say nothing about the anatomy of a case. The normal map is estimated from photo brightness.
"""
import argparse
import json
from pathlib import Path

import numpy as np
from PIL import Image
from scipy import ndimage

DSAD_ZIP = "https://ndownloader.figshare.com/files/38494425"
SIZE = 512
BLEND = 128  # width of the band that hides the tile seam
TILE_M = 0.05  # suggested world size of one tile
# texture name: (photo in DSAD.zip, structure IDs it suits)
PHOTOS = {
    "liver": ("liver/01/image41.png", ["liver"]),
    "stomach": ("stomach/05/image29.png", ["stomach"]),
    "colon": ("colon/11/image34.png", ["colon"]),
    "pancreas": ("pancreas/02/image27.png", ["pancreas"]),
    "small_intestine": ("small_intestine/17/image28.png", ["duodenum"]),
    "abdominal_wall": ("abdominal_wall/07/image30.png", []),
}


def largest_square(ok):
    """Top-left corner and side of the largest all-true square."""
    side = ok.astype(np.int32)
    for y in range(1, ok.shape[0]):
        for x in range(1, ok.shape[1]):
            if ok[y, x]:
                side[y, x] = min(side[y - 1, x], side[y, x - 1], side[y - 1, x - 1]) + 1
    y, x = np.unravel_index(side.argmax(), side.shape)
    s = int(side[y, x])
    return y - s + 1, x - s + 1, s


def tileable(patch):
    """Even out the scope lighting, then fade each edge into what lay beyond the opposite edge."""
    light = ndimage.gaussian_filter(patch, [SIZE / 14, SIZE / 14, 0], mode="reflect")
    out = np.clip(patch / np.maximum(light, 1e-3) * patch.mean(axis=(0, 1)), 0, 1)
    for axis in (0, 1):
        out = np.moveaxis(out, axis, 0)
        fade = np.linspace(0, 1, BLEND).reshape(-1, 1, 1)
        out = np.concatenate([out[SIZE:] * (1 - fade) + out[:BLEND] * fade, out[BLEND:SIZE]])
        out = np.moveaxis(out, 0, axis)
    return out


def normal_from_brightness(colour, strength=8.0):
    height = ndimage.gaussian_filter(colour.mean(axis=2), 1.0, mode="wrap")
    height -= ndimage.gaussian_filter(height, 12, mode="wrap")
    du = (np.roll(height, -1, 1) - np.roll(height, 1, 1)) * strength
    dv = (np.roll(height, -1, 0) - np.roll(height, 1, 0)) * strength
    normal = np.dstack([-du, -dv, np.ones_like(du)])
    return normal / np.linalg.norm(normal, axis=2, keepdims=True) * 0.5 + 0.5


def save(array, path):
    Image.fromarray(np.round(np.clip(array, 0, 1) * 255).astype(np.uint8)).save(path)


def build(dsad, out_dir):
    out_dir.mkdir(parents=True, exist_ok=True)
    entries = []
    for name, (photo, structures) in PHOTOS.items():
        image = np.asarray(Image.open(dsad / photo).convert("RGB"), dtype=float) / 255
        mask_path = dsad / photo.replace("image", "mask")
        organ = np.asarray(Image.open(mask_path).convert("L")) > 127
        brightness = image.mean(axis=2)
        y, x, side = largest_square(organ & (brightness > 0.08) & (brightness < 0.85))  # no glare, no shadow
        patch = Image.fromarray(np.round(image[y:y + side, x:x + side] * 255).astype(np.uint8))
        colour = tileable(np.asarray(patch.resize((SIZE + BLEND, SIZE + BLEND), Image.LANCZOS), dtype=float) / 255)
        save(colour, out_dir / f"{name}_basecolor.png")
        save(normal_from_brightness(colour), out_dir / f"{name}_normal.png")
        entries.append({"id": name, "base_color": f"{name}_basecolor.png", "normal": f"{name}_normal.png",
                        "structures": structures, "photo": photo, "patch_px": side})
        print(name, photo, f"{side} px patch")
    manifest = {
        "schema_version": 1, "kind": "tissue_textures", "tile_m": TILE_M, "size_px": SIZE,
        "source": "Dresden Surgical Anatomy Dataset, Carstens et al. 2023, https://doi.org/10.6084/m9.figshare.21702600.v1",
        "license": "CC-BY-4.0",
        "credit": "Tissue textures derived from the Dresden Surgical Anatomy Dataset (Carstens et al., 2023), CC BY 4.0",
        "note": "Photos of other patients, cropped, relit and made tileable. Surface look only; not the anatomy of any case.",
        "textures": entries,
    }
    (out_dir / "manifest.json").write_text(json.dumps(manifest, indent=2) + "\n", encoding="utf-8")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("dsad", type=Path, help="Folder holding the photos and masks named in PHOTOS, as in DSAD.zip")
    parser.add_argument("out_dir", type=Path, help="e.g. assets/materials/tissue")
    args = parser.parse_args()
    build(args.dsad, args.out_dir)
