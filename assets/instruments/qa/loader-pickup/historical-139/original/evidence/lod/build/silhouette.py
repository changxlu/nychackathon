"""Continuous polygon outline comparison from the *actual* GLB bytes. No image rasterization."""
import os,sys,json,argparse,math,hashlib
from pathlib import Path
from concurrent.futures import ProcessPoolExecutor
import numpy as np,shapely as sh
from shapely.geometry import Polygon
from shapely.strtree import STRtree
from glb_io import GLB
from scene import instances
from assemble import FULL,NAMES
DIRS=[(1,0,0),(0,1,0),(0,0,1),(1,1,0),(1,-1,0),(1,0,1),(1,0,-1),(0,1,1),(0,1,-1),(1,1,1),(1,1,-1),(1,-1,1),(-1,1,1),(-1,2,1),(2,-1,3)]
from exact_outline import project
BAND=2e-8 # mm directed numerical bracket, excluding binary64 roundoff

def distance_seg(p,s):
 a=s[:,0];v=s[:,1]-a;t=np.clip(np.einsum('ij,ij->i',p-a,v)/np.einsum('ij,ij->i',v,v),0,1);return np.linalg.norm(p-a-v*t[:,None],axis=1)

def directed(A,B,band=BAND):
 tree=STRtree(sh.linestrings(B))
 def near(p):
  ii=tree.nearest(sh.points(p));return ii,distance_seg(p,B[ii]);
 p,q=A[:,0],A[:,1];ip,dp=near(p);iq,dq=near(q);L=max(dp.max(),dq.max());best=(p if dp.max()>=dq.max() else q)[np.argmax(dp if dp.max()>=dq.max() else dq)].tolist();dead=0.;iters=0
 while len(p):
  # point-to-a-FIXED-target-segment is convex on this interval. Each candidate bounds the complete interval, irrespective of nearest-feature switches.
  m=(p+q)*.5;im,dm=near(m);
  if dm.max()>L:L=dm.max();best=m[np.argmax(dm)].tolist()
  U=np.minimum.reduce([np.maximum(dp,distance_seg(q,B[ip])),np.maximum(dq,distance_seg(p,B[iq])),np.maximum(distance_seg(p,B[im]),distance_seg(q,B[im])),.5*(dp+dq+np.linalg.norm(q-p,axis=1))]);U=np.maximum(U,np.maximum(dp,dq));keep=U>L+band
  if np.any(~keep):dead=max(dead,U[~keep].max());
  if not np.any(keep):break
  p,q,m,ip,iq,im,dp,dq,dm=[v[keep] for v in [p,q,m,ip,iq,im,dp,dq,dm]];p,q=np.concatenate((p,m)),np.concatenate((m,q));ip,iq=np.r_[ip,im],np.r_[im,iq];dp,dq=np.r_[dp,dm],np.r_[dm,dq];iters+=1
  assert iters<64
 return {'lower_mm':float(L),'upper_mm':float(max(L,dead)),'witness_uv_mm':best,'bisection_rounds':iters}

def task(args):
 tool,jaw,d,sources,low=args;prof=json.load(open(sources/'repo'/'assets'/'instruments'/tool/'physics_profile.json'));a,ap=project(GLB(sources/(FULL[tool]+'.glb')),prof,jaw,d);b,bp=project(GLB(low/(NAMES[tool]+'.glb')),prof,jaw,d);ab=directed(a,b);ba=directed(b,a);return {'tool':tool,'jaw':jaw,'direction':list(d),'full_to_low':ab,'low_to_full':ba,'max_mm_lower':max(ab['lower_mm'],ba['lower_mm']),'max_mm_upper':max(ab['upper_mm'],ba['upper_mm']),'full_shape':ap,'lod_shape':bp}
if __name__=='__main__':
 ap=argparse.ArgumentParser();ap.add_argument('--sources',type=Path,required=True);ap.add_argument('--lod',type=Path,required=True);ap.add_argument('--out',type=Path,required=True);ap.add_argument('--jobs',type=int,default=4);ap.add_argument('--quick',action='store_true');a=ap.parse_args();jobs=[(t,j,d,a.sources,a.lod) for t in FULL for j in ([0] if a.quick else [0,.5,1]) for d in DIRS];out=[]
 with ProcessPoolExecutor(max_workers=a.jobs) as pool:
  for r in pool.map(task,jobs):
   print(r['tool'],r['jaw'],r['direction'],round(r['max_mm_upper'],8),'/ regions',r['full_shape']['exposed_atomic_segments'],r['lod_shape']['exposed_atomic_segments'],flush=True);out.append(r)
 report=dict(view_normal_axes='RH glTF XYZ; orthographic; antipodes share footprint',unit='mm',projection='exact rational silhouette union on binary64 posed input; no raster/grid',directed_interval_tolerance_mm=BAND,views=DIRS,rows=out)
 # Guard the floating Euclidean endpoint/nearest computations independently of the rational arrangement.
 guard=1.e-7; report['floating_guard_mm']=guard;report['quality_limits_mm']={'grasper':.65,'clip_applier':.35};report['files']={p.name:hashlib.sha256(p.read_bytes()).hexdigest() for tool in FULL for p in [a.sources/(FULL[tool]+'.glb'),a.lod/(NAMES[tool]+'.glb')]};report['pose_maxima']={}
 for t in FULL:
  report['pose_maxima'][t]={}
  for j in sorted({r['jaw'] for r in out if r['tool']==t}):
   rows=[r for r in out if r['tool']==t and r['jaw']==j];best=max(rows,key=lambda r:r['max_mm_upper']);lo=max(r['max_mm_lower'] for r in rows);hi=best['max_mm_upper'];assert hi-lo<=BAND+1.e-12 and hi+guard<=report['quality_limits_mm'][t],(t,j,lo,hi);assert not any(r[k]['sub_ulp_segments_collapsed'] for r in rows for k in ['full_shape','lod_shape']), 'unresolved sub-ulp segments';report['pose_maxima'][t][str(j)]={'lower_with_guard_mm':max(0.,lo-guard),'upper_with_guard_mm':hi+guard,'max_mm_rounded_6dp':round(.5*(hi+lo),6),'worst_view':best['direction'],'witness_direction':('full_to_low' if best['full_to_low']['lower_mm']>=best['low_to_full']['lower_mm'] else 'low_to_full')}
 a.out.write_text(json.dumps(report,indent=2)+'\n')
