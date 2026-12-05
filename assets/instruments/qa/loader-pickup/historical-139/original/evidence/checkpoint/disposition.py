"""Double-entry case fit accounting. Preparing a review does not change any fit threshold."""
import math
AUTH='authored_transverse';RUN='including_runtime_fitted_normals';IDS={'case_'+c+'/cystic_'+t for c in ['001','004'] for t in ['duct','artery']}
def req(ok,msg):
 if not ok:raise ValueError(msg)
def eq(a,b):return math.isfinite(float(a)) and math.isfinite(float(b)) and abs(a-b)<1e-7
def upward(v):return math.ceil(v*1000+1e-7)/1000
def disposition(ci,c,qa):
 req(set(ci['targets'])==set(c['case_margins'])==set(qa['sections'])==IDS,'need all four case / target combinations');f=c['full_scissors'];l=c['lod_scissors'];req(all(f[k]==l[k] for k in ['gaps','finite_disk_center_root_zy_mm','finite_disk_radius_limits_mm','max_usable_centered_disk_radius_mm','overlapping_active_z_mm']),'full/LOD usable opening differs');rad=min(f['finite_disk_radius_limits_mm'].values());req(eq(rad,f['max_usable_centered_disk_radius_mm']),'wrong centered disk radius');sg=f['gaps']['central_station']['signed_edge_gap_y_mm'];bg=f['gaps']['primary_band']['signed_edge_gap_y_mm'];rows={};fails=[]
 for k in sorted(IDS):
  t=ci['targets'][k];req(set(c['case_margins'][k])=={AUTH,RUN},'both scopes always required');rows[k]={}
  for scope,fams in [(AUTH,['authored_ring_centroid_polyline']),(RUN,list(t['by_section_family']))]:
   rr=c['case_margins'][k][scope];b=upward(max(t['by_section_family'][ff]['max_feret_mm'] for ff in fams));r=upward(max(t['by_section_family'][ff]['max_centered_radius_mm'] for ff in fams));station=sg-b;band=bg-b;reserve=rad-r
   for key,x in [('upper_bounded_breadth_mm',b),('upper_bounded_centered_disk_radius_mm',r),('station_total_diametral_margin_mm',station),('primary_band_total_Y_margin_mm',band),('centered_finite_radial_margin_mm',reserve),('centered_finite_diametral_margin_mm',2*reserve)]:req(eq(x,rr[key]),'case arithmetic drift '+k+'/'+scope+'/'+key)
   for key,x in [('straight_station_pass',station),('primary_band_breadth_pass',band),('finite_disk_guaranteed',reserve)]:req(rr[key] is (x>=0),'false geometric pass/fail '+k+'/'+key)
   positive=all(x>0 for x in (station,band,reserve));req(scope!=AUTH or positive,'actual authored case failed '+k)
   if scope==RUN and not positive:fails.append(k)
   rows[k][scope]={'station_total_mm':station,'band_total_mm':band,'finite_radial_mm':reserve,'all_reserves_positive':positive,'status':'PASS' if positive else 'FAIL'}
 key='case_004/cystic_artery';t=ci['targets'][key];fam=t['whole_segment_max_Feret_family'];w=t['by_section_family'][fam]['witness_max_feret'];allsec=qa['sections'][key]['by_family'][fam]['section_loop_diagnostics'];loops=[s for s in allsec if eq(s['s'],w['s_arc_fraction']) and eq(s['whole_plane_max_feret_mm'],w['max_feret_mm'])][0]['loops_sorted_nearest_first'];req(len(loops)==2 and sum(v['contains_station_center'] for v in loops)==1,'unproven multi-loop explanation');req(set(fails)=={'case_004/cystic_duct',key},'exception scope changed; do not carry disposition to another case or geometry');return {'evidence_disposition':'REVIEW_ONLY','evidence_is_authority_to_publish':False,'permitted_pr_kind_after_separate_go':'DRAFT_ONLY','authored_transverse_static_geometry':'PASS_4_OF_4','conservative_runtime_plane_geometry':'HARD_FAIL','runtime_acceptance':'NOT_ACCEPTED','merge_eligible':False,'tested_in_unity':False,'runtime_failing_targets':fails,'scope_note':'No universal fit claim. For the case_004 artery, the fitted plane intersects the same curved tube twice. The combined span of both loops is not a local arterial diameter. A positive +Y slot alone does not establish finite centered clearance.','artery_double_loop_witness':{'case_target':key,'fraction':w['s_arc_fraction'],'family':fam,'two_loop_union_width_mm':w['max_feret_mm'],'loops':loops},'per_target':rows}
