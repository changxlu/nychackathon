"""Replay the four targets in #139 on a specified repository revision; out-of-tree cache. No writes to cases or GitHub. Requires git, .NET 8, numpy, scipy, trimesh, python-fcl."""

import argparse, hashlib, json, subprocess, os, urllib.request, tempfile
from pathlib import Path
import numpy as np, trimesh
from mesh_io import case_geom
from sections import csharp_line, sweep
from fit_replay_shim import CS, MAIN

SHA = lambda b: hashlib.sha256(b).hexdigest()


def git(repo, pin, p):
    return subprocess.check_output(
        ["git", "-C", str(repo), "show", pin + ":" + p], stderr=subprocess.DEVNULL
    )


def get(repo, pin, c, t, cache):
    rel = f"assets/{c}/{t}.glb"
    ptr = git(repo, pin, rel).decode().splitlines()
    assert ptr[0] == "version https://git-lfs.github.com/spec/v1"
    oid = ptr[1].split(":")[1]
    p = cache / oid
    if not p.exists():
        p.write_bytes(
            urllib.request.urlopen(
                f"https://media.githubusercontent.com/media/changxlu/nychackathon/{pin}/{rel}",
                timeout=30,
            ).read()
        )
    b = p.read_bytes()
    assert SHA(b) == oid and len(b) == int(ptr[2].split()[1])
    return p, oid


def go(a):
    base = a.repo
    pin = a.revision
    cache = a.cache
    cache.mkdir(parents=True, exist_ok=True)
    code = git(base, pin, "unity/Assets/Scripts/Runtime/Chole/TubeModel.cs").decode()
    part = code[code.index("public static Vector3[] FitCentreline") :].rsplit(
        "\n    }", 1
    )[0]
    data = {}
    geom = {}
    oids = {}
    actual = {}
    r = {
        "case_commit": pin,
        "fit_file_sha256": SHA(code.encode()),
        "verbatim_fit_method_sha256": SHA(part.encode()),
        "inputs": oids,
        "targets": {},
        "case_geometry": {},
        "solver": "#139 continuous vertex-event sweep of actual triangulated contours over all station fractions, both incident normals and all simultaneous loops. No nearest-loop deletion. Case-space glTF metres; measurements mm.",
    }
    for c in ("case_001", "case_004"):
        for t in ("cystic_duct", "cystic_artery", "gallbladder"):
            key = c + "/" + t
            p, oids[key] = get(base, pin, c, t, cache)
            v, f, M = case_geom(p)
            assert np.allclose(M, np.eye(4))
            data[key] = v.tolist()
            geom[key] = (v * 1000, f)
        try:
            actual[c] = json.loads(git(base, pin, f"assets/{c}/centerlines.json"))
        except subprocess.CalledProcessError:
            actual[c] = None
    with tempfile.TemporaryDirectory() as tmp:
        d = Path(tmp)
        (d / "Program.cs").write_text(CS + part + MAIN)
        (d / "Run.csproj").write_text(
            '<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><TargetFramework>net8.0</TargetFramework><OutputType>Exe</OutputType><RestoreIgnoreFailedSources>true</RestoreIgnoreFailedSources></PropertyGroup></Project>'
        )
        (d / "NuGet.Config").write_text(
            "<configuration><packageSources><clear/></packageSources></configuration>"
        )
        (d / "vertices.json").write_text(json.dumps(data))
        subprocess.run(
            [
                a.dotnet,
                "run",
                "--project",
                str(d / "Run.csproj"),
                "-c",
                "Release",
                "--",
                str(d / "vertices.json"),
                str(d / "out.json"),
            ],
            check=True,
            env={
                **os.environ,
                "DOTNET_CLI_TELEMETRY_OPTOUT": "1",
                "DOTNET_NOLOGO": "1",
            },
        )
        lines = json.loads((d / "out.json").read_text())
        r["dotnet_version"] = subprocess.check_output(
            [a.dotnet, "--version"], text=True
        ).strip()
    for c in ("case_001", "case_004"):
        for sid in ("cystic_duct", "cystic_artery"):
            key = c + "/" + sid
            v, f = geom[key]
            rr = v[:300].reshape(25, 12, 3)
            ac = rr.mean(1)
            rad = np.linalg.norm(rr - ac[:, None, :], axis=2)
            assert v.shape == (302, 3) and f.shape == (600, 3)
            assert np.max(np.linalg.norm(ac[[0, -1]] - v[300:], axis=1)) < 5e-6
            sp = f[(f < 300).all(1)] // 12
            assert (sp.max(1) - sp.min(1) == 1).all() and (
                np.bincount(sp.min(1)) == 24
            ).all()
            g = geom[c + "/gallbladder"][0]
            f4 = csharp_line(v, g, "f4")
            f8 = csharp_line(v, g, "f8")
            cp = np.array(lines[key], dtype="f4").astype("f8") * 1000
            delta = np.linalg.norm(cp - f4, axis=1).max()
            assert delta < 0.00015, (key, delta)
            fam = {
                "authored_ring": ac,
                "runtime_float64": f8,
                "runtime_float32": f4,
                "runtime_verbatim_CSharp": cp,
            }
            o = {
                "ring_radius_range_mm": [float(rad.min()), float(rad.max())],
                "compiled_vs_float32_max_mm": float(delta),
                "families": {},
            }
            if actual[c]:
                e = next(x for x in actual[c]["tubes"] if x["id"] == sid)
                pts = np.array(e["points"]) * 1000
                delta = np.linalg.norm(ac - pts, axis=1).max()
                assert delta < 0.002, (key, delta)
                o["reported_centerline_vs_rings_max_mm"] = float(delta)
                o["published_point_count"] = len(pts)
                fam["published_centerline"] = pts
            for k, curve in fam.items():
                sw = sweep(v, f, curve)
                o["families"][k] = {
                    q: sw[q]
                    for q in (
                        "length_mm",
                        "whole_parameter_range",
                        "evaluated_nonempty_events",
                        "max_feret_mm",
                        "max_centered_radius_mm",
                    )
                }
                o["families"][k].update(
                    {
                        q: {
                            p: sw[q][p]
                            for p in ("s_arc_fraction", "center_gltf_m", "normal_xyz")
                        }
                        for q in ("witness_max_feret", "witness_max_radius")
                    }
                )
            r["targets"][key] = o
            print(
                pin[:7],
                key,
                [
                    (
                        k,
                        round(x["max_feret_mm"], 4),
                        round(x["max_centered_radius_mm"], 4),
                    )
                    for k, x in o["families"].items()
                ],
                flush=True,
            )
        cm = trimesh.collision.CollisionManager()
        v1, f1 = geom[c + "/cystic_duct"]
        v2, f2 = geom[c + "/cystic_artery"]
        cm.add_object("duct", trimesh.Trimesh(v1, f1, process=False))
        dist, ws = cm.min_distance_single(
            trimesh.Trimesh(v2, f2, process=False), return_data=True
        )
        a1 = ws.point("duct")
        b1 = ws.point("__external")
        assert abs(np.linalg.norm(a1 - b1) - dist) < 1e-6
        r["case_geometry"][c] = {
            "wall_mesh_minimum_distance_mm": float(dist),
            "duct_surface_point_case_mm": a1.tolist(),
            "artery_surface_point_case_mm": b1.tolist(),
            "gap_unit_normal_duct_to_artery": ((b1 - a1) / dist).tolist(),
            "duct_triangle": int(ws.index("duct")),
            "artery_triangle": int(ws.index("__external")),
            "scope": "Closest triangle pair. Not a uniform corridor or a collision-free insertion path.",
        }
    a.output.write_text(json.dumps(r, indent=2) + "\n")


if __name__ == "__main__":
    p = argparse.ArgumentParser()
    p.add_argument("--repo", type=Path, required=True)
    p.add_argument("--revision", required=True)
    p.add_argument("--cache", type=Path, required=True)
    p.add_argument("--dotnet", default="dotnet")
    p.add_argument("--output", type=Path, required=True)
    go(p.parse_args())
