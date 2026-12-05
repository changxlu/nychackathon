"""Actual indexed triangle-ray intersections; all lengths in metres internally.
A pose, a ray, and two independently loaded pairs of opposing surfaces.
"""

import itertools, math
import numpy as np
from scipy.optimize import brentq
from shapely.geometry import Point
import manifold3d as mf
from reference import CAP, STATIONS, unit
from mesh_io import require

OFFSET = 0.0003
DEG = math.degrees
RAD = math.radians
SIDES = ("left", "right")


def rx(theta):
    c = math.cos(RAD(theta))
    s = math.sin(RAD(theta))
    return np.array([[1, 0, 0], [0, c, -s], [0, s, c]])


def ray_y(tri, x, z, side):
    # Solve line (x, t, z) = a+u*b+v*c projected to XZ. No shading normals,
    # marker Y, jaw-plane formula or proxy polygon is used to obtain the hit.
    a = tri[:, 0]
    b = tri[:, 1] - a
    c = tri[:, 2] - a
    det = b[:, 0] * c[:, 2] - b[:, 2] * c[:, 0]
    idx = np.where(abs(det) > 1e-20)[0]
    dx = x - a[idx, 0]
    dz = z - a[idx, 2]
    u = (dx * c[idx, 2] - dz * c[idx, 0]) / det[idx]
    v = (b[idx, 0] * dz - b[idx, 2] * dx) / det[idx]
    use = (u >= -2e-10) & (v >= -2e-10) & (u + v <= 1 + 2e-10)
    j = idx[use]
    require(len(j) > 0, "vertical line misses jaw")
    y = a[j, 1] + u[use] * b[j, 1] + v[use] * c[j, 1]
    k = np.argmax(side * y)
    i = j[k]
    return y[k], i, unit(np.cross(b[i], c[i]))


class Travel:
    def __init__(self, proxy, visual, hulls, polygons):
        self.geometry = {}
        self.owner = {}
        self.groups = {}
        self.unions = {}
        self.hulls = hulls
        self.poly = polygons
        self.shaft_distal_z = max(0.32545, float(proxy.mesh[CAP][0][:, 2].max()))
        for jaw, sig in zip(SIDES, (1, -1)):
            gp = [n for n in hulls if n.startswith("px_" + jaw + "_")]
            self.groups[jaw] = gp
            self.unions[jaw] = mf.Manifold.batch_boolean([hulls[n] for n in gp], mf.OpType.Add)
            self.geometry["proxy", jaw] = np.concatenate(
                [proxy.mesh[n][0][proxy.mesh[n][1]] for n in gp]
            )
            self.owner[jaw] = np.concatenate([np.repeat(n, len(proxy.mesh[n][1])) for n in gp])
            v, f = visual.mesh["grasper_jaw_" + jaw]
            self.geometry["visual", jaw] = v[f]
            require(visual.parent[jaw + "_contact_ref"] == "grasper_jaw_" + jaw, "marker parent")
            require(
                np.array_equal(
                    visual.mat[jaw + "_contact_ref"][:3, 3], [0, 0, STATIONS["distal"][1]]
                ),
                "distal station does not match visual marker",
            )
            require(
                np.array_equal(visual.mat["grasper_jaw_" + jaw][:3, 3], [0, 0, 0.33]), "hinge pose"
            )
            for k, (x, z, suf) in STATIONS.items():
                require(
                    self.poly["inner_" + jaw + "_" + suf].contains(Point(x, z)),
                    "ray witness not interior to gold patch",
                )

    def poses(self, theta):
        return {
            (typ, jaw): t @ rx((1 if jaw == "left" else -1) * theta).T
            for (typ, jaw), t in self.geometry.items()
        }

    def measure(self, theta, station, posed=None):
        obs = {}
        x, z, suffix = STATIONS[station]
        p = posed if posed is not None else self.poses(theta)
        worst_point_err = 0.0
        min_dot = 1.0
        for typ in ("proxy", "visual"):
            ys = []
            for jaw, sig in zip(SIDES, [1, -1]):
                R = rx(sig * theta)
                marker = R @ np.array([x, 0, z])
                ex = R @ np.array([0, sig, 0])
                y, f, n = ray_y(p[typ, jaw], marker[0], marker[2], sig)
                if typ == "proxy":
                    require(
                        self.owner[jaw][f] == "px_" + jaw + "_" + suffix,
                        "ray hit wrong carrier body",
                    )
                require(
                    n @ ex > 1 - 1e-12 and abs(y - marker[1]) < 2e-12,
                    "ray missed expected physical face",
                )
                ys.append(y)
                worst_point_err = max(worst_point_err, abs(y - marker[1]))
                min_dot = min(min_dot, n @ ex)
            obs[typ] = ys[1] - ys[0]
        return obs, worst_point_err, min_dot

    def mesh_pair(self, theta):
        return [self.unions[jaw].rotate([sig * theta, 0, 0]) for jaw, sig in zip(SIDES, [1, -1])]

    def whole_gap(self, theta):
        l, r = self.mesh_pair(theta)
        return l.min_gap(r, 40) * 0.001

    def make(self):
        poses = []
        offsets = []
        inverse = []
        thresholds = []
        angle_grid = np.arange(101) * 0.25
        gap_errors = []
        witness_errors = []
        formula_errors = []
        dot_products = []
        min_foot = None
        hulls = self.hulls
        local = {jaw: np.concatenate([self.geometry["proxy", jaw].reshape(-1, 3)]) for jaw in SIDES}
        zmin = min(t[:, 2].min() for t in local.values())
        ymax = max(abs(t[:, 1]).max() for t in local.values())
        side_max = max(local["left"][:, 1].max(), -local["right"][:, 1].min())
        require(zmin > 0 and side_max == 0, "closed half-space condition")
        shaft_far = self.shaft_distal_z
        conservative_clear = 0.33 + zmin * math.cos(RAD(25)) - ymax * math.sin(RAD(25)) - shaft_far
        require(conservative_clear > 0, "shaft clearance bound")
        # 55 intra-instrument solid-body pairs; whole convex hull of each individual jaw part, never a filled fenestration.
        closed_checks = []
        for a, b in itertools.combinations(hulls, 2):
            A = hulls[a]
            B = hulls[b]
            if a == CAP:
                A = A.translate([0, 0, -330])
            if b == CAP:
                B = B.translate([0, 0, -330])
            closed_checks.append(abs((A ^ B).volume()))
        require(
            len(closed_checks) == 55 and max(closed_checks) < 1e-6,
            "interpenetration in closed reference",
        )
        sweep_vol = []
        min_dists = []
        for angle in angle_grid:
            pose = {
                "per_jaw_deg": angle,
                "left_x_deg": angle,
                "right_x_deg": -angle,
                "included_deg": 2 * angle,
            }
            mar = {
                "per_jaw_deg": angle,
                "per_collider_offset_m": OFFSET,
                "pair_distance_allowance_m": 2 * OFFSET,
            }
            a = RAD(angle)
            c = math.cos(a)
            posed_tri = self.poses(angle)
            for st, (x, z, suffix) in STATIONS.items():
                measured, werr, dot = self.measure(angle, st, posed_tri)
                physical = measured["proxy"]
                form = 2 * z * math.sin(a)
                gap_errors.append(abs(physical - measured["visual"]))
                formula_errors.extend(abs(g - form) for g in measured.values())
                witness_errors.append(werr)
                dot_products.append(dot)
                pose[st + "_proxy_gap_mm"] = physical * 1000
                pose[st + "_visual_gap_mm"] = measured["visual"] * 1000
                pose[st + "_sine_check_mm"] = form * 1000
                # A ball-offset planar face is shifted by OFFSET along its unit normal;
                # on the *same* Y-parallel ray the intercept shifts by OFFSET/cos(theta).
                # Verify both finite patch footprints contain the orthogonal foot on that face.
                foot_z = z - OFFSET * math.tan(a)
                for jaw in SIDES:
                    pg = self.poly["inner_" + jaw + "_" + suffix]
                    pt = Point(x, foot_z)
                    require(pg.contains(pt), "normal-offset foot outside gold polygon")
                    clear = pg.boundary.distance(pt)
                    min_foot = clear if min_foot is None else min(min_foot, clear)
                w = physical - 2 * OFFSET
                pl = physical - 2 * OFFSET / c
                mar[st + "_witness_margin_mm"] = 1000 * w
                mar[st + "_plane_margin_mm"] = 1000 * pl
                mar[st + "_plane_status"] = (
                    "open" if pl > 1e-12 else ("tangent" if abs(pl) <= 1e-12 else "overlap")
                )
            L, R = self.mesh_pair(angle)
            g = L.min_gap(R, 40) * 0.001
            min_dists.append(g)
            sweep_vol.append(abs((L ^ R).volume()))
            mar["whole_proxy_min_euclidean_gap_mm"] = 1000 * g
            mar["whole_proxy_pair_margin_mm"] = (g - 2 * OFFSET) * 1000
            mar["whole_proxy_pair_status"] = (
                "open"
                if g > 2 * OFFSET + 1e-12
                else ("tangent" if abs(g - 2 * OFFSET) <= 1e-12 else "overlap")
            )
            poses.append(pose)
            offsets.append(mar)
        require(
            len(poses) == 101
            and max(sweep_vol) < 1e-6
            and max(gap_errors) < 2e-12
            and max(formula_errors) < 2e-12
            and min(np.diff(min_dists)) > 0,
            "pose sweep acceptance",
        )
        require(
            all(
                poses[0][s + "_" + kind + "_gap_mm"] == 0
                and all(d > 0 for d in np.diff([r[s + "_" + kind + "_gap_mm"] for r in poses]))
                for s in STATIONS
                for kind in ("proxy", "visual")
            ),
            "physical not closed at zero or nonmonotone gap",
        )
        ierr = []
        for gap_mm in np.arange(37) * 0.5:
            row = {"target_physical_gap_mm": gap_mm}
            for st, (_, z, _) in STATIONS.items():
                reach = gap_mm * 0.001 <= 2 * z * math.sin(RAD(25))
                stop = DEG(math.asin(gap_mm * 0.001 / (2 * z))) if reach else None
                row[st + "_reachable"] = reach
                row[st + "_per_jaw_deg"] = stop
                if st == "distal":
                    row["distal_left_x_deg"] = stop
                    row["distal_right_x_deg"] = -stop
                    row["distal_included_deg"] = 2 * stop
                if reach:
                    read, _, _ = self.measure(stop, st)
                    ierr.extend(abs(g - gap_mm * 0.001) for g in read.values())
            inverse.append(row)
        require(len(inverse) == 37 and max(ierr) < 2e-12, "inverse solve residual")
        for st, (_, z, _) in STATIONS.items():
            thw = DEG(math.asin(OFFSET / z))
            thp = 0.5 * DEG(math.asin(2 * OFFSET / z))
            for kind, thr in [("witness", thw), ("plane", thp)]:
                pos = [
                    r["per_jaw_deg"] for r in offsets if r[st + "_" + kind + "_margin_mm"] > 1e-9
                ]
                thresholds.append(
                    {
                        "station_or_pair": st,
                        "model": kind,
                        "tangent_per_jaw_deg": thr,
                        "first_strictly_open_grid_deg": pos[0],
                        "grid_rows_not_open": 101 - len(pos),
                        "grid_rows_open": len(pos),
                        "per_collider_offset_m": OFFSET,
                        "pair_distance_allowance_m": 2 * OFFSET,
                    }
                )
        pos = [r["per_jaw_deg"] for r in offsets if r["whole_proxy_pair_status"] == "open"]
        rt = brentq(lambda a: self.whole_gap(a) - 2 * OFFSET, pos[0] - 0.25, pos[0], xtol=1e-11)
        thresholds.append(
            {
                "station_or_pair": "whole_opposing_jaw_sets",
                "model": "minimum_euclidean",
                "tangent_per_jaw_deg": rt,
                "first_strictly_open_grid_deg": pos[0],
                "grid_rows_not_open": 101 - len(pos),
                "grid_rows_open": len(pos),
                "per_collider_offset_m": OFFSET,
                "pair_distance_allowance_m": 2 * OFFSET,
            }
        )
        qa = {
            "station_defs": "distal, heel, positive-X mid-rail, negative-X mid-rail; in each jaw pivot frame",
            "pose_rows": len(poses),
            "independent_surface_rays": len(poses) * len(STATIONS) * 4,
            "max_proxy_visual_gap_error_m": max(gap_errors),
            "max_ray_hit_to_transformed_witness_m": max(witness_errors),
            "max_measured_gap_minus_sine_law_m": max(formula_errors),
            "min_ray_hit_normal_dot_expected": min(dot_products),
            "inverse_rows": len(inverse),
            "max_inverse_roundtrip_ray_error_m": max(ierr),
            "offset_per_collider_m": OFFSET,
            "offset_pair_m": OFFSET * 2,
            "min_distance_from_exact_offset_foot_to_finite_patch_boundary_m": min_foot,
            "same_tool_all_hull_pairs_closed": len(closed_checks),
            "max_closed_intersection_mm3": max(closed_checks),
            "opposing_compounds_tested_poses": len(angle_grid),
            "max_compound_intersection_mm3": max(sweep_vol),
            "continuous_separation_proof": "Both moving jaw proxies have sign*y_local <= 0 and z >= z_min > 0. For 0 < theta <= 25 deg, sign*y_world <= -z_min*sin(theta) < 0. Same-carrier relative poses never change; the shaft stays separated by the conservative Z bound. This proves physical separation, not solver behavior.",
            "z_min_jaw_local_m": zmin,
            "max_abs_y_jaw_local_m": ymax,
            "max_signed_y_jaw_local_m": side_max,
            "min_shaft_to_jaws_axial_clearance_bound_m": conservative_clear,
            "whole_proxy_threshold_per_jaw_deg": rt,
        }
        return poses, inverse, offsets, thresholds, qa
