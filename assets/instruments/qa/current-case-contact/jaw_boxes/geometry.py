"""Pinned input resolution and jaw-local distance primitives. No writes to source assets."""

from pathlib import Path
import io, json, hashlib, subprocess, tempfile, zipfile, sys, os
import numpy as np, trimesh
from vtkmodules.vtkCommonCore import vtkPoints, vtkDoubleArray
from vtkmodules.vtkCommonDataModel import vtkPolyData, vtkCellArray
from vtkmodules.vtkFiltersCore import vtkImplicitPolyDataDistance
from vtkmodules.util.numpy_support import numpy_to_vtk, vtk_to_numpy
from scipy.spatial.transform import Rotation
from itertools import product

if not __debug__:
    raise RuntimeError("Do not disable verification with python -O")

A = "assets/instruments/"
MAIN = "30998c5f49e178a15769e6450f820dfae67d45d1"
PR = "759708f4aec2a2b7e97b97acbeb28f33fddf5df2"
IDS = {"G": "grasper", "C": "clip_applier", "S": "scissors"}
HASH = {
    "G": "742323c70b0350ac61045e561854599f7ca0724a432688e70e6b00025bbc195e",
    "C": "6ed9b86e047492de38d3901625a9043c4a4ba42d2048b1a3837dc920f155acfa",
    "S": "cb07db253de5092560ab8da08990a166f0a64d0ca382c1f09224e939a725f6c1",
}
CLIP_ARCH = "ff952e654ee1b347a74820fa38a3ea013ee167baa0bd6dd3dd79673137a14996"
FINISH_ARCH = "63baf56ec3fa0006cc2aeda3c01debf844698830dd73d28e3f08801ee4c17fc2"
CORN = np.array(list(product([-1.0, 1.0], repeat=3)))


def sha(b):
    return hashlib.sha256(b).hexdigest()


def inputs(root, key):
    root = Path(root)
    git = lambda *args: subprocess.check_output(["git", "-C", str(root), *args])
    ref = PR if key == "S" else MAIN
    blobs = {}

    def obj(rev, path):
        b = git("show", rev + ":" + path)
        blobs[path] = {
            "commit": rev,
            "git_blob": git("rev-parse", rev + ":" + path).decode().strip(),
            "sha256": sha(b),
        }
        return b

    if key == "G":
        p = A + "grasper/grasper_closed.glb"
        ptr = obj(ref, p)
        field = dict(line.split(" ", 1) for line in ptr.decode().splitlines())
        assert field["oid"] == "sha256:" + HASH[key]
        hh = HASH[key]
        gd = Path(
            git("rev-parse", "--path-format=absolute", "--git-common-dir")
            .decode()
            .strip()
        )
        paths = [root / p, gd / "lfs" / "objects" / hh[:2] / hh[2:4] / hh]
        if os.environ.get("GRASPER_GLB"):
            paths.insert(0, Path(os.environ["GRASPER_GLB"]))
        actual = next(
            (
                f.read_bytes()
                for f in paths
                if f.is_file()
                and f.stat().st_size == int(field["size"])
                and sha(f.read_bytes()) == hh
            ),
            None,
        )
        if actual is None:
            raise ValueError(
                "Materialize the frozen LFS payload or set GRASPER_GLB to its verified file"
            )
        seeds = A + "grasper/companion-v2/proxy_spec.json"
    elif key == "C":
        p = A + "clip_applier/clip_applier.glb.zip"
        b = obj(MAIN, p)
        assert sha(b) == CLIP_ARCH
        base = zipfile.ZipFile(io.BytesIO(b)).read("clip_applier.glb")
        assert (
            sha(base)
            == "7fa6c49bf0c430ec24d50fabdc72cac9dbc2a776a47b82979679977ad011b9b5"
        )
        seeds = A + "clip_applier/companion/proxy_spec.json"
        adapter = obj(PR, A + "clip_applier/loader-v2/add_clip_marker.py")
        detail = obj(PR, A + "clip_applier/companion/clip_applier_frames.json")
        with tempfile.TemporaryDirectory() as tmp:
            tmp = Path(tmp)
            (tmp / "adapter.py").write_bytes(adapter)
            (tmp / "original.glb").write_bytes(base)
            (tmp / "detail.json").write_bytes(detail)
            receipt = json.loads(
                subprocess.check_output(
                    [
                        sys.executable,
                        "-B",
                        str(tmp / "adapter.py"),
                        str(tmp / "original.glb"),
                        str(tmp / "detail.json"),
                        str(tmp / "loader.glb"),
                    ]
                )
            )
            actual = (tmp / "loader.glb").read_bytes()
            assert (
                receipt["unchanged_after_removing_single_node_and_child_index"]
                and receipt["unchanged_bin_chunk_sha256"]
                == "8d3d976dfe0e1c6c41a835be15f5a85b99525753ac9c9d0df0921915e831d453"
            )

    else:
        p = A + "scissors/source/build.py"
        build = obj(ref, p)
        helper = obj(ref, A + "scissors/source/meshlib.py")
        seeds = A + "scissors/companion/proxy_spec.json"
        a = obj(MAIN, A + "optional-visuals/laparoscopic-instrument-finishes-v1.zip")
        assert sha(a) == FINISH_ARCH
        with tempfile.TemporaryDirectory() as tmp:
            tmp = Path(tmp) / "frozen" / "scissors" / "source"
            tmp.mkdir(parents=True)
            (tmp / "build.py").write_bytes(build)
            (tmp / "meshlib.py").write_bytes(helper)
            (tmp / "base.zip").write_bytes(a)
            subprocess.run(
                [
                    sys.executable,
                    "-B",
                    str(tmp / "build.py"),
                    "--archive",
                    str(tmp / "base.zip"),
                    "--out",
                    str(tmp / "out"),
                ],
                check=True,
                stdout=subprocess.DEVNULL,
            )
            actual = (tmp / "out/scissors.glb").read_bytes()
            assert (
                sha((tmp / "out/companion/proxy_reference.glb").read_bytes())
                == "174b9f325c1e050aef0eed17f6b6153fd1c7cf5d9f429cdeec8ffefbee60dec7"
            )
    seed = json.loads(obj(PR, seeds))
    frames = json.loads(obj(PR, A + IDS[key] + "/frames.json"))
    selector = json.loads(obj(PR, A + IDS[key] + "/tool.json"))
    assert sha(actual) == HASH[key]
    for spec in selector["jaws"]:
        side = spec["node"].split("_")[-1]
        assert spec["axis"] == [1, 0, 0] and sorted(
            [spec["open_deg"], spec["closed_deg"]]
        ) == sorted(frames[side + "_range_x_deg"])

    source = {
        "full_visual_sha256": HASH[key],
        "full_visual_size_bytes": len(actual),
        "selected_visual": A + IDS[key] + "/" + selector["visual"],
        "canonical_selector_commit": PR,
        "pinned_main_commit": MAIN,
        "input_blobs": blobs,
    }
    if key == "G":
        source["lfs_pointer_checked_against_actual_payload"] = True
    if key == "C":
        source.update(
            reference_archive_member="clip_applier.glb",
            reference_archive_member_sha256=sha(base),
            loader_rebuild_receipt=receipt,
        )
    if key == "S":
        source["resolution"] = (
            "Rebuilt pinned full visual, not original #139, not LOD. Visual and prior convex GLB digests verified."
        )
    return actual, source, seed, frames


def jaw(actual, k, side):
    scene = trimesh.load(
        io.BytesIO(actual), file_type="glb", force="scene", process=False
    )
    node = IDS[k] + "_jaw_" + side
    xf, name = scene.graph[node]
    assert np.allclose(xf[:3, :3], np.eye(3), atol=1e-10) and np.allclose(
        xf[:3, 3], [0, 0, 0.33], atol=1e-8
    )
    m = scene.geometry[name].copy()
    m.apply_scale(1000)
    m.merge_vertices(merge_tex=True, merge_norm=True, digits_vertex=9)
    assert (
        m.is_volume
        and m.is_winding_consistent
        and m.is_watertight
        and m.body_count == 1
        and m.area_faces.min() > 1e-14
    )
    return m


class Dist:
    """Negative inside; lengths in mm. Double welded oriented closed triangles."""

    def __init__(self, m):
        po = vtkPoints()
        po.SetData(numpy_to_vtk(np.array(m.vertices), deep=True))
        cs = vtkCellArray()
        cs.SetData(
            3,
            numpy_to_vtk(
                np.ascontiguousarray(m.faces.ravel(), dtype=np.int64), deep=True
            ),
        )
        pd = vtkPolyData()
        pd.SetPoints(po)
        pd.SetPolys(cs)
        self.d = vtkImplicitPolyDataDistance()
        self.d.SetTolerance(1e-11)
        self.d.SetInput(pd)

    def __call__(self, p):
        p = np.ascontiguousarray(p, dtype=float).reshape(-1, 3)
        o = vtkDoubleArray()
        self.d.EvaluateFunction(numpy_to_vtk(p), o)
        return vtk_to_numpy(o).copy()


def unpack(B):
    return (
        np.array([v["center_m"] for v in B]) * 1000,
        np.array([v["size_m"] for v in B]) * 500,
        Rotation.from_quat([v["rotation_xyzw"] for v in B]).as_matrix(),
    )


def pack(params, names, transform=None):
    # alpha: positive tilt of +Z toward +Y, in radians.
    c = params[:, :3]
    h = params[:, 3:6]
    R = Rotation.from_rotvec(
        np.c_[-params[:, 6], np.zeros((len(params), 2))]
    ).as_matrix()
    if transform is not None:
        c = c @ transform.T
        R = transform @ R
    return [
        dict(
            id=name,
            type="oriented_box",
            center_m=(u / 1000).tolist(),
            size_m=(v / 500).tolist(),
            rotation_xyzw=Rotation.from_matrix(w).as_quat(canonical=True).tolist(),
        )
        for name, u, v, w in zip(names, c, h, R)
    ]


def dbox(p, c, h, r):
    return np.sqrt(np.sum(np.maximum(np.abs((p - c) @ r) - h, 0) ** 2, axis=-1))


def dboxes(p, b):
    return np.min([dbox(p, c, h, r) for c, h, r in zip(*b)], axis=0)
