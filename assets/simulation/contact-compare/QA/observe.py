"""Independent geometry oracle. No solver witness, hit depth or flag is consulted for clearance."""
import fcl, numpy as np
from scipy.spatial.transform import Rotation as R
from case_fixture import norm,look,unit,I,NAMES
TINY=1.e-8
class Oracle:
 def __init__(self,meshes):
  self.m=meshes;self.f={};self.rq=fcl.DistanceRequest()
  for n,m in meshes.items():
   b=fcl.BVHModel();b.beginModel(len(m.f),len(m.v));b.addSubModel(m.v,m.f);b.endModel();self.f[n]=fcl.CollisionObject(b)
 def seg(self,n,a,b,r):
  """Min signed centreline-to-solid distance minus capsule radius. Outside: exact FCL capsule/triangles. Deep: samples at <=0.30mm spacing (<=0.15mm underestimation)."""
  m=self.m[n];d=b-a;length=norm(d);geo=fcl.Capsule(TINY,max(length,TINY));obj=fcl.CollisionObject(geo,fcl.Transform(look(d).as_matrix() if length>TINY and abs(unit(d)@np.array([0.,1.,0.]))<.99999 else _frame(d),(.5*(a+b))));cl=fcl.distance(self.f[n],obj,self.rq,fcl.DistanceResult());
  if cl>=0:
   # Connected segment that does not meet the boundary is all inside or all outside.
   p=.5*(a+b)
   if (p<m.vmin).any() or (p>m.vmax).any() or abs(m.wn.winding_number(p[None])[0])<.5:return cl+TINY-r
  # Crossing or entirely enclosed: the deepest signed-axis point, not nearest unsigned surface.
  # Only an axis interval inside the mesh AABB can be interior. Keep all of it, not just face witnesses.
  u=np.where(np.abs(d)>1e-14,d,1e-30);g0=(m.vmin-a)/u;g1=(m.vmax-a)/u;lo=max(0,np.minimum(g0,g1).max());hi=min(1,np.maximum(g0,g1).min());
  if hi<lo:return -r
  count=max(2,1+int(np.ceil((hi-lo)*length/.00030)));p=a+np.linspace(lo,hi,count)[:,None]*d
  return float(np.min(m.sdf(p))-r)
 def pose(self,port,tipq,ins,jaw,parts,obs,perm):
  q=R.from_quat(tipq); tip=port+q.apply([0,0,ins]);best=1.;raw=1.;who=''; per=perm[0]
  world={};allowed=set()
  for pp in parts:
   j=R.from_rotvec([pp['ang']*jaw,0,0]);h=np.array(pp['h']); world[pp['id']]=(tip+q.apply(h+j.apply(np.array(pp['a'])-h)),tip+q.apply(h+j.apply(np.array(pp['b'])-h)))
  if per:
   # Require both *whole* distal capsules local, and their full centreline segments on opposite sides of the plane through the named patch. Shaft/proximal land never receives relief.
   center=np.array(perm[1]);local=[]
   for pp in parts:
    a,b=world[pp['id']]
    if pp['land'] and max(norm(a-center),norm(b-center))+pp['r']<=min(.012,perm[2]):local.append(pp)
   for i in local:
    a,b=world[i['id']]
    for j in local:
     if i['id']==j['id']:continue
     aa,bb=world[j['id']];d=unit(a+b-aa-bb)
     if min((a-center)@d,(b-center)@d)>0 and max((aa-center)@d,(bb-center)@d)<0:allowed.add(i['id'])
  for pp in parts:
   aa,bb=world[pp['id']];r=pp['r']
   for n,(trans,rot) in obs.items():
    a=rot.inv().apply(aa-trans);b=rot.inv().apply(bb-trans);m=self.m[n];bound=float(norm(np.maximum(0,np.maximum(m.vmin-np.maximum(a,b),np.minimum(a,b)-m.vmax)))-r)
    if bound>max(best,raw) and bound>0:continue
    v=self.seg(n,a,b,r);raw=min(raw,v);qualified=v
    if per==n and pp['id'] in allowed:qualified+=min(perm[3],.0008,.0003+.5*r)
    if qualified<best:best=qualified;who=n+':'+str(pp['id'])
  return best,raw,who

def _frame(d):
 z=unit(d);x=unit(np.cross([1,0,0],z));y=np.cross(z,x);return np.column_stack([x,y,z]) if norm(d)>TINY else np.eye(3)

def stock_step(p,target,scene,gcaps,meshes):
 """Translation of pinned TipBlocker.Sweep, independent double-precision sphere casts via conservative advancement. Not PhysX. No tube colliders, no held exemption unless caller omits structure."""
 def closest(n,q,a=None,b=None,r=0):
  if a is None:
   di,pt=meshes[n].surfaces(q);return di[0],unit(q-pt[0]);
  d=b-a;t=np.clip((q-a)@d/max(d@d,1e-16),0,1);v=q-a-t*d;return norm(v)-r,unit(v)
 move=target-p;skin=.0003;R_tip=.001
 for _ in range(3):
  L=norm(move)
  if L<.000001:return p
  dr=move/L; best=float('inf');nor=None
  for n,(trans,rot) in scene.items():
   if n not in ('liver','gallbladder'):continue
   start=rot.inv().apply(p-trans);u=rot.inv().apply(dr)
   for geom in (gcaps if n=='gallbladder' else [(None,None,0)]):
    s=0.;d,nn=closest(n,start,*geom)
    if d<=R_tip+1e-9 or (n=='liver' and (start>=meshes[n].vmin).all() and (start<=meshes[n].vmax).all() and abs(meshes[n].wn.winding_number(start[None])[0])>.5):continue
    for _ in range(128):
     if d-R_tip<1e-8:
      if s<best:best=s;nor=rot.apply(nn)
      break
     s+=d-R_tip
     if s>L+skin or s>=best:break
     d,nn=closest(n,start+u*s,*geom)
  if nor is None:return p+move
  adv=np.clip(best-skin,0,L);p=p+dr*adv;move=move-dr*adv;move=move-nor*(move@nor)
 return p
