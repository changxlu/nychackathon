#!/usr/bin/env python3
"""Select a common disk using blade data ONLY, then (unless --geometry-only) compare immutable case receipts.
Python 3; numpy, scipy, Shapely >=2.1. Frozen helper files and shipping archives are SHA-checked before use.
"""
import argparse, copy, hashlib, io, json, math, sys, urllib.request, zipfile
from pathlib import Path
import numpy as np
import shapely
from shapely import Point, LineString, box
from shapely.ops import unary_union
from scipy.spatial.transform import Rotation
sys.dont_write_bytecode=True
HERE=Path(__file__).resolve().parent;SCR=HERE/'.cache'/'alternative-witness';SCR.mkdir(parents=True,exist_ok=True)
PR='d44d9b2c31fcc0b1abb7d7878572e3f41baaa367';OLD='ffee2b904f1d0d367354ca3eb38b1cf09a3a2db8';NEW='64de7dae8d29b2a7648f5bee1cd248928729036e'
BASE='https://github.com/changxlu/nychackathon/blob/'+PR+'/';RAW='https://raw.githubusercontent.com/changxlu/nychackathon/'+PR+'/';D='assets/instruments/lod-scissors-checkpoint/';E=D+'evidence/cases/';S='assets/instruments/scissors/';LOCK={E+'mesh_io.py':'381dba56909287d1025ec10a7bf284b551b9d42b3055e3402d8d215f39ab0902',E+'integrate_case_margins.py':'2649062cd02c45d2cac841960fb4e82d6aa75d48b8344ddf6ecb2c3c41881597',S+'blade-interface.json':'f5977b9ec15c04e31cf91ce73bad040d85e9e04faa51d8b1ce89f8b4ad6bbc2d',S+'companion/scissors_contact_reference.json':'4a72e19e6933d1a19e74cef62a41c6285ed99fb8e7a0c5f03385c533fa6d7071',D+'scissors.glb.zip':'524e1f4b82de310ce72a6217d6dc70082d11b72ae964bf0cb6fda2d26883d0b0',D+'scissors_lod.glb.zip':'dc25e1aada882098de03ea60839dbe087bfccb90cb61546ff8ed01777a6c1966',E+'finished-margins.json':'7300b32eddd7a967b54964e93349862a6f6bafd5246f9c5f59cf41db4856e4a0'}
NEW_SHA='5f8315f55b3c081eb5ca2bce0548b33006715daf9b69212ef42844abf2e3ed85';GUARD=1e-7;BBTOL=2e-6

def sha(b):return hashlib.sha256(b).hexdigest()
def pin(path):
    p=SCR/path
    if not p.exists():
        pre=HERE/'.cache'/'release'/path;b=pre.read_bytes() if pre.is_file() else urllib.request.urlopen(RAW+path,timeout=40).read();assert sha(b)==LOCK[path];p.parent.mkdir(parents=True,exist_ok=True);p.write_bytes(b)
    assert sha(p.read_bytes())==LOCK[path];return p

def read_geometry():
    for f in ('mesh_io.py','integrate_case_margins.py'):pin(E+f)
    sys.path.insert(0,str(SCR/E));import mesh_io as glb;import integrate_case_margins as sealed
    inter=json.loads(pin(S+'blade-interface.json').read_bytes());contact=json.loads(pin(S+'companion/scissors_contact_reference.json').read_bytes());all_models={}
    for name,role in [('scissors','full'),('scissors_lod','lod')]:
        raw=name+'.glb';zpath=D+raw+'.zip'
        with zipfile.ZipFile(pin(zpath)) as z:
            assert z.namelist()==[raw];b=z.read(raw);assert sha(b)==inter[role+'_sha256']==contact[role+'_sha256']
        tmp=SCR/raw;tmp.write_bytes(b);a=sealed.read_aperture(tmp,inter,contact,role);doc,buf,h=glb.load(tmp);posed=copy.deepcopy(doc);sides={'scissors_jaw_left':-1,'scissors_jaw_right':1};theta=a['per_blade_open_deg'];alltri={};activetri={};polys=[];jawY=[]
        for n in posed['nodes']:
            if n.get('name') in sides:n['rotation']=Rotation.from_euler('x',theta*sides[n['name']],degrees=True).as_quat().tolist()
        for rec,M,pr in glb.instances(posed):
            ident=rec['node_path'];verts=glb.accessor(doc,buf,pr['attributes']['POSITION']).astype('f8')*1000;idx=glb.accessor(doc,buf,pr['indices']).reshape(-1,3);v=verts@M[:3,:3].T+M[:3,3]*1000;tri=v[idx];polys.append(sealed.projection(tri));key=ident+'::'+str(rec['primitive_index']);assert key not in alltri;alltri[key]=np.ascontiguousarray(tri[:,:,[2,1]])
            if ident.split('/')[-1] in sides:
                jawY.append(v[:,1]);reg,=[x for x in contact['regions'] if x['region_id'] in contact['active_pair'] and x['active_for_cut'] and x['visual_parent_path'].split('/')[-1]==ident.split('/')[-1]];faces=[]
                for item in reg['triangle_source_map']:
                    if item['visual_primitive']!=rec['primitive_index']:continue
                    q=np.asarray(item['polygon_jaw_local_m'])*1000@M[:3,:3].T+M[:3,3]*1000;faces.extend(q[[0,i,i+1]][:,[2,1]] for i in range(1,len(q)-1))
                activetri[key]=np.array(faces);assert len(activetri[key])>0
        # The rectangle's artificial Y edges lie OUTSIDE the connected interjaw component. Both visible
        # blades bridge the two Z cuts. Seed is the immutable center station from the blade interface.
        z0,z1=a['overlapping_active_z_mm'];y=np.hstack(jawY);lo=float(y.min()-1);hi=float(y.max()+1);rect=box(z0,lo,z1,hi);free=rect.difference(unary_union(polys));seed=Point(a['finite_disk_center_root_zy_mm']);part,=[p for p in shapely.get_parts(free) if p.contains(seed)];assert part.is_valid and part.bounds[1]>lo and part.bounds[3]<hi
        all_models[role]=(alltri,part,a,sha(b),zpath,activetri)
    return all_models

def cross(a,b):return a[...,0]*b[...,1]-a[...,1]*b[...,0]
def direct(pt,tri):
    # Direct distance to filled projected triangles, including boundary-only triangles, zero-length
    # segments and repeated vertices. A point inside a nondegenerate filled face has distance zero.
    p=np.array(pt);t=tri;e=np.roll(t,-1,axis=1)-t;power=(e*e).sum(axis=2);v=p-t;u=np.divide((v*e).sum(axis=2),power,out=np.zeros_like(power),where=power>0);near=t+np.clip(u,0,1)[:,:,None]*e;dist=np.linalg.norm(p-near,axis=2);sgn=cross(e,v);ar=cross(t[:,1]-t[:,0],t[:,2]-t[:,0]);inside=(np.abs(ar)>1e-14)&((sgn.min(1)>=-1e-12)|(sgn.max(1)<=1e-12));assert not inside.any(),'center inside a filled projected face';k,i=np.unravel_index(np.argmin(dist),dist.shape);return {'triangles':len(t),'edge_segments_checked':int(3*len(t)),'nondegenerate_faces_containing_center':int(inside.sum()),'distance_mm':float(dist[k,i]),'primitive_triangle_index':int(k),'edge_index':int(i),'nearest_zy_mm':near[k,i].tolist()}

def certify(pt,model):
    triangles,g,a,h,zpath,activetri=model;p=Point(pt);assert g.contains(p) and g.covers(LineString([a['finite_disk_center_root_zy_mm'],pt]));rr={k:direct(pt,t) for k,t in triangles.items()};lo,hi=a['overlapping_active_z_mm'];limits={k:v['distance_mm'] for k,v in rr.items()};limits.update(near_active_Z=float(pt[0]-lo),far_active_Z=float(hi-pt[0]));r=min(limits.values());assert abs(float(p.distance(g.boundary))-r)<2e-8;active_d={k:direct(pt,t)['distance_mm'] for k,t in activetri.items()};assert all(abs(v-limits[k])<2e-8 for k,v in active_d.items())
    return {'source':BASE+zpath,'glb_sha256':h,'radius_mm':r,'limiter':min(limits,key=limits.get),'near_active_Z_clearance_mm':limits['near_active_Z'],'far_active_Z_clearance_mm':limits['far_active_Z'],'total_triangles':sum(x['triangles'] for x in rr.values()),'total_projected_segments':sum(x['edge_segments_checked'] for x in rr.values()),'direct_by_render_primitive':rr,'distance_to_verified_active_bevel_each_jaw_mm':active_d}

def prove_upper(g,low):
    # Entire component bounding box, not a sampling grid. Signed distance to the boundary is
    # 1-Lipschitz. For each rectangle distance(midpoint)+half_diagonal bounds every disk center
    # in the rectangle, including boxes whose midpoint is outside. Keep a positive roundoff guard.
    stack=[g.bounds];upper=-math.inf;leaves=0;visited=0;b=g.boundary
    while stack:
        z0,y0,z1,y1=stack.pop();z=(z0+z1)/2;y=(y0+y1)/2;p=Point(z,y);v=float(p.distance(b))*(1 if g.covers(p) else -1);u=v+math.hypot(z1-z0,y1-y0)/2+GUARD;visited+=1
        if u<=low+BBTOL:
            upper=max(upper,u);leaves+=1;continue
        if z1-z0>y1-y0:stack.extend([(z0,y0,z,y1),(z,y0,z1,y1)])
        else:stack.extend([(z0,y0,z1,y),(z0,y,z1,y1)])
        assert visited<100000
    assert low<=upper<=low+BBTOL;return {'single_opening_optimum_lower_mm':low,'single_opening_optimum_upper_mm':upper,'terminal_boxes':leaves,'boxes_tested':visited,'bound_guard_mm':GUARD,'stop_interval_width_mm':BBTOL}

def choose_and_certify():
    models=read_geometry();g=models['full'][1];other=models['lod'][1];assert g.equals(other) or g.symmetric_difference(other).area<1e-12;common=g.intersection(other);seed=Point(models['full'][2]['finite_disk_center_root_zy_mm']);assert common.geom_type=='Polygon' and common.contains(seed);line=shapely.maximum_inscribed_circle(common,tolerance=1e-8);candidate=list(line.coords[0]);fine=min(certify(candidate,m)['radius_mm'] for m in models.values());bb=prove_upper(common,fine-GUARD);zr=[round(x,3) for x in candidate];cs={k:certify(zr,m) for k,m in models.items()};actual=min(x['radius_mm'] for x in cs.values());safe=math.floor((actual-GUARD)*1000)/1000;a=models['full'][2];lo,hi=a['overlapping_active_z_mm'];assert all(m[2]['overlapping_active_z_mm']==[lo,hi] for m in models.values());assert safe>0 and all(x['radius_mm']>=safe+GUARD for x in cs.values());return {'selection':'Only sealed full and LOD GLBs, verified contact map and blade interface were accessible to the geometric selection function. No case file, width, station, fit result or gate participates.','coordinates':'[Z,Y] root mm (not [Y,Z]); projection across ALL X. Absolute local X rotations: left -22 degrees, right +22 degrees.','angle_per_blade_degrees':a['per_blade_open_deg'],'hinge_root_z_mm':a['hinge_root_z_mm'],'old_center_root_zy_mm':a['finite_disk_center_root_zy_mm'],'old_center_clearance_mm':a['max_usable_centered_disk_radius_mm'],'common_continuous_active_root_z_mm':[lo,hi],'max_possible_radius_from_Z_alone_mm':(hi-lo)/2,'contact_map':BASE+S+'companion/scissors_contact_reference.json','blade_interface':BASE+S+'blade-interface.json','raw_geometry_only_candidate_zy_mm':candidate,'optimizer_numerical_tolerance_mm':1e-8,'shared_component_optimum_bracket':bb,'rounded_center_root_zy_mm':zr,'rounded_center_relative_to_hinge_zy_mm':[round(zr[0]-a['hinge_root_z_mm'],3),zr[1]],'direct_clearance_after_center_rounding_mm':actual,'safe_radius_downrounded_mm':safe,'distance_guard_before_floor_mm':GUARD,'witnesses':cs}

def compare(geo):
    # Case files are first opened HERE, after the shared center and safety radius are fixed.
    f=pin(E+'finished-margins.json');old=json.loads(f.read_bytes());nb=(HERE/'measurements.json').read_bytes();assert sha(nb)==NEW_SHA;n=json.loads(nb);assert n['case_pin']==NEW and n['original_case_pin']==OLD and n['release_pin']==PR;r=geo['safe_radius_downrounded_mm'];oldr=geo['old_center_clearance_mm'];out={}
    def row(d,r_need,bf,of):
        assert abs(oldr-r_need-of)<1e-9;return {'max_breadth_outward_mm':d,'required_radius_outward_mm':r_need,'fixed_band_total_margin_mm_unchanged':bf,'fixed_station_finite_reserve_mm_unchanged':of,'new_finite_reserve_mm_per_side':round(r-r_need,3),'feasible_at_shared_center':r>r_need}
    for k,scopes in old['case_margins'].items():
        key={};out[k]=key;key[OLD]={s:row(o['upper_bounded_breadth_mm'],o['upper_bounded_centered_disk_radius_mm'],o['primary_band_total_Y_margin_mm'],o['centered_finite_radial_margin_mm']) for s,o in scopes.items()};t=n['four_target_results'][k];as_new={s:t['current_families'][s] for s in ['authored_mesh_transverse','authored_sidecar']};as_new['active_runtime_fit']=t['active_runtime_conservative'];key[NEW]={s:row(o['D_up_mm'],o['R_up_mm'],o['band_total_margin_mm'],o['finite_per_side_margin_mm']) for s,o in as_new.items()}
    return {'old_case_pin':OLD,'old_radius_receipt_url':BASE+E+'finished-margins.json','old_radius_receipt_sha256':LOCK[E+'finished-margins.json'],'new_case_pin':NEW,'new_radius_receipt':'measurements.json','new_radius_receipt_sha256':NEW_SHA,'results':out}
if __name__=='__main__':
    cli=argparse.ArgumentParser(description=__doc__);cli.add_argument('--geometry-only',action='store_true');cli.add_argument('--out',type=Path,default=None);args=cli.parse_args();geo=choose_and_certify();r={'schema':'blade-disk-witness/1','geometry':geo}
    if not args.geometry_only:r['case_comparison']=compare(geo)
    dest=args.out or (SCR/'geometry-only.json' if args.geometry_only else HERE/'blade-center-witness.json');dest.write_text(json.dumps(r,indent=2,allow_nan=False)+'\n');print('center Z,Y:',geo['rounded_center_root_zy_mm'],'safe R mm:',geo['safe_radius_downrounded_mm'],'optimum bracket:',geo['shared_component_optimum_bracket']);print(dest)
