#!/usr/bin/env python3
"""Stand-alone standard-library audit: no generator/mesh-engine imports, no writes."""

import argparse
import csv
import hashlib
import json
import math
import struct
from pathlib import Path

HERE = Path(__file__).resolve().parent
ROOT = HERE.parent
R = 22.4


def close(a, b, tol=1e-8):
    assert abs(float(a) - float(b)) < tol, (a, b, tol)


def rows(p):
    with p.open() as f:
        return list(csv.DictReader(f))


def jaw_vertices():
    # Independent GLB accessor reader for pinned noninterleaved float32 XYZ.
    raw = (ROOT / "proxy_reference.glb").read_bytes()
    n, t = struct.unpack_from("<II", raw, 12)
    assert t == 0x4E4F534A
    g = json.loads(raw[20 : 20 + n])
    base = 28 + n
    v = {}
    for m in g["meshes"]:
        p = m["primitives"][0]
        a = g["accessors"][p["attributes"]["POSITION"]]
        buf = g["bufferViews"][a["bufferView"]]
        offset = base + buf.get("byteOffset", 0) + a.get("byteOffset", 0)
        assert a["componentType"] == 5126 and a["type"] == "VEC3"
        v[m["name"]] = [
            tuple(
                q * 1000 for q in struct.unpack_from("<3f", raw, offset + i * buf.get("byteStride", 12))
            )
            for i in range(a["count"])
        ]
    return v


def width(poly, z):
    x = []
    for (x0, z0), (x1, z1) in zip(poly, poly[1:] + poly[:1]):
        if z0 == z1:
            if abs(z - z0) < 1e-12:
                x.extend((x0, x1))
        elif min(z0, z1) - 1e-12 <= z <= max(z0, z1) + 1e-12:
            x.append(x0 + (x1 - x0) * (z - z0) / (z1 - z0))
    return (max(x) - min(x)) if x else 0.0


def run(out):
    j = json.loads((out / "results.json").read_text())
    ff = rows(out / "slab_features.csv")
    gg = rows(out / "patch_stops.csv")
    opp = rows(out / "opposing_pairs.csv")
    ins = rows(out / "insertion_first.csv")
    assert len(ff) == 824 and len(gg) == 64 and len(opp) == 450 and len(ins) == 80
    v = jaw_vertices()
    spec = json.loads((ROOT / "proxy_spec.json").read_text())
    p = {a["id"]: [(1000 * x, 1000 * z) for x, z in a["polygon_xz_m"]] for a in spec["contact_regions"]}
    signed = []
    werr = []
    areaerr = []
    rerr = []
    for root in j["opposing_roots"]:
        d = root["pair_threshold_mm"]
        n = "heel" if d < 0.9 else "neck"
        left = v["px_left_" + n]
        right = v["px_right_" + n]
        for e in root["evaluations"]:
            a = math.radians(e["angle_deg"])
            c, s = math.cos(a), math.sin(a)
            ay = min(abs(y) * c + z * s for x, y, z in left)
            by = min(abs(y) * c + z * s for x, y, z in right)
            gapx = max(0.0, min(x for x, y, z in right) - max(x for x, y, z in left))
            analytic = math.hypot(ay + by, gapx)
            # Projection lower bound attained by the witnesses, not just the AABBs.
            close(e["min_gap_mm"], analytic)
            close(e["distal_gap_mm"], 2 * R * s)
            assert e["nearest"] == ["px_left_" + n, "px_right_" + n]
            signed.append(abs(analytic - e["min_gap_mm"]))
            tab = [
                r
                for r in opp
                if float(r["each_offset_mm"]) == root["each_offset_mm"]
                and r["evaluation"] == e["label"]
            ]
            assert len({(r["left_body"], r["right_body"]) for r in tab}) == 25
            close(min(float(row["physical_distance_mm"]) for row in tab), analytic)
        e = {a["label"]: a for a in root["evaluations"]}
        assert e["lower_hundredth"]["signed_margin_mm"] < 0 < e["upper_hundredth"]["signed_margin_mm"]
        close(e["upper_hundredth"]["angle_deg"] - e["lower_hundredth"]["angle_deg"], 0.01)
    for s in j["slab_scenarios"]:
        t = s["thickness_mm"]
        off = s["each_participating_collider_offset_mm"]
        d = 2 * off
        stop = math.asin(t / (2 * R))
        c, si = math.cos(stop), math.sin(stop)
        z0 = R * c

        def match(r):
            return float(r["thickness_mm"]) == t and float(r["each_offset_mm"]) == off

        allf = [r for r in ff if match(r)]
        gold = [r for r in gg if match(r)]
        assert len(gold) == 8 and len({r["body"] for r in allf if r["role"] == "body"}) == 11
        a = math.degrees(stop + math.asin(d / R))
        close(s["first_closure_deg"], a)
        close(s["per_jaw_stop_deg"], math.degrees(stop))
        for f in allf:
            if f["first_per_jaw_deg"]:
                ang = float(f["first_per_jaw_deg"])
                assert float(f["inside_signed_margin_mm"]) <= 0 < float(f["outside_signed_margin_mm"])
                assert float(f["inside_angle_deg"]) <= ang <= float(f["outside_angle_deg"])
                assert ang <= a + 1e-7
                jaw = json.loads(f["first_jaw_world_xyz_mm"])
                slab = json.loads(f["first_slab_world_xyz_mm"])
                lo = [-3.0, -t / 2, z0]
                hi = [3.0, t / 2, z0 + 3]
                q = [min(max(x, l), h) for x, l, h in zip(jaw, lo, hi)]
                werr.append(abs(math.dist(jaw, slab) - d))
                assert math.dist(q, slab) < 1e-8
            else:
                assert (
                    float(f["minimum_at_stop_mm"]) > d
                    and f["closure_relation_to_first_gold"] == "never"
                )
        for r in gold:
            patch = r["patch_id"]
            poly = p[patch]
            active = patch.endswith("nose") or ("rail" in patch and d > 0.9)
            assert (r["at_stop_within_threshold"] == "True") == active
            lo = max(min(z for x, z in poly), R - d / c)
            hi = min(max(z for x, z in poly), R + d / si)
            # Integrate piecewise-linear chord widths, not GEOS polygon clipping.
            zs = sorted({lo, hi, *[z for x, z in poly if lo < z < hi]})
            area = (
                sum((b - a) * (width(poly, a) + width(poly, b)) * 0.5 for a, b in zip(zs, zs[1:]))
                if hi > lo
                else 0.0
            )
            areaerr.append(abs(area - float(r["within_threshold_area_on_gold_mm2"])))
            close(width(poly, R), r["rigid_line_length_mm"])
            close(r["rigid_contact_area_mm2"], 0)
            if patch.endswith("nose"):
                close(a, r["first_closed_patch_angle_deg"])
                assert r["first_closest_locus"] == "strict_interior_and_perimeter"
                assert r["strict_interior_and_normal_aligned_at_first"] == "True"
                close(r["first_nearest_separation_normal_dot_gold"], 1.0)
            if "rail" in patch:
                zr = max(z for x, z in poly)
                close(r["min_closed_patch_to_box_mm"], (R - zr) * c)
                if active:
                    # Leading slab corner to distal endpoint of finite rail strip.
                    delta = math.acos((R * R + zr * zr - d * d) / (2 * R * zr))
                    rerr.append(
                        abs(float(r["first_closed_patch_angle_deg"]) - math.degrees(stop + delta))
                    )
                    assert (
                        r["first_closest_locus"] == "perimeter_only"
                        and r["strict_interior_and_normal_aligned_at_first"] == "False"
                    )
        # Axial insertion: explicit farthest-Z crest vertex vs true finite gold apex.
        tip = min(
            (q for q in v["px_left_nose"] if q[2] == max(k[2] for k in v["px_left_nose"])),
            key=lambda q: abs(q[1]),
        )
        for (x, y, z), key in [
            (tip, "fixed_stop_insertion_first_translation_mm"),
            (
                (0.0, 0.0, max(z for x, z in p["inner_left_nose"])),
                "insertion_first_gold_closed_set_translation_mm",
            ),
        ]:
            U = abs(y) * c + z * si
            Z = z * c - abs(y) * si
            analytic = Z + math.sqrt(d * d - max(U - t / 2, 0.0) ** 2) - z0
            close(s[key], analytic)
        assert (
            s["fixed_stop_insertion_first_translation_mm"]
            > s["insertion_first_gold_closed_set_translation_mm"]
        )
    assert max(werr) < 1e-8 and max(areaerr) < 1e-9 and max(rerr) < 1e-7
    for s in j["seating"]:
        assert (
            len(s["positive_volume_intersection_mm3_by_body"]) == 10
            and max(s["positive_volume_intersection_mm3_by_body"].values()) < 1e-10
        )
    q = j["verification"]
    assert q["frozen_SHA256_before"] == q["frozen_SHA256_after"]
    for name, expected in q["frozen_SHA256_after"].items():
        if not name.startswith("external:"):
            assert hashlib.sha256((ROOT / name).read_bytes()).hexdigest() == expected
    print(
        f"PASS: 450 opposing pair rows, 8 closure/insertion scenarios, 88 body/slab pairs, 64 patch rows. Analytic opposing gap residual {max(signed):.3g} mm; lifted threshold witness residual {max(werr):.3g} mm; independent trapezoid area residual {max(areaerr):.3g} mm²; rail analytic onset residual {max(rerr):.3g} degrees. All local SHA-256 pins rechecked."
    )


if __name__ == "__main__":
    ap = argparse.ArgumentParser(description=__doc__)
    ap.add_argument("--out", type=Path, default=HERE)
    run(ap.parse_args().out)
