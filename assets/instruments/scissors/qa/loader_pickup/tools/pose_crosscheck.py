"""Verify the exact selected transforms on matching LOD; compare default gameplay sphere and analytic rest capsule chain separately (not PhysX)."""
import json,sys,numpy as np
from pathlib import Path
from case_poses import *
from verify_rig import LOD

def projection(q,line):
 d=np.diff(line,axis=0)
 a=q[:,None,:]-line[None,:-1,:];f=np.clip(np.einsum('nij,ij->ni',a,d)/np.sum(d*d,axis=1),0,1);return np.min(np.linalg.norm(a-f[:,:,None]*d,axis=2),axis=1)

def run(full,lod,frames,assets,lines,poses,out):
 assert sha(full)==FULL and sha(lod)==LOD;gj,parts=getmeshes(lod);st,rad=stims(gj,parts);fr=json.loads(frames.read_text());C=json.loads(lines.read_text());P=json.loads(poses.read_text());assert len(P['targets'])==4;res={'full_sha256':sha(full),'lod_sha256':sha(lod),'case_results':{},'scope':'Same exact root transforms, static shapes; LOD contact lines and moving ends identical. Default probe model is separate from active geometry: Scissors.cs ProbeCenter=−0.4×12mm Z from the fixed loader tip; 3mm sphere, trigger on closing input, not mesh line. Analytic sphere vs original 8 radius-constant capsules, excluding contacts with other organs/filters/offset/animation. Not PhysX or an event prediction.'};
 for key,v in P['targets'].items():
  case,sid=key.split('/');scene={};r=np.array(v['tool_root_case_rotation_row_major']);t=np.array(v['tool_root_case_translation_mm']);probe=t+r@np.array([0,0,353.2-4.8]);pb={};
  for n in [*SIDS,'gallbladder']:
   path=assets/case/(n+'.glb');assert sha(path)==C['input_glb_sha256'][case+'/'+n];vv,f,_=case_geom(path);vv*=1000;m=unit_mesh(vv,f);scene[n]=(manifold(vv,f),vv,f,m)
   if n=='gallbladder':continue
   ln=np.array(C['case_gltf_m'][case+'/'+n])*1000;ss=arc(ln);sim_caps=np.array([np.interp(np.linspace(0,ss[-1],9),ss,ln[:,i]) for i in range(3)]).T;radius=max(.3,float(np.mean(projection(vv,ln))));gap=float(projection(probe[None,:],sim_caps)[0])-radius-3;pb[n]={'offline_8_capsule_radius_mm':radius,'probe_sphere_to_capsules_signed_gap_mm':gap,'analytic_overlap_at_fixture_root':bool(gap<=0)}
  other=v['opposite_tube'];a,why,chk=evaluate(r,t,scene,sid,other,st,rad,fr);assert a is not None, (key,why,chk);period={}
  for n in [other,'gallbladder']:
   nd=a['non_target'][n];period[n]={k:z for k,z in nd.items() if k!='per_integer_each_deg_starting_at_closed'}
  for side in SIDES:
   for x in ['0','11','22']:assert abs(a['active_line_target'][side][x]['inside_length_mm']-v['active_line_target'][side][x]['inside_length_mm'])<1e-9
  markers={}
  for side in SIDES:
   datum=np.array(fr['cutting_frames']['blades'][side]['closed_datum_root_mm']);xyz=t+r@datum;m=scene[sid][3];actual=bool(m.contains(xyz[None,:])[0]);assert actual;dist=float(m.nearest.on_surface(xyz[None,:])[1][0]);markers[side]={'closed_case_mm':xyz.tolist(),'strictly_inside_intended_closed_mesh':actual,'distance_to_nearest_target_boundary_mm':dist}
  res['case_results'][key]={'closed_named_markers':markers,'lod_non_targets':period,'default_gameplay_probe_center_case_mm':probe.tolist(),'probe_to_marked_left_cut_closed_mm':float(np.linalg.norm(probe-np.array(v['cutting_point_root_closed_mapped_case_mm']))),'default_gameplay_probe_vs_capsules':pb};print(key,pb,flush=True)
 dump(out,res)
if __name__=='__main__':run(*map(Path,sys.argv[1:]))
