"""Build a Contract 1 liver/gallbladder bundle from a multilabel NIfTI."""

import argparse
import json
from pathlib import Path
import re
import tempfile

import nibabel as nib
import numpy as np
from scipy import ndimage
from skimage import measure
import trimesh


# Liver and gallbladder label values in each supported multilabel map.
LABEL_SETS = {"totalsegmentator": (5, 4), "amos22": (6, 4)}
FACE_LIMITS = (("liver", 30_000), ("gallbladder", 6_000))


def organ_mesh(mask, affine, origin_ras_mm, face_limit):
    component_labels, count = ndimage.label(mask)
    if count == 0:
        raise ValueError("Empty organ mask")
    if count > 1:
        sizes = np.bincount(component_labels.ravel())
        mask = component_labels == sizes[1:].argmax() + 1
    volume = ndimage.gaussian_filter(np.pad(mask, 2).astype(np.float32), 1.0)
    vertices, faces, _, _ = measure.marching_cubes(volume, level=0.5)
    ras = nib.affines.apply_affine(affine, vertices - 2) - origin_ras_mm
    gltf = ras[:, [0, 2, 1]] * [0.001, 0.001, -0.001]
    mesh = trimesh.Trimesh(gltf, faces[:, ::-1], process=True)
    if len(mesh.faces) > face_limit:
        mesh = mesh.simplify_quadric_decimation(face_count=face_limit)
    trimesh.smoothing.filter_taubin(mesh, iterations=10)
    mesh.fix_normals()
    return mesh


def export_glb(mesh, path):
    """Write POSITION, NORMAL and indices so importers need not derive shading."""
    normals = mesh.vertex_normals
    if not np.allclose(np.linalg.norm(normals, axis=1), 1, atol=1e-4):
        raise ValueError(f"Degenerate vertex normal in {path}")
    mesh.export(path, include_normals=True)


def build_case(mask_path, destination, source, labels="totalsegmentator", modality="CT"):
    if not re.fullmatch(r"case_[0-9]{3,}", destination.name):
        raise ValueError("Choose a case directory such as assets/case_001")
    if destination.exists():
        raise FileExistsError(f"Choose a new output directory: {destination}")
    image = nib.as_closest_canonical(nib.load(mask_path))
    if len(image.shape) != 3:
        raise ValueError("Expected a single 3D label volume")
    units = image.header.get_xyzt_units()[0]
    if units not in ("mm", "unknown"):
        raise ValueError(f"Expected affine distances in millimeters, got {units}")
    data = np.asanyarray(image.dataobj)
    liver_label, gb_label = LABEL_SETS[labels]
    gb_voxels = np.argwhere(data == gb_label)
    if not gb_voxels.size:
        raise ValueError(f"Missing gallbladder (label {gb_label})")
    origin = nib.affines.apply_affine(image.affine, gb_voxels.mean(axis=0))
    manifest = {"schema_version": 1, "case_id": destination.name, "source": source,
                "modality": modality, "structures": []}
    destination.parent.mkdir(parents=True, exist_ok=True)
    with tempfile.TemporaryDirectory(dir=destination.parent) as staging:
        folder = Path(staging) / destination.name
        folder.mkdir()
        for (name, limit), label in zip(FACE_LIMITS, (liver_label, gb_label)):
            mesh = organ_mesh(data == label, image.affine, origin, limit)
            filename = name + ".glb"
            export_glb(mesh, folder / filename)
            manifest["structures"].append({"id": name, "mesh": filename, "critical": False,
                                           "tissue": "soft", "origin": "auto"})
            print(f"{name}: {len(mesh.faces)} triangles")
        (folder / "manifest.json").write_text(json.dumps(manifest, indent=2) + "\n",
                                               encoding="utf-8")
        folder.rename(destination)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("mask", type=Path, help="Multilabel NIfTI, affine in millimeters")
    parser.add_argument("destination", type=Path, help="New bundle directory, e.g. assets/case_001")
    parser.add_argument("--source", required=True, help="Public dataset, case ID, and attribution")
    parser.add_argument("--labels", choices=LABEL_SETS, default="totalsegmentator")
    parser.add_argument("--modality", choices=("CT", "MR"), default="CT")
    args = parser.parse_args()
    build_case(args.mask, args.destination, args.source, args.labels, args.modality)
