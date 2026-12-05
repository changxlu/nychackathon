"""Byte-identity, root/pose bounds, topology and render-budget gates on final input bytes."""
from pathlib import Path
from collections import Counter
import json,hashlib,argparse
import numpy as np,trimesh
from glb_io import GLB
from assemble import FULL,NAMES,SHA,TIP_Z_MM
from scene import instances
sha=lambda x:hashlib.sha256(x).hexdigest()
def bbox(a):return np.stack((a.min(axis=0),a.max(axis=0)))
def stable(o):return sha(json.dumps(o,sort_keys=True,separators=(',',':')).encode())
def attrs(g,i):
 m=g.j['meshes'][i];p=m['primitives'][0];d=dict(p['attributes']);d['indices']=p['indices'];d.update({f'target_{i}_{k}':v for i,t in enumerate(p.get('targets',[])) for k,v in t.items()});return {k:sha(g.arr(v).tobytes()) for k,v in d.items()}
def tri_bytes(v,n,f,sel):return Counter(v[t].tobytes()+n[t].tobytes() for t in f[sel])
def topo(v,f):
 V,I=np.unique(v,axis=0,return_inverse=True);m=trimesh.Trimesh(V.astype(float)*1000,I.reshape(-1)[f],process=False);comps=m.split(only_watertight=False);return dict(components=len(comps),euler=int(m.euler_number),closed=bool(m.is_watertight),consistent_winding=bool(m.is_winding_consistent),positive_volume=bool(m.volume>0),zero_area=int(np.count_nonzero(m.area_faces==0)))
def audit(src,low):
 out={}
 for t,fn in FULL.items():
  g=GLB(src/(fn+'.glb'));l=GLB(low/(NAMES[t]+'.glb'));fp=src/'repo'/'assets'/'instruments'/t;profile=json.loads((fp/'physics_profile.json').read_text());frames=json.loads((fp/'frames.json').read_text());assert sha(g.bytes)==SHA[t] and sha((fp/'frames.json').read_bytes())==profile['assets']['loose_frames_sha256'];assert frames['hinge_center_mm']==[0,0,330.0];assert all(g.j[k]==l.j[k] for k in ['scene','scenes','nodes','materials']);assert g.j.get('animations',[])==l.j.get('animations',[])==[];assert len(g.j['meshes'])==len(l.j['meshes']);parts={};poses={};
  for i,((n,v,nm,f),(m,w,wm,h)) in enumerate(zip(g.parts(),l.parts())):
   assert n==m;assert np.array_equal(bbox(v),bbox(w));tg,tl=topo(v,f),topo(w,h);assert tg==tl and tl['zero_area']==0 and tl['closed'] and tl['consistent_winding'] and tl['positive_volume'],(n,tg,tl);a=g.j['meshes'][i];b=l.j['meshes'][i];assert {k:o for k,o in a.items() if k!='primitives'}=={k:o for k,o in b.items() if k!='primitives'};assert a['primitives'][0].get('material')==b['primitives'][0].get('material');d=parts[n]=dict(full_triangles=len(f),lod_triangles=len(h),local_bounds_m=bbox(v.astype(float)).tolist(),bounds_exact=True,topology_lod_equals_full=tl)
   if t=='grasper' and '_jaw_' in n:
    sets={'terminal_cap_all_faces_intersecting_z_ge_cut':lambda p,fi:p.astype(float)[fi,2].max(1)>=TIP_Z_MM*.001,'canonical_inward_grip_plane':lambda p,fi:np.all(p[fi,1]==0,axis=1)}
    for key,get in sets.items():
     s,u=get(v,f),get(w,h);cv,lv=tri_bytes(v,nm,f,s),tri_bytes(w,wm,h,u);assert cv==lv;d[key]=dict(count=int(s.sum()),same_ordered_corners_normals_multiset=True,full_ordinal_count_unchanged=sum(1 for i in np.flatnonzero(s) if i<len(h) and u[i] and v[f[i]].tobytes()+nm[f[i]].tobytes()==w[h[i]].tobytes()+wm[h[i]].tobytes()),triangle_bytes_multiset_sha256=sha(b''.join(sorted(cv.elements()))))
   if t=='clip_applier' and (n.endswith('_clip') or '_jaw_' in n):
    assert attrs(g,i)==attrs(l,i);d['unchanged_accessor_payload_sha256']=attrs(l,i)
  for j in [0.,.5,1.]:
   G=list(instances(g,profile,j));L=list(instances(l,profile,j));total=sum(len(f) for _,_,_,f in L);assert total==2498 and total<=2500;per={}
   for (n,k,p,f),(_,_,q,h) in zip(G,L):
    a,b=bbox(p[f.ravel()]),bbox(q[h.ravel()]);assert np.array_equal(a,b),(t,j,n,a,b);per[n]=dict(exact_full_and_low_aabb_root_mm=a.tolist(),triangles=len(h))
   a,b=bbox(np.concatenate([p[f.ravel()] for _,_,p,f in G])),bbox(np.concatenate([q[h.ravel()] for _,_,q,h in L]));assert np.array_equal(a,b);poses[str(j)]=dict(exact_full_and_low_scene_aabb_root_mm=a.tolist(),bounds_max_abs_diff_mm=0,full_triangle_instances=sum(len(f) for _,_,_,f in G),low_triangle_instances=total,rendered_primitive_instances=len(L),per_instance=per)
  out[t]=dict(canonical_sha256=sha(g.bytes),lod_sha256=sha(l.bytes),bytes=len(l.bytes),selected_scene=l.j['scene'],scene_and_node_json_equal=True,nodes_sha256_canonical_compact_sorted_json=stable(l.j['nodes']),node_names_by_index=[n['name'] for n in l.j['nodes']],materials_equal=True,animation_channels=0,grasper_distal_cut_local_mm=TIP_Z_MM if t=='grasper' else None,profile_sha256=sha((fp/'physics_profile.json').read_bytes()),frames_sha256=sha((fp/'frames.json').read_bytes()),parts=parts,poses=poses)
 return out
if __name__=='__main__':
 ap=argparse.ArgumentParser();ap.add_argument('--sources',type=Path,required=True);ap.add_argument('--lod',type=Path,required=True);ap.add_argument('--out',type=Path,required=True);a=ap.parse_args();a.out.write_text(json.dumps(audit(a.sources,a.lod),indent=2)+'\n')
