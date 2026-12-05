"""Add the patient's skin surface from the CT a case was built from to that case bundle.

Writes CASE_DIR/body.glb and lists it under "surfaces" in the manifest: display only, not a
structure, so nothing collides with it or scores it. Same origin and axes as the case meshes.
The scan covers only part of the torso, so the surface is an open sleeve cut at the scan ends.

The skin is measured as a distance from the body's long axis at every angle and height. A coarse
grid of that distance is the mesh; the fine remainder (navel, folds) is baked into a normal map,
so the detail costs no triangles. Skin colour and pores are generated, not taken from the scan.
"""
import argparse
import json
from pathlib import Path

import nibabel as nib
import numpy as np
from PIL import Image
from scipy import ndimage
import trimesh

from build_case import LABEL_SETS, export_glb

SKIN_HU = -300
SKIN_RGB = np.array([0.80, 0.62, 0.53])
TEXTURE = (1024, 512)  # around the body, along it
COLUMNS, ROW_MM = 40, 20.0
COARSE_MM = 6.0  # detail finer than this goes to the normal map
MAX_RELIEF_MM = 4.0  # larger steps are scan ends, cables or the couch
MIN_STAR_OVERLAP = 0.99


def body_mask(ct):
    """Largest solid object in the scan, with lungs and bowel gas filled in."""
    solid = ndimage.binary_opening(ct > SKIN_HU, iterations=3)
    labels, count = ndimage.label(solid)
    if count == 0:
        raise ValueError("No body found in the CT")
    solid = labels == np.bincount(labels.ravel())[1:].argmax() + 1
    for k in range(solid.shape[2]):
        solid[:, :, k] = ndimage.binary_fill_holes(solid[:, :, k])
    return solid


def skin_radius(ct, solid, zooms, centre, angles):
    """Distance in mm from the axis to the skin, per slice and angle.

    The edge is read from the CT values themselves, so it is finer than one voxel; the solid mask
    only keeps the couch and clothing out.
    """
    near = ndimage.binary_dilation(solid, iterations=2)
    soft = np.where(near, ndimage.gaussian_filter(ct, 0.7), -1000.0)
    soft = np.clip((soft - SKIN_HU) / 400.0 + 0.5, 0.0, 1.0).astype(np.float32)
    reach = np.hypot(*(np.array(solid.shape[:2]) * zooms[:2]))
    steps = np.arange(0, reach, 0.5 * min(zooms[:2]))
    i = centre[0] + np.outer(np.cos(angles), steps) / zooms[0]
    j = centre[1] + np.outer(np.sin(angles), steps) / zooms[1]
    radius = np.zeros((solid.shape[2], len(angles)), dtype=np.float32)
    inside = total = 0
    for k in range(solid.shape[2]):
        value = ndimage.map_coordinates(soft[:, :, k], [i, j], order=1, cval=0.0)
        last = value.shape[1] - 1 - np.argmax(value[:, ::-1] >= 0.5, axis=1)  # outermost solid sample
        a = value[np.arange(len(angles)), last]
        b = value[np.arange(len(angles)), np.minimum(last + 1, value.shape[1] - 1)]
        radius[k] = steps[last] + np.where(a > b, (a - 0.5) / np.maximum(a - b, 1e-6), 0) * (steps[1] - steps[0])
        within = steps[None, :] <= radius[k][:, None]
        filled = ndimage.map_coordinates(solid[:, :, k].astype(np.float32), [i, j], order=0) > 0.5
        inside += (within & filled).sum()
        total += (within | filled).sum()
    if inside / total < MIN_STAR_OVERLAP:
        raise ValueError("Body outline folds back on itself (arms in the scan?); a radial skin would be wrong")
    return radius


def textures(detail_mm, pixel_mm, rng):
    """Normal map from the fine skin relief plus generated pores; base colour with shallow shading of hollows."""
    pores = ndimage.gaussian_filter(rng.standard_normal(detail_mm.shape), 0.8, mode="wrap") * 0.06
    height = detail_mm + pores
    du = (np.roll(height, -1, 1) - np.roll(height, 1, 1)) / (2 * pixel_mm[0])
    dv = np.gradient(height, axis=0) / pixel_mm[1]
    normal = np.dstack([-du, -dv, np.ones_like(du)])
    normal /= np.linalg.norm(normal, axis=2, keepdims=True)
    tone = ndimage.gaussian_filter(rng.standard_normal(detail_mm.shape), 40, mode="wrap")
    tone = 1 + 0.04 * tone / np.abs(tone).max() - 0.06 * np.clip(-detail_mm / 3.0, 0, 1)
    colour = np.clip(SKIN_RGB * tone[..., None], 0, 1)
    as_image = lambda a: Image.fromarray(np.round(a * 255).astype(np.uint8))
    return as_image(colour).resize((TEXTURE[0] // 2, TEXTURE[1] // 2), Image.LANCZOS), as_image(normal * 0.5 + 0.5)


def add_body(ct_path, mask_path, case_dir, labels="totalsegmentator"):
    ct = nib.as_closest_canonical(nib.load(ct_path))
    mask = nib.as_closest_canonical(nib.load(mask_path))
    if ct.shape != mask.shape or not np.allclose(ct.affine, mask.affine, atol=1e-3):
        raise ValueError("CT and mask are not on the same grid")
    gallbladder = np.argwhere(np.asanyarray(mask.dataobj) == LABEL_SETS[labels][1])
    origin = nib.affines.apply_affine(mask.affine, gallbladder.mean(axis=0))
    volume = ct.get_fdata(dtype=np.float32)
    solid = body_mask(volume)
    zooms = np.array(ct.header.get_zooms()[:3], dtype=float)
    slices = np.flatnonzero(solid.any(axis=(0, 1)))
    solid, volume = solid[:, :, slices[0]:slices[-1] + 1], volume[:, :, slices[0]:slices[-1] + 1]
    centre = np.argwhere(solid.any(axis=2)).mean(axis=0)

    width, height = TEXTURE
    angles = np.arange(width) * 2 * np.pi / width
    fine = skin_radius(volume, solid, zooms, centre, angles)[::-1]  # row 0 = head end = top of the texture
    fine = ndimage.zoom(fine, (height / fine.shape[0], 1), order=1, mode="nearest", grid_mode=True)
    length_mm = solid.shape[2] * zooms[2]
    pixel_mm = (2 * np.pi * fine.mean() / width, length_mm / height)
    coarse = ndimage.gaussian_filter(fine, [COARSE_MM / pixel_mm[1], COARSE_MM / pixel_mm[0]], mode=["nearest", "wrap"])

    rows = max(2, int(round(length_mm / ROW_MM)) + 1)
    v, u = np.meshgrid(np.linspace(0, 1, rows), np.linspace(0, 1, COLUMNS + 1), indexing="ij")
    r = ndimage.map_coordinates(coarse, [v * (height - 1), u * width], order=1, mode="grid-wrap")
    k = slices[0] + (1 - v) * (solid.shape[2] - 1)
    voxels = np.stack([centre[0] + r * np.cos(2 * np.pi * u) / zooms[0],
                       centre[1] + r * np.sin(2 * np.pi * u) / zooms[1], k], axis=-1).reshape(-1, 3)
    ras = nib.affines.apply_affine(ct.affine, voxels) - origin
    vertices = ras[:, [0, 2, 1]] * [0.001, 0.001, -0.001]
    a = (np.arange(rows - 1)[:, None] * (COLUMNS + 1) + np.arange(COLUMNS)[None]).ravel()
    faces = np.concatenate([np.stack([a, a + 1, a + COLUMNS + 2], 1), np.stack([a, a + COLUMNS + 2, a + COLUMNS + 1], 1)])
    mesh = trimesh.Trimesh(vertices, faces, process=False)
    outward = mesh.triangles_center - [mesh.centroid[0], 0, mesh.centroid[2]]
    outward[:, 1] = 0
    if (mesh.face_normals * outward).sum() < 0:
        mesh.faces = mesh.faces[:, ::-1]
    # The first and last columns are the same seam; give both the same normal.
    normals = np.array(mesh.vertex_normals).reshape(rows, COLUMNS + 1, 3)
    seam = normals[:, 0] + normals[:, -1]
    normals[:, 0] = normals[:, -1] = seam / np.linalg.norm(seam, axis=1, keepdims=True)

    detail = np.clip(ndimage.gaussian_filter(fine, 2.5, mode=["nearest", "wrap"]) - coarse, -MAX_RELIEF_MM, MAX_RELIEF_MM)
    detail *= np.clip(np.minimum(np.arange(height), np.arange(height)[::-1]) / 16.0, 0, 1)[:, None]  # no relief at the cut ends
    colour, normal_map = textures(detail, pixel_mm, np.random.default_rng(0))
    mesh = trimesh.Trimesh(vertices, mesh.faces, vertex_normals=normals.reshape(-1, 3), process=False)
    mesh.visual = trimesh.visual.TextureVisuals(
        uv=np.stack([u.ravel(), 1 - v.ravel()], axis=1),  # trimesh flips V on export; glTF V runs down the image
        material=trimesh.visual.material.PBRMaterial(
            name="skin", baseColorFactor=[1.0, 1.0, 1.0, 1.0], baseColorTexture=colour, normalTexture=normal_map,
            metallicFactor=0.0, roughnessFactor=0.55, doubleSided=True))
    export_glb(mesh, case_dir / "body.glb")

    manifest_path = case_dir / "manifest.json"
    manifest = json.loads(manifest_path.read_text(encoding="utf-8"))
    manifest["surfaces"] = [{"id": "body", "mesh": "body.glb", "origin": "auto",
                             "back_z_m": round(float(np.percentile(mesh.vertices[:, 2], 99)), 4)}]
    manifest_path.write_text(json.dumps(manifest, indent=2) + "\n", encoding="utf-8")
    print(f"body: {len(mesh.faces)} triangles, size {np.round(mesh.extents, 3).tolist()} m, "
          f"relief in normal map {np.abs(detail).max():.1f} mm peak")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("ct", type=Path, help="CT NIfTI the case was segmented from")
    parser.add_argument("mask", type=Path, help="Multilabel NIfTI used to build the case")
    parser.add_argument("case_dir", type=Path, help="Existing case folder, e.g. assets/case_001")
    args = parser.parse_args()
    add_body(args.ct, args.mask, args.case_dir)
