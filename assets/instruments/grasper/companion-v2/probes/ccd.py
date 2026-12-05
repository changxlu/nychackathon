"""Continuous sphere vs. static triangle shells in millimetres; no ray/physics plugins."""
from dataclasses import dataclass,field
import numpy as np
from trimesh.triangles import closest_point

EPS = 1e-9          # numerical geometry tolerance in mm (except where dimensionless)
TIE = 2e-8          # group first events within this centre travel, mm
INF = np.inf

def dot(a,b): return np.einsum('...i,...i->...',a,b)
def unit(a): return a/np.linalg.norm(a)

def enter(A,B,C):
    """First root of A*t^2 + 2*B*t + C = 0; clamp round-off at tangency."""
    d = B*B-A*C
    ok = (A>1e-18) & (d >= -4e-13*(1+B*B+np.abs(A*C)))
    with np.errstate(divide='ignore', invalid='ignore'):
        t = (-B-np.sqrt(np.maximum(d,0)))/A
    return np.where(ok,t,INF)

def times(tri,n,p,v,r,L):
    """Earliest distance for each triangle: both offset faces, three edge barrels, three vertices."""
    a,b,c=tri.transpose(1,0,2); best=np.full(len(tri),INF)
    def add(ts,valid):
        np.minimum(best,np.where(valid & (ts>=-EPS) & (ts<=L+EPS),np.maximum(ts,0),INF),out=best)
    vn=n@v; h=dot(p-a,n)
    for sign in (1,-1):
        ts=np.divide(sign*r-h,vn,out=np.full_like(h,INF),where=np.abs(vn)>1e-13)
        q=p+np.where(np.isfinite(ts),ts,0)[:,None]*v-sign*r*n
        good=np.isfinite(ts)
        for u,w in ((a,b),(b,c),(c,a)):
            good &= dot(np.cross(w-u,q-u),n)>=-EPS*np.linalg.norm(w-u,axis=1)
        add(ts,good)
    for u,w in ((a,b),(b,c),(c,a)):
        e=w-u; ee=dot(e,e); x=p-u; b0=dot(e,x)/ee; bv=dot(e,v)/ee
        d=x-b0[:,None]*e; dv=v-bv[:,None]*e
        ts=enter(dot(dv,dv),dot(d,dv),dot(d,d)-r*r)
        f=b0+np.where(np.isfinite(ts),ts,0)*bv
        add(ts,(f>=-1e-11)&(f<=1+1e-11))
        ts=enter(1.,dot(x,v),dot(x,x)-r*r); add(ts,np.isfinite(ts))
    return best

def inside(p,tri):
    """Absolute generalized winding number of a closed, consistently wound mesh."""
    a,b,c=(tri-p).transpose(1,0,2); la,lb,lc=(np.linalg.norm(i,axis=1) for i in (a,b,c))
    w=np.arctan2(dot(a,np.cross(b,c)),la*lb*lc+dot(a,b)*lc+dot(b,c)*la+dot(c,a)*lb)
    return abs(w.sum()) > np.pi

@dataclass
class Body:
    name: str
    tri: np.ndarray
    R: np.ndarray                  # body local -> hinge-aligned scene; mm
    O: np.ndarray
    def __post_init__(self):
        self.lo=self.tri.min(1);self.hi=self.tri.max(1)
        self.bounds=(self.lo.min(0),self.hi.max(0)); t=self.tri
        n=np.cross(t[:,1]-t[:,0],t[:,2]-t[:,0]); self.n=n/np.linalg.norm(n,axis=1)[:,None]
    def cast(self,p,end,r):
        p=(p-self.O)@self.R; end=(end-self.O)@self.R; L=np.linalg.norm(end-p); v=(end-p)/L
        lo=np.minimum(p,end)-r-EPS;hi=np.maximum(p,end)+r+EPS; blo,bhi=self.bounds
        if (hi<blo).any() or (lo>bhi).any(): return None
        ids=np.where(((self.hi>=lo)&(self.lo<=hi)).all(1))[0]; tri=self.tri[ids]
        near=((self.hi[ids]>=p-r-EPS)&(self.lo[ids]<=p+r+EPS)).all(1)
        if near.any():
            q=closest_point(tri[near],np.broadcast_to(p,(sum(near),3)))
            if np.linalg.norm(q-p,axis=1).min()<=r+EPS: return ('start',self.name)
        if (p>=blo).all() and (p<=bhi).all() and inside(p,self.tri): return ('start',self.name)
        if not len(ids): return None
        ts=times(tri,self.n[ids],p,v,r,L); first=ts.min()
        if not np.isfinite(first): return None
        ii=ids[ts<=first+TIE]; center=p+first*v
        qs=closest_point(self.tri[ii],np.broadcast_to(center,(len(ii),3)))
        ws=[]
        for i,q in zip(ii,qs):
            delta=center-q; dist=np.linalg.norm(delta)
            if abs(dist-r)>5e-7: raise ArithmeticError(f'bad time/witness on {self.name}: {dist-r:g} mm')
            ws.append((self.name,int(i),q,delta/dist,self.n[i]))
        return (first,ws)

# Native shaft: offset a line segment by the sum of sphere and capsule radii.
@dataclass
class Capsule:
    name:str
    a:np.ndarray                   # endpoints in hinge-aligned coordinates
    b:np.ndarray
    radius:float
    origin:np.ndarray=field(default_factory=lambda:np.zeros(3))
    def cast(self,p,end,r):
        e=self.b-self.a; ee=e@e; x=p-self.a; L=np.linalg.norm(end-p); v=(end-p)/L
        b0=e@x/ee; bv=e@v/ee; combined=r+self.radius
        if np.linalg.norm(x-np.clip(b0,0,1)*e)<=combined+EPS: return ('start',self.name)
        ts=[]; d=x-b0*e; dv=v-bv*e; t=float(enter(dv@dv,d@dv,d@d-combined**2))
        if np.isfinite(t) and 0<=b0+bv*t<=1: ts.append(t)
        for c in (self.a,self.b):
            delta=p-c;ts.append(float(enter(1.,delta@v,delta@delta-combined**2)))
        ts=[t for t in ts if -EPS<=t<=L+EPS]
        if not ts:return None
        t=max(0.,min(ts));center=p+t*v; spine=self.a+e*np.clip((center-self.a)@e/ee,0,1); n=unit(center-spine)
        # Capsule local coordinates are shaft-local, not hinge-local.
        q=spine+n*self.radius; return (t,[(self.name,-1,q-self.origin,n,n)])

def cast(scene,p,end,r):
    events=[a for b in scene if (a:=b.cast(p,end,r)) is not None]
    start=[b for t,b in events if t=='start']
    if start:return 'start_overlap',None,[],start
    if not events:return 'miss',None,[],[]
    first=min(t for t,w in events);ws=[w for t,block in events if t<=first+TIE for w in block]
    return 'hit',float(first),ws,[]

def self_test():
    # Independent closed-form face, barrel and endpoint; test near miss, tangent, start overlap and inside.
    T=np.array([[[0.,0.,0.],[3.,0.,0.],[0.,3.,0.]]]);b=Body('test',T,np.eye(3),np.zeros(3));r=1.
    for x,y,expected in [(1,1,4),(-.6,1,4.2),(-.3,-.4,5-np.sqrt(.75)),(-1.,1,5)]:
        t,w=b.cast(np.array([x,y,5.]),np.array([x,y,-2.]),r);assert abs(t-expected)<1e-8
    assert b.cast(np.array([-1.01,1,5.]),np.array([-1.01,1,-2.]),r) is None
    assert b.cast(np.array([1.,1.,.4]),np.array([1.,1.,-2.]),r)[0]=='start'
    import trimesh
    cube=Body('box',trimesh.creation.box(extents=[8,8,8]).triangles,np.eye(3),np.zeros(3))
    assert cube.cast(np.zeros(3),np.array([8.,0.,0.]),.2)[0]=='start'
    cap=Capsule('shaft',np.array([0.,0.,-2.]),np.array([0.,0.,2.]),2.)
    for p,expected in [([7.,0.,0.],4),([0.,0.,7.],2)]:
        assert abs(cap.cast(np.array(p),np.zeros(3),1.)[0]-expected)<EPS
