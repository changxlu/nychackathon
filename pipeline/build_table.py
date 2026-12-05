"""Model an operating-table top to stand on a room's table column.

Writes OUT_DIR/operating_table.glb and OUT_DIR/manifest.json. Room space (contracts/environment.md):
meters, +Y up, origin on the floor under the table centre. The patient's head is toward +Z.
Modeled from typical table dimensions, not copied from any product and not from a scan.
"""
import argparse
import json
from pathlib import Path

import numpy as np
import trimesh
from trimesh.visual.material import PBRMaterial

STEEL = PBRMaterial(name="steel", baseColorFactor=[0.72, 0.74, 0.76, 1.0], metallicFactor=1.0, roughnessFactor=0.35)
PAD = PBRMaterial(name="pad", baseColorFactor=[0.06, 0.06, 0.07, 1.0], metallicFactor=0.0, roughnessFactor=0.8)

WIDTH = 0.52  # table top without rails
FRAME, MATTRESS, GAP = 0.05, 0.07, 0.012
# Sections from foot to head: name, length
SECTIONS = (("leg", 0.68), ("seat", 0.52), ("back", 0.50), ("head", 0.26))


def rounded_box(size, centre, radius):
    """Convex hull of a sphere at each corner: a box with rounded edges."""
    half = np.asarray(size) / 2 - radius
    ball = trimesh.creation.icosphere(subdivisions=1, radius=radius).vertices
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
    for name, parts, material in (("table_frame", frame, STEEL), ("table_pads", pads, PAD)):
        mesh = trimesh.util.concatenate(parts)
        mesh = trimesh.Trimesh(mesh.vertices, mesh.faces, vertex_normals=mesh.vertex_normals, process=False)
        mesh.visual = trimesh.visual.TextureVisuals(material=material)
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
