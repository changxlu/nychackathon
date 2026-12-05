"""Traverse all reachable mesh instances in selected glTF scene. All geometry calculations in mm."""
import numpy as np
from assemble import rot
from scipy.spatial.transform import Rotation

def instances(g,profile,jaw):
 j=g.j
 def walk(i,parent):
  n=j['nodes'][i];name=n['name'];
  if 'matrix' in n:M=np.reshape(n['matrix'],(4,4),order='F').astype(float)
  else:
   M=np.eye(4);M[:3,:3]=Rotation.from_quat(n.get('rotation',[0,0,0,1])).as_matrix()@np.diag(n.get('scale',[1,1,1]));M[:3,3]=n.get('translation',[0,0,0])
  deg=profile['input']['linear_deg_at_jaw_0_then_1'].get(name)
  if deg is not None:
   assert np.array_equal(M[:3,:3],np.eye(3));M[:3,:3]=rot(deg[0]+jaw*(deg[1]-deg[0]))
  M=parent@M
  if 'mesh'in n:
   m=j['meshes'][n['mesh']]
   for k,p in enumerate(m['primitives']):
    assert p.get('mode',4)==4;v=g.arr(p['attributes']['POSITION']).astype(float)
    if p.get('targets'):
     assert m['extras']['targetNames']==['Formed'];w0,w1=profile['input']['formed_weight']['gltf_weight_at_jaw_0_then_1'];v+=(w0+jaw*(w1-w0))*g.arr(p['targets'][0]['POSITION']).astype(float)
    yield name,k,(v@M[:3,:3].T+M[:3,3])*1000,g.arr(p['indices']).reshape(-1,3)
  for child in n.get('children',[]):yield from walk(child,M)
 for root in j['scenes'][j.get('scene',0)]['nodes']:yield from walk(root,np.eye(4))
