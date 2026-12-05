#!/usr/bin/env python3
"""Reproduce case-native, rigid closed-grasper reach. No writing to input paths.
See README.md. All geometry uses metres. This is not a clinical access planner.
"""
import argparse
from hashlib import sha256, sha1
from importlib.metadata import version
import json
from pathlib import Path
import platform
import struct
from urllib.request import urlopen
from zipfile import ZipFile

import manifold3d as mf
import nibabel as nib
import numpy as np
from scipy import ndimage as ndi
from scipy.optimize import brentq
import trimesh as tm

HERE = Path(__file__).resolve().parent
LOCK = json.loads((HERE / 'inputs.lock.json').read_text())
VIS = 'grasper_closed.glb'
ZERO = np.zeros(3)
UP = np.array([0., 1., 0.])
POST = np.array([0., 0., 1.])
GAPCAP = .015  # mesh lower bounds (capped at 15 mm)
VOXCAP = .025  # raw-label lower bounds (capped at 25 mm)
TOL = 1e-8     # world-space tolerance, m (0.00001 mm), not CT accuracy


def need(v, why):
    if not v:
        raise ValueError(why)


def norm(a):
    return float(np.linalg.norm(a))


def unit(a):
    return np.asarray(a) / norm(a)


def angle(a, b):
    return float(np.degrees(np.arccos(np.clip(unit(a) @ unit(b), -1, 1))))


def basis(d):
    x = unit(np.cross(UP, d))
    return np.column_stack((x, np.cross(d, x), d))


def certify_inputs(cache, visual, fetch):
    paths, hashes = {}, {}
    for k, v in LOCK['inputs'].items():
        p = visual if k == VIS and visual else cache / k
        if not p.exists() and fetch and not (k == VIS and visual):
            if 'archive_url' in v:
                from remotezip import RemoteZip  # only needed to retrieve original NIfTI members
                with RemoteZip(v['archive_url'], timeout=90) as z:
                    data = z.read(v['member'])
            else:
                with urlopen(v['url'], timeout=90) as f:
                    data = f.read()
            need(sha256(data).hexdigest() == v['sha256'], 'download hash mismatch: ' + k)
            p.parent.mkdir(parents=True, exist_ok=True)
            with p.open('xb') as f:  # no replacement of a cache entry
                f.write(data)
        b = p.read_bytes()
        h = sha256(b).hexdigest()
        need(h == v['sha256'] and len(b) == v['bytes'], 'wrong input bytes: ' + k)
        if k.endswith('.glb'):
            need(struct.unpack_from('<4sII', b) == (b'glTF', 2, len(b)), 'not a GLB: ' + k)
            ptr = f'version https://git-lfs.github.com/spec/v1\noid sha256:{h}\nsize {len(b)}\n'.encode()
            need(sha1(b'blob '+str(len(ptr)).encode()+b'\0'+ptr).hexdigest() == v['git_blob_sha1'], 'LFS pointer mismatch')
        elif k.endswith('.json'):
            need(sha1(b'blob '+str(len(b)).encode()+b'\0'+b).hexdigest() == v['git_blob_sha1'], 'manifest mismatch')
        paths[k], hashes[k] = p, h
    return paths, hashes


def load_meshes(path):
    s = tm.load_scene(path, process=False)
    meshes = {}
    for name in s.graph.nodes_geometry:
        T, k = s.graph[name]
        m = s.geometry[k].copy().apply_transform(T)
        m.merge_vertices(merge_norm=True, merge_tex=True)  # only on in-memory inspection copy
        need(m.is_volume and m.is_watertight and min(m.area_faces) > 0, 'non-solid '+name)
        meshes[name] = m
    return s, meshes


def solid(m):
    s = mf.Manifold(mf.Mesh64(np.ascontiguousarray(m.vertices, float), np.ascontiguousarray(m.faces, np.uint64)))
    need(s.status() == mf.Error.NoError and s.volume() > 0, 'bad manifold')
    return s


def overlap(a, b):
    both = a ^ b
    need(both.status() == mf.Error.NoError, 'Boolean failed')
    return max(0., both.volume())


def closest(m, p):
    q, d, f = tm.proximity.closest_point_naive(m, [p])
    return q[0], float(d[0]), int(f[0])


class Scan:
    """Verified CT-Lite RAS grid. No reslicing, fitting or per-organ recentering."""
    def __init__(self, paths, sub):
        ct = nib.as_closest_canonical(nib.load(paths[sub+'/ct.nii.gz']))
        mask = nib.as_closest_canonical(nib.load(paths[sub+'/mask.nii.gz']))
        need(ct.shape == mask.shape and np.allclose(ct.affine, mask.affine, atol=1e-6, rtol=0), 'CT/mask grid mismatch')
        a = ct.affine[:3,:3]; need(np.allclose(a, np.eye(3)*1.5, atol=1e-6), 'unexpected grid; this checker expects canonical 1.5 mm axes')
        self.ct, self.lab = np.asarray(ct.dataobj), np.asarray(mask.dataobj)
        self.shape = np.array(ct.shape)
        self.sp = np.diag(a)*.001
        self.ori = np.argwhere(self.lab == 4).mean(0)  # ALL GB label voxels, as in build_case.py
        self.ras = nib.affines.apply_affine(ct.affine, self.ori)
        self.affine = ct.affine

    def world(self, ijk):
        return ((np.asarray(ijk)-self.ori)*self.sp)[..., [0,2,1]] * [1,1,-1]

    def vox(self, p):
        return (np.asarray(p)[..., [0,2,1]]*[1,-1,1])/self.sp + self.ori

    def hu(self, p):
        p = np.asarray(p)
        ij = self.vox(p).reshape(-1,3).T
        return ndi.map_coordinates(self.ct, ij, order=1, mode='constant', cval=np.nan, output=float).reshape(p.shape[:-1])

    def local_boundary(self, x, y, threshold=-400):
        # First anterior air->body transition; require exterior air and sustained tissue past crossing.
        j = np.arange(self.shape[1]-1, -1, -1)
        z = (self.ori[1]-j)*self.sp[1]
        points = np.column_stack((np.repeat(x,len(j)), np.repeat(y,len(j)), z))
        H = self.hu(points)
        for i in np.flatnonzero((H[:-1]<threshold) & (H[1:]>=threshold)):
            if i<3 or i+4 >= len(H) or np.any(H[i+1:i+4] < threshold) or np.mean(H[i-3:i])>=-600:
                continue
            return brentq(lambda zz: self.hu([x,y,zz])-threshold, z[i], z[i+1], xtol=1e-13)
        raise ValueError('No supported anterior CT boundary')

    def ct_crossing(self, P, d, D):
        # Find the first valid local threshold transition on the actual trajectory. NaN outside FOV is not air.
        u = np.arange(-.035, D+.001, .00025)
        h = self.hu(P + u[:,None]*d)
        for i in np.flatnonzero((h[:-1]<-400) & (h[1:]>=-400)):
            if i<12 or i+14>=len(h) or np.any(h[i+1:i+12]<-400) or not np.all(h[i-12:i-4]<-600):
                continue
            t = brentq(lambda z: self.hu(P+z*d)+400, u[i], u[i+1], xtol=1e-13)
            q = P+t*d
            if abs(self.local_boundary(*q[:2])-q[2])<.0002:
                return q
        raise ValueError('No exterior-to-body crossing verified on this ray')

    def patch(self, q, d):
        xy = np.array([(i,j) for i in [-.003,0,.003] for j in [-.003,0,.003]])
        z = np.array([self.local_boundary(*(q[:2]+p)) for p in xy])
        A = np.column_stack((xy, np.ones(len(z))))
        co = np.linalg.lstsq(A,z, rcond=None)[0]
        n = unit([-co[0],-co[1],1.])  # into body, posterior-positive
        err = np.max(np.abs(A@co-z))
        need(n@d>0 and err<.003, 'unreliable local tangent')
        sens = [self.local_boundary(*q[:2],thr) for thr in [-600,-200]]
        h = self.hu([q-.010*d,q-.005*d,q,q+.005*d])
        need(np.isfinite(h).all() and max(h[:2])<-650 and abs(h[2]+400)<.2, 'inadequate CT air witness')
        return n, dict(ct_minus400_crossing_m=q, tangent_inward_unit=n, xy_patch_width_m=.006,
                       tangent_max_z_residual_m=err, threshold_minus600_minus200_z_m=sens,
                       HU_at_axis_offsets_minus10_minus5_zero_plus5_mm=h,
                       sampled_native_xyz_m=np.column_stack((q[:2]+xy,z)))

    def registration(self, organs):
        out={}
        for k,lab in [('gallbladder',4),('liver',5)]:
            cc,num=ndi.label(self.lab==lab); sizes=np.bincount(cc.ravel()); sel=1+np.argmax(sizes[1:])
            xyz=self.world(np.argwhere(cc==sel)); del cc
            bbox=np.array([xyz.min(0)-.00075,xyz.max(0)+.00075]); m=organs[k]
            ctr=norm(m.center_mass-xyz.mean(0)); edge=float(np.max(np.abs(m.bounds-bbox)))
            need(ctr<.005 and edge<.008, 'case registration discrepancy '+k)
            out[k]=dict(label=lab,components=int(num),largest_component_voxels=int(len(xyz)),
                        label_cell_bounds_m=bbox,mesh_bounds_m=m.bounds,mesh_mass_center_m=m.center_mass,
                        largest_label_center_m=xyz.mean(0),center_difference_m=ctr,max_AABB_difference_m=edge,
                        triangles=len(m.faces),watertight=m.is_watertight)
        # Orthogonal anatomical corroboration of patient-right; origin is NOT midline.
        aorta=self.world(np.argwhere(self.lab==52)).mean(0)
        return dict(native_origin_m=ZERO,origin_label='all label-4 voxel barycenter before largest-component selection',
                    origin_RAS_mm=self.ras,canonical_origin_voxel_ijk=self.ori,canonical_CT_shape=self.shape,
                    canonical_voxel_to_RAS_mm=self.affine,voxel_spacing_m=self.sp,
                    aorta_label_52_center_m=aorta,registration_checks=out)


def raw_clearance(scan, parts, B, root, travel):
    # Enclose the entire straight translation. Cylinders include taper and jaw tips, box includes handle.
    # Nearest center distance minus a half voxel diagonal bounds distance to EVERY occupied voxel cell.
    hulls={}; bounds=[]
    rad=norm(scan.sp)*.5
    for name,m in parts.items():
        lo,hi=m.bounds.copy();lo[2]-=travel
        r=float(np.linalg.norm(m.vertices[:,:2],axis=1).max())
        if name!='grasper_handle': lo[:2]=[-r,-r];hi[:2]=[r,r]
        hulls[name]=(lo,hi,r)
        bounds.extend(np.array(np.meshgrid(*zip(lo,hi))).T.reshape(-1,3)@B.T+root)
    box=np.array([np.min(bounds,axis=0)-(rad+VOXCAP+TOL),np.max(bounds,axis=0)+(rad+VOXCAP+TOL)])
    ext=scan.vox(box); start=np.maximum(0,np.floor(ext.min(0)).astype(int));stop=np.minimum(scan.shape,np.ceil(ext.max(0)).astype(int)+1)
    image=scan.lab[tuple(slice(i,j) for i,j in zip(start,stop))]
    ij=np.argwhere((image!=0)&(image!=4));ids=image[tuple(ij.T)];loc=(scan.world(ij+start)-root)@B
    results={}; possible=set()
    for name,(lo,hi,r) in hulls.items():
        if name=='grasper_handle':
            dist=np.linalg.norm(np.maximum(np.maximum(lo-loc,loc-hi),0),axis=1)
        else:
            dr=np.maximum(np.linalg.norm(loc[:,:2],axis=1)-r,0)
            dz=np.maximum.reduce([lo[2]-loc[:,2],loc[:,2]-hi[2],np.zeros(len(ids))]);dist=np.hypot(dr,dz)
        groups={}
        for label,mask in [('raw_liver_5',ids==5),('all_other_nonzero_except_GB_and_liver',ids!=5)]:
            if not mask.any():lb=VOXCAP;nearest=None
            else:
                pos=np.flatnonzero(mask)[dist[mask].argmin()];lb=min(VOXCAP,max(0.,float(dist[pos])-rad));nearest=int(ids[pos]) if lb<VOXCAP else None
            groups[label]={'lower_gap_m_capped_025':lb,'limiting_label_if_uncapped':nearest}
        found=sorted(map(int,np.unique(ids[dist<=rad+TOL])));possible.update(found)
        results[name]={'groups':groups,'possible_overlap_labels':found}
    witnesses={}
    if possible:
        # A genuine moving mesh vertex inside a labeled voxel, not an enclosing-cylinder false positive.
        for name,m in parts.items():
            V=m.vertices@B.T+root
            for back in np.linspace(0,travel,41):
                p=V-back*B[:,2]; ij=scan.vox(p); idx=np.floor(ij+.5).astype(int)
                valid=np.flatnonzero(((idx>=0)&(idx<scan.shape)).all(1));labs=scan.lab[tuple(idx[valid].T)]
                for label in possible:
                    hits=valid[labs==label]
                    if not len(hits):continue
                    margin=(.5-np.abs(ij[hits]-idx[hits])).min(1)*scan.sp[0];j=margin.argmax();i=hits[j]
                    if margin[j]>witnesses.get(label,{}).get('distance_to_voxel_boundary_m',0):
                        witnesses[label]=dict(label=label,part=name,vertex_index=int(i),tool_root_local_m=m.vertices[i],
                                case_position_m=p[i],canonical_voxel_ijk=idx[i],retraction_from_contact_m=float(back),
                                distance_to_voxel_boundary_m=float(margin[j]))
    lower=min(v['lower_gap_m_capped_025'] for p in results.values() for v in p['groups'].values())
    return dict(by_part=results,all_nontarget_lower_gap_m_capped_025=lower,voxel_half_diagonal_m=rad,
                status=('positive_clearance_to_all_present_nontarget_label_cells' if lower>TOL else
                        'actual_mesh_enters_labeled_voxel' if witnesses else 'inconclusive_enclosure'),
                positive_occupancy_witnesses=list(witnesses.values()))


def start_CT_air(scan,parts,B,root):
    """Bound the static start against all acquired cells with center HU >= -400, including unlabelled tissue.
    Out-of-FOV is not classified as air. Work in a small oriented-part bounding window, capped at 10 mm.
    """
    cap=.010;rad=norm(scan.sp)/2;result={}
    for name,m in parts.items():
        lo,hi=m.bounds;corners=np.array(np.meshgrid(*zip(lo,hi))).T.reshape(-1,3)@B.T+root
        pbox=np.array([corners.min(0)-(cap+rad+TOL),corners.max(0)+(cap+rad+TOL)])
        ext=scan.vox(pbox);start=np.maximum(0,np.floor(ext.min(0)).astype(int));stop=np.minimum(scan.shape,np.ceil(ext.max(0)).astype(int)+1)
        dist=cap
        if (start<stop).all():
            sub=scan.ct[tuple(slice(i,j) for i,j in zip(start,stop))]; ij=np.argwhere(sub>=-400)
            if len(ij):
                local=(scan.world(ij+start)-root)@B
                center=np.linalg.norm(np.maximum(np.maximum(lo-local,local-hi),0),axis=1).min()
                dist=min(cap,max(0.,float(center)-rad))
        result[name]=dist
    need(min(result.values())>TOL,'start intersects or is unresolved against CT non-air cells')
    return result


def fit(P, gb, parts, mode):
    allv=np.vstack([m.vertices for m in parts.values()]); own=np.concatenate([[k]*len(m.vertices) for k,m in parts.items()]); idx=np.concatenate([np.arange(len(m.vertices)) for m in parts.values()])
    if mode=='face5998':
        # A retained actual exterior surface triangle from the immutable GLB primitive (zero-based face).
        f=5998;t=gb.triangles_center[f];n=gb.face_normals[f];d=unit(t-P)
        for _ in range(48):
            B=basis(d);i=int(np.argmin(allv @ (B.T@n)));q=allv[i];d=unit(t-P-B[:,:2]@q[:2])
        B=basis(d); part=str(own[i]);vi=int(idx[i]);face=f
    else:
        # Support point of the GB convex hull seen by one *real* axial nose vertex.
        part='grasper_jaw_right';m=parts[part]; axial=m.vertices[:,2].max()
        sel=np.flatnonzero(np.abs(m.vertices[:,2]-axial)<1e-12);vi=int(sel[np.argmax(m.vertices[sel,1])]);q=m.vertices[vi]
        hull=gb.convex_hull;d=unit(-P)
        for _ in range(18):
            B=basis(d);off=B[:,:2]@q[:2];tc,_,_=closest(hull,P+off);d=unit(tc-P-off)
        B=basis(d);t,err,face=closest(gb,tc);need(err<TOL,'convex-hull bridge is not an actual target');n=-d
    root=t-B@q
    need(abs(np.linalg.det(B)-1)<1e-10 and np.max(np.abs(B.T@B-np.eye(3)))<1e-10,'not a rigid pose')
    residual=norm((P-root)-((P-root)@d)*d); need(residual<TOL,'RCM is off axis')
    # GB behind support plane, WHOLE tool in front; first physical touch at q=T and no earlier touch.
    gmax=float(((gb.vertices-t)@n).max());toolmin=float(((allv@B.T+root-t)@n).min())
    need(max(gmax,-toolmin)<TOL and -(n@d)>.05,'no global separating plane')
    ft=gb.triangles[face];bary=tm.triangles.points_to_barycentric(ft[None],t[None])[0]
    need(min(bary)>-1e-6 and norm(bary@ft-t)<TOL and norm(root+B@q-t)<TOL,'target witness fails')
    return B,root,t,dict(source_triangle_index=face,barycentric=bary,triangle_vertices_m=ft,part=part,
                         original_visual_vertex_local_m=q,inspection_vertex_index=vi,gb_outward_support_normal=n,
                         max_GB_outside_plane_m=gmax,min_tool_outside_plane_m=toolmin,
                         precontact_gap_lower_bound_per_m_retracted=float(-d@n),rcm_off_axis_m=residual)


def plane(P,N,B,root,shaft,handle,ztip,travel,allv):
    d=B[:,2]; station=float((P-root)@N/(d@N));hit=root+d*station
    lo,hi=shaft.bounds[:,2];inside=float(hi-station);outside=float(station-lo);D=ztip-station
    s=solid(shaft); crosses=s.ray_cast([-.02,0,station],[.02,0,station]);need(len(crosses)==2,'axis is not inside physical shaft')
    sep=float(-((handle.vertices@B.T+root-P)@N).max());start=float(-((allv@B.T+root-travel*d-P)@N).max())
    reach=[ztip-hi,ztip-lo];reserve=[reach[0]+.005,reach[1]-.030]
    need(norm(P-hit)<TOL and start>0 and sep>0 and reserve[0]<D<reserve[1],'failed usable insertion/plane/handle')
    diam=2*np.linalg.norm(shaft.vertices[:,:2],axis=1).max()
    return dict(station_from_root_m=station,axis_hit_m=hit,rcm_error_m=norm(hit-P),
                reach_datum_depth_on_axis_m=D,physical_shaft_inside_plane_m=inside,physical_shaft_outside_plane_m=outside,
                handle_min_outside_plane_over_sweep_m=sep,all_tool_min_outside_plane_at_start_m=start,
                tilt_from_inward_plane_normal_deg=angle(d,N),shaft_plane_footprint_major_upper_m=diam/(d@N),
                footprint_minor_upper_m=diam,swept_shaft_first_engaged_after_start_m=travel-inside,
                feasible_depth_shaft_crosses_m=reach,fixture_reserve_depth_range_m=reserve,
                shaft_cross_section_measured_xwidth_m=norm(np.asarray(crosses[1].position)-crosses[0].position))


def run_pose(cid,key,mode,P,scan,organs,parts,markers):
    gb=organs['gallbladder'];B,root,T,touch=fit(P,gb,parts,mode);d=B[:,2]; tip=root+B@markers['tip_ref_closed'];ztip=markers['tip_ref_closed'][2];D=float((tip-P)@d);travel=D+.020
    Q=scan.ct_crossing(P,d,D);n,patch=scan.patch(Q,d);allv=np.vstack([m.vertices for m in parts.values()]);H=parts['grasper_handle'];S=parts['grasper_shaft']
    actual=plane(Q,n,B,root,S,H,ztip,travel,allv);proxy=plane(P,POST,B,root,S,H,ztip,travel,allv) if cid=='case_001' else actual
    # Place all five complete visual parts; the swept endpoint convex hull encloses every rigid translation.
    M=np.column_stack((B,root));organS={k:solid(v) for k,v in organs.items()};g=organS['gallbladder']; checks={};raychecks={}
    for k,o in organS.items():
        if k=='gallbladder':continue
        shaft_a=root+B[:,2]*S.bounds[0,2];shaft_b=root+B[:,2]*S.bounds[1,2]
        raychecks[k]={nm:len(o.ray_cast(a,b)) for nm,a,b in [('port_to_solid_target',P,T),('final_whole_shaft',shaft_a,shaft_b),('whole_swept_axis',shaft_a-travel*d,tip)]}
    for name,m in parts.items():
        b=solid(m).transform(M);sw=mf.Manifold.batch_hull([b,b.translate(-travel*d)]);checks[name]={}
        for k,o in organS.items():
            endpoint=overlap(b,o);diag={'endpoint_overlap_m3':endpoint,'endpoint_gap_m_capped_15mm':b.min_gap(o,GAPCAP)}
            if k!='gallbladder':
                vi=overlap(sw,o);gap=sw.min_gap(o,GAPCAP);need(vi<1e-15 and gap>TOL,'uncleared swept hull '+name+':'+k)
                diag.update(swept_enclosure_overlap_m3=vi,swept_enclosure_lower_gap_m_capped_15mm=gap)
            else:
                need(endpoint<1e-15,'target penetration');diag.update(gap_at_1mm_retraction_m=b.translate(-.001*d).min_gap(g,GAPCAP))
            checks[name][k]=diag
    need(all(not any(v.values()) for v in raychecks.values()),'central ray intersects non-target')
    raw=raw_clearance(scan,parts,B,root,travel);rigid={k:root+B@v for k,v in markers.items()}
    closestjaw=min(closest(parts[k],markers['tip_ref_closed'])[1] for k in parts if 'jaw' in k)
    # The reach marker is an empty transform, not material. Verify outside both jaws on two noncoplanar rays.
    gap_point=markers['tip_ref_closed'];empty_rays={}
    for name in ['grasper_jaw_left','grasper_jaw_right']:
        jaw=solid(parts[name]); counts=[len(jaw.ray_cast(gap_point,gap_point+v)) for v in [np.array([.019,.023,-.045]),np.array([-.026,.018,-.039])]]
        need(not any(count%2 for count in counts) and closest(parts[name],gap_point)[1]>TOL,'tip datum unexpectedly inside jaw')
        empty_rays[name]=counts
    start_clear=start_CT_air(scan,parts,B,root-travel*d)
    fov_front=float(scan.world(scan.shape-.5)[2]);handle_front_margin=fov_front-(H.vertices@B.T+root)[:,2].max()
    need(handle_front_margin>0,'handle not entirely anterior to scanned field on this route')
    source_tilt=angle(d,POST)
    fix=dict(id=key,case=cid,pose='closed; fixed orientation; rigid translation only',port_m=P,
             port_type='paper left-hand grasper pivot on patient right' if cid=='case_001' else 'observed local anterior CT air/body boundary',
             port_plane_inward_unit=(POST if cid=='case_001' else n),CT_wall_RCM_m=Q,ct_wall_plane_inward_unit=n,
             target_actual_GB_surface_m=T,root_at_contact_m=root,tool_basis_columns_X_Y_Z_in_case=B,
             root_at_start_m=root-travel*d,travel_m=travel,first_solid_contact=touch,marker_positions_at_contact_m=rigid)
    diag=dict(pose_id=key,port_to_solid_target_euclidean_m=norm(T-P),CT_wall_to_target_euclidean_m=norm(T-Q),
              tilt_from_native_posterior_deg=source_tilt,port_plane=proxy,CT_wall_plane=actual,
              case001_design_to_CT_wall_on_axis_m=(Q-P)@d,closed_reach_datum_to_target_m=norm(tip-T),
              closed_reach_datum_to_nearest_physical_jaw_m=closestjaw,
              closed_reach_datum_to_GB_surface_m=closest(gb,tip)[1],jaw_local_axial_contact_short_of_tip_m=ztip-touch['original_visual_vertex_local_m'][2],
              reach_datum_outside_jaws_ray_counts=empty_rays,start_lower_gap_to_acquired_nonair_voxel_cells_by_part_m_capped_10mm=start_clear,
              full_handle_min_anterior_to_acquired_CT_FOV_over_entry_m=handle_front_margin,
              CT_wall_patch=patch,line_intersection_counts=raychecks,full_part_full_travel=checks,original_mask_all_nontarget=raw)
    return fix,diag


def write_json(path,data):
    def scalar(v):return v.tolist() if isinstance(v,np.ndarray) else v.item()
    path.write_text(json.dumps(data,indent=2,allow_nan=False,default=scalar)+'\n')


def main():
    a=argparse.ArgumentParser(description=__doc__);a.add_argument('--cache',type=Path,required=True,help='dedicated input cache; subpaths in inputs.lock.json');a.add_argument('--fetch',action='store_true',help='only download missing immutable cache members');a.add_argument('--visual',type=Path,help='optional read-only accepted GLB override');a.add_argument('--handoff-zip',type=Path,help='optional extra byte-for-byte comparison with the original instrument handoff');a.add_argument('--out',type=Path,required=True,help='separate results directory, not within the input cache');args=a.parse_args()
    cache=args.cache.resolve();out=args.out.resolve();need(not (out.is_relative_to(cache) or cache.is_relative_to(out)),'cache and output trees must be separate')
    paths,before=certify_inputs(cache,args.visual,args.fetch);sc,parts=load_meshes(paths[VIS]);need(set(parts)=={'grasper_handle','grasper_shaft','grasper_hinge','grasper_jaw_left','grasper_jaw_right'},'unexpected tool')
    markers={k:sc.graph[k][0][:3,3] for k in ['tip_ref_closed','left_contact_ref','right_contact_ref','hinge_center','shaft_axis_origin']}; counts={k:len(m.faces) for k,m in parts.items()}
    need(sum(counts.values())==9008 and abs(markers['tip_ref_closed'][2]-.3532)<TOL and abs(markers['left_contact_ref'][2]-.3524)<TOL,'wrong frozen datum')
    zipresult=None
    if args.handoff_zip:
        member='assets/instruments/grasper/'+VIS
        with ZipFile(args.handoff_zip) as z: zbytes=z.read(member)
        need(zbytes==paths[VIS].read_bytes(),'handoff mismatch');zipresult={'member':member,'sha256':sha256(zbytes).hexdigest(),'bytes':len(zbytes)}
    frames={}; pose=[];reg={}; results=[]
    for cid,sub in [('case_001','s0306'),('case_002','s0325')]:
        manifest=json.loads(paths[cid+'/manifest.json'].read_text());need(manifest['case_id']==cid and sub in manifest['source'],'mismatched subject');organs={}
        for item in manifest['structures']:
            _,meshes=load_meshes(paths[cid+'/'+item['mesh']]);need(len(meshes)==1,'organ contains extra objects');organs[item['id']]=next(iter(meshes.values()))
        scan=Scan(paths,sub);fm=scan.registration(organs);frames[cid]={'source_subject':sub,'native_origin_m':ZERO,'scanner_RAS_origin_mm':scan.ras,'native_basis_in_RAS_columns':[[1,0,0],[0,0,-1],[0,1,0]],'axes':['patient right','superior','posterior (minus anterior)']};reg[cid]=fm
        if cid=='case_001':
            unity_target=np.array([.012,.008,.019]);unity_off=np.array([-.10,-.04,-.12]);P=(unity_target+unity_off)*[-1,1,1]
            frames[cid]['port_construction']={'Unity_design_target_m':unity_target,'Unity_left_hand_offset_m':unity_off,'native_RCM_m':P,'note':'paper/design layout; not skin. Plane orientation not supplied; use +posterior only for nominal pivot-plane diagnostics. Actual CT patch checked separately.'}
            target=unity_target*[-1,1,1];extent=np.array([.06,.05,.06]);dist=np.abs(P-target)
            frames[cid]['paper_tip_workspace']={'center_native_m':target,'half_extent_m':extent,
                    'min_max_distance_from_paper_port_m':[norm(np.maximum(0,dist-extent)),norm(dist+extent)],
                    'meaning':'distances to nearest/farthest points of the paper tip box; not a clinical depth or angular constraint'}
            choices=[('001-layout-exposed','face5998'),('001-layout-nearest-blocked','nearest')]
        else:
            L=organs['liver'].bounds;x=.12*L[1,0];y=L[0,1];P=np.array([x,y,scan.local_boundary(x,y)])
            frames[cid]['port_construction']={'liver_bounds_m':L,'x_fraction_of_positive_liver_x_extent_from_GB_origin':.12,'y':'inferior liver bound','z':'first sustained anterior air-to-body crossing at -400 HU','native_RCM_m':P,'anterior_distance_outside_global_liver_AABB_m':L[0,2]-P[2]}
            choices=[('002-CT-exposed','nearest')]
        need(P[0]>fm['aorta_label_52_center_m'][0] and P[2]<organs['liver'].bounds[0,2], 'port not right/anterior relative to checked anatomy')
        for key,mode in choices:
            f,q=run_pose(cid,key,mode,P,scan,organs,parts,markers)
            if cid=='case_001':
                # Compare the controlling closed reference (as well as the true physical touch) to the paper task box.
                dd=np.maximum(np.abs(f['marker_positions_at_contact_m']['tip_ref_closed']-target),np.abs(f['target_actual_GB_surface_m']-target));margin=extent-dd
                need(margin.min()>0,'case-001 pose outside paper tip workspace');q['paper_box_min_face_margin_both_tip_and_touch_m']=margin.min()
            pose.append(f);results.append(q)
        del scan
    after={k:sha256(p.read_bytes()).hexdigest() for k,p in paths.items()};need(before==after,'read-only input changed');out.mkdir(parents=True,exist_ok=True)
    write_json(out/'fixtures.json',{'schema_version':1,'units':'metres unless explicitly marked','native_to_Unity_point':'(-x,y,z); do not flip manually again on import','cases':frames,'fixtures':pose})
    write_json(out/'verification.json',{'schema_version':1,'units':'metres, degrees, m3 unless explicit','source_commit':LOCK['commit'],'ct_lite_revision':LOCK['ct_lite_revision'],
        'versions':{k:version(k) for k in ['numpy','scipy','trimesh','manifold3d','nibabel']},'python':platform.python_version(),'input_sha256_before':before,'input_sha256_after':after,'original_handoff_member_if_supplied':zipresult,
        'closed_tool':{'triangles_by_part':counts,'datums_root_m':markers,'part_bounds_root_m':{k:m.bounds for k,m in parts.items()},'max_radius_about_shaft_m':{k:np.linalg.norm(m.vertices[:,:2],axis=1).max() for k,m in parts.items()}},'case_registration':reg,'checks':results})
    for f,q in zip(pose,results):
        print(f['id'],f['target_actual_GB_surface_m'],q['original_mask_all_nontarget']['status'])

if __name__=='__main__':
    main()
