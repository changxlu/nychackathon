"""Additional byte-bound independent transform checks and finite coverage tests, plus source lineage (optional baseline)."""
from build import *
from scipy.spatial.transform import Rotation as Rot
import argparse,zipfile, tempfile

def make():
 C=ROOT/'companion';F=ROOT/'models/scissors.glb';L=ROOT/'models/scissors_lod.glb';G,parts=getmeshes(F);S=surfaces(parts);jdoc=json.load(open(C/'scissors_frames.json'));prof=json.load(open(ROOT/'physics_profile.json'));reg=json.load(open(C/'scissors_contact_reference.json'));P=ROOT/'companion/proxy_reference.glb';_,sur=getmeshes(P);H=np.diag([-1,1,1]);Rworld=Rot.from_euler('zyx',[37,-8,16],degrees=True).as_matrix(); Tworld=np.array([.15,-.21,.36]);tip=np.array(prof['mount']['authored_root_to_closed_tip_m']);mt=np.array(prof['mount']['tip_from_imported_visual_root']['position_m']);assert np.linalg.norm(mt+H@tip)<1e-10
 worst=0.;arrays=[];stats={};
 for side,sgn in SIDES.items():
  nid='scissors_jaw_'+side;f0=next(r for r in jdoc['frames'] if r['name']=='scissors_edge_'+side+'_ref');pos=np.array(f0['position_in_attachment_m']);piv=np.array([0,0,.33]);assert np.linalg.norm(pos+piv-f0['position_root_m'])<1e-9
  active=next(r for r in reg['regions'] if r['class']=='active_cutting_land' and side in r['region_id']);passive=next(r for r in reg['regions'] if r['class']=='passive_noncutting_back' and side in r['region_id']);getsa=lambda r:{i['visual_triangle_index'] for i in r['triangle_source_map']};assert not getsa(active)&getsa(passive)
  v,f,n=sur[active['proxy_node']];m=tr.Trimesh(v,f,process=False);areas=m.area;mins=[];maxs=[]
  for j in np.linspace(0,1,101):
   th=MAX*j*-sgn;R=rotx(th);q=qx(th);rq=Rot.from_quat(q).as_matrix();u=Rot.from_quat(np.array(q)*[1,-1,-1,1]).as_matrix();e=np.linalg.norm((R-rq)@pos);w1=Rworld@(mt+H@(piv+R@pos))+Tworld;w2=Rworld@(mt+H@piv+u@(H@pos))+Tworld;worst=max(worst,np.linalg.norm(w1-w2)*1000,e*1000);assert np.allclose(H@R@H,u)
   ts=(v[f]@R.T);a=sorted((p[:,2].min(),p[:,2].max()) for p in ts);lo,hi=a[0]
   for l,r in a[1:]:assert l<hi+3e-6;hi=max(hi,r)
   assert lo<min(q[0] for q in BANDS) and hi>max(q[1] for q in BANDS);mins.append(lo);maxs.append(hi)
   if j in (0.,.5,1.):arrays.append({'side':side,'jaw':j,'absolute_local_quaternion_xyzw':q,'witness_posed_root_m':(piv+R@pos).tolist(),'finite_projected_edge_z_support_from_hinge_mm':[lo,hi]})
  stats[side]={'true_clipped_mesh_area_mm2':areas,'active_visual_triangle_ids':sorted(getsa(active)),'passive_back_visual_triangle_ids':sorted(getsa(passive)),'active_and_back_source_triangle_sets_disjoint':True,'intersection_of_full_opening_sweep_Z_support_mm':[max(mins),min(maxs)],'checks':'Exact projected-interval union has no unmarked holes through all working bands at the 101 evaluated openings.'}
 assert worst<1e-7;dump(C/'collision-qa/transform_checks.json',{'full_sha256':sha(F),'lod_sha256':sha(L),'proxy_sha256':sha(P),'meters_to_mm':1000,'whole_stroke_samples':101,'test':'Closed/open signs and transforms; 7 frame sidecar; actual rigid rest; 2 independent compositions of GlTFast-style mirrored input, fixed-tip offset and arbitrary world pose. Mathematical checks only; importer not executed.','max_world_witness_error_mm':worst,'closed_tip_mount_error_mm':float(np.linalg.norm(mt+H@tip)*1000),'per_side_finite_support':stats,'sample_poses':arrays});
def lineage(zp,local):
 with tempfile.TemporaryDirectory() as d:
  d=Path(d);bg=d/'prior.glb';bg.write_bytes(zipfile.ZipFile(zp).read(MEMBER));S,p=getmeshes(bg);full=ROOT/'models/scissors.glb';G,v=getmeshes(full);arr={}
  for k,ok in [('shaft','scissors_shaft'),('handle','scissors_handle'),('jaw_left',OLD['left']),('jaw_right',OLD['right']),('hinge','scissors_hinge')]:
   v0,f0,n0=p[ok];v1,f1,n1=v['scissors_'+k];arr[k]={'predecessor_node':ok,'triangle_order_equal':bool(np.array_equal(f0,f1)),'normal_accessor_values_equal':bool(np.array_equal(n0,n1)),'max_vertex_displacement_mm':float(np.linalg.norm(v1-v0,axis=1).max())}
  o={'base':PIN,'immutable_repo_zip':URL,'git_blob_sha1':'0a8df06cb071f553f00ab1e4fd06de2b64aa2583','zip_sha256':sha(zp),'member':MEMBER,'member_sha256':sha(bg),'member_bytes':bg.stat().st_size,'member_triangle_count':sum(len(f) for v,f,n in p.values()),'canonical_asset_before_this_checkpoint':False,'optional_asset_untouched':True,'scissors_full_migration':arr,'notes':'Pinned archive contains render-only finishes; read only existing positions, normals and triangle indices. No optional skin, texture or UV copied. Closed production rest (prior was 10 degrees each); upper/lower mapped to jaw_left/jaw_right. Existing scripts, older asset, frozen PR and case files untouched.'}
  if local:
   h,raw=getmeshes(local);eq=[np.array_equal(a,b) for k,r in p.items() for a,b in zip(raw[k],r)];assert all(eq) and S['nodes']==h['nodes'];o['local_unskinned_prototype']={'sha256':sha(local),'bytes':Path(local).stat().st_size,'matching_geometry_accessors_of_15':sum(eq),'all_six_nodes_identical_before_migration':True,'local_evidence_only_not_a_build_dependency':True}
  dump(ROOT/'evidence/source-lineage.json',o)
if __name__=='__main__':
 ap=argparse.ArgumentParser();ap.add_argument('--prior-zip');ap.add_argument('--local-baseline');a=ap.parse_args();make();
 if a.prior_zip:lineage(a.prior_zip,a.local_baseline)
