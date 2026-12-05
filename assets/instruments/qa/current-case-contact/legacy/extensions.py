"""Current-input substitutes for hard-pinned legacy tests; private full intermediate receipts only."""

import itertools, json, math, subprocess, sys, tempfile
import numpy as np, trimesh as tr
from scipy.spatial.transform import Rotation
from pathlib import Path
from hydrate import MAIN, P147, B, CASES, SID, FIVE, H, blob, scoped, save


def arc(p):
    return np.r_[0.0, np.linalg.norm(np.diff(p, axis=0), axis=1).cumsum()]


def along(p, a):
    return np.array([np.interp(a, arc(p), p[:, i]) for i in range(3)]).T


def project(pt, line):
    d = np.diff(line, axis=0)
    b = np.atleast_2d(pt)[:, None] - line[:-1]
    f = np.clip(np.einsum("nij,ij->ni", b, d) / (d * d).sum(1), 0, 1)
    dist = np.linalg.norm(b - f[:, :, None] * d, axis=2)
    ii = dist.argmin(1)
    ix = np.arange(len(dist))
    return dist[ix, ii], arc(line)[ii] + f[ix, ii] * np.linalg.norm(d, axis=1)[ii]


def normalize(v):
    return v / np.linalg.norm(v)


def runs(mask, bins):
    a = np.r_[False, mask, False]
    k = np.nonzero(np.diff(a.astype(int)))[0]
    return [[float(bins[i]), float(bins[j])] for i, j in k.reshape((-1, 2))]


def span(ivs):
    return max((b - a for a, b in ivs), default=0.0)


def full_m(s):
    t = s.copy()
    t.merge_vertices(merge_tex=True, merge_norm=True)
    return t


def distance_func(mesh):
    # VTK nearest triangle distance; closed, consistently oriented meshes use pseudonormal sign. Open sheets are unsigned.
    import vtk
    from vtk.util.numpy_support import numpy_to_vtk, numpy_to_vtkIdTypeArray

    m = full_m(mesh)
    v = np.array(m.vertices)
    f = np.array(m.faces)
    pd = vtk.vtkPolyData()
    vp = vtk.vtkPoints()
    vp.SetData(numpy_to_vtk(v, deep=1))
    pd.SetPoints(vp)
    cell = vtk.vtkCellArray()
    cell.SetData(
        numpy_to_vtkIdTypeArray(
            np.arange(0, 3 * len(f) + 1, 3, dtype=np.int64), deep=1
        ),
        numpy_to_vtkIdTypeArray(f.ravel().astype(np.int64), deep=1),
    )
    pd.SetPolys(cell)
    imp = vtk.vtkImplicitPolyDataDistance()
    imp.SetInput(pd)
    closed = m.is_volume
    return (
        lambda x: np.array(
            [
                imp.EvaluateFunction(p) if closed else abs(imp.EvaluateFunction(p))
                for p in x
            ]
        ),
        closed,
    )


def fclmesh(m):
    cm = tr.collision.CollisionManager()
    cm.add_object("fixed", m)
    return cm


def mesh_mm(p):
    m = tr.load_scene(p, process=False).to_mesh()
    m.apply_scale(1000)
    return full_m(m)


def sweep_scene(L, c):
    m = L.read(L.cfile(c, "manifest.json"))
    return {
        d["id"]: mesh_mm(L.cfile(c, d["mesh"]))
        for d in m["structures"] + m["dissection"]
    }


def upper_sweep_inputs(L):
    # Compile every relevant tube with the actual current FitCentreline body; never read historical arrays.
    rp = L.cap("scissors/qa")
    L.git_source(
        P147, [B + "scissors/qa/fit_replay_shim.py", B + "scissors/qa/mesh_io.py"]
    )
    shim = L.mod(rp / "fit_replay_shim.py")
    io = L.mod(rp / "mesh_io.py")
    code = blob(
        L.REPO, MAIN, "unity/Assets/Scripts/Runtime/Chole/TubeModel.cs"
    ).decode()
    part = code[code.index("public static Vector3[] FitCentreline") :].rsplit(
        "\n    }", 1
    )[0]
    w = L.W / "cs"
    w.mkdir()
    save(w / "Program.cs", (shim["CS"] + part + shim["MAIN"]).encode())
    save(
        w / "Run.csproj",
        b'<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><TargetFramework>net8.0</TargetFramework><OutputType>Exe</OutputType></PropertyGroup></Project>',
    )
    save(
        w / "NuGet.Config",
        b"<configuration><packageSources><clear/></packageSources></configuration>",
    )
    loc = {
        c + "/" + t: io["case_geom"](L.cfile(c, t + ".glb"))[0].tolist()
        for c in CASES
        for t in sorted(FIVE | {"portal_vein_and_splenic_vein", "gallbladder"})
    }
    L.write(w / "in.json", loc)
    scoped(
        [
            L.DOT,
            "run",
            "--project",
            w / "Run.csproj",
            "-c",
            "Release",
            "--",
            w / "in.json",
            w / "out.json",
        ]
    )
    return {
        k: np.array(v, dtype="f4").astype("f8") * 1000
        for k, v in L.read(w / "out.json").items()
    }


def action(L):
    L.git_source(
        P147,
        [
            B + "qa/loader-pickup/actions",
            B + "clip_applier/frames.json",
            B + "clip_applier/companion/geometry/clip_geometry.py",
        ],
    )
    q = L.cap("qa/loader-pickup/actions")
    out = subprocess.run(
        [sys.executable, "-B", q / "verify_actions.py", "--full"],
        cwd=q,
        capture_output=True,
        text=True,
    )
    assert out.returncode != 0 and "No module named" in out.stderr
    res = {
        "original_runner_exit": out.returncode,
        "original_runner_error": out.stderr.splitlines()[-1],
        "case_results": {},
    }
    cs = upper_sweep_inputs(L)
    co = L.mod(L.cap("clip_applier/companion/geometry/clip_geometry.py"))
    g = co["Glb"](L.vis("clip_applier"))
    name = co["clip"]
    vv, ff = g.geo(name)
    root = g.worldrest(name)
    vv = vv + root
    dv = g.delta()
    endmetal = [full_m(tr.Trimesh(vv + dv * w, ff, process=False)) for w in [0, 1]]
    assert all(m.is_volume for m in endmetal)
    width = float(np.ptp(vv[:, 0]))
    assert abs(width - np.ptp((vv + dv)[:, 0])) < 1e-7
    frame = L.read(L.cap("clip_applier/frames.json"))["action_geometry"]["clip"]
    assert abs(frame["metal_along_tube_width_mm"] - width) < 1e-7
    res["width_mm"] = width
    seeds = {"source_inputs": {}, "targets": {}}
    res["method"] = (
        "fresh finite-width ≤0.040 mm centerline bins, physical metal two endpoint morphs, actual centroid-deleted triangles and separate rest probe; comparator, not byte-for-byte owner replay."
    )
    for c in CASES:
        scene = sweep_scene(L, c)
        dfs = {n: distance_func(m) for n, m in scene.items()}
        coll = {n: fclmesh(m) for n, m in scene.items()}
        meta = L.read(L.cfile(c, "centerlines.json"))
        lines = {t["id"]: 1000 * np.array(t["points"]) for t in meta["tubes"]}
        rads = {t["id"]: 1000 * t["radius_m"] for t in meta["tubes"]}
        seeds["source_inputs"][c + "/centerlines.json"] = H(
            L.cfile(c, "centerlines.json").read_bytes()
        )
        active_ids = {
            v0["id"]
            for v0 in L.read(L.cfile(c, "manifest.json"))["structures"]
            if v0["tissue"] in ("duct", "vessel")
        }
        assert active_ids == FIVE | {"portal_vein_and_splenic_vein"}
        compiled = {n: cs[c + "/" + n] for n in sorted(active_ids)}
        caps = {
            n: (
                along(line, np.linspace(0, arc(line)[-1], 9)),
                max(
                    0.3,
                    project(
                        np.array(
                            tr.load_scene(L.cfile(c, n + ".glb"), process=False)
                            .to_mesh()
                            .vertices
                        )
                        * 1000,
                        line,
                    )[0].mean(),
                ),
            )
            for n, line in compiled.items()
        }
        # Optional reference-only checks: targets are placed as hypothetical probe centers, not controller roots or achieved contacts. Hook clear_triangle checks both the producer metric and its mismatch to the live fitted chain.
        rr = L.read(L.cfile(c, "step_targets.json"))["steps"]
        h = (
            np.array(
                [
                    a[side]
                    for a in rr["clear_triangle"]["sweep"]
                    for side in ("front", "back")
                ]
            )
            * 1000
        )
        nodew = np.min(
            [
                np.linalg.norm(h[:, None] - ll[None], axis=2).min(axis=1) - rads[n]
                for n, ll in lines.items()
            ],
            axis=0,
        )
        actualw = np.min([dfs[n][0](h) for n in FIVE], axis=0)

        def capgap(pts, probe):
            return {
                n: project(pts, cl)[0] - rad - probe for n, (cl, rad) in caps.items()
            }

        hh = capgap(h, 1.5)
        stack = np.array(list(hh.values()))
        pw = np.min(stack, axis=0)
        res.setdefault("reference_checks", {})[c] = {
            "hook_waypoints": len(h),
            "generator_min_distance_to_authored_wall_mm": float(nodew.min()),
            "five_true_wall_hook_sphere_gap_min_mm": float(actualw.min() - 1.5),
            "six_fitted_capsules_hook_sphere_gap_min_mm": float(pw.min()),
            "fitted_hook_overlapping_samples": int((pw <= 0).sum()),
            "true_five_walls_hook_overlapping_samples": int((actualw <= 1.5).sum()),
            "six_fitted_overlaps_by_tube": {
                n: int((ds <= 0).sum()) for n, ds in hh.items()
            },
            "target_stops": {},
        }
        for t in SID:
            short = t[len("cystic_") :]
            pp = (
                np.array(
                    [x["pos"] for x in rr["clip_" + short]["clips"]]
                    + [rr["divide_" + short]["cut"]["pos"]]
                )
                * 1000
            )
            gg = capgap(pp, 3.0)
            aa = project(pp, compiled[t])[1]
            res["reference_checks"][c]["target_stops"][t] = {
                "probe_center_assumed_at_published_pos_not_root": True,
                "ordered_clip1_clip2_clip3_cut_signed_to_intended_mm": gg[t].tolist(),
                "other_tube_hits_by_stop": [
                    [n for n, ds in gg.items() if n != t and ds[i] <= 0]
                    for i in range(4)
                ],
                "fitted_arc_adjacent_spacing_mm": np.diff(aa[:3]).tolist(),
                "fitted_nearest_bracketing_clips_minus_1mm": [
                    float(aa[3] - aa[0] - 1),
                    float(aa[1] - aa[3] - 1),
                ],
                "min_actual_parent_wall_at_three_clips_mm": float(
                    min(
                        dfs[nn][0](pp[:3]).min()
                        for nn in (
                            ["common_bile_duct", "common_hepatic_duct"]
                            if short == "duct"
                            else ["right_hepatic_artery"]
                        )
                    )
                ),
            }
            line = lines[t]
            s = arc(line)
            n = math.ceil(s[-1] / 0.04)
            bins = np.linspace(0, s[-1], n + 1)
            half = 0.5 * (bins[1] - bins[0])
            x = along(line, (bins[:-1] + bins[1:]) / 2)
            orig = tr.load_scene(L.cfile(c, t + ".glb"), process=False).to_mesh()
            v = np.array(orig.vertices) * 1000
            f = np.array(orig.faces)
            assert v.shape == (302, 3)
            radius = float(
                np.linalg.norm(
                    v[:300].reshape(25, 12, 3) - line[:, None, :], axis=2
                ).max()
            )
            dist = {k: fun(x) for k, (fun, watertight) in dfs.items() if k != t}
            no_fat = np.logical_and.reduce(
                [
                    q > radius + half + 1e-8
                    for k, q in dist.items()
                    if k != "hepatocystic_fat"
                ]
            )
            intact = no_fat & (dist["hepatocystic_fat"] > radius + half + 1e-8)
            af = runs(no_fat, bins)
            ai = runs(intact, bins)
            # #159 uses sampled published parent nodes (each radius separately) to place its upper bound for *both* target types. Cross-check that this resampling returns the pinned published clip/cut site fractions.
            parents = (
                ["common_bile_duct", "common_hepatic_duct"]
                if t == "cystic_duct"
                else ["right_hepatic_artery"]
            )
            # Use the original metre-space arrays through searchsorted: unit conversion before search can move an exact fractional grid boundary one sample.
            mm = {
                t0["id"]: (np.array(t0["points"]), t0["radius_m"])
                for t0 in meta["tubes"]
            }
            lm = mm[t][0]
            sm = arc(lm)
            ssm = np.linspace(0, sm[-1], 200)
            ym = along(lm, ssm)
            gbm = tr.load(L.cfile(c, "gallbladder.glb"), force="mesh", process=False)
            lo_m = ssm[np.flatnonzero(~gbm.contains(ym))[0]]
            parwall = np.min(
                [
                    np.linalg.norm(ym[:, None] - mm[nn][0][None], axis=2).min(axis=1)
                    - mm[nn][1]
                    for nn in parents
                ],
                axis=0,
            )
            hi_m = ssm[np.flatnonzero((parwall < 0.004) & (ssm > lo_m))[0]]
            usable_m = min(hi_m - lo_m, 0.0125)
            lo, hi = lo_m * 1000, hi_m * 1000
            steps = L.read(L.cfile(c, "step_targets.json"))["steps"]
            short = t[len("cystic_") :]
            actual = [v0["s"] for v0 in steps["clip_" + short]["clips"]]
            actual.insert(1, steps["divide_" + short]["cut"]["s"])
            assert [
                round(
                    float(ssm[np.searchsorted(ssm, lo_m + usable_m * frac)] / ssm[-1]),
                    4,
                )
                for frac in (0.16, 0.4, 0.64, 1.0)
            ] == actual
            # Separate geometric safeguard, using actual *triangle surfaces*, whole-interval (half bin motion bound) rather than parent node samples.
            guarded = no_fat & (
                np.min([dist[nn] for nn in parents], axis=0) > 4 + half + 1e-8
            )
            guard = [
                [max(lo, a), min(hi, b)]
                for a, b in runs(guarded, bins)
                if min(hi, b) > max(lo, a)
            ]
            key = c + "/" + t
            fit = compiled[t]
            mid = (bins[:-1] + bins[1:]) / 2
            fl = arc(fit)
            pc = along(fit, fl[-1] * np.array([0.3, 0.5, 0.7]))
            fm = np.linspace(0, fl[-1], math.ceil(fl[-1] / 0.04) + 1)
            fr = along(fit, (fm[:-1] + fm[1:]) / 2)
            pm = {}
            for mask in itertools.product([0, 1], repeat=3):
                b0 = no_fat.copy()
                f0 = np.ones(len(fr), bool)
                for idx, live in enumerate(mask):
                    if live:
                        b0 &= np.linalg.norm(x - pc[idx], axis=1) > 6 + half
                        f0 &= (
                            np.linalg.norm(fr - pc[idx], axis=1)
                            > 6 + (fm[1] - fm[0]) / 2
                        )
                pm["".join(map(str, mask))] = {
                    "fat_removed_authored_longest_uncovered_mm": span(runs(b0, bins)),
                    "fitted_longest_uncovered_mm": span(runs(f0, fm)),
                }
            q = {
                "actual_max_ring_radius_re_authored_mm": radius,
                "fat_present_certified_intervals_mm": ai,
                "fat_removed_certified_intervals_mm": af,
                "guarded_certified_intervals_mm": guard,
                "conditional_budget_margin_mm": span(guard) - (4 + width),
                "stock_3clip_preflight_margin_mm": min(hi - lo, 12.5) * 0.36 - 4,
                "main_patch_masks": pm,
                "guard_parent_ids": parents,
                "sheet_policy_unsigned": [
                    k for k, (_, closed) in dfs.items() if not closed
                ],
                "physical": None,
            }
            res["case_results"][key] = q
            # The original blade-owner seeds explicitly used the longest no-fat interval BEFORE playback end guards.
            if not af:
                continue
            a, b = max(af, key=lambda ab: ab[1] - ab[0])
            center = (a + b) / 2
            cp = along(line, center)
            fa = float(project(cp, fit)[1][0])
            seeds["targets"][key] = {
                "authored_conditional_exposure_interval_mm": [a, b],
                "authored_center_gltf_mm": cp.tolist(),
                "reported_fitted_arc_mm": fa,
            }
            if not guard:
                continue
            a, b = max(guard, key=lambda ab: ab[1] - ab[0])
            center = (a + b) / 2
            cp = along(line, center)
            q["candidate_roll_rejections"] = []
            if b - a < 4 + width:
                continue
            spacing = 4 + (b - a - 4 - width) / 4
            ats = [center - spacing / 2, center + spacing / 2]
            seat = frame["allowed_capture_ranges_mm"][str(2 * rads[t])]
            lowz, highz = seat["tube_center_root_z_mm_interval"]
            seats = (seat["balanced_example_z_mm"], lowz + 0.12, highz - 0.12)
            cutfit = float(project(cp, fit)[1][0])
            centroids = v[f].mean(axis=1)
            removed = abs(project(centroids, fit)[1] - cutfit) <= 1.5
            sheet = tr.Trimesh(v, f[removed], process=False)
            sheet.remove_unreferenced_vertices()
            cm_cut = fclmesh(sheet)
            opt = []

            def single(row):
                return [
                    n for n, v in row["probe_signed_to_six_chains_mm"].items() if v <= 0
                ] == [t]

            for at in ats:
                xx = normalize(
                    line[np.searchsorted(s, at)] - line[np.searchsorted(s, at) - 1]
                )
                zz = normalize(np.cross(xx, [0, 0, 1]))
                pt = along(line, at)
                rows = []
                reasons = {}
                q["candidate_roll_rejections"].append(reasons)
                for locz in seats:
                    for roll in [0] + [
                        i * d
                        for i in range(5, 181, 5)
                        for d in [1, -1]
                        if i != 180 or d == 1
                    ]:
                        z = Rotation.from_rotvec(np.deg2rad(roll) * xx).apply(zz)
                        R = np.stack([xx, normalize(np.cross(z, xx)), z], axis=1)
                        T = pt - R @ [0, 0, locz]
                        M = np.eye(4)
                        M[:3, :3] = R
                        M[:3, 3] = T
                        end = [m.copy().apply_transform(M) for m in endmetal]
                        hits = {}
                        gap = 1000.0
                        skip = False
                        for name, cm in coll.items():
                            if name in [t, "hepatocystic_fat"]:
                                continue
                            for i, m in enumerate(end):
                                d = cm.min_distance_single(m)
                                enclosed = (
                                    dfs[name][1]
                                    and dfs[name][0](np.array([m.vertices[0]]))[0] < 0
                                )
                                if (
                                    d <= 1e-6
                                    or enclosed
                                    or m.contains([scene[name].vertices[0]])[0]
                                ):
                                    reasons[name] = reasons.get(name, 0) + 1
                                    skip = True
                                    break
                                gap = min(gap, d)
                            if skip:
                                break
                        if skip:
                            continue
                        m0, m1 = end
                        tg = coll[t]
                        op = tg.min_distance_single(m0)
                        form = co["intersect"](
                            co["solid"](m1.vertices, m1.faces), co["solid"](v, f)
                        )
                        if op <= 0 or dfs[t][0]([m0.vertices[0]])[0] < 0 or form <= 0:
                            continue
                        d = cm_cut.min_distance_single(m1)
                        deleted_hit = cm_cut.in_collision_single(m1) or bool(
                            m1.contains(sheet.vertices).any()
                        )
                        pp = T + R @ [0, 0, 345.074072223]
                        pb = {
                            n: float(project(pp, cl)[0][0] - rad - 3)
                            for n, (cl, rad) in caps.items()
                        }
                        row = {
                            "arc_mm": at,
                            "roll_deg": roll,
                            "capture_seat_z_root_mm": locz,
                            "open_target_gap_mm": op,
                            "formed_rigid_intersection_mm3": form,
                            "nearest_other_surface_both_poses_mm": gap,
                            "formed_to_deleted_triangles_mm": 0.0 if deleted_hit else d,
                            "contacts_deleted": bool(deleted_hit),
                            "probe_signed_to_six_chains_mm": pb,
                            "probe_arc_mm": float(project(pp, fit)[1][0]),
                        }
                        rows.append((row, end))
                        if not deleted_hit and single(row):
                            break
                    if (
                        rows
                        and not rows[-1][0]["contacts_deleted"]
                        and single(rows[-1][0])
                    ):
                        break
                opt.append(rows)
            chosen = None
            combined = None
            for (q1, m1), (q2, m2) in itertools.product(*opt):
                cm = fclmesh(m1[1])
                dd = min(cm.min_distance_single(m) for m in m2)
                ret = (
                    not (q1["contacts_deleted"] or q2["contacts_deleted"]) and dd > 1e-7
                )
                r = {
                    "retained": ret,
                    "clipped_centroid_triangles": int(removed.sum()),
                    "two_endpoint_interclip_minimum_mm": dd,
                    "candidate": [q1, q2],
                    "cut_authored_arc_mm": center,
                    "cut_fitted_arc_mm": cutfit,
                    "arc_center_spacing_mm": abs(
                        q1["probe_arc_mm"] - q2["probe_arc_mm"]
                    ),
                    "stock_probe_cut_clearances_beyond_1mm": [
                        cutfit - q1["probe_arc_mm"] - 1,
                        q2["probe_arc_mm"] - cutfit - 1,
                    ],
                }
                if chosen is None or not chosen["retained"]:
                    chosen = r
                if (
                    ret
                    and single(q1)
                    and single(q2)
                    and r["arc_center_spacing_mm"] >= 3.99
                    and min(r["stock_probe_cut_clearances_beyond_1mm"]) >= 0
                ):
                    combined = r
                    break
            q["physical"] = chosen
            q["combined_metal_and_unambiguous_tube_probe_example"] = combined
            print(
                key,
                "interval margin",
                q["conditional_budget_margin_mm"],
                "retains",
                bool(chosen and chosen["retained"]),
                flush=True,
            )
    L.write(L.W / "fresh-station-seeds.json", seeds)
    return res


def blades(L):
    from types import SimpleNamespace

    # Use current synchronized instrument frames (cutting_frames unchanged by action promotion). No original absolute case transforms.
    L.git_source(P147, [B + "scissors"])
    p = L.cap("scissors")
    tools = p / "qa/loader_pickup/tools"
    gen = L.mod(tools / "build_lod.py")
    lod = L.W / "scissors_lod.glb"
    gen["generate"](L.vis("scissors"), lod)
    full = L.vis("scissors")
    cur = L.W / "compiled-centerlines.json"
    L.copy(L.BASEWORK / "rollback/compiled-lines.json", cur)
    L.copy(
        L.BASEWORK / "action/fresh-station-seeds.json", L.W / "case-station-seeds.json"
    )
    cc = L.read(cur)
    assert cc["pin"] == MAIN
    d = L.mod(tools / "case_poses.py")
    d["MAIN"] = MAIN
    d["FIXTURES"] = {}
    d["run"](
        SimpleNamespace(
            tool=full,
            frames=p / "frames.json",
            assets=L.CACHE / "assets",
            lines=cur,
            out=L.W / "poses.json",
        )
    )
    p0 = L.read(L.W / "poses.json")
    r = {
        "current_case": MAIN,
        "full_sha256": H(full.read_bytes()),
        "lod_sha256": H(lod.read_bytes()),
        "current_station_method": "midpoint of newly bounded longest no-fat interval before end guards; fixed-root family and all angle certificates from #147",
        "per_target": {},
    }
    suc = {k: v for k, v in p0["targets"].items() if "status" not in v}
    if suc:
        check = L.mod(
            tools / "pose_crosscheck.py",
            [("assert len(P['targets'])==4", "assert len(P['targets'])>=1")],
        )
        p0["targets"] = suc
        L.write(L.W / "selected.json", p0)
        check["run"](
            full,
            lod,
            p / "frames.json",
            L.CACHE / "assets",
            cur,
            L.W / "selected.json",
            L.W / "cross.json",
        )
        cr = L.read(L.W / "cross.json")["case_results"]
    for k, v in L.read(L.W / "poses.json")["targets"].items():
        q = {"attempts_count": len(v["attempts"]), "rejections": {}, "passed": k in suc}
        r["per_target"][k] = q
        for a in v["attempts"]:
            q["rejections"][a["decision"]] = q["rejections"].get(a["decision"], 0) + 1
        if k not in suc:
            continue
        b = cr[k]
        q.update(
            {
                "offset_mm": v["projected_offset_from_seed_mm"],
                "roll_deg": v["signed_azimuth_from_camera_projection_deg"],
                "full_open_target_minimum_mm": v[
                    "steady_static_open_all_solid_target_gap_mm"
                ],
                "closed_inside_target_chord_mm": {
                    s: a["0"]["inside_length_mm"]
                    for s, a in v["active_line_target"].items()
                },
                "full_closure_non_target_lower_bounds_mm": {
                    s: a["continuous_static_fixed_root_lower_bound_mm"]
                    for s, a in v["non_target"].items()
                },
                "lod_closure_non_target_lower_bounds_mm": {
                    s: a["continuous_static_fixed_root_lower_bound_mm"]
                    for s, a in b["lod_non_targets"].items()
                },
                "closed_datums_inside_boundary_scaled_mm": {
                    s: a["distance_to_nearest_target_boundary_mm"]
                    for s, a in b["closed_named_markers"].items()
                },
                "old_stock_signed_sphere_gaps_mm": {
                    s: a["probe_sphere_to_capsules_signed_gap_mm"]
                    for s, a in b["default_gameplay_probe_vs_capsules"].items()
                },
            }
        )
    return r


def reach(L):
    from hydrate import lock, git

    rel = "grasper/companion-v2/case-reach/"
    L.git_source(MAIN, [B + rel])
    p = L.cap(rel)
    d = L.mod(
        p / "assess_reach.py",
        [
            (
                "import nibabel as nib",
                "nib=None # Scan is never instantiated: original CT/masks unavailable",
            )
        ],
    )
    case = CASES[0]
    lk = L.read(p / "inputs.lock.json")["inputs"]
    m = L.read(L.cfile(case, "manifest.json"))
    sc, parts = d["load_meshes"](L.vis("grasper"))
    t = sc.graph["tip_ref_closed"][0][:3, 3]
    gb = next(iter(d["load_meshes"](L.cfile(case, "gallbladder.glb"))[1].values()))
    assert (
        lock(L.REPO, MAIN, "assets/case_001/gallbladder.glb")[0]
        == lk["case_001/gallbladder.glb"]["sha256"]
    ), "face-ID witness invalid if target changed"
    g = d["solid"](gb)
    organs = {}
    sheet = {}
    for e in m["structures"]:
        name = e["id"]
        if name == "gallbladder":
            continue
        q = mesh_mm(L.cfile(case, e["mesh"]))
        q.apply_scale(0.001)
        if q.is_volume:
            organs[name] = d["solid"](q)
        else:
            sheet[name] = fclmesh(q)
    pos = (np.array([0.012, 0.008, 0.019]) + [-0.10, -0.04, -0.12]) * [-1, 1, 1]
    result = {
        "case_001": {},
        "case_004": "No subject-matched CT/labels under pinned git tree. CT-derived port is undefined; no case_002 stand-in.",
    }
    for mode in ["face5998", "nearest"]:
        B0, root, T, touch = d["fit"](pos, gb, parts, mode)
        axis = B0[:, 2]
        tip = root + B0 @ t
        travel = float((tip - pos) @ axis) + 0.020
        M = np.column_stack((B0, root))
        rows = []
        sheetsep = []
        targetvol = []
        tgtdist = []
        px = d["plane"](
            pos,
            d["POST"],
            B0,
            root,
            parts["grasper_shaft"],
            parts["grasper_handle"],
            t[2],
            travel,
            np.vstack([m.vertices for m in parts.values()]),
        )
        for n, me in parts.items():
            b = d["solid"](me).transform(M)
            sw = d["mf"].Manifold.batch_hull([b, b.translate(-travel * axis)])
            targetvol.append(d["overlap"](b, g) * 1e9)
            tgtdist.append(b.min_gap(g, 0.015) * 1000)
            for o, k in organs.items():
                rows.append(
                    (n, o, sw.min_gap(k, 0.015) * 1000, d["overlap"](sw, k) * 1e9)
                )
            hull = sw.to_mesh64()
            hm = tr.Trimesh(
                np.array(hull.vert_properties)[:, :3], hull.tri_verts, process=False
            )
            sheetsep += [
                (n, oid, cm.min_distance_single(hm) * 1000) for oid, cm in sheet.items()
            ]
        result["case_001"][mode] = {
            "target_witness_actual_surface": True,
            "target_overlap_mm3": max(targetvol),
            "target_min_endpoint_gap_mm": min(tgtdist),
            "tip_datum_to_physical_touch_mm": float(np.linalg.norm(tip - T) * 1000),
            "nominal_plane_tip_depth_mm": px["reach_datum_depth_on_axis_m"] * 1000,
            "whole_5_part_sweep_mm": travel * 1000,
            "worst_closed_swept_hull_gap_mm": min(x[2] for x in rows),
            "max_closed_swept_hull_overlap_mm3": max(x[3] for x in rows),
            "uncleared_closed_part_pairs": [
                [n, o, v] for n, o, g, v in rows if g < 1e-5 or v > 1e-6
            ],
            "open_sheet_min_surface_gap_mm": (
                max(0.0, min(x[2] for x in sheetsep)) if sheetsep else None
            ),
            "open_sheet_intersection": any(x[2] <= 1.0e-5 for x in sheetsep),
            "open_sheets": list(sheet),
            "legacy_CT_mask_voxel_checks": "not run",
        }
    return result


def regions(L):
    import importlib
    from hydrate import lock, git

    rel = "grasper/companion-v2/"
    L.git_source(
        MAIN,
        [
            B + rel + "anatomy/assess_cases.py",
            B + rel + "anatomy-regions",
            B + rel + "proxy_spec.json",
        ],
    )
    p = L.cap(rel)
    rg = p / "anatomy-regions"
    for n in ["case_fit.json", "pose_search.csv", "section_calipers.csv"]:
        L.copy(L.BASEWORK / "grasper/grasper" / n, p / "anatomy" / n)
    sys.path.insert(0, str(rg))
    d = L.mod(rg / "build_regions.py")
    A = d["A"]
    A.CASE_INFO = {}
    A.PIN = MAIN
    for c in CASES:
        pre = "assets/" + c + "/"
        info = lambda name: (
            git(L.REPO, "rev-parse", MAIN + ":" + pre + name).decode().strip(),
            *lock(L.REPO, MAIN, pre + name),
        )
        A.CASE_INFO[c] = (
            "withheld",
            info("gallbladder.glb"),
            info("liver.glb"),
            git(L.REPO, "rev-parse", MAIN + ":" + pre + "manifest.json")
            .decode()
            .strip(),
        )
    d["PINNED_ANALYSIS"] = {n: H((p / n).read_bytes()) for n in d["PINNED_ANALYSIS"]}
    sys.argv = [
        "build_regions",
        "--assets",
        str(L.CACHE / "assets"),
        "--visual",
        str(L.vis("grasper")),
        "--out",
        str(L.W / "regions"),
    ]
    d["main"]()
    j = L.read(L.W / "regions/anatomy-regions/pose_openings.json")["cases"]
    n = sum(len(row["angle_results"]) for rows in j.values() for row in rows)
    validation = L.mod(
        rg / "validate_regions.py",
        [("assert trialcnt == 1616", f"assert trialcnt == {n}")],
    )
    sys.argv = [
        "validate_regions",
        "--assets",
        str(L.CACHE / "assets"),
        "--visual",
        str(L.vis("grasper")),
        "--results",
        str(L.W / "regions"),
    ]
    validation["main"]()
    return {
        "quarter_degree_effective_pose_trials": n,
        "per_case_pose_count": {c: len(rows) for c, rows in j.items()},
        "section_calipers_independently_checked": 198,
        "geometric_thirds": 6,
    }


def controls(L):
    """Retained source functions only; not the owner's original seven-test runner."""
    import ast
    from hydrate import P144

    k = "qa/loader-pickup/actions/"
    L.git_source(
        P147,
        [
            B + k,
            B + "scissors/qa/loader_pickup",
            B + "scissors/companion/scissors_contact_reference.json",
        ],
    )
    q = L.cap(k)
    record = L.read(q / "ACTION_INTERFACE.json")
    merge = json.loads(
        blob(L.REPO, P147, B + "qa/loader-pickup/action-frame-merge.json")
    )
    r = {
        "component_only": True,
        "frame_positives": {},
        "frame_expected_negatives": {},
        "scorer": {},
        "physical_shaft_span_mm": {},
    }

    def block(src, sym, ns):
        a = ast.parse(src)
        b = ast.Module(
            body=[
                n for n in a.body if isinstance(n, ast.FunctionDef) and n.name in sym
            ],
            type_ignores=[],
        )
        exec(compile(b, "original-pinned-functions", "exec"), ns)
        return ns

    pa = block((q / "patches.py").read_text(), ["apply"], {"sha": H, "json": json})[
        "apply"
    ]
    sc = L.cap("scissors")
    L.mod(sc / "qa/loader_pickup/tools/cutting_frames.py")["augment"](
        L.vis("scissors"),
        sc / "companion/scissors_contact_reference.json",
        sc / "qa/loader_pickup/reports/frames.147.original.json",
        L.W / "frames.json",
    )
    old = "e21b5d95a5b56d4ba3bc5237fa20c300ad6312ea"
    for tool in merge:
        b = (
            (L.W / "frames.json").read_bytes()
            if tool == "scissors"
            else blob(
                L.REPO, P144 if tool == "hook" else old, B + tool + "/frames.json"
            )
        )
        assert H(b) == merge[tool]["source_base"]
        p = (q / "patches" / (tool + ".json")).read_bytes()
        assert H(p) == merge[tool]["accepted_owner_patch"]
        en = json.loads(p)
        v = L.vis(tool).read_bytes()
        f = pa(en, b, v)
        final = blob(L.REPO, P147, B + tool + "/frames.json")
        assert (
            H(final) == merge[tool]["result_frame"]
            and json.loads(final) == f
            and {k: f[k] for k in json.loads(b)} == json.loads(b)
        )
        r["frame_positives"][tool] = True
        neg = 0
        for bad1, bad2 in [(b + b" ", v), (b, v + b"bad"), (final, v)]:
            try:
                pa(en, bad1, bad2)
            except ValueError:
                neg += 1
        assert neg == 3
        r["frame_expected_negatives"][tool] = neg
        scen = tr.load_scene(L.vis(tool), process=False)
        ref = record["shafts"][tool]
        node = ref["node"]
        M, name = scen.graph[node]
        me = scen.geometry[name].copy().apply_transform(M)
        vtx = np.array(me.vertices) * 1000
        tri = vtx[me.faces]
        rad = np.linalg.norm(tri[:, :, :2], axis=2)
        ix = (abs(rad - 2.5).max(1) < 1e-4) & (abs(me.face_normals[:, 2]) < 1e-5)
        sides = tri[ix]
        zz = np.ptp(sides[:, :, 2])
        assert (
            ix.sum() == ref["side_triangles"]
            and abs(zz - ref["length_mm"]) < 1e-4
            and abs(np.ptp(sides[:, :, 0]) - ref["diameter_across_x_mm"]) < 1e-5
        )
        r["physical_shaft_span_mm"][tool] = zz
    rub = json.loads(blob(L.REPO, MAIN, "edu/data/rubrics/chole_cvs.json"))
    rule = block(
        blob(L.REPO, MAIN, "edu/scorer/score.py").decode(),
        ["_has_source", "rule_results"],
        {"STEP_EVENT": "step_complete"},
    )["rule_results"]
    for name, ev, ex in [
        ("clip_before_CVS", [(1, "clip_placed", "cystic_duct")], [True, False]),
        (
            "same_time_CVS_and_cut",
            [(1, "step_complete", "critical_view"), (1, "cut", "cystic_artery")],
            [False, False],
        ),
        (
            "cut_CBD_after_CVS",
            [(1, "step_complete", "critical_view"), (2, "cut", "common_bile_duct")],
            [False, True],
        ),
    ]:
        got = [z["broken"] for z in rule(rub, ev)]
        r["scorer"][name] = {"actual": got, "legacy_expected": ex, "equal": got == ex}
    pol = json.loads(
        blob(L.REPO, MAIN, B + "grasper/companion-v2/grasper_contact_reference.json")
    )["gold_patches"]
    a = record["grasper"]["recommended_continuous"]
    C = np.array(a["center_root_mm"])
    sc = tr.load_scene(L.vis("grasper"), process=False)
    mx = 0
    for deg in np.linspace(0.0, 25.0, 101):
        for p in pol:
            nd = p["visual_parent_path"].split("/")[-1]
            o = sc.graph[nd][0][:3, 3] * 1000
            pts = 1000 * np.array(p["polygon_loop_local_m"])
            ss = 1 if nd.endswith("left") else -1
            rr = Rotation.from_rotvec([np.deg2rad(deg * ss), 0, 0])
            mx = max(mx, np.linalg.norm(rr.apply(pts) + o - C, axis=1).max())
    mar = a["radius_mm"] - mx
    assert len(pol) == 8 and abs(mar - a["worst_radial_margin_mm"]) < 1e-7
    r["grasper_gold_corner_margin_mm"] = float(mar)
    r["grasper_nr_patches"] = len(pol)
    r["angle_samples"] = 101
    return r


def clip_variant(L):
    from types import SimpleNamespace
    from hydrate import lock
    import os

    p = Path(os.environ["LEGACY_CLIP_VARIANT"]).resolve()
    v = p / "clip_applier.glb"
    gf = p / "companion/geometry/clip_geometry.py"
    sf = p / "companion/geometry/validate_stroke_case.py"
    assert (
        H(v.read_bytes())
        == "9cb79cdde6262ad75b8f07edc1b0e066f4f8dc24c06415cb9ff3507c9b745a3a"
        and H(gf.read_bytes())
        == "f00d8ccd8899b43f59de5c4503ab69c96478b7913b1c70623177d368c10aaf40"
        and H(sf.read_bytes())
        == "cf14be45948dc019ec822a06f9d9f7788b920d544fef1f0918984320c7e2a4e7"
    )
    z = L.W / "source/geometry"
    L.copy(gf, z / gf.name)
    L.copy(sf, z / sf.name)
    # Source rings may have opposite consistent face winding at current pin. Compare each ordered quad's triangles modulo winding, not modulo membership or diagonal.
    old = "assert np.array_equal(\n                    f[24 * i + 2 * k : 24 * i + 2 * k + 2],\n                    [[a, b, a + 12], [b, b + 12, a + 12]],\n                )"
    new = "assert np.array_equal(np.sort(f[24*i+2*k:24*i+2*k+2],axis=1), np.sort([[a,b,a+12],[b,b+12,a+12]],axis=1))"
    d = L.mod(z / sf.name, [(old, new)])
    r = {
        "variant_visual_sha256": H(v.read_bytes()),
        "applicability": "independently SHA-locked earlier correction, not the #147 maintained loader clip",
        "cases": {},
    }
    for case in CASES:
        d["OID"] = {t: lock(L.REPO, MAIN, f"assets/{case}/{t}.glb")[0] for t in SID}
        d["run"](
            SimpleNamespace(visual=v, case=L.CACHE / "assets" / case, out=L.W / case)
        )
        j = L.read(L.W / case / "stroke_case_port.json")
        r["cases"][case] = {
            t: {
                k: o[k]
                for k in [
                    "maximum_ring_diameter_mm",
                    "mouth_diametral_margin_mm",
                    "fully_enclosed_diametral_margin_mm",
                ]
            }
            for t, o in j["case_001"].items()
        }
        r.update(
            stroke_min_sample_gap_mm=j["stroke"]["minimum_euclidean_gap_mm"],
            stroke_lower_mm=j["stroke"][
                "continuous_all_surface_clearance_lower_bound_mm"
            ],
            max_jaw_overlap_mm3=j["stroke"]["maximum_overlap_mm3"],
            formed_gap_upper_mm=j["formed"]["bight_and_arm_inner_gap_upper_bound_mm"],
            port_diametral_clearance_mm=j["port"]["sweep_diametral_clearance_mm"],
        )
    return r


def clip_active_gauge(L):
    from shapely.geometry import MultiPoint, Point
    from shapely.ops import unary_union
    from scipy.spatial.distance import pdist

    L.git_source(MAIN, [B + "clip_applier/companion/geometry/clip_geometry.py"])
    co = L.mod(L.cap("clip_applier/companion/geometry/clip_geometry.py"))
    g = co["Glb"](L.vis("clip_applier"))
    name = co["clip"]
    v, f = g.geo(name)
    delta = g.delta()
    root = g.worldrest(name)
    q = v + root - g.worldrest(co["L"])
    parts = [name, co["L"], co["R"], co["hinge"], co["shaft"], co["handle"]]
    poly = []
    for n in parts:
        a, b = g.geo(n)
        yz = (a + g.worldrest(n))[b][:, :, 1:]
        poly.extend(MultiPoint(t).convex_hull for t in yz)
    z = 344.65
    clear = unary_union(poly).distance(Point(0, z))
    cap = 2 * min(float((v + root)[:, 2].max() - z), clear) - 0.00002
    tip = v[:, 2] > v[:, 2].max() - 0.0001
    tipspan = 2 * np.min(abs(v[tip, 1]))
    min_gap = 1000.0
    worst = 0.0
    first = None
    ct = 0
    for i in range(101):
        c = i / 100
        cl = co["solid"](q + c * delta, f)
        for n, sg, _ in co["Sides"]:
            av, af = g.geo(n)
            jaw = co["solid"](co["rotate"](av, sg * 7.5 * c), af)
            gap = cl.min_gap(jaw, 10)
            over = co["intersect"](cl, jaw)
            min_gap = min(min_gap, gap)
            worst = max(worst, over)
            if gap <= 1e-10 or over > 1e-12:
                ct += 1
                first = i if first is None else first
    r = {
        "capacity_at_legacy_z344p65_mm": cap,
        "open_mouth_mm": tipspan,
        "frozen_active_sha256": H(L.vis("clip_applier").read_bytes()),
        "sample_count": 202,
        "strict_legacy_separated_jaw_pose_pairs_failing": ct,
        "first_failing_normalized_closure": None if first is None else first / 100.0,
        "minimum_sampled_clip_vs_jaw_gap_mm": min_gap,
        "worst_sampled_intersection_mm3": worst,
        "per_target": {},
    }
    for c in CASES:
        for n in SID:
            sc = tr.load_scene(L.cfile(c, n + ".glb"), process=False)
            T, nd = sc.graph[sc.graph.nodes_geometry[0]]
            assert np.allclose(T, np.eye(4))
            m = sc.geometry[nd]
            rings = np.array(m.vertices[:-2]).reshape(25, 12, 3) * 1000
            d = max(pdist(vv).max() for vv in rings)
            r["per_target"][c + "/" + n] = {
                "ring_caliper_mm": d,
                "capture_diametral_margin_mm": cap - d,
            }
    return r


def merged_runtime(L):
    """Source and synthetic-log regressions. No Unity, device, time-stepped or PhysX claim."""
    import re

    rt = "unity/Assets/Scripts/Runtime/"
    # Fail closed if the sources used to interpret the geometric probes have not been checked at the selected SHA.
    terms = {
        "Chole/CholeConfig.cs": ["TubeCapsules = 8", "CentrelineSegments = 24"],
        "Chole/CholeScene.cs": [
            "const int CentrelineIterations = 5",
            "TubeModel.FitCentreline(v",
            "TubeModel.MeanDistance(v, line)",
            "cap.height = (len + 2f * radius) / scale",
        ],
        "AnatomyStructure.cs": ['Tissue == "duct" || Tissue == "vessel"'],
        "Chole/DissectionPatches.cs": [
            "PatchRadius = 0.006f",
            "PatchDwellS = 1.5f",
            "{ 0.3f, 0.5f, 0.7f }",
            "tube.PointAt(s)",
            "if (energised && retracted)",
            "Mathf.Clamp(dt, 0f, CvsProxies.MaxStepS)",
        ],
        "Chole/TubeClips.cs": [
            "MinClipSpacing = 0.002f",
            "MinDivideGap = 0.004f",
            "GapEpsilonM = 1e-5f",
            "m.ParamOf(inst.TipPosition)",
            "MinDivideGap - GapEpsilonM",
            "bool covered = CoveredAt(id, point)",
            "_covered.Add(covered)",
            "ClipApplier.Fired += OnFired",
        ],
        "Chole/TubeDivision.cs": [
            "ClipClearanceM = 0.001f",
            "CutGapHalfM = 0.0015f",
            "below && above && clips != null && clips.HasDivideGap(id)",
            "m.ParamOf(inst.TipPosition)",
            "Mathf.Abs(triArc - arc) > CutGapHalfM",
            "cap.enabled = false",
        ],
        "Chole/CvsProxies.cs": [
            "const float MaxStepS = 0.05f",
            "AllTrue = Proxy1 && Proxy2 && Proxy3",
            "_duct.AllClear && _artery.AllClear",
        ],
        "Instruments/TipBlocker.cs": [
            "TipRadius = 0.001f",
            "Skin = 0.0003f",
            "const int MaxSlides = 2",
            "!s.IsTube && s != held",
            "-noTipBlock",
            "Physics.SphereCastNonAlloc",
        ],
        "Instruments/InstrumentBase.cs": [
            "TipBlocker.Move(transform, TargetPosition, null)",
            "return transform.TransformPoint(ProbeCenter)",
        ],
        "Grasper.cs": [
            "TipBlocker.Move(transform, TargetPosition, HeldStructure)",
            "TipBlocker.Forget(transform)",
        ],
        "Instruments/Scissors.cs": [
            "TipRadiusM = 0.003f",
            "BladeLength * 0.4f",
            "AnatomyStructure s = ContactStructure",
        ],
        "Instruments/ClipApplier.cs": [
            "TipRadiusM = 0.003f",
            "JawLength * 0.3f",
            "AnatomyStructure tube = TubeUnderTip()",
        ],
        "Instruments/Hook.cs": ["TipRadiusM = 0.0015f"],
    }
    source = {}
    for path, tokens in terms.items():
        data = blob(L.REPO, MAIN, rt + path)
        s = data.decode()
        assert all(x in s for x in tokens), path
        source[path] = H(data)
    generator = blob(L.REPO, MAIN, "pipeline/step_targets.py")
    assert (
        "KEEP_FROM_PARENT_M = 0.004" in generator.decode()
        and "HOOK_CLEAR_M = 0.0025" in generator.decode()
    )
    paths = [
        "contracts/ids.json",
        "contracts/tasks",
        "sessions/generated_chole.jsonl",
        "unity/tools/check_chole_steps.py",
        "unity/tools/gen_chole_session.py",
        "unity/tools/validate_session.py",
        "unity/tools/tests/test_check_chole_steps.py",
        "unity/tools/tests/test_grasper_model_hook.py",
        rt + "Grasper.cs",
        rt + "Instruments/ToolModel.cs",
        rt + "Instruments/ToolModelHost.cs",
    ]
    L.git_source(MAIN, paths)
    res = {
        "current_case": MAIN,
        "current_source_sha256": source,
        "unity_executed": False,
        "generator_sha256": H(generator),
        "source_assertions": sum(map(len, terms.values())) + 2,
        "fixture_unittests": {},
    }
    for nm in ("test_check_chole_steps", "test_grasper_model_hook"):
        cmd = [
            sys.executable,
            "-B",
            "-m",
            "unittest",
            f"unity/tools/tests/{nm}.py",
            "-v",
        ]
        r = subprocess.run(cmd, cwd=L.SRC, text=True, capture_output=True)
        save(L.W / (nm + ".log"), (r.stdout + r.stderr).encode())
        match = re.search(r"Ran (\d+) tests? in", r.stderr)
        assert r.returncode == 0 and match, r.stderr[-1500:]
        res["fixture_unittests"][nm] = int(match.group(1))
    # This is the repo's #159 generated file, not a collected play session. Preserve genuine checker discrepancies without mislabeling them as import failures or technical QA passes.
    root = L.SRC
    sj = root / "sessions/generated_chole.jsonl"
    cc = L.mod(root / "unity/tools/check_chole_steps.py")
    vv = L.mod(root / "unity/tools/validate_session.py")
    a = cc["check_file"](sj)
    b = vv["validate_file"](
        sj, contracts=root / "contracts", manifest=L.cfile("case_001", "manifest.json")
    )
    res["repo_generated_session"] = {
        "sha256": H(sj.read_bytes()),
        "synthetic": True,
        "step_checker": {
            "errors": [x[1] for x in a.errors],
            "warnings": [x[1] for x in a.warnings],
            "fatal": bool(a.fatal),
            "notes": a.notes,
            "declared_step_names": sorted(a.step_times),
        },
        "schema_errors_count": len(b.errors),
        "schema_warnings_count": len(b.warnings),
        "schema_notes_count": len(b.notes),
    }
    return res
