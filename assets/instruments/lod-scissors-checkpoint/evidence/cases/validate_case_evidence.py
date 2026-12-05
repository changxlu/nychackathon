#!/usr/bin/env python3
"""Independent quadrature and per-loop checks using trimesh's graph and triangle-plane intersection library."""
import argparse,json,hashlib
from pathlib import Path
import numpy as np,trimesh
from scipy.spatial import ConvexHull
from scipy.spatial.distance import pdist
from shapely.geometry import Point,Polygon
from acquire_case_inputs import HERE

def measures(uv):
    uv=np.asarray(uv);h=uv[ConvexHull(uv).vertices];v=np.roll(h,-1,0)-h;norm=np.c_[v[:,1],-v[:,0]]/np.linalg.norm(v,axis=1)[:,None];return [float(np.ptp(h@norm.T,axis=0).min()),float(pdist(h).max())]
def details(m,station):
    c=np.array(station['center_gltf_m'])*1000;n=station['normal_xyz'];B=np.array([station['u_xyz'],station['v_xyz']]);res=m.section(plane_origin=c,plane_normal=n);loops=[]
    if res is not None:
        for l in res.discrete:
            uv=(l-c)@B.T
            if len(uv)<4 or np.linalg.matrix_rank(uv-uv[0],tol=1e-7)<2:continue
            pp=Polygon(uv);width=measures(uv);loops.append({'closed_loop_points':len(uv)-1,'min_feret_mm':width[0],'max_feret_mm':width[1],'contains_station_center':bool(pp.covers(Point(0,0))),'nearest_filled_loop_distance_to_center_mm':float(pp.distance(Point(0,0)))})
    return {'s':station['s_arc_fraction'],'center_gltf_m':station['center_gltf_m'],'normal_xyz':n,'whole_plane_min_feret_mm':station['min_feret_mm'],'whole_plane_max_feret_mm':station['max_feret_mm'],'loops_sorted_nearest_first':sorted(loops,key=lambda a:a['nearest_filled_loop_distance_to_center_mm'])}
def main(a):
    src=json.loads(a.cases.read_bytes());r={'schema':1,'case_inputs_sha256':hashlib.sha256(a.cases.read_bytes()).hexdigest(),'checks':{},'sections':{}}; B=a.cache/'blobs';assets=src['scene']['asset_renderers'];counts={}
    for path,spec in assets.items():
        sc=trimesh.load_scene(B/path,process=False);num=sum(len(sc.geometry[sc.graph[n][1]].faces) for n in sc.graph.nodes_geometry);assert num==spec['triangles'],path;counts[path]=num
    # Synthetic node instancing test: two nodes sharing a mesh must both count. Metadata-only root costs zero.
    from mesh_io import instances
    toy={'scenes':[{'nodes':[0]}],'nodes':[{'children':[1,2]},{'mesh':0},{'mesh':0}],'meshes':[{'primitives':[{'attributes':{'POSITION':0}}]}],'accessors':[{'count':9}]};assert sum(p['triangles'] for p,_,__ in instances(toy))==6;r['checks']['independent_trimesh_asset_counts']=counts;r['checks']['shared_mesh_toy_nodes_2_triangles_each_3_total']=6
    for k,t in src['targets'].items():
        m=trimesh.load_scene(B/t['mesh_path'],process=False).to_mesh();m.vertices*=1000;assert m.is_watertight and m.is_winding_consistent and m.volume>0;families=t['by_section_family'];out={}; count=0;maxExcessD=-1.e6;maxExcessR=-1.e6;maxwitnessgap=0.
        for fam,w in families.items():
            line=np.array(w['centerline_gltf_m'])*1000;f=(w['representative_sections']+[w['witness_max_feret'],w['witness_max_radius']]);out[fam]={'section_loop_diagnostics':[details(m,i) for i in f if i is not None]}
            for z,(aa,bb) in enumerate(zip(line[:-1],line[1:])):
                d=bb-aa;n=d/np.linalg.norm(d)
                for s in [.193,.483,.827]:
                    c=aa+s*d;L=trimesh.intersections.mesh_plane(m,n,c);p=L.reshape(-1,3)
                    if len(p)<2:continue
                    D=pdist(p).max();R=np.linalg.norm(p-c,axis=1).max();maxExcessD=max(maxExcessD,D-w['max_feret_mm']);maxExcessR=max(maxExcessR,R-w['max_centered_radius_mm']);assert D<=w['max_feret_mm']+1.e-5 and R<=w['max_centered_radius_mm']+1.e-5;count+=1
            for rec,field in [(w['witness_max_feret'],'max_feret_mm'),(w['witness_max_radius'],'radius_mm')]:
                c=np.array(rec['center_gltf_m'])*1000;p=trimesh.intersections.mesh_plane(m,rec['normal_xyz'],c).reshape(-1,3);test=pdist(p).max() if field=='max_feret_mm' else np.linalg.norm(p-c,axis=1).max();delta=abs(test-rec[field]);maxwitnessgap=max(maxwitnessgap,delta);assert delta<1e-4,(k,fam,field,test,rec[field]);
        r['sections'][k]={'watertight':True,'consistent_winding':True,'positive_volume':True,'interior_planes_checked_against_continuous_bound':count,'greatest_interior_D_minus_bound_mm':maxExcessD,'greatest_interior_R_minus_bound_mm':maxExcessR,'max_difference_at_any_extremal_witness_mm':maxwitnessgap,'by_family':out}
    r['checks']['result']='PASS';a.out.write_text(json.dumps(r,indent=2,allow_nan=False)+'\n');print('PASS',len(counts),'assets;',sum(i['interior_planes_checked_against_continuous_bound'] for i in r['sections'].values()),'interior planes;',max(i['max_difference_at_any_extremal_witness_mm'] for i in r['sections'].values()),'mm maximum extremal cross-check discrepancy')
if __name__=='__main__':
    p=argparse.ArgumentParser(description=__doc__);p.add_argument('--cache',type=Path,default=HERE/'.cache');p.add_argument('--cases',type=Path,default=HERE/'case-inputs.json');p.add_argument('--out',type=Path,default=HERE/'case-qa.json');main(p.parse_args())
