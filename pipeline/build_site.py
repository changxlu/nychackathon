"""Turn a room scan (phone LiDAR or photogrammetry export) into a site environment bundle.

Writes SITE_DIR/environment.glb and SITE_DIR/manifest.json: meters, right-handed, +Y up,
floor at y = 0, origin on the floor where the operating table stands (room centre unless
--table is given). Accepts .glb, .gltf, .obj, .ply, .usdz (needs `pip install usd-core`) and a
.zip holding one of those with its textures, as iPhone scanning apps share them.
Needs Node (npx) for glTF-Transform.

Scan an empty room only: no people, no patient information on screens or boards.
"""
import argparse
import json
import re
import shutil
import subprocess
import tempfile
import zipfile
from pathlib import Path

import numpy as np
import trimesh

GT = ["npx", "--yes", "@gltf-transform/cli@4.5.1"]
UP = {  # rotation that takes the scan's up axis to +Y, keeping right-handedness
    "y": np.eye(4),
    "z": trimesh.transformations.rotation_matrix(-np.pi / 2, [1, 0, 0]),
}


def gt(*args):
    subprocess.run([*GT, *map(str, args)], check=True, capture_output=True)


def world_mesh(path):
    return trimesh.load(path, force="mesh", process=False)


MESH_KINDS = (".glb", ".gltf", ".obj", ".ply", ".usdz")


def unzip_scan(archive, folder):
    """Extract a shared scan (.zip) and return the mesh file inside it: the largest one of a known kind."""
    with zipfile.ZipFile(archive) as z:
        total = 0
        for info in z.infolist():
            target = (folder / info.filename).resolve()
            if not target.is_relative_to(folder.resolve()):
                raise ValueError(f"Zip entry {info.filename!r} points outside the archive")
            total += info.file_size
            if total > 2 * 1024 ** 3:
                raise ValueError("Zip unpacks to more than 2 GB")
        z.extractall(folder)
    found = [f for f in folder.rglob("*") if f.is_file() and f.suffix.lower() in MESH_KINDS
             and "__MACOSX" not in f.parts]
    if not found:
        raise ValueError(f"No {', '.join(MESH_KINDS)} file inside {archive.name}")
    return max(found, key=lambda f: f.stat().st_size)


def usd_base_colour(material, scan, archive):
    """The image wired to a USD material's diffuseColor, read from inside the .usdz, or None."""
    from PIL import Image
    from pxr import UsdShade

    surface = material.ComputeSurfaceSource()[0] if material else None
    colour = surface.GetInput("diffuseColor") if surface else None
    # the attribute that really produces the colour, looking through any node graph in between
    sources = [a for a in colour.GetValueProducingAttributes() if a.GetPrim() != surface.GetPrim()] if colour else []
    if not sources:
        return None
    file = UsdShade.Shader(sources[0].GetPrim()).GetInput("file")
    resolved = file.Get().resolvedPath if file and file.Get() is not None else ""
    # USD resolves the path against the layer that names it; only images inside this archive are read
    # resolved is "<archive>[<member>]"; the archive's own path may hold a "[" too
    cuts = [i for i, c in enumerate(resolved) if c == "[" and Path(resolved[:i]).is_file()
            and Path(resolved[:i]).samefile(scan)]
    if not cuts or not resolved.endswith("]"):
        return None
    inner = resolved[cuts[0] + 1:]
    member = inner[:-1].split("[")[-1].rstrip("]")
    if member not in archive.namelist() or archive.getinfo(member).file_size > 256 * 1024 ** 2:
        return None
    with archive.open(member) as data:
        return Image.open(data).convert("RGB")


def usdz_to_glb(scan, out):
    """Convert a .usdz scan to GLB: triangles, texture coordinates and the base colour texture of each material.

    Returns (up, scale) read from the file, so --up and --scale are not needed for USD.
    """
    try:
        from pxr import Usd, UsdGeom, UsdShade
    except ImportError as err:
        raise ValueError("Reading .usdz needs the usd-core package: pip install usd-core") from err

    stage = Usd.Stage.Open(str(scan))
    scene = trimesh.Scene()
    cache = UsdGeom.XformCache()
    with zipfile.ZipFile(scan) as archive:
        for prim in stage.Traverse():
            if not prim.IsA(UsdGeom.Mesh):
                continue
            geom = UsdGeom.Mesh(prim)
            points = np.array(geom.GetPointsAttr().Get() or [], dtype=float).reshape(-1, 3)
            counts = np.array(geom.GetFaceVertexCountsAttr().Get() or [], dtype=int)
            index = np.array(geom.GetFaceVertexIndicesAttr().Get() or [], dtype=int)
            if len(points) == 0 or counts.sum() == 0 or counts.sum() != len(index):
                continue
            # fan-triangulate, keeping for each corner its position in the face-vertex list and its face
            start = np.concatenate([[0], np.cumsum(counts)[:-1]])
            fans = [np.stack([np.full(n - 2, s), s + np.arange(1, n - 1), s + np.arange(2, n)], axis=1)
                    for s, n in zip(start, counts) if n >= 3]  # faces with fewer than 3 corners are skipped
            if not fans:
                continue
            corners = np.concatenate(fans)
            face_of = np.repeat(np.arange(len(counts)), np.maximum(counts - 2, 0))
            uv = None
            flat = [v for v in UsdGeom.PrimvarsAPI(prim).GetPrimvars()
                    if str(v.GetTypeName()) in ("texCoord2f[]", "float2[]") and v.Get() is not None]
            primvar = next((v for v in flat if v.GetPrimvarName() == "st"), flat[0] if flat else None)
            if primvar:
                st = np.array(primvar.Get(), dtype=float).reshape(-1, 2)
                lookup = primvar.GetIndices()
                pick = corners if primvar.GetInterpolation() == UsdGeom.Tokens.faceVarying else index[corners]
                if lookup:
                    pick = np.array(lookup)[pick]
                uv = st[pick]
            colours = geom.GetDisplayColorPrimvar()
            colours = np.array(colours.Get()) if colours and colours.Get() is not None else None

            # one part per material: face subsets first, then whatever faces are left with the mesh's own material
            binding = UsdShade.MaterialBindingAPI(prim)
            left = np.ones(len(counts), bool)
            parts = []
            for subset in binding.GetMaterialBindSubsets():
                faces = np.array(subset.GetIndicesAttr().Get() or [], dtype=int)
                faces = faces[(faces >= 0) & (faces < len(counts))]
                chosen = np.zeros(len(counts), bool)
                chosen[faces] = True
                parts.append((chosen & left, UsdShade.MaterialBindingAPI(subset.GetPrim()).ComputeBoundMaterial()[0]))
                left &= ~chosen
            parts.append((left, binding.ComputeBoundMaterial()[0]))
            matrix = np.array(cache.GetLocalToWorldTransform(prim)).T
            for chosen, material in parts:
                rows = chosen[face_of]
                if not rows.any():
                    continue
                vertices = points[index[corners[rows]]].reshape(-1, 3)
                mesh = trimesh.Trimesh(vertices, np.arange(len(vertices)).reshape(-1, 3), process=False)
                image = usd_base_colour(material, scan, archive) if uv is not None else None
                if image is not None:
                    mesh.visual = trimesh.visual.TextureVisuals(uv=uv[rows].reshape(-1, 2), image=image)
                elif colours is not None and len(colours) == len(points):
                    mesh.visual.vertex_colors = (colours[index[corners[rows]]].reshape(-1, 3) * 255).astype(np.uint8)
                scene.add_geometry(mesh, transform=matrix)
    if not scene.geometry:
        raise ValueError("The .usdz holds no mesh; export a mesh, not a floor plan or point cloud")
    scene.export(out)
    return str(UsdGeom.GetStageUpAxis(stage)).lower(), float(UsdGeom.GetStageMetersPerUnit(stage))


def floor_height(mesh, points):
    """Height of the floor: the largest level surface near the bottom of the scan.

    Stray points below the floor do not move it, a countertop is too high to be picked, and the result
    does not depend on which way the triangles are wound.
    """
    bottom = float(np.percentile(points[:, 1], 1))
    centres = points[mesh.faces].mean(axis=1) if len(mesh.faces) else np.zeros((0, 3))
    level = (np.abs(mesh.face_normals[:, 1]) > 0.9) & (np.abs(centres[:, 1] - bottom) < 0.4) \
        if len(mesh.faces) else np.zeros(0, bool)
    if level.sum() < 10:
        return bottom
    edges = bottom + np.arange(-0.4, 0.4001, 0.05)  # fixed 16 bins, whatever the scan's extent
    area, edges = np.histogram(centres[level, 1], bins=edges, weights=mesh.area_faces[level])
    middle = edges[area.argmax()] + 0.025
    near = level & (np.abs(centres[:, 1] - middle) < 0.075)
    return float(np.average(centres[near, 1], weights=mesh.area_faces[near]))


def wall_turn(mesh):
    """Angle about +Y (radians) that squares the walls with the X and Z axes, or 0 if the room has no clear grid."""
    normals, area = mesh.face_normals, mesh.area_faces
    wall = np.abs(normals[:, 1]) < 0.2
    if area[wall].sum() == 0:
        return 0.0
    theta = np.arctan2(normals[wall, 2], normals[wall, 0])
    grid = np.sum(area[wall] * np.exp(4j * theta))  # walls 90 degrees apart add up
    if abs(grid) < 0.3 * area[wall].sum():
        return 0.0
    return float(np.angle(grid) / 4)  # rotating by +angle about Y takes normal angle theta to theta - angle


def copy_site(preset, site_dir, site_id):
    """Use an existing site bundle (e.g. assets/environments/charite_or) as this site: the fallback
    when a scan cannot be converted. Source, licence and credit stay those of the preset."""
    manifest = json.loads((preset / "manifest.json").read_text(encoding="utf-8"))
    mesh = preset / manifest["mesh"]
    if mesh.name != "environment.glb" or not mesh.is_file():
        raise ValueError(f"{preset} is not a site bundle (contracts/environment.md)")
    if mesh.read_bytes()[:4] != b"glTF":
        raise ValueError(f"{mesh} is not a GLB; run `git lfs pull` first")
    site_dir.mkdir(parents=True, exist_ok=True)
    if mesh.resolve() != (site_dir / "environment.glb").resolve():
        shutil.copyfile(mesh, site_dir / "environment.glb")
    manifest["site_id"] = site_id
    (site_dir / "manifest.json").write_text(json.dumps(manifest, indent=2) + "\n", encoding="utf-8")
    print(json.dumps(manifest, indent=2))


def build_site(scan, site_dir, site_id, source, license_name, credit, up, scale, table, max_triangles,
               square_walls=True, turn=0.0):
    if not re.fullmatch(r"[a-z0-9_]+", site_id):
        raise ValueError(f"site_id {site_id!r} must use only a-z, 0-9 and _ (contracts/environment.md)")
    if scan.is_dir():
        return copy_site(scan, site_dir, site_id)
    if scan.resolve() == (site_dir / "environment.glb").resolve():
        raise ValueError("The scan is this site's environment.glb; keep the original scan somewhere else")
    site_dir.mkdir(parents=True, exist_ok=True)
    with tempfile.TemporaryDirectory() as tmp:
        tmp = Path(tmp)
        if scan.suffix.lower() == ".zip":
            (tmp / "zip").mkdir()
            scan = unzip_scan(scan, tmp / "zip")
        if scan.suffix.lower() not in MESH_KINDS:
            raise ValueError(f"{scan.suffix} is not a mesh export; use one of {', '.join(MESH_KINDS)} or a .zip of one")
        if scan.suffix.lower() == ".usdz":
            up, unit = usdz_to_glb(scan, tmp / "in.glb")
            scale *= unit
            scan = tmp / "in.glb"
        elif scan.suffix.lower() in (".obj", ".ply"):
            trimesh.load(scan).export(tmp / "in.glb")
            scan = tmp / "in.glb"
        gt("dequantize", scan, tmp / "0.gltf")  # plain float positions, so the measurements below are in scan units

        mesh = world_mesh(tmp / "0.gltf")
        if len(mesh.faces) == 0:
            raise ValueError("Scan has no triangles; export a mesh, not a point cloud")
        fix = UP[up].copy()
        fix[:3, :3] *= scale
        mesh.apply_transform(fix)
        angle = (wall_turn(mesh) if square_walls else 0.0) + np.radians(turn)
        yaw = trimesh.transformations.rotation_matrix(angle, [0, 1, 0])
        mesh.apply_transform(yaw)
        fix = yaw @ fix
        points = mesh.vertices
        floor = floor_height(mesh, points)
        if table is None:
            low, high = np.percentile(points, [1, 99], axis=0)
            x, z = (low[[0, 2]] + high[[0, 2]]) / 2
        else:
            x, _, z = trimesh.transform_points([[table[0], 0, table[1]]], yaw)[0]
        fix[:3, 3] += [-x, -floor, -z]
        print(f"walls turned {np.degrees(angle):.1f} degrees about +Y; floor moved {-floor:+.3f} m")

        path = tmp / "0.gltf"
        doc = json.loads(path.read_text(encoding="utf-8"))
        scene = doc["scenes"][doc.get("scene", 0)]
        doc["nodes"].append({"name": "site", "children": scene["nodes"], "matrix": fix.T.flatten().tolist()})
        scene["nodes"] = [len(doc["nodes"]) - 1]
        # Scans coloured per vertex come with no material and would import plain white or grey.
        # Lighting is already in the captured colours, so show them unlit, as the Charité room does.
        bare = [p for m in doc.get("meshes", []) for p in m["primitives"]
                if "material" not in p and "COLOR_0" in p["attributes"]]
        if bare:
            doc.setdefault("materials", []).append({
                "name": "scan_vertex_colour", "doubleSided": True, "extensions": {"KHR_materials_unlit": {}},
                "pbrMetallicRoughness": {"baseColorFactor": [1, 1, 1, 1], "metallicFactor": 0, "roughnessFactor": 1}})
            doc["extensionsUsed"] = sorted(set(doc.get("extensionsUsed", [])) | {"KHR_materials_unlit"})
            for primitive in bare:
                primitive["material"] = len(doc["materials"]) - 1
        path.write_text(json.dumps(doc), encoding="utf-8")

        gt("flatten", path, tmp / "1.glb")
        gt("join", tmp / "1.glb", tmp / "2.glb")
        gt("weld", tmp / "2.glb", tmp / "3.glb")
        shutil.copy(tmp / "3.glb", tmp / "4.glb")
        for error in (0.01, 0.05, 0.2):  # the simplifier stops early when it hits its error limit
            count = len(world_mesh(tmp / "4.glb").faces)
            if count <= max_triangles:
                break
            gt("simplify", tmp / "4.glb", tmp / "4.glb", "--ratio", f"{0.97 * max_triangles / count:.4f}",
               "--error", error)
        else:
            count = len(world_mesh(tmp / "4.glb").faces)
            if count > max_triangles:
                raise ValueError(f"Could not reduce the scan below {max_triangles} triangles (got {count})")
        gt("resize", tmp / "4.glb", tmp / "5.glb", "--width", "2048", "--height", "2048")
        gt("prune", tmp / "5.glb", site_dir / "environment.glb", "--keep-attributes", "true")

    out = world_mesh(site_dir / "environment.glb")
    size = out.bounds[1] - out.bounds[0]
    if not (2 <= size[1] <= 6 and 2 <= max(size[0], size[2]) <= 30):
        print(f"WARNING: room measures {size.round(2).tolist()} m; check --scale and --up")
    manifest = {
        "schema_version": 1,
        "site_id": site_id,
        "mesh": "environment.glb",
        "source": source,
        "license": license_name,
        "credit": credit,
        "kind": "scan",
        "scale_verified": False,
        "size_m": [round(float(v), 3) for v in size],
        "triangles": int(len(out.faces)),
    }
    (site_dir / "manifest.json").write_text(json.dumps(manifest, indent=2) + "\n", encoding="utf-8")
    print(json.dumps(manifest, indent=2))


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("scan", type=Path, help="Room scan export: .glb, .gltf, .obj, .ply or .usdz mesh, or a .zip of one; "
                        "or an existing site folder to reuse as this site (fallback room)")
    parser.add_argument("site_dir", type=Path, help="Output folder, e.g. sites/site_brown_or3")
    parser.add_argument("--site-id", help="Defaults to the output folder name")
    parser.add_argument("--source", required=True, help="Who scanned which room, with what app")
    parser.add_argument("--license", default="private", help="Licence of the scan (default: private, do not commit)")
    parser.add_argument("--credit", default=None, help="Credit line to show with the room, if the licence needs one")
    parser.add_argument("--up", choices=UP, default="y", help="Up axis of the scan (default y)")
    parser.add_argument("--scale", type=float, default=1.0, help="Multiply to get meters (default 1; LiDAR scans are metric)")
    parser.add_argument("--table", type=float, nargs=2, metavar=("X", "Z"),
                        help="Floor position of the operating table in scaled, +Y-up scan coordinates")
    parser.add_argument("--keep-heading", action="store_true",
                        help="Do not turn the room so its walls run along X and Z")
    parser.add_argument("--turn", type=float, default=0.0, metavar="DEGREES",
                        help="Extra turn about +Y after squaring the walls, e.g. 90, so the table's head end faces +Z")
    parser.add_argument("--max-triangles", type=int, default=30000)
    args = parser.parse_args()
    build_site(args.scan, args.site_dir, args.site_id or args.site_dir.name, args.source, args.license,
               args.credit, args.up, args.scale, args.table, args.max_triangles,
               square_walls=not args.keep_heading, turn=args.turn)
