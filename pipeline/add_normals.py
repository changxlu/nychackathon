"""Add vertex normals to existing bundle GLBs without changing positions or indices."""

import argparse
from pathlib import Path

import numpy as np
import trimesh

from build_case import export_glb


def add_normals(path):
    mesh = trimesh.load(path, force="mesh", process=False)
    if mesh.volume <= 0:
        raise ValueError(f"Triangles in {path} do not wind outward")
    vertices, faces = mesh.vertices.copy(), mesh.faces.copy()
    export_glb(mesh, path)
    written = trimesh.load(path, force="mesh", process=False)
    if not (np.array_equal(written.vertices, vertices) and np.array_equal(written.faces, faces)):
        raise ValueError(f"Geometry changed while rewriting {path}")
    print(f"{path}: {len(faces)} triangles, {len(vertices)} normals")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("glb", type=Path, nargs="+")
    for glb in parser.parse_args().glb:
        add_normals(glb)
