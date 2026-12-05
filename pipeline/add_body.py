"""Add the patient's skin surface from the CT a case was built from to that case bundle.

Writes CASE_DIR/body.glb and lists it under "surfaces" in the manifest: display only, not a
structure, so nothing collides with it or scores it. Same origin and axes as the case meshes.
The scan covers only part of the torso, so the surface is an open sleeve cut at the scan ends.
"""
import argparse
import json
from pathlib import Path

import nibabel as nib
import numpy as np
from scipy import ndimage
import trimesh

from build_case import LABEL_SETS, export_glb, organ_mesh

SKIN_HU = -300  # air is about -1000 HU, fat about -100 HU
SKIN = trimesh.visual.material.PBRMaterial(
    name="skin", baseColorFactor=[0.80, 0.62, 0.53, 1.0], metallicFactor=0.0,
    roughnessFactor=0.65, doubleSided=True)


def body_mask(ct):
    """Largest solid object in the scan, with lungs and bowel gas filled in."""
    solid = ndimage.binary_opening(ct > SKIN_HU, iterations=3)  # detaches the scanner couch
    labels, count = ndimage.label(solid)
    if count == 0:
        raise ValueError("No body found in the CT")
    solid = labels == np.bincount(labels.ravel())[1:].argmax() + 1
    for k in range(solid.shape[2]):  # axial slices: fills air inside the body outline
        solid[:, :, k] = ndimage.binary_fill_holes(solid[:, :, k])
    return solid


def add_body(ct_path, mask_path, case_dir, face_limit=8000, labels="totalsegmentator"):
    ct = nib.as_closest_canonical(nib.load(ct_path))
    mask = nib.as_closest_canonical(nib.load(mask_path))
    if ct.shape != mask.shape or not np.allclose(ct.affine, mask.affine, atol=1e-3):
        raise ValueError("CT and mask are not on the same grid")
    gallbladder = np.argwhere(np.asanyarray(mask.dataobj) == LABEL_SETS[labels][1])
    origin = nib.affines.apply_affine(mask.affine, gallbladder.mean(axis=0))
    solid = body_mask(ct.get_fdata(dtype=np.float32))
    mesh = organ_mesh(solid, ct.affine, origin, face_limit)
    # Open the flat caps marching cubes puts where the scan ends (glTF Y is head to foot): drop
    # the faces beyond a plane just inside each end and pull the rim onto that plane.
    low, high = mesh.bounds[:, 1] + [0.006, -0.006]
    y = mesh.vertices[:, 1]
    mesh.update_faces(~(((y < low) | (y > high))[mesh.faces].all(axis=1)))
    mesh.vertices[:, 1] = np.clip(mesh.vertices[:, 1], low, high)
    # Decimation can leave a fin: two triangles back to back on the same three vertices. Drop both.
    _, index, count = np.unique(np.sort(mesh.faces, axis=1), axis=0, return_inverse=True, return_counts=True)
    mesh.update_faces((count[index.ravel()] == 1) & (mesh.area_faces > 1e-12))
    mesh.remove_unreferenced_vertices()
    normals = np.array(mesh.vertex_normals)
    for vertex in np.flatnonzero(np.linalg.norm(normals, axis=1) < 0.5):
        normals[vertex] = mesh.face_normals[mesh.vertex_faces[vertex][0]]
    normals /= np.linalg.norm(normals, axis=1, keepdims=True)
    mesh = trimesh.Trimesh(mesh.vertices, mesh.faces, vertex_normals=normals, process=False)
    mesh.visual = trimesh.visual.TextureVisuals(material=SKIN)
    export_glb(mesh, case_dir / "body.glb")

    manifest_path = case_dir / "manifest.json"
    manifest = json.loads(manifest_path.read_text(encoding="utf-8"))
    # glTF +Z is posterior, so the largest Z is the patient's back: the plane that rests on the table.
    manifest["surfaces"] = [{"id": "body", "mesh": "body.glb", "origin": "auto",
                             "back_z_m": round(float(np.percentile(mesh.vertices[:, 2], 99)), 4)}]
    manifest_path.write_text(json.dumps(manifest, indent=2) + "\n", encoding="utf-8")
    print(f"body: {len(mesh.faces)} triangles, size {np.round(mesh.extents, 3)} m, "
          f"back at z = {manifest['surfaces'][0]['back_z_m']} m")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("ct", type=Path, help="CT NIfTI the case mask was segmented from")
    parser.add_argument("mask", type=Path, help="Multilabel NIfTI used to build the case")
    parser.add_argument("case_dir", type=Path, help="Existing case folder, e.g. assets/case_001")
    parser.add_argument("--triangles", type=int, default=8000)
    args = parser.parse_args()
    add_body(args.ct, args.mask, args.case_dir, args.triangles)
