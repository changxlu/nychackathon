#!/usr/bin/env python3
"""Read-only fixed-frame compatibility check, not a simulation. Emits aggregates only."""
import argparse
import json
import re
import sys
from pathlib import Path

import fcl
import numpy as np
from trimesh.ray.ray_triangle import RayMeshIntersector

sys.path.insert(0, str(Path(__file__).resolve().parent / 'case_fit'))
from geometry import GLB, MAIN as FROZEN, SCISS as PICKUP, Inputs, Tool, bvh, dig, require

PIN = '1700ff77d10cd025c5e011f119fcd4ad8723bd7e'
AUDIT = '348a2c631af69f92e0ec39bf9e8cf0a7a0369807'
Q = 'assets/instruments/qa/current-case-contact'
RT = 'unity/Assets/Scripts/Runtime/'
CASES = ('case_001', 'case_004')
WALLS = ('liver', 'gallbladder', 'duodenum')


def const_mm(source, name):
    result = re.findall(r'\bconst float ' + name + r' = (\d+(?:\.\d+)?)f;', source)
    require(len(result) == 1, 'constant missing/ambiguous: ' + name)
    return 1000 * float(result[0])


def sides(vertices, faces):
    """Start points of the actual longitudinal side edges, distal to proximal, in tip coordinates."""
    edges = np.unique(np.sort(np.concatenate([faces[:, [0, 1]], faces[:, [1, 2]], faces[:, [2, 0]]]), axis=1), axis=0)
    starts = []
    zmin, zmax = min(vertices[:, 2]), max(vertices[:, 2])
    for a, b in vertices[edges]:
        if abs(abs(a[2]-b[2]) - (zmax-zmin)) < 1e-7 and np.linalg.norm(a[:2]-b[:2]) < 1e-7:
            starts.append(a if a[2] > b[2] else b)
    return np.unique(starts, axis=0)


def evaluate(repo, cache):
    inp = Inputs(repo, cache)
    data = json.loads(inp.blob(AUDIT, Q + '/case_fit/hook_links.json'))
    require(data['main_commit'] == FROZEN, 'wrong chain freeze')
    hook = Tool('hook', inp)  # verifies full visual against donor AND pickup, eligible patch and active rim
    spec = inp.j(PICKUP, 'assets/instruments/hook/tool.json')
    mesh_bytes, _, _ = inp.visual('hook')
    require(dig(mesh_bytes) == data['canonical_hook_sha256'] and spec['distal_axis'] == [0, 0, 1], 'wrong visual/axis')
    require(np.allclose(GLB(mesh_bytes).off[spec['tip_node']], hook.anchor, rtol=0, atol=1e-7), 'wrong tip registration')
    _, _, offset, vertices, faces, _ = next(p for p in hook.parts if p[0] == 'hook_shaft')
    v = vertices + offset - hook.anchor
    starts = sides(v, faces)
    require(len(starts) == 48, 'unexpected shaft topology')
    shaft = bvh(v, faces)
    full = hook.pose(0)[0]
    src = inp.blob(PIN, RT + 'Instruments/TipBlocker.cs').decode()
    rod = const_mm(inp.blob(PIN, RT + 'Instruments/Hook.cs').decode(), 'RodLength')
    r, give, length = [const_mm(src, k) for k in ('ShaftRadius', 'ShaftGiveM', 'ShaftCheckLength')]
    # ShaftBlocker: centre-line near ends; far end is additionally truncated at the actual pivot.
    near_prop, near_anatomy, max_far = rod + r, rod + give + r, rod + length
    shaft_near, shaft_far = -np.max(v[:, 2]), -np.min(v[:, 2])
    radial = np.max(np.linalg.norm(starts[:, :2], axis=1))
    require(shaft_near < 100 < min(shaft_far, max_far) and near_anatomy < 100, 'no common interior section')
    keys = {(a, b) for a in CASES for b in ('front', 'back')}
    require(len(data['chains']) == 4 and {(c['case'], c['face']) for c in data['chains']} == keys, 'chain set mismatch')
    counts = []
    for case in CASES:
        walls, rays = {}, None
        for name in WALLS:
            p = f'assets/{case}/{name}.glb'
            require(inp.blob(PIN, p) == inp.blob(FROZEN, p), 'changed wall: ' + p)
            mesh = inp.mesh(case, name + '.glb')  # validates actual SHA-256 and size against identical LFS pointer
            walls[name] = bvh(mesh.vertices, mesh.faces)
            if name == 'liver':
                rays = RayMeshIntersector(mesh)
        path = f'assets/{case}/step_targets.json'
        sweep = inp.j(PIN, path)['steps']['clear_triangle']['sweep']
        require(sweep == inp.j(FROZEN, path)['steps']['clear_triangle']['sweep'], 'changed authored sweep')
        for chain in (c for c in data['chains'] if c['case'] == case):
            face = chain['face']
            require(len(sweep) == 6 and [s['s'] for s in sweep] == chain['start_to_end_station_order'], 'station order')
            P = 1000 * np.asarray([s[face] for s in sweep], dtype=float)
            R = np.asarray(chain['axes_root_to_case_columns'], dtype=float).T
            require(np.allclose(R.T @ R, np.eye(3), atol=1e-8, rtol=0) and abs(np.linalg.det(R)-1) < 1e-8, 'bad frame')
            z = R[:, 2] / np.linalg.norm(R[:, 2])
            delta = np.diff(P, axis=0)
            sep = np.linalg.norm(np.cross(delta, z), axis=1)  # spacing of the parallel endpoint shaft axes
            require(np.allclose(sep, np.linalg.norm(delta - np.outer(delta @ z, z), axis=1), atol=1e-9), 'axis projection mismatch')
            hits = {w: 0 for w in WALLS}
            depths = []
            for pt in P:
                pose = fcl.Transform(R, pt)
                full.setTransform(pose)
                shaft.setTransform(pose)
                for w, obstacle in walls.items():
                    # For liver test only shaft mesh; for the other two test the entire canonical visual.
                    hits[w] += int(fcl.collide(shaft if w == 'liver' else full, obstacle, fcl.CollisionRequest(), fcl.CollisionResult()) > 0)
                # Independent witness: a triangle hit ON a finite visual shaft edge, not a proxy or an end cap.
                xyz, _, _ = rays.intersects_location(starts @ R.T + pt, np.tile(-z, (len(starts), 1)))
                d = (pt - xyz) @ z
                d = d[(d > shaft_near + 1e-4) & (d < shaft_far - 1e-4)]
                if len(d):
                    depths.append(float(min(d)))  # nearest witnessed edge crossing, not first volumetric contact
            counts.append(dict(case=case, face=face, nonaxial_links=int(sum(sep > 1e-4)),
                axis_spacing_mm=[round(float(min(sep)), 4), round(float(max(sep)), 4)],
                rest_surface_hits=hits, liver_edge_witnesses=len(depths),
                nearest_witness_depth_range_mm=[round(min(depths), 3), round(max(depths), 3)] if depths else []))
    return dict(pin=PIN, chains=counts, hook_mm=dict(prop_start=near_prop, anatomy_start=near_anatomy,
        max_end_centre=max_far, max_end_cap=max_far+r, visual_shaft_depth=[round(shaft_near, 3), round(shaft_far, 3)],
        radial_excess_at_common_section=round(radial-r, 3), proximal_length_beyond_even_max_cap=round(shaft_far-max_far-r, 3)))


if __name__ == '__main__':
    p = argparse.ArgumentParser(description=__doc__)
    p.add_argument('--repo', required=True, type=Path, help='Git object store with the five immutable revisions')
    p.add_argument('--cache', required=True, type=Path, help='private input root containing assets/ (no writes)')
    a = p.parse_args()
    print(json.dumps(evaluate(a.repo, a.cache), indent=2, sort_keys=True))
