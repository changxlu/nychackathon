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
from scipy import ndimage

from build_case import export_glb

GALLBLADDER, LIVER, PORTAL_VEIN = 4, 5, 64
# id, tissue, radius in meters
TUBES = (("cystic_duct", "duct", 0.002), ("cystic_artery", "vessel", 0.00125),
         ("common_bile_duct", "duct", 0.003))
TRUNK_RADIUS_MM = 5
BILE_DUCT_OFFSET_M = 0.014
# Distances along the portal vein, measured from the point level with the gallbladder neck.
JUNCTION_BELOW_NECK_M = 0.015
ARTERY_ABOVE_JUNCTION_M = 0.020
BILE_DUCT_BELOW_M, BILE_DUCT_ABOVE_M = 0.050, 0.012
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


def portal_trunk(data, affine, origin, spacing_mm):
    """Center and hilum-ward direction of the main portal vein, its widest straight part."""
    depth = ndimage.distance_transform_edt(data == PORTAL_VEIN) * spacing_mm
    labels, count = ndimage.label(depth >= TRUNK_RADIUS_MM)
    if not count:
        raise ValueError("Missing portal vein trunk; cannot place the bile duct")
    largest = 1 + np.argmax(ndimage.sum(labels > 0, labels, range(1, count + 1)))
    points = to_gltf(affine, np.argwhere(labels == largest), origin)
    center = points.mean(axis=0)
    axis = np.linalg.eigh(np.cov((points - center).T))[1][:, -1]
    liver = to_gltf(affine, np.argwhere(data == LIVER), origin).mean(axis=0)
    return center, axis if (liver - center) @ axis > 0 else -axis


def model_cystic(mask_path, case_dir):
    manifest_path = case_dir / "manifest.json"
    manifest = json.loads(manifest_path.read_text(encoding="utf-8"))
    names = {name for name, _, _ in TUBES}
    manifest["structures"] = [entry for entry in manifest["structures"]
                              if entry["id"] not in names]
    image = nib.as_closest_canonical(nib.load(mask_path))
    data = np.asanyarray(image.dataobj)
    origin = nib.affines.apply_affine(image.affine, np.argwhere(data == GALLBLADDER).mean(axis=0))
    center, hilumward = portal_trunk(data, image.affine, origin,
                                     float(image.header.get_zooms()[0]))
    gallbladder = trimesh.load(case_dir / "gallbladder.glb", force="mesh", process=False)
    middle = gallbladder.vertices.mean(axis=0)
    axis = np.linalg.eigh(np.cov((gallbladder.vertices - middle).T))[1][:, -1]
    ends = [gallbladder.vertices[((gallbladder.vertices - middle) @ (sign * axis)).argmax()]
            for sign in (1, -1)]

    def off_trunk(point):
        along = (point - center) @ hilumward
        return along, point - center - along * hilumward

    neck = min(ends, key=lambda end: np.linalg.norm(off_trunk(end)[1]))
    outward = (neck - middle) / np.linalg.norm(neck - middle)
    neck_along, side = off_trunk(neck)
    # The bile duct lies in front of the portal vein, on the gallbladder's side of it.
    front = np.array([0.0, 0.0, -1.0])
    front -= (front @ hilumward) * hilumward
    side = side / np.linalg.norm(side) + 0.27 * front / np.linalg.norm(front)
    side /= np.linalg.norm(side)

    def bile_duct(along):
        return center + along * hilumward + side * BILE_DUCT_OFFSET_M

    junction = bile_duct(neck_along - JUNCTION_BELOW_NECK_M)
    artery_origin = bile_duct(neck_along - JUNCTION_BELOW_NECK_M + ARTERY_ABOVE_JUNCTION_M)
    artery_origin = artery_origin + side * 0.007
    artery_entry = neck - outward * 0.008 + hilumward * 0.006
    paths = {
        # Start inside the neck so each tube joins the gallbladder surface.
        "cystic_duct": bezier(neck - outward * 0.003, neck + outward * 0.012, junction),
        "cystic_artery": bezier(artery_entry, (artery_entry + artery_origin) / 2
                                + hilumward * 0.006, artery_origin),
        "common_bile_duct": np.linspace(bile_duct(neck_along - BILE_DUCT_BELOW_M),
                                        bile_duct(neck_along + BILE_DUCT_ABOVE_M), SEGMENTS + 1),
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
    return paths


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("mask", type=Path, help="CT-Lite multilabel mask of the same subject")
    parser.add_argument("case_dir", type=Path, help="existing bundle such as ../assets/case_001")
    args = parser.parse_args()
    model_cystic(args.mask, args.case_dir)
