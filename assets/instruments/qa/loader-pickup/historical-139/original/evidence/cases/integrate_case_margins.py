#!/usr/bin/env python3
"""Independently pose SHA-bound finished scissors. Solve slot and finite-disk tests against all four case meshes.
Requires numpy/scipy/shapely. Reads but never changes the visual, cases, or interface.
"""
import argparse,copy,hashlib,json,math
from pathlib import Path
import numpy as np
from scipy.spatial.transform import Rotation
from shapely.geometry import Polygon,Point,LineString,MultiPoint,box
from shapely.ops import nearest_points,unary_union
from mesh_io import load,accessor,instances,inventory
HERE=Path(__file__).resolve().parent

def clip_z(poly,z0,z1):
    for z,sgn in [(z0,1),(z1,-1)]:
        new=[]
        if not len(poly):break
        for a,b in zip(poly,np.roll(poly,-1,axis=0)):
            ina=sgn*(a[2]-z)>=0;inb=sgn*(b[2]-z)>=0
            if ina:new.append(a)
            if ina!=inb:new.append(a+(b-a)*(z-a[2])/(b[2]-a[2]))
        poly=np.array(new)
    return poly

def projection(polys):
    parts=[]
    for v in polys:
        if len(v)<3:continue
        p=Polygon(v[:,[2,1]])
        parts.append(p if p.area>1.e-14 and p.is_valid else MultiPoint(v[:,[2,1]]).convex_hull)  # Edge-on bevels project to lines; keep them.
    return unary_union(parts)

def active_intervals(polys):
    intervals=sorted((p[:,2].min(),p[:,2].max()) for p in polys if len(p)>=3);lo,hi=intervals[0]
    for a,b in intervals[1:]:
        if a>hi+1e-8:raise ValueError('disconnected projected active edge')
        hi=max(b,hi)
    return [float(lo),float(hi)]

def gap_bounds(shapes,z0,z1):
    cut=LineString([(z0,-1000),(z0,1000)]) if z0==z1 else box(z0,-1000,z1,1000)
    a=shapes['left'].intersection(cut);b=shapes['right'].intersection(cut)
    if a.is_empty or b.is_empty:raise ValueError('missing blade at requested station')
    lo=a.bounds[1];hi=b.bounds[3];return {'z_root_mm':[z0,z1],'upper_inner_floor_y_mm':lo,'lower_inner_ceiling_y_mm':hi,'signed_edge_gap_y_mm':lo-hi,'mid_y_mm':(lo+hi)/2}

def read_aperture(path,interface,contact,role):
    d,b,h=load(path);assert h==interface[role+'_sha256'],f'{role} bytes do not match final blade-interface SHA';posed=copy.deepcopy(d);assert contact[role+'_sha256']==h;assert interface['primary_open']['jaw']==1 and interface['full_sha256'] and interface['lod_sha256'];ang=float(interface['primary_open']['per_blade_opening_deg']);sides={'left':1,'right':-1};surf=interface['surface_definition'];zlo,zhi=surf['authored_jaw_local_active_z_mm'];shapes={};active={};ranges={};other=[];root_nodes=[n for n in d['nodes'] if n.get('name')=='scissors_root'];assert len(root_nodes)==1
    for side,sg in sides.items():
        name='scissors_jaw_'+side;nds=[n for n in posed['nodes'] if n.get('name')==name];assert len(nds)==1 and 'matrix' not in nds[0];nds[0]['rotation']=Rotation.from_euler('x',-sg*ang,degrees=True).as_quat().tolist()
    for r,M,pr in instances(posed):
        name=r['node_path'].split('/')[-1];v=accessor(d,b,pr['attributes']['POSITION']).astype('f8')*1000;f=accessor(d,b,pr['indices']).reshape(-1,3).astype(int);t=v[f];
        def root(p):return p@M[:3,:3].T+M[:3,3]*1000
        if name not in ['scissors_jaw_'+s for s in sides]:
            other.append(projection(root(t)));continue
        side=name.split('_')[-1];sg=sides[side];assert side not in shapes; shapes[side]=projection(root(t));xlo,xhi=surf['active_x_mm'][side];norm=np.cross(t[:,1]-t[:,0],t[:,2]-t[:,0]);norm/=np.linalg.norm(norm,axis=1)[:,None];x=t[:,:,0];inside=(x.min(1)>=xlo-1e-5)&(x.max(1)<=xhi+1e-5);sel=inside&(sg*norm[:,1]<-.75)&(np.ptp(x,axis=1)>.17)
        # Only inner-facing finite bevel faces span the declared active-X interval; clip in local Z before rotating.
        fitted={int(i):q for i in np.flatnonzero(sel) if len(q:=clip_z(t[i],zlo,zhi))>=3};assert len(fitted)>5
        region,=[q for q in contact['regions'] if q['active_for_cut'] and q['region_id'] in contact['active_pair'] and q['visual_parent_path'].split('/')[-1]==name];assert not region['solid_collider'] and region['query_only'];source={int(i['visual_triangle_index']):np.array(i['polygon_jaw_local_m'])*1000 for i in region['triangle_source_map'] if i['visual_primitive']==r['primitive_index']};assert set(fitted)==set(source),(name,'active source triangle IDs differ')
        for i,q in fitted.items():
            a=source[i];e=np.linalg.norm(q[:,None,:]-a[None,:,:],axis=2);assert max(e.min(0).max(),e.min(1).max())<1e-6,(name,i,'active clipped polygon differs')
        polys=[root(q) for q in source.values()];active[side]=projection(polys);ranges[side]=active_intervals(polys)
    assert len(shapes)==2;primary=interface['primary_band_root_z_mm'];zc=sum(primary)/2;anc=interface['primary_band_hinge_relative_z_mm'];pivot=primary[0]-anc[0];assert abs(primary[1]-anc[1]-pivot)<1e-6
    cuts={}
    for label,pair in {'primary_band':primary,'wide_band':[pivot+q for q in interface['wide_band_open']['hinge_relative_z_band_mm']],'central_station':[zc,zc]}.items():
        free=gap_bounds(shapes,*pair);on=gap_bounds(active,*pair)
        assert all(abs(on[k]-free[k])<2e-5 for k in ['upper_inner_floor_y_mm','lower_inner_ceiling_y_mm']), 'limiting blade material is not the declared finite edge'
        cuts[label]=free
    assert abs(cuts['primary_band']['signed_edge_gap_y_mm']-interface['primary_open']['signed_y_gap_mm'])<2e-5
    assert abs(cuts['wide_band']['signed_edge_gap_y_mm']-interface['wide_band_open']['signed_y_gap_mm'])<2e-5
    overlap=[max(i[0] for i in ranges.values()),min(i[1] for i in ranges.values())];center=Point(zc,cuts['central_station']['mid_y_mm']);candidates={};witness={}
    for side,shape in dict(**shapes,other_tool_geometry=unary_union(other)).items():
        point=nearest_points(center,shape)[1];candidates['to_'+side+'_solid']=center.distance(shape);witness[side]=list(point.coords[0]);
        if side in active:
            # Even off the nominal Z station the nearest projected blade is on an active bevel land.
            assert abs(center.distance(shape)-center.distance(active[side]))<2e-5
    candidates['to_near_active_Z_limit']=zc-overlap[0];candidates['to_far_active_Z_limit']=overlap[1]-zc;assert min(candidates.values())>0
    return {'sha256':h,'per_blade_open_deg':ang,'interior_station_root_z_mm':zc,'hinge_root_z_mm':pivot,'gaps':cuts,'finite_disk_center_root_zy_mm':list(center.coords[0]),'per_blade_active_root_z_mm':ranges,'overlapping_active_z_mm':overlap,'finite_disk_radius_limits_mm':candidates,'finite_disk_limiting_term':min(candidates,key=candidates.get),'projected_witnesses_root_zy_mm':witness,'max_usable_centered_disk_radius_mm':min(candidates.values()),'glb_inventory':inventory(path)}

def up(x):return math.ceil(x*1000+1e-7)/1000

def calc(cases,fa):
    gaps=fa['gaps'];g=gaps['central_station']['signed_edge_gap_y_mm'];a=fa['max_usable_centered_disk_radius_mm'];ans={}
    for k,t in cases['targets'].items():
        record={}
        for label,d,r in [('authored_transverse',t['by_section_family']['authored_ring_centroid_polyline']['max_feret_mm'],t['by_section_family']['authored_ring_centroid_polyline']['max_centered_radius_mm']),('including_runtime_fitted_normals',t['whole_segment_max_Feret_mm'],t['whole_segment_max_centered_radius_mm'])]:
            d=up(d);r=up(r); total=g-d;bandmargin=gaps['primary_band']['signed_edge_gap_y_mm']-d;finite=a-r;record[label]={'upper_bounded_breadth_mm':d,'upper_bounded_centered_disk_radius_mm':r,'station_total_diametral_margin_mm':total,'primary_band_total_Y_margin_mm':bandmargin,'centered_finite_radial_margin_mm':finite,'centered_finite_diametral_margin_mm':2*finite,'finite_disk_guaranteed':finite>=0,'straight_station_pass':total>=0,'primary_band_breadth_pass':bandmargin>=0}
        ans[k]=record
    return ans

def main(args):
    cases=json.loads(args.cases.read_bytes());it=json.loads(args.interface.read_bytes());contact=json.loads(args.contact.read_bytes());assert cases['schema']=='case-span-inputs/1.0';fa=read_aperture(args.full,it,contact,'full');la=read_aperture(args.lod,it,contact,'lod');
    for k in ['gaps','per_blade_active_root_z_mm','finite_disk_radius_limits_mm','projected_witnesses_root_zy_mm']:assert fa[k]==la[k],f'Full vs LOD differs: {k}'
    r={'status':'finished-mesh measurement (not Unity runtime)','case_inputs_sha256':hashlib.sha256(args.cases.read_bytes()).hexdigest(),'blade_interface_sha256':hashlib.sha256(args.interface.read_bytes()).hexdigest(),'contact_reference_sha256':hashlib.sha256(args.contact.read_bytes()).hexdigest(),'full_scissors':fa,'lod_scissors':la,'orientation':'Tube plane normal aligned to tool X. Any roll in the YZ plane; +Y is blade opening, +Z is blade length. No world approach or case pose.','interpretation':'Station/primary_band total Y margin = free +Y gap minus worst directional section caliper. At center Z only, this is not finite fit. Finite radial/per-side margin = min(distance from precisely specified YZ center to either full projected blade/other solid or either common active-Z boundary) minus maximum distance of any section point from its own tested centerline point. 2x radial is its total diametral margin. Conservative disk failure is not proof that a particular oriented polygon cannot fit. No arc-length/circumference or 3D tissue-volume/collider claim.','case_margins':calc(cases,fa)}
    if bool(args.grasper_lod)!=bool(args.clip_lod):raise ValueError('supply both companion LODs or neither')
    if args.grasper_lod:
        tools={'grasper_L_and_R':inventory(args.grasper_lod),'clip_applier':inventory(args.clip_lod),'scissors':la['glb_inventory']};cost=tools['grasper_L_and_R']['triangles']*2+tools['clip_applier']['triangles']+tools['scissors']['triangles'];r['scene']={'tools':tools,'all_at_most_2500':all(t['triangles']<=2500 for t in tools.values()),'two_graspers_plus_clip_plus_scissors':cost,'cases':{c:{'base':v['scene_base_triangles'],'total':v['scene_base_triangles']+cost,'limit_minus_total':100000-v['scene_base_triangles']-cost,'strictly_under_100000':v['scene_base_triangles']+cost<100000} for c,v in cases['scene']['cases'].items()}}
    args.out.write_text(json.dumps(r,indent=2,allow_nan=False)+'\n');print(json.dumps(r['case_margins'],indent=2));print('Finite disk radius aperture',fa['max_usable_centered_disk_radius_mm'],fa['finite_disk_radius_limits_mm']);print('Scene totals',r.get('scene',{}).get('cases'));print(args.out)
if __name__=='__main__':
    p=argparse.ArgumentParser(description=__doc__);p.add_argument('--cases',type=Path,default=HERE/'case-inputs.json');p.add_argument('--interface',required=True,type=Path);p.add_argument('--contact',required=True,type=Path);p.add_argument('--full',required=True,type=Path);p.add_argument('--lod',required=True,type=Path);p.add_argument('--grasper-lod',type=Path);p.add_argument('--clip-lod',type=Path);p.add_argument('--out',type=Path,default=HERE/'finished-margins.json');main(p.parse_args())
