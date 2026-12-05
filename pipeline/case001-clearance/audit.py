"""case_001 only. No file/variant export, visualization, telemetry, or Unity integration."""

import argparse
import hashlib
import json
import os
from pathlib import Path
import subprocess
import sys

import numpy as np
from scipy.spatial.transform import Rotation
import trimesh
from geometry import (
    Surface,
    at,
    blocked,
    cap_sdf,
    fitted,
    neck_caps,
    project,
    samples,
    segment_distance,
    tube_band,
    unit,
)

BASE = "69e064fd2a35f057c18652b8a8742abb8c47d467"
DUO = "duodenum"
GB = "gallbladder"
TARGETS = ("cystic_duct", "cystic_artery")
FLIP = np.array([-1000.0, 1000.0, 1000.0])  # once, including authored JSON; m -> mm


def pinned(case):
    """Trust the base's tree + Git/LFS, not the cwd's working files or arbitrary manifests."""

    def git(*args):
        return subprocess.check_output(
            ["git", "-C", str(Path(__file__).resolve().parent), *args],
            env=dict(os.environ, GIT_NO_LAZY_FETCH="1"),
            stderr=subprocess.DEVNULL,
        )

    ref = BASE + ":assets/case_001"
    names = git("ls-tree", "--full-tree", "--name-only", ref).decode().splitlines()
    if len(names) != 18 or case.is_symlink():
        raise ValueError("expected pinned case directory")
    data = {}
    for n in names:
        f = case / n
        if f.is_symlink() or not f.is_file():
            raise ValueError("missing or symlinked case input: " + n)
        # GLB data in this tree are LFS pointers. Only read a hydrated file of the advertised size.
        blob = git("cat-file", "blob", BASE + ":assets/case_001/" + n)
        if blob.startswith(b"version https://git-lfs.github.com/spec/v1\n"):
            _, oid, size = blob.decode().splitlines()
            expected = oid.removeprefix("oid sha256:")
            length = int(size.removeprefix("size "))
        else:
            expected, length = hashlib.sha256(blob).hexdigest(), len(blob)
        if f.stat().st_size != length or hashlib.sha256(raw := f.read_bytes()).hexdigest() != expected:
            raise ValueError("unhydrated or not pinned: " + n)
        data[n] = raw
    return data


def read_mesh(raw):
    from io import BytesIO

    sc = trimesh.load_scene(BytesIO(raw), file_type="glb", process=False)
    if len(sc.graph.nodes_geometry) != 1:
        raise ValueError("unexpected mesh instance count")
    m = sc.to_mesh()
    m.apply_transform(np.diag([*FLIP, 1.0]))
    return m


def camera(liver, target, tubes):
    offset = np.array([50.0, -100.0, -50.0])
    side = unit(np.cross([0, 1.0, 0], -offset))
    ends = np.vstack([at(tubes[k][0], np.linspace(0, 1, 5)) for k in TARGETS])

    def score(o):
        eye = target + o
        delta = ends - eye
        # Closed liver: nearest forward triangle, not an infinite ray hit beyond target.
        loc, ray, _ = liver.mesh.ray.intersects_location(
            np.tile(eye, (len(ends), 1)), delta, multiple_hits=False
        )
        return (
            int(np.count_nonzero(np.linalg.norm(loc - eye, axis=1) < np.linalg.norm(delta[ray], axis=1)))
            if len(ray)
            else 0
        )

    best = (score(offset), offset)
    for tilt in range(5, 31, 5):
        for k in range(8):
            if best[0] == 0:
                break
            o = Rotation.from_rotvec(unit(offset) * np.deg2rad(45 * k)).apply(
                Rotation.from_rotvec(side * np.deg2rad(tilt)).apply(offset)
            )
            n = score(o)
            if n < best[0]:
                best = n, o
    eye = target + best[1]
    fwd = unit(target - eye)
    right = unit(np.cross([0.0, 1.0, 0.0], fwd))
    up = unit(np.cross(fwd, right))
    return eye, right, up, best[0]


def ports(target, eye, right, up):
    out = []
    for label, sign, fixed in [("R", 1, [100.0, -20.0, -120.0]), ("L", -1, [-100.0, -40.0, -120.0])]:
        # All CholeConfig candidates + fallback; six explicit bounds probes, not B's original grid.
        offsets = [(x, y) for x in (100, 80, 60, 45, 30) for y in (-10, 20, -40)]
        offsets += [(150, 0), (200, 0), (100, 70), (100, 140), (200, 70), (200, 140)]
        out.extend((label, eye + right * sign * x + up * y) for x, y in offsets)
        out.append((label, target + fixed))
    return out


def paths(data, fits):
    s = json.loads(data["step_targets.json"])["steps"]
    out = []
    station_error = []
    for i, k in enumerate(TARGETS):
        who = ("duct", "artery")[i]
        line, _ = fits[k]
        for typ, seq in [("clip", s["clip_" + who]["clips"]), ("cut", [s["divide_" + who]["cut"]])]:
            for item in seq:
                pt = np.asarray(item["pos"]) * FLIP
                out.append(("A", k, typ, pt))
                station_error.append(np.linalg.norm(at(line, item["s"]) - pt))
        for t in ([0.35, 0.65, 0.80] if i == 0 else [0.35, 0.65]):
            out.append(("B", k, "clip", at(line, t)))
        out.append(("B", k, "cut", at(line, 0.5)))
    return out, max(station_error)


def segments(p, q, typ):
    # Probe centre lies behind the transform (which Move actually sweeps).
    u = unit(q - p)
    work, back = (10.0, 3.0) if typ == "clip" else (12.0, 4.8)
    end = q + back * u
    length = np.linalg.norm(end - p)
    if length <= work + 10 + 5:
        raise ValueError("port too close for this case protocol")
    start = end - u * (work + 10 + 2.5)
    rear = end - u * min(length, work + 300)
    return end, end - 25 * u, start, rear


def bounded(mesh, direction, mm, weights=None):
    if not np.isfinite(mm) or not 0 <= mm <= 5 or not np.isfinite(direction).all():
        raise ValueError("staged displacement outside allowed envelope")
    w = np.ones(len(mesh.vertices)) if weights is None else np.asarray(weights)
    if w.shape != (len(mesh.vertices),) or not np.all(np.isfinite(w) & (w >= 0) & (w <= 1)):
        raise ValueError("invalid taper")
    m = mesh.copy()
    m.vertices = m.vertices + mm * w[:, None] * unit(direction)
    return m


def prep(case):
    data = pinned(case)
    mf = json.loads(data["manifest.json"])
    structures = mf["structures"]
    mesh = {n[:-4]: Surface(read_mesh(raw)) for n, raw in data.items() if n.endswith(".glb")}
    if not mesh[DUO].closed:
        raise ValueError("duodenum is not oriented closed solid")
    authored = {
        x["id"]: np.asarray(x["points"]) * FLIP for x in json.loads(data["centerlines.json"])["tubes"]
    }
    fits = {
        s["id"]: fitted(mesh[s["id"]].mesh.vertices, mesh[GB].mesh.vertices)
        for s in structures
        if s["tissue"] in ("duct", "vessel")
    }
    target = (fits[TARGETS[0]][0][0] + fits[TARGETS[1]][0][0]) / 2
    caps = {GB: neck_caps(mesh[GB].mesh.vertices, target)}
    for k, (q, r) in fits.items():
        knots = at(q, np.linspace(0, 1, 9))
        caps[k] = [(a, b, r) for a, b in zip(knots, knots[1:])]
    eye, right, up, hidden = camera(mesh["liver"], target, fits)
    stations, dev = paths(data, fits)
    # Runtime lines and their 8 chordal capsules need not coincide, or match authored arcs.
    bands = {}
    band_caps = {}
    band_axis = {}
    for k, (lo, hi) in zip(TARGETS, ((0.4, 0.95), (0.0, 1.0))):
        bands[k] = Surface(tube_band(mesh[k].mesh, authored[k], lo, hi))
        # CholeScene knots are at i/8 in arc of the 25-point fit; linearly trim each actual chord.
        segs = []
        for j, (a, b, r) in enumerate(caps[k]):
            l, h = max(j / 8, lo), min((j + 1) / 8, hi)
            if h <= l:
                continue
            segs.append((a + (b - a) * (l * 8 - j), a + (b - a) * (h * 8 - j), r))
        band_caps[k] = segs
        band_axis[k] = at(fits[k][0], np.linspace(lo, hi, 112))
    return (
        data,
        mesh,
        fits,
        caps,
        bands,
        band_caps,
        band_axis,
        ports(target, eye, right, up),
        stations,
        (dev, hidden),
    )


def segment_margin(surf, segs):
    bounds = []
    for a, b, r in segs:
        pts, err = samples(a, b, 0.2)
        value = surf.signed(pts).min() - r
        bounds.append((value - err, value))
    return np.min(bounds, axis=0)


def background(mesh, caps, stations, pp):
    """Precompute stationary blockers. No dependency on the staged duodenum."""
    rows = []
    for side, p in pp:
        for kind, k, typ, q in stations:
            end, terminal, a, b = segments(p, q, typ)
            pair = [(p, end, 1.3), (a, b, 2.5)]
            gb = [
                min(segment_distance(x, y, c, d) - max(0.0, r - 4) - rad for c, d, r in caps[GB])
                for x, y, rad in pair
            ]
            liver = any(blocked(mesh["liver"], x, y, rad) for x, y, rad in pair)
            # Conservative physical context, even if runtime hides a noncritical structure.
            context = any(
                blocked(mesh[n], x, y, rad)
                for n in ("stomach", "colon", "pancreas")
                for x, y, rad in pair
            )
            other_tube = any(
                segment_distance(x, y, c, d) <= r + rad
                for n, chain in caps.items()
                if n not in (GB, k)
                for c, d, r in chain
                for x, y, rad in pair
            )
            # Intentional target contact is exempt; a different tube must not enter the 3 mm action probe.
            other_probe = any(
                cap_sdf(chain, q[None])[0] <= 3 for n, chain in caps.items() if n not in (GB, k)
            )
            full, e1 = samples(p, end)
            term, e2 = samples(terminal, end)
            shaft, e3 = samples(a, b)
            rows.append(
                (
                    side,
                    kind,
                    k,
                    full,
                    term,
                    shaft,
                    (e1, e2, e3),
                    min(gb) > 0,
                    not liver,
                    not (context or other_tube or other_probe),
                )
            )
    return rows


def collateral(duo, mesh, caps):
    results = {}
    for n, m in mesh.items():
        if n in (DUO, *TARGETS):
            continue
        depth = min(0.0, duo.signed(m.mesh.vertices).min())
        if m.closed and n != "body":
            depth = min(depth, m.signed(duo.mesh.vertices).min())
        gap = duo.face_gap(m)
        rec = {"faces": gap, "inside_vertex": depth}
        if n in caps:
            rec["capsule_lb"] = segment_margin(duo, caps[n])[0]
        results[n] = rec
    return results


def evaluate(m, mesh, caps, bands, band_caps, axis, rows, stations, nports):
    d = Surface(m)
    result = {"targets": {}, "ports": {}, "neighbors": collateral(d, mesh, caps)}
    if not d.closed:
        raise ValueError("staged mesh failed closed-solid gate")
    for k in TARGETS:
        v = bands[k].mesh.vertices
        sv = d.signed(v)
        face = d.face_gap(bands[k])
        bm = segment_margin(d, band_caps[k])
        st = np.array([q for _, t, _, q in stations if t == k])
        center = d.signed(st)
        result["targets"][k] = {
            "band_faces": len(bands[k].mesh.faces),
            "face_gap": round(face, 3),
            "min_wall_witness": round(sv.min(), 3),
            "inside_wall_witnesses": int((sv < 0).sum()),
            "wall_vertices": len(v),
            "capsule_margin": [round(v, 3) for v in bm],
            "fitted_axis_min": round(d.signed(axis[k]).min(), 3),
            "fitted_axis_within3": int((d.signed(axis[k]) <= 3).sum()),
            "axis_witnesses": len(axis[k]),
            "stations": len(st),
            "station_center_min": round(center.min(), 3),
            "pass": bool(face >= 3 and sv.min() > 0 and bm[0] >= 3),
        }
    # Positive = clearance after the named envelope; negative = witnessed or conservatively possible overlap.
    # Batch distances for each segment; no coordinates appear in results. Unrounded values gate paths.
    mat = []
    upper = []
    for side, kind, k, full, term, shaft, errors, gb, liver, other in rows:
        s1, s2, s3 = [float(d.signed(x).min()) for x in (full, term, shaft)]
        x, y, z = np.array([s1, s2, s3]) - errors
        mat.append((x - 1.3, y - 1.3, z - 2.5, x - 3, gb, liver, other))
        upper.append(s1 - 1.3)
    mat = np.array(mat).reshape(len(nports), len(stations), 7)
    upper = np.array(upper).reshape(mat.shape[:2])
    for side in ("R", "L"):
        idx = np.array([s == side for s, _ in nports])
        sub = {}
        result["ports"][side] = sub
        for k in (*TARGETS, "all", "authored_only", "runtime_only"):
            mask = np.array(
                [
                    k == "all" or name == k or k == {"A": "authored_only", "B": "runtime_only"}[fam]
                    for fam, name, _, _ in stations
                ]
            )
            x = mat[idx][:, mask]
            u = upper[idx][:, mask]
            tip, term, shaft, corridor, gb, liver, other = x.transpose(2, 0, 1)
            clear = (tip > 0) & (shaft > 0) & (corridor > 0) & (gb > 0) & (liver > 0) & (other > 0)
            sub[k] = {
                "rays": int(tip.size),
                "tip": int((tip > 0).sum()),
                "terminal_tip": int((term > 0).sum()),
                "shaft": int((shaft > 0).sum()),
                "3mm": int((corridor > 0).sum()),
                "stock_3mm": int((corridor[:15] > 0).sum()),
                "stock_rays": int(corridor[:15].size),
                "stock_maybe_3mm": int((u[:15] > 1.7).sum()),
                "stock_tip": int((tip[:15] > 0).sum()),
                "stock_best_any_3mm_ub": round(u[:15].max() - 1.7, 3),
                "stock_best_port_worst_tip_ub": round(u[:15].min(axis=1).max(), 3),
                "full_tip_upper_le_minus5": int((u + 5 <= 0).sum()),
                "gb": int(gb.sum()),
                "liver": int(liver.sum()),
                "other": int(other.sum()),
                "duo_and_gb_liver": int(((tip > 0) & (shaft > 0) & (gb > 0) & (liver > 0)).sum()),
                "joint": int(clear.sum()),
                "whole_ports": int(clear.all(axis=1).sum()),
                "stock_whole_ports": int(clear[:15].all(axis=1).sum()),
                "best_n": int(clear.sum(axis=1).max()),
                "best_tip": round(tip.max(), 3),
                "worst_tip": round(tip.min(), 3),
                "best_port_worst_tip_ub": round(u.min(axis=1).max(), 3),
                "best_terminal_tip": round(term.max(), 3),
                "best_shaft": round(shaft.max(), 3),
            }
    return result


def main(case):
    data, mesh, fits, caps, bands, bc, axis, pp, stations, (dev, hidden) = prep(case)
    rows = background(mesh, caps, stations, pp)
    base = mesh[DUO]
    q = axis[TARGETS[0]]
    at_min = q[base.signed(q).argmin()]
    closest = [0.0] * 3
    base.sdf.EvaluateFunctionAndGetClosestPoint(at_min, closest)
    normal = unit(
        closest - at_min
    )  # duodenum away from the duct (all fitted axis samples outside in pinned case)
    if base.signed([at_min])[0] <= 0:
        raise ValueError("direction rule invalid: duct centre inside baseline")
    # Alternative 1: signed vector away from the deepest point on the right path with the least baseline occlusion, per target.
    winners = []
    for k in TARGETS:
        offers = []
        for side, _, name, full, *_ in rows:
            if side == "R" and name == k:
                sd = base.signed(full)
                i = sd.argmin()
                offers.append((sd[i], full[i]))
        _, w = max(offers, key=lambda x: x[0])
        close = [0.0] * 3
        base.sdf.EvaluateFunctionAndGetClosestPoint(w, close)
        sign = base.signed([w])[0]
        if abs(sign) < 1e-7:
            continue
        winners.append(unit(np.asarray(close) - w) * np.sign(sign))
    lateral = unit(normal + sum(winners))
    # Alternative 2: same away direction near the target only; cosine falloff, fixed outside 30 mm of the requested interval.
    dist = project(np.asarray(base.mesh.vertices), q)[2]
    taper = 0.5 + 0.5 * np.cos(np.pi * np.clip((dist - 8) / 22, 0, 1))
    # Leave all vertices within 5 mm of the pancreatic surface fixed; fade the displacement
    # back in over 5 additional mm. The subsequent triangle check, not this mask, decides.
    pancreatic = mesh["pancreas"].signed(base.mesh.vertices)
    guarded = taper * (0.5 - 0.5 * np.cos(np.pi * np.clip((pancreatic - 5) / 5, 0, 1)))
    cases = [
        ("baseline", 0, normal, None),
        ("away3", 3, normal, None),
        ("away5", 5, normal, None),
        ("port5", 5, lateral, None),
        ("local5", 5, normal, taper),
        ("guard5", 5, normal, guarded),
    ]
    runs = {}
    for name, mm, vec, w in cases:
        m = bounded(base.mesh, vec, mm, w)
        row = evaluate(m, mesh, caps, bands, bc, axis, rows, stations, pp)
        row["max_displacement"] = round(np.linalg.norm(m.vertices - base.mesh.vertices, axis=1).max(), 3)
        row["volume_change_pct"] = round(100 * (m.volume / base.mesh.volume - 1), 3)
        dot = np.einsum("ij,ij->i", m.face_normals, base.mesh.face_normals)
        row["shape_ok"] = bool(
            m.is_volume
            and np.array_equal(base.mesh.faces, m.faces)
            and dot.min() > 0
            and m.area_faces.min() > 1e-12
        )
        row["failed_neighbors"] = []
        if name != "baseline":
            for n, v in row["neighbors"].items():
                old = runs["baseline"]["neighbors"][n]
                if (
                    (old["faces"] > 0.001 and v["faces"] <= 0.001)
                    or v["inside_vertex"] < old["inside_vertex"] - 0.1
                    or ("capsule_lb" in v and v["capsule_lb"] < min(0, old["capsule_lb"]) - 0.1)
                ):
                    row["failed_neighbors"].append(n)  # labels of failed collateral checks, no locations
        row["static_screen_pass"] = bool(
            all(v["pass"] for v in row["targets"].values())
            and row["ports"]["R"]["all"]["stock_whole_ports"] > 0
            and not row["failed_neighbors"]
            and row["shape_ok"]
            and np.linalg.norm(m.vertices - base.mesh.vertices, axis=1).max() <= 5 + 1e-9
        )
        runs[name] = row
    # Independent check (different triangle distance implementation and ray classifier):
    # all physical band vertices, all station centres, one deepest sampled full-tip witness per ray.
    witnesses = np.vstack(
        [
            *(v.mesh.vertices for v in bands.values()),
            *(pt for _, _, _, pt in stations),
            *(row[3][base.signed(row[3]).argmin()] for row in rows),
        ]
    )
    got = base.signed(witnesses)
    _, dist, _ = trimesh.proximity.closest_point(base.mesh, witnesses)
    ref = dist * np.where(base.mesh.contains(witnesses), -1, 1)
    error = np.abs(got - ref).max()
    if error > 1e-4:
        raise ValueError("independent baseline signed-distance cross-check failed")
    if data != pinned(case):
        raise ValueError("source changed during audit")
    # Only round for publication after all predicates, incl. neighbor comparisons.
    for row in runs.values():
        for rec in row["neighbors"].values():
            for k, v in rec.items():
                rec[k] = round(v, 3)
    print(
        json.dumps(
            {
                "case": "case_001",
                "base": BASE,
                "source_files_unchanged": len(data),
                "stations": len(stations),
                "ports": len(pp),
                "authored_s_to_refit_max_mm": round(dev, 3),
                "camera_liver_blocked_of_10": hidden,
                "runtime_capsules": sum(map(len, caps.values())),
                "independent_witnesses": len(witnesses),
                "max_crosscheck_error_mm": round(error, 8),
                "runs": runs,
            },
            indent=2,
        )
    )
    # No positive path is a release; even static success requires separate B acceptance.
    return 0 if any(runs[k]["static_screen_pass"] for k in runs if k != "baseline") else 3


if __name__ == "__main__":
    ap = argparse.ArgumentParser(description=__doc__)
    ap.add_argument("--case", type=Path, required=True)
    try:
        sys.exit(main(ap.parse_args().case))
    except (ValueError, OSError, subprocess.CalledProcessError) as e:
        print(
            "input/validation error:",
            str(e) if isinstance(e, ValueError) else type(e).__name__,
            file=sys.stderr,
        )
        sys.exit(2)
