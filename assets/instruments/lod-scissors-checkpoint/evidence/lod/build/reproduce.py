"""Run from an unpacked evidence/lod/ tree or this workspace's lod/ tree. Source authentication is mandatory."""
from pathlib import Path
import argparse,sys,subprocess,hashlib,json,zipfile,os
from fetch_sources import collect
from assemble import FULL,NAMES
ROOT=Path(__file__).resolve().parents[1];B=ROOT/'build';sha=lambda b:hashlib.sha256(b).hexdigest()
def run(cmd):subprocess.run([str(x) for x in cmd],check=True,env={**os.environ,'OPENBLAS_NUM_THREADS':'1'})
if __name__=='__main__':
 ap=argparse.ArgumentParser();ap.add_argument('--work',type=Path,required=True,help='new/empty replay folder outside the evidence directory');ap.add_argument('--source-cache',type=Path,help='previously populated verified sources; never writes to this cache');ap.add_argument('--jobs',type=int,default=4);ap.add_argument('--bytes-only',action='store_true',help='still runs source locks, triangle/rig/geometry gates, deterministic packaging and official validation');a=ap.parse_args();out=a.work.resolve();assert not out.exists() or not any(out.iterdir()),'Use an empty output directory';out.mkdir(parents=True,exist_ok=True);src=out/'sources';lod=out/'models';r=out/'reports';z=out/'archives';ext=out/'extracted';r.mkdir();ext.mkdir();cache=a.source_cache
 collect(src,cache/'repo' if cache else None,cache/'grasper_closed.glb' if cache else None,offline=bool(cache));python=sys.executable
 run([python,B/'assemble.py','--sources',src,'--out',lod]);run([python,B/'transport.py','--lod',lod,'--out',z,'--report',r/'transport.json']);expected=json.loads((ROOT/'reports'/'transport.json').read_text());actual=json.loads((r/'transport.json').read_text());assert expected==actual,'ZIP or payload digest drift'
 for t,v in actual.items():
  n=v['member'];withzip=zipfile.ZipFile(z/(n+'.zip'));b=withzip.read(n);withzip.close();assert sha(b)==expected[t]['glb_sha256'];(ext/n).write_bytes(b)
 run(['node',B/'official.cjs',r/'khronos',*(ext/(n+'.glb') for n in NAMES.values())]);run([python,B/'geometry_qa.py','--sources',src,'--lod',ext,'--out',r/'geometry.json']);assert json.loads((r/'geometry.json').read_text())==json.loads((ROOT/'reports'/'geometry.json').read_text())
 for n in NAMES.values():
  fn=Path('khronos')/(n+'.glb.khronos.json');assert json.loads((r/fn).read_text())==json.loads((ROOT/'reports'/fn).read_text())
 if not a.bytes_only:
  for script,report,parallel in [('silhouette.py','silhouette.json',True),('section_crosscheck.py','contour_crosscheck.json',True),('jaw_distance.py','grasper_jaw_3d.json',False)]:
   run([python,B/script,'--sources',src,'--lod',ext,'--out',r/report]+(['--jobs',a.jobs] if parallel else []))
  run([python,B/'handle_witness.py','--sources',src,'--lod',ext,'--reports',r]);s=json.loads((r/'silhouette.json').read_text());ss=json.loads((ROOT/'reports'/'silhouette.json').read_text());assert s['files']==ss['files'] and len(s['rows'])==90
  for tool in FULL:
   for k,v in s['pose_maxima'][tool].items():assert abs(v['upper_with_guard_mm']-ss['pose_maxima'][tool][k]['upper_with_guard_mm'])<1e-6
  j=json.loads((r/'grasper_jaw_3d.json').read_text());assert all(max(d['upper_mm'] for d in jaw.values())<.175 for jaw in j['tools'].values());x=json.loads((r/'contour_crosscheck.json').read_text());assert x['transects']==6840 and x['max_abs_interval_endpoint_disagreement_mm']<=1e-6
 print('PASS: both GLBs, archives, canonical rigs and official final byte reports reproduced.'+(' All continuous geometry tests replayed.' if not a.bytes_only else ' Optional silhouette/3D replay not requested.'))
