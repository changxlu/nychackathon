"""Bound the continuous bidirectional 3D surface Hausdorff error on the complete grasper jaws (mm).
An exact corresponding oriented triangle is zero. For every other source triangle, distance to any single
convex target triangle is convex; its maximum is bounded by distances of the three source corners to it.
Test nearest triangles at corners and centroid; refine the live triangles across their longest edge.
"""
import numpy as np, trimesh, json, argparse
from pathlib import Path
from glb_io import GLB
from assemble import FULL,NAMES

def directed(A,B,tol=1e-4):
 B=np.asarray(B);bits={t.tobytes() for t in B};A=np.asarray([t for t in A if t.tobytes() not in bits]);skipped=len(bits); mesh=trimesh.Trimesh(B.reshape(-1,3),np.arange(3*len(B)).reshape(-1,3),process=False); query=trimesh.proximity.ProximityQuery(mesh);l=0.;dead=0.;depth=0;total=0
 while len(A):
  total+=len(A);P=np.concatenate([A,A.mean(axis=1)[:,None,:]],axis=1);p,idx=np.unique(P.reshape(-1,3),axis=0,return_inverse=True)
  # Chunk to bound temporary R-tree candidate arrays.
  dist=[];fi=[]
  for pp in np.array_split(p,max(1,(len(p)+255)//256)):
   _,dd,ii=query.on_surface(pp);dist.extend(dd);fi.extend(ii)
  ds=np.array(dist)[idx].reshape(-1,4);ids=np.array(fi)[idx].reshape(-1,4);l=max(l,ds.max());U=np.full(len(A),np.inf)
  for i in range(4):
   t=B[ids[:,i]];err=np.maximum.reduce([np.linalg.norm(A[:,k]-trimesh.triangles.closest_point(t,A[:,k]),axis=1) for k in range(3)]);U=np.minimum(U,err)
  active=U>l+tol
  if (~active).any():dead=max(dead,U[~active].max())
  if not active.any():break
  A=A[active];side=np.linalg.norm(A-np.roll(A,-1,axis=1),axis=2).argmax(axis=1);i=np.arange(len(A));v,w,t=A[i,side],A[i,(side+1)%3],A[i,(side+2)%3];m=(v+w)*.5;A=np.concatenate([np.stack([v,m,t],axis=1),np.stack([m,w,t],axis=1)]);depth+=1;assert depth<48
 return dict(lower_mm=float(l),upper_mm=float(max(l,dead)),refinement_rounds=depth,source_subtriangles_examined=total)
if __name__=='__main__':
 ap=argparse.ArgumentParser();ap.add_argument('--sources',type=Path,required=True);ap.add_argument('--lod',type=Path,required=True);ap.add_argument('--out',type=Path,required=True);a=ap.parse_args();g=GLB(a.sources/(FULL['grasper']+'.glb'));l=GLB(a.lod/(NAMES['grasper']+'.glb'));out={}
 for (n,v,_,f),(_,w,_,h) in zip(g.parts(),l.parts()):
  if 'jaw_' not in n:continue
  X=v[f].astype(float)*1000;Y=w[h].astype(float)*1000;out[n]={label:directed(x,y) for label,x,y in [('full_to_low',X,Y),('low_to_full',Y,X)]};print(n,out[n],flush=True)
 a.out.write_text(json.dumps(dict(unit='mm',tolerance_mm=.0001,tools=out),indent=2)+'\n')
