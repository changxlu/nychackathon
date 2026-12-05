"""Six canonical projections at three articulated poses, using Manifold positive-fill projection and Shapely continuous opposing boundaries (including holes). Not screenshots, pixels or all-direction guarantee."""
import sys,math,numpy as np
from pathlib import Path
import manifold3d as md
from shapely import get_parts, set_precision, STRtree,linestrings,points,distance
from shapely.geometry import Polygon
from meshlib import getmeshes,sha,dump
from case_poses import stims,u
from verify_rig import LOD,FULL
VIEWS={'X':[1,0,0],'Y':[0,1,0],'Z':[0,0,1],'111':[1,1,1],'m112':[-1,1,2],'21m1':[2,1,-1]};PITCH=.04;GRID=1e-7

def basis(v):
 n=u(np.array(v,float));g=np.array([0,0,1]) if abs(n[2])<.999 else np.array([1,0,0]);x=u(g-(g@n)*n);y=u(np.cross(x,n));y*=(-1 if y[1]<-1e-10 else 1);return np.stack([x,y,np.cross(x,y)])

def union(solids,cam):
 R=basis(cam);out=[]
 for m in solids.values():
  poly=m.transform(np.c_[R,[0,0,0]]).project();out.append(md.CrossSection(poly.to_polygons(),md.FillRule.Positive))
 polys=md.CrossSection.batch_boolean(out,md.OpType.Add).to_polygons();g=Polygon();
 for p in polys:
  if len(p)>2:g=g.symmetric_difference(Polygon(p))
 return set_precision(g,GRID)

def rings(g):
 result=[]
 for x in get_parts(g):
  if x.geom_type=='Polygon':result+=[np.array(x.exterior.coords)]+[np.array(h.coords) for h in x.interiors]
 return result

def directed(a,b):
 aa=rings(a);bb=rings(b);s=[]
 for r in aa:
  for x,dx in zip(r[:-1],np.diff(r,axis=0)):
   count=max(1,int(np.ceil(np.linalg.norm(dx)/PITCH)));s.append(x+np.arange(count)[:,None]*(dx/count))
 s=np.vstack(s);seg=np.vstack([np.stack([r[:-1],r[1:]],axis=1) for r in bb]);tree=STRtree(linestrings(seg));p=points(s);ix=tree.nearest(p);ds=distance(p,tree.geometries[ix]);k=ds.argmax();return float(ds[k]),s[k].tolist()

def run(full,lod,dest):
 assert sha(full)==FULL and sha(lod)==LOD;st=[stims(*getmeshes(p))[0] for p in [full,lod]];rec=[]
 for deg in [0,11,22]:
  for n,cam in VIEWS.items():
   a,b=[union(s[deg],cam) for s in st];f,fp=directed(a,b);l,lp=directed(b,a);ub=max(f,l)+PITCH*.5;assert ub<=1.,(deg,n,ub);rec.append({'degree_each':deg,'view':n,'axis_tool_root':cam,'full_to_lod_mm':f,'lod_to_full_mm':l,'max_sample_mm':max(f,l),'sampled_view_upper_bound_mm':ub,'witness_uv_mm':[fp,lp]});print(deg,n,round(ub,5),flush=True)
 dump(dest,{'full_sha256':FULL,'lod_sha256':LOD,'normalization':'Pose six visible closed solids from serialized GLB, union full orthographic silhouettes preserving holes. Symmetric directed nearest-boundary Hausdorff sampling; maximum sampling pitch 0.040 mm, 1-Lipschitz distance certificate +0.020 mm for the snapped projected contours. Snap grid 1e-7 mm. Same six directions each pose. No all-view, shading or runtime claim. Numeric threshold <=1.0 mm on tested views.','views':rec,'per_pose_max_upper_bound_mm':{d:max(r['sampled_view_upper_bound_mm'] for r in rec if r['degree_each']==d) for d in [0,11,22]}})
if __name__=='__main__':run(*map(Path,sys.argv[1:]))
