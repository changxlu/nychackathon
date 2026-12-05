"""Add numerical frames to #147, do not change existing keys or the GLB. Intersect original positive finite polygons with a vertical plane through the moving datum. Use the maximal unsloped-change straight central segment, and also return the true full piecewise edge trace."""
import argparse,json,numpy as np
from pathlib import Path
from meshlib import getmeshes,sha,dump,rotx
from build_lod import FULL

def line_for(region,x):
 spans=[]
 for q in region['triangle_source_map']:
  poly=np.array(q['polygon_jaw_local_m'])*1000;hits=[]
  for a,b in zip(poly,np.roll(poly,-1,axis=0)):
   if (a[0]<x<b[0]) or (b[0]<x<a[0]):hits.append(a+(x-a[0])/(b[0]-a[0])*(b-a))
  if len(hits)==2:spans.append(sorted(hits,key=lambda p:p[2]))
 spans.sort(key=lambda r:r[0][2]);assert all(np.linalg.norm(a[1]-b[0])<1e-8 for a,b in zip(spans,spans[1:]));vertices=[spans[0][0]]+[b for a,b in spans];simple=[vertices[0]]
 for a,b,c in zip(vertices,vertices[1:],vertices[2:]):
  if np.linalg.norm(np.cross((b-a)/np.linalg.norm(b-a),(c-b)/np.linalg.norm(c-b)))>1.e-9:simple.append(b)
 simple.append(vertices[-1]);central=next([a,b] for a,b in zip(simple,simple[1:]) if a[2]<12.5<b[2]);return np.array(simple),np.array(central)

def augment(full,ref,old,dest):
 assert sha(full)==FULL;g,p=getmeshes(full);original=json.loads(Path(old).read_text());doc=dict(original);contact=json.loads(Path(ref).read_text());assert contact['visual_sha256']==FULL
 add={'schema_version':1,'purpose':'Offline simulator actions, not proxy/collision shapes. All lengths below in millimetres. No new GLB node. Each named frame is an existing child node with identity local rotation. Endpoints are ordered proximal to distal. The straight active line is a central subsegment of the full piecewise curved trace, not the chord joining the ends of the full trace.','space':'RH glTF tool root at handle/shaft junction; +Z distal, +Y up. q in [0,1] = open fraction; rest q=0. root(p,q) = hinge_root_mm + Rx(sign*22*q degrees) @ (datum_translation_blade_local_mm + p_frame_local_mm); frame axes rotate with blade.','full_visual_sha256':FULL,'hinge_root_mm':[0,0,330],'blades':{}};
 for side,n,sg in [('left','scissors_cutting_point',-1),('right','scissors_opposing_edge_point',1)]:
  reg=next(r for r in contact['regions'] if r.get('region_id')==side+'_finite_land');q=original['actual_moving_datum_locals'][n];pt=np.array(q['parent_local_m'])*1000;node=next(nd for nd in g['nodes'] if nd['name']==n);assert 'rotation' not in node and np.allclose(node['translation'],pt/1000,atol=1.e-14);names={o['name']:i for i,o in enumerate(g['nodes'])};jaw='scissors_jaw_'+side;assert names[n] in g['nodes'][names[jaw]]['children'];v,f,no=p[jaw];assert np.max(np.abs(np.array(q['barycentric'])@v[f[q['source_triangle']]]-pt))<1.e-9
  trace,end=line_for(reg,pt[0]);assert np.linalg.norm(np.cross(end[1]-end[0],pt-end[0]))<1e-8;assert abs(trace[0,2]-3)<1e-8 and abs(trace[-1,2]-22)<1e-8
  fr={'name':n,'node_path':q['parent_path']+'/'+n,'blade_node':jaw,'region_id':reg['region_id'],'datum_translation_blade_local_mm':pt.tolist(),'datum_rotation_blade_local_xyzw':[0,0,0,1],'signed_open_degrees':sg*22,'closed_datum_root_mm':(pt+[0,0,330]).tolist(),'active_straight_endpoints_frame_local_mm':(end-pt).tolist(),'active_straight_endpoints_blade_local_mm':end.tolist(),'active_straight_endpoints_root_closed_mm':(end+[0,0,330]).tolist(),'active_straight_length_mm':float(np.linalg.norm(end[1]-end[0])),'full_land_center_trace_blade_local_mm':trace.tolist(),'full_land_center_trace_endpoints_root_closed_mm':(trace[[0,-1]]+[0,0,330]).tolist(),'full_land_trace_length_mm':float(np.linalg.norm(np.diff(trace,axis=0),axis=1).sum()),'trace_width_is_not_blade_width':'X at land midline; finite surface has 0.18 mm transverse width; not all faces of this blade are active.'};add['blades'][side]=fr
 doc['cutting_frames']=add;dump(dest,doc);return doc
if __name__=='__main__':
 import sys
 augment(*map(Path,sys.argv[1:]))
