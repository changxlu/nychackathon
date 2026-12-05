"""Confirm physical obstruction of the ORIGINAL maximum-error scissors command, not a new score.
Usage: python Tests/divide_witness.py divide-max-frame.json /absolute/pinned/case_001 divide-target-witness.json
Inputs: production Profile output, stock LFS liver.glb and step_targets.json. No asset/report modifications.
Requirements: numpy, trimesh, rtree, scipy. Mesh units are metres, imported glTF -> Unity by reflecting X once.
"""
from pathlib import Path
import argparse, hashlib, json
import numpy as np
import trimesh

PIN = '085ad4827a785312d4a93ff40032489aef0cbb1d'
LIVER_SHA = 'eeda4cdc9df26a3c485a22f612636fc2af199c11313464f3797034189ef010eb'
STEP_SHA = '91ba86a7d82606700c8f9528e02e05356d6b81032883622d5f9803907c12c022'

def main():
    pa = argparse.ArgumentParser(description=__doc__)
    pa.add_argument('profile_frame', type=Path); pa.add_argument('case_folder', type=Path); pa.add_argument('output', type=Path)
    args = pa.parse_args(); frame = json.loads(args.profile_frame.read_text())
    assert (frame['trial'], frame['stage'], frame['mark'], frame['direct_impact_obstacle'], frame['direct_impact_part']) == ('divide_30','dwell','2:cystic_artery','liver',0)
    source = args.case_folder / 'liver.glb'; assert hashlib.sha256(source.read_bytes()).hexdigest() == LIVER_SHA
    targets = args.case_folder / 'step_targets.json'
    assert hashlib.sha256(targets.read_bytes()).hexdigest() == STEP_SHA
    target = np.array(json.loads(targets.read_text())['steps']['divide_artery']['cut']['pos']) * np.array([-1,1,1])
    np.testing.assert_allclose(target, frame['raw_authored_tip_m'], rtol=0, atol=1e-9)
    port = np.array(frame['port_m']); drawn = np.array(frame['accepted_tip_m']); dist = np.linalg.norm(target-port); axis = (target-port)/dist
    assert abs(np.linalg.norm(target-drawn)*1000-frame['tip_error_mm']) < .0001
    mesh = trimesh.load(source, force='mesh', process=False); mesh.apply_transform(np.diag([-1.,1.,1.,1.]))
    assert mesh.is_watertight and mesh.is_winding_consistent and mesh.volume > 0
    loc,_,_=mesh.ray.intersects_location([port],[axis]); along=np.sort((loc-port)@axis)
    # The actual finite 4 mm straight scissors shaft runs from 12 to 312 mm behind the tip.
    radius=.002; distal=.012; proximal=.312; dmin,dmax=dist-proximal,dist-distal
    roots=[float(x) for x in along if max(0.,dmin) < x < dmax];assert len(roots)>=2
    occupied=[]
    for lo,hi in zip(roots,roots[1:]):
        if mesh.contains([port+(.5*(lo+hi))*axis])[0]:occupied.append([lo,hi])
    assert occupied
    # The fixed location was independently picked in the earlier rigid-liver reach audit.
    # Prove THIS single real interior point; this is not an assertion of globally deepest overlap.
    behind=.0909; assert distal+radius < behind < proximal-radius
    s=dist-behind; lam=s/dist; point=port+s*axis; closest,d,tri=trimesh.proximity.closest_point(mesh,[point]); d=float(d[0]);assert mesh.contains([point])[0]
    # A real radius-r ball sits inside the FLAT-ended circular cylinder at the witness; for
    # alternate q, its corresponding center p+lambda*(q-p) can shift at most lambda*|q-target|.
    # Clearance without the skin therefore requires tip error >= (d+r)/lambda IF the ball still
    # lies on the physical shaft throughout the bound. Verify that axial condition at both ends.
    need=(d+radius)/lam; lo=(1-lam)*(dist-need);hi=(1-lam)*(dist+need)
    assert lo>distal+radius and hi<proximal-radius
    # A separate zero-thickness argument is independent even of primitive tessellation or a
    # cross-sectional radius convention; no added radius, skin, or end cap is needed for it.
    center_bound=d/lam
    out=dict(pin=PIN,checks='independent trimesh ray-parity containment and nearest point on actual closed liver GLB; fixed original port',liver_sha256=LIVER_SHA,step_targets_sha256=STEP_SHA,
        trial=frame['trial'],frame=frame['frame'],t_s=frame['seconds'],landmark='steps.divide_artery.cut.pos',world='Unity XYZ, metres; positions below in metres unless suffixed mm',
        direct_impact=f"{frame['direct_impact_obstacle']}:part_{frame['direct_impact_part']} (shaft)",port_m=port.tolist(),full_target_m=target.tolist(),accepted_m=drawn.tolist(),observed_tip_error_mm=frame['tip_error_mm'],
        shaft_centerline_intervals_inside_liver_mm_from_port=(np.array(occupied)*1000).round(6).tolist(),shaft_witness_m=point.tolist(),shaft_witness_mm_from_port=round(s*1000,6),shaft_witness_mm_behind_tip=behind*1000,
        shaft_witness_fraction_from_port=lam,shaft_witness_closest_surface_m=closest[0].tolist(),shaft_witness_surface_triangle=int(tri[0]),shaft_centerline_inside_depth_mm=round(d*1000,6),
        mandated_minimum_tip_miss_centerline_only_mm=round(center_bound*1000,6),nominal_radius_mm=2.,mandated_minimum_tip_miss_nominal_round_shaft_mm=round(need*1000,6),actual_skin_used_in_bounds_mm=0,
        note='Centerline-only bound proves physical blockage independently of capsule, shaft radius or jaw shape. Stronger bound uses a nominal 4 mm round shaft, not a faceted-visual clearance claim. Neither bound is the optimal feasible pose, nor proof the full 66.827 mm is inevitable. Additional offset may reflect the path, other contacts, constrained slide or proxies; do not apportion by subtraction.')
    args.output.write_text(json.dumps(out,indent=2)+'\n')

if __name__=='__main__':main()
