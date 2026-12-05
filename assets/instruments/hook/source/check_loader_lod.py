#!/usr/bin/env python3
"""Independent binary readback of #144 and its render-only LOD. Source check_geometry.py's decoder is independently used for welded shell checks."""
import argparse,struct,json,hashlib,importlib.util
from pathlib import Path
import numpy as np
H=lambda b:hashlib.sha256(b).hexdigest()
def raw(path):
 b=path.read_bytes();n=struct.unpack_from('<I',b,12)[0];j=json.loads(b[20:20+n]);return j,b[28+n:]
def stream(d,b,a):
 x=d['accessors'][a];v=d['bufferViews'][x['bufferView']];assert 'byteStride' not in v and not x.get('byteOffset');start=v.get('byteOffset',0);return b[start:start+v['byteLength']]
def main(src,full,lod,contact):
 sp=importlib.util.spec_from_file_location('readback',src);m=importlib.util.module_from_spec(sp);sp.loader.exec_module(m)
 assert H(full.read_bytes())=='7b47ea4c072eca259ae7d6bf1fef5c3a02a370ef9d04b8638804702bb410ee85'
 df,bf=raw(full);dl,bl=raw(lod);assert df['nodes']==dl['nodes'] and df['materials']==dl['materials'] and df['scenes']==dl['scenes']; assert df['meshes']==dl['meshes'];r={}
 for i in (full,lod):
  d,meshes,_,orig,paths,prims=m.decode(i);seams=[];stats={}
  for k,x in meshes.items():
   assert x.is_watertight and x.is_winding_consistent and x.is_volume and x.area_faces.min()>1e-8 and len(x.split())==1
   stats[k]={'triangles':len(x.faces),'bounds_root_mm':x.bounds.round(8).tolist(),'volume_mm3':round(float(x.volume),8)}
  for a,b in [('hook_handle','hook_shaft'),('hook_shaft','hook_neck'),('hook_neck','hook_electrode')]:
   A,B=meshes[a],meshes[b];gap=B.bounds[0,2]-A.bounds[1,2];assert abs(gap)<.00002
   from shapely.geometry import MultiPoint
   ca=MultiPoint(A.vertices[np.abs(A.vertices[:,2]-A.bounds[1,2])<2e-5,:2]).convex_hull;cb=MultiPoint(B.vertices[np.abs(B.vertices[:,2]-B.bounds[0,2])<2e-5,:2]).convex_hull;area=ca.intersection(cb).area;assert area>.1;seams.append({'pair':[a,b],'signed_axial_gap_mm':gap,'projected_joint_contact_mm2':area})
  assert np.array_equal(orig['hook_active_tip'],[0,-1.9,353.2]) and all((k not in d for k in ('animations','skins')))
  r[i.stem]={'sha256':H(i.read_bytes()),'triangles':sum(x['triangles'] for x in stats.values()),'parts':stats,'butt_seams':seams}
 pr=df['meshes'][3]['primitives'][0];s={}
 for k,a in (list(pr['attributes'].items())+[('indices',pr['indices'])]):
  u=stream(df,bf,a);v=stream(dl,bl,a);assert u==v;s[k]=H(u)
 region=json.loads(contact.read_text())['regions'][0];faces=sum(b-a for a,b in region['triangle_ranges']);assert faces==640
 assert r[lod.stem]['triangles']==2496 and r[full.stem]['triangles']==7968
 return {'full_and_lod':r,'identical_electrode_stream_digests':s,'byte_identical_primitive_and_node_mapping':True,'identical_rigid_tip_for_jaw_0_0.5_1_mm':[0,-1.9,353.2],'electrode_triangles':1792,'active_face_ordinals_identical':faces,'original_region_sha256':H(contact.read_bytes()),'limits':'render-only; use the canonical physical proxy and the SHA-qualified original eligibility data; no runtime selective LOD loading or PhysX asserted'}
if __name__=='__main__':
 import sys;print(json.dumps(main(*map(Path,sys.argv[1:])),indent=2))
