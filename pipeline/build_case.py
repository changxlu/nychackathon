"""Turn one public, de-identified CT segmentation into browser-ready organ meshes.

Source: TotalSegmentator CT dataset (CC BY 4.0, University Hospital Basel) via the
Hugging Face mirror YongchengYAO/TotalSegmentator-CT-Lite. Only the single requested
mask is fetched from the remote zip; nothing is stored in the repo except the meshes.

Usage: python build_case.py s0306 ../web/public/cases
"""
import csv, io, json, os, sys, urllib.request
import numpy as np, nibabel as nib, trimesh
from remotezip import RemoteZip
from scipy import ndimage
from skimage import measure

BASE = "https://huggingface.co/datasets/YongchengYAO/TotalSegmentator-CT-Lite/resolve/main/"
ORGANS = {  # name -> (labels, target faces)
    "liver": ([5], 30000),
    "gallbladder": ([4], 6000),
    "stomach": ([6], 10000),
    "duodenum": ([19], 5000),
    "pancreas": ([7], 5000),
    "colon": ([20], 12000),
    "small_bowel": ([18], 12000),
    "portal_vein": ([64], 4000),
    "ivc": ([63], 3000),
    "aorta": ([52], 3000),
    "kidney_right": ([2], 4000),
}


def to_scene(p_ras_mm, origin):
    """RAS millimetres -> three.js metres (x = patient right, y = superior, z = posterior; right-handed, y-up)."""
    p = (np.asarray(p_ras_mm) - origin) / 1000.0
    return np.stack([p[..., 0], p[..., 2], -p[..., 1]], axis=-1)


def main(case_id, out_root):
    out = os.path.join(out_root, case_id)
    os.makedirs(out, exist_ok=True)
    cache = os.environ.get("MASK_CACHE", "")
    path = os.path.join(cache, f"Masks/{case_id}.nii.gz")
    if not (cache and os.path.exists(path)):
        with RemoteZip(BASE + "Masks.zip") as z:
            z.extract(f"Masks/{case_id}.nii.gz", out)
        path = os.path.join(out, f"Masks/{case_id}.nii.gz")
    img = nib.as_closest_canonical(nib.load(path))
    data = np.asanyarray(img.dataobj)
    aff = img.affine

    gb_idx = np.argwhere(data == 4)
    if len(gb_idx) == 0:
        sys.exit("case has no gallbladder label")
    gb_mm = nib.affines.apply_affine(aff, gb_idx)
    origin = gb_mm.mean(0)

    meshes = {}
    for name, (labels, faces) in ORGANS.items():
        mask = np.isin(data, labels)
        if mask.sum() < 50:
            continue
        lab, n = ndimage.label(mask)  # keep largest component
        if n > 1:
            mask = lab == (np.argmax(ndimage.sum(mask, lab, range(1, n + 1))) + 1)
        vol = ndimage.gaussian_filter(np.pad(mask, 2).astype(np.float32), 1.0)
        v, f, _, _ = measure.marching_cubes(vol, 0.5)
        v = nib.affines.apply_affine(aff, v - 2)
        m = trimesh.Trimesh(to_scene(v, origin), f[:, ::-1], process=True)
        if len(m.faces) > faces:
            m = m.simplify_quadric_decimation(face_count=faces)
        trimesh.smoothing.filter_taubin(m, iterations=10)
        m.fix_normals()
        m.export(os.path.join(out, f"{name}.glb"))
        meshes[name] = {"file": f"{name}.glb", "faces": int(len(m.faces)),
                        "centroid": [round(float(x), 4) for x in m.centroid]}
        print(name, len(m.faces))

    # Gallbladder long axis: neck is the end nearer the portal vein (hepatic hilum).
    gb = to_scene(gb_mm, origin)
    _, _, vt = np.linalg.svd(gb - gb.mean(0), full_matrices=False)
    axis = vt[0]
    t = (gb - gb.mean(0)) @ axis
    ends = [gb[t < np.percentile(t, 3)].mean(0), gb[t > np.percentile(t, 97)].mean(0)]
    hilum = np.array(meshes.get("portal_vein", meshes["liver"])["centroid"])
    ends.sort(key=lambda e: np.linalg.norm(e - hilum))
    neck, fundus = ends
    vox_ml = float(np.prod(img.header.get_zooms()[:3])) / 1000

    meta = {}
    with urllib.request.urlopen(BASE + "meta.csv") as r:
        for row in csv.DictReader(io.StringIO(r.read().decode("utf-8-sig")), delimiter=";"):
            if row["image_id"] == case_id:
                meta = row
    case = {
        "id": case_id,
        "source": {"dataset": "TotalSegmentator CT (University Hospital Basel)", "license": "CC BY 4.0",
                   "mirror": "huggingface.co/datasets/YongchengYAO/TotalSegmentator-CT-Lite",
                   "deidentified": True},
        "imaging": {"age": float(meta.get("age") or 0), "sex": meta.get("gender", ""),
                    "study": meta.get("study_type", ""), "scanner": meta.get("scanner_model", "")},
        "units": "metres; origin = gallbladder centroid; +x patient right, +y superior, +z posterior (right-handed, three.js/glTF compatible)",
        "gallbladder": {"neck": neck.round(4).tolist(), "fundus": fundus.round(4).tolist(),
                        "volume_ml": round(len(gb_idx) * vox_ml, 1)},
        "hilum": hilum.round(4).tolist(),
        "meshes": meshes,
    }
    json.dump(case, open(os.path.join(out, "case.json"), "w"), indent=1)
    if "Masks" in os.listdir(out):
        import shutil; shutil.rmtree(os.path.join(out, "Masks"))


if __name__ == "__main__":
    main(sys.argv[1], sys.argv[2])
