#!/usr/bin/env python3
"""Inspect real delivered GLB vertices/TRS and call unchanged ToolSpec.Discover. No Unity, patient files or network."""

import argparse, itertools, json, math, os, shutil, struct, subprocess, tempfile, zipfile
from pathlib import Path
import numpy as np
from scipy.spatial.transform import Rotation
import trimesh
from capture import HERE, LOCK, capture, read_pin
from build import ROLES, SHA
from mesh import name

if not __debug__:
    raise RuntimeError("Run without -O; assertions are test gates")
OLD = {
    "grasper_L": "742323c70b0350ac61045e561854599f7ca0724a432688e70e6b00025bbc195e",
    "grasper_R": "742323c70b0350ac61045e561854599f7ca0724a432688e70e6b00025bbc195e",
    "hook": "7b47ea4c072eca259ae7d6bf1fef5c3a02a370ef9d04b8638804702bb410ee85",
    "clip_applier": "6ed9b86e047492de38d3901625a9043c4a4ba42d2048b1a3837dc920f155acfa",
    "scissors": "cb07db253de5092560ab8da08990a166f0a64d0ca382c1f09224e939a725f6c1",
}
REACH = {
    "liver_retractor": 0.373,
    "retrieval_bag": 0.350,
    "suction_irrigator": 0.330,
    "scope": 0.312,
}
TOL = 3e-7


def near(x, y, tol=TOL):
    np.testing.assert_allclose(x, y, rtol=0, atol=tol)


def trs(t, q, s):
    a = np.eye(4)
    a[:3, :3] = Rotation.from_quat(q).as_matrix() @ np.diag(s)
    a[:3, 3] = t
    return a


def inspect(tool, b, frames, spec, stock):
    jl = struct.unpack_from("<I", b, 12)[0]
    g = json.loads(b[20 : 20 + jl])
    buf = b[28 + jl :]
    assert (
        b[:4] == b"glTF"
        and g["scene"] == 0
        and len(buf) == g["buffers"][0]["byteLength"]
    )
    assert (
        "cameras" not in g
        and "skins" not in g
        and "images" not in g
        and all("uri" not in x for x in g["buffers"])
    )
    report = {}
    R = np.diag([-1.0, 1.0, 1.0, 1.0])
    checked = 0

    def acc(i):
        a = g["accessors"][i]
        v = g["bufferViews"][a["bufferView"]]
        dtype = {5123: "<u2", 5126: "<f4"}[a["componentType"]]
        k = {"SCALAR": 1, "VEC3": 3}[a["type"]]
        return np.frombuffer(
            buf,
            dtype=dtype,
            count=a["count"] * k,
            offset=v.get("byteOffset", 0) + a.get("byteOffset", 0),
        ).reshape(-1, k)

    assert [s["name"] for s in g["scenes"]] == frames["scene_poses"] == list(stock)
    for nth, scene in enumerate(g["scenes"]):
        tag = scene["name"]
        prefix = tool + "_" if not nth else tool + "_" + tag + "_"
        nodes = {}
        vertices = {}
        trinum = 0
        corner_cloud = []
        expected = {}

        def source(d, prev):
            m = prev @ trs(d["t"], d["q"], d["s"])
            expected[prefix + name(d["name"])] = (R @ m @ R, d)
            for child in d["children"]:
                source(child, m)

        shift = np.eye(4)
        shift[2, 3] = REACH[tool]
        for d in stock[tag]["root"]["children"]:
            source(d, shift)

        def walk(i, mat):
            nonlocal trinum, checked
            n = g["nodes"][i]
            q = n.get("rotation", [0, 0, 0, 1])
            s = n.get("scale", [1, 1, 1])
            near(np.linalg.norm(q), 1)
            assert min(s) > 0
            if nth == 0:
                near(s, [1, 1, 1])
            mat = mat @ trs(n.get("translation", [0, 0, 0]), q, s)
            k = n["name"]
            assert k not in nodes
            nodes[k] = mat
            if k in expected:
                shape_scale = (
                    expected[k][1]["s"] if expected[k][1]["shape"] else [1, 1, 1]
                )
                near(mat @ np.diag([*shape_scale, 1]), expected[k][0])
                checked += 1
            if "mesh" in n:
                part = expected[k][1]
                assert part["shape"]
                pr = g["meshes"][n["mesh"]]["primitives"][0]
                p = acc(pr["attributes"]["POSITION"])
                nn = acc(pr["attributes"]["NORMAL"])
                tri = acc(pr["indices"]).reshape(-1, 3)
                assert np.isfinite(p).all() and tri.max() < len(p)
                near(np.linalg.norm(nn, axis=1), 1)
                a, b_, c = p[tri[:, 0]], p[tri[:, 1]], p[tri[:, 2]]
                normals = np.cross(b_ - a, c - a)
                assert np.all((normals * nn[tri].sum(axis=1)).sum(axis=1) > 0)
                m = trimesh.Trimesh(vertices=p, faces=tri, process=True)
                assert m.is_watertight and m.is_winding_consistent and m.volume > 0
                half = np.array([0.5, 1.0 if part["shape"] == "Cylinder" else 0.5, 0.5])
                half = half * np.array(part["s"])
                near(p.min(axis=0), -half)
                near(p.max(axis=0), half)
                material = g["materials"][pr["material"]]
                near(material["pbrMetallicRoughness"]["baseColorFactor"], part["color"])
                assert material.get("alphaMode", "OPAQUE") == (
                    "BLEND" if part["color"][3] < 1 else "OPAQUE"
                )
                verts = p @ mat[:3, :3].T + mat[:3, 3]
                vertices[k] = verts
                trinum += len(tri)
                corners = np.array(list(itertools.product(*zip(-half, half))))
                corner_cloud.extend(corners @ mat[:3, :3].T + mat[:3, 3])
            for j in n.get("children", []):
                walk(j, mat)

        assert len(scene["nodes"]) == 1
        walk(scene["nodes"][0], np.eye(4))
        near(nodes[prefix + "root"], np.eye(4))
        near(nodes[prefix + "tip"], shift)
        markers = {prefix + "root", prefix + "tip"} | (
            {prefix + "optical_axis"} if tool == "scope" else set()
        )
        assert set(nodes) == set(expected) | markers
        allp = np.vstack(list(vertices.values()))
        bb = np.array([allp.min(axis=0), allp.max(axis=0)])
        bounds = np.array(corner_cloud)
        assert (
            0.01 < np.ptp(bounds, axis=0).max() < 1.5
            and bounds[:, 2].max() - REACH[tool] < 0.005
        )
        assert 0 < trinum <= 9008
        if tool == "liver_retractor":
            for j, deg in enumerate([45, 22.5, 0, -22.5, -45]):
                piv = nodes[prefix + "blade_pivot_" + str(j)]
                near(piv[:3, 3], [0, (j - 2) * 0.001, 0.308])
                near(
                    piv[:3, :3],
                    Rotation.from_euler(
                        "y", deg if tag == "fanned" else 0, degrees=True
                    ).as_matrix(),
                )
                near(frames["hinge"]["leaf_pivots"][j]["pivot_m"], piv[:3, 3])
                near(frames["hinge"]["leaf_pivots"][j]["open_deg"], deg)
            angles = {j["node"]: j["open_deg"] for j in spec["jaws"]}
            assert angles == {
                tool + "_blade_pivot_" + str(j): deg
                for j, deg in enumerate([45, 22.5, 0, -22.5, -45])
                if deg
            }
            assert all(
                j["axis"] == [0, 1, 0] and j["closed_deg"] == 0 for j in spec["jaws"]
            )
            if tag == "fanned":
                assert 0.093 < np.ptp(allp[:, 0]) < 0.095
        elif tool == "scope":
            axis = nodes[prefix + "optical_axis"][:3, 2]
            lens = nodes[prefix + "bevel_face"][:3, 1]
            near(axis, [0, -0.5, math.sqrt(0.75)])
            near(axis, lens / np.linalg.norm(lens))
            near(frames["optical_frame"]["view_direction"], axis)
            near(nodes[prefix + "optical_axis"][:3, 3], [0, 0, 0.312])
            near(nodes[prefix + "light_post"][:3, 3], [0, 0.014, 0.040])
            assert "camera" not in g
        elif tool == "suction_irrigator":
            holes = [m for k, m in nodes.items() if k.startswith(prefix + "side_hole_")]
            assert len(holes) == 8
            near(sorted(m[2, 3] for m in holes), [0.323] * 4 + [0.327] * 4)
            near([np.linalg.norm(m[:2, 3]) for m in holes], [0.0025] * 8)
            near(bb[1, 2], 0.33005)
        else:
            assert (prefix + "stowed_tube" in nodes) == (tag == "stowed")
            assert (prefix + "bag_body" in nodes) == (tag != "stowed")
            if tag != "stowed":
                ring = nodes[prefix + "ring_root"]
                near(ring[:3, 3], frames["deployed_mouth"]["center_m"])
                near(ring[0, 0], 1 if tag == "open" else 0.15)
                near(nodes[prefix + "bag_root"][0, 0], 1 if tag == "open" else 0.5)
                near(bb[0, 1], -0.060)
                assert (
                    len([k for k in nodes if k.startswith(prefix + "ring_seg_")]) == 16
                )
        if tool != "liver_retractor":
            assert spec["jaws"] == [] and frames["hinge"] is None
        near(frames["tip"]["position_m"], shift[:3, 3])
        assert (
            frames["controller_grip"] is frames["patient_port_or_world_mount"] is None
        )
        report[tag] = {
            "mesh_instances": len(vertices),
            "triangles": trinum,
            "bounds_m": bb.round(7).tolist(),
            "stock_bounds_tip_overhang_mm": round(
                float((bounds[:, 2].max() - REACH[tool]) * 1000), 4
            ),
        }
    return {"scenes": report, "source_node_instances_checked": checked}


def scanner(repo, tmp):
    prj = tmp / "scan"
    prj.mkdir()
    shutil.copy(HERE / "Scan.cs", prj)
    for filename in [
        "Ids.cs",
        "ToolSpec.cs",
        "SessionRecording.cs",
        "TelemetryLines.cs",
    ]:
        p = next(s for s in LOCK["sha256"] if s.endswith("/" + filename))
        (prj / filename).write_bytes(read_pin(repo, p))
    (prj / "Scan.csproj").write_text(
        '<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><TargetFramework>net8.0</TargetFramework><OutputType>Exe</OutputType></PropertyGroup></Project>'
    )
    (prj / "NuGet.Config").write_text(
        "<configuration><packageSources><clear/></packageSources></configuration>"
    )
    net = os.environ.get("DOTNET", "dotnet")
    subprocess.run([net, "build", "-nologo", "-v:q"], cwd=prj, check=True)
    return lambda folder: json.loads(
        subprocess.check_output(
            [net, str(prj / "bin/Debug/net8.0/Scan.dll"), str(folder)]
        )
    )


def require_rows(result, ids, shas):
    assert not result["problems"], result
    assert all("no tool GLB here yet" in n for n in result["notes"]), result
    rows = result["rows"]
    assert len(rows) == len(ids) and {r["id"] for r in rows} == set(ids), result
    for r in rows:
        t = r["id"]
        assert r["binary"] and not r["inferred"] and r["sha"] == shas[t], r
        if t in ROLES:
            assert (
                r["path"] == t + "/" + t + ".glb"
                and r["tip"] == t + "_tip"
                and not r["proxies"]
                and r["jaws"] == (4 if t == "liver_retractor" else 0)
            ), r
    return sorted(ids)


def verify(archive, old_archive=None, stock_tree=None):
    repo = HERE.parents[2]
    for source in LOCK["sha256"]:
        read_pin(repo, source)
    contract = json.loads(read_pin(repo, "contracts/ids.json"))
    assert set(contract["tools"]) == set(ROLES) | set(OLD)
    caps = capture(repo)
    locks = json.loads((HERE / "payload.json").read_text())
    data = archive.read_bytes()
    assert SHA(data) == locks["zip_sha256"]
    expected = {
        f"{role}/{t}/{member}"
        for t, (role, _) in ROLES.items()
        for member in (t + ".glb", "frames.json", "tool.json")
    }
    report = {}
    shas = {}
    with tempfile.TemporaryDirectory() as tmp0:
        tmp = Path(tmp0)
        kit = tmp / "kit"
        kit.mkdir()
        with zipfile.ZipFile(archive) as z:
            assert (
                len(z.namelist()) == len(expected)
                and set(z.namelist()) == set(locks["members"]) == expected
            )
            for member in sorted(expected):
                b = z.read(member)
                assert SHA(b) == locks["members"][member]
                p = kit / member
                p.parent.mkdir(parents=True, exist_ok=True)
                p.write_bytes(b)
        for t, (role, cls) in ROLES.items():
            d = kit / role / t
            p = d / (t + ".glb")
            f = json.loads((d / "frames.json").read_text())
            s = json.loads((d / "tool.json").read_text())
            shas[t] = SHA(p.read_bytes())
            assert (
                f["visual_sha256"] == shas[t]
                and f["role"] == role
                and s["tool_ids"] == [t]
                and f["tool_id"] == t
            )
            src = next(k for k in LOCK["sha256"] if k.endswith("/" + cls + ".cs"))
            assert (
                f["source_sha256"] == LOCK["sha256"][src]
                and s["source"]
                == f["source"]
                == LOCK["repository"] + "/blob/" + LOCK["commit"] + "/" + src
            )
            report[t] = inspect(t, p.read_bytes(), f, s, caps[t])
        scan = scanner(repo, tmp)
        scopes = {}
        scopes["kit_root"] = require_rows(scan(kit), [], {})
        for role in sorted({r for r, _ in ROLES.values()}):
            scopes[role] = require_rows(
                scan(kit / role), [k for k, (r, _) in ROLES.items() if r == role], shas
            )
        if stock_tree:
            r = scan(stock_tree)
            assert (
                not r["problems"]
                and {x["id"] for x in r["rows"]} == {"grasper_L", "grasper_R"}
                and all(x["inferred"] for x in r["rows"])
            )
            scopes["separate_cutoff_stock"] = sorted(x["id"] for x in r["rows"])
        if old_archive:
            assert (
                SHA(old_archive.read_bytes())
                == "053d0c1d865d28b5ab5535753def926250b2784b99ec0eed69fd7cea8e45abb5"
            )
            isolated = tmp / "legacy"
            isolated.mkdir()
            with zipfile.ZipFile(old_archive) as z:
                prefix = "DextraPractice/PracticeData/instruments/"
                for p in z.namelist():
                    if p.startswith(prefix) and not p.endswith("/"):
                        dest = isolated / p[len(prefix) :]
                        dest.parent.mkdir(parents=True, exist_ok=True)
                        dest.write_bytes(z.read(p))
            before = scan(isolated)
            require_rows(before, OLD, OLD)
            for t, (role, _) in ROLES.items():
                shutil.copytree(kit / role / t, isolated / t)
            after = scan(isolated)
            scopes["combined_temp_only"] = require_rows(
                after, {**OLD, **shas}, {**OLD, **shas}
            )
            assert before["rows"] == [r for r in after["rows"] if r["id"] in OLD]
        # Adversarial controls: a bare legacy-ID filename is inferred even in an unrelated immediate folder;
        # an explicitly misattributed payload or duplicate claimant must not pass our isolated-catalog gate.
        eligible = tmp / "negative"
        shutil.copytree(kit / "handheld", eligible)
        bait = eligible / "x"
        bait.mkdir()
        shutil.copy(
            eligible / "suction_irrigator/suction_irrigator.glb", bait / "hook.glb"
        )
        bad = scan(eligible)
        assert any(r["id"] == "hook" and r["inferred"] for r in bad["rows"])
        ids = ["retrieval_bag", "suction_irrigator"]

        def rejects(r):
            try:
                require_rows(r, ids, shas)
            except AssertionError:
                return
            raise RuntimeError("unsafe candidate was accepted")

        rejects(bad)
        shutil.rmtree(bait)
        p = eligible / "suction_irrigator/tool.json"
        orig = p.read_text()
        s = json.loads(orig)
        s["tool_ids"] = ["hook"]
        p.write_text(json.dumps(s))
        rejects(scan(eligible))
        p.write_text(orig)
        shutil.copytree(eligible / "suction_irrigator", bait)
        dup = scan(eligible)
        assert dup["problems"]
        rejects(dup)
    return {
        "schema_version": 1,
        "zip_sha256": SHA(data),
        "size_bytes": len(data),
        "geometry": report,
        "stock_discovery": scopes,
        "negative_controls": [
            "inferred legacy ID",
            "explicit wrong ID",
            "duplicate ID",
        ],
        "native_unity": "not run",
    }


if __name__ == "__main__":
    p = argparse.ArgumentParser(description=__doc__)
    p.add_argument("zip", type=Path)
    p.add_argument("--old-archive", type=Path)
    p.add_argument("--stock-tree", type=Path)
    p.add_argument("--report", type=Path)
    a = p.parse_args()
    r = verify(a.zip, a.old_archive, a.stock_tree)
    text = json.dumps(r, indent=2) + "\n"
    print(text)
    if a.report:
        a.report.write_text(text)
