"""Export a diagnostic NUMERIC tape from externally provided full GLBs + tool.json, not from the locator generator.
Use: python export_glb_tape.py /absolute/to/hydrated/assets/instruments /tmp/poses.csv [path-to-tool-json-instruments]
Requires numpy and scipy. CSV never contains mesh or case assets. No Unity/PhysX execution."""
import pprint,json,struct,hashlib,sys,csv,math
from pathlib import Path
import numpy as np
from scipy.spatial.transform import Rotation
root=Path(sys.argv[1]); descriptors=Path(sys.argv[3]) if len(sys.argv)>3 else root
H=np.diag([-1,1,1,1]);Q=Rotation.from_euler('x',-90,degrees=True).as_matrix()
rigs={}; expected={'grasper':'742323c70b0350ac61045e561854599f7ca0724a432688e70e6b00025bbc195e','scissors':'cb07db253de5092560ab8da08990a166f0a64d0ca382c1f09224e939a725f6c1'}
for stem in expected:
 cfg=json.loads((descriptors/stem/'tool.json').read_text());raw=(root/stem/cfg['visual']).read_bytes();assert hashlib.sha256(raw).hexdigest()==expected[stem];g=json.loads(raw[20:20+struct.unpack_from('<I',raw,12)[0]]);nodes=g['nodes'];by={n['name']:i for i,n in enumerate(nodes)};parent={c:i for i,n in enumerate(nodes) for c in n.get('children',[])}
 def mat(i):
  n=nodes[i];m=np.eye(4)
  if 'matrix' in n:m=np.array(n['matrix']).reshape(4,4).T
  else:m[:3,:3]=Rotation.from_quat(n.get('rotation',[0,0,0,1])).as_matrix()@np.diag(n.get('scale',[1,1,1]));m[:3,3]=n.get('translation',[0,0,0])
  return mat(parent[i])@m if i in parent else m
 def read(name):return H@mat(by[name])@H
 tip=read(cfg['tip_node'])[:3,3];jaw=cfg['jaws'];markers=['left_contact_ref','right_contact_ref'] if stem=='grasper' else ['scissors_cutting_point','scissors_opposing_edge_point'];w=sum(read(k)[:3,3] for k in markers)/2
 js=[]
 for j,m in zip(jaw,markers):
  assert nodes[parent[by[m]]]['name']==j['node']; M=read(j['node']); assert np.allclose(np.linalg.det(M[:3,:3]),1);axis=np.array(j['axis'])*[1,-1,-1];js.append((M,axis,j['open_deg'],j['closed_deg']))
 rigs[stem]=(tip,w,js);print(stem,'sha256',expected[stem],'fixed_tip_root',tip,'work_root',w)
with open(sys.argv[2],'w') as f:
 wr=csv.writer(f);o=[1.,1.,1.]
 for tick in range(540):
  aim=[np.array([-.009,0.,0.]),np.array([.009,0.,0.]),np.zeros(3)];closed=[False]*3
  if tick<396:aim[2][1]=(tick//44-4)*.002;closed[2]=8<=tick%44<27
  else:
   aim[2][0]=.022;closed[:2]=[True,True];t=np.clip((tick-396-25)/68,0,1);aim[0][0]-=.0025*t;aim[1]+=[.005*t,0,-.001*t]
  for i in range(3):
   tip,w,js=rigs['scissors' if i==2 else 'grasper'];o[i]=max(0,o[i]-8/120) if closed[i] else min(1,o[i]+8/120);host=aim[i]-Q@(w-tip);result=[tick,i,int(closed[i]),o[i]]
   for M,axis,deg,closedDeg in js:
    value=closedDeg+(deg-closedDeg)*o[i];p=host+Q@(M[:3,3]-tip);rot=Rotation.from_matrix(Q@M[:3,:3]@Rotation.from_rotvec(np.radians(value)*axis).as_matrix()).as_quat();result.extend(p);result.extend(rot)
   wr.writerow(result)
