"""Add rough teaching models of the cystic duct, cystic artery and the bile duct and
right hepatic artery they branch from to a case bundle.

TotalSegmentator does not label these structures, so they are not reconstructed from
the scan. Each is a curved tube placed from the case's own anatomy: it starts at the
gallbladder neck (the end of the gallbladder nearest the portal vein label) and runs
toward the portal vein, where the bile duct and hepatic artery lie. Lengths and
diameters are typical textbook values, not measurements of this patient.

The same run writes what the critical view of safety needs around those tubes: the
tube centrelines (centerlines.json), a fat and fibrous cover over the hepatocystic
triangle (criterion 1) and the cystic plate, the liver bed behind the lower third of
the gallbladder (criterion 2). The cover is a modelled shape; the plate is cut from
the case's own liver surface.
"""

import argparse
import itertools
import json
from pathlib import Path

import nibabel as nib
import numpy as np
import trimesh
from scipy import ndimage
from scipy.interpolate import PchipInterpolator
from scipy.spatial import cKDTree

from build_case import export_glb

GALLBLADDER, LIVER, PORTAL_VEIN = 4, 5, 64
# id, tissue, radius in meters
TUBES = (("cystic_duct", "duct", 0.002), ("cystic_artery", "vessel", 0.00125),
         ("common_bile_duct", "duct", 0.003), ("common_hepatic_duct", "duct", 0.003),
         ("right_hepatic_artery", "vessel", 0.00175))
TRUNK_RADIUS_MM = 5
BILE_DUCT_OFFSET_M = 0.014
# Distances along the portal vein, measured from the point level with the gallbladder neck.
JUNCTION_BELOW_NECK_M = 0.015
ARTERY_ABOVE_JUNCTION_M = 0.020
BILE_DUCT_BELOW_M, BILE_DUCT_ABOVE_M = 0.050, 0.012
# The right hepatic artery is shown from where it comes out behind the hepatic duct, one of
# these distances below the cystic artery's origin, to this far past it toward the liver.
# It keeps the last distance from the walls of the ducts.
HEPATIC_ARTERY_BEFORE_M, HEPATIC_ARTERY_AFTER_M = (0.010, 0.008, 0.006, 0.004), 0.014
HEPATIC_ARTERY_CLEAR_M = 0.001
SIDES, SEGMENTS = 12, 24
# The grasper jaw is 4.4 mm wide; one closure must be able to hold the duct or the artery alone.
MIN_WALL_GAP_M = 0.0045
# Three clips and a cut need this much duct, no nearer the bile duct wall than the margin.
MIN_CLIP_ROOM_M, BILE_DUCT_MARGIN_M = 0.0125, 0.004
# The same for the cystic artery, clear of the right hepatic artery: three clips 4 mm apart.
MIN_ARTERY_ROOM_M = 0.0115
# Weight of 'in front of the portal vein' against 'toward the gallbladder neck', tried in order.
BILE_DUCT_LEAN = (0.27, 0.6, 1.0, 1.7, 3.0, 6.0)
# Fat hides the duct and artery under this much tissue, and half-buries the bile duct.
FAT_OVER_TUBES_M, FAT_OVER_BILE_DUCT_M = 0.0035, 0.003
# Liver within this distance of the gallbladder counts as its bed.
BED_REACH_M, PLATE_LIFT_M = 0.003, 0.0003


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


def wall_gap(paths):
    """Narrowest space between the cystic duct and cystic artery walls, meters."""
    apart = np.linalg.norm(paths["cystic_duct"][:, None] - paths["cystic_artery"][None], axis=2)
    return apart.min() - TUBES[0][2] - TUBES[1][2]


def clip_room(duct, bile, gallbladder, bile_radius=TUBES[2][2]):
    """Length of a cystic tube between the gallbladder wall and its parent's margin, meters."""
    fine = np.concatenate([np.linspace(a, b, 8, endpoint=False)
                           for a, b in zip(duct[:-1], duct[1:])])
    apart = np.linalg.norm(fine[:, None] - bile[None], axis=2).min(axis=1)
    free = ~gallbladder.contains(fine) & (apart - bile_radius >= BILE_DUCT_MARGIN_M)
    return np.linalg.norm(np.diff(fine, axis=0), axis=1)[free[:-1] & free[1:]].sum()


def hepatic_artery(paths, branch, beside, front, hilumward):
    """Right hepatic artery through the cystic artery's origin, clear of both ducts."""
    radius = TUBES[4][2]
    # Run on toward the right lobe across the cystic artery, not back along it, so that
    # artery keeps its clip room.
    arrive = paths["cystic_artery"][-1] - paths["cystic_artery"][-2]
    arrive /= np.linalg.norm(arrive)
    across = beside + hilumward - ((beside + hilumward) @ arrive) * arrive
    across /= np.linalg.norm(across)
    # Start as far below the branch and as far behind the hepatic duct as leaves room.
    onward = branch + HEPATIC_ARTERY_AFTER_M * across
    for before, round_back in itertools.product(HEPATIC_ARTERY_BEFORE_M, (2, 1, 0.5, 0)):
        out = beside - round_back * front
        start = (branch - beside * 0.007 - hilumward * before
                 + out / np.linalg.norm(out) * (TUBES[3][2] + radius + 2 * HEPATIC_ARTERY_CLEAR_M))
        knots = np.array([start, branch, onward])
        along = np.concatenate([[0], np.linalg.norm(np.diff(knots, axis=0), axis=1).cumsum()])
        # Monotone between knots, so the curve does not swing back toward the duct.
        path = PchipInterpolator(along, knots)(np.linspace(0, along[-1], SEGMENTS + 1))
        if all(np.linalg.norm(path[:, None] - paths[name][None], axis=2).min() - radius - other
               >= HEPATIC_ARTERY_CLEAR_M for name, _, other in TUBES[:1] + TUBES[2:4]):
            return path
    raise ValueError("No right hepatic artery course clears the ducts")


def tube_paths(mask_path, case_dir):
    """Centreline of each tube in case space, gallbladder end first for the duct and artery."""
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
    # The cystic duct leaves the neck outward and joins it 15 mm below the neck. Where
    # the neck is so close that this leaves no room for clips, first swing the bile duct
    # further round to the front of the vein, away from the gallbladder, then join lower
    # and leave the neck more nearly parallel to the bile duct.
    front = np.array([0.0, 0.0, -1.0])
    front -= (front @ hilumward) * hilumward
    front /= np.linalg.norm(front)
    toward_neck = side / np.linalg.norm(side)
    courses = [(below, parallel) for below in np.arange(JUNCTION_BELOW_NECK_M, 0.0361, 0.003)
               for parallel in (0, 0.5, 1)]
    for (below, parallel), lean in ((course, lean) for course in courses
                                    for lean in BILE_DUCT_LEAN):
        side = toward_neck + lean * front
        side /= np.linalg.norm(side)

        def bile_duct(along):
            return center + along * hilumward + side * BILE_DUCT_OFFSET_M

        bile = np.linspace(bile_duct(neck_along - BILE_DUCT_BELOW_M),
                           bile_duct(neck_along + BILE_DUCT_ABOVE_M), SEGMENTS + 1)
        leave = outward * (1 - parallel) - hilumward * parallel
        duct = bezier(neck - outward * 0.003, neck + leave * (0.012 + 0.5 * parallel * (
            below - JUNCTION_BELOW_NECK_M)), bile_duct(neck_along - below))
        if clip_room(duct, bile, gallbladder) >= MIN_CLIP_ROOM_M:
            break
    else:
        raise ValueError("No cystic duct course leaves room for clips")
    inward = lambda point: (middle - point) / np.linalg.norm(middle - point)
    # Start inside the neck so each tube joins the gallbladder surface. The artery leaves
    # the trunk 20 mm above the junction and enters 6 mm hilum-ward of the duct. Where that
    # leaves less than a grasper jaw between the two walls, or buries the artery in the
    # liver, move first the entry along the gallbladder, then the origin up the trunk, then
    # the origin round the bile duct toward the back.
    liver = trimesh.load(case_dir / "liver.glb", force="mesh", process=False)
    for back, lift in ((back, lift) for back in (0, 1, 3)
                       for lift in np.arange(ARTERY_ABOVE_JUNCTION_M, 0.0321, 0.002)):
        beside = side - back * front
        artery_origin = (bile_duct(neck_along - JUNCTION_BELOW_NECK_M + lift)
                         + beside / np.linalg.norm(beside) * 0.007)
        for rise in np.arange(0.006, 0.0161, 0.001):
            entry = neck - outward * 0.008 + hilumward * rise
            if rise > 0.006:
                surface = gallbladder.vertices[
                    np.linalg.norm(gallbladder.vertices - entry, axis=1).argmin()]
                entry = surface + 0.002 * inward(surface)
            paths = {"cystic_duct": duct,
                     "cystic_artery": bezier(entry, (entry + artery_origin) / 2
                                             + hilumward * 0.006, artery_origin),
                     "common_bile_duct": bile}
            if (wall_gap(paths) >= MIN_WALL_GAP_M
                    and not liver.contains(paths["cystic_artery"]).any()):
                # Above the cystic duct's junction the bile duct is the common hepatic duct.
                paths["common_bile_duct"] = np.linspace(bile[0], duct[-1], SEGMENTS + 1)
                paths["common_hepatic_duct"] = np.linspace(duct[-1], bile[-1], SEGMENTS + 1)
                # The right hepatic artery comes out from behind the hepatic duct, gives off
                # the cystic artery and runs on toward the right lobe.
                try:
                    paths["right_hepatic_artery"] = hepatic_artery(
                        paths, artery_origin, beside / np.linalg.norm(beside), front, hilumward)
                except ValueError:
                    continue
                room = clip_room(paths["cystic_artery"], paths["right_hepatic_artery"],
                                 gallbladder, TUBES[4][2])
                if room >= MIN_ARTERY_ROOM_M:
                    return paths
    raise ValueError("No artery course leaves a jaw-wide gap to the cystic duct outside the liver")


def fat_cover(paths, gallbladder):
    """Convex pad spanning the duct, the artery and the bile duct between their two ends."""
    outside = lambda path: path[~gallbladder.contains(path)]
    bile = paths["common_bile_duct"]
    along = bile[-1] - bile[0]
    reach = sorted(((end - bile[0]) @ along) / (along @ along)
                   for end in (paths["cystic_duct"][-1], paths["cystic_artery"][-1]))
    edge = bile[0] + np.linspace(*reach, 9)[:, None] * along
    ball = trimesh.creation.icosphere(subdivisions=1).vertices
    cloud = [point + ball * radius
             for path, radius in ((outside(paths["cystic_duct"]), FAT_OVER_TUBES_M),
                                  (outside(paths["cystic_artery"]), FAT_OVER_TUBES_M),
                                  (edge, FAT_OVER_BILE_DUCT_M))
             for point in path]
    return trimesh.convex.convex_hull(np.concatenate(cloud))


def cystic_plate(liver, gallbladder, neck_end):
    """Liver surface facing the third of the gallbladder nearest the neck."""
    middle = gallbladder.vertices.mean(axis=0)
    axis = np.linalg.eigh(np.cov((gallbladder.vertices - middle).T))[1][:, -1]
    axis *= np.sign((neck_end - middle) @ axis)
    span = (gallbladder.vertices - middle) @ axis
    centers = liver.triangles_center
    near = cKDTree(gallbladder.vertices).query(centers)[0] < BED_REACH_M
    lower_third = (centers - middle) @ axis > span.max() - (span.max() - span.min()) / 3
    plate = liver.submesh([np.flatnonzero(near & lower_third)], append=True)
    plate = max(plate.split(only_watertight=False), key=lambda part: part.area)
    plate.vertices = plate.vertices + plate.vertex_normals * PLATE_LIFT_M
    return plate


def model_cystic(mask_path, case_dir):
    manifest_path = case_dir / "manifest.json"
    manifest = json.loads(manifest_path.read_text(encoding="utf-8"))
    names = {name for name, _, _ in TUBES}
    manifest["structures"] = [entry for entry in manifest["structures"]
                              if entry["id"] not in names]
    paths = tube_paths(mask_path, case_dir)
    for name, tissue, radius in TUBES:
        mesh = tube(paths[name], radius)
        export_glb(mesh, case_dir / (name + ".glb"))
        manifest["structures"].append({"id": name, "mesh": name + ".glb", "critical": True,
                                       "tissue": tissue, "origin": "hand_modeled"})
        length = np.linalg.norm(np.diff(paths[name], axis=0), axis=1).sum()
        print(f"{name}: {len(mesh.faces)} triangles, {length * 1000:.1f} mm long, "
              f"{radius * 2000:.1f} mm wide")
    (case_dir / "centerlines.json").write_text(json.dumps({
        "schema_version": 1, "case_id": manifest["case_id"], "units": "m",
        "tubes": [{"id": name, "radius_m": radius, "points": np.round(paths[name], 6).tolist()}
                  for name, _, radius in TUBES]}, indent=1) + "\n", encoding="utf-8")
    gallbladder = trimesh.load(case_dir / "gallbladder.glb", force="mesh", process=False)
    liver = trimesh.load(case_dir / "liver.glb", force="mesh", process=False)
    layers = (("hepatocystic_fat", fat_cover(paths, gallbladder), "hand_modeled"),
              ("cystic_plate", cystic_plate(liver, gallbladder, paths["cystic_duct"][0]), "auto"))
    manifest["centerlines"] = "centerlines.json"
    manifest["dissection"] = []
    for name, mesh, origin in layers:
        export_glb(mesh, case_dir / (name + ".glb"))
        manifest["dissection"].append({"id": name, "mesh": name + ".glb", "origin": origin})
        print(f"{name}: {len(mesh.faces)} triangles, {mesh.area * 1e4:.1f} cm2")
    manifest_path.write_text(json.dumps(manifest, indent=2) + "\n", encoding="utf-8")
    return paths


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("mask", type=Path, help="CT-Lite multilabel mask of the same subject")
    parser.add_argument("case_dir", type=Path, help="existing bundle such as ../assets/case_001")
    args = parser.parse_args()
    model_cystic(args.mask, args.case_dir)
