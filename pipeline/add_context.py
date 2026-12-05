"""Add surrounding organs from the same TotalSegmentator mask to an existing case bundle.

Context only: low triangle counts, never critical. Uses the case origin (gallbladder label
centroid) and the same export path as build_case.py.
"""
import argparse
import json
from pathlib import Path

import nibabel as nib
import numpy as np
import trimesh

from build_case import export_glb, organ_mesh

# id: (TotalSegmentator v2 label, tissue, triangle limit)
CONTEXT = {
    "stomach": (6, "soft", 1500),
    "colon": (20, "soft", 1500),
    "duodenum": (19, "soft", 800),
    "pancreas": (7, "soft", 800),
    "portal_vein_and_splenic_vein": (64, "vessel", 800),
}


def add_context(mask_path, case_dir):
    image = nib.as_closest_canonical(nib.load(mask_path))
    data = np.asanyarray(image.dataobj)
    origin = nib.affines.apply_affine(image.affine, np.argwhere(data == 4).mean(axis=0))
    manifest_path = case_dir / "manifest.json"
    manifest = json.loads(manifest_path.read_text(encoding="utf-8"))
    present = {s["id"] for s in manifest["structures"]}
    for name, (label, tissue, limit) in CONTEXT.items():
        if name in present:
            continue
        mask = data == label
        if not mask.any():
            print(f"{name}: not labeled in this scan, skipped")
            continue
        mesh = organ_mesh(mask, image.affine, origin, limit)
        # Heavy decimation can leave zero-area triangles, which have no usable normal.
        mesh.update_faces(mesh.nondegenerate_faces() & (mesh.area_faces > 1e-12))
        mesh.remove_unreferenced_vertices()
        mesh.fix_normals()
        # Where a thin fold makes adjacent face normals cancel, use one adjacent face's normal.
        normals = np.array(mesh.vertex_normals)
        for vertex in np.flatnonzero(np.linalg.norm(normals, axis=1) < 0.5):
            normals[vertex] = mesh.face_normals[mesh.vertex_faces[vertex][0]]
        normals /= np.linalg.norm(normals, axis=1, keepdims=True)
        mesh = trimesh.Trimesh(mesh.vertices, mesh.faces, vertex_normals=normals, process=False)
        export_glb(mesh, case_dir / f"{name}.glb")
        manifest["structures"].append({"id": name, "mesh": f"{name}.glb", "critical": False,
                                       "tissue": tissue, "origin": "auto"})
        print(f"{name}: {len(mesh.faces)} triangles, kept {mesh.volume * 1e6:.0f} ml "
              f"of {mask.sum() * abs(np.linalg.det(image.affine[:3, :3])) / 1000:.0f} ml labeled")
    manifest_path.write_text(json.dumps(manifest, indent=2) + "\n", encoding="utf-8")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("mask", type=Path, help="TotalSegmentator multilabel NIfTI used to build the case")
    parser.add_argument("case_dir", type=Path, help="Existing case folder, e.g. assets/case_001")
    args = parser.parse_args()
    add_context(args.mask, args.case_dir)
