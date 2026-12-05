"""Compare full and LOD frames from the physical GLB, at closed, half and open. No Unity/PhysX or contact simulation."""
import json,sys,struct,hashlib,math
from pathlib import Path
import numpy as np
from scipy.spatial.transform import Rotation as R
def layout(path):
 b=path.read_bytes();n=struct.unpack_from('<I',b,12)[0];d=json.loads(b[20:20+n]); ns=d['nodes'];ids={x['name']:i for i,x in enumerate(ns)}; assert len(ids)==len(ns);children={k:[ns[i]['name'] for i in ns[id].get('children',[])] for k,id in ids.items()}; mt={}
 for node in ns:
  if 'matrix' in node:mat=np.array(node['matrix']).reshape(4,4).T
  else:
   mat=np.eye(4);mat[:3,:3]=R.from_quat(node.get('rotation',[0,0,0,1])).as_matrix()@np.diag(node.get('scale',[1,1,1]));mat[:3,3]=node.get('translation',[0,0,0])
  mt[node['name']]=mat
 return (d,mt,children)
def pose(file,spec,j):
 g,mt,ch=layout(file);angles={};
 for jaw in spec['jaws']:
  ang=(1-j)*jaw['closed_deg']+j*jaw['open_deg'];r=np.eye(4); r[:3,:3]=R.from_rotvec(np.deg2rad(ang)*np.array(jaw['axis'])).as_matrix();mt[jaw['node']]=mt[jaw['node']]@r;angles[jaw['node']]=ang
 out={}
 def walk(k,base):
  assert k not in out;out[k]=base@mt[k]
  for child in ch[k]:walk(child,out[k])
 for i in g['scenes'][g.get('scene',0)]['nodes']:walk(g['nodes'][i]['name'],np.eye(4))
 return out,angles,ch
if __name__=='__main__':
 root=Path(sys.argv[1]);report={}
 for name in ('grasper','clip_applier','hook','scissors'):
  d=root/name;s=json.loads((d/'tool.json').read_bytes());full=d/s['visual'];lod,=list((d/'lod').glob('*.glb'));rs=[];tip=None
  for j in [0,.5,1,0]:
   a,angles,cha=pose(full,s,j);b,_,chb=pose(lod,s,j);assert a.keys()==b.keys() and all(set(cha[k])==set(chb[k]) for k in a);err=max(float(np.abs(a[k]-b[k]).max()) for k in a);assert err<1e-7,(name,j,err);t=a[s['tip_node']][:3,3];assert tip is None or np.allclose(t,tip,atol=1e-12);tip=t;rs.append({'jaw':j,'degrees':angles,'tip_root_m':t.tolist(),'max_node_matrix_difference':err})
  report[name]={'poses':rs,'all_nodes_same_parents':True,'full_sha256':hashlib.sha256(full.read_bytes()).hexdigest(),'lod_sha256':hashlib.sha256(lod.read_bytes()).hexdigest(),'limit':'render-only LOD; full vs LOD node matrices; not a contact simulation'}
 print(json.dumps(report,indent=2))
