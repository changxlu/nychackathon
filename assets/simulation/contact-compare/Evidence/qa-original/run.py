#!/usr/bin/env python3
"""Reproducible independent A/B audit. Never writes repo case/tool assets. Requires Python 3.12+ and .NET 8 SDK."""
import argparse,csv,collections,json,multiprocessing as mp,os,re,shutil,struct,subprocess,tempfile,time
from case_fixture import *
from tapes import make
from score import score_trial
from full_tool import glb_check
from diagnose import check
from visibility import context
ROOT=HERE.parent

def export(path,rows):
 rows=[{k:(round(float(v),6) if isinstance(v,(float,np.floating)) else v) for k,v in r.items()} for r in rows];
 with path.open('w',newline='') as f:
  w=csv.DictWriter(f,fieldnames=list(rows[0]),lineterminator='\n');w.writeheader();w.writerows(rows)

def call(cmd):subprocess.run([str(x) for x in cmd],check=True)

def snapshot(work,engine,shapes,host,dotnet):
 b=work/'build';b.mkdir(exist_ok=True);d=b/'prod';d.mkdir(exist_ok=True);files=sorted(engine.glob('*.cs'))+[shapes,shapes.parent/'DemoPoseDriver.cs',shapes.parent/'PresentedCommand.cs']; prov={}
 for f in files:
  z=f.read_bytes();prov[f.name]=sha(z);(d/f.name).write_bytes(z)
 for f in ['verify.csproj','Replay.cs']:shutil.copyfile(HERE/f,b/f)
 h=host.read_text();prov[host.name]=sha(h.encode());
 assert 'DemoPoseDriver.Evaluate(' in h,'production host no longer drives this path; invalidate the bench'
 prov['filter_binding']='direct production DemoPoseDriver.Evaluate; same driver with previousFilter=raw for bypass; supplemental closing-jaw trials use same shape/solver but not passive-script host.'
 proj=(b/'verify.csproj').read_text().replace('<Compile Include="$(HostShapes)"/>','');(b/'verify.csproj').write_text(proj);call([dotnet,'build',b/'verify.csproj','-c','Release',f'-p:EnginePath={d}', '--nologo']);return b/'bin/Release/net8.0/verify.dll',prov

def initworker(cache,tape,csvpath):
 global M,A,E,TR
 M,T=inputs(Path(cache));A=anatomy(M,T);E=collections.defaultdict(lambda:collections.defaultdict(list));TR=json.loads(Path(tape).read_text())['trials']
 for x in csv.DictReader(Path(csvpath).open()):E[x['trial']][x['kind']].append(x)
def worker(i):
 tr=TR[i];r=score_trial(tr,M,A,E[tr['name']]);diagnostics=check(tr,M,A,E[tr['name']]) if tr['case'] in ('clear','clip','divide','retract') or tr['case'].startswith('intent_') else ([],[],[]); print('Observed:',tr['name'],flush=True);return (*r,*diagnostics)

def main():
 ap=argparse.ArgumentParser(description=__doc__);ap.add_argument('--cache',type=Path,required=True,help='external materialized case cache');ap.add_argument('--out',type=Path,required=True);ap.add_argument('--work',type=Path,help='external derived-geometry/scratch path; defaults to temporary storage');ap.add_argument('--dotnet',default=shutil.which('dotnet'));ap.add_argument('--engine',type=Path,default=ROOT/'engine/Runtime');ap.add_argument('--shapes',type=Path,default=ROOT/'host/overlay/unity/Assets/Scripts/Runtime/ContactCompare/DemoToolShapes.cs');ap.add_argument('--host',type=Path);ap.add_argument('--jobs',type=int,default=2);ap.add_argument('--quick',action='store_true',help='only 30Hz divide, local slide and target-only cut');args=ap.parse_args();assert args.dotnet,'provide .NET 8 SDK path (--dotnet)';cache=args.cache.resolve();out=args.out.resolve();out.mkdir(parents=True,exist_ok=True);temp=tempfile.TemporaryDirectory() if not args.work else None;work=Path(temp.name if temp else args.work).resolve();work.mkdir(parents=True,exist_ok=True)
 # Refuse to put raw case meshes under this deliverable. --out is text receipts only.
 assert not cache.is_relative_to(HERE) and not work.is_relative_to(HERE),'use external scratch/cache outside verify'
 dll,prov=snapshot(work,args.engine.resolve(),args.shapes.resolve(),(args.host or args.shapes.parent/'DemoContactHost.cs').resolve(),args.dotnet);call([args.dotnet,dll,'shapes',work/'shapes.json']);profiles=json.loads((work/'shapes.json').read_text());m,T=inputs(cache);A=anatomy(m,T);visible,hidden,count=context(m,A);assert not visible,('visible obstacle assumption changed',visible);assert np.allclose(A['home'],[.047940394,-.040492836,.029524658],atol=2e-7,rtol=0)
 tools=glb_check(cache,profiles);export(out/'tool_enclosure.csv',tools);ts=make(m,T,A,profiles)
 if args.quick:ts=[t for t in ts if t['name'] in ('divide_30','slide_hold_30','intent_cut_60')]
 for n in NAMES:
  M=m[n];(work/(n+'.bin')).write_bytes(struct.pack('<ii',len(M.v),len(M.f))+M.v.astype('<f4').tobytes()+M.f.astype('<i4').tobytes())
 tapes=work/'tapes.json';tapes.write_text(json.dumps(dict(meshes=NAMES,trials=ts),separators=(',',':')));outputs=work/'engine.csv';call([args.dotnet,dll,tapes,outputs]);argsv=(cache,tapes,outputs)
 if args.jobs>1:
  with mp.get_context('spawn').Pool(min(args.jobs,4),initializer=initworker,initargs=argsv) as pool: results=pool.map(worker,range(len(ts)),chunksize=1)
 else:initworker(*argsv);results=[worker(i) for i in range(len(ts))]
 metrics,trace,bind,marks,gap=[[x for h in rr for x in h] for rr in zip(*results)];
 for fname,rows in [('metrics',metrics),('trace',trace),('first-binding',bind),('mark-reach',marks),('jaw-engagement',gap)]:export(out/(fname+'.csv'),rows)
 import platform,importlib.metadata as meta
 receipt=dict(base=PIN,production=prov,articulated_shapes_sha256=sha((work/'shapes.json').read_bytes()),tape_sha256=sha(tapes.read_bytes()),raw_output_sha256=sha(outputs.read_bytes()),metrics_sha256=sha((out/'metrics.csv').read_bytes()),mesh_provenance=json.loads((HERE/'inputs.json').read_text()),full_grasper_sha256=__import__('full_tool').G_SHA,always_visible=NAMES,context_hidden=hidden,context_intersections=count,home=A['home'].tolist(),port=A['port'].tolist(),triangles={n:len(m[n].f) for n in NAMES},trials=len(ts),schedules=['30','60','90','60 with .115 s frame'],tools_checked=tools[0]['profile'],python=platform.python_version(),dotnet=subprocess.check_output([args.dotnet,'--version']).decode().strip(),deps={n:meta.version(n) for n in ['numpy','scipy','trimesh','libigl','python-fcl']},observer='FCL segment-to-full-triangle + libigl cached winding and signed interior; not Unity playback or runtime performance.');(out/'receipt.json').write_text(json.dumps(receipt,indent=2)+'\n');print('Output:',out,flush=True)
if __name__=='__main__':
 if not __debug__:raise RuntimeError('Do not skip asset/port integrity assertions with -O')
 main()
