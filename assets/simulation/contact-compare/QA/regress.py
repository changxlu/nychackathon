#!/usr/bin/env python3
"""Fail active QA on tampered geometry, post-hoc constant poses, hidden frames, negative controls, or loss of independently observed local contact. No scoring within the simulator."""
import argparse,csv,json
from case_fixture import *

def witness(mesh,T,A):
 organ=mesh['liver'];P=A['port'];dst=np.array(T['steps']['divide_artery']['cut']['pos'])*FLIP;L=norm(dst-P);direction=unit(dst-P);W=dst-.0909*direction;lam=norm(W-P)/L;d=-organ.sdf(W)[0];w=float(organ.wn.winding_number(W[None])[0]); hits=np.array(sorted(t for _,t,_,_ in organ.bvh.intersect_ray(organ.v,organ.f,P[None],direction[None])[0] if 0<t<L));dist,q=organ.surfaces(W);assert .999<w<1.001 and abs(d*1000-10.040767)<.001 and len(hits)==4;assert .012<(L-(d+.002)/lam)*(1-lam) and (L+(d+.002)/lam)*(1-lam)<.312
 return dict(point_m=W.tolist(),winding=w,nearest_m=q[0].tolist(),physical_axis_inside_liver_mm=d*1000,fraction_from_port=lam,ray_entries_exits_mm=(hits*1000).tolist(),minimum_centerline_only_miss_mm=d*1000/lam,minimum_nominal_4mm_shaft_miss_mm=(d+.002)*1000/lam,residual_nominal_overlap_at_2p5mm_tip_error_mm=(d+.002-lam*.0025)*1000,scope='Fixed original port and liver; analytic solid round shaft, not exact faceted visual, non-optimal lower bounds; radius-free proof independent of proxy.')

def checks(out,cache):
 def read(s):return list(csv.DictReader((out/(s+'.csv')).open()))
 m={(r['trial'],r['mode']):r for r in read('metrics')};b=read('first-binding');mk=read('mark-reach');g=read('jaw-engagement');ck=[]
 def gate(s,ok):ck.append({'check':s,'passed':bool(ok)});
 def z(t,mode,field):return float(m[t,mode][field]);
 def present(r):return float(r['coverage_pct'])>=99.99 and int(float(r['unsafe']))==0
 def useful(r):return present(r) and float(r['progress_pct'])>=50 and float(r['marks_hit'])>0
 def geom(r):return float(r['peak_forbidden_depth_mm'])<=.01 and int(r['uncertain_leaves'])==0
 full='rotation_60','filtered';demo='divide_60','filtered';stock='divide_60','stock';
 for n in ['30','60','90','spike']:
  t='divide_'+n;a=m[t,'filtered'];c=m[t,'stock'];gate(f'{t}: matched frame count and full reported coverage (not measured on-screen)',len({int(x['frames']) for x in (a,c)})==1 and present(a) and present(c));gate(f'{t}: unsafe stock shaft and zero independent detected/possible forbidden crossing on accepted candidate',float(c['peak_forbidden_depth_mm'])>10 and geom(a));gate(f'{t}: known unmet target stays explicitly FAILED, not green',int(a['marks_hit'])==0 and float(a['peak_lag_mm'])>50 and not useful(a) and int(c['marks_hit'])==2);gate(f'{t}: actual shaft and liver bind first',any(r['trial']==t and r['mode']=='filtered' and r['nearest_organ']=='liver' and r['part']=='0' and .32<float(r['first_limited_s'])<.42 and float(r['next_different_part_gap_mm'])>25 for r in b));
  t='slide_hold_'+n;a=m[t,'filtered'];gate(f'{t}: real lateral slide / recovery, not a stationary green result',useful(a) and 90<float(a['slide_progress_pct'])<115 and float(a['last_error_mm'])<.2 and geom(a));
 gate('All 8 authored right-handed clip/divide marks lie inside box and imply deep physical shaft overlap',all(r['inside_authored_reach_box']=='True' and float(r['flat_shaft_overlap_mm'])>10 and float(r['minimum_miss_lower_bound_mm'])>25 for r in mk if r['trial'] in ['divide_60','clip_60']))
 gate('Direct forced between-frame crossing: endpoints alone miss moving organ; stock mid-only actually detected',z('between_frames_spike','stock','crossing_mid_only')>=1 and z('between_frames_spike','stock','peak_forbidden_depth_mm')>3 and z('between_frames_spike','filtered','unsafe')==1)
 gate('Moving organ failure is shown as non-presentable rather than credited as zero penetration',z('moving_organ_spike','filtered','unsafe')>0 and z('moving_organ_spike','filtered','coverage_pct')<80 and z('moving_organ_spike','stock','peak_forbidden_depth_mm')>5)
 gate('Genuine shallow, opposed local landing; disabling it removes all observed contact',.05<z('intent_bilateral_30','filtered','peak_raw_depth_mm')<.61 and z('intent_bilateral_nopermit_30','filtered','peak_raw_depth_mm')<.001 and geom(m['intent_bilateral_30','filtered']) and any(r['trial']=='intent_bilateral_30' and r['mode']=='filtered' and int(r['inside_between_count'])>0 for r in g));gate('Known authored approach sits outside default fundus jaws despite being near root',any(r['trial']=='retract_60' and r['mode']=='filtered' and 1.99<float(r['t'])<2.01 and float(r['root_to_authored_mm'])<2.5 and int(r['inside_between_count'])==0 for r in g))
 gate('At 60Hz oscillation damped, not free: raw counterfactual shows less transient lag',z('rotation_60','filtered','noise_rms_mm')<z('rotation_60','raw_engine','noise_rms_mm') and z('rotation_60','filtered','peak_lag_mm')>z('rotation_60','raw_engine','peak_lag_mm'))
 r=m['slide_hold_60','filtered'];gate('Anti-vacuity unit controls: hidden, zero progress, biased freeze and penetrated mutation all fail appropriate guard', not useful(dict(r,coverage_pct=0,unsafe=1)) and not useful(dict(r,progress_pct=0)) and not useful(dict(r,marks_hit=0)) and not geom(dict(r,peak_forbidden_depth_mm=1)))
 v,T=inputs(cache);w=witness(v,T,anatomy(v,T));(out/'artery-witness.json').write_text(json.dumps(w,indent=2)+'\n');gate('Independent supplied artery witness: >23.1mm line-only or >27.7mm nominal shaft bound',w['minimum_centerline_only_miss_mm']>23.10 and w['minimum_nominal_4mm_shaft_miss_mm']>27.70);(out/'regression.json').write_text(json.dumps(ck,indent=2)+'\n');
 if not all(c['passed'] for c in ck):raise SystemExit('Regression(s) failed: '+str([c['check'] for c in ck if not c['passed']]))
 print(f'{len(ck)}/{len(ck)} independent checks including deliberate negative controls. Authored cut/clip tasks still FAIL.')
def launch_audit(stockpath,candpath,out):
 import re
 stock=stockpath.read_text();cand=candpath.read_text();entry=['Retract','Clear','CriticalView','Clip','Divide'];a=[]
 def test(label,ok):a.append(dict(check=label,passed=bool(ok)))
 for name,src in [('baseline',stock),('optional staged comparison',cand)]:
  test(name+' five authored coroutines in order',all(src.index('yield return '+x+'();')<src.index('yield return '+y+'();') for x,y in zip(entry,entry[1:])));test(name+' original case and room',all(x in src for x in ['"case_001"','"charite_or"','stage.Open(SiteId)']));test(name+' retained Home/Simulate/free practice, Space and Esc',all(x in src for x in ['"Simulate"','Free practice','KeyCode.Space','KeyCode.Escape']));test(name+' original training-only notice and no explicit action/score publishing call', 'not a scored attempt' in src and not re.search(r'(?:Scor(?:er|ing)|SessionLogger|Telemetry)\s*\.\s*(?:Add|Start|Open|Score|Record|Publish)\s*\(',src));
 test('Baseline cut call has no accepted-pose/land or clip prerequisite', 'if (tube != null) Cut(tube, pos);' in stock and 'PairedAt' not in stock);test('Staged default vs switch and unchanged stock cut branch','-stockDemoContact' in cand and 'if (_contact == null) { if (tube != null) Cut(tube,pos); }' in cand);test('Staged actions require opposed land evidence and both cuts before removal', all(x in cand for x in ['_contact.PairedAt(Left,fundus','_contact.PairedAt(applier,pos','_contact.PairedAt(scissors,pos','clips==3','_cutMarks.Count!=2','specimen retained']));
 (out/'launch-regression.json').write_text(json.dumps(dict(kind='static source checks, not native display/event evidence',stock_sha256=sha(stockpath.read_bytes()),staged_sha256=sha(candpath.read_bytes()),checks=a),indent=2)+'\n')
 if not all(x['passed'] for x in a):raise SystemExit('Launch checks failed: '+str([x['check'] for x in a if not x['passed']]))
 print(f'{len(a)}/{len(a)} static launch/scope checks (does not execute Unity).')

if __name__=='__main__':
 if not __debug__:raise RuntimeError('Refuse python -O')
 a=argparse.ArgumentParser(description=__doc__);a.add_argument('--out',type=Path,required=True);a.add_argument('--cache',type=Path,required=True);a.add_argument('--stock-demo',type=Path);a.add_argument('--challenger-demo',type=Path);x=a.parse_args();checks(x.out,x.cache)
 if x.stock_demo or x.challenger_demo:launch_audit(x.stock_demo,x.challenger_demo,x.out)
