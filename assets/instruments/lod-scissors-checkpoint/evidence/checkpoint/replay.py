"""Run from a checked-out branch or extracted handoff. Default is offline; --replay uses HTTPS GET / npm ci only."""
import argparse,sys,json,hashlib,io,zipfile,shutil,subprocess,os,tempfile
from pathlib import Path,PurePosixPath
from disposition import disposition,req
sha=lambda b:hashlib.sha256(b).hexdigest();script=Path(__file__).resolve();here=script.parent;payload=here.parents[1];root=payload.parents[2];db=json.loads((here/'accepted-inputs.json').read_bytes());load=lambda p:json.loads(p.read_bytes())
if not __debug__:raise SystemExit('Do not disable release assertions with python -O')
def path(rel):
 p=PurePosixPath(rel);req(not p.is_absolute() and '..' not in p.parts and '\\' not in rel,'unsound branch path: '+rel);q=(root/p).resolve();req(q.is_relative_to(root),'path outside root');return q
def member(ar,rec):
 b=ar.read_bytes();req(sha(b)==rec['archive_sha256'],'archive SHA mismatch '+ar.name)
 with zipfile.ZipFile(io.BytesIO(b)) as z:req(z.namelist()==[rec['member']] and z.testzip() is None,'member/CRC mismatch');g=z.read(rec['member']);req(sha(g)==rec['sha256'] and g[:4]==b'glTF','GLB SHA mismatch');return g
def same(a,b):req(a.read_bytes()==b.read_bytes(),'did not exactly reproduce '+a.name)
def run(args,cwd):subprocess.run(list(map(str,args)),cwd=cwd,env={**os.environ,'OPENBLAS_NUM_THREADS':'1','PYTHONDONTWRITEBYTECODE':'1'},check=True)
def main(a):
 for r,h in db['staged_source_and_evidence'].items():req(sha(path(r).read_bytes())==h,'evidence drift '+r)
 for n,r in db['payloads'].items():member(path(r['archive']),r)
 case=path(db['case_source_directory']);lod=path(db['lod_source_directory']);d=disposition(load(case/'case-inputs.json'),load(case/'finished-margins.json'),load(case/'case-qa.json'));req(d==load(here/'review-disposition.json'),'stale review disposition');fm=payload/'MANIFEST.json'
 if fm.exists():
  final=load(fm);req(final['review_disposition']==d,'final manifest hides hard-failed condition');
  for n,r in db['payloads'].items():req(all(final['payloads'][n][k]==r[k] for k in ('archive','archive_sha256','member','sha256','triangles','canonical_target')),'final archive/role mapping mismatch')
 if a.replay:
  out=a.work.resolve() if a.work else None;req(out is not None and not out.is_relative_to(root) and (not out.exists() or not any(out.iterdir())), '--work must be a new/empty directory outside the checkout/delta');out.mkdir(parents=True,exist_ok=True);py=sys.executable
  # Run source code in scratch, never install npm or rewrite an evidence file in the branch/handoff.
  L=out/'lod-source';C=out/'case-source';shutil.copytree(lod,L);shutil.copytree(case,C);run(['npm','ci','--prefix','build','--ignore-scripts','--no-audit','--no-fund'],L);run([py,'build/reproduce.py','--jobs',str(a.jobs),'--work',out/'lod-run'],L)
  for p in (L/'reports').rglob('*.json'):
   if p.name!='replay_receipt.json':same(p,out/'lod-run'/'reports'/p.relative_to(L/'reports'))
  for n,r in db['payloads'].items():same(path(r['archive']),out/'lod-run'/'archives'/(r['member']+'.zip'))
  # Cold reconstruction checks 25 scene inputs, unchanged C# fitted line fixture, section sweeps and the table revision.
  for fname,report in [('acquire_case_inputs.py','input-provenance.json'),('verify_table_history.py','historical-reconciliation.json'),('measure_cases.py','case-inputs.json'),('validate_case_evidence.py','case-qa.json')]:run([py,fname],C);same(C/report,case/report)
  if fm.exists():
   ext=out/'delivered-glbs';ext.mkdir();P={}
   for k,r in final['payloads'].items():P[k]=ext/r['member'];P[k].write_bytes(member(path(r['archive']),r))
   cmpd=final['reproduction'];run([py,'integrate_case_margins.py','--cases',C/'case-inputs.json','--interface',path(cmpd['blade_interface']),'--contact',path(cmpd['cutting_regions']),'--full',P['scissors_full'],'--lod',P['scissors_lod'],'--grasper-lod',P['grasper_lod'],'--clip-lod',P['clip_applier_lod'],'--out',out/'finished-margins.json'],C);same(case/'finished-margins.json',out/'finished-margins.json');print('Full handoff: current transported scissors, interface and labels reproduce the entire finished margin receipt.')
  else:print('Partial staging only: final scissors are not included. The case-side replay and both LODs are reproducible; blade/edge integration replay from this partial ZIP alone is intentionally unavailable.')
 print('PASS: evidence integrity. Authored transverse geometry PASS 4/4. Conservative runtime-plane envelope HARD FAIL (case_004 duct, artery). Runtime acceptance NOT ACCEPTED. Merge NOT ELIGIBLE; Untested in Unity.')
 if a.require_runtime_acceptance:raise SystemExit(3)
if __name__=='__main__':
 p=argparse.ArgumentParser(description=__doc__);p.add_argument('--replay',action='store_true');p.add_argument('--work',type=Path);p.add_argument('--jobs',type=int,default=4);p.add_argument('--require-runtime-acceptance',action='store_true',help='negative CI gate: this reviewed evidence must return exit code 3');main(p.parse_args())
