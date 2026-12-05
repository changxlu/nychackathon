"""Boundary of the binary union of projected front-facing GLB facets, by a rational segment arrangement.
No raster, noding grid, buffer, morphological cleanup, hole cutoff or outline sampling.
All input binary64 posed coordinates are converted losslessly to dyadic integers. Basis axes have integer components.
"""
from collections import Counter
from fractions import Fraction as F
from functools import reduce
import math
import numpy as np
import shapely as sh
from shapely.strtree import STRtree
from scene import instances

def cross(a,b):return a[0]*b[1]-a[1]*b[0]
def sub(a,b):return a[0]-b[0],a[1]-b[1]
def sgn(x):return (x>0)-(x<0)
def pair(a,b):return (a,b) if a<b else (b,a)
def lohi(x):return min(x),max(x)

def project(g,prof,jaw,d,only_names=None):
 D=np.array(d,dtype=int);E=np.eye(3,dtype=int)[np.argmin(abs(D))];U=np.cross(E,D);V=np.cross(D,U);unit=(np.linalg.norm(U),np.linalg.norm(V));u=U.tolist();v=V.tolist()
 parts=[a for a in instances(g,prof,jaw) if only_names is None or a[0] in only_names];den=max(float(x).as_integer_ratio()[1] for _,_,p,_ in parts for x in p.ravel()); count=Counter()
 for _,_,p,faces in parts:
  uv=[]
  for x in p:
   a,b,c=(int(float(z)*den) for z in x);uv.append((u[0]*a+u[1]*b+u[2]*c,v[0]*a+v[1]*b+v[2]*c))
  for i,j,k in faces:
   a,b,c=uv[i],uv[j],uv[k];
   if cross(sub(b,a),sub(c,a))<=0:continue
   for o,t in ((a,b),(b,c),(c,a)):
    if o<t:count[o,t]+=1
    elif t<o:count[t,o]-=1
 edges=[(a,b,val) for (a,b),val in count.items() if val];A=[e[0] for e in edges];B=[e[1] for e in edges];W=[e[2] for e in edges];delta=[sub(b,a) for a,b in zip(A,B)];fbox=np.array([[a,b] for a,b in zip(A,B)],dtype=float);miny=fbox[:,:,1].min(1);maxy=fbox[:,:,1].max(1);maxx=fbox[:,:,0].max(1)
 # IEEE conversion is monotone. Closed float AABBs can give extra candidates, never exclude intersecting exact integer AABBs. Every actual predicate below is integer/rational.
 treeseg=sh.linestrings(fbox);i,j=STRtree(treeseg).query(treeseg);m=i<j;cuts=[{F(0),F(1)} for _ in A]
 for i,j in zip(i[m],j[m]):
  a,b=A[i],B[i];c,d=A[j],B[j];r,s=delta[i],delta[j];ca=sub(c,a);denom=cross(r,s);ta=cross(ca,s);tb=cross(ca,r)
  if denom:
   if denom<0:denom,ta,tb=-denom,-ta,-tb
   if 0<=ta<=denom and 0<=tb<=denom:cuts[i].add(F(ta,denom));cuts[j].add(F(tb,denom))
  elif tb==0:
   ax=0 if r[0] else 1
   for point in (c,d):
    z=F(point[ax]-a[ax],r[ax]);
    if 0<z<1:cuts[i].add(z)
   for point in (a,b):
    z=F(point[ax]-c[ax],s[ax]);
    if 0<z<1:cuts[j].add(z)
 def xy(a,r,t):return (a[0]+t*r[0],a[1]+t*r[1])
 def visible(a,r,t):
  h=t.denominator;x=a[0]*h+t.numerator*r[0];y=a[1]*h+t.numerator*r[1]; # exact midpoint (x/h,y/h), not an endpoint/intersection
  fx=float(F(x,h));fy=float(F(y,h));select=np.where((miny<=fy)&(fy<=maxy)&(fx<=maxx))[0];wl=wr=0;nx,ny=-r[1],r[0] # symbolic left offset eps*n, eps → 0+
  for i in select:
   p,q=A[i],B[i];pdy=p[1]*h-y;qdy=q[1]*h-y;dx,dy=delta[i];c=dx*(y-p[1]*h)-dy*(x-p[0]*h);ce=dx*ny-dy*nx
   for side in (1,-1):
    # Lex comparisons evaluate winding exactly on either side of this atomic segment.
    py=sgn(pdy) if pdy else sgn(-side*ny);qy=sgn(qdy) if qdy else sgn(-side*ny);ori=sgn(c) if c else sgn(side*ce)
    dw=W[i] if py<=0 and qy>0 and ori>0 else -W[i] if py>0 and qy<=0 and ori<0 else 0
    if side==1:wl+=dw
    else:wr+=dw
  assert wl>=0 and wr>=0,(wl,wr);return (wl>0)!=(wr>0)
 out=set();counts=0
 for a,r,cs in zip(A,delta,cuts):
  cs=sorted(cs);counts+=len(cs)-1
  for start,end in zip(cs,cs[1:]):
   t=(start+end)/2
   if visible(a,r,t):out.add(pair(xy(a,r,start),xy(a,r,end)))
 assert out
 # Unit conversion AFTER exact union boundary selection. Endpoints are rounded once to binary64, in mm.
 lines=np.array([[[float(x/den)/unit[0],float(y/den)/unit[1]] for x,y in e] for e in sorted(out)]);valid=np.any(lines[:,0]!=lines[:,1],axis=1)
 return lines[valid],dict(contour_edges_before_arrangement=len(edges),atomic_pieces=counts,exposed_atomic_segments=len(out),sub_ulp_segments_collapsed=int((~valid).sum()),input_dyadic_unit_power=-int(math.log2(den)))
