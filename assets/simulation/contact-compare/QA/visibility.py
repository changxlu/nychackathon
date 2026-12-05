"""Independent source reconstruction of ContextOrganClearance: 19 eyes, 20 field points.
Any triangle-segment intersection can be seen by a front-face ray from one end; portal vein has stock capsule chain instead."""
from case_fixture import *
from scipy.spatial.distance import cdist

def context(mesh,A):
 p=A['pivot'];cam=A['camera'];q=look(p-cam);dist=norm(p-cam); eyes=[cam,cam+q.apply(Z*.6*dist),cam-q.apply(Z*.8*dist)];
 for k in range(8):
  x=.6*dist*np.cos(k*np.pi/4);y=.6*dist*np.sin(k*np.pi/4);eyes+= [cam+q.apply([x,y,z]) for z in [0,.6*dist]]
 gb=mesh['gallbladder'].v;v=axis(gb);ix=np.argsort(gb@v)[[0,-1]];neck=gb[ix[np.argmin(norm(gb[ix]-p))]];pts=[p,neck,A['fundus'],A['home'],A['lhome']];
 for n in ['cystic_duct','cystic_artery','common_bile_duct']:pts.extend(centerline(mesh[n].v)[::6])
 src=np.array([e for e in eyes for _ in pts]);target=np.vstack([pts for _ in eyes]);vis=[];hidden=[];hits={}
 for n in [n for n in mesh if n not in NAMES]:
  m=mesh[n];rr=m.bvh.intersect_ray(m.v,m.f,src,target-src);h=sum(any(1e-7<p[1]<1-1e-7 for p in row) for row in rr)
  if n=='portal_vein_and_splenic_vein':
   l=centerline(m.v);u=np.diff(l,axis=0);den=np.sum(u*u,axis=-1);v=m.v[:,None]-l[:-1];proj=l[:-1]+np.clip(np.sum(v*u,axis=-1)/den,0,1)[:,:,None]*u;r=np.mean(np.min(norm(m.v[:,None]-proj),axis=1));h=0
   # #188: 8 equal-arc capsules. At 24 resampled centreline points, /3 is the source's 8 values to within near-uniform arc precision.
   for a,b in zip(l[::3][:-1],l[::3][1:]):
    v=b-a;w=src-a;u=target-src;A2=np.sum(u*u,axis=1);B=u@v;C=v@v;D=np.sum(u*w,axis=1);E=w@v;den=A2*C-B*B
    s0=np.clip((B*E-C*D)/np.where(den>1e-18,den,1),0,1);t0=np.clip((B*s0+E)/C,0,1);s0=np.clip((t0*B-D)/A2,0,1);t0=np.clip((B*s0+E)/C,0,1);hit=norm(w+s0[:,None]*u-t0[:,None]*v)<r;h+=int(sum(hit));
  hits[n]=h;(hidden if h else vis).append(n)
 return vis,hidden,hits
