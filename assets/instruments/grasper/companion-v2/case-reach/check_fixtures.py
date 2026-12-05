#!/usr/bin/env python3
"""Independent GLB accessor/scene-graph replay of the reported tip/triangle and shaft stations.
This only reads results and original GLBs. No trimesh/manifold distance functions are reused.
"""
import argparse
from hashlib import sha256
import json
from pathlib import Path
import struct
import numpy as np
import nibabel as nib
from scipy.spatial.transform import Rotation

def check(ok,msg):
    if not ok:raise ValueError(msg)

def glb(p):
    data=p.read_bytes();sz,=struct.unpack_from('<I',data,12);j=json.loads(data[20:20+sz]);binary=data[28+sz:]
    def view(i):
        a=j['accessors'][i];b=j['bufferViews'][a['bufferView']];dtype=np.dtype({5123:'<u2',5125:'<u4',5126:'<f4'}[a['componentType']]);n={'VEC3':3,'SCALAR':1}[a['type']];s=dtype.itemsize;off=a.get('byteOffset',0)+b.get('byteOffset',0)
        return np.ndarray((a['count'],n),dtype,buffer=binary,offset=off,strides=(b.get('byteStride',n*s),s)).copy()
    out={}
    def walk(i,P):
        n=j['nodes'][i]
        if 'matrix' in n:M=np.asarray(n['matrix']).reshape(4,4).T
        else:
            M=np.eye(4);M[:3,:3]=Rotation.from_quat(n.get('rotation',[0,0,0,1])).as_matrix()@np.diag(n.get('scale',[1,1,1]));M[:3,3]=n.get('translation',[0,0,0])
        M=P@M
        if 'mesh' in n:
            prim=j['meshes'][n['mesh']]['primitives'];check(len(prim)==1,'expected one primitive');pr=prim[0];v=view(pr['attributes']['POSITION'])@M[:3,:3].T+M[:3,3];out[n['name']]=(v,view(pr['indices']).reshape(-1,3))
        for c in n.get('children',[]):walk(c,M)
    for root in j['scenes'][j.get('scene',0)]['nodes']:walk(root,np.eye(4))
    return out

def main():
    ap=argparse.ArgumentParser(description=__doc__);ap.add_argument('--cache',type=Path,required=True);ap.add_argument('--visual',type=Path);ap.add_argument('--results',type=Path,required=True);a=ap.parse_args()
    fx=json.loads((a.results/'fixtures.json').read_text());vr=json.loads((a.results/'verification.json').read_text());locked=json.loads((Path(__file__).parent/'inputs.lock.json').read_text())['inputs'];tol=2e-8
    check(vr['input_sha256_before']==vr['input_sha256_after']=={k:v['sha256'] for k,v in locked.items()},'immutable hashes')
    p=a.visual or a.cache/'grasper_closed.glb';check(sha256(p.read_bytes()).hexdigest()==locked['grasper_closed.glb']['sha256'],'visual SHA'); tool=glb(p);vt=np.vstack([v for v,_ in tool.values()]);check(sum(len(f) for _,f in tool.values())==9008,'triangle count')
    ids=[p['id'] for p in fx['fixtures']];check(ids==['001-layout-exposed','001-layout-nearest-blocked','002-CT-exposed'],'fixture coverage')
    for pose,report in zip(fx['fixtures'],vr['checks'],strict=True):
        cid=pose['case'];gb_name=cid+'/gallbladder.glb';p=a.cache/gb_name;check(sha256(p.read_bytes()).hexdigest()==locked[gb_name]['sha256'],'GB SHA');g,faces=next(iter(glb(p).values()))
        arr=lambda k:np.array(pose[k]);B=arr('tool_basis_columns_X_Y_Z_in_case');root=arr('root_at_contact_m');start=arr('root_at_start_m');T=arr('target_actual_GB_surface_m');cw=pose['first_solid_contact'];v=np.array(cw['original_visual_vertex_local_m']);n=np.array(cw['gb_outward_support_normal']);check(np.min(np.linalg.norm(tool[cw['part']][0]-v,axis=1))<tol,'physical support vertex');check(np.linalg.norm(root+B@v-T)<tol,'witness position');check(np.linalg.norm(np.array(cw['barycentric'])@g[faces[cw['source_triangle_index']]]-T)<tol,'original indexed surface triangle');check(np.max((g-T)@n)<tol,'support bound GB')
        for f in [0,.25,.5,.75,1]:
            o=start+f*(root-start);lower=(1-f)*pose['travel_m']*cw['precontact_gap_lower_bound_per_m_retracted'];check(np.min((vt@B.T+o-T)@n)>=lower-tol,'full visual support over entry')
        for pk,k in [('port_m','port_plane'),('CT_wall_RCM_m','CT_wall_plane')]:
            P=arr(pk);loc=B.T@(P-root);s=report[k];check(np.linalg.norm(loc[:2])<tol and abs(loc[2]-s['station_from_root_m'])<tol,'RCM station');lo=tool['grasper_shaft'][0][:,2].min();hi=tool['grasper_shaft'][0][:,2].max();check(abs(s['physical_shaft_outside_plane_m']-(loc[2]-lo))<tol and abs(s['physical_shaft_inside_plane_m']-(hi-loc[2]))<tol,'shaft inside/outside');check(s['handle_min_outside_plane_over_sweep_m']>0,'external handle')
        raw=report['original_mask_all_nontarget'];expected=('actual_mesh_enters_labeled_voxel' if pose['id'].endswith('blocked') else 'positive_clearance_to_all_present_nontarget_label_cells');check(raw['status']==expected,'unexpected raw-label outcome');check(all(q['swept_enclosure_lower_gap_m_capped_15mm']>0 for organs in report['full_part_full_travel'].values() for name,q in organs.items() if name!='gallbladder'),'manifest path certificate')
        for w in raw['positive_occupancy_witnesses']:
            v0=np.asarray(w['tool_root_local_m']);check(np.min(np.linalg.norm(tool[w['part']][0]-v0,axis=1))<tol,'voxel witness is not on physical tool')
            world=B@v0+root-w['retraction_from_contact_m']*B[:,2];check(np.linalg.norm(world-w['case_position_m'])<tol,'voxel witness case pose')
            case=fx['cases'][cid];nii=nib.as_closest_canonical(nib.load(a.cache/case['source_subject']/'mask.nii.gz'));ras=world[[0,2,1]]*[1000,-1000,1000]+case['scanner_RAS_origin_mm'];ijk=nib.affines.apply_affine(np.linalg.inv(nii.affine),ras);nearest=np.floor(ijk+.5).astype(int);check(np.array_equal(nearest,w['canonical_voxel_ijk']) and int(nii.dataobj[tuple(nearest)])==w['label']==20,'source colon occupancy mismatch');check((.5-np.abs(ijk-nearest)).min()*nii.header.get_zooms()[0]*.001>.0006,'not securely inside labeled cell')
        print('PASS',pose['id'],'original indexed GB triangle',cw['source_triangle_index'],'and full visual support / shaft stations / collision scope')
if __name__=='__main__':main()
