#!/usr/bin/env python3
"""Rigid distal-marker slab experiment (all calculations in mm and mm²).

Run from an extracted companion with Python 3.10+, numpy, trimesh, shapely and
matplotlib. Path defaults are relative to this script. See README.md for units,
assumptions, provenance, result interpretation and an optional visual check.
"""
import argparse
import csv
import hashlib
import json
import math
from pathlib import Path

import numpy as np
import trimesh
from shapely.geometry import box, LineString, MultiPoint, Polygon
from shapely.ops import unary_union

HERE = Path(__file__).resolve().parent
SPEC_SHA = 'f7b817fd1e6a50afe4c1491ca745aa86903bd6cda23797a3f9ad4570fd984687'
V1_GLB_SHA = 'ccad231e768c9da0b2e1dba2c6d625375395a2e9e831d692ade29e8f4dd8eb7e'
JAW_ARRAY_SHA = '5eb8be4f43dc68729f5edb4aa01e4bd0cd9ed3191a6c97bf0ff2bdcc656ee279'
VIS_SHA = '742323c70b0350ac61045e561854599f7ca0724a432688e70e6b00025bbc195e'
WIDTH, DEPTH = 6.0, 3.0
LENGTH_QA, AREA_QA = 1e-8, 5e-6  # mm, mm²; numeric comparisons only, not physical contact


def require(condition, message):
    if not condition:
        raise ValueError(message)


def sha(path):
    return hashlib.sha256(Path(path).read_bytes()).hexdigest()


def data_for(scene, name):
    mat, geo = scene.graph[name]
    return mat, scene.geometry[geo]


def jaw_hash(scene):
    """Frozen fingerprint of 10 moving proxy hull node names + local vertices/faces."""
    h = hashlib.sha256()
    ns = sorted(n for n in scene.graph.nodes_geometry if n.startswith(('px_left_', 'px_right_')))
    require(len(ns) == 10, 'Expected ten moving proxy solids')
    for n in ns:
        _, m = data_for(scene, n)
        h.update(n.encode('utf8') + b'\0')
        h.update(np.asarray(m.vertices, dtype='<f4').tobytes(order='C'))
        h.update(np.asarray(m.faces, dtype='<u4').tobytes(order='C'))
    return h.hexdigest()


def clip(poly, axis, boundary, keep_greater):
    """Sutherland–Hodgman clip of a convex vertex loop; works in 2D or 3D."""
    if len(poly) == 0:
        return poly
    res = []
    prev = poly[-1]
    a = (prev[axis]-boundary) * (1 if keep_greater else -1)
    for cur in poly:
        b = (cur[axis]-boundary) * (1 if keep_greater else -1)
        if (a >= 0) != (b >= 0):
            u = prev + (a / (a-b)) * (cur-prev)
            u[axis] = boundary
            res.append(u)
        if b >= 0:
            res.append(cur)
        prev, a = cur, b
    return np.asarray(res, dtype=float).reshape(-1, poly.shape[1])


def rect_clip(poly, xlim, zlim, zaxis=1):
    for axis, val, greater in ((0,xlim[0],True), (0,xlim[1],False),
                               (zaxis,zlim[0],True), (zaxis,zlim[1],False)):
        poly = clip(poly, axis, val, greater)
    return poly


def area(poly):
    if len(poly) < 3:
        return 0.
    a = poly - poly[0]  # shifted shoelace integral, jaw-patch plane
    return abs(float(np.sum(a[:,0]*np.roll(a[:,1],-1) - a[:,1]*np.roll(a[:,0],-1)) / 2))


def pose(p, side, sin, cos):
    # side=-1: left opens down, positive glTF rotation; +1: right opens up.
    x, y, z = np.moveaxis(p, -1, 0)
    return np.stack((x, cos*y + side*sin*z, -side*sin*y + cos*z), axis=-1)


def section_line(p, z, hw):
    """Convex polygon intersect horizontal local-z station; exact branch on vertex case."""
    xs = []
    for a,b in zip(p,np.roll(p,-1,axis=0)):
        if a[1] == z:
            xs.append(a[0])
        if (a[1] < z < b[1]) or (b[1] < z < a[1]):
            xs.append(a[0]+(b[0]-a[0])*(z-a[1])/(b[1]-a[1]))
    if not xs or min(xs)>hw or max(xs)<-hw:
        return None
    return [max(-hw,min(xs)), min(hw,max(xs))]


def area_check(a, b, where):
    require(abs(a-b) <= AREA_QA, f'{where}: area mismatch {a} vs {b} mm²')
    return abs(a-b)


def solid_checks(scene, sin, cos, z0, t, hinge_in_root):
    """Pose real triangles, crop to 6 x 3 mm finite slab footprint, then test Y.

    An affine distance reaches its extrema on the clipped polygon vertices.
    Also bound the radius of triangles violating the jaw's inner half-space (if
    any): a piece close to the hinge cannot reach the slab at *any* angle.
    """
    out = []
    for name in sorted(scene.graph.nodes_geometry):
        mat, m = data_for(scene, name)
        v = np.asarray(m.vertices, dtype=float) * 1000
        # Both GLBs use identity rest rotations/scales. Check rather than assume them.
        require(np.allclose(mat[:3,:3],np.eye(3),atol=1e-12,rtol=0), name+' rest basis')
        T = mat[:3,3]*1000 - hinge_in_root
        moving = name.startswith(('px_left_', 'px_right_', 'grasper_jaw_'))
        if not moving:
            max_z = float(np.max(v[:,2]+T[2]))
            require(max_z < z0, name+' fixed part reaches example slab')
            out.append({'node':name,'role':'fixed; wholly proximal', 'maximum_world_Z_from_hinge_mm':max_z})
            continue
        require(np.max(np.abs(T)) < LENGTH_QA, name+' mismatched hinge translation')
        side = -1 if 'left' in name else +1
        local_tris = v[np.asarray(m.faces)]
        crosses = local_tris[np.any(side*local_tris[:,:,1] < 0.,axis=1)]
        R = float(np.hypot(crosses[:,:,1],crosses[:,:,2]).max()) if len(crosses) else 0.
        require(R < z0, name+' wrong-side triangle can reach slab')
        q = pose(local_tris,side,sin,cos)
        viable = (np.max(q[:,:,2],axis=1)>=z0) & (np.min(q[:,:,2],axis=1)<=z0+DEPTH)
        gaps = []; count = 0
        for tri in q[viable]:
            poly = rect_clip(tri,(-WIDTH/2,WIDTH/2),(z0,z0+DEPTH),2)
            if len(poly):
                count += 1
                gaps.extend(side*poly[:,1]-t/2)
        d = float(min(gaps)) if gaps else None
        require(d is None or d >= -LENGTH_QA, name+' finite slab penetrates jaw')
        out.append({'node':name, 'role':'moving', 'triangles_meeting_finite_XZ_footprint':count,
                    'min_signed_slab_normal_distance_in_footprint_mm': d,
                    'max_radius_of_triangles_with_wrong_side_local_y_mm':R,
                    'wrong_side_triangle_count':len(crosses)})
    return out


def compute(args):
    require(0 < args.fine_band_mm < args.band_mm and math.isfinite(args.band_mm),
            'Require finite 0 < --fine-band-mm < --band-mm')
    spec = json.loads(args.spec.read_text()); spec_sha = sha(args.spec); proxy_sha = sha(args.proxy)
    require(spec_sha == SPEC_SHA, 'Immutable proxy_spec.json checksum mismatch')
    proxy = trimesh.load_scene(str(args.proxy),process=False)
    actual_jaw_sha = jaw_hash(proxy)
    require(actual_jaw_sha == JAW_ARRAY_SHA, 'Ten proxy mesh arrays do not match frozen source')
    visual = None
    if args.visual:
        require(sha(args.visual)==VIS_SHA, 'Visual hash differs from accepted input')
        visual = trimesh.load_scene(str(args.visual),process=False)
    hinge = np.array(spec['pose']['hinge_in_root_m'])*1000
    m = spec['pose']['distal_markers_local_m']; left, right = (np.array(m[n])*1000 for n in ('left','right'))
    require(np.array_equal(left,right) and np.array_equal(left, [0,0,22.4]), 'Wrong distal marker')
    r0 = float(left[2]); hw=WIDTH/2
    regs = sorted(spec['contact_regions'],key=lambda r:r['id']); require(len(regs)==8,'Expected eight polygons')
    triangles2d = {}
    for r in regs:
        require(r['plane_y_m']==0 and (r['inward_normal_local']==([0,1,0] if '_left_' in r['id'] else [0,-1,0])), r['id']+' frame')
        _,mesh = data_for(proxy,r['proxy_id']); tri=np.asarray(mesh.triangles)*1000
        flat = tri[np.all(tri[:,:,1]==0.,axis=1)][:,:,[0,2]]
        triangles2d[r['id']] = [Polygon(v) for v in flat]
        spec_poly=Polygon(np.asarray(r['polygon_xz_m'])*1000)
        require(unary_union(triangles2d[r['id']]).symmetric_difference(spec_poly).area < AREA_QA, r['id']+' planar face ≠ labelled polygon')
    results={'model':'Finite rigid centered parallel slab at its distal-marker closure stop; geometry only',
             'units':{'positions':'mm unless suffixed otherwise','areas':'mm²','angles':'degrees per jaw'},
             'frame':'RH glTF, hinge-relative world: +Z distal, +Y up, +X transverse. Local y=0 on every label.',
             'inputs':{'proxy_spec_sha256':spec_sha,'frozen_v1_proxy_glb_sha256':V1_GLB_SHA,
                       'evaluated_proxy_glb_sha256':proxy_sha,'evaluated_and_frozen_ten_jaw_arrays_sha256':actual_jaw_sha,
                       'accepted_visual_sha256':VIS_SHA,'accepted_visual_supplied_and_verified':bool(visual is not None)},
             'box':{'world_X_limits_mm':[-hw,hw],'world_Y_limits_mm':'[-t/2,+t/2]',
                    'world_Z_limits_relative_to_hinge_mm':'[r*cos(theta),r*cos(theta)+depth]',
                    'axial_depth_mm':DEPTH,'marker_local_z_mm':r0,'label_area_reference':'true area in each jaw-local XZ plane'},
             'distance_metric':'outward distance from slab face along world ±Y; not jaw-normal, closest-edge or pair clearance',
             'band_mm':args.band_mm,'fine_band_mm':args.fine_band_mm,
             'integration_check_area_tolerance_mm2':AREA_QA,'solid_check_distance_tolerance_mm':LENGTH_QA,
             'scope':'No material, deformation, force, pressure, friction or PhysX data; no effective tissue area inferred.',
             'poses':[]}
    rows=[]; global_area_err=0.; global_line_err=0.
    for t in (2.,4.):
        s=t/(2*r0); c=math.sqrt(1-s*s); a=math.degrees(math.asin(s)); z0=r0*c
        # On a gold face global Z=c*z, d=s*(z-r0). A projected (horizontal) area is c times intrinsic area.
        posesum={'t_mm':t,'left_deg':a,'right_deg':-a,'included_angle_deg':2*a,
                 'Z0_mm_from_hinge':z0,'far_Z_mm_from_hinge':z0+DEPTH,'sin_theta':s,'cos_theta':c,
                 'fine_band_untruncated_local_z_upper_mm':r0+args.fine_band_mm/s,
                 'band_untruncated_local_z_upper_mm':r0+args.band_mm/s,
                 'infinite_slab_signed_pair_gap_minus_thickness_mm': {lbl:2*(zz-r0)*s for lbl,zz in [('heel_station_4.10',4.10),('both_rail_stations_13.4',13.4),('distal_marker_22.4',r0)]},
                 'solid_validation':{'proxy':solid_checks(proxy,s,c,z0,t,hinge)},
                 'patches':[]}
        if visual is not None:
            posesum['solid_validation']['accepted_visual']=solid_checks(visual,s,c,z0,t,hinge)
        for r in regs:
            name = r['id']; q=np.array(r['polygon_xz_m'])*1000; a0=area(q); zlo,zhi=q[:,1].min(),q[:,1].max()
            require(abs(a0-r['area_mm2']) < AREA_QA, name+' source summary area check')
            seg=section_line(q,r0,hw); length=0. if seg is None else seg[1]-seg[0]
            touch=rect_clip(q,(-hw,hw),(r0,r0)); physical=area(touch)
            require(physical == 0. and (len(touch)>0)==(seg is not None), name+' degenerate physical section')
            # Two independent representations/implementations: (i) authoritative
            # perimeter clipping/shoelace; (ii) GLB flat triangles + GEOS clipping.
            real_tris=triangles2d[name]; glb_line=unary_union(real_tris).intersection(LineString([(-hw,r0),(hw,r0)])).length
            global_line_err=max(global_line_err,float(abs(length-glb_line))); require(abs(length-glb_line)<5e-6,name+' segment width')
            vals={}
            for k,hi in [('footprint',r0+DEPTH/c),('band',min(r0+DEPTH/c,r0+args.band_mm/s)),('fine',min(r0+DEPTH/c,r0+args.fine_band_mm/s))]:
                vals[k]=area(rect_clip(q,(-hw,hw),(r0,hi)))
                independent = sum(p.intersection(box(-hw,r0,hw,hi)).area for p in real_tris)
                global_area_err=max(global_area_err,area_check(vals[k],independent,name+' '+k))
            # Infinite parallel slab: below the marker the gold lies INSIDE the
            # slab. Such conflicting surface area is intrinsically not contact.
            bad=area(clip(q,1,r0,False)); global_area_err=max(global_area_err,area_check(bad,sum(p.intersection(box(-100,-100,100,r0)).area for p in real_tris),name+' infinite'))
            require(abs(bad+vals['footprint']-a0)<1e-10, name+' slab footprint cut did not partition the whole label')
            # Nonparallel planes intersect in a line -> no 2D area, mathematically exactly zero.
            expect_nose=name.endswith('_nose'); require((seg is not None)==expect_nose and (vals['band']>0)==expect_nose,name+' station intersection')
            dmin=s*(zlo-r0); dmax=s*(zhi-r0)
            row={'slab_thickness_mm':t,'left_deg':a,'right_deg':-a,'patch_id':name,'local_z_min_mm':zlo,'local_z_max_mm':zhi,
                 'whole_label_area_mm2':a0,'finite_rigid_contact_area_mm2':physical,'touch_line_length_mm':length,
                 'touch_line_x_min_mm':(seg[0] if seg else None),'touch_line_x_max_mm':(seg[1] if seg else None),
                 'band_mm':args.band_mm,'within_band_patch_area_mm2':vals['band'],'fine_band_mm':args.fine_band_mm,
                 'within_fine_band_patch_area_mm2':vals['fine'],'finite_footprint_patch_area_mm2':vals['footprint'],
                 'finite_footprint_projected_on_slab_area_mm2':c*vals['footprint'],
                 'infinite_conflict_patch_area_mm2':bad,'infinite_conflict_projected_on_slab_area_mm2':c*bad,
                 'infinite_slab_min_signed_distance_mm':dmin,'infinite_slab_max_signed_distance_mm':dmax,
                 'infinite_slab_max_penetration_on_patch_mm':max(0.,-dmin)}
            rows.append(row); posesum['patches'].append(row)
        results['poses'].append(posesum)
    results['cross_check']={'max_absolute_polygon_vs_glb_triangle_area_delta_mm2':global_area_err,
                           'max_absolute_polygon_vs_glb_contact_length_delta_mm':global_line_err,
                           'method':'Sutherland–Hodgman + shoelace on JSON perimeters versus independent GEOS clipping of exact y=0 GLB triangles.'}
    return results,rows,regs,proxy


def main():
    ap=argparse.ArgumentParser(description=__doc__)
    ap.add_argument('--spec',type=Path,default=HERE.parent/'proxy_spec.json')
    ap.add_argument('--proxy',type=Path,default=HERE.parent/'proxy_reference.glb')
    ap.add_argument('--visual',type=Path,help='Optional unchanged accepted visual GLB; enables extra whole-visual checks.')
    ap.add_argument('--band-mm',type=float,default=0.10,help='Illustrative normal-distance band (default 0.10 mm).')
    ap.add_argument('--fine-band-mm',type=float,default=0.01,help='Second (smaller) illustrative band (default 0.01 mm).')
    ap.add_argument('--out',type=Path,default=HERE)
    ap.add_argument('--no-plot',action='store_true')
    args=ap.parse_args(); results,rows,regs,proxy=compute(args)
    args.out.mkdir(parents=True,exist_ok=True)
    with (args.out/'slab_areas_by_patch.csv').open('w',encoding='utf-8',newline='') as f:
        w=csv.DictWriter(f,fieldnames=rows[0],lineterminator='\n'); w.writeheader(); w.writerows(rows)
    (args.out/'slab_results.json').write_text(json.dumps(results,indent=2,allow_nan=False,ensure_ascii=False)+'\n',encoding='utf-8')
    if not args.no_plot:
        from slab_overlay import draw
        draw(results,regs,proxy,args.out/'slab_stop_overlay.png')
    for p in results['poses']:
        n=next(r for r in p['patches'] if r['patch_id']=='inner_left_nose')
        print(f"t={p['t_mm']:g} mm, half-angle={p['left_deg']:.9f}°, exact rigid gold=0 mm² each; per nose: line={n['touch_line_length_mm']:.9f} mm, bands={n['within_band_patch_area_mm2']:.9f}/{n['within_fine_band_patch_area_mm2']:.9f} mm²")
    print('Cross-check:',results['cross_check']); print('Full-visual nonpenetration checked:',bool(args.visual))

if __name__=='__main__':
    main()
