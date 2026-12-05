"""Turn a phone video of an empty room into a coloured room mesh (.ply) that build_site.py accepts.

    python pipeline/video_to_scan.py ROOM.mov room_scan.ply --ceiling 2.7
    python pipeline/build_site.py room_scan.ply sites/site_office --source "who filmed which room"

Frames are taken evenly from the video, VGGT (Wang et al., CVPR 2025) estimates a camera and a depth
map for each, and the depth maps are fused into one mesh. A video carries no scale and no gravity:
up is taken from the floor (the phone is assumed to be held roughly upright in the first frame) and the
size is set so the floor-to-ceiling height equals --ceiling (meters; measure it, or the room is a guess).

Runs on CPU in about 5 minutes for 14 frames; a GPU allows more frames. Needs ffmpeg and
`pip install torch torchvision open3d git+https://github.com/facebookresearch/vggt.git`.
The default VGGT-1B weights are for non-commercial use: fine for a demo, not for a paid product
(--weights facebook/VGGT-1B-Commercial is the commercially licensed checkpoint, access on request).

Film an empty room only: no people, no patient information on screens or boards.
A LiDAR scan from a phone scanning app is more accurate; use this when only a video exists.
"""
import argparse
import subprocess
import tempfile
from pathlib import Path

import numpy as np


def frames_from_video(video, folder, count):
    seconds = float(subprocess.run(
        ["ffprobe", "-v", "error", "-show_entries", "format=duration", "-of", "csv=p=0", str(video)],
        check=True, capture_output=True, text=True).stdout.strip())
    # evenly spaced, starting with the very first frame: up is taken from that one
    frames = []
    for i in range(count):
        frame = folder / f"f_{i:04d}.jpg"
        subprocess.run(["ffmpeg", "-v", "error", "-ss", f"{i * seconds / count:.3f}", "-i", str(video), "-map", "0:v:0",
                        "-frames:v", "1", "-q:v", "2", str(frame)], check=True)
        if frame.is_file():
            frames.append(frame)
    return frames


def estimate(frames, weights):
    """Per frame: colour image (H, W, 3), depth (H, W), confidence (H, W), world-to-camera 4x4, intrinsics 3x3."""
    import torch
    from vggt.models.vggt import VGGT
    from vggt.utils.load_fn import load_and_preprocess_images
    from vggt.utils.pose_enc import pose_encoding_to_extri_intri

    device = "cuda" if torch.cuda.is_available() else "cpu"
    model = VGGT.from_pretrained(weights).to(device).eval()
    images = load_and_preprocess_images([str(f) for f in frames]).to(device)
    with torch.no_grad():
        out = model(images)
    extrinsic, intrinsic = pose_encoding_to_extri_intri(out["pose_enc"], images.shape[-2:])
    pose = np.tile(np.eye(4), (len(frames), 1, 1))
    pose[:, :3] = extrinsic[0].cpu().numpy()
    return (images.permute(0, 2, 3, 1).cpu().numpy(), out["depth"][0, ..., 0].cpu().numpy(),
            out["depth_conf"][0].cpu().numpy(), pose, intrinsic[0].cpu().numpy())


def fuse(colour, depth, confidence, pose, intrinsic, detail=9):
    """One triangle mesh from all depth maps: a point cloud with normals facing the cameras, then Poisson
    surface reconstruction. Low-confidence depth is left out, and so is surface far from any point."""
    import open3d as o3d

    height, width = depth.shape[1:]
    u, v = np.meshgrid(np.arange(width), np.arange(height))
    keep = confidence > np.percentile(confidence, 25)
    cloud = o3d.geometry.PointCloud()
    for image, d, ok, p, k in zip(colour, depth, keep, pose, intrinsic):
        if ok.sum() < 100:
            continue
        in_camera = np.stack([(u - k[0, 2]) / k[0, 0] * d, (v - k[1, 2]) / k[1, 1] * d, d], axis=-1)[ok]
        to_world = np.linalg.inv(p)
        part = o3d.geometry.PointCloud(o3d.utility.Vector3dVector(in_camera @ to_world[:3, :3].T + to_world[:3, 3]))
        part.colors = o3d.utility.Vector3dVector(image[ok].astype(np.float64))
        size = float(np.percentile(d[ok], 50)) / 150
        part = part.voxel_down_sample(size)
        part.estimate_normals(o3d.geometry.KDTreeSearchParamHybrid(radius=4 * size, max_nn=30))
        part.orient_normals_towards_camera_location(to_world[:3, 3])
        cloud += part
    cloud = cloud.voxel_down_sample(float(np.percentile(depth[keep], 50)) / 150)
    mesh, density = o3d.geometry.TriangleMesh.create_from_point_cloud_poisson(cloud, depth=detail)
    mesh.remove_vertices_by_mask(np.asarray(density) < np.percentile(density, 12))
    # drop small floating pieces
    cluster, sizes, _ = mesh.cluster_connected_triangles()
    mesh.remove_triangles_by_mask(np.asarray(sizes)[np.asarray(cluster)] < 0.02 * max(sizes))
    mesh.remove_unreferenced_vertices()
    return mesh


def upright(mesh, ceiling):
    """Rotate so the floor's normal is +Y and scale so the floor-to-ceiling height is `ceiling` meters."""
    mesh.compute_triangle_normals()
    points, faces = np.asarray(mesh.vertices), np.asarray(mesh.triangles)
    normals = np.asarray(mesh.triangle_normals)
    a, b, c = (points[faces[:, i]] for i in range(3))
    area = np.linalg.norm(np.cross(b - a, c - a), axis=1) / 2
    # the first camera looks along +Z with +Y down, so its "up" is -Y; refine it from surfaces facing that way
    up = np.array([0.0, -1.0, 0.0])
    for limit in (0.7, 0.9, 0.97):
        along = normals @ up
        level = np.abs(along) > limit
        up = (normals[level] * (np.sign(along[level]) * area[level])[:, None]).sum(axis=0)
        up /= np.linalg.norm(up)
    axis = np.cross(up, [0, 1, 0])
    turn = np.eye(4)
    if np.linalg.norm(axis) > 1e-9:
        import trimesh
        turn = trimesh.transformations.rotation_matrix(np.arccos(np.clip(up[1], -1, 1)), axis)
    mesh.transform(turn)
    heights = (np.asarray(mesh.vertices)[faces].mean(axis=1))[:, 1]
    level = np.abs(np.asarray(mesh.triangle_normals)[:, 1]) > 0.9  # the normals turned with the mesh
    # floor and ceiling: the lowest and the highest large level surface, so a big table top is not the floor
    low, high = np.percentile(heights[level], [1, 99])
    share, edges = np.histogram(heights[level], bins=60, range=(low, high), weights=area[level])
    big = np.flatnonzero(share > 0.3 * share.max())
    if big[0] >= 30 or big[-1] < 30:
        raise ValueError("Could not find both floor and ceiling in the video; film them too")
    span = edges[big[-1]] - edges[big[0]]
    mesh.scale(ceiling / span, center=(0, 0, 0))
    return mesh


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("video", type=Path)
    parser.add_argument("out", type=Path, help="Room mesh to write, .ply")
    parser.add_argument("--frames", type=int, default=14, help="Frames to use (default 14; more needs a GPU)")
    parser.add_argument("--ceiling", type=float, default=2.7, help="Floor-to-ceiling height in meters (default 2.7)")
    parser.add_argument("--weights", default="facebook/VGGT-1B")
    args = parser.parse_args()
    import open3d as o3d

    with tempfile.TemporaryDirectory() as tmp:
        result = estimate(frames_from_video(args.video, Path(tmp), args.frames), args.weights)
    mesh = upright(fuse(*result), args.ceiling)
    o3d.io.write_triangle_mesh(str(args.out), mesh)
    size = mesh.get_max_bound() - mesh.get_min_bound()
    print(f"{len(mesh.triangles)} triangles, {np.round(size, 2).tolist()} m, +Y up; next: pipeline/build_site.py")
