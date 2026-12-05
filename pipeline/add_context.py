"""Add surrounding organs from the mask a case was built from to that case bundle.

Context only: low triangle counts, never critical. Uses the case origin (gallbladder label
centroid) and the same export path as build_case.py.
"""
import argparse
import json
from pathlib import Path

import nibabel as nib
import numpy as np
import trimesh

from build_case import LABEL_SETS, export_glb, organ_mesh

# id: (tissue, triangle limit), then the label value of each id in each multilabel map.
CONTEXT = {
    "stomach": ("soft", 1500),
    "colon": ("soft", 1500),
    "duodenum": ("soft", 800),
    "pancreas": ("soft", 800),
    "portal_vein_and_splenic_vein": ("vessel", 800),
}
CONTEXT_LABELS = {
    "totalsegmentator": {"stomach": 6, "colon": 20, "duodenum": 19, "pancreas": 7,
                         "portal_vein_and_splenic_vein": 64},
    # AMOS22 labels neither the colon nor the portal vein.
    "amos22": {"stomach": 7, "duodenum": 13, "pancreas": 10},
}


def add_context(mask_path, case_dir, labels=None):
    image = nib.as_closest_canonical(nib.load(mask_path))
    data = np.asanyarray(image.dataobj)
    manifest_path = case_dir / "manifest.json"
    manifest = json.loads(manifest_path.read_text(encoding="utf-8"))
    # Label values differ per dataset (6 is stomach in TotalSegmentator, liver in AMOS22).
    labels = labels or ("amos22" if manifest["source"].startswith("AMOS22") else "totalsegmentator")
    origin = nib.affines.apply_affine(image.affine, np.argwhere(data == LABEL_SETS[labels][1]).mean(axis=0))
    present = {s["id"] for s in manifest["structures"]}
    for name, (tissue, limit) in CONTEXT.items():
        label = CONTEXT_LABELS[labels].get(name)
        if name in present or label is None:
            continue
        mask = data == label
        if not mask.any():
            print(f"{name}: not labeled in this scan, skipped")
            continue
        mesh = organ_mesh(mask, image.affine, origin, limit)
        # Heavy decimation can leave zero-area triangles, which have no usable normal.
        mesh.update_faces(mesh.nondegenerate_faces() & (mesh.area_faces > 1e-12))
        # It can also leave loose two-triangle slivers of a thin vessel; keep only real pieces.
        pieces = mesh.split(only_watertight=False)
        if len(pieces) > 1:
            mesh = trimesh.util.concatenate([piece for piece in pieces if len(piece.faces) >= 4])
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
    parser.add_argument("mask", type=Path, help="Multilabel NIfTI used to build the case")
    parser.add_argument("case_dir", type=Path, help="Existing case folder, e.g. assets/case_001")
    parser.add_argument("--labels", choices=CONTEXT_LABELS,
                        help="Default: amos22 if the manifest source starts with AMOS22, else totalsegmentator")
    args = parser.parse_args()
    add_context(args.mask, args.case_dir, args.labels)
