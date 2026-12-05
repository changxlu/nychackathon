"""Mechanical fixtures only. Case manifest GLBs in untouched rest pose. No trajectory, physical tissue, device, patient, Unity operation or scoring test. See BLADES_ACCEPTANCE.md for the geometric scope."""
import argparse, math, json, hashlib
from pathlib import Path
import numpy as np
from scipy.spatial.transform import Rotation
from build_lod import manifold,FULL
from meshlib import getmeshes,sha,dump,rotx,unit_mesh
from mesh_io import case_geom
from sections import station,edges,arc

MAIN='e21b5d95a5b56d4ba3bc5237fa20c300ad6312ea'; TOOL='b27de44ca0d016393e5ab42699399162446a753b'; EARLY='459f0895a377e6a042e22318d7dc1ab4e6e5bc86';H='https://github.com/changxlu/nychackathon';RADIUS=4.230085752728183; CENTER=np.array([0,-.523258194888971,342.5]); SRC='assets/instruments/scissors/qa/';FIXTURES={k:f'{H}/blob/{TOOL}/{SRC}{k}.json' for k in ['current-cases','fit-comparison','tool-measurements']}
SIDS=['cystic_duct','cystic_artery'];SIDES={'left':-1,'right':1};MATMAX=1000.;SEP=.00001;FACE_EXT=.00001

def u(v):return v/np.linalg.norm(v)
def aff(R,t):return np.c_[R,t]
def stims(g,parts):
 states={};base={n:manifold(v,f) for n,(v,f,no) in parts.items()};rad={n:float(np.linalg.norm(v[:,1:],axis=1).max()) if 'jaw_' in n else 0 for n,(v,f,no) in parts.items()}
 for deg in range(23):
  sd={}
  for nd in g['nodes']:
   n=nd['name'];
   if n not in base:continue
   assert 'matrix' not in nd and 'rotation' not in nd and 'scale' not in nd
   t=np.array(nd.get('translation',[0,0,0]))*1000;R=rotx(deg*SIDES[n.split('_')[-1]]) if 'jaw_' in n else np.eye(3);sd[n]=base[n].transform(aff(R,t))
  states[deg]=sd
 return states,rad

def solid_dist(a,b,limit=MATMAX):
 # min_gap is a surface distance; set it explicitly to 0 for enclosed/interpenetrating solids as well, independent of triangle crossings.
 # A distance between an actual vertex pair is an *upper*, not lower, bound on the surface distance. It prunes the exact triangle search only. Check all solids, including containment.
 from scipy.spatial import cKDTree
 av=a.to_mesh64().vert_properties[:,:3];bv=b.to_mesh64().vert_properties[:,:3];U=float(np.min(cKDTree(bv).query(av)[0]))+.001
 g=a.min_gap(b,min(limit,U));return float(g) if (a^b).is_empty() else 0.

def chord(tube,a,b):
 # Independent finite-segment Moller-Trumbore ray intersections in double precision on the original target triangles. Convert crossing times to actual interior intervals using winding-independent point-in-solid checks.
 v,f,mesh=tube;t=v[f];d=b-a;e1=t[:,1]-t[:,0];e2=t[:,2]-t[:,0];p=np.cross(d,e2);den=np.einsum('ij,ij->i',e1,p);keep=abs(den)>1.e-12;inv=np.zeros_like(den);inv[keep]=1/den[keep];w=a-t[:,0];x=np.einsum('ij,ij->i',w,p)*inv;q=np.cross(w,e1);y=q@d*inv;z=np.einsum('ij,ij->i',e2,q)*inv;ix=np.flatnonzero(keep&(x>=-1e-10)&(y>=-1e-10)&(x+y<=1+1e-10)&(z>=-1e-10)&(z<=1+1e-10));hit=[]
 for i in sorted(ix,key=lambda j:z[j]):
  zz=float(np.clip(z[i],0,1));
  if not hit or abs(zz-hit[-1]['u'])>1.e-8:hit.append({'u':zz,'position_case_mm':(a+zz*d).tolist(),'target_triangle_zero_based':int(i)})
 knots=np.unique(np.r_[0.,[h['u'] for h in hit],1.]);inside=mesh.contains(a+((knots[1:]+knots[:-1])/2)[:,None]*d);iv=[[float(p),float(q)] for p,q,yes in zip(knots,knots[1:],inside) if yes];return {'endpoints_case_mm':[a.tolist(),b.tolist()],'crossings':hit,'interior_u_intervals':iv,'inside_length_mm':float(sum(q-p for p,q in iv)*np.linalg.norm(d))}

def evaluate(r,t,scene,target,other,allstates,rad,frames,save=False):
 # Work in root frame for min gaps; all case meshes are rigidly transformed by same inverse pose.
 R=r.T;T=-R@t;tg,op,gb=[scene[n][0].transform(aff(R,T)) for n in [target,other,'gallbladder']];s=allstates[22]
 dopen={n:solid_dist(m,tg) for n,m in s.items()};chk={'open_target_gap_mm':min(dopen.values())}
 if min(dopen.values())<=SEP:return None,'open_target_collision',chk
 # Extra guard versus the actual gallbladder (beyond the required opposite tube). Not a whole-anatomy test.
 for key,m in [('other',op),('gallbladder',gb)]:
  ds={n:solid_dist(a,m) for n,a in s.items()};chk[key+'_open_mm']=min(ds.values());
  if min(ds.values())<=SEP:return None,key+'_open_collision',chk
 work={}
 for side,sign in SIDES.items():
  x=frames['cutting_frames']['blades'][side];line=np.array(x['active_straight_endpoints_blade_local_mm']);q=scene[target][1:];sub={}
  for deg in [22,11,0]:
   a,b=(line@rotx(sign*deg).T+[0,0,330])@r.T+t;sub[str(deg)]=chord(q,a,b)
  work[side]=sub
 if any(not it['0']['crossings'] or it['0']['inside_length_mm']<.25 for it in work.values()):return None,'closed_active_line_not_on_target',chk
 # Distances of six complete solids at each inclusive integer-degree snapshot. Stationary nodes are evaluated once per case pose. Use a chord bound for all intermediate blade configurations.
 checks={};rows={}
 for name,m in [(other,op),('gallbladder',gb)]:
  stationary={n:solid_dist(a,m) for n,a in s.items() if 'jaw_' not in n};values=[];lower=[]
  for deg in range(23):
   ds={n:(stationary[n] if n in stationary else solid_dist(a,m)) for n,a in allstates[deg].items()};values.append(ds);lower.extend(float(val-2*rad[n]*math.sin(math.radians(.5)/2)-SEP) for n,val in ds.items());
  lo=min(lower);obs=min((v,deg,n) for deg,row in enumerate(values) for n,v in row.items());checks[name]={'open_clearance_mm':min(values[22].values()),'half_clearance_mm':min(values[11].values()),'closed_clearance_mm':min(values[0].values()),'sampled_minimum_clearance_mm':obs[0],'sampled_worst_each_deg':obs[1],'sampled_worst_node':obs[2],'continuous_static_fixed_root_lower_bound_mm':lo,'per_integer_each_deg_starting_at_closed':values};chk[name+'_closure_bound_mm']=lo
  if lo<(1.0 if name==other else .1):return None,name+'_fixed_root_close_not_clear',chk
 return {'open_target_clearance_by_solid_mm':dopen,'active_line_target':work,'non_target':checks,'steady_static_open_all_solid_target_gap_mm':min(dopen.values()),'both_closed_active_lines_intersect':True},'pass',chk

def run(args):
 full=Path(args.tool);assert sha(full)==FULL;g,parts=getmeshes(full);frames=json.loads(Path(args.frames).read_text());allstates,rad=stims(g,parts);assert len(rad)==6
 seeds=json.loads((args.lines.parent/'case-station-seeds.json').read_text());cc=json.loads(Path(args.lines).read_text());assert cc['tube_model_cs_sha256']=='56af03fd6b4ea34ba5bd4f106a62eef20b1d31548c3bd042f78818c7ea60a39a';assert cc['verbatim_method_block_sha256']=='a8df402feccbeec47e22a0e162637515f6b15c4718ec0aa6ae615affba3a1bb0';out={'schema_version':1,'visual_sha256':FULL,'case_acceptance_pin':MAIN,'baseline_case_pin':EARLY,'baseline_sources':FIXTURES,'basis':'RH, glTF case: positions mm unless suffix _m; matrix R columns are posed tool +X,+Y,+Z. p_case=R@p_tool+t. Quaternion XYZW. Tool root is at shaft base; mount/host tip is a different position. Mirror X once on glTF import. Unity transform from imported tool coordinates: R_U=F R F,t_U=F t /1000, F=diag(-1,1,1); identity case root assumed. No additional scene alignment or scale.','fitted_test':'Frozen compiled verbatim C# fit, 24 segments, 5 iterations on once-X-reflected metre vertices; s normalized by arc from gallbladder end. Inputs and TubeModel.cs hash match all 3 pins; not a Play Mode measurement. Whole all-section disk test retained from #147; here a real single posed tool is checked against the complete three-dimensional mesh, not just the central section.','candidate_policy':'Use midpoint of the same conditional authored exposed interval chosen by the paired clip-footprint example. Project that point onto the compiled fitted line; use true fitted tangent for tool +X and disk fixture. Angle 0 sets +Z to the camera-to-station vector projected into the transverse plane. Run bilateral azimuths 0,+5,-5,...,+90,-90 deg; stop at first success. Only if needed try ±0.125 mm offsets within the cut corridor. Root remains fixed throughout. Require all open solids clear intended target, both central positive lands cross actual target on closing, and robust constant-root closure bounds >=1 mm for the opposite tube and >=0.1 mm for gallbladder. These are offline engineering guards, not patient, contact-offset or scoring thresholds.','continuous_certificate':'Computed against all six true closed visual solids. Manifold3D min_gap on indexed triangles and solid boolean to catch containment. 23 inclusive integer-degree samples. At any intermediate angle the nearest sampled rigid rotation moves any vertex/point no more than 2*r*sin(0.5 deg/2) mm, where r=max vertex radius from local blade hinge axis. Minimum of all per-solid per-angle clearances minus its bound minus a 0.00001 mm computational guard. Certificate applies only to rigid tool closing at exactly this root pose against frozen case meshes. No path/force/deformation/Unity/scoring or clearance of other anatomy.','max_blade_radius_mm':rad,'inputs':cc['input_glb_sha256'],'fit_method_sha256':cc['verbatim_method_block_sha256'],'fit_file_sha256':cc['tube_model_cs_sha256'],'tool_sources':{'source':f'{H}/tree/{TOOL}/assets/instruments/scissors','runtime_fit':f'{H}/blob/{MAIN}/unity/Assets/Scripts/Runtime/Chole/CholeScene.cs','runtime_transform':f'{H}/blob/{MAIN}/unity/Assets/Scripts/Runtime/Chole/TubeModel.cs','runtime_config':f'{H}/blob/{MAIN}/unity/Assets/Scripts/Runtime/Chole/CholeConfig.cs','compiled_line':f'{H}/blob/d1006894c552e162aa882533dd9725361b71065e/assets/instruments/lod-scissors-checkpoint/verification/snapshot-64de7da/measurements.json'},'targets':{}};
 for case in ['case_001','case_004']:
  scene={};lines={};
  for n in [*SIDS,'gallbladder']:
   path=Path(args.assets)/case/(n+'.glb');oid=out['inputs'][case+'/'+n];assert sha(path)==oid;v,f,M=case_geom(path);assert np.max(np.abs(M-np.eye(4)))<1e-12;v*=1000;m=unit_mesh(v,f);scene[n]=(manifold(v,f),v,f,m)
   if n in SIDS:lines[n]=np.array(cc['case_gltf_m'][case+'/'+n])*1000
  # CholeConfig.CameraOffset=(+.05,-.10,-.05) in Unity m. Reflect X once to express camera direction in RH glTF.
  eye=(lines[SIDS[0]][0]+lines[SIDS[1]][0])/2+[-50,-100,-50]
  for target,other in [(SIDS[0],SIDS[1]),(SIDS[1],SIDS[0])]:
   attempts=[];found=None;key=case+'/'+target;ss=arc(lines[target]);seed=seeds['targets'][key];cp=Path(args.assets)/case/'centerlines.json';assert sha(cp)==seeds['source_inputs'][case+'/centerlines.json'];C=np.array(next(x for x in json.loads(cp.read_text())['tubes'] if x['id']==target)['points'])*1000;cs=arc(C);s0=float(np.mean(seed['authored_conditional_exposure_interval_mm']));ac=np.array([np.interp(s0,cs,C[:,i]) for i in range(3)]);assert np.linalg.norm(ac-seed['authored_center_gltf_mm'])<1e-7
   line=lines[target];ds=np.diff(line,axis=0);u0=np.clip(np.einsum('ij,ij->i',ac-line[:-1],ds)/np.sum(ds*ds,axis=1),0,1);near=line[:-1]+ds*u0[:,None];ii=np.linalg.norm(ac-near,axis=1).argmin();f0=ss[ii]+u0[ii]*(ss[ii+1]-ss[ii]);assert abs(f0-seed['reported_fitted_arc_mm'])<.0001

   for offset in [0,.125,-.125]:
    frac=(f0+offset)/ss[-1]
    _,v,f,_=scene[target];st=station(v,edges(f),lines[target],frac);assert st;c=np.array(st['center_gltf_m'])*1000;x=np.array(st['normal_xyz']);zbase=u((c-eye)-x*((c-eye)@x));
    for roll in [0]+[s*a for a in range(5,91,5) for s in [1,-1]]:
     Z=Rotation.from_rotvec(np.deg2rad(roll)*x).apply(zbase);Y=u(np.cross(Z,x));r=np.column_stack([x,Y,Z]);assert abs(np.linalg.det(r)-1)<1e-10;t=c-r@CENTER;ans,why,chk=evaluate(r,t,scene,target,other,allstates,rad,frames);attempts.append({'s':frac,'roll_deg':roll,'decision':why,**chk});print('candidate',key,frac,roll,why,flush=True);
     if ans:
      F=np.diag([-1.,1,1]);got={'shared_clip_interval_seed':seed,'projected_offset_from_seed_mm':offset,'authored_to_fitted_center_distance_mm':float(np.linalg.norm(ac-c)),'case':case,'intended_target':target,'opposite_tube':other,'fit_parameter_s':frac,'fitted_line_arc_mm':frac*ss[-1],'fitted_line_total_mm':ss[-1],'fitted_segment_index':st['segment_index'],'fitted_offset_along_segment_mm':st['mm_along_segment'],'fitted_center_case_mm':c.tolist(),'target_section_radius_mm':st['radius_mm'],'open_section_disk_reserve_mm':RADIUS-st['radius_mm'],'signed_azimuth_from_camera_projection_deg':roll,'tool_root_case_translation_mm':t.tolist(),'tool_root_case_rotation_row_major':r.tolist(),'tool_root_case_quat_xyzw':Rotation.from_matrix(r).as_quat().tolist(),'fixed_mount_case_mm':(t+r@np.array([0,0,353.2])).tolist(),'cutting_point_root_closed_mapped_case_mm':(t+r@np.array(frames['cutting_frames']['blades']['left']['closed_datum_root_mm'])).tolist(),'unity_imported_root_translation_m':(F@t/1000).tolist(),'unity_imported_root_rotation_xyzw':Rotation.from_matrix(F@r@F).as_quat().tolist(),'virtual_fixture_jaw':{'open':1,'reference_open_each_deg':22,'closure_interval_jaw':[1,0],'left_degrees':[-22,0],'right_degrees':[22,0]},'attempts':attempts,**ans};found=got;break
    if found:break
   out['targets'][key]=found or {'attempts':attempts,'status':'none found in enumerated family; not proof of nonexistence'};print(key, None if not found else (frac,roll,chk,{k:a['0']['inside_length_mm'] for k,a in ans['active_line_target'].items()}), flush=True)
 dump(args.out,out)
if __name__=='__main__':
 p=argparse.ArgumentParser();[p.add_argument('--'+k,required=True,type=Path) for k in ['tool','frames','assets','lines','out']];run(p.parse_args())
