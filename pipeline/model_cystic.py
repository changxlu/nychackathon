"""Add rough teaching models of the cystic duct and cystic artery to a case bundle.

TotalSegmentator does not label these structures, so they are not reconstructed from
the scan. Each is a curved tube placed from the case's own anatomy: it starts at the
gallbladder neck (the end of the gallbladder nearest the portal vein label) and runs
toward the portal vein, where the bile duct and hepatic artery lie. Lengths and
diameters are typical textbook values, not measurements of this patient.
"""

import argparse
import json
from pathlib import Path

import nibabel as nib
import numpy as np
import trimesh

from build_case import export_glb

GALLBLADDER, PORTAL_VEIN = 4, 64
# id, tissue, radius in meters
TUBES = (("cystic_duct", "duct", 0.002), ("cystic_artery", "vessel", 0.00125))
MAX_DUCT_M = 0.035
SIDES, SEGMENTS = 12, 24


def to_gltf(affine, voxels, origin_ras_mm):
    ras = nib.affines.apply_affine(affine, voxels) - origin_ras_mm
    return ras[:, [0, 2, 1]] * [0.001, 0.001, -0.001]


def bezier(start, control, end):
    t = np.linspace(0, 1, SEGMENTS + 1)[:, None]
    return (1 - t) ** 2 * start + 2 * t * (1 - t) * control + t ** 2 * end


def tube(path, radius):
    tangents = np.gradient(path, axis=0)
    tangents /= np.linalg.norm(tangents, axis=1, keepdims=True)
    normal = np.cross(tangents[0], [0.0, 1.0, 0.0])
    rings = []
    for point, tangent in zip(path, tangents):
        normal -= tangent * (normal @ tangent)
        normal /= np.linalg.norm(normal)
        binormal = np.cross(tangent, normal)
        angles = np.linspace(0, 2 * np.pi, SIDES, endpoint=False)[:, None]
        rings.append(point + radius * (np.cos(angles) * normal + np.sin(angles) * binormal))
    vertices = np.vstack(rings + [path[:1], path[-1:]])
    faces = []
    for ring in range(len(path) - 1):
        for side in range(SIDES):
            a, b = ring * SIDES + side, ring * SIDES + (side + 1) % SIDES
            faces += [[a, b, a + SIDES], [b, b + SIDES, a + SIDES]]
    first, last = len(vertices) - 2, len(vertices) - 1
    end = (len(path) - 1) * SIDES
    for side in range(SIDES):
        faces.append([first, (side + 1) % SIDES, side])
        faces.append([last, end + side, end + (side + 1) % SIDES])
    mesh = trimesh.Trimesh(vertices, faces, process=False)
    if not mesh.is_watertight or mesh.volume <= 0:
        raise ValueError("Tube is not a closed outward-facing surface")
    return mesh


def model_cystic(mask_path, case_dir):
    manifest_path = case_dir / "manifest.json"
    manifest = json.loads(manifest_path.read_text(encoding="utf-8"))
    present = {entry["id"] for entry in manifest["structures"]}
    if present & {name for name, _, _ in TUBES}:
        raise FileExistsError(f"{case_dir} already has cystic structures")
    image = nib.as_closest_canonical(nib.load(mask_path))
    data = np.asanyarray(image.dataobj)
    origin = nib.affines.apply_affine(image.affine, np.argwhere(data == GALLBLADDER).mean(axis=0))
    portal = to_gltf(image.affine, np.argwhere(data == PORTAL_VEIN), origin)
    if not len(portal):
        raise ValueError("Missing portal vein label; cannot orient the gallbladder neck")
    gallbladder = trimesh.load(case_dir / "gallbladder.glb", force="mesh", process=False)
    center = gallbladder.vertices.mean(axis=0)
    axis = np.linalg.eigh(np.cov((gallbladder.vertices - center).T))[1][:, -1]
    ends = [gallbladder.vertices[((gallbladder.vertices - center) @ (sign * axis)).argmax()]
            for sign in (1, -1)]
    gaps = [np.linalg.norm(portal - end, axis=1).min() for end in ends]
    neck = ends[int(np.argmin(gaps))]
    outward = (neck - center) / np.linalg.norm(neck - center)
    target = portal[np.linalg.norm(portal - neck, axis=1).argmin()]
    reach = np.linalg.norm(target - neck)
    junction = neck + (target - neck) / reach * min(reach - 0.006, MAX_DUCT_M)
    up = np.array([0.0, 1.0, 0.0])
    paths = {
        # Start inside the neck so each tube joins the gallbladder surface.
        "cystic_duct": bezier(neck - outward * 0.003, neck + outward * 0.010, junction),
        "cystic_artery": bezier(neck - outward * 0.008 + up * 0.002,
                                (neck + junction) / 2 + up * 0.012,
                                junction + up * 0.012),
    }
    for name, tissue, radius in TUBES:
        mesh = tube(paths[name], radius)
        export_glb(mesh, case_dir / (name + ".glb"))
        manifest["structures"].append({"id": name, "mesh": name + ".glb", "critical": True,
                                       "tissue": tissue, "origin": "hand_modeled"})
        length = np.linalg.norm(np.diff(paths[name], axis=0), axis=1).sum()
        print(f"{name}: {len(mesh.faces)} triangles, {length * 1000:.1f} mm long, "
              f"{radius * 2000:.1f} mm wide")
    manifest_path.write_text(json.dumps(manifest, indent=2) + "\n", encoding="utf-8")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("mask", type=Path, help="CT-Lite multilabel mask of the same subject")
    parser.add_argument("case_dir", type=Path, help="existing bundle such as ../assets/case_001")
    args = parser.parse_args()
    model_cystic(args.mask, args.case_dir)
