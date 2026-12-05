"""Positive and negative witness tests on actual full, LOD and proxy bytes. NOT a Unity collider or runtime gate."""
from proxies import *
from scipy.spatial.transform import Rotation
C=ROOT/'companion';proxy=C/'proxy_reference.glb';_,pm=getmeshes(proxy);qa=[];TOL=1e-5
for name in ['scissors.glb','scissors_lod.glb']:
 _,parts=getmeshes(ROOT/'models'/name)
 for side,sgn in SIDES.items():
  v,f,n=jaw_of(parts,side);ts=v[f];av,af,_=pm['scissors_label_active_edge_'+side];A=av[af];bv,bf,_=pm['scissors_label_passive_back_'+side];B=bv[bf]
  for j in [0,.5,1]:
   th=-sgn*MAX*j;M=Rotation.from_euler('x',th,degrees=True).as_matrix();d=rotx(th);ow=np.array([0,0,330.]);active=A@M.T+ow;back=B@M.T+ow
   for check,z,x,w,act,bck in [('land_prox',3.2,.12,'in',True,False),('land_middle',12.5,.12,'in',True,False),('land_distal',17.5,.12,'in',True,False),('passive_back',12.5,.38,'out',False,True),('proximal_to_strip',2.2,.12,'in',False,False),('rounded_tip_outside_strip',18.,.12,'in',False,False),('lateral_bevel_beyond_land',12.5,.60,'in',False,False),('bypass_sidewall',12.5,.03,'mid',False,False)]:
    # sidewall x uses actual FLOAT32 extreme, not decimal .03 which is slightly different.
    x=sgn*(ts[:,:,0]*sgn).min() if w=='mid' else x*sgn;lo,hi=ray_section(ts,x,z);y=(lo if sgn==1 else hi) if w=='in' else (hi if sgn==1 else lo) if w=='out' else (hi+lo)/2;pt=np.array([x,y,z])@d.T+ow
    def dist(t):return float(np.linalg.norm(tr.triangles.closest_point(t,np.repeat([pt],len(t),axis=0))-pt,axis=1).min())
    ad,bd=dist(active),dist(back);assert (ad<=TOL)==act and (bd<=TOL)==bck,(side,j,check,ad,bd);qa.append(dict(tier=name,side=side,jaw=j,probe=check,on_active=act,on_named_back=bck,distance_to_active_mm=ad,distance_to_back_mm=bd))
dump(C/'collision-qa/label_witnesses.json',{'scope':'Offline nearest-to-finite-triangles classifier sanity probes on BOTH final tiers and three poses; construction is not a shipped contact driver. On neither patch means noncutting, not necessarily named back. No Unity behavior.','zero_distance_tolerance_mm':TOL,'examples_checked':len(qa),'cases':qa});print('positive/negative checks',len(qa))
