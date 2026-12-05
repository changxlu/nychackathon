#!/usr/bin/env python3
"""Compare two genuine --batch --matched-tape outputs. Refuse unmatched inputs or frames."""
import argparse,csv,hashlib,json,math,statistics,sys
if not __debug__: raise RuntimeError('Do not run with -O: equality checks are mandatory.')
from pathlib import Path

def load(d, mode):
 r=json.loads((d/'native-smoke.json').read_text()); assert r['passed'] and r['stage']=='native neutral case_001 matched input' and r['mode']==mode and not r['taskRunning'] and not r['sessionOpened']; raw=(d/'matched-native-input.csv').read_bytes(); assert hashlib.sha256(raw).hexdigest()==r['inputHash']; rows=list(csv.DictReader((d/'native-pose.csv').open()));assert len(rows)==r['tapeRows']==len(raw.splitlines())-1 and len(rows)==474; assert not any((d/'sessions').glob('*.jsonl')); return r,rows

def compare(stock,finite):
 a,x=load(stock,'stock');b,y=load(finite,'finite'); assert a['inputHash']==b['inputHash'] and a['sceneHash']==b['sceneHash'], 'Different original commands, scene transforms or fixed port.'
 pa=list(map(float,a['initialPose'].split(',')));pb=list(map(float,b['initialPose'].split(',')));assert len(pa)==len(pb)==8 and all(math.isfinite(v) for v in pa+pb) and all(abs(sum(v*v for v in vec[3:7])-1)<1e-5 for vec in (pa,pb)) and math.dist(pa[:3],pb[:3])<1e-6 and abs(sum(m*n for m,n in zip(pa[3:7],pb[3:7])))>1-1e-6 and abs(pa[7]-pb[7])<1e-6,'Initial drawn poses differ: do not compare different starts.'
 metrics={}; rawcols='request_x request_y request_z port_x port_y port_z jaw'.split()
 for i,(xx,yy) in enumerate(zip(x,y)):
  assert all(math.isfinite(float(z[k])) for z in (xx,yy) for k in ['request_x','request_y','request_z','drawn_x','drawn_y','drawn_z','rot_x','rot_y','rot_z','rot_w','port_x','port_y','port_z','jaw']), f'Non-finite native measurement at row {i}.'
  assert xx['row']==yy['row']==str(i) and xx['mode']=='stock' and yy['mode']=='finite' and all(xx[k]==yy[k] for k in rawcols),f'Unmatched request/port/jaw at row {i}.'
 for mode,rows in [('stock',x),('finite',y)]:
  raw=[tuple(float(r['request_'+k]) for k in 'xyz') for r in rows]; tip=[tuple(float(r['drawn_'+k]) for k in 'xyz') for r in rows]; err=[1000*math.dist(m,n) for m,n in zip(raw,tip)];v=[[60*1000*(q[j]-p[j]) for j in range(3)] for p,q in zip(tip,tip[1:])];jump=[math.dist(p,q) for p,q in zip(v,v[1:])];
  metrics[mode]={'marks_reached_within_2p5_mm_at_command_stop':sum(err[j]<=2.5 for j in range(78,len(err),79)),'marks_total':6,'max_tip_error_mm':max(err),'mean_tip_error_mm':statistics.mean(err),'p95_velocity_jump_mm_s':sorted(jump)[math.ceil(.95*len(jump))-1],'end_tip_error_mm':err[-1]}
 return {'scope':'unscored neutral scene, native accepted transforms; NOT contact depth, five-phase task reach, or frame-rate measurement','input_sha256':a['inputHash'],'scene_sha256':a['sceneHash'],'frames':len(x),'rows_verified_identical':True,'metrics':metrics}
if __name__=='__main__':
 ap=argparse.ArgumentParser(description=__doc__);ap.add_argument('stock',type=Path);ap.add_argument('finite',type=Path);a=ap.parse_args()
 try:print(json.dumps(compare(a.stock,a.finite),indent=2,allow_nan=False))
 except (AssertionError,OSError,ValueError,KeyError) as e:sys.exit('No comparable native result: '+str(e))
