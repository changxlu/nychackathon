"""Reduce only the authenticated canonical render meshes. No animation, remount, skinner, or collider changes."""
import argparse,copy,hashlib,subprocess,json,math,struct
from pathlib import Path
import numpy as np
from glb_io import GLB
HERE=Path(__file__).resolve().parent
FULL={'grasper':'grasper_closed','clip_applier':'clip_applier'}
NAMES={'grasper':'grasper_closed_lod','clip_applier':'clip_applier_lod'}
SHA={'grasper':'742323c70b0350ac61045e561854599f7ca0724a432688e70e6b00025bbc195e','clip_applier':'7fa6c49bf0c430ec24d50fabdc72cac9dbc2a776a47b82979679977ad011b9b5'}
# Authored +X rotation; opposite jaws share the same index topology in the grasper.
def rot(a):
 a=np.deg2rad(a);c,s=np.cos(a),np.sin(a);return np.array([[1,0,0],[0,c,-s],[0,s,c]])
# Lock oriented triangles intersecting the distal cap and the entire zero-plane contact skin.
TIP_Z_MM=22.4
def protected(v,f):
 tri=v.astype(np.float64)[f];return (tri[:,:,2].max(axis=1)>=TIP_Z_MM/1000) | np.all(tri[:,:,1]==0,axis=1)
def convert(tool,src,dest):
 g=GLB(src);assert hashlib.sha256(g.bytes).hexdigest()==SHA[tool]
 # Per-visible-primitive budgets; do not count only unique scene meshes. Clip vertex/morph streams untouched.
 targets={'grasper':[80,168,740,740,770], 'clip_applier':[280,None,None,180,1218,None]}[tool]
 work=[];parts=list(g.parts());mirrored={};reweld={};
 for i,(name,v,n,f) in enumerate(parts):
  if targets[i] is None: continue
  if tool=='grasper' and i==3:
   assert np.array_equal(f,parts[2][3]) and np.array_equal(v*np.array([-1,-1,1]),parts[2][1]);mirrored[name]=parts[2][0];continue
  if name=='clip_applier_handle':
   # The reference duplicates vertices for shading seams. Solve on its actual connected topology;
   # map every surviving corner back to one of that position's original source normals afterward.
   V,I=np.unique(v,axis=0,return_inverse=True);I=I.ravel();N=np.zeros_like(V);np.add.at(N,I,n);N/=np.maximum(np.linalg.norm(N,axis=1,keepdims=True),1e-20);reweld[name]=(V,I);v,n,f=V,N,I[f]
  lock=np.zeros(len(v),dtype=np.uint8)
  def extrema(positions):
   lock[np.argmin(positions,axis=0)]=1;lock[np.argmax(positions,axis=0)]=1
  extrema(v)
  if tool=='grasper' and 'jaw_' in name:
   lock[f[protected(v,f) | (v[f,1]==0).any(1)].ravel()]=1
   for a in [12.5,25]:extrema(v.astype(float)@rot(a).T)
  work.append(dict(name=name,idx=f.ravel().tolist(),pos=v.ravel().tolist(),nrm=n.ravel().tolist(),locked=lock.tolist(),target=targets[i],nweight=.08 if name=='grasper_handle' else .01 if 'jaw_' in name else .011 if name=='clip_applier_handle' else .01))
 inds=json.loads(subprocess.run(['node',str(HERE/'simplify.mjs')],input=json.dumps(work),text=True,capture_output=True,check=True).stdout)
 for dst,ref in mirrored.items():inds[dst]=inds[ref]
 j=copy.deepcopy(g.j);j['asset']['generator']='Canonical render LOD; meshoptimizer 1.0.1; original named rig';j['bufferViews']=[];j['accessors']=[];bin=bytearray()
 def push(arr,typ,ct,target,need_range=False):
  nonlocal bin
  while len(bin)%4:bin.append(0)
  offset=len(bin);data=arr.tobytes(order='C');bin+=data;v=len(j['bufferViews']);j['bufferViews'].append(dict(buffer=0,byteOffset=offset,byteLength=len(data),target=target));a=dict(bufferView=v,componentType=ct,count=len(arr),type=typ)
  if need_range:a.update(min=arr.min(axis=0).reshape(-1).tolist(),max=arr.max(axis=0).reshape(-1).tolist())
  j['accessors'].append(a);return len(j['accessors'])-1
 for i,(name,v,n,f) in enumerate(parts):
  old=g.j['meshes'][i]['primitives'][0];p=j['meshes'][i]['primitives'][0];assert set(old['attributes'])=={'POSITION','NORMAL'}
  if name in inds:
   info=inds[name];updated=isinstance(info,dict)
   if updated:
    # The fixed grasper handle's QEM-optimal positions minimize oblique error. Keep all per-axis bounds exact.
    p1=np.array(info['points'],dtype='<f4').reshape(-1,3);n1=np.array(info['normals'],dtype='<f4').reshape(-1,3);p1=np.clip(p1,v.min(0),v.max(0));n1=n1/np.maximum(np.linalg.norm(n1,axis=1,keepdims=True),1e-20)
    info=info['indices']
   faces=np.array(info,dtype=int).reshape(-1,3)
   if name in reweld:
    V,I=reweld[name];norm=np.cross(V[faces[:,1]]-V[faces[:,0]],V[faces[:,2]]-V[faces[:,0]]).astype(float);corners=np.empty_like(faces);groups=[np.flatnonzero(I==k) for k in range(len(V))]
    for k,row in enumerate(faces):
     for c,vi in enumerate(row):
      ids=groups[vi];corners[k,c]=ids[int(np.argmax(n[ids].astype(float)@norm[k]))]
    faces=corners
   used,idx=np.unique(faces,return_inverse=True);idx=idx.reshape(-1,3).astype('<u2')
  else:used=np.arange(len(v));idx=f.astype('<u2')
  # Moving parts use original positions/normals. Only the static grasper handle permits QEM updates.
  for key in old['attributes']:
   values=(p1 if key=='POSITION' else n1) if name in inds and updated else g.arr(old['attributes'][key]);p['attributes'][key]=push(values[used],'VEC3',5126,34962,key=='POSITION')
  p['indices']=push(idx.reshape(-1,1),'SCALAR',5123,34963)
  for ti,t in enumerate(old.get('targets',[])):
   for k,ai in t.items():p['targets'][ti][k]=push(g.arr(ai)[used],'VEC3',5126,34962,k=='POSITION')
  print(name,len(idx),end='; ')
 while len(bin)%4:bin.append(0)
 j['buffers']=[{'byteLength':len(bin)}];jb=json.dumps(j,separators=(',',':'),allow_nan=False).encode();jb+=b' '*(-len(jb)%4);blob=struct.pack('<4sIIII',b'glTF',2,28+len(jb)+len(bin),len(jb),0x4e4f534a)+jb+struct.pack('<II',len(bin),0x004e4942)+bin
 dest.write_bytes(blob);print('\n',dest,len(blob),hashlib.sha256(blob).hexdigest())
if __name__=='__main__':
 ap=argparse.ArgumentParser();ap.add_argument('--sources',type=Path,required=True);ap.add_argument('--out',type=Path,required=True);a=ap.parse_args();a.out.mkdir(parents=True,exist_ok=True)
 for tool,fn in FULL.items():convert(tool,a.sources/(fn+'.glb'),a.out/(NAMES[tool]+'.glb'))
