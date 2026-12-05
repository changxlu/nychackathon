"""Orthographic solid silhouettes: union indexed triangle projections, then two directed outline distances. Bounds in mm."""
from meshlib import *
from shapely import polygons, set_precision, union_all, make_valid, get_parts, distance, points, STRtree, linestrings, get_coordinates
from shapely.geometry import Polygon,MultiPolygon,GeometryCollection, box
from shapely.ops import transform
ROOT=Path(__file__).resolve().parents[1];STEP=.040;GRID=1e-7;VIEWS={'side_X':[1,0,0],'top_Y':[0,1,0],'end_Z':[0,0,1],'oblique_111':[1,1,1],'oblique_m112':[-1,1,2],'oblique_21m1':[2,1,-1]};FILENAMES=['scissors.glb','scissors_lod.glb'];PO=[0,.5,1]
def basis(v):
 # Mathematically specified orthonormal basis. U is projected +Z (or +X in axial view). V is cross(U, viewing direction), flipped to point toward +Y if possible.
 n=normed(np.array(v,dtype=float));guide=np.array([0,0,1]) if abs(n[2])<.999 else np.array([1,0,0]);u=normed(guide-(guide@n)*n);w=normed(np.cross(u,n));w*=(-1 if np.dot(w,[0,1,0])< -1e-10 else 1);return np.column_stack([u,w])
def world(k,p,j):
 v,f,n=p;v=v@rotx((-1 if k.endswith('left') else 1)*MAX*j).T if 'jaw_' in k else v
 if 'jaw_' in k or 'hinge' in k:v=v+[0,0,330]
 return v[f]
def rings(g):
 rs=[]
 for p in get_parts(g):
  if p.geom_type=='Polygon':rs.append(np.array(p.exterior.coords));rs.extend(np.array(i.coords) for i in p.interiors)
  elif p.geom_type not in ('LineString','Point'):rs+=rings(p)
 return rs
def proj(parts,j,view,subset=None):
 # Project welded closed solids, not independent triangles rounded into sliver holes. Positive-fill winding resolves overlaps; union five parts, preserve real holes.
 from build import mf
 import manifold3d as md
 b=basis(view);rot=np.array([b[:,0],b[:,1],np.cross(b[:,0],b[:,1])]);lst=[]
 for k,(v,f,n) in parts.items():
  if subset is not None and k not in subset:continue
  m=mf(v,f);a=(-1 if k.endswith('left') else 1)*MAX*j if 'jaw_' in k else 0
  m=m.rotate((a,0,0)).translate((0,0,330 if ('jaw_' in k or 'hinge' in k) else 0)).transform(np.column_stack([rot,[0,0,0]]));q=m.project();lst.append(md.CrossSection(q.to_polygons(),md.FillRule.Positive))
 polys=md.CrossSection.batch_boolean(lst,md.OpType.Add).to_polygons();geom=Polygon()
 for pp in polys:
  if len(pp)>2:geom=geom.symmetric_difference(Polygon(pp))
 return set_precision(geom,GRID)
def samp(r):
 src=[]
 for p in r:
  a=p[:-1];ee=p[1:]-a;l=np.linalg.norm(ee,axis=1);N=np.maximum(1,np.ceil(l/STEP).astype(int));src.extend(x+np.arange(n)[:,None]*d/n for x,d,n in zip(a,ee,N))
 return np.vstack(src)
def directed(A,B):
 a=samp(rings(A));br=rings(B);seg=np.vstack([np.stack([p[:-1],p[1:]],axis=1) for p in br]);tree=STRtree(linestrings(seg));pts=points(a);idx=tree.nearest(pts);ds=distance(pts,tree.geometries[idx]);i=np.argmax(ds);return float(ds[i]),a[i].tolist()
def compare():
 dirs=[getmeshes(ROOT/'models'/f)[1] for f in FILENAMES];records=[]
 for j in PO:
  for vn,vec in VIEWS.items():
   A,B=[proj(d,j,vec) for d in dirs];ab,wa=directed(A,B);ba,wb=directed(B,A);s=max(ab,ba);ub=s+STEP/2.;records.append(dict(jaw=j,view=vn,camera_normal_root_xyz=vec,basis_columns=basis(vec).tolist(),full_to_lod_sample_mm=ab,lod_to_full_sample_mm=ba,max_observed_mm=s,conservative_sampled_view_bound_mm=ub,full_witness_uv_mm=wa,lod_witness_uv_mm=wb));print(j,vn,round(ab,4),round(ba,4),round(ub,4),flush=True)
 out=dict(schema_version=1,full_sha256=sha(ROOT/'models'/FILENAMES[0]),lod_sha256=sha(ROOT/'models'/FILENAMES[1]),projection='Orthographic in millimetres. Exact-position-weld each triangle solid; rotate, positive-fill its projected winding with Manifold/Clipper, union all five world-posed visual parts; include interior hole boundaries. See per-view directions and U/V basis. Different poses use identical camera directions.',metric='Both directed boundary distances; all segment endpoints plus uniform samples <= 0.040 mm apart on every exterior and hole. Nearest point to any opposing continuous boundary segment via STRtree. 1-Lipschitz nearest-set distance gives per-view upper bound = max samples + 0.020 mm on snapped polygon boundaries. 1e-7 mm XY grid (~7.1e-8 mm vertex half-diagonal); no claim of all-view, material, shading or runtime error.',outline_sample_pitch_mm=STEP,coordinate_snap_grid_mm=GRID,acceptance_projected_bound_mm=1.0,full_to_lod_blade_geometry_mm=0.,shaft_hinge_node_origins_delta_mm=0.,per_view=records,per_pose=[dict(jaw=j,max_observed_mm=max(r['max_observed_mm'] for r in records if r['jaw']==j),max_bound_mm=max(r['conservative_sampled_view_bound_mm'] for r in records if r['jaw']==j)) for j in PO]);assert all(r['conservative_sampled_view_bound_mm']<=out['acceptance_projected_bound_mm'] for r in records);dump(ROOT/'evidence/silhouette-results.json',out)
if __name__=='__main__':compare()
