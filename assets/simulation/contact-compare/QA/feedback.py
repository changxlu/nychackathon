#!/usr/bin/env python3
"""Secondary matched replay: pre-record the #188 baseline's own accepted TargetPosition writebacks during waits/stage transitions, then hand the SAME RAW commands to both arms. No Unity playback."""
from run import *
from observe import stock_step

def source_tape(tr,M,A):
 f=tr['frames'];hz=tr['hz'];rate=60 if hz=='spike' else int(hz);case=tr['case'];dt=1/rate;names=tr['obstacles'];p=np.array(tr['port']);sc={n:(np.array(o[0]),R.from_quat(o[1])) for n,o in zip(names,f[0]['obs'])};marks=[]
 for i,x in enumerate(f):
  if x['mark'] and x['mark'] not in [k[0] for k in marks]:marks.append((x['mark'],np.array(x['tip']),x['permit']))
 out=[];prev=np.array(f[0]['tip']);t=0.;spiked=False;ki=0;begin=prev.copy();u=0.;phase=0;dur=[1.6,.5,.6] if case=='divide' else [1.3,.35,.35]
 while ki<len(marks):
  mark,goal,per=marks[ki];d=0. if not len(out) else dt
  if len(out) and hz=='spike' and not spiked and t>=.55-1e-9:d=.115;spiked=True
  t+=d
  # Coroutine resumes after yield. It can finish a move and enter its first wait on this same tick.
  if len(out):u+=d/dur[phase]
  raw=prev.copy();st='dwell'
  if phase==0:
   if u<1-1e-7:raw=begin+(goal-begin)*ease(u);st='move'
   else:raw=goal.copy();phase=1;u=0.
  elif u>=1-1e-7:
   if phase==1:phase=2;u=0.
   else:
    ki+=1
    if ki>=len(marks):break
    mark,goal,per=marks[ki];phase=0;u=0.;begin=prev.copy();raw=begin.copy();st='move'
  dr=raw-p;y=f[0].copy();y.update(t=t,dt=d,q=look(dr).as_quat().tolist(),ins=norm(dr),tip=raw.tolist(),permit=per,stage=st,mark=mark if st=='dwell' else '',landmark_xyz=goal.tolist());out.append(y);prev=raw.copy() if len(out)==1 else stock_step(prev,raw,sc,A['caps'],M)
 return dict(tr,frames=out,name=tr['name'].replace(case,case+'_feedback',1),role='secondary: reconstructed #188 MoveTip and Wait(s) including stock accepted root writeback. Same stream to both arms; not Unity.')

def main():
 p=argparse.ArgumentParser(description=__doc__);p.add_argument('--cache',required=True,type=Path);p.add_argument('--work',required=True,type=Path,help='external scratch from PRIMARY run.py');p.add_argument('--out',required=True,type=Path);p.add_argument('--dotnet',default=os.environ.get('DOTNET') or shutil.which('dotnet'));a=p.parse_args();w=a.work.resolve();o=a.out.resolve();o.mkdir(parents=True,exist_ok=True);assert not w.is_relative_to(HERE);ts=json.loads((w/'tapes.json').read_text());dll=w/'build/bin/Release/net8.0/verify.dll';assert dll.is_file();M,T=inputs(a.cache.resolve());A=anatomy(M,T);ss=[source_tape(tr,M,A) for tr in ts['trials'] if tr['case'] in ('divide','clip')];e=w/'feedback-engine.csv';t=w/'feedback-tapes.json';t.write_text(json.dumps(dict(meshes=NAMES,trials=ss),separators=(',',':')));call([a.dotnet,dll,t,e]);initworker(a.cache.resolve(),t,e);rs=[worker(i) for i in range(len(ss))];
 for nm,rr in zip(['metrics','trace','first-binding','mark-reach','jaw-engagement'],zip(*rs)):
  rows=[x for h in rr for x in h]
  if rows:export(o/('feedback-'+nm+'.csv'),rows)
 (o/'feedback-receipt.json').write_text(json.dumps(dict(phase_families=len(ss),input_sha256=sha(t.read_bytes()),accepted_csharp_sha256=sha(e.read_bytes()),dll_sha256=sha(dll.read_bytes()),note='t/marks are per-phase; dt-integrated coroutine scheduler, stock open-loop writebacks are replayed to both arms; no visual/native capture'),indent=2)+'\n')
if __name__=='__main__':
 if not __debug__:raise RuntimeError('Refuse optimized execution')
 main()
