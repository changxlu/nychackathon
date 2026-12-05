"""Model an operating-table top to stand on a room's table column.

Writes OUT_DIR/operating_table.glb and OUT_DIR/manifest.json. Room space (contracts/environment.md):
meters, +Y up, origin on the floor under the table centre. The patient's head is toward +Z.
Modeled from typical table dimensions, not copied from any product and not from a scan.
"""
import argparse
import json
from pathlib import Path

import numpy as np
from PIL import Image
from scipy import ndimage
import trimesh
from trimesh.visual.material import PBRMaterial

TILE_M = 0.25  # one texture tile covers this much surface


def as_image(array):
    return Image.fromarray(np.round(np.clip(array, 0, 1) * 255).astype(np.uint8))


def normal_map(height, strength):
    du = (np.roll(height, -1, 1) - np.roll(height, 1, 1)) * strength
    dv = (np.roll(height, -1, 0) - np.roll(height, 1, 0)) * strength
    normal = np.dstack([-du, -dv, np.ones_like(du)])
    return as_image(normal / np.linalg.norm(normal, axis=2, keepdims=True) * 0.5 + 0.5)


def materials(size=256):
    """Generated, tileable surface detail: brushed steel and grained vinyl pads."""
    rng = np.random.default_rng(0)
    brush = ndimage.gaussian_filter(rng.standard_normal((size, size)), [0.6, 24], mode="wrap")
    brush /= np.abs(brush).max()
    grain = ndimage.gaussian_filter(rng.standard_normal((size, size)), 1.2, mode="wrap")
    grain /= np.abs(grain).max()
    # glTF packs roughness in green and metalness in blue.
    steel_rough = np.dstack([np.zeros((size, size)), 0.35 + 0.12 * brush, np.ones((size, size))])
    pad_rough = np.dstack([np.zeros((size, size)), 0.75 + 0.1 * grain, np.zeros((size, size))])
    steel = PBRMaterial(name="steel", baseColorFactor=[0.72, 0.74, 0.76, 1.0], metallicFactor=1.0, roughnessFactor=1.0,
                        metallicRoughnessTexture=as_image(steel_rough), normalTexture=normal_map(brush, 0.6))
    pad = PBRMaterial(name="pad", baseColorFactor=[0.06, 0.06, 0.07, 1.0], metallicFactor=1.0, roughnessFactor=1.0,
                      metallicRoughnessTexture=as_image(pad_rough), normalTexture=normal_map(grain, 0.7))
    return steel, pad


def box_mapped(mesh):
    """Give every triangle texture coordinates from its two flattest axes, keeping the smooth normals."""
    faces = mesh.faces
    vertices = mesh.vertices[faces].reshape(-1, 3)
    normals = np.array(mesh.vertex_normals)[faces].reshape(-1, 3)
    axis = np.repeat(np.abs(mesh.face_normals).argmax(axis=1), 3)
    keep = np.array([[1, 2], [0, 2], [0, 1]])[axis]
    uv = np.take_along_axis(vertices, keep, axis=1) / TILE_M
    mapped = trimesh.Trimesh(vertices, np.arange(len(vertices)).reshape(-1, 3), vertex_normals=normals, process=False)
    return mapped, uv


WIDTH = 0.52  # table top without rails
FRAME, MATTRESS, GAP = 0.05, 0.07, 0.012
# Sections from foot to head: name, length
SECTIONS = (("leg", 0.68), ("seat", 0.52), ("back", 0.50), ("head", 0.26))


def rounded_box(size, centre, radius):
    """Convex hull of a sphere at each corner: a box with rounded edges."""
    half = np.asarray(size) / 2 - radius
    ball = trimesh.creation.icosphere(subdivisions=0, radius=radius).vertices
    corners = np.array([[x, y, z] for x in (-1, 1) for y in (-1, 1) for z in (-1, 1)]) * half
    hull = trimesh.convex.convex_hull((corners[:, None] + ball[None]).reshape(-1, 3))
    hull.apply_translation(centre)
    return hull


def build_table(out_dir, column_top):
    frame, pads = [], []
    length = sum(n for _, n in SECTIONS)
    z = -length / 2
    for _, n in SECTIONS:
        centre_z = z + n / 2
        frame.append(rounded_box([WIDTH, FRAME, n - GAP], [0, column_top + FRAME / 2, centre_z], 0.008))
        pads.append(rounded_box([WIDTH - 0.03, MATTRESS, n - GAP - 0.02],
                                [0, column_top + FRAME + MATTRESS / 2, centre_z], 0.02))
        z += n
    for side in (-1, 1):  # accessory rails along both sides
        frame.append(rounded_box([0.008, 0.025, length - 0.3],
                                 [side * (WIDTH / 2 + 0.02), column_top + FRAME / 2, 0], 0.003))
        for at in (-0.6, 0.0, 0.6):
            frame.append(rounded_box([0.024, 0.012, 0.03], [side * (WIDTH / 2 + 0.008), column_top + FRAME / 2, at], 0.003))
        # Arm board at shoulder height, angled away from the table.
        arm_z = length / 2 - 0.42
        turn = trimesh.transformations.rotation_matrix(side * np.radians(70), [0, 1, 0],
                                                       [side * (WIDTH / 2 + 0.03), 0, arm_z])
        for group, size, y, radius in ((frame, [0.14, 0.02, 0.60], column_top + FRAME - 0.01, 0.006),
                                       (pads, [0.13, 0.04, 0.58], column_top + FRAME + 0.02, 0.012)):
            board = rounded_box(size, [side * (WIDTH / 2 + 0.03), y, arm_z + 0.30], radius)
            board.apply_transform(turn)
            group.append(board)

    scene = trimesh.Scene()
    steel, pad = materials()
    for name, parts, material in (("table_frame", frame, steel), ("table_pads", pads, pad)):
        mesh, uv = box_mapped(trimesh.util.concatenate(parts))
        mesh.visual = trimesh.visual.TextureVisuals(uv=uv, material=material)
        scene.add_geometry(mesh, node_name=name, geom_name=name)
    out_dir.mkdir(parents=True, exist_ok=True)
    scene.export(out_dir / "operating_table.glb", include_normals=True)
    triangles = sum(len(g.faces) for g in scene.geometry.values())
    manifest = {
        "schema_version": 1, "prop_id": "operating_table", "mesh": "operating_table.glb",
        "source": "Modeled by pipeline/build_table.py from typical operating-table dimensions",
        "license": "CC0-1.0", "kind": "modeled",
        "column_top_y_m": column_top,
        "patient_surface_y_m": round(column_top + FRAME + MATTRESS, 3),
        "head_direction": "+Z",
        "size_m": [round(float(v), 3) for v in scene.extents], "triangles": int(triangles),
    }
    (out_dir / "manifest.json").write_text(json.dumps(manifest, indent=2) + "\n", encoding="utf-8")
    print(json.dumps(manifest, indent=2))


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("out_dir", type=Path, help="e.g. assets/props/operating_table")
    parser.add_argument("--column-top", type=float, default=0.68,
                        help="Height of the room's table column in meters (Charité room: 0.673)")
    args = parser.parse_args()
    build_table(args.out_dir, args.column_top)
