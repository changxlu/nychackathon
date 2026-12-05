#!/usr/bin/env python3
"""Run production C# solver/contact and recording-mesh checks offline. All SDK intermediates
are in a temp directory. --instruments optionally revalidates real mounted GLBs; otherwise
ONLY the recorded SHA-verified input projection is replayed. No silent substitute.
"""
from pathlib import Path
import argparse,shutil,subprocess,tempfile,os,json,hashlib,sys
ROOT=Path(__file__).resolve().parent.parent

def main():
 a=argparse.ArgumentParser(description=__doc__);a.add_argument('--out',type=Path,required=True);a.add_argument('--instruments',type=Path);a.add_argument('--dotnet',default=shutil.which('dotnet'));arg=a.parse_args();out=arg.out.resolve();assert ROOT!=out and ROOT not in out.parents,'--out must be outside package';out.mkdir(exist_ok=True,parents=True);assert arg.dotnet,'need dotnet SDK 8+';env=dict(os.environ,DOTNET_CLI_TELEMETRY_OPTOUT='1',DOTNET_NOLOGO='1',DOTNET_SKIP_FIRST_TIME_EXPERIENCE='1',DOTNET=str(arg.dotnet));
 def run(cmd,log=None):
  p=subprocess.run([str(x) for x in cmd],cwd=ROOT,env=env,capture_output=True,text=True);s=p.stdout+p.stderr
  if log:(out/log).write_text(s)
  if p.returncode:sys.exit(s)
  return s
 raw=arg.instruments is not None
 if raw:run([sys.executable,ROOT/'Tools~/verify_hydrated.py',arg.instruments.resolve(),'--compare',ROOT/'Tests~/Ship/model_projection.json'],'hydration.log')
 else:print('Recorded verified instrument projection only; use --instruments to test raw GLBs.')
 run([sys.executable,ROOT/'Tests~/UpstreamReference/check_reference.py'],'upstream-offline.json');run(['sh',ROOT/'Tests~/CoreQA/run.sh',ROOT,ROOT/'Tests~/UpstreamReference',out],'core-build-and-qa.log')
 run(['sh',ROOT/'Tests~/CoreQA/run-lands.sh',ROOT,ROOT],'tube-land-check.log')
 with tempfile.TemporaryDirectory(prefix='nych-replay-') as tmp:
  p=Path(tmp);shutil.copytree(ROOT/'Runtime',p/'Runtime');tests=p/'Tests~';tests.mkdir()
  for lane in ('Ship','Adapter'):
   shutil.copytree(ROOT/'Tests~'/lane,tests/lane);project=next((tests/lane).glob('*.csproj'));conf=p/'NuGet.Config';conf.write_text('<configuration><packageSources><clear/></packageSources></configuration>');run([arg.dotnet,'build',project,'-c','Release','--configfile',conf,'-v:q'],'build-'+lane+'.log');dll=next((project.parent/'bin/Release/net8.0').glob('*.runtimeconfig.json'));dll=dll.with_name(dll.name.replace('.runtimeconfig.json','.dll')); args=[arg.dotnet,dll]
   if lane=='Ship':args+=[tests/lane/'model_projection.json',out/'independent.json']+([arg.instruments.resolve()] if raw else [])
   run(args,lane.lower()+'-replay.log')
 lines=(out/'core-qa.txt').read_text().splitlines();summary={'schema_version':1,'status':'PASS','stage':'CPU offline; not native Unity','instrument_inputs':'verified full GLBs + sidecars + recorded input' if raw else 'recorded SHA-verified GLB projection (no raw assets rechecked)','core_result':next(l for l in lines if 'PASS:' in l),'files':{x.name:hashlib.sha256(x.read_bytes()).hexdigest() for x in sorted(out.glob('*')) if x.is_file() and x.name not in ('replay.json','receipt.json')}};(out/'replay.json').write_text(json.dumps(summary,indent=2)+'\n');print('PASS: oracle invariants, production C# core, binding positives/negatives, identical preset tapes, recorded mesh buffer updates. Results:',out)
if __name__=='__main__':main()
