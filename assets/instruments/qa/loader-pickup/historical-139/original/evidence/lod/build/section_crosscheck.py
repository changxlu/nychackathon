"""Independent oracle on offset transects: intersect all projected input triangles DIRECTLY, merge 1D intervals.
Contrast these intervals with the exposed rational outline, including all holes. This QA is supplementary;
not used to select, simplify or remove any silhouette feature, nor to compute Hausdorff bounds.
"""
import argparse,json
from pathlib import Path
from concurrent.futures import ProcessPoolExecutor
import numpy as np
from silhouette import DIRS
from exact_outline import project
from scene import instances
from glb_io import GLB
from assemble import FULL,NAMES

def merge(lo,hi,tol):
 ix=np.argsort(lo,kind='stable');groups=[]
 for l,h in zip(lo[ix],hi[ix]):
  if h-l<=tol:continue
  if groups and l<=groups[-1][1]+tol:groups[-1][1]=max(h,groups[-1][1]);
  else:groups.append([l,h])
 return np.array(groups).reshape(-1,2)

def go(args):
 name,fn,t,j,d,repo=args;g=GLB(fn);prof=json.loads((repo/'assets'/'instruments'/t/'physics_profile.json').read_text());out,_=project(g,prof,j,d);D=np.array(d);U=np.cross(np.eye(3)[np.argmin(abs(D))],D);V=np.cross(D,U);B=np.stack([U/np.linalg.norm(U),V/np.linalg.norm(V)]).T;tri=np.concatenate([(v@B)[f] for _,_,v,f in instances(g,prof,j)]);maxerr=0.;cnt=0
 for ax in [0,1]:
  tx,ty=tri[:,:,ax],tri[:,:,1-ax];xx=np.roll(tx,-1,axis=1);yy=np.roll(ty,-1,axis=1);bx,by=out[:,:,ax],out[:,:,1-ax];mn,mx=tx.min(),tx.max()
  for frac in (np.arange(19)+.314159265359)/19.:
   x=mn+(mx-mn)*frac;hit=(tx<x)!=(xx<x);qi=np.where(hit.any(axis=1))[0];cross=hit[qi];assert (cross.sum(axis=1)==2).all();ii,jj=np.where(cross);i=qi[ii];ts=(ty[i,jj]+(x-tx[i,jj])*(yy[i,jj]-ty[i,jj])/(xx[i,jj]-tx[i,jj])).reshape(-1,2);truth=merge(ts.min(1),ts.max(1),1e-8);a=(bx[:,0]<x)!=(bx[:,1]<x);ix=np.where(a)[0];b=np.sort(by[ix,0]+(x-bx[ix,0])*(by[ix,1]-by[ix,0])/(bx[ix,1]-bx[ix,0]));assert len(b)%2==0;b=b.reshape(-1,2);measured=merge(b[:,0],b[:,1],1e-8)
   assert truth.shape==measured.shape,(name,t,j,d,ax,x,truth,measured);delta=float(abs(truth-measured).max()) if truth.size else 0.;assert delta<=1e-6,(name,t,j,d,ax,x,delta);maxerr=max(maxerr,delta);cnt+=1
 return dict(file=name,tool=t,jaw=j,direction=d,transects=cnt,max_abs_interval_endpoint_disagreement_mm=maxerr)
if __name__=='__main__':
 ap=argparse.ArgumentParser();ap.add_argument('--sources',type=Path,required=True);ap.add_argument('--lod',type=Path,required=True);ap.add_argument('--out',type=Path,required=True);ap.add_argument('--jobs',type=int,default=4);a=ap.parse_args();jobs=[(n+'.glb',folder/(n+'.glb'),t,j,d,a.sources/'repo') for t in FULL for n,folder in [(FULL[t],a.sources),(NAMES[t],a.lod)] for j in [0,.5,1] for d in DIRS]
 with ProcessPoolExecutor(max_workers=a.jobs) as pool:r=list(pool.map(go,jobs))
 a.out.write_text(json.dumps(dict(transects=sum(i['transects'] for i in r),max_abs_interval_endpoint_disagreement_mm=max(i['max_abs_interval_endpoint_disagreement_mm'] for i in r),merge_only_for_oracle_mm=1e-8,pass_mm=1e-6,rows=r),indent=2)+'\n')
