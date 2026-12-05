"""Reread both GLBs, verify actual triangle bytes, semantic markers, posed frame transforms, positive cut land trace and fixed hardware; both versions use the same evidence, never replace a #147 blade with #139 geometry."""
import argparse,json,hashlib,itertools,math
import numpy as np
from pathlib import Path
from meshlib import *
from case_poses import stims,solid_dist,SIDES
from mesh_io import load,accessor,instances
from build_lod import FULL
from cutting_frames import line_for

LOD='c73c1f54d28f44d52c1797bbc3f5875ed60cd9b6ba3fe9d35f566085bd2efcb7'
def validate(full,lod,frames,authored,contacts,output):
 fr=json.loads(frames.read_text());old=json.loads(authored.read_text());c=json.loads(contacts.read_text());assert sha(authored)=='10889fa484fd5637e83dd156f0b3abd735ac56363624e980e8e88f81d6faf0c2'; assert all(fr[k]==v for k,v in old.items()) and set(fr)-set(old)=={'cutting_frames'};assert fr['asset_sha256']==c['visual_sha256']==sha(full)==FULL and sha(lod)==LOD
 geom=[getmeshes(p) for p in [full,lod]];fg,lg=[a[0] for a in geom];assert fg['nodes']==lg['nodes'] and fg['materials']==lg['materials'] and fg['scenes']==lg['scenes'];q={};nodes=fg['nodes'];ids={n['name']:i for i,n in enumerate(nodes)};parents={nodes[i]['name']:n['name'] for n in nodes for i in n.get('children',[])};assert parents['scissors_closed_tip_ref']=='scissors_root' and parents['scissors_distal_tip']=='scissors_jaw_left'
 for tier,(path,(g,parts)) in enumerate(zip([full,lod],geom)):
  d,b,h=load(path);rr={'sha256':h,'parts':{},'marker_parent':parents,'all_pair_solid_check':{}};states,rad=stims(g,parts);nt=sum(len(f) for v,f,no in parts.values());assert nt==[6276,2498][tier];rr['triangles']=nt
  for rec,M,pr in instances(d):
   name=rec['node_path'].split('/')[-1];v,f,no=parts[name];mm=unit_mesh(v,f);assert mm.is_volume and mm.is_watertight and mm.is_winding_consistent and mm.area_faces.min()>1e-9;assert np.max(np.abs(np.linalg.norm(no,axis=1)-1))<.0001
   rr['parts'][name]={'triangles':len(f),'euler_number':mm.euler_number,'components':len(mm.split()),'mm3':mm.volume,'min_area_mm2':mm.area_faces.min(),'raw_accessor_sha256':{k:hashlib.sha256(np.ascontiguousarray(accessor(d,b,i)).tobytes()).hexdigest() for k,i in [('position',pr['attributes']['POSITION']),('normal',pr['attributes']['NORMAL']),('indices',pr['indices'])]}}
  tol=1e-7;worst=0.;worst_surface=0.
  for side,sgn in SIDES.items():
   fside=fr['cutting_frames']['blades'][side];marker=fside['name'];jaw='scissors_jaw_'+side;reg=next(r for r in c['regions'] if r.get('region_id')==side+'_finite_land');assert reg['active_for_cut'];assert parents[marker]==jaw and parents[jaw]=='scissors_root';node=nodes[ids[marker]];assert node['extras']['active_side']==side and node['extras']['role']=='finite_land_witness';mt=np.array(node['translation'])*1000;assert np.max(abs(mt-fside['datum_translation_blade_local_mm']))<tol;tri_ids=[p['visual_triangle_index'] for p in reg['triangle_source_map']];v,f,no=parts[jaw];assert node['extras']['source_triangle'] in tri_ids;assert np.linalg.norm(np.array(node['extras']['barycentric'])@v[f[node['extras']['source_triangle']]]-mt)<tol
   trc,line=line_for(reg,mt[0]);assert np.allclose(line,fside['active_straight_endpoints_blade_local_mm'],atol=1e-9) and np.allclose(trc,fside['full_land_center_trace_blade_local_mm'],atol=1e-9);assert np.max(abs(line-np.array(fside['active_straight_endpoints_frame_local_mm'])-mt))<tol
   # All 257 points along each full center-trace segment on a listed actual triangle + clipped positive polygon, not just chord endpoints on the material.
   for a,b in zip(trc[:-1],trc[1:]):
    ticks=np.linspace(a,b,257);tids=np.array(tri_ids);faces=v[f[tids]];pts=[]
    for pos in ticks:
     closest=tr.triangles.closest_point(faces,np.broadcast_to(pos,(len(faces),3)));dd=np.linalg.norm(closest-pos,axis=1);idx=int(np.argmin(dd));assert dd[idx]<1e-7 and 3-1e-8<=pos[2]<=22+1e-8;worst_surface=max(worst_surface,float(dd[idx]))
   for deg in [0,11,22]:
    m=rotx(deg*sgn);now=m@mt+[0,0,330];want=np.array(fr['pose_reference_root_m'][str(deg)][marker])*1000;w=float(np.linalg.norm(now-want));assert w<tol;worst=max(worst,w)
    for item in ['scissors_distal_tip','scissors_hinge_center','scissors_closed_tip_ref']:
     nn=nodes[ids[item]];p=np.array(nn['translation'])*1000;par=parents[item];got=rotx((-deg if par.endswith('_left') else deg))@p+[0,0,330] if 'jaw_' in par else p;assert np.linalg.norm(got-np.array(fr['pose_reference_root_m'][str(deg)][item])*1000)<tol
  rr['max_land_center_trace_surface_residual_mm']=worst_surface;rr['max_cut_marker_pose_error_mm']=worst;rr['sampled_steps_per_trace_segment']=257
  for deg in [0,11,22]:
   ds={};
   for a,bb in itertools.combinations(parts,2):
    A=states[deg][a];B=states[deg][bb];vol=(A^B).volume();gap=solid_dist(A,B);ds[a+'/'+bb]={'gap_mm':gap,'intersection_volume_mm3':vol};contact={a,bb} in [{'scissors_shaft','scissors_handle'},{'scissors_shaft','scissors_clevis'}];assert (gap<2.e-5 and vol<.001) if contact else (gap>.001 and vol<1e-7),(deg,a,bb,gap,vol)
   rr['all_pair_solid_check'][str(deg)]=ds
  q['LOD' if tier else 'full']=rr
 for n in geom[0][1]:
  p1,p2=[q[k]['parts'][n] for k in ['full','LOD']];assert (p1['components'],p1['euler_number'])==(p2['components'],p2['euler_number']);
  if n not in ['scissors_handle','scissors_clevis']:assert p1['raw_accessor_sha256']==p2['raw_accessor_sha256']
 q['fixed_reference_note']='scissors_closed_tip_ref is a fixed VIRTUAL axial anchor. scissors_distal_tip is an actual moving left-blade vertex. The left cutting / right opposing finite markers are separate children. Both visuals have exact same semantic nodes, parents, matrices, child order, materials, scenes and working-blade accessor payloads (including triangle index/order). No marker invention, no #139 scissors GLB used.';dump(output,q)
if __name__=='__main__':
 import sys;validate(*map(Path,sys.argv[1:]))
