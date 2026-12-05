"""Find a task camera and a gallbladder pull from which given tube points can all be seen.

Offline stand-in for the simulator's critical-view sight check: straight lines from a
camera to each point, blocked by the meshes that stay in the scene. The gallbladder is
turned rigidly about its neck, as the simulator's retraction does; nothing deforms.
Reference only. No clinician review. Not for clinical use.
"""

import numpy as np
from scipy.spatial.transform import Rotation

CAMERA_DISTANCE_M = 0.12
CAMERA_FROM = np.array([-1.0, -2.0, -1.0]) / 6 ** 0.5  # B's default task camera, from the neck
CAMERA_COUNT = 600
PULL_DEG = 35                                          # B's full retraction
# Fundus pull directions tried in order; glTF axes: +x patient right, +y head, +z back.
PULLS = ((1, -1, 0), (1, -1, 1), (1, 0, 0), (1, 0, 1), (1, 1, 0), (1, 1, 1), (0, 1, 0))
STEADY_DEG = 12                                        # a view counts if its neighbours see too


def directions(count=CAMERA_COUNT):
    """Evenly spread unit vectors on the front half of the sphere."""
    index = np.arange(count) + 0.5
    polar, turn = np.arccos(1 - 2 * index / count), np.pi * (1 + 5 ** 0.5) * index
    sphere = np.c_[np.cos(turn) * np.sin(polar), np.cos(polar), np.sin(turn) * np.sin(polar)]
    return sphere[sphere[:, 2] < 0]


def find_view(points, owners, fixed, gallbladder, pivot, fundus, look_at):
    """Camera and pull that see every point, or failing that the most points.

    `owners[i]` names the mesh in `fixed` that point i lies on and so cannot hide it.
    """
    points, around = np.asarray(points), directions()
    cameras = look_at + CAMERA_DISTANCE_M * around
    starts = np.repeat(cameras, len(points), axis=0)
    rays = np.tile(points, (len(cameras), 1)) - starts
    reach = np.linalg.norm(rays, axis=1)
    rays /= reach[:, None]
    own = np.tile(owners, len(cameras))

    def hidden(mesh, starts, rays):
        hit = np.zeros(len(starts), bool)
        where, ray = mesh.ray.intersects_location(starts, rays)[:2]
        if len(where):
            hit[ray[np.linalg.norm(where - starts[ray], axis=1) < reach[ray] - 1e-4]] = True
        return hit

    blocked = np.zeros(len(starts), bool)
    for name, mesh in fixed.items():
        blocked |= hidden(mesh, starts, rays) & (own != name)
    arm = (fundus - pivot) / np.linalg.norm(fundus - pivot)
    steady = around @ around.T >= np.cos(np.radians(STEADY_DEG))
    partial = None
    for pull in PULLS:
        pull = np.array(pull, float)
        pull = pull - (pull @ arm) * arm
        pull /= np.linalg.norm(pull)
        back = Rotation.from_rotvec(np.radians(PULL_DEG) * np.cross(arm, pull)).inv()
        sees = ~(blocked | hidden(gallbladder, back.apply(starts - pivot) + pivot,
                                  back.apply(rays))).reshape(len(cameras), len(points))
        full = sees.all(axis=1)
        if full.any():
            # The view with the most neighbours that also see everything, then nearest B's.
            best = max(np.flatnonzero(full),
                       key=lambda i: (int((steady[i] & full).sum()), around[i] @ CAMERA_FROM))
            return {"camera": cameras[best], "pull_dir": pull, "pull_deg": PULL_DEG,
                    "seen": sees[best]}
        best = max(range(len(cameras)), key=lambda i: (int(sees[i].sum()), around[i] @ CAMERA_FROM))
        if partial is None or sees[best].sum() > partial["seen"].sum():
            partial = {"camera": cameras[best], "pull_dir": pull, "pull_deg": PULL_DEG,
                       "seen": sees[best]}
    return partial
