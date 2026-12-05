#!/usr/bin/env python3
"""Verify the grasper companion without network, Unity, Blender or Git.
Required read-only inputs: accepted visual GLB and frozen v1 companion archive.
Default: recompute everything, compare to shipped data, write nothing. --write:
write derived artifacts only, to --out or the package this script lives in.
"""

import argparse, csv, io, json, re, sys, zipfile
from pathlib import Path

sys.dont_write_bytecode = True
import numpy as np
from mesh_io import Scene, digest, require, retessellate, VIS, SPEC, V1, V1_ZIP
from reference import glb_facts, reference, CAP
from travel import Travel

ROOT = Path(__file__).resolve().parents[1]


def serial_json(x):
    def conv(a):
        if isinstance(a, np.ndarray):
            return a.tolist()
        if isinstance(a, np.bool_):
            return bool(a)
        if isinstance(a, np.integer):
            return int(a)
        if isinstance(a, np.floating):
            return float(a)
        raise TypeError(type(a))

    raw = json.dumps(x, indent=2, ensure_ascii=False, allow_nan=False, default=conv)
    raw = re.sub(
        r"\[\s*((?:-?[0-9][0-9eE.+-]*|null)(?:,\s*(?:-?[0-9][0-9eE.+-]*|null))*)\s*\]",
        lambda m: "[" + re.sub(r",\s*", ", ", m.group(1)) + "]",
        raw,
    )
    return (raw + "\n").encode("utf8")


def serial_csv(rows):
    def cell(a):
        if a is None:
            return ""  # null, always accompanied by the explicit reachable=false column
        if isinstance(a, (np.bool_, bool)):
            return "true" if a else "false"
        if isinstance(a, (np.floating, float)):
            if abs(a) < 0.5e-10:
                return "0"
            return ("%.10f" % a).rstrip("0").rstrip(".")
        return a

    o = io.StringIO()
    w = csv.DictWriter(o, fieldnames=list(rows[0]), lineterminator="\n")
    w.writeheader()
    w.writerows([{k: cell(x) for k, x in r.items()} for r in rows])
    return o.getvalue().encode("utf8")


def comparable(a, b):
    # Slight round-off differences are possible across numerical-library builds.
    # Used ONLY for QA residual metrics; frozen assets, manifest and CSV payloads
    # retain exact byte comparisons. Recomputed acceptance gates always run.
    if isinstance(a, dict):
        return (
            isinstance(b, dict)
            and a.keys() == b.keys()
            and all(comparable(v, b[k]) for k, v in a.items())
        )
    if isinstance(a, list):
        return (
            isinstance(b, list) and len(a) == len(b) and all(comparable(x, y) for x, y in zip(a, b))
        )
    if isinstance(a, float):
        return isinstance(b, (float, int)) and np.isclose(a, b, rtol=1e-8, atol=1e-13)
    return type(a) == type(b) and a == b


def main():
    p = argparse.ArgumentParser(description=__doc__)
    p.add_argument("--visual", type=Path, required=True, help="accepted grasper_closed.glb")
    p.add_argument(
        "--accepted-zip",
        type=Path,
        help="optional: compare every visual byte with assets/instruments/grasper/grasper_closed.glb in the prior desktop-grasper-handoff.zip",
    )
    p.add_argument(
        "--v1-zip",
        type=Path,
        required=True,
        help="unchanged grasper-collision-contact-reference.zip",
    )
    p.add_argument(
        "--out", type=Path, default=ROOT, help="package root (default: directory above geometry/)"
    )
    p.add_argument(
        "--write", action="store_true", help="write derived files; without this flag compare only"
    )
    a = p.parse_args()
    root = a.out.resolve()
    old_output = root / "proxy_reference.glb"
    if a.write and old_output.is_file() and digest(old_output.read_bytes()) == V1:
        raise ValueError("output contains a frozen v1 reference; choose an empty v2 directory")
    vis = a.visual.read_bytes()
    v1z = a.v1_zip.read_bytes()
    require(digest(vis) == VIS and digest(v1z) == V1_ZIP, "frozen input fingerprint mismatch")
    if a.accepted_zip is not None:
        with zipfile.ZipFile(a.accepted_zip) as z:
            require(
                z.read("assets/instruments/grasper/grasper_closed.glb") == vis,
                "visual is not byte-for-byte equal to accepted delivery",
            )
    with zipfile.ZipFile(io.BytesIO(v1z)) as z:
        sbytes = z.read("proxy_spec.json")
        old = z.read("proxy_reference.glb")
    require(digest(sbytes) == SPEC and digest(old) == V1, "v1 ZIP payload mismatch")
    spec = json.loads(sbytes)
    new = retessellate(old, spec["proxies"][0])
    sv, s1, s2 = Scene(vis), Scene(old), Scene(new)
    glb_facts(s1, s2, sv)
    h = digest(new)
    manifest, qa, hulls, polys = reference(spec, sv, s2, h)
    trav = Travel(s2, sv, hulls, polys)
    poses, inv, off, th, tqa = trav.make()
    qa = {
        "schema": "grasper_companion_v2_geometry_verification/1",
        "verdict": "PASS under stated numerical tolerances; physical shaft is analytic and jaw colliders are convex hulls.",
        "validation_scope": "Offline glTF geometry. No Unity runtime, import, cooked collision topology, force, event or tissue behavior tested.",
        "fingerprints_sha256": manifest["asset_fingerprints_sha256"],
        "preserved": {
            "frozen_visual_sha256_before_and_after": True,
            "frozen_v1_zip_sha256_before_and_after": True,
            "v1_spec_identical_bytes": True,
            "proxy_node_objects_and_parent_links_identical": True,
            "unchanged_proxy_scene_mesh_material_records": True,
            "jaw_primitive_POSITION_NORMAL_indices_raw_bytes_equal": 10,
            "v1_proxy_sha256_verified_against_archive": True,
            "accepted_visual_nodes": len(sv.index),
            "accepted_visual_triangles": sum(len(f) for _, f in sv.mesh.values()),
            "v1_reference_triangles": sum(len(f) for _, f in s1.mesh.values()),
            "v2_reference_triangles": sum(len(f) for _, f in s2.mesh.values()),
            "shafts_have_identical_float32_AABB_extrema_including_axial_poles": True,
            "v1_shaft_display_triangles": len(s1.mesh[CAP][1]),
            "v2_shaft_display_triangles": len(s2.mesh[CAP][1]),
        },
        "tolerances": {
            "raw_triangle_convexity_max_plane_residual_m": 1e-9,
            "new_shaft_max_plane_residual_m": 1e-12,
            "max_hull_mesh_abs_volume_difference_m3": 5e-16,
            "max_display_to_nominal_size_or_midpoint_error_m": 5e-9,
            "manifold_solid_difference_or_intersection_limit_mm3": 1e-6,
            "max_ray_or_inverse_error_m": 2e-12,
            "max_label_proxy_area_difference_mm2": 5e-6,
        },
        **qa,
        "travel": tqa,
    }
    data = {
        "proxy_spec.json": sbytes,
        "proxy_reference.glb": new,
        "grasper_contact_reference.json": serial_json(manifest),
        "geometry/pose_gaps.csv": serial_csv(poses),
        "geometry/inverse_gaps.csv": serial_csv(inv),
        "geometry/contact_offset_margins.csv": serial_csv(off),
        "geometry/contact_offset_thresholds.csv": serial_csv(th),
        "geometry/verification.json": serial_json(qa),
    }
    # Check sources again; never open them for writing, even on --write.
    require(
        digest(a.visual.read_bytes()) == VIS and digest(a.v1_zip.read_bytes()) == V1_ZIP,
        "frozen input changed during run",
    )
    for path, raw in data.items():
        dest = root / path
        require(
            dest.resolve() not in (a.visual.resolve(), a.v1_zip.resolve()),
            "refusing input overwrite",
        )
        if a.write:
            dest.parent.mkdir(parents=True, exist_ok=True)
            dest.write_bytes(raw)
        elif path == "geometry/verification.json":
            require(
                comparable(json.loads(raw), json.loads(dest.read_bytes())),
                "numeric verification mismatch",
            )
        else:
            require(dest.read_bytes() == raw, "content mismatch: " + path)
    print(
        ("Wrote" if a.write else "Verified")
        + f" {len(data)} assets. 11 solid bodies / 8 label polygons / {len(poses)} poses / {len(inv)} inverse rows."
    )
    print("v2 proxy GLB sha256:", h)
    print("Max measured-vs-formula residual:", tqa["max_measured_gap_minus_sine_law_m"], "m")


if __name__ == "__main__":
    main()
