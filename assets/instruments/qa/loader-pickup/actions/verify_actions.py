"""Read-only offline verification. --full numerically replays case meshes, stock script and all remeshed kerfs. No repository/geometry writes."""
from evidence import *
from case_metrics import analyze
from stock_host import evaluate
import unittest,sys,os,copy,tempfile
from math import isclose
FULL='--full' in sys.argv
if FULL:sys.argv.remove('--full')

def compare(a,b,path=''):
 if isinstance(a,dict):
  assert a.keys()==b.keys(),path
  for k in a:compare(a[k],b[k],path+'/'+k)
 elif isinstance(a,(list,tuple)):
  assert len(a)==len(b),path
  for i,(v,w) in enumerate(zip(a,b)):compare(v,w,path+'/'+str(i))
 elif type(a)==bool or a is None or isinstance(a,str):assert a==b,(path,a,b)
 else:assert isclose(float(a),float(b),rel_tol=1e-8,abs_tol=1e-6),(path,a,b)

def field(node,path):return node[path]
class ActionTests(unittest.TestCase):
 @classmethod
 def setUpClass(cls):cls.r=jload(R/'ACTION_INTERFACE.json');cls.cases=jload(R/'case-results.json')
 def test_01_immutable_source_and_media(self):
  input_manifest,_=provenance();self.assertEqual(input_manifest,jload(I/'input_sha256.json'));self.assertEqual(len(self.r['case_asset_hashes']),24);p=R/self.r['case_results_file']['relative'];self.assertEqual(sha(p.read_bytes()),self.r['case_results_file']['sha256']);facts()
 def test_02_patch_only_add_no_unknown_or_reapply(self):
  for k,fn in files.items():
   p=jload(R/'patches'/(k+'.json'));self.assertEqual(sha((R/'patches'/(k+'.json')).read_bytes()),self.r['frame_patches'][k]['sha256']); base=frame(k).read_bytes();v=(models/fn).read_bytes();vals=[(base,v)];x=(I/'merged_bases/scissors_frames.json').read_bytes();y=(I/'merged_bases/clip_applier_loader.glb').read_bytes();
   if k=='scissors':vals.append((x,v))
   if k=='clip_applier':vals.append((base,y))
   for b,m in vals:
    orig=json.loads(b);res=apply(p,b,m);self.assertEqual(set(res)-set(orig),{'action_geometry'});self.assertEqual({k:res[k] for k in orig},orig)
    for bad1,bad2 in [(b+b' ',m),(b,m+b'bad'),(json.dumps(res).encode(),m)]:
     with self.assertRaises(ValueError):apply(p,bad1,bad2)
 def test_03_grasper_all_corners_authored_signs_and_uncovered_gold(self):
  g=GLB(models/files['grasper']);d=grasper(g);compare(d,self.r['grasper']);self.assertEqual(len(d['patches']),8);self.assertLess(max(q['uncovered_by_shipped_planar_faces_mm2'] for q in d['patches']),1e-5);polys=jload(MAIN/'assets/instruments/grasper/companion-v2/grasper_contact_reference.json')['gold_patches'];a=d['recommended_continuous'];C=np.array(a['center_root_mm']);r=a['radius_mm'];mx=0
  for deg in np.linspace(0,25,101):
   for p in polys:
    n=p['visual_parent_path'].split('/')[-1];angle=np.deg2rad(deg*(1 if n.endswith('left') else -1));cc,ss=np.cos(angle),np.sin(angle);rot=np.array([[1,0,0],[0,cc,-ss],[0,ss,cc]]);pts=1000*np.array(p['polygon_loop_local_m'])@rot.T+g.orig[n];mx=max(mx,np.linalg.norm(pts-C,axis=1).max())
  self.assertAlmostEqual(r-mx,a['worst_radial_margin_mm'],8);self.assertEqual(a['residual_uncovered_patch_axial_length_mm'],0);self.assertAlmostEqual(d['old_sphere_by_pose'][0]['root_projection_all_material_missed_mm'],10.51314,4);self.assertAlmostEqual(d['old_ideal_center_axis_jaw_uncovered_closed_mm'],13.2,8)
 def test_04_measured_shaft_sides_and_real_clip_morph(self):
  for k,fn in files.items():
   q=shaft(GLB(models/fn),k);compare(q,self.r['shafts'][k]);self.assertAlmostEqual(q['diameter_across_x_mm'],5,5);self.assertAlmostEqual(q['length_mm'],321 if k=='clip_applier' else 325.5,3)
  q=clip(GLB(models/files['clip_applier']));compare(q,self.r['clip_applier']);self.assertAlmostEqual(q['along_tube_width_mm'],.8,6);self.assertAlmostEqual(q['formed_overall_length_mm'],10.65983,4);self.assertLess(2.33,q['open_inner_gap_at_prox_mid_mouth_mm'][0]);self.assertLess(q['open_max_fully_seated_centered_rigid_circle_mm'],q['open_inner_gap_at_prox_mid_mouth_mm'][2]);self.assertLess(q['stock']['clip_aperture_mm'],4)
 def test_05_inputs_match_source_and_time_rule(self):
  m=jload(MAIN/'edu/data/rubrics/chole_cvs.json');namespace={'STEP_EVENT':'step_complete'};keys=['_has_source','rule_results'];
  for p in [MAIN/'edu/scorer/score.py',I/'head/edu/scorer/score.py']:
   tree=ast.parse(p.read_text());source=ast.Module(body=[n for n in tree.body if isinstance(n,ast.FunctionDef) and n.name in keys],type_ignores=[]);exec(compile(source,'pinned-source','exec'),namespace);q=namespace['rule_results'];
   for ev,ex in [([(1,'clip_placed','cystic_duct')],[True,False]), ([(1,'step_complete','critical_view'),(1,'cut','cystic_artery')],[False,False]), ([(1,'step_complete','critical_view'),(2,'cut','common_bile_duct')],[False,True])]:self.assertEqual([r['broken'] for r in q(m,ev)],ex)
 def test_06_outcomes_rollback_and_sidecar_promotion(self):
  live=collect_receipt(self.cases);live['case_results_file']['local']=self.r['case_results_file']['local'];
  for k in files:
   live['frame_patches'][k]['local']=self.r['frame_patches'][k]['local'];live['promotion'][k]['local']=self.r['promotion'][k]['local'];pr=self.r['promotion'][k];base=(I/'merged_bases/scissors_frames.json' if k=='scissors' else frame(k)).read_bytes();compare(jload(R/pr['relative']),apply(jload(R/'patches'/(k+'.json')),base,(models/files[k]).read_bytes()))
  compare(live,self.r)
  for c in self.cases:
   for k,v in self.cases[c].items():
    self.assertEqual(v['authored_initial_with_fat_static_full_envelope_intervals_mm'],[]);self.assertEqual(len(v['draft_all_session_patch_states']),8);pair=v['physical_mesh_pair'];self.assertEqual(len(pair['clips']),2);self.assertTrue(all(p['formed_rigid_intersection_mm3']>0 for p in pair['clips']));self.assertGreater(pair['min_pair_distance_over_endpoints_mm'],0);self.assertEqual(self.r['cases'][c][k]['source_guarded_pair_and_rendered_cut'],(c,k)!=('case_004','cystic_duct'))
  sn=self.cases['case_004']['cystic_duct']['playback_reference'];self.assertLess(sn['rigorous_guarded_upper_bound_margin_mm'],-.1);self.assertFalse(sn['stock_3clip_1cut_accepts_target_alone'])
 @unittest.skipUnless(FULL,'use --full to recompute all signed-distance/triangle/fit checks')
 def test_07_replay_four_case_targets_from_packed_meshes(self):
  cc=clip(GLB(models/files['clip_applier']));
  for c,result in self.cases.items():
   generated=analyze(c,cc)
   for k,v in generated.items():v['stock_host_at_physical_fixture']=evaluate(c,k,v)
   compare(generated,result)
if __name__=='__main__':unittest.main(verbosity=2)
