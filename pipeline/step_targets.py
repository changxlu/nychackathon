"""Write step_targets.json: where the instruments go in each step of chole_cvs.

For scripted playback of laparoscopic cholecystectomy (gallbladder removal) in the
simulator. Every point is computed from the case bundle (gallbladder, fat cover,
cystic plate, tube centrelines), in case space: meters, glTF axes, same origin as the
GLBs. Reference only: nothing here is scored. The clip layout (two clips on the side
that stays, one on the gallbladder side, cut between) is a common teaching layout, an
assumption and not from a cited source. No clinician review. Not for clinical use.
"""

import argparse
import json
from pathlib import Path

import numpy as np
import trimesh
from scipy.spatial import cKDTree

from sight import find_view

# Arc length along the exposed tube, measured from where it leaves the gallbladder.
# Stops as fractions of the usable length, which starts where the tube leaves the
# gallbladder: clip on the gallbladder side, cut, two clips on the side that stays.
STOPS = (("clip", 0.16), ("cut", 0.40), ("clip", 0.64), ("clip", 1.0))
USABLE_MAX_M = 0.0125
GRASP_CLEAR_OF_LIVER_M = 0.008
MIN_CLIP_GAP_M = 0.004          # B's MinDivideGap between two neighbouring clips
KEEP_FROM_PARENT_M = 0.004      # last clip to the wall of the duct or artery the tube joins
HOOK_CLEAR_M = 0.0025           # hook stations to any tube wall: B's 1.5 mm tip sphere and 1 mm
SWEEP_AT = (0.1, 0.26, 0.42, 0.58, 0.74, 0.9)
PLATE_POINTS = 5
# glTF = (R, S, -A): +x patient right, +y head, +z back.
ANTERIOR, LATERAL_INFERIOR = np.array([0, 0, -1.0]), np.array([1.0, -1.0, 0])


def unit(vector):
    return vector / np.linalg.norm(vector)


def load(case_dir, name):
    return trimesh.load(case_dir / (name + ".glb"), force="mesh", process=False)


def resample(path, count=200):
    length = np.r_[0, np.cumsum(np.linalg.norm(np.diff(path, axis=0), axis=1))]
    at = np.linspace(0, length[-1], count)
    return np.stack([np.interp(at, length, path[:, axis]) for axis in range(3)], axis=1), at


def wall_gap(points, tubes):
    """Distance from each point to the nearest wall of the given tubes."""
    return np.min([np.linalg.norm(line[None] - np.atleast_2d(points)[:, None], axis=2).min(axis=1)
                   - radius for line, radius in tubes], axis=0)


def tube_stops(path, gallbladder, view, parent):
    """Clip and cut stops along one tube, gallbladder end first."""
    points, length = resample(path)
    total = length[-1]
    exit_at = length[np.flatnonzero(~gallbladder.contains(points))[0]]

    def stop(kind, along):
        index = np.searchsorted(length, exit_at + along)
        tangent = unit(points[min(index + 1, len(points) - 1)] - points[index - 1])
        return {"kind": kind, "s": round(float(length[index] / total), 4),
                "pos": np.round(points[index], 6).tolist(),
                "tangent": np.round(tangent, 4).tolist(),
                "approach": np.round(unit(view - (view @ tangent) * tangent), 4).tolist()}

    near = (wall_gap(points, parent) < KEEP_FROM_PARENT_M) & (length > exit_at)
    limit = length[np.flatnonzero(near)[0]]
    usable = min(limit - exit_at, USABLE_MAX_M)
    if usable * (STOPS[3][1] - STOPS[2][1]) < MIN_CLIP_GAP_M:
        raise ValueError(f"only {usable * 1000:.1f} mm of tube for three clips and a cut")
    stops = [stop(kind, usable * share) for kind, share in STOPS]
    return stops, exit_at


def step_targets(case_dir):
    manifest = json.loads((case_dir / "manifest.json").read_text(encoding="utf-8"))
    tubes = {tube["id"]: (np.array(tube["points"]), tube["radius_m"]) for tube in json.loads(
        (case_dir / manifest["centerlines"]).read_text(encoding="utf-8"))["tubes"]}
    gallbladder, liver, fat, plate = (load(case_dir, name) for name in (
        "gallbladder", "liver", "hepatocystic_fat", "cystic_plate"))
    duct, artery = tubes["cystic_duct"][0], tubes["cystic_artery"][0]
    neck = (duct[0] + artery[0]) / 2

    # Triangle plane through the exposed duct and artery; its normal faces the front.
    exposed = np.concatenate([path[~gallbladder.contains(path)] for path in (duct, artery)])
    middle = exposed.mean(axis=0)
    normal = np.linalg.svd(exposed - middle)[2][-1]
    normal *= np.sign(normal @ ANTERIOR)

    # The cystic duct joins where the common bile duct becomes the common hepatic duct.
    main_duct = [tubes[name] for name in ("common_bile_duct", "common_hepatic_duct")
                 if name in tubes]
    duct_stops, duct_exit = tube_stops(duct, gallbladder, normal, main_duct)
    # The cystic artery ends on the right hepatic artery.
    artery_stops, artery_exit = tube_stops(artery, gallbladder, normal,
                                           [tubes["right_hepatic_artery"]])

    # Retraction: bite the gallbladder wall a third of the way from the neck to the
    # far end, on the front where the liver is not in the way, and pull to the patient's right and toward the feet.
    centre = gallbladder.vertices.mean(axis=0)
    axis = np.linalg.eigh(np.cov((gallbladder.vertices - centre).T))[1][:, -1]
    axis *= np.sign((neck - centre) @ axis)
    span = (gallbladder.vertices - centre) @ axis
    core = centre + axis * (span.max() - (span.max() - span.min()) / 3)
    side = unit(ANTERIOR - (ANTERIOR @ axis) * axis)
    turns = np.linspace(0, 2 * np.pi, 24, endpoint=False)
    around = np.cos(turns)[:, None] * side + np.sin(turns)[:, None] * np.cross(axis, side)
    wall = []
    for direction in around:
        hits = gallbladder.ray.intersects_location([core], [direction])[0]
        wall.append(hits[np.argmax((hits - core) @ direction)])
    # Of the ring of wall points there, the most frontal one clear of the liver.
    clear = cKDTree(liver.vertices).query(wall)[0]
    free = np.flatnonzero(clear >= min(GRASP_CLEAR_OF_LIVER_M, clear.max()))
    grasp = wall[free[np.argmax(around[free] @ ANTERIOR)]]
    fundus = gallbladder.vertices[np.argmin(span)]

    # Fat cover: stations along the midline between duct and artery, with the front
    # and back faces of the cover at each.
    duct_line, artery_line = resample(duct, 101)[0], resample(artery, 101)[0]
    sweep = []
    for at in SWEEP_AT:
        mid = (duct_line[round(at * 100)] + artery_line[round(at * 100)]) / 2
        hits = fat.ray.intersects_location([mid - normal * 0.05], [normal])[0]
        if len(hits) < 2:
            continue  # this station is inside the gallbladder wall or outside the cover
        depth = (hits - mid) @ normal
        # Each face point, moved off the cover until an energised hook there touches no tube.
        faces = [next(point for point in hits[pick(depth)] + away * normal * np.arange(
            0, 0.01, 0.00025)[:, None] if wall_gap(point, tubes.values())[0] >= HOOK_CLEAR_M)
            for pick, away in ((np.argmax, 1), (np.argmin, -1))]
        sweep.append({"s": at, "front": np.round(faces[0], 6).tolist(),
                      "back": np.round(faces[1], 6).tolist()})
    if len(sweep) < 3:
        raise ValueError("fat cover does not span the triangle")

    # Cystic plate: spread points over the plate, neck end first.
    centers, normals = plate.triangles_center, plate.face_normals
    picked = [int(np.argmin(np.linalg.norm(centers - neck, axis=1)))]
    while len(picked) < PLATE_POINTS:
        picked.append(int(np.argmax(cKDTree(centers[picked]).query(centers)[0])))
    picked.sort(key=lambda index: np.linalg.norm(centers[index] - neck))

    def points(mesh_points):
        return np.round(mesh_points, 6).tolist()

    # Critical view: one camera, with the gallbladder pulled, that sees every clip and cut
    # stop on both cystic tubes, or as many as any camera can. Blockers are the structures B keeps in the scene.
    sight_points = [(name, stop) for name, stops in (("cystic_duct", duct_stops),
                                                     ("cystic_artery", artery_stops))
                    for stop in stops]
    view = find_view([stop["pos"] for _, stop in sight_points],
                     [name for name, _ in sight_points],
                     {name: load(case_dir, name) for name in ("liver", *tubes)},
                     gallbladder, neck, fundus, middle)

    targets = {
        "schema_version": 1, "case_id": manifest["case_id"], "task_id": "chole_cvs",
        "units": "m",
        "about": "Instrument target points per step for scripted playback. Case space, glTF "
                 "axes (+x patient right, +y head, +z back); in Unity negate x of every "
                 "point and direction, as the glTF importer does. Computed from the case meshes "
                 "and centerlines.json. Reference only, not scored. Clip layout is an "
                 "assumption. No clinician review. Not for clinical use.",
        "triangle": {"center": points(middle), "normal_front": np.round(normal, 4).tolist()},
        # Offline straight-line check with the gallbladder turned rigidly about `pivot`;
        # a starting point for B's camera and retraction, not a Unity result.
        "sight": {
            "camera": points(view["camera"]),
            "pull_dir": np.round(view["pull_dir"], 4).tolist(), "pull_deg": view["pull_deg"],
            "sees_all": bool(view["seen"].all()),
            "points": [{"structure": name, "s": stop["s"], "pos": stop["pos"], "seen": bool(seen)}
                       for (name, stop), seen in zip(sight_points, view["seen"])]},
        "steps": {
            "retract_gallbladder": {
                "tool": "grasper_L", "grasp": points(grasp), "pivot": points(neck),
                "pull_dir": np.round(unit(LATERAL_INFERIOR), 4).tolist(),
                "fundus": points(fundus)},
            "clear_triangle": {"tool": "hook", "sweep": sweep},
            "expose_cystic_plate": {
                "tool": "hook",
                "points": [{"pos": points(centers[index]),
                            "normal": np.round(normals[index], 4).tolist()} for index in picked]},
            "critical_view": {
                "tool": "grasper_L", "look_at": points(middle),
                "view_dirs": {"front": np.round(unit(middle - view["camera"]), 4).tolist()}},
            "clip_duct": {"tool": "clip_applier", "structure": "cystic_duct",
                          "clips": [stop for stop in duct_stops if stop["kind"] == "clip"]},
            "clip_artery": {"tool": "clip_applier", "structure": "cystic_artery",
                            "clips": [stop for stop in artery_stops if stop["kind"] == "clip"]},
            "divide_duct": {"tool": "scissors", "structure": "cystic_duct",
                            "cut": next(stop for stop in duct_stops if stop["kind"] == "cut")},
            "divide_artery": {"tool": "scissors", "structure": "cystic_artery",
                              "cut": next(stop for stop in artery_stops if stop["kind"] == "cut")},
        },
    }
    for step in targets["steps"].values():
        for stop in step.get("clips", []) + ([step["cut"]] if "cut" in step else []):
            del stop["kind"]
    (case_dir / "step_targets.json").write_text(json.dumps(targets, indent=1) + "\n",
                                                encoding="utf-8")
    manifest["step_targets"] = "step_targets.json"
    (case_dir / "manifest.json").write_text(json.dumps(manifest, indent=2) + "\n",
                                            encoding="utf-8")
    print(f"{manifest['case_id']}: duct leaves the gallbladder at {duct_exit * 1000:.1f} mm, "
          f"artery at {artery_exit * 1000:.1f} mm; {len(sweep)} sweep stations, "
          f"{len(picked)} plate points")
    return targets


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("case_dir", type=Path, nargs="+",
                        help="bundle with centerlines.json, such as ../assets/case_001")
    for case in parser.parse_args().case_dir:
        step_targets(case)
