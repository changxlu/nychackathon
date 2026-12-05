"""Mesh sections and all-station sweep; all inputs are case-space millimetres, no CAD or Unity needed."""
import numpy as np
from scipy.spatial import ConvexHull
from scipy.spatial.distance import pdist,squareform

def unit(x):return x/np.linalg.norm(x)
def basis(n):
    ref=np.eye(3)[np.argmin(np.abs(n))];u=unit(ref-(ref@n)*n);return np.array([u,np.cross(n,u)])
def arc(pts):return np.r_[0,np.cumsum(np.linalg.norm(np.diff(pts,axis=0),axis=1))]
def csharp_line(v,g,dtype='f8'):
    """Geometric translation of pinned TubeModel.FitCentreline, default 24, iterations 5.
    Run in Unity's once-X-reflected, metre case space first; returned points are glTF mm.
    Summation order differences vs Unity are not bitwise replay. Optional f4 cross-check.
    """
    cast=np.dtype(dtype).type;X=np.array([-1,1,1],dtype=dtype);v=(v/1000*X).astype(dtype);g=(g/1000*X).astype(dtype)
    def dot(a,b):return (a*b).sum(axis=-1)
    def mag(x):return np.sqrt(dot(x,x))
    def norm(x):return x/mag(x)
    def acc(x):return np.r_[cast(0),np.cumsum(mag(np.diff(x,axis=0)),dtype=dtype)]
    def normalise(t):return (t-t.min())/(t.max()-t.min())
    # Covariance accumulated in doubles after component products, as in C#.
    c=np.add.accumulate(v,axis=0)[-1]/cast(len(v)); dv=v-c;cov=(dv[:,:,None]*dv[:,None,:]).sum(axis=0,dtype=np.float64);x=np.array([1.,.7,.3]);
    for _ in range(64):x=unit(cov@x)
    ax=norm(x.astype(dtype));t=normalise(dot(dv,ax));k=24
    for it in range(6):
        u=np.linspace(0,1,k,dtype=dtype);z=(t[:,None]-u[None,:])/cast(1/k);w=np.exp(cast(-.5)*z*z);s=np.add.accumulate(v[:,None,:]*w[:,:,None],axis=0)[-1];line=s/w.sum(axis=0,dtype='f8').astype(dtype)[:,None];
        if it<5:
            delta=np.diff(line,axis=0);length=mag(delta);q=v[:,None,:]-line[None,:-1,:];frac=np.clip(dot(q,delta)/(length*length),0,1);d2=dot(q-frac[:,:,None]*delta,q-frac[:,:,None]*delta);j=np.argmin(d2,axis=1);t=normalise(acc(line)[j]+frac[np.arange(len(v)),j]*length[j]);
    a=norm(line[0]-line[3]);b=norm(line[-1]-line[-4]);ext=np.vstack((line[0]+a*max(0,dot(v-line[0],a).max()),line,line[-1]+b*max(0,dot(v-line[-1],b).max())));ss=acc(ext);dest=np.linspace(0,ss[-1],k+1,dtype=dtype);idx=np.clip(np.searchsorted(ss,dest)-1,0,len(ss)-2);f=(dest-ss[idx])/(ss[idx+1]-ss[idx]);res=ext[idx]+(ext[idx+1]-ext[idx])*f[:,None]
    if np.min(mag(g-res[-1]))<np.min(mag(g-res[0])):res=res[::-1]
    return (res*cast(1000)*X).astype('f8')
def edges(f):return np.unique(np.sort(f[:,[[0,1],[1,2],[2,0]]].reshape(-1,2),axis=1),axis=0)
def intersect(v,ee,d,t):
    """Every intersected edge, including both endpoints of coplanar edges. No remeshing."""
    h=d-t;ea,eb=ee.T;meet=(h[ea]*h[eb]<0);a=ea[meet];b=eb[meet];u=h[a]/(h[a]-h[b]);pts=np.vstack((v[a]+(v[b]-v[a])*u[:,None],v[abs(h)<=2.e-11]));return pts

def metrics(q,B):
    if len(q)==0:return None
    # In-plane hull for support widths; pairwise distances include any disconnected loops.
    uv=q@B.T; rad=np.linalg.norm(uv,axis=1).max(); wh=np.ptp(uv,axis=0);imax=np.argmax(np.linalg.norm(uv,axis=1));out={'radius_mm':float(rad),'radial_witness_uv_mm':uv[imax].tolist(),'basis_widths_mm':wh.tolist()}
    if len(uv)<3 or np.linalg.matrix_rank(uv-uv[0],tol=1e-9)<2:
        diam=0. if len(uv)<2 else pdist(uv).max();out.update({'max_feret_mm':float(diam),'min_feret_mm':0.,'hull_uv_mm':uv.tolist()});return out
    hull=uv[ConvexHull(uv).vertices];C=squareform(pdist(hull));i,j=np.unravel_index(np.argmax(C),C.shape);dm=unit(hull[j]-hull[i]);e=np.roll(hull,-1,0)-hull;ne=np.c_[-e[:,1],e[:,0]]/np.linalg.norm(e,axis=1)[:,None];width=np.ptp(hull@ne.T,axis=0);n=ne[width.argmin()];out.update({'min_feret_mm':float(width.min()),'max_feret_mm':float(C[i,j]),'min_feret_direction_xyz':(n@B).tolist(),'max_feret_direction_xyz':(dm@B).tolist(),'hull_uv_mm':hull.tolist()});return out

def each_event(v,ee,line):
    ss=arc(line)
    for k,(a,b) in enumerate(zip(line[:-1],line[1:])):
        normal=unit(b-a);B=basis(normal);d=(v-a)@normal;L=np.linalg.norm(b-a);tt=np.unique(np.r_[0,d[(d>0)&(d<L)],L]);
        for t in tt:
            c=a+t*normal;pts=intersect(v,ee,d,t);m=metrics(pts-c,B)
            if m is not None:yield (k,float(t),float((ss[k]+t)/ss[-1]),c,normal,B,m)

def station(v,ee,line,fraction):
    ss=arc(line);s=fraction*ss[-1];k=int(np.clip(np.searchsorted(ss,s,side='right')-1,0,len(line)-2));t=s-ss[k];a=line[k];normal=unit(line[k+1]-a);B=basis(normal);c=a+t*normal;pts=intersect(v,ee,(v-a)@normal,t);m=metrics(pts-c,B);return format_station((k,t,fraction,c,normal,B,m)) if m else None

def format_station(r):
    k,t,s,c,n,B,m=r;return {'segment_index':int(k),'mm_along_segment':float(t),'s_arc_fraction':float(s),'center_gltf_m':(c/1000).tolist(),'normal_xyz':n.tolist(),'u_xyz':B[0].tolist(),'v_xyz':B[1].tolist(),**m}

def sweep(v,f,line):
    ee=edges(f);bestD=bestR=None;byseg={};n=0
    for rec in each_event(v,ee,line):
        k,t,s,c,no,B,m=rec;n+=1;st=byseg.setdefault(k,{'max_feret_mm':0.,'max_centered_radius_mm':0.,'nonempty_events':0});st['nonempty_events']+=1;st['max_feret_mm']=max(st['max_feret_mm'],m['max_feret_mm']);st['max_centered_radius_mm']=max(st['max_centered_radius_mm'],m['radius_mm']);
        if bestD is None or m['max_feret_mm']>bestD[-1]['max_feret_mm']:bestD=rec
        if bestR is None or m['radius_mm']>bestR[-1]['radius_mm']:bestR=rec
    return {'whole_parameter_range':[0,1],'evaluated_nonempty_events':n,'section_family':'normal to each straight segment; both incident normals at a knot. Positions on actual mesh-edge intersections. Includes any simultaneous second intersection, not just nearest loop.','length_mm':float(arc(line)[-1]),'centerline_gltf_m':(line/1000).tolist(),'max_feret_mm':bestD[-1]['max_feret_mm'],'max_centered_radius_mm':bestR[-1]['radius_mm'],'witness_max_feret':format_station(bestD),'witness_max_radius':format_station(bestR),'representative_sections':[station(v,ee,line,s) for s in [.25,.5,.75]],'per_segment':list(byseg.values())}
